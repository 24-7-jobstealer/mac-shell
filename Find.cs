using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

class Setting { public string Name = "", Words = "", Open = "", Glyph = ""; public bool Page; }

// Windows' own settings in the search: every page and switch of the Settings app, with the search words Windows keeps for them, and the tasks of the Control Panel.
static class WinSettings
{
    public static volatile List<Setting> All = new List<Setting>();
    const string Tasks = "shell:::{ED7BA470-8E54-465E-825C-99712043E01C}";
    static readonly string Cache = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "search-settings.txt");
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string s, StringBuilder o, int n, IntPtr none);

    // the Settings app calls its pages one thing and their links another
    const string Links = "About=about AccountsEmailApp=emailandaccounts AccountsPicture=yourinfo AccountsSync=backup AccountsUsers=otherusers Activate=activation AdvancedApps=advanced-apps AdvancedSystemSettings=developers AppBrowserProtection=windowsdefender AppsDefaults=defaultapps AppsForWebsites=appsforwebsites AppsNotifications=notifications Audio=sound Background=personalization-background Background2=personalization-background Clipboard=clipboard Colors=colors Colors2=colors DeviceEncryption=deviceencryption DeviceEncryption2=deviceencryption Devices=devices DevicesCameras=camera DevicesKeyboard=devices-keyboard DevicesMobileDevices=mobile-devices DevicesPen=pen DevicesPrinters=printers DevicesTouch=devices-touch DevicesTouchpad=devices-touchpad EaseOfAccessAudio=easeofaccess-audio EaseOfAccessClosedCaptioning=easeofaccess-closedcaptioning EaseOfAccessColorFilter=easeofaccess-colorfilter EaseOfAccessEyeGaze=easeofaccess-eyecontrol EaseOfAccessHearingAids=easeofaccess-hearingaids EaseOfAccessHighContrast=easeofaccess-highcontrast EaseOfAccessKeyboard=easeofaccess-keyboard EaseOfAccessMagnifier=easeofaccess-magnifier EaseOfAccessMouse=easeofaccess-mouse EaseOfAccessMousePointer=easeofaccess-mousepointer EaseOfAccessNarrator=easeofaccess-narrator EaseOfAccessSpeechRecognition=easeofaccess-speechrecognition EaseOfAccessTextCursor=easeofaccess-cursor EaseOfAccessTextSize=easeofaccess-display EaseOfAccessVisualEffects=easeofaccess-visualeffects FindMyDevice=findmydevice Flights=windowsinsider Focus=focus Fonts=fonts GameBar=gaming-gamebar GameDVR=gaming-gamedvr GameMode=gaming-gamemode InstalledApps=appsfeatures LockScreen=lockscreen Maps=maps MultiTasking=multitasking NetworkAirplaneMode=network-airplanemode NetworkDialup=network-dialup NetworkDirectAccess=network-directaccess NetworkEthernet=network-ethernet NetworkManageAdapterOptions=network-advancedsettings NetworkMobileBroadband=network-cellular NetworkMobileHotspot=network-mobilehotspot NetworkProxy=network-proxy NetworkVPN=network-vpn NetworkWiFi=network-wifi OptionalFeatures=optionalfeatures OtherUsers=otherusers PasskeysManagement=savedpasskeys PCSystemAutoPlay=autoplay PCSystemBluetooth=bluetooth PCSystemDevices=connecteddevices PCSystemDisplay=display PCSystemDisplayRemote=project PersonalizationTextInput=personalization-textinput PowerAndBattery=powersleep PrivacyAccountInfo=privacy-accountinfo PrivacyActivityHistory=privacy-activityhistory PrivacyAppDiagnostics=privacy-appdiagnostics PrivacyAppRequestedDownloads=privacy-automaticfiledownloads PrivacyBackgroundApps=privacy-backgroundapps PrivacyBroadFileSystemAccess=privacy-broadfilesystemaccess PrivacyCalendar=privacy-calendar PrivacyCallHistory=privacy-callhistory PrivacyContacts=privacy-contacts PrivacyCustomPeripherals=privacy-customdevices PrivacyDocuments=privacy-documents PrivacyDownloadsFolder=privacy-downloadsfolder PrivacyEmail=privacy-email PrivacyGaze=privacy-eyetracker PrivacyGeneral=privacy-general PrivacyGraphicsCaptureProgrammatic=privacy-graphicscaptureprogrammatic PrivacyGraphicsCaptureWithoutBorder=privacy-graphicscapturewithoutborder PrivacyLocation=privacy-location PrivacyMessaging=privacy-messaging PrivacyMicrophone=privacy-microphone PrivacyMotionData=privacy-motion PrivacyMusicLibrary=privacy-musiclibrary PrivacyNotifications=privacy-notifications PrivacyPersonalization=privacy-speechtyping PrivacyPhoneCall=privacy-phonecalls PrivacyPictures=privacy-pictures PrivacyRadios=privacy-radios PrivacySIUFSettings=privacy-feedback PrivacySpeech=privacy-speech PrivacyTasks=privacy-tasks PrivacyVideos=privacy-videos PrivacyVoiceActivation=privacy-voiceactivation PrivacyWebcam=privacy-webcam RadialController=wheel RemoteDesktop=remotedesktop RestoreMusUpdate=windowsupdate RestoreOneBackup=backup RestoreRestore=recovery SearchIndex=cortana-windowssearch SearchPermissionsAndHistory=search-permissions RationalizedSearchSettings=search-permissions SecurityDeviceProtection=windowsdefender SecurityVirusThreat=windowsdefender SharedExperiences=crossdevice SignInOptions=signinoptions Speech=speech Start=personalization-start Start2=personalization-start Startup=startupapps StorageSenseStorageOverview=storagesense Taskbar=taskbar Themes=themes TimeRegionDateTime=dateandtime TimeRegionKeyboard=keyboard TimeRegionLanguage=regionlanguage TimeRegionSpelling=typing Troubleshoot=troubleshoot Usb=usb UserIntent=deviceusage Video=videoplayback WindowsDefender=windowsdefender WorkAccess=workplace YourFamilyGroup=family-group SystemComponents=systemcomponents AIComponents=aicomponents AppActions=appactions PersonalizeCopilot=personalization-copilot PrivacySystemAIModels=privacy-systemaimodels GamingPosture=gaming-fullscreen PrivacyHumanPresence=privacy-presencesensing Resume=system-resume EaseOfAccessReadingAssist=easeofaccess-readingassist EaseOfAccessScreenTint=easeofaccess-screentint PrivacyPasskeys=privacy-passkeys PrivacyForegroundTextAccess=privacy-foregroundtextaccess DevicesDL=devices";
    static readonly Dictionary<string, string> links = Links.Split(' ').Select(x => x.Split('=')).ToDictionary(x => "SettingsPage" + x[0], x => x[1]);

    // reading all the names takes seconds, so it happens once in the background and is kept until Windows changes its list or its language
    public static void Load()
    {
        var t = new Thread(() =>
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"ImmersiveControlPanel\Settings");
                var file = Directory.Exists(dir) ? new DirectoryInfo(dir).GetFiles("AllSystemSettings*.xml").OrderByDescending(f => f.Length).FirstOrDefault() : null;
                string stamp = "2|" + (file == null ? "" : file.Name + file.Length + file.LastWriteTimeUtc.Ticks) + "|" + System.Globalization.CultureInfo.InstalledUICulture.Name + "|" + System.Globalization.CultureInfo.CurrentUICulture.Name;
                if (File.Exists(Cache)) { var old = File.ReadAllLines(Cache); if (old.Length > 1 && old[0] == stamp) { All = old.Skip(1).Select(Parse).Where(x => x != null).ToList(); return; } }
                var l = Read(file); if (l.Count == 0) return;
                All = l; File.WriteAllLines(Cache, new[] { stamp }.Concat(l.Select(x => string.Join("\t", x.Name, x.Words, x.Open, x.Glyph, x.Page ? "1" : ""))));
            }
            catch (Exception e) { Shell.Log(e); }
        }) { IsBackground = true, Priority = ThreadPriority.Lowest };
        t.SetApartmentState(ApartmentState.STA); t.Start();
    }
    static Setting Parse(string s) { var p = s.Split('\t'); return p.Length < 5 ? null : new Setting { Name = p[0], Words = p[1], Open = p[2], Glyph = p[3], Page = p[4] == "1" }; }

    static List<Setting> Read(FileInfo file)
    {
        var l = new Dictionary<string, Setting>(StringComparer.CurrentCultureIgnoreCase); bool battery = System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus != System.Windows.Forms.BatteryChargeStatus.NoSystemBattery;
        Func<string, string> plain = s => Regex.Replace(s, @"[\t\r\n]+", " ").Trim();
        Action<Setting> add = x => { Setting old; if (l.TryGetValue(x.Name, out old)) { old.Words += ";" + x.Words; old.Page |= x.Page; } else l[x.Name] = x; };
        if (file != null)
        {
            var x = new XmlDocument(); x.Load(file.FullName);
            foreach (XmlElement e in x.SelectNodes("//SearchableContent"))
            {
                var path = e.SelectNodes(".//Path").Cast<XmlElement>().FirstOrDefault(p => { var n = p.SelectSingleNode("Node[@Type='Page']") ?? p.SelectSingleNode("PageID"); return n != null && links.ContainsKey(n.InnerText); }); if (path == null) continue;
                string id = e["Filename"] == null ? "" : e["Filename"].InnerText; if (!battery && Regex.IsMatch(id, "Battery(?!AndPower)|Lid|OnDC|_DC", RegexOptions.None) && !id.Contains("PowerAndBattery")) continue; // a desktop PC has neither
                string name = Text(e, "Description"), words = Text(e, "HighKeywords") + ";" + Text(e, "Keywords"); if (name == "") continue;
                add(new Setting { Name = plain(name), Words = plain(words), Open = "ms-settings:" + links[(path.SelectSingleNode("Node[@Type='Page']") ?? path.SelectSingleNode("PageID")).InnerText], Glyph = Glyph(e), Page = path.SelectSingleNode("Node[@Type='Setting']|SettingID") == null && path.SelectNodes("Node[@Type='Group']").Count <= 1 });
            }
        }
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic all = shell.NameSpace(Tasks);
        if (all != null) foreach (dynamic it in all.Items()) { string name = it.Name; if (l.ContainsKey(name)) continue; var words = it.ExtendedProperty("System.Keywords") as string[]; add(new Setting { Name = plain(name), Words = words == null ? "" : plain(string.Join(";", words)), Open = "task:" + name, Glyph = "\uE713" }); }
        return l.Values.ToList();
    }
    static string Glyph(XmlElement e) { var g = e.SelectSingleNode("ApplicationInformation/Glyph"); return g == null || g.InnerText.Trim().Length != 1 ? "\uE713" : g.InnerText.Trim(); }
    static string Text(XmlElement e, string what)
    {
        var n = e.SelectSingleNode("SettingInformation/" + what); if (n == null || n.InnerText == "") return ""; var s = new StringBuilder(4000);
        return SHLoadIndirectString(n.InnerText, s, 4000, IntPtr.Zero) == 0 ? s.ToString() : "";
    }

    public static void Start(Setting s)
    {
        if (!s.Open.StartsWith("task:")) { Shell.Run(s.Open); return; }
        Apps.Background(() => { dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); foreach (dynamic it in shell.NameSpace(Tasks).Items()) if ("task:" + it.Name == s.Open) { it.InvokeVerb(); return; } });
    }

    // how well a name and its search words fit what was typed: every typed word has to begin one of them. 0: not at all
    public static int Score(string name, string words, string q)
    {
        var typed = Words(q); if (typed.Length == 0) return 0; var inName = Words(name); var inWords = Words(words); int s = 0;
        foreach (string t in typed) { int one = inName.Any(w => w.Equals(t, StringComparison.CurrentCultureIgnoreCase)) ? 12 : inName.Any(w => w.StartsWith(t, StringComparison.CurrentCultureIgnoreCase)) ? 9 : inWords.Any(w => w.StartsWith(t, StringComparison.CurrentCultureIgnoreCase)) ? 4 : 0; if (one == 0) return 0; s += one; }
        if (inName.Length > 0 && inName[0].StartsWith(typed[0], StringComparison.CurrentCultureIgnoreCase)) s += 3;
        return s;
    }
    static readonly char[] gaps = " ,;.:()/&-\u2013\u2019'\"".ToCharArray(); static string[] Words(string s) { return s.Split(gaps, StringSplitOptions.RemoveEmptyEntries); }
    public static List<Setting> Search(IEnumerable<Setting> all, string q)
    {
        var l = Rank(all, q); if (l.Count > 0) return l;
        var typed = Words(q).Where(w => w.Length > 3).ToList(); if (Words(q).Length < 2) return l; // "sleep timer": no setting has both words, so take the ones that fit most of it
        var best = typed.SelectMany(w => Rank(all, w).Select((x, i) => new { x, i })).GroupBy(x => x.x).OrderByDescending(g => g.Count()).ThenBy(g => g.Min(y => y.i)).Select(g => g.Key).ToList();
        return best;
    }
    static List<Setting> Rank(IEnumerable<Setting> all, string q) { return all.Select(x => new { x, s = Score(x.Name, x.Words, q) }).Where(x => x.s > 0).OrderByDescending(x => x.s + (x.x.Page ? 8 : 0) - (x.x.Open.StartsWith("task:") ? 2 : 0)).ThenBy(x => x.x.Name.Length).Select(x => x.x).ToList(); }
}
