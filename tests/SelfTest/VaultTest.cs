using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MrPromptDeck
{
    // atrapy na potrzeby testu (prawdziwe klasy są w aplikacji okienkowej)
    static class Config { public static string Dir = ""; }
    static class DeskHost
    {
        public static string Sanitize(string name)
        {
            var bad = Path.GetInvalidFileNameChars();
            var s = new string(name.Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
            return string.IsNullOrWhiteSpace(s) ? "Pulpit" : s;
        }
    }
}

static class VaultTest
{
    public static int Run(string tmp)
    {
        int fail = 0;
        void Check(bool ok, string what) { Console.WriteLine((ok ? "  OK   " : "  FAIL ") + what); if (!ok) fail++; }
        Console.WriteLine("Sejf:");
        MrPromptDeck.Config.Dir = Path.Combine(tmp, "appdata");
        var src = Path.Combine(tmp, "vsrc"); Directory.CreateDirectory(src);
        var small = Path.Combine(src, "tajne.txt"); File.WriteAllText(small, "bardzo tajna treść ąęś");
        var big = Path.Combine(src, "duzy.bin"); var rnd = new byte[2_500_000]; new Random(7).NextBytes(rnd); File.WriteAllBytes(big, rnd);
        var empty = Path.Combine(src, "pusty.txt"); File.WriteAllBytes(empty, Array.Empty<byte>());

        var v = MrPromptDeck.Vault.Create("Test", "pass", "hasło123");
        var meta = v.Meta;
        v.AddFile(small, "Dok/tajne.txt"); v.AddFile(big, "duzy.bin"); v.AddFile(empty, "pusty.txt");
        v.SaveIndex(); v.Lock();

        var dir = meta.Dir;
        var all = Directory.GetFiles(dir);
        bool leaked = all.Where(f => new FileInfo(f).Length < 100000).Any(f => File.ReadAllText(f, Encoding.Latin1).Contains("tajne") || File.ReadAllText(f, Encoding.Latin1).Contains("Dok") || Path.GetFileName(f).Contains("tajne"));
        Check(!leaked, "w folderze sejfu nie ma jawnych nazw ani treści");
        Check(!all.Any(f => File.ReadAllBytes(f).AsSpan().IndexOf(rnd.AsSpan(0, 64)) >= 0), "treść dużego pliku nie występuje jawnie");

        var list = MrPromptDeck.Vault.List();
        Check(list.Count == 1 && list[0].Name == "Test", "sejf widoczny na liście po ponownym wczytaniu");
        bool wrong = false; try { MrPromptDeck.Vault.Open(list[0], "zle"); } catch (MrPromptDeck.WrongSecretException) { wrong = true; }
        Check(wrong, "błędne hasło odrzucone");

        var o = MrPromptDeck.Vault.Open(list[0], "hasło123");
        Check(o.Entries.Count == 3, "indeks odczytany po poprawnym haśle");
        var outp = Path.Combine(tmp, "out");
        foreach (var e in o.Entries) o.ExportTo(e, Path.Combine(outp, e.Path.Replace('/', '\\')));
        Check(File.ReadAllText(Path.Combine(outp, "Dok", "tajne.txt")) == "bardzo tajna treść ąęś", "mały plik odszyfrowany poprawnie");
        Check(File.ReadAllBytes(Path.Combine(outp, "duzy.bin")).SequenceEqual(rnd), "duży plik (kilka bloków) odszyfrowany poprawnie");
        Check(new FileInfo(Path.Combine(outp, "pusty.txt")).Length == 0, "pusty plik odszyfrowany poprawnie");

        // modyfikacja zaszyfrowanego pliku musi być wykryta
        var blob = Directory.GetFiles(dir, "*.dat").First(f => new FileInfo(f).Length > 2_000_000);
        var bytes = File.ReadAllBytes(blob); bytes[1_500_000] ^= 1; File.WriteAllBytes(blob, bytes);
        bool tamper = false; try { o.ExportTo(o.Entries.First(e => e.Path == "duzy.bin"), Path.Combine(tmp, "x.bin")); } catch (CryptographicException) { tamper = true; }
        Check(tamper, "uszkodzenie zaszyfrowanego pliku wykryte");

        // zmiana hasła bez utraty plików
        o.ChangeSecret("999999", "pin"); o.Lock();
        list = MrPromptDeck.Vault.List();
        wrong = false; try { MrPromptDeck.Vault.Open(list[0], "hasło123"); } catch (MrPromptDeck.WrongSecretException) { wrong = true; }
        Check(wrong, "stare hasło po zmianie nie działa");
        var p = MrPromptDeck.Vault.Open(list[0], "999999");
        Check(list[0].Mode == "pin" && p.Entries.Count == 3, "nowy PIN działa, wpisy zachowane");

        // otwieranie tymczasowe i zapis zmian
        var e1 = p.Entries.First(e => e.Path == "Dok/tajne.txt");
        var t = p.OpenTemp(e1);
        File.WriteAllText(t, "zmienione"); File.SetLastWriteTimeUtc(t, DateTime.UtcNow.AddMinutes(1));
        Check(p.SyncBack() == 1, "zmiana w otwartym pliku wróciła do sejfu");
        p.Lock();
        Check(!File.Exists(t), "po zablokowaniu odszyfrowana kopia usunięta");
        var q = MrPromptDeck.Vault.Open(list[0], "999999");
        var e2 = q.Entries.First(e => e.Path == "Dok/tajne.txt");
        var ms = new MemoryStream(); q.DecryptTo(e2, ms);
        Check(Encoding.UTF8.GetString(ms.ToArray()) == "zmienione", "po ponownym otwarciu plik ma nową treść");
        var bk = Path.Combine(tmp, "kopia");
        var r1 = q.BackupPlain(bk);
        var r2 = q.BackupPlain(bk);
        Check(r1.Copied == 3 && r1.Errors.Count == 0 && File.ReadAllText(Path.Combine(bk, "Test", "Dok", "tajne.txt")) == "zmienione", "jawna kopia zawiera odszyfrowane pliki w zwykłych folderach");
        Check(File.ReadAllBytes(Path.Combine(bk, "Test", "duzy.bin")).SequenceEqual(rnd), "jawna kopia dużego pliku zgodna z oryginałem");
        Check(r2.Copied == 0 && r2.Skipped == 3, "druga kopia pomija niezmienione pliki");
        q.DeleteForever();
        Check(!Directory.Exists(dir), "usunięcie sejfu kasuje jego folder");
        return fail;
    }
}
