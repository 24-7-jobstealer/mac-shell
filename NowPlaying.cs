using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

// The song over a whole screen, opened with a click on the cover in the island: clock, cover, a glass panel with the controls and the widgets of the lock screen, on the colours of the cover.
static class NowPlaying
{
    static Window win; static Rect screen; static bool coming; static Action leave, end;
    public static bool On(Rect s) { return win != null && screen == s; } public static bool IsOpen { get { return win != null || coming; } }
    public static void Close() { if (win != null) leave(); }
    public static void End() { if (win != null) end(); } // at once

    // ---- the colours
    public class Wash { public int[] Px; public Color Deep, Pale; } // Deep: for the glass, Pale: for the clock
    // a picture as a soft wash of w x h pixels, never so bright that white words get lost on it
    public static Wash Soak(int[] px, int pw, int ph, int w, int h)
    {
        const int gw = 32; int gh = Math.Max(4, Math.Min(64, gw * h / w)); var c = new double[gw * gh * 3];
        for (int y = 0; y < gh; y++) for (int x = 0; x < gw; x++)
        {
            int x0 = x * pw / gw, x1 = Math.Max(x0 + 1, (x + 1) * pw / gw), y0 = y * ph / gh, y1 = Math.Max(y0 + 1, (y + 1) * ph / gh), n = (x1 - x0) * (y1 - y0), at = (y * gw + x) * 3;
            for (int j = y0; j < y1; j++) for (int i = x0; i < x1; i++) { int p = px[j * pw + i]; c[at] += (p >> 16 & 255) / 255.0 / n; c[at + 1] += (p >> 8 & 255) / 255.0 / n; c[at + 2] += (p & 255) / 255.0 / n; }
        }
        for (int k = 0; k < 3; k++) { c = Smear(c, gw, gh, 1, 0, 4); c = Smear(c, gw, gh, 0, 1, Math.Max(1, gh / 6)); }
        Func<double, double, double, double> luma = (r, g, b) => .299 * r + .587 * g + .114 * b; double mean = 0; var avg = new double[3]; int cells = gw * gh;
        for (int i = 0; i < c.Length; i += 3) { double l = luma(c[i], c[i + 1], c[i + 2]); mean += l / cells; for (int k = 0; k < 3; k++) { c[i + k] = Math.Max(0, l + (c[i + k] - l) * 1.35); avg[k] += c[i + k] / cells; } }
        double gain = mean < .02 ? 1 : Math.Max(.12, Math.Min(.29, mean)) / mean;
        for (int i = 0; i < c.Length; i += 3) { double l = luma(c[i], c[i + 1], c[i + 2]) * gain, to = gain * (l > .4 ? .4 / l : 1); for (int k = 0; k < 3; k++) c[i + k] = Math.Min(1, .025 + c[i + k] * to); } // a black cover still is not a black screen
        var o = new int[w * h]; var at0 = new int[w]; var part = new double[w * 4]; for (int x = 0; x < w; x++) { double v = (x + .5) / w * gw - .5; at0[x] = (int)Math.Floor(v); Curve(v - at0[x], part, x * 4); }
        Live.Split(h, y =>
        {
            double v = (y + .5) / h * gh - .5; int j = (int)Math.Floor(v); var up = new double[4]; Curve(v - j, up, 0); var row = new double[(gw + 5) * 3]; // two more on each side
            for (int x = 0; x < gw + 5; x++) for (int m = 0; m < 4; m++) { int a = (Math.Max(0, Math.Min(gh - 1, j - 1 + m)) * gw + Math.Max(0, Math.Min(gw - 1, x - 2))) * 3; for (int k = 0; k < 3; k++) row[x * 3 + k] += c[a + k] * up[m]; }
            for (int x = 0; x < w; x++)
            {
                int a = (at0[x] + 1) * 3, q = x * 4; double p0 = part[q], p1 = part[q + 1], p2 = part[q + 2], p3 = part[q + 3], d = .06711056 * x + .00583715 * y; d = 52.9829189 * (d - Math.Floor(d)); d -= Math.Floor(d); // a little noise, or such slow colours show as steps
                int r = (int)((row[a] * p0 + row[a + 3] * p1 + row[a + 6] * p2 + row[a + 9] * p3) * 254 + d), g = (int)((row[a + 1] * p0 + row[a + 4] * p1 + row[a + 7] * p2 + row[a + 10] * p3) * 254 + d), b = (int)((row[a + 2] * p0 + row[a + 5] * p1 + row[a + 8] * p2 + row[a + 11] * p3) * 254 + d);
                o[y * w + x] = r << 16 | g << 8 | b;
            }
        });
        double all = Math.Max(.01, luma(avg[0], avg[1], avg[2])), top = Math.Max(.01, avg.Max()); Func<double, byte> z = v => (byte)Math.Max(0, Math.Min(255, v * 255));
        return new Wash { Px = o, Deep = Color.FromRgb(z(avg[0] / all * .11), z(avg[1] / all * .11), z(avg[2] / all * .11)), Pale = Color.FromRgb(z(.78 + .22 * avg[0] / top), z(.78 + .22 * avg[1] / top), z(.78 + .22 * avg[2] / top)) };
    }
    public static int[] Blend(int[] a, int[] b, double k)
    {
        int m = (int)Math.Round(k * 256); var o = new int[a.Length]; for (int i = 0; i < o.Length; i++) { int p = a[i], q = b[i]; o[i] = (((p >> 16 & 255) * (256 - m) + (q >> 16 & 255) * m) >> 8) << 16 | (((p >> 8 & 255) * (256 - m) + (q >> 8 & 255) * m) >> 8) << 8 | ((p & 255) * (256 - m) + (q & 255) * m) >> 8; } return o;
    }
    static void Curve(double t, double[] o, int at) { double s = 1 - t; o[at] = s * s * s / 6; o[at + 1] = (3 * t * t * t - 6 * t * t + 4) / 6; o[at + 2] = (3 * s * s * s - 6 * s * s + 4) / 6; o[at + 3] = t * t * t / 6; }
    static double[] Smear(double[] c, int w, int h, int dx, int dy, int reach)
    {
        var o = new double[c.Length]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) for (int i = -reach; i <= reach; i++) { int a = (Math.Max(0, Math.Min(h - 1, y + i * dy)) * w + Math.Max(0, Math.Min(w - 1, x + i * dx))) * 3, b = (y * w + x) * 3; for (int k = 0; k < 3; k++) o[b + k] += c[a + k] / (2 * reach + 1); } return o;
    }
    static Wash Soak(BitmapSource s, int w, int h)
    {
        if (s == null) return Soak(new[] { 0x4A4A58 }, 1, 1, w, h);
        var one = new FormatConvertedBitmap(new TransformedBitmap(s, new ScaleTransform(Math.Min(1, 64.0 / s.PixelWidth), Math.Min(1, 64.0 / s.PixelHeight))), PixelFormats.Bgr32, null, 0); var p = new int[one.PixelWidth * one.PixelHeight]; one.CopyPixels(p, one.PixelWidth * 4, 0); return Soak(p, one.PixelWidth, one.PixelHeight, w, h);
    }

    // ---- the screen
    // song: what the island shows, so there is something to see from the first moment. start: where its cover is, from there the big one comes
    public static async void Open(Rect s, Player song, Rect start)
    {
        if (IsOpen || LockScreen.On) return; coming = true; try { Pop.Close(); var art = song.Art as ImageBrush; int w = (int)Math.Round(s.Width * Shell.Scale), h = (int)Math.Round(s.Height * Shell.Scale); var first = await Task.Run(() => Soak(art == null ? null : (BitmapSource)art.ImageSource, w, h)); if (!LockScreen.On) Show(s, song, start, first, w, h); }
        catch (Exception e) { Shell.Log(e); if (win != null) end(); } finally { coming = false; }
    }
    static Path Shape(string d, double w, double h) { return new Path { Data = Geometry.Parse(d), Fill = Brushes.White, Stroke = Brushes.White, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, Stretch = Stretch.Uniform, Width = w, Height = h, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; }
    static readonly Geometry play = Geometry.Parse("M0,0 L16,10 L0,20 Z"), pause = Geometry.Parse("M0,0 H4 V20 H0 Z M11,0 H15 V20 H11 Z");

    static void Show(Rect s, Player song, Rect start, Wash first, int w, int h)
    {
        double u = Math.Min(s.Height / 1080, s.Width / 1100), side = 456 * u, wide = 566 * u; screen = s;
        var root = new Grid { Background = Brushes.Black, Focusable = true, FocusVisualStyle = null }; Image under = new Image { Stretch = Stretch.Fill }, over = new Image { Stretch = Stretch.Fill }; root.Children.Add(under); root.Children.Add(over);
        Func<Wash, int, BitmapSource> picture = (x, z) => { var b = BitmapSource.Create(w / z, h / z, 96, 96, PixelFormats.Bgr32, null, x.Px, w / z * 4); b.Freeze(); return b; }; over.Source = picture(first, 1); // z: one pixel for so many of the screen each way
        const int few = 8; int fw = (w + few - 1) / few, fh = (h + few - 1) / few; Func<int[], int, int[]> thin = (px, z) => { var o = new int[fw * fh]; for (int y = 0; y < fh; y++) for (int x = 0; x < fw; x++) o[y * fw + x] = px[Math.Min(h / z - 1, (y * few + few / 2) / z) * (w / z) + Math.Min(w / z - 1, (x * few + few / 2) / z)]; return o; };
        int[] behind = thin(first.Px, 1); Back still = Glass.Mode == 0 ? null : Back.Soft(behind, fw, fh, s.X, s.Y, few / Shell.Scale); var ink = new SolidColorBrush(first.Pale);
        var p = new Player(root, side, true); p.Like(song);

        // date, weather and clock
        var day = Look.T("", 24 * u, ink, true); var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center }; line.Children.Add(day);
        Widgets.Outside(line, (sky, deg) => { while (line.Children.Count > 1) line.Children.RemoveAt(1); line.Children.Add(new Rectangle { Width = 27 * u, Height = 27 * u, Fill = ink, OpacityMask = new ImageBrush(sky), Margin = new Thickness(13 * u, 0, 7 * u, 0) }); line.Children.Add(Look.T(deg, 24 * u, ink, true)); });
        var clock = new TextBlock { FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontWeight = FontWeights.Bold, FontSize = 142 * u, Foreground = ink, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -24 * u, 0, -2 * u) };
        Widgets.Every(clock, 1, () => { var n = DateTime.Now; clock.Text = n.ToString(Opt.Get("bar 24 hours", true) ? "HH:mm" : "h:mm"); day.Text = n.ToString("dddd, d MMMM"); }); var head = new StackPanel(); head.Children.Add(line); head.Children.Add(clock);

        // the cover, in its own shape: videos have wide ones
        p.Pic.CornerRadius = new CornerRadius(12 * u); p.Pic.Margin = new Thickness(0); p.Pic.HorizontalAlignment = HorizontalAlignment.Center; p.Pic.VerticalAlignment = VerticalAlignment.Center; p.Pic.Cursor = Cursors.Hand; p.Pic.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 44 * u, ShadowDepth = 10 * u, Direction = 270, Opacity = .42 }; p.Pic.MouseLeftButtonUp += (o, e) => Close();
        var place = new Grid { Height = side }; place.Children.Add(p.Pic); Action<ImageBrush> shape = b => { double r = b == null ? 1 : b.ImageSource.Width / b.ImageSource.Height; if (Math.Abs(r - 1) < .06) r = 1; p.Pic.Width = Math.Min(side * Math.Min(r, 1), side) * Math.Max(1, Math.Min(r, 1.4)); p.Pic.Height = r > 1 ? p.Pic.Width / Math.Min(r, 1.8) : side; }; shape(song.Art as ImageBrush);

        // the panel
        foreach (var t in p.Text.Children.OfType<TextBlock>()) { t.TextAlignment = TextAlignment.Center; t.FontSize = t.FontSize * 1.32 * u; } p.Flat(13.5 * u); p.Bar.Margin = new Thickness(0, 13 * u, 0, 9 * u);
        p.Back.Content = Shape("M12,0 L0,8 L12,16 Z M25,0 L13,8 L25,16 Z", 25, 17); p.Next.Content = Shape("M0,0 L12,8 L0,16 Z M13,0 L25,8 L13,16 Z", 25, 17); var face = Shape("M0,0 Z", 17, 23); p.Play.Content = face; foreach (var b in new[] { p.Back, p.Play, p.Next }) b.Margin = new Thickness(9, 0, 9, 0);
        var keys = p.Keys(); keys.LayoutTransform = new ScaleTransform(1.5 * u, 1.5 * u); p.Loud.LayoutTransform = new ScaleTransform(1.2 * u, 1.2 * u); p.Loud.HorizontalAlignment = HorizontalAlignment.Right; p.Loud.VerticalAlignment = VerticalAlignment.Center; var low = new Grid(); low.Children.Add(keys); low.Children.Add(p.Loud);
        var inner = new StackPanel { Margin = new Thickness(26 * u, 19 * u, 26 * u, 11 * u) }; inner.Children.Add(p.Text); inner.Children.Add(p.Bar); inner.Children.Add(low);
        Grid panel = null; Glass glass = null; panel = Pop.Panel(inner, 30 * u, still ?? Look.Clear, z => { Point q = glass.TranslatePoint(new Point(), root); return new Point(s.X + q.X, s.Y + q.Y); }); glass = panel.Children.OfType<Glass>().First(); glass.Calm = true; panel.Width = wide; panel.Margin = new Thickness(0, 26 * u, 0, 0); var edge = inner.Effect as System.Windows.Media.Effects.DropShadowEffect; if (edge != null) edge.Color = Colors.Black; // the words are white here, also in the light look
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; column.Children.Add(head); column.Children.Add(place); column.Children.Add(panel); root.Children.Add(column);

        // widgets, where there is room beside it
        Func<string, string, double, Action, Button> round = (sign, name, right, act) => { var g = Look.Glyph(sign, 15 * u); g.Foreground = ink; var b = Look.B(new Border { Width = 38 * u, Height = 38 * u, CornerRadius = new CornerRadius(19 * u), Background = Look.C("#26FFFFFF"), Child = g }, act, name); b.Template = Lights.Bare; b.Cursor = Cursors.Hand; b.ToolTip = name; b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Top; b.Margin = new Thickness(0, 28 * u, right * u, 0); root.Children.Add(b); return b; };
        ScrollViewer view = null; Button edit = null; Glass list = null; Action modify = null; Color deep = first.Deep; Action dye = () => { if (Look.Dark) foreach (var g in Notices.In(view)) if (g.Tint != deep) { g.Tint = deep; g.Flat = deep; g.Redraw(); } }; double left = 56 * u;
        if (left + Notices.Width + 10 + 30 * u < (s.Width - wide) / 2)
        {
            view = new ScrollViewer { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(left - 6, 40 * u, 0, 40 * u), VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false }; var v = view; root.Children.Add(v); root.MouseLeftButtonDown += (o, e) => { if (Widgets.Owns(v)) Widgets.Pick(false); };
            double beside = left + Notices.Width + 10 + 26 * u; var board = Widgets.Board(root, still ?? Look.Clear, s.TopLeft, (b, g) => { b.HorizontalAlignment = HorizontalAlignment.Left; b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(beside, 0, 0, 0); g.Tint = deep; g.Flat = deep; list = g; });
            Action sign = () => { bool on = Widgets.Owns(v) && Widgets.Modifying; string t = on ? "Done" : "Customise widgets"; ((TextBlock)((Border)edit.Content).Child).Text = on ? "\uE73E" : "\uE70F"; edit.ToolTip = t; AutomationProperties.SetName(edit, t); };
            Action fill = () => { Notices.Host(root, still ?? Look.Clear, s.TopLeft); var mine = Widgets.Build(() => { if (!Widgets.Owns(v)) return; dye(); Notices.Bend(); }, 4 * Widgets.Unit, "song widgets", () => root.Dispatcher.BeginInvoke(sign), board, () => new Size(s.Width - beside - 40 * u, s.Height - 110 * u)); mine.Margin = new Thickness(6); v.Content = mine; /* the red crosses stand out a little */ v.UpdateLayout(); dye(); };
            modify = () => { if (!Widgets.Owns(v)) fill(); Widgets.Modify(!Widgets.Modifying); sign(); }; edit = round("\uE70F", "Customise widgets", 28, modify); fill(); // not its own any more: the notification centre was opened on the other screen
            Action bend = () => { if (Widgets.Owns(v)) Notices.Bend(); }; v.SizeChanged += (o, e) => bend(); v.ScrollChanged += (o, e) => bend();
        }
        double near = (s.Width + wide) / 2 + 84 * u, across = Math.Min(640 * u, s.Width - near - 56 * u); Words words = null; if (across > 250 * u) { words = new Words(across, 780 * u, u) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(near, 40 * u, 0, 0) }; root.Children.Add(new Grid { Children = { words } }); Widgets.Every(words, .1, () => words.At(p.At)); }

        Action<Color> tint = c => { deep = c; glass.Tint = c; glass.Flat = c; glass.Redraw(); if (list != null) { list.Tint = c; list.Flat = c; list.Redraw(); } if (view != null) foreach (var g in Notices.In(view)) { if (Look.Dark) { g.Tint = c; g.Flat = c; } g.Redraw(); } }; tint(first.Deep);
        Brush shown = song.Art; string painted = song.Mark; int turn = 0; int[] seen = null; /* the colours of the video, when they are the ones on the screen */ DateTime heard = DateTime.UtcNow;
        Action<Func<Wash>, double, int> wash = async (make, time, z) =>
        {
            Func<AnimationTimeline, AnimationTimeline> slow = a => { if (z > 1) Timeline.SetDesiredFrameRate(a, 36); return a; };
            int t = ++turn; try { var x = await Task.Run(make); if (t != turn) return; under.Source = over.Source; over.Source = picture(x, z); over.BeginAnimation(UIElement.OpacityProperty, slow(new DoubleAnimation(0, 1, TimeSpan.FromSeconds(time))));
                ink.BeginAnimation(SolidColorBrush.ColorProperty, slow(new ColorAnimation(x.Pale, TimeSpan.FromSeconds(time)))); // what shines through the glass goes along in small steps
                int[] from = behind, to = thin(x.Px, z); Color was0 = deep; var clock0 = System.Diagnostics.Stopwatch.StartNew(); var step = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                step.Tick += (o, e) => { double k = Math.Min(1, clock0.Elapsed.TotalSeconds / time); if (t != turn && k < 1 || !root.IsLoaded) { step.Stop(); return; } behind = Blend(from, to, k); if (still != null) still.Refill(behind); tint(Color.FromRgb((byte)(was0.R + (x.Deep.R - was0.R) * k), (byte)(was0.G + (x.Deep.G - was0.G) * k), (byte)(was0.B + (x.Deep.B - was0.B) * k))); if (k == 1) step.Stop(); }; step.Start(); } catch (Exception e) { Shell.Log(e); }
        };
        Action<ImageBrush> paint = b => { seen = null; wash(() => Soak(b == null ? null : (BitmapSource)b.ImageSource, w, h), .7, 1); };
        // the code of the YouTube video, if it is one and its tab was in front at some time
        Func<Task<string>> which = () => Video.Find(p.Song.Split('\n')[0]);
        Brush fine = null; string fineOf = null; int most = (int)(side * 1.4 * Shell.Scale); Action refine = () => { if (fine == null || fineOf != p.Song || p.Pic.Background == fine) return; p.Pic.Background = fine; shape(fine as ImageBrush); };
        Action<double> better = async wait => { try { await Task.Delay(TimeSpan.FromSeconds(wait)); string mine = p.Song; if (!root.IsLoaded || mine == "" || !Opt.Get("song video", true)) return; string id = await which(); if (id == null || mine != p.Song) return; var b = await Task.Run(() => Video.Cover(id, most)); if (b != null && mine == p.Song && root.IsLoaded) { fine = b; fineOf = mine; refine(); } } catch (Exception e) { Shell.Log(e); } };
        int asked = 0; Action<double> ask = async wait =>
        {
            int t = ++asked; if (words == null) return; words.Set(null); if (!Opt.Get("song lyrics", true)) return;
            try { await Task.Delay(TimeSpan.FromSeconds(wait)); if (t != asked || !root.IsLoaded) return; var x = p.Song.Split('\n'); if (x.Length < 2) return; double length = p.Length; string key = Lyrics.Key(x[0], x[1], length); var l = await Lyrics.Find(x[0], x[1], length); if (t != asked) return; Func<double, double> map = null; double? late = Lyrics.Shift(key);
                if (late != null) map = q => q - late.Value; else if (l != null && l.At != null)
                {
                    if (!l.Loose) map = q => q; Lyrics song0 = l.Loose ? l : l.Alone; string id = song0 == null ? null : await which(); var cuts = id == null ? new double[0][] : await Video.Breaks(id, length); if (t != asked) return;
                    if (cuts.Length > 0 && (l.Loose || Math.Abs(Video.Song(cuts, length) - song0.Length) < 6)) { l = song0; map = q => Video.Song(cuts, q); } // what viewers marked is surer than the times of a single entry
                }
                words.Picked = i => { double off = p.At - l.At[i] - .4; Lyrics.Keep(key, off); words.Set(l, q => q - off); }; words.Set(l, map); /* .4: it is clicked a moment after it began */ } catch (Exception e) { Shell.Log(e); }
        };
        string was = song.Song; DateTime since = DateTime.UtcNow;
        p.Changed = on =>
        {
            face.Data = p.Playing ? pause : play; if (on) heard = DateTime.UtcNow; else if (DateTime.UtcNow > heard.AddSeconds(6)) { Close(); return; } // between two songs a browser has none for a moment
            if (!on) return; if (p.Song != was) { was = p.Song; since = DateTime.UtcNow; ask(1.2); better(1); /* songs that are only skipped are not looked up, and by then the player knows how long this one is */ } if (p.Art == shown || p.Art == null && DateTime.UtcNow < since.AddSeconds(3)) return; // the cover often comes after the title
            shown = p.Art; shape(p.Art as ImageBrush); if (p.Mark == painted) return; painted = p.Mark; paint(p.Art as ImageBrush); // else the same one again, only sharper
        };
        var told = p.Changed; p.Changed = on => { told(on); refine(); }; face.Data = song.Playing ? pause : play;

        // coming and going. Off the screen until it can be seen through
        var win0 = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, Title = "Now Playing", Left = -32000, Top = s.Y, Width = s.Width, Height = s.Height, Background = Brushes.Black, UseLayoutRounding = true, Content = root }; IntPtr before = N.GetForegroundWindow(), last = before;
        var guard = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) }; Action gone = () => { if (win == win0) win = null; guard.Stop(); };
        win0.Closing += (o, e) => gone(); win0.PreviewKeyDown += (o, e) => { if (e.Key == Key.Escape) { e.Handled = true; if (view != null && Widgets.Owns(view) && Widgets.Modifying) modify(); else Close(); } };
        end = leave = win0.Close; /* until the real ones are there, should anything go wrong before */ win0.Show(); Stage.Clear(win0); win = win0; win0.Left = s.X; IntPtr me = new WindowInteropHelper(win0).Handle; N.SetForegroundWindow(me); root.UpdateLayout(); root.Focus(); ask(.6); better(.6); // once it has opened
        // an app that comes to the front on this screen wants to be seen; on the other one it may, and this stays
        guard.Tick += (o, e) => { IntPtr f = N.GetForegroundWindow(); if (f == last) return; last = f; if (f == IntPtr.Zero || N.Pid(f) == N.Me || Desk(N.Class(f))) return; var b = System.Windows.Forms.Screen.FromHandle(f).Bounds; if (b.X / Shell.Scale == s.X && b.Y / Shell.Scale == s.Y) Close(); }; guard.Start();
        bool move = SystemParameters.ClientAreaAnimation; Rect home = Stage.Place(p.Pic, root); var others = new FrameworkElement[] { head, panel, edit, view, words == null ? null : (FrameworkElement)words.Parent }.Where(x => x != null).ToList(); Action stop = null;
        Action<double> at = k => { double kx = start.Width / home.Width + (1 - start.Width / home.Width) * k, ky = start.Height / home.Height + (1 - start.Height / home.Height) * k; p.Pic.RenderTransform = new MatrixTransform(kx, 0, 0, ky, (start.X - s.X - home.X) * (1 - k), (start.Y - s.Y - home.Y) * (1 - k)); }; // 0: in the island, 1: here
        // the video in place of the cover, unless that is square: then the video is only the cover once more
        Film film = null; DispatcherTimer reel = null; bool looking = false; DateTime next = DateTime.MinValue;
        Action<Rect> follow = async r => // the background in the colours of the video
        {
            if (!film.On) { if (seen != null) paint(p.Art as ImageBrush); next = DateTime.UtcNow.AddSeconds(.9); return; } if (looking || DateTime.UtcNow < next) return; looking = true; next = DateTime.UtcNow.AddSeconds(.5); int t = turn; // not before it has faded in
            try { var now = await Task.Run(() => Film.Colours(r)); if (t != turn || now == null || !film.On) return; var x = Film.Drift(seen, now); if (x == null) return; seen = x; wash(() => Soak(x, Film.Wide, Film.High, w / 2, h / 2), .44, 2); /* done before the next one starts */ } catch (Exception e) { Shell.Log(e); } finally { looking = false; }
        }; Action cut = () => { if (reel != null) reel.Stop(); if (film != null) film.Close(); }; win0.Closing += (o, e) => cut();
        Action roll = () => { if (win != win0) return; /* closed while it was still opening */ film = new Film(win0); reel = new DispatcherTimer { Interval = TimeSpan.FromSeconds(.1) }; int beat = 0; Action look = () => { var r = Stage.Place(p.Pic, root); r.Offset(s.X, s.Y); if (beat++ % 4 == 0) film.Look(Opt.Get("song video", true) && !Widgets.Modifying && r.Width > r.Height * 1.2 && p.Song != "" ? p.Song.Split('\n')[0] : null, r); follow(r); }; reel.Tick += (o, e) => look(); reel.Start(); look(); };
        stop = Stage.Fly(move ? .55 : .01, t => { Stage.Alpha(win0, t / .35); at(Sheet.Out(t)); foreach (var x in others) { x.Opacity = Stage.Part(t, .2, .8); x.RenderTransform = new TranslateTransform(0, 26 * u * (1 - Sheet.Out(t))); } }, () => { p.Pic.RenderTransform = null; foreach (var x in others) { x.Opacity = 1; x.RenderTransform = null; } foreach (var g in new[] { glass }.Concat(view == null ? new Glass[0] : Notices.In(view))) g.Redraw(); roll(); });
        end = () => { cut(); gone(); win0.Close(); };
        leave = () =>
        {
            stop(); cut(); gone(); root.IsHitTestVisible = false; home = Stage.Place(p.Pic, root); if (N.GetForegroundWindow() == me && before != IntPtr.Zero) N.SetForegroundWindow(before);
            Stage.Fly(move ? .34 : .01, t => { Stage.Alpha(win0, 1 - Stage.Part(t, .3, 1), true); at(1 - Stage.Soft(t)); foreach (var x in others) x.Opacity = 1 - Stage.Part(t, 0, .5); }, () => { win0.Close(); Shell.Tidy(); });
        };
    }
    // belongs to Windows and not to an app
    static bool Desk(string c) { return c == "Progman" || c == "WorkerW" || c == "Windows.UI.Core.CoreWindow" || c == "XamlExplorerHostIslandWindow" || c.StartsWith("Shell_") || c.StartsWith("TopLevelWindowFor"); }
}
