using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MrPromptDeck;

// ---------------------------------------------------------------------------------------------
// Kopia zapasowa ustawień: plik .mrdeck (zwykły ZIP) z dock.json + journal.json. Same pliki z pulpitów NIE są w kopii
// (zostają na dysku, tam gdzie są), kopia przenosi listę pulpitów, odnośniki, środowiska, reguły i dziennik cofania.
// ---------------------------------------------------------------------------------------------
public static class Backup
{
    public const string Ext = ".mrdeck";
    static string DataFile(string n) => Path.Combine(Config.Dir, n);
    public static string BackupDir => Path.Combine(Config.Dir, "backups");

    public static void Export(string target)
    {
        var tmp = target + ".tmp";
        if (File.Exists(tmp)) File.Delete(tmp);
        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            foreach (var n in new[] { "dock.json", "journal.json" })
            {
                var f = DataFile(n);
                if (!File.Exists(f)) continue;
                var e = zip.CreateEntry(n, CompressionLevel.Optimal);
                using var o = e.Open();
                using var i = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                i.CopyTo(o);
            }
            var m = zip.CreateEntry("manifest.json");
            using var w = new StreamWriter(m.Open(), new UTF8Encoding(false));
            w.Write(JsonSerializer.Serialize(new { app = Brand.Product, version = Brand.Version, created = DateTime.Now.ToString("s") }));
        }
        File.Move(tmp, target, true);
    }

    // dzienna, automatyczna kopia (ostatnie 7), żeby nawet po awarii lub błędzie dało się wrócić do ustawień
    public static void AutoBackup()
    {
        try
        {
            Directory.CreateDirectory(BackupDir);
            var f = Path.Combine(BackupDir, "auto-" + DateTime.Now.ToString("yyyyMMdd") + Ext);
            if (!File.Exists(f) && File.Exists(DataFile("dock.json"))) Export(f);
            foreach (var old in Directory.GetFiles(BackupDir, "auto-*" + Ext).OrderByDescending(x => x).Skip(7)) { try { File.Delete(old); } catch { } }
        }
        catch { }
    }

    // Wczytuje kopię i podmienia ustawienia. Zwraca komunikat błędu albo null. Poprzednie ustawienia zawsze trafiają wcześniej do kopii "before-import".
    public static string Import(string source)
    {
        try
        {
            string dockJson, journalJson = null;
            using (var zip = ZipFile.OpenRead(source))
            {
                var d = zip.GetEntry("dock.json");
                if (d == null) return "To nie jest kopia MrPrompt Deck (brak pliku ustawień).";
                using (var r = new StreamReader(d.Open())) dockJson = r.ReadToEnd();
                var j = zip.GetEntry("journal.json");
                if (j != null) using (var r = new StreamReader(j.Open())) journalJson = r.ReadToEnd();
            }
            var cfg = JsonSerializer.Deserialize<Config>(dockJson, Config.Opt);
            if (cfg == null || cfg.Items == null) return "Plik kopii jest uszkodzony.";
            if (journalJson != null) JsonSerializer.Deserialize<List<JournalEntry>>(journalJson, Config.Opt); // tylko sprawdzenie

            // zabezpieczenie: obecny stan zapisujemy, zanim cokolwiek podmienimy
            Directory.CreateDirectory(BackupDir);
            if (File.Exists(DataFile("dock.json")))
                Export(Path.Combine(BackupDir, "before-import-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + Ext));

            // kopia z innego komputera: foldery na nieistniejących dyskach przenosimy pod folder główny pulpitów tutaj
            string defRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pulpity");
            if (!RootExists(cfg.DesksRoot)) cfg.DesksRoot = defRoot;
            foreach (var d in cfg.Desks)
            {
                if (!RootExists(d.Folder)) d.Folder = Path.Combine(cfg.DesksRoot, DeskHost.Sanitize(d.Name));
                try { Directory.CreateDirectory(d.Folder); } catch { }
            }
            Directory.CreateDirectory(Config.Dir);
            var t1 = DataFile("dock.json.tmp");
            File.WriteAllText(t1, JsonSerializer.Serialize(cfg, Config.Opt));
            File.Move(t1, DataFile("dock.json"), true);
            if (journalJson != null)
            {
                var t2 = DataFile("journal.json.tmp");
                File.WriteAllText(t2, journalJson);
                File.Move(t2, DataFile("journal.json"), true);
            }
            return null;
        }
        catch (InvalidDataException) { return "Wybrany plik nie jest poprawną kopią (to nie ZIP)."; }
        catch (JsonException) { return "Plik kopii jest uszkodzony."; }
        catch (Exception ex) { return ex.Message; }
    }

    static bool RootExists(string p)
    {
        try { var r = Path.GetPathRoot(p); return !string.IsNullOrEmpty(r) && Directory.Exists(r); } catch { return false; }
    }
}

// ---------------------------------------------------------------------------------------------
// Komunikacja między egzemplarzami programu: menu Eksploratora, instalator (zamknięcie), skrót do wyszukiwarki.
// ---------------------------------------------------------------------------------------------
public static class Ipc
{
    static string PipeName => "MrPromptDeck.Ipc." + Environment.UserName;

    public static bool Send(string line)
    {
        try
        {
            using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            c.Connect(2500);
            var b = Encoding.UTF8.GetBytes(line.Replace("\n", " ") + "\n");
            c.Write(b, 0, b.Length); c.Flush();
            return true;
        }
        catch { return false; }
    }

    public static void StartServer(Action<string> onMessage)
    {
        var th = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var s = new NamedPipeServerStream(PipeName, PipeDirection.In, 4, PipeTransmissionMode.Byte);
                    s.WaitForConnection();
                    using var r = new StreamReader(s, Encoding.UTF8);
                    string line;
                    while ((line = r.ReadLine()) != null) if (line.Length > 0) onMessage(line);
                }
                catch { Thread.Sleep(500); }
            }
        }) { IsBackground = true, Name = "MrPromptDeck.Ipc" };
        th.Start();
    }
}

// ---------------------------------------------------------------------------------------------
// Pozycja „Przenieś na pulpit MrPrompt Deck…” w menu prawego przycisku Eksploratora (tylko dla bieżącego użytkownika, HKCU).
// ---------------------------------------------------------------------------------------------
public static class ShellMenu
{
    const string Key = @"Software\Classes\AllFilesystemObjects\shell\MrPromptDeck";

    public static void Set(bool on)
    {
        try
        {
            if (!on) { Registry.CurrentUser.DeleteSubKeyTree(Key, false); return; }
            var exe = Environment.ProcessPath;
            using var k = Registry.CurrentUser.CreateSubKey(Key);
            k.SetValue("", "Przenieś na pulpit MrPrompt Deck…");
            k.SetValue("Icon", "\"" + exe + "\"");
            k.SetValue("MultiSelectModel", "Player");
            using var c = k.CreateSubKey("command");
            c.SetValue("", "\"" + exe + "\" --move \"%1\"");
        }
        catch { }
    }
}

// ---------------------------------------------------------------------------------------------
// Środowisko pracy pulpitu: uruchamia zapisaną listę programów, folderów, plików i adresów jednym kliknięciem.
// ---------------------------------------------------------------------------------------------
public static class Workspace
{
    public static async Task RunAsync(DeskHost host, Desk d, IWin32Window owner)
    {
        if (d.LaunchOpenDesk) host.OpenDesk(d);
        var errs = new List<string>();
        foreach (var l in d.Launch.ToList())
        {
            try
            {
                var path = Environment.ExpandEnvironmentVariables(l.Path ?? "");
                bool url = path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
                if (!url && !File.Exists(path) && !Directory.Exists(path)) { errs.Add((string.IsNullOrEmpty(l.Name) ? path : l.Name) + ": nie znaleziono"); continue; }
                if (!url && Directory.Exists(path))
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
                else
                {
                    var psi = new ProcessStartInfo(path) { UseShellExecute = true, Arguments = l.Args ?? "" };
                    var dir = url ? null : Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) psi.WorkingDirectory = dir;
                    Process.Start(psi);
                }
            }
            catch (Exception ex) { errs.Add((string.IsNullOrEmpty(l.Name) ? l.Path : l.Name) + ": " + ex.Message); }
            await Task.Delay(350);
        }
        if (errs.Count > 0)
            MessageBox.Show(owner, "Nie wszystko udało się uruchomić:\n\n• " + string.Join("\n• ", errs.Take(8)), Brand.Product, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}

// ---------------------------------------------------------------------------------------------
// Automatyczne sprzątanie pulpitu Windows według reguł. Pliki są PRZENOSZONE (z dziennikiem, można cofnąć),
// dopiero gdy poleżą określony czas i nie są używane. Nic nie jest kasowane.
// ---------------------------------------------------------------------------------------------
public class AutoCleaner
{
    readonly DeskHost host;
    readonly Action<string> notify;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 45_000 };
    bool busy;

    public AutoCleaner(DeskHost h, Action<string> notify)
    {
        host = h; this.notify = notify;
        timer.Tick += async (_, _) => { if (host.Cfg.AutoClean) await RunAsync(false, false); };
        timer.Start();
    }

    public void Stop() { timer.Stop(); timer.Dispose(); }

    static readonly string[] Partial = { ".crdownload", ".part", ".partial", ".tmp", ".download", ".mrdeck-part", ".opdownload" };

    public static HashSet<string> ParseExts(string s) =>
        new((s ?? "").Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().TrimStart('*', '.').ToLowerInvariant()).Where(x => x.Length > 0));

    // co i dokąd przenieść teraz (bez ruszania czegokolwiek)
    public List<(string path, Desk desk)> Plan(bool ignoreAge)
    {
        var cfg = host.Cfg;
        var res = new List<(string, Desk)>();
        var rules = cfg.Rules.Select(r => (exts: ParseExts(r.Exts), desk: host.Find(r.DeskId))).Where(r => r.desk != null && r.exts.Count > 0).ToList();
        var def = host.Find(cfg.AutoDefaultDeskId);
        var minAge = TimeSpan.FromMinutes(Math.Max(1, cfg.AutoMinAgeMin));
        var now = DateTime.Now;
        try
        {
            foreach (var fi in new DirectoryInfo(DeskHost.WinDesktop).EnumerateFileSystemInfos())
            {
                if (fi.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || fi.Name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)) continue;
                if ((fi.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                bool dir = fi is DirectoryInfo;
                var ext = dir ? "folder" : fi.Extension.TrimStart('.').ToLowerInvariant();
                if (!dir && Partial.Contains("." + ext)) continue;
                if (!cfg.AutoShortcuts && (ext == "lnk" || ext == "url")) continue;
                if (!ignoreAge)
                {
                    var newest = fi.CreationTime > fi.LastWriteTime ? fi.CreationTime : fi.LastWriteTime;
                    if (now - newest < minAge) continue;
                }
                if (!dir && InUse(fi.FullName)) continue;
                var desk = rules.FirstOrDefault(r => r.exts.Contains(ext)).desk ?? def;
                if (desk != null) res.Add((fi.FullName, desk));
            }
        }
        catch { }
        return res;
    }

    static bool InUse(string f)
    {
        try { using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None); return false; }
        catch { return true; }
    }

    // zwraca liczbę przeniesionych elementów
    public async Task<int> RunAsync(bool ignoreAge, bool loud)
    {
        if (busy) return 0;
        busy = true;
        int moved = 0; var names = new List<string>();
        try
        {
            var plan = await Task.Run(() => Plan(ignoreAge));
            foreach (var g in plan.GroupBy(p => p.desk))
            {
                host.EnsureFolder(g.Key);
                var rs = await host.MoveAsync(g.Select(x => x.path), g.Key, g.Key.Folder, null);
                int n = rs.Count(r => r.Status == MoveStatus.Moved);
                if (n > 0) { moved += n; names.Add($"{g.Key.Name} ({n})"); }
            }
            if (moved > 0) notify($"Automatyczne sprzątanie: przeniesiono {moved} → {string.Join(", ", names)}. Cofniesz to w oknie pulpitu.");
            else if (loud) notify("Na pulpicie Windows nie ma nic do posprzątania według reguł.");
        }
        catch { }
        finally { busy = false; }
        return moved;
    }
}
