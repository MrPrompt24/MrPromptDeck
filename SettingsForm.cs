using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MrPromptDock;

// Okno ustawień: zmiany działają od razu (bez przycisku "Zapisz").
class SettingsForm : Form
{
    readonly DockForm dock;
    readonly Config cfg;
    bool loading = true;
    readonly RadioButton[] edges = new RadioButton[4];
    readonly TrackBar offset = new();
    readonly ComboBox screens = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly CheckBox topmost = new(), zoom = new(), auto = new();
    readonly ComboBox size = new() { DropDownStyle = ComboBoxStyle.DropDownList };

    static readonly (string key, string label)[] Edges = { ("bottom", "Dół"), ("top", "Góra"), ("left", "Lewo"), ("right", "Prawo") };
    static readonly (int px, string label)[] Sizes = { (40, "Mały"), (56, "Średni"), (72, "Duży"), (92, "Bardzo duży") };

    public SettingsForm(DockForm d, Config c)
    {
        dock = d; cfg = c;
        Text = "Ustawienia docka";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(470, 560);

        int y = 14;
        Label Head(string t)
        {
            var l = new Label { Text = t, Left = 16, Top = y, Width = 440, Height = 22, Font = new Font(Font, FontStyle.Bold) };
            Controls.Add(l); y += 26; return l;
        }
        Label Note(string t, int h = 36)
        {
            var l = new Label { Text = t, Left = 16, Top = y, Width = 440, Height = h, ForeColor = Color.DimGray };
            Controls.Add(l); y += h + 4; return l;
        }

        // --- Pozycja ---
        Head("Pozycja docka na ekranie");
        int x = 16;
        for (int i = 0; i < 4; i++)
        {
            var rb = new RadioButton { Text = Edges[i].label, Left = x, Top = y, Width = 100, Checked = cfg.Edge == Edges[i].key };
            var key = Edges[i].key;
            rb.CheckedChanged += (_, _) => { if (!loading && rb.Checked) { dock.ApplyEdge(key); SyncOffset(); } };
            edges[i] = rb; Controls.Add(rb); x += 105;
        }
        y += 34;

        Controls.Add(new Label { Text = "Monitor", Left = 16, Top = y + 4, Width = 90 });
        screens.Left = 110; screens.Top = y; screens.Width = 340;
        var all = Screen.AllScreens;
        for (int i = 0; i < all.Length; i++)
            screens.Items.Add($"{i + 1}: {all[i].Bounds.Width}×{all[i].Bounds.Height}{(all[i].Primary ? " (główny)" : "")}");
        var cur = Array.FindIndex(all, s => s.DeviceName == cfg.ScreenName);
        screens.SelectedIndex = cur >= 0 ? cur : Math.Max(0, Array.FindIndex(all, s => s.Primary));
        screens.SelectedIndexChanged += (_, _) => { if (!loading) dock.ApplyScreen(Screen.AllScreens[screens.SelectedIndex].DeviceName); };
        Controls.Add(screens); y += 36;

        Controls.Add(new Label { Text = "Przesunięcie wzdłuż krawędzi", Left = 16, Top = y, Width = 300 });
        y += 24;
        offset.Left = 10; offset.Top = y; offset.Width = 360; offset.TickFrequency = 100; offset.Height = 40;
        offset.Scroll += (_, _) => { if (!loading) dock.ApplyOffset(offset.Value); };
        Controls.Add(offset);
        var center = new Button { Text = "Wyśrodkuj", Left = 376, Top = y, Width = 84, Height = 30 };
        center.Click += (_, _) => { dock.ApplyOffset(0); SyncOffset(); };
        Controls.Add(center);
        y += 46;
        Note("Możesz też przeciągnąć samo tło docka myszą (nie ikonę): dok przesunie się i przyklei do najbliższej krawędzi.", 40);

        // --- Na wierzchu ---
        Head("Widoczność");
        topmost.Text = "Zawsze na wierzchu";
        topmost.Left = 16; topmost.Top = y; topmost.Width = 440; topmost.Checked = cfg.Topmost;
        topmost.CheckedChanged += (_, _) => { if (!loading) dock.ApplyTopmost(topmost.Checked); };
        Controls.Add(topmost); y += 28;
        Note("Włączone: dok jest zawsze widoczny, nawet nad innymi oknami (jak pasek w macOS).\nWyłączone: inne okna mogą go zasłonić; zobaczysz go na pulpicie lub po zminimalizowaniu okien.", 44);

        // --- Wygląd ---
        Head("Wygląd");
        Controls.Add(new Label { Text = "Rozmiar ikon", Left = 16, Top = y + 4, Width = 100 });
        size.Left = 120; size.Top = y; size.Width = 200;
        foreach (var s in Sizes) size.Items.Add($"{s.label} ({s.px} px)");
        size.SelectedIndex = Math.Max(0, Array.FindIndex(Sizes, s => s.px == cfg.IconSize));
        size.SelectedIndexChanged += (_, _) => { if (!loading) dock.ApplySize(Sizes[size.SelectedIndex].px); };
        Controls.Add(size); y += 36;
        zoom.Text = "Powiększanie ikon po najechaniu myszą";
        zoom.Left = 16; zoom.Top = y; zoom.Width = 440; zoom.Checked = cfg.Zoom;
        zoom.CheckedChanged += (_, _) => { if (!loading) dock.ApplyZoom(zoom.Checked); };
        Controls.Add(zoom); y += 34;

        // --- System ---
        Head("System");
        auto.Text = "Uruchamiaj dok razem z Windows";
        auto.Left = 16; auto.Top = y; auto.Width = 440; auto.Checked = DockForm.Autostart;
        auto.CheckedChanged += (_, _) => { if (!loading) DockForm.Autostart = auto.Checked; };
        Controls.Add(auto); y += 34;

        var folder = new Button { Text = "Otwórz folder z ustawieniami", Left = 16, Top = y, Width = 210, Height = 30 };
        folder.Click += (_, _) => { try { System.Diagnostics.Process.Start("explorer.exe", "\"" + Config.Dir + "\""); } catch { } };
        Controls.Add(folder);
        var close = new Button { Text = "Gotowe", Left = 376, Top = y, Width = 84, Height = 30 };
        close.Click += (_, _) => Close();
        Controls.Add(close); AcceptButton = close;
        y += 44;
        ClientSize = new Size(470, y);

        SyncOffset();
        loading = false;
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
