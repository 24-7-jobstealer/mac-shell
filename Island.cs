using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// The faint red part at the bottom of the screen while the island is dragged: let go there and it is closed. A dock that stays turns into it, else it comes out of the edge like a hidden dock.
class DropZone : Overlay
{
    public readonly Rect On; public readonly bool Dock; readonly Rect spot; readonly Grid all; readonly Border glow, ring, sign; readonly TextBlock says; readonly RadialGradientBrush light; readonly ScaleTransform grow = new ScaleTransform(1, 1); bool over;
    const double Room = 16; static readonly Color Red = Color.FromRgb(255, 59, 48); // Room: around it, for growing a little
    // where it lies: in the middle, as big and as high up as the dock
    public static Rect Place(Rect s, double w, double h, double below) { w = Math.Min(w, s.Width - 40); return new Rect(s.X + (s.Width - w) / 2, s.Bottom - below - h, w, h); }
    // how strongly it answers to the island: 1 on it, less and less up to 280 above or beside it
    public static double Pull(Point m, Rect r) { double x = Math.Max(0, Math.Max(r.Left - m.X, m.X - r.Right)), y = Math.Max(0, Math.Max(r.Top - m.Y, m.Y - r.Bottom)), t = Math.Max(0, 1 - Math.Sqrt(x * x + y * y) / 280); return t * t; }
    static Brush Down(params string[] c) { var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) }; for (int i = 0; i < c.Length; i++) b.GradientStops.Add(new GradientStop(((SolidColorBrush)Look.C(c[i])).Color, i / (c.Length - 1.0))); b.Freeze(); return b; }
    public DropZone(Rect s, Rect at, bool dock) : base(new Grid(), at.X - Room, at.Y - Room, at.Width + 2 * Room, s.Bottom - at.Y + Room, "Close Dynamic Island")
    {
        On = s; Dock = dock; spot = at; var round = new CornerRadius(24 * Dock2.K); var both = new TransformGroup(); both.Children.Add(grow); both.Children.Add(Slide);
        all = new Grid { Width = at.Width, Height = at.Height, Margin = new Thickness(Room, Room, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, RenderTransformOrigin = new Point(.5, .5), RenderTransform = both }; ((Grid)Content).Children.Add(all);
        if (Glass.Mode != 0) { Back b = Back.Screen(new Rect(at.X - 30, at.Y - 30, at.Width + 60, s.Bottom - at.Y + 30)) ?? Look.Clear; all.Children.Add(new Glass { Radius = 24 * Dock2.K, Behind = () => b, At = z => at.TopLeft, Tint = Red, TintA = 0, Quiet = false, Follow = true, Whole = true }); } // clear: tinted, its rim and its open middle come out in two different reds
        all.Children.Add(new Border { CornerRadius = round, Background = Glass.Mode == 0 && Hdr.At(new Point((at.X + at.Width / 2) * Shell.Scale, (at.Y + at.Height / 2) * Shell.Scale)) ? Down("#08FF3B30", "#14FF3B30") : Down("#1CFF3B30", "#40FF3B30"), /* nothing solid under it then, and HDR shows see-through red far stronger */ BorderBrush = Down("#80FFC9C5", "#30FF6961", "#78FF6961"), BorderThickness = new Thickness(1) });
        light = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, RadiusX = 240, RadiusY = 110 }; light.GradientStops.Add(new GradientStop(Color.FromArgb(200, 255, 69, 58), 0)); light.GradientStops.Add(new GradientStop(Color.FromArgb(110, 255, 59, 48), .45)); light.GradientStops.Add(new GradientStop(Color.FromArgb(52, 255, 59, 48), 1));
        glow = new Border { CornerRadius = round, Background = light, BorderBrush = Down("#C0FFE0DD", "#60FF8A80", "#C0FF8A80"), BorderThickness = new Thickness(1), Opacity = 0 }; all.Children.Add(glow);
        var x = Look.Glyph("\uE711", 10); x.Foreground = Brushes.White; ring = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = Look.C("#38FFFFFF"), BorderBrush = Down("#A0FFFFFF", "#30FFFFFF"), BorderThickness = new Thickness(1), Child = x };
        says = Look.T("Drop here to close", 13, Brushes.White, true); says.VerticalAlignment = VerticalAlignment.Center; says.Margin = new Thickness(9, 0, 0, 1); double k = Math.Max(.7, Math.Min(1.3, Dock2.K));
        var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(ring); row.Children.Add(says);
        sign = new Border { Child = row, CornerRadius = new CornerRadius(18), Padding = new Thickness(5, 5, 16, 5), Background = Down("#A8641A16", "#A83C0C0A"), BorderBrush = Down("#70FFD5D2", "#18FFD5D2"), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, LayoutTransform = new ScaleTransform(k, k), Opacity = Rest }; all.Children.Add(sign); // on its own dark ground: what lies behind clear glass may be text too
        Show(); N.SetWindowLong(H, -20, N.GetWindowLong(H, -20) | 0x20); if (dock) { Shell.DockGives(true); all.BeginAnimation(OpacityProperty, Over(0, 1, .25)); } else Slide.BeginAnimation(TranslateTransform.YProperty, Over(Height, 0, .5)); // 0x20: the mouse goes through
    }
    const double Rest = .6; static DoubleAnimation Over(double? from, double to, double s) { return new DoubleAnimation { From = from, To = to, Duration = TimeSpan.FromSeconds(s), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }; }
    // the light in it follows the island
    public void Near(Point m, bool on)
    {
        double t = Pull(m, new Rect(spot.X, spot.Y, spot.Width, On.Bottom - spot.Y)); if (t != glow.Opacity) { glow.Opacity = t; sign.Opacity = Rest + (1 - Rest) * t; }
        if (t > 0) light.Center = light.GradientOrigin = new Point(Math.Max(0, Math.Min(spot.Width, m.X - spot.X)), Math.Max(0, Math.Min(spot.Height, m.Y - spot.Y)));
        if (on == over) return; over = on; says.Text = on ? "Let go to close" : "Drop here to close"; ring.Background = Look.C(on ? "#FFFF453A" : "#38FFFFFF");
        var a = new DoubleAnimation(on ? 1.022 : 1, TimeSpan.FromSeconds(.3)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .8 } }; grow.BeginAnimation(ScaleTransform.ScaleXProperty, a); a = a.Clone(); if (on) a.To = 1.06; grow.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }
    public void End() { if (Dock) Shell.DockGives(false); var a = Over(null, Dock ? 0 : Height, .3); a.Completed += (s, e) => Close(); if (Dock) all.BeginAnimation(OpacityProperty, a); else Slide.BeginAnimation(TranslateTransform.YProperty, a); }
}

// The Dynamic Island: a black pill with what is playing. It opens under the mouse, can be dragged anywhere, and at an edge of the screen it is only an arrow.
class Island
{
    public static Island Me; public readonly Overlay Win;
    const double W = 640, H = 360, Small = 132, Pill = 34, Wide = 340, Snap = 4; // W, H: the window, with room for the island to grow to every side, so it does not have to move while that happens

    public static void Listen()
    {
        if (!Opt.Get("island", true)) { if (Me != null) { var m = Me; Me = null; m.End(); } return; }
        if (Me == null) Me = new Island(); else if (Me.Here) Me.Settle();
    }
    public static bool On(Rect screen) { return Me != null && Me.screen == screen; }

    // ---- where it may be
    // the screen without the menu bar and the dock, as far as they are there all the time
    static Rect Area(Rect s) { double t = Shell.HideBar ? 0 : Bar.Height, b = s.X == 0 && s.Y == 0 && !Taskbar.UserHides ? Dock2.Strip : 0; return new Rect(s.X, s.Y + t, s.Width, Math.Max(100, s.Height - t - b)); }
    // the edge a pill of this size touches with its middle at c, "" for none. In a corner the one it is pushed into further
    public static string Edge(Point c, Size z, Rect a)
    {
        var l = new[] { new { e = "t", d = c.Y - z.Height / 2 - a.Top }, new { e = "b", d = a.Bottom - c.Y - z.Height / 2 }, new { e = "l", d = c.X - z.Width / 2 - a.Left }, new { e = "r", d = a.Right - c.X - z.Width / 2 } }; var n = l.OrderBy(x => x.d).First(); return n.d <= Snap ? n.e : "";
    }
    // moves r so that it is inside a, `gap` away from its edges
    public static Rect Inside(Rect r, Rect a, double gap) { return new Rect(Math.Max(a.Left + gap, Math.Min(a.Right - gap - r.Width, r.X)), Math.Max(a.Top + gap, Math.Min(a.Bottom - gap - r.Height, r.Y)), r.Width, r.Height); }
    // the same in the menu bar, whose edges are the menus and the icons: "L" and "R" next to them, "t" pushed against the top of the screen, "B" just in the bar
    public static string Row(double x, double half, double lo, double hi, bool top) { return x - half <= lo + Snap ? "L" : x + half >= hi - Snap ? "R" : top ? "t" : "B"; }
    double lo, hi; bool bar; // the free part of the menu bar
    // "D": held over the red part at the bottom, and gone once it is let go there
    bool Tabbed { get { return edge != "" && edge != "B" && edge != "D"; } } bool Up { get { return bar && "tLRB".Contains(edge) && edge != ""; } }
    static double Between(double v, double lo, double hi) { return Math.Max(lo, Math.Min(hi, v)); }
    // the menus are as wide as the app in front makes them, so the arrow next to them moves along
    public static void Fit() { var m = Me; if (m != null && m.dragging) m.Follow(); /* the dock may just have gone */ if (m == null || !m.Here || m.dragging || !m.Up) return; double l = m.lo, h = m.hi; m.bar = Bar.Free(m.screen, out m.lo, out m.hi); if (Math.Abs(l - m.lo) + Math.Abs(h - m.hi) > .5) m.Go(); }
    public static void Raise() { if (Me != null && Me.Win.IsVisible) N.SetWindowPos(Me.Win.H, (IntPtr)(-1), 0, 0, 0, 0, 0x13); }
    // it lies in the menu bar, so it has to stay above it: whenever Windows or search puts the bar in front it would be covered. Right above the bar and no higher, so it never gets over the lock screen or the window switcher
    public static void Above(IntPtr bar)
    {
        if (Me == null || !Me.Win.IsVisible) return; IntPtr up = N.GetWindow(bar, 3); for (IntPtr h = up; h != IntPtr.Zero; h = N.GetWindow(h, 3)) if (h == Me.Win.H) return;
        N.SetWindowPos(Me.Win.H, up, 0, 0, 0, 0, 0x13);
    }
    // the arrow lies against its edge
    public static Rect Tab(Point c, string e, Rect a, double longer, double thick)
    {
        bool flat = e == "t" || e == "b"; double w = flat ? longer : thick, h = flat ? thick : longer; var r = Inside(new Rect(c.X - w / 2, c.Y - h / 2, w, h), a, 0);
        if (e == "t") r.Y = a.Top; if (e == "b") r.Y = a.Bottom - h; if (e == "l") r.X = a.Left; if (e == "r") r.X = a.Right - w; return r;
    }

    // ---- what it looks like
    readonly Border pill, pic; readonly Grid inside; readonly DockPanel little; readonly StackPanel all; readonly TextBlock arrow, name, note; readonly StackPanel bars; readonly Player player;
    Rect screen; Point at; string edge = "", song; bool open, over; Point middle; // at: the middle of the small pill or of the arrow. middle: of the window
    readonly double[] x = new double[8], v = new double[8], goal = new double[8]; bool moving; TimeSpan last; // x, y, width, height and the four corners, each on a spring
    readonly DispatcherTimer watch, beat; DateTime came, left, told; Brush tint = Brushes.White, tinted;

    Island()
    {
        inside = new Grid(); player = new Player(inside, 62, true, true); player.Pic.Cursor = Cursors.Hand; player.Pic.ToolTip = "Show on the whole screen";
        pic = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), Margin = new Thickness(7, 0, 0, 0), Background = Look.C("#30FFFFFF") }; note = Look.Glyph("\uE8D6", 11); note.Foreground = Look.C("#B0FFFFFF"); pic.Child = note; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
        bars = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0), Height = 18 }; for (int i = 0; i < 5; i++) bars.Children.Add(new Border { Width = 2.5, Height = 3, CornerRadius = new CornerRadius(1.25), Margin = new Thickness(1, 0, 1, 0), Background = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        name = Look.T("", 12.5, Brushes.White, true); name.VerticalAlignment = VerticalAlignment.Center; name.TextTrimming = TextTrimming.CharacterEllipsis; name.Margin = new Thickness(9, 0, 9, 1); name.Opacity = 0;
        little = new DockPanel { VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(bars, Dock.Right); little.Children.Add(pic); little.Children.Add(bars); little.Children.Add(name);
        all = new StackPanel { Width = Wide, Visibility = Visibility.Hidden, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; var top = player.Whole(); top.Margin = new Thickness(18, 17, 18, 4); all.Children.Add(top); var keys = player.Keys(); keys.Margin = new Thickness(0, 0, 0, 9); all.Children.Add(keys);
        inside.Children.Add(little); inside.Children.Add(all); arrow = Look.Glyph("", 9); arrow.Foreground = Brushes.White; arrow.Opacity = 0; var both = new Grid { ClipToBounds = true }; both.Children.Add(inside); both.Children.Add(arrow);
        pill = new Border { Background = Brushes.Black, BorderBrush = Look.C("#30FFFFFF"), BorderThickness = new Thickness(1), Child = both, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; var room = new Grid(); room.Children.Add(pill);
        Win = new Overlay(room, 0, 0, W, H, "Dynamic Island");
        watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) }; watch.Tick += (s, e) => Watch(); beat = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(60) }; beat.Tick += (s, e) => Beat(); player.Changed = on => Told(on);
        pill.MouseEnter += (s, e) => { over = true; came = DateTime.UtcNow; if (Tabbed) Go(); watch.Start(); };
        pill.MouseLeftButtonDown += Press; pill.MouseMove += Drag; pill.MouseLeftButtonUp += (s, e) => pill.ReleaseMouseCapture(); pill.LostMouseCapture += Drop;
        Win.IsVisibleChanged += (s, e) => { if (!Win.IsVisible && Here) { open = false; Go(); } if (Win.IsVisible && born) Grow(); Pulse(); };
        pill.Opacity = 0; screen = Shell.Screens().First(s => s.X == 0 && s.Y == 0); Win.Show(); Win.Hide(); // once on the screen, or its timers never start
    }
    void End() { Lift(); watch.Stop(); beat.Stop(); if (moving) CompositionTarget.Rendering -= Frame; moving = false; Win.Close(); }

    // ---- there while music plays
    public bool Here { get; private set; } DateTime heard; bool sent; // sent: just dropped on the red part. heard: when it last played
    // music started: out of the top of the main screen, in the middle of the bar, with the title
    void Spawn()
    {
        Here = true; screen = Shell.Screens().First(s => s.X == 0 && s.Y == 0); edge = Shell.HideBar ? "" : "B"; at = new Point(screen.X + screen.Width / 2, screen.Y + (Shell.HideBar ? 10 + Pill / 2 : Bar.Height / 2)); open = false; born = true; pill.BeginAnimation(UIElement.OpacityProperty, null); pill.Opacity = 1; Settle(); if (Win.IsVisible) Grow(); // else Shell.Tick shows it, if nothing there is fullscreen
    }
    // pauses the music too. It is back with the next play
    async void Close() { sent = true; await player.Close(); sent = false; }
    bool born; void Grow() { born = false; Shrunk().CopyTo(x, 0); Array.Clear(v, 0, 8); Go(); }
    double[] Shrunk() { return new[] { at.X - 12, at.Y - 4, 24, 8, 4, 4, 4, 4.0 }; }
    void Vanish()
    {
        Here = false; Shrunk().CopyTo(goal, 0); Spin(); Pulse(); var a = new DoubleAnimation(0, TimeSpan.FromSeconds(.22)); a.Completed += (s, e) => { if (!Here && Me == this) Win.Hide(); }; pill.BeginAnimation(UIElement.OpacityProperty, a);
    }
    // a screen, the bar or the dock may have changed
    void Settle()
    {
        var there = Shell.Screens().ToList(); int i = there.FindIndex(s => s.Contains(at)); if (i < 0) { i = Math.Max(0, there.FindIndex(s => s.X == 0 && s.Y == 0)); edge = ""; } screen = there[i]; bar = Bar.Free(screen, out lo, out hi); if (!bar && !Shell.HideBar) Win.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, (Action)(() => { if (Me == this && Bar.Free(screen, out lo, out hi)) Settle(); })); // a new bar has no sizes yet
        if (Shell.HideBar && "LRB".Contains(edge) && edge != "") edge = "t";
        if (Up) at = new Point(Between(at.X, lo + Small / 2, Math.Max(lo + Small / 2, hi - Small / 2)), screen.Y + Bar.Height / 2);
        if (edge == "") { var r = Inside(new Rect(at.X - Small / 2, at.Y - Pill / 2, Small, Pill), Area(screen), Snap + 2); at = new Point(r.X + r.Width / 2, r.Y + Pill / 2); } Go(); Move(); // Windows moves windows by itself when a monitor goes to sleep
    }

    // ---- shapes
    bool Peek { get { return DateTime.UtcNow < told; } }
    Rect Want()
    {
        var a = Area(screen); if (edge == "D") return new Rect(at.X - Pill / 2, at.Y - Pill / 2, Pill, Pill);
        if (Up && Tabbed) { double w = over ? 54 : 46; return new Rect(edge == "L" ? lo + 2 : edge == "R" ? hi - 2 - w : Between(at.X - w / 2, lo + 2, Math.Max(lo + 2, hi - 2 - w)), screen.Y, w, Bar.Height); }
        if (Up) { double w = open ? Wide : Peek ? 300 : Small, l = open ? screen.Left + 6 : lo + 2, r = open ? screen.Right - 6 : hi - 2; if (open) all.Measure(new Size(Wide, double.PositiveInfinity)); return new Rect(Between(at.X - w / 2, l, Math.Max(l, r - w)), screen.Y + 2, w, open ? Math.Round(all.DesiredSize.Height) + 2 : Bar.Height - 4); }
        if (Tabbed) return Tab(at, edge, a, over ? 58 : 48, over ? 20 : 16);
        if (!open) { double w = Peek ? 300 : Small; return Inside(new Rect(at.X - w / 2, at.Y - Pill / 2, w, Pill), a, dragging ? 0 : Snap); }
        all.Measure(new Size(Wide, double.PositiveInfinity)); return Inside(new Rect(at.X - Wide / 2, at.Y - Pill / 2, Wide, Math.Round(all.DesiredSize.Height) + 2), a, Snap + 2);
    }
    // heads for the shape that fits what it is now
    void Go()
    {
        if (!Here) return;
        var r = Want(); bool hung = edge == "t" || Up && Tabbed; double c = Tabbed ? 9 : open ? 26 : r.Height / 2; pic.Width = pic.Height = Up ? Math.Min(22, Bar.Height - 11) : 22; var g = new[] { r.X, r.Y, r.Width, r.Height, hung || edge == "l" ? 0 : c, hung || edge == "r" ? 0 : c, edge == "b" || edge == "r" ? 0 : c, edge == "b" || edge == "l" ? 0 : c }; g.CopyTo(goal, 0);
        if (!new Rect(middle.X - W / 2, middle.Y - H / 2, W, H).Contains(r)) { middle = new Point(Math.Round(at.X), Math.Round(at.Y)); Move(); }
        bool tab = Tabbed; Fade(arrow, tab); if (tab) arrow.Text = edge == "t" ? "\uE70D" : edge == "b" ? "\uE70E" : edge == "l" || edge == "L" ? "\uE76C" : "\uE76B";
        Fade(inside, !tab); Fade(all, open); Fade(little, !open); Fade(name, Peek); AutomationProperties.SetName(Win, tab ? "Dynamic Island, at the edge" : open ? "Dynamic Island, open" : "Dynamic Island"); Pulse();
        Draw(); Spin();
    }
    void Spin()
    {
        if (!moving) { moving = true; last = TimeSpan.Zero; CompositionTarget.Rendering += Frame; }
    }
    void Move() { if (Win.H == IntPtr.Zero) { Win.Left = middle.X - W / 2; Win.Top = middle.Y - H / 2; } else N.SetWindowPos(Win.H, IntPtr.Zero, (int)Math.Round((middle.X - W / 2) * Shell.Scale), (int)Math.Round((middle.Y - H / 2) * Shell.Scale), 0, 0, 0x15); } // in one go, not first sideways and then down
    // a hidden part costs nothing, and the player in it stops looking
    static void Fade(FrameworkElement e, bool show)
    {
        if (Equals(e.Tag, show)) return; e.Tag = show; if (show) e.Visibility = Visibility.Visible; e.IsHitTestVisible = show;
        var a = new DoubleAnimation(show ? 1 : 0, TimeSpan.FromSeconds(show ? .22 : .1)) { BeginTime = TimeSpan.FromSeconds(show ? .08 : 0) }; if (!show) a.Completed += (s, q) => { if (Equals(e.Tag, false)) e.Visibility = Visibility.Hidden; }; e.BeginAnimation(UIElement.OpacityProperty, a);
    }
    // one step of a spring that swings over a little
    public static void Spring(ref double x, ref double v, double goal, double dt) { for (double t = 0; t < dt - 1e-9; t += .002) { double d = Math.Min(.002, dt - t); v += ((goal - x) * 420 - v * 33) * d; x += v * d; } }
    void Frame(object o, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime; if (now == last) return; double dt = last == TimeSpan.Zero ? .007 : Math.Min(.05, (now - last).TotalSeconds); last = now; bool still = true; if (dragging) Follow(); // while frames are drawn, WPF hands out mouse moves up to a third of a second late
        for (int i = 0; i < 8; i++) { Spring(ref x[i], ref v[i], goal[i], dt); if (Math.Abs(goal[i] - x[i]) > .1 || Math.Abs(v[i]) > 2) still = false; }
        if (still) { goal.CopyTo(x, 0); Array.Clear(v, 0, 8); CompositionTarget.Rendering -= Frame; moving = false; } Draw();
    }
    void Draw()
    {
        double w = Math.Max(8, x[2]), h = Math.Max(8, x[3]), r = Math.Min(w, h) / 2; Func<int, double> c = i => Math.Max(0, Math.Min(r, x[i])); pill.Width = w; pill.Height = h; pill.CornerRadius = new CornerRadius(c(4), c(5), c(6), c(7)); pill.Margin = new Thickness(x[0] - middle.X + W / 2, x[1] - middle.Y + H / 2, 0, 0);
    }

    // ---- under the mouse
    void Watch()
    {
        var now = DateTime.UtcNow; var held = Mouse.Captured as DependencyObject; if (pill.IsMouseOver || held != null && pill.IsAncestorOf(held)) { over = true; left = now; } else over = false;
        if (dragging) return;
        if (over && !open && !Tabbed && now > came.AddSeconds(.14)) { open = true; told = now; Go(); }
        if (!over && now > left.AddSeconds(Tabbed ? .05 : .28)) { watch.Stop(); open = false; Go(); }
    }
    bool dragging, pressed, cover; Point grab, from;
    static Point Cursor() { POINT p; N.GetCursorPos(out p); return new Point(p.X / Shell.Scale, p.Y / Shell.Scale); }
    void Press(object o, MouseButtonEventArgs e) { from = Cursor(); grab = new Point(from.X - at.X, from.Y - at.Y); cover = open && player.Pic.IsMouseOver; pressed = pill.CaptureMouse(); dragging = false; e.Handled = true; }
    void Drag(object o, MouseEventArgs e)
    {
        if (!pressed) return; Point m = Cursor(); if (!dragging) { if ((m - from).Length < 5) return; dragging = true; open = false; told = DateTime.UtcNow; grab.X = Math.Max(-Small / 2 + 8, Math.Min(Small / 2 - 8, grab.X)); grab.Y = Math.Max(-Pill / 2 + 4, Math.Min(Pill / 2 - 4, grab.Y)); if (Tabbed) grab = new Point(); Go(); }
        if (!moving) Follow();
    }
    void Follow()
    {
        Point m = Cursor(); var there = Shell.Screens().Where(s => s.Contains(m)).ToList(); if (there.Count > 0) screen = there[0];
        var a = Area(screen); var c = new Point(m.X - grab.X, m.Y - grab.Y); string was = edge; var old = Want(); at = c; bar = Bar.Free(screen, out lo, out hi);
        bool stands; var spot = Shell.Floor(screen, out stands); if (zone == null || zone.On != screen || zone.Dock != stands) Lay(); bool on = new Rect(spot.X, spot.Y, spot.Width, screen.Bottom - spot.Y).Contains(m); if (zone != null) zone.Near(m, on);
        if (on) { edge = "D"; at = m; }
        else if (bar && m.Y < screen.Y + Bar.Height) { edge = Row(c.X, Small / 2, lo, hi, m.Y < screen.Y + 2); at.Y = screen.Y + Bar.Height / 2; }
        else { if (bar) a = new Rect(a.X, a.Y - 999, a.Width, a.Height + 999); edge = Edge(c, new Size(Small, Pill), a); a = Area(screen); }
        if (Tabbed && !Up) { var t = Tab(c, edge, a, 48, 16); at = new Point(t.X + t.Width / 2, t.Y + t.Height / 2); }
        // as long as it stays the same thing, the window goes with the mouse and nothing in it changes; else it swings into the other shape
        if (was == edge) { var n = Want(); double dx = n.X - old.X, dy = n.Y - old.Y; x[0] += dx; x[1] += dy; goal[0] += dx; goal[1] += dy; middle.Offset(dx, dy); if (dx != 0 || dy != 0) Move(); }
        else { Go(); if (was == "D" || edge == "D") pill.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(edge == "D" ? .55 : 1, TimeSpan.FromSeconds(.15))); }
    }
    DropZone zone; bool laying;
    // later, not while a picture is being drawn: making a window draws one itself, which would come back here and make the next
    void Lay()
    {
        if (laying) return; laying = true;
        Win.Dispatcher.BeginInvoke((Action)(() => { try { Lift(); if (dragging) { bool stands; var spot = Shell.Floor(screen, out stands); zone = new DropZone(screen, spot, stands); Raise(); } } finally { laying = false; } if (!dragging) Lift(); }));
    }
    void Lift() { if (zone != null) zone.End(); zone = null; }
    public static bool Held { get { return Me != null && Me.dragging; } }
    void Drop(object o, MouseEventArgs e)
    {
        if (!pressed) return; pressed = false; Lift(); if (dragging && edge == "D") { dragging = false; watch.Stop(); Vanish(); Close(); return; } if (dragging) { dragging = false; came = left = DateTime.UtcNow; Settle(); }
        else if (cover) { Point c = player.Pic.PointToScreen(new Point()); NowPlaying.Open(screen, player, new Rect(c.X / Shell.Scale, c.Y / Shell.Scale, player.Pic.ActualWidth, player.Pic.ActualHeight)); }
        else if (Tabbed) Out(); else if (!open) { open = true; Go(); } watch.Start();
    }
    // the arrow was clicked: back onto the screen, next to where it was
    void Out()
    {
        if (Up && edge != "t") { double past = 58 + Small / 2; at.X = edge == "L" ? lo + past : hi - past; edge = "B"; over = false; came = DateTime.UtcNow.AddSeconds(.4); Settle(); return; } // the way the arrow points, along the bar
        var a = Area(screen); double gap = 10, w = Small / 2 + gap, h = Pill / 2 + gap; if (edge == "t") at.Y = a.Top + h; if (edge == "b") at.Y = a.Bottom - h; if (edge == "l") at.X = a.Left + w; if (edge == "r") at.X = a.Right - w; edge = ""; over = false; came = DateTime.UtcNow.AddSeconds(.4); Settle();
    }

    // ---- the music
    void Told(bool on)
    {
        var now = DateTime.UtcNow; if (player.Playing) heard = now; if (Here && !over && !pressed && now > heard.AddSeconds(on && player.Song == song ? 30 : 5)) { Vanish(); return; } // a pause may be short, and between two songs a browser has none for a moment. Another app's paused song is no reason to stay
        if (!on) { player.Bar.Visibility = Visibility.Collapsed; if (!Here) song = null; return; } if (!Here && (sent || !player.Playing)) return; string s = player.Song, was = song; song = s; bool fresh = !Here;
        pic.Background = player.Art ?? Look.C("#30FFFFFF"); note.Visibility = player.Art == null ? Visibility.Visible : Visibility.Hidden; if (player.Art != tinted) { tinted = player.Art; tint = Tint(player.Art as ImageBrush); foreach (Border b in bars.Children) b.Background = tint; }
        if (s != was || fresh) { name.Text = s.Split('\n')[0]; Video.Find(name.Text); /* now its tab is in front, later perhaps not */ if (fresh || !Tabbed && !open && !pressed) { told = DateTime.UtcNow.AddSeconds(3); var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.05) }; t.Tick += (o, e) => { t.Stop(); if (Me == this && Here) Go(); }; t.Start(); } if (fresh) Spawn(); else if (!pressed) Go(); } // the title shows for three seconds
        else if (open && Math.Abs(Want().Height - goal[3]) > 1) Go(); Pulse();
    }
    // the colour of the cover, light enough for black
    static Brush Tint(ImageBrush b)
    {
        if (b == null) return Brushes.White; var s = (BitmapSource)b.ImageSource; var one = new FormatConvertedBitmap(new TransformedBitmap(s, new ScaleTransform(8.0 / s.PixelWidth, 8.0 / s.PixelHeight)), PixelFormats.Bgra32, null, 0); var p = new byte[one.PixelWidth * one.PixelHeight * 4]; one.CopyPixels(p, one.PixelWidth * 4, 0);
        double[] c = { 0, 0, 0 }; for (int i = 0; i < p.Length; i++) if (i % 4 < 3) c[i % 4] += p[i]; double n = p.Length / 4, up = 235 / Math.Max(1, c.Max() / n); Func<int, byte> z = i => (byte)Math.Min(255, 60 + c[i] / n * up * .8); var r = new SolidColorBrush(Color.FromRgb(z(2), z(1), z(0))); r.Freeze(); return r;
    }
    void Pulse() { bool go = Here && Win.IsVisible && player.Playing && !Tabbed && !open; if (go == beat.IsEnabled) return; if (go) beat.Start(); else { beat.Stop(); foreach (Border b in bars.Children) Rise(b, 3); } }
    // glides there, quicker up than down, as the lights on a hi-fi do
    static void Rise(Border b, double to) { var a = new DoubleAnimation(to, TimeSpan.FromSeconds(to > b.ActualHeight ? .08 : .17)); Timeline.SetDesiredFrameRate(a, 60); b.BeginAnimation(FrameworkElement.HeightProperty, a); }
    double loudest = .05; bool asking; static readonly Random dice = new Random();
    async void Beat()
    {
        if (asking) return; asking = true; try { double p = await Task.Run(() => { try { return (double)Player.Peak(); } catch (Exception) { return 0; } }); loudest = Math.Max(.02, Math.Max(p, loudest * .995)); // against the loudest of late, so quiet music dances too
            if (beat.IsEnabled) foreach (Border b in bars.Children) Rise(b, 3 + 14 * p / loudest * (.2 + .8 * dice.NextDouble())); }
        finally { asking = false; }
    }
}
