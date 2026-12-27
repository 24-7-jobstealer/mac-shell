using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

// How busy the PC is and what the processor and graphics card draw. Asked only while the widget is on screen; one look takes about a millisecond.
static class Sensors
{
    public class Reading { public double Cpu, Memory, Used, All, Gpu = -1, CpuWatts, GpuWatts = -1, Most; public bool Guess; } // -1: this PC does not say. Most: what both draw at full load. Guess: the processor does not report its power, so it is its rated power times its load

    [StructLayout(LayoutKind.Sequential)] struct Mem { public uint Size, Load; public ulong Total, Free, A, B, C, D, E; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Mem m);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user); // kernel has idle in it
    // NVIDIA's own reading, part of its driver
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlInit_v2();
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlShutdown();
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr card);
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetUtilizationRates(IntPtr card, out ulong load); // graphics in the low half, its memory in the high half
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetPowerUsage(IntPtr card, out uint milliwatts);
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetEnforcedPowerLimit(IntPtr card, out uint milliwatts);
    // Windows' performance counters, by their English names
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQuery(string source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] static extern int PdhCloseQuery(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArray(IntPtr counter, uint format, ref int size, out int count, IntPtr items);

    static readonly object one = new object(); static bool awake, first; static IntPtr card, query, energy, engines; static long idle0, all0; static double rated, limit, load;

    static void Wake()
    {
        awake = first = true; card = energy = engines = IntPtr.Zero; limit = 0; load = 0; rated = Rated(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "") + ""); long k, u; GetSystemTimes(out idle0, out k, out u); all0 = k + u;
        try { uint w; if (nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out card) != 0) card = IntPtr.Zero; if (card != IntPtr.Zero && nvmlDeviceGetEnforcedPowerLimit(card, out w) == 0) limit = w / 1000.0; } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
        if (PdhAddEnglishCounter(query, @"\Energy Meter(*)\Power", IntPtr.Zero, out energy) != 0) energy = IntPtr.Zero; if (card == IntPtr.Zero && PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out engines) != 0) engines = IntPtr.Zero; PdhCollectQueryData(query);
    }
    // the widget is gone: nothing is kept open, and a laptop's graphics card may sleep again
    public static void Rest() { lock (one) { if (!awake) return; awake = false; if (query != IntPtr.Zero) PdhCloseQuery(query); query = IntPtr.Zero; if (card != IntPtr.Zero) nvmlShutdown(); card = IntPtr.Zero; } }

    // not on the window's thread: waking up takes a fifth of a second
    public static Reading Look()
    {
        lock (one)
        {
            if (!awake) Wake(); var r = new Reading(); long i, k, u; GetSystemTimes(out i, out k, out u); if (k + u - all0 > 500000) { load = Math.Max(0, 1 - (double)(i - idle0) / (k + u - all0)); idle0 = i; all0 = k + u; } r.Cpu = load;
            var m = new Mem { Size = (uint)Marshal.SizeOf(typeof(Mem)) }; if (GlobalMemoryStatusEx(ref m)) { r.Memory = m.Load / 100.0; r.All = m.Total; r.Used = m.Total - m.Free; }
            if (query != IntPtr.Zero) PdhCollectQueryData(query); bool ready = !first; first = false; // both counters are a difference between two looks
            ulong busy; uint w; if (card != IntPtr.Zero) { if (nvmlDeviceGetUtilizationRates(card, out busy) == 0) r.Gpu = (busy & 0xFFFFFFFF) / 100.0; if (nvmlDeviceGetPowerUsage(card, out w) == 0) r.GpuWatts = w / 1000.0; } else if (engines != IntPtr.Zero && ready) r.Gpu = Busiest(Values(engines)) / 100;
            double mw = energy != IntPtr.Zero && ready ? Values(energy).Where(v => v.Key.EndsWith("_PKG", StringComparison.OrdinalIgnoreCase)).Sum(v => v.Value) : 0; r.Guess = mw <= 0; r.CpuWatts = r.Guess ? rated * (.15 + .85 * r.Cpu) : mw / 1000; r.Most = rated + limit; return r;
        }
    }
    static List<KeyValuePair<string, double>> Values(IntPtr counter)
    {
        var l = new List<KeyValuePair<string, double>>(); int size = 0, n; PdhGetFormattedCounterArray(counter, 0x200, ref size, out n, IntPtr.Zero); if (size <= 0) return l; IntPtr p = Marshal.AllocHGlobal(size);
        try { if (PdhGetFormattedCounterArray(counter, 0x200, ref size, out n, p) == 0) for (int i = 0; i < n; i++) { IntPtr at = p + i * (IntPtr.Size + 16); int ok = Marshal.ReadInt32(at, IntPtr.Size); if (ok == 0 || ok == 1) l.Add(new KeyValuePair<string, double>(Marshal.PtrToStringUni(Marshal.ReadIntPtr(at)), BitConverter.Int64BitsToDouble(Marshal.ReadInt64(at, IntPtr.Size + 8)))); } }
        finally { Marshal.FreeHGlobal(p); } return l;
    }
    // like Task Manager: every engine of the card adds up what each program takes of it, and the busiest engine counts. "pid_4_luid_0x0_0xC1A2_phys_0_eng_3_engtype_3D"
    public static double Busiest(IEnumerable<KeyValuePair<string, double>> l) { return Math.Min(100, l.GroupBy(v => Regex.Replace(v.Key, @"^pid_\d+_", "")).Select(g => g.Sum(v => v.Value)).DefaultIfEmpty(0).Max()); }
    // shortcut: rated power in watts by the letters after the model number, good for a rough scale; a table per model if someone needs it exact
    public static double Rated(string cpu)
    {
        var m = Regex.Match(cpu, @"\d{3,5}(HX3D|X3D|HX|HS|HK|HQ|KF|KS|XT|GE|[A-Z])?\b"); switch (m.Groups[1].Value) { case "K": case "KF": case "KS": return 125; case "X": case "XT": case "X3D": return 105; case "HX": case "HX3D": return 55; case "H": case "HS": case "HK": case "HQ": return 45; case "T": case "GE": return 35; case "P": return 28; case "U": case "Y": case "V": return 15; default: return 65; }
    }
}
