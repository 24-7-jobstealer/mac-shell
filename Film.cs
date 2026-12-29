using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;

// The music video itself in place of the cover: Windows mirrors the part of the browser's window where YouTube shows it, live. Nothing is loaded twice, and picture and sound cannot drift apart.
// shortcut: Chrome and its relatives only, Firefox has no window of its own for the page. Its videos keep the cover
class Film
{
    [StructLayout(LayoutKind.Sequential)] struct Mirror { public int Flags; public RECT To, From; public byte Opacity; public int Visible, Client; }
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr on, IntPtr of, out IntPtr mirror);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr mirror);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr mirror, ref Mirror m);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string kind, string title);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] static extern int CombineRgn(IntPtr to, IntPtr a, IntPtr b, int how);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr region, bool draw);
    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h, uint what, ref Guid kind, [MarshalAs(UnmanagedType.IDispatch)] out object o);

    readonly Window win; readonly IntPtr me, player; IntPtr mirror, of; Rect stands; Action fade; bool busy, shut; public bool On { get; private set; }
    IntPtr browser, raised, above; AutomationElement video; DateTime again; // only touched in the background

    // over: the full-screen player. This lies just above it, and clicks go through to the cover
    public Film(Window over)
    {
        player = new WindowInteropHelper(over).Handle; Pierce(player); win = new Window { Owner = over, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Title = "Music video", Background = Brushes.Black, Left = -32000, Top = 0, Width = 200, Height = 100 };
        win.Show(); me = new WindowInteropHelper(win).Handle; Stage.Clear(win); N.SetWindowLong(me, -20, N.GetWindowLong(me, -20) | 0x08000080); N.Round(me); N.NoEdge(me); HwndSource.FromHwnd(me).AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => { if (m != 0x84) return IntPtr.Zero; done = true; return (IntPtr)(-1); });
    }
    // Chrome stops drawing when a window covers it whole, but only counts plain rectangles. So the last pixel at the bottom right goes
    static void Pierce(IntPtr h) { RECT r; N.GetWindowRect(h, out r); int w = r.R - r.L, t = r.B - r.T; IntPtr all = CreateRectRgn(0, 0, w, t), dot = CreateRectRgn(w - 1, t - 1, w, t); CombineRgn(all, all, dot, 4); DeleteObject(dot); if (SetWindowRgn(h, all, true) == 0) DeleteObject(all); }
    // title: of the video, null to show the cover again. place: of the cover on the screen
    public async void Look(string title, Rect place)
    {
        if (title == null) { Hide(); return; } if (busy || shut) return; busy = true;
        try { RECT from = new RECT(); IntPtr h = await Task.Run(() => Where(title, out from)); if (shut) return; if (h == IntPtr.Zero || !Show(h, from, place)) Hide(); } catch (Exception e) { Shell.Log(e); Hide(); } finally { busy = false; }
    }
    bool Show(IntPtr h, RECT from, Rect place)
    {
        if (h != of) { Drop(); if (DwmRegisterThumbnail(me, h, out mirror) != 0) { mirror = IntPtr.Zero; return false; } of = h; }
        if (place != stands) { stands = place; win.Left = place.X; win.Top = place.Y; win.Width = place.Width; win.Height = place.Height; }
        double z = Shell.Scale; var to = Fit(from.R - from.L, from.B - from.T, (int)Math.Round(place.Width * z), (int)Math.Round(place.Height * z));
        var m = new Mirror { Flags = 1 | 2 | 8 | 16, To = to, From = from, Visible = 1 }; if (DwmUpdateThumbnailProperties(mirror, ref m) != 0) { Drop(); return false; }
        if (!On) { On = true; if (fade != null) fade(); fade = Stage.Fly(.4, t => { if (On) Stage.Alpha(win, t); }, () => { }); } return true;
    }
    void Hide() { if (!On) return; On = false; Stage.Alpha(win, 0); Drop(); }
    void Drop() { if (mirror != IntPtr.Zero) DwmUnregisterThumbnail(mirror); mirror = of = IntPtr.Zero; }
    public void Close() { if (shut) return; shut = true; Hide(); win.Close(); if (raised != IntPtr.Zero && N.IsWindowVisible(above) && (N.GetWindowLong(above, -20) & 8) == 0) N.SetWindowPos(raised, above, 0, 0, 0, 0, 0x13); } // 8: a window put below one that is always on top would become like it
    public const int Wide = 64, High = 36;
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int fw, int fh, int how);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
    // the colours that are on the screen there now, as a tiny picture. In the background: it waits for the next frame
    public static int[] Colours(Rect place)
    {
        double z = Shell.Scale; var px = new int[Wide * High]; using (var b = new System.Drawing.Bitmap(Wide, High, System.Drawing.Imaging.PixelFormat.Format32bppRgb)) using (var from = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
        {
            using (var g = System.Drawing.Graphics.FromImage(b)) { IntPtr s = from.GetHdc(), d = g.GetHdc(); SetStretchBltMode(d, 4); bool ok = StretchBlt(d, 0, 0, Wide, High, s, (int)(place.X * z) + 6, (int)(place.Y * z) + 6, (int)(place.Width * z) - 12, (int)(place.Height * z) - 12, 0xCC0020); g.ReleaseHdc(d); from.ReleaseHdc(s); if (!ok) return null; }
            var l = b.LockBits(new System.Drawing.Rectangle(0, 0, Wide, High), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat); Marshal.Copy(l.Scan0, px, 0, px.Length); b.UnlockBits(l); return px;
        }
    }
    // half way from what was there to what is there now, so a cut in the video is no flash. null: too little has changed to paint it anew
    public static int[] Drift(int[] was, int[] now)
    {
        if (was == null) return now; var o = new int[now.Length]; long moved = 0; for (int i = 0; i < o.Length; i++) for (int k = 0; k < 24; k += 8) { int a = was[i] >> k & 255, b = now[i] >> k & 255, m = (a + b) / 2; moved += Math.Abs(m - a); o[i] |= m << k; } return moved < o.Length * 3 * 2 ? null : o;
    }
    // whole and as large as it can be, in the middle
    public static RECT Fit(int w, int h, int wide, int high) { double k = Math.Min((double)wide / w, (double)high / h); int x = (int)Math.Round(w * k), y = (int)Math.Round(h * k); if (wide - x < 4) x = wide; if (high - y < 4) y = high; int l = (wide - x) / 2, t = (high - y) / 2; return new RECT { L = l, T = t, R = l + x, B = t + y }; }

    // the browser window whose tab in front plays it, and where in there the picture is
    IntPtr Where(string title, out RECT from)
    {
        from = new RECT(); if (browser == IntPtr.Zero || !Video.Shows(browser, title)) { video = null; var l = Video.Windows(title); browser = l.Count == 0 ? IntPtr.Zero : l[0]; again = DateTime.MinValue; } if (browser == IntPtr.Zero || N.IsIconic(browser)) return IntPtr.Zero;
        try
        {
            if (FindWindowEx(browser, IntPtr.Zero, Page, null) == IntPtr.Zero) { Raise(); return IntPtr.Zero; }
            if (video == null) { if (DateTime.UtcNow < again) return IntPtr.Zero; again = DateTime.UtcNow.AddSeconds(2); Wake(browser); var player = AutomationElement.FromHandle(browser).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "movie_player")); video = player == null ? null : player.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, "video-stream html5-main-video")); if (video == null) return IntPtr.Zero; }
            Rect r = video.Current.BoundingRectangle; if (r.IsEmpty || r.Width < 160 || r.Height < 90 || !Inside(r)) return IntPtr.Zero;
            RECT b; N.GetWindowRect(browser, out b); from = new RECT { L = (int)r.Left - b.L + 1, T = (int)r.Top - b.T + 1, R = (int)r.Right - b.L - 1, B = (int)r.Bottom - b.T - 1 }; return browser; // one less on each side: it may end between two pixels, and the page would show there
        }
        catch (ElementNotAvailableException) { } catch (COMException) { } catch (InvalidOperationException) { } catch (System.Reflection.TargetInvocationException) { } video = null; return IntPtr.Zero; // the page changed
    }
    // another app covers the browser, so it stopped drawing. Right behind the player nothing covers it, and nobody sees that it moved. Not when it is on another screen
    void Raise()
    {
        if (raised == browser || shut) return; RECT s, b = N.Bounds(browser); N.GetWindowRect(player, out s); if (b.L < s.L - 9 || b.T < s.T - 9 || b.R > s.R + 9 || b.B > s.B + 9) return;
        IntPtr over = browser; do over = N.GetWindow(over, 3); while (over != IntPtr.Zero && !N.IsWindowVisible(over)); if (over == IntPtr.Zero) return; above = over; raised = browser; N.SetWindowPos(browser, player, 0, 0, 0, 0, 0x13); N.SetWindowPos(browser, (IntPtr)(-2), 0, 0, 0, 0, 0x13); // below the player and then out of the windows that are always on top. Straight to the top is refused
    }
    const string Page = "Chrome_RenderWidgetHostHWND";
    // not scrolled away, not even partly
    bool Inside(Rect r) { for (IntPtr p = FindWindowEx(browser, IntPtr.Zero, Page, null); p != IntPtr.Zero; p = FindWindowEx(browser, p, Page, null)) { RECT a; N.GetWindowRect(p, out a); if (r.Left >= a.L - 2 && r.Top >= a.T - 2 && r.Right <= a.R + 2 && r.Bottom <= a.B + 2) return true; } return false; }
    // Chrome only tells what is on a page once somebody asked for the page's name the way screen readers do
    static void Wake(IntPtr h)
    {
        var kind = new Guid("00020400-0000-0000-c000-000000000046"); object o; for (IntPtr p = FindWindowEx(h, IntPtr.Zero, Page, null); p != IntPtr.Zero; p = FindWindowEx(h, p, Page, null)) if (AccessibleObjectFromWindow(p, 0xFFFFFFFC, ref kind, out o) == 0 && o != null) o.GetType().InvokeMember("accName", System.Reflection.BindingFlags.GetProperty, null, o, new object[] { 0 });
    }
}
