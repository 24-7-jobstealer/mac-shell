using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Windows.Data.Json;

// Lays widgets out in rows, two small ones side by side. The others glide to their new places, and the held one follows the pointer.
class Flow : Panel
{
    public readonly List<FrameworkElement> Order = new List<FrameworkElement>(); readonly Dictionary<UIElement, Rect> at = new Dictionary<UIElement, Rect>();
    public FrameworkElement Held; public Point Want; // where the held one's corner belongs

    public void Put(FrameworkElement e) { e.RenderTransform = new TranslateTransform(); Order.Add(e); Children.Add(e); }
    public void Take(FrameworkElement e) { Order.Remove(e); at.Remove(e); Children.Remove(e); }
    public Point Corner(FrameworkElement e) { Rect r; return at.TryGetValue(e, out r) ? r.TopLeft : new Point(); }

    // on the lock screen: a grid of squares this big, so many beside each other. 0: rows
    public double Unit; public int Cols; List<Rect> Lay(IEnumerable<Size> sizes, double width) { return Unit > 0 ? Pack(sizes, Cols, Unit) : Slots(sizes, width); }
    // each takes the first place it fits in, from the top and from the left, so small ones fill the gaps
    public static List<Rect> Pack(IEnumerable<Size> sizes, int cols, double unit)
    {
        var l = new List<Rect>(); var used = new HashSet<int>();
        foreach (var s in sizes)
        {
            int w = Math.Max(1, Math.Min(cols, (int)Math.Round(s.Width / unit))), h = Math.Max(1, (int)Math.Round(s.Height / unit)), at = 0; Func<int, IEnumerable<int>> cells = a => Enumerable.Range(0, w * h).Select(i => a + i / w * cols + i % w);
            while (at % cols + w > cols || cells(at).Any(used.Contains)) at++; used.UnionWith(cells(at).ToList()); l.Add(new Rect(new Point(at % cols * unit, at / cols * unit), s));
        }
        return l;
    }
    public static List<Rect> Slots(IEnumerable<Size> sizes, double width)
    {
        var l = new List<Rect>(); double x = 0, y = 0, high = 0;
        foreach (var s in sizes) { if (x > 0 && x + s.Width > width + 1) { y += high; x = high = 0; } l.Add(new Rect(new Point(x, y), s)); x += s.Width; high = Math.Max(high, s.Height); }
        return l;
    }
    // the place in the row for the held one: where it would lie closest to where it is being held. Depends on the pointer only, so nothing flips back and forth
    public static int Best(List<Size> others, Size held, Point want, double width, Func<IEnumerable<Size>, double, List<Rect>> lay = null)
    {
        if (lay == null) lay = Slots;
        int best = 0; double least = double.MaxValue;
        for (int i = 0; i <= others.Count; i++) { var l = others.ToList(); l.Insert(i, held); double d = (lay(l, width)[i].TopLeft - want).Length; if (d < least - .5) { least = d; best = i; } }
        return best;
    }
    public bool Settle()
    {
        var others = Order.Where(e => e != Held).ToList(); int i = Best(others.Select(e => e.DesiredSize).ToList(), Held.DesiredSize, Want, ActualWidth, Lay); if (Order.IndexOf(Held) == i) { Follow(); return false; }
        Order.Remove(Held); Order.Insert(i, Held); InvalidateMeasure(); UpdateLayout(); return true;
    }
    void Follow() { var t = (TranslateTransform)Held.RenderTransform; Point p = Corner(Held); t.BeginAnimation(TranslateTransform.XProperty, null); t.BeginAnimation(TranslateTransform.YProperty, null); t.X = Want.X - p.X; t.Y = Want.Y - p.Y; }
    public static void Glide(FrameworkElement e, double x, double y)
    {
        var t = (TranslateTransform)e.RenderTransform; Func<double, DoubleAnimation> a = v => new DoubleAnimation(v, 0, TimeSpan.FromSeconds(.24)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }; t.BeginAnimation(TranslateTransform.XProperty, a(x)); t.BeginAnimation(TranslateTransform.YProperty, a(y));
    }
    protected override Size MeasureOverride(Size s) { foreach (UIElement e in Children) e.Measure(new Size(s.Width, double.PositiveInfinity)); return new Size(s.Width, Lay(Order.Select(e => e.DesiredSize), s.Width).Select(r => r.Bottom).DefaultIfEmpty(0).Max()); }
    protected override Size ArrangeOverride(Size s)
    {
        var l = Lay(Order.Select(e => e.DesiredSize), s.Width);
        for (int i = 0; i < l.Count; i++)
        {
            var e = Order[i]; Rect old; bool had = at.TryGetValue(e, out old); at[e] = l[i]; e.Arrange(l[i]); if (e == Held) Follow(); else if (had && old.TopLeft != l[i].TopLeft) { var t = (TranslateTransform)e.RenderTransform; Glide(e, old.X + t.X - l[i].X, old.Y + t.Y - l[i].Y); }
        }
        return s;
    }
}

// The widgets of the notification centre, the button that adds one, and the mode in which they can be dragged and removed.
static partial class Widgets
{
    // One: also when wide it is as high as a small one, others are as high as they need to be
    class Kind { public string Id, Name, Hint, Glyph, Top, Bottom; public bool Wide, One; public Func<bool, FrameworkElement> Make; }
    static readonly Kind[] Kinds = {
        new Kind { Id = "clock", Name = "Clock", Hint = "The time, with hands", Glyph = "\uE823", Top = "#5A5C66", Bottom = "#26272C", One = true, Make = Clock },
        new Kind { Id = "date", Name = "Date", Hint = "Today, large", Glyph = "\uE787", Top = "#FF6A5E", Bottom = "#E0382C", One = true, Make = Date },
        new Kind { Id = "calendar", Name = "Calendar", Hint = "The whole month", Glyph = "\uE787", Top = "#FF8A7E", Bottom = "#D8362A", Wide = true, Make = Notices.Calendar },
        new Kind { Id = "music", Name = "Now Playing", Hint = "What is playing, with play and skip", Glyph = "\uE8D6", Top = "#FF6A88", Bottom = "#E0284F", Wide = true, Make = Music },
        new Kind { Id = "weather", Name = "Weather", Hint = "Now and the next days. Asks open-meteo.com for the city you type", Glyph = "\uE753", Top = "#5AB4FF", Bottom = "#2F7CE0", Wide = true, Make = Weather },
        new Kind { Id = "world", Name = "World Clock", Hint = "London, New York, Tokyo and Sydney", Glyph = "\uE774", Top = "#5AD1A0", Bottom = "#1E9E75", Wide = true, Make = World },
        new Kind { Id = "system", Name = "System", Hint = "Processor, memory, graphics and power", Glyph = "\uE950", Top = "#7D8CF5", Bottom = "#4A57D8", Wide = true, One = true, Make = Load },
        new Kind { Id = "storage", Name = "Storage", Hint = "Free space on your drives", Glyph = "\uEDA2", Top = "#A9B4C6", Bottom = "#6C7689", One = true, Make = Storage },
        new Kind { Id = "note", Name = "Note", Hint = "Write something down. Stays on this PC", Glyph = "\uE70B", Top = "#FFD34D", Bottom = "#F0A800", Wide = true, Make = Note },
        new Kind { Id = "battery", Name = "Batteries", Hint = "Mouse, headset, controller and laptop", Glyph = "\uE83F", Top = "#6BDC84", Bottom = "#28A745", One = true, Make = Power } };

    // ---- which ones, in order
    // "clock:small,weather:wide". Without a size it has its usual one
    public static List<KeyValuePair<string, bool>> Parse(string saved, Func<string, bool> before) { return (saved == null ? new[] { "clock", "date", "calendar" }.Where(before) : saved.Split(',')).Select(x => (x.Trim() + ":").Split(':')).Where(x => Kinds.Any(k => k.Id == x[0])).GroupBy(x => x[0]).Select(g => new KeyValuePair<string, bool>(g.Key, g.First()[1] == "wide" || g.First()[1] != "small" && Kinds.First(k => k.Id == g.Key).Wide)).ToList(); }
    static List<KeyValuePair<string, bool>> Saved() { return Parse(Opt.Text("note widgets", null), x => Opt.Get("note " + x, true)); } // up to 2.0 those three had a switch each
    static double room; // how wide it may get on the lock screen; 0: in the notification centre
    static void Fit() { if (room > 0) flow.Width = Math.Max(Notices.Width + 10, Flow.Pack(flow.Order.Cast<Cell>().Select(c => new Size(c.W * Unit, c.H * Unit)), flow.Cols, Unit).Select(r => r.Right).DefaultIfEmpty(0).Max()); }
    // key: which set it is, "lock widgets" or that of the full-screen player, which starts as a copy without the song. lost: another set is being built and this one can no longer be changed
    const string Usual = "weather,date,music"; static string key; static Action lost; static bool Beside { get { return key == "song widgets"; } }
    static string Set() { string l = Opt.Text("lock widgets", Usual); return Beside ? Opt.Text(key, string.Join(",", l.Split(',').Where(x => !x.Trim().StartsWith("music")))) : l; }
    public static bool Owns(FrameworkElement e) { return flow != null && flow.IsDescendantOf(e); }
    static void Save() { Fit(); Opt.Put(room > 0 ? key : "note widgets", string.Join(",", flow.Order.Cast<Cell>().Select(e => ((Kind)e.Tag).Id + (room > 0 ? ":" + e.W + "x" + e.H : e.Wide ? ":wide" : ":small")))); }

    static Flow flow; static Border adder; static bool modify; static Action changed, lay; static Action<FrameworkElement> shelf; static Func<Size> space; // shelf: shows the previews, or takes them away with null. space: how large they may get there. lay: puts them in order
    public static bool Picking { get; private set; } static Point grab; static DispatcherTimer roll; static ScrollViewer view;

    // moved: the glass has to be drawn anew
    public static FrameworkElement Build(Action moved, double wide = 0, string set = "lock widgets", Action left = null, Action<FrameworkElement> board = null, Func<Size> most = null)
    {
        if (modify) Modify(false); Pick(false); if (lost != null) lost(); lost = left; shelf = board; space = most; key = set; room = wide; modify = false; sizing = null; changed = moved; flow = new Flow { Width = Notices.Width + 10, HorizontalAlignment = HorizontalAlignment.Center }; if (room > 0) { flow.Unit = Unit; flow.Cols = Math.Max(4, (int)(room / Unit)); }
        if (room > 0) foreach (var x in Spots(Set())) Place(Kinds.First(k => k.Id == x.Key), false, x.Value); else foreach (var x in Saved()) Place(Kinds.First(k => k.Id == x.Key), x.Value);
        var mine = flow; mine.MouseMove += (s, e) => Move(mine); mine.MouseLeftButtonUp += (s, e) => mine.ReleaseMouseCapture(); mine.LostMouseCapture += (s, e) => Release(mine);
        Fit(); adder = new Border(); if (room > 0) { adder.Width = Notices.Width + 32; adder.Margin = new Thickness(-11, 0, -11, 0); } /* as wide as the widgets: cards have 16 at each side, widgets 5 */ if (room > 0 && Beside) adder.Visibility = Visibility.Collapsed; Adder(); var all = new StackPanel(); all.Children.Add(mine); all.Children.Add(adder); return all;
    }
    class Cell : Grid { public bool Wide; public int W, H; public Action Sized; } // Wide: in the notification centre, W and H: on the lock screen
    static void Place(Kind k, bool wide, int[] size = null) { var cell = new Cell { Tag = k, Wide = wide }; if (room > 0) { size = size ?? Spot(k.Id, null); cell.W = size[0]; cell.H = size[1]; } cell.Children.Add(room > 0 ? Tile(k, cell.W, cell.H) : Draw(k, wide)); flow.Put(cell); if (modify) Handle(cell); }
    static Grid Draw(Kind k, bool wide)
    {
        double half = (Notices.Width - 10) / 2; var p = Notices.Pane(k.Make(wide), 26); p.Margin = new Thickness(5); p.Width = wide ? Notices.Width : half; if (!wide || k.One) p.Height = half; return p;
    }
    static void Size(Cell c, bool wide)
    {
        if (c.Wide == wide) return; c.Wide = wide; Swap(c, Draw((Kind)c.Tag, wide));
    }
    static void Size(Cell c, int w, int h) { w = Math.Max(1, Math.Min(4, w)); h = Math.Max(1, Math.Min(4, h)); if (c.W == w && c.H == h) return; c.W = w; c.H = h; Swap(c, Tile((Kind)c.Tag, w, h)); }
    static void Click(Cell c) { if (room > 0) { var n = Next(c.W, c.H); Size(c, n[0], n[1]); } else Size(c, !c.Wide); }
    static void Swap(Cell c, Grid p)
    {
        c.Children.RemoveAt(0); c.Children.Insert(0, p); p.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.2, 1, TimeSpan.FromSeconds(.2))); if (c.Sized != null) c.Sized(); Soon();
    }
    static void Later(Action a) { flow.Dispatcher.BeginInvoke(a, DispatcherPriority.Loaded); }

    // ---- modify: drag to sort, the red cross removes
    public static bool Modifying { get { return modify; } }
    public static void Modify(bool on) { if (modify == on) return; modify = on; if (!on) flow.ReleaseMouseCapture(); if (room > 0 && Beside) { adder.Visibility = on ? Visibility.Visible : Visibility.Collapsed; } if (!on) Pick(false); foreach (Cell c in flow.Order) if (on) Handle(c); else while (c.Children.Count > 1) c.Children.RemoveAt(1); }
    static Cell sizing; static bool wasWide, dragged; static Point from; static int wasW, wasH;
    static void Handle(Cell cell)
    {
        Kind k = (Kind)cell.Tag; var grip = new Border { Background = Brushes.Transparent, Margin = new Thickness(5), Cursor = Cursors.SizeAll }; cell.Children.Add(grip); // lies over the widget, so nothing in it is pressed by accident
        grip.MouseLeftButtonDown += (s, e) => { e.Handled = true; var f = flow; f.Held = cell; Point c = f.Corner(cell); grab = (Point)(e.GetPosition(f) - c); f.Want = c; Panel.SetZIndex(cell, 1); f.CaptureMouse(); Roll(true); };
        var x = Look.B(new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Look.C("#FF3B30"), Child = White(Look.Glyph("\uE711", 9)) }, () => Remove(cell), "Remove " + k.Name);
        x.Template = Lights.Bare; x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Top; x.Margin = new Thickness(0, -2, -2, 0); x.Cursor = Cursors.Hand; AutomationProperties.SetHelpText(x, "The arrow keys move " + k.Name); Notices.Sized(x);
        x.PreviewKeyDown += (s, e) => { int step = e.Key == Key.Left || e.Key == Key.Up ? -1 : e.Key == Key.Right || e.Key == Key.Down ? 1 : 0; if (step == 0) return; e.Handled = true; int i = flow.Order.IndexOf(cell), n = i + step; if (n < 0 || n >= flow.Order.Count) return; flow.Order.RemoveAt(i); flow.Order.Insert(n, cell); flow.InvalidateMeasure(); Save(); cell.BringIntoView(); Soon(); };
        cell.Children.Add(x);
        // the corner: pulled right or left, or just clicked
        var arc = new Grid { Width = 24, Height = 24, Background = Brushes.Transparent }; foreach (bool rim in new[] { true, false }) arc.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M19,5 A14,14 0 0 1 5,19"), Stroke = Look.C(rim ? "#90000000" : "#F5F5F7"), StrokeThickness = rim ? 6 : 4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        var z = Look.B(arc, () => { Click(cell); Save(); }, "Resize " + k.Name); var tag = new Border { Background = Look.C("#B0000000"), CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 2, 9, 4), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Visibility = Visibility.Collapsed, Child = Look.T("", 13, Brushes.White, true) }; cell.Children.Add(tag);
        z.PreviewKeyDown += (s, e) => { if (room == 0) return; int w = e.Key == Key.Right ? 1 : e.Key == Key.Left ? -1 : 0, h = e.Key == Key.Down ? 1 : e.Key == Key.Up ? -1 : 0; if (w == 0 && h == 0) return; e.Handled = true; Size(cell, cell.W + w, cell.H + h); Save(); }; z.Template = Lights.Bare; z.HorizontalAlignment = HorizontalAlignment.Right; z.VerticalAlignment = VerticalAlignment.Bottom; z.Margin = new Thickness(0, 0, 1, 1); z.Cursor = room > 0 ? Cursors.SizeNWSE : Cursors.SizeWE; Notices.Sized(z); cell.Sized = () => { if (room > 0) { string now = cell.W + " \u00D7 " + cell.H; ((TextBlock)tag.Child).Text = now; tag.Visibility = sizing == cell ? Visibility.Visible : Visibility.Collapsed; z.ToolTip = "Drag for any size from 1 \u00D7 1 to 4 \u00D7 4"; AutomationProperties.SetHelpText(z, now + ". The arrow keys change it"); return; } z.ToolTip = cell.Wide ? "Make it smaller" : "Make it wider"; AutomationProperties.SetHelpText(z, z.ToolTip + ""); }; cell.Sized();
        z.PreviewMouseLeftButtonDown += (s, e) => { e.Handled = true; sizing = cell; wasWide = cell.Wide; wasW = cell.W; wasH = cell.H; dragged = false; from = e.GetPosition(flow); cell.Sized(); flow.CaptureMouse(); }; cell.Children.Add(z);
    }
    static TextBlock White(TextBlock t) { t.Foreground = Brushes.White; t.FontWeight = FontWeights.Bold; return t; }
    static void Remove(Cell cell) { flow.Take(cell); Save(); Adder(); Soon(); }
    static void Move(Flow f)
    {
        if (sizing != null) { if (room > 0) { var d = Mouse.GetPosition(f) - from; if (d.Length > 6) dragged = true; if (dragged) Size(sizing, wasW + (int)Math.Round(d.X / Unit), wasH + (int)Math.Round(d.Y / Unit)); return; } double pull = Mouse.GetPosition(f).X - from.X, far = 45 * Notices.K; if (Math.Abs(pull) > 6) dragged = true; Size(sizing, wasWide ? pull > -far : pull > far); return; }
        if (f.Held == null) return; f.Want = (Point)(Mouse.GetPosition(f) - grab); f.Settle(); changed();
    }
    static void Release(Flow f)
    {
        if (sizing != null) { var c = sizing; sizing = null; if (!dragged) Click(c); if (c.Sized != null) c.Sized(); Save(); return; }
        var h = f.Held; Roll(false); if (h == null) return; f.Held = null; Panel.SetZIndex(h, 0); Point p = f.Corner(h); Flow.Glide(h, f.Want.X - p.X, f.Want.Y - p.Y); Save(); Soon();
    }
    // in the light glass a card only looks at what is behind it when told to: while gliding, and once it has come to rest
    static void Soon() { Later(changed); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) }; int n = 0; var mine = flow; t.Tick += (s, e) => { if (++n > 5 || mine != flow) t.Stop(); if (mine == flow) changed(); }; t.Start(); }
    // held near the top or bottom, the panel scrolls along
    static void Roll(bool on)
    {
        if (roll == null) { roll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) }; roll.Tick += (s, e) => { if (view == null) return; double y = Mouse.GetPosition(view).Y, d = y < 50 ? -9 : y > view.ActualHeight - 50 ? 9 : 0; if (d == 0) return; view.ScrollToVerticalOffset(view.VerticalOffset + d); view.UpdateLayout(); Move(flow); }; }
        roll.IsEnabled = on; if (!on) return; DependencyObject o = flow; while (o != null && !(o is ScrollViewer)) o = VisualTreeHelper.GetParent(o); view = o as ScrollViewer;
    }

    // ---- the wide button with the plus. It opens previews of the widgets that are not there yet, all at once, in a place of their own
    static List<Kind> Left() { return Kinds.Where(k => flow.Order.All(e => e.Tag != k) && (room == 0 || k.Id != "note" && !(Beside && k.Id == "music"))).ToList(); }
    static void Adder()
    {
        if (Left().Count == 0) { Pick(false); adder.Child = null; return; } if (lay != null) lay(); if (adder.Child != null) return;
        var plus = Look.Glyph("\uE710", 15); plus.Foreground = Look.Fg; var b = Notices.Face(new Grid { Height = 15, Children = { plus } }, () => Pick(!Picking), "Add a widget"); b.ToolTip = "Add a widget"; adder.Child = Notices.Pane(b, 19); Soon();
    }
    public static void Pick(bool on) { if (Picking == on || on && shelf == null) return; Picking = on; lay = null; shelf(on ? Gallery() : null); }
    static FrameworkElement Gallery()
    {
        var head = new DockPanel { Margin = new Thickness(4, 0, -4, 10) }; var close = Look.B(Look.Glyph("\uE711", 10), () => Pick(false), "Close the list"); close.Padding = new Thickness(8, 6, 8, 6); DockPanel.SetDock(close, Dock.Right); head.Children.Add(close); head.Children.Add(Look.T("Add a widget", 14, Look.Fg, true));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, -14, 0) }; var all = new StackPanel { Margin = new Thickness(16, 12, 16, 6), Children = { head, row } }; var made = new Dictionary<Kind, Button>(); int cols = 0; Size far = new Size(double.PositiveInfinity, double.PositiveInfinity);
        lay = () =>
        {
            foreach (StackPanel c in row.Children) { foreach (var p in c.Children.OfType<StackPanel>()) p.Children.Clear(); c.Children.Clear(); } row.Children.Clear(); var left = Left(); foreach (var k in made.Keys.Except(left).ToList()) made.Remove(k);
            foreach (var x in left.Where(k => !made.ContainsKey(k)).ToList()) { Kind k = x; var b = Look.B(Sample(k), () => { Place(k, k.Wide); Save(); Adder(); Soon(); var c = flow.Order.Last(); Later(() => c.BringIntoView()); }, "Add " + k.Name); b.ToolTip = k.Hint; AutomationProperties.SetHelpText(b, k.Hint); b.Template = Lights.Bare; b.Cursor = Cursors.Hand; b.Margin = new Thickness(0, 0, 0, 10); b.VerticalAlignment = VerticalAlignment.Top; made[k] = b; }
            Func<Kind, bool> small = k => ((FrameworkElement)made[k].Content).Width < 200; var bits = left.Where(k => !small(k)).Select(k => (FrameworkElement)made[k]).ToList(); var few = left.Where(small).ToList(); // two small ones are as wide as a wide one
            for (int i = 0; i < few.Count; i += 2) { var two = new StackPanel { Orientation = Orientation.Horizontal, Width = 320 }; foreach (var k in few.Skip(i).Take(2)) { made[k].Margin = new Thickness(0, 0, two.Children.Count == 0 ? 10 : 0, 10); two.Children.Add(made[k]); } bits.Add(two); }
            foreach (var b in bits) b.Measure(far); var high = bits.Select(b => b.DesiredSize.Height).ToList(); Size most = space(); int max = Math.Max(1, Math.Min(3, (int)((most.Width / Notices.K - 18) / 334)));
            if (cols == 0) for (cols = 1; cols < max && Columns(high, cols).Select((c, i) => new { c, i }).GroupBy(x => x.c).Max(g => g.Sum(x => high[x.i])) > 420;) cols++; // stays while the list is open, so nothing jumps when one is added
            var at = Columns(high, cols); for (int c = 0; c < cols; c++) { var s = new StackPanel { Width = 320, Margin = new Thickness(0, 0, 14, 0) }; for (int i = 0; i < bits.Count; i++) if (at[i] == c) s.Children.Add(bits[i]); row.Children.Add(s); }
            all.LayoutTransform = Transform.Identity; all.Measure(far); double fit = Math.Min(Notices.K, Math.Min(most.Width / all.DesiredSize.Width, most.Height / all.DesiredSize.Height)); all.LayoutTransform = new ScaleTransform(fit, fit);
        };
        lay(); return all;
    }
    // which column each goes to: the highest first, always to where there is most room
    public static int[] Columns(List<double> high, int cols)
    {
        var at = new int[high.Count]; var sum = new double[cols]; foreach (int i in Enumerable.Range(0, high.Count).OrderByDescending(i => high[i])) { int c = Array.IndexOf(sum, sum.Min()); at[i] = c; sum[c] += high[i]; } return at;
    }
    // for a screen that is filled anyway: the previews lie on top of what is there. place: puts the panel where it belongs
    public static Action<FrameworkElement> Board(Panel on, Back back, Point corner, Action<Grid, Glass> place)
    {
        Grid now = null; return e =>
        {
            if (now != null) on.Children.Remove(now); now = null; if (e == null) return; Glass g = null; now = Pop.Panel(e, 28, back, z => { Point q = g.TranslatePoint(new Point(), on); return new Point(corner.X + q.X, corner.Y + q.Y); }); g = now.Children.OfType<Glass>().First(); g.Calm = true;
            now.MouseLeftButtonDown += (s, x) => x.Handled = true; place(now, g); on.Children.Add(now); now.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140))); var p = now; Later(() => { if (p == now) g.Redraw(); });
        };
    }
    // the widget itself, a little smaller than it will be, and its name. It runs, but cannot be used
    static FrameworkElement Sample(Kind k)
    {
        const double small = 320.0 / 344; double w = k.Wide ? 344 : 167, h = k.Wide && !k.One ? double.NaN : 167; FrameworkElement e; if (room > 0) { var n = Spot(k.Id, null); w = (n[0] * Unit - 10) / Notices.K; h = (n[1] * Unit - 10) / Notices.K; e = Inside(k.Id, k.Make, n[0], n[1], w, h); } else e = k.Make(k.Wide);
        var body = new Grid { Width = w, Height = h, MinHeight = room == 0 && k.Id == "weather" ? 188 : 0, IsHitTestVisible = false, LayoutTransform = new ScaleTransform(small, small), Children = { e } }; KeyboardNavigation.SetTabNavigation(body, KeyboardNavigationMode.None);
        var card = new Border { CornerRadius = new CornerRadius(24), Background = Look.Chip, BorderBrush = Look.Line, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, Child = body }; var name = Look.T(k.Name, 12, Look.Fg, true); name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new Thickness(0, 5, 0, 2);
        var plus = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Look.C("#34C759"), Margin = new Thickness(-5, -5, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = White(Look.Glyph("\uE710", 9)) }; var both = new Grid { HorizontalAlignment = HorizontalAlignment.Center, Children = { card, plus } };
        var s = new StackPanel { Width = w > 167 * 1.2 ? 320 : 155, Background = Brushes.Transparent, Children = { both, name } }; s.MouseEnter += (o, x) => card.Background = Look.Hover; s.MouseLeave += (o, x) => card.Background = Look.Chip; return s;
    }

    // ---- the widgets themselves
    public static void Every(FrameworkElement e, double seconds, Action act) { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) }; t.Tick += (o, x) => act(); e.Loaded += (o, x) => { act(); t.Start(); }; e.Unloaded += (o, x) => t.Stop(); }
    static TextBlock Title(string s) { var t = Look.T(s, 13, Look.Fg, true); t.Margin = new Thickness(0, 0, 0, 8); return t; }

    static FrameworkElement Face(Func<DateTime> time, bool seconds)
    {
        bool night = !seconds && (time().Hour < 6 || time().Hour >= 18); string ink = night ? "#F5F5F7" : "#1C1C1E"; // the world clocks show by their colour where it is dark
        var c = new Canvas { Width = 100, Height = 100 }; Action<Shape, double, double> put = (e, x, y) => { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); };
        put(new Ellipse { Width = 86, Height = 86, Fill = Look.C(night ? "#3A3A40" : "#F7F7F9"), Stroke = Look.Line, StrokeThickness = 1 }, 7, 7);
        for (int i = 0; i < 12; i++) c.Children.Add(new Line { X1 = 50, X2 = 50, Y1 = 12, Y2 = i % 3 == 0 ? 20 : 17, Stroke = Look.C(i % 3 == 0 ? (night ? "#C8C8CE" : "#55555A") : "#A0A0A6"), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = new RotateTransform(i * 30, 50, 50) });
        Func<double, double, double, string, RotateTransform> hand = (from, to, w, color) => { var r = new RotateTransform(0, 50, 50); c.Children.Add(new Line { X1 = 50, X2 = 50, Y1 = from, Y2 = to, Stroke = Look.C(color), StrokeThickness = w, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = r }); return r; };
        double thick = seconds ? 1 : 1.5; var h = hand(50, 29, 3.6 * thick, ink); var m = hand(50, 17, 3 * thick, ink); RotateTransform sec = null; if (seconds) { sec = hand(57, 14, 1, "#FF9500"); put(new Ellipse { Width = 5, Height = 5, Fill = Look.C("#FF9500") }, 47.5, 47.5); }
        Action set = () => { var n = time(); h.Angle = n.Hour % 12 * 30 + n.Minute * .5; m.Angle = n.Minute * 6 + n.Second * .1; if (seconds) sec.Angle = n.Second * 6; }; set(); Every(c, seconds ? .25 : 5, set);
        var v = new Viewbox { Child = c }; AutomationProperties.SetName(v, "Clock"); return v;
    }
    static FrameworkElement Clock(bool wide)
    {
        var f = Face(() => DateTime.Now, true); f.Margin = new Thickness(4); if (!wide) return f; var row = new DockPanel(); f.Width = 159; row.Children.Add(f);
        var time = Look.T("", 42, Look.Fg); time.FontWeight = FontWeights.Light; var day = Look.T("", 13, Look.Dim); day.Margin = new Thickness(2, 0, 0, 0); var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 6) }; s.Children.Add(time); s.Children.Add(day); row.Children.Add(s);
        Every(row, 1, () => { var n = DateTime.Now; bool full = Opt.Get("bar 24 hours", true); time.FontSize = full ? 42 : 34; time.Text = n.ToString(full ? "HH:mm" : "h:mm tt"); day.Text = n.ToString("dddd, d MMMM"); }); return row;
    }
    static FrameworkElement Date(bool wide)
    {
        var day = new StackPanel { Margin = new Thickness(17, 14, 12, 12) }; day.Children.Add(Look.T(DateTime.Now.ToString("dddd").ToUpper(), 12.5, Look.C("#FF453A"), true));
        var num = Look.T(DateTime.Now.Day + "", 58, Look.Fg); num.Margin = new Thickness(-3, -8, 0, 0); num.FontWeight = FontWeights.Light; day.Children.Add(num); day.Children.Add(Look.T(DateTime.Now.ToString("MMMM yyyy"), 13, Look.Dim)); if (!wide) return day;
        var row = new DockPanel(); day.Width = 150; row.Children.Add(day); var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; var n = DateTime.Today; int all = DateTime.IsLeapYear(n.Year) ? 366 : 365, left = all - n.DayOfYear;
        foreach (var x in new[] { new[] { "Week", Week(n) + "" }, new[] { "Day of the year", n.DayOfYear + "" }, new[] { "Left in " + n.Year, left + (left == 1 ? " day" : " days") } }) { var l = new DockPanel { Margin = new Thickness(0, 5, 18, 5) }; var v = Look.T(x[1], 13, Look.Fg, true); DockPanel.SetDock(v, Dock.Right); l.Children.Add(v); l.Children.Add(Look.T(x[0], 12.5, Look.Dim)); s.Children.Add(l); } row.Children.Add(s); return row;
    }

    // the ISO week: the one with the year's first Thursday is the first
    public static int Week(DateTime d) { if (d.DayOfWeek >= DayOfWeek.Monday && d.DayOfWeek <= DayOfWeek.Wednesday) d = d.AddDays(3); return CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(d, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday); }
    public static string Apart(TimeSpan d) { string s = Math.Abs(d.TotalHours).ToString("0.##", CultureInfo.InvariantCulture) + "h"; return d == TimeSpan.Zero ? "same time" : (d > TimeSpan.Zero ? "+" : "\u2212") + s; }
    static readonly string[][] Cities = { new[] { "London", "GMT Standard Time" }, new[] { "New York", "Eastern Standard Time" }, new[] { "Tokyo", "Tokyo Standard Time" }, new[] { "Sydney", "AUS Eastern Standard Time" } }; // shortcut: always these four, let the user pick cities when someone asks for it
    static FrameworkElement City(string[] x, double size, double text, bool apart)
    {
        TimeZoneInfo z; try { z = TimeZoneInfo.FindSystemTimeZoneById(x[1]); } catch (TimeZoneNotFoundException) { return null; }
        var s = new StackPanel(); var f = Face(() => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, z), false); f.Width = f.Height = size; s.Children.Add(f); s.VerticalAlignment = VerticalAlignment.Center; var n = Look.T(x[0], text, Look.Fg, true); var d = Look.T(Apart(z.GetUtcOffset(DateTime.UtcNow) - TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow)), 11, Look.Dim); n.HorizontalAlignment = d.HorizontalAlignment = HorizontalAlignment.Center; s.Children.Add(n); if (apart) s.Children.Add(d); s.ToolTip = d.Text; return s;
    }
    static FrameworkElement World(bool wide)
    {
        var g = new System.Windows.Controls.Primitives.UniformGrid { Rows = wide ? 1 : 2, Margin = wide ? new Thickness(8, 12, 8, 12) : new Thickness(8, 9, 8, 7) };
        foreach (var x in Cities) { var c = City(x, wide ? 70 : 54, wide ? 11.5 : 10.5, wide); if (c != null) g.Children.Add(c); } return g;
    }

    // ---- processor and memory
    static Action<double, string, string> Ring(Panel host, string name, string color)
    {
        const double size = 58, thick = 6; var g = new Grid { Width = size, Height = size }; g.Children.Add(new Ellipse { Stroke = Look.Line, StrokeThickness = thick });
        var arc = new Ellipse { Stroke = Look.C(color), StrokeThickness = thick, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform(-90) }; g.Children.Add(arc); var t = Look.T("", 13, Look.Fg, true); t.HorizontalAlignment = HorizontalAlignment.Center; g.Children.Add(t);
        var s = new StackPanel(); s.Children.Add(g); var n = Look.T(name, 11.5, Look.Dim); n.HorizontalAlignment = HorizontalAlignment.Center; n.Margin = new Thickness(0, 7, 0, 0); s.Children.Add(n); var more = Look.T("", 11, Look.Dim); more.HorizontalAlignment = HorizontalAlignment.Center; more.Visibility = Visibility.Collapsed; s.Children.Add(more); host.Children.Add(s);
        return (v, text, detail) => { v = Math.Max(0, Math.Min(1, v)); t.Text = text ?? Math.Round(v * 100) + "%"; t.FontSize = t.Text.Length > 5 ? 10.5 : 13; more.Text = detail; more.Visibility = detail == null ? Visibility.Collapsed : Visibility.Visible; arc.StrokeDashArray = new DoubleCollection { v * Math.PI * (size - thick) / thick, 1000 }; };
    }
    static FrameworkElement Load(bool wide)
    {
        var s = new DockPanel { Margin = new Thickness(wide ? 10 : 14, 13, wide ? 10 : 14, 8) }; var top = Title("System"); top.Margin = new Thickness(wide ? 5 : 0, 0, 0, 4); DockPanel.SetDock(top, Dock.Top); s.Children.Add(top); var g = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, VerticalAlignment = VerticalAlignment.Center }; s.Children.Add(g);
        Measure(g, wide ? 4 : 2, wide); return s;
    }
    // the first few of processor, memory, graphics and power, kept up to date for as long as they can be seen
    static void Measure(Panel g, int n, bool detail)
    {
        var names = new[] { new[] { "Processor", "#5AA9FF" }, new[] { "Memory", "#5AD1A0" }, new[] { "Graphics", "#C58BF2" }, new[] { "Power", "#FFB340" } }; var ring = names.Take(n).Select(x => Ring(g, x[0], x[1])).ToList(); bool busy = false; Func<double, string> watts = w => Math.Round(w) + " W"; if (n > 3) g.Children[3].SetValue(FrameworkElement.ToolTipProperty, "Processor and graphics card together, without the rest of the PC");
        g.Unloaded += (o, e) => Task.Run((Action)Sensors.Rest);
        Every(g, 1, async () =>
        {
            if (busy) return; busy = true;
            try
            {
                var r = await Task.Run((Func<Sensors.Reading>)Sensors.Look); if (!g.IsLoaded) { Sensors.Rest(); return; } string about = r.Guess ? "\u2248 " : ""; // a guess says so
                ring[0](r.Cpu, null, detail ? about + watts(r.CpuWatts) : null); if (n > 1) ring[1](r.Memory, null, detail ? (r.Used / 1073741824).ToString("0.0") + " / " + Math.Round(r.All / 1073741824) + " GB" : null);
                if (n > 2) ring[2](Math.Max(0, r.Gpu), r.Gpu < 0 ? "\u2013" : null, !detail ? null : r.GpuWatts < 0 ? " " : watts(r.GpuWatts)); double all = r.CpuWatts + Math.Max(0, r.GpuWatts); if (n > 3) ring[3](all / r.Most, about + watts(all), !detail ? null : r.GpuWatts < 0 ? "processor" : "in total");
            }
            catch (Exception e) { Shell.Log(e); }
            finally { busy = false; }
        });
    }

    public static string Bytes(double b) { return b >= 1e12 ? (b / 1099511627776).ToString("0.0") + " TB" : Math.Round(b / 1073741824) + " GB"; }
    static FrameworkElement Storage(bool wide)
    {
        var s = new StackPanel { Margin = new Thickness(15, 13, 15, 8) }; s.Children.Add(Title("Storage")); bool done = false;
        s.Loaded += async (o, e) =>
        {
            if (done) return; done = true;
            try
            {
                var l = await Task.Run(() => DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Take(4).Select(d => new { d.Name, Free = (double)d.TotalFreeSpace, All = (double)d.TotalSize }).ToList()); // a sleeping disk takes seconds to answer
                foreach (var d in l)
                {
                    double used = d.All > 0 ? 1 - d.Free / d.All : 0; var row = new DockPanel { Margin = new Thickness(0, 0, 0, 3) }; var f = Look.T(Bytes(d.Free) + " free" + (wide ? " of " + Bytes(d.All) : ""), 11, Look.Dim); DockPanel.SetDock(f, Dock.Right); row.Children.Add(f); row.Children.Add(Look.T(d.Name.TrimEnd('\\'), 11.5, Look.Fg, true)); s.Children.Add(row);
                    var bar = new Grid { Height = 5, Margin = new Thickness(0, 0, 0, 7) }; bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(used, GridUnitType.Star) }); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - used, GridUnitType.Star) }); var back = new Border { CornerRadius = new CornerRadius(2.5), Background = Look.Line }; Grid.SetColumnSpan(back, 2); bar.Children.Add(back); bar.Children.Add(new Border { CornerRadius = new CornerRadius(2.5), Background = Look.C(used > .9 ? "#FF453A" : "#5AA9FF") }); s.Children.Add(bar);
                }
            }
            catch (Exception x) { Shell.Log(x); }
        };
        return s;
    }


    // ---- a note
    static readonly string NoteFile = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "note.txt");
    static FrameworkElement Note(bool wide)
    {
        var t = Pop.Input(13, "Note"); t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.VerticalContentAlignment = VerticalAlignment.Top; t.MinHeight = 76; t.MaxHeight = wide ? 200 : 118; t.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; bool can = true;
        try { if (File.Exists(NoteFile)) t.Text = File.ReadAllText(NoteFile); } catch (IOException e) { Shell.Log(e); can = false; } catch (UnauthorizedAccessException e) { Shell.Log(e); can = false; } // could not be read: do not write over it
        t.IsReadOnly = !can; var hint = Look.T(can ? "Write something\u2026" : "The note could not be opened", 13, Look.Dim); hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Top; hint.Margin = new Thickness(3, 0, 0, 0); Action see = () => hint.Visibility = t.Text == "" ? Visibility.Visible : Visibility.Collapsed; see();
        t.TextChanged += (s, e) => { see(); try { File.WriteAllText(NoteFile, t.Text); } catch (IOException x) { Shell.Log(x); } catch (UnauthorizedAccessException x) { Shell.Log(x); } };
        var g = new Grid(); g.Children.Add(hint); g.Children.Add(t); var all = new StackPanel { Margin = new Thickness(16, 12, 14, 12) }; var top = Title("Note"); top.Foreground = Look.C(Look.Dark ? "#FFD34D" : "#A87400"); top.Margin = new Thickness(0, 0, 0, 4); all.Children.Add(top); all.Children.Add(g); return all;
    }

    static FrameworkElement Music(bool wide)
    {
        var row = new DockPanel { Margin = wide ? new Thickness(14, 13, 12, 13) : new Thickness(14, 13, 12, 6) }; var p = new Player(row, 58); p.Pic.Margin = new Thickness(0, 0, 12, 0); row.Children.Add(p.Pic); if (!wide) { DockPanel.SetDock(p.Pic, Dock.Top); p.Pic.HorizontalAlignment = HorizontalAlignment.Left; p.Pic.Margin = new Thickness(0, 0, 0, 7); }
        var keys = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(wide ? 6 : -8, 0, 0, 0), Visibility = Visibility.Collapsed }; foreach (var b in new[] { p.Back, p.Play, p.Next }) { b.Padding = new Thickness(8); keys.Children.Add(b); }
        DockPanel.SetDock(keys, wide ? Dock.Right : Dock.Bottom); row.Children.Add(keys); row.Children.Add(p.Text); p.Changed = on => keys.Visibility = on ? Visibility.Visible : Visibility.Collapsed; return row;
    }

    // ---- weather, from open-meteo.com: free, no account. It only gets the city the user typed
    static JsonObject sky; static string skyFor; static DateTime skyAt;
    static async Task<JsonObject> Get(string url) { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; using (var w = new WebClient { Encoding = System.Text.Encoding.UTF8 }) return JsonObject.Parse(await w.DownloadStringTaskAsync(url)); } // Tls12: this compiler builds for an older .NET, which would not use it by itself
    // name|latitude|longitude|C or F, null when there is no such place
    static async Task<string> Find(string city)
    {
        var r = await Get("https://geocoding-api.open-meteo.com/v1/search?count=1&name=" + Uri.EscapeDataString(city)); if (!r.ContainsKey("results")) return null; var p = r.GetNamedArray("results").GetObjectAt(0); Func<string, string> n = k => p.GetNamedNumber(k).ToString("0.####", CultureInfo.InvariantCulture); return p.GetNamedString("name").Replace("|", " ") + "|" + n("latitude") + "|" + n("longitude") + "|" + (p.GetNamedString("country_code", "") == "US" ? "F" : "C");
    }
    static Task<JsonObject> asking; static string askingFor;
    static Task<JsonObject> Forecast(string place) { if (asking == null || asking.IsCompleted || askingFor != place) { askingFor = place; asking = Fresh(place); } return asking; } // several bits of one widget ask at once
    static async Task<JsonObject> Fresh(string place)
    {
        if (sky != null && skyFor == place && (DateTime.UtcNow - skyAt).TotalMinutes < 20) return sky; var p = place.Split('|');
        var r = await Get("https://api.open-meteo.com/v1/forecast?latitude=" + p[1] + "&longitude=" + p[2] + "&current=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&forecast_days=6&timezone=auto" + (p[3] == "F" ? "&temperature_unit=fahrenheit" : "")); sky = r; skyFor = place; skyAt = DateTime.UtcNow; return r;
    }
    public static string Sky(int c) { return c == 0 ? "Clear" : c == 1 ? "Mostly clear" : c == 2 ? "Partly cloudy" : c == 3 ? "Cloudy" : c < 50 ? "Fog" : c < 60 ? "Drizzle" : c < 70 ? "Rain" : c < 80 ? "Snow" : c < 83 ? "Showers" : c < 90 ? "Snow showers" : "Thunderstorm"; }
    static FrameworkElement Drawn(int c, bool day, double size)
    {
        var v = new Canvas { Width = 24, Height = 24 }; string kind = Sky(c); Action<string, string, double> path = (d, fill, line) => v.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(d), Fill = line > 0 ? null : Look.C(fill), Stroke = line > 0 ? Look.C(fill) : null, StrokeThickness = line, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        bool clear = c <= 1, some = c == 2; double sx = some ? 8 : 12, sy = some ? 8 : 12, r = some ? 3.6 : 5;
        if ((clear || some) && day) { v.Children.Add(new System.Windows.Shapes.Path { Data = new EllipseGeometry(new Point(sx, sy), r, r), Fill = Look.C("#FFC53D") }); for (int i = 0; i < 8; i++) v.Children.Add(new Line { X1 = sx, X2 = sx, Y1 = sy - r - 2, Y2 = sy - r - (some ? 3.4 : 4.4), Stroke = Look.C("#FFC53D"), StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = new RotateTransform(i * 45, sx, sy) }); }
        else if (clear || some) path(some ? "M10,3 A5.5,5.5 0 1 0 14,11 A5,5 0 0 1 10,3 Z" : "M13,3 A9,9 0 1 0 21,15 A7.5,7.5 0 0 1 13,3 Z", "#D9DEEF", 0);
        if (!clear) { double up = c == 3 || some ? 0 : -3; path(Cloud(up), Look.Dark ? "#E6EAF2" : "#8E9BB0", 0); }
        if (kind == "Fog") path("M5,18.5 H19 M7,21.5 H17", "#9AA6B8", 1.6); else if (kind == "Drizzle" || kind == "Rain" || kind == "Showers") path("M8.5,18.5 L7.5,21.5 M12.5,18.5 L11.5,21.5 M16.5,18.5 L15.5,21.5", "#4DA3FF", 1.7); else if (kind.StartsWith("Snow")) path("M8,19 V19.1 M12,21 V21.1 M16,19 V19.1", Look.Dark ? "#FFFFFF" : "#5AA9FF", 2.4); else if (c >= 90) path("M13,15 L9.5,19.5 H12 L11,23 L15,18 H12.5 Z", "#FFC53D", 0);
        return new Viewbox { Child = v, Width = size, Height = size };
    }
    static string Cloud(double up) { return string.Format(CultureInfo.InvariantCulture, "M7,{0} H17.5 A4,4 0 0 0 18,{1} A6,6 0 0 0 6.6,{2} A4.4,4.4 0 0 0 7,{0} Z", 20 + up, 12 + up, 11.3 + up); }
    static FrameworkElement Weather(bool wide)
    {
        var host = new Border { Padding = new Thickness(16, 12, 14, 12), MinHeight = 76 }; Action show = null; Action<string> ask = null; Action<string> say = t => { var m = Look.T(t, 12.5, Look.Dim); m.TextWrapping = TextWrapping.Wrap; host.Child = m; };
        ask = wrong =>
        {
            var s = new StackPanel(); s.Children.Add(Title("Weather")); var t = Pop.Input(13, "City"); var hint = Look.T(wide ? "Type your city and press Enter" : "Type your city", 13, Look.Dim); hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0); t.TextChanged += (o, e) => hint.Visibility = t.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            var g = new Grid(); g.Children.Add(hint); g.Children.Add(t); s.Children.Add(Look.ChipBox(9, g, new Thickness(8, 5, 8, 6))); if (wrong != "") { var w = Look.T(wrong, 11.5, Look.Dim); w.Margin = new Thickness(3, 6, 0, 0); s.Children.Add(w); } host.Child = s;
            t.KeyDown += async (o, e) => { string city = t.Text.Trim(); if (e.Key != Key.Enter || city == "") return; e.Handled = true; say("Looking for " + city + "\u2026"); try { string p = await Find(city); if (p == null) { ask("No place called \"" + city + "\""); return; } Opt.Put("weather place", p); show(); } catch (Exception x) { if (!(x is WebException)) Shell.Log(x); ask("No connection. Try again in a moment"); } };
        };
        show = async () =>
        {
            string place = Opt.Text("weather place", ""); if (place.Split('|').Length != 4) { if (host.Child == null) ask(""); return; } if (host.Child == null) say("Asking for the weather\u2026");
            try
            {
                var f = await Forecast(place); var c = f.GetNamedObject("current"); var d = f.GetNamedObject("daily"); int code = (int)c.GetNamedNumber("weather_code"); Func<string, int, string> deg = (k, i) => Math.Round(d.GetNamedArray(k).GetNumberAt((uint)i)) + "\u00B0";
                var s = new StackPanel(); var top = new DockPanel(); var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(right, wide ? Dock.Right : Dock.Bottom); var pic = Drawn(code, c.GetNamedNumber("is_day") > 0, 34); var side = wide ? HorizontalAlignment.Right : HorizontalAlignment.Left; pic.HorizontalAlignment = side; right.Children.Add(pic); var says = Look.T(Sky(code), 12, Look.Fg, true); var range = Look.T("H " + deg("temperature_2m_max", 0) + "  L " + deg("temperature_2m_min", 0), 12, Look.Dim); says.HorizontalAlignment = range.HorizontalAlignment = side; right.Children.Add(says); right.Children.Add(range); top.Children.Add(right);
                var left = new StackPanel(); var name = Look.B(Look.T(place.Split('|')[0], 13.5, Look.Fg, true), () => ask(""), "Change city"); name.ToolTip = "Change city"; name.Padding = new Thickness(4, 1, 6, 2); name.Margin = new Thickness(-4, 0, 0, 0); name.HorizontalAlignment = HorizontalAlignment.Left; left.Children.Add(name); var now = Look.T(Math.Round(c.GetNamedNumber("temperature_2m")) + "\u00B0", 40, Look.Fg); now.FontWeight = FontWeights.Light; var unit = Look.B(now, () => { Opt.Put("weather place", place.Remove(place.Length - 1) + (place.EndsWith("F") ? "C" : "F")); show(); }, "Switch between Celsius and Fahrenheit"); unit.ToolTip = place.EndsWith("F") ? "Fahrenheit. Click for Celsius" : "Celsius. Click for Fahrenheit"; unit.Padding = new Thickness(4, 0, 6, 2); unit.Margin = new Thickness(-5, -4, 0, 0); unit.HorizontalAlignment = HorizontalAlignment.Left; left.Children.Add(unit); top.Children.Add(left); s.Children.Add(top); if (!wide) { s.ToolTip = "Weather by Open-Meteo"; host.Child = s; return; }
                var days = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(-8, 8, -8, 0) };
                for (int i = 1; i < 6; i++) { var x = new StackPanel(); Action<FrameworkElement> put = e => { e.HorizontalAlignment = HorizontalAlignment.Center; x.Children.Add(e); }; put(Look.T(DateTime.ParseExact(d.GetNamedArray("time").GetStringAt((uint)i), "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("ddd"), 11, Look.Dim, true)); var p = Drawn((int)d.GetNamedArray("weather_code").GetNumberAt((uint)i), true, 22); p.Margin = new Thickness(0, 3, 0, 3); put(p); put(Look.T(deg("temperature_2m_max", i), 12, Look.Fg, true)); put(Look.T(deg("temperature_2m_min", i), 11.5, Look.Dim)); days.Children.Add(x); }
                s.Children.Add(days); var from = Look.T("Open-Meteo", 9.5, Look.Dim); from.HorizontalAlignment = HorizontalAlignment.Right; from.Opacity = .7; from.Margin = new Thickness(0, 4, 0, -5); s.Children.Add(from); host.Child = s; Later(changed);
            }
            catch (Exception x) { if (!(x is WebException)) Shell.Log(x); say("No weather right now. It tries again by itself."); }
        };
        Every(host, 60, () => { if (!host.IsKeyboardFocusWithin) show(); }); return host;
    }
}
