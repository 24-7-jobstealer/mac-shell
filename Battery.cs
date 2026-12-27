using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

// The battery in the menu bar: charge, whether it is charging, and how long it lasts or takes. Not there on a PC without one.
static class Battery
{
    [StructLayout(LayoutKind.Sequential)] struct Raw { public byte Plugged, Present, Charging, Draining, A, B, C, Tag; public uint Max, Left; public int Rate; public uint Seconds, Low, Warn; } // SYSTEM_BATTERY_STATE
    [DllImport("powrprof.dll")] static extern int CallNtPowerInformation(int what, IntPtr give, int giveSize, out Raw r, int size);

    public class State { public bool Plugged, Charging; public int Percent, Minutes = -1; } // Minutes: until empty or full, -1 when Windows does not know yet

    public static Func<State> Ask = () => { Raw r; return CallNtPowerInformation(5, IntPtr.Zero, 0, out r, Marshal.SizeOf(typeof(Raw))) != 0 || r.Present == 0 ? null : Make(r.Plugged != 0, r.Charging != 0, r.Max, r.Left, r.Rate, r.Seconds); };
    // rate: what flows in or out right now, in the same unit as max and left; int.MinValue when unknown. seconds: Windows' own estimate until empty, uint.MaxValue when unknown
    public static State Make(bool plugged, bool charging, uint max, uint left, int rate, uint seconds)
    {
        if (max == 0) return null; left = Math.Min(left, max); double flow = rate == int.MinValue ? 0 : Math.Abs((double)rate), m = -1;
        if (charging) { if (flow > 0 && left < max) m = (max - left) * 60.0 / flow; } else if (!plugged) { if (seconds != uint.MaxValue && seconds > 0) m = seconds / 60.0; else if (flow > 0) m = left * 60.0 / flow; }
        return new State { Plugged = plugged, Charging = charging, Percent = (int)Math.Round(left * 100.0 / max), Minutes = m < 0 || m > 48 * 60 ? -1 : Math.Max(1, (int)Math.Round(m)) }; // just after plugging in or out the flow is close to nothing, and the time absurd
    }

    // above an hour in steps of five minutes: it is an estimate, and would jump around otherwise
    public static string Span(int m, string hour, string min) { if (m >= 60) m = (int)Math.Round(m / 5.0) * 5; string h = m / 60 + hour, rest = m % 60 + min; return m < 60 ? rest : m % 60 == 0 ? h : h + " " + rest; }
    public static string Short(State s) { return s.Percent + "%" + (s.Minutes < 0 ? "" : " \u00B7 " + Span(s.Minutes, "h", "m") + (s.Charging ? " to full" : " left")); }
    public static string Says(State s)
    {
        if (s.Charging) return s.Minutes < 0 ? "Charging" : "Charging, full in about " + Span(s.Minutes, " h", " min");
        if (s.Plugged) return s.Percent >= 98 ? "Fully charged" : "Plugged in, not charging"; // many laptops stop at 80% to spare the battery
        return s.Minutes < 0 ? "On battery, working out the time left" : "About " + Span(s.Minutes, " h", " min") + " left";
    }

    public static bool Shown(State s) { return s != null && !(s.Plugged && s.Percent == 100); } // full and plugged in: nothing to tell

    static readonly List<Action> views = new List<Action>(); static State now; static int asked; static bool any;
    public static void Forget() { views.Clear(); }
    public static void Tick()
    {
        if (views.Count == 0 || any && unchecked(Environment.TickCount - asked) < 2000) return; any = true; asked = Environment.TickCount; now = Ask(); foreach (var v in views) v();
    }

    // one per menu bar
    public static void Face(Func<UIElement, Button> add)
    {
        var fill = new Border { CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(1.5) };
        Geometry power = Geometry.Parse("M6,0 L0,7 L4,7 L3,12 L9,5 L5,5 Z"), plug = Geometry.Parse("M1.5,0 H3 V3 H6 V0 H7.5 V3 H9 V6 C9,8 7,9 5.4,9 V12 H3.6 V9 C2,9 0,8 0,6 V3 H1.5 Z");
        var sign = new System.Windows.Shapes.Path { Fill = Look.Fg, Stretch = Stretch.Uniform, Height = 9, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var inside = new Grid(); inside.Children.Add(fill); inside.Children.Add(sign);
        var body = new Border { Width = 24, Height = 12, CornerRadius = new CornerRadius(3.5), BorderThickness = new Thickness(1), BorderBrush = Look.Dim, Child = inside }; var nub = new Border { Width = 2, Height = 4, CornerRadius = new CornerRadius(0, 1.5, 1.5, 0), Background = Look.Dim, Margin = new Thickness(1, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        var text = Look.T("", 13); var row = new StackPanel { Orientation = Orientation.Horizontal }; body.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(body); row.Children.Add(nub); row.Children.Add(text);
        var b = add(row);
        Action paint = () =>
        {
            bool show = Shown(now); b.Visibility = show ? Visibility.Visible : Visibility.Collapsed; if (!show) return; string t = Short(now); if (text.Text != t) text.Text = t;
            fill.Width = Math.Max(1.5, 19 * now.Percent / 100.0); fill.Background = now.Plugged ? Look.C("#34C759") : now.Percent <= 20 ? Look.C("#FF453A") : Look.Fg; sign.Data = now.Charging ? power : now.Plugged ? plug : null;
            string says = Says(now); b.ToolTip = says; AutomationProperties.SetName(b, "Battery, " + now.Percent + "%, " + says);
        };
        views.Add(paint); paint();
    }

    // what a click on it opens
    public static FrameworkElement Panel()
    {
        var s = new StackPanel { Width = 270 }; if (now == null) return s; var top = new DockPanel { Margin = new Thickness(16, 13, 16, 0) };
        var p = Look.T(now.Percent + "%", 13, Look.Fg); p.Opacity = .7; DockPanel.SetDock(p, Dock.Right); top.Children.Add(p); top.Children.Add(Look.T("Battery", 13, Look.Fg, true)); s.Children.Add(top);
        var says = Look.T(Says(now), 12, Look.Dim); says.Margin = new Thickness(16, 3, 16, 7); s.Children.Add(says); s.Children.Add(new Border { Height = 1, Background = Look.Line, Margin = new Thickness(14, 0, 14, 0) });
        s.Children.Add(Pop.MenuBody(new[] { new Item { Text = "Battery settings\u2026", Do = () => Shell.Run("ms-settings:powersleep") } })); return s;
    }
}
