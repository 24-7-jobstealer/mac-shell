using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Icons made of glass: the logo is taken off its background, the tile lets through what lies behind it, and light catches the edges of both.
static class Art
{
    public const int N = 160; // sharp up to that size on the screen
    public static readonly string[][] Styles = { new[] { "default", "Default" }, new[] { "dark", "Dark" }, new[] { "clear light", "Clear Light" }, new[] { "clear dark", "Clear Dark" }, new[] { "tinted", "Tinted" }, new[] { "glass", "Liquid Glass" } };
    public static string Style = "default"; public static bool On { get { return Made(Style); } }
    public static bool Made(string style) { return style != "default" && style != "dark"; }
    static readonly Dictionary<string, BitmapSource> done = new Dictionary<string, BitmapSource>(); // only of the look in use
    public static void Forget() { lock (done) done.Clear(); }

    // the app's icon as glass; null when it has none. Made in the background the first time
    public static void App(string name, string style, Action<BitmapSource> then)
    {
        Color tint = Tint(); string key = style + tint + name; BitmapSource b; bool had; lock (done) had = done.TryGetValue(key, out b); if (had) { then(b); return; }
        var ui = System.Windows.Threading.Dispatcher.CurrentDispatcher; // one icon after the other from file to glass, so a screen full of them fills from the top
        Apps.Work(() => { BitmapSource made; bool there; lock (done) there = done.TryGetValue(key, out made); if (!there) { var ic = Apps.LoadIcon(name); made = ic.Src == null ? null : Logo(ic, style, tint); lock (done) done[key] = made; } ui.BeginInvoke((Action)(() => then(made))); });
    }
    // one of our own signs on a coloured tile
    public static BitmapSource Sign(string glyph, string top, string bottom, string style)
    {
        Color tint = Tint(); string key = style + tint + glyph + top + bottom; BitmapSource b; lock (done) if (done.TryGetValue(key, out b)) return b;
        var t = Look.Glyph(glyph, N * .54); t.Foreground = Brushes.White; var box = new System.Windows.Controls.Grid { Width = N, Height = N }; box.Children.Add(t); var px = Pixels(Look.Snap(box, N, N));
        Color c1 = (Color)ColorConverter.ConvertFromString(top), c2 = (Color)ColorConverter.ConvertFromString(bottom); var ground = new int[N * N]; for (int i = 0; i < ground.Length; i++) { double y = (double)(i / N) / N; ground[i] = Pack(c1.R + (c2.R - c1.R) * y, c1.G + (c2.G - c1.G) * y, c1.B + (c2.B - c1.B) * y, 255); }
        b = Make(ground, px, style, tint); lock (done) done[key] = b; return b;
    }
    static Color Tint() { return (Color)ColorConverter.ConvertFromString(Look.KeyHex); }

    static BitmapSource Logo(Icon ic, string style, Color tint)
    {
        int w = ic.Src.PixelWidth, h = ic.Src.PixelHeight; var src = new int[w * h]; ic.Src.CopyPixels(src, w * 4, 0);
        if (!ic.Full) { int plate = ic.Light ? Pack(38, 40, 56, 255) : Pack(246, 247, 253, 255); return Make(Enumerable.Repeat(plate, N * N).ToArray(), Scale(src, w, h, .72), style, tint); }
        int[] full = Scale(src, w, h, 1), ground, logo; if (!Split(full, out ground, out logo)) { ground = full; logo = new int[N * N]; } return Make(ground, logo, style, tint);
    }
    static int[] Pixels(BitmapSource s) { var px = new int[s.PixelWidth * s.PixelHeight]; s.CopyPixels(px, s.PixelWidth * 4, 0); return px; }
    static int Pack(double r, double g, double b, double a) { Func<double, int> v = x => x < 0 ? 0 : x > 255 ? 255 : (int)(x + .5); return v(a) << 24 | v(r) << 16 | v(g) << 8 | v(b); }
    static double C1(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    static double Ease(double a, double b, double v) { v = C1((v - a) / (b - a)); return v * v * (3 - 2 * v); }

    // drawn in the middle of an empty tile, `part` of its size
    static int[] Scale(int[] s, int w, int h, double part)
    {
        var o = new int[N * N]; double side = N * part, off = (N - side) / 2;
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                double u = (x + .5 - off) / side * w - .5, v = (y + .5 - off) / side * h - .5; if (u < -.5 || v < -.5 || u > w - .5 || v > h - .5) continue;
                u = Math.Max(0, Math.Min(w - 1.001, u)); v = Math.Max(0, Math.Min(h - 1.001, v)); int i = (int)u, j = (int)v; double fu = u - i, fv = v - j; int q = j * w + i, c = 0;
                for (int k = 0; k < 32; k += 8) c |= (int)(((s[q] >> k & 255) * (1 - fu) + (s[q + 1] >> k & 255) * fu) * (1 - fv) + ((s[q + w] >> k & 255) * (1 - fu) + (s[q + w + 1] >> k & 255) * fu) * fv + .5) << k; o[y * N + x] = c;
            }
        return o;
    }

    // takes the logo off an icon that fills its square. The background is one colour or an even gradient, found along the edge; anything else, like a photo, stays whole
    public static bool Split(int[] px, out int[] ground, out int[] logo)
    {
        ground = logo = null; var ring = new List<int>(); int e = N * 7 / 100, c = N * 22 / 100; for (int i = c; i < N - c; i++) { ring.Add(e * N + i); ring.Add((N - 1 - e) * N + i); ring.Add(i * N + e); ring.Add(i * N + N - 1 - e); }
        Func<int, int, double> ch = (i, k) => px[i] >> k & 255; var fit = new double[3, 3]; int[] sh = { 16, 8, 0 };
        for (int k = 0; k < 3; k++) { var sorted = ring.Select(i => ch(i, sh[k])).OrderBy(v => v).ToList(); fit[k, 0] = sorted[sorted.Count / 2]; }
        Func<int, double> far = i => { double x = (double)(i % N) / N - .5, y = (double)(i / N) / N - .5, m = 0; for (int k = 0; k < 3; k++) m = Math.Max(m, Math.Abs(ch(i, sh[k]) - fit[k, 0] - fit[k, 1] * x - fit[k, 2] * y)); return m; };
        int near = 0; foreach (double most in new[] { 90.0, 45, 30 })
        {
            var use = ring.Where(i => far(i) < most).ToList(); near = use.Count; if (near < ring.Count / 2) return false;
            double n = near, sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0; foreach (int i in use) { double x = (double)(i % N) / N - .5, y = (double)(i / N) / N - .5; sx += x; sy += y; sxx += x * x; syy += y * y; sxy += x * y; }
            double det = n * (sxx * syy - sxy * sxy) - sx * (sx * syy - sxy * sy) + sy * (sx * sxy - sxx * sy); if (Math.Abs(det) < 1e-6) return false;
            for (int k = 0; k < 3; k++) // least squares: colour = a + b x + c y
            {
                double t = 0, tx = 0, ty = 0; foreach (int i in use) { double v = ch(i, sh[k]); t += v; tx += v * ((double)(i % N) / N - .5); ty += v * ((double)(i / N) / N - .5); }
                fit[k, 0] = (t * (sxx * syy - sxy * sxy) - sx * (tx * syy - sxy * ty) + sy * (tx * sxy - sxx * ty)) / det;
                fit[k, 1] = (n * (tx * syy - sxy * ty) - t * (sx * syy - sxy * sy) + sy * (sx * ty - tx * sy)) / det;
                fit[k, 2] = (n * (sxx * ty - tx * sxy) - sx * (sx * ty - tx * sy) + t * (sx * sxy - sxx * sy)) / det;
            }
        }
        if (near < ring.Count * .7) return false; ground = new int[N * N]; logo = new int[N * N]; double all = 0;
        for (int i = 0; i < px.Length; i++)
        {
            double x = (double)(i % N) / N - .5, y = (double)(i / N) / N - .5; ground[i] = Pack(fit[0, 0] + fit[0, 1] * x + fit[0, 2] * y, fit[1, 0] + fit[1, 1] * x + fit[1, 2] * y, fit[2, 0] + fit[2, 1] * x + fit[2, 2] * y, 255);
            double a = (px[i] >> 24 & 255) < 128 ? 0 : Ease(22, 64, far(i)); all += a; logo[i] = Pack(ch(i, 16) * a, ch(i, 8) * a, ch(i, 0) * a, 255 * a);
        }
        return all > N * N * .01 && all < N * N * .85;
    }

    static float[] Blur(float[] s, int r)
    {
        for (int pass = 0; pass < 4; pass++)
        {
            var o = new float[s.Length]; int step = pass % 2 == 0 ? 1 : N, line = pass % 2 == 0 ? N : 1;
            for (int j = 0; j < N; j++) { float sum = 0; for (int i = -r; i < N; i++) { if (i + r < N) sum += s[j * line + (i + r) * step]; if (i - r - 1 >= 0) sum -= s[j * line + (i - r - 1) * step]; if (i >= 0) o[j * line + i * step] = sum / (2 * r + 1); } }
            s = o;
        }
        return s;
    }

    // ground: the tile's own colours. logo: what stands on it, colours already times their opacity
    public static BitmapSource Make(int[] ground, int[] logo, string style, Color tint)
    {
        int n = N * N; var mask = new float[n]; var lum = new float[n]; Func<int, double, double, double> grey = (c, a, z) => (.299 * (c >> 16 & 255) + .587 * (c >> 8 & 255) + .114 * (c & 255)) / 255 / a;
        for (int i = 0; i < n; i++) { mask[i] = (logo[i] >> 24 & 255) / 255f; if (mask[i] > .02) lum[i] = (float)C1(grey(logo[i], mask[i], 0)); }
        // light and dark parts of the logo, stretched so its details stay visible in one colour
        bool bare = mask.All(m => m == 0); if (bare) for (int i = 0; i < n; i++) lum[i] = (float)grey(ground[i], 1, 0);
        var seen = Enumerable.Range(0, n).Where(i => bare || mask[i] > .9).Select(i => lum[i]).OrderBy(v => v).ToList(); double lo = seen.Count == 0 ? 0 : seen[seen.Count / 25], hi = seen.Count == 0 ? 1 : seen[seen.Count * 24 / 25]; bool flat = hi - lo < .12;
        double slider = Opt.Num("glass", 0, 0, 1), milk = (slider - .5) * .6; float[] soft = Blur(mask, 2), shade = Blur(mask, 5); var px = new int[n]; double R = N * .23; bool glass = style == "glass", light = style == "clear light",  dark = style == "clear dark";
        System.Threading.Tasks.Parallel.For(0, N, y =>
        {
            for (int x = 0; x < N; x++)
            {
                int i = y * N + x; double ax = x + .5 - N / 2.0, ay = y + .5 - N / 2.0, qx = Math.Abs(ax) - (N / 2.0 - R), qy = Math.Abs(ay) - (N / 2.0 - R), mx = Math.Max(qx, 0), my = Math.Max(qy, 0), len = Math.Sqrt(mx * mx + my * my), depth = R - len - Math.Min(Math.Max(qx, qy), 0), cover = C1(depth + .5);
                if (cover <= 0) continue; double v = (double)y / N, L = flat ? 1 : C1((lum[i] - lo) / (hi - lo));
                double r, g, b, a, fr, fg, fb, fa; // the tile, then the logo on it
                if (glass) { int c = ground[i]; r = (c >> 16 & 255) / 255.0; g = (c >> 8 & 255) / 255.0; b = (c & 255) / 255.0; a = C1(.5 + .14 * (.3 * r + .59 * g + .11 * b) - .1 * v + (bare ? milk : 0)); if (!bare) a = Look.Frost(a, slider); } // white ones a little denser, or they turn grey on a dark screen. thinner towards the bottom. Bare ones are all tile, so those never go away
                else if (light) { r = g = b = 1; a = Look.Frost(.26 - .08 * v, slider); } else if (dark) { r = .07; g = .07; b = .13; a = Look.Frost(.34 + .08 * v, slider); }
                else { double k = .62 - .22 * v; r = tint.R / 255.0 * k; g = tint.G / 255.0 * k; b = tint.B / 255.0 * k; a = Look.Frost(.74, slider); }
                if (bare && !glass) { double k = .35 + .65 * L; if (style == "tinted") { r += (1 - r) * L * .85; g += (1 - g) * L * .85; b += (1 - b) * L * .85; } else { r = g = b = light ? 1 : .86; a = Math.Max(a, k * .8); } }
                double m = mask[i], one = m > .02 ? 1 / m : 0;
                if (glass) { fr = C1((logo[i] >> 16 & 255) / 255.0 * one); fg = C1((logo[i] >> 8 & 255) / 255.0 * one); fb = C1((logo[i] & 255) / 255.0 * one); fr += (1 - fr) * .1 * (1 - v); fg += (1 - fg) * .1 * (1 - v); fb += (1 - fb) * .1 * (1 - v); fa = .92 - .1 * v; }
                else if (style == "tinted") { double k = .42 + .58 * L; fr = tint.R / 255.0 + (1 - tint.R / 255.0) * k; fg = tint.G / 255.0 + (1 - tint.G / 255.0) * k; fb = tint.B / 255.0 + (1 - tint.B / 255.0) * k; fa = .98 - .1 * v; }
                else { double k = (light ? .9 : .74) + (light ? .1 : .16) * L; fr = k; fg = k; fb = k + .02; fa = (light ? .66 : .6) + (light ? .31 : .32) * L - .08 * v; }

                double sh = .3 * C1(y >= 4 ? shade[i - 4 * N] : 0) * (1 - m); a = a + sh * (1 - a); double keep = a == 0 ? 0 : 1 - sh; r *= keep; g *= keep; b *= keep; // the logo's shadow on the tile
                // light from the top left on the tile's rim, a weaker glint opposite
                double nx = 0, ny = 0; if (len > 0) { nx = Math.Sign(ax) * mx / len; ny = Math.Sign(ay) * my / len; } else if (qx > qy) nx = Math.Sign(ax); else ny = Math.Sign(ay); double lit = -.45 * nx - .89 * ny; lit = lit > 0 ? lit : -lit * .6;
                double u = 1 - C1(depth / (N * .13)), glow = u * u * .2 + C1((5 - depth) / 2.5) * (.16 + .5 * lit);
                double pr = r * a, pg = g * a, pb = b * a; Action<double, double, double, double> over = (cr, cg, cb, ca) => { pr = cr * ca + pr * (1 - ca); pg = cg * ca + pg * (1 - ca); pb = cb * ca + pb * (1 - ca); a = ca + a * (1 - ca); };
                over(1, 1, 1, C1(glow)); if (m > 0) over(C1(fr), C1(fg), C1(fb), fa * m);
                // the same light on the logo's own edges: its outline, made a little round
                if (x > 1 && y > 1 && x < N - 2 && y < N - 2 && m > 0)
                {
                    double gx = soft[i - 2] - soft[i + 2], gy = soft[i - 2 * N] - soft[i + 2 * N], steep = C1(Math.Sqrt(gx * gx + gy * gy) * 1.7), way = Math.Max(1e-6, Math.Sqrt(gx * gx + gy * gy)), at = -.45 * gx / way - .89 * gy / way;
                    if (at > 0) over(1, 1, 1, .7 * at * steep * m); else { over(1, 1, 1, .22 * -at * steep * m); over(0, 0, 0, .1 * steep * m); }
                }
                px[i] = Pack(255 * pr * cover, 255 * pg * cover, 255 * pb * cover, 255 * a * cover);
            }
        });
        var s = BitmapSource.Create(N, N, 96, 96, PixelFormats.Pbgra32, null, px, N * 4); s.Freeze(); return s;
    }
}
