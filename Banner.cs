using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

// Notifications that pop up look like the Mac's and come in at the top right. Windows still decides when one shows, for how long and with what sound:
// its own pop-up is only moved out of sight, read, and clicked for the user. Nothing in Windows' settings changes, and it puts its window back by itself.
static class Banner
{
    class Toast { public string Key, App = "", Title = "", Body = ""; public AutomationElement View; public List<KeyValuePair<string, AutomationElement>> Verbs = new List<KeyValuePair<string, AutomationElement>>(); public bool Typing; }
    class Card { public Toast T; public Overlay W; public Border Icon; public double Tall; public bool Over, Gone, Sample; public Notice Known; public DateTime Born = DateTime.UtcNow; } // Gone: Windows has taken its own away

    delegate void Hook(IntPtr hook, int ev, IntPtr h, int obj, int child, int thread, int time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(int from, int to, IntPtr mod, Hook f, int pid, int thread, int flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out int v, int size);
    static readonly Hook onEvent = Event; static IntPtr moves; static int host; static bool listening, watching, plain; static readonly List<Card> cards = new List<Card>();
    public static readonly HashSet<uint> Gone = new HashSet<uint>(); // cleared here; the panel leaves them out until Windows has removed them
    static readonly HashSet<string> done = new HashSet<string>(); // clicked or cleared here, while Windows' own is still going away
    static bool On;

    public static void Listen()
    {
        On = Opt.Get("mac popups", true); if (!On) foreach (var c in cards.ToList()) Close(c);
        Notices.Watch();
        if ((On || LockScreen.On) && !listening) { listening = true; SetWinEventHook(0x8018, 0x8018, IntPtr.Zero, onEvent, 0, 0, 2); }
    }

    static void Event(IntPtr hook, int ev, IntPtr h, int obj, int child, int thread, int time)
    {
        if (!On && !LockScreen.On || obj != 0 || child != 0 || N.Class(h) != "Windows.UI.Core.CoreWindow") return; int pid = N.Pid(h);
        if (pid != host) { if (!N.ExePath(pid).EndsWith("\\ShellExperienceHost.exe", StringComparison.OrdinalIgnoreCase)) return; if (moves != IntPtr.Zero) UnhookWinEvent(moves); host = pid; moves = SetWinEventHook(0x800B, 0x800B, IntPtr.Zero, onEvent, pid, 0, 2); } // it is uncovered while it has no height yet, and grows then, and again when a second one joins
        if (!Popup(h)) return; Put(h); if (On) Watch(h);
    }
    // the pop-up sits in the bottom right corner of the main screen; the same program's other panels are as tall as the screen
    static bool Popup(IntPtr h)
    {
        RECT r; var s = System.Windows.Forms.Screen.PrimaryScreen.Bounds; if (!N.GetWindowRect(h, out r) || r.B - r.T < 40 || r.B - r.T > s.Height * .7 || Math.Abs(r.R - s.Right) > 40 || r.B < s.Bottom - 100) return false;
        return Shown(h);
    }
    static bool Shown(IntPtr h) { int cloak; return N.IsWindowVisible(h) && DwmGetWindowAttribute(h, 14, out cloak, 4) == 0 && cloak == 0; }
    // out of sight, or below the menu bar when it has to stay Windows' own
    static void Put(IntPtr h)
    {
        RECT r; if (!N.GetWindowRect(h, out r)) return; bool plain = Banner.plain && !LockScreen.On; int x = plain ? System.Windows.Forms.Screen.PrimaryScreen.Bounds.Right - (r.R - r.L) : r.L, y = plain ? (int)(Bar.Height * Shell.Scale) : -4000;
        if (r.T != y || r.L != x) N.SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x15);
    }

    // follows Windows' pop-ups for as long as they are up
    static async void Watch(IntPtr h)
    {
        if (watching) return; watching = true; int strange = 0;
        try
        {
            while (On && Shown(h))
            {
                bool odd = false; var now = await Task.Run(() => Read(h, out odd)); bool keep = Keep(now.Any(t => t.Typing), odd, ref strange);
                if (keep != plain) { plain = keep; if (plain) foreach (var c in cards.ToList()) Close(c); Put(h); } // only for as long as that one is up: in a busy chat Windows shows one after another in the same window
                done.RemoveWhere(k => !now.Any(t => t.Key == k));
                if (!plain) { foreach (var c in cards.ToList()) if (!c.Sample && !now.Any(t => t.Key == c.T.Key)) Leave(c); foreach (var t in now) if (!done.Contains(t.Key) && !cards.Any(c => c.T.Key == t.Key)) Show(t); }
                await Task.Delay(200);
            }
        }
        catch (Exception e) { Shell.Log(e); plain = true; Put(h); }
        finally { watching = plain = false; done.Clear(); foreach (var c in cards.ToList()) if (!c.Sample) Leave(c); }
    }
    // Windows' own stays in sight when there is something to type in, or a kind we cannot read, four looks in a row. Between two messages the window is empty for a moment, which is neither
    public static bool Keep(bool typing, bool odd, ref int strange) { strange = odd ? strange + 1 : 0; return typing || strange >= 4; }
    static List<Toast> Read(IntPtr h, out bool odd)
    {
        odd = false; var res = new List<Toast>(); Func<AutomationElement, string, string> id = (e, was) => { try { return e.Current.AutomationId; } catch (ElementNotAvailableException) { return was; } };
        try
        {
            var all = AutomationElement.FromHandle(h); foreach (AutomationElement v in all.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, "FlexibleToastView")))
            {
                var t = new Toast { View = v, Key = string.Join(".", v.GetRuntimeId()) }; // Windows uses one pop-up again for the next message, so the text is part of the key
                var body = new List<string>(); string verb = null;
                foreach (AutomationElement e in v.FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition))
                {
                    var kind = e.Current.ControlType; string i = id(e, ""), text = e.Current.Name;
                    if (kind == ControlType.Edit || kind == ControlType.ComboBox || kind == ControlType.ProgressBar) t.Typing = true;
                    else if (i == "SenderName") t.App = text; else if (i == "Title") t.Title = text;
                    else if (i == "VerbButton") { verb = text; t.Verbs.Add(new KeyValuePair<string, AutomationElement>(text, e)); }
                    else if (i == "VerbText") { if (string.IsNullOrEmpty(verb) && t.Verbs.Count > 0) t.Verbs[t.Verbs.Count - 1] = new KeyValuePair<string, AutomationElement>(text, t.Verbs.Last().Value); }
                    else if (kind == ControlType.Text && text.Trim() != "") body.Add(text.Trim());
                }
                t.Body = string.Join("\n", body); t.Key += "|" + t.App + "|" + t.Title + "|" + t.Body; if (t.Title + t.Body != "") res.Add(t);
            }
            odd = res.Count == 0 && all.FindFirst(TreeScope.Descendants, new NotCondition(new PropertyCondition(AutomationElement.AutomationIdProperty, "ToastCenterScrollViewer"))) != null;
        }
        catch (ElementNotAvailableException) { } catch (COMException) { } // it went away while we were reading
        return res;
    }
    static bool Press(AutomationElement e) { try { ((InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); return true; } catch (Exception x) { if (!(x is ElementNotAvailableException || x is InvalidOperationException || x is COMException)) Shell.Log(x); return false; } }

    // ---- our own card
    // in the corner the user picked, later ones further in
    static double K { get { return Opt.Num("note size", 1, .8, 2); } } static double Width { get { return Math.Round(344 * K); } }
    static bool Left { get { return Opt.Text("note corner", "top right").EndsWith("left"); } }
    static double Place(Card c)
    {
        double before = cards.TakeWhile(o => o != c).Where(o => o.W != null).Sum(o => o.Tall + 10);
        return Opt.Text("note corner", "top right").StartsWith("top") ? Bar.Height - 6 + before : Look.H - (Taskbar.UserHides ? 0 : Dock2.Strip) - c.Tall - 26 - before;
    }
    public static double Deep { get { return Opt.Text("note corner", "top right") == "top right" ? cards.Where(c => c.W != null).Sum(c => c.Tall + 10) : 0; } } // room taken below the menu bar
    static void Settle() { foreach (var c in cards) if (c.W != null && Math.Abs(c.W.Top - Place(c)) > 1) c.W.BeginAnimation(Window.TopProperty, new DoubleAnimation(Place(c), TimeSpan.FromSeconds(.25)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); }

    // how the pop-ups look right now, for the settings window. `again`: while one is up it is only drawn anew
    static int samples;
    public static void Sample()
    {
        var old = cards.FirstOrDefault(c => c.Sample); if (old != null) { cards.Remove(old); if (old.W != null) old.W.Close(); }
        Show(new Toast { Key = "sample" + ++samples, App = "MacShell", Title = "This is a sample", Body = "Notifications will look like this and come in here." }, true, old != null);
    }
    static void Show(Toast t, bool sample = false, bool quiet = false)
    {
        var c = new Card { T = t, Sample = sample }; cards.Add(c); if (!sample) Notices.News(); if ((Notices.IsOpen || LockScreen.On) && !sample) return; // the open panel shows it already, and nobody reads along on the lock screen
        var row = new DockPanel(); c.Icon = new Border { Width = 36, Height = 36, Margin = new Thickness(0, 0, 11, 0), VerticalAlignment = VerticalAlignment.Center, Child = Look.Tile("", t.App) }; row.Children.Add(c.Icon);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; text.Children.Add(Opt.Get("note text", true) ? Notices.Text(t.Title == "" ? t.App : t.Title, t.Body, "now") : Notices.Text(t.App, "New notification", "now")); row.Children.Add(text);
        if (t.Verbs.Count > 0)
        {
            var verbs = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
            foreach (var x in t.Verbs) { var v = x; var p = Notices.Pill(v.Key, () => Act(c, v.Value)); p.Margin = new Thickness(0, 0, 7, 3); verbs.Children.Add(p); } text.Children.Add(verbs);
        }
        var b = Notices.Face(row, () => Act(c, c.Gone ? null : t.View), t.App + ", " + t.Title); b.Width = 344; b.LayoutTransform = new ScaleTransform(K, K); b.Measure(new Size(1000, 1000)); c.Tall = b.DesiredSize.Height;
        double x0 = Left ? -4 : Look.W - Width - 32 + 4, y0 = Place(c), away = (Left ? -1 : 1) * (Width + 40);
        var pane = Pop.Panel(b, 20, Pop.Photo(x0 + 16, y0 + 16, Width, c.Tall), s => new Point(x0 + 16, y0 + 16)); Notices.Cross(pane, () => Dismiss(c), t.App + ", " + t.Title);
        c.W = new Overlay(pane, x0, y0, Width + 32, c.Tall + 32, "Notification"); c.W.Show();
        pane.RenderTransform = new TranslateTransform(); if (!quiet) Slide(pane, away, 0, .35, null); StartClock();
        c.W.MouseEnter += (s, e) => c.Over = true; c.W.MouseLeave += (s, e) => c.Over = false;
        if (sample) { var pic = Look.GlyphTile("\uE7E7", "#5AA9FF", "#2F6FE0"); c.Icon.Child = pic; } else Know(c);
    }
    static void Slide(FrameworkElement e, double from, double to, double time, Action then)
    {
        var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(time)) { EasingFunction = new CubicEase { EasingMode = to == 0 ? EasingMode.EaseOut : EasingMode.EaseIn } }; if (then != null) a.Completed += (s, x) => then();
        e.RenderTransform.BeginAnimation(TranslateTransform.XProperty, a);
    }
    // the pop-up only has the app's name; the list of notifications knows which app it is, for the icon
    static async void Know(Card c)
    {
        try { string app = c.T.App, title = c.T.Title; for (int i = 0; i < 4 && c.Known == null; i++) { var l = await Notices.Read(); if (l == null) return; c.Known = l.FirstOrDefault(n => n.App == app && n.Title == title); if (c.Known == null) await Task.Delay(300); } if (c.Known != null) c.Icon.Child = Look.Tile(Apps.Folder + c.Known.Aumid, c.Known.App); }
        catch (Exception e) { Shell.Log(e); }
    }
    // Windows took its own away: ours goes too, unless the pointer is on it or the user wants them longer
    static void Leave(Card c) { if (c.W == null) { cards.Remove(c); return; } if (c.Gone) return; c.Gone = true; c.T = new Toast { Key = "", App = c.T.App, Title = c.T.Title, Verbs = c.T.Verbs }; Look3(); }
    static System.Windows.Threading.DispatcherTimer clock;
    static void StartClock() { if (clock == null) { clock = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) }; clock.Tick += (s, e) => Look3(); } clock.Start(); }
    static void Look3()
    {
        if (cards.Count == 0 && clock != null) { clock.Stop(); return; } double stay = Opt.Num("note stay", 0, 0, 60);
        foreach (var c in cards.ToList())
        {
            if (c.Over || c.W == null) continue; double age = (DateTime.UtcNow - c.Born).TotalSeconds; bool ask = c.T.Verbs.Count > 0; // one with buttons goes when Windows' own goes: they stop working then, and an alarm must not vanish early
            if (Over(age, stay, c.Gone, ask, c.Sample)) { if (!c.Gone && !c.Sample) done.Add(c.T.Key); Close(c); }
        }
    }
    public static bool Over(double age, double stay, bool gone, bool ask, bool sample) { return sample ? age > Math.Max(5, stay) : stay == 0 || ask ? gone : age > stay; }
    static void Close(Card c) { if (!cards.Remove(c) || c.W == null) return; var w = c.W; w.IsHitTestVisible = false; Slide((FrameworkElement)w.Content, 0, (Left ? -1 : 1) * (Width + 40), .25, w.Close); Settle(); }
    // ours goes at once. Windows often drops the ones waiting behind it when the notification is taken away during its pop-up, so that happens when the hidden pop-up has run out
    static async void Dismiss(Card c)
    {
        var v = c.T.View; done.Add(c.T.Key); Close(c); if (c.Known != null) { var n = c.Known; Gone.Add(n.Id); for (int i = 0; i < 32 && done.Contains(c.T.Key); i++) await Task.Delay(200); Notices.Remove(new List<Notice> { n }); return; }
        IntPtr before = N.GetForegroundWindow(); if (v != null) await Task.Run(() => { try { var x = v.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "DismissButton")); if (x != null) Press(x); } catch (ElementNotAvailableException) { } }); await GiveBack(before);
    }
    // pressing something in Windows' pop-up makes it the front window; the keyboard belongs back where it was
    static async Task<bool> GiveBack(IntPtr before)
    {
        await Task.Delay(500); IntPtr now = N.GetForegroundWindow(); if (now == before) return true; string cls = N.Class(now); if (now != IntPtr.Zero && N.Pid(now) != host && !cls.StartsWith("Shell_") && !cls.StartsWith("ApplicationManager_") && cls != "Progman" && cls != "WorkerW") return false; // an app came forward
       
        Shell.Raise(before); return true;
    }
    // clicks Windows' own for the user, so the app opens the exact message
    static async void Act(Card c, AutomationElement e)
    {
        if (c.Sample) { Close(c); return; } var known = c.Known; bool main = e == c.T.View; IntPtr before = N.GetForegroundWindow(); done.Add(c.T.Key); Close(c); AllowSetForegroundWindow(-1);
        bool ok = e != null && await Task.Run(() => Press(e));
        if (await GiveBack(before) && main && known != null) Notices.Follow(known, !ok); // it is gone already, or the app stayed in the background
    }
}
