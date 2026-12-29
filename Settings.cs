using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

// One line in the settings window. Info: what the round i next to it tells, name and text. Names: the options it changes, for the reset button and to find it again in the search.
class Pref { public string Page, Group, Text, Hint, Words = ""; public string[][] Info; public string[] Names; public Func<FrameworkElement> Make; }

// The settings window: laid out like System Settings on a Mac. Every change shows at once.
static class Settings
{
    static Window win; static string page = "General"; static StackPanel content; static StackPanel side; static TextBlock title; static ScrollViewer scroll; static TextBox find; static Rect place = Rect.Empty;
    public static IntPtr H { get; private set; }

    static readonly string[][] Pages = { // name, picture, colours
        new[] { "Profile", "\uE77B", "#6FA8FF", "#3D6BE5" }, new[] { "General", "\uE713", "#A0A4AE", "#6E727C" }, new[] { "Appearance", "\uE790", "#5AA9FF", "#2F6FE0" }, new[] { "Dock", "\uE90E", "#5A5C66", "#26272C" }, new[] { "Menu Bar", "\uE700", "#7D8CF5", "#4A57D8" }, new[] { "Notifications", "\uE7E7", "#FF6A5E", "#E0382C" },
        new[] { "Windows", "\uE7C4", "#5AD1A0", "#1E9E75" }, new[] { "Search", "\uE721", "#A9B4C6", "#6C7689" }, new[] { "Hot Corners", "\uE740", "#C58BF2", "#8B45CF" }, new[] { "Extras", "\uE734", "#FFB340", "#F08A00" }, new[] { "Experimental", "\uF196", "#E77CC4", "#B8368F" }, new[] { "About", "\uE946", "#A0A4AE", "#6E727C" } };

    // ---- the lines
    static List<Pref> all;
    public static List<Pref> All { get { return all ?? (all = Build().ToList()); } }
    static IEnumerable<Pref> Build()
    {
        var on = new Func<string, string, string, string, string, bool, string, Pref>((p, g, t, h, name, normal, words) => new Pref { Page = p, Group = g, Text = t, Hint = h, Words = words, Names = new[] { name }, Make = () => Switch(t, name, normal) });
        Func<string, string, string, string, string, double[], Func<double, string>, string, Action, Pref> num = (p, g, t, h, name, r, show, words, after) => new Pref { Page = p, Group = g, Text = t, Hint = h, Words = words, Names = new[] { name }, Make = () => Slide(t, name, r[0], r[1], r[2], r[3], show, after) };
        Func<string, string, string, string, string, string, string[][], string, Action, Pref> pick = (p, g, t, h, name, normal, l, words, after) => new Pref { Page = p, Group = g, Text = t, Hint = h, Words = words, Names = new[] { name }, Make = () => Choice(t, name, normal, l, after) };
        Func<double, string> percent = v => Math.Round(v * 100) + "%", px = v => v + " px"; Action sample = Banner.Sample;
        Func<Pref, string[][], Pref> with = (x, info) => { x.Info = info; return x; };

        yield return new Pref { Page = "General", Group = "", Text = "Start with Windows", Hint = "Opens MacShell when you sign in", Words = "startup login autostart boot", Names = new string[0], Make = () => Toggle("Start with Windows", Shell.AutoStart, v => Shell.AutoStart = v) };
        yield return new Pref { Page = "General", Group = "", Text = "Show in the Start menu", Hint = "Also lets Windows Search find it", Words = "app shortcut list", Names = new string[0], Make = () => Toggle("Show in the Start menu", Shell.InMenu, v => Shell.InMenu = v) };
        yield return on("General", "", "Windows key opens Search", "Ctrl+Esc still opens the Start menu", "windows key search", true, "spotlight start button win");
        yield return new Pref { Page = "General", Group = "Back to Windows", Text = "Quit MacShell", Hint = "Puts the Windows taskbar back. Ctrl+Alt+Q does the same", Words = "exit close stop", Names = new string[0], Make = () => Push("Quit", Shell.Leave) };
        yield return new Pref { Page = "General", Group = "Back to Windows", Text = "Reset all settings", Hint = "Your dock icons stay", Words = "default restore", Names = new string[0], Make = () => Push("Reset\u2026", () => { if (!Shell.Ask("Put every MacShell setting back to normal?")) return; Normal(n => n != "start menu"); }) };

        yield return pick("Appearance", "", "Appearance", "", "look", "auto", new[] { new[] { "auto", "Same as Windows" }, new[] { "light", "Light" }, new[] { "dark", "Dark" } }, "theme dark mode light mode", null);
        yield return new Pref { Page = "Appearance", Group = "", Text = "Accent colour", Hint = "Switches, sliders and whatever is selected", Words = "color highlight tint", Names = new[] { "accent" }, Make = Swatches };
        yield return new Pref { Page = "Appearance", Group = "Icons", Text = "Icon style", Hint = "", Words = "dark app icons glass clear tinted liquid tiles", Names = new[] { "icon style", "dark icons" }, Make = IconStyles };
        yield return new Pref { Page = "Appearance", Group = "Glass", Text = "Glass effect", Hint = "", Words = "liquid blur transparency disable disengage performance speed live off light realtime", Names = new[] { "glass mode" },
            Info = new[] { new[] { "Off", "Plain, solid panels. Takes nothing from your PC." }, new[] { "Light", "Soft frosted glass. Takes very little, so it suits any PC." }, new[] { "Realtime", "Clear glass that bends whatever is behind it, live. Takes the most: weaker processors and graphics cards may struggle. With strong hardware you don't need to worry about it." } },
            Make = () => Steps("Glass effect", "glass mode", "realtime", new[] { new[] { "off", "Off" }, new[] { "light", "Light" }, new[] { "realtime", "Realtime" } }) };
        yield return num("Appearance", "Glass", "Dock", "The dock, the top bar and glass icons. Left is fully clear, right is solid", "glass", new[] { 0, 0, 1, .05 }, percent, "glass transparency blur liquid opacity tint", null);
        yield return num("Appearance", "Glass", "Menus", "Menus, notifications, widgets and search. Further right is easier to read", "menu glass", new[] { .7, 0, 1, .05 }, percent, "glass transparency blur liquid opacity tint pop-ups notification centre readable", null);

        yield return num("Dock", "Size", "Icon size", "Shrinks by itself when the dock gets too full", "dock size", new[] { 52.0, 28, 96, 2 }, px, "bigger smaller", null);
        yield return on("Dock", "Size", "Magnification", "Icons grow under the pointer", "dock magnify", true, "zoom");
        yield return num("Dock", "Size", "Magnified size", "", "dock zoom", new[] { 1.65, 1.1, 2.5, .05 }, percent, "zoom", null);
        yield return num("Dock", "Size", "Height", "How far the dock sits above the bottom of the screen", "dock height", new[] { 12.0, 0, 100, 2 }, px, "position gap distance higher lower raise bottom edge up", null);
        yield return on("Dock", "Behaviour", "Automatically hide the dock", "Comes out when the pointer touches the bottom edge", "hide dock", false, "auto hide");
        yield return new Pref { Page = "Dock", Group = "Behaviour", Text = "Let windows go under the dock", Hint = "The dock floats over full-height windows", Words = "float overlap", Names = new[] { "windows under dock" }, Make = () => Toggle("Let windows go under the dock", Opt.Get("windows under dock", false), v => { Opt.Set("windows under dock", v); if (v) Opt.Set("hide dock", false); Shell.Refresh(); if (v) Draw(); }) };
        yield return on("Dock", "Behaviour", "Show over fullscreen apps", "Hold the pointer at the bottom edge for a moment, or open Search, and the dock comes over the app", "fullscreen dock", true, "game video full screen");
        yield return on("Dock", "Behaviour", "Previews of an app's windows", "When you rest on an open app, like the Windows taskbar", "dock previews", true, "hover thumbnails");
        yield return on("Dock", "Behaviour", "Dots under open apps", "One for every window", "dock dots", true, "indicator");
        yield return on("Dock", "In the dock", "Launcher", "", "dock launcher", true, "launchpad apps");
        yield return on("Dock", "In the dock", "Search", "", "dock search", true, "spotlight");
        yield return on("Dock", "In the dock", "Downloads", "A stack with your newest downloads", "dock downloads", false, "folder stack files");
        yield return on("Dock", "In the dock", "Trash", "Drag an app onto it to close it", "dock bin", true, "bin recycle");

        yield return num("Menu Bar", "", "Height", "Text and symbols grow with it", "bar height", new[] { 28.0, 22, 44, 1 }, px, "size text bigger", null);
        yield return on("Menu Bar", "", "Automatically hide the menu bar", "Comes down when the pointer touches the top edge", "hide menu bar", false, "auto hide");
        yield return on("Menu Bar", "", "Show over fullscreen apps", "Hold the pointer at the top edge for a moment and the bar drops over the app", "fullscreen bar", true, "game video full screen");
        yield return on("Menu Bar", "Clock", "Day of the week", "", "bar weekday", true, "date time");
        yield return on("Menu Bar", "Clock", "Date", "", "bar date", true, "day month time");
        yield return on("Menu Bar", "Clock", "24-hour time", "", "bar 24 hours", true, "am pm");
        yield return on("Menu Bar", "Clock", "Seconds", "", "bar seconds", false, "time");
        yield return on("Menu Bar", "Clock", "Dot for new notifications", "Goes away when you open the notification centre", "bar dot", true, "unread badge");
        yield return on("Menu Bar", "Menus", "Battery", "Charge, charging and time left. Only on PCs that have a battery", "bar battery", true, "power laptop percent");
        yield return on("Menu Bar", "Menus", "Go", "Your folders", "bar go", true, "");
        yield return on("Menu Bar", "Menus", "Window", "Open windows and tiling", "bar window", true, "");
        yield return on("Menu Bar", "Menus", "Windows Tools", "Device Manager, Control Panel and the rest", "bar tools", true, "");
        yield return on("Menu Bar", "Menus", "Search button", "", "bar search", true, "magnifier");

        yield return num("Notifications", "Size and place", "Pop-up size", "", "note size", new[] { 1.0, .8, 2, .05 }, percent, "bigger smaller text scale notifications", sample);
        yield return num("Notifications", "Size and place", "Notification centre size", "The panel that opens from the clock", "centre size", new[] { 1.0, .8, 1.5, .05 }, percent, "bigger smaller text scale center calendar", null);
        yield return pick("Notifications", "Size and place", "Corner", "Where pop-ups come in", "note corner", "top right", new[] { new[] { "top right", "Top right" }, new[] { "top left", "Top left" }, new[] { "bottom right", "Bottom right" }, new[] { "bottom left", "Bottom left" } }, "position", sample);
        yield return num("Notifications", "Pop-ups", "Stay for", "All the way left: as long as Windows says. Ones with buttons always follow Windows", "note stay", new[] { 0.0, 0, 30, 1 }, v => v == 0 ? "Windows" : v + " s", "duration seconds longer time", null);
        yield return on("Notifications", "Pop-ups", "Mac-style pop-ups", "Off: Windows shows its own", "mac popups", true, "banner toast");
        yield return new Pref { Page = "Notifications", Group = "Pop-ups", Text = "Show message text", Hint = "Off: only which app it is from", Words = "privacy preview hide content", Names = new[] { "note text" }, Make = () => Switch("Show message text", "note text", true) };
        yield return new Pref { Page = "Notifications", Group = "Pop-ups", Text = "Try it out", Hint = "", Words = "sample test", Names = new string[0], Make = () => Push("Show a Sample", sample) };
        yield return new Pref { Page = "Notifications", Group = "In the notification centre", Text = "Widgets", Hint = "Drag them around, remove them, or add more with the plus", Words = "clock date calendar weather music now playing world system storage note battery modify add remove", Names = new[] { "note widgets", "note clock", "note date", "note calendar" }, Make = () => Push("Modify\u2026", () => { Pop.Notices(Shell.Screens().First()); Notices.Modify(true); }) };
        yield return new Pref { Page = "Notifications", Group = "In Windows", Text = "Which apps may notify you", Hint = "Sounds and Do Not Disturb are there too", Words = "allow permission", Names = new string[0], Make = () => Push("Open\u2026", () => Shell.Run("ms-settings:notifications")) };

        yield return on("Windows", "Window buttons", "Mac window buttons", "Off: the normal Windows buttons", "mac window buttons", true, "circles traffic lights close minimize maximize");
        yield return pick("Windows", "Window buttons", "Order", "", "circle order", "windows", new[] { new[] { "windows", "Like Windows: close at the right" }, new[] { "mac", "Like a Mac: close at the left" } }, "circles traffic lights", null);
        yield return num("Windows", "Window buttons", "Size", "", "circle size", new[] { 12.0, 10, 18, 1 }, px, "circles bigger", null);
        yield return on("Windows", "Window buttons", "Colour in every window", "Off: grey in windows that are not in front", "circle colours", false, "circles");
        yield return on("Windows", "Switching", "Stage Manager for Alt+Tab", "Off: the Windows switcher", "stage manager", true, "alt tab switcher");
        yield return on("Windows", "Switching", "Stage Manager animation", "Your window shrinks into its card, and the chosen one grows back out", "stage animation", true, "alt tab motion transition");

        yield return new Pref { Page = "Profile", Group = "", Text = "Profile", Hint = "", Words = "picture photo avatar name user account lock screen face", Names = Profile.Names, Make = Profile.Stage };

        yield return num("Search", "", "Width", "", "search width", new[] { 680.0, 480, 1000, 20 }, px, "size", null);
        yield return num("Search", "", "Results of each kind", "", "search results", new[] { 5.0, 3, 8, 1 }, v => v + "", "number many", null);
        yield return on("Search", "Look in", "Windows settings", "", "search settings", true, "");
        yield return on("Search", "Look in", "Files", "", "search files", true, "documents");
        yield return pick("Search", "Web", "Search the web with", "", "search engine", "google", new[] { new[] { "google", "Google" }, new[] { "bing", "Bing" }, new[] { "duckduckgo", "DuckDuckGo" }, new[] { "ecosia", "Ecosia" } }, "engine browser", null);

        yield return new Pref { Page = "Hot Corners", Group = "", Text = "Hot Corners", Hint = "", Words = "push pointer mouse edge screen corner", Names = Corners.Names, Make = CornerPicker };

        yield return on("Extras", "", "Dynamic Island", "Appears at the top while music plays. Drag it anywhere; at an edge or in the top bar it turns into a small arrow, on the red glass at the bottom it closes and pauses the music", "island", true, "music notch pill now playing song");
        yield return on("Extras", "", "Music videos in the full-screen player", "Shows the YouTube video your browser plays in place of the cover, while its tab is in front in a window that is not minimised, and loads the large cover from YouTube", "song video", true, "music video youtube clip movie song");
        yield return on("Extras", "", "Lyrics in the full-screen player", "Click the cover in the Dynamic Island to open it. Sends the title and artist of the song to lrclib.net, and to lyrics.ovh if it is not there. For music videos SponsorBlock says where the song starts, without being told which video it is", "song lyrics", true, "music words karaoke text song");
        yield return on("Extras", "", "Volume display", "Shows MacShell's own when you press the volume keys", "volume display", true, "sound osd keys");
        yield return pick("Extras", "", "Volume display position", "", "volume place", "top", new[] { new[] { "top", "Top right" }, new[] { "bottom", "Bottom centre" } }, "sound osd", () => Volume.Show());
        yield return on("Extras", "", "Quick Look", "Point at a file or folder in File Explorer and press Space to see what is in it", "quick look", true, "preview space file explorer");

        // new, not sure to work on every PC, or in need of something set up first. All of it is off until it is switched on; the animation only matters with the lock screen
        yield return with(on("Experimental", "Lock screen", "Mac-style lock screen", "What Lock Screen in the Apple menu opens: MacShell's own, with a glass clock and widgets. Off: the one of Windows", "mac lock screen", false, "sign in login startup password wallpaper picture"), new[] { new[] { "Setting it up", "Nothing to do, if your Windows account has a password." }, new[] { "Good to know", "It is a window on top of everything, so the lock of Windows is stronger. If this one cannot stay in front, that one takes over. A PIN, fingerprint or face only works there." } });
        yield return new Pref { Page = "Experimental", Group = "Lock screen", Text = "Win+L opens it too", Info = new[] { new[] { "Setting it up", "Switch it on and click Yes, once, when Windows asks for permission." }, new[] { "Good to know", "Windows' own lock is off while MacShell runs. After a power cut it stays off until MacShell runs again. Better not on a PC other people can get to." } }, Hint = "And when the PC sleeps. Windows gets its own lock back when you quit MacShell", Words = "windows key shortcut lock sleep", Names = new[] { "lock win l" },
            Make = () => Toggle("Win+L opens it too", WinL.Wanted, async v => { if (v && !Opt.Get("mac lock screen", false)) Opt.Set("mac lock screen", true); if (await WinL.Switch(v) != v) Shell.Log(new Exception("Win+L was not switched")); Shell.Refresh(); if (win != null) Draw(); }) };
        yield return new Pref { Page = "Experimental", Group = "Lock screen", Text = "Show it when Windows starts", Info = new[] { new[] { "Setting it up", "Windows has to sign you in by itself. Press Windows+R, type netplwiz and untick \u201CUsers must enter a user name and password\u201D. If that is missing, first turn off \u201COnly allow Windows Hello sign-in\u201D in the Windows settings under Accounts, Sign-in options." }, new[] { "Good to know", "Your desktop can be seen for a moment before the lock screen. Behind it, whoever turned on the PC is already signed in." } }, Hint = "Only makes sense when Windows signs you in by itself", Words = "startup boot login automatic sign in", Names = new[] { "lock at start" }, Make = () => Toggle("Show it when Windows starts", Opt.Get("lock at start", false), v => { try { AtStart.Switch(v); } catch (Exception e) { Shell.Log(e); Opt.Set("lock at start", false); } Shell.Refresh(); if (win != null) Draw(); }) };
        yield return on("Experimental", "Lock screen", "Lock screen animation", "Slides down over your desktop when you lock, and back up when you unlock", "lock animation", true, "lock slide motion transition");
        yield return with(on("Experimental", "Dynamic Island", "Dynamic Island over fullscreen apps", "Also shows it over games and videos that fill the screen", "island fullscreen", false, "music game video full screen"), new[] { new[] { "Setting it up", "Nothing to do." }, new[] { "Good to know", "It does not show in games that take over the whole screen for themselves (exclusive fullscreen). Set those to borderless." } });

        yield return new Pref { Page = "About", Group = "", Text = "About MacShell", Hint = "", Words = "version", Names = new string[0], Make = AboutBox };
    }

    // ---- the window
    static Brush Back1 { get { return Look.C(Look.Dark ? "#1E1E20" : "#F2F2F6"); } }
    static Brush Back2 { get { return Look.C(Look.Dark ? "#28282B" : "#E5E5EA"); } }
    static Brush Box { get { return Look.C(Look.Dark ? "#2B2B2E" : "#FFFFFF"); } }
    static Brush Field { get { return Look.C(Look.Dark ? "#3A3A3E" : "#FFFFFF"); } }

    public static void Show(string to = null)
    {
        if (to != null) page = to;
        if (win != null) { if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal; Draw(); win.Activate(); N.SetForegroundWindow(H); return; }
        double w = Math.Min(860, Look.W - 40), h = Math.Min(640, Look.H - 140); if (place == Rect.Empty) place = new Rect((Look.W - w) / 2, Bar.Height + (Look.H - Bar.Height - Dock2.Strip - h) / 2, w, h);
        win = new Window { Title = "MacShell Settings", Width = place.Width, Height = place.Height, Left = place.X, Top = place.Y, MinWidth = 700, MinHeight = 420, ShowInTaskbar = true, UseLayoutRounding = true };
        System.Windows.Shell.WindowChrome.SetWindowChrome(win, new System.Windows.Shell.WindowChrome { CaptionHeight = 44, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
        try { win.Icon = Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location).Handle, Int32Rect.Empty, null); } catch (ArgumentException) { }
        win.SourceInitialized += (s, e) => { H = new WindowInteropHelper(win).Handle; N.Round(H); };
        win.Closing += (s, e) => { if (win.WindowState == WindowState.Normal) place = new Rect(win.Left, win.Top, win.Width, win.Height); }; win.Closed += (s, e) => { win = null; H = IntPtr.Zero; };
        win.PreviewKeyDown += (s, e) => { if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { find.Focus(); e.Handled = true; } if (e.Key == Key.Escape && find.Text != "") { find.Text = ""; e.Handled = true; } if (e.Key == Key.W && Keyboard.Modifiers == ModifierKeys.Control) win.Close(); };
        Frame(); win.Show(); win.Activate(); N.SetForegroundWindow(H);
    }
    // after a new theme or accent colour
    public static void Redraw() { if (win == null) return; double at = scroll.VerticalOffset; string q = find.Text; var had = Keyboard.FocusedElement as Slider; string name = had == null ? "" : Bare(had); Frame(); find.Text = q; scroll.UpdateLayout(); scroll.ScrollToVerticalOffset(at);
        if (name != "") { var again = Sliders(content).FirstOrDefault(s => Bare(s) == name); if (again != null) again.Focus(); } } // the arrow keys go on working
    static string Bare(Slider s) { return AutomationProperties.GetName(s).Split(',')[0]; } // some names end with the chosen place
    static IEnumerable<Slider> Sliders(DependencyObject o) { return LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => c is Slider ? new[] { (Slider)c } : Sliders(c)); }

    static void Frame()
    {
        all = null; win.Background = Back1; var g = new Grid { Background = Back1 }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(222) }); g.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new DockPanel { Margin = new Thickness(12, 14, 12, 12) }; g.Children.Add(new Border { Background = Back2, BorderBrush = Look.Line, BorderThickness = new Thickness(0, 0, 1, 0), Child = left });
        find = new TextBox { FontSize = 13, FontFamily = Look.Text, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Look.Fg, CaretBrush = Look.Fg, VerticalContentAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(find, "Search settings");
        var hint = Look.T("Search", 13, Look.Dim); hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0); var both = new Grid(); both.Children.Add(hint); both.Children.Add(find); var glass = Look.Glyph("\uE721", 11); glass.Foreground = Look.Dim; glass.Margin = new Thickness(0, 0, 6, 0);
        var row = new DockPanel(); row.Children.Add(glass); row.Children.Add(both); var field = new Border { Height = 28, CornerRadius = new CornerRadius(7), Background = Field, BorderBrush = Look.Line, BorderThickness = new Thickness(1), Padding = new Thickness(8, 0, 6, 0), Child = row }; System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(field, true);
        find.TextChanged += (s, e) => { hint.Visibility = find.Text == "" ? Visibility.Visible : Visibility.Collapsed; Draw(); }; DockPanel.SetDock(field, Dock.Top); left.Children.Add(field);
        side = new StackPanel { Margin = new Thickness(0, 12, 0, 0) }; KeyboardNavigation.SetDirectionalNavigation(side, KeyboardNavigationMode.Cycle); left.Children.Add(side);

        var right = new DockPanel(); Grid.SetColumn(right, 1); g.Children.Add(right); title = Look.T("", 17, Look.Fg, true); title.Margin = new Thickness(26, 0, 0, 0); var head = new Grid { Height = 48 }; head.Children.Add(title); head.Children.Add(Circles()); DockPanel.SetDock(head, Dock.Top); right.Children.Add(head);
        content = new StackPanel { Margin = new Thickness(24, 2, 24, 28), MaxWidth = 720 }; scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; Thin(scroll); right.Children.Add(scroll);
        win.Content = g; Draw();
    }
    // a narrow scroll bar in place of the Windows one
    static Style thin;
    public static ScrollViewer Thin(ScrollViewer v) { v.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), thin ?? (thin = ThinStyle())); return v; }
    static Style ThinStyle()
    {
        return (Style)XamlReader.Parse("<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'><Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Margin='2' CornerRadius='3' Background='#70888890'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid></ControlTemplate></Setter.Value></Setter></Style>");
    }
    // the same circles other windows get, in the same place
    static FrameworkElement Circles()
    {
        bool mac = Opt.Text("circle order", "windows") == "mac"; var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0), Background = Brushes.Transparent }; var signs = new List<FrameworkElement>();
        foreach (int i in mac ? new[] { 0, 1, 2 } : new[] { 1, 2, 0 })
        {
            int k = i; string color = i == 0 ? "#FF5F57" : (i == 1) != mac ? "#28C840" : "#FEBC2E"; var c = new Grid { Width = 20, Height = 24, Background = Brushes.Transparent }; c.Children.Add(new Ellipse { Width = 12, Height = 12, Fill = Look.C(color), Stroke = Look.C("#33000000"), StrokeThickness = .5 });
            var sign = Look.Glyph(i == 0 ? "\uE8BB" : i == 1 ? "\uE921" : "\uE922", 6); sign.Foreground = Look.C("#A0000000"); sign.Visibility = Visibility.Hidden; signs.Add(sign); c.Children.Add(sign);
            var b = Look.B(c, () => { if (k == 0) win.Close(); else if (k == 1) win.WindowState = WindowState.Minimized; else win.WindowState = win.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }, i == 0 ? "Close" : i == 1 ? "Minimize" : "Zoom"); b.Template = Lights.Bare; b.Focusable = false; row.Children.Add(b);
        }
        row.MouseEnter += (s, e) => signs.ForEach(x => x.Visibility = Visibility.Visible); row.MouseLeave += (s, e) => signs.ForEach(x => x.Visibility = Visibility.Hidden); System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(row, true); return row;
    }

    public static List<Pref> Search(string q) { return All.Select(x => new { x, s = WinSettings.Score(x.Text, x.Page + " " + x.Group + " " + x.Words, q) }).Where(x => x.s > 0).OrderByDescending(x => x.s).Select(x => x.x).ToList(); }

    static void Draw()
    {
        if (win == null || content == null) return; string q = find.Text.Trim(); side.Children.Clear();
        foreach (var x in Pages)
        {
            var p = x; bool here = q == "" && p[0] == page; var row = new StackPanel { Orientation = Orientation.Horizontal }; var pic = Look.GlyphTile(p[1], p[2], p[3], true); pic.Width = pic.Height = 22; pic.Margin = new Thickness(0, 0, 9, 0); row.Children.Add(pic); row.Children.Add(Look.T(p[0], 13));
            var b = Look.B(row, () => { page = p[0]; if (find.Text != "") find.Text = ""; else Draw(); scroll.ScrollToTop(); }, p[0]); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(7, 4, 7, 4); b.Margin = new Thickness(0, 0, 0, 1);
            if (here) { b.Background = Look.Key; b.Foreground = Look.C(Look.OnKey); AutomationProperties.SetItemStatus(b, "Selected"); } side.Children.Add(b);
        }
        content.Children.Clear(); title.Text = q == "" ? page : "Results for \u201C" + q + "\u201D";
        var show = q == "" ? All.Where(x => x.Page == page).ToList() : Search(q).Take(12).ToList(); if (show.Count == 0) { var none = Look.T("Nothing here matches. The Windows settings are in Search: tap the Windows key.", 13, Look.Dim); none.TextWrapping = TextWrapping.Wrap; none.Margin = new Thickness(4, 14, 0, 0); content.Children.Add(none); return; }
        if (q == "" && page == "Experimental") { var n = Look.T("New things that may not work the same on every PC, and things that need setting up first. They stay off until you switch them on, and you can switch them off again at any time. Rest on the i to see what each one needs.", 12.5, Look.Dim); n.TextWrapping = TextWrapping.Wrap; n.Margin = new Thickness(4, 4, 4, 0); content.Children.Add(n); }
        foreach (var g in show.GroupBy(x => q == "" ? x.Group : x.Page))
        {
            if (g.Key != "") { var h = Look.T(g.Key, 13, Look.Fg, true); h.Margin = new Thickness(4, 18, 0, 7); content.Children.Add(h); } else content.Children.Add(new Border { Height = 6 });
            var box = new StackPanel(); content.Children.Add(new Border { CornerRadius = new CornerRadius(11), Background = Box, BorderBrush = Look.Line, BorderThickness = new Thickness(1), Child = box }); bool first = true;
            foreach (var x in g) { if (!first) box.Children.Add(new Border { Height = 1, Background = Look.Line, Margin = new Thickness(14, 0, 14, 0) }); first = false; box.Children.Add(Row(x)); }
        }
        var names = show.SelectMany(x => x.Names).ToList();
        if (q == "" && names.Count > 0) { var r = Push("Reset This Page", () => Normal(names.Contains)); r.HorizontalAlignment = HorizontalAlignment.Right; r.Margin = new Thickness(0, 16, 0, 0); content.Children.Add(r); }
    }
    static void Normal(Func<string, bool> which)
    {
        if (which("lock at start") && Opt.Get("lock at start", false)) try { AtStart.Switch(false); } catch (Exception e) { Shell.Log(e); } // Windows has a task for it, which would stay
        Opt.Reset(which); Shell.Refresh(); Draw();
    }
    public static bool Whole { get { return All.All(x => Pages.Any(p => p[0] == x.Page)) && Pages.All(p => All.Any(x => x.Page == p[0])); } } // for the self-check: no line without a page and no empty page
    static FrameworkElement Row(Pref x)
    {
        var control = x.Make(); if (x.Page == "Hot Corners" || x.Page == "About" || x.Page == "Profile" || x.Text == "Icon style") return control;
        var d = new DockPanel { MinHeight = 44, Margin = new Thickness(14, 5, 14, 5) }; control.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(control, Dock.Right); d.Children.Add(control);
        var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) }; var name = new StackPanel { Orientation = Orientation.Horizontal }; name.Children.Add(Look.T(x.Text, 13, Look.Fg)); if (x.Info != null) name.Children.Add(Info(x)); t.Children.Add(name); if (x.Hint != "") { var h = Look.T(x.Hint, 11.5, Look.Dim); h.TextWrapping = TextWrapping.Wrap; h.Margin = new Thickness(0, 1, 0, 0); t.Children.Add(h); } d.Children.Add(t); return d;
    }

    // ---- the controls
    static readonly Dictionary<string, Action> waiting = new Dictionary<string, Action>(); static DispatcherTimer soon;
    // a slider sends many values a second; only the last one of every tenth of a second is worth drawing
    static void Later(string name, Action a) { waiting[name] = a; if (soon == null) { soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) }; soon.Tick += (s, e) => { soon.Stop(); var l = waiting.Values.ToList(); waiting.Clear(); foreach (var x in l) x(); }; } if (!soon.IsEnabled) soon.Start(); }

    static FrameworkElement Switch(string text, string name, bool normal) { return Toggle(text, Opt.Get(name, normal), v => { Opt.Set(name, v); Shell.Refresh(); if (name == "hide dock" && v && Opt.Get("windows under dock", false)) { Opt.Set("windows under dock", false); Shell.Refresh(); Draw(); } }); }
    static CheckBox Toggle(string text, bool on, Action<bool> set)
    {
        string key = Look.KeyHex, off = Look.Dark ? "#55555B" : "#D5D5DA"; var c = new CheckBox { IsChecked = on, Focusable = true, Cursor = Cursors.Hand }; AutomationProperties.SetName(c, text);
        c.Template = (ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='CheckBox'><Grid Width='44' Height='28' Background='Transparent'><Border x:Name='f' Width='44' Height='28' CornerRadius='14' BorderThickness='2' BorderBrush='Transparent'/><Border x:Name='b' Width='38' Height='22' CornerRadius='11' Background='" + off + "'/><Ellipse x:Name='k' Width='18' Height='18' Fill='White' HorizontalAlignment='Left' Margin='5,0,0,0' Stroke='#22000000' StrokeThickness='.5'/></Grid><ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='" + key + "'/><Trigger.EnterActions><BeginStoryboard><Storyboard><ThicknessAnimation Storyboard.TargetName='k' Storyboard.TargetProperty='Margin' To='21,0,0,0' Duration='0:0:0.14'/></Storyboard></BeginStoryboard></Trigger.EnterActions><Trigger.ExitActions><BeginStoryboard><Storyboard><ThicknessAnimation Storyboard.TargetName='k' Storyboard.TargetProperty='Margin' To='5,0,0,0' Duration='0:0:0.14'/></Storyboard></BeginStoryboard></Trigger.ExitActions></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='f' Property='BorderBrush' Value='#80808088'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        c.FocusVisualStyle = null; RoutedEventHandler flip = (s, e) => { bool v = c.IsChecked == true; c.Dispatcher.BeginInvoke((Action)(() => set(v)), DispatcherPriority.Background); }; c.Checked += flip; c.Unchecked += flip; return c; // later, so the knob moves first
    }
    static FrameworkElement Slide(string text, string name, double normal, double lo, double hi, double step, Func<double, string> show, Action after)
    {
        double now = Opt.Num(name, normal, lo, hi); var d = new StackPanel { Orientation = Orientation.Horizontal }; var value = Look.T(show(now), 12, Look.Dim); value.Width = 58; value.TextAlignment = TextAlignment.Right;
        var back = Look.Glyph("\uE7A7", 11); back.Foreground = Look.Dim; Slider s = null; var undo = Look.B(back, () => s.Value = normal, "Reset " + text); undo.Padding = new Thickness(6); undo.ToolTip = "Back to normal"; Action see = () => undo.Visibility = Math.Abs(s.Value - normal) > step / 10 ? Visibility.Visible : Visibility.Hidden;
        bool whole = name == "glass" || name == "circle size"; // these draw this window anew, and the slider in the hand would be lost: they wait until it is let go
        Action set = null; set = () => { if (whole && Mouse.LeftButton == MouseButtonState.Pressed) { Later(name, set); return; } double v = Math.Round(s.Value, 3); if (Math.Abs(v - normal) < step / 10) Opt.Put(name, null); else Opt.Put(name, v); Shell.Refresh(); if (after != null) after(); };
        s = Look.Sl(now, v => { value.Text = show(Math.Round(v, 3)); see(); Later(name, set); }, text);
        s.Value = lo; s.Minimum = lo; s.Maximum = hi; s.TickFrequency = step; s.IsSnapToTickEnabled = true; s.SmallChange = step; s.LargeChange = step * 2; waiting.Remove(name); s.Value = now; waiting.Remove(name); s.Width = 190; see();
        d.Children.Add(undo); d.Children.Add(s); d.Children.Add(value); return d;
    }
    static Button Drop(string text, string label, Func<IEnumerable<Item>> items)
    {
        var row = new DockPanel(); var mark = Look.Glyph("\uE70D", 9); mark.Foreground = Look.Dim; mark.Margin = new Thickness(9, 1, 0, 0); DockPanel.SetDock(mark, Dock.Right); row.Children.Add(mark); row.Children.Add(Look.T(text, 12.5)); Button b = null;
        b = Look.B(new Border { CornerRadius = new CornerRadius(7), Background = Field, BorderBrush = Look.Line, BorderThickness = new Thickness(1), Padding = new Thickness(10, 4, 9, 5), Child = row }, () => { Point p = b.PointToScreen(new Point(0, b.ActualHeight)); Pop.Menu("choice" + label, p.X / Shell.Scale, p.Y / Shell.Scale + 3, false, items()); }, label + ", " + text); b.Padding = new Thickness(0); return b;
    }
    static FrameworkElement Choice(string text, string name, string normal, string[][] list, Action after)
    {
        string now = Opt.Text(name, normal); var cur = list.FirstOrDefault(x => x[0] == now) ?? list[0];
        return Drop(cur[1], text, () => list.Select(x => new Item { Text = x[1], On = x == cur, Do = () => { Opt.Put(name, x[0] == normal ? null : x[0]); Shell.Refresh(); if (after != null) after(); Draw(); } }));
    }
    // a round i that explains the line it stands on while the pointer rests on it
    static FrameworkElement Info(Pref x)
    {
        var i = Look.T("i", 11, Look.Dim, true); i.HorizontalAlignment = HorizontalAlignment.Center; i.VerticalAlignment = VerticalAlignment.Center; i.Margin = new Thickness(0, -1, 0, 0);
        ToolTip tip = null; Button c = null; c = Look.B(new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(8.5), BorderBrush = Look.Dim, BorderThickness = new Thickness(1.2), Background = Brushes.Transparent, Child = i }, () => { tip.PlacementTarget = c; tip.IsOpen = true; }, "About " + x.Text); c.Template = Lights.Bare; c.Margin = new Thickness(7, 1, 0, 0); c.Cursor = Cursors.Help; AutomationProperties.SetHelpText(c, string.Join(" ", x.Info.Select(p => p[0] + ": " + p[1])));
        var all = new StackPanel { MaxWidth = 300 };
        foreach (var p in x.Info) { var head = Look.T(p[0], 12.5, Look.Fg, true); if (all.Children.Count > 0) head.Margin = new Thickness(0, 9, 0, 0); all.Children.Add(head); var text = Look.T(p[1], 12, Look.Dim); text.TextWrapping = TextWrapping.Wrap; all.Children.Add(text); }
        tip = new ToolTip { Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, VerticalOffset = 5, HasDropShadow = false, Content = new Border { CornerRadius = new CornerRadius(11), Background = Look.C(Look.Dark ? "#FA2C2C30" : "#FAFAFAFC"), BorderBrush = Look.Line, BorderThickness = new Thickness(1), Padding = new Thickness(14, 10, 14, 12), Child = all } };
        tip.Template = (ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ToolTip'><ContentPresenter/></ControlTemplate>");
        c.ToolTip = tip; ToolTipService.SetInitialShowDelay(c, 120); ToolTipService.SetShowDuration(c, 60000);
        c.GotKeyboardFocus += (s, e) => { tip.PlacementTarget = c; tip.IsOpen = true; }; c.LostKeyboardFocus += (s, e) => tip.IsOpen = false; c.MouseLeave += (s, e) => tip.IsOpen = false; return c;
    }
    // a slider with a few named places
    static FrameworkElement Steps(string text, string name, string normal, string[][] list)
    {
        const double W = 78; int now = Math.Max(0, Array.FindIndex(list, x => x[0] == Opt.Text(name, normal))); var g = new Grid { Width = W * list.Length, Height = 30 };
        var s = new Slider { Minimum = 0, Maximum = list.Length - 1, Value = now, TickFrequency = 1, IsSnapToTickEnabled = true, SmallChange = 1, LargeChange = 1, IsMoveToPointEnabled = true, Cursor = Cursors.Hand, FocusVisualStyle = null };
        s.Template = (ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'><Grid Background='Transparent'><Border x:Name='f' CornerRadius='15' Background='" + Field + "' BorderBrush='" + Look.Line + "' BorderThickness='1'/><Track x:Name='PART_Track'><Track.Thumb><Thumb Width='" + W + "'><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='Transparent'><Border Margin='3' CornerRadius='12' Background='" + Look.KeyHex + "'/></Border></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid><ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='f' Property='BorderBrush' Value='" + Look.KeyHex + "'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        g.Children.Add(s); var words = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, IsHitTestVisible = false }; g.Children.Add(words);
        foreach (var x in list) { var t = Look.T(x[1], 12.5); t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; words.Children.Add(t); }
        Action see = () => { int n = (int)Math.Round(s.Value); for (int i = 0; i < list.Length; i++) ((TextBlock)words.Children[i]).Foreground = i != n ? Look.Fg : Look.C(Look.OnKey); AutomationProperties.SetName(s, text + ", " + list[n][1]); }; see();
        Action set = null; set = () => { if (Mouse.LeftButton == MouseButtonState.Pressed) { Later(name, set); return; } string v = list[(int)Math.Round(s.Value)][0]; Opt.Put(name, v == normal ? null : v); Shell.Refresh(); }; // still being dragged: the new look draws this window anew, and the knob would be lost
        s.ValueChanged += (o, e) => { see(); Later(name, set); }; return g;
    }
    public static Button Push(string text, Action act)
    {
        var b = Look.B(new Border { CornerRadius = new CornerRadius(7), Background = Field, BorderBrush = Look.Line, BorderThickness = new Thickness(1), Padding = new Thickness(12, 4, 12, 5), Child = Look.T(text, 12.5) }, act, text); b.Padding = new Thickness(0); return b;
    }
    static FrameworkElement Swatches()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal }; string now = Opt.Text("accent", "");
        foreach (var x in new[] { new[] { "", "Multicolour" }, new[] { "#2F7CF6", "Blue" }, new[] { "#A550A7", "Purple" }, new[] { "#F74F9E", "Pink" }, new[] { "#FF453A", "Red" }, new[] { "#F7821B", "Orange" }, new[] { "#FFC600", "Yellow" }, new[] { "#4FB64A", "Green" }, new[] { "#8C8C92", "Graphite" }, new[] { "windows", "Windows accent colour" } })
        {
            var c = x; Brush fill = c[0] == "" ? new LinearGradientBrush(new GradientStopCollection(new[] { "#FF453A", "#F7821B", "#FFC600", "#4FB64A", "#2F7CF6", "#A550A7" }.Select((h, i) => new GradientStop((Color)ColorConverter.ConvertFromString(h), i / 5.0))), 45) : c[0] == "windows" ? Look.Accent : Look.C(c[0]);
            var g = new Grid { Width = 26, Height = 26, Background = Brushes.Transparent }; g.Children.Add(new Ellipse { Width = 18, Height = 18, Fill = fill, Stroke = Look.C("#30000000"), StrokeThickness = .5 }); if (c[0] == "windows") { var w = Look.T("W", 9, null, true); w.HorizontalAlignment = HorizontalAlignment.Center; w.Foreground = Look.C(Look.Pale(Look.Accent.ToString()) ? "#1D1D1F" : "#FFFFFF"); g.Children.Add(w); }
            if (c[0] == now) g.Children.Add(new Ellipse { Width = 25, Height = 25, Stroke = Look.Dim, StrokeThickness = 2 });
            var b = Look.B(g, () => { Opt.Put("accent", c[0] == "" ? null : c[0]); Shell.Refresh(); }, c[1]); b.Template = Lights.Bare; b.ToolTip = c[1]; b.Cursor = Cursors.Hand; row.Children.Add(b);
        }
        return row;
    }
    // one icon in every style, to pick from
    static FrameworkElement IconStyles()
    {
        var row = new System.Windows.Controls.Primitives.UniformGrid { Columns = Art.Styles.Length, Margin = new Thickness(10, 12, 10, 12) }; var app = Apps.Pins.FirstOrDefault(a => a.CanStart) ?? Apps.All.FirstOrDefault();
        foreach (var x in Art.Styles)
        {
            var s = x; bool here = s[0] == Art.Style; var pic = Look.Tile(app == null ? "" : app.Launch, app == null ? "A" : app.Name, s[0]); pic.Width = pic.Height = 52; var under = new Border { Width = 68, Height = 68, CornerRadius = new CornerRadius(16), Background = new ImageBrush(backdrop ?? (backdrop = Backdrop())), Child = pic };
            var name = Look.T(s[1], 11.5, here ? Look.Fg : Look.Dim, here); name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new Thickness(0, 6, 0, 0);
            var cell = new StackPanel(); cell.Children.Add(new Border { CornerRadius = new CornerRadius(20), BorderThickness = new Thickness(2.5), BorderBrush = here ? Look.Key : Brushes.Transparent, Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Center, Child = under }); cell.Children.Add(name);
            var b = Look.B(cell, () => { Opt.Put("icon style", s[0]); Shell.Refresh(); }, s[1] + " icons"); b.Template = Lights.Bare; b.Cursor = Cursors.Hand; if (here) AutomationProperties.SetItemStatus(b, "Selected"); row.Children.Add(b);
        }
        return row;
    }
    // something colourful to see through the glass
    static BitmapSource backdrop; static BitmapSource Backdrop() { return Look.Paint(new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromRgb(126, 92, 200), 0), new GradientStop(Color.FromRgb(38, 80, 205), .5), new GradientStop(Color.FromRgb(222, 165, 200), 1) }, new Point(0, 0), new Point(1, 1)), 68, 68, 0, 0); }
    static FrameworkElement CornerPicker()
    {
        var g = new Grid { Margin = new Thickness(14, 18, 14, 14) }; for (int i = 0; i < 3; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 1 ? GridLength.Auto : new GridLength(1, GridUnitType.Star) }); for (int i = 0; i < 3; i++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var screen = new Border { Width = 230, Height = 136, CornerRadius = new CornerRadius(9), BorderBrush = Look.C(Look.Dark ? "#55555B" : "#B8B8BE"), BorderThickness = new Thickness(3), Background = new ImageBrush(Look.Sharp) { Stretch = Stretch.UniformToFill }, Margin = new Thickness(14, 0, 14, 0) }; Grid.SetColumn(screen, 1); Grid.SetRowSpan(screen, 2); g.Children.Add(screen);
        for (int i = 0; i < 4; i++)
        {
            string name = Corners.Names[i], now = Opt.Text(name, "none"), label = new[] { "Top left", "Top right", "Bottom left", "Bottom right" }[i]; var cur = Corners.Actions.FirstOrDefault(a => a.Key == now) ?? Corners.Actions[0];
            var b = Drop(cur.Text, label, () => Corners.Actions.Select(a => new Item { Text = a.Text, On = a == cur, Do = () => { Opt.Put(name, a.Key == "none" ? null : a.Key); Shell.Refresh(); Draw(); } })); b.HorizontalAlignment = i % 2 == 0 ? HorizontalAlignment.Right : HorizontalAlignment.Left; b.VerticalAlignment = i < 2 ? VerticalAlignment.Top : VerticalAlignment.Bottom; Grid.SetColumn(b, i % 2 == 0 ? 0 : 2); Grid.SetRow(b, i / 2); g.Children.Add(b);
        }
        var note = Look.T("Push the pointer into a corner of the screen and hold it there for a moment. Hot corners rest while a game or video fills the screen. With two monitors, only the outer corners count.", 11.5, Look.Dim); note.TextWrapping = TextWrapping.Wrap; note.TextAlignment = TextAlignment.Center; note.Margin = new Thickness(30, 16, 30, 0); Grid.SetRow(note, 2); Grid.SetColumnSpan(note, 3); g.Children.Add(note); return g;
    }
    static FrameworkElement AboutBox()
    {
        var s = new StackPanel { Margin = new Thickness(20, 24, 20, 22), HorizontalAlignment = HorizontalAlignment.Center }; var pic = Look.Logo(); pic.Width = pic.Height = 84; s.Children.Add(pic);
        Action<string, double, Brush, bool> add = (t, size, b, bold) => { var x = Look.T(t, size, b, bold); x.HorizontalAlignment = HorizontalAlignment.Center; x.TextAlignment = TextAlignment.Center; x.TextWrapping = TextWrapping.Wrap; x.MaxWidth = 460; x.Margin = new Thickness(0, size > 15 ? 12 : 4, 0, 0); s.Children.Add(x); };
        add("MacShell", 20, Look.Fg, true); add("Version " + Shell.Version + ", built " + System.IO.File.GetLastWriteTime(System.Reflection.Assembly.GetExecutingAssembly().Location).ToString("d MMM yyyy, HH:mm"), 12.5, Look.Dim, false); add("A macOS look for Windows. Windows itself stays as it is underneath, and everything goes back to normal when you quit.", 12.5, Look.Dim, false);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0) }; var a1 = Push("Open Its Folder", () => Shell.Run(AppDomain.CurrentDomain.BaseDirectory)); a1.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(a1); row.Children.Add(Push("About This PC", () => Shell.Run("ms-settings:about"))); s.Children.Add(row); return s;
    }
}
