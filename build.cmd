@echo off
rem Uses the C# compiler that ships with Windows; nothing to install.
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
"%CSC%" /nologo /codepage:65001 /target:winexe /win32icon:assets\app.ico /resource:assets\app.ico,app.ico /out:PCTweaker.exe /r:System.Management.dll src\*.cs
if errorlevel 1 (echo Build failed.) else (echo Built PCTweaker.exe)
pause
