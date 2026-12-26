using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Pixels that lie behind a piece of glass. X, Y: where the first pixel sits on the screen.
class Back
{
    public int[] Px; public int W, H; public double X, Y;

    public static Back From(BitmapSource s, double x, double y)
    {
        var b = new Back { W = s.PixelWidth, H = s.PixelHeight, X = x, Y = y }; b.Px = new int[b.W * b.H];
        s.CopyPixels(b.Px, b.W * 4, 0); return b;
    }

    // one row of screen pixels, or null
    public static int[] Row(int x, int y, int w)
    {
        try
        {
            using (var bmp = new System.Drawing.Bitmap(w, 1, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(x, y, 0, 0, bmp.Size);
                var px = new int[w]; for (int i = 0; i < w; i++) px[i] = bmp.GetPixel(i, 0).ToArgb(); return px;
            }
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }
    // keeps the broad areas of a row and drops thin things such as letters and icons
    public static int[] Broad(int[] row, int half)
    {
        Func<int, int> light = c => (c >> 16 & 255) * 3 + (c >> 8 & 255) * 6 + (c & 255); var res = new int[row.Length];
        for (int i = 0; i < row.Length; i++) { int a = Math.Max(0, i - half), b = Math.Min(row.Length - 1, i + half); var part = new int[b - a + 1]; var key = new int[part.Length]; for (int k = a; k <= b; k++) { part[k - a] = row[k]; key[k - a] = light(row[k]); } Array.Sort(key, part); res[i] = part[part.Length / 2]; }
        return res;
    }

    // one pixel wide, straight from the screen
    public static BitmapSource Column(int x, int y, int h)
    {
        try
        {
            using (var bmp = new System.Drawing.Bitmap(1, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(x, y, 0, 0, bmp.Size);
                var px = new int[h]; for (int i = 0; i < h; i++) px[i] = bmp.GetPixel(0, i).ToArgb();
                var s = BitmapSource.Create(1, h, 96, 96, PixelFormats.Bgr32, null, px, 4); s.Freeze(); return s;
            }
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }

    // what is on the screen right now, kept in memory only. Call it before our own window shows there
    public static Back Screen(Rect r, double blur)
    {
        double k = Shell.Scale; int w = (int)(r.Width * k), h = (int)(r.Height * k);
        try
        {
            using (var bmp = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen((int)(r.X * k), (int)(r.Y * k), 0, 0, bmp.Size);
                var d = bmp.LockBits(new System.Drawing.Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, bmp.PixelFormat);
                var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, d.Scan0, d.Stride * h, d.Stride);
                bmp.UnlockBits(d);
                return From(Look.Paint(new ImageBrush(src) { Stretch = Stretch.Fill }, r.Width, r.Height, blur, 0), r.X, r.Y);
            }
        }
        catch (System.ComponentModel.Win32Exception) { return null; } // the screen is locked or an admin prompt is up
    }
}

// Liquid glass: bends what lies behind it at the rim, splits colours a little there, and catches light on the edge.
// shortcut: drawn at 100% scale and stretched, so slightly soft on scaled screens; draw at Shell.Scale if that shows
class Glass : FrameworkElement
{
    public Func<Back> Behind; public Func<Size, Point> At;
    public double Radius, Bezel = 20, Bend = 30, TintA = .5; public Color Tint;
    BitmapSource img;

    public void Redraw()
    {
        int w = (int)Math.Ceiling(ActualWidth), h = (int)Math.Ceiling(ActualHeight);
        if (w < 1 || h < 1) return;
        Point p = At(RenderSize);
        img = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, Draw(Behind(), p.X, p.Y, w, h, Radius, Bezel, Bend, Tint, TintA), w * 4);
        InvalidateVisual();
    }
    protected override void OnRenderSizeChanged(SizeChangedInfo i) { base.OnRenderSizeChanged(i); Redraw(); }
    protected override void OnRender(DrawingContext dc) { if (img != null) dc.DrawImage(img, new Rect(0, 0, img.PixelWidth, img.PixelHeight)); }

    static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

    // one colour channel, blended from the four nearest pixels
    static double Pick(Back b, double x, double y, int shift)
    {
        x = Math.Max(0, Math.Min(b.W - 1.001, x)); y = Math.Max(0, Math.Min(b.H - 1.001, y));
        int i = (int)x, j = (int)y, o = j * b.W + i; double fx = x - i, fy = y - j;
        return (((b.Px[o] >> shift) & 255) * (1 - fx) + ((b.Px[o + 1] >> shift) & 255) * fx) * (1 - fy) + (((b.Px[o + b.W] >> shift) & 255) * (1 - fx) + ((b.Px[o + b.W + 1] >> shift) & 255) * fx) * fy;
    }

    public static int[] Draw(Back b, double ox, double oy, int w, int h, double radius, double bezel, double bend, Color tint, double tintA)
    {
        var o = new int[w * h]; radius = Math.Min(radius, Math.Min(w, h) / 2.0); bezel = Math.Min(bezel, radius); ox -= b.X; oy -= b.Y;
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                double px = x + .5 - w / 2.0, py = y + .5 - h / 2.0, qx = Math.Abs(px) - (w / 2.0 - radius), qy = Math.Abs(py) - (h / 2.0 - radius);
                double mx = Math.Max(qx, 0), my = Math.Max(qy, 0), len = Math.Sqrt(mx * mx + my * my), depth = radius - len - Math.Min(Math.Max(qx, qy), 0);
                double cover = radius == 0 ? 1 : Clamp(depth + .5); if (cover <= 0) continue;
                double nx = 0, ny = 0, push = 0, shine = 0;
                if (depth < bezel)
                {
                    if (len > 0) { nx = Math.Sign(px) * mx / len; ny = Math.Sign(py) * my / len; } else if (qx > qy) nx = Math.Sign(px); else ny = Math.Sign(py);
                    double u = 1 - Clamp(depth / bezel); push = bend * (1 - Math.Sqrt(1 - u * u));
                    double lit = -.45 * nx - .89 * ny; lit = lit > 0 ? lit * lit : lit * lit * .55; // light from the top left, a weaker glint opposite
                    double line = Clamp(1.7 - depth); shine = line * (.1 + .6 * lit) + u * u * u * .16 * lit;
                }
                double sx = ox + x, sy = oy + y;
                double r = Pick(b, sx - nx * push, sy - ny * push, 16), g = push == 0 ? Pick(b, sx, sy, 8) : Pick(b, sx - nx * push * .92, sy - ny * push * .92, 8), l = push == 0 ? Pick(b, sx, sy, 0) : Pick(b, sx - nx * push * .84, sy - ny * push * .84, 0);
                double grey = .3 * r + .59 * g + .11 * l;
                r = grey + (r - grey) * 1.3; g = grey + (g - grey) * 1.3; l = grey + (l - grey) * 1.3;
                r += (tint.R - r) * tintA; g += (tint.G - g) * tintA; l += (tint.B - l) * tintA;
                r += (255 - r) * shine; g += (255 - g) * shine; l += (255 - l) * shine;
                o[y * w + x] = (int)(255 * cover) << 24 | (int)(Clamp(r / 255) * 255 * cover) << 16 | (int)(Clamp(g / 255) * 255 * cover) << 8 | (int)(Clamp(l / 255) * 255 * cover);
            }
        });
        return o;
    }
}

// Inline file results and sums for the search window.
static class Finder
{
    // the index also returns entries with no path, and files that are gone by now
    public static bool Usable(string p) { return (File.Exists(p) || Directory.Exists(p)) && !p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase); }

    // ".txt" gives the apps that open such files, the usual one first
    public static bool IsType(string q) { return System.Text.RegularExpressions.Regex.IsMatch(q, @"^\.[A-Za-z0-9_+-]{1,15}$"); }
    public static List<App> OpensWith(string ext)
    {
        var l = new List<App>(); var s = new System.Text.StringBuilder(300); int n = 300;
        Action<string, string> add = (name, path) =>
        {
            App a = Apps.All.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? Apps.All.FirstOrDefault(x => path != "" && x.Exe.Equals(path, StringComparison.OrdinalIgnoreCase)) ?? (File.Exists(path) ? Apps.FromExe(path) : null);
            if (a != null && !l.Any(x => x.Name.Equals(a.Name, StringComparison.OrdinalIgnoreCase))) l.Add(a);
        };
        if (AssocQueryString(0x400, 21, ext, null, s, ref n) == 0 && s.ToString().Contains("!")) // a Store app; some, like Photos, are missing from the Start list
        {
            string id = s.ToString(); App a = Apps.All.FirstOrDefault(x => x.Aumid.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (a == null) { n = 300; s.Clear(); if (AssocQueryString(0x400, 4, ext, null, s, ref n) == 0) a = new App { Name = s.ToString(), Aumid = id, Launch = Apps.Folder + id }; }
            if (a != null) l.Add(a);
        }
        n = 300; s.Clear();
        if (AssocQueryString(0x400, 4, ext, "open", s, ref n) == 0) { string name = s.ToString(); n = 300; s.Clear(); add(name, AssocQueryString(0x400, 2, ext, "open", s, ref n) == 0 ? s.ToString() : ""); }
        IEnumAssocHandlers all; if (SHAssocEnumHandlers(ext, 1, out all) != 0) return l;
        IAssocHandler h; int got; while (l.Count < 4 && all.Next(1, out h, out got) == 0 && got == 1) { string path, name; if (h.GetName(out path) == 0 && h.GetUIName(out name) == 0) add(name ?? "", path ?? ""); }
        return l;
    }
    [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int AssocQueryString(int flags, int what, string ext, string verb, System.Text.StringBuilder s, ref int n);
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int SHAssocEnumHandlers(string ext, int filter, out IEnumAssocHandlers e);

    // files that programs keep for themselves come after the user's own
    public static bool Hidden(string p) { return p.Contains(@"\.") || p.IndexOf(@"\AppData\", StringComparison.OrdinalIgnoreCase) >= 0 || p.Contains(@"\node_modules\") || p.Contains(@"\Sdk\"); }

    // newest matching files from the index Windows already keeps
    public static List<string> Files(string q)
    {
        var l = new List<string>(); q = q.Replace("'", " ").Replace("\"", " ").Trim();
        if (q.Length < 2) return l;
        using (var c = new System.Data.OleDb.OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';"))
        {
            c.Open();
            using (var cmd = new System.Data.OleDb.OleDbCommand("SELECT TOP 60 System.ItemPathDisplay FROM SystemIndex WHERE SCOPE='file:' AND CONTAINS(System.FileName, '\"" + q + "*\"') ORDER BY System.DateModified DESC", c))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) { string p = r[0] as string; if (Usable(p)) l.Add(p); }
        }
        return l.OrderBy(Hidden).Take(5).ToList();
    }

    // "12*3.5" gives "42"; null when it is not a sum
    public static string Sum(string q)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(q, @"^[\d\s.()+*/-]*\d[\d\s.()]*[+*/-][\d\s.()+*/-]*\d[\s)]*$")) return null;
        try
        {
            string s = System.Text.RegularExpressions.Regex.Replace(q, @"(?<![\d.])\d+(?![\d.])", "$0.0");
            double v = Convert.ToDouble(new System.Data.DataTable().Compute(s, null), System.Globalization.CultureInfo.InvariantCulture);
            return double.IsNaN(v) || double.IsInfinity(v) ? null : v.ToString("0.##########");
        }
        catch (System.Data.DataException) { return null; } catch (ArithmeticException) { return null; }
    }
}

[System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("973810AE-9599-4B88-9E4D-6EE98C9552DA"), System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
interface IEnumAssocHandlers { [System.Runtime.InteropServices.PreserveSig] int Next(int n, out IAssocHandler h, out int got); }
[System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("F04061AC-1659-4A3F-A954-775AA57FC083"), System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
interface IAssocHandler { [System.Runtime.InteropServices.PreserveSig] int GetName([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] out string s); [System.Runtime.InteropServices.PreserveSig] int GetUIName([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] out string s); }
