@echo off
cd /d "%~dp0"
AM4-Bridge.exe --code2
if errorlevel 1 pause
