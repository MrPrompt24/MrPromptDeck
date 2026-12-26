using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MrPromptDeck;

// Zarządzanie otwartymi sejfami: jedno okno na sejf, blokada przy zamknięciu programu i przy blokadzie Windows.
static class VaultHost
{
    static readonly Dictionary<string, VaultWindow> windows = new();
    static bool hooked;

    static void Hook()
    {
        if (hooked) return; hooked = true;
        SystemEvents.SessionSwitch += (_, e) =>
        {
            if (e.Reason != SessionSwitchReason.SessionLock) return;
            foreach (var w in windows.Values.ToList()) { try { w.BeginInvoke(new Action(w.ForceLock)); } catch { } }
        };
    }

    public static void Open(VaultMeta m, IWin32Window owner)
    {
        Hook();
        if (windows.TryGetValue(m.Id, out var ex) && !ex.IsDisposed) { ex.Activate(); return; }
        var v = VaultDialogs.Unlock(owner, m);
        if (v == null) return;
        var w = new VaultWindow(v);
        windows[m.Id] = w;
        w.FormClosed += (_, _) => windows.Remove(m.Id);
        w.Show(); w.Activate();
    }

    public static bool IsOpen(string id) => windows.TryGetValue(id, out var w) && !w.IsDisposed;

    // zamykanie programu: sejfy zostają zablokowane, a odszyfrowane kopie usunięte
    public static void LockAll() { foreach (var w in windows.Values.ToList()) { try { w.ForceLock(); } catch { } } }

    public static void CreateNew(IWin32Window owner)
    {
        Hook();
        var v = VaultDialogs.Create(owner);
        if (v == null) return;
        var m = v.Meta; v.Lock();
        Open(m, owner);
    }
}

static class VaultDialogs
{
    static int fails;

    sealed class SecretForm : Form
    {
        public new readonly TextBox Name = new();
        public readonly TextBox S1 = new() { UseSystemPasswordChar = true }, S2 = new() { UseSystemPasswordChar = true }, Old = new() { UseSystemPasswordChar = true };
        public readonly RadioButton Pin = new() { Text = "PIN (same cyfry)" }, Pass = new() { Text = "Hasło", Checked = true };
        public readonly Button Ok = new() { Text = "OK", DialogResult = DialogResult.None };
        readonly Label hint = new() { ForeColor = Color.DimGray };
        public Func<string, string, string, string, string> Check;   // (name, mode, s1, s2) -> komunikat błędu lub null

        public SecretForm(string title, bool askName, bool askOld, bool askNew, string intro, string def = "")
        {
            Text = title; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent; TopMost = true; Font = new Font("Segoe UI", 9.5f); Icon = Brand.AppIcon();
            int y = 12;
            var il = new Label { Text = intro, Left = 14, Top = y, Width = 400, Height = 52 }; Controls.Add(il); y += 58;
            if (askName) { Controls.Add(new Label { Text = "Nazwa sejfu:", Left = 14, Top = y, Width = 400 }); Name.Left = 14; Name.Top = y + 22; Name.Width = 400; Name.Text = def; Controls.Add(Name); y += 54; }
            if (askNew)
            {
                Pin.Left = 14; Pin.Top = y; Pin.Width = 180; Pass.Left = 200; Pass.Top = y; Pass.Width = 200; Controls.Add(Pin); Controls.Add(Pass); y += 30;
            }
            if (askOld) { Controls.Add(new Label { Text = "Obecny PIN lub hasło:", Left = 14, Top = y, Width = 400 }); Old.Left = 14; Old.Top = y + 22; Old.Width = 400; Controls.Add(Old); y += 54; }
            Controls.Add(new Label { Text = askNew ? "Nowy PIN / hasło:" : "PIN lub hasło:", Left = 14, Top = y, Width = 400 });
            S1.Left = 14; S1.Top = y + 22; S1.Width = 400; Controls.Add(S1); y += 54;
            if (askNew) { Controls.Add(new Label { Text = "Powtórz:", Left = 14, Top = y, Width = 400 }); S2.Left = 14; S2.Top = y + 22; S2.Width = 400; Controls.Add(S2); y += 54; }
            if (askNew)
            {
                hint.Text = "Uwaga: nie ma odzyskiwania. Jeśli zapomnisz PIN-u lub hasła, plików w sejfie nie da się odczytać (nawet przez autora programu). PIN krótszy niż 6 cyfr jest łatwiejszy do złamania, więc dla ważnych plików wybierz hasło.";
                hint.Left = 14; hint.Top = y; hint.Width = 400; hint.Height = 78; Controls.Add(hint); y += 84;
            }
            Ok.Left = 238; Ok.Top = y; Ok.Width = 84; Ok.Height = 30;
            var cancel = new Button { Text = "Anuluj", Left = 330, Top = y, Width = 84, Height = 30, DialogResult = DialogResult.Cancel };
            Controls.Add(Ok); Controls.Add(cancel); AcceptButton = Ok; CancelButton = cancel;
            ClientSize = new Size(428, y + 44);
            Ok.Click += (_, _) =>
            {
                var err = Check?.Invoke(Name.Text, Pin.Checked ? "pin" : "pass", S1.Text, S2.Text);
                if (err != null) { MessageBox.Show(this, err, Brand.Product, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                DialogResult = DialogResult.OK;
            };
            Shown += (_, _) => (askName ? Name : askOld ? Old : S1).Focus();
        }
    }

    public static string CheckNew(string mode, string s1, string s2)
    {
        if (s1 != s2) return "Wpisane wartości nie są takie same.";
        if (mode == "pin")
        {
            if (s1.Length < 4 || !s1.All(char.IsDigit)) return "PIN musi mieć co najmniej 4 cyfry i składać się tylko z cyfr.";
        }
        else if (s1.Length < 6) return "Hasło musi mieć co najmniej 6 znaków.";
        return null;
    }

    public static Vault Create(IWin32Window owner)
    {
        using var f = new SecretForm("Nowy sejf", true, false, true, "Sejf to pulpit, którego pliki są zaszyfrowane. Nie da się ich zobaczyć w Eksploratorze ani na dysku, tylko w tym programie po podaniu PIN-u lub hasła.");
        f.Check = (n, mode, a, b) => string.IsNullOrWhiteSpace(n) ? "Podaj nazwę sejfu." : CheckNew(mode, a, b);
        if (f.ShowDialog(owner) != DialogResult.OK) return null;
        try { return Vault.Create(f.Name.Text, f.Pin.Checked ? "pin" : "pass", f.S1.Text); }
        catch (Exception ex) { MessageBox.Show(owner, "Nie udało się utworzyć sejfu: " + ex.Message, Brand.Product); return null; }
    }

    // Pyta o PIN/hasło i otwiera sejf. Po błędnych próbach wymusza coraz dłuższą przerwę.
    public static Vault Unlock(IWin32Window owner, VaultMeta m, string title = null)
    {
        while (true)
        {
            using var f = new SecretForm(title ?? "Sejf „" + m.Name + "”", false, false, false, m.Mode == "pin" ? "Podaj PIN, aby otworzyć sejf „" + m.Name + "”." : "Podaj hasło, aby otworzyć sejf „" + m.Name + "”.");
            f.Check = (_, _, a, _) => a.Length == 0 ? "Wpisz PIN lub hasło." : null;
            if (f.ShowDialog(owner) != DialogResult.OK) return null;
            try
            {
                var v = Vault.Open(m, f.S1.Text);
                fails = 0; return v;
            }
            catch (WrongSecretException)
            {
                fails++;
                int wait = Math.Min(30, (fails - 1) * 2);
                MessageBox.Show(owner, "Błędny PIN lub hasło." + (wait > 0 ? $"\n\nPoczekaj {wait} s przed kolejną próbą." : ""), Brand.Product, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                if (wait > 0) System.Threading.Thread.Sleep(wait * 1000);
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, "Nie udało się otworzyć sejfu: " + ex.Message, Brand.Product, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return null;
            }
        }
    }

    public static bool ChangeSecret(IWin32Window owner, Vault v)
    {
        using var f = new SecretForm("Zmień PIN lub hasło", false, true, true, "Pliki w sejfie nie są ponownie szyfrowane, więc zmiana jest natychmiastowa.");
        f.Pin.Checked = v.Meta.Mode == "pin"; f.Pass.Checked = v.Meta.Mode != "pin";
        f.Check = (_, mode, a, b) =>
        {
            try { using var t = Vault.Open(v.Meta, f.Old.Text); t.Lock(); } catch (WrongSecretException) { return "Obecny PIN lub hasło jest błędne."; } catch (Exception ex) { return ex.Message; }
            return CheckNew(mode, a, b);
        };
        if (f.ShowDialog(owner) != DialogResult.OK) return false;
        v.ChangeSecret(f.S1.Text, f.Pin.Checked ? "pin" : "pass");
        return true;
    }
}

// Okno jednego sejfu.
class VaultWindow : Form
{
    readonly Vault v;
    string cur = "";
    readonly BufferedListView lv = new();
    readonly ToolStrip tools = new();
    readonly StatusStrip bar = new();
    readonly ToolStripStatusLabel stLeft = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    readonly ToolStripLabel pathLbl = new() { ForeColor = Theme.Dim };
    readonly System.Windows.Forms.Timer idle = new() { Interval = 15000 };
    readonly ImageList imgL = new() { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(32, 32) };
    readonly ImageList imgS = new() { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(16, 16) };
    readonly Dictionary<string, int> iconIdx = new();
    DateTime lastAct = DateTime.Now;
    bool busy, locked;
    const int IdleMinutes = 15;

    sealed class Row { public string Name = "", Full = ""; public bool Dir; public VaultEntry E; }

    public VaultWindow(Vault vault)
    {
        v = vault;
        Text = "Sejf: " + v.Meta.Name + " – " + Brand.Product;
        Icon = Brand.AppIcon(); Font = new Font("Segoe UI", 9.5f);
        BackColor = Theme.Bg; ForeColor = Theme.Fg; MinimumSize = new Size(560, 380); Size = new Size(860, 560);
        StartPosition = FormStartPosition.CenterScreen; KeyPreview = true;

        tools.Renderer = Theme.Renderer(); tools.GripStyle = ToolStripGripStyle.Hidden; tools.BackColor = Theme.Panel; tools.Padding = new Padding(6, 4, 6, 4);
        ToolStripButton Btn(string t, Action a, string tip = null, bool right = false)
        {
            var b = new ToolStripButton(t) { ForeColor = Theme.Fg, ToolTipText = tip, Alignment = right ? ToolStripItemAlignment.Right : ToolStripItemAlignment.Left };
            b.Click += (_, _) => a(); return b;
        }
        tools.Items.AddRange(new ToolStripItem[]
        {
            Btn("↑ Wyżej", GoUp), new ToolStripSeparator(),
            Btn("Dodaj pliki…", AddFiles, "Szyfruje wybrane pliki i wkłada je do sejfu"),
            Btn("Dodaj folder…", AddFolder, "Szyfruje cały folder z zawartością"),
            Btn("Nowy folder", NewFolder), new ToolStripSeparator(),
            Btn("Otwórz", OpenSelected), Btn("Wyciągnij…", Extract, "Odszyfrowuje wybrane elementy do wskazanego folderu na dysku"),
            Btn("Zmień nazwę…", Rename), Btn("Usuń", DeleteSelected), new ToolStripSeparator(),
            Btn("Zmień PIN / hasło…", ChangeSecret), Btn("Nazwa sejfu…", RenameVault), BackupButton(), Btn("Usuń sejf…", DeleteVault), pathLbl,
            Btn("Zablokuj", () => Close(), "Zamyka sejf i usuwa odszyfrowane kopie", true),
        });
        pathLbl.ForeColor = Theme.Dim;

        lv.Dock = DockStyle.Fill; lv.BorderStyle = BorderStyle.None; lv.BackColor = Theme.Bg; lv.ForeColor = Theme.Fg;
        lv.View = View.Details; lv.FullRowSelect = true; lv.MultiSelect = true; lv.AllowDrop = true; lv.HideSelection = false;
        lv.Columns.Add("Nazwa", 420); lv.Columns.Add("Rozmiar", 100, HorizontalAlignment.Right); lv.Columns.Add("Zmieniono", 150);
        lv.LargeImageList = imgL; lv.SmallImageList = imgS;
        var cm = Theme.Menu();
        cm.Opening += (_, _) => BuildMenu(cm);
        lv.ContextMenuStrip = cm;
        lv.HandleCreated += (_, _) => Spacing();
        lv.ItemActivate += (_, _) => OpenSelected();
        lv.DragEnter += (_, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        lv.DragOver += (_, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        lv.DragDrop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) _ = ImportAsync(f); };
        lv.MouseMove += (_, _) => lastAct = DateTime.Now;
        lv.KeyDown += (_, e) => { lastAct = DateTime.Now; if (e.KeyCode == Keys.Delete) DeleteSelected(); else if (e.KeyCode == Keys.Back) GoUp(); };

        bar.Renderer = Theme.Renderer(); bar.BackColor = Theme.Panel; bar.ForeColor = Theme.Dim; stLeft.ForeColor = Theme.Dim;
        bar.Items.Add(stLeft);
        Controls.Add(lv); Controls.Add(tools); Controls.Add(bar);
        tools.Dock = DockStyle.Top; bar.Dock = DockStyle.Bottom; lv.BringToFront();

        idle.Tick += (_, _) => { if (!busy && (DateTime.Now - lastAct).TotalMinutes >= IdleMinutes) ForceLock(); };
        idle.Start();
        Activated += (_, _) => lastAct = DateTime.Now;
        if (v.Meta.IconPx is not (16 or 32 or 48 or 64)) v.Meta.IconPx = 32;
        imgL.ImageSize = new Size(v.Meta.IconPx, v.Meta.IconPx);
        lv.View = ViewOf();
        Reload();
        Status("Plików nie widać w Eksploratorze ani na dysku. Przeciągnij tu pliki, aby je zaszyfrować.");
    }

    void Status(string s) { if (!IsDisposed) stLeft.Text = s; }

    static string FmtSize(long n) => n < 1024 ? n + " B" : n < 1024 * 1024 ? (n / 1024.0).ToString("0.#") + " KB" : n < 1L << 30 ? (n / 1048576.0).ToString("0.#") + " MB" : (n / 1073741824.0).ToString("0.##") + " GB";

    void Reload()
    {
        var rows = new List<Row>();
        var prefix = cur.Length == 0 ? "" : cur + "/";
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in v.Entries)
        {
            if (!e.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var rest = e.Path.Substring(prefix.Length);
            int i = rest.IndexOf('/');
            if (i < 0) rows.Add(new Row { Name = rest, Full = e.Path, E = e });
            else if (dirs.Add(rest.Substring(0, i))) rows.Add(new Row { Name = rest.Substring(0, i), Full = prefix + rest.Substring(0, i), Dir = true });
        }
        // puste foldery zapamiętujemy jako wpisy-znaczniki ".folder"
        lv.BeginUpdate(); lv.Items.Clear();
        var ci = StringComparer.CurrentCultureIgnoreCase;
        var vis = rows.Where(r => r.Name != ".folder").ToList();
        string Ext(Row r) => Path.GetExtension(r.Name).ToLowerInvariant();
        var ord = vis.OrderByDescending(r => r.Dir);
        bool d = v.Meta.SortDesc;
        switch (v.Meta.SortBy)
        {
            case "type": ord = d ? ord.ThenByDescending(Ext, ci) : ord.ThenBy(Ext, ci); break;
            case "size": ord = d ? ord.ThenByDescending(r => r.E?.Size ?? -1) : ord.ThenBy(r => r.E?.Size ?? -1); break;
            case "date": ord = d ? ord.ThenByDescending(r => r.E?.Mod ?? DateTime.MinValue) : ord.ThenBy(r => r.E?.Mod ?? DateTime.MinValue); break;
            default: ord = d ? ord.ThenByDescending(r => r.Name, ci) : ord.ThenBy(r => r.Name, ci); break;
        }
        foreach (var r in ord.ThenBy(r => r.Name, ci))
        {
            var it = new ListViewItem(r.Name) { Tag = r, ImageIndex = IconFor(r) };
            it.SubItems.Add(r.Dir ? "" : FmtSize(r.E.Size)); it.SubItems.Add(r.Dir ? "" : r.E.Mod.ToString("yyyy-MM-dd HH:mm"));
            lv.Items.Add(it);
        }
        lv.EndUpdate();
        pathLbl.Text = "   /" + cur;
        int files = v.Entries.Count(e => e.Path.Split('/').Last() != ".folder");
        Text = "Sejf: " + v.Meta.Name + " (" + files + ") – " + Brand.Product;
    }

    View ViewOf() => v.Meta.View == "details" ? View.Details : v.Meta.IconPx <= 16 ? View.SmallIcon : View.LargeIcon;

    void Spacing()
    {
        int px = Math.Max(16, v.Meta.IconPx);
        int cx = px <= 16 ? 190 : 104 + (px - 32) * 2, cy = px <= 16 ? 26 : 92 + (px - 32) * 2;
        Native.SendMessage(lv.Handle, 0x1035, IntPtr.Zero, (IntPtr)((cy << 16) | cx));
    }

    int IconFor(Row r)
    {
        string key = r.Dir ? "dir" : Path.GetExtension(r.Name).ToLowerInvariant();
        if (iconIdx.TryGetValue(key, out var i)) return i;
        Bitmap big, small;
        if (r.Dir) { big = ShellIcon.Get("folder", true, true, false); small = ShellIcon.Get("folder", true, true, true); }
        else { big = ShellIcon.Get("x" + key, false, true, false); small = ShellIcon.Get("x" + key, false, true, true); }
        big ??= new Bitmap(32, 32); small ??= new Bitmap(16, 16);
        imgL.Images.Add(key, ViewMenu.Scale(big, imgL.ImageSize.Width)); imgS.Images.Add(key, small);
        return iconIdx[key] = imgL.Images.Count - 1;
    }

    void SetLayout(string view, int px)
    {
        v.Meta.View = view; v.Meta.IconPx = px; v.SavePrefs();
        if (imgL.ImageSize.Width != px) { lv.Items.Clear(); imgL.Images.Clear(); imgS.Images.Clear(); iconIdx.Clear(); imgL.ImageSize = new Size(px, px); }
        lv.View = ViewOf(); if (lv.IsHandleCreated) Spacing();
        Reload();
    }

    void SetSort(string by, bool desc) { v.Meta.SortBy = by; v.Meta.SortDesc = desc; v.SavePrefs(); Reload(); }

    void BuildMenu(ContextMenuStrip m)
    {
        m.Items.Clear();
        var sel = Sel();
        if (sel.Count > 0)
        {
            var open = m.Items.Add("Otwórz", null, (_, _) => OpenSelected());
            open.Font = new Font(open.Font, FontStyle.Bold);
            m.Items.Add("Wyciągnij…", null, (_, _) => Extract());
            if (sel.Count == 1) m.Items.Add("Zmień nazwę…", null, (_, _) => Rename());
            m.Items.Add("Usuń z sejfu\tDel", null, (_, _) => DeleteSelected());
            m.Items.Add("-");
        }
        m.Items.Add("Dodaj pliki…", null, (_, _) => AddFiles());
        m.Items.Add("Dodaj folder…", null, (_, _) => AddFolder());
        m.Items.Add("Nowy folder", null, (_, _) => NewFolder());
        m.Items.Add("-");
        ViewMenu.Add(m, v.Meta.View, v.Meta.IconPx, v.Meta.SortBy, v.Meta.SortDesc, SetLayout, SetSort);
    }

    List<Row> Sel() => lv.SelectedItems.Cast<ListViewItem>().Select(i => (Row)i.Tag).ToList();
    void GoUp() { if (cur.Length == 0) return; int i = cur.LastIndexOf('/'); cur = i < 0 ? "" : cur.Substring(0, i); Reload(); }

    IEnumerable<VaultEntry> Under(Row r) => r.Dir
        ? v.Entries.Where(e => e.Path.StartsWith(r.Full + "/", StringComparison.OrdinalIgnoreCase)).ToList()
        : new[] { r.E };

    void OpenSelected()
    {
        var s = Sel(); if (s.Count != 1) return;
        var r = s[0];
        if (r.Dir) { cur = r.Full; Reload(); return; }
        try
        {
            var tmp = v.OpenTemp(r.E);
            Process.Start(new ProcessStartInfo(tmp) { UseShellExecute = true });
            Status("Plik otwarty w programie. Zmiany wrócą do sejfu po jego zablokowaniu (zamknięciu okna).");
        }
        catch (Exception ex) { MessageBox.Show(this, "Nie udało się otworzyć pliku: " + ex.Message, Brand.Product); }
    }

    string Unique(string path)
    {
        if (!v.Entries.Any(e => string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase))) return path;
        var dir = path.Contains('/') ? path.Substring(0, path.LastIndexOf('/') + 1) : "";
        var name = Path.GetFileNameWithoutExtension(path); var ext = Path.GetExtension(path);
        for (int i = 2; ; i++)
        {
            var p = dir + name + " (" + i + ")" + ext;
            if (!v.Entries.Any(e => string.Equals(e.Path, p, StringComparison.OrdinalIgnoreCase))) return p;
        }
    }

    void AddFiles()
    {
        using var f = new OpenFileDialog { Multiselect = true, Title = "Wybierz pliki do sejfu" };
        if (f.ShowDialog(this) == DialogResult.OK) _ = ImportAsync(f.FileNames);
    }

    void AddFolder()
    {
        using var f = new FolderBrowserDialog { Description = "Wybierz folder do sejfu" };
        if (f.ShowDialog(this) == DialogResult.OK) _ = ImportAsync(new[] { f.SelectedPath });
    }

    void NewFolder()
    {
        var n = Ask.Text(this, "Nowy folder", "Nazwa folderu:", "Nowy folder");
        if (n == null) return;
        try
        {
            var path = (cur.Length == 0 ? "" : cur + "/") + Vault.Clean(n) + "/.folder";
            if (!v.Entries.Any(e => string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase))) { v.AddBytes(path, Array.Empty<byte>()); v.SaveIndex(); }
            Reload();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Brand.Product); }
    }

    async Task ImportAsync(string[] paths)
    {
        if (busy) return;
        var ans = MessageBox.Show(this,
            "Jak dodać wybrane elementy do sejfu?\n\nTAK  – PRZENIEŚ: po zaszyfrowaniu oryginały zostaną usunięte z dysku (tak pliki znikną z Eksploratora),\nNIE  – SKOPIUJ: oryginały zostają na swoim miejscu (będą nadal widoczne na dysku),\nANULUJ – nic nie rób.",
            Brand.Product, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (ans == DialogResult.Cancel) return;
        bool move = ans == DialogResult.Yes;
        busy = true; lv.Enabled = false; tools.Enabled = false;
        var fails = new List<string>(); int ok = 0;
        var prefix = cur.Length == 0 ? "" : cur + "/";
        try
        {
            var done = new List<string>();
            var dirs = new List<string>();
            await Task.Run(() =>
            {
                foreach (var p in paths)
                {
                    var files = new List<(string Src, string Rel)>();
                    if (Directory.Exists(p))
                    {
                        dirs.Add(p);
                        var root = Path.GetDirectoryName(p.TrimEnd('\\')) ?? "";
                        foreach (var fp in Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories)) files.Add((fp, Path.GetRelativePath(root, fp)));
                    }
                    else if (File.Exists(p)) files.Add((p, Path.GetFileName(p)));
                    foreach (var (src, rel) in files)
                    {
                        try
                        {
                            BeginInvoke(new Action(() => Status("Szyfruję: " + Path.GetFileName(src))));
                            v.AddFile(src, Unique(prefix + Vault.Clean(rel)));
                            done.Add(src); ok++;
                        }
                        catch (Exception ex) { fails.Add(Path.GetFileName(src) + ": " + ex.Message); }
                    }
                }
                v.SaveIndex();   // oryginały kasujemy dopiero po zapisaniu indeksu
                if (move)
                {
                    foreach (var s in done) { Vault.Wipe(s); if (File.Exists(s)) fails.Add(Path.GetFileName(s) + ": nie udało się usunąć oryginału (jest używany?)"); }
                    foreach (var d in dirs) { try { RemoveEmptyDirs(d); } catch { } }
                }
            });
        }
        catch (Exception ex) { fails.Add(ex.Message); }
        busy = false; lv.Enabled = true; tools.Enabled = true; lastAct = DateTime.Now;
        Reload();
        Status(ok > 0 ? $"Dodano do sejfu: {ok}." + (move ? " Oryginały usunięto z dysku." : "") : "Nic nie dodano.");
        if (fails.Count > 0) MessageBox.Show(this, string.Join("\n", fails.Take(8)) + (fails.Count > 8 ? $"\n… i jeszcze {fails.Count - 8}." : ""), Brand.Product, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    static void RemoveEmptyDirs(string d)
    {
        foreach (var s in Directory.EnumerateDirectories(d)) RemoveEmptyDirs(s);
        if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
    }

    void Extract()
    {
        var s = Sel(); if (s.Count == 0) return;
        using var f = new FolderBrowserDialog { Description = "Dokąd wyciągnąć odszyfrowane pliki? Znajdą się tam jawnie, poza sejfem." };
        if (f.ShowDialog(this) != DialogResult.OK) return;
        int n = 0; var err = new List<string>();
        foreach (var r in s)
            foreach (var e in Under(r))
            {
                if (Path.GetFileName(e.Path) == ".folder") continue;
                try
                {
                    var rel = r.Dir ? e.Path.Substring(r.Full.Length - r.Name.Length) : r.Name;
                    var dest = Path.Combine(f.SelectedPath, rel.Replace('/', '\\'));
                    if (File.Exists(dest)) dest = Path.Combine(Path.GetDirectoryName(dest), Path.GetFileNameWithoutExtension(dest) + " (z sejfu)" + Path.GetExtension(dest));
                    v.ExportTo(e, dest); n++;
                }
                catch (Exception ex) { err.Add(Path.GetFileName(e.Path) + ": " + ex.Message); }
            }
        Status($"Wyciągnięto plików: {n}. Zostały też w sejfie.");
        if (err.Count > 0) MessageBox.Show(this, string.Join("\n", err.Take(8)), Brand.Product);
    }

    void Rename()
    {
        var s = Sel(); if (s.Count != 1) return;
        var r = s[0];
        var n = Ask.Text(this, "Zmień nazwę", "Nowa nazwa:", r.Name);
        if (n == null || n == r.Name) return;
        var parent = r.Full.Contains('/') ? r.Full.Substring(0, r.Full.LastIndexOf('/') + 1) : "";
        var np = parent + Vault.Clean(n);
        if (v.Entries.Any(e => string.Equals(e.Path, np, StringComparison.OrdinalIgnoreCase) || e.Path.StartsWith(np + "/", StringComparison.OrdinalIgnoreCase))) { MessageBox.Show(this, "Element o takiej nazwie już istnieje.", Brand.Product); return; }
        if (r.Dir) v.MoveFolder(r.Full, np); else v.Move(r.E, np);
        v.SaveIndex(); Reload();
    }

    void DeleteSelected()
    {
        var s = Sel(); if (s.Count == 0) return;
        if (MessageBox.Show(this, $"Usunąć z sejfu na stałe ({s.Count})?\n\nTego nie da się cofnąć.", Brand.Product, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        foreach (var r in s) { if (r.Dir) v.RemoveFolder(r.Full); else v.Remove(r.E); }
        v.SaveIndex(); Reload();
    }

    void ChangeSecret()
    {
        if (VaultDialogs.ChangeSecret(this, v)) { Status("PIN lub hasło zostało zmienione."); }
    }

    ToolStripDropDownButton BackupButton()
    {
        var b = new ToolStripDropDownButton("Kopia jawna") { ForeColor = Theme.Fg, ToolTipText = "Niezaszyfrowana kopia zapasowa na wypadek awarii" };
        b.DropDown.Renderer = Theme.Renderer(); b.DropDown.ForeColor = Theme.Fg; b.DropDown.BackColor = Theme.Panel;
        b.DropDownOpening += (_, _) =>
        {
            b.DropDownItems.Clear();
            b.DropDownItems.Add("Zrób kopię teraz…", null, (_, _) => BackupNow());
            b.DropDownItems.Add(new ToolStripMenuItem("Automatycznie przy blokowaniu sejfu", null, (_, _) => ToggleAutoBackup()) { Checked = v.Meta.AutoBackup });
            b.DropDownItems.Add("Zmień folder kopii…", null, (_, _) => { if (PickBackupDir(true)) Status("Folder kopii: " + v.Meta.BackupDir); });
            b.DropDownItems.Add("-");
            b.DropDownItems.Add(v.Meta.BackupDir.Length == 0 ? "Folder kopii: (nie wybrano)" : "Folder kopii: " + v.Meta.BackupDir).Enabled = false;
        };
        return b;
    }

    bool PickBackupDir(bool force)
    {
        if (!force && v.Meta.BackupDir.Length > 0 && Directory.Exists(v.Meta.BackupDir)) return true;
        using var f = new FolderBrowserDialog { Description = "Wybierz folder na JAWNE kopie sejfu „" + v.Meta.Name + "”. Najlepiej na innym dysku lub pendrive.", SelectedPath = v.Meta.BackupDir };
        if (f.ShowDialog(this) != DialogResult.OK) return false;
        var sel = f.SelectedPath.TrimEnd('\\') + "\\";
        if (sel.StartsWith(Vault.Root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) { MessageBox.Show(this, "Kopia nie może leżeć w folderze samych sejfów.", Brand.Product); return false; }
        v.Meta.BackupDir = f.SelectedPath; v.SavePrefs();
        return true;
    }

    const string PlainWarn = "Kopia jawna zawiera pliki BEZ szyfrowania: każdy, kto ma dostęp do tego folderu, zobaczy je w Eksploratorze. Trzymaj ją w bezpiecznym miejscu (najlepiej na pendrive lub dysku, który odłączasz).";

    void BackupNow()
    {
        if (MessageBox.Show(this, PlainWarn + "\n\nZrobić kopię teraz?", Brand.Product, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        if (!PickBackupDir(false)) return;
        RunBackup(true);
    }

    void ToggleAutoBackup()
    {
        if (v.Meta.AutoBackup) { v.Meta.AutoBackup = false; v.SavePrefs(); Status("Automatyczna kopia wyłączona."); return; }
        if (MessageBox.Show(this, PlainWarn + "\n\nWłączyć automatyczną kopię przy każdym zablokowaniu sejfu?", Brand.Product, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        if (!PickBackupDir(false)) return;
        v.Meta.AutoBackup = true; v.SavePrefs(); Status("Automatyczna kopia włączona.");
    }

    void RunBackup(bool show)
    {
        try
        {
            Cursor = Cursors.WaitCursor;
            var (c, s, errs) = v.BackupPlain(v.Meta.BackupDir);
            Cursor = Cursors.Default;
            Status($"Kopia gotowa: nowych {c}, bez zmian {s}.");
            if (show || errs.Count > 0)
                MessageBox.Show(this, $"Kopia w folderze:\n{Path.Combine(v.Meta.BackupDir, DeskHost.Sanitize(v.Meta.Name))}\n\nSkopiowano: {c}, bez zmian: {s}." + (errs.Count > 0 ? "\n\nBłędy:\n" + string.Join("\n", errs.Take(8)) : ""), Brand.Product, MessageBoxButtons.OK, errs.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }
        catch (Exception ex) { Cursor = Cursors.Default; MessageBox.Show(this, "Kopia nie powiodła się: " + ex.Message, Brand.Product, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    void AutoBackupIfOn()
    {
        if (!v.Meta.AutoBackup || v.Meta.BackupDir.Length == 0 || !v.Unlocked) return;
        try { v.SyncBack(); v.BackupPlain(v.Meta.BackupDir); } catch { }
    }

    void RenameVault()
    {
        var n = Ask.Text(this, "Nazwa sejfu", "Nowa nazwa sejfu:", v.Meta.Name);
        if (n == null) return;
        v.Rename(n); Reload();
    }

    void DeleteVault()
    {
        if (MessageBox.Show(this, $"Usunąć CAŁY sejf „{v.Meta.Name}” razem z zaszyfrowanymi plikami?\n\nTego nie da się cofnąć. Najpierw wyciągnij pliki, które chcesz zachować.",
            Brand.Product, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        var chk = VaultDialogs.Unlock(this, v.Meta, "Potwierdź PIN lub hasło");
        if (chk == null) return;
        chk.Lock();
        locked = true;
        v.DeleteForever();
        Close();
    }

    // blokada bez pytań (zamknięcie programu, blokada Windows, bezczynność)
    public void ForceLock() { if (locked) return; AutoBackupIfOn(); locked = true; try { v.Lock(); } catch { } Close(); }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!locked)
        {
            if (busy) { e.Cancel = true; MessageBox.Show(this, "Trwa szyfrowanie. Poczekaj na zakończenie.", Brand.Product); return; }
            try { v.SyncBack(); } catch { }
            if (e.CloseReason == CloseReason.UserClosing && v.AnyTempBusy() &&
                MessageBox.Show(this, "Niektóre pliki z sejfu są jeszcze otwarte w innych programach.\n\nZamknij je najpierw, aby ich zmiany trafiły do sejfu.\n\nZablokować mimo to? (zmiany w otwartych plikach mogą przepaść)",
                    Brand.Product, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            { e.Cancel = true; return; }
            AutoBackupIfOn();
            locked = true;
            try { v.Lock(); } catch { }
        }
        idle.Stop();
        base.OnFormClosing(e);
    }
}
