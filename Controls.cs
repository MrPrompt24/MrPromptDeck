using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MrPromptDeck;

// Przycisk w stylu Apple: zaokrąglony, płaski, z podświetleniem po najechaniu.
class AppleButton : Control
{
    public bool Primary = true;
    bool hover, down;

    public AppleButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        Cursor = Cursors.Hand; TabStop = true;
        Font = new Font("Segoe UI Semibold", 10.5f);
        Size = new Size(96, 40);
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Focus(); Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override bool IsInputKey(Keys k) => k == Keys.Enter || k == Keys.Space || base.IsInputKey(k);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        var r = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
        Color fill;
        if (!Enabled) fill = Color.FromArgb(48, 51, 64);
        else if (Primary) fill = down ? Color.FromArgb(70, 73, 200) : hover ? Color.FromArgb(124, 127, 250) : Theme.Accent;
        else fill = down ? Color.FromArgb(70, 74, 100) : hover ? Color.FromArgb(58, 62, 82) : Color.FromArgb(44, 48, 62);
        using (var p = Icons.Round(r, Math.Min(r.Height / 2f, 14f)))
        {
            using var br = new SolidBrush(fill); g.FillPath(br, p);
            if (!Primary) { using var pen = new Pen(Theme.Line); g.DrawPath(pen, p); }
            if (Focused && Enabled) { using var pen = new Pen(Color.FromArgb(160, 255, 255, 255), 1.5f); g.DrawPath(pen, p); }
        }
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
        using var tb = new SolidBrush(Enabled ? Color.White : Theme.Dim);
        g.DrawString(Text, Font, tb, ClientRectangle, sf);
    }
}

// Pole wyszukiwania w kształcie pigułki z lupą po lewej i krzyżykiem „wyczyść” po prawej.
class SearchPill : Panel
{
    public readonly TextBox Box = new() { BorderStyle = BorderStyle.None };
    readonly Label clear = new() { Text = "✕", Cursor = Cursors.Hand, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Dim, Visible = false, BackColor = Theme.Panel };
    bool focus;

    public SearchPill()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 48;
        Box.Font = new Font("Segoe UI", 14f); Box.BackColor = Theme.Panel; Box.ForeColor = Theme.Fg;
        Box.PlaceholderText = "Wpisz nazwę pliku, folderu lub pulpitu…";
        Controls.Add(Box); Controls.Add(clear);
        Box.Enter += (_, _) => { focus = true; Invalidate(); };
        Box.Leave += (_, _) => { focus = false; Invalidate(); };
        Box.TextChanged += (_, _) => clear.Visible = Box.Text.Length > 0;
        clear.Click += (_, _) => { Box.Clear(); Box.Focus(); };
        clear.MouseEnter += (_, _) => clear.ForeColor = Theme.Fg;
        clear.MouseLeave += (_, _) => clear.ForeColor = Theme.Dim;
        Click += (_, _) => Box.Focus();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        Box.Left = 46; Box.Width = Math.Max(40, Width - 46 - 44);
        Box.Top = (Height - Box.Height) / 2;
        clear.SetBounds(Width - 38, (Height - 26) / 2, 26, 26);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        var r = new RectangleF(1, 1, Width - 3, Height - 3);
        using (var p = Icons.Round(r, r.Height / 2f))
        {
            using var br = new SolidBrush(Theme.Panel); g.FillPath(br, p);
            using var pen = new Pen(focus ? Theme.Accent : Theme.Line, focus ? 2f : 1f); g.DrawPath(pen, p);
        }
        // lupa
        float cx = 27, cy = Height / 2f - 2;
        using var lp = new Pen(focus ? Theme.Fg : Theme.Dim, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawEllipse(lp, cx - 8, cy - 8, 15, 15);
        g.DrawLine(lp, cx + 5, cy + 5, cx + 11, cy + 11);
    }
}
