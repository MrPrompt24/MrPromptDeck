using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace MrPromptDeck;

public enum MoveStatus { Moved, Skipped, Failed }

public sealed class MoveResult
{
    public MoveStatus Status;
    public string Source = "", Target = "", Message = "";
    public bool Warning;   // przeniesiono, ale jest uwaga (np. nie udało się usunąć oryginału po kopii)
    public bool Silent;    // pominięte bez komunikatu (np. plik już tam jest)
}

// Bezpieczne przenoszenie plików i folderów. Zasady:
//  * ten sam dysk: zwykła zmiana nazwy/miejsca (natychmiast, bez kopiowania danych),
//  * inny dysk: kopia -> weryfikacja rozmiaru i SHA-256 -> dopiero potem usunięcie oryginału,
//  * nigdy nie nadpisuje (przy kolizji nazw dopisuje numer),
//  * nie rusza folderów systemowych, dysków ani własnych folderów pulpitów.
public static class FileMover
{
    public const string PartSuffix = ".mrdeck-part";
    static readonly StringComparison Cmp = StringComparison.OrdinalIgnoreCase;
    public static bool ForceCopyMode;   // tylko do testów: wymusza tryb kopia-weryfikacja-usunięcie także na jednym dysku

    public static string Norm(string p)
    {
        var f = Path.GetFullPath(p);
        var root = Path.GetPathRoot(f) ?? "";
        if (f.Length > root.Length) f = f.TrimEnd('\\', '/');
        return f;
    }

    static bool Inside(string path, string dir) => path.StartsWith(dir.TrimEnd('\\', '/') + "\\", Cmp);

    static bool SameVolume(string a, string b) =>
        string.Equals(Path.GetPathRoot(a), Path.GetPathRoot(b), Cmp);

    public static string ProtectedReason(string path, IEnumerable<string> extra)
    {
        string f;
        try { f = Norm(path); } catch { return "Nieprawidłowa ścieżka."; }
        var root = Path.GetPathRoot(f) ?? "";
        if (string.Equals(f, root, Cmp)) return "To cały dysk.";

        var exact = new List<string>();
        void Add(string p) { if (!string.IsNullOrWhiteSpace(p)) { try { exact.Add(Norm(p)); } catch { } } }
        foreach (var sf in new[]
        {
            Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures,
            Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.Windows,
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.System,
            Environment.SpecialFolder.CommonDesktopDirectory,
        })
            Add(Environment.GetFolderPath(sf));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        Add(@"C:\Users");
        if (extra != null) foreach (var e in extra) Add(e);

        foreach (var e in exact)
        {
            if (string.Equals(e, f, Cmp)) return "To folder systemowy lub folder pulpitów programu.";
            if (Inside(e, f)) return "Ten folder zawiera foldery systemowe lub pulpitów programu.";
        }
        foreach (var sf in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var p = Environment.GetFolderPath(sf);
            if (!string.IsNullOrWhiteSpace(p) && Inside(f, Norm(p))) return "To plik systemowy lub programu.";
        }
        return null;
    }

    public static string UniquePath(string dir, string name, bool isDir)
    {
        string first = Path.Combine(dir, name);
        if (!File.Exists(first) && !Directory.Exists(first)) return first;
        string stem = isDir ? name : Path.GetFileNameWithoutExtension(name);
        string ext = isDir ? "" : Path.GetExtension(name);
        for (int n = 2; ; n++)
        {
            var p = Path.Combine(dir, $"{stem} ({n}){ext}");
            if (!File.Exists(p) && !Directory.Exists(p)) return p;
        }
    }

    static MoveResult Skip(MoveResult r, string why, bool silent = false) { r.Status = MoveStatus.Skipped; r.Message = why; r.Silent = silent; return r; }
    static MoveResult Fail(MoveResult r, string why) { r.Status = MoveStatus.Failed; r.Message = why; return r; }

    public static MoveResult MoveInto(string src, string destDir, IEnumerable<string> extraProtected, Action<string> progress = null)
    {
        var r = new MoveResult { Source = src };
        try
        {
            bool isDir = Directory.Exists(src);
            if (!isDir && !File.Exists(src)) return Fail(r, "Nie znaleziono pliku.");
            var s = Norm(src);
            var d = Norm(destDir);
            var name = Path.GetFileName(s);
            if (name.Equals("desktop.ini", Cmp) || name.Equals("Thumbs.db", Cmp)) return Skip(r, "Plik systemowy.", true);
            var reason = ProtectedReason(s, extraProtected);
            if (reason != null) return Skip(r, reason);
            if (string.Equals(Path.GetDirectoryName(s), d, Cmp)) return Skip(r, "Już jest w tym miejscu.", true);
            if (isDir && (string.Equals(d, s, Cmp) || Inside(d, s))) return Skip(r, "Nie można przenieść folderu do niego samego.");

            Directory.CreateDirectory(d);
            var target = UniquePath(d, name, isDir);
            r.Target = target;
            progress?.Invoke(name);

            if (SameVolume(s, d) && !ForceCopyMode)
            {
                if (isDir) Directory.Move(s, target); else File.Move(s, target);
            }
            else
            {
                if ((new FileInfo(s).Attributes & FileAttributes.ReparsePoint) != 0)
                    return Skip(r, "To dowiązanie (link symboliczny); przenieś je ręcznie.");
                CrossVolume(s, target, isDir, r, progress);
            }
        }
        catch (Exception ex)
        {
            return Fail(r, ex.Message);
        }
        return r;
    }

    static void CrossVolume(string s, string target, bool isDir, MoveResult r, Action<string> progress)
    {
        var parent = Path.GetDirectoryName(target);
        var tmp = UniquePath(parent, Path.GetFileName(target) + PartSuffix, isDir);
        try
        {
            if (isDir)
            {
                CopyTree(s, tmp, progress);
                VerifyTree(s, tmp, progress);
                Directory.Move(tmp, target);
            }
            else
            {
                File.Copy(s, tmp, false);
                progress?.Invoke("Sprawdzam: " + Path.GetFileName(s));
                if (!SameContent(s, tmp)) throw new IOException("Weryfikacja kopii nie powiodła się; oryginał został nietknięty.");
                File.Move(tmp, target);
            }
        }
        catch (Exception ex)
        {
            try { if (isDir) { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } else if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            r.Status = MoveStatus.Failed; r.Message = ex.Message; r.Target = "";
            return;
        }
        // kopia jest kompletna i sprawdzona: dopiero teraz usuwamy oryginał
        try
        {
            if (isDir) { ClearReadOnly(s); Directory.Delete(s, true); }
            else { File.SetAttributes(s, FileAttributes.Normal); File.Delete(s); }
        }
        catch (Exception ex)
        {
            r.Warning = true;
            r.Message = "Skopiowano i sprawdzono, ale nie udało się usunąć oryginału: " + ex.Message;
        }
    }

    static void ClearReadOnly(string dir)
    {
        foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            try { File.SetAttributes(f, FileAttributes.Normal); } catch { }
    }

    static void CopyTree(string src, string dst, Action<string> progress)
    {
        Directory.CreateDirectory(dst);
        foreach (var e in new DirectoryInfo(src).EnumerateFileSystemInfos())
        {
            if ((e.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Folder zawiera dowiązanie symboliczne (" + e.Name + "); nie kopiuję go między dyskami.");
            var to = Path.Combine(dst, e.Name);
            if (e is DirectoryInfo di) CopyTree(di.FullName, to, progress);
            else { progress?.Invoke(e.Name); ((FileInfo)e).CopyTo(to, false); }
        }
        try { Directory.SetCreationTime(dst, Directory.GetCreationTime(src)); Directory.SetLastWriteTime(dst, Directory.GetLastWriteTime(src)); } catch { }
    }

    static void VerifyTree(string src, string dst, Action<string> progress)
    {
        var a = new DirectoryInfo(src).GetFileSystemInfos();
        var b = new DirectoryInfo(dst).GetFileSystemInfos();
        if (a.Length != b.Length) throw new IOException("Weryfikacja kopii nie powiodła się (inna liczba elementów); oryginał został nietknięty.");
        foreach (var e in a)
        {
            var to = Path.Combine(dst, e.Name);
            if (e is DirectoryInfo di)
            {
                if (!Directory.Exists(to)) throw new IOException("Weryfikacja: brak folderu " + e.Name);
                VerifyTree(di.FullName, to, progress);
            }
            else
            {
                progress?.Invoke("Sprawdzam: " + e.Name);
                if (!File.Exists(to) || !SameContent(e.FullName, to))
                    throw new IOException("Weryfikacja kopii nie powiodła się: " + e.Name + "; oryginał został nietknięty.");
            }
        }
    }

    public static bool SameContent(string a, string b)
    {
        if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
        using var fa = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var fb = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return SHA256.HashData(fa).AsSpan().SequenceEqual(SHA256.HashData(fb));
    }
}
