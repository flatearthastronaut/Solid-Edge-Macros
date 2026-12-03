@echo off
setlocal
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /out:"%~dp0Basic Detail Assist Start Tool.exe" /win32icon:"%~dp0..\Assets\App.ico" /r:System.dll /r:System.Windows.Forms.dll "%~dp0PreviousStarter.cs"
exit /b %errorlevel%
