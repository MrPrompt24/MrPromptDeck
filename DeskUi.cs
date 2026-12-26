using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using static MrPromptDeck.Native;

namespace MrPromptDeck;

// Menu, które wysuwa się po najechaniu na ikonę "Pulpity" w doku.
class DeskPopup : Form
{
    sealed class Row { public string Text = "", Right = ""; public Action Act, Play; public bool Sep, Header, Desk, Vault; public Desk D; }

    readonly List<Row> rows = new();
    readonly float k;
    readonly Func<bool> keepAlive;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
    int hover = -1;
    DateTime leaveSince = DateTime.MinValue;
    public bool ClosedByClick;
    public Action<Desk, IDataObject, bool> OnDropDesk;
    bool dragMode;

    int RowH => (int)(34 * k);
    int SepH => (int)(10 * k);
    int HeadH => (int)(30 * k);

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST; return cp; }
    }

    public DeskPopup(DeskHost host, float dpiScale, Func<bool> keepAlive, Action<Desk> open, Action<Desk> play, Action search, Action cleanup, Action manage, Action<VaultMeta> openVault = null, Action newVault = null)
    {
        k = dpiScale; this.keepAlive = keepAlive;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
        DoubleBuffered = true; BackColor = Theme.Panel;
        Font = new Font("Segoe UI", 10f);

        rows.Add(new Row { Text = "Pulpity wirtualne", Header = true });
        foreach (var d in host.Desks)
        {
            var dd = d;
            rows.Add(new Row { Text = d.Name, Right = host.CountItems(d).ToString(), Desk = true, D = dd, Act = () => open(dd), Play = d.Launch.Count > 0 ? () => play(dd) : null });
        }
        if (host.Desks.Count == 0) rows.Add(new Row { Text = "Brak pulpitów — dodaj w Ustawieniach", Header = true });
        if (openVault != null)
        {
            rows.Add(new Row { Sep = true });
            rows.Add(new Row { Text = "Sejfy (PIN / hasło)", Header = true });
            foreach (var m in Vault.List()) { var mm = m; rows.Add(new Row { Text = m.Name, Vault = true, Act = () => openVault(mm) }); }
            rows.Add(new Row { Text = "Nowy sejf…", Act = newVault });
        }
        rows.Add(new Row { Sep = true });
        rows.Add(new Row { Text = "Szukaj na pulpitach…", Right = "Ctrl+Alt+F", Act = search });
        rows.Add(new Row { Text = "Posprzątaj pulpit Windows…", Act = cleanup });
        rows.Add(new Row { Text = "Zarządzaj pulpitami…", Act = manage });

        using var g = CreateGraphics();
        float w = 240 * k;
        foreach (var r in rows) w = Math.Max(w, g.MeasureString(r.Text, Font).Width + 90 * k);
        int h = (int)(8 * k);
        foreach (var r in rows) h += r.Sep ? SepH : r.Header ? HeadH : RowH;
        ClientSize = new Size((int)w, h + (int)(6 * k));

        AllowDrop = true;
        timer.Tick += (_, _) => CheckLeave();
        timer.Start();
    }

    // ---- upuszczanie plików na wybrany pulpit ----
    protected override void OnDragEnter(DragEventArgs e) { SetDrag(true); OnDragOver(e); }
    protected override void OnDragOver(DragEventArgs e)
    {
        var pt = PointToClient(new Point(e.X, e.Y));
        int i = RowAt(pt.Y);
        bool ok = i >= 0 && rows[i].Desk && (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent("MrPromptDeck.Items"));
        int nh = ok ? i : -1; if (nh != hover) { hover = nh; Invalidate(); }
        e.Effect = ok ? ((e.KeyState & 8) != 0 ? DragDropEffects.Link : DragDropEffects.Move) : DragDropEffects.None;
    }
    protected override void OnDragLeave(EventArgs e) { SetDrag(false); hover = -1; Invalidate(); }
    protected override void OnDragDrop(DragEventArgs e)
    {
        var pt = PointToClient(new Point(e.X, e.Y));
        int i = RowAt(pt.Y);
        SetDrag(false);
        if (i < 0 || !rows[i].Desk) return;
        var d = rows[i].D; bool ctrl = (e.KeyState & 8) != 0;
        var data = e.Data;
        ClosedByClick = true;
        Close();
        OnDropDesk?.Invoke(d, data, ctrl);
    }
    void SetDrag(bool on)
    {
        dragMode = on;
        rows[0].Text = on ? "Upuść tutaj (Ctrl = odnośnik)" : "Pulpity wirtualne";
        Invalidate();
    }

    void CheckLeave()
    {
        var inside = new Rectangle(Bounds.X - (int)(18 * k), Bounds.Y - (int)(18 * k), Bounds.Width + (int)(36 * k), Bounds.Height + (int)(36 * k)).Contains(Cursor.Position);
        if (inside || keepAlive()) { leaveSince = DateTime.MinValue; return; }
        if (leaveSince == DateTime.MinValue) leaveSince = DateTime.Now;
        else if ((DateTime.Now - leaveSince).TotalMilliseconds > 380) Close();
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { timer.Stop(); timer.Dispose(); base.OnFormClosed(e); }

    int RowAt(int y)
    {
        int cy = (int)(4 * k);
        for (int i = 0; i < rows.Count; i++)
        {
            int h = rows[i].Sep ? SepH : rows[i].Header ? HeadH : RowH;
            if (y >= cy && y < cy + h) return rows[i].Act != null ? i : -1;
            cy += h;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int i = RowAt(e.Y);
        if (i != hover) { hover = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        else if (i >= 0 && rows[i].Play != null) Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hover != -1) { hover = -1; Invalidate(); } }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        int i = RowAt(e.Y);
        if (i < 0) return;
        var act = rows[i].Act;
        if (rows[i].Play != null && e.X >= Width - (int)(78 * k) && e.X < Width - (int)(46 * k)) act = rows[i].Play;
        ClosedByClick = true;
        Close();
        act?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var br = new LinearGradientBrush(ClientRectangle, Color.FromArgb(40, 43, 58), Color.FromArgb(26, 28, 38), 90f)) g.FillRectangle(br, ClientRectangle);
        using (var pen = new Pen(Color.FromArgb(110, 120, 150))) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        int cy = (int)(4 * k);
        var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            int h = r.Sep ? SepH : r.Header ? HeadH : RowH;
            var rc = new Rectangle((int)(6 * k), cy, Width - (int)(12 * k), h);
            if (r.Sep)
            {
                using var pen = new Pen(Theme.Line); g.DrawLine(pen, rc.X + 6, cy + h / 2, rc.Right - 6, cy + h / 2);
            }
            else if (r.Header)
            {
                using var f = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                using var br = new SolidBrush(Theme.Dim);
                g.DrawString(r.Text.ToUpperInvariant(), f, br, new Rectangle(rc.X + (int)(10 * k), rc.Y, rc.Width, rc.Height), sf);
            }
            else
            {
                if (i == hover)
                {
                    using var p = Icons.Round(rc, 7 * k);
                    using var br = new SolidBrush(Color.FromArgb(120, Theme.Accent));
                    g.FillPath(br, p);
                }
                int tx = rc.X + (int)(12 * k);
                if (r.Vault)
                {
                    // kłódka rysowana ręcznie (emoji nie renderuje się w tej czcionce)
                    float bw = 16 * k, bh = 12 * k, bx = rc.X + 13 * k, by = rc.Y + (rc.Height - 20 * k) / 2 + 8 * k;
                    using (var pen = new Pen(Color.FromArgb(230, 232, 242), 2.2f * k))
                        g.DrawArc(pen, bx + 3 * k, by - 9 * k, bw - 6 * k, 14 * k, 180, 180);
                    var body = new RectangleF(bx, by, bw, bh);
                    using (var pb = Icons.Round(body, 3 * k))
                    using (var br = new LinearGradientBrush(body, Theme.Accent, Theme.Teal, 45f)) g.FillPath(br, pb);
                    using (var kb = new SolidBrush(Color.FromArgb(235, 255, 255, 255))) g.FillEllipse(kb, bx + bw / 2 - 1.8f * k, by + 3 * k, 3.6f * k, 3.6f * k);
                    tx = (int)(rc.X + 42 * k);
                }
                if (r.Desk)
                {
                    var ic = new RectangleF(rc.X + 10 * k, rc.Y + (rc.Height - 18 * k) / 2, 22 * k, 18 * k);
                    using (var p = Icons.Round(ic, 4 * k))
                    using (var br = new LinearGradientBrush(ic, Theme.Accent, Theme.Teal, 45f)) g.FillPath(br, p);
                    using (var bar = new SolidBrush(Color.FromArgb(220, 255, 255, 255))) g.FillRectangle(bar, ic.X + 3 * k, ic.Y + 3 * k, ic.Width - 6 * k, 3 * k);
                    tx = (int)(rc.X + 42 * k);
                }
                using var tb = new SolidBrush(Theme.Fg);
                g.DrawString(r.Text, Font, tb, new Rectangle(tx, rc.Y, rc.Right - tx - (int)((r.Play != null ? 84 : r.Right.Length == 0 ? 12 : r.Desk ? 44 : 100) * k), rc.Height), sf);
                if (r.Play != null)
                {
                    var pz = new Rectangle(Width - (int)(78 * k), rc.Y + (int)(5 * k), (int)(32 * k), rc.Height - (int)(10 * k));
                    bool over = pz.Contains(PointToClient(Cursor.Position));
                    using (var pb = new SolidBrush(over ? Theme.Teal : Color.FromArgb(70, 76, 98))) using (var pp = Icons.Round(pz, 6 * k)) g.FillPath(pb, pp);
                    var tri = new PointF[] { new(pz.X + pz.Width * 0.38f, pz.Y + pz.Height * 0.28f), new(pz.X + pz.Width * 0.38f, pz.Y + pz.Height * 0.72f), new(pz.X + pz.Width * 0.68f, pz.Y + pz.Height * 0.5f) };
                    g.FillPolygon(Brushes.White, tri);
                }
                if (r.Right.Length > 0)
                {
                    using var db = new SolidBrush(Theme.Dim);
                    var rsf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
                    g.DrawString(r.Right, Font, db, new Rectangle(rc.X, rc.Y, rc.Width - (int)(12 * k), rc.Height), rsf);
                }
            }
            cy += h;
        }
    }
}

// Sprzątanie prawdziwego pulpitu Windows: wybrane rzeczy lądują na wybranym pulpicie wirtualnym (z możliwością cofnięcia).
class CleanupForm : Form
{
    readonly DeskHost host;
    readonly CheckedListBox list = new() { CheckOnClick = true, BorderStyle = BorderStyle.FixedSingle };
    readonly ComboBox target = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly CheckBox lnk = new() { Text = "Uwzględnij skróty (.lnk, .url)", Checked = true };
    readonly Label info = new() { ForeColor = Color.DimGray };
    readonly Button go = new() { Text = "Posprzątaj" }, cancel = new() { Text = "Zamknij" };
    readonly List<string> paths = new();
    const string NewDesk = "+ Nowy pulpit…";

    public CleanupForm(DeskHost h, Desk preselect = null)
    {
        host = h;
        Text = "Posprzątaj pulpit Windows";
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen; TopMost = true; Icon = Brand.AppIcon();
        Font = new Font("Segoe UI", 9.5f); ClientSize = new Size(520, 470);

        Controls.Add(new Label { Text = "Elementy z pulpitu Windows (" + DeskHost.WinDesktop + "):", Left = 14, Top = 12, Width = 492, Height = 22 });
        list.Left = 14; list.Top = 38; list.Width = 492; list.Height = 270; Controls.Add(list);
        lnk.Left = 14; lnk.Top = 314; lnk.Width = 300; lnk.CheckedChanged += (_, _) => Fill(); Controls.Add(lnk);
        var all = new Button { Text = "Zaznacz wszystko", Left = 316, Top = 310, Width = 190, Height = 28 };
        all.Click += (_, _) => { for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, true); };
        Controls.Add(all);

        Controls.Add(new Label { Text = "Przenieś na pulpit:", Left = 14, Top = 352, Width = 130 });
        foreach (var d in host.Desks) target.Items.Add(d.Name);
        target.Items.Add(NewDesk);
        target.Left = 150; target.Top = 348; target.Width = 356;
        target.SelectedIndex = Math.Max(0, preselect != null ? host.Desks.IndexOf(preselect) : 0);
        Controls.Add(target);

        info.Left = 14; info.Top = 384; info.Width = 492; info.Height = 40;
        info.Text = "Pliki są PRZENOSZONE (nie kopiowane), więc nie zajmują więcej miejsca. Wszystko można cofnąć w oknie pulpitu przyciskiem „Cofnij”.";
        Controls.Add(info);

        go.Left = 330; go.Top = 428; go.Width = 84; go.Height = 30; cancel.Left = 422; cancel.Top = 428; cancel.Width = 84; cancel.Height = 30;
        cancel.Click += (_, _) => Close();
        go.Click += async (_, _) => await Run();
        Controls.Add(go); Controls.Add(cancel);
        AcceptButton = go; CancelButton = cancel;
        Fill();
    }

    void Fill()
    {
        list.Items.Clear(); paths.Clear();
        try
        {
            var di = new DirectoryInfo(DeskHost.WinDesktop);
            foreach (var fi in di.EnumerateFileSystemInfos().OrderByDescending(f => f is DirectoryInfo).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                if (fi.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                if ((fi.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == (FileAttributes.Hidden | FileAttributes.System)) continue;
                var ext = fi.Extension.ToLowerInvariant();
                if (!lnk.Checked && (ext == ".lnk" || ext == ".url")) continue;
                paths.Add(fi.FullName);
                list.Items.Add(fi.Name + (fi is DirectoryInfo ? "   [folder]" : ""), true);
            }
        }
        catch { }
        go.Enabled = list.Items.Count > 0;
    }

    async System.Threading.Tasks.Task Run()
    {
        var sel = Enumerable.Range(0, list.Items.Count).Where(i => list.GetItemChecked(i)).Select(i => paths[i]).ToList();
        if (sel.Count == 0) { MessageBox.Show(this, "Nic nie zaznaczono.", Brand.Product); return; }
        Desk d;
        if (target.SelectedItem as string == NewDesk)
        {
            var name = Ask.Text(this, "Nowy pulpit", "Nazwa nowego pulpitu:");
            if (name == null) return;
            d = host.CreateDesk(name);
        }
        else d = host.Desks[target.SelectedIndex];

        go.Enabled = false; cancel.Enabled = false; list.Enabled = false;
        try
        {
            host.EnsureFolder(d);
            var rs = await host.MoveAsync(sel, d, d.Folder, s => info.Text = s);
            var rep = DeskHost.Report(rs, out int moved);
            MessageBox.Show(this, $"Przeniesiono na pulpit „{d.Name}”: {moved} z {sel.Count}." + (rep.Length > 0 ? "\n\n" + rep : "") +
                (moved > 0 ? "\n\nMożesz to cofnąć w oknie pulpitu (przycisk „Cofnij”)." : ""), Brand.Product);
            host.RaiseChanged();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Brand.Product); }
        Fill(); go.Enabled = list.Items.Count > 0; cancel.Enabled = true; list.Enabled = true;
        info.Text = "Pliki są PRZENOSZONE (nie kopiowane), więc nie zajmują więcej miejsca. Wszystko można cofnąć w oknie pulpitu przyciskiem „Cofnij”.";
    }
}
