using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// One screen of the lock screen: a sheet with the wallpaper that slides over a picture of the desktop, led by a thick edge of clear glass.
// The window covers the whole screen from the first moment, so while the sheet is still coming down nothing under it can be clicked or read any more than it already was.
class Sheet
{
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, int how);
    const double Lip = 84, Hidden = 44; // how far the glass reaches out from under the sheet, and how much of it lies below it
    public readonly Window Win; public IntPtr H; public readonly Grid Page; readonly Grid root; readonly Image under = new Image { Stretch = Stretch.Fill }; readonly TranslateTransform at = new TranslateTransform(); readonly Rect screen; Glass edge; Back below;
    public Back Still; // what the glass on the sheet looks through: the sheet's own wallpaper, so it has to move along

    // below: what is on this screen right now, null when the sheet is simply there
    public Sheet(Window w, Rect s, Brush paper, Back below)
    {
        Win = w; screen = s; Page = new Grid { Background = paper, RenderTransform = at }; root = new Grid { Background = Brushes.Black, ClipToBounds = true }; root.Children.Add(under); root.Children.Add(Page); w.Content = root; if (below != null) { Under(below); Y(0); }
    }
    double Far { get { return screen.Height + Lip + 6; } }
    // how much of the screen is covered, 0 to 1
    void Y(double part) { at.Y = -Far * (1 - part); if (Still != null) Still.Y = at.Y; }
    public void Hold(Back still) { Still = still; if (still != null) still.Y = at.Y; }
    void Under(Back b)
    {
        below = b; b.Followed = true; under.Source = b.Fine; if (edge != null) root.Children.Remove(edge); edge = null; if (Glass.Mode != 2) return;
        edge = new Glass { Radius = Hidden, Bezel = 34, Bend = 46, Tint = Colors.White, TintA = 0, Quiet = false, Behind = () => below, At = z => screen.TopLeft, Height = Lip + Hidden, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, screen.Height - Hidden, 0, -Lip), RenderTransform = at, IsHitTestVisible = false }; root.Children.Insert(1, edge);
    }

    public static bool Wanted { get { return Opt.Get("lock animation", true) && SystemParameters.ClientAreaAnimation; } }
    // all screens move together. The clock only starts once pictures come evenly: the widgets need a moment to load, and until then the desktop simply stays
    static void Slide(List<Sheet> all, double from, double to, double seconds, Func<double, double> ease, Action done)
    {
        var w = new Stopwatch(); EventHandler step = null; int even = 0; TimeSpan last = TimeSpan.Zero; var gap = Stopwatch.StartNew(); var began = Stopwatch.StartNew();
        step = (o, e) =>
        {
            var now = ((RenderingEventArgs)e).RenderingTime; if (now == last) return; last = now; even = gap.ElapsedMilliseconds < 26 ? even + 1 : 0; gap.Restart(); if (!w.IsRunning && (even >= 6 || began.ElapsedMilliseconds > 700)) w.Start(); double t = Math.Min(1, w.Elapsed.TotalSeconds / seconds); foreach (var s in all) s.Y(from + (to - from) * ease(t));
            if (t >= 1) { CompositionTarget.Rendering -= step; done(); }
        }; CompositionTarget.Rendering += step;
    }
    public static double Out(double t) { return 1 - Math.Pow(1 - t, 4); } // quick, then gently to a stop
    public static double Both(double t) { return t < .5 ? 4 * t * t * t : 1 - Math.Pow(2 - 2 * t, 3) / 2; }
    public static void Down(List<Sheet> all, Action done) { Slide(all, 0, 1, .7, Out, () => { foreach (var s in all) { s.under.Source = null; if (s.edge != null) s.root.Children.Remove(s.edge); s.edge = null; s.below = null; } done(); }); }

    // away over what is really there by now. Windows leaves these windows out of the picture for that
    public static async Task Up(List<Sheet> all)
    {
        foreach (var s in all) { s.root.IsHitTestVisible = false; if (!SetWindowDisplayAffinity(s.H, 0x11)) return; }
        await Task.Delay(60); foreach (var s in all) { Back b = Back.Screen(s.screen, true); if (b == null) return; s.Under(b); }
        var over = new TaskCompletionSource<bool>(); Slide(all, 1, 0, .6, Both, () => over.TrySetResult(true)); await over.Task;
    }
}
