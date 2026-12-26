using System;
using System.IO;
using System.Linq;
using MrPromptDeck;

// Samodzielny test bezpieczeństwa przenoszenia plików (FileMover). Uruchom: dotnet run --project tests/SelfTest [-- <folder-na-drugim-dysku>]
// Bez argumentu sprawdza tylko ten sam dysk; z argumentem (folder na INNYM dysku) także kopiowanie z weryfikacją.
static class T
{
    static int fail;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  OK   " : "  FAIL ") + what); if (!ok) fail++; }

    static int Main(string[] args)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "deck-selftest-" + Guid.NewGuid().ToString("N"));
        var src = Path.Combine(tmp, "src"); var desk = Path.Combine(tmp, "desk");
        Directory.CreateDirectory(src); Directory.CreateDirectory(desk);
        var extra = new[] { desk };
        try
        {
            Console.WriteLine("Ten sam dysk:");
            File.WriteAllText(Path.Combine(src, "a.txt"), "hello");
            var r = FileMover.MoveInto(Path.Combine(src, "a.txt"), desk, extra);
            Check(r.Status == MoveStatus.Moved && File.Exists(Path.Combine(desk, "a.txt")) && !File.Exists(Path.Combine(src, "a.txt")), "plik przeniesiony, w źródle nie ma kopii");

            File.WriteAllText(Path.Combine(src, "a.txt"), "inny");
            r = FileMover.MoveInto(Path.Combine(src, "a.txt"), desk, extra);
            Check(r.Status == MoveStatus.Moved && File.ReadAllText(Path.Combine(desk, "a.txt")) == "hello" && File.ReadAllText(Path.Combine(desk, "a (2).txt")) == "inny", "kolizja nazw: nic nie nadpisano, dopisano (2)");

            Directory.CreateDirectory(Path.Combine(src, "dir", "sub")); File.WriteAllText(Path.Combine(src, "dir", "sub", "x.bin"), "xx");
            r = FileMover.MoveInto(Path.Combine(src, "dir"), desk, extra);
            Check(r.Status == MoveStatus.Moved && File.Exists(Path.Combine(desk, "dir", "sub", "x.bin")) && !Directory.Exists(Path.Combine(src, "dir")), "folder z zawartością przeniesiony");

            r = FileMover.MoveInto(Path.Combine(desk, "a.txt"), desk, extra);
            Check(r.Status == MoveStatus.Skipped && r.Silent, "plik już w folderze docelowym: pominięty bez zmian");

            r = FileMover.MoveInto(Path.Combine(desk, "dir"), Path.Combine(desk, "dir", "sub"), extra);
            Check(r.Status == MoveStatus.Skipped && Directory.Exists(Path.Combine(desk, "dir", "sub")), "folder nie wchodzi sam do siebie");

            r = FileMover.MoveInto(@"C:\", desk, extra);
            Check(r.Status == MoveStatus.Skipped, "cały dysk jest chroniony");
            r = FileMover.MoveInto(Environment.GetFolderPath(Environment.SpecialFolder.Windows), desk, extra);
            Check(r.Status == MoveStatus.Skipped, "folder Windows jest chroniony");
            r = FileMover.MoveInto(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), desk, extra);
            Check(r.Status == MoveStatus.Skipped, "folder użytkownika jest chroniony");
            r = FileMover.MoveInto(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), desk, extra);
            Check(r.Status == MoveStatus.Skipped, "sam folder Pulpit jest chroniony");
            r = FileMover.MoveInto(desk, Path.Combine(tmp, "other"), extra);
            Check(r.Status == MoveStatus.Skipped && Directory.Exists(desk), "folder pulpitu jest chroniony");
            r = FileMover.MoveInto(Path.Combine(src, "nie-ma.txt"), desk, extra);
            Check(r.Status == MoveStatus.Failed, "brak pliku: błąd, nic się nie dzieje");

            File.WriteAllText(Path.Combine(src, "locked.txt"), "zajęty");
            using (var fs = new FileStream(Path.Combine(src, "locked.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                r = FileMover.MoveInto(Path.Combine(src, "locked.txt"), desk, extra);
                Check(r.Status == MoveStatus.Failed && File.Exists(Path.Combine(src, "locked.txt")), "plik zajęty przez inny program: oryginał zostaje");
            }

            {
                // tryb "inny dysk" wymuszony flagą (ta sama ścieżka kodu: kopia -> weryfikacja -> usunięcie źródła)
                FileMover.ForceCopyMode = true;
                var other = Path.Combine(args.Length > 0 ? args[0] : tmp, "other-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(other);
                try
                {
                    Console.WriteLine("Kopia z weryfikacją (jak między dyskami):");
                    var big = Path.Combine(src, "big.bin");
                    var rnd = new byte[3_000_000]; new Random(1).NextBytes(rnd); File.WriteAllBytes(big, rnd);
                    r = FileMover.MoveInto(big, other, extra);
                    Check(r.Status == MoveStatus.Moved && File.ReadAllBytes(Path.Combine(other, "big.bin")).SequenceEqual(rnd) && !File.Exists(big), "plik skopiowany, zweryfikowany i dopiero potem usunięty z źródła");
                    Check(!Directory.GetFiles(other, "*" + FileMover.PartSuffix + "*").Any(), "brak plików tymczasowych");

                    Directory.CreateDirectory(Path.Combine(src, "tree", "a", "b")); File.WriteAllText(Path.Combine(src, "tree", "a", "b", "f.txt"), "f"); File.WriteAllText(Path.Combine(src, "tree", "r.txt"), "r");
                    r = FileMover.MoveInto(Path.Combine(src, "tree"), other, extra);
                    Check(r.Status == MoveStatus.Moved && File.ReadAllText(Path.Combine(other, "tree", "a", "b", "f.txt")) == "f" && !Directory.Exists(Path.Combine(src, "tree")), "drzewo folderów skopiowane, zweryfikowane i usunięte ze źródła");
                }
                finally { try { Directory.Delete(other, true); } catch { } }
                Check(!Directory.EnumerateFileSystemEntries(src, "*", SearchOption.AllDirectories).Any(p => p.EndsWith(FileMover.PartSuffix)), "brak śmieci po operacji");
                FileMover.ForceCopyMode = false;
            }
        }
        finally { try { Directory.Delete(tmp, true); } catch { } }
        try { var vt = Path.Combine(Path.GetTempPath(), "deck-vault-" + Guid.NewGuid().ToString("N")); try { fail += VaultTest.Run(vt); } finally { try { Directory.Delete(vt, true); } catch { } } } catch (Exception ex) { Console.WriteLine("  FAIL sejf: " + ex); fail++; }
        Console.WriteLine(fail == 0 ? "WSZYSTKO OK" : "BŁĘDY: " + fail);
        return fail == 0 ? 0 : 1;
    }
}
