using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace MrPromptDeck;

static class Icons
{
    const int N = 256;

    public static Bitmap Make(Item it)
    {
        try
        {
            if (!string.IsNullOrEmpty(it.Icon) && File.Exists(it.Icon)) return FromFile(it.Icon);
            switch (it.Kind)
            {
                case "folder": return Folder(ParseColor(it.Color, Color.FromArgb(0xf5, 0xa6, 0x23)));
                case "url": return Globe();
                case "settings": return Gear();
                case "desks": return Desks();
                case "brand": return (it.Path ?? "").Contains("github", StringComparison.OrdinalIgnoreCase) ? GitHub() : Site();
                default:
                    if (File.Exists(it.Path)) return FromExe(it.Path);
                    if (Directory.Exists(it.Path)) return Folder(ParseColor(it.Color, Color.FromArgb(0xf5, 0xa6, 0x23)));
                    return Missing();
            }
        }
        catch { return Missing(); }
    }

    public static Color ParseColor(string s, Color def)
    {
        try { if (!string.IsNullOrWhiteSpace(s)) return ColorTranslator.FromHtml(s.Trim()); } catch { }
        return def;
    }

    static Bitmap Fit(Image src)
    {
        var bm = new Bitmap(N, N, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bm);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float k = Math.Min((float)N / src.Width, (float)N / src.Height);
        float w = src.Width * k, h = src.Height * k;
        g.DrawImage(src, (N - w) / 2, (N - h) / 2, w, h);
        return bm;
    }

    static Bitmap FromFile(string path)
    {
        if (path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
        {
            using var ic = new Icon(path, new Size(N, N));
            using var b = ic.ToBitmap();
            return Fit(b);
        }
        using var img = Image.FromFile(path);
        return Fit(img);
    }

    // Odczytuje ze skrótu .lnk: (plik z ikoną, indeks ikony, cel skrótu)
    static (string icon, int idx, string target) ReadLnk(string lnk)
    {
        try
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return (null, 0, null);
            dynamic sh = Activator.CreateInstance(t);
            dynamic sc = sh.CreateShortcut(lnk);
            string target = sc.TargetPath;
            string loc = sc.IconLocation;   // "ścieżka,indeks"
            string icon = null; int idx = 0;
            if (!string.IsNullOrWhiteSpace(loc))
            {
                int c = loc.LastIndexOf(',');
                icon = c > 0 ? loc.Substring(0, c) : loc;
                if (c > 0) int.TryParse(loc.Substring(c + 1), out idx);
                icon = Environment.ExpandEnvironmentVariables(icon.Trim());
            }
            return (icon, idx, target);
        }
        catch { return (null, 0, null); }
    }

    static Bitmap TryExtract(string file, int idx)
    {
        try
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
            if (file.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
            {
                using var i = new Icon(file, new Size(N, N)); using var b = i.ToBitmap(); return Fit(b);
            }
            using var ic = Icon.ExtractIcon(file, idx, N);
            if (ic == null) return null;
            using var bb = ic.ToBitmap(); return Fit(bb);
        }
        catch { return null; }
    }

    static Bitmap FromExe(string path)
    {
        // skrót: bierzemy natywną ikonę aplikacji, do której prowadzi (duża, ostra)
        if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            var (icon, idx, target) = ReadLnk(path);
            var r = TryExtract(icon, idx) ?? TryExtract(target, 0);
            if (r != null) return r;
        }
        try
        {
            using var ic = Icon.ExtractIcon(path, 0, N);
            if (ic != null) { using var b = ic.ToBitmap(); return Fit(b); }
        }
        catch { }
        using var ic2 = Icon.ExtractAssociatedIcon(path);
        using var b2 = ic2.ToBitmap();
        return Fit(b2);
    }

    static Graphics Start(Bitmap bm)
    {
        var g = Graphics.FromImage(bm);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        return g;
    }

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static Color Mix(Color a, Color b, float t) =>
        Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    static Bitmap Folder(Color c)
    {
        var bm = new Bitmap(N, N, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Start(bm);
        var dark = Mix(c, Color.Black, 0.35f);
        var light = Mix(c, Color.White, 0.35f);
        // zakładka i tył
        using (var back = Round(new RectangleF(24, 44, 208, 170), 22))
        using (var br = new LinearGradientBrush(new RectangleF(24, 44, 208, 170), dark, Mix(c, Color.Black, 0.15f), 90f))
            g.FillPath(br, back);
        using (var tab = Round(new RectangleF(24, 34, 98, 40), 14))
        using (var br = new SolidBrush(dark)) g.FillPath(br, tab);
        // przód
        var front = new RectangleF(16, 84, 224, 138);
        using (var fp = Round(front, 22))
        using (var br = new LinearGradientBrush(front, light, c, 90f))
            g.FillPath(br, fp);
        using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 3f))
        using (var fp = Round(new RectangleF(18, 86, 220, 134), 20)) g.DrawPath(pen, fp);
        return bm;
    }

    static Bitmap Globe()
    {
        var bm = new Bitmap(N, N, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Start(bm);
        var r = new RectangleF(24, 24, 208, 208);
        using (var br = new LinearGradientBrush(r, Color.FromArgb(0x4a, 0xa3, 0xdf), Color.FromArgb(0x2a, 0x5f, 0xb0), 90f)) g.FillEllipse(br, r);
        using var pen = new Pen(Color.FromArgb(200, 255, 255, 255), 6f);
        g.DrawEllipse(pen, r);
        g.DrawEllipse(pen, 80, 24, 96, 208);
        g.DrawLine(pen, 24, 128, 232, 128);
        g.DrawArc(pen, 40, 60, 176, 120, 0, -180);
        g.DrawArc(pen, 40, 76, 176, 120, 0, 180);
        return bm;
    }

    static Bitmap Gear()
    {
        var bm = new Bitmap(N, N, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Start(bm);
        var r = new RectangleF(16, 16, 224, 224);
        using (var p = Round(r, 52))
        using (var br = new LinearGradientBrush(r, Color.FromArgb(0x8a, 0x93, 0xa6), Color.FromArgb(0x4a, 0x50, 0x60), 90f)) g.FillPath(br, p);
        var path = new GraphicsPath();
        var pts = new System.Collections.Generic.List<PointF>();
        const int teeth = 8; float cx = 128, cy = 128, ro = 84, ri = 66;
        for (int i = 0; i < teeth * 4; i++)
        {
            double a = (i - 0.5) * Math.PI * 2 / (teeth * 4);
            float rr = (i % 4 == 1 || i % 4 == 2) ? ro : ri;
            pts.Add(new PointF(cx + (float)(rr * Math.Cos(a)), cy + (float)(rr * Math.Sin(a))));
        }
        path.AddPolygon(pts.ToArray());
        path.AddEllipse(cx - 28, cy - 28, 56, 56);
        using (var br = new SolidBrush(Color.FromArgb(245, 255, 255, 255))) g.FillPath(br, path);
        return bm;
    }

    // ikona "Pulpity": trzy ułożone okna na gradiencie marki
    static Bitmap Desks()
    {
        var bm = new Bitmap(N, N, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Start(bm);
        var r = new RectangleF(16, 16, 224, 224);
        using (var p = Round(r, 52))
        using (var br = new LinearGradientBrush(r, Color.FromArgb(99, 102, 241), Color.FromArgb(16, 185, 129), 45f)) g.FillPath(br, p);
        for (int i = 0; i < 3; i++)
        {
            var c = new RectangleF(48 + i * 22, 48 + (2 - i) * 22, 112, 88);
            using var p = Round(c, 12);
            using (var br = new SolidBrush(Color.FromArgb(i == 2 ? 245 : 110 + i * 40, 255, 255, 255))) g.FillPath(br, p);
            using var pen = new Pen(Color.FromArgb(90, 30, 40, 90), 3f); g.DrawPath(pen, p);
            using var bar = new SolidBrush(Color.FromArgb(i == 2 ? 255 : 160, 99, 102, 241));
            g.FillRectangle(bar, c.X + 12, c.Y + 12, c.Width - 24, 10);
        }
        return bm;
    }

    // GitHub: ciemna kafelka z symbolem gałęzi (git), bez znaków towarowych
    static Bitmap GitHub()
    {
        var bm = new Bitmap(N, N, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Start(bm);
        var r = new RectangleF(16, 16, 224, 224);
        using (var p = Round(r, 52))
        using (var br = new LinearGradientBrush(r, Color.FromArgb(0x3a, 0x40, 0x4c), Color.FromArgb(0x16, 0x19, 0x21), 90f)) g.FillPath(br, p);
        using (var p = Round(new RectangleF(18, 18, 220, 220), 50))
        using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 3f)) g.DrawPath(pen, p);
        using var line = new Pen(Color.FromArgb(245, 255, 255, 255), 14f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(line, 100, 80, 100, 178);                 // pień
        g.DrawBezier(line, 100, 150, 100, 118, 160, 126, 160, 88);   // odnoga
        using var fill = new SolidBrush(Color.FromArgb(0x16, 0x19, 0x21));
        using var ring = new Pen(Color.White, 12f);
        foreach (var (x, y) in new[] { (100f, 74f), (100f, 184f), (160f, 82f) })
        {
            g.FillEllipse(fill, x - 19, y - 19, 38, 38);
            g.DrawEllipse(ring, x - 19, y - 19, 38, 38);
        }
        return bm;
    }

    // strona autora: kafelka w barwach marki z globusem
    static Bitmap Site()
    {
        var bm = new Bitmap(N, N, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Start(bm);
        var r = new RectangleF(16, 16, 224, 224);
        using (var p = Round(r, 52))
        using (var br = new LinearGradientBrush(r, Color.FromArgb(99, 102, 241), Color.FromArgb(16, 185, 129), 45f)) g.FillPath(br, p);
        using var pen = new Pen(Color.FromArgb(245, 255, 255, 255), 9f);
        var gr = new RectangleF(56, 56, 144, 144);
        g.DrawEllipse(pen, gr);
        g.DrawEllipse(pen, 92, 56, 72, 144);
        g.DrawLine(pen, 56, 128, 200, 128);
        g.DrawArc(pen, 66, 82, 124, 90, 0, -180);
        g.DrawArc(pen, 66, 92, 124, 90, 0, 180);
        return bm;
    }

    // logo na wypustce docka: ikona programu w pełnej rozdzielczości
    public static Bitmap Logo()
    {
        try
        {
            using var ic = Icon.ExtractIcon(Environment.ProcessPath, 0, N);
            if (ic != null) { using var b = ic.ToBitmap(); return Fit(b); }
        }
        catch { }
        try { using var ic = new Icon(Brand.AppIcon(), 64, 64); using var b = ic.ToBitmap(); return Fit(b); }
        catch { return Missing(); }
    }

    static Bitmap Missing()
    {
        var bm = new Bitmap(N, N, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Start(bm);
        using (var p = Round(new RectangleF(28, 28, 200, 200), 40))
        {
            using var br = new SolidBrush(Color.FromArgb(70, 128, 128, 140)); g.FillPath(br, p);
            using var pen = new Pen(Color.FromArgb(180, 200, 200, 210), 6f) { DashStyle = DashStyle.Dash }; g.DrawPath(pen, p);
        }
        using var f = new Font("Segoe UI", 110, FontStyle.Bold, GraphicsUnit.Pixel);
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString("?", f, Brushes.White, new RectangleF(0, 0, N, N), sf);
        return bm;
    }
}
