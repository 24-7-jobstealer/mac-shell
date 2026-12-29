using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Shapes;
using System.Windows.Threading;

// MacShell's own lock screen: a glass clock, widgets, and nothing happens until the password box is clicked. Windows checks the password, MacShell never keeps it.
// It is only a window, so it never relies on itself: when anything else comes to the front or MacShell ends, the real lock of Windows takes over. That one is also a way in, should this one ever refuse.
static class LockScreen
{
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LogonUser(string user, string domain, string password, int kind, int provider, out IntPtr token);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    public static volatile bool On; public static Action Real = WinL.Lock; public static Func<string, int> Check = Ask; // the last two are only ever changed by tests
    static readonly List<Window> wins = new List<Window>(); static readonly List<Sheet> sheets = new List<Sheet>(); static readonly List<IntPtr> handles = new List<IntPtr>(); static DispatcherTimer guard; static EventWaitHandle sign; static bool asked, locked, listening; static int away, round, wrong; static DateTime since, looked; static IntPtr from, main; static string screens; static Brush paper;

    // set while locked. The watcher process holds it too, so it is still there when MacShell is not
    public static EventWaitHandle Sign() { return new EventWaitHandle(false, EventResetMode.ManualReset, "MacShell.Locked"); }
    static int Ask(string p) { var me = System.Security.Principal.WindowsIdentity.GetCurrent().Name.Split('\\'); IntPtr t; if (LogonUser(me[1], me[0], p, 2, 0, out t)) { CloseHandle(t); return 0; } return Marshal.GetLastWin32Error(); }

    // Going to sleep it comes up first, so it is there on waking. Windows may still ask on its own; then ours goes with that
    public static void Listen()
    {
        WinL.Set(); if (listening) return; listening = true; var ui = Dispatcher.CurrentDispatcher; Microsoft.Win32.SystemEvents.SessionSwitch += (s, e) => ui.BeginInvoke((Action)(() => Switched(e.Reason)));
        Microsoft.Win32.SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode != Microsoft.Win32.PowerModes.StatusChange) ui.Invoke((Action)(() => Slept())); }; // Invoke: Windows waits for this before it sleeps
    }
    static void Slept() { if (!WinL.On && !On) return; if (On) Wait(6); else Open(6); }
    static void Wait(double seconds) { var t = DateTime.UtcNow.AddSeconds(seconds); if (t > since) since = t; away = 0; } // until then other windows may come up; this one only takes the front back // without Win+L the lock of Windows works, and it asks by itself

    public static Action Shown; // told once, when it can be seen, or when Windows has to do it
    static void Tell() { var s = Shown; Shown = null; if (s != null) s(); }
    // patience: for so many seconds, see Wait. After start-up one program after the other opens
    public static void Open() { Open(0); }
    public static void Open(double patience)
    {
        if (On) return; if (!Opt.Get("mac lock screen", false) || !Stage.Hears) { Real(); Tell(); return; } // without the key hook Alt+Tab would work
        try
        {
            from = N.GetForegroundWindow(); Pop.Close(); NowPlaying.End(); if (Quick.Open) Quick.Close(); if (sign == null) sign = Sign(); sign.Set(); On = true; asked = locked = false; away = round = wrong = 0; looked = DateTime.UtcNow; since = DateTime.MinValue; Wait(patience); Banner.Listen();
            if (guard == null) { guard = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(30) }; guard.Tick += (s, e) => Guard(); } guard.Start();
            Cover(patience == 0 && Sheet.Wanted); Front();
        }
        catch (Exception e) { Shell.Log(e); Fail(); }
    }
    // one window for every screen. The old ones go last, so nothing shows in between
    // slide: they come down over the desktop, else they are simply there
    static void Cover(bool slide = false)
    {
        screens = Look.ScreensNow(); var old = wins.ToList(); wins.Clear(); handles.Clear(); sheets.Clear(); var seen = new Dictionary<Rect, Back>(); if (slide) { N.DwmFlush(); N.DwmFlush(); foreach (Rect s in Shell.Screens()) { Back b = Back.Screen(s, true); if (b == null) slide = false; seen[s] = b; } } // twice: a menu that was just closed is still in the picture
        paper = Shell.Scale == 1 ? new ImageBrush(Look.Sharp) { Stretch = Stretch.UniformToFill } : Look.Paper((int)(Look.W * Shell.Scale));
        foreach (Rect s in Shell.Screens().OrderBy(s => s.X == 0 && s.Y == 0))
        {
            bool first = s.X == 0 && s.Y == 0; var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = first, Topmost = true, Title = "Lock screen", Left = s.X, Top = s.Y, Width = s.Width, Height = s.Height, Background = paper, UseLayoutRounding = true }; var sheet = new Sheet(w, s, paper, slide ? seen[s] : null); sheets.Add(sheet);
            w.Closing += (o, e) => e.Cancel = On && wins.Contains(w); if (first) { sheet.Page.Children.Add(Body(sheet)); w.ContentRendered += (o, e) => Tell(); } wins.Add(w); w.Show(); IntPtr h = new WindowInteropHelper(w).Handle; handles.Add(h); sheet.H = h; if (first) main = h; HwndSource.FromHwnd(h).AddHook(NoMenu);
        }
        foreach (var w in old) w.Close(); if (slide) Sheet.Down(sheets.ToList(), () => { });
    }
    static IntPtr NoMenu(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) { if (m == 0x112 && ((int)w & 0xFFF0) == 0xF100) done = true; return IntPtr.Zero; } // Alt alone opens the invisible window menu, which then swallows the typing
    static void Front() { N.Keys(0xE8); N.SetForegroundWindow(main); } // a key of our own: else Windows would not let us
    static void Fail() { asked = true; Real(); Tell(); }
    static void Switched(Microsoft.Win32.SessionSwitchReason r) { if (r == Microsoft.Win32.SessionSwitchReason.SessionUnlock) WinL.Set(); if (!On) return; if (r == Microsoft.Win32.SessionSwitchReason.SessionLock) locked = true; else if (r == Microsoft.Win32.SessionSwitchReason.SessionUnlock && locked) Close(); } // whoever got through the real one needs no second one

    public static void Top() { foreach (IntPtr h in handles) if (Above(h)) N.SetWindowPos(h, (IntPtr)(-1), 0, 0, 0, 0, 0x13); }
    static void Guard()
    {
        if (!On || locked) return; round++; var now = DateTime.UtcNow; if ((now - looked).TotalSeconds > 3) Wait(6); looked = now; // the PC slept: screens and windows take a while to come back
        try
        {
            Top();
            if (asked) { if (round % 17 == 0) Real(); return; } // Windows refuses for a moment while its own full-screen page is up
            if (round % 10 == 0 && Look.ScreensNow() != screens) { Shell.Refresh(); Cover(); Front(); Wait(0); return; } // many screens are gone for a moment on waking
            
            IntPtr f = N.GetForegroundWindow(); if (f == main) { away = 0; return; } bool early = (now - since).TotalSeconds < 1.5; away++; if (N.Pid(f) == N.Me || early) { if (away % 4 == 1) Front(); }
            if (now >= since && Lost(away, early)) Fail();
        }
        catch (Exception e) { Shell.Log(e); Fail(); }
    }
    public static bool Lost(int looks, bool early) { return looks > (early ? 40 : 6); }
    // is another window lying over this one?
    static bool Above(IntPtr h) { for (IntPtr w = N.GetWindow(h, 3); w != IntPtr.Zero; w = N.GetWindow(w, 3)) if (!handles.Contains(w) && N.IsWindowVisible(w) && Big(w) && (N.Pid(w) != N.Me || N.Title(w) != "")) return true; return false; } // our own without a title: tooltips and the like

    static bool Big(IntPtr w) { RECT r; return N.GetWindowRect(w, out r) && r.R - r.L > 2 && r.B - r.T > 2; } // Windows keeps helpers of one pixel on top of everything
    // keys that lead out of here. The rest is typing
    public static bool Blocks(int k, bool ctrl, bool alt) { return k >= 0x5B && k <= 0x5D || k == 0x2C || k == 0xAC || k >= 0xB4 && k <= 0xB7 || alt && (k == 9 || k == 0x1B || k == 0x20 || k == 0x73) || ctrl && k == 0x1B; }

    public static bool Leaving { get; private set; } // unlocked, but the sheets are still on their way up
    static async void Close()
    {
        bool slide = !locked && Sheet.Wanted; var old = wins.ToList(); var move = sheets.ToList(); On = false; guard.Stop(); sign.Reset(); wins.Clear(); handles.Clear(); sheets.Clear(); if (from != IntPtr.Zero) N.SetForegroundWindow(from);
        if (slide) { Leaving = true; try { await Sheet.Up(move); } catch (Exception e) { Shell.Log(e); } finally { Leaving = false; } } // whatever happens, the windows go
        foreach (var w in old) w.Close(); Shell.Tidy();
    }

    // ---- what is on it
    static FrameworkElement Body(Sheet sheet)
    {
        double u = Look.H / 1080; var all = new Grid { Background = Brushes.Transparent, Focusable = true, FocusVisualStyle = null }; all.MouseLeftButtonDown += (s, e) => all.Focus(); // a click beside the box leaves it again
        var day = Look.T("", 24 * u, Brushes.White, true); day.HorizontalAlignment = HorizontalAlignment.Center; day.VerticalAlignment = VerticalAlignment.Top; day.Margin = new Thickness(0, 66 * u, 0, 0); day.Effect = Look.Shadow(8, .5); all.Children.Add(day);
        var clock = new Image { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 92 * u, 0, 0), Effect = Look.Shadow(18, .35) }; all.Children.Add(clock); string shown = "";
        Back sharp = Back.From(Shell.Scale == 1 ? Look.Sharp : Look.Snap(new Border { Width = Look.W, Height = Look.H, Background = paper }, Look.W, Look.H, Shell.Scale), 0, 0), still = Glass.Mode == 0 ? null : Back.Still(sharp); sheet.Hold(still);
        Widgets.Every(all, 1, () => { var n = DateTime.Now; string t = n.ToString(Opt.Get("bar 24 hours", true) ? "HH:mm" : "h:mm"); if (t == shown) return; shown = t; day.Text = n.ToString("dddd, d MMMM"); clock.Source = Glass.Letters(t, 168 * u, 92 * u, sharp); AutomationProperties.SetName(clock, t); });

        all.Children.Add(Person()); all.Children.Add(Box(u));
        double top = 692 * u, wide = Math.Min(Look.W - 60, 1080); var foot = new Border { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 4) }; Action pills = null; pills = () => foot.Child = Notices.Sized(Notices.Pill(Widgets.Modifying ? "Done" : "Modify", () => { Widgets.Modify(!Widgets.Modifying); pills(); }));
        var view = new ScrollViewer { Width = wide, HorizontalAlignment = HorizontalAlignment.Center, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false }; Notices.Host(all, still, new Point()); all.MouseLeftButtonDown += (s, e) => Widgets.Pick(false);
        var board = Widgets.Board(all, still, new Point(), (b, g) => { b.HorizontalAlignment = HorizontalAlignment.Center; b.VerticalAlignment = VerticalAlignment.Bottom; b.Margin = new Thickness(0, 0, 0, Look.H - top + 8); }); // above the widgets, over the clock and the password box, until it is closed
        // tall widgets scroll, the button under them stays
        var s0 = new StackPanel(); s0.Margin = new Thickness(0, top, 0, 0); view.Content = Widgets.Build(Notices.Bend, wide, "lock widgets", null, board, () => new Size(Look.W - 80, top - 40)); pills(); s0.Children.Add(view); s0.Children.Add(foot); foot.SizeChanged += (s, e) => view.MaxHeight = Math.Max(60, Look.H - top - foot.ActualHeight - 6); view.ScrollChanged += (s, e) => Notices.Bend(); view.Loaded += (s, e) => Notices.Bend(); all.Children.Add(s0);
        all.Loaded += (s, e) => all.Focus(); return all;
    }
    static FrameworkElement Box(double u)
    {
        var box = new PasswordBox { FontSize = 14 * u, Background = Brushes.Transparent, Foreground = Brushes.White, CaretBrush = Brushes.White, BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(0), FocusVisualStyle = null }; AutomationProperties.SetName(box, "Password");
        var hint = Look.T("Enter Password", 13.5 * u, Look.C("#C8FFFFFF")); hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0); var arrow = Look.Glyph("\uE72A", 11 * u); arrow.Foreground = Brushes.White; bool busy = false;
        var note = Look.T("", 12.5 * u, Brushes.White, true); note.HorizontalAlignment = HorizontalAlignment.Center; note.Effect = Look.Shadow(6, .6); AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Assertive);
        var shake = new TranslateTransform(); Action enter = null; var go = Look.B(new Border { Width = 24 * u, Height = 24 * u, CornerRadius = new CornerRadius(12 * u), Background = Look.C("#50FFFFFF"), Child = arrow }, () => enter(), "Sign in"); go.Template = Lights.Bare; go.Visibility = Visibility.Hidden; go.Cursor = Cursors.Hand; DockPanel.SetDock(go, Dock.Right);
        enter = async () =>
        {
            if (busy) return; busy = true; string p = box.Password; bool none = p == ""; box.Clear(); note.Text = ""; hint.Text = "Checking\u2026"; int code; try { code = await Task.Run(() => Check(p)); } catch (Exception e) { Shell.Log(e); code = -1; } p = null; busy = false; hint.Text = "Enter Password"; if (!On || locked) return;
            // 1327: an account without a password, which Windows does not let programs sign in
            if (code == 0 || code == 1327 && none) { Close(); return; }
            if (code != 1326 && code != 1327 || ++wrong >= 5) { Fail(); return; } // locked out, expired and the like: Windows explains that better, and after five tries it takes over
            note.Text = "Wrong password"; box.Focus(); shake.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimationUsingKeyFrames { KeyFrames = new DoubleKeyFrameCollection { new LinearDoubleKeyFrame(-10 * u, KeyTime.FromPercent(.15)), new LinearDoubleKeyFrame(10 * u, KeyTime.FromPercent(.35)), new LinearDoubleKeyFrame(-7 * u, KeyTime.FromPercent(.55)), new LinearDoubleKeyFrame(5 * u, KeyTime.FromPercent(.75)), new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)) }, Duration = TimeSpan.FromSeconds(.4) });
        };
        box.PasswordChanged += (s, e) => { bool any = box.SecurePassword.Length > 0; hint.Visibility = any ? Visibility.Collapsed : Visibility.Visible; go.Visibility = any ? Visibility.Visible : Visibility.Hidden; if (any) note.Text = Keyboard.IsKeyToggled(Key.CapsLock) ? "Caps Lock is on" : ""; };
        box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; enter(); } }; box.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; box.Clear(); note.Text = ""; } };
        var field = new Grid(); field.Children.Add(hint); field.Children.Add(box); var row = new DockPanel { Margin = new Thickness(13 * u, 0, 4 * u, 0) }; row.Children.Add(go); row.Children.Add(field);
        var pill = new Border { Width = BoxWide * u, Height = BoxHigh * u, CornerRadius = new CornerRadius(BoxHigh * u / 2), Background = Look.C("#50FFFFFF"), BorderBrush = Look.Rim(.6), BorderThickness = new Thickness(1), Child = row, Cursor = Cursors.IBeam, RenderTransform = shake }; pill.MouseLeftButtonDown += (s, e) => { e.Handled = true; box.Focus(); };
        var other = Look.B(Look.T("Use the Windows sign-in", 12 * u, Look.C("#E0FFFFFF")), Fail, "Use the Windows sign-in"); other.HorizontalAlignment = HorizontalAlignment.Center; other.Margin = new Thickness(0, 5 * u, 0, 0); other.Cursor = Cursors.Hand; other.ToolTip = "For a PIN, fingerprint or face"; other.Effect = Look.Shadow(6, .6);
        var s0 = new StackPanel { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, (BoxY - BoxHigh / 2) * u, 0, 0) }; s0.Children.Add(pill); s0.Children.Add(other); s0.Children.Add(note); return s0;
    }

    // ---- picture and name, where Windows has them on its sign-in page, from the top on a screen 1080 high: nothing jumps when that one takes over
    const double FaceY = 408, FaceSize = 120, NameY = 538; const double BoxY = 601, BoxWide = 296, BoxHigh = 32;
    static readonly Func<double, Effect> shade = u => new DropShadowEffect { BlurRadius = 8 * u, ShadowDepth = 0, Opacity = .45 };
    static T Put<T>(T e, double middle, double high) where T : FrameworkElement { e.Height = high; e.HorizontalAlignment = HorizontalAlignment.Center; e.VerticalAlignment = VerticalAlignment.Top; e.Margin = new Thickness(0, middle - high / 2, 0, 0); return e; }
    static Grid Person()
    {
        double u = Look.H / 1080; var round = Profile.Face(FaceSize * u); round.Effect = shade(u); Put(round, FaceY * u, FaceSize * u);
        var name = Put(new TextBlock { Text = Profile.Name, FontFamily = Look.Text, FontSize = 28 * u, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Effect = shade(u) }, NameY * u, 38 * u); var all = new Grid(); all.Children.Add(round); all.Children.Add(name); return all;
    }
}
