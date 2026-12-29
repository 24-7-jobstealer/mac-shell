@echo off
rem puts the MacShell.exe that is here now into "OLD versions", so this folder only ever has the newest one. build.cmd calls it.
rem the names end in .old: Windows does not start those, so nobody opens one by accident
if not exist "%~dp0MacShell.exe" exit /b 0
set "HERE=%~dp0"
powershell -NoProfile -Command "$d=$env:HERE.TrimEnd('\'); $e=Get-Item -LiteralPath \"$d\MacShell.exe\"; $o=\"$d\OLD versions\"; [void](New-Item -ItemType Directory -Force $o); $n='OLD MacShell '+$e.LastWriteTime.ToString('yyyy-MM-dd HH.mm.ss')+'.exe.old'; Move-Item -LiteralPath $e.FullName \"$o\$n\" -Force -ErrorAction Stop; if(-not (Test-Path \"$o\READ ME.txt\")){ Set-Content \"$o\READ ME.txt\" 'These are OLD versions of MacShell, with the date and time each was made. The newest one is MacShell.exe in the folder above.','To go back to one: quit MacShell, copy the file into the folder above and rename it to MacShell.exe.' }"
exit /b %ERRORLEVEL%
