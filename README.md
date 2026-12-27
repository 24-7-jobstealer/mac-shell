# MacShell

A Mac-style menu bar, dock and search for Windows 11. Real Windows stays underneath, and everything goes back to normal when you quit.

Made for 64-bit Windows 11. Not tried on Windows 10.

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
| Settings | open MacShell from the Start menu or Search, the Apple menu, tray icon, or just open the app again. Sizes, colours, corners and a switch for every feature |
| Search | tap the Windows key. Finds apps, files, Windows settings and the web |
| Icon style | Settings, Appearance: Default, Dark, Clear Light, Clear Dark, Tinted or Liquid Glass |
| Glass | Settings, Appearance: Off (plain panels), Light (simple frosted glass) or Realtime (clear glass that bends what is behind its edge) |
| Quick Look | point at a file or folder in File Explorer and press Space, no need to select it. Arrow keys go on to the next file. Point at a folder in Quick Look to browse what is in it |
| Downloads | off until you switch it on in Settings, Dock. Then it is the arrow icon in the dock. Click a file to open it, drag it out to copy it |
| Hot corners | off until you pick something for a corner in Settings |
| Volume keys | show a Mac-style display |
| Start menu | Ctrl+Esc |
| Switch windows | Alt+Tab, for the monitor you are on. Keep Alt down and press Tab again, or point at a window |
| Show desktop | click the far right corner of the menu bar, again to go back |
| Windows taskbar | hold the mouse at the bottom edge for 2.5 seconds |
| Close an app | drag it from the dock onto the bin (nothing is deleted), or right-click it and pick Quit. If it asks to save first, its icon jumps until you look, for up to 10 seconds |
| Dock size and height | Settings, Dock |
| Sort the dock | drag an icon to a new place. Dragging an open app in among the pinned ones keeps it there |
| Open a file in an app | drag it from File Explorer onto the app's dock icon (not for Microsoft Store apps) |
| See or pick a window | rest the mouse on the dock icon of an open app; point at a preview to see that window in place. One dot per open window |
| Notifications and calendar | click the date and time |
| Notification pop-ups | top right, on the main monitor. Click to open, X to clear |
| Wi-Fi, Bluetooth, sound | Control Centre, at the right of the menu bar |
| Two monitors | each has its own menu bar, with the app you last used there. The dock is on the main one |
| Bring a window to this monitor | click it in the Window menu of the bar on that monitor |
| Close a window | the red cross on its preview, in Alt+Tab or above the dock |
| Window buttons | green minimizes, yellow maximizes, red closes |

Settings has everything. The Apple menu and the tray icon also have a switch for each of these: hiding the dock or menu bar, letting windows go under the dock, window buttons, Alt+Tab, notification pop-ups, the Windows key, dark icons, starting with Windows.

To catch Alt+Tab and the Windows key, the app has to see key presses. It saves and sends none of them. If a game's anti-cheat complains, turn off both switches and restart the app. Admin windows keep the normal Windows buttons and Alt+Tab.

## Build

Run `build.cmd`. It uses the C# compiler that comes with Windows, so there is nothing to install. `MacShell.exe --selftest` runs the self-check.

The liquid glass was made after studying [PrismGlass by DENZ Automation](https://github.com/buboware/cross-platform-liquid-glass-ui). Not connected to or endorsed by Apple.
