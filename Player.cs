using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

// What is playing, in whichever app, for Control Centre and the widget: the parts of a player, which each of them lays out its own way.
class Player
{
    class Track { public string Title = "", By = "", Cover; public Brush Art; public bool Playing, Next, Back, Seek, Muted; public double At, Length, Volume = -1; } // Volume: of the app, -1 when it has none // seconds

    static GlobalSystemMediaTransportControlsSessionManager media; static string last = ""; static AppSound sound; static string soundOf; static int soundAge;
    // the one that plays; else the one shown before, so pausing does not jump to another app; else the one the media keys go to
    async Task<Session> Find()
    {
        if (media == null) media = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); var all = media.GetSessions().ToList();
        if (past.Count > 0) lock (past) { past.IntersectWith(all.Where(Plays).Select(x => x.SourceAppUserModelId)); all.RemoveAll(x => past.Contains(x.SourceAppUserModelId)); if (all.Count == 0) return null; }
        var s = all.FirstOrDefault(x => x.SourceAppUserModelId == last && Plays(x)) ?? all.FirstOrDefault(Plays) ?? all.FirstOrDefault(x => x.SourceAppUserModelId == last) ?? (past.Count > 0 ? all[0] : media.GetCurrentSession()); if (s != null) last = s.SourceAppUserModelId; return s;
    }
    static bool Plays(Session x) { var i = x.GetPlaybackInfo(); return i != null && i.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
    readonly HashSet<string> past = new HashSet<string>(); // apps that played when this was closed: they count again once they have been quiet
    // pauses what is shown, and from then on only sees what starts after that
    public async Task Close() { try { await Task.Run(async () => { var s = await Find(); if (s == null) return; lock (past) past.UnionWith(media.GetSessions().Where(Plays).Select(x => x.SourceAppUserModelId)); if (Plays(s)) await s.TryPauseAsync(); }); await Task.Delay(300); } catch (Exception e) { media = null; Shell.Log(e); } }
    // apps only say now and then where they are, so what has gone by since is added
    public static double Where(double at, double ago, double rate, bool playing, double length) { return Math.Max(0, Math.Min(length, playing && ago > 0 ? at + ago * rate : at)); }
    public static string Time(double s) { var t = TimeSpan.FromSeconds(Math.Floor(Math.Max(0, s))); return t.TotalHours >= 1 ? (int)t.TotalHours + t.ToString(@"\:mm\:ss") : t.ToString(@"m\:ss"); }
    async Task<Track> Now(string known)
    {
        var s = await Find(); if (s == null) return null; var p = await s.TryGetMediaPropertiesAsync(); var i = s.GetPlaybackInfo(); var l = s.GetTimelineProperties(); if (p == null || i == null || string.IsNullOrEmpty(p.Title)) return null;
        var t = new Track { Title = p.Title, By = p.Artist ?? "", Playing = i.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing, Next = i.Controls.IsNextEnabled, Back = i.Controls.IsPreviousEnabled, Seek = i.Controls.IsPlaybackPositionEnabled }; t.Cover = t.Title + "\n" + t.By;
        if (l != null) { t.Length = (l.EndTime - l.StartTime).TotalSeconds; t.At = Where((l.Position - l.StartTime).TotalSeconds, (DateTimeOffset.Now - l.LastUpdatedTime).TotalSeconds, i.PlaybackRate ?? 1, t.Playing, t.Length); }
        if (t.Cover != known && p.Thumbnail != null) { var f = await p.Thumbnail.OpenReadAsync(); if (f.Size > 0 && f.Size < 20000000) { var r = new Windows.Storage.Streams.DataReader(f.GetInputStreamAt(0)); await r.LoadAsync((uint)f.Size); var d = new byte[r.UnconsumedBufferLength]; r.ReadBytes(d); t.Art = Picture(d); } } // from its start: someone else may have read it already
        if (sound == null || soundOf != s.SourceAppUserModelId || ++soundAge > 8) { soundOf = s.SourceAppUserModelId; soundAge = 0; sound = AppSound.Of(soundOf); } var v = sound; if (v != null) { t.Volume = v.Volume; t.Muted = v.Muted; if (t.Volume < 0) sound = null; } // looked up anew now and then: apps open and close theirs
        return t;
    }
    // how loud the music is this very moment, 0 to 1. In the background
    public static float Peak() { var s = sound; return s == null ? 0 : s.Peak; }
    // in the background, so nothing on the screen waits for it
    static Brush Picture(byte[] art)
    {
        try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelHeight = 160; b.StreamSource = new MemoryStream(art); b.EndInit(); b.Freeze(); var p = new ImageBrush(b) { Stretch = Stretch.UniformToFill }; p.Freeze(); return p; } catch (NotSupportedException) { } catch (IOException) { } catch (FileFormatException) { }
        return null;
    }

    public readonly Border Pic; public readonly StackPanel Text = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; public readonly Button Back, Play, Next; public readonly StackPanel Bar = new StackPanel(); public readonly DockPanel Loud = new DockPanel { Visibility = Visibility.Collapsed };
    public bool Playing { get { return playing; } } public Brush Art { get; private set; } public string Song { get { return on ? title.Text + "\n" + by.Text : ""; } }
    public Action<bool> Changed; // told after every look whether something is there to show
    readonly TextBlock face, sign, title, by, gone, left, horn; readonly Slider line, level; readonly Brush fg, dim, chip, hover; string drawn; bool busy, on, playing, setting, muted; double at, length; DateTime read, quiet;

    // looks for as long as `host` is on the screen, or always. black: for a black background, whatever the theme
    public Player(FrameworkElement host, double size, bool black = false, bool always = false)
    {
        fg = black ? Brushes.White : Look.Fg; dim = black ? Look.C("#B0FFFFFF") : Look.Dim; chip = black ? Look.C("#30FFFFFF") : Look.Chip; hover = black ? Look.C("#2EFFFFFF") : Look.Hover;
        sign = Look.Glyph("\uE8D6", 22); sign.Foreground = dim; Pic = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(10), Background = chip, Child = sign };
        title = Look.T("Nothing is playing", 13, fg, true); by = Look.T("", 12, dim); by.Margin = new Thickness(0, 2, 0, 0); Text.Children.Add(title); Text.Children.Add(by);
        Back = Key("\uE892", 14, "Previous track", 0xB1, async s => await s.TrySkipPreviousAsync()); Play = Key("\uE768", 20, "Play or pause", 0xB3, async s => await s.TryTogglePlayPauseAsync()); face = (TextBlock)Play.Content; Next = Key("\uE893", 14, "Next track", 0xB0, async s => await s.TrySkipNextAsync());
        foreach (var b in new[] { Back, Play, Next }) b.Foreground = fg;
        line = Line("Position in the song", () => Times(line.Value * length), Jump); Bar.Children.Add(line); gone = Look.T("", 10.5, dim); left = Look.T("", 10.5, dim); left.HorizontalAlignment = HorizontalAlignment.Right; var g = new Grid(); g.Children.Add(gone); g.Children.Add(left); Bar.Children.Add(g);
        horn = Look.Glyph("\uE995", 13); horn.Foreground = fg; horn.Width = 18; var mute = Look.B(new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(6), Padding = new Thickness(3, 2, 3, 2), Child = horn }, () => { muted = !muted; bool m = muted; Horn(); quietly = DateTime.UtcNow.AddSeconds(1); Louder(x => x.Muted = m); }, "Mute this app"); mute.Template = Lights.Bare; Center.Light(mute, at => ((Border)mute.Content).Background = at ? hover : Brushes.Transparent); mute.ToolTip = "Volume of this app only";
        level = Line("Volume of this app", () => { double to = level.Value; muted = false; Horn(); quietly = DateTime.UtcNow.AddSeconds(1); Louder(x => { x.Volume = (float)to; x.Muted = false; }); }, () => { }); level.Width = 62; level.Margin = new Thickness(5, 0, 0, 0); Loud.Children.Add(mute); Loud.Children.Add(level);
        Widgets.Every(host, 1, () => { if (host.IsVisible || always) Refresh(); }); Widgets.Every(host, .25, Step);
    }
    DateTime quietly; // what the app says about its volume is old for a moment after it was changed here
    // a line that can be pressed or dragged anywhere. live: with every move, done: once it is let go
    Slider Line(string name, Action live, Action done)
    {
        var l = new Slider { Style = Look.LineStyle, Maximum = 1, LargeChange = .1, SmallChange = .02, Foreground = fg }; AutomationProperties.SetName(l, name); Action follow = () => l.Value = Math.Max(0, Math.Min(1, Mouse.GetPosition(l).X / Math.Max(1, l.ActualWidth)));
        l.PreviewMouseLeftButtonDown += (s, e) => { e.Handled = true; if (l.IsEnabled && l.CaptureMouse()) follow(); }; l.PreviewMouseMove += (s, e) => { if (l.IsMouseCaptured) follow(); }; l.PreviewMouseLeftButtonUp += (s, e) => l.ReleaseMouseCapture(); l.LostMouseCapture += (s, e) => done();
        l.ValueChanged += (s, e) => { if (setting) return; live(); if (!l.IsMouseCaptured) done(); }; return l;
    }
    void Horn() { double v = level.Value; horn.Text = muted || v < .005 ? "\uE74F" : v < .34 ? "\uE993" : v < .67 ? "\uE994" : "\uE995"; level.Opacity = muted ? .4 : 1; }
    static bool changing; static Action<AppSound> next; static readonly object one = new object();
    // dragging asks many times a second: only the newest wish counts
    static void Louder(Action<AppSound> what) { lock (one) { next = what; if (changing) return; changing = true; } Task.Run(() => { while (true) { Action<AppSound> a; lock (one) { a = next; next = null; if (a == null) { changing = false; return; } } try { var s = sound; if (s != null) a(s); } catch (Exception e) { Shell.Log(e); } } }); }

    // cover, title, volume, artist and the line, as Control Centre and the island show them
    public StackPanel Whole()
    {
        Text.Children.Remove(title); var first = new DockPanel(); Loud.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(Loud, Dock.Right); first.Children.Add(Loud); first.Children.Add(title); Text.Children.Insert(0, first);
        var top = new DockPanel(); Pic.Margin = new Thickness(0, 0, 12, 0); top.Children.Add(Pic); top.Children.Add(Text); Bar.Margin = new Thickness(0, 7, 0, 0); var s = new StackPanel(); s.Children.Add(top); s.Children.Add(Bar); return s;
    }
    public StackPanel Keys()
    {
        var keys = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var x in new[] { Back, Play, Next }) { var b = x; var g = (UIElement)b.Content; b.Content = null; var spot = new Border { Width = 54, Height = 30, CornerRadius = new CornerRadius(12), Margin = new Thickness(1, 2, 1, 2), Background = Brushes.Transparent, Child = g }; b.Content = spot; b.Template = Lights.Bare; Center.Light(b, at => spot.Background = at ? hover : Brushes.Transparent); keys.Children.Add(b); }
        return keys;
    }
    // while nothing is known the media keys do it: some players only listen to those
    Button Key(string glyph, double size, string name, byte key, Func<Session, Task> act) { return Look.B(Look.Glyph(glyph, size), () => { if (on) Tell(act); else N.Keys(key); }, name); }
    async void Tell(Func<Session, Task> act) { try { await Task.Run(async () => { var s = await Find(); if (s != null) await act(s); }); await Task.Delay(150); Refresh(); } catch (Exception e) { media = null; Shell.Log(e); } }
    void Jump() { double to = line.Value * length; at = to; read = DateTime.UtcNow; quiet = read.AddSeconds(1.5); Tell(async s => await s.TryChangePlaybackPositionAsync((long)((s.GetTimelineProperties().StartTime.TotalSeconds + to) * 1e7))); } // quiet: the app needs a moment to say where it is now
    void Times(double s) { gone.Text = Time(s); left.Text = "\u2212" + Time(length - Math.Floor(s)); }
    void Step() { if (!on || line.IsMouseCaptured || length <= 0) return; double now = Where(at, (DateTime.UtcNow - read).TotalSeconds, 1, playing, length); setting = true; line.Value = now / length; setting = false; Times(now); }

    async void Refresh()
    {
        if (busy) return; busy = true;
        try
        {
            string had = drawn; var t = await Task.Run(() => Now(had)); on = t != null; title.Text = on ? t.Title : "Nothing is playing"; by.Text = on ? t.By : ""; by.Visibility = by.Text == "" ? Visibility.Collapsed : Visibility.Visible; title.ToolTip = on ? t.Title : null;
            foreach (var x in new[] { new { b = Back, can = !on || t.Back }, new { b = Next, can = !on || t.Next } }) { x.b.IsEnabled = x.can; x.b.Opacity = x.can ? 1 : .35; }
            playing = on && t.Playing; face.Text = playing ? "\uE769" : "\uE768"; AutomationProperties.SetName(Play, !on ? "Play or pause" : playing ? "Pause" : "Play");
            if (!on) { drawn = null; Art = null; Pic.Background = chip; sign.Visibility = Visibility.Visible; }
            else
            {
                length = t.Length; if (DateTime.UtcNow > quiet) { at = t.At; read = DateTime.UtcNow; } line.IsEnabled = t.Seek; Bar.Visibility = length > 0 ? Visibility.Visible : Visibility.Collapsed; Step(); // a live stream has no length
                if (t.Cover != drawn) { var art = t.Art; if (art != null) drawn = t.Cover; Art = art; Pic.Background = art ?? chip; sign.Visibility = art == null ? Visibility.Visible : Visibility.Collapsed; } // the cover often comes a moment after the title, so without one it asks again
            }
            Loud.Visibility = on && t.Volume >= 0 ? Visibility.Visible : Visibility.Collapsed; if (on && t.Volume >= 0 && !level.IsMouseCaptured && DateTime.UtcNow > quietly) { setting = true; level.Value = t.Volume; setting = false; muted = t.Muted; Horn(); }
            if (Changed != null) Changed(on);
        }
        catch (Exception e) { media = null; Shell.Log(e); }
        finally { busy = false; }
    }
}
