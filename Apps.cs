using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

class Icon { public BitmapSource Src, Flipped; public bool Full, Light; } // Flipped: a near-black icon turned light, for dark tiles

class App
{
    public string Name = "", Launch = "", Exe = "", Aumid = "";
    public bool CanStart { get { return Exe != "" || Aumid != ""; } } // false for a tool living inside a shared host program
    public void Start()
    {
        // started by its app name, File Explorer does nothing while it has a window open
        string what = Launch.EndsWith("\\Microsoft.Windows.Explorer", StringComparison.OrdinalIgnoreCase) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") : Launch;
        Shell.Leave(() =>
        {
            try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception e) { if (e.NativeErrorCode != 1223) Shell.Say("Could not open " + Name + ".\n" + e.Message); } // 1223: the user said no to the admin prompt
            catch (FileNotFoundException e) { Shell.Say("Could not open " + Name + ".\n" + e.Message); }
        });
    }
}

class Win { public IntPtr H; public int Pid; public string Title; public App App; }

static class Apps
{
    public const string Folder = "shell:AppsFolder\\";
    static readonly string PinFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dock.txt");
    // one program that shows many different tools: name it after the window, so Device Manager says Device Manager
    static readonly string[] Hosts = { "applicationframehost.exe", "mmc.exe", "rundll32.exe", "javaw.exe" };

    public static volatile List<App> All = new List<App>();
    public static List<App> Pins = new List<App>();
    static readonly Dictionary<IntPtr, Win> known = new Dictionary<IntPtr, Win>();
    static readonly Dictionary<string, Icon> icons = new Dictionary<string, Icon>();

    public static void Load()
    {
        var list = new List<App>();
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
        foreach (dynamic it in shell.NameSpace("shell:AppsFolder").Items())
        {
            string id = it.Path, name = it.Name;
            if (name.IndexOf("uninstall", StringComparison.OrdinalIgnoreCase) >= 0 || id.StartsWith("http")) continue;
            string exe = (it.ExtendedProperty("System.Link.TargetParsingPath") as string) ?? "";
            if (id == "Microsoft.Windows.Explorer") exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            if (!File.Exists(exe)) exe = ""; // some shortcuts point at web links or odd paths
            list.Add(new App { Name = name, Launch = Folder + id, Exe = exe, Aumid = id });
        }
        // some programs have no Start menu entry, so also look at taskbar pins, desktop shortcuts and the programs Windows has registered
        foreach (string dir in new[] { PinDir, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (dynamic it in shell.NameSpace(dir).Items())
            {
                string path = it.Path, name = Path.GetFileNameWithoutExtension(path), exe = ""; bool web = path.EndsWith(".url", StringComparison.OrdinalIgnoreCase); // games from Steam and others
                if (!web && !path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) continue;
                if (!web) { try { exe = it.GetLink.Path as string ?? ""; } catch (System.Runtime.InteropServices.COMException) { } catch (UnauthorizedAccessException) { } if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe)) continue; }
                AddNew(list, new App { Name = name, Launch = path, Exe = exe });
            }
        }
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
            using (var key = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths"))
                foreach (string sub in key == null ? new string[0] : key.GetSubKeyNames())
                    using (var k = key.OpenSubKey(sub))
                    {
                        string exe = Environment.ExpandEnvironmentVariables((k.GetValue("") as string ?? "").Trim('"', ' '));
                        if (!File.Exists(exe) || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || exe.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase) || Helper.IsMatch(exe)) continue;
                        if (!list.Any(a => a.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase))) AddNew(list, FromExe(exe));
                    }
        string own = System.Reflection.Assembly.GetExecutingAssembly().Location; list.RemoveAll(a => a.Exe.Equals(own, StringComparison.OrdinalIgnoreCase) || a.Name == Shell.Name); list.Add(new App { Name = Shell.Name, Launch = own, Exe = own }); // opening it shows the settings
        All = list.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // newly installed apps show up the next time search opens
    public static void Reload() { if (next == null || next.Status != DispatcherOperationStatus.Pending) next = Loader().BeginInvoke((Action)(() => { try { Load(); } catch (Exception e) { Shell.Log(e); } })); }
    public static void First() { Loader().Invoke(Load); }
    public static void Background(Action a) { Loader().BeginInvoke((Action)(() => { try { a(); } catch (Exception e) { Shell.Log(e); } })); }

    // one lasting thread for all of it: Windows shares parts of these lists between threads, and they stop working everywhere once the thread that made them ends
    static Dispatcher loader; static DispatcherOperation next;
    static Dispatcher Loader()
    {
        if (loader != null) return loader;
        var ready = new ManualResetEvent(false); var t = new Thread(() => { loader = Dispatcher.CurrentDispatcher; ready.Set(); Dispatcher.Run(); }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA); t.Start(); ready.WaitOne(); return loader;
    }

    // registered, but not something to open: Store apps are in the Start list already, the rest are parts of Windows and Office
    static readonly System.Text.RegularExpressions.Regex Helper = new System.Text.RegularExpressions.Regex(@"\\(WindowsApps|Internet Explorer|Windows Mail|Common Files|VFS|SkypeSrv)\\|\\(mso[a-z]+|SDXHelper|javaws)\.exe$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    static void AddNew(List<App> list, App a) { if (a.Name.IndexOf("uninstall", StringComparison.OrdinalIgnoreCase) < 0 && !list.Any(x => x.Name.Equals(a.Name, StringComparison.OrdinalIgnoreCase))) list.Add(a); }
    static readonly string PinDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

    public static void LoadPins()
    {
        if (File.Exists(PinFile)) { Pins = File.ReadAllLines(PinFile).Select(FromLaunch).Where(a => a != null).ToList(); return; }
        // first run: start with what is pinned to the Windows taskbar
        var names = (Directory.Exists(PinDir) ? Directory.GetFiles(PinDir, "*.lnk").Select(Path.GetFileNameWithoutExtension) : new string[0]).ToList();
        names.Remove("File Explorer"); names.Insert(0, "File Explorer"); names.Add("Settings");
        Pins = names.Select(n => All.FirstOrDefault(a => a.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).Where(a => a != null).ToList();
    }

    // "...\WindowsApps\Claude_20.3_x64__abc\app\claude.exe" gives "Claude_abc": the folder changes with every update of a Store app, this part does not
    public static string Family(string path)
    {
        var m = System.Text.RegularExpressions.Regex.Match(path, @"\\WindowsApps\\([^_\\]+)_[^\\]*_([^_\\]+)\\", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value + "_" + m.Groups[2].Value : "";
    }
    static App FromLaunch(string s)
    {
        s = s.Trim(); string family = Family(s);
        return All.FirstOrDefault(a => a.Launch.Equals(s, StringComparison.OrdinalIgnoreCase)) ?? (family == "" ? null : All.FirstOrDefault(a => a.Aumid.StartsWith(family + "!", StringComparison.OrdinalIgnoreCase))) ?? (File.Exists(s) ? FromExe(s) : null);
    }

    // the same app in the dock. By its program only when one of them has no name of its own: web apps all run the same one
    public static App Pin(App a) { return Pins.FirstOrDefault(p => p.Launch.Equals(a.Launch, StringComparison.OrdinalIgnoreCase) || a.Aumid != "" && p.Aumid.Equals(a.Aumid, StringComparison.OrdinalIgnoreCase) || a.Exe != "" && p.Exe.Equals(a.Exe, StringComparison.OrdinalIgnoreCase) && (a.Aumid == "" || p.Aumid == "")); }
    public static void SavePins() { File.WriteAllLines(PinFile, Pins.Select(a => a.Launch)); }

    public static App FromExe(string exe)
    {
        string d = null;
        try { d = FileVersionInfo.GetVersionInfo(exe).FileDescription; } catch (IOException) { }
        return new App { Name = string.IsNullOrWhiteSpace(d) ? Path.GetFileNameWithoutExtension(exe) : d.Trim(), Launch = exe, Exe = exe };
    }

    // does a window running `exe` belong to app a? Launchers count: blender-launcher.exe starts blender.exe next to it
    public static bool Match(App a, string exe, string aumid)
    {
        if (aumid != "" && aumid.Equals(a.Aumid, StringComparison.OrdinalIgnoreCase)) return true;
        if (a.Exe == "" || exe == "") return false;
        if (a.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)) return true;
        string x = Path.GetFileNameWithoutExtension(a.Exe).ToLowerInvariant(), y = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
        return Path.GetDirectoryName(a.Exe).Equals(Path.GetDirectoryName(exe), StringComparison.OrdinalIgnoreCase) && x.StartsWith(y + "-launcher");
    }

    public static App Identify(string exe, string aumid, string title)
    {
        string file = exe == "" ? "" : Path.GetFileName(exe).ToLowerInvariant();
        App byId = aumid == "" ? null : All.FirstOrDefault(a => a.Aumid.Equals(aumid, StringComparison.OrdinalIgnoreCase));
        if (byId != null) return byId;
        if (exe == "" || Hosts.Contains(file)) return new App { Name = title, Launch = exe };
        var own = FromExe(exe);
        var same = All.Where(a => Match(a, exe, "")).ToList();
        return same.FirstOrDefault(a => a.Name.Equals(own.Name, StringComparison.OrdinalIgnoreCase)) ?? (same.Count == 1 ? same[0] : own);
    }

    // front to back
    public static List<Win> Windows()
    {
        var res = new List<Win>(); int me = N.Me;
        N.EnumWindows((h, l) =>
        {
            int pid = N.Pid(h);
            if (pid == me && h != Settings.H || !N.IsAppWindow(h)) return true;
            string t = N.Title(h); Win w;
            if (!known.TryGetValue(h, out w) || w.Pid != pid)
                
            {
                string exe = N.ExePath(pid), id = N.Aumid(h);
                if (id == "" && exe.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) >= 0) id = N.ProcessAumid(pid); // only for real Store apps: programs they start can carry their id too
                known[h] = w = new Win { H = h, Pid = pid, App = Identify(exe, id, t) };
            }
            w.Title = t; res.Add(w);
            return true;
        }, IntPtr.Zero);
        foreach (IntPtr gone in known.Keys.Where(k => !res.Any(w => w.H == k)).ToList()) known.Remove(gone);
        return res;
    }

    public static List<App> Search(IEnumerable<App> apps, string q)
    {
        q = q.Trim();
        if (q == "") return apps.ToList();
        return apps.Select(a => new { a, s = Score(a.Name, q) }).Where(x => x.s > 0).OrderByDescending(x => x.s).ThenBy(x => x.a.Name.Length).Select(x => x.a).ToList();
    }
    public static int Score(string name, string q)
    {
        int i = name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase); if (i >= 0) return i == 0 ? 3 : name[i - 1] == ' ' ? 2 : 1;
        if (q.IndexOf(' ') > 0 && name.StartsWith(q.Replace(" ", ""), StringComparison.CurrentCultureIgnoreCase)) return 2; // "one drive" finds OneDrive
        var parts = name.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries); var typed = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (typed.Length > 1) return typed.All(t => parts.Any(p => p.StartsWith(t, StringComparison.CurrentCultureIgnoreCase))) ? 2 : 0; // "visual code" finds Visual Studio Code
        return q.Length > 1 && string.Concat(parts.Select(p => p[0])).StartsWith(q, StringComparison.CurrentCultureIgnoreCase) ? 1 : 0; // and so does "vsc"
    }

    // icons load one at a time on a background thread, then `done` runs on the UI thread
    static readonly System.Collections.Concurrent.BlockingCollection<Action> jobs = new System.Collections.Concurrent.BlockingCollection<Action>();
    static Thread worker;
    public static void GetIcon(string parsingName, Action<Icon> done)
    {
        Icon ic;
        lock (icons) if (icons.TryGetValue(parsingName, out ic)) { done(ic); return; }
        var ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        Work(() => { var r = LoadIcon(parsingName); ui.BeginInvoke((Action)(() => done(r))); });
    }

    public static BitmapSource Picture(string path, int size, int kind)
    {
        int w, h; var px = N.IconBits(path, size, out w, out h, kind); if (px == null) return null;
        bool clear = true; for (int i = 3; i < px.Length && clear; i += 4) clear = px[i] == 0; if (clear) for (int i = 3; i < px.Length; i += 4) px[i] = 255; // some pictures come without transparency
        var s = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4); s.Freeze(); return s;
    }
    // a small picture of what is in a file, in the background. Not kept: files change
    public static void Thumb(string path, int size, Action<BitmapSource> done, Func<bool> wanted = null)
    {
        var ui = System.Windows.Threading.Dispatcher.CurrentDispatcher; Work(() => { if (wanted != null && !wanted()) return; /* a folder: its icon, as some of their little pictures come with a white square behind them */ var p = Picture(path, size, Directory.Exists(path) ? 4 : 8) ?? Plain(path, size); if (p != null) ui.BeginInvoke((Action)(() => done(p))); });
    }
    static BitmapSource Plain(string path, int size)
    {
        int w, h; foreach (int n in new[] { size, 48, 32 }) { var px = N.IconBits(path, n, out w, out h); if (px == null) return null; if (!Framed(px, w, h)) return Picture(path, n, 4); } return null;
    }
    public static void Work(Action a)
    {
        jobs.Add(a);
        if (worker == null) { worker = new Thread(() => { foreach (var j in jobs.GetConsumingEnumerable()) try { j(); } catch (Exception e) { Shell.Log(e); } }) { IsBackground = true }; worker.SetApartmentState(ApartmentState.STA); worker.Start(); }
    }

    public static Icon LoadIcon(string parsingName)
    {
        Icon ic;
        lock (icons) if (icons.TryGetValue(parsingName, out ic)) return ic;
        int w = 0, h = 0; byte[] px = null;
        if (parsingName == System.Reflection.Assembly.GetExecutingAssembly().Location) px = Own(out w, out h); // from inside the program: after an update Windows goes on showing the icon it remembers
        else foreach (int size in new[] { 128, 48, 32 }) { px = N.IconBits(parsingName, size, out w, out h); if (px == null || !Framed(px, w, h)) break; }
        ic = px == null ? new Icon() : Analyse(px, w, h);
        lock (icons) icons[parsingName] = ic;
        return ic;
    }

    static byte[] Own(out int w, out int h)
    {
        var f = new FormatConvertedBitmap(BitmapDecoder.Create(System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("icon"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.First(x => x.PixelWidth == 128), PixelFormats.Pbgra32, null, 0);
        w = h = 128; var px = new byte[w * h * 4]; f.CopyPixels(px, w * 4, 0); return px;
    }
    // Windows draws a thin box around an icon that is much smaller than asked for; a smaller size comes without it
    public static bool Framed(byte[] px, int w, int h)
    {
        Func<int, int, int> a = (x, y) => px[(y * w + x) * 4 + 3];
        return Enumerable.Range(0, w).All(x => a(x, 0) > 0 && a(x, h - 1) > 0) && Enumerable.Range(0, h).All(y => a(0, y) > 0 && a(w - 1, y) > 0) && Enumerable.Range(w / 8, w - w / 4).All(x => a(x, h / 8) == 0);
    }

    // trims empty edges, and notes whether the icon already fills a square and whether it is nearly white
    public static Icon Analyse(byte[] px, int w, int h)
    {
        int l = w, t = h, r = -1, b = -1; long lum = 0, n = 0, colour = 0;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4, a = px[i + 3];
                if (a < 20) continue;
                l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y);
                lum += (px[i] + px[i + 1] + px[i + 2]) * 255 / (3 * a); n++;
                colour += (Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) - Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]))) * 255 / a;
            }
        if (n == 0) return new Icon();
        int side = Math.Max(r - l + 1, b - t + 1);
        side = Math.Min(side, Math.Min(w, h));
        l = Math.Max(0, Math.Min(w - side, l - (side - (r - l + 1)) / 2)); t = Math.Max(0, Math.Min(h - side, t - (side - (b - t + 1)) / 2));
        Func<double, double, bool> solid = (fx, fy) => px[((t + (int)(fy * (side - 1))) * w + l + (int)(fx * (side - 1))) * 4 + 3] > 240;
        bool full = solid(.09, .09) && solid(.91, .09) && solid(.09, .91) && solid(.91, .91) && solid(.5, .025) && solid(.025, .5) && solid(.975, .5) && solid(.5, .975);
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4);
        var crop = new CroppedBitmap(src, new System.Windows.Int32Rect(l, t, side, side)); crop.Freeze();
        var ic = new Icon { Src = crop, Full = full, Light = lum / n > 225 };
        if (!full && lum / n < 70 && colour / n < 30)
        {
            var inv = (byte[])px.Clone(); for (int i = 0; i < inv.Length; i += 4) for (int c = 0; c < 3; c++) inv[i + c] = (byte)Math.Max(0, inv[i + 3] - inv[i + c]);
            ic.Flipped = new CroppedBitmap(BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, inv, w * 4), crop.SourceRect); ic.Flipped.Freeze();
        }
        return ic;
    }
}
