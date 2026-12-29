using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

class Notice { public uint Id; public string App = "", Aumid = "", Title = "", Body = ""; public DateTime Time; }

// The panel behind the clock: Windows' own notifications as floating cards, with a clock, the date and a calendar below.
static class Notices
{
    const double Side = 16; public static double K { get { return Opt.Num("centre size", 1, .8, 1.5); } } public static double Width { get { return Math.Round(344 * K); } } // K: how large the user wants them
    public static T Sized<T>(T e) where T : FrameworkElement { e.LayoutTransform = new ScaleTransform(K, K); return e; }
    // the dot on the clock: something came in since the panel was last open
    static readonly HashSet<uint> seen = new HashSet<uint>(); static DispatcherTimer look; static bool first = true;
    public static void Watch()
    {
        if (look == null) { look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; look.Tick += (s, e) => News(); } bool on = Opt.Get("bar dot", true); look.IsEnabled = on; if (on) News(); else Bar.Dot = false;
    }
    static bool asking;
    public static async void News()
    {
        if (asking || !Opt.Get("bar dot", true)) return; asking = true;
        try { var l = await Read(); if (l == null) { look.Stop(); return; } if (first || IsOpen) { first = false; foreach (var n in l) seen.Add(n.Id); } Bar.Dot = l.Any(n => !seen.Contains(n.Id)); seen.IntersectWith(l.Select(n => n.Id)); }
        catch (Exception e) { Shell.Log(e); look.Stop(); }
        finally { asking = false; }
    }
    public static Func<Task<List<Notice>>> Read = FromWindows; // null: Windows does not let us
    static List<Notice> shown, known; static readonly HashSet<string> open = new HashSet<string>(); static readonly List<Glass> glasses = new List<Glass>(); // known: what Windows had at the last look, so the panel opens with its cards already there
    public static bool IsOpen { get { return news != null && news.IsLoaded && !LockScreen.On; } }
    static StackPanel cards; static Border foot; static ScrollViewer news; static FrameworkElement area; static Back behind; static Point corner; // area: what the glass cards lie in, corner: where that is on the screen

    // in the background: Windows takes a tenth of a second to hand them over, and everything on the screen would stand still meanwhile
    static async Task<List<Notice>> FromWindows()
    {
        var may = await Task.Run(() => UserNotificationListener.Current.GetAccessStatus()); // every thread needs a listener of its own
        if (may == UserNotificationListenerAccessStatus.Unspecified) may = await UserNotificationListener.Current.RequestAccessAsync();
        if (may != UserNotificationListenerAccessStatus.Allowed) return known = null;
        var res = await Task.Run(() => Fetch()); return known = res.Where(n => !Banner.Gone.Contains(n.Id)).OrderByDescending(n => n.Time).ToList();
    }
    static async Task<List<Notice>> Fetch()
    {
        var l = UserNotificationListener.Current; var res = new List<Notice>();
        foreach (var n in await l.GetNotificationsAsync(NotificationKinds.Toast))
            try
            {
                var b = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric); if (b == null) continue;
                var t = b.GetTextElements().Select(x => x.Text.Trim()).Where(x => x != "").ToList();
                res.Add(new Notice { Id = n.Id, App = n.AppInfo.DisplayInfo.DisplayName, Aumid = n.AppInfo.AppUserModelId, Title = t.FirstOrDefault() ?? "", Body = string.Join("\n", t.Skip(1)), Time = n.CreationTime.LocalDateTime });
            }
            catch (Exception e) { Shell.Log(e); } // an app that was removed meanwhile: leave its notification out
        return res;
    }
    public static void Remove(List<Notice> gone)
    {
        foreach (var n in gone) try { UserNotificationListener.Current.RemoveNotification(n.Id); } catch (Exception e) { Shell.Log(e); }
        if (IsOpen && shown != null) Show(shown.Except(gone).ToList());
    }
    public static string Ago(DateTime then, DateTime now)
    {
        var d = now - then; if (d.TotalMinutes < 1) return "now"; if (d.TotalHours < 1) return (int)d.TotalMinutes + "m ago";
        if (then.Date == now.Date) return (int)d.TotalHours + "h ago"; return then.Date == now.Date.AddDays(-1) ? "Yesterday" : then.ToString("d MMM");
    }

    public static double Across { get { return 2 * Width + 3 * Side; } } // both columns with what is between and beside them
    // the widgets at the edge of the screen, the notifications in a column of their own beside them. at: the window's corner on the screen, for the glass
    public static FrameworkElement Body(Back back, Point at, double height)
    {
        behind = back; corner = at; shown = null; open.Clear(); cards = new StackPanel(); var mine = new Grid { Height = height }; area = mine;
        Func<HorizontalAlignment, UIElement[], ScrollViewer> column = (where, what) => { var all = new StackPanel { Margin = new Thickness(0, 6, 0, 16) }; foreach (var x in what) all.Children.Add(x); var v = new ScrollViewer { Content = all, Width = Width + 2 * Side, HorizontalAlignment = where, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false }; v.ScrollChanged += (s, e) => { if (mine == area) Bend(); }; mine.Children.Add(v); return v; };
        var tools = Row(); tools.Children.Add(Pill("Notification Settings", () => Go("ms-settings:notifications"))); var o = Pill("Open in Windows", () => { Pop.Close(); N.Keys(0x5B, 0x4E); }); o.Margin = new Thickness(8, 0, 0, 0); tools.Children.Add(o); var left = news = column(HorizontalAlignment.Left, new UIElement[] { cards, tools });
        column(HorizontalAlignment.Right, new UIElement[] { Widgets.Build(Bend, 0, null, null, e =>
        {
            left.Visibility = e == null ? Visibility.Visible : Visibility.Hidden; if (e == null) { Pop.Aside(null, 0, 0, null); return; } // the previews take the place of the notifications for as long as they are there
            mine.Dispatcher.BeginInvoke((Action)(() => { if (mine != area || !Widgets.Picking) return; N.DwmFlush(); Pop.Aside(e, at.X + mine.ActualWidth - Width - 2 * Side, at.Y + 11, () => Widgets.Pick(false)); }), DispatcherPriority.Background);
        }, () => new Size(at.X + mine.ActualWidth - Width - 2 * Side - 40, height - 40)), foot = new Border() }); Foot();
        if (known != null) Show(known.Where(n => !Banner.Gone.Contains(n.Id)).ToList());
        var slide = new TranslateTransform(70, 0); mine.RenderTransform = slide; Action start = () => slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(70, 0, TimeSpan.FromSeconds(.28)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); // once the panel has been drawn for the first time, which takes a few frames
        // Windows does not tell apps like this one about new notifications, so look again while the panel is open
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; t.Tick += (s, e) => { if (mine == area && mine.IsVisible) Load(mine); }; mine.Loaded += (s, e) => { mine.Dispatcher.BeginInvoke(start, DispatcherPriority.Input); Bend(); Load(mine); t.Start(); }; mine.Unloaded += (s, e) => t.Stop();
        return mine;
    }
    static async void Load(FrameworkElement mine)
    {
        try
        {
            var l = await Read(); if (mine != area) return;
            if (l == null) { if (cards.Children.Count == 0) { cards.Children.Add(Card(Text("Notifications are switched off for apps", "Click to open Windows Settings and let desktop apps see them.", ""), () => Go("ms-settings:privacy-notifications"), "Open notification settings", null)); } return; }
            foreach (var n in l) seen.Add(n.Id); Bar.Dot = false;
            if (shown == null || !l.Select(n => n.Id).SequenceEqual(shown.Select(n => n.Id))) Show(l);
        }
        catch (Exception e) { Shell.Log(e); }
    }
    static void Go(string uri) { Pop.Close(); Shell.Run(uri); }

    // ---- glass cards. The glass bends what lies behind each card, so it is drawn again when the cards move
    public static void Host(FrameworkElement v, Back b, Point at) { area = v; behind = b; corner = at; } // for cards somewhere else, on the lock screen
    public static Glass[] In(FrameworkElement v) { return glasses.Where(g => g.IsDescendantOf(v)).ToArray(); }
    public static void Bend() { glasses.RemoveAll(g => !g.IsDescendantOf(area)); foreach (var g in glasses) { Point p = g.TranslatePoint(new Point(), area); if (p.Y < area.ActualHeight && p.Y + g.ActualHeight > 0) g.Redraw(); } }
    public static Grid Pane(FrameworkElement inner, double radius)
    {
        Glass glass = null; Sized(inner); var p = Pop.Panel(inner, radius, behind, s => { Point q = glass != null && glass.IsDescendantOf(area) ? glass.TranslatePoint(new Point(), area) : new Point(); return new Point(corner.X + q.X, corner.Y + q.Y); });
        glass = p.Children.OfType<Glass>().First(); glass.Calm = LockScreen.On || NowPlaying.IsOpen; glasses.Add(glass); p.Margin = new Thickness(Side, 5, Side, 5); return p;
    }
    static Grid Card(FrameworkElement inner, Action act, string name, Action close)
    {
        var g = Pane(Face(inner, act, name), 20); if (close != null) Cross(g, close, name); return g;
    }
    public static Button Face(FrameworkElement inner, Action act, string name)
    {
        var b = Look.B(new Border { Background = Brushes.Transparent, Padding = new Thickness(12, 10, 12, 11), Child = inner }, act, name); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Template = Lights.Bare; // the background makes the empty parts take clicks too
        b.Cursor = System.Windows.Input.Cursors.Hand; return b;
    }
    // the X in the corner, there while the pointer is on the card
    public static void Cross(Grid g, Action close, string name)
    {
        var x = Look.B(new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Look.C(Look.Dark ? "#F0606066" : "#F0FFFFFF"), Child = Look.Glyph("\uE711", 8) }, close, "Clear " + name);
        x.Template = Lights.Bare; x.HorizontalAlignment = HorizontalAlignment.Left; x.VerticalAlignment = VerticalAlignment.Top; x.Margin = new Thickness(-6, -6, 0, 0); x.Opacity = 0; g.Children.Add(x);
        Action see = () => x.Opacity = g.IsMouseOver || x.IsKeyboardFocused ? 1 : 0; g.MouseEnter += (s, e) => see(); g.MouseLeave += (s, e) => see(); x.IsKeyboardFocusedChanged += (s, e) => see();
    }
    public static FrameworkElement Text(string title, string body, string time)
    {
        var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; var top = new DockPanel(); var w = Look.T(time, 11, Look.Dim); w.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(w, Dock.Right); top.Children.Add(w); top.Children.Add(Look.T(title, 13, Look.Fg, true)); s.Children.Add(top);
        if (body != "") { var b = Look.T(body, 12.5, Look.Fg); b.TextWrapping = TextWrapping.Wrap; b.MaxHeight = 52; b.Margin = new Thickness(0, 1, 0, 0); b.Opacity = .85; s.Children.Add(b); }
        return s;
    }

    // ---- notifications, newest first, the ones of one app in a stack that opens with a click
    static void Show(List<Notice> l)
    {
        shown = l; cards.Children.Clear();
        var head = new DockPanel { Margin = new Thickness(Side + 6, 2, Side, 2) };
        if (l.Count > 0) { var c = Pill("Clear all", () => Remove(shown)); DockPanel.SetDock(c, Dock.Right); head.Children.Add(c); }
        head.Children.Add(Shade(Look.T(l.Count == 0 ? "No New Notifications" : "Notifications", 14, Brushes.White, true))); cards.Children.Add(Sized(head));
        foreach (var g in l.GroupBy(n => n.Aumid + "|" + n.App))
        {
            var mine = g.ToList(); string key = g.Key; bool wide = open.Contains(key) || mine.Count == 1;
            if (wide && mine.Count > 1)
            {
                var top = new DockPanel { Margin = new Thickness(Side + 6, 6, Side, 0) }; var less = Pill("Show less", () => { open.Remove(key); Show(shown); }); DockPanel.SetDock(less, Dock.Right); top.Children.Add(less);
                top.Children.Add(Shade(Look.T(mine[0].App, 13, Brushes.White, true))); cards.Children.Add(Sized(top));
            }
            foreach (var x in wide ? mine : mine.Take(1))
            {
                Notice n = x; var row = new DockPanel(); var icon = Look.Tile(Apps.Folder + n.Aumid, n.App); icon.Width = icon.Height = 36; icon.Margin = new Thickness(0, 0, 11, 0); icon.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(icon);
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; text.Children.Add(Text(n.Title == "" ? n.App : n.Title, n.Body, Ago(n.Time, DateTime.Now))); row.Children.Add(text);
                if (!wide) { var more = Look.T(mine.Count - 1 + " more from " + n.App, 11, Look.Dim); more.Margin = new Thickness(0, 3, 0, 0); text.Children.Add(more); }
                var card = Card(row, () => { if (wide) Follow(n, true); else { open.Add(key); Show(shown); } }, n.App + ", " + n.Title, () => Remove(wide ? new List<Notice> { n } : mine));
                if (!wide) // the edge of the next card in the stack
                {
                    card.Margin = new Thickness(Side, 5, Side, 11); var under = new Border { Height = 24, CornerRadius = new CornerRadius(0, 0, 16, 16), Background = Look.C(Look.Dark ? "#90484850" : "#B0E4E4EA"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 12, -6) }; card.Children.Insert(0, under);
                }
                cards.Children.Add(card);
            }
        }
        cards.Dispatcher.BeginInvoke((Action)Bend, DispatcherPriority.Loaded);
    }
    // shortcut: brings the app forward, not the exact message: Windows only lets the app itself answer a click
    public static void Follow(Notice n, bool start)
    {
        if (start) Remove(new List<Notice> { n }); var w = Apps.Windows().FirstOrDefault(x => x.App.Launch == Apps.Folder + n.Aumid || x.App.Aumid == n.Aumid && n.Aumid != ""); Pop.Close();
        if (w != null) Shell.Raise(w.H); else if (start) Shell.Run(Apps.Folder + n.Aumid);
    }

    // ---- small things on the bare desktop
    static TextBlock Shade(TextBlock t) { t.Effect = Look.Shadow(5, .8); return t; }
    public static Button Pill(string text, Action act)
    {
        var b = Look.B(new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(11, 4, 11, 5), Background = Look.C(Look.Dark ? "#D83A3A42" : "#E8F4F4F8"), BorderBrush = Look.Rim(.6), BorderThickness = new Thickness(1), Child = Look.T(text, 12, Look.Fg) }, act, text); b.Template = Lights.Bare; b.Cursor = System.Windows.Input.Cursors.Hand; return b;
    }
    public static void Modify(bool on) { Widgets.Modify(on); Foot(); }
    static StackPanel Row() { return Sized(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) }); }
    static void Foot()
    {
        var s = Row(); bool on = Widgets.Modifying; s.Children.Add(Pill(on ? "Done" : "Modify", () => Modify(!on))); foot.Child = s;
    }

    // ---- the month
    public static FrameworkElement Calendar(bool wide) { var month = new Border { Padding = wide ? new Thickness(14, 12, 14, 12) : new Thickness(9, 11, 9, 6) }; Month(month, DateTime.Today, wide); return month; }
    // the days before the first of a month, in a week that starts on `first`
    public static int Lead(DateTime month, DayOfWeek first) { return ((int)new DateTime(month.Year, month.Month, 1).DayOfWeek - (int)first + 7) % 7; }
    static void Month(Border host, DateTime at, bool wide)
    {
        var s = new StackPanel(); var head = new DockPanel { Margin = new Thickness(6, 0, 0, 4) }; var format = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat;
        foreach (int step in wide ? new[] { 1, -1 } : new int[0]) { int k = step; var b = Look.B(Look.Glyph(k > 0 ? "\uE76C" : "\uE76B", 10), () => Month(host, at.AddMonths(k), wide), k > 0 ? "Next month" : "Previous month"); b.Padding = new Thickness(9, 6, 9, 6); DockPanel.SetDock(b, Dock.Right); head.Children.Add(b); }
        head.Children.Add(Look.T(at.ToString(wide ? "MMMM yyyy" : "MMMM"), wide ? 13.5 : 12, wide ? Look.Fg : Look.C("#FF453A"), true)); s.Children.Add(head);
        var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7 }; int lead = Lead(at, format.FirstDayOfWeek), days = DateTime.DaysInMonth(at.Year, at.Month);
        for (int i = 0; i < 7; i++) { var d = Look.T(wide ? format.ShortestDayNames[((int)format.FirstDayOfWeek + i) % 7] : format.ShortestDayNames[((int)format.FirstDayOfWeek + i) % 7].Substring(0, 1), wide ? 11 : 9.5, Look.Dim, true); d.HorizontalAlignment = HorizontalAlignment.Center; d.Margin = new Thickness(0, 2, 0, 3); g.Children.Add(d); }
        for (int i = 0; i < 42; i++) // always six weeks, so the card keeps its height
        {
            int n = i - lead + 1; var cell = new Grid { Height = wide ? 27 : 17.5 }; g.Children.Add(cell); if (n < 1 || n > days) continue;
            bool today = new DateTime(at.Year, at.Month, n) == DateTime.Today; if (today) cell.Children.Add(new Ellipse { Width = wide ? 26 : 17, Height = wide ? 26 : 17, Fill = Look.C("#FF453A") });
            var t = Look.T(n + "", wide ? 12.5 : 10, today ? Brushes.White : Look.Fg, today); t.HorizontalAlignment = HorizontalAlignment.Center; cell.Children.Add(t);
        }
        s.Children.Add(g); host.Child = s;
    }
}
