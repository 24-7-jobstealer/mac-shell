using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioSessionManager2 { void a(); void b(); void GetSessionEnumerator(out IAudioSessionEnumerator e); }
[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioSessionEnumerator { void GetCount(out int n); void GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
[ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioSessionControl2 { void a(); void b(); void c(); void d(); void e(); void f(); void g(); void h(); void i(); void j(); void k(); [PreserveSig] int GetProcessId(out int pid); }
[ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ISimpleAudioVolume { void SetMasterVolume(float v, IntPtr context); void GetMasterVolume(out float v); void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr context); void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }
[ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioMeterInformation { void GetPeakValue(out float v); }

// The volume of one app, the one Windows' volume mixer shows. Only to be used in the background.
class AppSound
{
    readonly List<object> all = new List<object>(); // an app may have several, one per device or tab

    // null: the app has not made a sound yet
    public static AppSound Of(string app)
    {
        var r = new AppSound(); var known = Apps.All.FirstOrDefault(a => a.Aumid.Equals(app, StringComparison.OrdinalIgnoreCase)); string exe = known == null ? "" : known.Exe;
        foreach (var d in Sys.Speakers())
            try
            {
                Guid iid = typeof(IAudioSessionManager2).GUID; object o; d.Activate(ref iid, 23, IntPtr.Zero, out o); IAudioSessionEnumerator e; ((IAudioSessionManager2)o).GetSessionEnumerator(out e); int n; e.GetCount(out n);
                for (int i = 0; i < n; i++) { object s; e.GetSession(i, out s); int pid; if (((IAudioSessionControl2)s).GetProcessId(out pid) >= 0 && pid != 0 && Same(app, N.ExePath(pid), N.ProcessAumid(pid), exe)) r.all.Add(s); }
            }
            catch (COMException) { } // unplugged just now
        return r.all.Count == 0 ? null : r;
    }
    // players give their app name in many ways: "Chrome", "Spotify.exe", "SpotifyAB.SpotifyMusic_zpd!Spotify"
    public static bool Same(string app, string exe, string aumid, string known)
    {
        var no = StringComparison.OrdinalIgnoreCase; string file = Path.GetFileName(exe); return app != "" && (app.Equals(aumid, no) || app.Contains("!") && aumid.Contains("!") && app.Split('!')[0].Equals(aumid.Split('!')[0], no) || file != "" && (app.Equals(file, no) || (app + ".exe").Equals(file, no)) || known != "" && known.Equals(exe, no));
    }
    X Ask<X>(Func<object, X> what, Func<IEnumerable<X>, X> mix, X none) { var l = new List<X>(); foreach (var s in all) try { l.Add(what(s)); } catch (COMException) { } return l.Count == 0 ? none : mix(l); }
    public float Volume { get { return Ask(s => { float v; ((ISimpleAudioVolume)s).GetMasterVolume(out v); return v; }, l => l.Max(), -1f); } set { Ask(s => { ((ISimpleAudioVolume)s).SetMasterVolume(Math.Max(0, Math.Min(1, value)), IntPtr.Zero); return 0; }, l => 0, 0); } }
    public bool Muted { get { return Ask(s => { bool m; ((ISimpleAudioVolume)s).GetMute(out m); return m; }, l => l.All(x => x), false); } set { Ask(s => { ((ISimpleAudioVolume)s).SetMute(value, IntPtr.Zero); return 0; }, l => 0, 0); } }
    public float Peak { get { return Ask(s => { float v; ((IAudioMeterInformation)s).GetPeakValue(out v); return v; }, l => l.Max(), 0f); } } // how loud it is this very moment
}
