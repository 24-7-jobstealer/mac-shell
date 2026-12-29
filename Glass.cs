using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

// Pixels that lie behind a piece of glass. X, Y: where the first pixel sits on the screen. Step: how far apart the pixels are.
class Back
{
    public int[] Px; public int W, H; public double X, Y, Step = 1;

    public static Back From(BitmapSource s, double x, double y)
    {
        var b = new Back { W = s.PixelWidth, H = s.PixelHeight, X = x, Y = y }; b.Px = new int[b.W * b.H];
        s.CopyPixels(b.Px, b.W * 4, 0); return b;
    }

    BitmapSource pic; // the same as a picture, for the graphics card. Of a whole screen only the bottom, where the dock is
    public BitmapSource Picture { get { if (pic == null) { int skip = PicTop; pic = BitmapSource.Create(W, H - skip, 96, 96, PixelFormats.Bgr32, null, skip == 0 ? Px : Px.Skip(skip * W).ToArray(), W * 4); pic.Freeze(); } return pic; } }
    public int PicTop { get { return Math.Max(0, H - 420); } }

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
    // the colour most of a row has, which is the app's background. the one from before stays while a quarter of the row still has it, so scrolling does not make it jump
    public static int Most(int[] row, int? before)
    {
        Func<int, int, bool> near = (a, b) => new[] { 0, 8, 16 }.All(s => Math.Abs((a >> s & 255) - (b >> s & 255)) <= 6);
        var like = before == null ? new int[0] : row.Where(c => near(c, before.Value)).ToArray();
        if (like.Length == 0 || like.Length * 4 < row.Length) like = row.GroupBy(c => c & 0xF0F0F0).OrderByDescending(x => x.Count()).First().ToArray();
        return like.GroupBy(c => c).OrderByDescending(x => x.Count()).First().Key; // the exact shade, so there is no seam
    }
    // greys down a strong colour, leaves quiet ones as they are
    public static int Neutral(int c)
    {
        var p = new[] { c >> 16 & 255, c >> 8 & 255, c & 255 }; int spread = p.Max() - p.Min(); if (spread <= 40) return c;
        double grey = p.Average(); var q = p.Select(v => (int)(grey + (v - grey) * 40 / spread)).ToArray(); return -16777216 | q[0] << 16 | q[1] << 8 | q[2];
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

    // ---- one that follows the screen: Fine is the picture itself, Px and Picture the blurred one. Live writes new pixels into both
    public Rect Area; public double K = 1, FineStep; public int Left, Top, Wide, High, Version; public double Dark, Light; public WriteableBitmap Fine; public volatile bool Over, Paused, Followed, Blurred; // Blurred: a glass here is drawn from Px, so the blurred one has to follow too
    static Back Following(Rect r)
    {
        double k = Shell.Scale; var b = new Back { K = k, Left = (int)Math.Round(r.X * k), Top = (int)Math.Round(r.Y * k), Wide = Math.Max(8, (int)Math.Round(r.Width * k)), High = Math.Max(8, (int)Math.Round(r.Height * k)), FineStep = 1 / k, Step = Live.Cell / k };
        b.X = b.Left / k; b.Y = b.Top / k; b.Area = new Rect(b.X, b.Y, b.Wide / k, b.High / k); b.W = (b.Wide + Live.Cell - 1) / Live.Cell; b.H = (b.High + Live.Cell - 1) / Live.Cell;
        b.Fine = new WriteableBitmap(b.Wide, b.High, 96, 96, PixelFormats.Bgr32, null); b.pic = new WriteableBitmap(b.W, b.H, 96, 96, PixelFormats.Bgr32, null); return b;
    }
    public void Write(int[] px, int stride, int[] soft, bool always = false)
    {
        Version++; if (soft != null) { ((WriteableBitmap)pic).WritePixels(new Int32Rect(0, 0, W, H), soft, W * 4, 0); Px = soft; }
        if (Glass.Mode != 2 && !always) return; Fine.WritePixels(new Int32Rect(0, 0, Wide, High), px, stride * 4, 0); var many = new int[256]; int n = 0;
        for (int y = 0; y < High; y += 3) for (int x = y % 2; x < Wide; x += 3, n++) { int c = px[y * stride + x]; many[(77 * (c >> 16 & 255) + 151 * (c >> 8 & 255) + 28 * (c & 255)) >> 8]++; }
        Dark = Share(many, .01 * n); Light = Share(many, .99 * n); // so that a few lines of text count too: they are what makes words on clear glass hard to read
    }
    static double Share(int[] many, double part) { int n = 0, i = 0; while (i < 255 && (n += many[i]) < part) i++; return i / 255.0; } // so many pixels are darker than what comes out: 0 black to 1 white
    static int[] first = new int[0]; // used again for every panel: a new one each time piles up megabytes until the next clean-up
    void Start(int[] px, bool always = false) { int[] soft = null, spare = null; Live.Soften(px, Wide, Wide, High, ref soft, ref spare); Write(px, Wide, soft, always); }

    // starts with what is on the screen right now. Call it before our own window shows there. always: the sharp picture too, whatever the glass is set to
    public static Back Screen(Rect r, bool always = false)
    {
        if (Glass.Mode == 0 && !always) return null;
        try
        {
            var b = Following(r);
            using (var bmp = new System.Drawing.Bitmap(b.Wide, b.High, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(b.Left, b.Top, 0, 0, bmp.Size);
                var d = bmp.LockBits(new System.Drawing.Rectangle(0, 0, b.Wide, b.High), System.Drawing.Imaging.ImageLockMode.ReadOnly, bmp.PixelFormat);
                if (first.Length < b.Wide * b.High) first = new int[b.Wide * b.High]; Marshal.Copy(d.Scan0, first, 0, b.Wide * b.High); bmp.UnlockBits(d);
            }
            b.Start(first, always); return b;
        }
        catch (System.ComponentModel.Win32Exception) { return null; } // the screen is locked or an admin prompt is up
    }
    // the whole main screen from a picture that never changes, for the lock screen. Nothing may look at what really lies behind that
    public static Back Still(Back s, double x = 0, double y = 0) { var b = Following(new Rect(x, y, s.W / Shell.Scale, s.H / Shell.Scale)); b.Start(s.Px); b.Followed = true; return b; }
    // the same from a small picture of soft colours, one pixel for each z of the screen: so little that it can change ten times a second
    public static Back Soft(int[] px, int w, int h, double x, double y, double z)
    {
        var b = new Back { K = Shell.Scale, X = x, Y = y, Wide = w, High = h, FineStep = z, Step = z * Live.Cell, Area = new Rect(x, y, w * z, h * z), W = (w + Live.Cell - 1) / Live.Cell, H = (h + Live.Cell - 1) / Live.Cell };
        b.Fine = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null); b.pic = new WriteableBitmap(b.W, b.H, 96, 96, PixelFormats.Bgr32, null); b.Start(px); b.Followed = true; return b;
    }
    public void Refill(int[] px) { Start(px); } // another picture, for the same glass
    // starts with a piece of the wallpaper, for a window that is already there
    public static Back Paper(Rect r)
    {
        var b = Following(r); Back p = Look.Clear; var px = new int[b.Wide * b.High];
        for (int y = 0; y < b.High; y++) for (int x = 0; x < b.Wide; x++) px[y * b.Wide + x] = p.Px[Math.Max(0, Math.Min(p.H - 1, (int)(b.Y + y / b.K))) * p.W + Math.Max(0, Math.Min(p.W - 1, (int)(b.X + x / b.K)))];
        b.Start(px); return b;
    }
}

// Liquid glass. On the graphics card (Liquid in Lens.cs) in windows, from live pictures of what lies behind; drawn here where that is not possible.
// It finds its own place on the screen before every frame, so what shows through stays put while the glass slides or scrolls.
// shortcut: Draw works at 100% scale and is stretched, so slightly soft on scaled screens; only the menu bar and very old graphics cards use it
class Glass : FrameworkElement
{
    public Func<Back> Behind; public Func<Size, Point> At;
    public double Radius, Bezel = 20, Bend = 30, TintA = .5; public Color Tint; public bool Quiet = true, Calm; // Quiet: keeps very bright or dark things behind it down, for text. Calm: always there, so it only looks after its place for a moment after Redraw
    public Action Drawn; // told after every new picture
    public Color? Flat; // the plain colour when glass is off, else the usual grey
    BitmapSource img; int[] room; Liquid fx; ImageBrush fine; DateTime until; bool ticking; int version; Rect was; double shade = -1;
    static readonly bool can = RenderCapability.IsPixelShaderVersionSupported(3, 0);
    // 0 off: plain panels, nothing looks at the screen. 1 light: drawn once here from the picture at opening, only search and the dock follow slowly. 2 realtime: the middle is open, so what lies behind shows by itself, and only the rim is painted, from live pictures
    public static int Mode = 2; public bool Follow, Bright, Whole; // Bright: open, and on an HDR screen. Whole: the middle is painted too, from the live picture. For glass with see-through colours on it: over an open middle Windows mixes those, on an HDR screen far brighter than over the rim, which shows as a rectangle, and never in screenshots

    public const double Steep = 2.6; public double Veil = Look.Frost(1); // Steep: the shader covers less than TintA says, so the rim still shows. how much of the shade for text and of the haze over dark things there is: the lower half of the slider takes them away

    public Glass() { Loaded += (s, e) => Redraw(); Unloaded += (s, e) => Tick(false); }
    public void Redraw()
    {
        if (ActualWidth < 1 || ActualHeight < 1) return; var src = PresentationSource.FromVisual(this);
        if (Mode == 0) { InvalidateVisual(); return; }
        if (Mode == 2 && Radius > 0 && can && src != null && (fx != null || (fx = Liquid.Make()) != null)) { if (Effect == null) { Effect = fx; InvalidateVisual(); } was = Rect.Empty; Aim(); }
        else { int w = (int)Math.Ceiling(ActualWidth), h = (int)Math.Ceiling(ActualHeight); Back b = Behind(); Point p = At(RenderSize); version = b.Version; b.Blurred = true; room = Draw(b, p.X, p.Y, w, h, Radius, Bezel, Bend, Tint, TintA, room); img = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, room, w * 4); InvalidateVisual(); }
        if (src != null && Radius > 0) { until = DateTime.UtcNow.AddSeconds(.7); Tick(true); if (TintA < 1 && (Mode == 2 || Calm || Follow)) { var win = src.RootVisual as Window; Back b = Behind(); Live.Follow(win, b, Calm); } }
        if (Drawn != null) Drawn();
    }
    void Tick(bool on) { if (on == ticking) return; ticking = on; if (on) CompositionTarget.Rendering += Frame; else CompositionTarget.Rendering -= Frame; }
    void Frame(object s, EventArgs e)
    {
        if (PresentationSource.FromVisual(this) == null || Calm && DateTime.UtcNow > until) { Tick(false); return; }
        if (Effect != null) { Aim(); if (Calm && Drawn != null) Drawn(); } else if (Behind().Version != version) Redraw();
    }
    // hands the shader the piece of the picture that lies behind the glass right now
    void Aim()
    {
        var win = PresentationSource.FromVisual(this).RootVisual as Window; if (win == null) return; Back b = Behind(); Point p = TransformToAncestor(win).Transform(new Point());
        double w = ActualWidth, h = ActualHeight; bool strip = b.H <= 2; var r = new Rect(win.Left + p.X - b.X, strip ? 0 : win.Top + p.Y - b.Y - b.PicTop * b.Step, w, strip ? b.H * b.Step : h); double goal = !Quiet ? .3 : Tint.R < 128 ? b.Light : b.Dark; if (r == was && Math.Abs(goal - shade) < .01) return; shade = shade < 0 ? goal : shade + (goal - shade) * .15; was = r; bool open = win.AllowsTransparency && !Whole; fx.Open(open, Bright = open && b.Fine != null && Hdr.At(new Point((win.Left + p.X + w / 2) * b.K, (win.Top + p.Y + h / 2) * b.K)));
        if (fine == null || fine.ImageSource != (b.Fine ?? b.Picture)) { fine = Brush(b.Fine ?? b.Picture); InvalidateVisual(); }
        double f = b.Fine == null ? b.Step : b.FineStep; fine.Viewbox = new Rect(r.X / f, r.Y / f, r.Width / f, r.Height / f);
        double wide = b.Picture.PixelWidth * b.Step, high = b.Picture.PixelHeight * b.Step; // outside the picture its last pixels go on
        Func<double, double, double> from = (v, size) => v <= 0 ? 0 : Math.Min(1, v) + 2 / size, to = (v, size) => v >= 1 ? 1 : Math.Max(0, v) - 2 / size;
        double radius = Math.Min(Radius, Math.Min(w, h) / 2);
        fx.Set(new Point4D(w, h, radius, Math.Min(Bezel * (Quiet ? .75 : 1.3), radius)), new Point4D(from(-r.X / w, w), strip ? 0 : from(-r.Y / r.Height, h), to((wide - r.X) / w, w), strip ? 1 : to((high - r.Y) / r.Height, h)),
            new Point4D(Tint.R / 255.0, Tint.G / 255.0, Tint.B / 255.0, Math.Pow(TintA, Steep)), new Point4D(Bend, !Quiet ? 0 : Tint.R < 128 ? 1 : -1, shade, Veil));
    }
    static ImageBrush Brush(BitmapSource s) { return new ImageBrush(s) { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill }; }
    protected override void OnRenderSizeChanged(SizeChangedInfo i) { base.OnRenderSizeChanged(i); Redraw(); }
    protected override void OnRender(DrawingContext dc) { if (Mode == 0) { Color c = Flat ?? (Look.Dark ? Color.FromRgb(38, 38, 42) : Color.FromRgb(244, 244, 247)); dc.DrawRoundedRectangle(new SolidColorBrush(c), Radius > 0 ? new Pen(Look.Line, 1) : null, Radius > 0 ? new Rect(.5, .5, Math.Max(0, ActualWidth - 1), Math.Max(0, ActualHeight - 1)) : new Rect(RenderSize), Radius, Radius); } else if (Effect != null) dc.DrawRectangle(fine, null, new Rect(RenderSize)); else if (img != null) dc.DrawImage(img, new Rect(0, 0, img.PixelWidth, img.PixelHeight)); }

    static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

    // one colour channel, blended from the four nearest pixels
    static double Pick(Back b, double x, double y, int shift)
    {
        x = (x + .5) / b.Step - .5; y = (y + .5) / b.Step - .5; x = Math.Max(0, Math.Min(b.W - 1.001, x)); y = Math.Max(0, Math.Min(b.H - 1.001, y));
        int i = (int)x, j = (int)y, o = j * b.W + i; double fx = x - i, fy = y - j;
        return (((b.Px[o] >> shift) & 255) * (1 - fx) + ((b.Px[o + 1] >> shift) & 255) * fx) * (1 - fy) + (((b.Px[o + b.W] >> shift) & 255) * (1 - fx) + ((b.Px[o + b.W + 1] >> shift) & 255) * fx) * fy;
    }

    public static int[] Draw(Back b, double ox, double oy, int w, int h, double radius, double bezel, double bend, Color tint, double tintA, int[] o = null)
    {
        if (o == null || o.Length < w * h) o = new int[w * h]; radius = Math.Min(radius, Math.Min(w, h) / 2.0); bezel = Math.Min(bezel, radius); ox -= b.X; oy -= b.Y;
        int edge = (int)Math.Ceiling(radius); var at = new int[w]; var part = new double[w];
        for (int x = edge; x < w - edge; x++) { double v = Math.Max(0, Math.Min(b.W - 1.001, (ox + x + .5) / b.Step - .5)); at[x] = (int)v; part[x] = v - at[x]; }
        Live.Split(h, y =>
        {
            Middle(b, o, y * w, edge, w - edge, at, part, oy + y, y + .5 - h / 2.0, h, radius, bezel, bend, tint, tintA);
            for (int x = 0; x < w; x++)
            {
                if (x == edge && x < w - edge) x = w - edge; if (x == w) break; // the corners
                double px = x + .5 - w / 2.0, py = y + .5 - h / 2.0, qx = Math.Abs(px) - (w / 2.0 - radius), qy = Math.Abs(py) - (h / 2.0 - radius);
                double mx = Math.Max(qx, 0), my = Math.Max(qy, 0), len = Math.Sqrt(mx * mx + my * my), depth = radius - len - Math.Min(Math.Max(qx, qy), 0);
                double cover = radius == 0 ? 1 : Clamp(depth + .5); if (cover <= 0) { o[y * w + x] = 0; continue; }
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
                o[y * w + x] = Mix(r, g, l, tint, tintA, shine, cover);
            }
        });
        return o;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)] static int Mix(double r, double g, double l, Color tint, double tintA, double shine, double cover)
    {
        double grey = .3 * r + .59 * g + .11 * l;
        r = grey + (r - grey) * 1.3; g = grey + (g - grey) * 1.3; l = grey + (l - grey) * 1.3;
        r += (tint.R - r) * tintA; g += (tint.G - g) * tintA; l += (tint.B - l) * tintA;
        r += (255 - r) * shine; g += (255 - g) * shine; l += (255 - l) * shine;
        return (int)(255 * cover) << 24 | (int)(Clamp(r / 255) * 255 * cover) << 16 | (int)(Clamp(g / 255) * 255 * cover) << 8 | (int)(Clamp(l / 255) * 255 * cover);
    }
    // the part of a row between the corners, which is nearly all of it: every point there is equally deep and bends straight up or down, so all that is worked out once
    static void Middle(Back b, int[] o, int row, int from, int to, int[] at, double[] part, double sy, double py, int h, double radius, double bezel, double bend, Color tint, double tintA)
    {
        double my = Math.Max(Math.Abs(py) - (h / 2.0 - radius), 0), cover = 1, push = 0, shine = 0; int ny = Math.Sign(py);
        if (my > 0)
        {
            double depth = radius - my; cover = Clamp(depth + .5); if (cover <= 0) { Array.Clear(o, row + from, Math.Max(0, to - from)); return; }
            if (depth < bezel) { double u = 1 - Clamp(depth / bezel), lit = -.89 * ny; push = bend * (1 - Math.Sqrt(1 - u * u)); lit = lit > 0 ? lit * lit : lit * lit * .55; shine = Clamp(1.7 - depth) * (.1 + .6 * lit) + u * u * u * .16 * lit; }
        }
        int[] p = b.Px; int n = b.W, r0, g0, l0; double rf, gf, lf; Line(b, sy - ny * push, out r0, out rf); Line(b, sy - ny * push * .92, out g0, out gf); Line(b, sy - ny * push * .84, out l0, out lf);
        for (int x = from; x < to; x++)
        {
            int i = at[x], r = r0 + i, g = g0 + i, l = l0 + i; double f = part[x], e = 1 - f;
            o[row + x] = Mix(((p[r] >> 16 & 255) * e + (p[r + 1] >> 16 & 255) * f) * (1 - rf) + ((p[r + n] >> 16 & 255) * e + (p[r + n + 1] >> 16 & 255) * f) * rf,
                ((p[g] >> 8 & 255) * e + (p[g + 1] >> 8 & 255) * f) * (1 - gf) + ((p[g + n] >> 8 & 255) * e + (p[g + n + 1] >> 8 & 255) * f) * gf,
                ((p[l] & 255) * e + (p[l + 1] & 255) * f) * (1 - lf) + ((p[l + n] & 255) * e + (p[l + n + 1] & 255) * f) * lf, tint, tintA, shine, cover);
        }
    }
    // words cut out of thick glass, in the middle of the screen, drawn once here because they hardly ever change. y: from the top, sharp: the picture behind, pixel by pixel. Off: plain white
    public static BitmapSource Letters(string text, double size, double y, Back sharp)
    {
        double k = Shell.Scale; var type = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal); var f = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, type, size, Brushes.White, k);
        int w = (int)Math.Ceiling((f.Width + 8) * k), h = (int)Math.Ceiling(f.Height * k); var v = new DrawingVisual(); using (var dc = v.RenderOpen()) dc.DrawText(f, new Point(4, 0)); var t = new RenderTargetBitmap(w, h, 96 * k, 96 * k, PixelFormats.Pbgra32); t.Render(v); if (Mode == 0) { t.Freeze(); return t; }
        var o = new int[w * h]; t.CopyPixels(o, w * 4, 0); var deep = Depth(o, w, h); double bezel = size * k * .075, bend = size * k * .16, tintA = Math.Min(1, (Mode == 1 ? .45 : .3) + .8 * Opt.Num("glass", 0, 0, 1)), ox = (Look.W * k - w) / 2, oy = y * k; var b = Mode == 2 ? new Back { Px = sharp.Px, W = sharp.W, H = sharp.H } : new Back { Px = Look.Soft.Px, W = Look.Soft.W, H = Look.Soft.H, Step = k };
        Live.Split(h, j =>
        {
            for (int i = 0; i < w; i++)
            {
                int at = j * w + i; double cover = (o[at] >> 24 & 255) / 255.0; if (cover == 0) continue; Func<int, int, double> d = (x, z) => deep[Math.Max(0, Math.Min(h - 1, j + z)) * w + Math.Max(0, Math.Min(w - 1, i + x))];
                double depth = deep[at], nx = d(-2, 0) - d(2, 0) + (d(-2, -2) - d(2, -2) + d(-2, 2) - d(2, 2)) / 2, ny = d(0, -2) - d(0, 2) + (d(-2, -2) - d(-2, 2) + d(2, -2) - d(2, 2)) / 2, len = Math.Sqrt(nx * nx + ny * ny); if (len > .01) { nx /= len; ny /= len; } else nx = ny = 0;
                double u = 1 - Clamp(depth / bezel), push = bend * (1 - Math.Sqrt(1 - u * u)), lit = -.45 * nx - .89 * ny; lit = lit > 0 ? lit * lit : lit * lit * .55; double shine = Clamp(2.4 - depth) * (.2 + .7 * lit) + u * u * .22 * lit, sx = ox + i, sy = oy + j;
                o[at] = Mix(Pick(b, sx - nx * push, sy - ny * push, 16), Pick(b, sx - nx * push * .92, sy - ny * push * .92, 8), Pick(b, sx - nx * push * .84, sy - ny * push * .84, 0), Colors.White, tintA, shine, cover);
            }
        });
        var s = BitmapSource.Create(w, h, 96 * k, 96 * k, PixelFormats.Pbgra32, null, o, w * 4); s.Freeze(); return s;
    }
    // how far every pixel of the words is from their edge: one walk down and one back up, then smoothed a little so the light runs evenly
    public static double[] Depth(int[] px, int w, int h)
    {
        var d = new double[w * h]; for (int i = 0; i < d.Length; i++) d[i] = (px[i] >> 24 & 255) < 128 ? 0 : 1e6; const double s = 1.4142; Func<int, int, double> at = (x, y) => x < 0 || y < 0 || x >= w || y >= h ? 0 : d[y * w + x];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (d[y * w + x] > 0) d[y * w + x] = Math.Min(d[y * w + x], Math.Min(Math.Min(at(x - 1, y), at(x, y - 1)) + 1, Math.Min(at(x - 1, y - 1), at(x + 1, y - 1)) + s));
        for (int y = h - 1; y >= 0; y--) for (int x = w - 1; x >= 0; x--) if (d[y * w + x] > 0) d[y * w + x] = Math.Min(d[y * w + x], Math.Min(Math.Min(at(x + 1, y), at(x, y + 1)) + 1, Math.Min(at(x + 1, y + 1), at(x - 1, y + 1)) + s));
        var o = new double[w * h]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (d[y * w + x] > 0) { double sum = 0; for (int j = -1; j < 2; j++) for (int i = -1; i < 2; i++) sum += at(x + i, y + j); o[y * w + x] = sum / 9; } return o;
    }
    static void Line(Back b, double y, out int start, out double part) { y = Math.Max(0, Math.Min(b.H - 1.001, (y + .5) / b.Step - .5)); int j = (int)y; start = j * b.W; part = y - j; }
}

// Keeps glass up to date with what moves behind it. Windows' magnifier can leave windows out of the picture,
// so a panel does not see itself and still shows up in screenshots and streams. One thread looks for all of them, once per frame while something moves.
static class Live
{
    [StructLayout(LayoutKind.Sequential)] struct Head { public int W, H; public Guid Format; public int Stride, Offset; public IntPtr Size; }
    delegate bool Got(IntPtr h, IntPtr src, Head sh, IntPtr dst, Head dh, RECT a, RECT b, IntPtr dirty);
    [DllImport("magnification.dll")] static extern bool MagInitialize();
    [DllImport("magnification.dll")] static extern bool MagSetWindowSource(IntPtr h, RECT r);
    [DllImport("magnification.dll")] static extern bool MagSetWindowFilterList(IntPtr h, int mode, int n, IntPtr[] l);
    [DllImport("magnification.dll")] static extern bool MagSetImageScalingCallback(IntPtr h, Got f);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);

    class Feed { public Back B; public IntPtr H; public Dispatcher Ui; public bool Stays; public volatile bool Leaves; public RECT From; public int[] Px, Last, Soft, Spare; public int Stride, Lost; public long Looked, Changed; }
    class Mag { public IntPtr H; public string Without; }
    static readonly List<Feed> feeds = new List<Feed>(); static readonly Dictionary<string, Mag> mags = new Dictionary<string, Mag>(); // a magnifier for each size, made at the first use and kept: Windows does not give everything back when they end
    static readonly AutoResetEvent go = new AutoResetEvent(false); static Thread worker; static bool came, on; static Feed cur; static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    static readonly Got got = (m, src, sh, dst, dh, a, b, d) =>
    {
        if (src == IntPtr.Zero || sh.Stride < 4 || sh.H < cur.B.High) return true; int n = sh.Stride / 4 * cur.B.High; cur.Stride = sh.Stride / 4;
        if (cur.Px == null || cur.Px.Length != n) cur.Px = new int[n]; came = N.Read(src + sh.Offset, cur.Px, n); return true;
    };

    // stays: the dock, which is always there. It leaves the panels above it out of its picture and looks less often while nothing moves
    public static void Follow(Window w, Back b, bool stays)
    {
        if (w == null || b.Fine == null || b.Followed) return; b.Followed = true; IntPtr h = new WindowInteropHelper(w).Handle; RECT r; N.GetWindowRect(h, out r); w.Closed += (s, e) => b.Over = true;
        lock (feeds) feeds.Add(new Feed { B = b, H = h, Ui = w.Dispatcher, Stays = stays, From = r }); go.Set(); if (worker != null) return;
        worker = new Thread(Work) { IsBackground = true }; worker.SetApartmentState(ApartmentState.STA); worker.Start();
    }
    // on its way out: other glass no longer looks at it. A bright one would darken the panel that takes its place for a moment
    public static void Leaves(IntPtr h) { lock (feeds) foreach (var f in feeds.Where(x => x.H == h)) f.Leaves = true; }
    public static void Rest() { lock (feeds) foreach (var f in feeds) f.B.Over = true; }

    static void Work()
    {
        while (true)
        {
            Feed[] all; lock (feeds) { feeds.RemoveAll(f => f.B.Over); all = feeds.ToArray(); } if (all.Length == 0) { go.WaitOne(); continue; }
            bool any = false; long now = clock.ElapsedMilliseconds;
            foreach (var f in all)
            {
                if (f.B.Over) continue; bool still = now - f.Changed > 800, shows = !f.B.Paused && N.IsWindowVisible(f.H); // hidden: out of the way of a fullscreen game
                try { if (!shows || now - f.Looked < (Glass.Mode == 1 ? f.Stays ? 100 : 33 : still && f.Stays ? 100 : 16)) continue; f.Looked = now; any = true; See(f, all); } catch (Exception e) { Shell.Log(e); f.B.Over = true; } // the panel keeps the last picture
            }
            if (any) { N.DwmFlush(); Thread.Sleep(1); } else Thread.Sleep(8); // DwmFlush waits for the next frame on the screen
        }
    }
    // Windows copies the screen itself in there, and when that memory goes away in the middle of it the whole program would end. The magnifiers are not used again after that; after three times within ten minutes of each other the glass keeps its first picture
    static int faults; static long fault;
    [System.Runtime.ExceptionServices.HandleProcessCorruptedStateExceptions, System.Security.SecurityCritical]
    public static Exception Safe(Action call) { try { call(); return null; } catch (AccessViolationException e) { return e; } }
    static void See(Feed f, Feed[] all)
    {
        Back b = f.B; RECT win; if (faults > 2 || !N.GetWindowRect(f.H, out win)) { b.Over = true; return; } int dx = win.L - f.From.L, dy = win.T - f.From.T; // pop-ups move up when one above them goes
        var r = new RECT { L = b.Left + dx, T = b.Top + dy }; int wide = (b.Wide + 127) / 128 * 128, high = (b.High + 31) / 32 * 32; r.R = r.L + wide; r.B = r.T + high; string size = wide + "x" + high + "#" + all.TakeWhile(o => o != f).Count(o => (o.B.Wide + 127) / 128 == wide / 128 && (o.B.High + 31) / 32 == high / 32); Mag m; // two never share one, or they get each other's picture // in steps: every size needs its own magnifier
        if (!mags.TryGetValue(size, out m)) // never resize a magnifier in use: Windows then crashes the whole program
        {
            if (!on && !(on = MagInitialize())) { b.Over = true; return; }
            IntPtr host = CreateWindowEx(0x80000, "Static", "", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); // never shown
            mags[size] = m = new Mag { H = CreateWindowEx(0, "Magnifier", "", 0x50000000, 0, 0, wide, high, host, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) }; MagSetImageScalingCallback(m.H, got);
        }
        var skip = all.Where((o, i) => o == f || !o.B.Over && !o.Stays && (o.Leaves || f.Stays || i > Array.IndexOf(all, f))).Select(o => o.H).ToArray(); string without = string.Join(",", skip); // itself and what came later, which is above it
        if (m.Without != without) { if (!MagSetWindowFilterList(m.H, 0, skip.Length, skip)) { m.Without = null; f.Looked += 200; return; } m.Without = without; }
        came = false; cur = f; bool done = false; Exception bad = Safe(() => done = MagSetWindowSource(m.H, r));
        if (bad != null) { long now = clock.ElapsedMilliseconds; faults = now - fault > 600000 ? 1 : faults + 1; fault = now; mags.Clear(); Shell.Log(bad); }
        if (!done || !came) { f.Looked += ++f.Lost > 5 ? 1000 : 50; return; } f.Lost = 0; // no picture just now, for example on the lock screen
        bool moved = b.X != b.Area.X + dx / b.K || b.Y != b.Area.Y + dy / b.K; if (!moved && Same(f.Px, f.Last)) return; f.Changed = clock.ElapsedMilliseconds;
        bool blur = b.Blurred; if (blur) Soften(f.Px, f.Stride, b.Wide, b.High, ref f.Soft, ref f.Spare); f.Ui.BeginInvoke(DispatcherPriority.Render, (Action)(() => { if (b.Over) return; b.X = b.Area.X + dx / b.K; b.Y = b.Area.Y + dy / b.K; b.Write(f.Px, f.Stride, blur ? f.Soft : null); })).Wait(TimeSpan.FromSeconds(1));
        var old = f.Last; f.Last = f.Px; f.Px = old; // the two take turns, so a look needs no new memory
    }

    public static bool Same(int[] a, int[] b)
    {
        if (b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    // the blur: a quarter of the size, then three rounds of averaging, which is as smooth as a real Gaussian one. The graphics card fills in between
    public const int Cell = 4; static int Reach { get { return Glass.Mode == 1 ? 1 : 3; } }
    public static void Soften(int[] px, int stride, int w, int h, ref int[] into, ref int[] spare)
    {
        int sw = (w + Cell - 1) / Cell, sh = (h + Cell - 1) / Cell; if (into == null || into.Length != sw * sh) { into = new int[sw * sh]; spare = new int[sw * sh]; } int[] o = into, t = spare;
        for (int y = 0; y < sh; y++) // one after the other: it runs in the background, and the cores would spend more on sharing this than on doing it
        {
            for (int x = 0; x < sw; x++)
            {
                int r = 0, g = 0, b = 0, n = 0, low = Math.Min(h, (y + 1) * Cell), right = Math.Min(w, (x + 1) * Cell);
                for (int j = y * Cell; j < low; j++) for (int i = x * Cell; i < right; i++) { int c = px[j * stride + i]; r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255; n++; }
                o[y * sw + x] = r / n << 16 | g / n << 8 | b / n;
            }
        }
        for (int k = 0; k < 3; k++) { for (int y = 0; y < sh; y++) Line(o, t, y * sw, 1, sw); for (int x = 0; x < sw; x++) Line(t, o, x, sw, sh); }
    }
    // in four pieces: a job for every single row kept all the cores busy with passing work around, four times what the work itself takes
    public static void Split(int n, Action<int> row) { Parallel.For(0, 4, part => { for (int i = n * part / 4; i < n * (part + 1) / 4; i++) row(i); }); }
    static void Line(int[] s, int[] o, int at, int step, int n)
    {
        int reach = Reach, r = 0, g = 0, b = 0, d = 2 * reach + 1, end = at + (n - 1) * step;
        for (int i = -reach; i <= reach; i++) { int c = s[Math.Max(at, Math.Min(end, at + i * step))]; r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255; }
        for (int i = 0; i < n; i++)
        {
            o[at + i * step] = (r + d / 2) / d << 16 | (g + d / 2) / d << 8 | (b + d / 2) / d; int c = s[Math.Min(end, at + (i + reach + 1) * step)], a = s[Math.Max(at, at + (i - reach) * step)];
            r += (c >> 16 & 255) - (a >> 16 & 255); g += (c >> 8 & 255) - (a >> 8 & 255); b += (c & 255) - (a & 255);
        }
    }
}

// Inline file results and sums for the search window.
static class Finder
{
    // the index also returns entries with no path, and files that are gone by now
    public static bool Usable(string p) { return (File.Exists(p) || Directory.Exists(p)) && !p.EndsWith("\\" + Shell.Name + ".exe", StringComparison.OrdinalIgnoreCase) && !p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase); }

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
