using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Devices.WiFi;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

class WifiNet { public string Name; public int Bars; public bool Secure, Company, Connected, Saved; public WiFiAvailableNetwork Net; public WiFiAdapter Card; }
class BtDevice { public string Name; public bool Connected; public DeviceInformation Info; }
class Sound { public string Id, Name; public bool Current; }

// Wi-Fi, Bluetooth, sound, screens and the rest, through Windows' own interfaces.
static class Sys
{
    // ---- Wi-Fi and Bluetooth on/off
    public static async Task<bool?> RadioOn(RadioKind kind)
    {
        var r = (await Radio.GetRadiosAsync()).Where(x => x.Kind == kind).ToList();
        return r.Count == 0 ? (bool?)null : r.Any(x => x.State == RadioState.On);
    }
    public static async Task SetRadio(RadioKind kind, bool on)
    {
        if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) throw new InvalidOperationException("Windows does not let apps switch this. Check Settings, Privacy, Radios.");
        foreach (var r in (await Radio.GetRadiosAsync()).Where(x => x.Kind == kind)) await r.SetStateAsync(on ? RadioState.On : RadioState.Off);
        for (int i = 0; i < 30 && (await RadioOn(kind) ?? on) != on; i++) await Task.Delay(300); // the hardware needs a few seconds to wake up
    }

    // ---- Wi-Fi
    public static string WifiName()
    {
        var p = NetworkInformation.GetConnectionProfiles().FirstOrDefault(x => x.IsWlanConnectionProfile && x.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None);
        return p == null ? null : p.ProfileName;
    }
    public static async Task<List<WifiNet>> Wifi(bool scan)
    {
        if (await WiFiAdapter.RequestAccessAsync() != WiFiAccessStatus.Allowed) throw new UnauthorizedAccessException();
        string now = WifiName(); var saved = new HashSet<string>(NetworkInformation.GetConnectionProfiles().Where(p => p.IsWlanConnectionProfile).Select(p => p.ProfileName));
        foreach (string f in Tool("netsh", "wlan show profiles").Item2.Split('\n')) { int i = f.IndexOf(" : "); if (i > 0) saved.Add(f.Substring(i + 3).Trim()); }
        var res = new List<WifiNet>();
        foreach (var card in await WiFiAdapter.FindAllAdaptersAsync())
        {
            if (scan) await card.ScanAsync();
            foreach (var g in card.NetworkReport.AvailableNetworks.Where(n => n.Ssid != "").GroupBy(n => n.Ssid))
            {
                var n = g.OrderByDescending(x => x.NetworkRssiInDecibelMilliwatts).First(); var a = n.SecuritySettings.NetworkAuthenticationType.ToString();
                res.Add(new WifiNet { Name = n.Ssid, Bars = n.SignalBars, Secure = !a.StartsWith("Open") && a != "None" && a != "Owe", Company = a == "Rsna" || a == "Wpa" || a.StartsWith("Wpa3Enterprise") || a == "Wpa3", Connected = n.Ssid == now, Saved = saved.Contains(n.Ssid), Net = n, Card = card });
            }
        }
        return res.OrderByDescending(n => n.Connected).ThenByDescending(n => n.Saved).ThenByDescending(n => n.Bars).ToList();
    }
    // null when it worked, otherwise what to tell the user
    public static async Task<string> Join(WifiNet n, string password)
    {
        if (n.Saved && password == null)
        {
            if (n.Name.Contains("\"")) return "Windows Settings has to connect to this one.";
            var t = await Task.Run(() => Tool("netsh", "wlan connect name=\"" + n.Name + "\""));
            if (t.Item1 != 0) return t.Item2.Trim();
            for (int i = 0; i < 20; i++) { await Task.Delay(500); if (WifiName() == n.Name) return null; }
            return "Could not connect. The password may have changed.";
        }
        var r = password == null ? await n.Card.ConnectAsync(n.Net, WiFiReconnectionKind.Automatic) : await n.Card.ConnectAsync(n.Net, WiFiReconnectionKind.Automatic, new Windows.Security.Credentials.PasswordCredential { Password = password });
        return r.ConnectionStatus == WiFiConnectionStatus.Success ? null : r.ConnectionStatus == WiFiConnectionStatus.InvalidCredential ? "That password did not work." : "Could not connect (" + r.ConnectionStatus + ").";
    }

    // ---- Bluetooth
    public static async Task<List<BtDevice>> Bluetooth(bool paired)
    {
        var res = new List<BtDevice>(); const string on = "System.Devices.Aep.IsConnected";
        foreach (string sel in new[] { BluetoothDevice.GetDeviceSelectorFromPairingState(paired), BluetoothLEDevice.GetDeviceSelectorFromPairingState(paired) })
            foreach (var d in await DeviceInformation.FindAllAsync(sel, new[] { on }, DeviceInformationKind.AssociationEndpoint))
            {
                object v; bool c = d.Properties.TryGetValue(on, out v) && v is bool && (bool)v; var old = res.FirstOrDefault(x => x.Name == d.Name);
                if (d.Name == "") continue;
                if (old == null) res.Add(new BtDevice { Name = d.Name, Connected = c, Info = d }); else old.Connected |= c;
            }
        return res.OrderByDescending(d => d.Connected).ThenBy(d => d.Name).ToList();
    }
    // `ask` shows a code or question and says whether to go on
    public static async Task<string> Pair(BtDevice d, Func<string, bool> ask)
    {
        var p = d.Info.Pairing.Custom;
        p.PairingRequested += (s, e) =>
        {
            if (e.PairingKind == DevicePairingKinds.ConfirmOnly) { e.Accept(); return; }
            if (ask(e.PairingKind == DevicePairingKinds.DisplayPin ? "Type this code on " + d.Name + ": " + e.Pin : "Does " + d.Name + " show the code " + e.Pin + "?")) e.Accept();
        };
        var r = await p.PairAsync(DevicePairingKinds.ConfirmOnly | DevicePairingKinds.DisplayPin | DevicePairingKinds.ConfirmPinMatch);
        return r.Status == DevicePairingResultStatus.Paired || r.Status == DevicePairingResultStatus.AlreadyPaired ? null : "Could not pair (" + r.Status + ").";
    }
    // Windows only offers connect and disconnect for sound devices; mice, keyboards and controllers connect by themselves
    public static bool BtAudio(string name, bool? connect)
    {
        bool found = false; var all = Devices();
        foreach (int flow in new[] { 0, 1 })
            foreach (var d in Each(all, flow, 1 | 8))
            {
                if (NameOf(d).IndexOf("(" + name, StringComparison.OrdinalIgnoreCase) < 0) continue;
                try
                {
                    object o; Guid iid = typeof(IDeviceTopology).GUID; d.Activate(ref iid, 23, IntPtr.Zero, out o);
                    IConnector c; ((IDeviceTopology)o).GetConnector(0, out c); string id; c.GetDeviceIdConnectedTo(out id);
                    if (id.IndexOf("bth", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    found = true; if (connect == null) return true;
                    IMMDevice filter; all.GetDevice(id, out filter); iid = typeof(IKsControl).GUID; filter.Activate(ref iid, 23, IntPtr.Zero, out o);
                    var k = new KSPROPERTY { Set = new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"), Id = connect.Value ? 0 : 1, Flags = 1 }; int n;
                    ((IKsControl)o).KsProperty(ref k, Marshal.SizeOf(k), IntPtr.Zero, 0, out n);
                }
                catch (COMException) { } catch (InvalidCastException) { }
            }
        return found;
    }

    // ---- Sound
    static IMMDeviceEnumerator Devices() { return (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))); }
    static IEnumerable<IMMDevice> Each(IMMDeviceEnumerator e, int flow, int states) { IMMDeviceCollection c; e.EnumAudioEndpoints(flow, states, out c); int n; c.GetCount(out n); for (int i = 0; i < n; i++) { IMMDevice d; c.Item(i, out d); yield return d; } }
    static string NameOf(IMMDevice d)
    {
        IPropertyStore s; d.OpenPropertyStore(0, out s); var k = new PROPERTYKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14 };
        return N.Text(s, k);
    }
    static IMMDevice Default(int flow) { try { IMMDevice d; Devices().GetDefaultAudioEndpoint(flow, 1, out d); return d; } catch (COMException) { return null; } } // null: nothing plugged in
    static IAudioEndpointVolume Level(int flow) { var d = Default(flow); if (d == null) return null; Guid iid = typeof(IAudioEndpointVolume).GUID; object o; d.Activate(ref iid, 23, IntPtr.Zero, out o); return (IAudioEndpointVolume)o; }

    // flow: 0 speakers, 1 microphones
    public static List<Sound> Sounds(int flow)
    {
        string now = null; var cur = Default(flow); if (cur != null) cur.GetId(out now);
        return Each(Devices(), flow, 1).Select(d => { string id; d.GetId(out id); return new Sound { Id = id, Name = NameOf(d), Current = id == now }; }).ToList();
    }
    public static void Use(Sound s) { var p = (IPolicyConfig)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"))); for (int role = 0; role < 3; role++) p.SetDefaultEndpoint(s.Id, role); }
    public static List<IMMDevice> Speakers() { return Each(Devices(), 0, 1).ToList(); }
    public static float Volume(int flow) { var a = Level(flow); if (a == null) return -1; float v; a.GetMasterVolumeLevelScalar(out v); return v; }
    public static void SetVolume(int flow, double v) { var a = Level(flow); if (a != null) a.SetMasterVolumeLevelScalar((float)v, IntPtr.Zero); }
    public static bool Muted(int flow) { var a = Level(flow); if (a == null) return false; bool m; a.GetMute(out m); return m; }
    public static void Mute(int flow, bool m) { var a = Level(flow); if (a != null) a.SetMute(m, IntPtr.Zero); }

    // ---- Screen brightness, sent to the monitor over its cable
    // shortcut: only monitors that listen to DDC/CI; a laptop's own panel needs WmiMonitorBrightnessMethods
    public class Panel { public IntPtr H; public string Name; public int Min, Now, Max; int want = -1; bool busy; public void Set(double f) { lock (this) { want = Min + (int)Math.Round(f * (Max - Min)); if (busy) return; busy = true; } Task.Run(() => { while (true) { int v; lock (this) { if (want == Now) { busy = false; return; } v = want; } SetMonitorBrightness(H, v); Now = v; } }); } }
    static List<Panel> panels;
    public static List<Panel> Panels()
    {
        if (panels != null) return panels;
        var l = new List<Panel>(); int no = 0;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr dc, ref RECT r, IntPtr x) =>
        {
            int n; no++; if (!GetNumberOfPhysicalMonitorsFromHMONITOR(m, out n) || n == 0) return true;
            var a = new PHYSICAL_MONITOR[n]; if (!GetPhysicalMonitorsFromHMONITOR(m, n, a)) return true;
            foreach (var p in a) { int lo, c, hi; if (GetMonitorBrightness(p.H, out lo, out c, out hi) && hi > lo) l.Add(new Panel { H = p.H, Name = "Display " + no, Min = lo, Now = c, Max = hi }); }
            return true;
        }, IntPtr.Zero);
        return panels = l;
    }

    // ---- Night light. Windows has no official switch, so this edits the same saved state its own button does, and only when it looks exactly as expected
    const string NightKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";
    static byte[] NightData() { return Microsoft.Win32.Registry.GetValue(NightKey, "Data", null) as byte[]; }
    public static bool? NightOn(byte[] d)
    {
        if (d == null || d.Length < 30 || d[10 + 5] != 0x2A || d[19] != 0x43 || d[20] != 0x42 || d[21] != 1 || d[22] != 0) return null;
        return d[18] == 0x15 && d[23] == 0x10 && d[24] == 0 ? true : d[18] == 0x13 && d[23] == 0xD0 ? false : (bool?)null;
    }
    public static byte[] NightFlip(byte[] d, long unixSeconds)
    {
        bool on = NightOn(d).Value; var l = d.ToList();
        if (on) l.RemoveRange(23, 2); else l.InsertRange(23, new byte[] { 0x10, 0 });
        l[18] = (byte)(on ? 0x13 : 0x15);
        for (int i = 0; i < 5; i++) { l[10 + i] = (byte)((unixSeconds & 127) + (i < 4 ? 128 : 0)); unixSeconds >>= 7; } // when it changed
        return l.ToArray();
    }
    public static bool? Night() { return NightOn(NightData()); }
    public static void FlipNight() { Microsoft.Win32.Registry.SetValue(NightKey, "Data", NightFlip(NightData(), (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds), Microsoft.Win32.RegistryValueKind.Binary); }

    // ---- Do not disturb. null: this Windows version does not offer it to apps
    static IQuietHours Quiet() { return (IQuietHours)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("F53321FA-34F8-4B7F-B9A3-361877CB94CF"))); }
    public static bool? Focus() { try { string p; Quiet().Get(out p); return p == null ? (bool?)null : !p.EndsWith("Unrestricted"); } catch (COMException) { return null; } catch (InvalidCastException) { return null; } }
    public static void SetFocus(bool on) { Quiet().Put("Microsoft.QuietHoursProfile." + (on ? "PriorityOnly" : "Unrestricted")); }

    // ---- Mobile hotspot
    static NetworkOperatorTetheringManager Spot() { var p = NetworkInformation.GetInternetConnectionProfile(); return p == null ? null : NetworkOperatorTetheringManager.CreateFromConnectionProfile(p); }
    public static bool? Hotspot() { try { var s = Spot(); return s == null ? (bool?)null : s.TetheringOperationalState == TetheringOperationalState.On; } catch (Exception e) { Shell.Log(e); return null; } }
    public static async Task<string> SetHotspot(bool on)
    {
        var s = Spot(); if (s == null) return "There is no internet connection to share.";
        var r = on ? await s.StartTetheringAsync() : await s.StopTetheringAsync();
        return r.Status == TetheringOperationStatus.Success ? null : "Could not switch the hotspot (" + r.Status + ").";
    }
    public static string HotspotInfo() { var s = Spot(); if (s == null) return ""; var c = s.GetCurrentAccessPointConfiguration(); return c.Ssid; }

    // ---- VPN connections saved in Windows
    public static List<string> Vpns(string pbk) { return pbk.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("[") && l.EndsWith("]")).Select(l => l.Substring(1, l.Length - 2)).ToList(); }
    public static List<string> Vpns() { string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Network\Connections\Pbk\rasphone.pbk"); return File.Exists(f) ? Vpns(File.ReadAllText(f)) : new List<string>(); }
    public static bool VpnOn(string name) { return System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Any(n => n.Name == name && n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up); }
    public static async Task<string> SetVpn(string name, bool on)
    {
        if (name.Contains("\"")) return "Windows Settings has to connect to this one.";
        var t = await Task.Run(() => Tool("rasdial", "\"" + name + "\"" + (on ? "" : " /disconnect"))); return t.Item1 == 0 ? null : t.Item2.Trim();
    }

    static Tuple<int, string> Tool(string exe, string args)
    {
        using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) { string s = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return Tuple.Create(p.ExitCode, s); }
    }

    delegate bool MonProc(IntPtr m, IntPtr dc, ref RECT r, IntPtr x);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)] struct PHYSICAL_MONITOR { public IntPtr H; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string D; }
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonProc p, IntPtr x);
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out int n);
    [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, int n, [Out] PHYSICAL_MONITOR[] a);
    [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(IntPtr h, out int min, out int now, out int max);
    [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(IntPtr h, int v);
}

[StructLayout(LayoutKind.Sequential)] struct KSPROPERTY { public Guid Set; public int Id, Flags; }
[ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IKsControl { [PreserveSig] int KsProperty(ref KSPROPERTY p, int size, IntPtr data, int len, out int got); }
[ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDeviceTopology { void GetConnectorCount(out int n); void GetConnector(int i, out IConnector c); }
[ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IConnector { void a(); void b(); void c(); void d(); void e(); void f(); void g(); void GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id); }
[ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPolicyConfig { void a(); void b(); void c(); void d(); void e(); void f(); void g(); void h(); void i(); void j(); void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role); }
[ComImport, Guid("6BFF4732-81EC-4FFB-AE67-B6C1BC29631F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IQuietHours { void Get([MarshalAs(UnmanagedType.LPWStr)] out string p); void Put([MarshalAs(UnmanagedType.LPWStr)] string p); }

// lets `await` work on Windows' own operations; the ready-made version needs the full Windows SDK
static class Await
{
    public static System.Runtime.CompilerServices.TaskAwaiter<bool> GetAwaiter(this Windows.Foundation.IAsyncAction op)
    {
        var t = new TaskCompletionSource<bool>();
        op.Completed = (o, s) => { try { o.GetResults(); t.TrySetResult(true); } catch (Exception e) { t.TrySetException(e); } };
        return t.Task.GetAwaiter();
    }
    public static System.Runtime.CompilerServices.TaskAwaiter<T> GetAwaiter<T>(this Windows.Foundation.IAsyncOperation<T> op)
    {
        var t = new TaskCompletionSource<T>();
        op.Completed = (o, s) =>
        {
            if (s == Windows.Foundation.AsyncStatus.Canceled) { t.TrySetCanceled(); return; }
            try { t.TrySetResult(o.GetResults()); } catch (Exception e) { t.TrySetException(e); }
        };
        return t.Task.GetAwaiter();
    }
}
