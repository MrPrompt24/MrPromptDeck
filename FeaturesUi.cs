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
    readonly Action<int> openHelp;
    readonly SearchPill pill = new();
    TextBox box => pill.Box;
    readonly AppleButton goBtn = new() { Text = "Szukaj" };
    readonly AppleButton openBtn = new() { Text = "Otwórz" };
    readonly AppleButton showBtn = new() { Text = "Pokaż w Eksploratorze", Primary = false };
    readonly ListBox lb = new() { DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 52, BorderStyle = BorderStyle.None, IntegralHeight = false };
    readonly Panel empty = new();
    string emptyMsg = "";
    void SetEmpty(string t) { emptyMsg = t; empty.Invalidate(); }
    readonly Label scope = new() { ForeColor = Theme.Dim, AutoSize = false };
    readonly LinkLabel helpLink = new() { Text = "Jak to działa? Pomoc", AutoSize = false, TextAlign = ContentAlignment.MiddleRight, LinkColor = Theme.LinkColor, ActiveLinkColor = Color.White, LinkBehavior = LinkBehavior.HoverUnderline };
    readonly Label status = new() { ForeColor = Theme.Dim, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
    readonly ImageList icons = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
    readonly Dictionary<string, int> iconIdx = new();
    readonly System.Windows.Forms.Timer deb = new() { Interval = 220 };
    int version, hoverIdx = -1;
    string lastQuery = "";

    public SearchForm(DeskHost h, Action<int> openHelp = null)
    {
        host = h; this.openHelp = openHelp;
        Text = "Szukaj na pulpitach – " + Brand.Product;
        Icon = Brand.AppIcon();
        Font = new Font("Segoe UI", 10f);
        BackColor = Theme.Bg; ForeColor = Theme.Fg;
        FormBorderStyle = FormBorderStyle.Sizable; ShowInTaskbar = true; TopMost = true; MaximizeBox = false;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(740, 560); MinimumSize = new Size(560, 420);
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + Math.Max(30, wa.Height / 8));
        KeyPreview = true;

        const int M = 22;
        pill.SetBounds(M, 22, ClientSize.Width - 2 * M - 112, 48); pill.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        goBtn.SetBounds(ClientSize.Width - M - 100, 22, 100, 48); goBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        goBtn.Font = new Font("Segoe UI Semibold", 11.5f);
        scope.SetBounds(M, 80, ClientSize.Width - 2 * M - 180, 22); scope.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        helpLink.SetBounds(ClientSize.Width - M - 180, 80, 180, 22); helpLink.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        helpLink.LinkClicked += (_, _) => this.openHelp?.Invoke(4);
        lb.SetBounds(M - 6, 112, ClientSize.Width - 2 * M + 12, ClientSize.Height - 112 - 70); lb.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        lb.BackColor = Theme.Bg; lb.ForeColor = Theme.Fg;
        empty.SetBounds(lb.Left, lb.Top, lb.Width, lb.Height); empty.Anchor = lb.Anchor; empty.BackColor = Theme.Bg;
        empty.Paint += (_, e) =>
        {
            e.Graphics.Clear(Theme.Bg);
            var parts = emptyMsg.Split(new[] { "\r\n\r\n" }, 2, StringSplitOptions.None);
            using var f1 = new Font("Segoe UI Semibold", 15f);
            using var f2 = new Font("Segoe UI", 10.5f);
            var r1 = new Rectangle(14, 20, empty.Width - 28, 36);
            TextRenderer.DrawText(e.Graphics, parts[0], f1, r1, Theme.Fg, TextFormatFlags.Left | TextFormatFlags.WordBreak);
            if (parts.Length > 1) TextRenderer.DrawText(e.Graphics, parts[1].Replace("\r\n\r\n", "\r\n\r\n"), f2, new Rectangle(14, 64, empty.Width - 28, empty.Height - 70), Theme.Dim, TextFormatFlags.Left | TextFormatFlags.WordBreak);
        };
        status.SetBounds(M, ClientSize.Height - 54, ClientSize.Width - 2 * M - 300, 40); status.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        openBtn.SetBounds(ClientSize.Width - M - 90, ClientSize.Height - 54, 90, 38); openBtn.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        showBtn.SetBounds(ClientSize.Width - M - 90 - 8 - 190, ClientSize.Height - 54, 190, 38); showBtn.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        Controls.AddRange(new Control[] { pill, goBtn, scope, helpLink, lb, empty, status, showBtn, openBtn });
        empty.BringToFront();
        ShowEmpty();

        var n = host.Desks.Count;
        scope.Text = $"Szukam we wszystkich pulpitach ({n}): nazwy plików, folderów i odnośników";

        lb.DrawItem += DrawHit;
        lb.MouseMove += (_, e) =>
        {
            int i = lb.IndexFromPoint(e.Location);
            if (i != hoverIdx) { hoverIdx = i; lb.Invalidate(); }
        };
        lb.MouseLeave += (_, _) => { hoverIdx = -1; lb.Invalidate(); };
        lb.SelectedIndexChanged += (_, _) => { bool on = Sel() != null; openBtn.Enabled = on; showBtn.Enabled = on && !(Sel()?.IsDesk ?? false); };
        openBtn.Enabled = showBtn.Enabled = false;

        var cm = Theme.Menu();
        cm.Items.Add("Otwórz", null, (_, _) => OpenSel(false));
        cm.Items.Add("Pokaż w Eksploratorze", null, (_, _) => OpenSel(true));
        cm.Items.Add("Otwórz pulpit", null, (_, _) => { if (Sel()?.Desk is Desk d) host.OpenDesk(d); });
        lb.ContextMenuStrip = cm;
        lb.MouseDown += (_, e) => { if (e.Button == MouseButtons.Right) { int i = lb.IndexFromPoint(e.Location); if (i >= 0) lb.SelectedIndex = i; } };

        deb.Tick += (_, _) => { deb.Stop(); _ = DoSearch(); };
        box.TextChanged += (_, _) => { deb.Stop(); deb.Start(); };
        goBtn.Click += (_, _) => { deb.Stop(); _ = DoSearch(); box.Focus(); };
        openBtn.Click += (_, _) => OpenSel(false);
        showBtn.Click += (_, _) => OpenSel(true);
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Down && lb.Items.Count > 0) { lb.Focus(); if (lb.SelectedIndex < 0) lb.SelectedIndex = 0; e.Handled = true; }
            else if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (box.Text.Trim() != lastQuery || deb.Enabled) { deb.Stop(); _ = DoSearch(); }
                else { if (lb.Items.Count > 0 && lb.SelectedIndex < 0) lb.SelectedIndex = 0; OpenSel(e.Control); }
            }
        };
        lb.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { OpenSel(e.Control); e.Handled = true; }
            else if (e.KeyCode == Keys.Up && lb.SelectedIndex == 0) { box.Focus(); e.Handled = true; }
        };
        lb.DoubleClick += (_, _) => OpenSel(false);
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; }
            else if (e.KeyCode == Keys.F1) { this.openHelp?.Invoke(4); e.Handled = true; }
        };
        Shown += (_, _) => { Activate(); box.Focus(); };
        FormClosed += (_, _) => { deb.Dispose(); icons.Dispose(); };
    }

    void ShowEmpty()
    {
        SetEmpty(
            "Znajdź plik, folder lub pulpit w kilka sekund.\r\n\r\n" +
            "1.  Wpisz w polu u góry kawałek nazwy, np. „umowa” albo „faktura 2026”.\r\n" +
            "2.  Wyniki pokazują się same; możesz też kliknąć „Szukaj” albo nacisnąć Enter.\r\n" +
            "3.  Kliknij dwukrotnie wynik (albo „Otwórz”), aby go otworzyć.\r\n\r\n" +
            "Wielkość liter i polskie znaki nie mają znaczenia („zdjecia” znajdzie „Zdjęcia”).\r\n" +
            "Kilka słów oznacza, że w nazwie muszą być wszystkie.\r\n" +
            "Ten skrót otwiera wyszukiwarkę z każdego miejsca: Ctrl + Alt + F.");
        empty.Visible = true; lb.Visible = false; empty.BringToFront();
        status.Text = "Gotowy do szukania.";
    }

    void DrawHit(object sender, DrawItemEventArgs e)
    {
        var g = e.Graphics;
        g.FillRectangle(new SolidBrush(Theme.Bg), e.Bounds);
        if (e.Index < 0 || e.Index >= lb.Items.Count) return;
        var h = (Hit)lb.Items[e.Index];
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var r = new RectangleF(e.Bounds.X + 6, e.Bounds.Y + 2, e.Bounds.Width - 12, e.Bounds.Height - 4);
        bool sel = (e.State & DrawItemState.Selected) != 0;
        if (sel || e.Index == hoverIdx)
        {
            using var p = Icons.Round(r, 10);
            using var br = new SolidBrush(sel ? Color.FromArgb(120, 99, 102, 241) : Color.FromArgb(60, 70, 74, 100));
            g.FillPath(br, p);
        }
        // kafelka z ikoną
        var tile = new RectangleF(r.X + 10, r.Y + (r.Height - 34) / 2, 34, 34);
        using (var p = Icons.Round(tile, 8)) { using var br = new SolidBrush(Color.FromArgb(46, 50, 66)); g.FillPath(br, p); }
        int ix = Icon_(h);
        if (ix >= 0 && ix < icons.Images.Count) g.DrawImage(icons.Images[ix], tile.X + 9, tile.Y + 9, 16, 16);
        float tx = tile.Right + 12, tw = r.Right - tx - 10;
        using var f1 = new Font("Segoe UI Semibold", 11f);
        using var f2 = new Font("Segoe UI", 9f);
        var sf = new StringFormat { Trimming = StringTrimming.EllipsisPath, FormatFlags = StringFormatFlags.NoWrap };
        var c1 = h.Missing ? Color.FromArgb(240, 130, 130) : Theme.Fg;
        using (var b1 = new SolidBrush(c1)) g.DrawString(h.Name, f1, b1, new RectangleF(tx, r.Y + 6, tw, 22), new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
        string sub = (h.IsDesk ? "Pulpit" : "Pulpit: " + (h.Desk?.Name ?? "")) + (string.IsNullOrEmpty(h.Where) || h.IsDesk ? "" : "   ·   " + h.Where);
        if (h.Missing) sub = "Odnośnik prowadzi donikąd (plik został przeniesiony lub usunięty)";
        using (var b2 = new SolidBrush(Theme.Dim)) g.DrawString(sub, f2, b2, new RectangleF(tx, r.Y + 28, tw, 18), sf);
    }

    Hit Sel() => lb.SelectedItem as Hit;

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
        lastQuery = q;
        int my = ++version;
        if (q.Length == 0) { lb.Items.Clear(); ShowEmpty(); return; }
        var terms = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        status.Text = "Szukam…";
        List<Hit> hits;
        try { hits = await Task.Run(() => Find(host, terms, my, () => version)); } catch { return; }
        if (my != version || IsDisposed) return;
        lb.BeginUpdate();
        lb.Items.Clear();
        foreach (var h in hits) lb.Items.Add(h);
        lb.EndUpdate();
        if (hits.Count == 0)
        {
            SetEmpty($"Nic nie znaleziono dla „{q}”.\r\n\r\nSprawdź pisownię albo wpisz krótszy fragment nazwy.\r\nPamiętaj: szukam w nazwach plików i folderów, nie w ich zawartości.");
            empty.Visible = true; lb.Visible = false; empty.BringToFront();
            status.Text = "Brak wyników.";
        }
        else
        {
            empty.Visible = false; lb.Visible = true;
            status.Text = hits.Count >= 200 ? "Pierwsze 200 wyników. Wpisz dokładniejszą nazwę, aby zawęzić." : $"Znaleziono: {hits.Count}.  Enter lub dwuklik otwiera, Ctrl+Enter pokazuje w Eksploratorze.";
            lb.SelectedIndex = 0;
        }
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
