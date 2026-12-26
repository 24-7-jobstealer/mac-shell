using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

// Rest the pointer on a dock icon with several windows: they all show above it, each with its name and a red cross. A click brings one to the front.
static class Peek
{
    static Overlay win; static DockItem item, want; static DateTime since; static bool muted; static int away; static Rect area; static double foot, lift; static DispatcherTimer timer;
    // Windows' own peek, the one its taskbar uses: shows a window in its place, even a minimized one, and turns the others to glass
    // shortcut: not an official Windows function, so if an update takes it away the previews stay and only this effect goes
    [DllImport("dwmapi.dll", EntryPoint = "#113")] static extern int LivePreview(int on, IntPtr target, IntPtr above, int kind, IntPtr none);
    static IntPtr over, before, shown;
    static void Reveal(IntPtr h)
    {
        if (h == shown) return;
        try { LivePreview(h == IntPtr.Zero ? 0 : 1, h == IntPtr.Zero ? shown : h, win == null ? IntPtr.Zero : win.H, 3, IntPtr.Zero); } catch (EntryPointNotFoundException) { }
        shown = h;
    }

    public static bool IsOpen { get { return win != null; } }

    // told by the dock while the pointer moves over it. top: how high the icon reaches now, raise: how far the whole dock is lifted
    public static void Watch(DockItem at, double top, double raise)
    {
        if (at != null && (at.Dying || at.Wins.Count < 2)) at = null;
        if (at != want) { want = at; since = DateTime.UtcNow; muted = false; }
        if (at == null) return;
        foot = top; lift = raise; if (timer == null) { timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) }; timer.Tick += (s, e) => Tick(); }
        timer.Start();
    }

    static void Tick()
    {
        if (Pop.IsOpen) Dismiss();
        POINT p; N.GetCursorPos(out p); var m = new Point(p.X / Shell.Scale, p.Y / Shell.Scale);
        bool ready = want != null && !muted && DateTime.UtcNow - since > TimeSpan.FromMilliseconds(win == null ? 220 : 120);
        if (ready && want != item) { Open(want); return; }
        if (win == null) { if (want == null) timer.Stop(); return; }
        if (over == before) Reveal(over); before = over; // two looks in a row, so crossing a card does not flash its window
        away = want == item || area.Contains(m) ? 0 : away + 1; if (away > 5) Close();
    }

    static void Close() { over = before = IntPtr.Zero; Reveal(IntPtr.Zero); var w = win; win = null; item = null; away = 0; if (w != null) w.Close(); }
    public static void Dismiss() { muted = true; Close(); } // stays away until the pointer has been somewhere else

    static void Open(DockItem it)
    {
        bool again = win != null; Rect old = item == it ? area : Rect.Empty; Close(); if (again) N.DwmFlush(); // so the new panel does not photograph the old one
        var cards = it.Wins.Where(w => N.IsAppWindow(w.H)).OrderBy(w => Dock2.Order(w.H)).Select(w => new Stage.Card { W = w }).ToList(); if (cards.Count == 0) { muted = true; return; }
        Stage.Tidy(); var body = Body(cards, it); body.Measure(new Size(Look.W, Look.H)); Size z = body.DesiredSize;
        double x = Math.Max(8, Math.Min(Look.W - z.Width - 8, it.X + it.W / 2 - z.Width / 2)), y = Math.Max(Bar.Height + 4, Look.H - foot - 12 - z.Height);
        area = new Rect(x, y, z.Width, Math.Max(z.Height, Look.H - lift - Dock2.Below - Dock2.PanelH - y)); // with the gap down to the dock, so the pointer can cross it
        area.Union(old); // one window fewer makes the panel narrower: the pointer may now be beside it, and still counts as on it
        var o = win = new Overlay(Pop.Panel(body, 16, Pop.Photo(x, y, z.Width, z.Height), s => new Point(x, y)), x - 16, y - 16, z.Width + 32, z.Height + 32, "Windows of " + it.Name); item = it;
        o.Show(); body.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)));
        foreach (var c in cards) Stage.Shoot(c, () => win == o, () => { });
    }

    static FrameworkElement Body(List<Stage.Card> cards, DockItem it)
    {
        double wide = Math.Max(150, Math.Min(220, (Look.W - 120) / cards.Count - 12)); var all = new WrapPanel { Margin = new Thickness(6), MaxWidth = Look.W - 60 };
        foreach (var card in cards)
        {
            var c = card; c.Face = new Border { Height = Math.Round(wide * .6), CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), BorderBrush = Look.C("#40FFFFFF") }; Stage.Dress(c);
            var name = Look.T(c.W.Title, 13, Look.Fg); name.Margin = new Thickness(2, 1, 28, 7); var s = new StackPanel(); s.Children.Add(name); s.Children.Add(c.Face);
            var b = Look.B(s, () => { Dismiss(); Shell.Raise(c.W.H); }, c.W.Title); b.Padding = new Thickness(7); b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var cross = Stage.Cross(() => Stage.Quit(c, () => { if (item == it) Open(it); }, () => { if (item == it) { Dismiss(); Shell.Raise(c.W.H); } }), c.W.Title); cross.Margin = new Thickness(0, 5, 5, 0);
            var cell = new Grid { Width = wide, Margin = new Thickness(2) }; cell.Children.Add(b); cell.Children.Add(cross); cell.MouseEnter += (o, e) => over = c.W.H; cell.MouseLeave += (o, e) => { if (over == c.W.H) over = IntPtr.Zero; }; all.Children.Add(cell);
        }
        return all;
    }
}
