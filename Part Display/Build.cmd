@echo off
setlocal
cd /d "%~dp0"
if not exist "Compiled Executables" mkdir "Compiled Executables"
set "art=Icon Options\B - Phantom edges"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:winexe /platform:x64 /r:Microsoft.CSharp.dll /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" /r:System.Xml.Linq.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /win32icon:"%art%.ico" /resource:"%art%.ico",PartDisplay.Icon /out:"Compiled Executables\Part Display v1.10.exe" Program.cs ViewPicker.cs TagKey.cs WorkbookRules.cs Engine.cs SectionMembers.cs DisplaySettings.cs "..\Hammill Common\ComSupport.cs" "..\Hammill Common\MacroHost.cs"
if errorlevel 1 exit /b 1
copy /y "%art%.ico" "Compiled Executables\Part Display.ico" >nul
if errorlevel 1 exit /b 1
copy /y "%art%.png" "Compiled Executables\Part Display.png" >nul
exit /b %errorlevel%
