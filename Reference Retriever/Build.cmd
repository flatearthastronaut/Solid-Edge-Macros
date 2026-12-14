@echo off
setlocal
cd /d "%~dp0"
if not exist "Compiled Executables" mkdir "Compiled Executables"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:winexe /platform:x64 /utf8output /codepage:65001 /nowarn:0649 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll /resource:retriever.py,retriever.py "/out:Compiled Executables\Reference Retriever v1.1.exe" Program.cs Lookup.cs "..\Hammill Common\ComSupport.cs"
exit /b %errorlevel%
