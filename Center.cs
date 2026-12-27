using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Windows.Devices.Radios;

// One square in the Control Centre: the round button switches, the text opens its page (or switches too).
class Tile
{
    public Border Root; public bool On; readonly Ellipse dot = new Ellipse(); readonly TextBlock sub, sign; readonly Button knob; readonly string name;
    public Tile(string glyph, string title, Action<Tile> toggle, Action page)
    {
        name = title; bool two = toggle != null && page != null; Action main = () => { if (toggle != null) toggle(this); else page(); }; // two: the arrow opens the options, all the rest switches. Otherwise it is one button
        var icon = new Grid { Width = 30, Height = 30, Margin = new Thickness(8, 0, 8, 0) }; icon.Children.Add(dot);
        sign = Look.Glyph(glyph, 14); icon.Children.Add(sign);
        sub = Look.T("", 11, Look.Dim); var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; text.Children.Add(Look.T(title, 12.5)); text.Children.Add(sub);
        var row = new DockPanel { Background = Brushes.Transparent }; row.Children.Add(icon); var arrow = Look.Glyph("\uE76C", 9); arrow.Foreground = Look.Dim; arrow.Margin = new Thickness(0, 0, 3, 0);
        var end = new Border { Width = 24, Background = Brushes.Transparent, Child = arrow }; // straight at the left, and the round end on the right comes from the button itself
        DockPanel.SetDock(end, Dock.Right); if (page != null && !two) row.Children.Add(end); row.Children.Add(text);
        knob = Look.B(row, main, title); knob.Template = Lights.Bare; var parts = new DockPanel(); Button open = null; if (two) { open = Look.B(end, page, title + " options"); open.Template = Lights.Bare; DockPanel.SetDock(open, Dock.Right); parts.Children.Add(open); } parts.Children.Add(knob);
        // wherever the pointer is, the whole button lights up; the arrow gets a second light when a click opens another menu
        var glow = new Border { Background = Look.Hover, Visibility = Visibility.Hidden }; var all = new Grid(); all.Children.Add(glow); all.Children.Add(parts); Root = Look.ChipBox(18, all, new Thickness(0)); Root.Margin = new Thickness(4); Root.Height = 52; Set(false, "");
        Action see = () => { bool keys = Keys, at = open != null && (open.IsMouseOver || keys && open.IsKeyboardFocused); bool lit = Root.IsMouseOver || keys && knob.IsKeyboardFocused || at, more = at || lit && page != null && !two; glow.Visibility = lit ? Visibility.Visible : Visibility.Hidden; arrow.Foreground = more ? Look.Fg : Look.Dim; end.Background = more ? Look.Hover : Brushes.Transparent; };
        Root.MouseEnter += (s, e) => see(); Root.MouseLeave += (s, e) => see(); foreach (var b in two ? new[] { knob, open } : new[] { knob }) { b.MouseEnter += (s, e) => see(); b.MouseLeave += (s, e) => see(); b.IsKeyboardFocusedChanged += (s, e) => see(); }
    }
    // a click leaves the focus behind, which only someone at the keyboard wants to see
    public static bool Keys { get { return System.Windows.Input.InputManager.Current.MostRecentInputDevice is System.Windows.Input.KeyboardDevice; } }
    public void Set(bool on, string text)
    {
        On = on; sub.Text = text; sub.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible; dot.Fill = on ? Look.Key : Look.C("#808A8A92"); sign.Foreground = on ? Look.C(Look.OnKey) : Brushes.White;
        AutomationProperties.SetHelpText(knob, (on ? "On" : "Off") + (text == "" ? "" : ", " + text));
    }
}

static class Center
{
    static Border host; static int page; // page: goes up on every page change, so late answers for an old page are dropped
    public const double Width = 330;

    public static FrameworkElement Body() { host = new Border { Width = Width, Padding = new Thickness(12) }; Home(); return host; }

    // runs something slow without freezing the panel; errors land in the panel, not in a crash
    static async void Go(Func<Task> work, Action<string> say)
    {
        int at = page; string bad = null;
        try { await work(); } catch (Exception e) { bad = e.Message; Shell.Log(e); }
        if (bad != null && at == page && say != null) say(bad);
    }
    // ask Windows in the background, then show the answer if this page is still open
    static void Fill<X>(Func<Task<X>> ask, Action<X> show) { int at = page; Go(async () => { X v = await ask(); if (at == page) show(v); }, null); }
    static void Fill<X>(Func<X> ask, Action<X> show) { Fill(() => Task.Run(ask), show); }

    static StackPanel Fresh() { page++; var s = new StackPanel(); host.Child = s; return s; }

    static void Home()
    {
        var s = Fresh(); var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-4, -4, -4, 4) }; s.Children.Add(grid);
        var note = Note(""); Action<string> say = t => { note.Text = t; note.Visibility = t == "" ? Visibility.Collapsed : Visibility.Visible; }; say("");
        Func<string, string, Action<Tile>, Action, Tile> add = (g, t, toggle, open) => { var x = new Tile(g, t, toggle, open); grid.Children.Add(x.Root); return x; };

        Tile wifi = null, bt = null, plane = null;
        Action radios = () => Fill(async () => Tuple.Create(await Sys.RadioOn(RadioKind.WiFi), await Sys.RadioOn(RadioKind.Bluetooth), await Task.Run(() => Sys.WifiName())), r =>
        {
            wifi.Set(r.Item1 == true, r.Item1 == null ? "No adapter" : r.Item1 == false ? "Off" : r.Item3 ?? "Not connected"); bt.Set(r.Item2 == true, r.Item2 == null ? "No adapter" : r.Item2 == true ? "On" : "Off");
            plane.Set(r.Item1 != true && r.Item2 != true, "");
        });
        Action<bool, RadioKind[]> radio = (on, kinds) => 
        {
            foreach (var k in kinds) (k == RadioKind.WiFi ? wifi : bt).Set(on, on ? "Turning on\u2026" : "Turning off\u2026");
            Go(async () => { try { foreach (var k in kinds) await Sys.SetRadio(k, on); } finally { radios(); } }, say);
        };
        wifi = add("\uE701", "Wi-Fi", t => radio(!t.On, new[] { RadioKind.WiFi }), Wifi);
        bt = add("\uE702", "Bluetooth", t => radio(!t.On, new[] { RadioKind.Bluetooth }), Bluetooth);
        plane = add("\uE709", "Airplane Mode", t => radio(t.On, new[] { RadioKind.WiFi, RadioKind.Bluetooth }), null);
        radios();

        Tile focus = null, night = null, spot = null, vpn = null;
        focus = add("\uE708", "Focus", t => { bool on = !t.On; Go(async () => { await Task.Run(() => Sys.SetFocus(on)); t.Set(on, on ? "On" : "Off"); }, say); }, null);
        Fill(() => Sys.Focus(), v => focus.Set(v == true, v == null ? "Not available" : v == true ? "On" : "Off"));
        night = add("\uE706", "Night Light", t =>
        {
            if (Sys.Night() == null) { Pop.Close(); Shell.Run("ms-settings:nightlight"); return; }
            Sys.FlipNight(); t.Set(!t.On, t.On ? "Off" : "On");
        }, null);
        Fill(() => Sys.Night(), v => night.Set(v == true, v == null ? "In Settings" : v == true ? "On" : "Off"));
        spot = add("\uE88A", "Hotspot", t => { bool on = !t.On; t.Set(t.On, on ? "Starting\u2026" : "Stopping\u2026"); Go(async () => { string e = await Sys.SetHotspot(on); if (e != null) say(e); await SpotState(t); }, m => { say(m); t.Set(!on, ""); }); }, null);
        Go(() => SpotState(spot), null);
        vpn = add("\uE705", "VPN", null, Vpn);
        Fill(() => Sys.Vpns().FirstOrDefault(Sys.VpnOn), v => vpn.Set(v != null, v ?? "Off"));
        add("\uE776", "Accessibility", null, Access);
        add("\uEC15", "Mirroring", t => { Pop.Close(); N.Keys(0x5B, 0x4B); }, null);
        add("\uE722", "Screenshot", t => { Pop.Close(); N.Keys(0x5B, 0x10, 0x53); }, null);

        var bright = new Border(); s.Children.Add(bright);
        Fill(() => Sys.Panels(), l => { if (l.Count > 0) bright.Child = Slide("\uE706", "Brightness", F(l[0]), l[0].Set, null, Displays); else bright.Child = Row("\uE7F4", "Displays", "", Displays, false); });
        float v0 = Sys.Volume(0);
        if (v0 >= 0) s.Children.Add(Slide(Sys.Muted(0) ? "\uE74F" : "\uE767", "Volume", v0, x => Sys.SetVolume(0, x), g => { bool m = !Sys.Muted(0); Sys.Mute(0, m); g.Text = m ? "\uE74F" : "\uE767"; }, Sound));
        else s.Children.Add(Row("\uE767", "Sound", "No output", Sound, false));

        s.Children.Add(Gap(Look.ChipBox(18, Media(), new Thickness(0)))); s.Children.Add(note);
        var style = Row(null, "Icon style\u2026", "", () => { Pop.Close(); Settings.Show("Appearance"); }, false); style.Margin = new Thickness(0, 7, 0, 0); s.Children.Add(style);
    }
    static double F(Sys.Panel p) { return (p.Now - p.Min) / (double)(p.Max - p.Min); }
    static async Task SpotState(Tile t) { var v = await Task.Run(() => Sys.Hotspot()); t.Set(v == true, v == null ? "Not available" : v == true ? await Task.Run(() => Sys.HotspotInfo()) : "Off"); }

    // ---- building blocks
    static FrameworkElement Gap(Border b) { b.Margin = new Thickness(0, 8, 0, 0); return b; }
    static TextBlock Note(string t) { var n = Look.T(t, 12.5, Look.Dim); n.TextWrapping = TextWrapping.Wrap; n.Margin = new Thickness(10, 8, 10, 6); AutomationProperties.SetLiveSetting(n, AutomationLiveSetting.Polite); return n; }

    // the keys, and once something plays the song drops open above them
    static FrameworkElement Media()
    {
        var all = new StackPanel(); var p = new Player(all, 62); var keys = p.Keys(); var song = p.Whole(); song.Margin = new Thickness(13, 13, 13, 4); song.VerticalAlignment = VerticalAlignment.Top;
        var drop = new Border { Child = song, Height = 0, Opacity = 0, ClipToBounds = true, IsHitTestVisible = false }; p.Bar.IsEnabled = false; all.Children.Add(drop); all.Children.Add(keys); double goal = 0;
        p.Changed = on =>
        {
            song.Measure(new Size(Width - 26, double.PositiveInfinity)); double to = on ? song.DesiredSize.Height : 0; if (Math.Abs(to - goal) < 1) return; goal = to; drop.IsHitTestVisible = on; p.Bar.IsEnabled = on;
            drop.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(to, TimeSpan.FromSeconds(.34)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); drop.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(on ? 1 : 0, TimeSpan.FromSeconds(on ? .4 : .15)));
        };
        return all;
    }
    public static void Light(Button b, Action<bool> show) { Action see = () => show(b.IsMouseOver || Tile.Keys && b.IsKeyboardFocused); b.MouseEnter += (s, e) => see(); b.MouseLeave += (s, e) => see(); b.IsKeyboardFocusedChanged += (s, e) => see(); }
    static FrameworkElement Slide(string glyph, string name, double v, Action<double> set, Action<TextBlock> mute, Action more)
    {
        var d = new DockPanel(); var g = Look.Glyph(glyph, 16); g.Foreground = Look.Fg;
        if (mute != null) { var b = Look.B(g, () => mute(g), "Mute " + name); b.Padding = new Thickness(5, 3, 5, 3); b.Margin = new Thickness(-5, 0, 6, 0); d.Children.Add(b); } else { g.Margin = new Thickness(0, 0, 11, 0); d.Children.Add(g); }
        d.Children.Add(Look.Sl(v, set, name)); if (more == null) return Gap(Look.ChipBox(18, d, new Thickness(13, 8, 13, 8)));
        // the arrow has the whole end of the row, like on the buttons above
        var c = Look.Glyph("\uE76C", 10); c.Foreground = Look.Dim; c.Margin = new Thickness(0, 0, 4, 0); var end = new Border { Width = 30, Background = Brushes.Transparent, Child = c }; var o = Look.B(end, more, name + " options"); o.Template = Lights.Bare; DockPanel.SetDock(o, Dock.Right);
        Light(o, at => { end.Background = at ? Look.Hover : Brushes.Transparent; c.Foreground = at ? Look.Fg : Look.Dim; });
        d.Margin = new Thickness(13, 8, 7, 8); var all = new DockPanel(); all.Children.Add(o); all.Children.Add(d); return Gap(Look.ChipBox(18, all, new Thickness(0)));
    }

    static Button Row(string glyph, string text, string sub, Action act, bool on)
    {
        var d = new DockPanel(); var mark = Look.Glyph(on ? "\uE73E" : "", 12); mark.Width = 16; DockPanel.SetDock(mark, Dock.Right); d.Children.Add(mark);
        if (glyph != null) { var g = Look.Glyph(glyph, 15); g.Width = 28; g.TextAlignment = TextAlignment.Left; d.Children.Add(g); }
        var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; t.Children.Add(Look.T(text, 13)); if (sub != "") t.Children.Add(Look.T(sub, 11, Look.Dim)); d.Children.Add(t);
        var b = Look.B(d, act, text + (sub == "" ? "" : ", " + sub)); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(10, 6, 6, 6); return b;
    }

    static StackPanel Open(string title, out TextBlock note)
    {
        var s = Fresh(); var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) }; var b = Look.B(Look.Glyph("\uE76B", 13), Home, "Back"); b.Padding = new Thickness(9, 7, 9, 7); head.Children.Add(b);
        var t = Look.T(title, 15, null, true); t.Foreground = Look.Fg; t.Margin = new Thickness(4, 0, 0, 0); head.Children.Add(t); s.Children.Add(head);
        note = Note(""); note.Visibility = Visibility.Collapsed; s.Children.Add(note);
        var list = new StackPanel(); s.Children.Add(new ScrollViewer { Content = list, MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false });
        b.Loaded += (o, e) => b.Focus(); return list;
    }
    static Action<string> Say(TextBlock n) { return t => { n.Text = t ?? ""; n.Visibility = string.IsNullOrEmpty(t) ? Visibility.Collapsed : Visibility.Visible; }; }
    static TextBlock Head(string t) { var h = Look.T(t, 11.5, Look.Dim, true); h.Margin = new Thickness(10, 10, 0, 3); return h; }
    static Button More(string text, string uri) { return Row("\uE713", text, "", () => { Pop.Close(); Shell.Run(uri); }, false); }

    // ---- pages
    static void Wifi()
    {
        TextBlock n; var l = Open("Wi-Fi", out n); var say = Say(n);
        Action<List<WifiNet>> show = nets =>
        {
            l.Children.Clear();
            foreach (var x in nets)
            {
                WifiNet w = x; string sub = w.Connected ? "Connected" : w.Saved ? "Saved" : w.Secure ? "Password needed" : "Open, anyone can join";
                l.Children.Add(Row(w.Bars >= 4 ? "\uE701" : w.Bars == 3 ? "\uE874" : w.Bars == 2 ? "\uE873" : "\uE872", w.Name, sub, () =>
                {
                    if (w.Connected) { w.Card.Disconnect(); Wifi(); }
                    else if (w.Company && !w.Saved) { Pop.Close(); Shell.Run("ms-settings:network-wifi"); } // work and school networks need a full sign-in
                    else if (w.Secure && !w.Saved) Password(w);
                    else { say("Connecting to " + w.Name + "\u2026"); Go(async () => { int at = page; string e = await Sys.Join(w, null); if (at != page) return; if (e == null) Wifi(); else say(e); }, say); }
                }, w.Connected));
            }
            l.Children.Add(More("Wi-Fi settings\u2026", "ms-settings:network-wifi"));
        };
        int mine = page; say("Looking for networks\u2026");
        Go(async () =>
        {
            try
            {
                if (await Sys.RadioOn(RadioKind.WiFi) != true) { if (mine == page) { say("Wi-Fi is off."); l.Children.Add(Row("\uE701", "Turn on Wi-Fi", "", () => Go(async () => { await Sys.SetRadio(RadioKind.WiFi, true); Wifi(); }, say), false)); } return; }
                for (int left = 6; ; left--)
                {
                    try
                    {
                        var known = await Sys.Wifi(false); if (mine == page && known.Count > 0) show(known); // what Windows saw last, then a fresh scan
                        var found = await Sys.Wifi(true); if (mine == page) { show(found); say(found.Count == 0 ? "No networks found." : ""); }
                        break;
                    }
                    catch (Exception e) { if (left == 0 || e is UnauthorizedAccessException) throw; if (mine != page) return; Shell.Log(e); }
                    await Task.Delay(1000); // the adapter was only just switched on
                }
            }
            catch (UnauthorizedAccessException) { if (mine == page) { say("Windows only shows networks to apps while Location is on."); l.Children.Add(More("Open Location settings\u2026", "ms-settings:privacy-location")); } }
        }, say);
    }

    static void Password(WifiNet w)
    {
        TextBlock n; var l = Open(w.Name, out n); var say = Say(n);
        var box = new PasswordBox { FontSize = 15, Background = Brushes.Transparent, Foreground = Look.Fg, CaretBrush = Look.Fg, BorderThickness = new Thickness(0) }; AutomationProperties.SetName(box, "Password for " + w.Name);
        l.Children.Add(Head("Password")); l.Children.Add(Look.ChipBox(12, box, new Thickness(10, 7, 10, 7)));
        Action join = () =>
        {
            if (box.Password.Length < 8) { say("Wi-Fi passwords have at least 8 characters."); return; }
            say("Connecting\u2026"); string p = box.Password; Go(async () => { int at = page; string e = await Sys.Join(w, p); if (at != page) return; if (e == null) Wifi(); else say(e); }, say);
        };
        box.KeyDown += (s, e) => { if (e.Key == Key.Enter) join(); }; box.Loaded += (s, e) => box.Dispatcher.BeginInvoke((Action)(() => box.Focus()));
        var b = Row("\uE73E", "Join", "", join, false); b.Margin = new Thickness(0, 8, 0, 0); l.Children.Add(b);
    }

    static void Bluetooth()
    {
        TextBlock n; var l = Open("Bluetooth", out n); var say = Say(n); int mine = page; say("Loading\u2026");
        Go(async () =>
        {
            if (await Sys.RadioOn(RadioKind.Bluetooth) != true) { if (mine == page) { say("Bluetooth is off."); l.Children.Add(Row("\uE702", "Turn on Bluetooth", "", () => Go(async () => { await Sys.SetRadio(RadioKind.Bluetooth, true); Bluetooth(); }, say), false)); } return; }
            var devices = await Sys.Bluetooth(true); var audio = await Task.Run(() => devices.Where(d => Sys.BtAudio(d.Name, null)).ToList()); if (mine != page) return;
            say(devices.Count == 0 ? "No devices yet." : "");
            foreach (var x in devices)
            {
                BtDevice d = x; bool can = audio.Contains(d);
                l.Children.Add(Row(can ? "\uE7F6" : "\uE702", d.Name, d.Connected ? "Connected" : can ? "Click to connect" : "Connects by itself when it is on", () =>
                {
                    if (!can) { say(d.Name + " connects by itself: switch it on or press a button on it."); return; }
                    bool want = !d.Connected; say((want ? "Connecting to " : "Disconnecting ") + d.Name + "\u2026");
                    Go(async () =>
                    {
                        await Task.Run(() => Sys.BtAudio(d.Name, want)); bool ok = false;
                        for (int i = 0; i < 12 && !ok; i++) { await Task.Delay(700); ok = (await Sys.Bluetooth(true)).Any(b => b.Name == d.Name && b.Connected == want); }
                        if (mine != page) return; if (ok) Bluetooth(); else say("Could not reach " + d.Name + ". Is it switched on and close by?");
                    }, say);
                }, d.Connected));
            }
            l.Children.Add(Row("\uE710", "Pair a new device", "", Pair, false)); l.Children.Add(More("Bluetooth settings\u2026", "ms-settings:bluetooth"));
        }, say);
    }

    static void Pair()
    {
        TextBlock n; var l = Open("Pair a new device", out n); var say = Say(n); int mine = page; say("Put the device in pairing mode. Looking, this takes up to half a minute\u2026");
        var ui = host.Dispatcher;
        Go(async () =>
        {
            var found = await Sys.Bluetooth(false); if (mine != page) return; say(found.Count == 0 ? "Nothing found." : "");
            foreach (var x in found)
            {
                BtDevice d = x; l.Children.Add(Row("\uE702", d.Name, "Click to pair", () =>
                { say("Pairing with " + d.Name + "\u2026"); Go(async () => { string e = await Sys.Pair(d, q => (bool)ui.Invoke((Func<bool>)(() => Shell.Ask(q)))); if (mine != page) return; if (e == null) Bluetooth(); else say(e); }, say); }, false));
            }
            l.Children.Add(Row("\uE72C", "Look again", "", Pair, false));
        }, say);
    }

    static void Vpn()
    {
        TextBlock n; var l = Open("VPN", out n); var say = Say(n); var all = Sys.Vpns(); if (all.Count == 0) say("No VPN is set up in Windows. VPN apps have their own switch.");
        foreach (string x in all)
        {
            string v = x; bool on = Sys.VpnOn(v);
            l.Children.Add(Row("\uE705", v, on ? "Connected" : "Click to connect", () => { say(on ? "Disconnecting\u2026" : "Connecting\u2026"); Go(async () => { int at = page; string e = await Sys.SetVpn(v, !on); if (at != page) return; if (e == null) Vpn(); else say(e); }, say); }, on));
        }
        l.Children.Add(More("VPN settings\u2026", "ms-settings:network-vpn"));
    }

    static void Sound()
    {
        TextBlock n; var l = Open("Sound", out n); var say = Say(n);
        foreach (int flow in new[] { 0, 1 })
        {
            int f = flow; l.Children.Add(Head(f == 0 ? "Output" : "Microphone")); var list = Sys.Sounds(f); float v = Sys.Volume(f);
            foreach (var x in list) { Sound s = x; l.Children.Add(Row(f == 0 ? "\uE767" : "\uE720", s.Name, "", () => Go(async () => { await Task.Run(() => Sys.Use(s)); Sound(); }, say), s.Current)); }
            if (list.Count == 0) l.Children.Add(Note("Nothing plugged in."));
            string open = f == 0 ? "\uE767" : "\uE720", shut = f == 0 ? "\uE74F" : "\uEC54";
            if (v >= 0) l.Children.Add(Slide(Sys.Muted(f) ? shut : open, f == 0 ? "Volume" : "Microphone level", v, y => Sys.SetVolume(f, y), g => { bool m = !Sys.Muted(f); Sys.Mute(f, m); g.Text = m ? shut : open; }, null));
        }
        l.Children.Add(More("Sound settings\u2026", "ms-settings:sound"));
    }

    static void Displays()
    {
        TextBlock n; var l = Open("Displays", out n); var bright = new StackPanel(); l.Children.Add(bright);
        Fill(() => Sys.Panels(), ps => { foreach (var x in ps) { bright.Children.Add(Head(x.Name + " brightness")); bright.Children.Add(Slide("\uE706", x.Name + " brightness", F(x), x.Set, null, null)); } });
        l.Children.Add(Head("Use screens as"));
        foreach (var m in new[] { new[] { "Main screen only", "/internal" }, new[] { "Same picture on both", "/clone" }, new[] { "One big desktop", "/extend" }, new[] { "Second screen only", "/external" } })
        { string a = m[1]; l.Children.Add(Row("\uE7F4", m[0], "", () => { Pop.Close(); Shell.Run("DisplaySwitch.exe", a); }, false)); }
        l.Children.Add(More("Display settings\u2026", "ms-settings:display"));
    }

    static void Access()
    {
        TextBlock n; var l = Open("Accessibility", out n);
        Action<string, string, string, Action> add = (g, t, sub, a) => l.Children.Add(Row(g, t, sub, () => { Pop.Close(); a(); }, false));
        add("\uE71E", "Magnifier", "Win+Esc closes it", () => Shell.Run("magnify.exe")); add("\uE7F0", "Live captions", "Win+Ctrl+L", () => N.Keys(0x5B, 0x11, 0x4C));
        add("\uE765", "On-screen keyboard", "", () => Shell.Run("osk.exe")); add("\uED4D", "Narrator", "Win+Ctrl+Enter", () => N.Keys(0x5B, 0x11, 0x0D));
        l.Children.Add(More("Accessibility settings\u2026", "ms-settings:easeofaccess"));
    }
}
