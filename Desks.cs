using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MrPromptDeck;

// Zapis każdej operacji przeniesienia: skąd i dokąd poszedł plik. Dzięki temu można go cofnąć.
public class JournalEntry
{
    public string Id = Guid.NewGuid().ToString("N");
    public string Batch = "";
    public DateTime Time = DateTime.Now;
    public string DeskId = "", DeskName = "";
    public string From = "", To = "";
    public bool Undone;
}

public static class Journal
{
    static readonly object L = new();
    static List<JournalEntry> list;
    static readonly JsonSerializerOptions Opt = new() { IncludeFields = true, WriteIndented = true };
    static string FilePath => Path.Combine(Config.Dir, "journal.json");

    static List<JournalEntry> Data()
    {
        if (list != null) return list;
        try { if (File.Exists(FilePath)) list = JsonSerializer.Deserialize<List<JournalEntry>>(File.ReadAllText(FilePath), Opt); } catch { }
        return list ??= new List<JournalEntry>();
    }

    static void Save()
    {
        try
        {
            if (list.Count > 3000) list.RemoveRange(0, list.Count - 3000);
            Directory.CreateDirectory(Config.Dir);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(list, Opt));
            File.Move(tmp, FilePath, true);
        }
        catch { }
    }

    public static void Add(IEnumerable<JournalEntry> e) { lock (L) { Data().AddRange(e); Save(); } }

    public static JournalEntry FindActive(string currentPath)
    {
        lock (L)
        {
            for (int i = Data().Count - 1; i >= 0; i--)
                if (!list[i].Undone && string.Equals(list[i].To, currentPath, StringComparison.OrdinalIgnoreCase)) return list[i];
        }
        return null;
    }

    public static void MarkUndone(IEnumerable<JournalEntry> e) { lock (L) { foreach (var x in e) x.Undone = true; Data(); Save(); } }

    public static void UpdateTo(string oldPath, string newPath)
    {
        lock (L)
        {
            bool ch = false;
            foreach (var e in Data())
                if (!e.Undone && string.Equals(e.To, oldPath, StringComparison.OrdinalIgnoreCase)) { e.To = newPath; ch = true; }
            if (ch) Save();
        }
    }

    public static void ReplacePrefix(string oldDir, string newDir)
    {
        lock (L)
        {
            bool ch = false;
            foreach (var e in Data())
                if (e.To.StartsWith(oldDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                { e.To = newDir.TrimEnd('\\') + e.To.Substring(oldDir.TrimEnd('\\').Length); ch = true; }
            if (ch) Save();
        }
    }

    // ostatnia nieodwołana operacja (wszystkie jej pliki) dla danego pulpitu
    public static List<JournalEntry> LastBatch(string deskId)
    {
        lock (L)
        {
            var d = Data();
            for (int i = d.Count - 1; i >= 0; i--)
            {
                if (d[i].Undone || d[i].DeskId != deskId) continue;
                var b = d[i].Batch;
                return d.Where(x => x.Batch == b && x.DeskId == deskId && !x.Undone).ToList();
            }
        }
        return new List<JournalEntry>();
    }
}

// Wspólna logika pulpitów: tworzenie, otwieranie okien, przenoszenie z dziennikiem, cofanie, usuwanie.
public class DeskHost
{
    public readonly Config Cfg;
    readonly SynchronizationContext ui;
    readonly Dictionary<string, DeskWindow> windows = new();
    readonly SemaphoreSlim gate = new(1, 1);
    public event Action Changed;

    public DeskHost(Config cfg) { Cfg = cfg; ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext(); }

    public List<Desk> Desks => Cfg.Desks;
    public Desk Find(string id) => Cfg.Desks.FirstOrDefault(d => d.Id == id);
    public static string DesktopOverride;   // tylko dla testów
    public static string WinDesktop => DesktopOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    public IEnumerable<string> Protected()
    {
        yield return Cfg.DesksRoot;
        foreach (var d in Cfg.Desks) yield return d.Folder;
        yield return AppContext.BaseDirectory;
        yield return Config.Dir;
    }

    public void RaiseChanged() => ui.Post(_ => Changed?.Invoke(), null);

    // ---------- pulpity ----------
    public static string Sanitize(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var s = new string(name.Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return string.IsNullOrWhiteSpace(s) ? "Pulpit" : s;
    }

    public Desk CreateDesk(string name)
    {
        name = string.IsNullOrWhiteSpace(name) ? "Pulpit " + (Cfg.Desks.Count + 1) : name.Trim();
        Directory.CreateDirectory(Cfg.DesksRoot);
        var folder = FileMover.UniquePath(Cfg.DesksRoot, Sanitize(name), true);
        Directory.CreateDirectory(folder);
        var d = new Desk { Name = name, Folder = folder };
        Cfg.Desks.Add(d);
        Cfg.Save(); RaiseChanged();
        return d;
    }

    public string EnsureFolder(Desk d)
    {
        try { Directory.CreateDirectory(d.Folder); } catch { }
        return d.Folder;
    }

    public void Rename(Desk d, string newName)
    {
        newName = newName.Trim();
        if (newName.Length == 0 || newName == d.Name) return;
        CloseWindow(d);
        var target = Path.Combine(Cfg.DesksRoot, Sanitize(newName));
        var parent = Path.GetDirectoryName(d.Folder.TrimEnd('\\'));
        if (Directory.Exists(d.Folder) && string.Equals(parent, FileMover.Norm(Cfg.DesksRoot), StringComparison.OrdinalIgnoreCase)
            && !Directory.Exists(target) && !File.Exists(target))
        {
            try
            {
                var old = d.Folder;
                Directory.Move(d.Folder, target);
                d.Folder = target;
                // dziennik wskazuje stare ścieżki: poprawiamy
                Journal.ReplacePrefix(old, target);
            }
            catch { }
        }
        d.Name = newName;
        Cfg.Save(); RaiseChanged();
    }

    public void CloseWindow(Desk d)
    {
        if (windows.TryGetValue(d.Id, out var w) && !w.IsDisposed) w.Close();
        windows.Remove(d.Id);
    }

    public void OpenDesk(Desk d)
    {
        EnsureFolder(d);
        if (windows.TryGetValue(d.Id, out var w) && !w.IsDisposed)
        {
            if (w.WindowState == FormWindowState.Minimized) w.WindowState = FormWindowState.Normal;
            w.Activate(); w.BringToFront();
            return;
        }
        w = new DeskWindow(this, d);
        windows[d.Id] = w;
        w.FormClosed += (_, _) => windows.Remove(d.Id);
        w.Show();
        w.Activate();
    }

    public int CountItems(Desk d)
    {
        int n = d.Links.Count;
        try { n += Directory.Exists(d.Folder) ? Directory.EnumerateFileSystemEntries(d.Folder).Count(p => !Path.GetFileName(p).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) : 0; } catch { }
        return n;
    }

    // ---------- odnośniki ----------
    public void AddLink(Desk d, string path)
    {
        string full;
        try { full = FileMover.Norm(path); } catch { return; }
        if (d.Links.Any(l => string.Equals(l.Path, full, StringComparison.OrdinalIgnoreCase))) return;
        bool dir = Directory.Exists(full);
        long size = -1;
        if (!dir) { try { size = new FileInfo(full).Length; } catch { } }
        d.Links.Add(new LinkRef { Path = full, Name = Path.GetFileName(full), Size = size, IsDir = dir });
    }

    public void RemoveLink(Desk d, string path) =>
        d.Links.RemoveAll(l => string.Equals(l.Path, path, StringComparison.OrdinalIgnoreCase));

    // ---------- przenoszenie ----------
    public static string Report(IEnumerable<MoveResult> rs, out int moved)
    {
        var all = rs.ToList();
        moved = all.Count(r => r.Status == MoveStatus.Moved);
        var sb = new StringBuilder();
        foreach (var r in all.Where(r => (r.Status != MoveStatus.Moved && !r.Silent) || r.Warning).Take(8))
            sb.AppendLine("• " + Path.GetFileName(r.Source.TrimEnd('\\')) + ": " + r.Message);
        int more = all.Count(r => (r.Status != MoveStatus.Moved && !r.Silent) || r.Warning) - 8;
        if (more > 0) sb.AppendLine($"… i jeszcze {more}.");
        return sb.ToString();
    }

    public async Task<List<MoveResult>> MoveAsync(IEnumerable<string> paths, Desk desk, string destDir, Action<string> status)
    {
        var src = paths.ToList();
        var protect = Protected().ToList();
        await gate.WaitAsync();
        try
        {
            var batch = Guid.NewGuid().ToString("N");
            var results = await Task.Run(() =>
            {
                var res = new List<MoveResult>();
                var entries = new List<JournalEntry>();
                int i = 0;
                foreach (var p in src)
                {
                    i++;
                    var prev = Journal.FindActive(p);
                    var r = FileMover.MoveInto(p, destDir, protect, n => ui.Post(_ => status?.Invoke($"Przenoszę ({i}/{src.Count}): {n}"), null));
                    res.Add(r);
                    if (r.Status == MoveStatus.Moved)
                    {
                        // jeśli plik był już wcześniej na jakimś pulpicie, zachowujemy jego pierwotne miejsce
                        entries.Add(new JournalEntry
                        {
                            Batch = batch, DeskId = desk.Id, DeskName = desk.Name,
                            From = prev != null ? prev.From : p, To = r.Target
                        });
                        if (prev != null) Journal.MarkUndone(new[] { prev });
                    }
                }
                if (entries.Count > 0) Journal.Add(entries);
                return res;
            });
            Changed?.Invoke();
            return results;
        }
        finally { gate.Release(); }
    }

    // Przywraca elementy (ich aktualne ścieżki) na pierwotne miejsce z dziennika, a gdy go nie ma, na pulpit Windows.
    public async Task<List<MoveResult>> RestoreAsync(IEnumerable<string> currentPaths, Action<string> status)
    {
        var src = currentPaths.ToList();
        var protect = Protected().ToList();
        await gate.WaitAsync();
        try
        {
            var results = await Task.Run(() =>
            {
                var res = new List<MoveResult>();
                int i = 0;
                foreach (var p in src)
                {
                    i++;
                    var e = Journal.FindActive(p);
                    string dest = WinDesktop;
                    if (e != null)
                    {
                        var dir = Path.GetDirectoryName(e.From);
                        if (!string.IsNullOrEmpty(dir)) { try { Directory.CreateDirectory(dir); dest = dir; } catch { } }
                    }
                    var r = FileMover.MoveInto(p, dest, protect, n => ui.Post(_ => status?.Invoke($"Przywracam ({i}/{src.Count}): {n}"), null));
                    res.Add(r);
                    if (r.Status == MoveStatus.Moved && e != null) Journal.MarkUndone(new[] { e });
                }
                return res;
            });
            Changed?.Invoke();
            return results;
        }
        finally { gate.Release(); }
    }

    // ---------- upuszczenie na okno pulpitu ----------
    public record DropItem(string Path, bool IsLink, string FromDeskId);

    public static List<DropItem> ParseDrop(IDataObject data)
    {
        var items = new List<DropItem>();
        if (data.GetData("MrPromptDeck.Items") is string own)
        {
            foreach (var line in own.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = line.Split('|', 3);
                if (p.Length == 3) items.Add(new DropItem(p[2], p[0] == "L", p[1]));
            }
        }
        else if (data.GetData(DataFormats.FileDrop) is string[] files)
            items.AddRange(files.Select(f => new DropItem(f, false, "")));
        return items;
    }

    public async Task HandleDropAsync(Desk desk, string destDir, List<DropItem> items, bool linkMode, Action<string> status, IWin32Window owner)
    {
        var phys = items.Where(i => !i.IsLink).Select(i => i.Path).ToList();
        int links = 0;
        foreach (var l in items.Where(i => i.IsLink))
        {
            var from = Find(l.FromDeskId);
            if (from == desk) continue;
            var lr = from?.Links.FirstOrDefault(x => string.Equals(x.Path, l.Path, StringComparison.OrdinalIgnoreCase));
            if (lr != null) { from.Links.Remove(lr); if (!desk.Links.Any(x => string.Equals(x.Path, lr.Path, StringComparison.OrdinalIgnoreCase))) desk.Links.Add(lr); links++; }
        }
        if (linkMode)
        {
            foreach (var p in phys)
            {
                if (FileMover.Norm(p).StartsWith(FileMover.Norm(Cfg.DesksRoot).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) continue; // plik już leży na pulpicie
                AddLink(desk, p); links++;
            }
            phys.Clear();
        }
        if (links > 0) { Cfg.Save(); status?.Invoke(links == 1 ? "Dodano odnośnik." : $"Dodano odnośniki: {links}."); Changed?.Invoke(); }
        if (phys.Count == 0) return;

        var rs = await MoveAsync(phys, desk, destDir, status);
        var rep = Report(rs, out int moved);
        status?.Invoke(moved > 0 ? $"Przeniesiono: {moved}. Cofniesz to przyciskiem „Cofnij”." : "Nic nie przeniesiono.");
        if (rep.Length > 0) MessageBox.Show(owner, rep, "MrPrompt Deck", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // ---------- usuwanie pulpitu (nigdy nie kasuje plików użytkownika) ----------
    public async Task<bool> RemoveDeskAsync(Desk d, IWin32Window owner)
    {
        CloseWindow(d);
        int n = CountItems(d);
        if (n == 0)
        {
            if (MessageBox.Show(owner, $"Usunąć pusty pulpit „{d.Name}”?", "MrPrompt Deck", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
            try { if (Directory.Exists(d.Folder)) Directory.Delete(d.Folder, false); } catch { }
            Cfg.Desks.Remove(d); Cfg.Save(); RaiseChanged();
            return true;
        }
        var ans = MessageBox.Show(owner,
            $"Pulpit „{d.Name}” zawiera elementy ({n}).\n\n" +
            "TAK  – przywróć pliki na ich pierwotne miejsca (lub na pulpit Windows) i usuń pulpit,\n" +
            "NIE  – tylko usuń pulpit z listy; pliki zostają na dysku w folderze:\n" + d.Folder + "\n" +
            "ANULUJ – nic nie rób.\n\nŻaden plik nie zostanie skasowany.",
            "MrPrompt Deck", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (ans == DialogResult.Cancel) return false;
        if (ans == DialogResult.No) { Cfg.Desks.Remove(d); Cfg.Save(); RaiseChanged(); return true; }

        var paths = Directory.Exists(d.Folder) ? Directory.EnumerateFileSystemEntries(d.Folder).ToList() : new List<string>();
        var rs = await RestoreAsync(paths, null);
        var rep = Report(rs, out _);
        bool failed = rs.Any(r => r.Status != MoveStatus.Moved && !r.Silent);
        if (!failed)
        {
            try { if (Directory.Exists(d.Folder) && !Directory.EnumerateFileSystemEntries(d.Folder).Any()) Directory.Delete(d.Folder, false); } catch { }
            Cfg.Desks.Remove(d); Cfg.Save(); RaiseChanged();
            return true;
        }
        MessageBox.Show(owner, "Nie wszystkie elementy udało się przywrócić, więc pulpit zostaje:\n\n" + rep, "MrPrompt Deck", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }
}
