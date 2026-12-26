# Mac Shell

A Mac-style menu bar, dock and search for Windows 11. Real Windows stays underneath, and everything goes back to normal when you quit.

Made for 64-bit Windows 11. Not tried on Windows 10.

## Start

1. Download `Mac.Shell.zip` from Releases and extract it into a folder that can stay put, like Documents (not Program Files).
2. Open `MacShell.exe`. Windows may warn you, because the app is not signed: **More info**, then **Run anyway**.

The dock starts with the apps pinned to your Windows taskbar.

**Quit** with Ctrl+Alt+Q or the tray icon. If the taskbar is ever missing, open `restore-taskbar.cmd`.

## Use

| What | How |
|---|---|
| Menu bar | hold the mouse at the top edge for 1 second |
| Search | tap the Windows key |
| Start menu | Ctrl+Esc |
| Switch windows | Alt+Tab, for the monitor you are on |
| Show desktop | click the far right corner of the menu bar, again to go back |
| Windows taskbar | hold the mouse at the bottom edge for 2.5 seconds |
| Close an app | drag it from the dock onto the bin (nothing is deleted) |
| Open a file in an app | drag it from File Explorer onto the app's dock icon (not for Microsoft Store apps) |
| Pick one of several windows | rest the mouse on its dock icon; point at a preview to see that window in place. One dot per open window |
| Close a window | the red cross on its preview, in Alt+Tab or above the dock |
| Window buttons | green minimizes, yellow maximizes, red closes |

The Apple menu and the tray icon have a switch for each of these: hiding the dock or menu bar, window buttons, Alt+Tab, the Windows key, dark icons, starting with Windows.

To catch Alt+Tab and the Windows key, the app has to see key presses. It saves and sends none of them. If a game's anti-cheat complains, turn off both switches and restart the app. Admin windows keep the normal Windows buttons and Alt+Tab.

## Build

Run `build.cmd`. It uses the C# compiler that comes with Windows, so there is nothing to install. `MacShell.exe --selftest` runs the self-check.

Not connected to or endorsed by Apple.
