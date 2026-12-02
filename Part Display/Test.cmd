@echo off
setlocal
cd /d "%~dp0"
if not exist ".work" mkdir ".work"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /r:Microsoft.CSharp.dll /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" /r:System.Xml.Linq.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /out:".work\Tests.exe" tests\Tests.cs ViewPicker.cs TagKey.cs WorkbookRules.cs Engine.cs SectionMembers.cs DisplaySettings.cs "..\Hammill Common\ComSupport.cs"
if errorlevel 1 exit /b 1
".work\Tests.exe" "Compiled Executables\Part Display v1.11.exe"
exit /b %errorlevel%
