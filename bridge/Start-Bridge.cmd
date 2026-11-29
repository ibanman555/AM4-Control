@echo off
setlocal
cd /d "%~dp0"
if exist "AM4-Bridge.exe" goto run
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "wm=%SystemRoot%\System32\WinMetadata"
"%fx%\csc.exe" /nologo /target:exe /platform:x64 /out:AM4-Bridge.exe /r:"%fx%\System.Runtime.WindowsRuntime.dll" /r:"%fx%\Facades\System.Runtime.dll" /r:"%wm%\Windows.Foundation.winmd" /r:"%wm%\Windows.Devices.winmd" /r:"%wm%\Windows.Storage.winmd" Program.cs Gain.cs
if errorlevel 1 goto fail
:run
AM4-Bridge.exe %*
if errorlevel 1 goto fail
exit /b 0
:fail
pause
exit /b 1
