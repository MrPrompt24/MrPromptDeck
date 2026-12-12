using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static MrPromptDeck.Native;

namespace MrPromptDeck;

// ---------------------------------------------------------------------------------------------
// Wyszukiwarka po wszystkich pulpitach (Ctrl+Alt+F). Przeszukuje nazwy plików, folderów i odnośników.
// ---------------------------------------------------------------------------------------------
class SearchForm : Form
{
    sealed class Hit
    {
        public string Name = "", Path = "", Where = "", Sub = "";
        public Desk Desk;
        public bool IsDir, IsLink, Missing, IsDesk;
    }

    readonly DeskHost host;
    readonly TextBox box = new() { BorderStyle = BorderStyle.FixedSingle };
    readonly BufferedListView lv = new() { View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.None, MultiSelect = false, BorderStyle = BorderStyle.None };
    readonly Label status = new() { ForeColor = Theme.Dim };
    readonly ImageList icons = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
    readonly Dictionary<string, int> iconIdx = new();
    readonly System.Windows.Forms.Timer deb = new() { Interval = 160 };
    int version;

    public SearchForm(DeskHost h)
    {
        host = h;
        Text = "Szukaj na pulpitach – " + Brand.Product;
        Icon = Brand.AppIcon();
        Font = new Font("Segoe UI", 10.5f);
        BackColor = Theme.Bg; ForeColor = Theme.Fg;
        FormBorderStyle = FormBorderStyle.SizableToolWindow; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(680, 440); MinimumSize = new Size(480, 300);
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + Math.Max(40, wa.Height / 6));
        KeyPreview = true;

        box.Dock = DockStyle.Top; box.Font = new Font("Segoe UI", 14f); box.BackColor = Theme.Panel; box.ForeColor = Theme.Fg;
        status.Dock = DockStyle.Bottom; status.Height = 26; status.Padding = new Padding(8, 4, 0, 0);
        lv.Dock = DockStyle.Fill; lv.BackColor = Theme.Bg; lv.ForeColor = Theme.Fg; lv.SmallImageList = icons;
        lv.Columns.Add("Nazwa", 280); lv.Columns.Add("Pulpit", 130); lv.Columns.Add("Gdzie", 240);
        lv.HandleCreated += (_, _) => SetWindowTheme(lv.Handle, "Explorer", null);
        Controls.Add(lv); Controls.Add(status); Controls.Add(box);
        lv.BringToFront();

        var cm = Theme.Menu();
        cm.Items.Add("Otwórz", null, (_, _) => OpenSel(false));
        cm.Items.Add("Pokaż w Eksploratorze", null, (_, _) => OpenSel(true));
        cm.Items.Add("Otwórz pulpit", null, (_, _) => { if (Sel()?.Desk is Desk d) host.OpenDesk(d); });
        lv.ContextMenuStrip = cm;

        deb.Tick += (_, _) => { deb.Stop(); _ = DoSearch(); };
        box.TextChanged += (_, _) => { deb.Stop(); deb.Start(); };
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Down && lv.Items.Count > 0) { lv.Focus(); lv.Items[0].Selected = true; lv.Items[0].Focused = true; e.Handled = true; }
            else if (e.KeyCode == Keys.Enter) { if (lv.Items.Count > 0 && lv.SelectedItems.Count == 0) lv.Items[0].Selected = true; OpenSel(e.Control); e.SuppressKeyPress = true; }
        };
        lv.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { OpenSel(e.Control); e.Handled = true; }
            else if (e.KeyCode == Keys.Up && lv.SelectedItems.Count > 0 && lv.SelectedItems[0].Index == 0) { box.Focus(); e.Handled = true; }
        };
        lv.DoubleClick += (_, _) => OpenSel(false);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; } };
        Shown += (_, _) => { Activate(); box.Focus(); status.Text = "Wpisz nazwę (lub jej część). Enter = otwórz · Ctrl+Enter = pokaż w Eksploratorze · Esc = zamknij"; };
        FormClosed += (_, _) => { deb.Dispose(); icons.Dispose(); };
    }

    Hit Sel() => lv.SelectedItems.Count > 0 ? lv.SelectedItems[0].Tag as Hit : null;

    void OpenSel(bool inExplorer)
    {
        var h = Sel(); if (h == null) return;
        try
        {
            if (h.IsDesk) { host.OpenDesk(h.Desk); Close(); return; }
            if (h.Missing) { MessageBox.Show(this, "Tego pliku już nie ma w zapisanym miejscu (odnośnik wskazuje nieistniejącą ścieżkę).", Brand.Product); return; }
            if (inExplorer) Process.Start(new ProcessStartInfo("explorer.exe", h.IsDir ? $"\"{h.Path}\"" : $"/select,\"{h.Path}\"") { UseShellExecute = true });
            else Process.Start(new ProcessStartInfo(h.Path) { UseShellExecute = true });
            Close();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Brand.Product); }
    }

    static List<Hit> Find(DeskHost host, string[] terms, int ver, Func<int> cur)
    {
        var hits = new List<(int rank, Hit h)>();
        terms = terms.Select(Fold).ToArray();
        bool All(string s) { var f = Fold(s); return terms.All(t => f.Contains(t, StringComparison.Ordinal)); }
        int scanned = 0;
        foreach (var d in host.Desks.ToList())
        {
            if (All(d.Name)) hits.Add((0, new Hit { Name = d.Name, Where = "pulpit", Desk = d, IsDesk = true, IsDir = true }));
            foreach (var l in d.Links.ToList())
                if (All(l.Name) || All(l.Path))
                    hits.Add((2, new Hit { Name = l.Name, Path = l.Path, Desk = d, Where = "odnośnik · " + Path.GetDirectoryName(l.Path), IsDir = l.IsDir, IsLink = true, Missing = !(l.IsDir ? Directory.Exists(l.Path) : File.Exists(l.Path)) }));
            if (!Directory.Exists(d.Folder)) continue;
            var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, ReturnSpecialDirectories = false };
            try
            {
                foreach (var p in Directory.EnumerateFileSystemEntries(d.Folder, "*", opt))
                {
                    if (cur() != ver || ++scanned > 60000 || hits.Count > 400) return Order(hits);
                    var name = Path.GetFileName(p);
                    if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || !All(name)) continue;
                    bool dir = Directory.Exists(p);
                    var rel = Path.GetDirectoryName(p.Substring(d.Folder.TrimEnd('\\').Length).TrimStart('\\')) ?? "";
                    int rank = Fold(name).StartsWith(terms[0], StringComparison.Ordinal) ? 1 : 3;
                    hits.Add((rank, new Hit { Name = name, Path = p, Desk = d, Where = rel.Length == 0 ? "" : "…\\" + rel, IsDir = dir }));
                }
            }
            catch { }
        }
        return Order(hits);
    }

    // wyszukiwanie bez rozróżniania wielkości liter i polskich znaków (zdjecia = Zdjęcia)
    static string Fold(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (var ch in s.ToLowerInvariant())
            sb.Append(ch switch { 'ą' => 'a', 'ć' => 'c', 'ę' => 'e', 'ł' => 'l', 'ń' => 'n', 'ó' => 'o', 'ś' => 's', 'ź' => 'z', 'ż' => 'z', _ => ch });
        return sb.ToString();
    }

    static List<Hit> Order(List<(int rank, Hit h)> l) =>
        l.OrderBy(x => x.rank).ThenBy(x => x.h.Name.Length).ThenBy(x => x.h.Name, StringComparer.CurrentCultureIgnoreCase).Take(200).Select(x => x.h).ToList();

    async Task DoSearch()
    {
        var q = box.Text.Trim();
        int my = ++version;
        if (q.Length == 0) { lv.Items.Clear(); status.Text = "Wpisz nazwę (lub jej część)."; return; }
        var terms = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        status.Text = "Szukam…";
        List<Hit> hits;
        try { hits = await Task.Run(() => Find(host, terms, my, () => version)); } catch { return; }
        if (my != version || IsDisposed) return;
        lv.BeginUpdate();
        lv.Items.Clear();
        foreach (var h in hits)
        {
            var it = new ListViewItem(h.Name) { Tag = h, ImageIndex = Icon_(h) };
            if (h.Missing) it.ForeColor = Color.FromArgb(240, 120, 120);
            it.SubItems.Add(h.Desk?.Name ?? ""); it.SubItems.Add(h.Where);
            lv.Items.Add(it);
        }
        lv.EndUpdate();
        status.Text = hits.Count == 0 ? "Nic nie znaleziono." : hits.Count >= 200 ? "Pierwsze 200 wyników — doprecyzuj szukaną nazwę." : $"Znaleziono: {hits.Count}";
        if (lv.Items.Count > 0) { lv.Items[0].Selected = true; }
    }

    int Icon_(Hit h)
    {
        string key = h.IsDesk ? "#desk" : h.IsDir ? "#dir" : System.IO.Path.GetExtension(h.Name).ToLowerInvariant();
        if (iconIdx.TryGetValue(key, out int i)) return i;
        Bitmap bmp = null;
        try { bmp = ShellIcon.Get(h.IsDesk ? DeskHost.WinDesktop : h.Name, h.IsDir, true, true); } catch { }
        bmp ??= new Bitmap(16, 16);
        icons.Images.Add(bmp);
        return iconIdx[key] = icons.Images.Count - 1;
    }
}

// ---------------------------------------------------------------------------------------------
// Wybór pulpitu dla elementów wskazanych z menu Eksploratora („Przenieś na pulpit MrPrompt Deck…”).
// ---------------------------------------------------------------------------------------------
class PickDeskForm : Form
{
    readonly ListBox list = new() { IntegralHeight = false };
    readonly CheckBox asLink = new() { Text = "Tylko dodaj odnośnik (plik zostaje na swoim miejscu)" };
    readonly DeskHost host;
    public Desk Chosen; public bool LinkMode;
    const string NewDesk = "+ Nowy pulpit…";

    public PickDeskForm(DeskHost h, IList<string> paths)
    {
        host = h;
        Text = "Przenieś na pulpit";
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = true; TopMost = true;
        StartPosition = FormStartPosition.CenterScreen; Icon = Brand.AppIcon(); Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(420, 380);
        var names = string.Join(", ", paths.Take(3).Select(Path.GetFileName)) + (paths.Count > 3 ? $" … (+{paths.Count - 3})" : "");
        Controls.Add(new Label { Text = $"Elementów: {paths.Count}\n{names}", Left = 14, Top = 12, Width = 392, Height = 44 });
        list.Left = 14; list.Top = 62; list.Width = 392; list.Height = 210;
        foreach (var d in h.Desks) list.Items.Add($"{d.Name}   ({h.CountItems(d)})");
        list.Items.Add(NewDesk);
        list.SelectedIndex = 0;
        list.DoubleClick += (_, _) => Ok();
        Controls.Add(list);
        asLink.Left = 14; asLink.Top = 282; asLink.Width = 392; Controls.Add(asLink);
        Controls.Add(new Label { Text = "Domyślnie pliki są PRZENOSZONE (nie kopiowane), więc nie zajmują więcej miejsca. Możesz to cofnąć w oknie pulpitu.", Left = 14, Top = 312, Width = 392, Height = 36, ForeColor = Color.DimGray });
        var ok = new Button { Text = "Przenieś", Left = 232, Top = 342, Width = 84, Height = 30 };
        var cancel = new Button { Text = "Anuluj", Left = 322, Top = 342, Width = 84, Height = 30, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) => Ok();
        Controls.Add(ok); Controls.Add(cancel); AcceptButton = ok; CancelButton = cancel;
    }

    void Ok()
    {
        if (list.SelectedIndex < 0) return;
        if (list.SelectedIndex >= host.Desks.Count)
        {
            var n = Ask.Text(this, "Nowy pulpit", "Nazwa nowego pulpitu:");
            if (n == null) return;
            Chosen = host.CreateDesk(n);
        }
        else Chosen = host.Desks[list.SelectedIndex];
        LinkMode = asLink.Checked;
        DialogResult = DialogResult.OK;
    }
}

// ---------------------------------------------------------------------------------------------
// Reguła automatycznego sprzątania: rozszerzenia → pulpit.
// ---------------------------------------------------------------------------------------------
class RuleForm : Form
{
    readonly TextBox exts = new();
    readonly ComboBox desks = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly DeskHost host;
    public CleanRule Result;

    public RuleForm(DeskHost h, CleanRule edit = null)
    {
        host = h;
        Text = edit == null ? "Nowa reguła" : "Edytuj regułę";
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.CenterParent; Font = new Font("Segoe UI", 9.5f); ClientSize = new Size(420, 190);
        Controls.Add(new Label { Text = "Rozszerzenia plików (po przecinku), np. pdf, docx, xlsx.\nSłowo „folder” oznacza foldery.", Left = 14, Top = 12, Width = 392, Height = 40 });
        exts.Left = 14; exts.Top = 56; exts.Width = 392; exts.Text = edit?.Exts ?? ""; Controls.Add(exts);
        Controls.Add(new Label { Text = "Przenoś na pulpit:", Left = 14, Top = 92, Width = 392 });
        foreach (var d in h.Desks) desks.Items.Add(d.Name);
        desks.Left = 14; desks.Top = 114; desks.Width = 392;
        desks.SelectedIndex = Math.Max(0, edit == null ? 0 : h.Desks.FindIndex(d => d.Id == edit.DeskId));
        Controls.Add(desks);
        var ok = new Button { Text = "OK", Left = 232, Top = 148, Width = 84, Height = 30 };
        var cancel = new Button { Text = "Anuluj", Left = 322, Top = 148, Width = 84, Height = 30, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) =>
        {
            var set = AutoCleaner.ParseExts(exts.Text);
            if (set.Count == 0 || desks.SelectedIndex < 0) { MessageBox.Show(this, "Podaj co najmniej jedno rozszerzenie i pulpit.", Brand.Product); return; }
            Result = new CleanRule { Exts = string.Join(", ", set), DeskId = host.Desks[desks.SelectedIndex].Id };
            DialogResult = DialogResult.OK;
        };
        Controls.Add(ok); Controls.Add(cancel); AcceptButton = ok; CancelButton = cancel;
        if (h.Desks.Count == 0) ok.Enabled = false;
    }
}

// ---------------------------------------------------------------------------------------------
// Edycja „środowiska pracy” pulpitu: lista programów, folderów, plików i adresów do uruchomienia.
// ---------------------------------------------------------------------------------------------
class LaunchEditForm : Form
{
    readonly Desk desk;
    readonly ListBox list = new() { IntegralHeight = false };
    readonly CheckBox openDesk = new() { Text = "Otwórz też okno tego pulpitu" };
    readonly List<LaunchRef> work;

    public LaunchEditForm(Desk d)
    {
        desk = d;
        work = d.Launch.Select(l => new LaunchRef { Name = l.Name, Path = l.Path, Args = l.Args }).ToList();
        Text = "Środowisko pulpitu „" + d.Name + "”";
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.CenterParent; Icon = Brand.AppIcon(); Font = new Font("Segoe UI", 9.5f); ClientSize = new Size(540, 430);
        Controls.Add(new Label { Text = "Te pozycje uruchomią się jedna po drugiej po kliknięciu „Uruchom środowisko” (przycisk ▶ przy pulpicie w doku lub w oknie pulpitu).", Left = 14, Top = 10, Width = 512, Height = 40, ForeColor = Color.DimGray });
        list.Left = 14; list.Top = 54; list.Width = 512; list.Height = 232; Controls.Add(list);
        int y = 294;
        Button B(string t, int x, int w, Action a) { var b = new Button { Text = t, Left = x, Top = y, Width = w, Height = 30 }; b.Click += (_, _) => a(); Controls.Add(b); return b; }
        B("Program / plik…", 14, 120, () =>
        {
            using var f = new OpenFileDialog { Title = "Wybierz program lub plik", Filter = "Wszystkie pliki|*.*" };
            if (f.ShowDialog(this) == DialogResult.OK) Add(f.FileName, Path.GetFileNameWithoutExtension(f.FileName));
        });
        B("Folder…", 140, 80, () =>
        {
            using var f = new FolderBrowserDialog { Description = "Folder do otwarcia" };
            if (f.ShowDialog(this) == DialogResult.OK) Add(f.SelectedPath, new DirectoryInfo(f.SelectedPath).Name);
        });
        B("Adres www…", 226, 100, () =>
        {
            var u = Ask.Text(this, "Adres strony", "Adres (https://…):", "https://");
            if (u != null) Add(u, u);
        });
        B("Argumenty…", 332, 92, () =>
        {
            int i = list.SelectedIndex; if (i < 0) return;
            var a = Ask.Text(this, "Argumenty", "Argumenty uruchomienia (opcjonalnie):", work[i].Args);
            if (a != null) { work[i].Args = a; Refill(i); }
        });
        B("Usuń", 430, 96, () => { int i = list.SelectedIndex; if (i >= 0) { work.RemoveAt(i); Refill(Math.Min(i, work.Count - 1)); } });
        y = 330;
        B("▲ Wyżej", 14, 90, () => Shift(-1));
        B("▼ Niżej", 110, 90, () => Shift(1));
        openDesk.Left = 14; openDesk.Top = 372; openDesk.Width = 400; openDesk.Checked = d.LaunchOpenDesk; Controls.Add(openDesk);
        var ok = new Button { Text = "Zapisz", Left = 346, Top = 388, Width = 84, Height = 30, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Anuluj", Left = 442, Top = 388, Width = 84, Height = 30, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) => { desk.Launch = work; desk.LaunchOpenDesk = openDesk.Checked; };
        Controls.Add(ok); Controls.Add(cancel); AcceptButton = ok; CancelButton = cancel;
        Refill(0);
    }

    void Add(string path, string name) { work.Add(new LaunchRef { Name = name, Path = path }); Refill(work.Count - 1); }
    void Shift(int dir)
    {
        int i = list.SelectedIndex, j = i + dir;
        if (i < 0 || j < 0 || j >= work.Count) return;
        (work[i], work[j]) = (work[j], work[i]); Refill(j);
    }
    void Refill(int sel)
    {
        list.Items.Clear();
        foreach (var l in work) list.Items.Add(l.Name + "   —   " + l.Path + (string.IsNullOrEmpty(l.Args) ? "" : "  " + l.Args));
        if (list.Items.Count > 0) list.SelectedIndex = Math.Max(0, Math.Min(sel, list.Items.Count - 1));
    }
}
