@echo off
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "%~dp0Diagnostics.ps1" -Mode Collect
if errorlevel 1 (pause & exit /b 1)
pause
