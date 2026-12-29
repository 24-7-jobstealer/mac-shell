using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Makes small pictures twice as large with a neural network, on this PC: browsers hand out covers of 150 x 150 only, whatever the site has.
// The network is Anime4K by bloc97 (MIT, its licence is in the .glsl file), which comes as shaders for video players. This reads the numbers out of them and works them out itself.
class Upscale
{
    class Term { public string From; public int Sign, X, Y; public Vector4 A, B, C, D; } // Sign: 1 only what is above zero, -1 only what is below, 0 all
    class Pass { public string To; public Vector4 Plus; public Term[] Terms; }
    readonly List<Pass> passes = new List<Pass>(); readonly string[] last; // last: for red, green and blue the four new pixels each

    public Upscale(string shader)
    {
        Func<string, float[]> numbers = s => s.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); Func<float[], int, Vector4> four = (n, i) => new Vector4(n[i], n[i + 1], n[i + 2], n[i + 3]);
        foreach (string part in Regex.Split(shader, "^//!DESC", RegexOptions.Multiline).Skip(1))
        {
            if (part.Contains("Depth-to-Space")) { last = Regex.Matches(part, @"^//!BIND (conv\w+)", RegexOptions.Multiline).Cast<Match>().Select(m => m.Groups[1].Value).ToArray(); continue; }
            var names = Regex.Matches(part, @"#define (go?_\d+)\S*(?: y_off\))? \((max\()?(-)?\(?(\w+?)_tex").Cast<Match>().ToDictionary(m => m.Groups[1].Value, m => new Term { From = m.Groups[4].Value, Sign = !m.Groups[2].Success ? 0 : m.Groups[3].Success ? -1 : 1 });
            var terms = Regex.Matches(part, @"mat4\(([^)]*)\) \* (go?_\d+)(?:\((-?[\d.]+), (-?[\d.]+)\))?").Cast<Match>().Select(m => { var n = numbers(m.Groups[1].Value); var t = names[m.Groups[2].Value]; Func<int, int> at = g => m.Groups[g].Success ? (int)double.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture) : 0; return new Term { From = t.From, Sign = t.Sign, X = at(3), Y = at(4), A = four(n, 0), B = four(n, 4), C = four(n, 8), D = four(n, 12) }; }).ToArray();
            passes.Add(new Pass { To = Regex.Match(part, @"^//!SAVE (\w+)", RegexOptions.Multiline).Groups[1].Value, Plus = four(numbers(Regex.Match(part, @"result \+= vec4\(([^)]*)\);").Groups[1].Value), 0), Terms = terms });
        }
    }

    static readonly Lazy<Upscale> ours = new Lazy<Upscale>(() => { using (var r = new StreamReader(System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("upscale"))) return new Upscale(r.ReadToEnd()); });
    // about `high` pixels high, if it takes no more than doubling twice. In the background: 65 ms for a cover of 150 x 150
    public static BitmapSource To(BitmapSource s, double high)
    {
        int w = s.PixelWidth, h = s.PixelHeight; if (h >= high * .75 || w > 1000 || w < 8 || h < 8) return s;
        var one = new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0); var p = new int[w * h]; one.CopyPixels(p, w * 4, 0); for (int i = 0; i < 2 && h < high * .75; i++) { p = ours.Value.Double(p, w, h); w *= 2; h *= 2; }
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, p, w * 4); b.Freeze(); return b;
    }

    // px: 0xRRGGBB, row by row. The result has twice the width and the height
    public int[] Double(int[] px, int w, int h)
    {
        var all = new Dictionary<string, Vector4[]> { { "MAIN", px.Select(p => new Vector4((p >> 16 & 255) / 255f, (p >> 8 & 255) / 255f, (p & 255) / 255f, 1)).ToArray() } };
        foreach (var p in passes)
        {
            var o = new Vector4[w * h]; var from = p.Terms.Select(t => all[t.From]).ToArray(); var pass = p; all[p.To] = o;
            Live.Split(h, y =>
            {
                for (int i = 0; i < pass.Terms.Length; i++)
                {
                    var t = pass.Terms[i]; var f = from[i]; int row = Math.Max(0, Math.Min(h - 1, y + t.Y)) * w, at = y * w; Vector4 a = t.A, b = t.B, c = t.C, d = t.D;
                    for (int x = 0; x < w; x++) { int q = x + t.X; Vector4 v = f[row + (q < 0 ? 0 : q >= w ? w - 1 : q)]; if (t.Sign != 0) v = Vector4.Max(t.Sign < 0 ? -v : v, Vector4.Zero); o[at + x] += a * v.X + b * v.Y + c * v.Z + d * v.W; }
                }
                for (int x = 0; x < w; x++) o[y * w + x] += pass.Plus;
            });
        }
        Vector4[] m = all["MAIN"], r = all[last[0]], g = all[last[Math.Min(1, last.Length - 1)]], l = all[last[last.Length - 1]]; var to = new int[w * h * 4];
        Live.Split(h * 2, y =>
        {
            double v = (y + .5) / 2 - .5; int j = (int)Math.Floor(v), j0 = Math.Max(0, j) * w, j1 = Math.Min(h - 1, j + 1) * w; float fy = (float)(v - j);
            for (int x = 0; x < w * 2; x++)
            {
                double u = (x + .5) / 2 - .5; int i = (int)Math.Floor(u), i0 = Math.Max(0, i), i1 = Math.Min(w - 1, i + 1); float fx = (float)(u - i); var soft = Vector4.Lerp(Vector4.Lerp(m[j0 + i0], m[j0 + i1], fx), Vector4.Lerp(m[j1 + i0], m[j1 + i1], fx), fy); // the plain way, to which the network adds what is missing
                int at = y / 2 * w + x / 2, k = (y & 1) * 2 + (x & 1); to[y * w * 2 + x] = Byte(soft.X + Part(r[at], k)) << 16 | Byte(soft.Y + Part(g[at], k)) << 8 | Byte(soft.Z + Part(l[at], k));
            }
        });
        return to;
    }
    static float Part(Vector4 v, int k) { return k == 0 ? v.X : k == 1 ? v.Y : k == 2 ? v.Z : v.W; }
    static int Byte(float v) { return (int)(Math.Max(0, Math.Min(1, v)) * 255 + .5f); }
}
