using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace MrPromptDeck;

// Okno ustawień: zmiany działają od razu (bez przycisku "Zapisz").
class SettingsForm : Form
{
    readonly DockForm dock;
    readonly Config cfg;
    readonly DeskHost host;
    bool loading = true;
    readonly TabControl tabs = new();
    readonly RadioButton[] edges = new RadioButton[4];
    readonly TrackBar offset = new();
    readonly ComboBox screens = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly CheckBox topmost = new(), zoom = new(), auto = new();
    readonly ComboBox size = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox labels = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ListBox deskList = new() { IntegralHeight = false };
    readonly TextBox rootBox = new() { ReadOnly = true };
    readonly ListBox ruleList = new() { IntegralHeight = false };
    readonly ComboBox defDesk = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly CheckBox autoClean = new(), autoLnk = new(), hotkey = new(), shellMenu = new();
    readonly NumericUpDown ageMin = new() { Minimum = 1, Maximum = 1440 };

    static readonly (string key, string label)[] Edges = { ("bottom", "Dół"), ("top", "Góra"), ("left", "Lewo"), ("right", "Prawo") };
    static readonly (int px, string label)[] Sizes = { (40, "Mały"), (56, "Średni"), (72, "Duży"), (92, "Bardzo duży") };

    public SettingsForm(DockForm d, Config c, DeskHost h, int startTab = 0)
    {
        dock = d; cfg = c; host = h;
        Text = "Ustawienia – " + Brand.Product;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        Icon = Brand.AppIcon();
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(500, 700);

        tabs.Left = 8; tabs.Top = 8; tabs.Width = 484; tabs.Height = 640;
        var pDock = new TabPage("Dok"); var pDesks = new TabPage("Pulpity"); var pAuto = new TabPage("Automatyka"); var pBack = new TabPage("Kopia"); var pAbout = new TabPage("O programie");
        tabs.TabPages.AddRange(new[] { pDock, pDesks, pAuto, pBack, pAbout });
        Controls.Add(tabs);

        BuildDock(pDock);
        BuildDesks(pDesks);
        BuildAuto(pAuto);
        BuildBackup(pBack);
        BuildAbout(pAbout);

        var help = new Button { Text = "Pomoc", Left = 8, Top = 658, Width = 84, Height = 30 };
        help.Click += (_, _) => dock.OpenHelp();
        Controls.Add(help);
        var close = new Button { Text = "Gotowe", Left = 408, Top = 658, Width = 84, Height = 30 };
        close.Click += (_, _) => Close();
        Controls.Add(close); AcceptButton = close;

        tabs.SelectedIndex = Math.Max(0, Math.Min(tabs.TabCount - 1, startTab));
        host.Changed += RefreshDesks;
        FormClosed += (_, _) => host.Changed -= RefreshDesks;
        SyncOffset();
        loading = false;
    }

    public void ShowTab(int i) { tabs.SelectedIndex = Math.Max(0, Math.Min(tabs.TabCount - 1, i)); Activate(); }

    // ---------------- zakładka: Dok ----------------
    void BuildDock(TabPage p)
    {
        int y = 12;
        Label Head(string t)
        {
            var l = new Label { Text = t, Left = 12, Top = y, Width = 450, Height = 22, Font = new Font(Font, FontStyle.Bold) };
            p.Controls.Add(l); y += 26; return l;
        }
        Label Note(string t, int h = 36)
        {
            var l = new Label { Text = t, Left = 12, Top = y, Width = 450, Height = h, ForeColor = Color.DimGray };
            p.Controls.Add(l); y += h + 4; return l;
        }

        Head("Pozycja docka na ekranie");
        int x = 12;
        for (int i = 0; i < 4; i++)
        {
            var rb = new RadioButton { Text = Edges[i].label, Left = x, Top = y, Width = 100, Checked = cfg.Edge == Edges[i].key };
            var key = Edges[i].key;
            rb.CheckedChanged += (_, _) => { if (!loading && rb.Checked) { dock.ApplyEdge(key); SyncOffset(); } };
            edges[i] = rb; p.Controls.Add(rb); x += 105;
        }
        y += 34;

        p.Controls.Add(new Label { Text = "Monitor", Left = 12, Top = y + 4, Width = 90 });
        screens.Left = 106; screens.Top = y; screens.Width = 350;
        var all = Screen.AllScreens;
        for (int i = 0; i < all.Length; i++)
            screens.Items.Add($"{i + 1}: {all[i].Bounds.Width}×{all[i].Bounds.Height}{(all[i].Primary ? " (główny)" : "")}");
        var cur = Array.FindIndex(all, s => s.DeviceName == cfg.ScreenName);
        screens.SelectedIndex = cur >= 0 ? cur : Math.Max(0, Array.FindIndex(all, s => s.Primary));
        screens.SelectedIndexChanged += (_, _) => { if (!loading) dock.ApplyScreen(Screen.AllScreens[screens.SelectedIndex].DeviceName); };
        p.Controls.Add(screens); y += 36;

        p.Controls.Add(new Label { Text = "Przesunięcie wzdłuż krawędzi", Left = 12, Top = y, Width = 300 });
        y += 24;
        offset.Left = 6; offset.Top = y; offset.Width = 360; offset.TickFrequency = 100; offset.Height = 40;
        offset.Scroll += (_, _) => { if (!loading) dock.ApplyOffset(offset.Value); };
        p.Controls.Add(offset);
        var center = new Button { Text = "Wyśrodkuj", Left = 372, Top = y, Width = 84, Height = 30 };
        center.Click += (_, _) => { dock.ApplyOffset(0); SyncOffset(); };
        p.Controls.Add(center);
        y += 46;
        Note("Możesz też przeciągnąć samo tło docka myszą (nie ikonę): dok przesunie się i przyklei do najbliższej krawędzi.", 40);

        Head("Widoczność");
        topmost.Text = "Zawsze na wierzchu";
        topmost.Left = 12; topmost.Top = y; topmost.Width = 440; topmost.Checked = cfg.Topmost;
        topmost.CheckedChanged += (_, _) => { if (!loading) dock.ApplyTopmost(topmost.Checked); };
        p.Controls.Add(topmost); y += 28;
        Note("Włączone: dok jest zawsze widoczny, nawet nad innymi oknami (jak pasek w macOS).\nWyłączone: inne okna mogą go zasłonić.", 44);

        Head("Wygląd");
        p.Controls.Add(new Label { Text = "Rozmiar ikon", Left = 12, Top = y + 4, Width = 100 });
        size.Left = 116; size.Top = y; size.Width = 200;
        foreach (var s in Sizes) size.Items.Add($"{s.label} ({s.px} px)");
        size.SelectedIndex = Math.Max(0, Array.FindIndex(Sizes, s => s.px == cfg.IconSize));
        size.SelectedIndexChanged += (_, _) => { if (!loading) dock.ApplySize(Sizes[size.SelectedIndex].px); };
        p.Controls.Add(size); y += 36;
        p.Controls.Add(new Label { Text = "Podpisy ikon", Left = 12, Top = y + 4, Width = 100 });
        labels.Left = 116; labels.Top = y; labels.Width = 340;
        labels.Items.AddRange(new object[] { "Tylko po najechaniu myszą", "Zawsze widoczne pod ikonami" });
        labels.SelectedIndex = cfg.Labels == "always" ? 1 : 0;
        labels.SelectedIndexChanged += (_, _) => { if (!loading) dock.ApplyLabels(labels.SelectedIndex == 1 ? "always" : "hover"); };
        p.Controls.Add(labels); y += 36;
        zoom.Text = "Powiększanie ikon po najechaniu myszą";
        zoom.Left = 12; zoom.Top = y; zoom.Width = 440; zoom.Checked = cfg.Zoom;
        zoom.CheckedChanged += (_, _) => { if (!loading) dock.ApplyZoom(zoom.Checked); };
        p.Controls.Add(zoom); y += 34;

        Head("System");
        auto.Text = "Uruchamiaj razem z Windows";
        auto.Left = 12; auto.Top = y; auto.Width = 440; auto.Checked = DockForm.Autostart;
        auto.CheckedChanged += (_, _) => { if (!loading) DockForm.Autostart = auto.Checked; };
        p.Controls.Add(auto); y += 34;

        var folder = new Button { Text = "Otwórz folder z ustawieniami", Left = 12, Top = y, Width = 210, Height = 30 };
        folder.Click += (_, _) => { try { System.Diagnostics.Process.Start("explorer.exe", "\"" + Config.Dir + "\""); } catch { } };
        p.Controls.Add(folder);
    }

    // ---------------- zakładka: Pulpity ----------------
    void BuildDesks(TabPage p)
    {
        p.Controls.Add(new Label
        {
            Text = "Pulpit wirtualny to zwykły folder na dysku. Pliki wrzucone do jego okna są PRZENOSZONE, nie kopiowane, więc nie zajmują dodatkowego miejsca. Możesz je cofnąć w oknie pulpitu.",
            Left = 12, Top = 10, Width = 452, Height = 58, ForeColor = Color.DimGray
        });
        deskList.Left = 12; deskList.Top = 72; deskList.Width = 452; deskList.Height = 190;
        deskList.DoubleClick += (_, _) => { if (CurDesk() is Desk d) host.OpenDesk(d); };
        p.Controls.Add(deskList);

        int by = 270;
        Button B(string t, int x, int w, Action a)
        {
            var b = new Button { Text = t, Left = x, Top = by, Width = w, Height = 30 };
            b.Click += (_, _) => a(); p.Controls.Add(b); return b;
        }
        B("Dodaj…", 12, 84, () =>
        {
            var n = Ask.Text(this, "Nowy pulpit", "Nazwa pulpitu:", "Pulpit " + (host.Desks.Count + 1));
            if (n != null) host.CreateDesk(n);
        });
        B("Zmień nazwę…", 102, 112, () =>
        {
            if (CurDesk() is not Desk d) return;
            var n = Ask.Text(this, "Zmień nazwę", "Nowa nazwa pulpitu:", d.Name);
            if (n != null) host.Rename(d, n);
        });
        B("Usuń…", 220, 84, async () =>
        {
            if (CurDesk() is Desk d) await host.RemoveDeskAsync(d, this);
        });
        B("Otwórz", 310, 74, () => { if (CurDesk() is Desk d) host.OpenDesk(d); });
        B("Folder", 390, 74, () => { if (CurDesk() is Desk d) { try { System.Diagnostics.Process.Start("explorer.exe", "\"" + host.EnsureFolder(d) + "\""); } catch { } } });

        by = 306;
        B("Środowisko pracy…", 12, 222, () =>
        {
            if (CurDesk() is not Desk d) return;
            using var f = new LaunchEditForm(d);
            if (f.ShowDialog(this) == DialogResult.OK) { cfg.Save(); host.RaiseChanged(); }
        });
        B("▶ Uruchom środowisko", 240, 224, async () => { if (CurDesk() is Desk d) await Workspace.RunAsync(host, d, this); });
        by = 344;
        var clean = new Button { Text = "Posprzątaj pulpit Windows…", Left = 12, Top = by, Width = 452, Height = 36 };
        clean.Click += (_, _) => { using var f = new CleanupForm(host, CurDesk()); f.ShowDialog(this); RefreshDesks(); };
        p.Controls.Add(clean);

        p.Controls.Add(new Label { Text = "Folder główny pulpitów (dla nowych pulpitów):", Left = 12, Top = 392, Width = 452 });
        rootBox.Left = 12; rootBox.Top = 416; rootBox.Width = 360; rootBox.Text = cfg.DesksRoot;
        p.Controls.Add(rootBox);
        var chg = new Button { Text = "Zmień…", Left = 380, Top = 414, Width = 84, Height = 28 };
        chg.Click += (_, _) =>
        {
            using var f = new FolderBrowserDialog { Description = "Folder, w którym powstają foldery nowych pulpitów", SelectedPath = cfg.DesksRoot };
            if (f.ShowDialog(this) != DialogResult.OK) return;
            cfg.DesksRoot = f.SelectedPath; rootBox.Text = f.SelectedPath; cfg.Save();
        };
        p.Controls.Add(chg);
        p.Controls.Add(new Label
        {
            Text = "Istniejące pulpity zostają w swoich folderach. Usunięcie pulpitu nigdy nie kasuje plików: możesz je przywrócić na pierwotne miejsca albo zostawić na dysku.\n\nPodpowiedź: najedź myszą na ikonę „Pulpity” w doku. Możesz tam też upuścić pliki na wybrany pulpit, a przycisk ▶ przy pulpicie uruchamia jego środowisko pracy.",
            Left = 12, Top = 452, Width = 452, Height = 110, ForeColor = Color.DimGray
        });
        RefreshDesks();
    }

    Desk CurDesk() => deskList.SelectedIndex >= 0 && deskList.SelectedIndex < host.Desks.Count ? host.Desks[deskList.SelectedIndex] : null;

    void RefreshDesks()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new Action(RefreshDesks)); return; }
        int sel = deskList.SelectedIndex;
        deskList.Items.Clear();
        foreach (var d in host.Desks) deskList.Items.Add($"{d.Name}   ({host.CountItems(d)})   —   {d.Folder}");
        if (deskList.Items.Count > 0) deskList.SelectedIndex = Math.Max(0, Math.Min(sel, deskList.Items.Count - 1));
        RefreshAuto();
    }

    // ---------------- zakładka: Automatyka ----------------
    const string KeepOnDesktop = "(zostaw na pulpicie Windows)";
    void BuildAuto(TabPage p)
    {
        int y = 10;
        autoClean.Text = "Automatycznie sprzątaj pulpit Windows"; autoClean.Left = 12; autoClean.Top = y; autoClean.Width = 450; autoClean.Font = new Font(Font, FontStyle.Bold);
        autoClean.Checked = cfg.AutoClean;
        autoClean.CheckedChanged += (_, _) => { if (!loading) { cfg.AutoClean = autoClean.Checked; cfg.Save(); } };
        p.Controls.Add(autoClean); y += 28;
        p.Controls.Add(new Label { Text = "Pliki są PRZENOSZONE na pulpity według reguł (nigdy kasowane), z możliwością cofnięcia. Program nie rusza plików, które świeżo się pobierają lub są otwarte w innym programie.", Left = 12, Top = y, Width = 452, Height = 54, ForeColor = Color.DimGray });
        y += 58;
        p.Controls.Add(new Label { Text = "Ruszaj pliki, które leżą na pulpicie co najmniej (minut):", Left = 12, Top = y + 3, Width = 340 });
        ageMin.Left = 360; ageMin.Top = y; ageMin.Width = 80; ageMin.Value = Math.Max(1, Math.Min(1440, cfg.AutoMinAgeMin));
        ageMin.ValueChanged += (_, _) => { if (!loading) { cfg.AutoMinAgeMin = (int)ageMin.Value; cfg.Save(); } };
        p.Controls.Add(ageMin); y += 32;
        autoLnk.Text = "Przenoś też skróty (.lnk, .url)"; autoLnk.Left = 12; autoLnk.Top = y; autoLnk.Width = 450; autoLnk.Checked = cfg.AutoShortcuts;
        autoLnk.CheckedChanged += (_, _) => { if (!loading) { cfg.AutoShortcuts = autoLnk.Checked; cfg.Save(); } };
        p.Controls.Add(autoLnk); y += 30;
        p.Controls.Add(new Label { Text = "Pozostałe elementy (bez reguły):", Left = 12, Top = y + 4, Width = 200 });
        defDesk.Left = 216; defDesk.Top = y; defDesk.Width = 246;
        defDesk.SelectedIndexChanged += (_, _) =>
        {
            if (loading) return;
            cfg.AutoDefaultDeskId = defDesk.SelectedIndex <= 0 ? "" : host.Desks[defDesk.SelectedIndex - 1].Id; cfg.Save();
        };
        p.Controls.Add(defDesk); y += 36;

        p.Controls.Add(new Label { Text = "Reguły (rozszerzenie → pulpit):", Left = 12, Top = y, Width = 300, Font = new Font(Font, FontStyle.Bold) });
        y += 24;
        ruleList.Left = 12; ruleList.Top = y; ruleList.Width = 452; ruleList.Height = 120;
        ruleList.DoubleClick += (_, _) => EditRule();
        p.Controls.Add(ruleList); y += 126;
        Button B(string t, int x, int w, Action a) { var b = new Button { Text = t, Left = x, Top = y, Width = w, Height = 28 }; b.Click += (_, _) => a(); p.Controls.Add(b); return b; }
        B("Dodaj…", 12, 70, () =>
        {
            using var f = new RuleForm(host);
            if (f.ShowDialog(this) == DialogResult.OK) { cfg.Rules.Add(f.Result); cfg.Save(); RefreshAuto(); }
        });
        B("Edytuj…", 88, 70, EditRule);
        B("Usuń", 164, 60, () => { int i = ruleList.SelectedIndex; if (i >= 0 && i < cfg.Rules.Count) { cfg.Rules.RemoveAt(i); cfg.Save(); RefreshAuto(); } });
        B("Gotowe reguły", 230, 110, AddPresets);
        B("Posprzątaj teraz", 346, 118, async () =>
        {
            var plan = await System.Threading.Tasks.Task.Run(() => dock.Cleaner.Plan(true));
            if (plan.Count == 0) { MessageBox.Show(this, "Według reguł nie ma nic do posprzątania.", Brand.Product); return; }
            if (MessageBox.Show(this, $"Przenieść teraz {plan.Count} elementów z pulpitu Windows na pulpity wirtualne?\n(Można to cofnąć w oknie pulpitu.)", Brand.Product, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            await dock.Cleaner.RunAsync(true, true);
        });
        y += 40;

        p.Controls.Add(new Label { Text = "Skróty i integracje", Left = 12, Top = y, Width = 300, Font = new Font(Font, FontStyle.Bold) });
        y += 26;
        hotkey.Text = "Wyszukiwarka po pulpitach pod skrótem Ctrl + Alt + F"; hotkey.Left = 12; hotkey.Top = y; hotkey.Width = 450; hotkey.Checked = cfg.SearchHotkey;
        hotkey.CheckedChanged += (_, _) => { if (!loading) { cfg.SearchHotkey = hotkey.Checked; cfg.Save(); dock.ApplyHotkey(hotkey.Checked); } };
        p.Controls.Add(hotkey); y += 28;
        shellMenu.Text = "„Przenieś na pulpit MrPrompt Deck…” w menu prawego przycisku Eksploratora"; shellMenu.Left = 12; shellMenu.Top = y; shellMenu.Width = 450; shellMenu.Height = 40; shellMenu.Checked = cfg.ExplorerMenu;
        shellMenu.CheckedChanged += (_, _) => { if (!loading) dock.ApplyExplorerMenu(shellMenu.Checked); };
        p.Controls.Add(shellMenu);
        RefreshAuto();
    }

    void EditRule()
    {
        int i = ruleList.SelectedIndex;
        if (i < 0 || i >= cfg.Rules.Count) return;
        using var f = new RuleForm(host, cfg.Rules[i]);
        if (f.ShowDialog(this) == DialogResult.OK) { cfg.Rules[i] = f.Result; cfg.Save(); RefreshAuto(); }
    }

    void AddPresets()
    {
        var presets = new (string desk, string exts)[]
        {
            ("Dokumenty", "pdf, doc, docx, odt, rtf, txt, xls, xlsx, csv, ppt, pptx"),
            ("Grafika", "png, jpg, jpeg, gif, webp, bmp, svg, psd"),
            ("Archiwa", "zip, rar, 7z, tar, gz"),
            ("Instalatory", "exe, msi, iso"),
        };
        if (MessageBox.Show(this, "Dodać gotowe reguły (Dokumenty, Grafika, Archiwa, Instalatory)?\nBrakujące pulpity zostaną utworzone. Istniejące reguły zostają.", Brand.Product, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        foreach (var (name, exts) in presets)
        {
            var d = host.Desks.FirstOrDefault(x => x.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)) ?? host.CreateDesk(name);
            if (!cfg.Rules.Any(r => r.DeskId == d.Id && r.Exts == exts)) cfg.Rules.Add(new CleanRule { Exts = exts, DeskId = d.Id });
        }
        cfg.Save(); RefreshAuto();
    }

    void RefreshAuto()
    {
        if (IsDisposed) return;
        bool was = loading; loading = true;
        defDesk.Items.Clear(); defDesk.Items.Add(KeepOnDesktop);
        foreach (var d in host.Desks) defDesk.Items.Add(d.Name);
        int di = cfg.AutoDefaultDeskId.Length == 0 ? 0 : host.Desks.FindIndex(d => d.Id == cfg.AutoDefaultDeskId) + 1;
        defDesk.SelectedIndex = Math.Max(0, di);
        int sel = ruleList.SelectedIndex;
        ruleList.Items.Clear();
        foreach (var r in cfg.Rules)
            ruleList.Items.Add(r.Exts + "   →   " + (host.Find(r.DeskId)?.Name ?? "(pulpit usunięty — reguła nie działa)"));
        if (ruleList.Items.Count > 0) ruleList.SelectedIndex = Math.Max(0, Math.Min(sel, ruleList.Items.Count - 1));
        loading = was;
    }

    // ---------------- zakładka: Kopia ----------------
    void BuildBackup(TabPage p)
    {
        p.Controls.Add(new Label
        {
            Text = "Kopia zapasowa zawiera ustawienia docka, listę pulpitów, odnośniki, środowiska pracy, reguły i dziennik cofania. Pliki z pulpitów NIE są w niej zapisywane (zostają na dysku w swoich folderach), więc kopia jest malutka.\n\nPrzydaje się przy przeprowadzce na nowy komputer albo jako zabezpieczenie.",
            Left = 12, Top = 12, Width = 452, Height = 110, ForeColor = Color.DimGray
        });
        var ex = new Button { Text = "Eksportuj kopię…", Left = 12, Top = 130, Width = 220, Height = 36 };
        ex.Click += (_, _) =>
        {
            using var f = new SaveFileDialog { Title = "Zapisz kopię ustawień", Filter = "Kopia MrPrompt Deck (*.mrdeck)|*.mrdeck", FileName = "MrPromptDeck-" + DateTime.Now.ToString("yyyy-MM-dd") + Backup.Ext };
            if (f.ShowDialog(this) != DialogResult.OK) return;
            try { cfg.Save(); Backup.Export(f.FileName); MessageBox.Show(this, "Kopia zapisana:\n" + f.FileName, Brand.Product); }
            catch (Exception ex2) { MessageBox.Show(this, "Nie udało się zapisać kopii:\n" + ex2.Message, Brand.Product, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        p.Controls.Add(ex);
        var im = new Button { Text = "Importuj kopię…", Left = 244, Top = 130, Width = 220, Height = 36 };
        im.Click += (_, _) =>
        {
            using var f = new OpenFileDialog { Title = "Wybierz kopię ustawień", Filter = "Kopia MrPrompt Deck (*.mrdeck)|*.mrdeck|Wszystkie pliki|*.*" };
            if (f.ShowDialog(this) != DialogResult.OK) return;
            if (MessageBox.Show(this, "Obecne ustawienia i lista pulpitów zostaną zastąpione zawartością kopii.\n\nNajpierw zapiszę automatycznie obecny stan (w folderze „backups”), więc można do niego wrócić. Pliki na dysku nie są ruszane.\n\nProgram uruchomi się ponownie. Kontynuować?",
                Brand.Product, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            var err = Backup.Import(f.FileName);
            if (err != null) { MessageBox.Show(this, err, Brand.Product, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            dock.RestartApp();
        };
        p.Controls.Add(im);
        var fol = new Button { Text = "Otwórz folder kopii automatycznych", Left = 12, Top = 176, Width = 452, Height = 32 };
        fol.Click += (_, _) => { try { Directory.CreateDirectory(Backup.BackupDir); System.Diagnostics.Process.Start("explorer.exe", "\"" + Backup.BackupDir + "\""); } catch { } };
        p.Controls.Add(fol);
        p.Controls.Add(new Label
        {
            Text = "Program sam robi dzienną kopię (zostaje ostatnich 7) i kopię przed każdym importem. Jeśli importujesz kopię z innego komputera, foldery pulpitów na nieistniejących dyskach zostaną utworzone w folderze głównym pulpitów, a pliki skopiujesz ręcznie (to zwykłe foldery).",
            Left = 12, Top = 222, Width = 452, Height = 110, ForeColor = Color.DimGray
        });
    }

    // ---------------- zakładka: O programie ----------------
    void BuildAbout(TabPage p)
    {
        var logo = new PictureBox { Left = 14, Top = 14, Width = 72, Height = 72, SizeMode = PictureBoxSizeMode.Zoom };
        try { using var ic = new Icon(Brand.AppIcon(), 128, 128); logo.Image = ic.ToBitmap(); } catch { }
        p.Controls.Add(logo);
        p.Controls.Add(new Label { Text = Brand.Product, Left = 96, Top = 12, Width = 360, Height = 34, Font = new Font("Segoe UI", 19f, FontStyle.Bold), ForeColor = Color.FromArgb(79, 70, 229) });
        p.Controls.Add(new Label { Text = Brand.Slogan, Left = 98, Top = 50, Width = 360, Height = 24, Font = new Font("Segoe UI", 11f, FontStyle.Italic), ForeColor = Color.FromArgb(5, 150, 105) });
        p.Controls.Add(new Label { Text = "Wersja " + Brand.Version, Left = 98, Top = 74, Width = 360, Height = 20, ForeColor = Color.DimGray });

        int y = 108;
        void Row(string k, string v)
        {
            p.Controls.Add(new Label { Text = k, Left = 14, Top = y, Width = 110, ForeColor = Color.DimGray });
            p.Controls.Add(new Label { Text = v, Left = 128, Top = y, Width = 330, Font = new Font(Font, FontStyle.Bold) });
            y += 24;
        }
        Row("Twórca", Brand.Author);
        Row("Hasło", Brand.Slogan);
        Row("Licencja", Brand.LicenseName + " (wolne oprogramowanie)");
        Row("Dane programu", Config.Dir);
        void Link(string k, string url)
        {
            p.Controls.Add(new Label { Text = k, Left = 14, Top = y, Width = 110, ForeColor = Color.DimGray });
            var ll = new LinkLabel { Text = url, Left = 128, Top = y, Width = 330, Height = 20 };
            ll.LinkClicked += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { } };
            p.Controls.Add(ll); y += 24;
        }
        Link("GitHub", Config.GitHubUrl);
        Link("Strona", Config.SiteUrl);

        p.Controls.Add(new Label { Text = "Tekst licencji:", Left = 14, Top = y + 6, Width = 300 });
        var box = new TextBox
        {
            Left = 14, Top = y + 30, Width = 444, Height = 190, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Text = Brand.LicenseText(), BackColor = Color.White, Font = new Font("Consolas", 9f)
        };
        p.Controls.Add(box);
        box.Select(0, 0);
        p.Controls.Add(new Label
        {
            Text = "MrPrompt Deck to otwarty projekt: możesz go używać, kopiować i zmieniać zgodnie z licencją MIT.",
            Left = 14, Top = y + 228, Width = 444, Height = 40, ForeColor = Color.DimGray
        });
    }

    void SyncOffset()
    {
        bool was = loading; loading = true;
        int lim = Math.Max(100, dock.OffsetLimit());
        offset.Minimum = -lim; offset.Maximum = lim;
        offset.Value = Math.Max(-lim, Math.Min(lim, cfg.Offset));
        offset.LargeChange = Math.Max(20, lim / 10);
        for (int i = 0; i < 4; i++) edges[i].Checked = cfg.Edge == Edges[i].key;
        loading = was;
    }
}
