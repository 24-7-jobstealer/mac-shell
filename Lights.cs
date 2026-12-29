using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

// Green (minimize), yellow (maximize) and red (close) buttons, drawn over the Windows ones. Nothing inside the other app is changed.
// They sit where Windows has its buttons: most apps keep menus or tabs in the left corner, and those must stay reachable.
class Light : Overlay
{
    readonly Border patch = new Border(); readonly Ellipse[] dots = new Ellipse[3]; readonly Path[] signs = new Path[3];
    static readonly string[] Colors3 = { "#FF5F57", "#28C840", "#FEBC2E" }, Names = { "Close", "Minimize", "Zoom" };
    static readonly string[] Signs = { "M0,0 L6,6 M6,0 L0,6", "M0,3 L7,3", "M0,2 L0,6.5 L4.5,6.5 Z M2.5,0 L7,0 L7,4.5 Z" };
    public readonly IntPtr Target; public RECT Area, Bounds; public bool Zoomed, Focused; public DateTime Sized = DateTime.UtcNow; public bool Sure; public bool Guess; public int Stale = 3; // Guess: the app did not answer yet, so the place is the one Windows knows; Sized: when it was last measured or resized; Sure: measured again since then; Stale: how many more times to look at the title bar's colour

    public Light(IntPtr target, bool min, bool max) : base(new Grid(), -400, -400, 100, 30, "Window buttons")
    {
        Target = target; Topmost = false; var root = (Grid)Content; root.Children.Add(patch);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), Background = Brushes.Transparent };
        foreach (int i in Order) // normally the order Windows has: minimize, maximize, close
        {
            int k = i; if (i == 1 && !min || i == 2 && !max) continue;
            dots[i] = new Ellipse { Width = Size, Height = Size, StrokeThickness = .5, Stroke = Look.C("#33000000") };
            signs[i] = new Path { Data = Geometry.Parse(Signs[i]), Stroke = i == 2 ? null : Look.C("#A0000000"), Fill = i == 2 ? Look.C("#A0000000") : null, StrokeThickness = 1.3, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden, LayoutTransform = new ScaleTransform(Size / 12, Size / 12) };
            var g = new Grid { Width = Size + 8, Height = 24, Background = Brushes.Transparent }; g.Children.Add(dots[i]); g.Children.Add(signs[i]);
            var b = Look.B(g, () => Press(k), Names[i]); b.Padding = new Thickness(0); b.Template = Lights.Bare; b.Focusable = false; row.Children.Add(b);
        }
        row.MouseEnter += (s, e) => Paint(true); row.MouseLeave += (s, e) => Paint(false);
        root.Children.Add(row); Paint(false);
    }

    static double Size { get { return Opt.Num("circle size", 12, 10, 18); } }
    static int[] Order { get { return Opt.Text("circle order", "windows") == "mac" ? new[] { 0, 1, 2 } : new[] { 1, 2, 0 }; } }
    void Press(int k) { Shell.Command(Target, k == 0 ? 0xF060 : k == 1 ? 0xF020 : N.IsZoomed(Target) ? 0xF120 : 0xF030); }

    // coloured in the front window and under the pointer, grey otherwise
    public void Paint(bool hover)
    {
        for (int i = 0; i < 3; i++) if (dots[i] != null) { dots[i].Fill = Look.C(Focused || hover || Opt.Get("circle colours", false) ? Colors3[i > 0 && Opt.Text("circle order", "windows") == "mac" ? 3 - i : i] : Look.Dark ? "#55555A" : "#CDCDD0"); signs[i].Visibility = hover ? Visibility.Visible : Visibility.Hidden; }
    }

    public void Move(RECT area, bool order)
    {
        Area = area; IntPtr above = N.GetWindow(Target, 3); bool there = above == H || !order;
        N.SetWindowPos(H, above, area.L, area.T, area.R - area.L, area.B - area.T, 0x10 | (there ? 4 : 0));
    }

    // continues the title bar's own colours, taken from the screen just left of the buttons
    public void Match()
    {
        if (Stale <= 0 && !Focused) return;
        var p = new POINT { X = Area.L - 3, Y = (Area.T + Area.B) / 2 }; if (N.At(p) != Target) return; // something else is in front of it
        Stale--; var strip = Back.Column(Area.L - 3, Area.T, Area.B - Area.T); if (strip == null) return;
        patch.Background = new ImageBrush(strip) { Stretch = Stretch.Fill }; patch.CornerRadius = new CornerRadius(0, Zoomed ? 0 : 8, 0, 0);
    }
}

static class Lights
{
    public static readonly ControlTemplate Bare = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><ContentPresenter/></ControlTemplate>");
    static readonly Dictionary<IntPtr, Light> all = new Dictionary<IntPtr, Light>(); static readonly Dictionary<IntPtr, int> none = new Dictionary<IntPtr, int>(); // none: windows without usable buttons, and when to look again
    delegate void Hook(IntPtr hook, int ev, IntPtr h, int obj, int child, int thread, int time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(int from, int to, IntPtr mod, Hook f, int pid, int thread, int flags);
    static readonly Hook onEvent = Event; static bool listening, soon; static int round;

    // finds the buttons by asking the window what lies at each point, the way the mouse does. codes: 8 minimize, 9 maximize, 20 close
    public static bool Find(Func<int, int, int> hit, RECT w, out RECT area, out bool min, out bool max)
    {
        area = new RECT { T = w.T, R = w.R, B = w.T + 14 }; min = max = false; int left = 0, miss = 0;
        for (int x = w.R - 4; x > w.R - 260 && x > w.L; x -= 2)
        {
            int c = hit(x, w.T + 14); if (c < 0) return false;
            if (c == 8 || c == 9 || c == 20) { left = x; miss = 0; min |= c == 8; max |= c == 9; } else if (++miss > (left == 0 ? 12 : 5)) break; // some windows leave thin gaps between the buttons
        }
        if (left == 0) return false;
        area.L = left - 1; int down = 20; while (area.B < w.T + 60 && (down = hit(w.R - 18, area.B)) == 20) area.B++;
        return down >= 0; // no answer in time: ask again later
    }

    // Discord draws its own buttons and tells Windows nothing about them: three of 36 pixels, in the corner
    // shortcut: only knows Discord, add the sizes of other apps like it here when one turns up
    public static bool Drawn(string exe, Func<int, int, int> hit, RECT w, out RECT area)
    {
        area = new RECT { L = w.R - 108, T = w.T, R = w.R, B = w.T + 31 };
        return System.IO.Path.GetFileName(exe).StartsWith("Discord", StringComparison.OrdinalIgnoreCase) && new[] { 18, 54, 90 }.All(x => hit(w.R - x, w.T + 14) == 1);
    }

    static bool Find(IntPtr h, RECT w, out RECT area, out bool min, out bool max, out bool guess)
    {
        guess = false; RECT r, o; bool known = N.ButtonBounds(h, out r) && r.R - r.L >= 90; N.GetWindowRect(h, out o);
        if (Find((x, y) => N.HitTest(h, x, y), w, out area, out min, out max))
        {
            if (known && min && o.L + r.L > w.L) area.L = Math.Min(area.L, o.L + r.L); // older windows draw wider buttons than they answer for
            return true;
        }
        if (Drawn(N.ExePath(N.Pid(h)), (x, y) => N.HitTest(h, x, y), w, out area)) return min = max = true;
        if (!known) return false; // File Explorer only tells Windows' own compositor
        guess = N.HitTest(h, w.R - 20, w.T + 14) < 0; // an app that is still starting is too busy to answer, for many seconds in a big one
        area = new RECT { L = o.L + r.L, T = w.T, R = w.R, B = Math.Max(w.T + 30, o.T + r.B) }; min = max = true;
        if (N.Class(h) == "CabinetWClass") area.B = w.T + 40; // its tab strip is taller than it says
        return area.L > w.L && area.L < w.R - 60;
    }

    static void Event(IntPtr hook, int ev, IntPtr h, int obj, int child, int thread, int time)
    {
        // the order of the windows changed. a window that pulls itself to the top covers its own circles, so put them back right away
        if (ev == 0x8004 && obj == -4 && h == N.GetDesktopWindow()) { foreach (var x in all.Values.ToList()) x.Move(x.Area, true); return; }
        if (obj != 0 || child != 0) return; Light l;
        if (ev == 0x800B) { if (all.TryGetValue(h, out l)) Follow(l); return; } // moved or resized
        if (ev == 0x8001 || ev == 0x16 || ev == 0x8003) { if (all.TryGetValue(h, out l)) Drop(h); return; } // closed, minimized, hidden
        if (ev == 3 || ev == 0x17) none.Remove(h); // back in view: look again now
        if ((ev == 3 || ev == 0x17 || ev == 0x8004) && !soon) { soon = true; Application.Current.Dispatcher.BeginInvoke((Action)(() => { soon = false; Sync(Apps.Windows()); })); }
    }

    static void Drop(IntPtr h) { Light l = all[h]; all.Remove(h); l.Close(); }
    static string drawn = ""; public static bool Changed() { string now = Opt.Some("circle "); bool other = now != drawn; drawn = now; return other; }
    public static void Clear() { foreach (var h in all.Keys.ToList()) Drop(h); none.Clear(); }

    // leaves alone: windows without a title bar and those that fill the whole screen (games, fullscreen video), always-on-top tools
    static bool Suits(IntPtr h)
    {
        if (h == Settings.H) return false; // draws its own
        if ((N.GetWindowLong(h, -16) & 0xC00000) != 0xC00000 || (N.GetWindowLong(h, -20) & 8) != 0) return false;
        var s = System.Windows.Forms.Screen.FromHandle(h).Bounds; return N.IsZoomed(h) || !Shell.Covers(N.Bounds(h), new Rect(s.X, s.Y, s.Width, s.Height));
    }

    static void Follow(Light l)
    {
        RECT b = N.Bounds(l.Target); if (N.IsIconic(l.Target) || !Suits(l.Target)) { Drop(l.Target); return; }
        if (N.IsZoomed(l.Target) != l.Zoomed) { Drop(l.Target); return; } // the buttons change size, so measure again at the next look
        int dx = b.R - l.Bounds.R, dy = b.T - l.Bounds.T; bool sized = b.R - b.L != l.Bounds.R - l.Bounds.L || b.B - b.T != l.Bounds.B - l.Bounds.T;
        if (sized) { l.Sized = DateTime.UtcNow; l.Sure = false; }
        if (dx == 0 && dy == 0 && !sized) return;
        l.Bounds = b; l.Move(new RECT { L = l.Area.L + dx, T = l.Area.T + dy, R = l.Area.R + dx, B = l.Area.B + dy }, false);
    }

    // a window that is still snapping into place answers with half-finished buttons, so keep measuring until it has been still for a while
    static void Check(Light l)
    {
        RECT a; bool min, max, guess; if (!Find(l.Target, l.Bounds, out a, out min, out max, out guess)) { if (l.Guess) { none[l.Target] = round + 3; Drop(l.Target); } return; } if (guess) return;
        if (!a.Equals(l.Area) || l.Guess && !(min && max)) { Drop(l.Target); return; } l.Guess = false; l.Sure = DateTime.UtcNow - l.Sized > TimeSpan.FromSeconds(2);
    }

    // one light per visible window, right above it in the stack
    public static void Sync(List<Win> wins)
    {
        if (!Shell.MacButtons) return;
        if (!listening) { listening = true; SetWinEventHook(3, 3, IntPtr.Zero, onEvent, 0, 0, 2); SetWinEventHook(0x16, 0x17, IntPtr.Zero, onEvent, 0, 0, 2); SetWinEventHook(0x8001, 0x8004, IntPtr.Zero, onEvent, 0, 0, 2); SetWinEventHook(0x800B, 0x800B, IntPtr.Zero, onEvent, 0, 0, 2); }
        round++; IntPtr front = N.GetForegroundWindow(); var live = new HashSet<IntPtr>(wins.Where(w => !N.IsIconic(w.H)).Select(w => w.H));
        foreach (var gone in all.Keys.Where(h => !live.Contains(h)).ToList()) Drop(gone);
        foreach (var gone in none.Keys.Where(h => !live.Contains(h)).ToList()) none.Remove(gone);
        foreach (IntPtr h in live)
        {
            Light l; int retry; if (all.TryGetValue(h, out l)) Follow(l);
            if (all.TryGetValue(h, out l) && !l.Sure && (!l.Guess || round % 3 == 0)) Check(l); // asking a busy one takes a moment, so not every time
            if (!all.TryGetValue(h, out l))
            {
                if (none.TryGetValue(h, out retry) && round < retry) continue;
                RECT b = N.Bounds(h), a; bool min, max, guess;
                if (!Suits(h) || !Find(h, b, out a, out min, out max, out guess)) { none[h] = round + 3; continue; }
                l = new Light(h, min, max) { Guess = guess, Bounds = b, Zoomed = N.IsZoomed(h), Focused = h == front }; all[h] = l; l.Area = a; l.Paint(false); l.Match(); l.Show(); l.Move(a, true);
            }
            else l.Move(l.Area, true);
            if (l.Focused != (h == front)) { l.Focused = h == front; l.Stale = 3; l.Paint(false); }
            l.Match();
        }
    }
}
