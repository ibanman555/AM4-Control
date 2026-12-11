@echo off
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Router-Setup.ps1" -Mode Install
set "rc=%errorlevel%"
echo.
pause
exit /b %rc%
