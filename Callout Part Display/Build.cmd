@echo off
setlocal
cd /d "%~dp0"
if not exist "Compiled Executables" mkdir "Compiled Executables"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:winexe /platform:x64 /r:Microsoft.CSharp.dll /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" /r:System.Xml.Linq.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:"Compiled Executables\Callout Part Display v1.2.exe" Program.cs WorkbookRules.cs Engine.cs SectionMembers.cs DisplaySettings.cs "..\Hammill Common\ComSupport.cs" "..\Hammill Common\MacroHost.cs"
exit /b %errorlevel%
