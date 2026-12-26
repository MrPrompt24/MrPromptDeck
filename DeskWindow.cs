using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;
using static MrPromptDeck.Native;

namespace MrPromptDeck;

// Okno jednego wirtualnego pulpitu: widok prawdziwego folderu + odnośników.
class DeskWindow : Form
{
    sealed class Entry
    {
        public string Path = "", Display = "";
        public bool IsDir, IsLink, Missing;
        public long Size = -1;
        public DateTime Mod;
        public LinkRef Link;
    }

    const string DragFormat = "MrPromptDeck.Items";

    readonly DeskHost host;
    readonly Desk desk;
    string cur;
    readonly BufferedListView lv = new();
    readonly ToolStrip tools = new();
    readonly StatusStrip bar = new();
    readonly ToolStripStatusLabel stLeft = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    readonly ToolStripStatusLabel stRight = new();
    readonly ToolStripButton btnUp = new("↑ Wyżej"), btnUndo = new("Cofnij"), btnFull = new("Pełny ekran (F11)");
    readonly ToolStripLabel pathLbl = new() { ForeColor = Theme.Dim };
    readonly ImageList imgL = new() { ImageSize = new Size(32, 32), ColorDepth = ColorDepth.Depth32Bit };
    readonly ImageList imgS = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
    readonly Dictionary<string, int> iconIdx = new();
    FileSystemWatcher fsw;
    readonly System.Windows.Forms.Timer deb = new() { Interval = 300 };
    bool fullscreen; Rectangle savedBounds; FormWindowState savedState; FormBorderStyle savedBorder;
    bool editing;

    string Root => desk.Folder;

    public DeskWindow(DeskHost h, Desk d)
    {
        host = h; desk = d; cur = d.Folder;
        Text = d.Name + " – " + Brand.Product;
        Icon = Brand.AppIcon();
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Theme.Bg; ForeColor = Theme.Fg;
        MinimumSize = new Size(520, 360);
        KeyPreview = true;

        // pozycja i rozmiar zapamiętane z poprzedniego razu
        Size = new Size(Math.Max(520, d.W), Math.Max(360, d.H));
        var saved = new Rectangle(d.X, d.Y, Size.Width, Size.Height);
        if (d.X != int.MinValue && Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(saved)))
        { StartPosition = FormStartPosition.Manual; Location = new Point(d.X, d.Y); }
        else StartPosition = FormStartPosition.CenterScreen;
        if (d.Max) WindowState = FormWindowState.Maximized;

        // pasek narzędzi
        tools.Renderer = Theme.Renderer(); tools.GripStyle = ToolStripGripStyle.Hidden; tools.ForeColor = Theme.Fg; tools.BackColor = Theme.Panel;
        tools.Padding = new Padding(6, 4, 6, 4);
        btnUp.Click += (_, _) => GoUp();
        var btnNew = new ToolStripButton("Nowy folder"); btnNew.Click += (_, _) => NewFolder();
        var btnLink = new ToolStripDropDownButton("Dodaj odnośnik");
        btnLink.DropDownItems.Add("Plik…", null, (_, _) => AddLinkFile());
        btnLink.DropDownItems.Add("Folder…", null, (_, _) => AddLinkFolder());
        btnLink.DropDown.Renderer = Theme.Renderer(); btnLink.DropDown.ForeColor = Theme.Fg; btnLink.DropDown.BackColor = Theme.Panel;
        btnUndo.Click += (_, _) => DoUndo();
        var btnRun = new ToolStripButton("▶ Uruchom środowisko") { ToolTipText = "Otwiera zapisane programy, foldery i strony tego pulpitu" };
        btnRun.Click += async (_, _) =>
        {
            if (desk.Launch.Count == 0) { EditWorkspace(); return; }
            await Workspace.RunAsync(host, desk, this);
        };
        var btnEnv = new ToolStripButton("Środowisko…") { ToolTipText = "Wybierz, co ma się uruchamiać razem z tym pulpitem" };
        btnEnv.Click += (_, _) => EditWorkspace();
        var view = new ToolStripDropDownButton("Widok");
        view.DropDownItems.Add("Ikony", null, (_, _) => SetView("icons"));
        view.DropDownItems.Add("Szczegóły", null, (_, _) => SetView("details"));
        view.DropDown.Renderer = Theme.Renderer(); view.DropDown.ForeColor = Theme.Fg; view.DropDown.BackColor = Theme.Panel;
        var btnExp = new ToolStripButton("Pokaż w Eksploratorze") { Alignment = ToolStripItemAlignment.Right };
        btnExp.Click += (_, _) => Explorer(cur);
        btnFull.Alignment = ToolStripItemAlignment.Right; btnFull.Click += (_, _) => ToggleFull();
        tools.Items.AddRange(new ToolStripItem[] { btnUp, new ToolStripSeparator(), btnNew, btnLink, btnUndo, new ToolStripSeparator(), btnRun, btnEnv, new ToolStripSeparator(), view, pathLbl, btnFull, btnExp });
        foreach (ToolStripItem it in tools.Items) if (it is not ToolStripSeparator) it.ForeColor = Theme.Fg;
        pathLbl.ForeColor = Theme.Dim;

        // lista
        lv.Dock = DockStyle.Fill; lv.BorderStyle = BorderStyle.None; lv.BackColor = Theme.Bg; lv.ForeColor = Theme.Fg;
        lv.LargeImageList = imgL; lv.SmallImageList = imgS;
        lv.MultiSelect = true; lv.LabelEdit = true; lv.AllowDrop = true; lv.HideSelection = false;
        lv.Columns.Add("Nazwa", 320); lv.Columns.Add("Typ", 120); lv.Columns.Add("Rozmiar", 100, HorizontalAlignment.Right); lv.Columns.Add("Zmieniono", 140);
        if (d.IconPx is not (16 or 32 or 48 or 64)) d.IconPx = 32;
        imgL.ImageSize = new Size(d.IconPx, d.IconPx);
        lv.View = d.View == "details" ? View.Details : d.IconPx <= 16 ? View.SmallIcon : View.LargeIcon;
        lv.FullRowSelect = true;
        lv.HandleCreated += (_, _) => { SetWindowTheme(lv.Handle, "Explorer", null); Spacing(); };
        lv.ItemActivate += (_, _) => OpenSelected();
        lv.ItemDrag += (_, e) => StartDrag();
        lv.DragEnter += OnDragOver; lv.DragOver += OnDragOver; lv.DragDrop += OnDrop;
        lv.BeforeLabelEdit += (_, _) => editing = true;
        lv.AfterLabelEdit += OnAfterEdit;

        // menu kontekstowe
        var cm = Theme.Menu();
        cm.Opening += (_, e) => BuildMenu(cm);
        lv.ContextMenuStrip = cm;

        // pasek stanu
        bar.Renderer = Theme.Renderer(); bar.BackColor = Theme.Panel; bar.ForeColor = Theme.Dim; bar.SizingGrip = true;
        stLeft.ForeColor = Theme.Dim; stRight.ForeColor = Theme.Dim;
        stRight.Text = "Przeciągnij = przenieś  ·  Ctrl + przeciągnij = odnośnik (plik zostaje na miejscu)";
        bar.Items.Add(stLeft); bar.Items.Add(stRight);

        Controls.Add(lv); Controls.Add(tools); Controls.Add(bar);
        tools.Dock = DockStyle.Top; bar.Dock = DockStyle.Bottom;
        lv.BringToFront();

        deb.Tick += (_, _) => { deb.Stop(); Reload(); };
        host.Changed += OnHostChanged;
        Watch();
        Reload();
    }

    void EditWorkspace()
    {
        using var f = new LaunchEditForm(desk);
        if (f.ShowDialog(this) == DialogResult.OK) host.Cfg.Save();
        host.RaiseChanged();
    }

    void OnHostChanged() { if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(Reload)); }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!fullscreen)
        {
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            desk.X = b.X; desk.Y = b.Y; desk.W = b.Width; desk.H = b.Height;
            desk.Max = WindowState == FormWindowState.Maximized;
        }
        host.Cfg.Save();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        host.Changed -= OnHostChanged;
        deb.Stop(); fsw?.Dispose();
        base.OnFormClosed(e);
    }

    void Spacing()
    {
        // odstęp między ikonami w widoku "Ikony" (LVM_SETICONSPACING)
        int px = Math.Max(16, desk.IconPx);
        int cx = px <= 16 ? 190 : 104 + (px - 32) * 2, cy = px <= 16 ? 26 : 92 + (px - 32) * 2;
        SendMessage(lv.Handle, 0x1035, IntPtr.Zero, (IntPtr)((cy << 16) | cx));
    }

    // =============== odświeżanie ===============
    void Watch()
    {
        try
        {
            fsw?.Dispose(); fsw = null;
            if (!Directory.Exists(cur)) return;
            fsw = new FileSystemWatcher(cur) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size, EnableRaisingEvents = true };
            FileSystemEventHandler h = (_, _) => Kick();
            fsw.Created += h; fsw.Deleted += h; fsw.Changed += h; fsw.Renamed += (_, _) => Kick();
        }
        catch { }
    }
    void Kick() { try { if (IsHandleCreated) BeginInvoke(new Action(() => { deb.Stop(); deb.Start(); })); } catch { } }

    List<Entry> Collect()
    {
        var list = new List<Entry>();
        try
        {
            if (Directory.Exists(cur))
                foreach (var fi in new DirectoryInfo(cur).EnumerateFileSystemInfos())
                {
                    if (fi.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    var a = fi.Attributes;
                    if ((a & (FileAttributes.Hidden | FileAttributes.System)) == (FileAttributes.Hidden | FileAttributes.System)) continue;
                    var e = new Entry { Path = fi.FullName, Display = fi.Name, IsDir = fi is DirectoryInfo, Mod = fi.LastWriteTime };
                    if (fi is FileInfo f) e.Size = f.Length;
                    list.Add(e);
                }
        }
        catch { }
        if (string.Equals(cur, Root, StringComparison.OrdinalIgnoreCase))
            foreach (var l in desk.Links)
            {
                var e = new Entry { Path = l.Path, Display = string.IsNullOrEmpty(l.Name) ? System.IO.Path.GetFileName(l.Path) : l.Name, IsLink = true, Link = l };
                e.IsDir = Directory.Exists(l.Path);
                e.Missing = !e.IsDir && !File.Exists(l.Path);
                if (e.Missing) e.IsDir = l.IsDir;
                if (!e.Missing)
                {
                    try { if (e.IsDir) e.Mod = Directory.GetLastWriteTime(l.Path); else { var f = new FileInfo(l.Path); e.Size = f.Length; e.Mod = f.LastWriteTime; } } catch { }
                }
                list.Add(e);
            }
        var ci = StringComparer.CurrentCultureIgnoreCase;
        var ordered = list.OrderByDescending(e => e.IsDir && !e.IsLink).ThenBy(e => e.IsLink);   // foldery zawsze na początku
        Func<Entry, object> key = desk.SortBy switch
        {
            "type" => e => System.IO.Path.GetExtension(e.Path).ToLowerInvariant(),
            "size" => e => e.Size,
            "date" => e => e.Mod,
            _ => e => e.Display.ToLowerInvariant()
        };
        ordered = desk.SortDesc ? (desk.SortBy is "type" or "name" ? ordered.ThenByDescending(key, Comparer<object>.Create((a, b) => ci.Compare((string)a, (string)b))) : ordered.ThenByDescending(key))
                                : (desk.SortBy is "type" or "name" ? ordered.ThenBy(key, Comparer<object>.Create((a, b) => ci.Compare((string)a, (string)b))) : ordered.ThenBy(key));
        return ordered.ThenBy(e => e.Display, ci).ToList();
    }

    int IconFor(Entry e)
    {
        string ext = System.IO.Path.GetExtension(e.Path).ToLowerInvariant();
        bool real = !e.Missing && (e.IsDir && !e.IsLink ? false : ext is ".exe" or ".lnk" or ".ico" or ".url" or ".msi" or ".cur");
        string key = (e.IsLink ? "L:" : "") + (e.Missing ? "missing" : e.IsDir ? "dir" : real ? e.Path.ToLowerInvariant() : ext);
        if (iconIdx.TryGetValue(key, out var idx)) return idx;
        Bitmap big, small;
        string probe = e.Missing ? "x" + ext : e.Path;
        if (e.IsDir) { big = ShellIcon.Get(e.Missing ? "folder" : e.Path, true, e.Missing, false); small = ShellIcon.Get(e.Missing ? "folder" : e.Path, true, e.Missing, true); }
        else { big = ShellIcon.Get(probe, false, !real, false); small = ShellIcon.Get(probe, false, !real, true); }
        big ??= new Bitmap(32, 32); small ??= new Bitmap(16, 16);
        big = ViewMenu.Scale(big, imgL.ImageSize.Width);
        if (e.IsLink) { Overlay(big, e.Missing); Overlay(small, e.Missing); }
        imgL.Images.Add(key, big); imgS.Images.Add(key, small);
        idx = imgL.Images.Count - 1;
        iconIdx[key] = idx;
        return idx;
    }

    static void Overlay(Bitmap b, bool missing)
    {
        using var g = Graphics.FromImage(b);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float s = b.Width / 2.6f;
        var r = new RectangleF(0, b.Height - s, s, s);
        using (var br = new SolidBrush(missing ? Color.FromArgb(230, 200, 70, 70) : Color.FromArgb(235, 255, 255, 255))) g.FillEllipse(br, r);
        using var pen = new Pen(missing ? Color.White : Theme.Accent, Math.Max(1.2f, b.Width / 14f)) { EndCap = System.Drawing.Drawing2D.LineCap.Round, StartCap = System.Drawing.Drawing2D.LineCap.Round };
        float m = s * 0.28f;
        g.DrawLine(pen, r.X + m, r.Bottom - m, r.Right - m, r.Y + m);
        g.DrawLine(pen, r.Right - m - s * 0.32f, r.Y + m, r.Right - m, r.Y + m);
        g.DrawLine(pen, r.Right - m, r.Y + m, r.Right - m, r.Y + m + s * 0.32f);
    }

    void Reload()
    {
        if (IsDisposed) return;
        var keepSel = new HashSet<string>(Selected().Select(e => e.Path), StringComparer.OrdinalIgnoreCase);
        var entries = Collect();
        lv.BeginUpdate();
        lv.Items.Clear();
        foreach (var e in entries)
        {
            var li = new ListViewItem(e.Display + (e.Missing ? "  (brak pliku)" : "")) { Tag = e, ImageIndex = IconFor(e) };
            li.SubItems.Add(e.IsLink ? (e.IsDir ? "Odnośnik do folderu" : "Odnośnik") : e.IsDir ? "Folder" : (System.IO.Path.GetExtension(e.Path).TrimStart('.').ToUpperInvariant() + " plik").Trim());
            li.SubItems.Add(e.Size >= 0 ? FormatSize(e.Size) : "");
            li.SubItems.Add(e.Mod == default ? "" : e.Mod.ToString("yyyy-MM-dd HH:mm"));
            li.ForeColor = e.Missing ? Color.FromArgb(200, 110, 110) : e.IsLink ? Theme.LinkColor : Theme.Fg;
            li.Selected = keepSel.Contains(e.Path);
            lv.Items.Add(li);
        }
        lv.EndUpdate();
        btnUp.Enabled = !string.Equals(cur, Root, StringComparison.OrdinalIgnoreCase);
        var rel = cur.Length > Root.Length ? cur.Substring(Root.Length).Trim('\\') : "";
        pathLbl.Text = "   " + desk.Name + (rel.Length > 0 ? "  ›  " + rel.Replace("\\", "  ›  ") : "");
        stLeft.Text = $"Elementów: {entries.Count}" + (desk.Links.Count > 0 && cur == Root ? $"  (odnośników: {desk.Links.Count})" : "");
        var batch = Journal.LastBatch(desk.Id);
        btnUndo.Enabled = batch.Count > 0;
        btnUndo.ToolTipText = batch.Count > 0 ? $"Cofnij ostatnie przeniesienie ({batch.Count} szt.) na pierwotne miejsce" : "Brak operacji do cofnięcia";
        btnFull.Text = fullscreen ? "Zamknij pełny ekran (Esc)" : "Pełny ekran (F11)";
    }

    static string FormatSize(long b)
    {
        if (b < 1024) return b + " B";
        double v = b / 1024.0; string[] u = { "KB", "MB", "GB", "TB" }; int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return v.ToString(v < 10 ? "0.0" : "0") + " " + u[i];
    }

    List<Entry> Selected() => lv.SelectedItems.Cast<ListViewItem>().Select(i => i.Tag as Entry).Where(e => e != null).ToList();

    void SetStatus(string s) { if (!IsDisposed) stLeft.Text = s; }

    // =============== nawigacja i otwieranie ===============
    void Navigate(string dir)
    {
        cur = dir; Watch(); Reload();
    }
    void GoUp()
    {
        if (string.Equals(cur, Root, StringComparison.OrdinalIgnoreCase)) return;
        var p = System.IO.Path.GetDirectoryName(cur.TrimEnd('\\'));
        Navigate(string.IsNullOrEmpty(p) || p.Length < Root.Length ? Root : p);
    }

    void OpenSelected()
    {
        var sel = Selected();
        if (sel.Count == 1 && sel[0].IsDir && !sel[0].IsLink) { Navigate(sel[0].Path); return; }
        foreach (var e in sel) OpenEntry(e);
    }

    void OpenEntry(Entry e)
    {
        try
        {
            if (e.Missing) { MessageBox.Show(this, "Nie znaleziono pliku:\n" + e.Path + "\n\nPrawy przycisk → „Odszukaj plik”.", Brand.Product); return; }
            var psi = new ProcessStartInfo(e.Path) { UseShellExecute = true };
            var dir = e.IsDir ? e.Path : System.IO.Path.GetDirectoryName(e.Path);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) psi.WorkingDirectory = dir;
            Process.Start(psi);
        }
        catch (Exception ex) { MessageBox.Show(this, "Nie udało się otworzyć:\n" + e.Path + "\n\n" + ex.Message, Brand.Product); }
    }

    static void Explorer(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true }); } catch { }
    }
    static void ExplorerSelect(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); } catch { }
    }

    void SetView(string v)
    {
        desk.View = v; ApplyLayout(); host.Cfg.Save();
    }

    void SetLayout(string view, int px)
    {
        desk.View = view; desk.IconPx = px; ApplyLayout(); host.Cfg.Save();
    }

    void SetSort(string by, bool desc)
    {
        desk.SortBy = by; desk.SortDesc = desc; host.Cfg.Save(); Reload();
    }

    // ustawia widok i rozmiar ikon zgodnie z zapisanymi preferencjami pulpitu
    void ApplyLayout()
    {
        int px = desk.IconPx is 16 or 32 or 48 or 64 ? desk.IconPx : 32;
        if (imgL.ImageSize.Width != px)
        {
            lv.Items.Clear();
            imgL.Images.Clear(); imgS.Images.Clear(); iconIdx.Clear();
            imgL.ImageSize = new Size(px, px);
        }
        lv.View = desk.View == "details" ? View.Details : px <= 16 ? View.SmallIcon : View.LargeIcon;
        if (lv.IsHandleCreated) Spacing();
        Reload();
    }

    // =============== pełny ekran ===============
    void ToggleFull()
    {
        if (!fullscreen)
        {
            savedState = WindowState; savedBorder = FormBorderStyle;
            savedBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = Screen.FromControl(this).Bounds;
            fullscreen = true;
        }
        else
        {
            fullscreen = false;
            FormBorderStyle = savedBorder;
            Bounds = savedBounds;
            if (savedState == FormWindowState.Maximized) WindowState = FormWindowState.Maximized;
        }
        Reload();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (editing) return base.ProcessCmdKey(ref msg, keyData);
        switch (keyData)
        {
            case Keys.F11: ToggleFull(); return true;
            case Keys.Escape: if (fullscreen) { ToggleFull(); return true; } break;
            case Keys.F5: Reload(); return true;
            case Keys.F2: { var s = lv.SelectedItems.Cast<ListViewItem>().FirstOrDefault(); s?.BeginEdit(); return true; }
            case Keys.Delete: DeleteSelected(); return true;
            case Keys.Enter: OpenSelected(); return true;
            case Keys.Back: GoUp(); return true;
            case Keys.Control | Keys.A: foreach (ListViewItem i in lv.Items) i.Selected = true; return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // =============== menu ===============
    void BuildMenu(ContextMenuStrip m)
    {
        m.Items.Clear();
        var sel = Selected();
        if (sel.Count > 0)
        {
            var open = m.Items.Add("Otwórz", null, (_, _) => OpenSelected());
            open.Font = new Font(open.Font, FontStyle.Bold);
            if (sel.Count == 1) m.Items.Add("Pokaż w Eksploratorze", null, (_, _) => ExplorerSelect(sel[0].Path));
            m.Items.Add("-");
            var others = host.Desks.Where(d => d != desk).ToList();
            if (others.Count > 0)
            {
                var mv = new ToolStripMenuItem("Przenieś na inny pulpit");
                mv.DropDown.Renderer = Theme.Renderer(); mv.DropDown.ForeColor = Theme.Fg; mv.DropDown.BackColor = Theme.Panel;
                foreach (var d in others) { var dd = d; mv.DropDownItems.Add(dd.Name, null, (_, _) => MoveSelectedTo(sel, dd)); }
                m.Items.Add(mv);
            }
            if (sel.Any(e => !e.IsLink))
                m.Items.Add("Przywróć na pierwotne miejsce", null, (_, _) => RestoreSelected(sel.Where(e => !e.IsLink).ToList()));
            if (sel.Count == 1 && sel[0].IsLink && sel[0].Missing)
            {
                m.Items.Add("Odszukaj plik", null, (_, _) => FindMissing(sel[0]));
                m.Items.Add("Wskaż nową lokalizację…", null, (_, _) => Relink(sel[0]));
            }
            m.Items.Add("Zmień nazwę\tF2", null, (_, _) => lv.SelectedItems.Cast<ListViewItem>().FirstOrDefault()?.BeginEdit());
            m.Items.Add(sel.All(e => e.IsLink) ? "Usuń odnośnik (plik zostaje)\tDel" : "Przenieś do Kosza\tDel", null, (_, _) => DeleteSelected());
            m.Items.Add("-");
        }
        m.Items.Add("Nowy folder", null, (_, _) => NewFolder());
        m.Items.Add("Dodaj odnośnik do pliku…", null, (_, _) => AddLinkFile());
        m.Items.Add("Dodaj odnośnik do folderu…", null, (_, _) => AddLinkFolder());
        m.Items.Add("-");
        ViewMenu.Add(m, desk.View, desk.IconPx, desk.SortBy, desk.SortDesc, SetLayout, SetSort);
        m.Items.Add("Odśwież\tF5", null, (_, _) => Reload());
        m.Items.Add("Otwórz folder pulpitu w Eksploratorze", null, (_, _) => Explorer(cur));
    }

    // =============== operacje ===============
    void NewFolder()
    {
        try
        {
            var p = FileMover.UniquePath(cur, "Nowy folder", true);
            Directory.CreateDirectory(p);
            Reload();
            var li = lv.Items.Cast<ListViewItem>().FirstOrDefault(i => i.Tag is Entry e && string.Equals(e.Path, p, StringComparison.OrdinalIgnoreCase));
            if (li != null) { lv.SelectedItems.Clear(); li.Selected = true; li.EnsureVisible(); li.BeginEdit(); }
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Brand.Product); }
    }

    void OnAfterEdit(object s, LabelEditEventArgs e)
    {
        editing = false;
        if (e.Label == null) return;                       // anulowano
        e.CancelEdit = true;                               // sami odświeżymy listę
        var en = lv.Items[e.Item].Tag as Entry;
        var name = e.Label.Trim();
        if (en == null || name.Length == 0 || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
        { if (name.Length > 0) MessageBox.Show(this, "Nazwa zawiera niedozwolone znaki.", Brand.Product); return; }
        if (en.IsLink) { en.Link.Name = name; host.Cfg.Save(); BeginInvoke(new Action(Reload)); return; }
        try
        {
            var target = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(en.Path), name);
            if (!string.Equals(target, en.Path, StringComparison.OrdinalIgnoreCase) && (File.Exists(target) || Directory.Exists(target)))
            { MessageBox.Show(this, "Element o takiej nazwie już istnieje.", Brand.Product); return; }
            if (en.IsDir) Directory.Move(en.Path, target); else File.Move(en.Path, target);
            Journal.UpdateTo(en.Path, target);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Brand.Product); }
        BeginInvoke(new Action(Reload));
    }

    void DeleteSelected()
    {
        var sel = Selected();
        if (sel.Count == 0) return;
        var links = sel.Where(e => e.IsLink).ToList();
        var phys = sel.Where(e => !e.IsLink).ToList();
        string msg = (phys.Count > 0 ? $"Przenieść do Kosza Windows: {phys.Count} elem.?\n" : "") +
                     (links.Count > 0 ? $"Usunąć odnośniki: {links.Count} (pliki oryginalne zostają na swoim miejscu)?" : "");
        if (MessageBox.Show(this, msg.Trim(), Brand.Product, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        foreach (var l in links) host.RemoveLink(desk, l.Path);
        foreach (var p in phys)
        {
            try
            {
                if (p.IsDir) FileSystem.DeleteDirectory(p.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                else FileSystem.DeleteFile(p.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            }
            catch (Exception ex) { MessageBox.Show(this, p.Display + ": " + ex.Message, Brand.Product); }
        }
        host.Cfg.Save(); Reload();
    }

    async void MoveSelectedTo(List<Entry> sel, Desk target)
    {
        try
        {
            host.EnsureFolder(target);
            var items = sel.Select(e => new DeskHost.DropItem(e.Path, e.IsLink, desk.Id)).ToList();
            await host.HandleDropAsync(target, target.Folder, items, false, SetStatus, this);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Brand.Product); }
    }

    async void RestoreSelected(List<Entry> sel)
    {
        try
        {
            if (sel.Count == 0) return;
            var rs = await host.RestoreAsync(sel.Select(e => e.Path), SetStatus);
            var rep = DeskHost.Report(rs, out int n);
            SetStatus(n > 0 ? $"Przywrócono: {n}." : "Nic nie przywrócono.");
            if (rep.Length > 0) MessageBox.Show(this, rep, Brand.Product);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Brand.Product); }
    }

    async void DoUndo()
    {
        try
        {
            var batch = Journal.LastBatch(desk.Id);
            if (batch.Count == 0) return;
            var paths = batch.Where(b => File.Exists(b.To) || Directory.Exists(b.To)).Select(b => b.To).ToList();
            var rs = await host.RestoreAsync(paths, SetStatus);
            // pozycje, których już nie ma (np. usunięte lub przeniesione ręcznie), oznaczamy jako zakończone
            Journal.MarkUndone(batch.Where(b => !File.Exists(b.To) && !Directory.Exists(b.To)));
            var rep = DeskHost.Report(rs, out int n);
            SetStatus($"Cofnięto: {n}.");
            if (rep.Length > 0) MessageBox.Show(this, rep, Brand.Product);
            Reload();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Brand.Product); }
    }

    void AddLinkFile()
    {
        using var d = new OpenFileDialog { Multiselect = true, Title = "Wybierz pliki, do których ma być odnośnik" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        foreach (var f in d.FileNames) host.AddLink(desk, f);
        host.Cfg.Save(); Reload();
    }
    void AddLinkFolder()
    {
        using var d = new FolderBrowserDialog { Description = "Wybierz folder, do którego ma być odnośnik" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        host.AddLink(desk, d.SelectedPath);
        host.Cfg.Save(); Reload();
    }

    void Relink(Entry e)
    {
        using var d = new OpenFileDialog { Title = "Wskaż, gdzie teraz leży plik", FileName = e.Display };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        e.Link.Path = FileMover.Norm(d.FileName);
        try { e.Link.Size = new FileInfo(d.FileName).Length; e.Link.IsDir = false; } catch { }
        host.Cfg.Save(); Reload();
    }

    async void FindMissing(Entry e)
    {
        try
        {
            SetStatus("Szukam pliku…");
            var name = System.IO.Path.GetFileName(e.Link.Path); long size = e.Link.Size; bool wantDir = e.Link.IsDir;
            var roots = new List<string>();
            var parent = System.IO.Path.GetDirectoryName(e.Link.Path);
            if (!string.IsNullOrEmpty(parent)) { roots.Add(parent); var gp = System.IO.Path.GetDirectoryName(parent); if (!string.IsNullOrEmpty(gp) && gp.Length > 3) roots.Add(gp); }
            roots.Add(DeskHost.WinDesktop);
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            roots.Add(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
            var found = await Task.Run(() =>
            {
                var until = DateTime.UtcNow.AddSeconds(10);
                var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
                foreach (var r in roots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
                    foreach (var p in Directory.EnumerateFileSystemEntries(r, name, opt))
                    {
                        if (DateTime.UtcNow > until) return null;
                        if (wantDir ? Directory.Exists(p) : File.Exists(p) && (size < 0 || new FileInfo(p).Length == size)) return p;
                    }
                return null;
            });
            if (found == null) { SetStatus("Nie znaleziono."); if (MessageBox.Show(this, "Nie znalazłem pliku w typowych miejscach. Wskazać ręcznie?", Brand.Product, MessageBoxButtons.YesNo) == DialogResult.Yes) Relink(e); return; }
            e.Link.Path = FileMover.Norm(found); host.Cfg.Save(); SetStatus("Znaleziono: " + found); Reload();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Brand.Product); }
    }

    // =============== przeciąganie ===============
    void StartDrag()
    {
        var sel = Selected();
        if (sel.Count == 0) return;
        var data = new DataObject();
        var phys = sel.Where(e => !e.IsLink).Select(e => e.Path).ToArray();
        if (phys.Length > 0) data.SetData(DataFormats.FileDrop, phys);   // odnośników nie wystawiamy na zewnątrz (żeby nikt nie przeniósł oryginału)
        data.SetData(DragFormat, string.Join("\n", sel.Select(e => e.IsLink ? $"L|{desk.Id}|{e.Path}" : $"F||{e.Path}")));
        lv.DoDragDrop(data, DragDropEffects.Move | DragDropEffects.Link | DragDropEffects.Copy);
    }

    static bool HasPayload(IDataObject d) => d.GetDataPresent(DragFormat) || d.GetDataPresent(DataFormats.FileDrop);

    void OnDragOver(object s, DragEventArgs e)
    {
        if (!HasPayload(e.Data)) { e.Effect = DragDropEffects.None; return; }
        bool ctrl = (e.KeyState & 8) != 0;
        var want = ctrl ? DragDropEffects.Link : DragDropEffects.Move;
        e.Effect = (e.AllowedEffect & want) != 0 ? want : DragDropEffects.None;
    }

    async void OnDrop(object s, DragEventArgs e)
    {
        try
        {
            if (!HasPayload(e.Data)) return;
            bool ctrl = (e.KeyState & 8) != 0;
            var items = new List<DeskHost.DropItem>();
            if (e.Data.GetData(DragFormat) is string own)
            {
                foreach (var line in own.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = line.Split('|', 3);
                    if (p.Length == 3) items.Add(new DeskHost.DropItem(p[2], p[0] == "L", p[1]));
                }
            }
            else if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
                items.AddRange(files.Select(f => new DeskHost.DropItem(f, false, "")));
            if (items.Count == 0) return;

            var pt = lv.PointToClient(new Point(e.X, e.Y));
            var hit = lv.GetItemAt(pt.X, pt.Y);
            string dest = cur;
            if (hit?.Tag is Entry he && he.IsDir && !he.IsLink) dest = he.Path;
            host.EnsureFolder(desk);
            await host.HandleDropAsync(desk, dest, items, ctrl, SetStatus, this);
            Reload();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Brand.Product); }
    }
}
