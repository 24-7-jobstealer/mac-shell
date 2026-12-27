using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

// Rest the pointer on the dock icon of an open app: its windows show above it, each with its name and a red cross. A click brings one to the front.
static class Peek
{
    static Overlay win; static DockItem item, want, spot; static DateTime since, overAt, seen; static bool muted; static List<KeyValuePair<FrameworkElement, IntPtr>> cells; // spot: the icon under the pointer, also one without windows
    static Rect area; static double foot, lift, height; static DispatcherTimer timer;
    // Windows' own peek, the one its taskbar uses: shows a window in its place, even a minimized one, and turns the others to glass
    // shortcut: not an official Windows function, so if an update takes it away the previews stay and only this effect goes
    [DllImport("dwmapi.dll", EntryPoint = "#113")] static extern int LivePreview(int on, IntPtr target, IntPtr above, int kind, IntPtr none);
    static IntPtr over, shown;
    static void Reveal(IntPtr h)
    {
        if (h == shown) return;
        try { LivePreview(h == IntPtr.Zero ? 0 : 1, h == IntPtr.Zero ? shown : h, win == null ? IntPtr.Zero : win.H, 3, IntPtr.Zero); } catch (EntryPointNotFoundException) { }
        shown = h;
    }

    public static bool IsOpen { get { return win != null; } }

    public static bool For(DockItem it) { return !it.Dying && it.Wins.Count > 0 && Opt.Get("dock previews", true); } // otherwise the icon shows its name
    // told by the dock while the pointer moves over it. top: how high the icon reaches now, raise: how far the whole dock is lifted
    public static void Watch(DockItem at, double top, double raise)
    {
        spot = at; if (at != null && !For(at)) at = null;
        if (at != want) { want = at; since = DateTime.UtcNow; muted = false; }
        if (at == null) return;
        foot = top; lift = raise; if (timer == null) { timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(15) }; timer.Tick += (s, e) => Tick(); } // Send: while Reveal shows a window, anything less urgent can wait for seconds
        timer.Start();
    }

    static void Tick()
    {
        if (Pop.IsOpen) Dismiss();
        POINT p; N.GetCursorPos(out p); var m = new Point(p.X / Shell.Scale, p.Y / Shell.Scale);
        DateTime now = DateTime.UtcNow; Func<DateTime, int, bool> past = (from, ms) => now - from > TimeSpan.FromMilliseconds(ms);
        bool near = area.Contains(m); if (win != null && near && m.Y < height) since = seen = now; height = m.Y; // on its way up to the preview, maybe across the icon next door
        if (want != null && want != item && !muted && past(since, win == null ? 220 : 40)) { Open(want); return; }
        if (win == null) { if (want == null) timer.Stop(); return; }
        IntPtr h = cells.Where(c => new Rect(c.Key.TranslatePoint(new Point(), win), c.Key.RenderSize).Contains(new Point(m.X - win.Left, m.Y - win.Top))).Select(c => c.Value).FirstOrDefault(); // WPF's own enter and leave come late here too
        if (h != over) { over = h; overAt = now; }
        if (!near) Reveal(IntPtr.Zero); else if (past(overAt, 90)) Reveal(over); // a moment, so crossing a card does not flash its window
        if (spot == item || spot == null && near) seen = now; else if (past(seen, 100)) Close();
    }

    static void Close(bool now = false)
    {
        over = IntPtr.Zero; Reveal(IntPtr.Zero); var w = win; var it = item; win = null; item = null; if (w == null) return;
        if (now) { w.Close(); return; } w.Title = "Closing preview"; w.IsHitTestVisible = false; Live.Leaves(w.H); Pour.Run((UIElement)w.Content, false, Foot(it, w), w.Close);
    }
    static Point Foot(DockItem it, Window w) { return new Point((it.X + it.W / 2 - w.Left) / w.Width, Math.Min(.9, it.W * .5 / w.Width)); }
    public static void Dismiss(bool now = false) { muted = true; Close(now); } // stays away until the pointer has been somewhere else

    static void Open(DockItem it)
    {
        bool again = win != null, same = again && item == it, hid = false; var last = win; Rect old = same ? area : Rect.Empty; Close(same);
        if (again) { if (!same && !(hid = N.Unseen(last.H, true))) last.Close(); N.DwmFlush(); } // so the new panel does not photograph the old one
        var cards = it.Wins.Where(w => N.IsAppWindow(w.H)).OrderBy(w => Dock2.Order(w.H)).Select(w => new Stage.Card { W = w }).ToList(); if (cards.Count == 0) { muted = true; return; }
        Stage.Tidy(); cells = new List<KeyValuePair<FrameworkElement, IntPtr>>(); seen = DateTime.UtcNow; var body = Body(cards, it); body.Measure(new Size(Look.W, Look.H)); Size z = body.DesiredSize;
        double x = Math.Max(8, Math.Min(Look.W - z.Width - 8, it.X + it.W / 2 - z.Width / 2)), y = Math.Max(Bar.Height + 4, Look.H - foot - 12 - z.Height);
        area = new Rect(x, y, z.Width, Math.Max(z.Height, Look.H - lift - Dock2.Below - Dock2.PanelH - y)); // with the gap down to the dock, so the pointer can cross it
        area.Union(old); // one window fewer makes the panel narrower: the pointer may now be beside it, and still counts as on it
        var stage = new Grid { Background = Brushes.Transparent, ClipToBounds = true }; stage.Children.Add(Pop.Panel(body, 16, Pop.Photo(x, y, z.Width, z.Height), s => new Point(x, y))); if (hid) N.Unseen(last.H, false); // the size of the window, so the effect knows where its edges are
        var o = win = new Overlay(stage, x - 16, y - 16, z.Width + 32, z.Height + 32, "Windows of " + it.Name); item = it;
        if (!same) Pour.Run(stage, true, Foot(it, o), null); o.Show();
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
            var cell = new Grid { Width = wide, Margin = new Thickness(2) }; cell.Children.Add(b); cell.Children.Add(cross); cells.Add(new KeyValuePair<FrameworkElement, IntPtr>(cell, c.W.H)); all.Children.Add(cell);
        }
        return all;
    }
}
