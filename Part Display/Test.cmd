@echo off
setlocal
cd /d "%~dp0"
if not exist ".work" mkdir ".work"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /r:Microsoft.CSharp.dll /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" /r:System.Xml.Linq.dll /out:".work\Tests.exe" tests\Tests.cs WorkbookRules.cs Engine.cs SectionMembers.cs DisplaySettings.cs "..\Hammill Common\ComSupport.cs"
if errorlevel 1 exit /b 1
".work\Tests.exe"
exit /b %errorlevel%
