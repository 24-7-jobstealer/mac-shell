using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

// Bends what is painted on a square towards the edge of a rounded tile, like the rim of a thick piece of glass. Runs on the graphics card.
class Lens : ShaderEffect
{
    // the shape is the same as in Art.cs: corners of 23%. Colours part a little at the rim. As short as it is because old and missing graphics cards take 64 steps
    const string Code = @"sampler2D s : register(s0); float open : register(c0); // 1: all of it, 0: only the rim
float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 d = uv - .5, q = abs(d) - .27, m = max(q, 0); float len = length(m), most = max(q.x, q.y), depth = .23 - len - min(most, 0);
    float2 way = sign(d) * (most > 0 ? m / max(len, .0001) : step(most, q)); float u = 1 - saturate(depth / .2), push = .4 * (1 - sqrt(1 - u * u));
    float4 c = tex2D(s, uv - way * push); c.r = tex2D(s, uv - way * push * 1.2).r; c.b = tex2D(s, uv - way * push * .8).b; return c * saturate(depth * 60) * saturate(u * 3 + open);
}";
    [ComImport, Guid("8BA5FB08-5195-40E2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IBlob { [PreserveSig] IntPtr Pointer(); [PreserveSig] IntPtr Size(); }
    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)] static extern int D3DCompile(byte[] src, IntPtr size, string name, IntPtr defines, IntPtr include, string entry, string target, int flags, int more, out IBlob code, out IBlob errors);

    public static byte[] Compile(out string error) { return Compile(Code, "ps_2_0", out error); }
    public static byte[] Compile(string code, string target, out string error)
    {
        var src = Encoding.ASCII.GetBytes(code); IBlob b, e; error = null; int hr = D3DCompile(src, (IntPtr)src.Length, null, IntPtr.Zero, IntPtr.Zero, "main", target, 0, 0, out b, out e);
        if (hr != 0) { error = e == null ? "0x" + hr.ToString("X") : Marshal.PtrToStringAnsi(e.Pointer()); return null; }
        var o = new byte[(int)b.Size()]; Marshal.Copy(b.Pointer(), o, 0, o.Length); return o;
    }

    // the shader, ready to be used by New
    public static byte[] Load(string code, string target)
    {
        try { string error; var made = Compile(code, target, out error); if (made == null) { Shell.Log(new Exception(target + ": " + error)); } return made; }
        catch (DllNotFoundException e) { Shell.Log(e); return null; }
    }
    // one for every effect: a shared one remembers all effects that ever used it, and with them their windows and pictures
    public static PixelShader New(byte[] made) { var s = new PixelShader(); s.SetStreamSource(new MemoryStream(made)); return s; }
    static byte[] shader; static bool tried;
    // null when it cannot be made here; the icons then simply stay unbent
    public static Lens Make()
    {
        if (!tried) { tried = true; shader = Load(Code, "ps_2_0"); }
        return shader == null ? null : new Lens();
    }
    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(Lens), 0);
    static readonly DependencyProperty WholeProperty = DependencyProperty.Register("Whole", typeof(double), typeof(Lens), new UIPropertyMetadata(1.0, PixelShaderConstantCallback(0)));
    public bool Whole { set { SetValue(WholeProperty, value ? 1.0 : 0.0); } }
    Lens() { PixelShader = Lens.New(shader); UpdateShaderValue(InputProperty); UpdateShaderValue(WholeProperty); }
}

// A panel that pours out of a dock icon and back into it: narrow at the icon, widening from the top down until it is a plain rectangle.
class Pour : ShaderEffect
{
    const string Code = @"sampler2D s : register(s0); float t : register(c0); float2 Foot : register(c1); // t 0: gone, 1: all there. Foot: where the icon is and how narrow it gets there, both as a part of the width
float4 main(float2 uv : TEXCOORD) : COLOR
{
    float high = max(smoothstep(0, .75, t), .001), v = (uv.y - 1 + high) / high, w = lerp(Foot.y, 1, lerp(smoothstep(0, .8, t), smoothstep(.3, 1, t), smoothstep(0, 1, v)));
    float2 p = float2(.5 + (uv.x - lerp(Foot.x, .5, (w - Foot.y) / (1 - Foot.y))) / w, v); return tex2D(s, p) * (all(p == saturate(p)) ? saturate(t * 12 - 1) : 0);
}";
    static byte[] shader; static bool tried;
    public static byte[] Compile(out string error) { return Lens.Compile(Code, "ps_3_0", out error); }
    static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(Pour), 0, SamplingMode.Bilinear);
    static readonly DependencyProperty T = DependencyProperty.Register("T", typeof(double), typeof(Pour), new UIPropertyMetadata(0.0, PixelShaderConstantCallback(0)));
    static readonly DependencyProperty Foot = DependencyProperty.Register("Foot", typeof(Point), typeof(Pour), new UIPropertyMetadata(new Point(), PixelShaderConstantCallback(1)));
    Pour(double t, Point foot) { PixelShader = Lens.New(shader); SetValue(T, t); SetValue(Foot, foot); UpdateShaderValue(InputProperty); UpdateShaderValue(T); UpdateShaderValue(Foot); }

    // closing in the middle of opening goes back from there. Without the effect, or with animations off in Windows, it is simply there or gone
    public static void Run(UIElement e, bool open, Point foot, Action then)
    {
        if (!tried) { tried = true; shader = Lens.Load(Code, "ps_3_0"); }
        if (shader == null || !SystemParameters.ClientAreaAnimation) { if (then != null) then(); return; }
        var was = e.Effect as Pour; var p = new Pour(was != null ? (double)was.GetValue(T) : open ? 0 : 1, foot); e.Effect = p;
        var a = new DoubleAnimation(open ? 1 : 0, TimeSpan.FromMilliseconds(open ? 380 : 240)) { EasingFunction = new SineEase { EasingMode = open ? EasingMode.EaseOut : EasingMode.EaseInOut } };
        a.Completed += (s, x) => { if (open && e.Effect == p) e.Effect = null; if (then != null) then(); }; p.BeginAnimation(T, a); // the effect goes when it is done: sharp text, no work
    }
}

// Liquid glass: a clear slab with a rounded edge. What lies behind is bent the way a real edge would (Snell's law), the middle is clear,
// and a hairline of light runs around it. Made for each pixel by the graphics card, so it can follow moving things.
class Liquid : ShaderEffect
{
    const string Code = @"sampler2D fine : register(s0);
float4 Shape : register(c0); // width, height, corner radius, width of the rounded edge
float4 Valid : register(c1); // where there is a picture
float4 Mix : register(c4); // x 1: the middle is left open. y 1: on an HDR screen
float4 Tint : register(c2); float4 Opt : register(c3); // thickness, 1 dark -1 light 0 neither, how bright it is behind the whole panel, how much shade and haze
static const float3 Grey = float3(.3, .59, .11);
static float3 O = 0; static float T = 1; // what lies on the glass, and how much of what is behind it comes through
// On an HDR screen Windows mixes light and not colour numbers, and changes how see-through a colour is by how bright it is: with this one it covers as much as Seen says (measured, not documented).
// Untouched, everything half see-through comes out far too bright over dark things, as a frame inside the glass
float Light(float v) { return v <= .04045 ? v / 12.92 : pow((abs(v) + .055) / 1.055, 2.4); }
float Bow(float a) { return a * (.1516 + a * (.8128 + a * .0356)); }
float Seen(float a, float light) { return lerp(1 - Bow(1 - a), Bow(a), light); }
float Asked(float3 o, float a, float b) // o: colour times a. b: how bright it is behind
{
    float c = saturate(dot(o, Grey) / max(a, .001)), full = Light(c), under = Light(b), gap = full - under; if (abs(gap) < .0005) return a;
    float want = saturate((Light(c * a + b * (1 - a)) - under) / gap), low = 0, high = 1; [unroll] for (int i = 0; i < 9; i++) { float half1 = (low + high) / 2; if (Seen(half1, full) < want) low = half1; else high = half1; } return (low + high) / 2;
}
void Over(float3 c, float a) { O = lerp(O, c, a); T *= 1 - a; }
float2 Uv(float2 p) { return clamp(p / Shape.xy, Valid.xy, Valid.zw); }
float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = uv * Shape.xy, c = p - Shape.xy / 2, q = abs(c) - (Shape.xy / 2 - Shape.z), m = max(q, 0); float len = length(m), most = max(q.x, q.y), depth = Shape.z - len - min(most, 0);
    float cover = saturate(depth + .5); clip(cover - .002);
    float2 side = float2(c.x < 0 ? -1 : 1, c.y < 0 ? -1 : 1), way = most > 0 ? side * m / max(len, .0001) : side * (q.x > q.y ? float2(1, 0) : float2(0, 1));
    // the surface: a quarter of a squircle, H high
    float H = Opt.x, a = 1 - saturate(depth / Shape.w), a4 = a * a * a * a, rise = pow(max(1 - a4, 0), .25), slope = a * a * a / pow(max(1 - a4, .001), .75) * H / Shape.w;
    float into = atan(slope), turn = into - asin(sin(into) / 1.5), push = min((rise * H + H * .7) * tan(turn), min(Shape.x, Shape.y) * .45);
    float3 sum = 0, all = 0; [unroll] for (int i = 0; i < 9; i++) // red bends less than blue; many steps also keep the squeezed picture at the rim smooth
    {
        float t = i / 8.0; float3 w = float3(1 - t, 1 - abs(2 * t - 1), t) + .08; sum += tex2Dlod(fine, float4(Uv(p - way * push * (.93 + .14 * t)), 0, 0)).rgb * w; all += w;
    }
    float3 col = sum / all; float l = Opt.z; // the whole panel gets one shade, so nothing smoky shows
    if (Opt.y > 0) Over(0, Opt.w * (1 - 1 / (1 + max(0, l - .45) * 2.7))); else if (Opt.y < 0) Over(1, Opt.w * (1 - 1 / (1 + max(0, .5 - l) * 2.7)));
    if (Opt.y >= 0) Over(1, Opt.w * .075 * (1 - l)); // over black it would not be there at all
    Over(Tint.rgb, Tint.a);
    float solid = 1 - T, own = max(1 - Mix.x, step(.18, a)); float3 on = O; // so far the middle: a shade that Windows lays over what is really there
    if (Mix.y > 0 && solid < .999)
    {
        float n = Asked(O, solid, l), s = Seen(n, Light(saturate(dot(O, Grey) / max(solid, .001)))); float3 c = saturate(O / max(solid, .001)); on = c * n; solid = n;
        float3 sum1 = float3(Light(c.r), Light(c.g), Light(c.b)) * s + float3(Light(col.r), Light(col.g), Light(col.b)) * (1 - s); O = sum1 <= .0031308 ? sum1 * 12.92 : 1.055 * pow(abs(sum1), 1 / 2.4) - .055; // the rim, just as Windows would mix it
    }
    else O += T * col;
    T = 1;
    float lit = dot(way, float2(-.45, -.893)), up = max(lit, 0), down = max(-lit, 0); // light from the top left, and coming out again at the bottom right
    Over(0, .14 * a * a * (1 - up)); // the edge turns away from the light
    float glow = a4 * a * (.05 + .22 * up * up + .14 * down * down), hair = saturate(1.6 - depth) * (.2 + .62 * up * up + .42 * down * down);
    Over(1, saturate(glow + hair));
    float3 o = lerp(on, O, own); solid = max(lerp(solid, 1, own), .012); // never quite open: clicks would fall through
    if (Mix.y > 0 && solid < .999) { float grain = (frac(52.9829189 * frac(dot(floor(p), float2(.06711056, .00583715)))) - .5) / 255; o += grain; solid += grain; } // the grain hides the steps between two shades
    return float4(o, solid) * cover;
}";
    static byte[] shader; static bool tried;
    public static byte[] Compile(out string error) { return Lens.Compile(Code, "ps_3_0", out error); }
    // null when the graphics card cannot do it; Glass then draws by itself
    public static Liquid Make() { if (!tried) { tried = true; shader = Lens.Load(Code, "ps_3_0"); } return shader == null ? null : new Liquid(); }

    static readonly DependencyProperty FineProperty = RegisterPixelShaderSamplerProperty("Fine", typeof(Liquid), 0, SamplingMode.Bilinear);
    static DependencyProperty Const(string name, int n) { return DependencyProperty.Register(name, typeof(Point4D), typeof(Liquid), new UIPropertyMetadata(new Point4D(), PixelShaderConstantCallback(n))); }
    static readonly DependencyProperty Shape = Const("Shape", 0), Valid = Const("Valid", 1), Tint = Const("Tint", 2), Opt = Const("Opt", 3), Mix = Const("Mix", 4);
    Liquid() { PixelShader = Lens.New(shader); foreach (var p in new[] { FineProperty, Shape, Valid, Tint, Opt, Mix }) UpdateShaderValue(p); Open(false, false); }
    public void Open(bool open, bool hdr) { SetValue(Mix, new Point4D(open ? 1 : 0, hdr ? 1 : 0, 0, 0)); }
    public void Set(Point4D shape, Point4D valid, Point4D tint, Point4D opt) { SetValue(Shape, shape); SetValue(Valid, valid); SetValue(Tint, tint); SetValue(Opt, opt); }
}

// Which screens are in HDR.
static class Hdr
{
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(int flags, out int paths, out int modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(int flags, ref int paths, [Out] byte[] p, ref int modes, [Out] byte[] m, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] packet);
    static System.Drawing.Rectangle[] hdr; static int asked; // the screens in HDR, asked again after a while: it can be switched at any time
    public static bool At(Point at) { int now = Environment.TickCount; if (hdr == null || now - asked > 5000) { asked = now; hdr = Screens().ToArray(); } return hdr.Any(r => r.Contains((int)at.X, (int)at.Y)); }
    static IEnumerable<System.Drawing.Rectangle> Screens()
    {
        int p, m; if (GetDisplayConfigBufferSizes(2, out p, out m) != 0) yield break; var ps = new byte[p * 72]; var ms = new byte[m * 64]; if (QueryDisplayConfig(2, ref p, ps, ref m, ms, IntPtr.Zero) != 0) yield break;
        for (int i = 0; i < p; i++) // the target of a path: its adapter at byte 20, its number at 28
        {
            var q = new byte[32]; BitConverter.GetBytes(9).CopyTo(q, 0); BitConverter.GetBytes(32).CopyTo(q, 4); Array.Copy(ps, i * 72 + 20, q, 8, 12);
            if (DisplayConfigGetDeviceInfo(q) != 0 || (q[20] & 2) == 0) continue;
            var n = new byte[84]; BitConverter.GetBytes(1).CopyTo(n, 0); BitConverter.GetBytes(84).CopyTo(n, 4); Array.Copy(ps, i * 72, n, 8, 12); if (DisplayConfigGetDeviceInfo(n) != 0) continue; string name = System.Text.Encoding.Unicode.GetString(n, 20, 64).TrimEnd((char)0);
            foreach (var s in System.Windows.Forms.Screen.AllScreens) if (s.DeviceName == name) yield return s.Bounds;
        }
    }
}
