using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Windows.Data.Json;

// How full the batteries of the mouse, headset and so on are. From Halo Battery when it writes its status file: that costs a fifth of a millisecond, and it also knows what hangs on a dongle.
// Without it from Windows, which takes 4 ms and only knows Bluetooth. Nobody here talks to a device itself, so none is kept awake
class Charge
{
    public string Name = "", Kind = "", Note = ""; public int Level = -1; public bool Charging, Asleep; // Level -1: there, but does not say

    static readonly string Halo = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HaloBattery"); public static string File = System.IO.Path.Combine(Halo, "status.json");
    public static bool HaloSilent { get { return Directory.Exists(Halo) && !System.IO.File.Exists(File); } }

    public static List<Charge> All()
    {
        var l = new List<Charge>(); var b = Battery.Ask(); if (b != null) l.Add(new Charge { Name = "This PC", Kind = "pc", Level = b.Percent, Charging = b.Charging, Note = b.Minutes < 0 ? b.Charging ? "Charging" : b.Plugged ? "Plugged in" : "" : Battery.Span(b.Minutes, "h", "m") + (b.Charging ? " to full" : " left") });
        l.AddRange(FromHalo() ?? FromWindows()); return l;
    }
    static List<Charge> FromHalo()
    {
        try { using (var f = new StreamReader(new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) return Read(f.ReadToEnd(), (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds); } // shared for everything: Halo Battery puts a new file in its place
        catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
    }
    // null: not to be used. Halo Battery writes after every look at the devices, every few minutes; one that crashed leaves its last file behind
    public static List<Charge> Read(string json, double now)
    {
        JsonObject o; if (!JsonObject.TryParse(json, out o)) return null; Func<JsonObject, string, bool> yes = (x, k) => Is(x, k, JsonValueType.Boolean) && x.GetNamedBoolean(k); Func<JsonObject, string, double> num = (x, k) => Is(x, k, JsonValueType.Number) ? x.GetNamedNumber(k) : -1; Func<JsonObject, string, string> say = (x, k) => Is(x, k, JsonValueType.String) ? x.GetNamedString(k) : "";
        if (!yes(o, "running") || now - num(o, "updated_unix") > 3600 || !Is(o, "devices", JsonValueType.Array)) return null; var l = new List<Charge>();
        foreach (var v in o.GetNamedArray("devices"))
        {
            if (v.ValueType != JsonValueType.Object) continue; var d = v.GetObject(); bool asleep = yes(d, "asleep"), charging = yes(d, "charging"); if (!yes(d, "online") && !asleep) continue; double left = num(d, "seconds_left");
            l.Add(new Charge { Name = say(d, "name"), Kind = say(d, "kind"), Level = (int)Math.Min(100, num(d, "level")), Charging = charging, Asleep = asleep, Note = asleep ? "Asleep" : yes(d, "full") ? "Full" : charging ? "Charging" : left >= 60 && left < 5e7 ? Battery.Span((int)(left / 60), "h", "m") + " left" : "" });
        }
        return l;
    }
    static bool Is(JsonObject o, string k, JsonValueType t) { return o.ContainsKey(k) && o.GetNamedValue(k).ValueType == t; }

    [StructLayout(LayoutKind.Sequential)] struct Key { public Guid G; public int Id; }
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out int n, string filter, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_ListW(string filter, char[] b, int n, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out int d, string id, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_PropertyW(int d, ref Key k, out int type, byte[] b, ref int n, int flags);
    static byte[] Get(int d, string g, int id) { var k = new Key { G = new Guid(g), Id = id }; int t, n = 512; var b = new byte[n]; if (CM_Get_DevNode_PropertyW(d, ref k, out t, b, ref n, 0) != 0) return new byte[0]; Array.Resize(ref b, n); return b; }
    // gone: also what is not connected, whose level is the last one Windows heard of
    public static List<Charge> FromWindows(bool gone = false)
    {
        var l = new List<Charge>();
        foreach (string from in new[] { "BTHENUM", "BTHLE", "BTHHFENUM" })
        {
            int n, d; if (CM_Get_Device_ID_List_SizeW(out n, from, 0x101) != 0) continue; var b = new char[n]; if (CM_Get_Device_ID_ListW(from, b, n, 0x101) != 0) continue; // 0x101: of this kind, and present
            foreach (string id in new string(b).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (CM_Locate_DevNodeW(out d, id, 0) != 0) continue; var level = Get(d, "104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2); if (level.Length != 1 || level[0] > 100) continue; var on = Get(d, "83DA6326-97A6-4088-9453-A1923F573B29", 15); if (!gone && (on.Length == 0 || on[0] == 0)) continue;
                string name = Encoding.Unicode.GetString(Get(d, "A45C254E-DF1C-4EFD-8020-67D146A850E0", 14)).TrimEnd('\0'); int at = name.IndexOf(" Hands-Free"); if (at > 0) name = name.Remove(at); if (l.All(x => x.Name != name)) l.Add(new Charge { Name = name, Kind = Guess(name), Level = level[0] });
            }
        }
        return l;
    }
    // shortcut: from the name, as Windows keeps the kind somewhere else for every sort of Bluetooth; ask for the class of device if the wrong picture bothers anyone
    public static string Guess(string name) { name = name.ToLowerInvariant(); return name.Contains("mouse") ? "mouse" : name.Contains("keyboard") ? "keyboard" : name.Contains("controller") || name.Contains("dualsense") ? "gamepad" : new[] { "headset", "headphone", "buds", "airpods", "beats" }.Any(name.Contains) ? "headset" : "bluetooth"; }
    public string Glyph { get { switch (Kind) { case "mouse": return "\uE962"; case "keyboard": return "\uE92E"; case "headset": return "\uE7F6"; case "gamepad": case "dualsense": case "dualshock": return "\uE7FC"; case "speaker": return "\uE7F5"; case "microphone": return "\uE720"; case "phone": return "\uE8EA"; case "pc": return "\uE7F8"; case "bluetooth": return "\uE702"; default: return "\uE83F"; } } }
}

// The battery widget: a ring for every device, with a picture of it inside
static partial class Widgets
{
    // max: how many fit. columns 0: next to each other. words: with their names
    // shortcut: four at most, in the order Halo Battery has them; let the user choose when somebody has more
    static Grid Dials(int max, int columns, bool words)
    {
        var g = new Grid { MinHeight = 60 }; string before = null; bool busy = false;
        Every(g, 10, async () =>
        {
            if (busy) return; busy = true;
            try
            {
                var l = await Task.Run((Func<List<Charge>>)Charge.All); string now = string.Join("|", l.Select(c => c.Name + c.Kind + c.Level + c.Charging + c.Asleep + c.Note)) + Charge.HaloSilent; if (now == before) return; before = now; g.Children.Clear();
                if (l.Count == 0) { var t = Look.T(max == 1 ? "\u2013" : Charge.HaloSilent ? "In Halo Battery, open Settings, Advanced and switch on the status file" : "Nothing with a battery is connected", max == 1 ? 25 : 12, Look.Dim); t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; t.MaxWidth = words && columns == 0 ? 250 : 125; g.Children.Add(t); return; }
                l = l.Take(max).ToList(); var u = new UniformGrid(); if (columns == 0) u.Rows = 1; else u.Columns = Math.Min(columns, l.Count); foreach (var c in l) u.Children.Add(Dial(c, words ? Math.Min(140, 296 / l.Count) : l.Count == 1 && columns == 2 ? 110 : 0)); g.Children.Add(new Viewbox { Child = u, StretchDirection = words ? StretchDirection.DownOnly : StretchDirection.Both });
            }
            catch (Exception e) { Shell.Log(e); }
            finally { busy = false; }
        }); return g;
    }
    // words: how much room there is for the name, 0: without
    static FrameworkElement Dial(Charge c, double words)
    {
        const double size = 58, thick = 5; var g = new Grid { Width = size, Height = size }; g.Children.Add(new Ellipse { Stroke = Look.Line, StrokeThickness = thick }); if (c.Level > 0) g.Children.Add(new Ellipse { Stroke = Look.C(c.Level <= 20 && !c.Charging ? "#FF453A" : "#34C759"), StrokeThickness = thick, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform(-90), StrokeDashArray = new DoubleCollection { c.Level / 100.0 * Math.PI * (size - thick) / thick, 1000 } });
        var pic = Look.Glyph(c.Glyph, 23); pic.Foreground = Look.Fg; pic.HorizontalAlignment = HorizontalAlignment.Center; pic.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(pic);
        var s = new StackPanel { Margin = new Thickness(5, 2, 5, 2), Opacity = c.Asleep ? .55 : 1 }; s.Children.Add(g); string much = c.Level < 0 ? "\u2013" : c.Level + "%"; Action<string, double, Brush, bool, double> line = (t, high, color, bold, gap) => { var x = Look.T(t, high, color, bold); x.HorizontalAlignment = HorizontalAlignment.Center; x.TextTrimming = TextTrimming.CharacterEllipsis; x.MaxWidth = Math.Max(74, words); x.Margin = new Thickness(0, gap, 0, 0); s.Children.Add(x); };
        if (c.Charging) { var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) }; row.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M6,0 L0,7 L4,7 L3,12 L9,5 L5,5 Z"), Fill = Look.C("#34C759"), Stretch = Stretch.Uniform, Height = 10, Margin = new Thickness(0, 1, 3, 0), VerticalAlignment = VerticalAlignment.Center }); row.Children.Add(Look.T(much, 13, Look.Fg, true)); s.Children.Add(row); } else line(much, 13, Look.Fg, true, 3);
        if (words > 0) { line(c.Name, 11.5, Look.Dim, false, 0); if (c.Note != "") line(c.Note, 10.5, Look.Dim, false, 0); }
        string says = c.Name + ", " + much + (c.Note == "" ? "" : ", " + c.Note.ToLower()); s.ToolTip = says; s.Background = Brushes.Transparent; AutomationProperties.SetName(s, says); return s;
    }
    static FrameworkElement Power(bool wide)
    {
        if (!wide) { var one = Dials(4, 2, false); one.Margin = new Thickness(10); return one; }
        var s = new DockPanel { Margin = new Thickness(10, 13, 10, 8) }; var top = Title("Batteries"); top.Margin = new Thickness(5, 0, 0, 4); DockPanel.SetDock(top, Dock.Top); s.Children.Add(top); s.Children.Add(Dials(4, 0, true)); return s;
    }
}
