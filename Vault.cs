using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MrPromptDeck;

// Opis sejfu zapisany jawnie (nazwa i sposób zabezpieczenia). Klucz do plików jest zaszyfrowany PIN-em lub hasłem.
public class VaultMeta
{
    public string Id = Guid.NewGuid().ToString("N");
    public string Name = "";
    public string Mode = "pass";      // pin | pass
    public int Iter = 600000;
    public string View = "details";   // widok okna: icons | details
    public int IconPx = 32;
    public string SortBy = "name";
    public bool SortDesc;
    public string BackupDir = "";      // folder jawnych (niezaszyfrowanych) kopii
    public bool AutoBackup;            // kopia przy każdym zablokowaniu sejfu
    public string Salt = "", WrapNonce = "", WrapTag = "", WrapKey = "";
    [System.Text.Json.Serialization.JsonIgnore] public string Dir = "";
}

public class VaultEntry
{
    public string Id = Guid.NewGuid().ToString("N");
    public string Path = "";          // ścieżka wewnątrz sejfu, rozdzielana znakiem /
    public long Size;
    public DateTime Mod = DateTime.Now;
}

public class WrongSecretException : Exception { public WrongSecretException() : base("Błędny PIN lub hasło.") { } }

// Sejf: pliki są szyfrowane (AES-256-GCM) i zapisywane pod losowymi nazwami w %APPDATA%\MrPromptDeck\Vaults\<id>.
// Nazwy plików i ich struktura są w zaszyfrowanym indeksie, więc z zewnątrz (Eksplorator, dysk) widać tylko nieczytelne dane.
public sealed class Vault : IDisposable
{
    const int Chunk = 1 << 20;
    static readonly JsonSerializerOptions Opt = new() { IncludeFields = true, WriteIndented = true };
    static readonly object IdxLock = new();

    public static string Root => System.IO.Path.Combine(Config.Dir, "Vaults");
    public static string TempRoot => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MrPromptDeck-sejf");

    public readonly VaultMeta Meta;
    byte[] key;
    List<VaultEntry> entries = new();
    readonly Dictionary<string, (string Temp, DateTime Stamp, long Len)> opened = new();

    Vault(VaultMeta m, byte[] k) { Meta = m; key = k; }
    public bool Unlocked => key != null;
    public IReadOnlyList<VaultEntry> Entries => entries;
    string IndexPath => System.IO.Path.Combine(Meta.Dir, "index.dat");
    string BlobPath(VaultEntry e) => System.IO.Path.Combine(Meta.Dir, e.Id + ".dat");

    // ---------- lista sejfów ----------
    public static List<VaultMeta> List()
    {
        var res = new List<VaultMeta>();
        try
        {
            if (!Directory.Exists(Root)) return res;
            foreach (var d in Directory.EnumerateDirectories(Root))
            {
                try
                {
                    var f = System.IO.Path.Combine(d, "vault.json");
                    if (!File.Exists(f)) continue;
                    var m = JsonSerializer.Deserialize<VaultMeta>(File.ReadAllText(f), Opt);
                    if (m == null) continue;
                    m.Dir = d; res.Add(m);
                }
                catch { }
            }
        }
        catch { }
        return res.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static byte[] Derive(string secret, byte[] salt, int iter) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(secret), salt, iter, HashAlgorithmName.SHA256, 32);

    static void SaveMeta(VaultMeta m)
    {
        Directory.CreateDirectory(m.Dir);
        var f = System.IO.Path.Combine(m.Dir, "vault.json");
        var tmp = f + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(m, Opt));
        File.Move(tmp, f, true);
    }

    static void Wrap(VaultMeta m, byte[] master, string secret)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var kek = Derive(secret, salt, m.Iter);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var ct = new byte[32]; var tag = new byte[16];
        using (var g = new AesGcm(kek, 16)) g.Encrypt(nonce, master, ct, tag, Encoding.UTF8.GetBytes(m.Id));
        CryptographicOperations.ZeroMemory(kek);
        m.Salt = Convert.ToBase64String(salt); m.WrapNonce = Convert.ToBase64String(nonce);
        m.WrapTag = Convert.ToBase64String(tag); m.WrapKey = Convert.ToBase64String(ct);
    }

    public static Vault Create(string name, string mode, string secret)
    {
        var m = new VaultMeta { Name = name.Trim(), Mode = mode };
        m.Dir = System.IO.Path.Combine(Root, m.Id);
        var master = RandomNumberGenerator.GetBytes(32);
        Wrap(m, master, secret);
        SaveMeta(m);
        var v = new Vault(m, master);
        v.SaveIndex();
        return v;
    }

    public static Vault Open(VaultMeta m, string secret)
    {
        var kek = Derive(secret, Convert.FromBase64String(m.Salt), m.Iter);
        var master = new byte[32];
        try
        {
            using var g = new AesGcm(kek, 16);
            g.Decrypt(Convert.FromBase64String(m.WrapNonce), Convert.FromBase64String(m.WrapKey), Convert.FromBase64String(m.WrapTag), master, Encoding.UTF8.GetBytes(m.Id));
        }
        catch (CryptographicException) { throw new WrongSecretException(); }
        finally { CryptographicOperations.ZeroMemory(kek); }
        var v = new Vault(m, master);
        v.LoadIndex();
        return v;
    }

    public void ChangeSecret(string newSecret, string newMode)
    {
        Meta.Mode = newMode;
        Wrap(Meta, key, newSecret);
        SaveMeta(Meta);
    }

    // Jawna kopia: odszyfrowane pliki w zwykłych folderach (dla odzyskania danych po awarii). Uzupełnia kopię:
    // pomija pliki, które już tam są i się nie zmieniły; niczego, co wcześniej skopiowano, nie usuwa.
    public (int Copied, int Skipped, List<string> Errors) BackupPlain(string destRoot)
    {
        int copied = 0, skipped = 0; var err = new List<string>();
        var root = System.IO.Path.Combine(destRoot, DeskHost.Sanitize(Meta.Name));
        Directory.CreateDirectory(root);
        foreach (var e in entries.ToList())
        {
            try
            {
                var dest = System.IO.Path.Combine(root, e.Path.Replace('/', '\\'));
                if (System.IO.Path.GetFileName(dest) == ".folder") { Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dest)); continue; }
                if (File.Exists(dest))
                {
                    var fi = new FileInfo(dest);
                    if (fi.Length == e.Size && Math.Abs((fi.LastWriteTime - e.Mod).TotalSeconds) < 2) { skipped++; continue; }
                    dest = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(dest), System.IO.Path.GetFileNameWithoutExtension(dest) + " (" + e.Mod.ToString("yyyyMMdd-HHmmss") + ")" + System.IO.Path.GetExtension(dest));
                    if (File.Exists(dest)) { skipped++; continue; }
                }
                ExportTo(e, dest); copied++;
            }
            catch (Exception ex) { err.Add(System.IO.Path.GetFileName(e.Path) + ": " + ex.Message); }
        }
        return (copied, skipped, err);
    }

    public void SavePrefs() { try { SaveMeta(Meta); } catch { } }

    public void Rename(string name) { Meta.Name = name.Trim(); SaveMeta(Meta); }

    // ---------- indeks ----------
    void LoadIndex()
    {
        if (!File.Exists(IndexPath)) { entries = new(); return; }
        var raw = File.ReadAllBytes(IndexPath);
        try { entries = JsonSerializer.Deserialize<List<VaultEntry>>(Decrypt(raw), Opt) ?? new(); }
        catch (CryptographicException)
        {
            var bak = IndexPath + ".bak";
            if (!File.Exists(bak)) throw;
            entries = JsonSerializer.Deserialize<List<VaultEntry>>(Decrypt(File.ReadAllBytes(bak)), Opt) ?? new();
        }
    }

    byte[] Decrypt(byte[] raw)
    {
        var pt = new byte[raw.Length - 28];
        using var g = new AesGcm(key, 16);
        g.Decrypt(raw.AsSpan(0, 12), raw.AsSpan(28), raw.AsSpan(12, 16), pt, Encoding.UTF8.GetBytes(Meta.Id + "|idx"));
        return pt;
    }

    public void SaveIndex()
    {
        lock (IdxLock)
        {
            var pt = JsonSerializer.SerializeToUtf8Bytes(entries, Opt);
            var nonce = RandomNumberGenerator.GetBytes(12);
            var ct = new byte[pt.Length]; var tag = new byte[16];
            using (var g = new AesGcm(key, 16)) g.Encrypt(nonce, pt, ct, tag, Encoding.UTF8.GetBytes(Meta.Id + "|idx"));
            var all = nonce.Concat(tag).Concat(ct).ToArray();
            Directory.CreateDirectory(Meta.Dir);
            var tmp = IndexPath + ".tmp";
            File.WriteAllBytes(tmp, all);
            if (File.Exists(IndexPath)) File.Copy(IndexPath, IndexPath + ".bak", true);
            File.Move(tmp, IndexPath, true);
        }
    }

    // ---------- pliki ----------
    static byte[] Nonce(byte[] prefix, uint i)
    {
        var n = new byte[12]; Array.Copy(prefix, n, 8);
        n[8] = (byte)(i >> 24); n[9] = (byte)(i >> 16); n[10] = (byte)(i >> 8); n[11] = (byte)i;
        return n;
    }

    byte[] Aad(VaultEntry e, bool last) => Encoding.UTF8.GetBytes(e.Id + (last ? "|L" : "|C"));

    void EncryptTo(Stream src, long size, VaultEntry e, string dest)
    {
        var prefix = RandomNumberGenerator.GetBytes(8);
        var tmp = dest + ".tmp";
        using (var o = File.Create(tmp))
        using (var g = new AesGcm(key, 16))
        {
            o.Write(prefix);
            var buf = new byte[Chunk]; uint i = 0; long left = size;
            do
            {
                int want = (int)Math.Min(Chunk, left), got = 0;
                while (got < want) { int r = src.Read(buf, got, want - got); if (r <= 0) throw new IOException("Plik zmienił rozmiar w trakcie kopiowania."); got += r; }
                left -= got;
                var ct = new byte[got]; var tag = new byte[16];
                g.Encrypt(Nonce(prefix, i++), buf.AsSpan(0, got), ct, tag, Aad(e, left == 0));
                o.Write(ct); o.Write(tag);
            } while (left > 0);
        }
        File.Move(tmp, dest, true);
    }

    public void DecryptTo(VaultEntry e, Stream dst)
    {
        using var f = File.OpenRead(BlobPath(e));
        var prefix = new byte[8];
        f.ReadExactly(prefix);
        using var g = new AesGcm(key, 16);
        long left = e.Size; uint i = 0;
        var ct = new byte[Chunk]; var tag = new byte[16]; var pt = new byte[Chunk];
        do
        {
            int n = (int)Math.Min(Chunk, left);
            f.ReadExactly(ct, 0, n); f.ReadExactly(tag, 0, 16);
            left -= n;
            g.Decrypt(Nonce(prefix, i++), ct.AsSpan(0, n), tag, pt.AsSpan(0, n), Aad(e, left == 0));
            dst.Write(pt, 0, n);
        } while (left > 0);
    }

    // Dodaje plik do sejfu (nie usuwa oryginału). Zwraca wpis.
    public VaultEntry AddFile(string srcFile, string vaultPath)
    {
        vaultPath = Clean(vaultPath);
        var fi = new FileInfo(srcFile);
        var old = entries.FirstOrDefault(x => string.Equals(x.Path, vaultPath, StringComparison.OrdinalIgnoreCase));
        var e = new VaultEntry { Path = vaultPath };
        using (var s = new FileStream(srcFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            e.Size = s.Length; e.Mod = fi.LastWriteTime;
            EncryptTo(s, e.Size, e, BlobPath(e));
        }
        if (old != null) { entries.Remove(old); TryDelete(BlobPath(old)); }
        entries.Add(e);
        return e;
    }

    public VaultEntry AddBytes(string vaultPath, byte[] data)
    {
        var tmp = System.IO.Path.GetTempFileName();
        try { File.WriteAllBytes(tmp, data); return AddFile(tmp, vaultPath); } finally { Wipe(tmp); }
    }

    public static string Clean(string p) =>
        string.Join("/", p.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).Where(s => s != "." && s != "..").Select(s => DeskHost.Sanitize(s)));

    public void Remove(VaultEntry e) { entries.Remove(e); TryDelete(BlobPath(e)); }

    public void RemoveFolder(string folder)
    {
        folder = Clean(folder) + "/";
        foreach (var e in entries.Where(x => x.Path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)).ToList()) Remove(e);
    }

    public void Move(VaultEntry e, string newPath) { e.Path = Clean(newPath); }

    public void MoveFolder(string oldFolder, string newFolder)
    {
        oldFolder = Clean(oldFolder); newFolder = Clean(newFolder);
        foreach (var e in entries.Where(x => x.Path.StartsWith(oldFolder + "/", StringComparison.OrdinalIgnoreCase)))
            e.Path = newFolder + e.Path.Substring(oldFolder.Length);
    }

    // Wyciąga plik na dysk (do podanego pliku).
    public void ExportTo(VaultEntry e, string destFile)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(destFile));
        using var o = File.Create(destFile);
        DecryptTo(e, o);
        o.Close();
        try { File.SetLastWriteTime(destFile, e.Mod); } catch { }
    }

    // ---------- otwieranie w programach Windows (tymczasowa odszyfrowana kopia) ----------
    public string OpenTemp(VaultEntry e)
    {
        if (opened.TryGetValue(e.Id, out var ex) && File.Exists(ex.Temp)) return ex.Temp;
        var dir = System.IO.Path.Combine(TempRoot, Meta.Id.Substring(0, 8) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(dir);
        var file = System.IO.Path.Combine(dir, System.IO.Path.GetFileName(e.Path));
        ExportTo(e, file);
        var fi = new FileInfo(file);
        opened[e.Id] = (file, fi.LastWriteTimeUtc, fi.Length);
        return file;
    }

    // Zmiany zrobione w otwartych plikach wracają do sejfu. Zwraca liczbę zapisanych plików.
    public int SyncBack()
    {
        int n = 0;
        foreach (var kv in opened.ToList())
        {
            var e = entries.FirstOrDefault(x => x.Id == kv.Key);
            try
            {
                if (e == null || !File.Exists(kv.Value.Temp)) continue;
                var fi = new FileInfo(kv.Value.Temp);
                if (fi.LastWriteTimeUtc == kv.Value.Stamp && fi.Length == kv.Value.Len) continue;
                var ne = AddFile(kv.Value.Temp, e.Path);   // nowy wpis zastępuje stary
                opened.Remove(kv.Key);
                opened[ne.Id] = (kv.Value.Temp, fi.LastWriteTimeUtc, fi.Length);   // kopia nadal jest śledzona i zostanie wyczyszczona
                n++;
            }
            catch { }
        }
        if (n > 0) SaveIndex();
        return n;
    }

    // Czy któryś z otwartych plików jest jeszcze używany przez program (blokada pliku)?
    public bool AnyTempBusy()
    {
        foreach (var t in opened.Values)
        {
            try { if (!File.Exists(t.Temp)) continue; using var f = new FileStream(t.Temp, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { return true; }
            catch { }
        }
        return false;
    }

    public void Lock()
    {
        try { SyncBack(); } catch { }
        foreach (var t in opened.Values) { try { Wipe(t.Temp); var d = System.IO.Path.GetDirectoryName(t.Temp); if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { } }
        opened.Clear();
        if (key != null) CryptographicOperations.ZeroMemory(key);
        key = null; entries = new();
    }

    public void Dispose() => Lock();

    // Usunięcie całego sejfu (po sprawdzeniu hasła w oknie).
    public void DeleteForever()
    {
        var dir = Meta.Dir;
        Lock();
        try { Directory.Delete(dir, true); } catch { }
    }

    // ---------- sprzątanie ----------
    // Po awarii mogły zostać odszyfrowane kopie w katalogu tymczasowym: usuwamy je przy starcie.
    public static void CleanStaleTemp()
    {
        try
        {
            if (!Directory.Exists(TempRoot)) return;
            foreach (var f in Directory.EnumerateFiles(TempRoot, "*", SearchOption.AllDirectories)) Wipe(f);
            Directory.Delete(TempRoot, true);
        }
        catch { }
    }

    // Nadpisanie zerami przed skasowaniem (na dyskach SSD to ograniczona gwarancja, ale utrudnia odzysk).
    public static void Wipe(string file)
    {
        try
        {
            if (!File.Exists(file)) return;
            File.SetAttributes(file, FileAttributes.Normal);
            long len = new FileInfo(file).Length;
            using (var f = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                var z = new byte[64 * 1024];
                for (long w = 0; w < len; w += z.Length) f.Write(z, 0, (int)Math.Min(z.Length, len - w));
                f.Flush(true);
            }
            File.Delete(file);
        }
        catch { try { File.Delete(file); } catch { } }
    }

    static void TryDelete(string f) { try { File.Delete(f); } catch { } }
}
