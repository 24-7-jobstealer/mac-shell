using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

// The user's choices, one "name=value" per line in options.txt. Kept in memory: they are asked for many times a second.
static class Opt
{
    static readonly string F = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "options.txt"); static string all;
    public static string All { get { return all ?? (all = File.Exists(F) ? File.ReadAllText(F) : ""); } }
    static IEnumerable<string> Lines { get { return All.Split('\n').Select(x => x.Trim()).Where(x => x != ""); } }
    public static bool Get(string name, bool normal) { return Read(All, name, normal); }
    public static string Text(string name, string normal) { var l = Lines.LastOrDefault(x => x.StartsWith(name + "=")); return l == null ? normal : l.Substring(name.Length + 1); }
    public static double Num(string name, double normal, double lo, double hi) { double v; return double.TryParse(Text(name, ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) ? Math.Max(lo, Math.Min(hi, v)) : normal; }
    // everything whose name starts with one of these, to see whether a part has to be drawn again
    public static string Some(params string[] starts) { return string.Join("|", Lines.Where(x => starts.Any(x.StartsWith)).OrderBy(x => x)); }
    public static void Put(string name, string v)
    {
        all = string.Join("\r\n", Lines.Where(x => !x.StartsWith(name + "=")).Concat(v == null ? new string[0] : new[] { name + "=" + v })); // null: back to normal
        try { File.WriteAllText(F, all); } catch (IOException e) { Shell.Log(e); } catch (UnauthorizedAccessException e) { Shell.Log(e); }
    }
    public static void Put(string name, double v) { Put(name, v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)); }
    public static void Reset(Func<string, bool> which) { foreach (string n in Lines.Select(x => x.Split('=')[0]).Where(which).ToList()) Put(n, null); }
    public static bool Read(string all, string name, bool normal) { var l = all.Split('\n').Select(x => x.Trim()).LastOrDefault(x => x.StartsWith(name + "=")); return l == null ? normal : l.EndsWith("=yes"); }
    public static void Set(string name, bool v) { Put(name, v ? "yes" : "no"); }
}

// Colours, glass and small building blocks shared by every surface.
static class Look
{
    public static bool Dark;
    public static double W, H; // main screen, in WPF units
    public static BitmapSource Sharp, SoftImage; public static Back Soft, Clear; // the wallpaper, blurred for panels and nearly clear for the dock
    public static bool DarkIcons;

    static Style menuStyle, plainStyle, sliderStyle; public static Style LineStyle { get; private set; } // a plain line that fills up, without a knob
    const string NS = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' ";
    public static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons"), Text = new FontFamily("Segoe UI Variable Text, Segoe UI");

    public static Brush C(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }
    public static Brush Fg { get { return C(Dark ? "#F5F5F7" : "#1D1D1F"); } }
    public static Brush Dim { get { return C(Dark ? "#B8FFFFFF" : "#A3000000"); } }
    public static Brush Line { get { return C(Dark ? "#30FFFFFF" : "#22000000"); } }
    public static Brush Chip { get { return C(Dark ? "#1FFFFFFF" : "#66FFFFFF"); } }

    // "" for a plain colour. Windows' own copy (TranscodedWallpaper) is only a fallback: it is not always renewed when the wallpaper changes
    // shortcut: a phone photo stored sideways is read sideways; turn it by its orientation tag if the bar's colours look wrong
    static string WallpaperFile { get { string s = N.Wallpaper(); return s == "" || File.Exists(s) ? s : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper"); } }
    static System.Drawing.Color Plain { get { return System.Drawing.SystemColors.Desktop; } }

    // the accent colour from Windows' settings, read every time so a change shows at once
    public static Brush Accent { get { object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null); return C(v is int ? Rgb((int)v) : "#0078D4"); } }
    public static string Rgb(int abgr) { return "#" + ((abgr & 255) << 16 | abgr & 0xFF00 | abgr >> 16 & 255).ToString("X6"); } // Windows keeps it backwards
    // the colour of everything switched on or selected. "": the Mac's usual mix, blue here and Windows' accent colour around chosen windows
    public static string KeyHex { get { string s = Opt.Text("accent", ""); return s == "" ? "#2F7CF6" : s == "windows" ? Accent.ToString() : s; } }
    public static Brush Hover { get { return C(Dark ? "#26FFFFFF" : "#1A000000"); } }
    public static Brush Key { get { return C(KeyHex); } }
    public static bool Pale(string hex) { var c = (Color)ColorConverter.ConvertFromString(hex); return .299 * c.R + .587 * c.G + .114 * c.B > 165; } // white text would not show on it
    public static string OnKey { get { return Pale(KeyHex) ? "#1D1D1F" : "#FFFFFF"; } }
    // how milky the glass is: 0 clear, the default; .5 what the surfaces were drawn for
    // the glass slider: at 0 nothing covers what is behind, in the middle as much as is normal for this piece, at 1 all of it
    public static double Frost(double normal) { return Frost(normal, Opt.Num("glass", 0, 0, 1)); }
    // the second slider: menus, notifications, widgets, search and all else there is to read in. The first one is for the dock, the top bar and glass icons
    public static double Menus { get { return Opt.Num("menu glass", .7, 0, 1); } }
    public static double Cover { get { return global::Glass.Mode == 2 ? Math.Pow(Menus, 1 / global::Glass.Steep) : Frost(Dark ? .5 : .6, Menus); } } // realtime: covers exactly as much as the slider says
    public static double Frost(double normal, double slider) { return slider < .5 ? normal * slider * 2 : normal + (1 - normal) * (slider * 2 - 1); }
    static bool ReadDark()
    {
        string own = Opt.Text("look", "auto"); if (own != "auto") return own == "dark";
        object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 1);
        return v is int && (int)v == 0;
    }

    public static string ScreensNow() { return string.Join(";", System.Windows.Forms.Screen.AllScreens.Select(s => s.DeviceName + s.Bounds + s.Primary)); }
    // changes when the theme, the colours or the wallpaper change
    public static string Signature()
    {
        return ReadDark() + "|" + Opt.Some("dark icons", "icon style", "accent=", "glass=", "glass mode=") + (Opt.Text("accent", "") == "windows" ? Accent.ToString() : "") + "|" + PaperNow();
    }
    static string PaperNow() { string f = WallpaperFile; return N.Wallpaper() + (File.Exists(f) ? File.GetLastWriteTimeUtc(f).Ticks : Plain.ToArgb()); }
    static string papered;

    // shortcut: every screen gets the main wallpaper's blur, stretched to fill; read each screen's own wallpaper if they differ
    public static void Load()
    {
        Dark = ReadDark(); string mode = Opt.Text("glass mode", "realtime"); global::Glass.Mode = mode == "off" ? 0 : mode == "light" ? 1 : 2; Art.Forget(); Art.Style = Opt.Text("icon style", Opt.Get("dark icons", Dark) ? "dark" : "default"); DarkIcons = Art.Style == "dark"; W = SystemParameters.PrimaryScreenWidth; H = SystemParameters.PrimaryScreenHeight;
        LoadPaper(); LoadStyles();
    }
    // the pictures made from the wallpaper take 30 MB and a moment, so only when it is another one
    static void LoadPaper()
    {
        string now = PaperNow() + "|" + W + "x" + H + Dark; if (now == papered) return; papered = now;
        Brush paper = Paper((int)W); // the original can be huge
        Sharp = Paint(paper, W, H, 0, 0); SoftImage = Paint(paper, W, H, 18, 24); Soft = Back.From(SoftImage, 0, 0); Clear = Back.From(Paint(paper, W, H, 3, 6), 0, 0);
    }
    // the wallpaper to paint with, read this many pixels wide
    public static Brush Paper(int wide)
    {
        Brush paper = C(Dark ? "#1C2748" : "#8FB8DE");
        string file = WallpaperFile; if (file == "") paper = new SolidColorBrush(Color.FromRgb(Plain.R, Plain.G, Plain.B));
        if (File.Exists(file))
            try
            {
                var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = wide;
                bi.StreamSource = new MemoryStream(File.ReadAllBytes(file)); bi.EndInit(); bi.Freeze();
                paper = new ImageBrush(bi) { Stretch = Stretch.UniformToFill };
            }
            catch (NotSupportedException) { } catch (IOException) { } catch (FileFormatException) { } catch (UnauthorizedAccessException) { }
        return paper;
    }
    static void LoadStyles()
    {
        string key = KeyHex, on = OnKey; menuStyle = ButtonStyle(key, on, 8, 1); plainStyle = ButtonStyle(Hover.ToString(), Fg.ToString(), 6, 1);
        LineStyle = (Style)XamlReader.Parse("<Style " + NS + "TargetType='Slider'><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Foreground' Value='" + Fg + "'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'><Grid Height='18' Background='Transparent'><Border x:Name='b' Height='6' CornerRadius='3' Background='#40808080'><Track x:Name='PART_Track'><Track.DecreaseRepeatButton><RepeatButton Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border CornerRadius='3' Background='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Slider}}'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton><Track.Thumb><Thumb Width='0'/></Track.Thumb></Track></Border></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Height' Value='8'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='Height' Value='8'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
        sliderStyle = (Style)XamlReader.Parse("<Style " + NS + "TargetType='Slider'><Setter Property='IsMoveToPointEnabled' Value='True'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'><Grid Height='24' Background='Transparent'><Border Height='6' CornerRadius='3' Background='#40808080'/><Track x:Name='PART_Track'><Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Height='6' CornerRadius='3' Background='" + key + "'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Width='20' Height='20' Fill='White' Stroke='#40000000' StrokeThickness='.5'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid></ControlTemplate></Setter.Value></Setter></Style>");
    }

    public static BitmapSource Paint(Brush b, double w, double h, double blur, double grow)
    {
        var r = new Rectangle { Width = w + 2 * grow, Height = h + 2 * grow, Fill = b };
        if (blur > 0) r.Effect = new BlurEffect { Radius = blur };
        var c = new Canvas { Width = w, Height = h }; Canvas.SetLeft(r, -grow); Canvas.SetTop(r, -grow); c.Children.Add(r);
        return Snap(c, w, h);
    }

    public static BitmapSource Snap(FrameworkElement e, double w, double h, double scale = 1)
    {
        e.Measure(new Size(w, h)); e.Arrange(new Rect(0, 0, w, h)); e.UpdateLayout();
        var t = new RenderTargetBitmap((int)(w * scale), (int)(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); t.Render(e); t.Freeze();
        return t;
    }

    static Style ButtonStyle(string hover, string hoverText, int radius, double scale)
    {
        return (Style)XamlReader.Parse("<Style " + NS + "TargetType='Button'><Setter Property='Foreground' Value='" + Fg + "'/><Setter Property='Background' Value='Transparent'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='HorizontalContentAlignment' Value='Left'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='b' CornerRadius='" + radius + "' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'><ContentPresenter VerticalAlignment='Center' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='" + hover + "'/><Setter Property='Foreground' Value='" + hoverText + "'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='Background' Value='" + hover + "'/><Setter Property='Foreground' Value='" + hoverText + "'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
    }

    // a glass surface; `at` says where on the screen it sits, given its size
    public static Glass Glass(double radius, double tint, Func<Back> behind, Func<Size, Point> at)
    {
        return new Glass { Radius = radius, Behind = behind, At = at, Tint = Dark ? Color.FromRgb(30, 30, 36) : Color.FromRgb(250, 250, 252), TintA = tint };
    }
    public static Brush Rim(double strength)
    {
        Func<double, Color> w = a => Color.FromArgb((byte)(a * strength * 255), 255, 255, 255);
        return new LinearGradientBrush(new GradientStopCollection { new GradientStop(w(.75), 0), new GradientStop(w(.08), .45), new GradientStop(w(.05), .6), new GradientStop(w(.4), 1) }, new Point(.2, 0), new Point(.8, 1));
    }
    public static Border ChipBox(double radius, FrameworkElement child, Thickness pad)
    {
        if (pad.Left == 0 && child.HorizontalAlignment == HorizontalAlignment.Stretch) child.SizeChanged += (s, e) => child.Clip = new RectangleGeometry(new Rect(e.NewSize), radius - 1, radius - 1); // buttons that fill the box: their highlight must not reach over its round corners
        return new Border { CornerRadius = new CornerRadius(radius), Background = Chip, BorderBrush = Rim(.6), BorderThickness = new Thickness(1), Padding = pad, Child = child };
    }

    public static TextBlock T(string s, double size, Brush b = null, bool bold = false)
    {
        var t = new TextBlock { Text = s, FontSize = size, FontFamily = Text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (b != null) t.Foreground = b;
        if (bold) t.FontWeight = FontWeights.SemiBold;
        return t;
    }
    public static TextBlock Glyph(string s, double size) { return new TextBlock { Text = s, FontSize = size, FontFamily = Icons, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; }

    // a menu inside a panel that stays open. Plain, as the panel behind it is no glass either
    public static ContextMenu Context()
    {
        var m = new ContextMenu { HasDropShadow = false }; m.Template = (ControlTemplate)XamlReader.Parse("<ControlTemplate " + NS + "TargetType='ContextMenu'><Border Margin='12' Padding='5' MinWidth='190' CornerRadius='12' BorderThickness='1' Background='" + (Dark ? "#F82A2A2E" : "#F8F6F6F9") + "' BorderBrush='" + Line + "'><Border.Effect><DropShadowEffect BlurRadius='14' ShadowDepth='3' Direction='270' Opacity='.4'/></Border.Effect><StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></Border></ControlTemplate>"); return m;
    }
    public static MenuItem Choice(Item i)
    {
        var m = new MenuItem { Header = T(i.Text, 13), Foreground = Fg }; AutomationProperties.SetName(m, i.Text); m.Click += (s, e) => m.Dispatcher.BeginInvoke(i.Do); // once the menu is gone
        m.Template = (ControlTemplate)XamlReader.Parse("<ControlTemplate " + NS + "TargetType='MenuItem'><Border x:Name='b' CornerRadius='7' Background='Transparent' Padding='11,4,14,5'><ContentPresenter ContentSource='Header'/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='" + KeyHex + "'/><Setter Property='Foreground' Value='" + OnKey + "'/></Trigger></ControlTemplate.Triggers></ControlTemplate>"); return m;
    }

    public static Button B(object content, Action act, string name, bool menu = false)
    {
        var b = new Button { Content = content, Style = menu ? menuStyle : plainStyle, Padding = new Thickness(9, 3, 9, 3) };
        AutomationProperties.SetName(b, name); b.Click += (s, e) => act();
        return b;
    }
    public static Slider Sl(double v, Action<double> set, string name)
    {
        var s = new Slider { Style = sliderStyle, Minimum = 0, Maximum = 1, Value = v, LargeChange = .1, SmallChange = .02 };
        AutomationProperties.SetName(s, name); s.ValueChanged += (o, e) => set(e.NewValue);
        return s;
    }

    static Brush Plate(bool dark) { return dark ? new LinearGradientBrush(Color.FromRgb(66, 67, 76), Color.FromRgb(24, 24, 29), 90) : new LinearGradientBrush(Colors.White, Color.FromRgb(226, 226, 232), 90); }

    // every app icon on the same rounded tile
    public static FrameworkElement Tile(string parsingName, string name, string style = null)
    {
        style = style ?? Art.Style; bool DarkIcons = style == "dark"; var g = new Grid { Width = 100, Height = 100 };
        var tile = new Border { CornerRadius = new CornerRadius(23), Background = Plate(DarkIcons) };
        var rim = new Border { CornerRadius = new CornerRadius(23), BorderThickness = new Thickness(2), BorderBrush = Rim(DarkIcons ? .75 : .9) };
        var letter = T(name == "" ? "" : name.Substring(0, 1).ToUpper(), 48, C("#8A8A92")); letter.HorizontalAlignment = HorizontalAlignment.Center;
        g.Children.Add(tile); g.Children.Add(letter); g.Children.Add(rim);
        if (Art.Made(style)) { tile.Background = C("#28FFFFFF"); Art.App(parsingName, style, b => { if (b == null) return; g.Children.Clear(); g.Children.Add(Glassy(b)); }); return new Viewbox { Child = g }; }
        Apps.GetIcon(parsingName, ic =>
        {
            if (ic.Src == null) return;
            g.Children.Remove(letter);
            if (ic.Full)
            {
                tile.Background = new ImageBrush(ic.Src);
                if (DarkIcons) tile.Child = new Border { CornerRadius = new CornerRadius(23), Background = new LinearGradientBrush(Color.FromArgb(50, 0, 0, 0), Color.FromArgb(130, 0, 0, 0), 90) };
                return;
            }
            if (ic.Light) tile.Background = Plate(true);
            var im = new Image { Source = DarkIcons ? ic.Flipped ?? ic.Src : ic.Src, Width = 72, Height = 72 }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
            g.Children.Insert(1, im);
        });
        return new Viewbox { Child = g };
    }
    // a frosted basket, wider at the top: you look a little down into it. Drawn as shapes, so it stays sharp while the dock zooms
    public static FrameworkElement Bin()
    {
        Func<string, Geometry> geo = Geometry.Parse; Func<string, double, Pen> pen = (c, w) => { var p = new Pen(C(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; };
        Func<bool, string[], Brush> fade = (down, cs) => new LinearGradientBrush(new GradientStopCollection(cs.Select((c, i) => new GradientStop((Color)ColorConverter.ConvertFromString(c), i / (cs.Length - 1.0)))), down ? 90 : 0);
        Geometry body = geo("M14,13 L21.5,90 A28.5,6.5 0 0 0 78.5,90 L86,13 A36,8 0 0 1 14,13 Z"), rim = new EllipseGeometry(new Point(50, 13), 36, 8); var d = new DrawingGroup();
        using (var g = d.Open())
        {
            g.DrawRectangle(Brushes.Transparent, null, new Rect(1, 1, 98, 98));
            g.DrawGeometry(fade(true, new[] { "#A0858C96", "#70C2C7CE" }), null, rim); // the inside of the back wall
            g.DrawGeometry(fade(false, new[] { "#E8CDD2D9", "#D0F6F8FA", "#98E4E8ED", "#80D8DDE4", "#90DEE2E8", "#C4F0F2F5", "#E8B9BFC8" }), null, body);
            g.PushClip(body);
            for (int i = -7; i <= 7; i++) // ribs, closer together towards the sides because the wall curves away
            {
                double a = i * Math.PI / 16, s = Math.Sin(a), c = Math.Cos(a); Point top = new Point(50 + 35.4 * s, 18 + 8 * c), end = new Point(50 + 28.8 * s, 82 + 6.5 * c);
                g.DrawLine(pen("#38606874", .9), new Point(top.X + .9, top.Y), new Point(end.X + .8, end.Y)); g.DrawLine(pen("#8CFFFFFF", .9), top, end);
            }
            g.DrawGeometry(fade(true, new[] { "#00000000", "#00000000", "#00000000", "#30303844" }), null, body);
            g.Pop();
            g.DrawGeometry(null, pen("#48505862", .8), body); // an edge, for white backgrounds
            g.DrawGeometry(null, pen("#70FFFFFF", 1.2), geo("M21.8,87.5 A28.2,6.5 0 0 0 78.2,87.5"));
            g.DrawGeometry(null, pen("#60505862", 1), geo("M14.6,18 A35.6,8 0 0 0 85.4,18")); // the rim's shadow on the wall
            g.DrawGeometry(null, new Pen(fade(true, new[] { "#FFD5D9DF", "#FFFFFFFF" }), 3.2), rim); g.DrawGeometry(null, pen("#48404852", .7), new EllipseGeometry(new Point(50, 13), 37.6, 9.6));
        }
        d.Freeze(); return new Image { Source = new DrawingImage(d), Stretch = Stretch.Uniform };
    }
    // the app's own picture: a screen with a menu bar and a dock
    public static FrameworkElement Logo()
    {
        var g = new Grid { Width = 100, Height = 100 }; g.Children.Add(new Border { CornerRadius = new CornerRadius(23), Background = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromRgb(94, 190, 255), 0), new GradientStop(Color.FromRgb(86, 110, 240), .5), new GradientStop(Color.FromRgb(168, 84, 226), 1) }, new Point(.1, 0), new Point(.9, 1)) }); g.Children.Add(new Border { CornerRadius = new CornerRadius(23), BorderThickness = new Thickness(1.5), BorderBrush = Rim(.9) });
        Action<double, double, double, double, double, string> box = (x, y, w, h, r, c) => g.Children.Add(new Border { Width = w, Height = h, CornerRadius = new CornerRadius(r), Background = C(c), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(x, y, 0, 0) });
        box(16, 19, 68, 8, 4, "#E8FFFFFF"); box(16, 57, 68, 24, 9, "#70FFFFFF"); box(22, 62, 14, 14, 4.5, "#FF5F57"); box(43, 62, 14, 14, 4.5, "#FEBC2E"); box(64, 62, 14, 14, 4.5, "#28C840"); return new Viewbox { Child = g };
    }
    // a file's own icon, without a tile
    public static FrameworkElement FileIcon(string path)
    {
        var im = new Image(); RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
        Apps.GetIcon(path, ic => im.Source = ic.Src); return im;
    }
    static Image Glassy(BitmapSource b) { var im = new Image { Source = b, Width = 100, Height = 100 }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); return im; }
    // solid: the same in every icon style
    public static FrameworkElement GlyphTile(string glyph, string top, string bottom, bool solid = false)
    {
        if (Art.On && !solid) return new Viewbox { Child = Glassy(Art.Sign(glyph, top, bottom, Art.Style)) };
        var g = new Grid { Width = 100, Height = 100 };
        g.Children.Add(new Border { CornerRadius = new CornerRadius(23), Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top), (Color)ColorConverter.ConvertFromString(bottom), 90), BorderBrush = Rim(.8), BorderThickness = new Thickness(2) });
        var t = Glyph(glyph, 54); t.Foreground = Brushes.White; g.Children.Add(t);
        return new Viewbox { Child = g };
    }
    public static DropShadowEffect Shadow(double r, double o) { return new DropShadowEffect { BlurRadius = r, ShadowDepth = r / 5, Direction = 270, Opacity = o }; }
}

// A borderless window that never takes focus: the bar and the dock.
class Overlay : Window
{
    public IntPtr H; public readonly TranslateTransform Slide = new TranslateTransform(); public bool Away, Full; public DateTime Held, Until; // for the menu bar's auto-hide. Full: a fullscreen app is on its screen; Held: since when the pointer rests at the top there; Until: it is still sliding away
    public Overlay(FrameworkElement content, double x, double y, double w, double h, string title)
    {
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; ShowActivated = false; Topmost = true; Title = title;
        Left = x; Top = y; Width = w; Height = h; Content = content;
        SourceInitialized += (s, e) => { H = new WindowInteropHelper(this).Handle; N.SetWindowLong(H, -20, N.GetWindowLong(H, -20) | 0x08000080); if (Topmost) N.KeepInPeek(H); HwndSource.FromHwnd(H).AddHook(Stay); };
    }
    // WM_MOUSEACTIVATE: while another window of ours is in front, such as Search, Windows would still bring this one forward. Search then closed in the middle of a click here, and the click was lost
    public static IntPtr Stay(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) { if (m != 0x21) return IntPtr.Zero; done = true; return (IntPtr)3; }
}

class Item { public string Text, Key; public Action Do; public bool On; }

// Menus, Control Centre and search all open through here, one at a time.
static class Pop
{
    static Window win; static string id;
    public static IntPtr From; // the window search took the keyboard from
    public static bool IsOpen { get { return win != null; } }

    // ---- over a fullscreen app a panel leaves it the keyboard: many games fold up the moment another window takes it. What is typed comes from the key hook in Stage instead
    public static volatile bool Quiet; static IntPtr game;
    // shortcut: an admin app hides its keys from the hook, so over one the panel takes the keyboard as usual
    public static bool Over { get { IntPtr f = N.GetForegroundWindow(); if (!Stage.Hears || f == IntPtr.Zero || f != Shell.Filled) return false; return N.Reachable(f); } }
    // keys for the panel. Not: anything with Alt or the Windows key, Ctrl+Alt+Q, Print Screen, the media keys
    public static bool Takes(int k, bool ctrl, bool alt, bool win) { return !win && (!alt || ctrl && k != 0x51) && k != 0x2C && (k == 8 || k == 9 || k == 0x0D || k == 0x1B || k >= 0x20 && k <= 0x2E || k >= 0x30 && k <= 0x5A || k >= 0x60 && k <= 0x87 || k >= 0xBA && k <= 0xE2); }
    public static void Typed(int vk, int scan, bool shift, bool ctrl, bool alt)
    {
        var w = win; if (w == null || !Quiet) return; var to = FocusManager.GetFocusedElement(w) as UIElement ?? w; var old = new byte[256]; N.GetKeyboardState(old); var now = (byte[])old.Clone();
        now[0x10] = now[0xA0] = (byte)(shift ? 0x80 : 0); now[0x11] = now[0xA2] = (byte)(ctrl ? 0x80 : 0); now[0x12] = now[0xA5] = (byte)(alt ? 0x80 : 0); now[0xA1] = now[0xA3] = now[0xA4] = 0; now[vk] |= 0x80; N.SetKeyboardState(now);
        try
        {
            foreach (var ev in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent }) { var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), Environment.TickCount, KeyInterop.KeyFromVirtualKey(vk)) { RoutedEvent = ev }; to.RaiseEvent(e); if (e.Handled) return; }
            if (ctrl != alt) return; var s = new System.Text.StringBuilder(8); int n = N.ToUnicodeEx(vk, scan, now, s, 8, 0, N.Layout(game));
            if (n > 0 && s[0] >= 32) TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, to, s.ToString(0, n)));
        }
        finally { N.SetKeyboardState(old); }
    }
    // such a panel does not hear of a click next to it or of another app coming to the front
    static void Watch(Window p)
    {
        var t = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) }; t.Tick += (s, e) =>
        {
            if (win != p) { t.Stop(); return; } bool press = N.GetAsyncKeyState(1) < 0 || N.GetAsyncKeyState(2) < 0; if (!press && N.GetForegroundWindow() == game) return;
            POINT at; N.GetCursorPos(out at); if (N.GetForegroundWindow() != game || N.Pid(N.At(at)) != N.Me) Close();
        }; t.Start();
    }

    public static void Close()
    {
        var w = win; win = null; id = null; Quiet = false; Aside(null, 0, 0, null);
        if (w == null) return;
        w.Close(); Shell.Tidy(); IntPtr back = From; From = IntPtr.Zero; if (back != IntPtr.Zero && N.Pid(N.GetForegroundWindow()) == N.Me) N.SetForegroundWindow(back);
        N.DwmFlush(); // so the next panel does not photograph this one
    }

    static bool Toggle(string newId) { bool same = id == newId; Close(); id = newId; return same; }

    static void Open(FrameworkElement body, double x, double y, double w, double h, string title, UIElement focus)
    {
        var p = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true, Title = title, Left = x, Top = y, Content = body };
        if (w > 0) { p.Width = w; p.Height = h; } else p.SizeToContent = SizeToContent.WidthAndHeight;
        win = p; bool quiet = Over; if (quiet) { game = Shell.Filled; p.ShowActivated = false; p.SourceInitialized += (s, e) => { IntPtr h0 = new WindowInteropHelper(p).Handle; N.SetWindowLong(h0, -20, N.GetWindowLong(h0, -20) | 0x08000080); HwndSource.FromHwnd(h0).AddHook(Overlay.Stay); }; }
        p.Deactivated += (s, e) => { if (win == p) Elsewhere(); };
        p.Closing += (s, e) => { if (win == p) { win = null; Quiet = false; Aside(null, 0, 0, null); } }; // closed from outside, as when the app quits
        p.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        p.Show(); Quiet = quiet; if (quiet) Watch(p);
        if (!quiet) { N.SetForegroundWindow(new WindowInteropHelper(p).Handle); p.Activate(); }
        if (focus != null) focus.Focus();
        body.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)));
    }

    // a second panel that belongs to the open one: its right edge at `right`, its top at y. null: away with it. leave: what Esc does
    static Window side;
    public static void Aside(FrameworkElement body, double right, double y, Action leave)
    {
        var old = side; side = null; if (old != null) { bool had = old.IsActive; old.Close(); if (had && win != null) win.Activate(); } if (body == null || win == null) return;
        body.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); Size z = body.DesiredSize; double x = right - z.Width; var all = Panel(body, 28, Photo(x, y, z.Width, z.Height + 60), n => new Point(x, y)); bool quiet = Quiet;
        var p = side = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true, ShowActivated = !quiet, Title = "Add a widget", Left = x - 16, Top = y - 16, Content = all, SizeToContent = SizeToContent.WidthAndHeight, Owner = win };
        if (quiet) p.SourceInitialized += (s, e) => { IntPtr h0 = new WindowInteropHelper(p).Handle; N.SetWindowLong(h0, -20, N.GetWindowLong(h0, -20) | 0x08000080); HwndSource.FromHwnd(h0).AddHook(Overlay.Stay); };
        p.Deactivated += (s, e) => { if (side == p) Elsewhere(); }; p.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; leave(); } }; p.Show(); all.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
    }
    // one of the two lost the keyboard: only if it did not go to the other one, both close. That is known a moment later
    static void Elsewhere()
    {
        var w = win; if (side == null) { Close(); return; } w.Dispatcher.BeginInvoke((Action)(() => { if (win != w || w == null) return; IntPtr f = N.GetForegroundWindow(); if (f != new WindowInteropHelper(w).Handle && (side == null || f != new WindowInteropHelper(side).Handle)) Close(); }), System.Windows.Threading.DispatcherPriority.Input);
    }

    // a panel with a shadow
    public static Grid Panel(FrameworkElement inner, double radius, Back behind, Func<Size, Point> at)
    {
        var root = new Grid { Margin = new Thickness(16) };
        var shade = new Border { CornerRadius = new CornerRadius(radius), Background = Brushes.Black, Margin = new Thickness(1), Effect = Look.Shadow(16, .35) }; root.Children.Add(shade); // only around the panel: the middle of the glass may be open
        shade.SizeChanged += (s, e) => { double w = shade.ActualWidth, h = shade.ActualHeight, r = Math.Min(radius, Math.Min(w, h) / 2); shade.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(-60, -60, w + 120, h + 120)), new RectangleGeometry(new Rect(1, 1, Math.Max(0, w - 2), Math.Max(0, h - 2)), r, r)); };
        var glass = Look.Glass(radius, Look.Cover, () => behind, at); glass.Veil = Look.Frost(1, Look.Menus); root.Children.Add(glass); root.Children.Add(inner);
        if (global::Glass.Mode == 2 && glass.Veil < 1) inner.Effect = new DropShadowEffect { ShadowDepth = 0, BlurRadius = 5, Opacity = 1 - glass.Veil, Color = Look.Dark ? Colors.Black : Colors.White }; // clear glass no longer keeps bright things behind the words down, so the words bring their own edge
        return root;
    }
    public static Back Photo(double x, double y, double w, double h) { return Back.Screen(new Rect(x - 30, y - 30, w + 60, h + 60)) ?? Look.Soft; }

    public static FrameworkElement MenuBody(IEnumerable<Item> items)
    {
        var s = new StackPanel { Margin = new Thickness(5), MinWidth = 200, MaxWidth = 420 };
        KeyboardNavigation.SetDirectionalNavigation(s, KeyboardNavigationMode.Cycle);
        foreach (Item it in items)
        {
            if (it == null) { s.Children.Add(new Border { Height = 1, Background = Look.Line, Margin = new Thickness(9, 4, 9, 4) }); continue; }
            var row = new DockPanel(); Item i = it;
            var mark = Look.Glyph(i.On ? "\uE73E" : "", 10); mark.Width = 16; mark.HorizontalAlignment = HorizontalAlignment.Left; row.Children.Add(mark);
            if (i.Key != null) { var k = Look.T(i.Key, 12); k.Opacity = .6; k.Margin = new Thickness(24, 0, 0, 0); DockPanel.SetDock(k, Dock.Right); row.Children.Add(k); }
            row.Children.Add(Look.T(i.Text, 13));
            var b = Look.B(row, () => { Close(); i.Do(); }, i.Text, true); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(4, 3, 10, 4);
            s.Children.Add(b);
        }
        return s;
    }

    // x, y: the corner next to the thing that was clicked
    public static void Menu(string newId, double x, double y, bool above, IEnumerable<Item> items) { Show(newId, x, y, above, MenuBody(items)); }

    public static void Show(string newId, double x, double y, bool above, FrameworkElement body)
    {
        if (Toggle(newId)) { id = null; return; }
        double right = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth;
        foreach (var s in Shell.Screens()) if (x >= s.Left && x < s.Right) right = s.Right;
        if (Peek.IsOpen) { Peek.Dismiss(true); N.DwmFlush(); } // a menu takes the place of the preview, and must not photograph it
        body.Measure(new Size(1000, 1000)); Size z = body.DesiredSize;
        x = Math.Min(x, right - z.Width - 8); if (above) y -= z.Height;
        Open(Panel(body, newId.StartsWith("control") ? 26 : 14, newId.StartsWith("control") ? Photo(x, y, z.Width, Math.Min(820, Look.H - y - 30)) : Photo(x, y, z.Width, z.Height), n => new Point(x, y)), x - 16, y - 16, 0, 0, "Menu", null);
    }

    // the notification centre: down the right side of the screen it was opened on
    public static void Notices(Rect s)
    {
        if (Toggle("notices" + s.X)) { id = null; return; }
        double w = global::Notices.Across, h = s.Height - Bar.Height - 6; var at = new Point(s.Right - w, s.Y + Bar.Height + 2);
        Open(global::Notices.Body(Back.Screen(new Rect(at.X, at.Y, w, h)) ?? Look.Soft, at, h), at.X, at.Y, w, h, "Notification Center", null);
    }

    // Control Centre from a corner of the screen, where its button would open it
    public static void ControlCentre(Rect s) { Show("control" + s.X, s.Right - Center.Width - 8, s.Y + Bar.Height + 3, false, Center.Body()); }

    public static TextBox Input(double size, string name)
    {
        var t = new TextBox { FontSize = size, FontFamily = Look.Text, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Look.Fg, CaretBrush = Look.Fg, VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(t, name);
        return t;
    }

    class Hit { public FrameworkElement Icon; public string Text, Kind; public Action Go; }

    // `now`: wait for the file results instead of adding them when they arrive
    public static FrameworkElement SearchBody(string start, bool now, out TextBox box)
    {
        var list = new StackPanel { Margin = new Thickness(10, 0, 10, 10) }; TextBox input = box = Input(24, "Search");
        var hint = Look.T("Search", 24, Look.Dim); hint.IsHitTestVisible = false; hint.Margin = new Thickness(4, 0, 0, 0);
        int sel = 0; var hits = new List<Hit>();
        Action paint = () => { for (int i = 0; i < list.Children.Count; i++) { var b = (Button)list.Children[i]; b.Background = i == sel ? Look.Key : Brushes.Transparent; if (i == sel) { b.Foreground = Look.C(Look.OnKey); b.BringIntoView(); } else b.ClearValue(Control.ForegroundProperty); } };
        Action<int, Hit> put = (at, h) =>
        {
            h.Icon.Width = h.Icon.Height = 32; h.Icon.Margin = new Thickness(0, 0, 12, 0);
            var kind = Look.T(h.Kind, 12); kind.Opacity = .65; kind.MaxWidth = 260; kind.Margin = new Thickness(16, 0, 4, 0); DockPanel.SetDock(kind, Dock.Right);
            var row = new DockPanel(); row.Children.Add(kind); row.Children.Add(h.Icon); row.Children.Add(Look.T(h.Text, 15));
            var b = Look.B(row, () => { Close(); h.Go(); }, h.Text + ", " + h.Kind); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(10, 6, 10, 6); b.Focusable = false;
            hits.Insert(at, h); list.Children.Insert(at, b);
        };
        Action<List<string>> addFiles = files =>
        {
            int at = hits.Count - 2; if (sel >= at && at > 0) sel += files.Count; // the last two rows stay last
            foreach (string f in files) { string p = f; put(at++, new Hit { Icon = Look.FileIcon(p), Text = System.IO.Path.GetFileName(p.TrimEnd('\\')), Kind = System.IO.Path.GetDirectoryName(p) ?? "", Go = () => Shell.Run(p) }); }
            paint();
        };
        Action fill = () =>
        {
            list.Children.Clear(); hits.Clear(); sel = 0; string q = input.Text.Trim();
            hint.Visibility = input.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            if (q == "") return;
            string sum = Finder.Sum(q);
            if (sum != null) put(hits.Count, new Hit { Icon = Look.GlyphTile("\uE8EF", "#FFB340", "#F08A00"), Text = q + " = " + sum, Kind = "Calculator, Enter copies it", Go = () => Clipboard.SetDataObject(sum, true) });
            if (Finder.IsType(q)) { bool usual = true; foreach (App a in Finder.OpensWith(q)) { App app = a; put(hits.Count, new Hit { Icon = Look.Tile(app.Launch, app.Name), Text = app.Name, Kind = (usual ? "Opens " : "Can open ") + q.ToLowerInvariant() + " files", Go = app.Start }); usual = false; } }
            int most = (int)Opt.Num("search results", 5, 3, 8); var apps = Apps.Search(Apps.All, q).ToList(); var good = apps.Where(a => Apps.Score(a.Name, q) > 1).Take(most).ToList();
            Action<App> addApp = a => put(hits.Count, new Hit { Icon = Look.Tile(a.Launch, a.Name), Text = a.Name, Kind = "Application", Go = a.Start }); good.ForEach(addApp);
            var settings = !Opt.Get("search settings", true) || Finder.IsType(q) ? new List<Setting>() : WinSettings.Search(WinSettings.All, q).Where(x => !good.Any(a => a.Name.Equals(x.Name, StringComparison.CurrentCultureIgnoreCase))).Take(good.Count == 0 ? most : 3).ToList();
            bool ours = System.Text.RegularExpressions.Regex.IsMatch(q, @"\b(dock|menu bar|mac|hot corner|stage manager|quick look|magnif)", System.Text.RegularExpressions.RegexOptions.IgnoreCase); // words Windows has no settings for
            Action addOwn = () => { foreach (var x in Settings.Search(q).Where(x => WinSettings.Score(x.Text, x.Page + " MacShell Mac Shell", q) > 0).Take(ours ? 4 : 2)) { Pref own = x; put(hits.Count, new Hit { Icon = Look.Logo(), Text = own.Text, Kind = "MacShell Settings", Go = () => Settings.Show(own.Page) }); } }; if (ours) addOwn();
            foreach (var x in settings) { Setting set = x; put(hits.Count, new Hit { Icon = Look.GlyphTile(set.Glyph, "#8E939E", "#5F6470"), Text = set.Name, Kind = set.Open.StartsWith("task:") ? "Control Panel" : "Windows Settings", Go = () => WinSettings.Start(set) }); }
            apps.Except(good).Take(Math.Max(0, 3 - good.Count)).ToList().ForEach(addApp); // the letters are only somewhere inside the name
            if (!ours) addOwn();
            foreach (Item t in Shell.ToolsMenu().Where(t => t != null && Apps.Score(t.Text, q) > 1 && !hits.Any(a => a.Text.Equals(t.Text, StringComparison.OrdinalIgnoreCase))).Take(2)) put(hits.Count, new Hit { Icon = Look.GlyphTile("\uE90F", "#8E939E", "#5F6470"), Text = t.Text, Kind = "Windows Tool", Go = t.Do });
            put(hits.Count, new Hit { Icon = Look.GlyphTile("\uE8B7", "#4AA8FF", "#1C6FE0"), Text = "Show all files matching \u201C" + q + "\u201D", Kind = "File Explorer", Go = () => Shell.Run("search-ms:query=" + Uri.EscapeDataString(q)) });
            put(hits.Count, new Hit { Icon = Look.GlyphTile("\uE774", "#5AD1A0", "#1E9E75"), Text = "Search the web for \u201C" + q + "\u201D", Kind = "Browser", Go = () => Shell.Run(Web + Uri.EscapeDataString(q)) });
            paint();
            if (sum != null || !Opt.Get("search files", true)) return;
            if (now) { addFiles(Finder.Files(q)); return; }
            var ui = input.Dispatcher;
            System.Threading.Tasks.Task.Delay(150).ContinueWith(x =>
            {
                if (!(bool)ui.Invoke((Func<bool>)(() => input.Text.Trim() == q && input.IsVisible))) return; // still typing
                List<string> files; try { files = Finder.Files(q); } catch (System.Data.Common.DbException) { return; } catch (InvalidOperationException) { return; } // the Windows index is off
                ui.BeginInvoke((Action)(() => { if (input.Text.Trim() == q && input.IsVisible) addFiles(files); }));
            });
        };
        input.TextChanged += (s, e) => fill();
        input.PreviewKeyDown += (s, e) =>
        {
            if (hits.Count == 0) return;
            if (e.Key == Key.Down || e.Key == Key.Up) { sel = (sel + (e.Key == Key.Down ? 1 : hits.Count - 1)) % hits.Count; paint(); e.Handled = true; }
            if (e.Key == Key.Enter) { var go = hits[sel].Go; Close(); go(); e.Handled = true; }
        };
        var top = new Grid { Height = 60, Margin = new Thickness(20, 0, 20, 0) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) }); top.ColumnDefinitions.Add(new ColumnDefinition());
        var g = Look.Glyph("\uE721", 20); g.Foreground = Look.Dim; g.HorizontalAlignment = HorizontalAlignment.Left;
        Grid.SetColumn(hint, 1); Grid.SetColumn(input, 1); top.Children.Add(g); top.Children.Add(hint); top.Children.Add(input);
        var body = new StackPanel { Width = SearchW }; body.Children.Add(top); body.Children.Add(new ScrollViewer { Content = list, MaxHeight = Math.Min(680, Look.H * .8 - 100), VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false });
        input.Text = start;
        return body;
    }
    public static double SearchW { get { return Math.Min(Look.W - 80, Opt.Num("search width", 680, 480, 1000)); } }
    static string Web { get { string e = Opt.Text("search engine", "google"); return e == "bing" ? "https://www.bing.com/search?q=" : e == "duckduckgo" ? "https://duckduckgo.com/?q=" : e == "ecosia" ? "https://www.ecosia.org/search?q=" : "https://www.google.com/search?q="; } }

    public static void Search()
    {
        if (Toggle("search")) { id = null; return; }
        TextBox t; var body = SearchBody("", false, out t); double x = (Look.W - SearchW) / 2, y = Look.H * .2;
        double h = Math.Min(760, Look.H - y - 30); var panel = Panel(body, 28, Photo(x, y, SearchW, h), n => new Point(x, y)); panel.Children.OfType<Glass>().First().Follow = true;
        Open(panel, x - 16, y - 16, 0, 0, "Search", t);
        Apps.Reload();
    }

    public static FrameworkElement LauncherBody(out TextBox box)
    {
        TextBox input = box = Input(15, "Search apps"); input.Foreground = input.CaretBrush = Brushes.White;
        bool away = false; var menu = Look.Context(); Mouse.AddPreviewMouseDownOutsideCapturedElementHandler(menu, (s, e) => away = e.ChangedButton == MouseButton.Left); // a click beside the menu only closes the menu
        var tiles = Apps.All.Select(a =>
        {
            var pic = Look.Tile(a.Launch, a.Name); pic.Width = pic.Height = 76;
            var label = Look.T(a.Name, 13, Brushes.White); label.HorizontalAlignment = HorizontalAlignment.Center; label.MaxWidth = 130; label.Margin = new Thickness(0, 8, 0, 0);
            var s = new StackPanel(); s.Children.Add(pic); s.Children.Add(label);
            var b = Look.B(s, () => { Close(); a.Start(); }, a.Name); b.Width = 152; b.Margin = new Thickness(8); b.Padding = new Thickness(6, 12, 6, 10); b.HorizontalContentAlignment = HorizontalAlignment.Center; b.ToolTip = a.Name; b.ContextMenu = menu; b.ContextMenuOpening += (o, e) => { menu.Items.Clear(); foreach (var i in AppMenu(a)) menu.Items.Add(Look.Choice(i)); };
            return new { a, b };
        }).ToList();
        var wrap = new WrapPanel { Width = 168 * 7, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var t in tiles) wrap.Children.Add(t.b);
        input.TextChanged += (s, e) => { foreach (var t in tiles) t.b.Visibility = input.Text.Trim() == "" || Apps.Score(t.a.Name, input.Text.Trim()) > 0 ? Visibility.Visible : Visibility.Collapsed; };
        input.KeyDown += (s, e) => { if (e.Key != Key.Enter) return; var f = Apps.Search(Apps.All, input.Text).FirstOrDefault(); if (f != null) { Close(); f.Start(); } };
        var hint = Look.T("Search apps", 15, Look.C("#B0FFFFFF")); hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0); input.TextChanged += (s, e) => hint.Visibility = input.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        var g = Look.Glyph("\uE721", 13); g.Foreground = Brushes.White; g.Margin = new Thickness(0, 0, 8, 0);
        var both = new Grid(); both.Children.Add(hint); both.Children.Add(input); var fg = new DockPanel(); fg.Children.Add(g); fg.Children.Add(both);
        var field = new Border { Width = 300, Height = 36, CornerRadius = new CornerRadius(18), Background = Look.C("#26FFFFFF"), BorderBrush = Look.Rim(.8), BorderThickness = new Thickness(1), Padding = new Thickness(13, 0, 13, 0), Margin = new Thickness(0, 60, 0, 30), Child = fg };
        field.MouseLeftButtonUp += (s, e) => e.Handled = true;
        var root = new Grid { Background = new ImageBrush(Look.SoftImage) }; root.Children.Add(new Border { Background = Look.C("#70101014") });
        var col = new DockPanel(); DockPanel.SetDock(field, Dock.Top); col.Children.Add(field);
        col.Children.Add(new ScrollViewer { Content = wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false }); root.Children.Add(col);
        root.PreviewMouseLeftButtonUp += (s, e) => { if (!away) return; away = false; e.Handled = true; Mouse.Capture(null); };
        root.MouseLeftButtonUp += (s, e) => Close(); // a click between the icons, like on a Mac
        return root;
    }
    static IEnumerable<Item> AppMenu(App a)
    {
        bool kept = Apps.Pin(a) != null; yield return new Item { Text = kept ? "Remove from Dock" : "Keep in Dock", Do = () => Shell.Keep(a, !kept) };
        string place = Remover.Place(a); if (place != "") yield return new Item { Text = "Show in File Explorer", Do = () => { Close(); Remover.Reveal(place); } };
        Action gone = Remover.For(a); if (gone != null) yield return new Item { Text = "Uninstall\u2026", Do = () => { Close(); gone(); } };
    }

    public static void Launcher()
    {
        if (Toggle("launcher")) { id = null; return; }
        TextBox t; var body = LauncherBody(out t); Open(body, 0, 0, Look.W, Look.H, "Launcher", t); Apps.Reload();
    }
}

static class Bar
{
    public static double Height = 28; static bool dot; // dot: notifications came in since the panel was last open
    public static void Measure() { Height = Math.Round(Opt.Num("bar height", 28, 22, 44)); }
    public static bool Dot { set { if (dot == value) return; dot = value; foreach (var d in Dots) d.Visibility = value ? Visibility.Visible : Visibility.Collapsed; } }
    static readonly List<Ellipse> Dots = new List<Ellipse>();
    const string AppleShape = "M12.152 6.896c-.948 0-2.415-1.078-3.96-1.04-2.04.027-3.91 1.183-4.961 3.014-2.117 3.675-.546 9.103 1.519 12.09 1.013 1.454 2.208 3.09 3.792 3.039 1.52-.065 2.09-.987 3.935-.987 1.831 0 2.35.987 3.96.948 1.637-.026 2.676-1.48 3.676-2.948 1.156-1.688 1.636-3.325 1.662-3.415-.039-.013-3.182-1.221-3.22-4.857-.026-3.04 2.48-4.494 2.597-4.559-1.429-2.09-3.623-2.324-4.39-2.376-2-.156-3.675 1.09-4.61 1.09zM15.53 3.83c.843-1.012 1.4-2.427 1.245-3.83-1.207.052-2.662.805-3.532 1.818-.78.896-1.454 2.338-1.273 3.714 1.338.104 2.715-.688 3.559-1.701";

    public static readonly List<TextBlock> Names = new List<TextBlock>(), Clocks = new List<TextBlock>();

    static readonly Dictionary<Rect, DockPanel> Rows = new Dictionary<Rect, DockPanel>();
    // the free part between the menus and the icons; both sides change with the app and the settings. False while there is no bar
    public static bool Free(Rect screen, out double lo, out double hi)
    {
        lo = screen.Left; hi = screen.Right; DockPanel row; if (Shell.HideBar || !Rows.TryGetValue(screen, out row) || row.ActualWidth == 0) return false; var root = (UIElement)row.Parent;
        foreach (FrameworkElement e in row.Children) { if (e.Visibility != Visibility.Visible) continue; if (DockPanel.GetDock(e) == Dock.Left) lo = Math.Max(lo, screen.X + e.TranslatePoint(new Point(e.ActualWidth, 0), root).X); else hi = Math.Min(hi, screen.X + e.TranslatePoint(new Point(), root).X); } return true;
    }
    public static FrameworkElement Build(Rect screen)
    {
        double originX = screen.X; var root = new Grid(); root.Children.Add(Look.Glass(0, Look.Frost(Look.Dark ? .25 : .45), () => Glass.Mode == 2 ? Look.Clear : Look.Soft, s => new Point(0, 0)));
        double k = Height / 28; var row = new DockPanel { LastChildFill = false, Margin = new Thickness(8, 1, 14, 1), LayoutTransform = new ScaleTransform(k, k) }; root.Children.Add(row); Rows[screen] = row;
        root.MouseDown += (s, e) => Pop.Close();
        Func<UIElement, string, Dock, Action<double>, Button> add = (c, name, side, act) =>
        {
            Button b = null;
            b = Look.B(c, () => act(originX + b.TranslatePoint(new Point(0, 0), root).X), name);
            DockPanel.SetDock(b, side); row.Children.Add(b); return b;
        };
        Action<string, string, Func<IEnumerable<Item>>> menu = (text, id, items) => add(Look.T(text, 13), text, Dock.Left, x => Pop.Menu(id + originX, x, Height + 3, false, items()));

        var apple = new System.Windows.Shapes.Path { Data = Geometry.Parse(AppleShape), Fill = Look.Fg, Stretch = Stretch.Uniform, Width = 15, Height = 16 };
        add(apple, "System menu", Dock.Left, x => Pop.Menu("apple" + originX, x, Height + 3, false, Shell.SystemMenu()));
        var app = Look.T("Desktop", 13, null, true); app.MaxWidth = 320; Names.Add(app);
        add(app, "App menu", Dock.Left, x => Pop.Menu("app" + originX, x, Height + 3, false, Shell.AppMenu(screen)));
        if (Opt.Get("bar go", true)) menu("Go", "go", Shell.GoMenu); if (Opt.Get("bar window", true)) menu("Window", "window", () => Shell.WindowMenu(screen)); if (Opt.Get("bar tools", true)) menu("Windows Tools", "tools", Shell.ToolsMenu);

        var clock = Look.T("", 13); Clocks.Add(clock);
        var news = new Ellipse { Width = 6, Height = 6, Fill = Look.Key, Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = dot ? Visibility.Visible : Visibility.Collapsed }; Dots.Add(news);
        var time = new StackPanel { Orientation = Orientation.Horizontal }; time.Children.Add(news); time.Children.Add(clock);
        add(time, "Clock and notifications", Dock.Right, x => Pop.Notices(screen));
        add(Look.Glyph("\uE9E9", 14), "Control Centre", Dock.Right, x => Pop.Show("control" + originX, x - 200, Height + 3, false, Center.Body()));
        if (Opt.Get("bar search", true)) add(Look.Glyph("\uE721", 13), "Search", Dock.Right, x => Pop.Search());
        if (Opt.Get("bar battery", true)) Battery.Face(c => add(c, "Battery", Dock.Right, x => Pop.Show("battery" + originX, x, Height + 3, false, Battery.Panel())));
        // reaches into the corner of the screen, like the one at the end of the Windows taskbar
        var desk = Look.B(new Border { Width = 1, Height = 14, Background = Look.Dim }, () => { Pop.Close(); N.Keys(0x5B, 0x44); }, "Show desktop");
        desk.ToolTip = "Show desktop"; desk.Width = 12; desk.Padding = new Thickness(0); desk.HorizontalAlignment = HorizontalAlignment.Right; desk.HorizontalContentAlignment = HorizontalAlignment.Center; root.Children.Add(desk);
        Tick(null);
        return root;
    }

    public static void Forget() { Names.Clear(); Clocks.Clear(); Dots.Clear(); Rows.Clear(); Battery.Forget(); }
    public static string Format(bool day, bool date, bool full, bool seconds) { return ((day ? "ddd " : "") + (date ? "d MMM " : "")).TrimEnd() + (day || date ? "  " : "") + (full ? "HH:mm" : "h:mm") + (seconds ? ":ss" : "") + (full ? "" : " tt"); }
    // one name per screen, in the order the bars were built
    public static void Tick(List<string> names)
    {
        string now = DateTime.Now.ToString(Format(Opt.Get("bar weekday", true), Opt.Get("bar date", true), Opt.Get("bar 24 hours", true), Opt.Get("bar seconds", false)));
        foreach (var c in Clocks) if (c.Text != now) c.Text = now; Battery.Tick();
        for (int i = 0; names != null && i < Names.Count && i < names.Count; i++) if (Names[i].Text != names[i]) Names[i].Text = names[i];
    }
}
