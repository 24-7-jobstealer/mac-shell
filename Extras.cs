using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

// Push the pointer into a corner of the screen to do something, as on a Mac. All four are off until the user picks something.
static class Corners
{
    public static readonly string[] Names = { "corner top left", "corner top right", "corner bottom left", "corner bottom right" };
    public static readonly Item[] Actions = {
        new Item { Key = "none", Text = "Nothing" }, new Item { Key = "windows", Text = "Mission Control", Do = () => N.Keys(0x5B, 0x09) }, new Item { Key = "desktop", Text = "Show Desktop", Do = () => N.Keys(0x5B, 0x44) },
        new Item { Key = "launcher", Text = "Launcher", Do = () => Pop.Launcher() }, new Item { Key = "search", Text = "Search", Do = () => Pop.Search() }, new Item { Key = "notices", Text = "Notification Centre", Do = () => Pop.Notices(Shell.Under()) }, new Item { Key = "control", Text = "Control Centre", Do = () => Pop.ControlCentre(Shell.Under()) },
        new Item { Key = "screenoff", Text = "Turn Screen Off", Do = () => N.PostMessage((IntPtr)0xFFFF, 0x112, (IntPtr)0xF170, (IntPtr)2) }, new Item { Key = "lock", Text = "Lock Screen", Do = () => N.LockWorkStation() } };

    static DateTime? since; static int at = -1; static bool done;
    // which corner a point is in, or -1. Only corners with nothing beyond them: between two monitors the pointer just crosses over
    public static int Of(POINT p, IEnumerable<System.Drawing.Rectangle> screens)
    {
        var all = screens.ToList(); var s = all.FirstOrDefault(r => r.Contains(p.X, p.Y)); if (s.Width == 0) return -1;
        bool left = p.X <= s.Left + 1, right = p.X >= s.Right - 2, top = p.Y <= s.Top + 1, low = p.Y >= s.Bottom - 2; if (!(left || right) || !(top || low)) return -1;
        int x = left ? s.Left - 1 : s.Right; if (all.Any(r => r.Contains(x, p.Y))) return -1; return (top ? 0 : 2) + (left ? 0 : 1);
    }
    // looked at ten times a second; free: no game or video in the way there
    public static void Tick(POINT p, bool free)
    {
        int now = free ? Of(p, System.Windows.Forms.Screen.AllScreens.Select(s => s.Bounds)) : -1; if (now != at) { at = now; since = DateTime.UtcNow; done = false; }
        if (at < 0 || done || DateTime.UtcNow - since < TimeSpan.FromMilliseconds(250) || System.Windows.Forms.Control.MouseButtons != System.Windows.Forms.MouseButtons.None) return;
        done = true; string what = Opt.Text(Names[at], "none"); var a = Actions.FirstOrDefault(x => x.Key == what); if (a != null && a.Do != null) a.Do();
    }
}

// What shows when the volume keys are pressed. The keys never reach Windows, so its own display stays away.
static class Volume
{
    static Overlay win; static DispatcherTimer hide; static Border level; static TextBlock sign, number; const double Wide = 190;
    public static bool On { get; private set; }
    public static void Listen() { On = Opt.Get("volume display", true); }

    // vk: 0xAD mute, 0xAE down, 0xAF up. The same steps as Windows
    public static void Key(int vk)
    {
        float v = Sys.Volume(0); if (v < 0) return;
        if (vk == 0xAD) Sys.Mute(0, !Sys.Muted(0)); else { Sys.SetVolume(0, Math.Max(0, Math.Min(1, Math.Round(v * 50 + (vk == 0xAF ? 1 : -1)) / 50))); if (Sys.Muted(0) && vk == 0xAF) Sys.Mute(0, false); }
        Show();
    }
    public static void Show()
    {
        float v = Sys.Volume(0); if (v < 0) return; bool mute = Sys.Muted(0) || v < .005; Rect s = Shell.Under(); bool top = Opt.Text("volume place", "top") == "top";
        double w = top ? 276 : 216, h = top ? 54 : 64, x = top ? s.Right - w - 12 : s.X + (s.Width - w) / 2, y = top ? s.Y + Bar.Height + 8 + (s.X == 0 && s.Y == 0 ? Banner.Deep : 0) : s.Bottom - Dock2.Strip - h - 40; string key = x + "," + y + "," + Look.Dark + Look.KeyHex + Opt.Text("glass", "");
        if (win == null || (string)win.Tag != key)
        {
            if (win != null) win.Close(); sign = Look.Glyph("", 17); sign.Foreground = Look.Fg; sign.Width = 24; level = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Look.Fg, HorizontalAlignment = HorizontalAlignment.Left }; number = Look.T("", 12, Look.Dim); number.Width = 30; number.TextAlignment = TextAlignment.Right;
            var track = new Grid { Width = top ? Wide - 20 : 112, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 5, 0) }; track.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Look.C("#40808088") }); track.Children.Add(level);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center }; row.Children.Add(sign); row.Children.Add(track); row.Children.Add(number); var box = new Border { Width = w, Height = h, Child = row };
            win = new Overlay(Pop.Panel(box, h / 2, Pop.Photo(x, y, w, h), z => new Point(x, y)), x - 16, y - 16, w + 32, h + 32, "Volume") { Tag = key }; win.Show(); level.Width = track.Width * v;
        }
        var shown = win; win.BeginAnimation(UIElement.OpacityProperty, null); win.Opacity = 1; sign.Text = mute ? "\uE74F" : v < .34 ? "\uE993" : v < .67 ? "\uE994" : "\uE995"; number.Text = Math.Round(v * 100) + ""; level.Opacity = mute ? .35 : 1;
        double full = ((Grid)level.Parent).Width; level.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(Math.Max(0, full * v), TimeSpan.FromSeconds(.08))); System.Windows.Automation.AutomationProperties.SetName(win, "Volume " + number.Text + (mute ? ", muted" : ""));
        if (hide == null) { hide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.4) }; hide.Tick += (o, e) => { hide.Stop(); var gone = win; if (gone == null) return; var a = new DoubleAnimation(0, TimeSpan.FromSeconds(.3)); a.Completed += (q, z) => { if (win == gone && !hide.IsEnabled) { win = null; gone.Close(); } }; gone.BeginAnimation(UIElement.OpacityProperty, a); }; }
        hide.Stop(); hide.Start();
    }
}
