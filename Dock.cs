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
    public Grid G; public StackPanel Dot; public bool Line, Dying; public double Grow, X, W, S = 1; // X, W: where its cell is now
    public readonly ScaleTransform Scale = new ScaleTransform(); public readonly TranslateTransform Lift = new TranslateTransform(); public DateTime? Bounce;
    public double Cell { get { return (Line ? 17 : Dock2.Cell) * Grow; } }
}

// Moves like the macOS Dock: the spot under the pointer stays put and everything else makes room around it, without lag.
class Dock2
{
    public const double Base = 52, Cell = 60, Zoom = 1.65, Reach = 180, Pad = 8, WinH = 250, PanelH = 72, Below = 6, Under = 12;
    public readonly Grid Root = new Grid(); readonly Canvas box = new Canvas(); readonly Glass glass; readonly Border tip; readonly TextBlock tipText;
    public List<DockItem> Items = new List<DockItem>();
    public Back Behind = Look.Clear; readonly TranslateTransform slide = new TranslateTransform();
    double raise, mouse, amount; bool hooked, over, hidden, drawn; TimeSpan last; // amount: 0 flat, 1 fully magnified

    public Dock2()
    {
        glass = Look.Glass(24, 0, () => Behind, s => new Point(Canvas.GetLeft(glass), Look.H - Below - PanelH - raise));
        glass.Tint = Colors.White; glass.TintA = Look.Dark ? .1 : .3; glass.Height = PanelH; Canvas.SetBottom(glass, Below); Canvas.SetLeft(glass, 0);
        Root.Children.Add(fillOld); Root.Children.Add(fill);
        box.Children.Add(glass); box.RenderTransform = slide; Root.Children.Add(box);
        tipText = Look.T("", 13, Look.Fg);
        tip = new Border { Child = tipText, CornerRadius = new CornerRadius(9), Background = Look.C(Look.Dark ? "#F02A2A2E" : "#F0F6F6F9"), BorderBrush = Look.Rim(.5), BorderThickness = new Thickness(1), Padding = new Thickness(11, 3, 11, 5), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        Panel.SetZIndex(tip, 9); box.Children.Add(tip);
        box.MouseMove += (s, e) => { over = true; Hook(); };
        box.MouseDown += (s, e) => Pop.Close();
        box.PreviewMouseMove += (s, e) => { if (held == null || e.LeftButton != MouseButtonState.Pressed) return; Point p = e.GetPosition(Root); if (ghost == null) { if ((p - from).Length < 8) return; Lift(); } Canvas.SetLeft(ghost, p.X - Base / 2); Canvas.SetBottom(ghost, Math.Min(WinH - p.Y - Base / 2, WinH - Base) - raise); over = true; Hook(); };
        box.PreviewMouseLeftButtonUp += (s, e) => { if (ghost != null) { DockItem it = held; bool close = OnBin(e.GetPosition(Root)); Drop(); e.Handled = true; if (close) it.Wins.ForEach(w => Shell.Command(w.H, 0xF060)); } held = null; }; // asks the app to close, so it can still offer to save
        box.AllowDrop = true; DragEventHandler carried = (s, e) => { DockItem it = At(e.GetPosition(Root).X); carry = Takes(it, e.Data); e.Effects = !carry ? DragDropEffects.None : (e.AllowedEffects & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.Link; e.Handled = true; over = true; mouse = e.GetPosition(Root).X; Hook(); };
        box.DragEnter += carried; box.DragOver += carried; box.DragLeave += (s, e) => carry = false; // files from the Explorer: they open in the app they are dropped on
        box.Drop += (s, e) => { DockItem it = At(e.GetPosition(Root).X); carried(s, e); bool ok = carry; carry = false; if (!ok) return; // answers copy, never move: a move would let the sender delete the files
            var files = (string[])e.Data.GetData(DataFormats.FileDrop); Root.Dispatcher.BeginInvoke((Action)(() => { Shell.Run(it.App.Exe, Shell.Quote(files)); if (it.Wins.Count > 0) Shell.Raise(it.Wins[0].H); })); }; // later, so the Explorer is not kept waiting
        box.LostMouseCapture += (s, e) => { if (ghost != null && Mouse.Captured != box) Drop(); };
    }

    // ---- the strip a permanent dock stands on: it carries on the colours of the app above, so the two look like one surface
    public const double Strip = PanelH + 2 * Below;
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

    // ---- dragging a running app onto the bin closes it
    DockItem held; Point from; FrameworkElement ghost; public bool Dragging { get { return ghost != null; } }
    void Lift()
    {
        ghost = Look.Tile(held.App.Launch, held.Name); ghost.Width = ghost.Height = Base; ghost.IsHitTestVisible = false; Panel.SetZIndex(ghost, 10); box.Children.Add(ghost);
        held.G.Opacity = .35; Mouse.Capture(box); // taken from the icon, so letting go does not count as a click
    }
    void Drop() { box.Children.Remove(ghost); ghost = null; held.G.Opacity = 1; held = null; if (Mouse.Captured == box) Mouse.Capture(null); Hook(); }
    bool OnBin(Point p) { DockItem at = At(p.X); return at != null && at.Key == "bin" && p.Y > WinH - raise - Below - Under - Base * at.S - 10; }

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
            DockItem it = Items[i]; it.X = x; it.W = w[i]; it.S = it.Cell > 0 ? w[i] / it.Cell : 1; x += w[i];
            Canvas.SetLeft(it.G, it.X + it.W / 2 - it.G.Width / 2);
            if (it.Line) { it.G.Opacity = it.Grow; continue; }
            it.Scale.ScaleX = it.Scale.ScaleY = it.S * Math.Max(.01, it.Grow); Canvas.SetLeft(it.Dot, it.X + it.W / 2 - it.Dot.Width / 2);
            if (it.Bounce != null)
            {
                double t = (DateTime.UtcNow - it.Bounce.Value).TotalSeconds; const double hop = .7; double u = t % hop / hop;
                if (t > 10 || t > hop && it.Wins.Count > 0 && u < .1) { it.Bounce = null; it.Lift.Y = 0; } else { it.Lift.Y = -34 * 4 * u * (1 - u); busy = true; } // thrown up and falling back
            }
        }
        double gw = Math.Round(x - start + 2 * Pad), gl = Math.Round(start - Pad);
        if (gw != glass.Width || gl != Canvas.GetLeft(glass) || !drawn) { drawn = true; Canvas.SetLeft(glass, gl); if (gw != glass.Width) glass.Width = gw; else glass.Redraw(); }
        DockItem at = over ? At(mouse) : null;
        if (at == null || at.Dying || at.Wins.Count > 1 && !Dragging && !carry || Pop.IsOpen || Dragging && at.Key != "bin") tip.Visibility = Visibility.Collapsed;
        else
        {
            tipText.Text = Dragging ? "Close " + held.Name : carry ? "Open in " + at.Name : at.Name; tip.Visibility = Visibility.Visible; tip.Measure(new Size(600, 60));
            Canvas.SetLeft(tip, Math.Max(4, at.X + at.W / 2 - tip.DesiredSize.Width / 2)); Canvas.SetBottom(tip, Below + Under + Base * at.S + 10);
        }
        return busy;
    }

    public void SetMouse(double x) { over = !double.IsNaN(x); mouse = over ? x : 0; for (int i = 0; i < 40; i++) Step(.02); }

    DockItem Make(string key, string name, FrameworkElement pic, Action<DockItem> click, Func<DockItem, IEnumerable<Item>> menu)
    {
        var it = new DockItem { Key = key, Name = name, G = new Grid { Width = Base, Height = Base, RenderTransformOrigin = new Point(.5, 1) } };
        it.G.RenderTransform = new TransformGroup { Children = { it.Scale, it.Lift } }; Canvas.SetBottom(it.G, Below + Under);
        var shade = new Border { CornerRadius = new CornerRadius(12), Background = Look.C("#73000000"), Opacity = 0, IsHitTestVisible = false }; // darker while pressed, like on a Mac
        var b = Look.B(pic, () => { Pop.Close(); Peek.Dismiss(); click(it); }, name); b.Padding = new Thickness(0); b.Template = PicTemplate;
        b.PreviewMouseLeftButtonDown += (s, e) => { shade.Opacity = 1; if (it.App != null && it.Wins.Count > 0) { held = it; from = e.GetPosition(Root); } }; b.PreviewMouseLeftButtonUp += (s, e) => shade.Opacity = 0; b.MouseLeave += (s, e) => shade.Opacity = 0;
        it.G.Children.Add(b); it.G.Children.Add(shade);
        it.Dot = new StackPanel { Orientation = Orientation.Horizontal, Width = 0, Height = 4, IsHitTestVisible = false }; Canvas.SetBottom(it.Dot, Below + 4);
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
        keep("launcher", () => Make("launcher", "Launcher", own("\uE80A", "#42434C", "#18181D", "#7D8CF5", "#C65BCB"), i => Pop.Launcher(), null));
        keep("search", () => Make("search", "Search", own("\uE721", "#42434C", "#18181D", "#A9B4C6", "#6C7689"), i => Pop.Search(), null));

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
            var g = new Grid { Width = 1, Height = 46, Background = Look.C(Look.Dark ? "#50FFFFFF" : "#40000000") }; Canvas.SetBottom(g, Below + 14); box.Children.Add(g);
            return new DockItem { Key = "line", Line = true, G = g };
        });
        keep("bin", () => Make("bin", "Drag an app here to close it", Look.Tile("shell:RecycleBinFolder", ""), i => { }, null)); // only looks like the Recycle Bin: it closes apps and never touches files

        if (!first && next.SequenceEqual(Items.Where(i => !i.Dying))) return;
        for (int i = 0; i < Items.Count; i++) if (!next.Contains(Items[i])) { Items[i].Dying = true; next.Insert(Math.Min(i, next.Count), Items[i]); }
        Items = next; if (first) Step(0); else Hook();
    }

    // one dot for every window; they move closer together when there are many
    public static double Pitch(int n) { return Math.Min(7, 50.0 / n); }
    void Dots(DockItem it)
    {
        int n = it.Wins.Count; if (n == it.Dot.Children.Count) return;
        it.Dot.Children.Clear(); it.Dot.Width = n == 0 ? 0 : n * Pitch(n); double d = n == 0 ? 0 : Math.Min(4, Pitch(n) * .7);
        for (int i = 0; i < n; i++) it.Dot.Children.Add(new Ellipse { Width = d, Height = d, Fill = Look.Fg, Margin = new Thickness((Pitch(n) - d) / 2, 0, (Pitch(n) - d) / 2, 0) });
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

    public Rect Area { get { double w = Items.Sum(i => i.Cell) + 2 * Pad; return new Rect((Look.W - w) / 2, Look.H - Below - PanelH, w, PanelH + Below); } }
    public bool Hidden { get { return hidden; } }

    // half a second, like the Mac's own auto-hide
    public void Place(bool h, double up)
    {
        if (h == hidden && up == raise) return;
        bool moved = up != raise; hidden = h; raise = up; if (moved) glass.Redraw();
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(h ? PanelH + Below + 60 : -up, TimeSpan.FromSeconds(.5)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }
    public void SetBehind(Back b) { if (b == Behind) return; Behind = b; glass.Redraw(); }
}
