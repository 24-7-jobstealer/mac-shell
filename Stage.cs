using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Brushes = System.Windows.Media.Brushes;
using Point = System.Windows.Point;

// Alt+Tab in the style of Stage Manager: every window of the monitor you are working on, tilted at the left, the chosen one large in the middle.
// Hold Alt and press Tab or the arrows to move, let go to switch. A click switches too, Esc stays where you were.
static class Stage
{
    public class Card { public Win W; public Border Face; public ScaleTransform Size; public FrameworkElement Box, Cell; public bool Fresh; } // Box: the tilted picture, Cell: all of the card, Fresh: photographed just now
    public static bool On, WinKey; // WinKey: a tap of the Windows key opens search
    public static readonly Dictionary<IntPtr, BitmapSource> Pics = new Dictionary<IntPtr, BitmapSource>(); // a minimized window cannot be photographed, so it keeps its last picture
    static List<Card> cards = new List<Card>(); static int sel; static Window win; static IntPtr from;
    static Border big; static ContentControl bigIcon; static TextBlock bigText; static System.Windows.Size room; static FrameworkElement side, name;

    // the windows in the order they were last used. Windows' own stacking does not tell: games like osu! minimize themselves when left, which puts them at the very bottom
    static readonly List<IntPtr> recent = new List<IntPtr>();
    public static void Used(IntPtr h) { if (h == IntPtr.Zero || recent.Count > 0 && recent[0] == h) return; recent.Remove(h); recent.Insert(0, h); if (recent.Count > 100) recent.RemoveAt(100); }
    public static int Age(IntPtr h) { int i = recent.IndexOf(h); return i < 0 ? int.MaxValue : i; }

    public static int Next(int at, int step, int count) { return ((at + step) % count + count) % count; }

    // ---- keys. Windows gives no other way to take over Alt+Tab than to look at keys before it does.
    // On a thread of its own, so a busy moment here never delays typing. In front of admin windows and exclusive fullscreen games Windows' own Alt+Tab stays.
    delegate IntPtr KeyProc(int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int kind, KeyProc f, IntPtr mod, int thread);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    const int Signal = 0xE8; // a key that does not exist: pressed with Alt it reaches us as a hotkey, and Windows lets a hotkey's owner bring windows to the front
    static readonly KeyProc onKey = OnKey; static Thread keys; static volatile bool open, early; static int pending; static Dispatcher ui;

    static IntPtr heard; static bool mine, tapMine; // the window that gets the hotkeys, and whether Windows gave them to us
    public static void Listen(IntPtr h)
    {
        if (h != heard) { heard = h; mine = N.RegisterHotKey(h, 3, 1, Signal) && N.RegisterHotKey(h, 4, 5, Signal); tapMine = N.RegisterHotKey(h, 5, 8, Signal); }
        On = Opt.Get("stage manager", true) && mine; WinKey = Opt.Get("windows key search", true) && tapMine;
        Volume.Listen(); Quick.Listen(); if (!On && !WinKey && !Volume.On && !Quick.On || keys != null) return;
        Hear();
    }
    public static void Hear()
    {
        if (keys != null) return; ui = Dispatcher.CurrentDispatcher;
        keys = new Thread(() => { if (SetWindowsHookEx(13, onKey, GetModuleHandle(null), 0) == IntPtr.Zero) { On = WinKey = false; Shell.Log(new System.ComponentModel.Win32Exception()); return; } System.Windows.Forms.Application.Run(); }) { IsBackground = true, Priority = ThreadPriority.Highest };
        keys.Start();
    }

    static readonly bool[] shut = new bool[256]; static int kept; // held back on the lock screen
    static readonly bool[] down = new bool[256]; static int mineDown; // pressed for a panel, so the app must not hear of the release either
    public static bool Hears { get { return keys != null && keys.IsAlive; } }
    static bool Down(int vk) { return GetAsyncKeyState(vk) < 0; }
    static void Later(Action a) { ui.BeginInvoke(a); }

    static int eaten, typed = Environment.TickCount - 10000; // eaten: the key whose release must not get through either
    // true when the Windows key comes up again with no other key pressed in between
    static bool tap;
    public static bool Tapped(int vk, bool up, bool repeat, bool held)
    {
        bool key = vk == 0x5B || vk == 0x5C, done = key && up && tap;
        if (up) { if (key) tap = false; } else if (!key) tap = false; else if (!repeat) tap = !held;
        return done;
    }

    static IntPtr OnKey(int code, IntPtr w, IntPtr l)
    {
        if (code == 0 && WinL.On && !LockScreen.On && (Marshal.ReadInt32(l) & 255) == 0x4C && (Marshal.ReadInt32(l, 8) & 0x80) == 0 && (Down(0x5B) || Down(0x5C)) && !Down(0x10) && !Down(0x11) && !Down(0x12))
        {
            tap = false; if (!shut[0x4C]) { shut[0x4C] = true; kept++; } N.Keys(0x97); Later(LockScreen.Open); return (IntPtr)1; // a key that does nothing: else the Windows key, let go alone, opens the Start menu
        }
        if (code == 0 && (LockScreen.On || kept > 0))
        {
            int k = Marshal.ReadInt32(l) & 255; if ((Marshal.ReadInt32(l, 8) & 0x80) != 0) { if (shut[k]) { shut[k] = false; kept--; return (IntPtr)1; } }
            else if (LockScreen.On && LockScreen.Blocks(k, Down(0x11), Down(0x12))) { if (!shut[k]) { shut[k] = true; kept++; } return (IntPtr)1; }
            if (LockScreen.On && (k < 0xAD || k > 0xAF)) return CallNextHookEx(IntPtr.Zero, code, w, l);
        }
        if (code == 0 && (Pop.Quiet || mineDown != 0)) // a panel over a fullscreen app gets the keys, the app does not
        {
            int k = Marshal.ReadInt32(l), scan = Marshal.ReadInt32(l, 4); bool shift = Down(0x10), ctrl = Down(0x11), alt = Down(0x12);
            if ((Marshal.ReadInt32(l, 8) & 0x80) != 0) { if (k < 256 && down[k]) { down[k] = false; mineDown--; return (IntPtr)1; } }
            else if (Pop.Quiet && k < 256 && Pop.Takes(k, ctrl, alt, Down(0x5B) || Down(0x5C))) { if (!down[k]) { down[k] = true; mineDown++; } tap = false; Later(() => Pop.Typed(k, scan, shift, ctrl, alt)); return (IntPtr)1; }
        }
        if (code == 0 && (Quick.On || Quick.Open))
        {
            int k = Marshal.ReadInt32(l); bool up = (Marshal.ReadInt32(l, 8) & 0x80) != 0;
            if (k == 0x20 || k == 0x1B) // Space opens and closes the preview, Esc closes it
            {
                if (up) { if (eaten == k) { eaten = 0; return (IntPtr)1; } }
                else if (eaten == k) return (IntPtr)1; // held down
                else if (Quick.Open || k == 0x20 && Environment.TickCount - typed > 900 && !Down(0x10) && !Down(0x11) && !Down(0x12) && !Down(0x5B) && Quick.Ready()) { eaten = k; if (Quick.Open) Later(Quick.Close); else Later(Quick.Toggle); return (IntPtr)1; }
            }
            else if (!up) { if (k == 0x0D && Quick.Open) Later(Quick.Close); if (k >= 0x30 && k <= 0x5A || k >= 0x60 && k <= 0x6F || k >= 0xBA) { typed = Environment.TickCount; Quick.Keyed(); } else if (k >= 0x21 && k <= 0x28) Quick.Keyed(); } // a name typed to jump to a file may have spaces in it
        }
        if (code == 0 && Volume.On)
        {
            int k = Marshal.ReadInt32(l); if (k >= 0xAD && k <= 0xAF && !ExclusiveGame()) { if ((Marshal.ReadInt32(l, 8) & 0x80) == 0) Later(() => Volume.Key(k)); return (IntPtr)1; }
        }
        if (code == 0 && WinKey)
        {
            int k = Marshal.ReadInt32(l);
            if (Tapped(k, (Marshal.ReadInt32(l, 8) & 0x80) != 0, Down(k), Down(0x10) || Down(0x11) || Down(0x12)) && !ExclusiveGame()) { N.Keys((byte)k, Signal); return (IntPtr)1; } // the extra key keeps the Start menu shut and reaches us as a hotkey
        }
        if (code == 0 && (On || open))
        {
            int vk = Marshal.ReadInt32(l), flags = Marshal.ReadInt32(l, 8); bool up = (flags & 0x80) != 0, alt = (flags & 0x20) != 0;
            if (open)
            {
                if (up && (vk == 0x12 || vk == 0xA4 || vk == 0xA5)) { open = false; Later(() => { if (win == null) early = true; else Pick(sel); }); }
                else if (vk == 9 || vk >= 0x25 && vk <= 0x28 || vk == 0x1B)
                {
                    if (up) return (IntPtr)1;
                    if (vk == 0x1B) { open = false; Later(Cancel); }
                    else { int step = vk == 9 ? Down(0x10) ? -1 : 1 : vk <= 0x26 ? -1 : 1; Later(() => Move(step)); }
                    return (IntPtr)1;
                }
            }
            else if (vk == 9 && alt && !up && !Down(0x11) && !ExclusiveGame()) { early = false; pending = 0; open = true; N.Keys(Signal); return (IntPtr)1; }
        }
        return CallNextHookEx(IntPtr.Zero, code, w, l);
    }
    static bool ExclusiveGame() { int s; return SHQueryUserNotificationState(out s) == 0 && s == 3; } // nothing can be drawn over it

    // ---- the view
    public static void Open(bool back)
    {
        if (win != null || !open && !early) return; // the second: Esc came first
        Pop.Close(); from = N.GetForegroundWindow();
        POINT p; N.GetCursorPos(out p); string kind = N.Class(from); // the monitor of the front window, or the pointer's when the desktop is in front
        var here = from == IntPtr.Zero || kind == "Progman" || kind == "WorkerW" ? System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)) : System.Windows.Forms.Screen.FromHandle(from);
        Tidy(); var all = Apps.Windows();
        if (all.Any(x => x.H == from)) Used(from);
        var list = all.Where(x => System.Windows.Forms.Screen.FromHandle(x.H).DeviceName == here.DeviceName).OrderBy(x => Age(x.H)).ToList(); if (list.Count == 0) { open = false; return; } // last used first; the ones not used since MacShell started keep Windows' order
        sel = Next(list[0].H == from ? 0 : back ? 0 : -1, (back ? -1 : 1) + pending, list.Count); pending = 0;
        if (early) { early = open = false; Shell.Raise(list[sel].H); return; } // a quick tap goes straight to the last window
        double z = Shell.Scale; var s = new Rect(here.Bounds.X / z, here.Bounds.Y / z, here.Bounds.Width / z, here.Bounds.Height / z);
        rest = p; moved = false; View(list, s);
    }
    static void View(List<Win> list, Rect s)
    {
        // waits off screen for a moment, so a quick tap does not flash
        var v = win = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Background = Brushes.Black, ShowInTaskbar = false, Topmost = true, Title = "Window switcher", Left = -32000, Top = s.Y, Width = s.Width, Height = s.Height, Content = Body(list, s.Width, s.Height) }; bool move = Opt.Get("stage animation", true);
        v.Deactivated += (o, e) => { if (win == v) { win = null; open = false; v.Close(); } }; v.Closing += (o, e) => { if (win == v) win = null; };
        v.PreviewKeyDown += (o, e) => e.Handled = true; v.PreviewKeyUp += (o, e) => e.Handled = true; // Alt alone would open a window menu
        v.Show(); if (move) Clear(v); N.SetForegroundWindow(new WindowInteropHelper(v).Handle); // after Show, which writes the styles itself
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
        var born = DateTime.UtcNow; Card now = cards.FirstOrDefault(c => c.W.H == from);
        t.Tick += (o, e) => { if (win == v && move && now != null && !now.Fresh && DateTime.UtcNow < born.AddSeconds(.23)) { t.Interval = TimeSpan.FromMilliseconds(15); return; } t.Stop(); if (win != v) return; v.Left = s.X; if (move) Enter(v, now); else ((UIElement)v.Content).BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.2, 1, TimeSpan.FromSeconds(.14))); }; t.Start();
        foreach (Card c in cards)
        {
            Card k = c; Shoot(k, () => win == v, () => { if (cards.IndexOf(k) == sel) Center(); });
        }
    }

    static void Move(int step) { if (win == null) { pending += step; return; } Land(); sel = Next(sel, step, cards.Count); N.GetCursorPos(out rest); moved = false; Paint(); }
    // pointing at a card selects it, but only once the mouse really moves: one that lies still, or is bumped, must not take the choice away from the keys
    static POINT rest; static bool moved;
    static void Aim(Card c)
    {
        POINT p; N.GetCursorPos(out p); if (!moved && Math.Abs(p.X - rest.X) + Math.Abs(p.Y - rest.Y) < 8) return;
        moved = true; int i = cards.IndexOf(c); if (i >= 0 && i != sel) { Land(); sel = i; Paint(); }
    }
    static void Pick(int i) { if (win == null || i < 0) return; if (i != sel) { Land(); sel = i; Paint(); } IntPtr h = cards[i].W.H; var v = win; win = null; open = false; Shell.Raise(h); Leave(v, cards[i], true); } // raise first: only the program in front may choose what comes next
    static void Cancel() { var v = win; if (v == null) return; win = null; N.SetForegroundWindow(from); Card c = cards.FirstOrDefault(x => x.W.H == from); Leave(v, c, c != null && cards.IndexOf(c) == sel); }
    public static bool Showing { get { return win != null; } }

    // ---- coming and going: the window you are in shrinks into its card while the next one grows out of its own, and the chosen one grows back to where it stands on the screen
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);
    public static void Clear(Window v)
    {
        IntPtr h = new WindowInteropHelper(v).Handle; SetWindowSubclass(h, keep, (IntPtr)1, IntPtr.Zero); Alpha(v, 0);
    }
    // the layered style lets the whole window fade, but WPF takes it away while it is being set, so this answers before WPF does
    delegate IntPtr Sub(IntPtr h, int m, IntPtr w, IntPtr l, IntPtr id, IntPtr data); static readonly Sub keep = Keep;
    [DllImport("comctl32.dll", EntryPoint = "#410")] static extern bool SetWindowSubclass(IntPtr h, Sub f, IntPtr id, IntPtr data);
    [DllImport("comctl32.dll", EntryPoint = "#412")] static extern bool RemoveWindowSubclass(IntPtr h, Sub f, IntPtr id);
    [DllImport("comctl32.dll", EntryPoint = "#413")] static extern IntPtr DefSubclassProc(IntPtr h, int m, IntPtr w, IntPtr l);
    static IntPtr Keep(IntPtr h, int m, IntPtr w, IntPtr l, IntPtr id, IntPtr data) { if (m == 0x7C && w.ToInt64() == -20) return IntPtr.Zero; if (m == 0x82) RemoveWindowSubclass(h, keep, id); return DefSubclassProc(h, m, w, l); }
    // through: clicks go to what is behind. The styles are looked after every time, because WPF writes its own idea of them now and then
    public static void Alpha(Window v, double a, bool through = false) { IntPtr h = new WindowInteropHelper(v).Handle; int had = N.GetWindowLong(h, -20), want = had | 0x80000 | (through ? 0x20 : 0); if (had != want) N.SetWindowLong(h, -20, want); SetLayeredWindowAttributes(h, 0, (byte)Math.Round(255 * Part(a, 0, 1)), 2); }
    public static double Part(double t, double from, double to) { return Math.Max(0, Math.Min(1, (t - from) / (to - from))); }
    public static double Soft(double t) { return t < .5 ? 4 * t * t * t : 1 - Math.Pow(2 - 2 * t, 3) / 2; }
    const double Quad = .92995; // how much of its box a flat card fills: 1.6 of 2 * 3 * tan(16 degrees)

    // a place on the way: the box of the card, and how far it leans, 0 flat and 1 like the cards at the side
    struct Pose { public Rect Box; public double Lean; }
    static Pose Flat(Rect r) { double w = r.Width / Quad, h = r.Height / Quad; return new Pose { Box = new Rect(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h) }; }
    static Pose Card3(Card c, Visual root) { return new Pose { Box = c.Box.TransformToAncestor(root).TransformBounds(new Rect(c.Box.RenderSize)), Lean = 1 }; }
    public static Rect Place(FrameworkElement e, Visual root) { return e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize)); }
    // the picture of a window in flight
    class Flyer
    {
        public readonly FrameworkElement V; public Pose Now; readonly AxisAngleRotation3D turn; readonly MeshGeometry3D quad; readonly double u, w;
        public Flyer(BitmapSource pic)
        {
            var face = new Border { Width = pic.PixelWidth, Height = pic.PixelHeight, CornerRadius = new CornerRadius(14), Background = new ImageBrush(pic) }; V = Tilt(face, out turn, out quad); V.HorizontalAlignment = HorizontalAlignment.Left; V.VerticalAlignment = VerticalAlignment.Top;
            double wide = pic.PixelWidth / (double)pic.PixelHeight; u = Math.Min(1, 1.6 / wide); w = Math.Min(1, wide / 1.6); // the part of it a card shows
        }
        public void Set(Pose a, Pose b, double t)
        {
            Func<double, double, double> mix = (x, y) => x + (y - x) * t; var r = new Rect(mix(a.Box.X, b.Box.X), mix(a.Box.Y, b.Box.Y), Math.Max(1, mix(a.Box.Width, b.Box.Width)), Math.Max(1, mix(a.Box.Height, b.Box.Height))); double k = mix(a.Lean, b.Lean); Now = new Pose { Box = r, Lean = k };
            // the camera sees the same width whatever the shape of the box, so the box keeps the shape of a card and is stretched
            V.Width = r.Width; V.Height = r.Width / 1.6; V.RenderTransform = new MatrixTransform(1, 0, 0, r.Height / V.Height, r.X, r.Y); turn.Angle = 24 * k; double right = 1 + (u - 1) * k, low = 1 + (w - 1) * k; quad.TextureCoordinates = new PointCollection { new Point(0, 0), new Point(0, low), new Point(right, low), new Point(right, 0) };
        }
    }
    static Flyer lead; static Action land; // lead: the one on its way to the middle. land: ends the opening at once
    static void Land() { if (land != null) land(); }
    // calls frame with 0 to 1. A frame that takes long does not make it skip ahead
    public static Action Fly(double seconds, Action<double> frame, Action done)
    {
        double at = 0; TimeSpan last = TimeSpan.Zero; bool over = false; EventHandler h = null; Action end = () => { if (over) return; over = true; CompositionTarget.Rendering -= h; done(); };
        h = (s, e) => { var now = ((RenderingEventArgs)e).RenderingTime; if (now == last) return; if (last != TimeSpan.Zero) at += Math.Min(.034, (now - last).TotalSeconds) / seconds; last = now; if (at >= 1) { frame(1); end(); } else frame(at); }; frame(0); CompositionTarget.Rendering += h; return end;
    }
    static Rect? Stands(IntPtr h, Window v) { if (N.IsIconic(h)) return null; var b = N.Bounds(h); double z = Shell.Scale; return b.R - b.L < 40 || b.L < -30000 ? (Rect?)null : new Rect(b.L / z - v.Left, b.T / z - v.Top, (b.R - b.L) / z, (b.B - b.T) / z); }

    static void Enter(Window v, Card now)
    {
        var root = (Grid)v.Content; root.UpdateLayout(); Card next = cards[sel]; BitmapSource p1 = null, p2; if (now != null) Pics.TryGetValue(now.W.H, out p1); Pics.TryGetValue(next.W.H, out p2);
        FrameworkElement strip = side, title = name; Border middle = big; Flyer a = null, b = null; Pose a0 = new Pose(), a1 = a0, b0 = a0, b1 = Flat(Place(middle, root)); var stand = now == null ? null : Stands(now.W.H, v);
        if (p2 != null && next != now) { b = new Flyer(p2); b0 = Card3(next, root); root.Children.Add(b.V); }
        if (p1 != null && stand != null) { a = new Flyer(p1); a0 = Flat(stand.Value); a1 = next == now ? b1 : Card3(now, root); root.Children.Add(a.V); if (next != now) now.Cell.Opacity = 0; }
        if (a != null || b != null) middle.Opacity = 0; lead = next == now ? a : b;
        Action stop = null; stop = Fly(.38, t =>
        {
            double k = Soft(Part(t, .08, 1)); Alpha(v, t / .16); // first over the window, then away with it: moving while it is half seen would show everything twice
            strip.Opacity = Part(t, .15, .7); title.Opacity = Part(t, .5, 1); if (lead == null) middle.Opacity = Part(t, .3, .9);
            if (b != null) { b.Set(b0, b1, k); b.V.Opacity = Part(t, .1, .35); }
            if (a != null) { a.Set(a0, a1, k); if (a != lead) { now.Cell.Opacity = Part(t, .8, 1); } }
        }, () => { land = null; lead = null; Alpha(v, 1); strip.Opacity = title.Opacity = middle.Opacity = 1; if (now != null) now.Cell.Opacity = 1; if (a != null) root.Children.Remove(a.V); if (b != null) root.Children.Remove(b.V); }); land = stop;
    }
    // c: the window that has just been brought to the front, so the keyboard is its own already. v only lies over it and lets clicks through
    static void Leave(Window v, Card c, bool middle)
    {
        BitmapSource pic = null; if (c != null) Pics.TryGetValue(c.W.H, out pic); if (v.Left < -30000 || !Opt.Get("stage animation", true)) { land = null; lead = null; v.Close(); return; }
        var root = (Grid)v.Content; Pose? from = middle && lead != null ? lead.Now : (Pose?)null; Land(); root.UpdateLayout();
        FrameworkElement strip = side, title = name; Border there = big; Flyer f = null; Pose a = new Pose(), b = a; if (pic != null) { a = from ?? (middle ? Flat(Place(there, root)) : Card3(c, root)); f = new Flyer(pic); f.Set(a, a, 0); root.Children.Add(f.V); if (middle) there.Opacity = 0; else c.Cell.Opacity = 0; }
        bool known = false; Action stop = null; stop = Fly(.28, t =>
        {
            strip.Opacity = title.Opacity = 1 - Part(t, 0, .4); if (!middle || f == null) there.Opacity = 1 - Part(t, 0, .4); Alpha(v, 1 - Part(t, .58, 1), true); if (f == null) return;
            var r = Stands(c.W.H, v); if (r != null) { b = Flat(r.Value); known = true; } if (known) f.Set(a, b, 1 - Math.Pow(1 - t, 4)); if (stop != null && ExclusiveGame()) stop(); // it takes the whole screen for itself
        }, () => v.Close());
    }

    public static FrameworkElement Body(List<Win> list, double w, double h)
    {
        double high = Math.Max(90, Math.Min(150, (h - 60) / list.Count - 24)), wide = high * 1.6; int rows = Math.Max(1, (int)((h - 40) / (high + 24)));
        double strip = Math.Ceiling(list.Count / (double)rows) * (wide + 24) + 30; room = new System.Windows.Size(w - strip - 120, h - 190);
        var column = new WrapPanel { Orientation = Orientation.Vertical, MaxHeight = h - 40, Width = strip, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(24, 0, 0, 0) };
        cards = list.Select(x => new Card { W = x, Size = new ScaleTransform(1, 1) }).ToList();
        for (int i = 0; i < cards.Count; i++)
        {
            Card c = cards[i]; c.Face = new Border { Width = 320, Height = 200, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(5) }; Dress(c);
            var g = new Grid { Width = wide, Height = high, Background = Brushes.Transparent }; g.Children.Add(Tilt(c.Face)); c.Box = g;
            var icon = Look.Tile(c.W.App.Launch, c.W.App.Name); icon.Width = icon.Height = high * .27; icon.HorizontalAlignment = HorizontalAlignment.Left; icon.VerticalAlignment = VerticalAlignment.Bottom; g.Children.Add(icon);
            var b = Look.B(g, () => Pick(cards.IndexOf(c)), c.W.App.Name + ", " + c.W.Title); b.Template = Lights.Bare; b.Focusable = false; b.Cursor = Cursors.Hand;
            var cell = new Grid { Margin = new Thickness(0, 12, 24, 12), RenderTransform = c.Size, RenderTransformOrigin = new Point(.5, .5) }; cell.Children.Add(b); column.Children.Add(cell); c.Cell = cell; cell.MouseMove += (s, e) => Aim(c);
            var cross = Cross(() => Quit(c, () => Drop(c, column, cell), () => Pick(cards.IndexOf(c))), c.W.Title); cross.Margin = new Thickness(0, high * .08 - 10, wide * .117 - 10, 0); cell.Children.Add(cross); // on the tilted picture's far corner
        }
        big = new Border { CornerRadius = new CornerRadius(14), HorizontalAlignment = HorizontalAlignment.Center, Effect = Look.Shadow(40, .6) }; bigIcon = new ContentControl { Width = 30, Height = 30, Margin = new Thickness(0, 0, 10, 0) }; bigText = Look.T("", 17, Brushes.White, true); bigText.MaxWidth = room.Width - 60;
        var label = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 22, 0, 0) }; label.Children.Add(bigIcon); label.Children.Add(bigText); name = label; side = column;
        var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(strip + 24, 0, 0, 0) }; middle.Children.Add(big); middle.Children.Add(label);
        var root = new Grid { UseLayoutRounding = true, Width = w, Height = h, Background = new ImageBrush(Look.Sharp) { Stretch = Stretch.UniformToFill } };
        root.Children.Add(new Border { Background = Look.C("#66000000") }); root.Children.Add(middle); root.Children.Add(column); Paint(); return root;
    }

    // the red cross that closes a window
    public static Button Cross(Action act, string title)
    {
        var dot = new System.Windows.Shapes.Ellipse { Width = 20, Height = 20, Fill = Look.C("#FF5F57"), Stroke = Look.C("#40000000"), StrokeThickness = .5 }; var g = new Grid { Background = Brushes.Transparent }; g.Children.Add(dot);
        g.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L7,7 M7,0 L0,7"), Stroke = Brushes.White, StrokeThickness = 1.8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        var b = Look.B(g, act, "Close " + title); b.Template = Lights.Bare; b.Focusable = false; b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Top; b.Cursor = Cursors.Hand;
        b.MouseEnter += (s, e) => dot.Fill = Look.C("#E0281E"); b.MouseLeave += (s, e) => dot.Fill = Look.C("#FF5F57"); return b;
    }

    // asks the window to close, the way its own cross does. `stays`: it is still there after a while, most likely with a question such as saving
    public static void Quit(Card c, Action gone, Action stays)
    {
        if (c.Face.Opacity < 1) return; // asked already
        c.Face.Opacity = .3; Shell.Command(c.W.H, 0xF060); var asked = DateTime.UtcNow; var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        t.Tick += (s, e) => { if (!N.IsAppWindow(c.W.H)) { t.Stop(); gone(); } else if (DateTime.UtcNow - asked > TimeSpan.FromSeconds(2)) { t.Stop(); c.Face.Opacity = 1; stays(); } }; t.Start();
    }

    static void Drop(Card c, Panel side, UIElement cell)
    {
        int i = cards.IndexOf(c); if (win == null || i < 0) return;
        if (cards.Count == 1) { open = false; Cancel(); return; }
        Land(); cards.RemoveAt(i); side.Children.Remove(cell); if (i < sel || sel == cards.Count) sel--; Paint();
    }

    // leans the picture back, its left edge nearer
    static FrameworkElement Tilt(Border face) { AxisAngleRotation3D turn; MeshGeometry3D quad; return Tilt(face, out turn, out quad); }
    static FrameworkElement Tilt(Border face, out AxisAngleRotation3D turn, out MeshGeometry3D quad)
    {
        turn = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 24); quad = new MeshGeometry3D { Positions = new Point3DCollection { new Point3D(-.8, .5, 0), new Point3D(-.8, -.5, 0), new Point3D(.8, -.5, 0), new Point3D(.8, .5, 0) }, TextureCoordinates = new PointCollection { new Point(0, 0), new Point(0, 1), new Point(1, 1), new Point(1, 0) }, TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 } };
        var paint = new DiffuseMaterial(Brushes.White); Viewport2DVisual3D.SetIsVisualHostMaterial(paint, true);
        var v = new Viewport3D { Camera = new PerspectiveCamera(new Point3D(0, 0, 3), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 32), IsHitTestVisible = false };
        v.Children.Add(new ModelVisual3D { Content = new AmbientLight(Colors.White) });
        v.Children.Add(new Viewport2DVisual3D { Geometry = quad, Visual = face, Material = paint, Transform = new RotateTransform3D(turn) });
        return v;
    }

    static readonly System.Windows.Media.Brush Blank = new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromRgb(58, 59, 68), System.Windows.Media.Color.FromRgb(28, 28, 34), 90);
    // the window's picture, or its icon on a plain card while there is none
    public static void Dress(Card c)
    {
        BitmapSource pic; Pics.TryGetValue(c.W.H, out pic);
        c.Face.Background = pic == null ? Blank : new ImageBrush(pic) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top };
        if (pic != null) c.Face.Child = null; else if (c.Face.Child == null) { var i = Look.Tile(c.W.App.Launch, c.W.App.Name); i.Width = i.Height = Math.Min(90, c.Face.Height / 2); c.Face.Child = i; }
        RenderOptions.SetBitmapScalingMode(c.Face, BitmapScalingMode.HighQuality);
    }

    static void Paint()
    {
        var accent = Opt.Text("accent", "") == "" ? Look.Accent : Look.Key;
        for (int i = 0; i < cards.Count; i++)
        {
            cards[i].Face.BorderBrush = i == sel ? accent : Look.C("#40FFFFFF"); var a = new DoubleAnimation(i == sel ? 1.1 : 1, TimeSpan.FromSeconds(.12));
            cards[i].Size.BeginAnimation(ScaleTransform.ScaleXProperty, a); cards[i].Size.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
        Center();
    }

    static void Center()
    {
        Win w = cards[sel].W; BitmapSource pic; Pics.TryGetValue(w.H, out pic); double pw = pic == null ? 640 : pic.PixelWidth, ph = pic == null ? 400 : pic.PixelHeight, z = Math.Min(1, Math.Min(room.Width / pw, room.Height / ph));
        big.Width = pw * z; big.Height = ph * z; big.Background = pic == null ? Blank : new ImageBrush(pic); big.Child = null; RenderOptions.SetBitmapScalingMode(big, BitmapScalingMode.HighQuality);
        if (pic == null) { var i = Look.Tile(w.App.Launch, w.App.Name); i.Width = i.Height = 130; big.Child = i; }
        bigIcon.Content = Look.Tile(w.App.Launch, w.App.Name); bigText.Text = w.Title;
    }

    // ---- pictures of windows, kept in memory only
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, int flags);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
    public static void Tidy() { foreach (IntPtr gone in Pics.Keys.Where(h => !N.IsAppWindow(h)).ToList()) Pics.Remove(gone); }
    // takes a new picture in the background and puts it on the card, if it is still wanted by then
    public static void Shoot(Card c, Func<bool> wanted, Action then)
    {
        if (N.IsIconic(c.W.H)) return; var ui = Dispatcher.CurrentDispatcher; double k = Shell.Scale; var fit = room.Width > 0 ? room : new System.Windows.Size(Look.W - 414, Look.H - 190); // the big preview's room, or about that much before it was ever open
        Task.Run(() => { var pic = Photo(c.W.H, fit.Width * k, fit.Height * k); if (pic != null) ui.BeginInvoke((Action)(() => { if (!wanted()) return; Pics[c.W.H] = pic; c.Fresh = true; Dress(c); then(); })); });
    }
    // no larger than it will be shown: a picture that is scaled only once, straight to its final size, stays sharp
    public static BitmapSource Photo(IntPtr h, double maxW, double maxH)
    {
        if (IsHungAppWindow(h)) return null; // it would never answer
        RECT o, b = N.Bounds(h); N.GetWindowRect(h, out o); int w = b.R - b.L, t = b.B - b.T; if (w < 40 || t < 40) return null;
        double z = Math.Min(1, Math.Min(maxW / w, maxH / t)); int sw = (int)(w * z), st = Math.Max(1, (int)(t * z));
        using (var full = new Bitmap(o.R - o.L, o.B - o.T, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
        using (var small = new Bitmap(sw, st, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
        {
            using (var g = Graphics.FromImage(full)) { IntPtr dc = g.GetHdc(); bool ok = PrintWindow(h, dc, 2); g.ReleaseHdc(dc); if (!ok) return null; }
            using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(full, new Rectangle(0, 0, sw, st), new Rectangle(b.L - o.L, b.T - o.T, w, t), GraphicsUnit.Pixel); }
            var d = small.LockBits(new Rectangle(0, 0, sw, st), ImageLockMode.ReadOnly, small.PixelFormat);
            var px = new int[sw * st]; Marshal.Copy(d.Scan0, px, 0, px.Length); small.UnlockBits(d);
            bool same = true; for (int i = 0; i < px.Length && same; i += 97) same = (px[i] & 0xFFFFFF) == (px[0] & 0xFFFFFF); if (same) return null; // some windows refuse and come out empty
            var pic = BitmapSource.Create(sw, st, 96, 96, PixelFormats.Bgr32, null, px, sw * 4); pic.Freeze(); return pic;
        }
    }
}
