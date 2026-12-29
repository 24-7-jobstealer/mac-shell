using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

// Where the program starts. Right after a restart, loading what the rest of it needs takes many seconds, so the black screen comes first and is made of nothing but Windows itself.
// Keep this file that way: no WPF, WinForms, LINQ or Process in here, one mention is enough to load them.
static class Black
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Class { public int Size, Style; public IntPtr Proc; public int A, B; public IntPtr Inst, Icon, Cursor, Back; public string Menu, Name; public IntPtr Small; }
    [StructLayout(LayoutKind.Sequential)] struct Msg { public IntPtr H; public int M; public IntPtr W, L; public int Time, X, Y; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short RegisterClassEx(ref Class c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool UpdateWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, int f);
    [DllImport("user32.dll")] static extern bool PeekMessage(out Msg m, IntPtr h, int from, int to, int remove);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref Msg m);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("gdi32.dll")] static extern IntPtr GetStockObject(int i);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr m, string n);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool SetPriorityClass(IntPtr p, int c);

    static Mutex one; // kept until the end: the entry in the Startup folder starts a second one later, which must not cover the lock screen again
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr p, out long born, out long ended, out long kernel, out long user);
    // how long Windows and .NET took before the first line here, and how much of that was computing. The rest was waiting, mostly for the drive
    static string Before() { long b, e, k, u; GetProcessTimes(GetCurrentProcess(), out b, out e, out k, out u); return "started, " + (DateTime.UtcNow.ToFileTimeUtc() - b) / 10000 + " ms after Windows launched it, " + (k + u) / 10000 + " ms of that computing"; }
    [STAThread] static int Main(string[] a)
    {
        if (a.Length > 0 && a[0] == "--login") try { bool first; one = new Mutex(false, "MacShell.Black", out first); if (first && Wanted(Text("options.txt"))) Show(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return Rest(a);
    }
    [MethodImpl(MethodImplOptions.NoInlining)] static int Rest(string[] a) { return Shell.Main(a); } // on its own: Windows loads all that a method mentions before it runs

    static string File1(string name) { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name); }
    static string Text(string name) { string f = File1(name); return File.Exists(f) ? File.ReadAllText(f) : ""; }
    // Windows signs in by itself. shortcut: signing out and in by hand then asks twice
    public static Func<bool> Auto = () => Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon", "AutoAdminLogon", null) as string == "1"; // only ever changed by tests
    public static bool Wanted(string options) { string o = "\n" + options.Replace("\r", "") + "\n"; return o.Contains("\nlock at start=yes\n") && o.Contains("\nmac lock screen=yes\n") && Auto(); }

    public static volatile bool On; static volatile bool over; static string notes = ""; static readonly object gate = new object();
    // on its own thread, so it answers and stays on top while the rest is loading. After 40 seconds it goes in any case
    static void Show()
    {
        On = true; Note(Before()); SetPriorityClass(GetCurrentProcess(), 0x80); SetProcessDPIAware(); var t = new Thread(() =>
        {
            var c = new Class { Size = Marshal.SizeOf(typeof(Class)), Proc = GetProcAddress(GetModuleHandle("user32.dll"), "DefWindowProcW"), Inst = GetModuleHandle(null), Back = GetStockObject(4), Name = "MacShellBlack" }; RegisterClassEx(ref c);
            IntPtr h = CreateWindowEx(0x88, c.Name, "", unchecked((int)0x90000000), GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79), IntPtr.Zero, IntPtr.Zero, c.Inst, IntPtr.Zero); UpdateWindow(h); SetForegroundWindow(h); Note("black");
            for (int i = 0; i < 2600 && !over; i++) { Msg m; while (PeekMessage(out m, IntPtr.Zero, 0, 0, 1)) DispatchMessage(ref m); SetWindowPos(h, (IntPtr)(-1), 0, 0, 0, 0, 0x13); Thread.Sleep(15); }
            DestroyWindow(h); On = false;
        }) { IsBackground = true }; t.Start();
    }
    public static void Hide() { over = true; }
    public static void Calm() { SetPriorityClass(GetCurrentProcess(), 0x20); } // it hurried while the PC was starting

    // what happened when, for whoever puts an empty startup.txt next to the program
    public static void Note(string what) { lock (gate) notes += DateTime.Now.ToString("HH:mm:ss.fff") + " " + what + "\r\n"; }
    public static void Save() { try { if (File.Exists(File1("startup.txt"))) File.AppendAllText(File1("startup.txt"), notes + "\r\n"); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
