using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace MrPromptDeck;

static class Brand
{
    public const string Product = "MrPrompt Deck";
    public const string Slogan = "Centrum Otwartych Innowacji";
    public const string Author = "MrPrompt";
    public const string LicenseName = "MIT";

    public static string Version
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v == null ? "" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public static string LicenseText()
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("LICENSE");
            if (s != null)
            {
                using var r = new System.IO.StreamReader(s);
                // akapity zostają, twarde łamania wierszy z pliku znikają (tekst sam dopasuje się do szerokości okna)
                var paras = r.ReadToEnd().Replace("\r\n", "\n").Split("\n\n");
                return string.Join("\r\n\r\n", System.Linq.Enumerable.Select(paras, p => string.Join(" ", p.Split('\n', StringSplitOptions.RemoveEmptyEntries)).Trim()));
            }
        }
        catch { }
        return "MIT License";
    }

    public static Icon AppIcon()
    {
        try { return Icon.ExtractAssociatedIcon(Environment.ProcessPath); } catch { return SystemIcons.Application; }
    }
}

static class Theme
{
    public static readonly Color Bg = Color.FromArgb(24, 26, 34);
    public static readonly Color Panel = Color.FromArgb(32, 35, 46);
    public static readonly Color Fg = Color.FromArgb(232, 234, 242);
    public static readonly Color Dim = Color.FromArgb(150, 155, 172);
    public static readonly Color Line = Color.FromArgb(58, 62, 78);
    public static readonly Color Accent = Color.FromArgb(99, 102, 241);
    public static readonly Color Teal = Color.FromArgb(16, 185, 129);
    public static readonly Color LinkColor = Color.FromArgb(125, 170, 255);

    sealed class Colors : ProfessionalColorTable
    {
        static readonly Color Hover = Color.FromArgb(52, 56, 74), Press = Color.FromArgb(70, 74, 100);
        public override Color ToolStripDropDownBackground => Panel;
        public override Color ImageMarginGradientBegin => Panel;
        public override Color ImageMarginGradientMiddle => Panel;
        public override Color ImageMarginGradientEnd => Panel;
        public override Color MenuBorder => Line;
        public override Color MenuItemBorder => Accent;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuItemPressedGradientBegin => Press;
        public override Color MenuItemPressedGradientMiddle => Press;
        public override Color MenuItemPressedGradientEnd => Press;
        public override Color ToolStripGradientBegin => Panel;
        public override Color ToolStripGradientMiddle => Panel;
        public override Color ToolStripGradientEnd => Panel;
        public override Color ToolStripBorder => Line;
        public override Color ButtonSelectedGradientBegin => Hover;
        public override Color ButtonSelectedGradientMiddle => Hover;
        public override Color ButtonSelectedGradientEnd => Hover;
        public override Color ButtonSelectedHighlight => Hover;
        public override Color ButtonSelectedBorder => Accent;
        public override Color ButtonPressedGradientBegin => Press;
        public override Color ButtonPressedGradientMiddle => Press;
        public override Color ButtonPressedGradientEnd => Press;
        public override Color ButtonPressedHighlight => Press;
        public override Color ButtonPressedBorder => Accent;
        public override Color ButtonCheckedGradientBegin => Press;
        public override Color ButtonCheckedGradientMiddle => Press;
        public override Color ButtonCheckedGradientEnd => Press;
        public override Color ButtonCheckedHighlight => Press;
        public override Color CheckBackground => Press;
        public override Color CheckSelectedBackground => Press;
        public override Color CheckPressedBackground => Press;
        public override Color SeparatorDark => Line;
        public override Color SeparatorLight => Line;
        public override Color StatusStripGradientBegin => Panel;
        public override Color StatusStripGradientEnd => Panel;
        public override Color OverflowButtonGradientBegin => Panel;
        public override Color OverflowButtonGradientMiddle => Panel;
        public override Color OverflowButtonGradientEnd => Panel;
        public override Color GripDark => Line;
        public override Color GripLight => Line;
    }

    public static ToolStripProfessionalRenderer Renderer() => new(new Colors()) { RoundedEdges = false };

    public static ContextMenuStrip Menu()
    {
        var m = new ContextMenuStrip { ShowImageMargin = false, Renderer = Renderer(), ForeColor = Fg, BackColor = Panel };
        return m;
    }
}

// ListView bez migotania
class BufferedListView : ListView
{
    public BufferedListView() { DoubleBuffered = true; }
}

// Proste okienko z jednym polem tekstowym (nazwa pulpitu)
static class Ask
{
    public static string Text(IWin32Window owner, string title, string label, string def = "")
    {
        using var f = new Form
        {
            Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false, Font = new Font("Segoe UI", 9.5f),
            ClientSize = new Size(380, 120), TopMost = true
        };
        f.Controls.Add(new Label { Text = label, Left = 14, Top = 14, Width = 350, Height = 22 });
        var tb = new TextBox { Left = 14, Top = 40, Width = 352, Text = def };
        f.Controls.Add(tb);
        var ok = new Button { Text = "OK", Left = 196, Top = 78, Width = 80, Height = 28, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Anuluj", Left = 286, Top = 78, Width = 80, Height = 28, DialogResult = DialogResult.Cancel };
        f.Controls.Add(ok); f.Controls.Add(cancel);
        f.AcceptButton = ok; f.CancelButton = cancel;
        f.Shown += (_, _) => { tb.SelectAll(); tb.Focus(); };
        return f.ShowDialog(owner) == DialogResult.OK && tb.Text.Trim().Length > 0 ? tb.Text.Trim() : null;
    }
}
