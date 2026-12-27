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

[assembly: System.Reflection.AssemblyTitle("Mac Shell")]

static class Shell
{
    static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
    static readonly List<Overlay> bars = new List<Overlay>();
    static Overlay dockWin; static Dock2 dock;
    static List<Win> wins = new List<Win>();
    static string look, paper = ""; static int tick;
    public static IntPtr Active; // the user's window in front, never one of ours

    public static void Log(Exception e) { try { File.AppendAllText(Path.Combine(Dir, "error.log"), DateTime.Now + "  " + e + "\r\n"); } catch (IOException) { } }
    public static void Say(string s) { MessageBox.Show(s, "Mac Shell", MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK, MessageBoxOptions.DefaultDesktopOnly); }
    public static bool Ask(string s) { return MessageBox.Show(s, "Mac Shell", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel, MessageBoxOptions.DefaultDesktopOnly) == MessageBoxResult.OK; }

    // file names as arguments; a drive such as C:\ needs its last backslash doubled
    public static string Quote(string[] files) { return string.Join(" ", files.Select(f => "\"" + f + (f.EndsWith("\\") ? "\\" : "") + "\"")); }
    public static void Run(string file, string args = "")
    {
        try { Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception e) { if (e.NativeErrorCode != 1223) Say("Could not open " + file + ".\n" + e.Message); }
        catch (FileNotFoundException e) { Say("Could not open " + file + ".\n" + e.Message); }
    }

    [STAThread]
    static int Main(string[] a)
    {
        string mode = a.Length > 0 ? a[0] : "";
        if (mode == "--watch") { Taskbar.Watch(int.Parse(a[1])); return 0; }
        if (mode == "--restore") { Taskbar.Restore(); return 0; }
        if (mode == "--selftest") return SelfTest();
        if (mode == "--render") { Render(a[1]); return 0; }

        bool first;
        using (var one = new Mutex(true, "MacShell.SingleInstance", out first))
        {
            if (!first) { Say("Mac Shell is already running."); return 1; }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => { Log(e.Exception); e.Handled = true; app.Shutdown(1); Say("Mac Shell hit a problem and closed. The details are in error.log."); };
            app.SessionEnding += (s, e) => Quit();
            try
            {
                Apps.First(); Apps.LoadPins();
                Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--watch " + Process.GetCurrentProcess().Id) { UseShellExecute = false });
                Taskbar.Hide();
                Build(); AddTray();
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s, e) => app.Dispatcher.BeginInvoke((Action)Refresh);
                Microsoft.Win32.SystemEvents.UserPreferenceChanged += (s, e) => app.Dispatcher.BeginInvoke((Action)Refresh);
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) }; t.Tick += (s, e) => Tick(); t.Start();
                app.Run();
            }
            catch (Exception e) { Log(e); Say("Mac Shell could not start.\n" + e.Message); }
            finally { PutBack(); }
        }
        return 0;
    }

    // screens in WPF units
    // shortcut: assumes every screen uses the same scaling as the main one; needs a per-monitor DPI manifest for mixed scaling
    public static double Scale { get { return System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width / SystemParameters.PrimaryScreenWidth; } }
    public static IEnumerable<Rect> Screens() { return System.Windows.Forms.Screen.AllScreens.Select(s => new Rect(s.Bounds.X / Scale, s.Bounds.Y / Scale, s.Bounds.Width / Scale, s.Bounds.Height / Scale)); }

    static void Build()
    {
        look = Look.Signature(); Look.Load(); MacButtons = Opt.Get("mac window buttons", true); Bar.Names.Clear(); Bar.Clocks.Clear();
        foreach (Rect s in Screens())
        {
            var b = new Overlay(Bar.Build(s), s.X, s.Y, s.Width, Bar.Height, "Menu bar");
            b.Show(); bars.Add(b); ((FrameworkElement)b.Content).RenderTransform = b.Slide;
            if (HideBar) { b.Away = true; b.Slide.Y = -Bar.Height; } else Strip(b, 0);
        }
        dock = new Dock2(); dock.Update(wins);
        dockWin = new Overlay(dock.Root, 0, Look.H - Dock2.WinH, Look.W, Dock2.WinH, "Dock"); dockWin.Show();
        if (!Taskbar.UserHides) Strip(dockWin, 0); // a dock that stays gets its own space, so windows end above it
        IntPtr h = bars[0].H; HwndSource.FromHwnd(h).AddHook(Hotkeys);
        N.RegisterHotKey(h, 1, 3, 0x51); if (!N.RegisterHotKey(h, 2, 9, 0x20)) Log(new Exception("Win+Alt+Space is taken by another app, so search only opens with a click")); Stage.Listen(h); // Ctrl+Alt+Q, Win+Alt+Space (Claude uses Ctrl+Alt+Space)
        tick = 0; standing = ""; Tick();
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
        var menu = new System.Windows.Forms.ContextMenu(new[] { new System.Windows.Forms.MenuItem("Search", (s, e) => Pop.Search()), new System.Windows.Forms.MenuItem("-") }.Concat(switches).Concat(new[] { new System.Windows.Forms.MenuItem("-"), new System.Windows.Forms.MenuItem("Quit Mac Shell", (s, e) => Quit()) }).ToArray());
        menu.Popup += (s, e) => { foreach (var x in Switches().Zip(switches, (i, m) => new { i, m })) x.m.Checked = x.i.On; };
        tray = new System.Windows.Forms.NotifyIcon { Icon = System.Drawing.Icon.FromHandle(bmp.GetHicon()), Text = "Mac Shell", ContextMenu = menu, Visible = true };
        var show = typeof(System.Windows.Forms.NotifyIcon).GetMethod("ShowContextMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        tray.MouseUp += (s, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left) show.Invoke(tray, null); }; // left click opens it too
    }

    static bool HideBar { get { return Opt.Get("hide menu bar", false); } }
    public static bool MacButtons;
    public static void Flip(string name, bool now) { Opt.Set(name, !now); Refresh(); }
    static IEnumerable<Item> Switches()
    {
        return new[] {
            new Item { Text = "Automatically Hide Dock", On = Taskbar.UserHides, Do = () => Opt.Set("hide dock", !Taskbar.UserHides) },
            new Item { Text = "Automatically Hide Menu Bar", On = HideBar, Do = () => Opt.Set("hide menu bar", !HideBar) },
            new Item { Text = "Mac Window Buttons", On = MacButtons, Do = () => Opt.Set("mac window buttons", !MacButtons) },
            new Item { Text = "Stage Manager for Alt+Tab", On = Opt.Get("stage manager", true), Do = () => Opt.Set("stage manager", !Opt.Get("stage manager", true)) },
            new Item { Text = "Windows Key Opens Search", On = Opt.Get("windows key search", true), Do = () => Opt.Set("windows key search", !Opt.Get("windows key search", true)) },
            new Item { Text = "Dark Icons", On = Look.DarkIcons, Do = () => Opt.Set("dark icons", !Look.DarkIcons) },
            new Item { Text = "Start with Windows", On = File.Exists(StartupLink), Do = ToggleStartup } }.Select(i => { i.Switch = true; return i; }).ToList();
    }

    public static void Refresh()
    {
        if (look == Look.Signature() || dockWin == null) return;
        Pop.Close(); Lights.Clear(); foreach (var b in bars) { Strip(b, 1); b.Close(); } bars.Clear(); Strip(dockWin, 1); dockWin.Close();
        Build();
    }

    // search takes the keyboard before it opens: what is typed meanwhile then waits for it, and typing elsewhere cannot make Windows refuse it the front
    static IntPtr Hotkeys(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done)
    {
        if (m == 0x312) { done = true; int id = (int)w; if (id == 1) Quit(); else if (id == 2 || id == 5) { if (!Pop.IsOpen) { Pop.From = N.GetForegroundWindow(); N.SetForegroundWindow(h); } Pop.Search(); } else Stage.Open(id == 4); }
        return IntPtr.Zero;
    }

    // asks Windows to keep the top strip free (0) or gives it back (1), so maximized windows sit under the bar
    static void Strip(Overlay b, int msg)
    {
        bool top = b != dockWin; var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = b.H, uCallbackMessage = 0x8001, uEdge = top ? 1 : 3 };
        N.SHAppBarMessage(msg, ref d);
        if (msg != 0) return;
        double k = Scale; int size = (int)((top ? Bar.Height : Dock2.Strip) * k); d.rc = new RECT { L = (int)(b.Left * k), T = (int)(b.Top * k), R = (int)((b.Left + b.Width) * k), B = (int)((b.Top + b.Height) * k) };
        N.SHAppBarMessage(2, ref d); if (top) d.rc.B = d.rc.T + size; else d.rc.T = d.rc.B - size; N.SHAppBarMessage(3, ref d);
        if (top) N.SetWindowPos(b.H, (IntPtr)(-1), d.rc.L, d.rc.T, d.rc.R - d.rc.L, d.rc.B - d.rc.T, 0x10);
    }

    public static bool Covers(RECT w, Rect screen) { return w.L <= screen.Left && w.T <= screen.Top && w.R >= screen.Right && w.B >= screen.Bottom; }

    static void Tick()
    {
        if (back) return;
        double k = Scale; IntPtr f = N.GetForegroundWindow();
        bool ours = N.Pid(f) == Process.GetCurrentProcess().Id; string cls = N.Class(f);
        bool desktop = cls == "Progman" || cls == "WorkerW" || f == IntPtr.Zero;
        bool system = cls == "Windows.UI.Core.CoreWindow" || cls == "XamlExplorerHostIslandWindow" || cls.StartsWith("Shell_") || cls.StartsWith("TopLevelWindowFor");
        if (!ours && !system) { Active = desktop ? IntPtr.Zero : f; Stage.Used(Active); }
        RECT r = Active == IntPtr.Zero ? new RECT() : N.Bounds(Active);
        var a = new RECT { L = (int)(r.L / k), T = (int)(r.T / k), R = (int)(r.R / k), B = (int)(r.B / k) };

        // step aside for fullscreen games and videos
        POINT p; N.GetCursorPos(out p); var m = new Point(p.X / k, p.Y / k); bool edge = false;
        int i = 0; bool gameOnMain = false;
        foreach (Rect s in Screens())
        {
            bool full = Active != IntPtr.Zero && !N.IsIconic(Active) && Covers(a, s) && !(N.IsZoomed(Active) && (N.GetWindowLong(Active, -16) & 0xC00000) == 0xC00000); // maximized is not fullscreen
            if (i < bars.Count) { MenuBar(bars[i], s, m); Visible(bars[i++], !full); }
            if (s.X == 0 && s.Y == 0) gameOnMain = full;
            edge |= !full && m.X >= s.Left && m.X < s.Right && m.Y >= s.Bottom - 2 && m.Y <= s.Bottom;
        }
        Visible(dockWin, !gameOnMain);

        TaskbarHold(edge, p, system && !cls.StartsWith("Shell_"), cls.StartsWith("Shell_"));

        // with auto-hide on, the dock comes out at the bottom edge, above the Windows taskbar
        Rect area = dock.Area;
        double up = Taskbar.Raised((int)(Look.H * k)) / k; var reach = new Rect(area.X - 10, area.Y - up - 30, area.Width + 20, area.Height + up + 30);
        bool near = m.X >= 0 && m.X < Look.W && m.Y <= Look.H && (m.Y >= Look.H - Math.Max(2, up) || !dock.Hidden && reach.Contains(m));
        bool hide = Taskbar.UserHides && !near && !Pop.IsOpen && !Peek.IsOpen && !dock.Dragging;
        if (dock.Hidden && !hide && !gameOnMain) dock.SetBehind(Back.Screen(new Rect(0, Look.H - Dock2.WinH, Look.W, Dock2.WinH), 4) ?? Look.Clear);
        dock.Place(hide, up);
        if (!Taskbar.UserHides && !gameOnMain) Blend(k, up);

        if (tick++ % 5 != 0) return;
        if (!Taskbar.Shown) Taskbar.Conceal();
        string now = N.Wallpaper(); bool other = now != paper; paper = now; // the Settings app changes the wallpaper without telling anyone
        if (Taskbar.TurnedOff() || other) { Refresh(); return; }
        wins = Apps.Windows(); dock.Update(wins); Lights.Sync(wins);
        Bar.Tick(Screens().Select(s => { Win w = Front(s); return w != null ? w.App.Name : "Desktop"; }).ToList());
    }
    static bool On(System.Windows.Forms.Screen x, Rect s) { return x.Bounds.X / Scale == s.X && x.Bounds.Y / Scale == s.Y; }
    // the window each menu bar speaks for: the last used one that is showing on its own screen
    static Win Front(Rect s) { return wins.Where(w => !N.IsIconic(w.H) && On(System.Windows.Forms.Screen.FromHandle(w.H), s)).OrderBy(w => Stage.Age(w.H)).FirstOrDefault(); }
    // with auto-hide on, the bar drops over whatever is there after a second at the top edge, and leaves with the pointer
    static void MenuBar(Overlay b, Rect s, Point m)
    {
        DateTime now = DateTime.UtcNow; bool inside = m.X >= s.Left && m.X < s.Right && m.Y >= s.Top;
        bool want = !HideBar || (b.Away ? inside && m.Y <= s.Top + 1 : inside && m.Y < s.Top + Bar.Height + 4 || Pop.IsOpen);
        if (want != b.Away) { b.Since = null; return; }
        if (b.Since == null) b.Since = now;
        if (now - b.Since < TimeSpan.FromSeconds(b.Away ? HideBar ? 1 : 0 : .25)) return;
        b.Since = null; b.Away = !b.Away; if (!b.Away) { b.Topmost = false; b.Topmost = true; }
        b.Slide.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(b.Away ? -Bar.Height : 0, TimeSpan.FromSeconds(.25)) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
    }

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
    // which windows stand on the dock's strip, and what colours they end in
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
        if (standing == "" || last == null || !raw.SequenceEqual(last)) { last = raw; shown = Back.Broad(raw, 24); }
        standing = now; dock.Fill(shown, bar);
    }
    static int[] last, shown;

    static void Visible(Overlay o, bool v) { if (o.IsVisible == v) return; if (v) { o.Show(); o.Topmost = false; o.Topmost = true; } else o.Hide(); }

    // Windows blocks normal apps from controlling admin windows, and that protection stays on
    public static void Command(IntPtr h, int cmd)
    {
        if (!N.PostMessage(h, 0x112, (IntPtr)cmd, IntPtr.Zero) && Marshal.GetLastWin32Error() == 5)
            Say("\u201C" + N.Title(h) + "\u201D runs as administrator, so Windows only lets you control it with its own buttons.");
    }
    public static void Raise(IntPtr h) { if (N.IsIconic(h)) Command(h, 0xF120); N.SetForegroundWindow(h); }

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
            R("System Settings\u2026", "ms-settings:"), R("Microsoft Store\u2026", "ms-windows-store:"), null,
            R("Force Quit (Task Manager)\u2026", "taskmgr.exe"), null,
            I("Sleep", () => N.SetSuspendState(false, false, false)),
            I("Restart\u2026", () => { if (Ask("Restart the PC now? Apps will ask you to save.")) Run("shutdown.exe", "/r /t 0"); }),
            I("Shut Down\u2026", () => { if (Ask("Shut down the PC now? Apps will ask you to save.")) Run("shutdown.exe", "/s /t 0"); }), null,
            I("Lock Screen", () => N.LockWorkStation(), "Win+L"),
            I("Log Out\u2026", () => { if (Ask("Log out now? Apps will ask you to save.")) N.ExitWindowsEx(0, 0); }), null }.Concat(Switches()).Concat(new[] { null, I("Quit and Return to Windows", Quit, "Ctrl+Alt+Q") });
    }

    public static IEnumerable<Item> AppMenu(Rect s)
    {
        Win front = Front(s); App mine = front == null ? null : front.App;
        if (mine == null) return new[] { R("Open File Explorer", "explorer.exe") };
        var group = wins.Where(w => w.App.Launch == mine.Launch && w.App.Name == mine.Name).ToList();
        return new[] {
            I("Hide " + mine.Name, () => group.ForEach(w => Command(w.H, 0xF020))),
            I("Hide Others", () => wins.Except(group).Where(w => !N.IsIconic(w.H)).ToList().ForEach(w => Command(w.H, 0xF020))), null,
            I("Quit " + mine.Name, () => group.ForEach(w => Command(w.H, 0xF060)), "Alt+F4") };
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
        if (it.Wins.Count > 0) { l.Add(null); l.Add(I("Quit", () => it.Wins.ForEach(w => Command(w.H, 0xF060)))); }
        return l;
    }
    static void Move(int from, int to) { App a = Apps.Pins[from]; Apps.Pins.RemoveAt(from); Apps.Pins.Insert(to, a); Pinned(); }
    static void Pinned() { Apps.SavePins(); dock.Update(wins); }

    static void Quit() { Pop.Close(); PutBack(); Application.Current.Shutdown(); }
    static bool back;
    // done before closing: Windows then asks every program to answer, and waits long for one that is already shutting down
    static void PutBack()
    {
        if (back) return;
        back = true; if (tray != null) tray.Dispose(); Lights.Clear();
        foreach (var b in bars) Strip(b, 1); if (dockWin != null) Strip(dockWin, 1); Taskbar.Restore();
    }

    static string StartupLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Mac Shell.lnk"); } }
    static void ToggleStartup()
    {
        if (File.Exists(StartupLink)) { File.Delete(StartupLink); return; }
        dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic l = sh.CreateShortcut(StartupLink);
        l.TargetPath = System.Reflection.Assembly.GetExecutingAssembly().Location; l.WorkingDirectory = Dir; l.Save();
    }

    // draws the real surfaces into PNG files without opening a window or touching the taskbar
    static void Render(string dir)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        Apps.Load(); Apps.LoadPins(); Look.Load(); wins = Apps.Windows();
        foreach (App a in Apps.All.Concat(wins.Select(w => w.App))) if (a.Launch != "") Apps.LoadIcon(a.Launch);
        Apps.LoadIcon("shell:RecycleBinFolder");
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
        var stripes = Enumerable.Repeat(1, 100).Concat(Enumerable.Repeat(200, 100)).ToArray(); var dirty = (int[])stripes.Clone(); dirty[30] = dirty[31] = 255; dirty[150] = 0;
        ok(Back.Broad(dirty, 10).SequenceEqual(stripes), "the strip keeps broad areas and drops letters");
        ok(Apps.Family(@"C:\Program Files\WindowsApps\Claude_20.3155.1.0_x64__pzs8\app\claude.exe") == "Claude_pzs8" && Apps.Family(@"C:\Games\a_b\c.exe") == "", "a pinned Store app survives its updates");
        ok(Finder.IsType(".txt") && Finder.IsType(".7z") && !Finder.IsType("txt") && !Finder.IsType(".") && !Finder.IsType(".a b") && !Finder.IsType("..\\x"), "file types in search");
        ok(!Finder.Usable("") && !Finder.Usable(null) && !Finder.Usable("  ") && !Finder.Usable("a|b") && Finder.Usable(Dir), "search skips results without a real file");
        Stage.Used((IntPtr)1); Stage.Used((IntPtr)2); Stage.Used((IntPtr)1); Stage.Used(IntPtr.Zero); ok(Stage.Age((IntPtr)1) == 0 && Stage.Age((IntPtr)2) == 1 && Stage.Age((IntPtr)3) == int.MaxValue, "the switcher remembers what was used last");
        ok(Live.Same(new[] { 1, 2 }, new[] { 1, 2 }) && !Live.Same(new[] { 1, 2 }, new[] { 1, 3 }) && !Live.Same(new[] { 1 }, null) && !Live.Same(new[] { 1 }, new[] { 1, 2 }), "the glass notices changes behind it");
        var soft = Live.Soften(Enumerable.Range(0, 80 * 40).Select(i => i % 80 < 40 ? 0xC86432 : 0x0A141E).ToArray(), 80, 40, new Rect(5, 6, 80, 40)); ok(soft.W == 20 && soft.H == 10 && soft.Px[0] == 0xC86432 && soft.Px[199] == 0x0A141E && (soft.Px[9] >> 16) < 0xC8 && (soft.Px[9] >> 16) > 0x0A, "the live blur");
        ok(Enumerable.Range(1, 40).All(n => Dock2.Pitch(n) * n <= 50.001) && Dock2.Pitch(1) == Dock2.Pitch(7), "a dot for every window fits under its icon");
        ok(Quote(new[] { "C:\\a b.osz", "D:\\" }) == "\"C:\\a b.osz\" \"D:\\\\\"", "files as arguments");
        var one = new System.Drawing.Rectangle(0, 28, 1920, 1000); var two = new System.Drawing.Rectangle(1920, 28, 1280, 700);
        RECT there = N.Shift(new RECT { L = 100, T = 128, R = 900, B = 528 }, one, two), big = N.Shift(new RECT { L = 300, T = 28, R = 1920, B = 1028 }, one, two);
        ok(there.L == 2020 && there.T == 128 && there.R == 2820 && there.B == 528 && big.L == 1920 && big.T == 28 && big.R == 3200 && big.B == 728, "moving a window to another screen");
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
        var flat = new Back { W = 100, H = 60, Px = Enumerable.Repeat(unchecked((int)0xFF808080), 6000).ToArray() }; var gl = Glass.Draw(flat, 0, 0, 100, 60, 20, 20, 30, Colors.Black, 0);
        ok(gl[0] == 0 && (gl[30 * 100 + 50] & 0xFFFFFF) == 0x808080 && (gl[50] & 255) > 0x90, "glass: clear corner, true middle, bright rim");
        byte[] off = "43 42 01 00 0A 02 01 00 2A 06 96 BA F3 D2 06 2A 2B 0E 13 43 42 01 00 D0 0A 02 C6 14 A6 FB A4 8C 9B F1 C5 EE 01 00 00 00 00".Split(' ').Select(x => Convert.ToByte(x, 16)).ToArray(); byte[] on = Sys.NightFlip(off, 1782259990);
        ok(Sys.NightOn(off) == false && Sys.NightOn(on) == true && on.Length == 43 && Sys.NightFlip(on, 0).Skip(15).SequenceEqual(off.Skip(15)) && Sys.NightOn(new byte[41]) == null && Sys.NightOn(null) == null, "night light data survives on and off");
        ok(Sys.Vpns("[Work]\r\nMEDIA=rastapi\r\n[Home VPN]\r\n").SequenceEqual(new[] { "Work", "Home VPN" }), "vpn names");
        foreach (string b in bad) Console.WriteLine("FAILED: " + b);
        Console.WriteLine(bad.Count == 0 ? "All checks passed" : bad.Count + " failed");
        return bad.Count;
    }
}
