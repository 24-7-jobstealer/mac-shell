using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

struct RECT { public int L, T, R, B; }
struct POINT { public int X, Y; }

[StructLayout(LayoutKind.Sequential)]
struct APPBARDATA { public int cbSize; public IntPtr hWnd; public int uCallbackMessage, uEdge; public RECT rc; public IntPtr lParam; }

[StructLayout(LayoutKind.Sequential)]
struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPels, biYPels, biClrUsed, biClrImportant; }

[StructLayout(LayoutKind.Sequential)]
struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public short bmPlanes, bmBitsPixel; public IntPtr bmBits; }

[StructLayout(LayoutKind.Sequential, Pack = 4)]
struct PROPERTYKEY { public Guid fmtid; public int pid; }

[StructLayout(LayoutKind.Sequential)]
struct PROPVARIANT { public short vt, r1, r2, r3; public IntPtr p, p2; }

[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPropertyStore
{
    void GetCount(out int c);
    void GetAt(int i, out PROPERTYKEY k);
    [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
}

[ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellItemImageFactory { [PreserveSig] int GetImage(long size, int flags, out IntPtr hbm); }

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator { void EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection c); void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d); void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d); }

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceCollection { void GetCount(out int n); void Item(int i, out IMMDevice d); }

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice { void Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); void OpenPropertyStore(int mode, out IPropertyStore s); void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }

[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioEndpointVolume
{
    void a(); void b(); void c(); void d();
    void SetMasterVolumeLevelScalar(float v, IntPtr ctx);
    void e();
    void GetMasterVolumeLevelScalar(out float v);
    void f(); void g(); void h(); void i();
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr ctx);
    void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
}

static class N
{
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, int f);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, IntPtr l, int f, int ms, out IntPtr r);
    // what the window says is at a screen point; -1 when it does not answer or is protected
    public static int HitTest(IntPtr h, int x, int y) { IntPtr r; return SendMessageTimeout(h, 0x84, IntPtr.Zero, (IntPtr)(y << 16 | x & 0xFFFF), 2, 60, out r) == IntPtr.Zero ? -1 : (int)r; }
    public static bool ButtonBounds(IntPtr h, out RECT r) { return DwmGetWindowRect(h, 5, out r, 16) == 0; }
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, int kind);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string cls, string t);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, int mod, int vk);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int f, IntPtr x);
    [DllImport("user32.dll")] static extern void mouse_event(int f, int x, int y, int d, IntPtr e);
    // a one-pixel wiggle, so Windows notices the pointer is resting on the taskbar edge
    public static void Nudge() { mouse_event(1, 1, 0, 0, IntPtr.Zero); mouse_event(1, -1, 0, 0, IntPtr.Zero); }
    [DllImport("user32.dll")] public static extern bool LockWorkStation();
    [DllImport("user32.dll")] public static extern bool ExitWindowsEx(int f, int reason);
    [DllImport("powrprof.dll")] public static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);
    [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(int m, ref APPBARDATA d);
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IPropertyStore s);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string n, IntPtr bc, ref Guid iid, out IShellItemImageFactory f);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmGetWindowRect(IntPtr h, int a, out RECT v, int n);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int acc, bool inh, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
    [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int n, out BITMAP b);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, int start, int lines, byte[] bits, ref BITMAPINFOHEADER bi, int use);

    public static bool InFront(IntPtr h) { return GetAncestor(GetForegroundWindow(), 3) == h; } // it or a dialog of its own
    public static IntPtr Over(POINT p) { return WindowFromPoint(p); }
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern bool GetKeyboardState(byte[] s);
    [DllImport("user32.dll")] public static extern bool SetKeyboardState(byte[] s);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ToUnicodeEx(int vk, int scan, byte[] state, StringBuilder s, int n, int flags, IntPtr layout);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(int thread);
    public static IntPtr Layout(IntPtr h) { int p; return GetKeyboardLayout(GetWindowThreadProcessId(h, out p)); }
    public static bool Reachable(IntPtr h) { IntPtr p = OpenProcess(0x400, false, Pid(h)); if (p == IntPtr.Zero) return false; CloseHandle(p); return true; } // no for admin programs
    public static IntPtr At(POINT p) { return GetAncestor(WindowFromPoint(p), 2); }
    public static string Title(IntPtr h) { var s = new StringBuilder(300); GetWindowText(h, s, 300); return s.ToString(); }
    public static string Class(IntPtr h) { var s = new StringBuilder(200); GetClassName(h, s, 200); return s.ToString(); }
    public static readonly int Me = System.Diagnostics.Process.GetCurrentProcess().Id;
    public static int Pid(IntPtr h) { int p; GetWindowThreadProcessId(h, out p); return p; }

    public static string ExePath(int pid)
    {
        IntPtr p = OpenProcess(0x1000, false, pid); // limited query: also works for admin programs
        if (p == IntPtr.Zero) return "";
        var s = new StringBuilder(1024); int n = 1024;
        bool ok = QueryFullProcessImageName(p, 0, s, ref n);
        CloseHandle(p);
        return ok ? s.ToString() : "";
    }

    public static string Aumid(IntPtr h)
    {
        Guid iid = typeof(IPropertyStore).GUID; IPropertyStore st;
        if (SHGetPropertyStoreForWindow(h, ref iid, out st) != 0 || st == null) return "";
        var k = new PROPERTYKEY { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
        string r = Text(st, k);
        Marshal.ReleaseComObject(st);
        return r;
    }
    public static string Text(IPropertyStore st, PROPERTYKEY k)
    {
        PROPVARIANT v; string r = "";
        if (st.GetValue(ref k, out v) == 0) { if (v.vt == 31) r = Marshal.PtrToStringUni(v.p) ?? ""; PropVariantClear(ref v); }
        return r;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr p, ref int n, StringBuilder s);
    // for Store apps whose window does not say which app it is, such as WhatsApp
    public static string ProcessAumid(int pid)
    {
        IntPtr p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return "";
        int n = 260; var s = new StringBuilder(n); int r = GetApplicationUserModelId(p, ref n, s); CloseHandle(p); return r == 0 ? s.ToString() : "";
    }

    // the windows Alt+Tab would list
    public static bool IsAppWindow(IntPtr h)
    {
        if (!IsWindowVisible(h)) return false;
        int ex = GetWindowLong(h, -20);
        if ((ex & 0x80) != 0 || (ex & 0x08000000) != 0) return false;
        if (GetWindow(h, 4) != IntPtr.Zero && (ex & 0x40000) == 0) return false;
        int cloaked; DwmGetWindowAttribute(h, 14, out cloaked, 4);
        if (cloaked != 0) return false;
        string c = Class(h);
        return c != "Progman" && c != "WorkerW" && Title(h) != "";
    }

    public static RECT Bounds(IntPtr h) { RECT r; if (DwmGetWindowRect(h, 9, out r, 16) != 0) GetWindowRect(h, out r); return r; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(int what, int n, StringBuilder s, int flags);
    public static string Wallpaper() { var s = new StringBuilder(300); SystemParametersInfo(0x73, 300, s, 0); return s.ToString(); }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int v, int size);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, int kind);
    public static bool Unseen(IntPtr h, bool on) { return SetWindowDisplayAffinity(h, on ? 0x11 : 0); } // left out of pictures of the screen, still there for the eye
    public static void KeepInPeek(IntPtr h) { int yes = 1; DwmSetWindowAttribute(h, 12, ref yes, 4); } // stays visible while other windows turn to glass

    public static void NoEdge(IntPtr h) { int none = unchecked((int)0xFFFFFFFE); DwmSetWindowAttribute(h, 34, ref none, 4); } // without the thin line Windows draws around rounded windows
    public static void Round(IntPtr h) { int v = 2; DwmSetWindowAttribute(h, 33, ref v, 4); } // Windows 11 rounds the corners
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr p, int code);
    [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr p, IntPtr from, int[] to, IntPtr bytes, out IntPtr done);
    // at once: Windows goes on calling the hooks while .NET shuts down, and that ended in a crash report every time
    public static void End() { TerminateProcess(GetCurrentProcess(), 0); }
    // false, instead of a crash of the whole program, when the memory is not there any more
    public static bool Read(IntPtr from, int[] to, int count) { IntPtr n; return ReadProcessMemory(GetCurrentProcess(), from, to, (IntPtr)(count * 4L), out n); }
    [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll")] public static extern IntPtr GetDesktopWindow();
    [StructLayout(LayoutKind.Sequential)] public struct Placement { public int Size, Flags, Show; public POINT Min, Max; public RECT Normal; }
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref Placement p);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref Placement p);

    // same place on another screen, made smaller if it would not fit there
    public static RECT Shift(RECT r, System.Drawing.Rectangle from, System.Drawing.Rectangle to)
    {
        int w = Math.Min(r.R - r.L, to.Width), h = Math.Min(r.B - r.T, to.Height), x = Math.Max(to.Left, Math.Min(r.L - from.Left + to.Left, to.Right - w)), y = Math.Max(to.Top, Math.Min(r.T - from.Top + to.Top, to.Bottom - h));
        return new RECT { L = x, T = y, R = x + w, B = y + h };
    }
    public static bool MoveTo(IntPtr h, System.Windows.Forms.Screen to)
    {
        var p = new Placement { Size = Marshal.SizeOf(typeof(Placement)) }; if (IsHungAppWindow(h) || !GetWindowPlacement(h, ref p)) return false; // this waits for the app, so not for one that hangs
        bool max = p.Show == 3 || p.Show == 2 && (p.Flags & 2) != 0; // a minimized window remembers that it was maximized
        var from = System.Windows.Forms.Screen.FromRectangle(System.Drawing.Rectangle.FromLTRB(p.Normal.L, p.Normal.T, p.Normal.R, p.Normal.B));
        p.Normal = Shift(p.Normal, from.WorkingArea, to.WorkingArea); p.Flags = 0; p.Show = 1; // not the asynchronous flag: with it Windows ignores the place of a maximized or minimized window
        if (!SetWindowPlacement(h, ref p)) return false;
        p.Show = 3; return !max || SetWindowPlacement(h, ref p); // a maximized window only changes screens by way of its normal size
    }

    public static void Keys(params byte[] vk)
    {
        foreach (byte k in vk) keybd_event(k, 0, 0, IntPtr.Zero);
        for (int i = vk.Length - 1; i >= 0; i--) keybd_event(vk[i], 0, 2, IntPtr.Zero);
    }

    // top-down premultiplied BGRA pixels of a shell icon, or null
    public static byte[] IconBits(string parsingName, int size, out int w, out int h, int kind = 4) // 4: the icon, 0: a picture of what is in it if there is one, 8: only that
    {
        w = h = 0;
        Guid iid = typeof(IShellItemImageFactory).GUID; IShellItemImageFactory f;
        if (SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out f) != 0 || f == null) return null;
        IntPtr hbm; int hr = f.GetImage(((long)size << 32) | (uint)size, kind, out hbm);
        Marshal.ReleaseComObject(f);
        if (hr != 0 || hbm == IntPtr.Zero) return null;
        try
        {
            BITMAP b; GetObject(hbm, Marshal.SizeOf(typeof(BITMAP)), out b);
            w = b.bmWidth; h = b.bmHeight;
            var bits = new byte[w * h * 4];
            var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            IntPtr dc = GetDC(IntPtr.Zero);
            int got = GetDIBits(dc, hbm, 0, h, bits, ref bi, 0);
            ReleaseDC(IntPtr.Zero, dc);
            return got == 0 ? null : bits;
        }
        finally { DeleteObject(hbm); }
    }

}

// Hides the Windows taskbar until it is asked for, and always knows how to put it back.
static class Taskbar
{
    static readonly string StateFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "taskbar-state.txt");

    public static bool There { get { return N.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null) != IntPtr.Zero; } }
    static APPBARDATA Data() { return new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = N.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null) }; }
    static int GetState() { var d = Data(); return (int)N.SHAppBarMessage(4, ref d); }
    static void SetState(int s) { var d = Data(); d.lParam = (IntPtr)s; N.SHAppBarMessage(10, ref d); }

    static IEnumerable<IntPtr> Bars()
    {
        foreach (string c in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            for (IntPtr h = N.FindWindowEx(IntPtr.Zero, IntPtr.Zero, c, null); h != IntPtr.Zero; h = N.FindWindowEx(IntPtr.Zero, h, c, null))
                yield return h;
    }
    public static bool Shown; // true while the user has it out
    // only on the screen the pointer is on
    public static void Show(POINT p) { Shown = true; foreach (IntPtr h in Bars()) if (System.Windows.Forms.Screen.FromHandle(h).Bounds.Contains(p.X, p.Y)) N.ShowWindow(h, 8); N.Nudge(); }
    // Explorer brings the taskbar back after a restart or when something wants attention
    public static void Conceal() { Shown = false; foreach (IntPtr h in Bars()) if (N.IsWindowVisible(h)) N.ShowWindow(h, 0); }
    public static bool AnyRaised() { foreach (IntPtr h in Bars()) if (Raised(h, System.Windows.Forms.Screen.FromHandle(h).Bounds.Bottom) > 0) return true; return false; }

    // is the pointer on the taskbar or on one of its menus and previews?
    public static bool Under(POINT p)
    {
        IntPtr h = N.At(p); string c = N.Class(h);
        return N.Pid(h) == N.Pid(Data().hWnd) && c != "Progman" && c != "WorkerW" && c != "CabinetWClass";
    }

    // how far the main taskbar currently reaches up from the bottom edge, in pixels
    public static int Raised(int screenBottom) { return Raised(Data().hWnd, screenBottom); }
    static int Raised(IntPtr h, int screenBottom) { RECT r; return N.IsWindowVisible(h) && N.GetWindowRect(h, out r) && r.T > screenBottom - 200 && screenBottom - r.T > 10 ? screenBottom - r.T : 0; }

    public static int ParseState(string s) { int v; return int.TryParse((s ?? "").Trim(), out v) && v >= 0 && v <= 3 ? v : 0; }

    // the dock's own switch. Windows' taskbar setting is left out of it: the state file keeps that one, and it comes back on quitting
    public static bool UserHides { get { return Opt.Get("hide dock", false); } }
    // true when the user just turned auto-hide off in Windows Settings, which brings the dock and the menu bar back too
    public static bool TurnedOff() { if ((GetState() & 1) != 0 || Data().hWnd == IntPtr.Zero) return false; File.WriteAllText(StateFile, "0"); Opt.Set("hide dock", false); Opt.Set("hide menu bar", false); SetState(1); return true; }

    public static void Hide()
    {
        // a leftover file means the last run never restored, so it holds the user's real setting
        if (!File.Exists(StateFile)) File.WriteAllText(StateFile, GetState().ToString());
        SetState(1); Conceal();
    }

    public static void Restore()
    {
        foreach (IntPtr h in Bars()) N.ShowWindow(h, 8);
        if (!File.Exists(StateFile)) return;
        SetState(ParseState(File.ReadAllText(StateFile)));
        File.Delete(StateFile);
    }

    // runs in a second process: waits for the main one to end, however it ends
    public static void Watch(int pid)
    {
        using (var locked = LockScreen.Sign()) { try { using (var p = Process.GetProcessById(pid)) p.WaitForExit(); } catch (ArgumentException) { } if (locked.WaitOne(0)) { LockScreen.Real(); locked.Reset(); } else WinL.Left(); } // it ended while its lock screen was up
        if (File.Exists(StateFile)) Restore();
    }
}
