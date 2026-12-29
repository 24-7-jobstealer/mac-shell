# MacShell

A Mac-style menu bar, dock and search for Windows 11. Real Windows stays underneath, and everything goes back to normal when you quit.

![MacShell: dock, search, Control Centre, widgets, Stage Manager, the full-screen player and the lock screen](docs/showcase.webp)

Made for 64-bit Windows 11. Not tried on Windows 10.

| | |
|---|---|
| ![Search](docs/search.webp) | ![Control Centre](docs/control-centre.webp) |
| Search: apps, settings, files, sums | Control Centre |
| ![Widgets](docs/widgets.webp) | ![Stage Manager](docs/stage-manager.webp) |
| Notifications and widgets | Alt+Tab as Stage Manager |
| ![Player](docs/player.webp) | ![Lock screen](docs/lock-screen.webp) |
| Music and videos on the whole screen, with lyrics | The lock screen, off until you switch it on |

The song, the wallpaper and the notifications in these pictures are made up.

## Start

1. Download `Mac.Shell.zip` from Releases and extract it into a folder that can stay put, like Documents (not Program Files).
2. Open `MacShell.exe`. Windows may warn you, because the app is not signed: **More info**, then **Run anyway**.

The dock starts with the apps pinned to your Windows taskbar.

**Quit** with Ctrl+Alt+Q or the tray icon. If the taskbar is ever missing, open `restore-taskbar.cmd`.

**Update** by quitting it, then copying the new `MacShell.exe` over the old one. Your dock and settings stay.

## Use

| What | How |
|---|---|
| Menu bar and dock | always there. If you turn on hiding: move the mouse to the top or bottom edge. "Let Windows Go Under Dock" keeps the dock floating over full-height windows |
| Menu bar and dock in fullscreen | hold the mouse at the top or bottom edge for a moment and they come over the app, game or video. They go when you move away. Search and the menus open on top as well and leave the game open; only starting an app takes you out of it. Not for games in exclusive fullscreen: pick borderless there |
| Settings | open MacShell from the Start menu or Search, the Apple menu, tray icon, or just open the app again. Sizes, colours, corners and a switch for every feature |
| Search | tap the Windows key. Finds apps, files, Windows settings and the web |
| Icon style | Settings, Appearance: Default, Dark, Clear Light, Clear Dark, Tinted or Liquid Glass |
| Glass | Settings, Appearance: Off (plain panels), Light (simple frosted glass) or Realtime (clear glass that bends what is behind its edge). Two sliders, one for the dock and one for menus, notifications and widgets, go from fully clear to solid, which is easiest to read |
| Quick Look | point at a file or folder in File Explorer and press Space, no need to select it. Arrow keys go on to the next file. Point at a folder in Quick Look to browse what is in it |
| Downloads | off until you switch it on in Settings, Dock. Then it is the arrow icon in the dock. Click a file to open it, drag it out to copy it |
| Hot corners | off until you pick something for a corner in Settings |
| Volume keys | show a Mac-style display |
| Start menu | Ctrl+Esc |
| Switch windows | Alt+Tab, for the monitor you are on. Keep Alt down and press Tab again, or point at a window. The window you are in shrinks into its card and the chosen one grows back out; Settings, Windows turns that off |
| Show desktop | click the far right corner of the menu bar, again to go back |
| Windows taskbar | hold the mouse at the bottom edge for 2.5 seconds |
| Close an app | drag it from the dock onto the bin (nothing is deleted), or right-click it and pick Quit. If it asks to save first, its icon jumps until you look, for up to 10 seconds |
| Dock size and height | Settings, Dock |
| Launcher | first icon in the dock. Right-click an app to keep it in the dock, show it in File Explorer or uninstall it |
| Sort the dock | drag an icon to a new place. Dragging an open app in among the pinned ones keeps it there |
| Open a file in an app | drag it from File Explorer onto the app's dock icon (not for Microsoft Store apps) |
| See or pick a window | rest the mouse on the dock icon of an open app; point at a preview to see that window in place. One dot per open window |
| Notifications and calendar | click the date and time |
| Notification pop-ups | top right, on the main monitor. Click to open, X to clear |
| Control Centre | at the right of the menu bar: Wi-Fi, Bluetooth, sound, brightness, Focus, Night Light and more. Click a button to switch it, or the arrow at its right end for its options |
| Music | plays in any app or browser: Control Centre opens up with the cover, title, artist, a line you can click to jump in the song, and a volume slider for just that app |
| Dynamic Island | shows what is playing, see below |
| Widgets | in the notification centre (click the clock). They have the edge of the screen, the notifications a column of their own beside them. The plus shows what else there is, as it will look, and a click adds it: clock, date, calendar, now playing, weather, world clock, system, storage, note, batteries. Modify lets you drag them around, resize them at the corner and remove them with the red cross. System shows the power the processor and graphics card draw; "≈" means it is estimated. Weather asks open-meteo.com for the city you type, no other widget goes online. Batteries shows your mouse, headset and so on: from [Halo Battery](https://github.com/HeyOkay/HaloBattery) if you have it and switch on its status file (Settings, Advanced), which also knows devices on a USB dongle, otherwise the Bluetooth ones from Windows |
| Battery | in the menu bar on PCs that have one: charge, charging or plugged in, and the time left. Hidden while plugged in and full. Click it for more |
| Two monitors | each has its own menu bar, with the app you last used there. The dock is on the main one |
| Bring a window to this monitor | click it in the Window menu of the bar on that monitor |
| Close a window | the red cross on its preview, in Alt+Tab or above the dock |
| Window buttons | green minimizes, yellow maximizes, red closes |
| Mac-style lock screen | Settings, Experimental, off by default, see below |
| Your picture and name | Settings, Profile: any photo, moved and zoomed in its circle, or your first letter on a colour. The Windows account stays as it is |

## Lock screen

Switch it on under Settings, Experimental: that page has what is new or needs setting up first. Then Lock Screen in the Apple menu, or a hot corner, opens MacShell's own: a glass clock, and widgets you can add, move and resize to anything from 1x1 to 4x4 (Modify, then drag the corner). It slides down over the desktop when you lock and back up when you unlock; that can be switched off. Your picture and name on it are chosen under Settings, Profile, and only MacShell uses them. Nothing happens until you click the password box. Windows checks the password; MacShell does not keep it. "Use the Windows sign-in" is for a PIN, fingerprint or face.

It is a window on top of everything. If another window gets in front, the password is wrong five times or MacShell stops, the real lock of Windows takes over. After start-up you get the one of Windows.

**Show it when Windows starts** is for PCs where Windows signs you in by itself (`netplwiz`). MacShell then starts right at the sign-in, covers the screens and shows its lock screen first. The desktop can still be seen for a moment before that, so use it only where you trust everybody who can turn the PC on.

**Win+L opens it too** is a second switch there. Windows keeps that key for itself, so this turns Windows' own lock off while MacShell runs (`DisableLockWorkstation`, for your user only). Windows asks for administrator permission once. MacShell turns the lock on again when it needs it, when you quit, and when it crashes; after a power cut it stays off until MacShell runs again. Leave this off on a PC other people can get to: the lock of Windows is the stronger one.

## Dynamic Island

A black pill in the middle of the menu bar. It appears when music starts, shows the title of each new song for a moment, and leaves half a minute after the music stops.

- **Point at it** to open it: cover, title, a line to jump in the song, volume of that app, and the buttons.
- **Click the cover** to put the song on the whole screen: clock, date and weather, a big cover, a glass panel with the controls, widgets at the side (the pencil at the top right adds, moves, resizes and removes them; they start as those of your lock screen) and the lyrics, which move along with the song, all in the colours of the cover. Esc or another click on the cover brings you back; so does opening an app on that monitor.
- **Lyrics** come from [lrclib.net](https://lrclib.net), or from [lyrics.ovh](https://github.com/NTag/lyrics.ovh) if the song is not there, as long as the full-screen player is open. They get the title and artist of the song and nothing else; Settings, Extras switches it off. Not every song is there, and some have no timing, those can be scrolled. A music video often starts with something that is not the song: [SponsorBlock](https://sponsor.ajay.app) knows where that ends for many of them (it gets the first four letters of a fingerprint, not the video), as long as the tab of the video is in front in its browser window. Where it does not, click the line you hear and the lyrics follow, next time too.
- **Music videos** play in the full-screen player in place of the cover: Windows mirrors the picture out of the browser window, so nothing is loaded twice and it stays in time. The background follows its colours. The tab has to be in front in its window, which may be covered but not minimised. Chrome, Edge and other browsers built on Chromium.
- **YouTube covers** are loaded from YouTube itself in the full-screen player, as browsers only hand on a tiny copy. Settings, Extras switches off both, videos and these covers.
- **Drag it** anywhere, also to another monitor.
- **Drag it to an edge** of the screen, or in the menu bar up to the menus, the icons or the very top, and it turns into a small arrow. Click the arrow to get it back.
- **Drop it on the red glass** at the bottom to close it. It shows while you drag, over fullscreen apps too; a dock that stays turns into it. Closing pauses the music; press play and the island is back.

It hides while something is fullscreen on that monitor, unless you switch on "Dynamic Island over fullscreen apps". That switch is in Settings, Experimental, its main one in Settings, Extras.

## Good to know

Settings has everything. The tray icon also has a switch for each of these: hiding the dock or menu bar, letting windows go under the dock, window buttons, Alt+Tab, notification pop-ups, the Windows key, dark icons, starting with Windows.

To catch Alt+Tab and the Windows key, the app has to see key presses. It saves and sends none of them. If a game's anti-cheat complains, turn off both switches and restart the app. Admin windows keep the normal Windows buttons and Alt+Tab.

## Build

Run `build.cmd`. It uses the C# compiler that comes with Windows, so there is nothing to install. The `MacShell.exe` that was there moves to `OLD versions`, with its date in the name and an ending Windows does not open, so the one in the folder is always the newest. `MacShell.exe --selftest` runs the self-check.

Covers from browsers are only 150 x 150 pixels. Where they are shown large, MacShell makes them sharper with a small neural network that runs on the PC: [Anime4K](https://github.com/bloc97/Anime4K) by bloc97 (MIT licence).

The liquid glass was made after studying [PrismGlass by DENZ Automation](https://github.com/buboware/cross-platform-liquid-glass-ui). Not connected to or endorsed by Apple.
