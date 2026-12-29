using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

// Win+L for MacShell's own lock screen. Windows acts on that key before any program sees it, unless its lock is switched off for this user (DisableLockWorkstation).
// So that is switched off while MacShell runs, and on again whenever the real lock is needed, and when MacShell ends, also when it is killed: the watcher process sees to that.
// The place of that setting belongs to administrators. Switching this on asks once, and lets this user write that one key; switching it off removes the key again.
// shortcut: after a power cut it stays off until MacShell runs again; Windows' sign-in at start-up does not care about it
static class WinL
{
    const string Policies = @"Software\Microsoft\Windows\CurrentVersion\Policies", Name = "DisableLockWorkstation";
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegDeleteKeyEx(IntPtr root, string key, int view, int zero);
    public static string Key = Policies + @"\System"; // only ever changed by tests
    public static volatile bool On; // Win+L comes to us right now

    static RegistryKey Mine() { try { return Registry.CurrentUser.OpenSubKey(Key, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.QueryValues | RegistryRights.SetValue); } catch (System.Security.SecurityException) { return null; } catch (UnauthorizedAccessException) { return null; } }
    public static bool Allowed { get { using (var k = Mine()) return k != null; } }
    public static bool Wanted { get { return Opt.Get("lock win l", false) && Opt.Get("mac lock screen", false) && Stage.Hears; } }
    static bool Put(bool off) { using (var k = Mine()) { if (k == null) return false; if (off) k.SetValue(Name, 1, RegistryValueKind.DWord); else k.DeleteValue(Name, false); return true; } }

    // looked at twice a second. An admin program in front hides its keys from us, so while it is there Win+L stays with Windows
    public static void Set() { IntPtr f = N.GetForegroundWindow(); bool want = Wanted && (f == IntPtr.Zero || N.Reachable(f)); if (want == On) return; if (want) On = Put(true); else Free(); }
    public static void Free() { On = false; Put(false); }
    public static void Lock() { Free(); N.LockWorkStation(); }
    // from the watcher, when MacShell has ended. A new one may be running already, and then it is its business
    public static void Left(string running = "MacShell.SingleInstance") { Mutex m; Thread.Sleep(300); if (Mutex.TryOpenExisting(running, out m)) { m.Dispose(); return; } Free(); }

    // the switch in the settings. Tells whether it is on in the end
    public static async Task<bool> Switch(bool on)
    {
        if (on && !Allowed)
        {
            try { using (var p = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--winl " + WindowsIdentity.GetCurrent().User.Value) { UseShellExecute = true, Verb = "runas" })) await Task.Run(() => p.WaitForExit()); }
            catch (Win32Exception e) { if (e.NativeErrorCode != 1223) Shell.Log(e); } // 1223: the user said no
            if (!Allowed) return false;
        }
        Opt.Set("lock win l", on); if (on) { Set(); return On; }
        Free(); bool empty; using (var k = Mine()) empty = k != null && k.ValueCount == 0 && k.SubKeyCount == 0; if (empty) RegDeleteKeyEx((IntPtr)unchecked((int)0x80000001), Key, 0x100, 0); return false;
    }
    // as administrator: for this one user and this one key, nothing else
    public static int Allow(string sid)
    {
        try
        {
            var user = new SecurityIdentifier(sid); using (var p = Registry.Users.OpenSubKey(user.Value + "\\" + Policies, true) ?? Registry.Users.CreateSubKey(user.Value + "\\" + Policies)) using (var k = p.CreateSubKey("System"))
            { var a = k.GetAccessControl(); a.AddAccessRule(new RegistryAccessRule(user, RegistryRights.ReadKey | RegistryRights.SetValue | RegistryRights.Delete, AccessControlType.Allow)); k.SetAccessControl(a); }
            return 0;
        }
        catch (Exception e) { Shell.Log(e); return 1; }
    }
}
