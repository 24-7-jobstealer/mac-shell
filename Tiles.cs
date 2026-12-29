using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Windows.Data.Json;

// The widgets of the lock screen: any size from 1x1 to 4x4 on a grid of small squares. One row or column shows a few bits side by side; bigger ones the usual widget, as large as fits, with more bits in the room that is left.
static partial class Widgets
{
    public static double Unit { get { return (Notices.Width + 10) / 4; } } // 2x2 is as big as a small one in the notification centre, 4x2 as a wide one
    // "3x2", or what was saved before there was a grid
    public static int[] Spot(string id, string size)
    {
        var m = Regex.Match(size ?? "", "^([1-4])x([1-4])$"); if (m.Success) return new[] { m.Groups[1].Value[0] - '0', m.Groups[2].Value[0] - '0' };
        return size == "small" || size != "wide" && !Kinds.First(k => k.Id == id).Wide ? new[] { 2, 2 } : id == "music" ? new[] { 4, 1 } : id == "calendar" ? new[] { 3, 3 } : new[] { 4, 2 };
    }
    public static List<KeyValuePair<string, int[]>> Spots(string saved) { return saved.Split(',').Select(x => (x.Trim() + ":").Split(':')).Where(x => x[0] != "note" && Kinds.Any(k => k.Id == x[0])).GroupBy(x => x[0]).Select(g => new KeyValuePair<string, int[]>(g.Key, Spot(g.Key, g.First()[1]))).ToList(); }
    // a click on the corner goes through these, dragging it reaches all of them
    public static int[] Next(int w, int h) { var l = new[] { new[] { 1, 1 }, new[] { 2, 2 }, new[] { 4, 2 }, new[] { 4, 4 } }; return l.FirstOrDefault(x => x[0] * x[1] > w * h) ?? l[0]; }

    // the weather right now, once there is a city: the sign as a picture and the degrees
    public static void Outside(FrameworkElement host, Action<System.Windows.Media.Imaging.BitmapSource, string> set)
    {
        Every(host, 600, async () =>
        {
            string place = Opt.Text("weather place", ""); if (place.Split('|').Length != 4) return;
            try { var c = (await Forecast(place)).GetNamedObject("current"); set(Look.Snap(Drawn((int)c.GetNamedNumber("weather_code"), c.GetNamedNumber("is_day") > 0, 32), 32, 32, 2), Math.Round(c.GetNamedNumber("temperature_2m")) + "\u00B0"); } catch (Exception x) { if (!(x is WebException)) Shell.Log(x); }
        });
    }

    static Grid Tile(Kind k, int w, int h)
    {
        double wide = w * Unit - 10, high = h * Unit - 10; var p = Notices.Pane(Inside(k.Id, k.Make, w, h, wide / Notices.K, high / Notices.K), Math.Min(w, h) == 1 ? 22 : 26); p.Margin = new Thickness(5); p.Width = wide; p.Height = high; return p;
    }
    static FrameworkElement Inside(string id, Func<bool, FrameworkElement> make, int w, int h, double wide, double high)
    {
        if (id == "music") return Song(w, h, wide, high); if (id == "system") return w == 2 && h == 2 ? Load(false) : w == 4 && h == 2 ? Load(true) : Rings(w, h);
        int low = Math.Min(w, h); if (id == "battery" && low == 1) { var row = Dials(Math.Max(w, h), w == 1 ? 1 : 0, false); row.Margin = new Thickness(6); return row; } if (low == 1) return Few(Bits(id), 0, w, h);
        if (w == 4 && h == 2 && id != "calendar") return Fitted(make(true), 344); if (id == "world") return Few(Bits(id), 0, 2, 2);
        var main = low > 2 && (id == "weather" || id == "calendar") ? Fitted(make(true), 262) : Fitted(make(false), 167, 167); if (w == h || id == "battery") return main;
        var more = Bits(id); if (more.Length < 2 || id == "storage") return main; // nothing to add
        var rest = Few(more, 1, w > h ? w - h : w, w > h ? h : h - w); var g = new Grid(); GridLength one = new GridLength(low, GridUnitType.Star), other = new GridLength(Math.Abs(w - h), GridUnitType.Star);
        if (w > h) { g.ColumnDefinitions.Add(new ColumnDefinition { Width = one }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = other }); Grid.SetColumn(rest, 1); } else { g.RowDefinitions.Add(new RowDefinition { Height = one }); g.RowDefinitions.Add(new RowDefinition { Height = other }); Grid.SetRow(rest, 1); }
        g.Children.Add(main); g.Children.Add(rest); return g;
    }
    static Viewbox Fitted(FrameworkElement e, double wide, double high = double.NaN) { return new Viewbox { Child = new Grid { Width = wide, Height = high, Children = { e } } }; }
    static FrameworkElement Few(FrameworkElement[] bits, int from, int w, int h)
    {
        var l = bits.Skip(from).Take(w * h).ToList(); if (l.Count < w * h && h > 1 && w > 1) h = (l.Count + w - 1) / w; var g = new UniformGrid { Columns = h == 1 ? Math.Max(1, l.Count) : w, Rows = w == 1 ? Math.Max(1, l.Count) : h };
        foreach (var e in l) { e.HorizontalAlignment = HorizontalAlignment.Center; e.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(Fitted(e, 78, 78)); } return g;
    }

    // ---- the bits: one fact each, the most important one first. The first is also what a small widget shows
    static FrameworkElement[] Bits(string id)
    {
        if (id == "clock") return new[] { new Border { Width = 70, Height = 70, Child = Face(() => DateTime.Now, true) }, Time(), Says(() => DateTime.Now.ToString("ddd"), () => DateTime.Now.Day + "", true), Says(() => DateTime.Now.Year + "", () => DateTime.Now.ToString("MMM"), false) , Says(() => "Week", () => Week(DateTime.Today) + "", false) };
        if (id == "date") return new[] { Says(() => DateTime.Now.ToString("ddd"), () => DateTime.Now.Day + "", true), Says(() => "Week", () => Week(DateTime.Today) + "", false), Says(() => "Day", () => DateTime.Today.DayOfYear + "", false), Says(() => "Days left", () => (DateTime.IsLeapYear(DateTime.Today.Year) ? 366 : 365) - DateTime.Today.DayOfYear + "", false), Time() };
        if (id == "calendar") return Enumerable.Range(0, 5).Select(i => Says(() => DateTime.Today.AddDays(i).ToString("ddd"), () => DateTime.Today.AddDays(i).Day + "", i == 0)).ToArray();
        if (id == "weather") return Enumerable.Range(0, 5).Select(Day).ToArray();
        if (id == "world") return Cities.Select(x => City(x, 48, 11, false)).Where(x => x != null).ToArray();
        return DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Take(4).Select(Disk).ToArray();
    }
    static FrameworkElement Time() { return Says(() => "Time", () => DateTime.Now.ToString(Opt.Get("bar 24 hours", true) ? "HH:mm" : "h:mm"), false); }
    static FrameworkElement Says(Func<string> top, Func<string> big, bool red)
    {
        var a = Look.T("", 11.5, red ? Look.C("#FF453A") : Look.Dim, true); var b = Look.T("", 32, Look.Fg); b.FontWeight = FontWeights.Light; b.Margin = new Thickness(0, -3, 0, 0); a.HorizontalAlignment = b.HorizontalAlignment = HorizontalAlignment.Center; var s = new StackPanel(); s.Children.Add(a); s.Children.Add(b);
        Action set = () => { a.Text = red ? top().ToUpper() : top(); b.Text = big(); b.FontSize = b.Text.Length > 4 ? 25 : b.Text.Length > 3 ? 27 : 32; }; set(); Every(s, 1, set); return s;
    }
    // 0: right now, 1 and on: the days after today
    static FrameworkElement Day(int i)
    {
        var s = new StackPanel(); Action<string> none = t => { s.Children.Clear(); var x = Look.T(t, 11, Look.Dim); x.TextWrapping = TextWrapping.Wrap; x.TextAlignment = TextAlignment.Center; x.Width = 66; s.Children.Add(x); };
        Every(s, 60, async () =>
        {
            string place = Opt.Text("weather place", ""); if (place.Split('|').Length != 4) { if (i == 0) none("Make it bigger to type your city"); return; }
            try
            {
                var f = await Forecast(place); var c = f.GetNamedObject("current"); var d = f.GetNamedObject("daily"); s.Children.Clear(); Func<string, string> deg = k => Math.Round(d.GetNamedArray(k).GetNumberAt((uint)i)) + "\u00B0"; Action<FrameworkElement> put = e => { e.HorizontalAlignment = HorizontalAlignment.Center; s.Children.Add(e); };
                if (i > 0) put(Look.T(DateTime.ParseExact(d.GetNamedArray("time").GetStringAt((uint)i), "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("ddd"), 11.5, Look.Dim, true));
                put(Drawn((int)(i == 0 ? c.GetNamedNumber("weather_code") : d.GetNamedArray("weather_code").GetNumberAt((uint)i)), i > 0 || c.GetNamedNumber("is_day") > 0, i == 0 ? 30 : 26)); var t = Look.T(i == 0 ? Math.Round(c.GetNamedNumber("temperature_2m")) + "\u00B0" : deg("temperature_2m_max") + " " + deg("temperature_2m_min"), i == 0 ? 25 : 12.5, Look.Fg, i > 0); if (i == 0) t.FontWeight = FontWeights.Light; put(t);
            }
            catch (Exception x) { if (!(x is WebException)) Shell.Log(x); if (i == 0 && s.Children.Count == 0) none("No weather right now"); }
        }); return s;
    }
    static FrameworkElement Disk(DriveInfo d)
    {
        var g = new UniformGrid(); var set = Ring(g, d.Name.TrimEnd('\\'), "#5AA9FF"); bool done = false;
        g.Loaded += async (s, e) => { if (done) return; done = true; try { double used = await System.Threading.Tasks.Task.Run(() => d.IsReady && d.TotalSize > 0 ? 1 - (double)d.TotalFreeSpace / d.TotalSize : 0); set(used, null, null); } catch (Exception x) { Shell.Log(x); } }; g.ToolTip = "How full it is"; return Fitted(g, 92); // a sleeping disk takes seconds to answer
    }
    static FrameworkElement Rings(int w, int h)
    {
        bool four = w > 1 && h > 1; int n = Math.Min(4, w * h); var g = new UniformGrid { Columns = four ? 2 : w == 1 ? 1 : n, Rows = four ? 2 : h == 1 ? 1 : n, VerticalAlignment = VerticalAlignment.Center }; Measure(g, n, four && h > 2);
        foreach (FrameworkElement e in g.Children) e.Margin = four ? new Thickness(w > h ? 14 : 5, 7, w > h ? 14 : 5, 7) : h == 1 && n > 1 ? new Thickness(17, 5, 17, 5) : new Thickness(5); return new Viewbox { Child = g, Margin = new Thickness(four ? 6 : 2) };
    }

    static FrameworkElement Song(int w, int h, double wide, double high)
    {
        if (w == 2 && h == 2 || w == 4 && h == 1) return Music(w == 4); var all = new Grid(); double pad = Math.Min(w, h) == 1 ? 10 : 15, tall = high - 2 * pad, room = wide - 2 * pad; bool side = w > h, one = Math.Min(w, h) == 1;
        double pic = one ? Math.Min(room, tall) : side ? Math.Min(tall, room * .44) : Math.Min(room, tall - 76 - 40 * Math.Max(1, Math.Min(1.5, room / 170))); var p = new Player(all, pic); all.Margin = new Thickness(pad); Action<FrameworkElement, double> size = (e, k) => e.LayoutTransform = new ScaleTransform(k, k);
        foreach (var b in new[] { p.Back, p.Play, p.Next }) b.Padding = new Thickness(8); p.Pic.HorizontalAlignment = HorizontalAlignment.Left;
        if (w == 1 && h == 1) { p.Pic.HorizontalAlignment = HorizontalAlignment.Center; all.Children.Add(p.Pic); var on = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = Look.C("#90000000"), IsHitTestVisible = false }; all.Children.Add(on); p.Play.Foreground = Brushes.White; p.Play.Width = p.Play.Height = pic; p.Play.HorizontalContentAlignment = HorizontalAlignment.Center; size((FrameworkElement)p.Play.Content, .75); all.Children.Add(p.Play); return all; }
        if (one)
        {
            var row = new DockPanel(); p.Pic.HorizontalAlignment = HorizontalAlignment.Center; DockPanel.SetDock(p.Pic, side ? Dock.Left : Dock.Top); row.Children.Add(p.Pic); Panel keys = new UniformGrid { Rows = side ? 1 : 0, Columns = side ? 0 : 1 }; foreach (var b in side || h == 2 ? new[] { p.Play } : h == 3 ? new[] { p.Play, p.Next } : new[] { p.Back, p.Play, p.Next }) { b.HorizontalAlignment = HorizontalAlignment.Center; b.VerticalAlignment = VerticalAlignment.Center; keys.Children.Add(b); }
            if (w == 3) { DockPanel.SetDock(keys, Dock.Right); row.Children.Add(keys); p.Text.Margin = new Thickness(11, 0, 4, 0); row.Children.Add(p.Text); } else row.Children.Add(keys); all.Children.Add(row); return all;
        }
        double big = Math.Max(1, Math.Min(1.5, (side ? room - pic : room) / 170)); var row1 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center }; foreach (var b in new[] { p.Back, p.Play, p.Next }) row1.Children.Add(b); size(row1, big);
        var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; s.Children.Add(p.Text); p.Bar.Margin = new Thickness(0, 6, 0, 0); s.Children.Add(p.Bar); s.Children.Add(row1); var d = new DockPanel(); DockPanel.SetDock(p.Pic, side ? Dock.Left : Dock.Top); p.Pic.Margin = side ? new Thickness(0, 0, 14, 0) : new Thickness(0, 0, 0, 8); if (!side) p.Pic.HorizontalAlignment = HorizontalAlignment.Center; d.Children.Add(p.Pic); d.Children.Add(s); all.Children.Add(d); return all;
    }
}
