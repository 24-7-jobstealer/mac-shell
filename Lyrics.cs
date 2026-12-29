using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Windows.Data.Json;

// The words of a song from lrclib.net, or from lyrics.ovh when they are not there. Only title and artist go there, and only while the full-screen player is open.
class Lyrics
{
    public bool Loose; public Lyrics Alone; public double Length; public string[] Lines; public double[] At; // Loose: the song is timed, but the video that plays is longer or shorter than it, so where it starts there is not known. Alone: the ones for the song itself, next to those that seem made for this very video. Length: of what the times belong to. At: when each line is sung, null when nobody has timed them

    // ---- asking
    static readonly Dictionary<string, Lyrics> known = new Dictionary<string, Lyrics>(); static DateTime quiet; // known: also the ones without any. quiet: the service had enough or is away
    public static async Task<Lyrics> Find(string title, string by, double length)
    {
        string key = title + "\n" + by + "\n" + Math.Round(length); Lyrics l; if (known.TryGetValue(key, out l)) return l; if (DateTime.UtcNow < quiet) return null;
        try
        {
            l = await Task.Run(async () =>
            {
                var best = await Under(title, by, length, null); string me = Artist(by), other; if (best != null && best.At != null) return best;
                if (!names.TryGetValue(me, out other)) foreach (string a in Others(await Ask("track_name", Halves(title).LastOrDefault() ?? title), title, length)) if (Linked((await Ask("q", me + " " + a)).Select(x => Text(x.GetObject(), "artistName")), me, a)) { names[me] = other = a; break; }
                if (other != null) best = await Under(title, other, length, best); return best ?? await Backup(title, me) ?? (other == null ? null : await Backup(title, other));
            });
        }
        catch (WebException) { quiet = DateTime.UtcNow.AddMinutes(1); return null; }
        if (known.Count > 200) known.Clear(); known[key] = l; return l;
    }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> names = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(); // artists who go by a second name, as found out so far
    static async Task<JsonArray> Ask(string by, string what)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; using (var w = new WebClient { Encoding = System.Text.Encoding.UTF8 }) { w.Headers["User-Agent"] = "DesktopLyrics/1.0"; return JsonArray.Parse(await w.DownloadStringTaskAsync("https://lrclib.net/api/search?" + by + "=" + Uri.EscapeDataString(what))); }
    }
    // lyrics.ovh: fewer songs and never timed, but some that lrclib.net does not have. It finds nothing rather than something else, and takes 5 seconds for that
    static async Task<Lyrics> Backup(string title, string by)
    {
        var h = Halves(title); if (h.Length > 1) by = h[0]; if (h.Length == 0 || by == "") return null;
        try { using (var w = new WebClient { Encoding = System.Text.Encoding.UTF8 }) { w.Headers["User-Agent"] = "DesktopLyrics/1.0"; return Bare(await w.DownloadStringTaskAsync("https://api.lyrics.ovh/v1/" + Uri.EscapeDataString(by) + "/" + Uri.EscapeDataString(h[h.Length - 1]))); } } catch (WebException) { return null; } // 404: not there
    }
    public static Lyrics Bare(string answer)
    {
        JsonObject o; if (!JsonObject.TryParse(answer, out o)) return null; string s = Regex.Replace(Text(o, "lyrics").Replace("\r", ""), @"^\s*Paroles de la chanson.*\n", ""); s = Regex.Replace(s, @"\n{3,}", "\n\n").Trim(); return s == "" ? null : new Lyrics { Lines = s.Split('\n') };
    }
    // the best there is under this artist, timed if possible
    static async Task<Lyrics> Under(string title, string by, double length, Lyrics best) { foreach (string q in Asks(title, by)) { var l = Pick(await Ask("q", q), title, by, length); if (l != null && l.At != null && !l.Loose) return l; if (best == null || best.At == null && l != null && l.At != null) best = l; } return best; }
    // who else has a song with exactly this title and length. That alone is another song in one case out of ten, so it also takes Linked
    public static string[] Others(JsonArray found, string title, double length) { string t = Plain(Halves(title).LastOrDefault() ?? title); return t == "" ? new string[0] : found.Select(x => x.GetObject()).Where(o => Plain(Tidy(Text(o, "trackName"))) == t && Math.Abs(Seconds(o) - length) <= 2).Select(o => Text(o, "artistName")).Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToArray(); }
    // both names stand in one entry, as in "Moe (a.k.a. Other)"
    public static bool Linked(IEnumerable<string> artists, string a, string b) { Func<string, string, bool> has = (s, n) => Plain(n).Length > 2 && Regex.IsMatch(s, @"(?<!\w)" + Regex.Escape(n) + @"(?!\w)", RegexOptions.IgnoreCase); return !has(a, b) && !has(b, a) && artists.Any(s => has(s, a) && has(s, b)); }
    static string Tidy(string s)
    {
        string t = Regex.Replace(s, @"\s*[\(\[\{][^\)\]\}]*[\)\]\}]", " "); t = Regex.Replace(t, @"\s(prod|feat|ft)\b\.?.*$", "", RegexOptions.IgnoreCase); t = Regex.Replace(t, @"\s+", " ").Trim(); return Plain(t) == "" ? s.Trim() : t;
    }
    static string Artist(string s) { return Regex.Replace(s, @"(\s-\sTopic|VEVO)$", "").Trim(); }
    static string Plain(string s) { return new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
    static string[] Halves(string title) { return Regex.Split(Tidy(title), @"\s[-\u2013\u2014]\s").Where(x => x.Trim() != "").ToArray(); }
    // what to look for, the likeliest first: uploads are often called "artist - title (prod. somebody)", with the uploader as the artist
    public static string[] Asks(string title, string by)
    {
        by = Artist(by); var h = Halves(title); var l = new List<string>(); if (h.Length > 1) { l.Add(string.Join(" ", h)); l.Add(h[h.Length - 1] + " " + by); } else l.Add(Tidy(title) + " " + by); return l.Select(x => x.Trim()).Distinct().ToArray();
    }
    // the same song: its title is ours or a part of it, and its artist stands somewhere in what the player says
    public static bool Same(string track, string artist, string title, string by)
    {
        string t = Plain(Tidy(track)), all = Plain(title + " " + Artist(by)); var h = Halves(title); var mine = new[] { Plain(h.Length == 0 ? title : h[h.Length - 1]), Plain(Tidy(title)) }; if (t == "") return track.Trim() == title.Trim();
        return mine.Any(m => m == t || m.Length > 3 && t.Length > 3 && (m.Contains(t) || t.Contains(m))) && Regex.Split(artist, @"[\0,;&/]|\s(?:feat|ft|x)\b\.?\s").Select(Plain).Any(a => a.Length > 1 && all.Contains(a));
    }
    static double Seconds(JsonObject o) { return o.ContainsKey("duration") && o.GetNamedValue("duration").ValueType == JsonValueType.Number ? o.GetNamedNumber("duration") : -999; } // some have none
    static string Text(JsonObject o, string k) { return o.ContainsKey(k) && o.GetNamedValue(k).ValueType == JsonValueType.String ? o.GetNamedString(k) : ""; }
    public static Lyrics Pick(JsonArray found, string title, string by, double length)
    {
        var fit = found.Select(x => x.GetObject()).Where(o => Same(Text(o, "trackName"), Text(o, "artistName"), title, by)).Select(o => new { o, off = Math.Abs(Seconds(o) - length) }).OrderBy(x => x.off).ToList();
        // some were sent in for a video with its length but the times of the song alone: of all with the same times, the length that most have is the true one
        var timed = fit.Select(x => new { d = Seconds(x.o), l = Read(Text(x.o, "syncedLyrics")) }).Where(x => x.l != null && x.d > 0).Select(x => new { x.d, x.l, first = x.l.At[Array.FindIndex(x.l.Lines, s => s != "\u266A")], last = x.l.At[Array.FindLastIndex(x.l.Lines, s => s != "\u266A")] }).ToList();
        var real = timed.Select(x => new { x.l, d = timed.Where(o => Math.Abs(o.first - x.first) < .6 && Math.Abs(o.last - x.last) < .6).GroupBy(o => Math.Round(o.d)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key }).ToList();
        var best = real.OrderBy(x => Math.Abs(x.d - length)).FirstOrDefault(); foreach (var x in real) x.l.Length = x.d; if (best == null) goto plain; var usual = real.GroupBy(x => x.d).OrderByDescending(g => g.Count()).ThenBy(g => Math.Abs(g.Key - length)).First().First();
        if (Math.Abs(best.d - length) <= 4) { if (usual.d < best.d - 4) best.l.Alone = usual.l; return best.l; }
        if ( !Regex.IsMatch(title, @"\b(slowed|sped|speed|reverb|nightcore|remix|live|cover|acoustic|edit|mashup|extended|mix|loop|hours?)\b", RegexOptions.IgnoreCase)) { usual.l.Loose = true; return usual.l; } // those run at another speed or are sung anew
        plain: foreach (var x in fit) { string s = Text(x.o, "plainLyrics").Trim(); if (s != "") return new Lyrics { Lines = s.Replace("\r", "").Split('\n') }; } return null;
    }
    // "[01:23.45]words". null when there is nothing timed in it
    public static Lyrics Read(string lrc)
    {
        var l = new List<KeyValuePair<double, string>>(); foreach (string s in lrc.Split('\n')) { var m = Regex.Match(s.Trim(), @"^((?:\[\d+:\d+(?:[.:]\d+)?\]\s*)+)(.*)$"); if (m.Success) foreach (Match x in Regex.Matches(m.Groups[1].Value, @"\[(\d+):(\d+)(?:[.:](\d+))?\]")) l.Add(new KeyValuePair<double, string>(int.Parse(x.Groups[1].Value) * 60 + double.Parse(x.Groups[2].Value + "." + (x.Groups[3].Success ? x.Groups[3].Value : "0"), CultureInfo.InvariantCulture), m.Groups[2].Value.Trim())); }
        if (!l.Any(x => x.Value != "")) return null; l = l.OrderBy(x => x.Key).ToList(); if (l[0].Key > 3) l.Insert(0, new KeyValuePair<double, string>(0, "")); return new Lyrics { Lines = l.Select(x => x.Value == "" ? "\u266A" : x.Value).ToArray(), At = l.Select(x => x.Key).ToArray() };
    }
    // ---- how much later a song starts than its lyrics say, as the user showed it by clicking a line. Stays on this PC
    static readonly string file = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lyrics.txt"); static List<KeyValuePair<string, double>> shifts;
    static List<KeyValuePair<string, double>> Shifts { get { if (shifts == null) { shifts = new List<KeyValuePair<string, double>>(); if (System.IO.File.Exists(file)) foreach (string s in System.IO.File.ReadAllLines(file)) { int i = s.LastIndexOf('\t'); double d; if (i > 0 && double.TryParse(s.Substring(i + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) shifts.Add(new KeyValuePair<string, double>(s.Substring(0, i), d)); } } return shifts; } }
    public static string Key(string title, string by, double length) { return Regex.Replace(title + " | " + by + " | " + Math.Round(length), @"\s+", " "); }
    public static double? Shift(string key) { return Shifts.Where(x => x.Key == key).Select(x => (double?)x.Value).FirstOrDefault(); }
    public static void Keep(string key, double by) { Shifts.RemoveAll(x => x.Key == key); Shifts.Add(new KeyValuePair<string, double>(key, by)); if (Shifts.Count > 1000) Shifts.RemoveAt(0); System.IO.File.WriteAllLines(file, Shifts.Select(x => x.Key + "\t" + x.Value.ToString("0.0", CultureInfo.InvariantCulture))); }

    // the line that is sung at t, -1 before the first
    public static int Now(double[] at, double t) { int i = Array.BinarySearch(at, t); if (i < 0) return ~i - 1; while (i + 1 < at.Length && at[i + 1] == at[i]) i++; return i; }
}

// The words next to the cover: the line that is sung is bright and stays at the same height, the others fade with the distance.
class Words : Grid
{
    readonly double u; Lyrics l; StackPanel all; TranslateTransform move; TextBlock[] rows; double[] seen; int now; Func<double, double> map; public Action<int> Picked; // map: from the time of the video to that of the song, null when it is not known. Picked: the user clicked the line that is sung now
    public Words(double width, double height, double scale) { Width = width; Height = height; u = scale; ClipToBounds = true; }
    public void Set(Lyrics words, Func<double, double> to = null)
    {
        l = words; map = to; Children.Clear(); all = null; now = -2; if (l == null) return; bool timed = l.At != null && map != null, ask = l.At != null && map == null;
        all = new StackPanel { VerticalAlignment = VerticalAlignment.Top, RenderTransform = move = new TranslateTransform() }; rows = l.Lines.Select(x => { var t = Look.T(x, (timed ? 29 : 20) * u, Brushes.White, true); t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.Width = Width; t.Margin = new Thickness(0, 0, 0, (timed ? 17 : 5) * u); t.Opacity = timed ? 0 : .85; all.Children.Add(t); return t; }).ToArray(); if (ask) { var h = Look.T("This video is cut differently from the song. Click the line you hear and the lyrics follow.", 17 * u, Look.C("#C8FFFFFF")); h.TextWrapping = TextWrapping.Wrap; h.Width = Width; h.Margin = new Thickness(0, 0, 0, 20 * u); all.Children.Insert(0, h); }
        if (l.At != null) for (int i = 0; i < rows.Length; i++) { int k = i; rows[i].Background = Brushes.Transparent; rows[i].Cursor = System.Windows.Input.Cursors.Hand; rows[i].ToolTip = "Click the line you hear and the lyrics follow"; rows[i].MouseLeftButtonUp += (s, e) => { if (Picked != null && (map == null || seen[k] > .1)) Picked(k); }; } seen = new double[rows.Length];
        if (timed) { var c = new Canvas(); c.Children.Add(all); Children.Add(c); } else Children.Add(new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false, VerticalAlignment = VerticalAlignment.Center, OpacityMask = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.Black, .86), new GradientStop(Colors.Transparent, 1) }, 90) }); // it goes on below
        UpdateLayout(); BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(.5)));
    }
    public static double Light(int away) { return away == 0 ? 1 : away > 0 ? Math.Max(0, .5 - .1 * (away - 1)) : Math.Max(0, .32 + .1 * (away + 1)); }
    public void At(double seconds)
    {
        if (l == null || l.At == null || map == null) return; int i = Lyrics.Now(l.At, map(seconds) + .2); if (i == now) return; bool jump = now == -2; now = i; // a little early: the line needs a moment to get there
        var row = rows[Math.Max(0, i)]; double y = Height * .42 - row.TranslatePoint(new Point(0, row.ActualHeight / 2), all).Y; var time = TimeSpan.FromSeconds(jump ? 0 : .5); var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, time) { EasingFunction = ease }); for (int k = 0; k < rows.Length; k++) { double to = Light(k - i); if (to == seen[k]) continue; seen[k] = to; rows[k].BeginAnimation(OpacityProperty, new DoubleAnimation(to, time)); }
    }
}
