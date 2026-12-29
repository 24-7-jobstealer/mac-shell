using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Automation;
using Windows.Data.Json;

// Which parts of a music video are not music, from SponsorBlock, where viewers mark them. The lyrics belong to the song alone, so the clock for them has to stand still meanwhile.
static class Video
{
    // the code of the YouTube video with this title, from the address bar of a browser that has its tab in front. Never looks into the page. In the background
    public static string Id(string title)
    {
        foreach (IntPtr h in Windows(title)) try { string id = Code(Address(AutomationElement.FromHandle(h))); if (id != null) return id; } catch (ElementNotAvailableException) { } catch (System.Runtime.InteropServices.COMException) { }
        return null;
    }
    public static bool Shows(IntPtr h, string title) { if (title.Trim() == "" || !N.IsWindowVisible(h)) return false; string t = N.Title(h); return t.Contains("YouTube") && t.Contains(title); }
    public static List<IntPtr> Windows(string title) { var l = new List<IntPtr>(); N.EnumWindows((h, x) => { if (Shows(h, title)) l.Add(h); return true; }, IntPtr.Zero); return l; }
    // the island asks as soon as a song starts, when its tab is still in front; whoever asks later gets the same answer. The browser changes its title a little after the song
    static readonly Dictionary<string, Task<string>> asked = new Dictionary<string, Task<string>>();
    public static Task<string> Find(string title)
    {
        Task<string> t; if (asked.TryGetValue(title, out t) && (!t.IsCompleted || t.Status == TaskStatus.RanToCompletion && t.Result != null)) return t; if (asked.Count > 300) asked.Clear();
        return asked[title] = Task.Run(async () => { for (int i = 0; i < 3; i++) { if (i > 0) await Task.Delay(1500); string id = Id(title); if (id != null) return id; } return null; });
    }
    static string Address(AutomationElement top)
    {
        var next = new Queue<AutomationElement>(); next.Enqueue(top);
        for (int i = 0; i < 400 && next.Count > 0; i++)
        {
            var e = next.Dequeue(); for (var c = TreeWalker.ControlViewWalker.GetFirstChild(e); c != null; c = TreeWalker.ControlViewWalker.GetNextSibling(c))
            {
                var type = c.Current.ControlType; if (type == ControlType.Document || type == ControlType.TabItem) continue; object v; if (type == ControlType.Edit && c.TryGetCurrentPattern(ValuePattern.Pattern, out v)) { string s = ((ValuePattern)v).Current.Value; if (Code(s) != null) return s; } next.Enqueue(c);
            }
        }
        return "";
    }
    public static string Code(string address) { var m = Regex.Match(address, @"^(?:https?://)?(?:www\.|m\.|music\.)?youtube\.com/watch\?(?:.*&)?v=([\w-]{11})(?:&|#|$)"); return m.Success ? m.Groups[1].Value : null; }

    // from, to in seconds, one after the other. Only the first four letters of the code's fingerprint go there, which thousands of videos share; the right one is picked out here
    public static async Task<double[][]> Breaks(string id, double length)
    {
        string hash; using (var sha = SHA256.Create()) hash = string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(id)).Take(2).Select(b => b.ToString("x2")));
        try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; using (var w = new WebClient { Encoding = Encoding.UTF8 }) { w.Headers["User-Agent"] = "DesktopLyrics/1.0"; return Read(await w.DownloadStringTaskAsync("https://sponsor.ajay.app/api/skipSegments/" + hash + "?category=music_offtopic"), id, length); } } catch (WebException) { return new double[0][]; } // 404: nothing marked
    }
    public static double[][] Read(string answer, string id, double length)
    {
        JsonArray all; if (!JsonArray.TryParse(answer, out all)) return new double[0][]; var mine = all.Select(x => x.GetObject()).FirstOrDefault(o => o.GetNamedString("videoID", "") == id); if (mine == null) return new double[0][];
        var l = new List<double[]>(); foreach (var s in mine.GetNamedArray("segments").Select(x => x.GetObject().GetNamedArray("segment")).Select(a => new[] { a.GetNumberAt(0), a.GetNumberAt(1) }).Where(a => a[1] > a[0] && a[0] < length).OrderBy(a => a[0])) if (l.Count > 0 && s[0] <= l[l.Count - 1][1]) l[l.Count - 1][1] = Math.Max(l[l.Count - 1][1], s[1]); else l.Add(s); return l.ToArray();
    }
    // the picture of the video as YouTube has it. A browser hands on a tiny one
    public static async Task<System.Windows.Media.Brush> Cover(string id, int high)
    {
        foreach (string name in new[] { "maxresdefault", "hq720" }) try { using (var w = new WebClient()) return Player.Picture(await w.DownloadDataTaskAsync("https://i.ytimg.com/vi/" + id + "/" + name + ".jpg"), high); } catch (WebException) { } return null; // 404: old videos have no large one
    }
    // where the song is when the video is at t
    public static double Song(double[][] breaks, double t) { return t - breaks.Sum(b => Math.Max(0, Math.Min(t, b[1]) - b[0])); }
}
