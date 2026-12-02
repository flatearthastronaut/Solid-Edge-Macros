@echo off
setlocal
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /win32icon:"..\BoltCircleHoles.ico" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xml.Linq.dll /out:"Bolt Circle Holes Layout Preview.exe" LayoutPreview.cs
exit /b %errorlevel%
