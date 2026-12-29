using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

class DockItem
{
    public string Key, Name; public App App; public List<Win> Wins = new List<Win>();
    public Grid G; public StackPanel Dot; public ImageBrush Bent; public Lens Lens; public bool Line, Dying; public double Grow, X, W, S = 1, Shift; public double? From; // X, W: where its cell is now; Shift: how far it still has to glide there, From: where it set out
    public readonly ScaleTransform Scale = new ScaleTransform(); public readonly TranslateTransform Lift = new TranslateTransform(); public DateTime? Bounce; public List<IntPtr> Asks; // Asks: windows that wait for an answer; the icon jumps until one was seen to
    public double Cell { get { return (Line ? 17 : Dock2.Cell) * Grow; } }
}

// Moves like the macOS Dock: the spot under the pointer stays put and everything else makes room around it, without lag.
class Dock2
{
    // everything follows from the size of an icon; 52 is normal
    public static double Below = 12, Base = 52, Cell = 60, Zoom = 1.65, Reach = 180, Pad = 8, WinH = 250, PanelH = 72, Under = 12, K = 1;
    public static void Measure(int icons)
    {
        Base = Fit(Opt.Num("dock size", 52, 28, 96), icons, Look.W); K = Base / 52; Zoom = Opt.Get("dock magnify", true) ? Opt.Num("dock zoom", 1.65, 1, 2.5) : 1;
        Below = Opt.Num("dock height", 12, 0, 100); Cell = 60 * K; Reach = 180 * K; Pad = 8 * K; PanelH = Math.Round(72 * K); Under = Math.Max(9, 12 * K); WinH = Math.Ceiling(Math.Max(Below + PanelH + 60, Below + Under + Base * Zoom + 48));
    }
    // a dock with many icons gets smaller ones, so it never leaves the screen
    public static double Fit(double size, int icons, double width) { return Math.Max(20, Math.Min(size, (width - 60) / (icons + 1) * 52 / 60)); }
    public readonly Grid Root = new Grid(); readonly Canvas box = new Canvas(); readonly Glass glass; readonly Border tip; readonly TextBlock tipText;
    public List<DockItem> Items = new List<DockItem>();
    public Back Behind = Look.Clear; readonly TranslateTransform slide = new TranslateTransform();
    double raise, mouse, amount; bool hooked, over, hidden, drawn; TimeSpan last; // amount: 0 flat, 1 fully magnified

    public Dock2()
    {
        glass = Look.Glass(24 * K, 0, () => Behind, s => new Point(Canvas.GetLeft(glass), Look.H - Below - PanelH - raise));
        glass.TintA = Look.Frost(Look.Dark ? .1 : .3); double grey = Look.Dark ? glass.TintA : 0; glass.Tint = Color.FromRgb((byte)(255 - 215 * grey), (byte)(255 - 215 * grey), (byte)(255 - 209 * grey)); glass.Height = PanelH; Canvas.SetBottom(glass, Below); Canvas.SetLeft(glass, 0);
        glass.Drawn = Bend; glass.Calm = true; glass.Quiet = false;
        Root.Children.Add(fillOld); Root.Children.Add(fill);
        box.Children.Add(glass); box.RenderTransform = slide; Root.Children.Add(box);
        tipText = Look.T("", 13, Look.Fg);
        tip = new Border { Child = tipText, CornerRadius = new CornerRadius(9), Background = Look.C(Look.Dark ? "#F02A2A2E" : "#F0F6F6F9"), BorderBrush = Look.Rim(.5), BorderThickness = new Thickness(1), Padding = new Thickness(11, 3, 11, 5), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        Panel.SetZIndex(tip, 9); box.Children.Add(tip);
        box.MouseMove += (s, e) => { over = true; Hook(); };
        box.MouseDown += (s, e) => Pop.Close();
        box.PreviewMouseMove += (s, e) => { if (held == null) return; if (e.LeftButton != MouseButtonState.Pressed) { if (ghost != null) Drop(false); return; } Point p = e.GetPosition(Root); if (ghost == null) { if ((p - from).Length < 8) return; Lift(); } Canvas.SetLeft(ghost, p.X - Base / 2); Canvas.SetBottom(ghost, Math.Min(WinH - p.Y - Base / 2, WinH - Base) - raise); Sort(p); over = true; Hook(); };
        box.PreviewMouseLeftButtonUp += (s, e) => { if (ghost != null) { DockItem it = held; bool close = OnBin(e.GetPosition(Root)); Drop(true); e.Handled = true; if (close) Shell.Close(it.Wins); } held = null; }; // asks the app to close, so it can still offer to save
        box.AllowDrop = true; DragEventHandler carried = (s, e) => { DockItem it = At(e.GetPosition(Root).X); carry = Takes(it, e.Data); e.Effects = !carry ? DragDropEffects.None : (e.AllowedEffects & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.Link; e.Handled = true; over = true; mouse = e.GetPosition(Root).X; Hook(); };
        box.DragEnter += carried; box.DragOver += carried; box.DragLeave += (s, e) => carry = false; // files from the Explorer: they open in the app they are dropped on
        box.Drop += (s, e) => { DockItem it = At(e.GetPosition(Root).X); carried(s, e); bool ok = carry; carry = false; if (!ok) return; // answers copy, never move: a move would let the sender delete the files
            var files = (string[])e.Data.GetData(DataFormats.FileDrop); Root.Dispatcher.BeginInvoke((Action)(() => { Shell.Run(it.App.Exe, Shell.Quote(files)); if (it.Wins.Count > 0) Shell.Raise(it.Wins[0].H); })); }; // later, so the Explorer is not kept waiting
        box.LostMouseCapture += (s, e) => { if (ghost != null && Mouse.Captured != box) Drop(false); };
    }

    // ---- the strip a permanent dock stands on: it takes the main colour of the app above, toned down, so nothing in it draws the eye
    public static double Strip { get { return PanelH + Below + Math.Min(Below, 6); } }
    readonly Border fill = Plain(), fillOld = Plain(); int[] row; public bool Busy { get { return hooked; } }
    static Border Plain() { return new Border { Height = Strip, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false }; }

    public void Fill(int[] next, double taskbar) // next: one row of colours, null for the plain wallpaper
    {
        fill.Height = fillOld.Height = Math.Max(0, Strip - taskbar); fill.Margin = fillOld.Margin = new Thickness(0, 0, 0, taskbar); // leaves the Windows taskbar visible
        if (next == null ? row == null : row != null && next.SequenceEqual(row)) return;
        row = next; fillOld.Background = fill.Background; Brush b = null;
        if (next != null) { var img = System.Windows.Media.Imaging.BitmapSource.Create(next.Length, 1, 96, 96, PixelFormats.Bgr32, null, next, next.Length * 4); b = new ImageBrush(img) { Stretch = Stretch.Fill }; b.Freeze(); }
        fill.Background = b; var fade = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(.2)); fade.Completed += (s, e) => { if (row == next) fillOld.Background = null; }; fill.BeginAnimation(UIElement.OpacityProperty, fade);
        if (next == null) { SetBehind(Look.Clear); return; }
        int w = (int)Look.W; var two = new int[w * 2]; for (int i = 0; i < two.Length; i++) two[i] = next[(int)((long)(i % w) * next.Length / w)];
        SetBehind(new Back { Px = two, W = w, H = 2, X = 0, Y = Look.H }); // the glass bends the same colours
    }

    // shortcut: Store apps cannot be started with a file this way, so they refuse the drop; use IApplicationActivationManager if one is missed
    bool carry; static bool Takes(DockItem it, IDataObject d) { return it != null && it.App != null && it.App.Exe.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) < 0 && File.Exists(it.App.Exe) && d.GetDataPresent(DataFormats.FileDrop); }

    // ---- dragging an app along the dock moves it there; onto the bin closes it
    DockItem held; App mine; List<App> pins; Point from; FrameworkElement ghost; public bool Dragging { get { return ghost != null; } }
    void Lift()
    {
        ghost = Look.Tile(held.App.Launch, held.Name); ghost.Width = ghost.Height = Base; ghost.IsHitTestVisible = false; Panel.SetZIndex(ghost, 10); box.Children.Add(ghost);
        mine = held.App; pins = Apps.Pins; held.G.Opacity = held.Dot.Opacity = 0; Mouse.Capture(box); // taken from the icon, so letting go does not count as a click
    }
    void Drop(bool keep)
    {
        if (keep) { if (Apps.Pins != pins) Apps.SavePins(); } else if (Apps.Pins != pins) { Apps.Pins = pins; Shell.Arrange(); }
        box.Children.Remove(ghost); ghost = null; held.G.Opacity = held.Dot.Opacity = 1; held = null; if (Mouse.Captured == box) Mouse.Capture(null); Hook();
    }
    // the others make room under the pointer; away from the dock or on the bin everything goes back to where it was
    void Sort(Point p)
    {
        if (!mine.CanStart) return; DockItem at = At(p.X); if (at == held && Low(p, at)) return; int to = -1;
        if (at != null && at.Key != "bin" && Low(p, at)) { to = at.Key == "launcher" || at.Key == "search" ? 0 : Apps.Pins.IndexOf(at.App); if (to < 0 && pins.Contains(mine)) to = pins.Count - 1; } // apps that are only running come after the pinned ones
        if (at == null && p.X < Items[0].X && p.Y > WinH - raise - PanelH - Below) to = 0; // a little past the left end
        var next = Sorted(pins, mine, to); if (next.SequenceEqual(Apps.Pins)) return; Apps.Pins = next.SequenceEqual(pins) ? pins : next; Shell.Arrange();
    }
    public static List<T> Sorted<T>(List<T> l, T x, int to) { if (to < 0) return l; var n = l.Where(y => !y.Equals(x)).ToList(); n.Insert(Math.Min(to, n.Count), x); return n; }
    bool Low(Point p, DockItem at) { return p.Y > WinH - raise - Below - Under - Base * at.S - 10; }
    bool OnBin(Point p) { DockItem at = At(p.X); return at != null && at.Key == "bin" && held.Wins.Count > 0 && Low(p, at); }

    static double Smooth(double t) { return t * t * (3 - 2 * t); }
    // 1 under the pointer, 0 from `Reach` on, a cosine in between
    public static double Fall(double distance) { double d = Math.Abs(distance) / Reach; return d >= 1 ? 0 : (Math.Cos(Math.PI * d) + 1) / 2; }

    // widths of all cells for a pointer at `m`, and where the first one starts so that the point under the pointer does not move
    public static double[] Layout(double[] rest, bool[] fix, double left, double m, double amount, out double start)
    {
        var w = new double[rest.Length]; double x = left, before = 0; start = left; m = Math.Max(left, Math.Min(left + rest.Sum(), m));
        for (int i = 0; i < rest.Length; i++)
        {
            w[i] = rest[i] * (fix[i] ? 1 : 1 + (Zoom - 1) * amount * Fall(m - x - rest[i] / 2));
            if (m >= x && rest[i] > 0) start = m - (m - x) / rest[i] * w[i] - before;
            x += rest[i]; before += w[i];
        }
        return w;
    }

    void Hook() { if (!hooked) { hooked = true; last = TimeSpan.Zero; CompositionTarget.Rendering += Frame; } }

    void Frame(object s, EventArgs e)
    {
        TimeSpan now = ((RenderingEventArgs)e).RenderingTime; if (now == last) return; // WPF can ask twice for one frame
        double dt = last == TimeSpan.Zero ? .016 : Math.Min(.05, (now - last).TotalSeconds); last = now;
        POINT p; N.GetCursorPos(out p); double x = p.X / Shell.Scale, y = Look.H - p.Y / Shell.Scale - raise;
        if (over)
        {
            DockItem at = At(x); double tall = Math.Max(PanelH + Below, Below + Under + Base * (at == null ? 1 : at.S) + 4);
            over = !hidden && x >= Canvas.GetLeft(glass) - 2 && x <= Canvas.GetLeft(glass) + glass.Width + 2 && y >= -raise - 2 && y <= tall;
            if (over) mouse = x;
        }
        if (!Step(dt)) { hooked = false; CompositionTarget.Rendering -= Frame; }
        DockItem on = over && !Dragging && !carry ? At(mouse) : null; Peek.Watch(on, on == null ? 0 : raise + Below + Under + Base * on.S, raise);
    }

    DockItem At(double x) { return Items.FirstOrDefault(i => !i.Line && x >= i.X && x < i.X + i.W); }

    // moves everything on by dt seconds; false when it has come to rest
    bool Step(double dt)
    {
        double goal = over ? 1 : 0, was = amount; amount = amount < goal ? Math.Min(goal, amount + dt / .14) : Math.Max(goal, amount - dt / .2);
        bool busy = amount != goal || was != amount || over;
        foreach (var it in Items) { double g = it.Dying ? 0 : 1; if (it.Grow != g) { busy = true; it.Grow = g > it.Grow ? Math.Min(1, it.Grow + dt / .25) : Math.Max(0, it.Grow - dt / .25); } }
        foreach (var dead in Items.Where(i => i.Dying && i.Grow == 0).ToList()) { Items.Remove(dead); box.Children.Remove(dead.G); if (dead.Dot != null) box.Children.Remove(dead.Dot); }

        var rest = Items.Select(i => i.Cell).ToArray(); double start, total = rest.Sum(), x;
        var w = Layout(rest, Items.Select(i => i.Line).ToArray(), (Look.W - total) / 2, mouse, Smooth(amount), out start); x = start;
        for (int i = 0; i < w.Length; i++)
        {
            DockItem it = Items[i]; it.X = x; it.W = w[i]; it.S = it.Cell > 0 ? w[i] / it.Cell : 1; x += w[i]; double c = it.X + it.W / 2;
            if (it.From != null) { it.Shift = it.From.Value - c; it.From = null; } if (Math.Abs(it.Shift *= Math.Exp(-dt / .07)) < .5) it.Shift = 0; else busy = true; c += it.Shift;
            Canvas.SetLeft(it.G, c - it.G.Width / 2);
            if (it.Line) { it.G.Opacity = it.Grow; continue; }
            it.Scale.ScaleX = it.Scale.ScaleY = it.S * Math.Max(.01, it.Grow); Canvas.SetLeft(it.Dot, c - it.Dot.Width / 2);
            if (it.Bounce != null)
            {
                double t = (DateTime.UtcNow - it.Bounce.Value).TotalSeconds; const double hop = .7; double u = t % hop / hop;
                if (t > 10 || t > hop && u < .1 && (it.Asks != null ? !it.Asks.Any(Shell.Waits) : it.Wins.Count > 0)) { it.Bounce = null; it.Asks = null; it.Lift.Y = 0; } else { it.Lift.Y = -34 * K * 4 * u * (1 - u); busy = true; } // thrown up and falling back
            }
        }
        double gw = Math.Round(x - start + 2 * Pad), gl = Math.Round(start - Pad);
        if (gw != glass.Width || gl != Canvas.GetLeft(glass) || !drawn) { drawn = true; Canvas.SetLeft(glass, gl); if (gw != glass.Width) glass.Width = gw; else glass.Redraw(); } else Bend(); // new glass does that itself
        DockItem at = over ? At(mouse) : null;
        if (at == null || at.Dying || Peek.For(at) && !Dragging && !carry || Pop.IsOpen || Dragging && (at.Key != "bin" || held.Wins.Count == 0)) tip.Visibility = Visibility.Collapsed;
        else
        {
            tipText.Text = Dragging ? "Close " + held.Name : carry ? "Open in " + at.Name : at.Name; tip.Visibility = Visibility.Visible; tip.Measure(new Size(600, 60));
            Canvas.SetLeft(tip, Math.Max(4, at.X + at.W / 2 - tip.DesiredSize.Width / 2)); Canvas.SetBottom(tip, Below + Under + Base * at.S + 10);
        }
        return busy;
    }

    // each tile gets the piece of the background it stands on. In realtime only its rim, but on an HDR screen all of it: Windows would mix the see-through face of the icon too brightly and show a square in it
    void Bend()
    {
        if (!Items.Any(i => i.Bent != null)) return; Back b = glass.Behind(); bool strip = b.H <= 2; // under a dock with its own strip there are only colours, the same all the way down
        bool fine = Glass.Mode == 2 && b.Fine != null, whole = Glass.Mode != 2 || glass.Bright; ImageSource pic = fine ? b.Fine : b.Picture; double step = fine ? b.FineStep : b.Step;
        foreach (var it in Items)
        {
            if (it.Bent == null) continue; it.Lens.Whole = whole; double side = Math.Max(1, Base * it.Scale.ScaleX), left = it.X + it.W / 2 + it.Shift - side / 2, top = Look.H - raise - Below - Under - side + it.Lift.Y;
            if (it.Bent.ImageSource != pic) it.Bent.ImageSource = pic; it.Bent.Viewbox = new Rect((left - b.X) / step, strip ? 0 : (top - b.Y - b.PicTop * b.Step) / step, side / step, strip ? b.H : side / step);
        }
    }

    public void SetMouse(double x) { over = !double.IsNaN(x); mouse = over ? x : 0; for (int i = 0; i < 40; i++) Step(.02); }

    DockItem Make(string key, string name, FrameworkElement pic, Action<DockItem> click, Func<DockItem, IEnumerable<Item>> menu)
    {
        var it = new DockItem { Key = key, Name = name, G = new Grid { Width = Base, Height = Base, RenderTransformOrigin = new Point(.5, 1) } };
        it.G.RenderTransform = new TransformGroup { Children = { it.Scale, it.Lift } }; Canvas.SetBottom(it.G, Below + Under);
        var shade = new Border { CornerRadius = new CornerRadius(12 * K), Background = Look.C("#73000000"), Opacity = 0, IsHitTestVisible = false }; // darker while pressed, like on a Mac
        var b = Look.B(pic, () => { Pop.Close(); Peek.Dismiss(); click(it); }, name); b.Padding = new Thickness(0); b.Template = PicTemplate;
        b.PreviewMouseLeftButtonDown += (s, e) => { shade.Opacity = 1; if (it.App != null) { held = it; from = e.GetPosition(Root); } }; b.PreviewMouseLeftButtonUp += (s, e) => shade.Opacity = 0; b.MouseLeave += (s, e) => shade.Opacity = 0;
        var lens = Art.On && Glass.Mode != 0 && key != "bin" ? Lens.Make() : null; // what lies behind the dock once more under the see-through tile, bent at its rim
        if (lens != null) { it.Bent = new ImageBrush { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill }; it.Lens = lens; it.G.Children.Add(new System.Windows.Shapes.Rectangle { Fill = it.Bent, Effect = lens, IsHitTestVisible = false }); }
        it.G.Children.Add(b); it.G.Children.Add(shade);
        it.Dot = new StackPanel { Orientation = Orientation.Horizontal, Width = 0, Height = 4, IsHitTestVisible = false }; Canvas.SetBottom(it.Dot, Below + 4);
        b.PreviewMouseDown += (s, e) => tip.Visibility = Visibility.Collapsed; // gone before what opens takes its picture of the screen
        if (menu != null) b.MouseRightButtonUp += (s, e) => { Pop.Menu("dock" + key, it.X, Look.H - Below - Under - raise - Base * it.S - 8, true, menu(it)); tip.Visibility = Visibility.Collapsed; e.Handled = true; };
        box.Children.Add(it.G); box.Children.Add(it.Dot); return it;
    }
    static readonly ControlTemplate PicTemplate = (ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><ContentPresenter/></ControlTemplate>");

    // keeps the icons that stay, so new ones can grow in and closed ones shrink away
    public void Update(List<Win> wins)
    {
        bool first = Items.Count == 0; var next = new List<DockItem>();
        Func<string, Func<DockItem>, DockItem> keep = (key, make) => { var it = Items.FirstOrDefault(i => i.Key == key && !i.Dying); if (it == null) { it = make(); it.Grow = first ? 1 : 0; } next.Add(it); return it; };
        Func<string, string, string, string, string, FrameworkElement> own = (glyph, d1, d2, l1, l2) => Look.DarkIcons ? Look.GlyphTile(glyph, d1, d2) : Look.GlyphTile(glyph, l1, l2);
        if (Opt.Get("dock launcher", true)) keep("launcher", () => Make("launcher", "Launcher", own("\uE80A", "#42434C", "#18181D", "#7D8CF5", "#C65BCB"), i => Pop.Launcher(), null));
        if (Opt.Get("dock search", true)) keep("search", () => Make("search", "Search", own("\uE721", "#42434C", "#18181D", "#A9B4C6", "#6C7689"), i => Pop.Search(), null));

        var left = wins.ToList(); Action<string, App, List<Win>> app = (key, a, mine) =>
        {
            var it = keep(key, () => Make(key, a.Name, Look.Tile(a.Launch, a.Name), Click, Shell.DockMenu)); it.App = a; it.Wins = mine; Dots(it);
        };
        foreach (App p in Apps.Pins)
        {
            var mine = left.Where(w => w.App.Launch == p.Launch || Apps.Match(p, w.App.Exe, w.App.Aumid)).ToList(); left.RemoveAll(mine.Contains);
            app(p.Launch, p, mine);
        }
        foreach (var g in left.GroupBy(w => w.App.CanStart ? w.App.Launch : w.App.Launch + "|" + w.App.Name).OrderBy(g => g.Min(w => Order(w.H)))) app(g.Key, g.First().App, g.ToList());

        keep("line", () =>
        {
            var g = new Grid { Width = 1, Height = 46 * K, Background = Look.C(Look.Dark ? "#50FFFFFF" : "#40000000") }; Canvas.SetBottom(g, Below + 14 * K); box.Children.Add(g);
            return new DockItem { Key = "line", Line = true, G = g };
        });
        if (Opt.Get("dock downloads", false)) keep("downloads", () => Make("downloads", "Downloads", own("\uE896", "#42434C", "#18181D", "#62BEFF", "#1E7BE6"), i => Pop.Show("stack", i.X + i.W / 2 - Downloads.Width / 2, Look.H - Below - PanelH - raise - 10, true, Downloads.Body()),
            i => new[] { new Item { Text = "Open in File Explorer", Do = () => Shell.Run(Downloads.Folder) }, new Item { Text = "Remove from Dock", Do = () => Shell.Flip("dock downloads", true) } }));
        if (Opt.Get("dock bin", true)) keep("bin", () => Make("bin", "Drag an app here to close it", Look.Bin(), i => { }, null)); // only looks like the Recycle Bin: it closes apps and never touches files

        if (!Dragging && Math.Abs(Fit(Opt.Num("dock size", 52, 28, 96), next.Count, Look.W) - Base) > .5) Shell.Resize(next.Count);
        if (!first && next.SequenceEqual(Items.Where(i => !i.Dying))) return;
        for (int i = 0; i < Items.Count; i++) if (!next.Contains(Items[i])) { Items[i].Dying = true; next.Insert(Math.Min(i, next.Count), Items[i]); }
        if (!first) foreach (var it in Items) it.From = it.X + it.W / 2 + it.Shift;
        Items = next; if (first) Step(0); else Hook();
        if (!hidden && Behind.Fine != null && Behind.X > 0 && Area.X - Grown - 40 < Behind.X) Float(); // so many new icons that the picture behind the dock is too narrow now
    }

    // one dot for every window; they move closer together when there are many
    public static double Pitch(int n) { return Math.Min(7, (Base - 2) / n); }
    // the dark edge that keeps a dot visible on white is painted. As a shadow kept on the graphics card (BitmapCache) it once went bad there, and Windows then dropped every frame with a dot in it: the dock stood still halfway up
    static Brush Halo(double d, double edge)
    {
        double all = d / 2 + edge, rim = d / 2 / all, soft = .4 / all; Color c = ((SolidColorBrush)Look.Fg).Color; Func<double, byte, GradientStop> dark = (at, a) => new GradientStop(Color.FromArgb(a, 0, 0, 0), at);
        var b = new RadialGradientBrush(new GradientStopCollection { new GradientStop(c, 0), new GradientStop(c, rim - soft), dark(Math.Min(1, rim + soft), 80), dark((1 + rim) / 2, 28), dark(1, 0) }); b.Freeze(); return b;
    }
    void Dots(DockItem it)
    {
        int n = Opt.Get("dock dots", true) ? it.Wins.Count : 0; if (n == it.Dot.Children.Count) return;
        it.Dot.Children.Clear(); it.Dot.Width = n == 0 ? 0 : n * Pitch(n); if (n == 0) return; double d = Math.Min(4, Pitch(n) * .7), edge = Look.Dark ? Math.Min(2, Pitch(n) - d) : 0, side = (Pitch(n) - d) / 2 - edge; Brush b = edge > 0 ? Halo(d, edge) : Look.Fg;
        for (int i = 0; i < n; i++) it.Dot.Children.Add(new Ellipse { Width = d + 2 * edge, Height = d + 2 * edge, Fill = b, Margin = new Thickness(side, -edge, side, -edge) });
        if (Items.Count > 0) Hook();
    }

    // running apps keep the order in which they were first seen
    static readonly List<IntPtr> seen = new List<IntPtr>();
    public static int Order(IntPtr h) { int i = seen.IndexOf(h); if (i < 0) { seen.Add(h); i = seen.Count - 1; } return i; }

    void Click(DockItem it)
    {
        if (it.Wins.Count == 0) { it.Bounce = DateTime.UtcNow; Hook(); it.App.Start(); return; }
        var front = it.Wins.FirstOrDefault(w => w.H == Shell.Active);
        if (front == null) Shell.Raise(it.Wins[0].H);
        else if (it.Wins.Count == 1) Shell.Command(front.H, 0xF020);
        else Shell.Raise(it.Wins.Last(w => w != front).H);
    }

    public bool Calling { get { return Items.Any(i => i.Asks != null); } } // an auto-hidden dock stays out meanwhile
    public void Call(List<IntPtr> who) { foreach (var it in Items) { var mine = it.Wins.Select(w => w.H).Where(who.Contains).ToList(); if (mine.Count > 0) { it.Asks = mine; it.Bounce = DateTime.UtcNow; Hook(); } } }
    public Rect Area { get { double w = Items.Sum(i => i.Cell) + 2 * Pad; return new Rect((Look.W - w) / 2, Look.H - Below - PanelH, w, PanelH + Below); } }
    public bool Hidden { get { return hidden; } } public double Foot { get { return Below + raise; } }
    public void Give(bool way) { box.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(way ? 0 : 1, TimeSpan.FromSeconds(.25))); } // way: something else takes its place for a moment

    // half a second, like the Mac's own auto-hide
    public void Place(bool h, double up)
    {
        if (h == hidden && up == raise) return;
        hidden = h; raise = up; Behind.Paused = h; glass.Redraw();
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(h ? PanelH + Below + 60 : -up, TimeSpan.FromSeconds(.5)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }
    // a dock that floats over the windows shows what moves behind it
    // looked at is only what the dock can cover, with room for a few more icons: the whole width of the screen cost almost twice as much
    static double Grown { get { return (Zoom - 1) * Reach; } } // how much wider the magnified dock gets on one side
    public Rect Wide { get { double w = Math.Min(Look.W, Math.Ceiling((Area.Width + 2 * (Grown + 2 * Cell)) / 256) * 256); return new Rect((Look.W - w) / 2, Look.H - WinH, w, WinH); } }
    public void End() { SetBehind(Look.Clear); if (hooked) { hooked = false; CompositionTarget.Rendering -= Frame; } } // when a new one takes its place. With the pointer on it, it would go on for good
    public void Float() { if (Glass.Mode != 0) SetBehind(Back.Paper(Wide)); }
    public void SetBehind(Back b) { if (b == Behind) return; Behind.Over = true; Behind = b; glass.Redraw(); }
}
