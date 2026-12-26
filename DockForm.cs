using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using static MrPromptDeck.Native;

namespace MrPromptDeck;

class DockForm : Form
{
    readonly Config cfg = Config.Load();
    readonly DeskHost host;
    List<Item> Items => cfg.Items;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 15 };
    readonly System.Windows.Forms.Timer runTimer = new() { Interval = 2500 };
    NotifyIcon tray;
    AutoCleaner cleaner;
    readonly List<string> pendingMove = new();
    readonly System.Windows.Forms.Timer moveTimer = new() { Interval = 700 };
    readonly List<string> initialMove;
    SearchForm searchForm;
    const int HotkeyId = 0x4D44;
    SynchronizationContext uiCtx;

    // ---- wymiary (przeliczane z DPI) ----
    float Dpi => DeviceDpi / 96f;
    int D(int v) => (int)Math.Round(v * Dpi);
    float fit = 1f;                                                // zmniejszenie ikon, gdy pasek nie mieści się na ekranie
    int S => Math.Max(D(20), (int)Math.Round(D(cfg.IconSize) * fit));
    int Pad => D(10);
    bool labelsSuppressed;                                         // za dużo ikon: stałe podpisy chwilowo się chowają
    bool LabelsOn => cfg.Labels == "always" && !labelsSuppressed;
    int Gap => (int)Math.Round((LabelsOn && Horiz ? Math.Max(D(6), D(84) - D(cfg.IconSize)) : D(6)) * fit);
    int LB => LabelsOn && Horiz ? D(38) : 0;                       // pas na podpisy po stronie krawędzi (dok poziomy)
    int LabW => D(172);                                            // szerokość podpisu obok ikony (dok pionowy)
    int LV => LabelsOn && !Horiz ? D(8) + LabW : 0;
    int TabD => D(40);                                             // wypustka z logo od strony krawędzi ekranu
    int SepW => D(16);
    int EdgeGap => D(4) + TabD;
    float MaxZoom => cfg.Zoom ? 1.75f : 1f;
    bool Horiz => cfg.Edge == "bottom" || cfg.Edge == "top";
    int mainLen, crossLen, W, H, winX, winY;
    float panelU0, panelU1;
    int PanelV1 => EdgeGap + S + 2 * Pad + LB + LV;

    // ---- stan interakcji ----
    int hoverIdx = -1;
    bool dirty = true, menuOpen;
    int pressIdx = -1; Point pressScreen; bool dragging; int dragIdx = -1; float dragU, dragV; int dropIdx; bool removing;
    bool bgPress, bgDragging; int bgPressMain, bgPressOffset;
    bool logoHover, logoPress; Bitmap logoBmp; float panelBase; int pillTextW;
    DeskPopup popup; DateTime desksHoverSince = DateTime.MinValue; bool popupSuppressed;

    // ---- warstwa z przezroczystością ----
    Bitmap bm; IntPtr memDC, dib, dibBits, oldObj; int dibW, dibH;

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | (cfg.Topmost ? WS_EX_TOPMOST : 0);
            return cp;
        }
    }

    public DockForm(List<string> initialMove = null)
    {
        this.initialMove = initialMove ?? new List<string>();
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AllowDrop = true;
        TopMost = cfg.Topmost;
        Text = "MrPrompt Deck";
        host = new DeskHost(cfg);
        uiCtx = SynchronizationContext.Current;
        Backup.AutoBackup();
        cleaner = new AutoCleaner(host, Notify);
        moveTimer.Tick += (_, _) => { moveTimer.Stop(); FlushMove(); };
        Size = new Size(10, 10);
        Location = new Point(-32000, -32000);

        tray = new NotifyIcon { Text = "MrPrompt Deck", Visible = true };
        try { tray.Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath); } catch { tray.Icon = SystemIcons.Application; }
        var tm = new ContextMenuStrip();
        tm.Items.Add("Pokaż / ukryj dok", null, (_, _) => ToggleVisible());
        var deskMenu = new ToolStripMenuItem("Pulpity");
        tm.Items.Add(deskMenu);
        tm.Opening += (_, _) =>
        {
            deskMenu.DropDownItems.Clear();
            foreach (var d in host.Desks)
            {
                var dd = d;
                var mi = new ToolStripMenuItem(dd.Name, null, (_, _) => host.OpenDesk(dd));
                if (dd.Launch.Count > 0) mi.DropDownItems.Add("▶ Uruchom środowisko", null, async (_, _) => await Workspace.RunAsync(host, dd, this));
                if (dd.Launch.Count > 0) mi.DropDownItems.Add("Otwórz pulpit", null, (_, _) => host.OpenDesk(dd));
                deskMenu.DropDownItems.Add(mi);
            }
            if (host.Desks.Count > 0) deskMenu.DropDownItems.Add("-");
            deskMenu.DropDownItems.Add("Posprzątaj pulpit Windows…", null, (_, _) => OpenCleanup());
        };
        var vaultMenu = new ToolStripMenuItem("Sejfy");
        tm.Items.Add(vaultMenu);
        vaultMenu.DropDownOpening += (_, _) =>
        {
            vaultMenu.DropDownItems.Clear();
            foreach (var m in Vault.List()) { var mm = m; vaultMenu.DropDownItems.Add("🔒 " + m.Name, null, (_, _) => VaultHost.Open(mm, null)); }
            if (vaultMenu.DropDownItems.Count > 0) vaultMenu.DropDownItems.Add("-");
            vaultMenu.DropDownItems.Add("Nowy sejf…", null, (_, _) => VaultHost.CreateNew(null));
        };
        vaultMenu.DropDownItems.Add("(wczytywanie)");
        tm.Items.Add("Szukaj na pulpitach…   Ctrl+Alt+F", null, (_, _) => OpenSearch());
        tm.Items.Add("Dodaj aplikację…", null, (_, _) => AddApp(-1));
        tm.Items.Add("Ustawienia…", null, (_, _) => OpenSettings());
        tm.Items.Add("Pomoc…", null, (_, _) => OpenHelp());
        tm.Items.Add("-");
        tm.Items.Add("Zamknij", null, (_, _) => Close());
        tray.ContextMenuStrip = tm;
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ToggleVisible(); };

        timer.Tick += (_, _) => Tick();
        runTimer.Tick += (_, _) => PollRunning();
        SystemEvents.DisplaySettingsChanged += (_, _) => BeginInvoke(new Action(Reflow));
    }

    void ToggleVisible() { Visible = !Visible; if (Visible) { dirty = true; } }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ReloadIcons();
        Reflow();
        PollRunning();
        timer.Start(); runTimer.Start();
        ShellMenu.Set(cfg.ExplorerMenu);
        RefreshAutostartPath();
        Ipc.StartServer(msg => uiCtx.Post(_ => OnIpc(msg), null));
        foreach (var p in initialMove) pendingMove.Add(p);
        if (pendingMove.Count > 0) moveTimer.Start();
    }

    // ---- hotkey, polecenia z innych egzemplarzy, powiadomienia ----
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ApplyHotkey(cfg.SearchHotkey); }
    protected override void OnHandleDestroyed(EventArgs e) { try { UnregisterHotKey(Handle, HotkeyId); } catch { } base.OnHandleDestroyed(e); }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == HotkeyId) { OpenSearch(); return; }
        base.WndProc(ref m);
    }
    internal void ApplyHotkey(bool on)
    {
        if (!IsHandleCreated) return;
        UnregisterHotKey(Handle, HotkeyId);
        if (on) RegisterHotKey(Handle, HotkeyId, 0x1 | 0x2 | 0x4000, (uint)Keys.F);   // Alt + Ctrl + F
    }
    internal void ApplyExplorerMenu(bool on) { cfg.ExplorerMenu = on; cfg.Save(); ShellMenu.Set(on); }
    internal AutoCleaner Cleaner => cleaner;
    internal void Notify(string text)
    {
        try { tray.ShowBalloonTip(5000, Brand.Product, text, ToolTipIcon.Info); } catch { }
    }

    HelpForm helpForm;
    internal void OpenHelp(int topic = 0)
    {
        if (helpForm != null && !helpForm.IsDisposed) { helpForm.ShowTopic(topic); return; }
        helpForm = new HelpForm(topic);
        helpForm.Show();
    }

    internal void OpenSearch()
    {
        if (searchForm != null && !searchForm.IsDisposed) { searchForm.Activate(); return; }
        searchForm = new SearchForm(host, OpenHelp);
        searchForm.Show();
        searchForm.Activate();
    }

    void OnIpc(string msg)
    {
        if (msg == "QUIT") { Close(); return; }
        if (msg == "SHOW") { if (!Visible) ToggleVisible(); return; }
        if (msg.StartsWith("MOVE|")) { pendingMove.Add(msg.Substring(5)); moveTimer.Stop(); moveTimer.Start(); }
    }

    // zbieramy pliki z kilku wywołań menu Eksploratora (każdy plik to osobne uruchomienie) i pytamy raz
    async void FlushMove()
    {
        var paths = pendingMove.Where(p => File.Exists(p) || Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        pendingMove.Clear();
        if (paths.Count == 0) return;
        using var f = new PickDeskForm(host, paths);
        if (f.ShowDialog() != DialogResult.OK || f.Chosen == null) return;
        host.EnsureFolder(f.Chosen);
        var items = paths.Select(p => new DeskHost.DropItem(p, false, "")).ToList();
        await host.HandleDropAsync(f.Chosen, f.Chosen.Folder, items, f.LinkMode, null, this);
        Notify($"Pulpit „{f.Chosen.Name}”: gotowe.");
    }

    async void DropOnDesk(Desk d, IDataObject data, bool ctrl)
    {
        try
        {
            var items = DeskHost.ParseDrop(data);
            if (items.Count == 0) return;
            host.EnsureFolder(d);
            await host.HandleDropAsync(d, d.Folder, items, ctrl, null, this);
            Notify(ctrl ? $"Pulpit „{d.Name}”: dodano odnośniki." : $"Pulpit „{d.Name}”: przeniesiono elementy. Cofniesz to w oknie pulpitu.");
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, Brand.Product); }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Stop(); runTimer.Stop(); cleaner?.Stop();
        VaultHost.LockAll();
        tray.Visible = false; tray.Dispose();
        base.OnFormClosed(e);
    }

    // =============== układ ===============
    float Wid(Item it, float scale) => it.IsSep ? SepW : S * scale;

    Screen Scr()
    {
        foreach (var s in Screen.AllScreens) if (s.DeviceName == cfg.ScreenName) return s;
        return Screen.PrimaryScreen;
    }

    void Reflow()
    {
        var wa = Scr().WorkingArea;
        float scrLen = Horiz ? wa.Width : wa.Height;
        float baseTotal = 0;
        // jeśli ikon (z podpisami) jest za dużo, zmniejszamy je tak, aby pasek ZAWSZE mieścił się na ekranie
        labelsSuppressed = false;
        for (int pass = 0; pass < 2; pass++)
        {
            for (fit = 1f; ; fit -= 0.04f)
            {
                baseTotal = 0;
                foreach (var it in Items) baseTotal += Wid(it, 1);
                baseTotal += Gap * Math.Max(0, Items.Count - 1);
                if (baseTotal + 2 * Pad + (cfg.Zoom ? S * 1.5f : 0) <= scrLen - D(24) || fit <= 0.3f) break;
            }
            // podpisy przy bardzo małych ikonach i tak byłyby nieczytelne: chowamy je zamiast rozpychać pasek
            if (pass == 0 && Horiz && cfg.Labels == "always" && fit < 0.72f) labelsSuppressed = true; else break;
        }
        if (!Horiz && cfg.Labels == "always") { /* pionowy: podpisy zajmują szerokość, nie długość, więc wystarczy zmniejszanie */ }
        panelBase = baseTotal + 2 * Pad;
        mainLen = (int)Math.Min(scrLen, Math.Max(D(320), baseTotal + 2 * Pad + S * 3.2f));
        crossLen = EdgeGap + 2 * Pad + S + LB + LV + (int)Math.Max(S * (MaxZoom - 1), S * 0.45f) + (Horiz ? D(44) : D(230));
        W = Horiz ? mainLen : crossLen;
        H = Horiz ? crossLen : mainLen;
        int lim = OffsetLimit();
        cfg.Offset = Math.Max(-lim, Math.Min(lim, cfg.Offset));
        switch (cfg.Edge)
        {
            case "top": winX = wa.Left + (wa.Width - W) / 2 + cfg.Offset; winY = wa.Top; break;
            case "left": winX = wa.Left; winY = wa.Top + (wa.Height - H) / 2 + cfg.Offset; break;
            case "right": winX = wa.Right - W; winY = wa.Top + (wa.Height - H) / 2 + cfg.Offset; break;
            default: winX = wa.Left + (wa.Width - W) / 2 + cfg.Offset; winY = wa.Bottom - H; break;
        }
        SetBounds(winX, winY, W, H);
        if (bm == null || bm.Width != W || bm.Height != H) { bm?.Dispose(); bm = new Bitmap(W, H, PixelFormat.Format32bppPArgb); }
        DoLayout();
        dirty = true;
    }

    // (u,v): u = wzdłuż docka, v = od krawędzi ekranu do środka
    PointF ToUV(Point p) => cfg.Edge switch
    {
        "top" => new PointF(p.X, p.Y),
        "left" => new PointF(p.Y, p.X),
        "right" => new PointF(p.Y, W - p.X),
        _ => new PointF(p.X, H - p.Y),
    };
    PointF MapPt(float u, float v) => cfg.Edge switch
    {
        "top" => new PointF(u, v),
        "left" => new PointF(v, u),
        "right" => new PointF(W - v, u),
        _ => new PointF(u, H - v),
    };
    RectangleF MapRect(float u0, float v0, float u1, float v1)
    {
        var a = MapPt(u0, v0); var b = MapPt(u1, v1);
        return RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
    }

    void DoLayout()
    {
        Item drag = dragging && dragIdx >= 0 && dragIdx < Items.Count ? Items[dragIdx] : null;
        var others = Items.Where(i => i != drag).ToList();
        int ins = -1;
        if (drag != null)
        {
            float tot = others.Sum(o => Wid(o, o.Scale)) + Gap * Math.Max(0, others.Count - 1);
            float cu = mainLen / 2f - tot / 2f; int cnt = 0;
            foreach (var o in others) { float w = Wid(o, o.Scale); if (cu + w / 2 < dragU) cnt++; cu += w + Gap; }
            ins = cnt; dropIdx = cnt;
        }
        var seq = new List<(Item it, float w)>();
        for (int i = 0; i <= others.Count; i++)
        {
            if (i == ins) seq.Add((null, Wid(drag, 1)));
            if (i < others.Count) seq.Add((others[i], Wid(others[i], others[i].Scale)));
        }
        float total = seq.Sum(s => s.w) + Gap * Math.Max(0, seq.Count - 1);
        float u = mainLen / 2f - total / 2f;
        panelU0 = u - Pad; panelU1 = u + total + Pad;
        foreach (var (it, w) in seq)
        {
            if (it != null) { it.U0 = u; it.U1 = u + w; it.Size = it.IsSep ? S : w; it.Base = EdgeGap + Pad + LB; }
            u += w + Gap;
        }
    }

    int HitItem(float u, float v)
    {
        for (int i = 0; i < Items.Count; i++)
        {
            if (dragging && i == dragIdx) continue;
            var it = Items[i];
            if (u >= it.U0 - Gap / 2f && u <= it.U1 + Gap / 2f && v >= 0 && v <= (LV > 0 && !it.IsSep ? PanelV1 : it.Base + it.Size + D(4))) return i;
        }
        return -1;
    }

    // wypustka z logo: (tu0..tu1) wzdłuż docka, v od krawędzi ekranu do krawędzi panelu
    bool TabPill => Horiz && TabSpan(true).w <= (panelU1 - panelU0) - 2 * (D(18) + D(10) + D(6));
    (float u0, float u1, float w) TabSpan(bool pill)
    {
        if (pillTextW == 0) pillTextW = TextRenderer.MeasureText(Brand.Product, new Font("Segoe UI Semibold", 15f, FontStyle.Regular, GraphicsUnit.Pixel)).Width;
        float ls = D(34), w = D(10) + ls + D(10) + (pill ? D(8) + pillTextW * Dpi + D(24) : 0);
        float mid = (panelU0 + panelU1) / 2f;
        return (mid - w / 2, mid + w / 2, w);
    }
    bool OnLogo(float u, float v)
    {
        var (u0, u1, _) = TabSpan(TabPill);
        return u >= u0 && u <= u1 && v >= 0 && v <= EdgeGap;
    }

    bool OnPanel(float u, float v) => u >= panelU0 && u <= panelU1 && v >= EdgeGap - D(4) && v <= PanelV1 + D(4);

    // =============== pętla ===============
    void Tick()
    {
        if (!Visible || bm == null) return;
        var cp = Cursor.Position;
        var uv = ToUV(new Point(cp.X - winX, cp.Y - winY));
        bool inside = false;

        if (!dragging && !bgDragging && !menuOpen)
        {
            inside = OnPanel(uv.X, uv.Y) || HitItem(uv.X, uv.Y) >= 0;
            if (cp.X < winX || cp.Y < winY || cp.X >= winX + W || cp.Y >= winY + H) inside = false;
            // kursor musi być NAD oknem docka: jeśli w tym miejscu jest okno innej aplikacji (np. pełnoekranowe), dok nie reaguje
            if (inside && !CursorOverDock(cp)) inside = false;
            int h = inside ? HitItem(uv.X, uv.Y) : -1;
            if (h != hoverIdx) { hoverIdx = h; dirty = true; }
        }
        else if (dragging) { hoverIdx = -1; }

        {
            bool lh = !dragging && !bgDragging && !menuOpen && CursorOverDock(cp) && cp.X >= winX && cp.Y >= winY && cp.X < winX + W && cp.Y < winY + H && OnLogo(uv.X, uv.Y);
            if (lh != logoHover) { logoHover = lh; dirty = true; }
        }

        DesksHover();

        float sigma = S * 1.0f;
        foreach (var it in Items)
        {
            float target = 1f;
            if (cfg.Zoom && inside && !it.IsSep && !dragging)
            {
                float d = uv.X - (it.U0 + it.U1) / 2f;
                target = 1f + (MaxZoom - 1f) * (float)Math.Exp(-d * d / (2 * sigma * sigma));
            }
            float diff = target - it.Scale;
            if (Math.Abs(diff) > 0.003f) { it.Scale += diff * 0.38f; dirty = true; }
            else if (it.Scale != target) { it.Scale = target; dirty = true; }
            if (it.BounceStart != DateTime.MinValue)
            {
                if ((DateTime.Now - it.BounceStart).TotalSeconds > 1.0) it.BounceStart = DateTime.MinValue;
                dirty = true;
            }
        }
        if (dragging) dirty = true;
        if (dirty) { DoLayout(); Render(); dirty = false; }
    }

    bool CursorOverDock(Point cp)
    {
        try
        {
            var h = WindowFromPoint(new POINT { x = cp.X, y = cp.Y });
            if (h == IntPtr.Zero) return false;
            var root = GetAncestor(h, 2);   // GA_ROOT
            return h == Handle || root == Handle;
        }
        catch { return true; }
    }

    // =============== menu "Pulpity" po najechaniu ===============
    bool OnDesksIcon => hoverIdx >= 0 && hoverIdx < Items.Count && Items[hoverIdx].Kind == "desks";

    void DesksHover()
    {
        if (!OnDesksIcon)
        {
            desksHoverSince = DateTime.MinValue;
            if (popup == null) popupSuppressed = false;
            return;
        }
        if (desksHoverSince == DateTime.MinValue) desksHoverSince = DateTime.Now;
        if (popup == null && !popupSuppressed && !dragging && (DateTime.Now - desksHoverSince).TotalMilliseconds > 280) ShowDesksPopup();
    }

    void ShowDesksPopup()
    {
        if (popup != null) return;
        var it = Items.FirstOrDefault(i => i.Kind == "desks");
        if (it == null) return;
        var p = new DeskPopup(host, Dpi, () => OnDesksIcon,
            d => host.OpenDesk(d), async d => await Workspace.RunAsync(host, d, this), OpenSearch, OpenCleanup, () => OpenSettings(1),
            m => VaultHost.Open(m, null), () => VaultHost.CreateNew(null));
        p.OnDropDesk = DropOnDesk;
        float vOut = it.Base + it.Size + D(12);
        float uc = (it.U0 + it.U1) / 2f;
        var pt = MapPt(uc, vOut);
        int x, y;
        switch (cfg.Edge)
        {
            case "top": x = winX + (int)pt.X - p.Width / 2; y = winY + (int)pt.Y; break;
            case "left": x = winX + (int)pt.X; y = winY + (int)pt.Y - p.Height / 2; break;
            case "right": x = winX + (int)pt.X - p.Width; y = winY + (int)pt.Y - p.Height / 2; break;
            default: x = winX + (int)pt.X - p.Width / 2; y = winY + (int)pt.Y - p.Height; break;
        }
        var wa = Scr().WorkingArea;
        x = Math.Max(wa.Left + 4, Math.Min(wa.Right - p.Width - 4, x));
        y = Math.Max(wa.Top + 4, Math.Min(wa.Bottom - p.Height - 4, y));
        p.Location = new Point(x, y);
        p.FormClosed += (_, _) => { if (popup == p) { popup = null; popupSuppressed = p.ClosedByClick; dirty = true; } };
        popup = p;
        p.Show();
        dirty = true;
    }

    void OpenCleanup()
    {
        var f = new CleanupForm(host);
        f.FormClosed += (_, _) => f.Dispose();
        f.Show();
    }

    // =============== rysowanie ===============
    void Render()
    {
        using (var g = Graphics.FromImage(bm))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // panel z cieniem
            var pr = MapRect(panelU0, EdgeGap, panelU1, PanelV1);
            float rad = Math.Min(D(18), Math.Min(pr.Width, pr.Height) / 2f);
            for (int i = 5; i >= 1; i--)
            {
                var sr = RectangleF.Inflate(pr, i * 2, i * 2);
                using var sp = Icons.Round(sr, rad + i * 2);
                using var sb = new SolidBrush(Color.FromArgb(10, 0, 0, 0));
                g.FillPath(sb, sp);
            }
            bool pill = TabPill;
            var (tu0, tu1, _) = TabSpan(pill);
            using (var path = PanelPath(rad, tu0, tu1))
            {
                var gr = MapRect(panelU0, D(2), panelU1, PanelV1);
                using var fill = new LinearGradientBrush(gr, Color.FromArgb(205, 58, 62, 76), Color.FromArgb(205, 26, 28, 36), Horiz ? 90f : 0f) { WrapMode = WrapMode.TileFlipXY };
                g.FillPath(fill, path);
                using var pen = new Pen(Color.FromArgb(95, 255, 255, 255), 1.2f);
                g.DrawPath(pen, path);
            }

            // logo MrPrompt Deck na wypustce, na środku krawędzi (klik = O programie)
            if (logoBmp != null)
            {
                float ls = D(34) * (logoHover ? 1.08f : 1f), lu = tu0 + D(10) + D(34) / 2f, lv = D(2) + (EdgeGap - D(2) - D(4)) / 2f + D(1);
                g.DrawImage(logoBmp, MapRect(lu - ls / 2, lv - ls / 2, lu + ls / 2, lv + ls / 2));
                if (pill)
                {
                    float pu0 = tu0 + D(10) + D(34) + D(8), pu1 = tu1 - D(10), ph = D(26);
                    var prc = MapRect(pu0, lv - ph / 2, pu1, lv + ph / 2);
                    using (var pp = Icons.Round(prc, ph / 2f))
                    {
                        using var pb = new SolidBrush(Color.FromArgb(235, 20, 22, 30)); g.FillPath(pb, pp);
                        using var ppen = new Pen(Color.FromArgb(milliAlpha(logoHover), 150, 160, 255), 1.2f); g.DrawPath(ppen, pp);
                    }
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    using var pf = new Font("Segoe UI Semibold", 15f * Dpi, FontStyle.Regular, GraphicsUnit.Pixel);
                    var psf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                    g.DrawString(Brand.Product, pf, Brushes.White, prc, psf);
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                }
            }

            // ikony
            for (int i = 0; i < Items.Count; i++)
            {
                if (dragging && i == dragIdx) continue;
                DrawItem(g, Items[i], 1f, 0f);
            }
            if (LabelsOn) DrawStaticLabels(g);

            // podpis po najechaniu (przy stałych podpisach tylko, gdy nazwa jest skrócona)
            if (!dragging && hoverIdx >= 0 && hoverIdx < Items.Count && !Items[hoverIdx].IsSep && !menuOpen && popup == null
                && (!LabelsOn || (Horiz && LabelTruncated(g, Items[hoverIdx]))))
            {
                var it = Items[hoverIdx];
                string t = it.Name + (it.Running ? "  ●" : "");
                DrawLabel(g, t, (it.U0 + it.U1) / 2f, it.Base + it.Size + D(8) + Bounce(it));
            }
            else if (logoHover && !pill && !dragging && !menuOpen && popup == null)
                DrawLabel(g, Brand.Product + " – o programie", (tu0 + tu1) / 2f, EdgeGap + D(6));

            // przeciągana ikona
            if (dragging && dragIdx >= 0 && dragIdx < Items.Count)
            {
                var it = Items[dragIdx];
                float size = it.IsSep ? S : S * 1.12f;
                float vc = Math.Max(EdgeGap + Pad + S / 2f, dragV);
                var rc = MapRect(dragU - size / 2, vc - size / 2, dragU + size / 2, vc + size / 2);
                DrawItemAt(g, it, rc, removing ? 0.45f : 0.92f);
                if (removing) DrawLabel(g, "Puść, aby usunąć z docka", dragU, vc + size / 2 + D(8));
            }
        }
        Push();
    }

    static int milliAlpha(bool hot) => hot ? 200 : 90;

    // obrys panelu razem z wypustką na logo (wklęsłe łuki przy styku), liczony w osiach (u,v) i mapowany na ekran
    GraphicsPath PanelPath(float rad, float tu0, float tu1)
    {
        float u0 = panelU0, u1 = panelU1, vA = EdgeGap, vB = PanelV1, vT = D(2), tr = D(14), f = D(10);
        var pts = new List<PointF>();
        void Arc(float cu, float cv, float r, float a0, float a1)
        {
            for (int i = 0; i <= 10; i++)
            {
                double a = (a0 + (a1 - a0) * i / 10f) * Math.PI / 180.0;
                pts.Add(MapPt(cu + r * (float)Math.Cos(a), cv + r * (float)Math.Sin(a)));
            }
        }
        bool tab = tu1 - tu0 > 2 * (tr + f) && tu0 - f > u0 + rad && tu1 + f < u1 - rad;
        Arc(u1 - rad, vB - rad, rad, 90, 0);
        Arc(u1 - rad, vA + rad, rad, 0, -90);
        if (tab)
        {
            Arc(tu1 + f, vA - f, f, 90, 180);
            Arc(tu1 - tr, vT + tr, tr, 0, -90);
            Arc(tu0 + tr, vT + tr, tr, -90, -180);
            Arc(tu0 - f, vA - f, f, 0, 90);
        }
        Arc(u0 + rad, vA + rad, rad, -90, -180);
        Arc(u0 + rad, vB - rad, rad, 180, 90);
        var gp = new GraphicsPath();
        gp.AddPolygon(pts.ToArray());
        return gp;
    }

    // ---- stałe podpisy pod (lub obok) ikon ----
    Font LabelFont() => new Font("Segoe UI Semibold", 12.5f * Dpi, FontStyle.Regular, GraphicsUnit.Pixel);

    // skrócona nazwa do stałego podpisu: bez „Folder: ” i „MrPrompt ”; folder o takiej samej nazwie jak program dostaje dopisek
    string ShortName(Item it)
    {
        var n = it.Name ?? "";
        bool fol = n.StartsWith("Folder: ", StringComparison.OrdinalIgnoreCase);
        if (fol) n = n.Substring(8);
        if (n.StartsWith("MrPrompt ", StringComparison.OrdinalIgnoreCase) && n.Length > 12) n = n.Substring(9);
        if (it.Kind == "folder" && Items.Any(o => o != it && o.Kind != "folder" && !o.IsSep && string.Equals(ShortNameBase(o), n, StringComparison.OrdinalIgnoreCase))) n += " (folder)";
        return n;
    }
    static string ShortNameBase(Item it)
    {
        var n = it.Name ?? "";
        if (n.StartsWith("Folder: ", StringComparison.OrdinalIgnoreCase)) n = n.Substring(8);
        if (n.StartsWith("MrPrompt ", StringComparison.OrdinalIgnoreCase) && n.Length > 12) n = n.Substring(9);
        return n;
    }

    RectangleF LabelRect(Item it)
    {
        if (Horiz)
        {
            float cu = (it.U0 + it.U1) / 2f, w = S + Gap - D(2);
            return MapRect(cu - w / 2, EdgeGap + D(6), cu + w / 2, EdgeGap + D(6) + D(28));
        }
        float v0 = it.Base + it.Size + D(8), v1 = PanelV1 - Pad;
        float u0 = (it.U0 + it.U1) / 2f - Math.Max(D(14), S / 2f), u1 = (it.U0 + it.U1) / 2f + Math.Max(D(14), S / 2f);
        return MapRect(u0, v0, u1, Math.Max(v0 + 1, v1));
    }

    bool LabelTruncated(Graphics g, Item it)
    {
        using var f = LabelFont();
        var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter };
        float w = Horiz ? S + Gap - D(2) : LabW, h = Horiz ? D(28) : S;
        var nm = ShortName(it);
        g.MeasureString(nm, f, new SizeF(w, h), sf, out int fitCh, out _);
        return fitCh < nm.Length || nm != it.Name;
    }

    void DrawStaticLabels(Graphics g)
    {
        using var f = LabelFont();
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;   // ClearType na przezroczystym tle daje kolorowe obwódki
        using var br = new SolidBrush(Color.White);
        var sf = new StringFormat
        {
            Alignment = Horiz ? StringAlignment.Center : cfg.Edge == "right" ? StringAlignment.Far : StringAlignment.Near,
            LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter
        };
        for (int i = 0; i < Items.Count; i++)
        {
            var it = Items[i];
            if (it.IsSep || (dragging && i == dragIdx) || string.IsNullOrEmpty(it.Name)) continue;
            var r = LabelRect(it);
            if (r.Width < D(20) || r.Height < D(10)) continue;
            g.DrawString(ShortName(it), f, br, r, sf);
        }
    }

    float Bounce(Item it)
    {
        if (it.BounceStart == DateTime.MinValue) return 0;
        double t = (DateTime.Now - it.BounceStart).TotalSeconds;
        if (t > 1.0) return 0;
        return (float)(S * 0.3 * Math.Abs(Math.Sin(t * Math.PI * 3)) * (1 - t));
    }

    void DrawItem(Graphics g, Item it, float alpha, float dv)
    {
        float v0 = it.Base + Bounce(it) + dv;
        if (it.IsSep)
        {
            float c = (it.U0 + it.U1) / 2f;
            using var pen = new Pen(Color.FromArgb(90, 255, 255, 255), 1.5f);
            g.DrawLine(pen, MapPt(c, it.Base + S * 0.1f), MapPt(c, it.Base + S * 0.9f));
            return;
        }
        var rc = MapRect(it.U0, v0, it.U1, v0 + it.Size);
        DrawItemAt(g, it, rc, alpha);
        if (it.Running)
        {
            var p = MapPt((it.U0 + it.U1) / 2f, LB > 0 ? it.Base - D(5) : EdgeGap + D(5));
            float r = Math.Max(2f, D(2) + 0.5f);
            using var br = new SolidBrush(Color.FromArgb(235, 230, 235, 245));
            g.FillEllipse(br, p.X - r, p.Y - r, 2 * r, 2 * r);
        }
    }

    void DrawItemAt(Graphics g, Item it, RectangleF rc, float alpha)
    {
        if (it.IsSep)
        {
            var c = new PointF(rc.X + rc.Width / 2, rc.Y + rc.Height / 2);
            using var pen = new Pen(Color.FromArgb((int)(120 * alpha), 255, 255, 255), 2f);
            if (Horiz) g.DrawLine(pen, c.X, rc.Y, c.X, rc.Bottom); else g.DrawLine(pen, rc.X, c.Y, rc.Right, c.Y);
            return;
        }
        if (it.Img == null) return;
        if (alpha >= 0.99f) { g.DrawImage(it.Img, rc); return; }
        var cm = new ColorMatrix { Matrix33 = alpha };
        using var ia = new ImageAttributes();
        ia.SetColorMatrix(cm);
        g.DrawImage(it.Img, Rectangle.Round(rc), 0, 0, it.Img.Width, it.Img.Height, GraphicsUnit.Pixel, ia);
    }

    void DrawLabel(Graphics g, string text, float u, float vTop)
    {
        using var f = new Font("Segoe UI", 10f * Dpi * 0.9f, FontStyle.Regular, GraphicsUnit.Pixel);
        var sz = g.MeasureString(text, f);
        float w = sz.Width + D(18), h = sz.Height + D(8);
        PointF c = Horiz ? MapPt(u, vTop + h / 2f) : MapPt(u, vTop + w / 2f);
        var r = new RectangleF(c.X - w / 2, c.Y - h / 2, w, h);
        if (r.X < 2) r.X = 2; if (r.Right > W - 2) r.X = W - 2 - w;
        if (r.Y < 2) r.Y = 2; if (r.Bottom > H - 2) r.Y = H - 2 - h;
        using var p = Icons.Round(r, h / 2f);
        using var br = new SolidBrush(Color.FromArgb(235, 22, 24, 32));
        g.FillPath(br, p);
        using var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1f);
        g.DrawPath(pen, p);
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(text, f, Brushes.White, r, sf);
    }

    unsafe void Push()
    {
        if (dib == IntPtr.Zero || dibW != W || dibH != H)
        {
            if (dib != IntPtr.Zero) { SelectObject(memDC, oldObj); DeleteObject(dib); }
            if (memDC == IntPtr.Zero) memDC = CreateCompatibleDC(IntPtr.Zero);
            var bi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = W, biHeight = -H, biPlanes = 1, biBitCount = 32 };
            dib = CreateDIBSection(memDC, ref bi, 0, out dibBits, IntPtr.Zero, 0);
            oldObj = SelectObject(memDC, dib);
            dibW = W; dibH = H;
        }
        var bd = bm.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        Buffer.MemoryCopy((void*)bd.Scan0, (void*)dibBits, (long)W * H * 4, (long)W * H * 4);
        bm.UnlockBits(bd);

        var scr = GetDC(IntPtr.Zero);
        var dst = new POINT { x = winX, y = winY };
        var size = new SIZE { cx = W, cy = H };
        var src = new POINT { x = 0, y = 0 };
        var bf = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
        UpdateLayeredWindow(Handle, scr, ref dst, ref size, memDC, ref src, 0, ref bf, ULW_ALPHA);
        ReleaseDC(IntPtr.Zero, scr);
    }

    // =============== ikony i procesy ===============
    void ReloadIcons()
    {
        foreach (var it in Items) { it.Img?.Dispose(); it.Img = it.IsSep ? null : Icons.Make(it); }
        logoBmp ??= Icons.Logo();
        dirty = true;
    }

    void PollRunning()
    {
        try
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses()) { try { names.Add(p.ProcessName); } catch { } p.Dispose(); }
            foreach (var it in Items)
            {
                bool r = (it.Kind == "app" || it.Kind == "file") && it.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                         && names.Contains(System.IO.Path.GetFileNameWithoutExtension(it.Path));
                if (r != it.Running) { it.Running = r; dirty = true; }
            }
        }
        catch { }
    }

    void Launch(Item it)
    {
        try
        {
            it.BounceStart = DateTime.Now;
            dirty = true;
            switch (it.Kind)
            {
                case "folder":
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{it.Path}\"") { UseShellExecute = true });
                    break;
                case "settings":
                    OpenSettings();
                    break;
                case "desks":
                    popupSuppressed = false; ShowDesksPopup();
                    break;
                case "url":
                case "brand":
                    Process.Start(new ProcessStartInfo(it.Path) { UseShellExecute = true });
                    break;
                default:
                    if (it.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && TryFocus(it.Path)) break;
                    var psi = new ProcessStartInfo(it.Path) { UseShellExecute = true, Arguments = it.Args ?? "" };
                    var dir = System.IO.Path.GetDirectoryName(it.Path);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) psi.WorkingDirectory = dir;
                    Process.Start(psi);
                    break;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("Nie udało się uruchomić:\n" + it.Path + "\n\n" + ex.Message, "MrPrompt Deck");
        }
    }

    static bool TryFocus(string exe)
    {
        try
        {
            foreach (var p in Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(exe)))
            {
                var h = p.MainWindowHandle;
                if (h != IntPtr.Zero)
                {
                    if (IsIconic(h)) ShowWindow(h, 9);
                    SetForegroundWindow(h);
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    static void OpenFolder(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true }); } catch { }
    }

    // =============== mysz ===============
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var uv = ToUV(e.Location);
        int idx = HitItem(uv.X, uv.Y);
        if (e.Button == MouseButtons.Right) { ShowMenu(idx); return; }
        if (e.Button != MouseButtons.Left) return;
        pressScreen = Cursor.Position;
        if (idx < 0 && OnLogo(uv.X, uv.Y)) { logoPress = true; return; }
        if (idx >= 0) pressIdx = idx;
        else if (OnPanel(uv.X, uv.Y))
        {
            bgPress = true;
            bgPressMain = Horiz ? pressScreen.X : pressScreen.Y;
            bgPressOffset = cfg.Offset;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Button != MouseButtons.Left) return;
        var cp = Cursor.Position;
        double dist = Math.Sqrt(Math.Pow(cp.X - pressScreen.X, 2) + Math.Pow(cp.Y - pressScreen.Y, 2));
        if (pressIdx >= 0 && !dragging && dist > D(7))
        {
            dragging = true; dragIdx = pressIdx; Capture = true;
            foreach (var it in Items) it.Scale = 1f;
        }
        if (dragging)
        {
            var uv = ToUV(e.Location);
            dragU = uv.X; dragV = uv.Y;
            removing = uv.Y > PanelV1 + D(55) && Items[dragIdx].Kind != "settings" && Items[dragIdx].Kind != "desks" && Items[dragIdx].Kind != "brand";
            dirty = true;
        }
        else if (bgPress && dist > D(5))
        {
            bgDragging = true; Capture = true;
            MoveDock(cp);
        }
    }

    void MoveDock(Point cp)
    {
        var scr = Screen.FromPoint(cp);
        var wa = scr.WorkingArea;
        int dL = cp.X - wa.Left, dR = wa.Right - cp.X, dT = cp.Y - wa.Top, dB = wa.Bottom - cp.Y;
        int m = Math.Min(Math.Min(dL, dR), Math.Min(dT, dB));
        string edge = m == dB ? "bottom" : m == dT ? "top" : m == dL ? "left" : "right";
        bool changed = edge != cfg.Edge || scr.DeviceName != cfg.ScreenName;
        cfg.Edge = edge; cfg.ScreenName = scr.DeviceName;
        int main = Horiz ? cp.X : cp.Y;
        if (changed)
        {
            int center = Horiz ? wa.Left + wa.Width / 2 : wa.Top + wa.Height / 2;
            cfg.Offset = main - center;
            bgPressMain = main; bgPressOffset = cfg.Offset;
        }
        else cfg.Offset = bgPressOffset + (main - bgPressMain);
        Reflow();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        try
        {
            if (dragging)
            {
                var item = Items[dragIdx];
                if (removing) Items.Remove(item);
                else
                {
                    Items.Remove(item);
                    Items.Insert(Math.Max(0, Math.Min(Items.Count, dropIdx)), item);
                }
                cfg.Save();
                dragging = false; dragIdx = -1; removing = false;
                Reflow();
            }
            else if (logoPress) { var uv0 = ToUV(e.Location); if (OnLogo(uv0.X, uv0.Y)) OpenSettings(4); }
            else if (bgDragging) { cfg.Save(); }
            else if (pressIdx >= 0)
            {
                var uv = ToUV(e.Location);
                int idx = HitItem(uv.X, uv.Y);
                if (idx == pressIdx && !Items[idx].IsSep) Launch(Items[idx]);
            }
        }
        finally
        {
            pressIdx = -1; logoPress = false; bgPress = false; bgDragging = false; dragging = false; Capture = false; dirty = true;
        }
    }

    // =============== przeciąganie plików z Eksploratora ===============
    protected override void OnDragEnter(DragEventArgs e)
    {
        e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
    }
    protected override void OnDragOver(DragEventArgs e)
    {
        var pt = PointToClient(new Point(e.X, e.Y));
        var uv = ToUV(pt);
        int idx = HitItem(uv.X, uv.Y);
        bool onDesks = idx >= 0 && Items[idx].Kind == "desks";
        bool has = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent("MrPromptDeck.Items");
        e.Effect = onDesks && has ? DragDropEffects.Move : e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
    }
    protected override void OnDragDrop(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        var pt = PointToClient(new Point(e.X, e.Y));
        var uv = ToUV(pt);
        int hit = HitItem(uv.X, uv.Y);
        if (hit >= 0 && Items[hit].Kind == "desks")
        {
            // pliki upuszczone na samą ikonę: pokazujemy listę pulpitów, żeby wybrać właściwy
            Notify("Upuść pliki na wybrany pulpit z listy, która wysuwa się nad ikoną „Pulpity”.");
            return;
        }
        int at = Items.Count(i => (i.U0 + i.U1) / 2f < uv.X);
        foreach (var f in files) { AddPath(f, at); at++; }
    }

    void AddPath(string p, int at)
    {
        var it = new Item { Path = p, Name = System.IO.Path.GetFileNameWithoutExtension(p.TrimEnd('\\', '/')) };
        if (Directory.Exists(p)) { it.Kind = "folder"; it.Name = new DirectoryInfo(p).Name; }
        else if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) it.Kind = "app";
        else it.Kind = "file";
        InsertItem(it, at);
    }

    void InsertItem(Item it, int at)
    {
        if (at < 0 || at > Items.Count) at = Items.Count;
        it.Img = it.IsSep ? null : Icons.Make(it);
        Items.Insert(at, it);
        cfg.Save(); Reflow();
        PollRunning();
    }

    // =============== menu ===============
    void ShowMenu(int idx)
    {
        var m = new ContextMenuStrip { ShowImageMargin = false };
        m.Opened += (_, _) => { menuOpen = true; hoverIdx = -1; dirty = true; };
        m.Closed += (_, _) => { menuOpen = false; dirty = true; };
        if (idx >= 0)
        {
            var it = Items[idx];
            if (it.Kind == "desks")
            {
                var o = m.Items.Add("Zarządzaj pulpitami…", null, (_, _) => OpenSettings(1));
                o.Font = new Font(o.Font, FontStyle.Bold);
                m.Items.Add("Posprzątaj pulpit Windows…", null, (_, _) => OpenCleanup());
                m.Items.Add("-");
            }
            else if (it.Kind == "settings")
            {
                var o = m.Items.Add("Ustawienia…", null, (_, _) => OpenSettings());
                o.Font = new Font(o.Font, FontStyle.Bold);
                m.Items.Add("-");
            }
            else if (it.Kind == "brand")
            {
                var o = m.Items.Add("Otwórz w przeglądarce", null, (_, _) => Launch(it));
                o.Font = new Font(o.Font, FontStyle.Bold);
                m.Items.Add(new ToolStripMenuItem("Ta ikona jest stała (nie można jej usunąć)") { Enabled = false });
                m.Items.Add("-");
            }
            else if (!it.IsSep)
            {
                var open = m.Items.Add("Otwórz", null, (_, _) => Launch(it));
                open.Font = new Font(open.Font, FontStyle.Bold);
                if (!string.IsNullOrEmpty(it.Folder) && Directory.Exists(it.Folder))
                    m.Items.Add("Otwórz folder projektu", null, (_, _) => OpenFolder(it.Folder));
                if (it.Kind == "app" || it.Kind == "file")
                    m.Items.Add("Pokaż plik w Eksploratorze", null, (_, _) =>
                    {
                        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{it.Path}\"") { UseShellExecute = true }); } catch { }
                    });
                m.Items.Add("-");
                m.Items.Add("Edytuj…", null, (_, _) => EditItem(it));
                m.Items.Add("Zmień ikonę…", null, (_, _) => ChangeIcon(it));
                if (!string.IsNullOrEmpty(it.Icon)) m.Items.Add("Przywróć ikonę domyślną", null, (_, _) => { it.Icon = ""; ReloadIcons(); cfg.Save(); });
            }
            if (it.Kind != "settings" && it.Kind != "desks" && it.Kind != "brand")
            {
                m.Items.Add(it.IsSep ? "Usuń odstęp" : "Usuń z docka", null, (_, _) => { Items.Remove(it); cfg.Save(); Reflow(); });
                m.Items.Add("-");
            }
        }
        m.Items.Add("Dodaj aplikację lub plik…", null, (_, _) => AddApp(idx >= 0 ? idx + 1 : -1));
        m.Items.Add("Dodaj folder…", null, (_, _) => AddFolder(idx >= 0 ? idx + 1 : -1));
        m.Items.Add("Dodaj adres www…", null, (_, _) => AddUrl(idx >= 0 ? idx + 1 : -1));
        m.Items.Add("Dodaj odstęp", null, (_, _) => InsertItem(new Item { Kind = "sep" }, idx >= 0 ? idx + 1 : -1));
        m.Items.Add("-");

        var pos = new ToolStripMenuItem("Pozycja na ekranie");
        foreach (var (key, label) in new[] { ("bottom", "Dół"), ("top", "Góra"), ("left", "Lewo"), ("right", "Prawo") })
        {
            var mi = new ToolStripMenuItem(label) { Checked = cfg.Edge == key };
            mi.Click += (_, _) => { cfg.Edge = key; cfg.Offset = 0; cfg.Save(); Reflow(); };
            pos.DropDownItems.Add(mi);
        }
        pos.DropDownItems.Add("-");
        pos.DropDownItems.Add("Wyśrodkuj", null, (_, _) => { cfg.Offset = 0; cfg.Save(); Reflow(); });
        pos.DropDownItems.Add(new ToolStripMenuItem("Albo przeciągnij tło docka myszą") { Enabled = false });
        m.Items.Add(pos);

        var size = new ToolStripMenuItem("Rozmiar ikon");
        foreach (var (px, label) in new[] { (40, "Mały"), (56, "Średni"), (72, "Duży"), (92, "Bardzo duży") })
        {
            var mi = new ToolStripMenuItem(label) { Checked = cfg.IconSize == px };
            mi.Click += (_, _) => { cfg.IconSize = px; cfg.Save(); Reflow(); };
            size.DropDownItems.Add(mi);
        }
        m.Items.Add(size);

        var labs = new ToolStripMenuItem("Podpisy ikon");
        foreach (var (key, label) in new[] { ("hover", "Tylko po najechaniu myszą"), ("always", "Zawsze widoczne") })
        {
            var mi = new ToolStripMenuItem(label) { Checked = cfg.Labels == key };
            mi.Click += (_, _) => ApplyLabels(key);
            labs.DropDownItems.Add(mi);
        }
        m.Items.Add(labs);

        var zoom = new ToolStripMenuItem("Powiększanie po najechaniu") { Checked = cfg.Zoom };
        zoom.Click += (_, _) => { cfg.Zoom = !cfg.Zoom; cfg.Save(); Reflow(); };
        m.Items.Add(zoom);
        var top = new ToolStripMenuItem("Zawsze na wierzchu") { Checked = cfg.Topmost };
        top.Click += (_, _) => { cfg.Topmost = !cfg.Topmost; TopMost = cfg.Topmost; cfg.Save(); };
        m.Items.Add(top);
        var auto = new ToolStripMenuItem("Uruchamiaj razem z Windows") { Checked = IsAutostart() };
        auto.Click += (_, _) => SetAutostart(!IsAutostart());
        m.Items.Add(auto);
        m.Items.Add("-");
        m.Items.Add("Przywróć listę domyślną…", null, (_, _) =>
        {
            if (MessageBox.Show("Zastąpić obecną listę ikon listą domyślną (tylko Pulpity, Ustawienia oraz stałe ikony GitHub i strony)? Twoje własne ikony znikną z paska.", "MrPrompt Deck", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Items.Clear(); Items.AddRange(Config.Seed()); ReloadIcons(); cfg.Save(); Reflow(); PollRunning();
        });
        m.Items.Add("Pomoc…", null, (_, _) => OpenHelp());
        m.Items.Add("Ustawienia…", null, (_, _) => OpenSettings());
        m.Items.Add("Zamknij", null, (_, _) => Close());
        m.Show(Cursor.Position);
    }

    // ---- ustawienia (okno) ----
    SettingsForm settingsForm;
    void OpenSettings(int tab = 0)
    {
        if (settingsForm != null && !settingsForm.IsDisposed) { settingsForm.ShowTab(tab); return; }
        settingsForm = new SettingsForm(this, cfg, host, tab);
        settingsForm.Show();
    }
    internal void RestartApp()
    {
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & start \"\" \"" + Environment.ProcessPath + "\"") { CreateNoWindow = true, UseShellExecute = false });
        }
        catch { }
        Close();
    }
    internal void ApplyEdge(string edge) { cfg.Edge = edge; cfg.Offset = 0; cfg.Save(); Reflow(); }
    internal void ApplyOffset(int off) { cfg.Offset = off; cfg.Save(); Reflow(); }
    internal void ApplyScreen(string name) { cfg.ScreenName = name; cfg.Offset = 0; cfg.Save(); Reflow(); }
    internal void ApplyTopmost(bool on) { cfg.Topmost = on; TopMost = on; cfg.Save(); }
    internal void ApplySize(int px) { cfg.IconSize = px; cfg.Save(); Reflow(); }
    internal void ApplyLabels(string mode) { cfg.Labels = mode == "always" ? "always" : "hover"; cfg.Save(); Reflow(); }
    internal void ApplyZoom(bool on) { cfg.Zoom = on; cfg.Save(); Reflow(); }
    internal int OffsetLimit() { var wa = Scr().WorkingArea; return Math.Max(0, (int)(((Horiz ? wa.Width : wa.Height) - panelBase - D(12)) / 2)); }
    internal static bool Autostart { get => IsAutostart(); set => SetAutostart(value); }

    void EditItem(Item it)
    {
        using var f = new EditForm(it, false);
        if (f.ShowDialog() == DialogResult.OK) { ReloadIcons(); cfg.Save(); Reflow(); PollRunning(); }
    }

    void ChangeIcon(Item it)
    {
        using var d = new OpenFileDialog { Filter = "Obrazy i ikony|*.png;*.ico;*.jpg;*.jpeg;*.bmp|Wszystkie pliki|*.*" };
        if (d.ShowDialog() != DialogResult.OK) return;
        it.Icon = d.FileName; ReloadIcons(); cfg.Save();
    }

    void AddApp(int at)
    {
        using var d = new OpenFileDialog { Filter = "Programy i pliki|*.exe;*.bat;*.cmd;*.lnk|Wszystkie pliki|*.*", Title = "Wybierz aplikację lub plik" };
        if (d.ShowDialog() == DialogResult.OK) AddPath(d.FileName, at);
    }
    void AddFolder(int at)
    {
        using var d = new FolderBrowserDialog { Description = "Wybierz folder" };
        if (d.ShowDialog() == DialogResult.OK) AddPath(d.SelectedPath, at);
    }
    void AddUrl(int at)
    {
        var it = new Item { Kind = "url", Path = "https://" };
        using var f = new EditForm(it, true);
        if (f.ShowDialog() == DialogResult.OK) InsertItem(it, at);
    }

    // =============== autostart ===============
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "MrPromptDeck", OldRunName = "MrPromptDock";
    static bool IsAutostart()
    {
        try { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(RunName) != null; } catch { return false; }
    }
    // po zmianie nazwy programu: stary wpis autostartu (wskazujący MrPromptDock.exe) zamieniamy na nowy
    public static void MigrateAutostart()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (k?.GetValue(OldRunName) != null) { k.DeleteValue(OldRunName, false); k.SetValue(RunName, "\"" + Environment.ProcessPath + "\""); }
        }
        catch { }
    }
    public static void RemoveAutostart()
    {
        try { using var k = Registry.CurrentUser.OpenSubKey(RunKey, true); k?.DeleteValue(RunName, false); k?.DeleteValue(OldRunName, false); } catch { }
    }
    // po aktualizacji/instalacji w nowym miejscu wpis autostartu ma wskazywać na bieżący plik programu
    static void RefreshAutostartPath()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
            var cur = k?.GetValue(RunName) as string;
            var want = "\"" + Environment.ProcessPath + "\"";
            if (cur != null && !string.Equals(cur, want, StringComparison.OrdinalIgnoreCase)) k.SetValue(RunName, want);
        }
        catch { }
    }
    static void SetAutostart(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (on) k.SetValue(RunName, "\"" + Environment.ProcessPath + "\""); else k.DeleteValue(RunName, false);
            k.DeleteValue(OldRunName, false);
        }
        catch { }
    }
}
