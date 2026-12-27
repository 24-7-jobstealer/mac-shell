using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.ApplicationModel;
using Windows.Foundation;
using Windows.Management.Deployment;

// Uninstalling an app from the Launcher. Programs bring an uninstaller of their own, which Windows keeps in a list; Store apps are removed by Windows itself.
static class Remover
{
    public class Entry { public string Name = "", Where = "", Icon = "", Run = ""; }

    static List<Entry> Entries()
    {
        var l = new List<Entry>();
        foreach (var at in new[] { new { h = RegistryHive.LocalMachine, v = RegistryView.Registry64 }, new { h = RegistryHive.LocalMachine, v = RegistryView.Registry32 }, new { h = RegistryHive.CurrentUser, v = RegistryView.Default } })
            using (var root = RegistryKey.OpenBaseKey(at.h, at.v)) using (var all = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                foreach (string sub in all == null ? new string[0] : all.GetSubKeyNames())
                    using (var k = all.OpenSubKey(sub))
                    {
                        Func<string, string> text = n => (k.GetValue(n) + "").Trim(); if (k == null || text("SystemComponent") == "1" || text("NoRemove") == "1" || text("DisplayName") == "" || text("UninstallString") == "") continue;
                        l.Add(new Entry { Name = text("DisplayName"), Where = Dir(text("InstallLocation")), Icon = Regex.Replace(text("DisplayIcon"), @",-?\d+$", "").Trim('"', ' '), Run = Regex.Replace(text("UninstallString"), @"^(""?[^""]*msiexec(\.exe)?""?\s+)/I", "$1/X", RegexOptions.IgnoreCase) }); // some only offer to change the program
                    }
        return l;
    }
    static string Dir(string s) { return s.Trim('"', ' ').Replace('/', '\\').TrimEnd('\\'); }
    static string Up(string file) { int i = file.LastIndexOf('\\'); return i < 0 ? "" : Dir(file.Substring(0, i)); } // whatever is written there: entries can hold anything
    // the name without version and brackets: "Audacity 3.7.7" is Audacity
    static string Plain(string s) { return Regex.Replace(Regex.Replace(s, @"\s*\([^)]*\)", ""), @"\s+(version\s+)?v?\d+(\.\d+)+\S*$", "", RegexOptions.IgnoreCase).Trim().ToLowerInvariant(); }
    static bool Same(string a, string b) { return a != "" && a.Equals(b, StringComparison.OrdinalIgnoreCase); }
    // a folder many programs share says nothing about any of them
    static bool Own(string dir)
    {
        return dir.Count(c => c == '\\') >= 2 && !new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.CommonProgramFiles }.Any(f => Same(Environment.GetFolderPath(f), dir)) && !dir.EndsWith(@"\AppData\Local\Programs", StringComparison.OrdinalIgnoreCase);
    }

    // the uninstaller of an app: by its name, by its program, by its folder, or by an uninstaller lying next to it. Two that fit equally well: none, a wrong one would remove another program
    public static Entry Find(App a, List<Entry> all)
    {
        string dir = a.Exe == "" || a.Exe.EndsWith("_proxy.exe", StringComparison.OrdinalIgnoreCase) /* a web app: that folder is the browser */ ? "" : Up(a.Exe); Func<Entry, string> home = e => Own(e.Where) && (dir + "\\").StartsWith(e.Where + "\\", StringComparison.OrdinalIgnoreCase) ? e.Where : "";
        int deep = all.Select(e => home(e).Length).DefaultIfEmpty(0).Max(); string file, args;
        foreach (var fits in new Func<Entry, bool>[] { e => Plain(e.Name) == Plain(a.Name), e => Same(e.Icon, a.Exe), e => deep > 0 && home(e).Length == deep, e => { Split(e.Run, out file, out args); return Own(dir) && args.IndexOf("://") < 0 && Same(Up(file), dir); } }) // "://": Steam removes all its games itself
        {
            var hits = all.Where(fits).GroupBy(e => e.Run.ToLowerInvariant()).Select(g => g.First()).ToList(); if (hits.Count == 1) return hits[0]; if (hits.Count > 1) return null;
        }
        return null;
    }
    // "C:\Some dir\un.exe" /x and C:\Some dir\un.exe /x both occur
    public static void Split(string run, out string file, out string args)
    {
        var m = Regex.Match(run, @"^\s*(?:""([^""]+)""|(.+?\.(?:exe|com|bat|cmd))(?=\s|$)|(\S+))\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline); file = m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value; args = m.Groups[4].Value;
    }

    // null for a normal program
    static Package Store(App a)
    {
        var m = Regex.Match(a.Aumid, @"^([\w.-]+_[a-z0-9]{13})!"); return !m.Success ? null : new PackageManager().FindPackagesForUser("", m.Groups[1].Value).FirstOrDefault(p => !p.IsFramework);
    }
    static bool InWindows(string path) { return path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase); }

    // what the Launcher offers for an app: nothing for parts of Windows and for MacShell itself
    public static Action For(App a)
    {
        var p = Store(a); if (p != null) return p.SignatureKind == PackageSignatureKind.System ? (Action)null : () => Drop(a, p);
        if (InWindows(a.Exe) || a.Name == Shell.Name) return null; var e = Find(a, Entries());
        if (e != null) return () => Start(a, e);
        return a.Exe == "" ? (Action)null : () => { if (Shell.Ask("MacShell could not tell which uninstaller belongs to \"" + a.Name + "\".\n\nOpen the list of installed apps in Windows?")) Shell.Run("ms-settings:appsfeatures"); };
    }
    static void Start(App a, Entry e)
    {
        bool same = Plain(e.Name) == Plain(a.Name); if (!Shell.Ask((same ? "Uninstall \"" + e.Name + "\"?" : "\"" + a.Name + "\" is part of \"" + e.Name + "\".\n\nUninstall all of \"" + e.Name + "\"?") + "\n\nIts own uninstaller opens next.")) return;
        string file, args; Split(e.Run, out file, out args); Shell.Run(file, args); if (a.Exe == "") return;
        // the uninstaller does not say when it is done, so look whether the program is still there
        var until = DateTime.UtcNow.AddMinutes(20); var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; t.Tick += (s, x) => { bool gone = !File.Exists(a.Exe); if (gone) Gone(a); if (gone || DateTime.UtcNow > until) t.Stop(); }; t.Start();
    }
    static async void Drop(App a, Package p)
    {
        if (!Shell.Ask("Uninstall \"" + a.Name + "\"?\n\nThe app and its data are removed from this PC.")) return;
        try { var done = new TaskCompletionSource<bool>(); new PackageManager().RemovePackageAsync(p.Id.FullName).Completed = (o, how) => { if (how == AsyncStatus.Completed) done.SetResult(true); else done.SetException(o.ErrorCode ?? new OperationCanceledException()); }; await done.Task; Gone(a); } catch (Exception e) { Shell.Log(e); Shell.Say("Could not uninstall " + a.Name + ".\n" + e.Message); }
    }
    static void Gone(App a) { Shell.Keep(a, false); Apps.All = Apps.All.Where(x => x.Launch != a.Launch).ToList(); } // at once: Windows takes its time to leave it out of its list

    // where an app lies: its program, the folder of a Store app, or the shortcut when there is nothing else. "": nowhere
    public static string Place(App a)
    {
        if (a.Exe != "") return a.Exe; try { var p = Store(a); if (p != null) return p.InstalledLocation.Path; } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (System.Runtime.InteropServices.COMException) { } // an app that is half gone
        if (File.Exists(a.Launch)) return a.Launch; var e = Find(a, Entries()); return e != null && Directory.Exists(e.Where) ? e.Where : ""; // a game from Steam
    }
    public static void Reveal(string place) { if (Directory.Exists(place)) Shell.Run("explorer.exe", Shell.Quote(new[] { place })); else Shell.Run("explorer.exe", "/select,\"" + place + "\""); }
}
