using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: System.Reflection.AssemblyTitle("MacShell")]

static class Shell
{
    public const string Version = "2.2", Name = "MacShell"; static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
    static readonly List<Overlay> bars = new List<Overlay>();
    public static IntPtr Filled; // the app in front, if it fills a whole screen
    static Overlay dockWin; static Dock2 dock; static bool dockFull; static DateTime dockHeld, dockUntil; // a fullscreen app is on the main screen; since when the pointer rests at the bottom there; until when the dock is still sliding away
    static List<Win> wins = new List<Win>();
    static string screens, look, docks, tops, rest, paper = ""; static int tick;
    public static IntPtr Active; // the user's window in front, never one of ours

    public static void Log(Exception e) { try { File.AppendAllText(Path.Combine(Dir, "error.log"), DateTime.Now + "  " + e + "\r\n"); } catch (IOException) { } }
    public static void Say(string s) { Black.Hide(); MessageBox.Show(s, "MacShell", MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK, MessageBoxOptions.DefaultDesktopOnly); }
    public static bool Ask(string s) { return MessageBox.Show(s, "MacShell", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel, MessageBoxOptions.DefaultDesktopOnly) == MessageBoxResult.OK; }

    // file names as arguments; a drive such as C:\ needs its last backslash doubled
    public static string Quote(string[] files) { return string.Join(" ", files.Select(f => "\"" + f + (f.EndsWith("\\") ? "\\" : "") + "\"")); }
    public static void Run(string file, string args = "")
    {
        Leave(() =>
        {
            try { Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception e) { if (e.NativeErrorCode != 1223) Say("Could not open " + file + ".\n" + e.Message); }
            catch (FileNotFoundException e) { Say("Could not open " + file + ".\n" + e.Message); }
        });
    }
    // opens something from over a fullscreen app. A game that folds up without the keyboard hands the front to just any window while it does, so it goes first
    public static void Leave(Action go)
    {
        IntPtr g = Filled; if (!Pop.Over || bars.Count == 0) { go(); return; } Action front = () => { N.Keys(0xE8); N.SetForegroundWindow(bars[0].H); }; front(); int n = 0; // a key of our own: else Windows would not let us
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) }; t.Tick += (s, e) => { if (++n < 10 && !N.IsIconic(g)) return; t.Stop(); front(); go(); }; t.Start();
    }

    // called by Black, where the program starts
    public static int Main(string[] a)
    {
        string mode = a.Length > 0 ? a[0] : "";
        if (mode == "--watch") { Taskbar.Watch(int.Parse(a[1])); return 0; }
        if (mode == "--restore") { Taskbar.Restore(); return 0; }
        if (mode == "--winl") return WinL.Allow(a.Length > 1 ? a[1] : "");
        if (mode == "--selftest") return SelfTest();
        if (mode == "--render") { Render(a[1]); return 0; }

        bool first, login = mode == "--login", early = login && Black.On;
        using (var one = new Mutex(true, "MacShell.SingleInstance", out first))
        {
            if (!first && login) return 0; if (!first) { IntPtr there = N.FindWindowEx(IntPtr.Zero, IntPtr.Zero, null, "Menu bar"); if (there == IntPtr.Zero) Say("MacShell is already running."); else { N.AllowSetForegroundWindow(-1); N.PostMessage(there, 0x312, (IntPtr)6, IntPtr.Zero); } return 1; } // opening it again shows the settings
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => { Log(e.Exception); e.Handled = true; app.Shutdown(1); Say("MacShell hit a problem and closed. The details are in error.log."); };
            app.SessionEnding += (s, e) => Quit();
            try
            {
                Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--watch " + N.Me) { UseShellExecute = false });
                Action start = () =>
                {
                    Listed(); Apps.First(); Apps.LoadPins(); WinSettings.Load(); Taskbar.Hide();
                    Build(); LockScreen.Top(); AddTray();
                    Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s, e) => app.Dispatcher.BeginInvoke((Action)Refresh);
                    Microsoft.Win32.SystemEvents.UserPreferenceChanged += (s, e) => app.Dispatcher.BeginInvoke((Action)Refresh);
                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) }; t.Tick += (s, e) => Tick(); t.Start(); if (login) Black.Calm(); if (early) { Black.Note("dock and bar"); Black.Save(); }
                };
                if (early) { Black.Note("loaded"); Look.Load(); Black.Note("wallpaper"); Stage.Hear(); LockScreen.Listen(); LockScreen.Shown = () => { Black.Hide(); Black.Note("lock screen"); AtStart.Then(() => Taskbar.There, start); }; LockScreen.Open(90); } else start(); // Windows' own desktop may not be there yet
                app.Run();
            }
            catch (Exception e) { Log(e); Say("MacShell could not start.\n" + e.Message); }
            finally { PutBack(); }
            N.End();
        }
        return 0;
    }

    // screens in WPF units
    // shortcut: assumes every screen uses the same scaling as the main one; needs a per-monitor DPI manifest for mixed scaling
    public static double Scale { get { return System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width / SystemParameters.PrimaryScreenWidth; } }
    public static IEnumerable<Rect> Screens() { return System.Windows.Forms.Screen.AllScreens.Select(s => new Rect(s.Bounds.X / Scale, s.Bounds.Y / Scale, s.Bounds.Width / Scale, s.Bounds.Height / Scale)); }

    static void Build()
    {
        Look.Load(); Note();
        foreach (Rect s in Screens()) { var b = new Overlay(new Grid(), s.X, s.Y, s.Width, 28, "Menu bar"); b.Show(); bars.Add(b); if (HideBar) { b.Away = true; b.Slide.Y = -60; } }
        dockWin = new Overlay(new Grid(), 0, Look.H - Dock2.WinH, Look.W, Dock2.WinH, "Dock"); dockWin.Show();
        FillBars(); FillDock(wins.Count + Apps.Pins.Count); Reserve();
        IntPtr h = bars[0].H; foreach (var b in bars) HwndSource.FromHwnd(b.H).AddHook(Hotkeys); // on all: a second start of MacShell writes to whichever bar it finds
        N.RegisterHotKey(h, 1, 3, 0x51); if (!N.RegisterHotKey(h, 2, 9, 0x20)) Log(new Exception("Win+Alt+Space is taken by another app, so search only opens with a click")); Stage.Listen(h); Banner.Listen(); Island.Listen(); LockScreen.Listen(); // Ctrl+Alt+Q, Win+Alt+Space (Claude uses Ctrl+Alt+Space)
        tick = 0; Tick();
    }
    // what everything on the screen was last drawn from
    static void Note()
    {
        screens = Look.ScreensNow(); look = Look.Signature(); docks = Opt.Some("dock ", "hide dock", "windows under dock", "dark icons"); tops = Opt.Some("bar ", "hide menu bar"); rest = Opt.All;
        MacButtons = Opt.Get("mac window buttons", true); under = Opt.Get("windows under dock", false);
    }
    // the windows of the bars and the dock stay and only get new contents, so nothing else on the screen moves
    static void FillBars()
    {
        Bar.Forget(); Bar.Measure(); int i = 0;
        foreach (Rect s in Screens()) { if (i == bars.Count) break; var b = bars[i++]; var c = Bar.Build(s); c.RenderTransform = b.Slide; b.Height = Bar.Height; b.Content = c; }
    }
    static void FillDock(int icons)
    {
        if (dock != null) dock.End(); Dock2.Measure(icons); dock = new Dock2(); dock.Update(wins); dockWin.Top = Look.H - Dock2.WinH; dockWin.Height = Dock2.WinH; dockWin.Content = dock.Root; standing = "";
        if (!Taskbar.UserHides && under) dock.Float();
    }
    static bool resizing;
    public static void Resize(int icons) { if (resizing) return; resizing = true; Application.Current.Dispatcher.BeginInvoke((Action)(() => { resizing = false; if (back || dockWin == null) return; FillDock(icons); ReserveSoon(); })); } // icons came or went and the dock no longer fits

    // the room at the edges that windows keep free. Every change makes Windows move them all, so while a slider is being dragged this waits
    static readonly Dictionary<IntPtr, double> kept = new Dictionary<IntPtr, double>(); static DispatcherTimer settle;
    static void Reserve()
    {
        foreach (var b in bars) Reserve(b, HideBar ? 0 : Bar.Height); Reserve(dockWin, Taskbar.UserHides || under ? 0 : Dock2.Strip); // a dock that stays gets its own space, so windows end above it, unless they may go under
        Island.Raise(); // the bar was put on top again
    }
    static void Reserve(Overlay b, double size)
    {
        double had; kept.TryGetValue(b.H, out had); if (had == size) return;
        if (size == 0) { Strip(b, 1); kept.Remove(b.H); } else { Strip(b, had == 0 ? 0 : 3); kept[b.H] = size; }
    }
    static void ReserveSoon()
    {
        if (settle == null) { settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) }; settle.Tick += (s, e) => { settle.Stop(); if (!back && dockWin != null) Reserve(); }; }
        settle.Stop(); settle.Start();
    }

    static System.Windows.Forms.NotifyIcon tray;
    static void AddTray()
    {
        var bmp = new System.Drawing.Bitmap(32, 32);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.FillRectangle(System.Drawing.Brushes.White, 1, 3, 30, 5); g.FillRectangle(System.Drawing.Brushes.White, 1, 19, 30, 11); // a menu bar and a dock
            foreach (int x in new[] { 5, 13, 21 }) g.FillRectangle(System.Drawing.Brushes.DodgerBlue, x, 21, 6, 7);
        }
        // a plain Windows menu, so quitting works even if the rest of the app misbehaves
        var switches = Switches().Select(i => new System.Windows.Forms.MenuItem(i.Text, (s, e) => { Switches().First(x => x.Text == i.Text).Do(); Refresh(); })).ToArray();
        var menu = new System.Windows.Forms.ContextMenu(new[] { new System.Windows.Forms.MenuItem("Settings\u2026", (s, e) => Settings.Show()), new System.Windows.Forms.MenuItem("Search", (s, e) => Pop.Search()), new System.Windows.Forms.MenuItem("-") }.Concat(switches).Concat(new[] { new System.Windows.Forms.MenuItem("-"), new System.Windows.Forms.MenuItem("Quit MacShell", (s, e) => Quit()) }).ToArray());
        menu.Popup += (s, e) => { foreach (var x in Switches().Zip(switches, (i, m) => new { i, m })) x.m.Checked = x.i.On; };
        System.Drawing.Icon own = null; try { own = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); } catch (ArgumentException) { }
        tray = new System.Windows.Forms.NotifyIcon { Icon = own ?? System.Drawing.Icon.FromHandle(bmp.GetHicon()), Text = "MacShell", ContextMenu = menu, Visible = true };
        var show = typeof(System.Windows.Forms.NotifyIcon).GetMethod("ShowContextMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        tray.MouseUp += (s, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left) show.Invoke(tray, null); }; // left click opens it too
    }

    // where the red part for the island goes on this screen. stands: the dock is there and turns into it
    public static Rect Floor(Rect s, out bool stands) { stands = s.X == 0 && s.Y == 0 && dockWin.IsVisible && !dock.Hidden && !Taskbar.UserHides; return DropZone.Place(s, dock.Area.Width, Dock2.PanelH, stands ? dock.Foot : Dock2.Below); }
    public static void DockGives(bool way) { dock.Give(way); }
    public static bool HideBar { get { return Opt.Get("hide menu bar", false); } }
    public static bool MacButtons; static bool under;
    public static void Flip(string name, bool now) { Opt.Set(name, !now); Refresh(); }
    static IEnumerable<Item> Switches() // in the tray menu
    {
        bool hides = Taskbar.UserHides, goes = Opt.Get("windows under dock", false);
        return new[] {
            new Item { Text = "Automatically Hide Dock", On = hides, Do = () => Opt.Set("hide dock", !hides) },
            new Item { Text = "Let Windows Go Under Dock", On = goes, Do = () => { Opt.Set("windows under dock", !goes); if (!goes) Opt.Set("hide dock", false); } }, // means a dock that stays
            new Item { Text = "Automatically Hide Menu Bar", On = HideBar, Do = () => Opt.Set("hide menu bar", !HideBar) },
            new Item { Text = "Mac Window Buttons", On = MacButtons, Do = () => Opt.Set("mac window buttons", !MacButtons) },
            new Item { Text = "Stage Manager for Alt+Tab", On = Opt.Get("stage manager", true), Do = () => Opt.Set("stage manager", !Opt.Get("stage manager", true)) },
            new Item { Text = "Mac Notification Pop-ups", On = Opt.Get("mac popups", true), Do = () => Opt.Set("mac popups", !Opt.Get("mac popups", true)) },
            new Item { Text = "Windows Key Opens Search", On = Opt.Get("windows key search", true), Do = () => Opt.Set("windows key search", !Opt.Get("windows key search", true)) },
            new Item { Text = "Dark Icons", On = Look.DarkIcons, Do = () => Opt.Put("icon style", Look.DarkIcons ? "default" : "dark") },
            new Item { Text = "Start with Windows", On = AutoStart, Do = () => AutoStart = !AutoStart } };
    }

    public static void Refresh()
    {
        if (dockWin == null || back) return; string s0 = screens, l0 = look, d0 = docks, t0 = tops, r0 = rest; bool buttons = MacButtons; Note();
        if (s0 != screens)
        {
            Pop.Close(); NowPlaying.End(); Live.Rest(); Lights.Clear(); foreach (var b in bars) { Strip(b, 1); b.Close(); } bars.Clear(); Strip(dockWin, 1); dockWin.Close(); kept.Clear();
            Build(); return;
        }
        bool all = l0 != look; if (!all && r0 == rest && d0 == docks && t0 == tops) return;
        if (all) { Pop.Close(); Look.Load(); Settings.Redraw(); }
        if (all || t0 != tops) FillBars(); if (all || d0 != docks) FillDock(dock.Items.Count);
        bool circles = Lights.Changed(); if (all || buttons != MacButtons || circles) Lights.Clear(); if (circles && !all) Settings.Redraw();
        Stage.Listen(bars[0].H); Banner.Listen(); Island.Listen(); LockScreen.Listen(); ReserveSoon(); Tidy(); tick = 0;
    }
    // pictures live outside what .NET counts, so after many redraws it would let hundreds of megabytes lie around. Once nothing has changed for two seconds
    static DispatcherTimer tidy;
    public static void Tidy()
    {
        if (tidy == null) { tidy = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(2) }; tidy.Tick += (s, e) => { tidy.Stop(); System.Threading.Tasks.Task.Run(() => { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }); }; }
        tidy.Stop(); tidy.Start();
    }

    // search takes the keyboard before it opens: what is typed meanwhile then waits for it, and typing elsewhere cannot make Windows refuse it the front
    static IntPtr Hotkeys(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done)
    {
        if (m == 0x47 && (Marshal.ReadInt32(l, 2 * IntPtr.Size + 16) & 4) == 0) Island.Above(h); // the bar went up or down among the windows
        if (m == 0x312) { done = true; if (LockScreen.On) return IntPtr.Zero; int id = (int)w; if (id == 1) Quit(); else if (id == 6) Settings.Show(); else if (id == 2 || id == 5) { if (!Pop.IsOpen && !Pop.Over) { Pop.From = N.GetForegroundWindow(); N.SetForegroundWindow(h); } Pop.Search(); } else Stage.Open(id == 4); }
        return IntPtr.Zero;
    }

    // asks Windows to keep the top strip free (0) or gives it back (1), so maximized windows sit under the bar
    static void Strip(Overlay b, int msg)
    {
        bool top = b != dockWin; var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = b.H, uCallbackMessage = 0x8001, uEdge = top ? 1 : 3 };
        if (msg != 3) N.SHAppBarMessage(msg, ref d); // 3: it has a strip already, only the size changes
        if (msg == 1) return;
        double k = Scale; int size = (int)((top ? Bar.Height : Dock2.Strip) * k); d.rc = new RECT { L = (int)(b.Left * k), T = (int)(b.Top * k), R = (int)((b.Left + b.Width) * k), B = (int)((b.Top + b.Height) * k) };
        N.SHAppBarMessage(2, ref d); if (top) d.rc.B = d.rc.T + size; else d.rc.T = d.rc.B - size; N.SHAppBarMessage(3, ref d);
        if (top) N.SetWindowPos(b.H, (IntPtr)(-1), d.rc.L, d.rc.T, d.rc.R - d.rc.L, d.rc.B - d.rc.T, 0x10);
    }

    public static bool Covers(RECT w, Rect screen) { return w.L <= screen.Left && w.T <= screen.Top && w.R >= screen.Right && w.B >= screen.Bottom; }

    static void Tick()
    {
        if (back || LockScreen.On || LockScreen.Leaving) return;
        double k = Scale; IntPtr f = N.GetForegroundWindow();
        bool ours = f != Settings.H && N.Pid(f) == N.Me; string cls = N.Class(f);
        bool desktop = cls == "Progman" || cls == "WorkerW" || f == IntPtr.Zero;
        bool system = cls == "Windows.UI.Core.CoreWindow" || cls == "XamlExplorerHostIslandWindow" || cls.StartsWith("Shell_") || cls.StartsWith("TopLevelWindowFor");
        if (!ours && !system) { Active = desktop ? IntPtr.Zero : f; Stage.Used(Active); }
        RECT r = Active == IntPtr.Zero ? new RECT() : N.Bounds(Active);
        var a = new RECT { L = (int)(r.L / k), T = (int)(r.T / k), R = (int)(r.R / k), B = (int)(r.B / k) };

        // step aside for fullscreen games and videos
        POINT p; N.GetCursorPos(out p); var m = new Point(p.X / k, p.Y / k); bool edge = false;
        int i = 0; bool gameOnMain = false, full0 = false; IntPtr fills = IntPtr.Zero;
        foreach (Rect s in Screens())
        {
            bool song = NowPlaying.On(s), full = song || Active != IntPtr.Zero && !N.IsIconic(Active) && Covers(a, s) && !(N.IsZoomed(Active) && (N.GetWindowLong(Active, -16) & 0xC00000) == 0xC00000); // maximized is not fullscreen
            if (i < bars.Count) { var b = bars[i++]; Visible(b, MenuBar(b, s, m, full)); }
            if (Island.On(s)) { bool over = full && Opt.Get("island fullscreen", false); Visible(Island.Me.Win, (!full || over) && !song && Island.Me.Here); if (over && !song && tick % 10 == 0 && !Stage.Showing) Island.Raise(); } Island.Fit(); // a game that comes to the front may put itself on top
            if (full && !song) fills = Active; if (s.X == 0 && s.Y == 0) gameOnMain = full; if (full && s.Contains(m)) full0 = true;
            edge |= !full && m.X >= s.Left && m.X < s.Right && m.Y >= s.Bottom - 2 && m.Y <= s.Bottom;
        }
        Filled = fills; Corners.Tick(p, !(full0 && Active != IntPtr.Zero));
        TaskbarHold(edge && !Island.Held, p, system && !cls.StartsWith("Shell_"), cls.StartsWith("Shell_"));

        // with auto-hide on, the dock comes out at the bottom edge, above the Windows taskbar
        Rect area = dock.Area;
        double up = Taskbar.Raised((int)(Look.H * k)) / k; var reach = new Rect(area.X - 10, area.Y - up - 30, area.Width + 20, area.Height + up + 30);
        bool floor = m.X >= 0 && m.X < Look.W && m.Y <= Look.H && m.Y >= Look.H - Math.Max(2, up), starts = gameOnMain && !dockFull, may = Opt.Get("fullscreen dock", true); dockFull = gameOnMain; var now0 = DateTime.UtcNow;
        // over a fullscreen app it comes like the menu bar does: once the pointer has rested at the edge, or with search. Many apps, not only games, fill the screen without a normal window frame
        if (!floor || !gameOnMain || System.Windows.Forms.Control.MouseButtons != System.Windows.Forms.MouseButtons.None) dockHeld = now0;
        bool wanted = BarDown(Taskbar.UserHides, gameOnMain, dock.Hidden, floor, floor || reach.Contains(m), (now0 - dockHeld).TotalSeconds) || Pop.IsOpen || Peek.IsOpen || dock.Dragging || dock.Calling && !gameOnMain;
        bool hide = (gameOnMain || Taskbar.UserHides) && (Island.Held || !wanted) || gameOnMain && !may || starts, comes = dock.Hidden && !hide;
        if (gameOnMain) { standing = ""; if (comes) dock.Fill(null, 0); if (hide && !dock.Hidden) dockUntil = starts ? now0 : now0.AddSeconds(.5); } // no strip over an app that keeps the whole screen, and nothing slides over a game that just starts
        if (comes) dock.SetBehind(Back.Screen(dock.Wide) ?? Look.Clear);
        dock.Place(hide, up); Visible(dockWin, !gameOnMain || !hide || now0 < dockUntil); if (gameOnMain && comes) Island.Raise();
        if (!Taskbar.UserHides && !under && !gameOnMain) Blend(k, up);

        if (tick++ % 5 != 0) return; WinL.Set(); if (Taskbar.UserHides || under) standing = "";
        if (!Taskbar.Shown) Taskbar.Conceal();
        string now = N.Wallpaper(); bool other = now != paper; paper = now; // the Settings app changes the wallpaper without telling anyone
        if (Taskbar.TurnedOff() || other) { Refresh(); return; }
        wins = Apps.Windows(); dock.Update(wins); Lights.Sync(wins);
        Bar.Tick(Screens().Select(s => { Win w = Front(s); return w != null ? w.App.Name : "Desktop"; }).ToList());
    }
    static bool On(System.Windows.Forms.Screen x, Rect s) { return x.Bounds.X / Scale == s.X && x.Bounds.Y / Scale == s.Y; }
    // the window each menu bar speaks for: the last used one that is showing on its own screen
    static Win Front(Rect s) { return wins.Where(w => !N.IsIconic(w.H) && On(System.Windows.Forms.Screen.FromHandle(w.H), s)).OrderBy(w => Stage.Age(w.H)).FirstOrDefault(); }
    // with auto-hide on, the bar drops over whatever is there at the top edge and leaves with the pointer, like the dock
    // Over a fullscreen app it comes once the pointer has rested at the edge. It only lies on top: the app keeps its size and resolution. Returns whether there is something of it to see
    // shortcut: a game in exclusive fullscreen draws over everything, so there it stays unseen; borderless and normal Windows 11 fullscreen work
    static bool MenuBar(Overlay b, Rect s, Point m, bool full)
    {
        var now = DateTime.UtcNow; bool inside = m.X >= s.Left && m.X < s.Right && m.Y >= s.Top, edge = inside && m.Y <= s.Top + 1;
        if (full != b.Full) { b.Full = full; if (full || !HideBar) { b.Away = full; b.Until = now; b.Slide.BeginAnimation(TranslateTransform.YProperty, null); b.Slide.Y = full ? -Bar.Height : 0; } }
        if (!edge || !full || !Opt.Get("fullscreen bar", true) || System.Windows.Forms.Control.MouseButtons != System.Windows.Forms.MouseButtons.None) b.Held = now;
        bool want = BarDown(HideBar, full, b.Away, edge, inside && m.Y < s.Top + Bar.Height + 4 || Pop.IsOpen, (now - b.Held).TotalSeconds);
        if (want != b.Away) return !full || !b.Away || now < b.Until;
        b.Away = !b.Away; b.Until = now.AddSeconds(.5); if (!b.Away) { b.Topmost = false; b.Topmost = true; }
        b.Slide.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(b.Away ? -Bar.Height : 0, TimeSpan.FromSeconds(.5)) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } }); return true;
    }
    public static bool BarDown(bool hides, bool full, bool away, bool edge, bool near, double held) { return !hides && !full || (away ? edge && (!full || held >= .7) : near); }

    // the real taskbar comes out after the pointer has rested on the bottom edge for a while, and goes a second after the pointer has left it
    public static readonly TimeSpan Hold = TimeSpan.FromSeconds(2.5);
    static DateTime? since, left; static bool seen, pushed;
    static void TaskbarHold(bool edge, POINT p, bool flyout, bool focused)
    {
        DateTime now = DateTime.UtcNow;
        if (!Taskbar.Shown)
        {
            if (!edge) since = null; else if (since == null) since = now;
            if (since == null || now - since < Hold) return;
            seen = pushed = false; left = null; since = now; Taskbar.Show(p); return;
        }
        seen |= Taskbar.AnyRaised();
        if (!seen && !pushed && edge && now - since > TimeSpan.FromMilliseconds(700)) { pushed = true; N.Keys(0x5B, 0x54); } // Win+T makes it slide out when the wiggle did not
        if (edge || flyout || Taskbar.Under(p)) { left = null; return; }
        if (left == null) left = now;
        if (now - left < TimeSpan.FromSeconds(1)) return;
        since = null; Taskbar.Conceal();
        if (focused && Active != IntPtr.Zero) N.SetForegroundWindow(Active);
    }
    // which windows stand on the dock's strip, and the colour they mostly end in
    static string standing = "";
    static void Blend(double k, double up)
    {
        int y = (int)((Look.H - Dock2.Strip) * k), w = (int)(Look.W * k); double bar = Taskbar.Shown ? Math.Max(up, 48) : 0;
        var on = wins.Where(x => N.IsWindowVisible(x.H) && !N.IsIconic(x.H)).Select(x => new { x.H, R = N.Bounds(x.H) }).Where(x => Math.Abs(x.R.B - y) <= 2 && x.R.L < w && x.R.R > 0).OrderBy(x => x.R.L).ToList();
        int reach = 0; foreach (var x in on) if (x.R.L <= reach + 8) reach = Math.Max(reach, x.R.R); // gaps between snapped windows are fine
        if (reach < w - 8) { standing = ""; dock.Fill(null, bar); return; }
        string now = string.Join(",", on.Select(x => x.H)); dock.Fill(standing == "" ? null : shown, bar);
        if (now == standing && tick % 5 != 0 || dock.Busy || Pop.IsOpen) return;
        for (int x = 20; x < w; x += 60) { IntPtr at = N.At(new POINT { X = x, Y = y - 4 }); if (!on.Any(o => o.H == at)) return; } // something floats over the edge: keep the last colours
        var raw = Back.Row(0, y - 4, w); if (raw == null) return;
        if (standing == "" || last == null || !raw.SequenceEqual(last)) { last = raw; main = Back.Most(raw, now == standing ? main : null); shown = new[] { Back.Neutral(main.Value) }; }
        standing = now; dock.Fill(shown, bar);
    }
    static int[] last, shown; static int? main;

    static void Visible(Overlay o, bool v) { if (o.IsVisible == v) return; if (v) { o.Show(); o.Topmost = false; o.Topmost = true; } else o.Hide(); }

    // asks windows to close. One that is still there a moment later wants something first, usually to save, and its icon in the dock jumps until the user looks
    public static void Close(IEnumerable<Win> which)
    {
        var all = which.Select(w => w.H).ToList(); foreach (var h in all) Command(h, 0xF060);
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; t.Tick += (s, e) => { t.Stop(); if (dock != null) dock.Call(all.Where(Waits).ToList()); }; t.Start();
    }
    public static bool Waits(IntPtr h) { return N.IsAppWindow(h) && !N.InFront(h); }

    // Windows blocks normal apps from controlling admin windows, and that protection stays on
    public static void Command(IntPtr h, int cmd)
    {
        if (!N.PostMessage(h, 0x112, (IntPtr)cmd, IntPtr.Zero) && Marshal.GetLastWin32Error() == 5)
            Say("\u201C" + N.Title(h) + "\u201D runs as administrator, so Windows only lets you control it with its own buttons.");
    }
    public static void Raise(IntPtr h) { Leave(() => { if (N.IsIconic(h)) Command(h, 0xF120); N.SetForegroundWindow(h); }); }

    // to the front, on the screen it was picked from. admin windows and ones that hang cannot be moved, so they come forward where they are
    static void Bring(IntPtr h, Rect s)
    {
        var to = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(x => On(x, s));
        if (to == null || On(System.Windows.Forms.Screen.FromHandle(h), s) || !N.MoveTo(h, to)) Raise(h); else N.SetForegroundWindow(h);
    }

    static void Snap(IntPtr h, bool left)
    {
        if (N.IsZoomed(h)) Command(h, 0xF120);
        N.SetForegroundWindow(h); N.Keys(0x5B, (byte)(left ? 0x25 : 0x27)); // Windows' own snapping
    }

    static Item I(string t, Action a, string key = null) { return new Item { Text = t, Do = a, Key = key }; }
    static Item R(string t, string file, string args = "") { return I(t, () => Run(file, args)); }

    public static IEnumerable<Item> SystemMenu()
    {
        return new[] {
            R("About This PC", "ms-settings:about"), null,
            I("MacShell Settings\u2026", () => Settings.Show()), R("Windows Settings\u2026", "ms-settings:"), R("Microsoft Store\u2026", "ms-windows-store:"), null,
            R("Force Quit (Task Manager)\u2026", "taskmgr.exe"), null,
            // no question first. Nothing is forced, so Windows still waits for an app with unsaved work
            I("Sleep", () => N.SetSuspendState(false, false, false)),
            I("Restart", () => Run("shutdown.exe", "/r /t 0")),
            I("Shut Down", () => Run("shutdown.exe", "/s /t 0")), null,
            I("Lock Screen", LockScreen.Open, "Win+L"),
            I("Log Out", () => N.ExitWindowsEx(0, 0)), null, I("Quit and Return to Windows", Quit, "Ctrl+Alt+Q") };
    }

    public static IEnumerable<Item> AppMenu(Rect s)
    {
        Win front = Front(s); App mine = front == null ? null : front.App;
        if (mine == null) return new[] { R("Open File Explorer", "explorer.exe") };
        var group = wins.Where(w => w.App.Launch == mine.Launch && w.App.Name == mine.Name).ToList();
        return new[] {
            I("Hide " + mine.Name, () => group.ForEach(w => Command(w.H, 0xF020))),
            I("Hide Others", () => wins.Except(group).Where(w => !N.IsIconic(w.H)).ToList().ForEach(w => Command(w.H, 0xF020))), null,
            I("Quit " + mine.Name, () => Close(group), "Alt+F4") };
    }

    public static IEnumerable<Item> GoMenu()
    {
        return new[] { R("Home", "shell:UsersFilesFolder"), R("Desktop", "shell:Desktop"), R("Documents", "shell:Personal"), R("Downloads", "shell:Downloads"), R("Pictures", "shell:My Pictures"), R("Music", "shell:My Music"), R("Videos", "shell:My Video"), null,
            R("This PC", "shell:MyComputerFolder"), R("Network", "shell:NetworkPlacesFolder"), I("Applications", Pop.Launcher) };
    }

    public static IEnumerable<Item> WindowMenu(Rect s)
    {
        var l = new List<Item>(); Win front = Front(s); IntPtr h = front == null ? IntPtr.Zero : front.H;
        if (front != null)
            l.AddRange(new[] { I("Minimize", () => Command(h, 0xF020)), I("Zoom", () => Command(h, N.IsZoomed(h) ? 0xF120 : 0xF030)), I("Close", () => Command(h, 0xF060), "Alt+F4"), null,
                I("Tile Left", () => Snap(h, true), "Win+Left"), I("Tile Right", () => Snap(h, false), "Win+Right"), null });
        l.AddRange(new[] { I("Mission Control", () => N.Keys(0x5B, 0x09), "Win+Tab"), I("Show Desktop", () => N.Keys(0x5B, 0x44), "Win+D"), I("New Desktop", () => N.Keys(0x11, 0x5B, 0x44), "Ctrl+Win+D") });
        if (wins.Count > 0) l.Add(null);
        l.AddRange(wins.Take(15).Select(w => new Item { Text = w.Title, On = w.H == h, Do = () => Bring(w.H, s) }));
        return l;
    }

    // real Windows names on purpose, so guides and instructions still match
    public static IEnumerable<Item> ToolsMenu()
    {
        return new[] { R("Settings", "ms-settings:"), R("Control Panel", "control.exe"), null,
            R("Device Manager", "devmgmt.msc"), R("Disk Management", "diskmgmt.msc"), R("Computer Management", "compmgmt.msc"), R("Services", "services.msc"), R("Event Viewer", "eventvwr.msc"), R("Task Manager", "taskmgr.exe"), null,
            R("Network Connections", "ncpa.cpl"), R("System Properties", "sysdm.cpl"), R("System Configuration", "msconfig.exe"), R("System Information", "msinfo32.exe"), R("Registry Editor", "regedit.exe"), R("PowerShell", "powershell.exe"), null,
            R("All Windows Tools\u2026", "control.exe", "admintools") };
    }

    public static IEnumerable<Item> DockMenu(DockItem it)
    {
        var l = new List<Item>(); App a = it.App; int i = Apps.Pins.IndexOf(a);
        l.AddRange(it.Wins.Take(12).Select(w => new Item { Text = w.Title, On = w.H == Active, Do = () => Raise(w.H) }));
        if (l.Count > 0) l.Add(null);
        if (a.CanStart) l.Add(I(it.Wins.Count > 0 ? "New Window" : "Open", a.Start));
        if (i >= 0)
        {
            l.Add(I("Remove from Dock", () => { Apps.Pins.Remove(a); Pinned(); }));
            if (i > 0) l.Add(I("Move Left", () => Move(i, i - 1)));
            if (i < Apps.Pins.Count - 1) l.Add(I("Move Right", () => Move(i, i + 1)));
        }
        else if (a.CanStart) l.Add(I("Keep in Dock", () => { Apps.Pins.Add(a); Pinned(); }));
        if (it.Wins.Count > 0) { l.Add(null); l.Add(I("Quit", () => Close(it.Wins))); }
        return l;
    }
    static void Move(int from, int to) { App a = Apps.Pins[from]; Apps.Pins.RemoveAt(from); Apps.Pins.Insert(to, a); Pinned(); }
    public static void Arrange() { dock.Update(wins); }
    public static void Keep(App a, bool keep) { App had = Apps.Pin(a); if (keep == (had != null)) return; if (keep) Apps.Pins.Add(a); else Apps.Pins.Remove(had); Pinned(); }
    static void Pinned() { Apps.SavePins(); dock.Update(wins); }

    public static void Leave() { Quit(); }
    // the screen the pointer is on
    public static Rect Under() { POINT p; N.GetCursorPos(out p); var m = new Point(p.X / Scale, p.Y / Scale); return Screens().Where(s => s.Contains(m)).DefaultIfEmpty(new Rect(0, 0, Look.W, Look.H)).First(); }
    static void Quit() { Pop.Close(); PutBack(); N.End(); }
    static bool back;
    // done before closing: Windows then asks every program to answer, and waits long for one that is already shutting down
    static void PutBack()
    {
        if (back) return;
        back = true; if (WinL.On && !LockScreen.On) WinL.Free(); if (tray != null) tray.Dispose(); Lights.Clear();
        foreach (var b in bars) Strip(b, 1); if (dockWin != null) Strip(dockWin, 1); Taskbar.Restore();
    }

    static string StartupLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Mac Shell.lnk"); } }
    static string MenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk"); } }
    public static bool AutoStart { get { return Linked(StartupLink); } set { Link(StartupLink, value); if (!value && Opt.Get("lock at start", false)) AtStart.Switch(false); } }
    // an entry in the Start menu makes it an app for Windows too
    public static bool InMenu { get { return Linked(MenuLink); } set { Link(MenuLink, value); Opt.Set("start menu", value); } }
    // added once; after that only the switch in the settings decides
    static void Listed() { try { if (Opt.Text("start menu", "") == "") InMenu = true; } catch (Exception e) { Log(e); } }
    // on only when it starts this very copy, not another one lying around
    static bool Linked(string file) { if (!File.Exists(file)) return false; dynamic l = ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"))).CreateShortcut(file); return string.Equals((string)l.TargetPath, System.Reflection.Assembly.GetExecutingAssembly().Location, StringComparison.OrdinalIgnoreCase); }
    static void Link(string file, bool on)
    {
        if (!on) { if (Linked(file)) File.Delete(file); return; }
        dynamic l = ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"))).CreateShortcut(file); l.TargetPath = System.Reflection.Assembly.GetExecutingAssembly().Location; l.WorkingDirectory = Dir; l.Arguments = file == StartupLink ? "--login" : ""; l.Save();
    }

    // draws the real surfaces into PNG files without opening a window or touching the taskbar
    static void Render(string dir)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        Apps.Load(); Apps.LoadPins(); Look.Load(); wins = Apps.Windows();
        foreach (App a in Apps.All.Concat(wins.Select(w => w.App))) if (a.Launch != "") Apps.LoadIcon(a.Launch);
        Func<UIElement[], Grid> scene = over =>
        {
            var g = new Grid { Width = Look.W, Height = Look.H, Background = new ImageBrush(Look.Sharp) };
            var bar = Bar.Build(new Rect(0, 0, Look.W, Look.H)); bar.Height = Bar.Height; bar.VerticalAlignment = VerticalAlignment.Top; g.Children.Add(bar);
            var d = new Dock2(); d.Update(wins); d.Root.Height = Dock2.WinH; d.Root.VerticalAlignment = VerticalAlignment.Bottom; g.Children.Add(d.Root);
            foreach (var o in over) g.Children.Add(o);
            Look.Snap(g, Look.W, Look.H); d.SetMouse(over.Length == 0 ? Look.W / 2 - 90 : double.NaN);
            return g;
        };
        Func<FrameworkElement, double, double, double, FrameworkElement> at = (body, r, x, y) =>
        { var p = Pop.Panel(body, r, Look.Soft, s => new Point(x, y)); p.Margin = new Thickness(x, y, 0, 0); p.HorizontalAlignment = HorizontalAlignment.Left; p.VerticalAlignment = VerticalAlignment.Top; return p; };
        TextBox t;
        Save(scene(new UIElement[0]), dir, "1 desktop");
        Save(scene(new UIElement[] { at(Pop.MenuBody(ToolsMenu()), 14, 190, 31), at(Center.Body(), 26, Look.W - Center.Width - 8, 31) }), dir, "2 menus");
        Save(scene(new UIElement[] { at(Pop.SearchBody("mac", true, out t), 28, (Look.W - Pop.SearchW) / 2, Look.H * .2) }), dir, "3 search");
        Save(Pop.LauncherBody(out t), dir, "5 launcher");
        Look.DarkIcons = !Look.DarkIcons; Save(scene(new UIElement[0]), dir, "4 " + (Look.DarkIcons ? "dark" : "light") + " icons");
    }
    static void Save(FrameworkElement e, string dir, string name)
    {
        // let icons and system answers arrive, then draw
        var wait = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; t.Tick += (s, a) => { t.Stop(); wait.Continue = false; }; t.Start(); Dispatcher.PushFrame(wait);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(Look.Snap(e, Look.W, Look.H)));
        using (var f = File.Create(Path.Combine(dir, "mac shell " + name + ".png"))) enc.Save(f);
    }

    [System.Runtime.InteropServices.DllImport("msvcrt.dll", EntryPoint = "memcpy", CallingConvention = System.Runtime.InteropServices.CallingConvention.Cdecl)] static extern IntPtr Copy(byte[] to, IntPtr from, IntPtr n);
    static int SelfTest()
    {
        var bad = new List<string>(); Action<bool, string> ok = (v, n) => { if (!v) bad.Add(n); };
        var blender = new App { Name = "Blender", Exe = @"C:\B\blender-launcher.exe", Aumid = "blender" };
        ok(Apps.Match(blender, @"c:\b\BLENDER.exe", ""), "launcher matches its app");
        ok(!Apps.Match(blender, @"C:\Other\blender.exe", ""), "same name elsewhere is another app");
        ok(Apps.Match(blender, "", "BLENDER"), "id match ignores case");
        ok(!Apps.Match(new App(), "", ""), "empty never matches");
        ok(Apps.Identify(@"C:\Windows\System32\mmc.exe", "", "Device Manager").Name == "Device Manager", "admin tools keep their own name");
        ok(!Apps.Identify(@"C:\Windows\System32\mmc.exe", "", "Device Manager").CanStart, "admin tool windows cannot be pinned as a blank mmc");
        ok(Apps.Search(new[] { new App { Name = "Absolute" }, new App { Name = "My Sol" }, new App { Name = "Solitaire" } }, "sol").Select(a => a.Name).SequenceEqual(new[] { "Solitaire", "My Sol", "Absolute" }), "search order");
        ok(Taskbar.ParseState("1") == 1 && Taskbar.ParseState("junk") == 0 && Taskbar.ParseState("99") == 0 && Taskbar.ParseState(null) == 0, "taskbar state file");
        var cells = new[] { 60.0, 60, 60, 17, 60 }; var line = new[] { false, false, false, true, false }; double from;
        ok(Dock2.Layout(cells, line, 100, 200, 0, out from).SequenceEqual(cells) && from == 100, "a flat dock is unchanged");
        bool still = true; for (double x = 100; x <= 357; x += .5) { var l = Dock2.Layout(cells, line, 100, x, 1, out from); double r0 = 100, z0 = from; for (int c = 0; c < 5; c++) { if (x >= r0 && x < r0 + cells[c]) still &= Math.Abs(z0 + (x - r0) / cells[c] * l[c] - x) < .001; r0 += cells[c]; z0 += l[c]; } still &= l[3] == 17; }
        ok(still && Math.Abs(Dock2.Layout(cells, line, 100, 190, 1, out from)[1] - 60 * Dock2.Zoom) < .001, "the spot under the pointer stays put while the dock zooms");
        int page = unchecked((int)0xFF0C0D11), red = unchecked((int)0xFFB01010), white = -1; Func<int, int, int[]> mix = (a, b) => Enumerable.Range(0, 100).Select(i => i < a ? page : i < a + b ? red : white).ToArray();
        ok(Back.Most(mix(55, 45), null) == page && Back.Most(mix(30, 60), page) == page && Back.Most(mix(30, 60), page + 0x010202) == page && Back.Most(mix(30, 60), null) == red && Back.Most(mix(5, 5), page) == white, "the strip takes the main colour and does not jump");
        int calm = Back.Neutral(red); ok(Back.Neutral(page) == page && Back.Neutral(white) == white && (calm >> 16 & 255) - (calm & 255) <= 41 && (calm >> 16 & 255) > (calm & 255), "strong colours are toned down");
        ok(Apps.Family(@"C:\Program Files\WindowsApps\Claude_20.3155.1.0_x64__pzs8\app\claude.exe") == "Claude_pzs8" && Apps.Family(@"C:\Games\a_b\c.exe") == "", "a pinned Store app survives its updates");
        ok(Finder.IsType(".txt") && Finder.IsType(".7z") && !Finder.IsType("txt") && !Finder.IsType(".") && !Finder.IsType(".a b") && !Finder.IsType("..\\x"), "file types in search");
        ok(!Finder.Usable("") && !Finder.Usable(null) && !Finder.Usable("  ") && !Finder.Usable("a|b") && Finder.Usable(Dir), "search skips results without a real file");
        Stage.Used((IntPtr)1); Stage.Used((IntPtr)2); Stage.Used((IntPtr)1); Stage.Used(IntPtr.Zero); ok(Stage.Age((IntPtr)1) == 0 && Stage.Age((IntPtr)2) == 1 && Stage.Age((IntPtr)3) == int.MaxValue, "the switcher remembers what was used last");
        int gm = Glass.Mode; Glass.Mode = 2; ok(Math.Abs(Math.Pow(Look.Cover, Glass.Steep) - Look.Menus) < .0001, "menus are covered as much as their slider says"); Glass.Mode = gm;
        ok(Live.Safe(() => Copy(new byte[64], (IntPtr)64, (IntPtr)64)) != null && Live.Safe(() => { }) == null, "memory that is gone does not end the program");
        foreach (int c in new[] { 0xFFFFFF, 0, 0xFF2010, 0x20C0FF }) { var w = NowPlaying.Soak(Enumerable.Repeat(c, 64).ToArray(), 8, 8, 320, 180); ok(w.Px.Length == 57600 && w.Px.All(p => (.299 * (p >> 16 & 255) + .587 * (p >> 8 & 255) + .114 * (p & 255)) < 112) && .299 * w.Deep.R + .587 * w.Deep.G + .114 * w.Deep.B < 45 && Math.Min(w.Pale.R, Math.Min(w.Pale.G, w.Pale.B)) > 190, "white words show on the colours of a cover " + c.ToString("X6")); }
        { var half = Enumerable.Range(0, 400).Select(i => i % 20 < 10 ? unchecked((int)0xFF2040C0) : unchecked((int)0xFFE0D0A0)).ToArray(); var tiny = System.Windows.Media.Imaging.BitmapSource.Create(20, 20, 96, 96, PixelFormats.Bgr32, null, half, 80); var twice = Upscale.To(tiny, 80); var got80 = new int[80 * 80]; ok(twice.PixelWidth == 80 && Upscale.To(tiny, 24) == tiny, "small covers get larger, others stay"); twice.CopyPixels(got80, 320, 0); Func<int, int, bool> like = (a, b) => Enumerable.Range(0, 3).All(k => Math.Abs((a >> 8 * k & 255) - (b >> 8 * k & 255)) < 26); ok(like(got80[40 * 80 + 12], 0x2040C0) && like(got80[40 * 80 + 68], 0xE0D0A0) && like(got80[40 * 80 + 36], 0x2040C0) && like(got80[40 * 80 + 43], 0xE0D0A0), "and keep their colours, with a sharp edge between them"); }
        { var l = Lyrics.Read("[ar:x]\n[00:05.50]one\n[00:20.00][00:08.25] two \n[00:12.00]\n"); ok(l.Lines.SequenceEqual(new[] { "\u266A", "one", "two", "\u266A", "two" }) && l.At[2] == 8.25 && Lyrics.Read("no times") == null && Lyrics.Now(l.At, 0) == 0 && Lyrics.Now(l.At, 8.24) == 1 && Lyrics.Now(l.At, 99) == 4 && Lyrics.Now(l.At, -1) == -1, "timed lyrics");
          ok(Lyrics.Asks("Band - Song! (prod. x)", "Uploader").SequenceEqual(new[] { "Band Song!", "Song! Uploader" }) && Lyrics.Asks("Song [live] feat. Y", "Band - Topic").SequenceEqual(new[] { "Song Band" }), "what lyrics are looked up with");
          ok(Lyrics.Same("SONG!", "Band!", "Band - Song! (prod. x)", "Uploader") && Lyrics.Same("Song (feat. Y)", "Band\0Y", "song", "BAND") && !Lyrics.Same("Song", "Other", "Band - Song", "Uploader") && !Lyrics.Same("Another", "Band", "Band - Song", "Band"), "only lyrics of the same song"); }
        ok(Lyrics.Bare("{\"lyrics\":\"Paroles de la chanson X par Y\\r\\none\\n\\n\\n\\ntwo\\n\"}").Lines.SequenceEqual(new[] { "one", "", "two" }) && Lyrics.Bare("{\"error\":\"No lyrics found\"}") == null && Lyrics.Bare("<html>") == null, "lyrics from the second service");
        { Func<string, string, int, string, string> rec = (t, a, d, w) => "{\"trackName\":\"" + t + "\",\"artistName\":\"" + a + "\",\"duration\":" + d + ",\"plainLyrics\":\"plain\",\"syncedLyrics\":" + w + "}"; Func<double, Lyrics> pick = d => Lyrics.Pick(Windows.Data.Json.JsonArray.Parse("[" + rec("Wrong", "Band", 100, "\"[00:01.00]no\"") + "," + rec("Song", "Band", 130, "\"[00:01.00]long\"") + "," + rec("Song", "Band", 101, "\"[00:01.00]right\"") + "]"), "Song", "Band", d); ok(pick(100).Lines[0] == "right" && !pick(100).Loose && pick(60).Loose, "the lyrics of the right version, and none for certain when none fits");
          Func<string, double, Lyrics> cut = (t, d) => Lyrics.Pick(Windows.Data.Json.JsonArray.Parse("[" + string.Join(",", new[] { 117, 143, 117 }.Select(x => rec("Song", "Band", x, "\"[00:05.00]a\\n[01:50.00]b\""))) + "]"), t, "Band", d); ok(cut("Song", 143).Loose && !cut("Song", 117).Loose && cut("Song (slowed)", 143).At == null, "times that belong to the song and not to its video");
          var v = Video.Read("[{\"videoID\":\"other\",\"segments\":[{\"segment\":[0,99]}]},{\"videoID\":\"abc\",\"segments\":[{\"segment\":[50,60]},{\"segment\":[0,20]},{\"segment\":[15,25.5]}]}]", "abc", 140); ok(v.Length == 2 && Video.Song(v, 10) == 0 && Video.Song(v, 25.5) == 0 && Video.Song(v, 45.5) == 20 && Video.Song(v, 55) == 24.5 && Video.Song(v, 70) == 34.5 && Video.Read("Not Found", "abc", 1).Length == 0, "the song in a video with breaks");
          { var a = Film.Fit(854, 480, 638, 359); var b = Film.Fit(640, 480, 640, 360); ok(a.L == 0 && a.T == 0 && a.R == 638 && a.B == 359 && b.L == 80 && b.R == 560 && b.T == 0 && b.B == 360, "a video fits in the place of the cover"); }
          { var a = Enumerable.Repeat(0x204060, 8).ToArray(); var b = Enumerable.Repeat(0xE00020, 8).ToArray(); ok(Film.Drift(null, b) == b && Film.Drift(a, b).All(x => x == 0x802040) && Film.Drift(a, a) == null, "the background drifts to the colours of the video"); ok(NowPlaying.Blend(a, b, 0)[0] == a[0] && NowPlaying.Blend(a, b, 1)[0] == b[0] && NowPlaying.Blend(a, b, .5)[0] == 0x802040, "and the glass with it"); ok(Player.Again(3, 1) && !Player.Again(60, 1) && Player.Again(60, 15), "a cover that comes after the title is noticed"); }
          ok(Video.Code("youtube.com/watch?v=abcdefghi-_&list=RDx") == "abcdefghi-_" && Video.Code("https://www.youtube.com/watch?app=x&v=abcdefghi-_") == "abcdefghi-_" && Video.Code("youtube.com/results?search_query=v") == null && Video.Code("evil.com/?u=youtube.com/watch?v=abcdefghi-_") == null, "the code of a video");
          Func<int, int, bool, System.Windows.Media.Imaging.BitmapSource> bars = (w, h, plain) => { int b = (w - h) / 2; var r = new Random(1); return System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, Enumerable.Range(0, w * h).Select(i => plain && (i % w < b || i % w >= w - b) ? 0x3B3033 + r.Next(4) : r.Next(0xFFFFFF)).ToArray(), w * 4); }; var sq = Player.Square(bars(150, 83, true)); ok(sq.PixelWidth == 81 && sq.PixelHeight == 81 && Player.Square(bars(150, 83, false)).PixelWidth == 150 && Player.Square(bars(90, 90, true)).PixelWidth == 90 && Player.Square(bars(1280, 720, true)).PixelWidth > 690, "bars beside a square cover");
          var o = Windows.Data.Json.JsonArray.Parse("[" + rec("SONG!", "Other", 101, "null") + "," + rec("Song", "Long", 130, "null") + "," + rec("Songs", "Near", 100, "null") + ",{\"trackName\":\"Song\",\"artistName\":\"Moe\",\"duration\":null,\"plainLyrics\":\"no length\",\"syncedLyrics\":null}]"); ok(Lyrics.Pick(o, "Song", "Moe", 100).Lines[0] == "no length" && Lyrics.Others(o, "Moe - Song (prod. x)", 100).SequenceEqual(new[] { "Other" }) && Lyrics.Linked(new[] { "x", "Moe (a.k.a. OTHER)" }, "moe", "Other") && !Lyrics.Linked(new[] { "Moe (a.k.a. Other)" }, "moe", "Moe") && !Lyrics.Linked(new[] { "Moe", "Other", "Someother & Moe" }, "Moe", "Other"), "an artist with a second name, only with proof"); }
        ok(Widgets.Columns(new List<double> { 180, 250, 100, 180, 140 }, 3).SequenceEqual(new[] { 1, 0, 2, 2, 1 }) && Widgets.Columns(new List<double> { 50, 60 }, 1).Sum() == 0 && Widgets.Columns(new List<double>(), 2).Length == 0, "previews spread over columns");
        ok(Look.Frost(.5, 0) == 0 && Look.Frost(.3, .5) == .3 && Look.Frost(.1, 1) == 1, "glass slider: clear, normal, solid");
        ok(Live.Same(new[] { 1, 2 }, new[] { 1, 2 }) && !Live.Same(new[] { 1, 2 }, new[] { 1, 3 }) && !Live.Same(new[] { 1 }, null) && !Live.Same(new[] { 1 }, new[] { 1, 2 }), "the glass notices changes behind it");
        int[] soft = null, spare = null; Live.Soften(Enumerable.Range(0, 96 * 41).Select(i => i % 96 < 48 ? 0xC86432 : 0x0A141E).ToArray(), 96, 94, 41, ref soft, ref spare); ok(soft.Length == 24 * 11 && soft[0] == 0xC86432 && soft[263] == 0x0A141E && (soft[11] >> 16) < 0xC8 && (soft[11] >> 16) > 0x0A, "the live blur");
        var trail = Shelf.Trail(@"C:\", @"C:\a\b"); ok(trail.Count == 3 && trail[0] == @"C:\" && Shelf.Trail(@"C:\a\b", @"C:\a\b").Count == 1 && Shelf.Name(trail[0]) == @"C:\", "the way down through folders");
        var inside = Shelf.Read(Environment.GetFolderPath(Environment.SpecialFolder.Windows), false).Items; ok(inside.Count > 5 && inside[0] is DirectoryInfo && inside.SkipWhile(x => x is DirectoryInfo).All(x => x is FileInfo) && Shelf.Read(@"C:\no such folder", false).Note != null, "a folder shows its folders first");
        string wrong; ok(Liquid.Compile(out wrong) != null, "the glass shader: " + wrong); ok(Pour.Compile(out wrong) != null, "the pouring shader: " + wrong);
        ok(Enumerable.Range(1, 40).All(n => Dock2.Pitch(n) * n <= 50.001) && Dock2.Pitch(1) == Dock2.Pitch(7), "a dot for every window fits under its icon");
        ok(Quote(new[] { "C:\\a b.osz", "D:\\" }) == "\"C:\\a b.osz\" \"D:\\\\\"", "files as arguments");
        var one = new System.Drawing.Rectangle(0, 28, 1920, 1000); var two = new System.Drawing.Rectangle(1920, 28, 1280, 700);
        RECT there = N.Shift(new RECT { L = 100, T = 128, R = 900, B = 528 }, one, two), big = N.Shift(new RECT { L = 300, T = 28, R = 1920, B = 1028 }, one, two);
        ok(there.L == 2020 && there.T == 128 && there.R == 2820 && there.B == 528 && big.L == 1920 && big.T == 28 && big.R == 3200 && big.B == 728, "moving a window to another screen");
        var noon = new DateTime(2026, 12, 27, 12, 0, 0); ok(Notices.Ago(noon.AddSeconds(-20), noon) == "now" && Notices.Ago(noon.AddMinutes(-38), noon) == "38m ago" && Notices.Ago(noon.AddHours(-3), noon) == "3h ago" && Notices.Ago(noon.AddHours(-13), noon) == "Yesterday", "the age of a notification");
        ok(Notices.Lead(noon, DayOfWeek.Monday) == 1 && Notices.Lead(noon, DayOfWeek.Sunday) == 2 && Notices.Lead(new DateTime(2026, 2, 1), DayOfWeek.Sunday) == 0, "the calendar's first week");
        var abc = new List<string> { "a", "b", "c" }; ok(string.Concat(Dock2.Sorted(abc, "a", 2)) == "bca" && string.Concat(Dock2.Sorted(abc, "c", 0)) == "cab" && string.Concat(Dock2.Sorted(abc, "d", 1)) == "adbc" && Dock2.Sorted(abc, "a", -1) == abc, "dragging sorts the dock");
        Func<bool, bool, uint, int, uint, string> bat = (plug, ch, left, rate, sec) => { var s = Battery.Make(plug, ch, 50000, left, rate, sec); return Battery.Short(s) + "|" + Battery.Says(s); }; string dot = " \u00B7 ";
        ok(bat(false, false, 42000, -13000, 11460) == "84%" + dot + "3h 10m left|About 3 h 10 min left" && bat(false, false, 25000, -25000, uint.MaxValue) == "50%" + dot + "1h left|About 1 h left" && bat(true, true, 25000, 30000, uint.MaxValue) == "50%" + dot + "50m to full|Charging, full in about 50 min" && bat(false, false, 9000, int.MinValue, uint.MaxValue) == "18%|On battery, working out the time left" && bat(true, true, 25000, int.MinValue, uint.MaxValue) == "50%|Charging" && bat(true, false, 40000, 0, uint.MaxValue) == "80%|Plugged in, not charging" && bat(true, false, 50000, 0, uint.MaxValue) == "100%|Fully charged" && bat(false, false, 42000, -3, uint.MaxValue).StartsWith("84%|") && bat(false, false, 99999, -50000, uint.MaxValue).StartsWith("100%") && Battery.Make(false, false, 0, 0, 0, 0) == null && Battery.Span(118, "h", "m") == "2h", "battery");
        ok(!Battery.Shown(null) && !Battery.Shown(Battery.Make(true, false, 50000, 50000, 0, 0)) && !Battery.Shown(Battery.Make(true, true, 50000, 50000, 5, 0)) && Battery.Shown(Battery.Make(false, false, 50000, 50000, -5, 0)) && Battery.Shown(Battery.Make(true, true, 50000, 49000, 5, 0)), "battery hides when full and plugged in");
        Size sm = new Size(100, 100), wd = new Size(200, 60); var fl = Flow.Slots(new[] { sm, sm, wd, sm, wd }, 200);
        ok(fl[1] == new Rect(100, 0, 100, 100) && fl[2].Y == 100 && fl[3].TopLeft == new Point(0, 160) && fl[4].Y == 260, "widget rows"); var rest0 = new List<Size> { sm, wd, wd };
        ok(Flow.Best(rest0, sm, new Point(90, 5), 200) == 1 && Flow.Best(rest0, sm, new Point(5, 5), 200) == 0 && Flow.Best(rest0, sm, new Point(0, 900), 200) == 3 && Flow.Best(new List<Size>(), wd, new Point(50, 50), 200) == 0, "where a dragged widget goes");
        Func<string, string> wid = s => string.Join(",", Widgets.Parse(s, x => x != "date").Select(x => x.Key + (x.Value ? "+" : "")));
        ok(wid(null) == "clock,calendar+" && wid("music, clock,nonsense,music:small") == "music+,clock" && wid("system,clock:wide,weather:small,date:huge") == "system+,clock+,weather,date" && Widgets.Parse("", x => true).Count == 0, "saved widgets");
        ok(Sheet.Out(0) == 0 && Sheet.Out(1) == 1 && Sheet.Both(0) == 0 && Sheet.Both(.5) == .5 && Sheet.Both(1) == 1, "lock screen slides all the way");
        ok(Settings.Whole, "every setting is on a page");
        ok(Profile.Cut(400, 200, .5, .5, 1) == new Rect(100, 0, 200, 200) && Profile.Cut(400, 200, 0, 1, 2) == new Rect(0, 100, 100, 100) && Profile.Letter("alex") == "A" && Profile.Letter("") == "?", "profile picture");
        ok(string.Join(" ", Widgets.Spots("weather:small,music:wide,nonsense,note:wide,date:1x4,clock:5x1,system:3x2").Select(x => x.Key + string.Join("x", x.Value))) == "weather2x2 music4x1 date1x4 clock2x2 system3x2" && Widgets.Next(2, 2)[0] == 4 && Widgets.Next(4, 4)[0] == 1, "saved widget sizes");
        { var g = Flow.Pack(new[] { new Size(20, 20), new Size(40, 10), new Size(20, 20), new Size(10, 10) }, 7, 10); ok(string.Join(" ", g.Select(r => r.X + "," + r.Y)) == "0,0 20,0 20,10 60,0", "widgets on a grid fill the gaps"); }
        ok(Widgets.Apart(TimeSpan.FromHours(-7)) == "\u22127h" && Widgets.Apart(TimeSpan.FromHours(5.5)) == "+5.5h" && Widgets.Sky(63) == "Rain" && Widgets.Sky(95) == "Thunderstorm" && Widgets.Bytes(2199023255552) == 2.0.ToString("0.0") + " TB", "widget texts");
        Func<string, string> halo = s => { var l = Charge.Read(s, 5000); return l == null ? "no" : string.Join("|", l.Select(c => c.Name + c.Level + (c.Charging ? "+" : "") + (c.Asleep ? "z" : "") + c.Note)); }; string mouse = "{\"name\":\"M\",\"kind\":\"mouse\",\"online\":";
        ok(halo("{\"running\":true,\"updated_unix\":4000,\"devices\":[" + mouse + "true,\"level\":99,\"charging\":false,\"seconds_left\":7200}," + mouse + "true,\"level\":40,\"charging\":true,\"seconds_left\":null}," + mouse + "false,\"asleep\":true,\"level\":null}," + mouse + "false,\"level\":9}]}") == "M992h left|M40+Charging|M-1zAsleep" && halo("{\"running\":true,\"updated_unix\":1000,\"devices\":[]}") == "no" && halo("{\"running\":false,\"updated_unix\":4999,\"devices\":[]}") == "no" && halo("{\"runn") == "no" && halo("[]") == "no" && halo("{\"running\":true,\"updated_unix\":4999,\"devices\":[]}") == "" && Charge.Guess("Some Mouse") == "mouse", "batteries from Halo Battery");
        ok(Widgets.Week(new DateTime(2026, 12, 27)) == 52 && Widgets.Week(new DateTime(2027, 1, 1)) == 53 && Widgets.Week(new DateTime(2024, 12, 30)) == 1, "week of the year"); Func<string, double, KeyValuePair<string, double>> eng = (n, v) => new KeyValuePair<string, double>(n, v);
        ok(Sensors.Busiest(new[] { eng("pid_1_luid_a_eng_0", 30), eng("pid_22_luid_a_eng_0", 25), eng("pid_1_luid_a_eng_1", 40) }) == 55 && Sensors.Busiest(new KeyValuePair<string, double>[0]) == 0 && Sensors.Rated("AMD Ryzen 5 3600X 6-Core Processor") == 105 && Sensors.Rated("13th Gen Intel(R) Core(TM) i7-13700K") == 125 && Sensors.Rated("Intel(R) Core(TM) i5-1235U") == 15 && Sensors.Rated("AMD Ryzen 7 7800X3D 8-Core Processor") == 105 && Sensors.Rated("Intel(R) Core(TM) i5-12400") == 65, "graphics load and rated power");
        ok(Player.Where(10, 5, 1, true, 100) == 15 && Player.Where(10, 5, 1, false, 100) == 10 && Player.Where(98, 5, 1, true, 100) == 100 && Player.Where(10, -3, 1, true, 100) == 10 && Player.Time(65.9) == "1:05" && Player.Time(3725) == "1:02:05" && Player.Time(-1) == "0:00", "place in a song");
        ok(AppSound.Same("Chrome", @"C:\a\chrome.exe", "", "") && AppSound.Same("Spotify.exe", @"C:\a\Spotify.exe", "", "") && AppSound.Same("A_1!App", @"C:\a\x.exe", "A_1!Other", "") && !AppSound.Same("Chrome", @"C:\a\firefox.exe", "", "") && !AppSound.Same("", "", "", "") && AppSound.Same("Vendor.Player", @"C:\a\p.exe", "", @"c:\a\P.exe"), "the sound of an app");
        { var a = new Rect(0, 30, 1920, 960); var z = new Size(130, 34); ok(Island.Edge(new Point(900, 57), z, a) == "" && Island.Edge(new Point(900, 48), z, a) == "t" && Island.Edge(new Point(40, 500), z, a) == "l" && Island.Edge(new Point(1900, 500), z, a) == "r" && Island.Edge(new Point(900, 985), z, a) == "b" && Island.Edge(new Point(10, 40), z, a) == "l" && Island.Row(900, 66, 300, 1600, false) == "B" && Island.Row(900, 66, 300, 1600, true) == "t" && Island.Row(365, 66, 300, 1600, true) == "L" && Island.Row(100, 66, 300, 1600, false) == "L" && Island.Row(1540, 66, 300, 1600, false) == "R", "island at an edge");
          var l = Island.Tab(new Point(5, 5), "l", a, 48, 16); var o = Island.Inside(new Rect(1800, 900, 340, 160), a, 6); ok(l == new Rect(0, 30, 16, 48) && o == new Rect(1574, 824, 340, 160), "island inside the screen"); ok(DropZone.Place(new Rect(1920, 0, 1920, 1080), 600, 72, 12) == new Rect(2580, 996, 600, 72) && DropZone.Place(new Rect(0, 0, 800, 600), 900, 72, 0) == new Rect(20, 528, 760, 72), "the red part for the island"); { var r = new Rect(500, 1000, 600, 80); ok(DropZone.Pull(new Point(800, 1040), r) == 1 && DropZone.Pull(new Point(800, 700), r) == 0 && Math.Abs(DropZone.Pull(new Point(800, 860), r) - .25) < 1e-9, "the red part feels the island"); } double x = 0, v = 0, most = 0; for (int i = 0; i < 200; i++) { Island.Spring(ref x, ref v, 100, .007); most = Math.Max(most, x); } ok(Math.Abs(x - 100) < .1 && most > 100 && most < 112, "island spring"); }
        ok(Player.Loudness(0) == 0 && Player.Loudness(1) == 1 && Math.Abs(Player.Loudness(.5) - .125) < 1e-9 && Player.Spot(1) == 1 && Player.Spot(-1) == 0 && Math.Abs(Player.Spot(Player.Loudness(.3)) - .3) < 1e-9, "volume of an app");
        ok(BarDown(false, false, true, false, false, 0) && !BarDown(true, false, true, false, false, 0) && BarDown(true, false, true, true, true, 0) && !BarDown(true, false, false, false, false, 0) && !BarDown(false, true, true, true, true, .5) && BarDown(false, true, true, true, true, .8) && BarDown(false, true, false, false, true, 0) && !BarDown(false, true, false, false, false, 9), "menu bar comes and goes");
        { var auto = Black.Auto; Black.Auto = () => true; ok(Black.Wanted("a=b\r\nlock at start=yes\r\nmac lock screen=yes") && !Black.Wanted("lock at start=yes\r\nmac lock screen=no") && !Black.Wanted("x lock at start=yes\nmac lock screen=yes") && !Black.Wanted(""), "black first, only when the lock screen follows"); Black.Auto = auto; }
        ok(LockScreen.Blocks(0x5B, false, false) && LockScreen.Blocks(9, false, true) && !LockScreen.Blocks(9, false, false) && LockScreen.Blocks(0x1B, true, false) && !LockScreen.Blocks(0x1B, false, false) && LockScreen.Blocks(0x73, false, true) && !LockScreen.Blocks(0x51, true, true) && !LockScreen.Blocks(0x32, true, true) && LockScreen.Lost(7, false) && !LockScreen.Lost(7, true) && LockScreen.Lost(41, true), "lock screen: keys that lead out, and when Windows takes over");
        ok(Stage.Soft(0) == 0 && Stage.Soft(1) == 1 && Stage.Soft(.5) == .5 && Stage.Part(.2, .3, .6) == 0 && Math.Abs(Stage.Part(.45, .3, .6) - .5) < 1e-9 && Stage.Part(2, .3, .6) == 1, "stage animation");
        ok(Pop.Takes(0x41, false, false, false) && Pop.Takes(0x0D, false, false, false) && Pop.Takes(0x32, true, true, false) && !Pop.Takes(9, false, true, false) && !Pop.Takes(0x51, true, true, false) && !Pop.Takes(0x5B, false, false, true) && !Pop.Takes(0x53, false, false, true) && !Pop.Takes(0x2C, false, false, false) && !Pop.Takes(0x10, false, false, false) && !Pop.Takes(0xE8, false, false, false), "keys for a panel over a fullscreen app");
        int odd = 0; ok(new[] { true, true, true, false, true, true, true }.All(o => !Banner.Keep(false, o, ref odd)) && Banner.Keep(false, true, ref odd) && !Banner.Keep(false, false, ref odd) && Banner.Keep(true, false, ref odd), "Windows' own pop-up stays only while it is odd");
        ok(Banner.Over(6, 0, true, false, false) && !Banner.Over(6, 0, false, false, false) && !Banner.Over(6, 10, true, false, false) && Banner.Over(11, 10, false, false, false) && !Banner.Over(11, 10, false, true, false) && Banner.Over(1, 10, true, true, false), "how long pop-ups stay");
        ok(Bar.Format(true, true, true, false) == "ddd d MMM  HH:mm" && Bar.Format(false, false, false, true) == "h:mm:ss tt" && Bar.Format(true, false, true, false) == "ddd  HH:mm", "the clock's format");
        ok(Dock2.Fit(52, 10, 1920) == 52 && Dock2.Fit(96, 30, 1920) < 53 && Dock2.Fit(96, 30, 1920) * 60 / 52 * 31 <= 1860.01 && Dock2.Fit(52, 500, 1920) == 20, "a full dock gets smaller icons");
        ok(Look.Pale("#FFD60A") && !Look.Pale("#2F7CF6") && Look.Pale("#BFBFBF") && !Look.Pale("#8E8E93"), "text on accent colours");
        var set = new[] { new Setting { Name = "Night light", Words = "sleep;blue light" }, new Setting { Name = "Power, sleep, and battery settings", Words = "power settings", Page = true }, new Setting { Name = "Mouse speed" } };
        ok(WinSettings.Search(set, "sleep").Count == 2 && WinSettings.Search(set, "sleep")[0] == set[1] && WinSettings.Search(set, "sleep timer")[0] == set[1] && WinSettings.Search(set, "xyz").Count == 0 && WinSettings.Search(set, "speed mou")[0] == set[2] && WinSettings.Search(set, "").Count == 0, "searching settings");
        ok(Apps.Score("Visual Studio Code", "visual code") == 2 && Apps.Score("Visual Studio Code", "vsc") == 1 && Apps.Score("Visual Studio Code", "vx") == 0 && Apps.Score("Visual Studio Code", "code visual x") == 0, "several words and initials find apps");
        ok(Look.Rgb(unchecked((int)0xFFD47800)) == "#0078D4", "the accent colour");
        ok(Stage.Next(0, 1, 3) == 1 && Stage.Next(2, 1, 3) == 0 && Stage.Next(0, -1, 3) == 2 && Stage.Next(-1, 1, 3) == 0 && Stage.Next(0, 1, 1) == 0 && Stage.Next(0, -7, 3) == 2, "the switcher goes round");
        Func<int, bool, bool> key = (vk, up) => Stage.Tapped(vk, up, false, false);
        ok(!key(0x5B, false) && key(0x5B, true) && !key(0x5B, true) && !key(0x5B, false) && !key(0x45, false) && !key(0x45, true) && !key(0x5B, true) && !Stage.Tapped(0x5B, false, false, true) && !key(0x5B, true) && !key(0x5C, false) && !Stage.Tapped(0x5C, false, true, false) && key(0x5C, true), "only a tap of the Windows key alone opens search");
        ok(Opt.Read("a=yes\r\nb=no\r\n", "a", false) && !Opt.Read("a=yes\r\nb=no\r\n", "b", true) && Opt.Read("", "c", true), "options");
        RECT found; bool hasMin, hasMax; Func<int, int, int> chrome = (x, y) => y >= 40 || x >= 905 && x < 911 ? 1 : x >= 954 ? 20 : x >= 908 ? 9 : x >= 862 ? 8 : 2;
        ok(Lights.Find(chrome, new RECT { L = 0, T = 0, R = 1000, B = 700 }, out found, out hasMin, out hasMax) && hasMin && hasMax && Math.Abs(found.L - 862) <= 2 && found.B == 40, "finds the window buttons");
        ok(!Lights.Find((x, y) => 1, new RECT { R = 1000, B = 700 }, out found, out hasMin, out hasMax) && !Lights.Find((x, y) => -1, new RECT { R = 1000, B = 700 }, out found, out hasMin, out hasMax), "leaves windows without buttons alone");
        ok(Lights.Drawn(@"C:\a\Discord.exe", (x, y) => 1, new RECT { R = 1000, B = 700 }, out found) && found.L == 892 && !Lights.Drawn(@"C:\a\Discord.exe", (x, y) => 2, new RECT { R = 1000, B = 700 }, out found) && !Lights.Drawn(@"C:\a\game.exe", (x, y) => 1, new RECT { R = 1000, B = 700 }, out found), "Discord's own buttons");
        var scr = new Rect(1920, 0, 1920, 1080);
        ok(Covers(new RECT { L = 1920, T = 0, R = 3840, B = 1080 }, scr) && !Covers(new RECT { L = 1920, T = 28, R = 3840, B = 1080 }, scr), "fullscreen check");
        var px = new byte[16 * 16 * 4]; for (int i = 0; i < px.Length; i++) px[i] = 255;
        ok(Apps.Analyse(px, 16, 16).Full && Apps.Analyse(px, 16, 16).Light && Apps.Analyse(new byte[1024], 16, 16).Src == null, "icon check");
        var box = new byte[128 * 128 * 4]; for (int i = 0; i < 128; i++) foreach (int j in new[] { i, 127 * 128 + i, i * 128, i * 128 + 127 }) box[j * 4 + 3] = 255;
        ok(Apps.Framed(box, 128, 128) && !Apps.Framed(px, 16, 16), "small icon frame check");
        ok(Finder.Sum("12*3.5") == (42).ToString() && Finder.Sum("3000000000*2") == "6000000000" && Finder.Sum("2026") == null && Finder.Sum("1/0") == null && Finder.Sum("a+1") == null && Finder.Sum("(1+") == null, "sums in search");
        var list = new[] { "Steam|C:\\P\\Steam||C:\\P\\Steam\\uninstall.exe", "Krunker||x.ico|\"C:\\P\\Steam\\steam.exe\" steam://uninstall/1", "Audacity 3.7.7|\"C:\\P\\Audacity\"||\"C:\\P\\Audacity\\un.exe\" /x", "Git|C:\\P\\Git||C:\\P\\Git\\un ins.exe /S", "Office|C:\\P\\Office||a.exe 1", "Visio|C:\\P\\Office||a.exe 2", "Notes||C:\\P\\N\\notes.exe|n.exe", "Voice||||" }.Select(x => x.Split((char)124)).Select(x => new Remover.Entry { Name = x[0], Where = x[1].Trim((char)34), Icon = x[2], Run = x[3] }).ToList();
        Func<string, string, string> un = (name, exe) => { var e = Remover.Find(new App { Name = name, Exe = exe }, list); return e == null ? "" : e.Name; }; string f1, a1; Remover.Split("C:\\P x\\un ins.exe /S 1", out f1, out a1); string f2, a2; Remover.Split("\"C:\\P x\\a.exe\" -u", out f2, out a2);
        ok(un("Steam", "C:\\P\\Steam\\steam.exe") == "Steam" && un("Krunker", "") == "Krunker" && un("Audacity", "C:\\P\\Audacity\\audacity.exe") == "Audacity 3.7.7" && un("Git Bash", "C:\\P\\Git\\bin\\bash.exe") == "Git" && un("Word", "C:\\P\\Office\\word.exe") == "" && un("My notes", "C:\\P\\N\\notes.exe") == "Notes" && un("Other", "C:\\P\\Gitter\\g.exe") == "" && un("Web", "C:\\P\\Git\\chrome_proxy.exe") == "", "uninstaller of an app");
        ok(f1 == "C:\\P x\\un ins.exe" && a1 == "/S 1" && f2 == "C:\\P x\\a.exe" && a2 == "-u", "uninstall commands");
        var hill = new Back { W = 100, H = 60, Px = Enumerable.Range(0, 6000).Select(i => (i % 100 * 2) << 16 | i / 100 * 4 << 8).ToArray() }; var plainly = Glass.Draw(hill, 0, 0, 100, 60, 20, 20, 0, Colors.Black, 0); var used = Enumerable.Repeat(-1, 6000).ToArray();
        ok(Glass.Draw(hill, 0, 0, 100, 60, 20, 20, 0, Colors.Black, 0, used) == used && used.SequenceEqual(plainly) && plainly[0] == 0 && (plainly[30 * 100 + 19] >> 16 & 255) < (plainly[30 * 100 + 20] >> 16 & 255) && (plainly[30 * 100 + 79] >> 16 & 255) < (plainly[30 * 100 + 80] >> 16 & 255), "glass drawn again");
        var flat = new Back { W = 100, H = 60, Px = Enumerable.Repeat(unchecked((int)0xFF808080), 6000).ToArray() }; var gl = Glass.Draw(flat, 0, 0, 100, 60, 20, 20, 30, Colors.Black, 0);
        ok(gl[0] == 0 && (gl[30 * 100 + 50] & 0xFFFFFF) == 0x808080 && (gl[50] & 255) > 0x90, "glass: clear corner, true middle, bright rim");
        byte[] off = "43 42 01 00 0A 02 01 00 2A 06 96 BA F3 D2 06 2A 2B 0E 13 43 42 01 00 D0 0A 02 C6 14 A6 FB A4 8C 9B F1 C5 EE 01 00 00 00 00".Split(' ').Select(x => Convert.ToByte(x, 16)).ToArray(); byte[] on = Sys.NightFlip(off, 1782259990);
        ok(Sys.NightOn(off) == false && Sys.NightOn(on) == true && on.Length == 43 && Sys.NightFlip(on, 0).Skip(15).SequenceEqual(off.Skip(15)) && Sys.NightOn(new byte[41]) == null && Sys.NightOn(null) == null, "night light data survives on and off");
        ok(Sys.Vpns("[Work]\r\nMEDIA=rastapi\r\n[Home VPN]\r\n").SequenceEqual(new[] { "Work", "Home VPN" }), "vpn names");
        foreach (string b in bad) Console.WriteLine("FAILED: " + b);
        var mem = System.Runtime.InteropServices.Marshal.AllocHGlobal(16); System.Runtime.InteropServices.Marshal.WriteInt32(mem, 4, 77); var got = new int[4];
        ok(N.Read(mem, got, 4) && got[1] == 77 && !N.Read((IntPtr)16, got, 4), "memory that is not there is noticed, not a crash"); System.Runtime.InteropServices.Marshal.FreeHGlobal(mem);
        var art = new int[Art.N * Art.N]; for (int i = 0; i < art.Length; i++) { int x = i % Art.N, y = i / Art.N; art[i] = x > 60 && x < 100 && y > 60 && y < 100 ? -1 : -16777216 | (200 - y / 2) << 16 | 90 << 8 | 60; } int[] ground, logo;
        ok(Art.Split(art, out ground, out logo) && (logo[80 * Art.N + 80] >> 24 & 255) == 255 && logo[20 * Art.N + 20] == 0 && Math.Abs((ground[80 * Art.N + 80] >> 16 & 255) - 160) < 4, "takes a logo off a gradient");
        var dice = new Random(1); ok(!Art.Split(art.Select(c => dice.Next() | -16777216).ToArray(), out ground, out logo), "leaves a photo whole");
        ok(Apps.LoadIcon(System.Reflection.Assembly.GetExecutingAssembly().Location).Full, "its own icon fills the tile");
        Console.WriteLine(bad.Count == 0 ? "All checks passed" : bad.Count + " failed");
        return bad.Count;
    }
}
