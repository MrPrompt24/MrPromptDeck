using System;
using System.Drawing;
using System.Windows.Forms;

namespace MrPromptDeck;

// Wspólne dla pulpitów i sejfów: podmenu „Widok / rozmiar ikon” i „Sortuj według” w menu prawego przycisku.
static class ViewMenu
{
    public static readonly (string Text, int Px)[] Sizes = { ("Małe ikony", 16), ("Średnie ikony", 32), ("Duże ikony", 48), ("Bardzo duże ikony", 64) };
    public static readonly (string Text, string Key)[] Sorts = { ("Nazwa", "name"), ("Typ", "type"), ("Rozmiar", "size"), ("Data zmiany", "date") };

    static ToolStripMenuItem Sub(string text)
    {
        var mi = new ToolStripMenuItem(text);
        mi.DropDown.Renderer = Theme.Renderer(); mi.DropDown.ForeColor = Theme.Fg; mi.DropDown.BackColor = Theme.Panel;
        return mi;
    }

    // view: "icons" | "details"; px: rozmiar ikon; setLayout(view, px); setSort(klucz, malejąco)
    public static void Add(ContextMenuStrip m, string view, int px, string sortBy, bool desc, Action<string, int> setLayout, Action<string, bool> setSort)
    {
        var v = Sub("Widok (rozmiar ikon)");
        foreach (var (t, p) in Sizes)
        {
            int pp = p;
            v.DropDownItems.Add(new ToolStripMenuItem(t, null, (_, _) => setLayout("icons", pp)) { Checked = view != "details" && px == p });
        }
        v.DropDownItems.Add("-");
        v.DropDownItems.Add(new ToolStripMenuItem("Szczegóły (lista)", null, (_, _) => setLayout("details", px)) { Checked = view == "details" });
        m.Items.Add(v);

        var s = Sub("Sortuj według");
        foreach (var (t, k) in Sorts)
        {
            var kk = k;
            s.DropDownItems.Add(new ToolStripMenuItem(t, null, (_, _) => setSort(kk, desc)) { Checked = sortBy == k });
        }
        s.DropDownItems.Add("-");
        s.DropDownItems.Add(new ToolStripMenuItem("Rosnąco", null, (_, _) => setSort(sortBy, false)) { Checked = !desc });
        s.DropDownItems.Add(new ToolStripMenuItem("Malejąco", null, (_, _) => setSort(sortBy, true)) { Checked = desc });
        m.Items.Add(s);
    }

    public static Bitmap Scale(Bitmap src, int px)
    {
        if (src.Width == px) return src;
        var b = new Bitmap(px, px, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(b);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        g.DrawImage(src, 0, 0, px, px);
        src.Dispose();
        return b;
    }
}
