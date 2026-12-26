@echo off
rem uses the compiler and WPF that ship with Windows, nothing to install
if "%OUT%"=="" set OUT=MacShell.exe
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
"%FW%\csc.exe" /nologo /optimize+ /target:winexe /platform:x64 /lib:"%FW%\WPF","%FW%" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll /r:Microsoft.CSharp.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Runtime.dll /r:System.Runtime.WindowsRuntime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll /r:%WINDIR%\System32\WinMetadata\Windows.Foundation.winmd /r:%WINDIR%\System32\WinMetadata\Windows.Devices.winmd /r:%WINDIR%\System32\WinMetadata\Windows.Networking.winmd /r:%WINDIR%\System32\WinMetadata\Windows.Security.winmd /out:"%~dp0%OUT%" "%~dp0Native.cs" "%~dp0Apps.cs" "%~dp0Glass.cs" "%~dp0Controls.cs" "%~dp0Center.cs" "%~dp0Dock.cs" "%~dp0Lights.cs" "%~dp0Stage.cs" "%~dp0Peek.cs" "%~dp0Ui.cs" "%~dp0Program.cs"
