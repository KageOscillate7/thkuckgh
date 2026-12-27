@echo off
setlocal
title WinTune

rem The toolkit needs administrator rights; relaunch elevated when started normally.
net session >nul 2>&1
if errorlevel 1 (
    echo Requesting administrator rights...
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)

cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0toolkit\menu.ps1"
if errorlevel 1 pause
