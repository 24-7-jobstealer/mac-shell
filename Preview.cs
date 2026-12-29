using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// The Downloads stack in the dock: the newest files, to open or to drag somewhere.
static class Downloads
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath(ref Guid id, int flags, IntPtr token, out IntPtr path);
    public static string Folder
    {
        get
        {
            Guid id = new Guid("374DE290-123F-4565-9164-39C4925E467B"); IntPtr p; string s = null; if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out p) == 0) s = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p);
            return s ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
    }
    static readonly string[] unfinished = { ".crdownload", ".part", ".partial", ".tmp", ".download", ".opdownload" };
    public static List<string> Newest(string folder, int count)
    {
        try { return new DirectoryInfo(folder).EnumerateFileSystemInfos().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && !unfinished.Contains(f.Extension.ToLowerInvariant())).OrderByDescending(f => f.CreationTimeUtc > f.LastWriteTimeUtc ? f.CreationTimeUtc : f.LastWriteTimeUtc).Take(count).Select(f => f.FullName).ToList(); }
        catch (IOException) { return new List<string>(); } catch (UnauthorizedAccessException) { return new List<string>(); }
    }

    public const double Width = 4 * 96 + 20;
    public static FrameworkElement Body()
    {
        string folder = Folder; var s = new StackPanel { Width = Width, Margin = new Thickness(0, 12, 0, 10) }; var head = new DockPanel { Margin = new Thickness(18, 0, 12, 8) };
        var open = Notices.Pill("Open in File Explorer", () => { Pop.Close(); Shell.Run(folder); }); DockPanel.SetDock(open, Dock.Right); head.Children.Add(open); head.Children.Add(Look.T("Downloads", 15, Look.Fg, true)); s.Children.Add(head);
        var files = Newest(folder, 12); if (files.Count == 0) { var none = Look.T("Nothing here yet", 13, Look.Dim); none.HorizontalAlignment = HorizontalAlignment.Center; none.Margin = new Thickness(0, 24, 0, 28); s.Children.Add(none); return s; }
        var all = new WrapPanel { Margin = new Thickness(10, 0, 10, 0) }; s.Children.Add(all);
        foreach (string x in files)
        {
            string f = x; var pic = new Image { Width = 58, Height = 58, Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality); Apps.Thumb(f, 128, b => pic.Source = b);
            var name = Look.T(Path.GetFileName(f), 11.5, Look.Fg); name.TextWrapping = TextWrapping.Wrap; name.TextAlignment = TextAlignment.Center; name.Height = 31; name.Margin = new Thickness(0, 6, 0, 0); name.VerticalAlignment = VerticalAlignment.Top;
            var cell = new StackPanel(); cell.Children.Add(pic); cell.Children.Add(name); var b1 = Look.B(cell, () => { Pop.Close(); Shell.Run(f); }, Path.GetFileName(f)); b1.Width = 92; b1.Margin = new Thickness(2); b1.Padding = new Thickness(5, 8, 5, 4); b1.HorizontalContentAlignment = HorizontalAlignment.Stretch; b1.ToolTip = Path.GetFileName(f);
            Point? from = null; b1.PreviewMouseLeftButtonDown += (o, e) => from = e.GetPosition(null); b1.PreviewMouseLeftButtonUp += (o, e) => from = null;
            b1.PreviewMouseMove += (o, e) => { if (from == null || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(null) - from.Value).Length < 8) return; from = null; DragDrop.DoDragDrop(b1, new DataObject(DataFormats.FileDrop, new[] { f }), DragDropEffects.Copy | DragDropEffects.Link); Pop.Close(); }; // only ever a copy, so nothing leaves the folder by accident
            b1.MouseRightButtonUp += (o, e) => { Pop.Close(); Shell.Run("explorer.exe", "/select,\"" + f + "\""); e.Handled = true; };
            all.Children.Add(b1);
        }
        var tip = Look.T("Drag a file out to copy it. Right-click shows it in its folder.", 11, Look.Dim); tip.HorizontalAlignment = HorizontalAlignment.Center; tip.Margin = new Thickness(0, 6, 0, 0); s.Children.Add(tip); return s;
    }
}

// Space on a selected file in File Explorer or on the desktop shows what is in it. The Explorer keeps the keyboard, so the arrow keys go on to the next file.
static class Quick
{
    public static volatile bool On, Open; static Overlay win; static string shown; static DispatcherTimer follow; static bool asking; static MediaElement media; static Shelf shelf;
    public static void Listen() { On = Opt.Get("quick look", true); if (!On && Open) Close(); }

    [StructLayout(LayoutKind.Sequential)] struct GUITHREADINFO { public int Size, Flags; public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret; public RECT R; }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(int thread, ref GUITHREADINFO i);
    static bool Explorer(IntPtr h) { string c = N.Class(h); return c == "CabinetWClass" || c == "Progman" || c == "WorkerW"; }
    // called on the keyboard thread: is the keyboard on a list of files, and not in a name that is being changed or the search box?
    public static bool Ready()
    {
        IntPtr h = N.GetForegroundWindow(); if (!Explorer(h)) return false; int pid; var i = new GUITHREADINFO { Size = Marshal.SizeOf(typeof(GUITHREADINFO)) };
        if (!GetGUIThreadInfo(N.GetWindowThreadProcessId(h, out pid), ref i) || (i.Flags & 4) != 0) return false; string c = N.Class(i.Focus); if (c == "DirectUIHWND" || c == "SysListView32") return true;
        POINT p; N.GetCursorPos(out p); return c == "SysTreeView32" && Same(N.At(p), h) && N.Class(N.Over(p)) == "DirectUIHWND"; // a folder was just picked at the left, and the pointer is over the files
    }
    static bool Same(IntPtr under, IntPtr front) { return under == front || N.Class(under) != "CabinetWClass" && Explorer(under) && N.Class(front) != "CabinetWClass"; } // the desktop is made of more than one window
    // the pointer counts until a key moves the selection; from then on until the mouse moves again it only lies there
    static POINT still; public static void Keyed() { N.GetCursorPos(out still); }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IServices { [PreserveSig] int QueryService(ref Guid service, ref Guid iid, out IntPtr o); }
    [ComImport, Guid("00000114-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IOleWindow { [PreserveSig] int GetWindow(out IntPtr h); }
    static IntPtr Tab(object w)
    {
        var s = w as IServices; if (s == null) return IntPtr.Zero; Guid top = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"), iid = typeof(IOleWindow).GUID; IntPtr o, h = IntPtr.Zero;
        if (s.QueryService(ref top, ref iid, out o) != 0 || o == IntPtr.Zero) return h; try { ((IOleWindow)Marshal.GetObjectForIUnknown(o)).GetWindow(out h); } finally { Marshal.Release(o); } return h;
    }
    [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IView { void A1(); void A2(); void A3(); void A4(); void A5(); [PreserveSig] int Items(uint which, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object all); } // IFolderView, IShellItemArray and IShellItem, as far as they are needed
    [ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IThings { void A1(); void A2(); void A3(); void A4(); [PreserveSig] int GetCount(out int n); [PreserveSig] int GetItemAt(int i, out IThing t); }
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IThing { void A1(); void A2(); [PreserveSig] int GetDisplayName(uint kind, out IntPtr name); }
    static string Text(IThing t, uint kind) { IntPtr p; if (t.GetDisplayName(kind, out p) != 0) return null; string s = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p); return s; }
    // the file under the pointer. Windows says which place in the list it has, and the list which file that is
    static string Hovered(object w, IntPtr front)
    {
        POINT p; N.GetCursorPos(out p); if (p.X == still.X && p.Y == still.Y || !Same(N.At(p), front)) return null; AutomationElement e; int at = -1; string name = null;
        try
        {
            e = AutomationElement.FromPoint(new Point(p.X, p.Y)); for (int i = 0; i < 4 && e != null; i++, e = TreeWalker.ControlViewWalker.GetParent(e)) { var c = e.Current; if (c.ControlType != ControlType.ListItem && c.ControlType != ControlType.DataItem) continue; name = c.Name; if (!int.TryParse(new string(c.AutomationId.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray()), out at)) at = -1; break; }
        }
        catch (ElementNotAvailableException) { return null; }
        var s = w as IServices; if (at < 0 || s == null) return null; Guid view = typeof(IView).GUID, list = typeof(IThings).GUID; IntPtr o; if (s.QueryService(ref view, ref view, out o) != 0 || o == IntPtr.Zero) return null;
        object all; IThing got, same = null; int n; try { if (((IView)Marshal.GetObjectForIUnknown(o)).Items(0x80000002, ref list, out all) != 0 || all == null ) return null; } finally { Marshal.Release(o); } // all of them, as they are sorted now
        var l = (IThings)all; if (l.GetItemAt(at, out got) == 0 && got != null && Text(got, 0) == name) return Text(got, 0x80058000);
        l.GetCount(out n); var clock = System.Diagnostics.Stopwatch.StartNew(); // sorted into groups the places are others, so by its name. shortcut: gives up after half a second or when two look the same, and the selected file is shown
        for (int i = 0; i < n && clock.ElapsedMilliseconds < 500; i++) if (l.GetItemAt(i, out got) == 0 && got != null && Text(got, 0) == name) { if (same != null) return null; same = got; }
        return same == null ? null : Text(same, 0x80058000); // its path; nothing for what is not a file
    }
    // two answers: the file under the pointer if asked for and there is one, or else the selected one; and the selected one. Of the front Explorer window; null: nothing, or something that is not a file. On the thread that talks to the Explorer
    static string[] Selected(IntPtr front, bool hover)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic wins = shell.Windows(); dynamic mine = null;
        if (N.Class(front) != "CabinetWClass") { object loc = 0, root = null; int h; mine = wins.FindWindowSW(ref loc, ref root, 8, out h, 1); }
        else
        {
            IntPtr tab = N.FindWindowEx(front, IntPtr.Zero, "ShellTabWindowClass", null); int n = wins.Count;
            for (int i = 0; i < n; i++) { dynamic w = wins.Item(i); if (w == null) continue; IntPtr h; try { h = (IntPtr)(long)w.HWND; } catch (COMException) { continue; } if (h != front) continue; if (mine == null) mine = w; if (tab != IntPtr.Zero && Tab((object)w) == tab) { mine = w; break; } } // one window can have several tabs
        }
        if (mine == null) return new string[2]; Func<string, string> real = f => File.Exists(f) || Directory.Exists(f) ? f : null; string under = null; if (hover) try { under = real(Hovered((object)mine, front)); } catch (Exception e) { Shell.Log(e); } // then the selected one still works
        dynamic items = mine.Document.SelectedItems(); string p = items.Count == 0 ? null : real((string)items.Item(items.Count - 1).Path); return new[] { under ?? p, p };
    }
    static void Ask(bool hover, Action<string, string> then)
    {
        if (asking) return; asking = true; IntPtr h = N.GetForegroundWindow(); var ui = Application.Current.Dispatcher;
        Apps.Background(() => { var p = new string[2]; try { p = Selected(h, hover); } catch (COMException) { } catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { } ui.BeginInvoke((Action)(() => { asking = false; then(p[0], p[1]); })); });
    }

    public static void Toggle() { if (win != null) Close(); else Ask(true, (p, chosen) => { if (p != null && win == null) { picked = chosen; Show(p); } }); }
    static string picked; // what was selected when it opened or since: only another selection changes the file
    public static void Close()
    {
        Open = false; if (follow != null) follow.Stop(); var w = win; win = null; shown = null; if (shelf != null) shelf.Leave(); if (media != null) { media.Close(); media = null; } if (w == null) return;
        var a = new DoubleAnimation(0, TimeSpan.FromSeconds(.12)); a.Completed += (s, e) => w.Close(); w.IsHitTestVisible = false; w.BeginAnimation(UIElement.OpacityProperty, a);
    }
    static void Watch()
    {
        if (win == null) return; IntPtr f = N.GetForegroundWindow(); if (f == win.H) return; if (!Explorer(f)) { Close(); return; } // a screen reader brings this window to the front to press something in it
        Ask(false, (p, chosen) => { if (win == null || p == null || p == picked) return; picked = p; if (p != shown) Show(p); });
    }

    // ---- what is in it
    static readonly HashSet<string> pictures = new HashSet<string>(".jpg .jpeg .png .gif .bmp .tif .tiff .ico .webp .heic .jfif .avif".Split(' ')), films = new HashSet<string>(".mp4 .mov .m4v .avi .wmv .mkv .webm .mpg .mpeg .3gp".Split(' ')), songs = new HashSet<string>(".mp3 .wav .m4a .flac .wma .aac .ogg .opus".Split(' '));
    public static string Kind(string path)
    {
        if (Directory.Exists(path)) return "folder"; string x = Path.GetExtension(path).ToLowerInvariant();
        if (pictures.Contains(x)) return "picture"; if (films.Contains(x)) return "film"; if (songs.Contains(x)) return "song"; if (x == ".pdf") return "pdf"; return IsText(path) ? "text" : "other";
    }
    public static bool IsText(string path)
    {
        try { using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { var b = new byte[4096]; int n = f.Read(b, 0, b.Length); if (n == 0) return f.Length == 0; if (n > 1 && (b[0] == 0xFF && b[1] == 0xFE || b[0] == 0xFE && b[1] == 0xFF)) return true; int odd = 0; for (int i = 0; i < n; i++) { if (b[i] == 0) return false; if (b[i] < 9 || b[i] > 13 && b[i] < 32 && b[i] != 27) odd++; } return odd * 50 < n; } }
        catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
    }
    public static string Size(long b) { string[] u = { "bytes", "KB", "MB", "GB", "TB" }; double v = b; int i = 0; while (v >= 1000 && i < 4) { v /= 1024; i++; } return (i == 0 ? v.ToString("0") : v.ToString(v < 10 ? "0.0" : "0")) + " " + u[i]; }

    static async void Show(string path)
    {
        shown = path; string kind; object got = null; double maxW = 0, maxH = 0; var scr = System.Windows.Forms.Screen.FromHandle(N.GetForegroundWindow()).Bounds; double k = Shell.Scale; var s = new Rect(scr.X / k, scr.Y / k, scr.Width / k, scr.Height / k); maxW = s.Width * .72; maxH = s.Height - Bar.Height - Dock2.Strip - 110;
        try
        {
            kind = await Task.Run(() => Kind(path));
            if (kind == "picture") got = await Task.Run(() => Picture(path, maxW * k, maxH * k)); else if (kind == "text") got = await Task.Run(() => Words(path)); else if (kind == "pdf") got = await Pdf(path); else if (kind == "film") got = await Shape(path);
            if (kind == "other" || kind == "picture" && got == null || kind == "pdf" && got == null) { got = await Task.Run(() => Apps.Picture(path, 1024, 8)); kind = got == null ? "other" : "picture"; } // Windows may have a picture of it: a Blender file, a video, a font
        }
        catch (Exception e) { Shell.Log(e); kind = "other"; got = null; }
        if (shown != path) return; // another file or closed meanwhile
        if (media != null) { media.Close(); media = null; }
        var body = Content(path, kind, got, maxW, maxH); var old = win; Frame(path, body, s, old != null); if (old != null) old.Close();
        Open = true; if (follow == null) { follow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) }; follow.Tick += (o, e) => Watch(); } follow.Start();
    }

    static BitmapSource Picture(string path, double w, double h)
    {
        try
        {
            var bytes = File.ReadAllBytes(path); var d = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0]; int turn = 0;
            try { var m = d.Metadata as BitmapMetadata; object o = m == null ? null : m.GetQuery("System.Photo.Orientation"); if (o is ushort) turn = (ushort)o == 6 ? 90 : (ushort)o == 8 ? 270 : (ushort)o == 3 ? 180 : 0; } catch (NotSupportedException) { } catch (ArgumentException) { } catch (InvalidOperationException) { }
            double pw = d.PixelWidth, ph = d.PixelHeight, z = turn % 180 == 0 ? Math.Min(w / pw, h / ph) : Math.Min(w / ph, h / pw); var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; if (z < 1) b.DecodePixelWidth = Math.Max(1, (int)(pw * z)); b.StreamSource = new MemoryStream(bytes); b.Rotation = turn == 90 ? Rotation.Rotate90 : turn == 180 ? Rotation.Rotate180 : turn == 270 ? Rotation.Rotate270 : Rotation.Rotate0; b.EndInit(); b.Freeze(); return b;
        }
        catch (NotSupportedException) { return null; } catch (FileFormatException) { return null; } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } catch (COMException) { return null; } catch (OverflowException) { return null; } catch (ArgumentException) { return null; }
    }
    static string Words(string path)
    {
        const int most = 200000; using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f, System.Text.Encoding.UTF8, true)) { var b = new char[most]; int n = r.ReadBlock(b, 0, most); return new string(b, 0, n) + (r.Peek() >= 0 ? "\n\n\u2026" : ""); }
    }
    // how large the video is; known before it plays, so the window has the right size at once
    static async Task<object> Shape(string path)
    {
        var v = await (await Windows.Storage.StorageFile.GetFileFromPathAsync(path)).Properties.GetVideoPropertiesAsync(); bool side = v.Orientation == Windows.Storage.FileProperties.VideoOrientation.Rotate90 || v.Orientation == Windows.Storage.FileProperties.VideoOrientation.Rotate270;
        return v.Width == 0 || v.Height == 0 ? new Size(960, 540) : side ? new Size(v.Height, v.Width) : new Size(v.Width, v.Height);
    }
    static async Task<object> Pdf(string path) { var f = await Windows.Storage.StorageFile.GetFileFromPathAsync(path); return await Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(f); }

    static FrameworkElement Content(string path, string kind, object got, double maxW, double maxH)
    {
        if (shelf != null) shelf.Leave(); shelf = null; if (kind == "folder") { shelf = new Shelf(path, Facts(path, "")); return shelf.Root; }
        if (kind == "picture") { var b = (BitmapSource)got; double k = Shell.Scale, z = Math.Min(1, Math.Min(maxW * k / b.PixelWidth, maxH * k / b.PixelHeight)); var im = new Image { Source = b, Width = Math.Max(1, b.PixelWidth * z / k), Height = Math.Max(1, b.PixelHeight * z / k) }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); return new Border { MinWidth = 380, MinHeight = 160, Child = im }; }
        if (kind == "text") { var t = new TextBlock { Text = (string)got, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 13, Foreground = Look.Fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 14, 20, 18) }; return Settings.Thin(new ScrollViewer { Content = t, Width = Math.Min(maxW, 780), MaxHeight = maxH, MinHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); }
        if (kind == "pdf") { var l = new StackPanel(); double w = Math.Min(maxW, 760); Pages(path, (Windows.Data.Pdf.PdfDocument)got, l, w - 30); return Settings.Thin(new ScrollViewer { Content = l, Width = w, Height = maxH, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); }
        if (kind == "film" || kind == "song")
        {
            var m = media = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, Source = new Uri(path), Volume = .7, Stretch = Stretch.Uniform }; bool playing = true; var sign = Look.Glyph("\uE769", 18); sign.Foreground = Look.Fg; double length = 0; bool mine = false; Slider at = null;
            var time = Look.T("", 12, Look.Dim); time.Width = 88; time.TextAlignment = TextAlignment.Right; Action flip = () => { playing = !playing; if (playing) m.Play(); else m.Pause(); sign.Text = playing ? "\uE769" : "\uE768"; };
            var play = Look.B(sign, flip, "Play or pause"); play.Padding = new Thickness(8, 6, 8, 6); play.Focusable = false; at = Look.Sl(0, v => { if (!mine && length > 0) m.Position = TimeSpan.FromSeconds(v * length); }, "Position"); at.Focusable = false; at.Width = 300; var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 8) }; row.Children.Add(play); row.Children.Add(at); row.Children.Add(time);
            var all = new StackPanel { MinWidth = 460 }; if (kind == "film") { var z = got is Size ? (Size)got : new Size(960, 540); double fit = Math.Min(1, Math.Min(maxW * Shell.Scale / z.Width, (maxH - 60) * Shell.Scale / z.Height)) / Shell.Scale; m.Width = z.Width * fit; m.Height = z.Height * fit; m.MouseLeftButtonUp += (s, e) => flip(); all.Children.Add(m); } else { all.Children.Add(Facts(path, kind)); m.Width = m.Height = 0; all.Children.Add(m); } all.Children.Add(row);
            Func<double, string> clock = v => (int)(v / 60) + ":" + ((int)v % 60).ToString("00"); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; t.Tick += (s, e) => { if (media != m) { t.Stop(); return; } if (length <= 0) return; double p = m.Position.TotalSeconds; mine = true; at.Value = p / length; mine = false; time.Text = clock(p) + " / " + clock(length); };
            m.MediaOpened += (s, e) => { length = m.NaturalDuration.HasTimeSpan ? m.NaturalDuration.TimeSpan.TotalSeconds : 0; t.Start(); }; m.MediaEnded += (s, e) => { m.Position = TimeSpan.Zero; if (playing) flip(); }; m.MediaFailed += (s, e) => { all.Children.Clear(); all.Children.Add(Facts(path, "This one cannot be played here")); }; m.Play(); return all;
        }
        return Facts(path, "");
    }
    static async void Pages(string path, Windows.Data.Pdf.PdfDocument d, StackPanel into, double width)
    {
        try
        {
            for (uint i = 0; i < d.PageCount && i < 60 && shown == path; i++) // shortcut: the first 60 pages
                using (var p = d.GetPage(i))
                {
                    var o = new Windows.Data.Pdf.PdfPageRenderOptions { DestinationWidth = (uint)(width * Math.Max(1.25, Shell.Scale)) }; var mem = new Windows.Storage.Streams.InMemoryRandomAccessStream(); await p.RenderToStreamAsync(mem, o); if (shown != path) return;
                    var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(await Bytes(mem)); b.EndInit(); b.Freeze(); var im = new Image { Source = b, Width = width, Margin = new Thickness(0, 0, 0, 10) }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); into.Children.Add(im);
                }
        }
        catch (Exception e) { Shell.Log(e); }
    }
    static async Task<byte[]> Bytes(Windows.Storage.Streams.InMemoryRandomAccessStream m) { var r = new Windows.Storage.Streams.DataReader(m.GetInputStreamAt(0)); uint n = (uint)m.Size; await r.LoadAsync(n); var b = new byte[n]; r.ReadBytes(b); return b; }

    static FrameworkElement Facts(string path, string note)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(30, 22, 36, 26) }; var pic = Look.FileIcon(path); pic.Width = pic.Height = 118; pic.Margin = new Thickness(0, 0, 26, 0); row.Children.Add(pic); var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = 330 }; row.Children.Add(t);
        var name = Look.T(Path.GetFileName(path.TrimEnd('\\')) == "" ? path : Path.GetFileName(path.TrimEnd('\\')), 19, Look.Fg, true); name.TextWrapping = TextWrapping.Wrap; name.MaxHeight = 80; t.Children.Add(name); Action<string> add = s => { var x = Look.T(s, 13, Look.Dim); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 4, 0, 0); t.Children.Add(x); };
        try
        {
            if (Directory.Exists(path)) { var d = new DirectoryInfo(path); int n = d.EnumerateFileSystemInfos().Take(10001).Count(); add(n > 10000 ? "More than 10,000 items" : n + (n == 1 ? " item" : " items")); add("Changed " + d.LastWriteTime.ToString("d MMMM yyyy, HH:mm")); }
            else { var f = new FileInfo(path); add((f.Extension == "" ? "File" : f.Extension.Substring(1).ToUpperInvariant() + " file") + ", " + Size(f.Length)); add("Changed " + f.LastWriteTime.ToString("d MMMM yyyy, HH:mm")); }
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { add("You have no access to this one"); }
        if (note.Contains(" ")) add(note); return row;
    }

    static void Frame(string path, FrameworkElement body, Rect s, bool again)
    {
        Shelf f = shelf; var head = new DockPanel { Margin = new Thickness(12, 9, 12, 8) }; var x = Look.B(Look.Glyph("\uE711", 11), Close, "Close"); x.Padding = new Thickness(8); x.Focusable = false; head.Children.Add(x);
        var o = Notices.Pill("Open", () => { Close(); Shell.Run(f == null ? path : f.Here); }); o.Focusable = false; DockPanel.SetDock(o, Dock.Right); head.Children.Add(o); var t = Look.T(Path.GetFileName(path.TrimEnd('\\')), 13, Look.Fg, true); t.HorizontalAlignment = HorizontalAlignment.Center; t.MaxWidth = 520; t.Margin = new Thickness(8, 0, 8, 0); head.Children.Add(t);
        var all = new DockPanel(); DockPanel.SetDock(head, Dock.Top); all.Children.Add(head); all.Children.Add(new Border { Child = body, Margin = new Thickness(0, 0, 0, 10), HorizontalAlignment = HorizontalAlignment.Center }); all.Measure(new Size(s.Width, s.Height)); Size z = all.DesiredSize; double free = s.Height - Bar.Height - Dock2.Strip, more = f == null ? 0 : Math.Max(120, Math.Min(380, free - z.Height - 30)); z.Height += more; if (f != null) { f.Title = t; f.Room = more; } // room for a folder to open downwards
        double left = s.X + (s.Width - z.Width) / 2, top = s.Y + Bar.Height + Math.Max(10, (free - z.Height) / 2);
        var panel = Pop.Panel(all, 16, Pop.Photo(left, top, z.Width, z.Height), n => new Point(left, top)); var g = panel.Children.OfType<Glass>().First(); g.TintA = 1; all.Effect = null; if (f != null) panel.VerticalAlignment = VerticalAlignment.Top; // not see-through: easier to read, and the file before it would shine through
        win = new Overlay(panel, left - 16, top - 16, z.Width + 32, z.Height + 32, "Quick Look"); AutomationProperties.SetName(win, "Quick Look, " + Path.GetFileName(path)); win.Show();
        if (again) return; var grow = new ScaleTransform(.94, .94); panel.RenderTransformOrigin = new Point(.5, .5); panel.RenderTransform = grow; var a = new DoubleAnimation(1, TimeSpan.FromSeconds(.16)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }; grow.BeginAnimation(ScaleTransform.ScaleXProperty, a); grow.BeginAnimation(ScaleTransform.ScaleYProperty, a); panel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(.12)));
    }
}

// A folder in Quick Look: point at it and it opens downwards, with a list of what is in it to browse through.
class Shelf
{
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b); // file 2 before file 10, as in File Explorer
    public class Found { public List<FileSystemInfo> Items = new List<FileSystemInfo>(); public int More; public string Note; }
    const int Most = 300; // shortcut: longer lists end here and say so; needs a virtual list if that gets in the way

    public readonly StackPanel Root = new StackPanel { Background = Brushes.Transparent, Width = 540 }; public TextBlock Title; public string Here; public double Room;
    readonly string top; readonly Border box = new Border { Height = 0, ClipToBounds = true }; readonly FrameworkElement hint; bool open; int turn; DateTime drawn;
    public Shelf(string path, FrameworkElement facts)
    {
        top = Here = path; facts.Margin = new Thickness(30, 22, 36, 14); var b = Look.B(Look.Glyph("\uE70D", 11), Open, "Show what is in it"); b.Focusable = false; b.HorizontalAlignment = HorizontalAlignment.Center; hint = b;
        Root.Children.Add(facts); Root.Children.Add(hint); Root.Children.Add(box); Root.MouseEnter += (s, e) => Open();
    }
    public void Leave() { turn++; } // closed: no more pictures for its list
    void Open() { if (open) return; open = true; hint.Visibility = Visibility.Collapsed; Go(top); box.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(Room, TimeSpan.FromSeconds(.26)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); }

    public static string Name(string path) { string n = Path.GetFileName(path.TrimEnd('\\')); return n == "" ? path : n; }
    // the folders from the first one down to this one
    public static List<string> Trail(string top, string here) { var l = new List<string>(); for (string p = here; p != null; p = Path.GetDirectoryName(p)) { l.Insert(0, p); if (p.Equals(top, StringComparison.OrdinalIgnoreCase)) break; } return l; }
    public static Found Read(string path, bool hidden)
    {
        var f = new Found(); int secret = 0;
        try { foreach (var x in new DirectoryInfo(path).EnumerateFileSystemInfos()) if ((x.Attributes & FileAttributes.Hidden) == 0 || hidden && (x.Attributes & FileAttributes.System) == 0) f.Items.Add(x); else secret++; }
        catch (UnauthorizedAccessException) { f.Note = "You have no access to this folder"; } catch (IOException) { f.Note = "This folder cannot be read right now"; }
        f.Items = f.Items.OrderBy(x => x is DirectoryInfo ? 0 : 1).ThenBy(x => x.Name, Comparer<string>.Create(StrCmpLogicalW)).ToList(); f.More = Math.Max(0, f.Items.Count - Most);
        if (f.Note == null && f.Items.Count == 0) f.Note = secret > 0 ? "Only hidden files in here" : "This folder is empty"; return f;
    }

    async void Go(string to)
    {
        int mine = ++turn; Here = to; if (Title != null) Title.Text = Name(to); bool hidden = 1.Equals(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", 2));
        var f = await Task.Run(() => Read(to, hidden)); if (mine != turn) return; // went on to another folder meanwhile
        drawn = DateTime.UtcNow; box.Child = Body(f);
    }
    // the second click of a double click must not go on to whatever lies under the pointer in the new list
    bool Early { get { return (DateTime.UtcNow - drawn).TotalMilliseconds < System.Windows.Forms.SystemInformation.DoubleClickTime; } }

    FrameworkElement Body(Found f)
    {
        var all = new DockPanel(); var bar = new DockPanel { Margin = new Thickness(14, 6, 18, 6), Height = 28 }; DockPanel.SetDock(bar, Dock.Top); var line = new Border { Height = 1, Background = Look.Line, Margin = new Thickness(18, 0, 18, 0) }; DockPanel.SetDock(line, Dock.Top); all.Children.Add(line); all.Children.Add(bar);
        var trail = Trail(top, Here); var back = Look.B(Look.Glyph("\uE72B", 11), () => { if (trail.Count > 1) Go(trail[trail.Count - 2]); }, "Back"); back.Focusable = false; back.Padding = new Thickness(8, 5, 8, 5); back.IsEnabled = trail.Count > 1; back.Opacity = back.IsEnabled ? 1 : .35; bar.Children.Add(back);
        int n = f.Items.Count; var count = Look.T(n == 0 ? "" : n + (n == 1 ? " item" : " items"), 12, Look.Dim); count.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(count, Dock.Right); bar.Children.Add(count);
        var path = new StackPanel { Orientation = Orientation.Horizontal, ClipToBounds = true }; bar.Children.Add(path); int from = Math.Max(0, trail.Count - 3); if (from > 0) { var dots = Look.T("\u2026", 12.5, Look.Dim); dots.VerticalAlignment = VerticalAlignment.Center; dots.Margin = new Thickness(6, 0, 2, 0); path.Children.Add(dots); }
        for (int i = from; i < trail.Count; i++)
        {
            string p = trail[i]; bool last = i == trail.Count - 1; if (i > 0) { var g = Look.Glyph("\uE76C", 8); g.Foreground = Look.Dim; g.VerticalAlignment = VerticalAlignment.Center; g.Margin = new Thickness(2, 0, 2, 0); path.Children.Add(g); }
            var t = Look.T(Name(p), 12.5, last ? Look.Fg : Look.Dim, last); t.MaxWidth = 118; var b = Look.B(t, () => { if (!last) Go(p); }, Name(p)); b.Focusable = false; b.Padding = new Thickness(6, 3, 6, 3); path.Children.Add(b);
        }
        if (f.Note != null) { var none = Look.T(f.Note, 13, Look.Dim); none.HorizontalAlignment = HorizontalAlignment.Center; none.VerticalAlignment = VerticalAlignment.Center; all.Children.Add(none); return all; }
        var rows = new StackPanel { Margin = new Thickness(14, 0, 14, 4) }; Fill(rows, f);
        all.Children.Add(Settings.Thin(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false })); return all;
    }
    // what can be seen at once, the rest little by little, so a huge folder does not hold everything up
    async void Fill(StackPanel rows, Found f)
    {
        int mine = turn, n = 0; foreach (var x in f.Items.Take(Most)) { if (n++ >= 14 && n % 6 == 0) { await Dispatcher.Yield(DispatcherPriority.Background); if (mine != turn) return; } rows.Children.Add(Row(x)); }
        if (f.More > 0) { var more = Look.T("and " + f.More + " more. Open shows them all", 12, Look.Dim); more.HorizontalAlignment = HorizontalAlignment.Center; more.Margin = new Thickness(0, 8, 0, 10); rows.Children.Add(more); }
    }
    // one click goes into a folder, two open a file
    Button Row(FileSystemInfo x)
    {
        string p = x.FullName; var file = x as FileInfo; var g = new Grid { Height = 22 }; foreach (double w in new double[] { 30, 0, 96, 74 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
        Action<FrameworkElement, int> put = (e, c) => { Grid.SetColumn(e, c); e.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(e); };
        var pic = new Image { Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality); int mine = turn; Apps.Thumb(p, 48, s => pic.Source = s, () => mine == turn); put(pic, 0);
        put(Look.T(x.Name, 13, Look.Fg), 1); var date = Look.T(x.LastWriteTime.ToString("d MMM yyyy"), 11.5, Look.Dim); put(date, 2); FrameworkElement end = file == null ? Look.Glyph("\uE76C", 9) : Look.T(Quick.Size(file.Length), 11.5, Look.Dim); end.HorizontalAlignment = HorizontalAlignment.Right; if (file == null) ((TextBlock)end).Foreground = Look.Dim; put(end, 3);
        Action run = () => { Quick.Close(); Shell.Run(p); }; bool mouse = false; var b = Look.B(g, () => { bool m = mouse; mouse = false; if (file == null) { if (!m || !Early) Go(p); } else if (!m) run(); }, x.Name); b.PreviewMouseLeftButtonDown += (s, e) => mouse = true; // without the mouse, as from a screen reader, there is no double click: one press opens
        if (file != null) b.MouseDoubleClick += (s, e) => { if (e.ChangedButton == MouseButton.Left && !Early) run(); };
        b.Focusable = false; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(8, 4, 8, 4); if (file != null) b.ToolTip = "Double-click to open"; return b;
    }
}
