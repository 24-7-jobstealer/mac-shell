using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

// Who you are on MacShell's lock screen: a picture and a name of your own, and the page in the settings where you choose them. The Windows account is only read, never changed.
static class Profile
{
    [DllImport("secur32.dll", CharSet = CharSet.Unicode)] static extern bool GetUserNameEx(int kind, StringBuilder name, ref int size);
    public static readonly string[] Names = { "profile name", "profile face", "profile view", "profile colour" }; const string Grey = "#8E8E93";
    static readonly string Own = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "profile.png"); // a copy, so the original can be moved or deleted

    static string InWindows { get { int n = 200; var s = new StringBuilder(n); return GetUserNameEx(3, s, ref n) && s.Length > 0 ? s.ToString() : Environment.UserName; } }
    public static string Name { get { string s = Opt.Text("profile name", "").Trim(); return s == "" ? InWindows : s; } }
    static string WindowsPicture { get { using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\" + System.Security.Principal.WindowsIdentity.GetCurrent().User.Value)) return k == null ? "" : k.GetValue("Image448") as string ?? ""; } }
    static string Kind { get { return Opt.Text("profile face", ""); } } // "" the picture of the Windows account, "own" one from the page, "letter" the first letter on a colour

    // the square of a picture that is shown: around cx, cy (0 to 1), all of the shorter side at zoom 1
    public static Rect Cut(double w, double h, double cx, double cy, double zoom) { double side = Math.Min(w, h) / Math.Max(1, zoom); return new Rect(Math.Max(0, Math.Min(w - side, cx * w - side / 2)), Math.Max(0, Math.Min(h - side, cy * h - side / 2)), side, side); }
    static double[] View { get { double v; var l = Opt.Text("profile view", "").Split(',').Select(x => double.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) ? v : -1).ToArray(); return l.Length == 3 && l.All(x => x >= 0) ? l : new[] { .5, .5, 1 }; } set { Opt.Put("profile view", string.Join(",", value.Select(x => x.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)))); } }

    static BitmapSource Load(string file, int most)
    {
        var b = BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(file)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); BitmapSource s = b; double k = Math.Min(1, most / (double)Math.Max(b.PixelWidth, b.PixelHeight)); int turn = 0;
        try { var m = b.Metadata as BitmapMetadata; object o = m == null ? null : m.GetQuery("System.Photo.Orientation"); if (o is ushort) turn = (ushort)o == 3 ? 180 : (ushort)o == 6 ? 90 : (ushort)o == 8 ? 270 : 0; } catch (NotSupportedException) { } catch (ArgumentException) { } catch (InvalidOperationException) { } // phones store photos sideways and note which way is up
        if (k < 1 || turn != 0) { var t = new TransformGroup(); t.Children.Add(new ScaleTransform(k, k)); t.Children.Add(new RotateTransform(turn)); s = new TransformedBitmap(b, t); } s = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0); int w = s.PixelWidth, h = s.PixelHeight; var px = new byte[w * h * 4]; s.CopyPixels(px, w * 4, 0); s = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4); s.Freeze(); return s;
    }
    static BitmapSource Try(string file, int most) { try { return File.Exists(file) ? Load(file, most) : null; } catch (NotSupportedException) { } catch (IOException) { } catch (FileFormatException) { } catch (UnauthorizedAccessException) { } catch (COMException) { } catch (OverflowException) { } catch (ArgumentException) { } return null; }
    static ImageBrush Part(BitmapSource s, double[] v) { return new ImageBrush(s) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = Cut(s.PixelWidth, s.PixelHeight, v[0], v[1], v[2]), Stretch = Stretch.UniformToFill }; }

    // the round picture
    public static Grid Face(double size)
    {
        string kind = Kind; var s = kind == "letter" ? null : kind == "own" ? Try(Own, 1200) : null; Brush fill = s != null ? Part(s, View) : null; if (s == null && kind != "letter" && (s = Try(WindowsPicture, 448)) != null) fill = new ImageBrush(s) { Stretch = Stretch.UniformToFill };
        var g = new Grid { Width = size, Height = size }; g.Children.Add(new Ellipse { Fill = fill ?? Look.C(Colour) });
        if (fill == null) g.Children.Add(new TextBlock { Text = Letter(Name), FontFamily = Look.Text, FontSize = size * .43, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }); return g;
    }
    public static string Letter(string name) { return name == "" ? "?" : System.Globalization.StringInfo.GetNextTextElement(name, 0).ToUpper(); } // a whole emoji too
    static string Colour { get { string c = Opt.Text("profile colour", Grey); return System.Text.RegularExpressions.Regex.IsMatch(c, "^#[0-9A-Fa-f]{6}$") ? c : Grey; } }

    // ---- the page: as it will look, on your wallpaper
    public static FrameworkElement Stage()
    {
        var face = new Border { HorizontalAlignment = HorizontalAlignment.Center, Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 0, Opacity = .45 } }; var name = Look.T("", 24, Brushes.White, true); name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new Thickness(0, 12, 0, 0); name.Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 0, Opacity = .5 };
        var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; middle.Children.Add(face); middle.Children.Add(name); var says = Look.T("", 11.5, Look.C("#E8FFFFFF")); says.HorizontalAlignment = HorizontalAlignment.Center; says.Margin = new Thickness(0, 5, 0, 0); says.Effect = name.Effect; middle.Children.Add(says);
        var stage = new Border { Height = 270, Margin = new Thickness(10), CornerRadius = new CornerRadius(9), Background = new ImageBrush(Look.Sharp) { Stretch = Stretch.UniformToFill }, Child = middle, AllowDrop = true }; Slider zoom = null; bool ready = false; FrameworkElement zoomRow = null; Panel dots = new StackPanel { Orientation = Orientation.Horizontal };
        Action draw = null; draw = () =>
        {
            face.Child = Face(140); name.Text = Name; bool own = Kind == "own" && File.Exists(Own); face.Cursor = own ? Cursors.SizeAll : null; if (zoomRow != null) zoomRow.Visibility = own ? Visibility.Visible : Visibility.Collapsed; says.Text = own ? "Drag the picture to move it" : "Drop a picture here";
            foreach (Button b in dots.Children) ((Ellipse)((Grid)b.Content).Children[0]).Visibility = Kind == "letter" && Colour == (string)b.Tag ? Visibility.Visible : Visibility.Hidden;
        };
        Action<string> take = file =>
        {
            var s = Try(file, 1200); if (s == null) { says.Text = "That file could not be opened as a picture"; return; }
            try { using (var f = File.Create(Own + ".new")) { var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(s)); p.Save(f); } File.Copy(Own + ".new", Own, true); File.Delete(Own + ".new"); } catch (IOException e) { Shell.Log(e); return; } catch (UnauthorizedAccessException e) { Shell.Log(e); return; }
            View = new[] { .5, .5, 1 }; if (zoom != null) zoom.Value = 1; Opt.Put("profile face", "own"); draw();
        };
        stage.DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }; stage.Drop += (s, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null && f.Length > 0) take(f[0]); };
        // the picture moves under the circle
        Point from = new Point(); double[] was = null; ImageBrush held = null; face.MouseLeftButtonDown += (s, e) => { if (Kind != "own") return; held = ((Ellipse)((Grid)face.Child).Children[0]).Fill as ImageBrush; if (held == null) return; from = e.GetPosition(stage); was = View; face.CaptureMouse(); e.Handled = true; };
        Func<Point, double[]> moved = p => { var i = (BitmapSource)held.ImageSource; double w = i.PixelWidth, h = i.PixelHeight; var r = Cut(w, h, was[0], was[1], was[2]); r = Cut(w, h, (r.X + r.Width / 2 - (p.X - from.X) * r.Width / 140) / w, (r.Y + r.Height / 2 - (p.Y - from.Y) * r.Height / 140) / h, was[2]); return new[] { (r.X + r.Width / 2) / w, (r.Y + r.Height / 2) / h, was[2] }; };
        Action<double[]> show = v => { var i = (BitmapSource)held.ImageSource; held.Viewbox = Cut(i.PixelWidth, i.PixelHeight, v[0], v[1], v[2]); };
        face.MouseMove += (s, e) => { if (held != null && face.IsMouseCaptured) show(moved(e.GetPosition(stage))); }; face.MouseLeftButtonUp += (s, e) => { if (held == null || !face.IsMouseCaptured) return; View = moved(e.GetPosition(stage)); face.ReleaseMouseCapture(); }; face.LostMouseCapture += (s, e) => { held = null; draw(); };

        var all = new StackPanel(); all.Children.Add(stage); Action<string, string, FrameworkElement> row = (t, hint, c) =>
        {
            all.Children.Add(new Border { Height = 1, Background = Look.Line, Margin = new Thickness(14, 0, 14, 0) }); var d = new DockPanel { MinHeight = 44, Margin = new Thickness(14, 5, 14, 5) }; c.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(c, Dock.Right); d.Children.Add(c);
            var x = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) }; x.Children.Add(Look.T(t, 13, Look.Fg)); if (hint != "") { var h = Look.T(hint, 11.5, Look.Dim); h.TextWrapping = TextWrapping.Wrap; h.Margin = new Thickness(0, 2, 0, 0); x.Children.Add(h); } d.Children.Add(x); all.Children.Add(d);
        };
        zoom = Look.Sl(View[2], v => { if (!ready) return; var n = View; n[2] = Math.Round(v, 2); View = n; draw(); }, "Zoom"); zoom.Value = 1; zoom.Minimum = 1; zoom.Maximum = 4; zoom.SmallChange = .1; zoom.LargeChange = .5; zoom.Width = 190;
        var input = Pop.Input(13, "Name"); input.MaxLength = 40; input.Width = 176; input.Text = Opt.Text("profile name", ""); var ghost = Look.T(InWindows, 13, Look.Dim); ghost.IsHitTestVisible = false; ghost.Margin = new Thickness(3, 0, 0, 0); Action see = () => ghost.Visibility = input.Text == "" ? Visibility.Visible : Visibility.Collapsed; see();
        input.TextChanged += (s, e) => { see(); string t = input.Text.Replace("\r", " ").Replace("\n", " ").Trim(); Opt.Put("profile name", t == "" ? null : t); draw(); }; var both = new Grid(); both.Children.Add(ghost); both.Children.Add(input); row("Name", "Empty: the name of your Windows account", Look.ChipBox(7, both, new Thickness(7, 4, 7, 5)));
        var choose = Settings.Push("Choose\u2026", () => { var d = new Microsoft.Win32.OpenFileDialog { Title = "Choose a picture", Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic|All files|*.*" }; if (d.ShowDialog(Window.GetWindow(stage)) == true) take(d.FileName); }); choose.Margin = new Thickness(0, 0, 8, 0);
        var two = new StackPanel { Orientation = Orientation.Horizontal }; two.Children.Add(choose); two.Children.Add(Settings.Push("Use the Windows One", () => { Opt.Put("profile face", null); draw(); })); row("Picture", "Any photo. MacShell keeps its own copy", two);
        row("Zoom", "", zoom); zoomRow = (FrameworkElement)all.Children[all.Children.Count - 1]; var line = (FrameworkElement)all.Children[all.Children.Count - 2]; zoomRow.IsVisibleChanged += (s, e) => line.Visibility = zoomRow.Visibility;
        foreach (var x in new[] { new[] { Grey, "Grey" }, new[] { "#0A84FF", "Blue" }, new[] { "#5E5CE6", "Indigo" }, new[] { "#BF5AF2", "Purple" }, new[] { "#FF375F", "Pink" }, new[] { "#FF453A", "Red" }, new[] { "#FF9F0A", "Orange" }, new[] { "#30B457", "Green" } })
        {
            string c = x[0]; var g = new Grid { Width = 26, Height = 26, Background = Brushes.Transparent }; g.Children.Add(new Ellipse { Stroke = Look.Key, StrokeThickness = 2 }); g.Children.Add(new Ellipse { Width = 18, Height = 18, Fill = Look.C(c) });
            var b = Look.B(g, () => { Opt.Put("profile colour", c); Opt.Put("profile face", "letter"); draw(); }, x[1]); b.Template = Lights.Bare; b.Tag = c; b.Cursor = Cursors.Hand; dots.Children.Add(b);
        }
        row("First letter on a colour", "Instead of a picture", dots); zoom.Value = View[2]; ready = true; draw(); return all;
    }
}
