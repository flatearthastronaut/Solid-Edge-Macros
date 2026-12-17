@echo off
setlocal
cd /d "%~dp0"
if not exist "Compiled Executables" mkdir "Compiled Executables"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:winexe /platform:x64 /utf8output /codepage:65001 /nowarn:0649 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll /resource:retriever.py,retriever.py /resource:ComponentSearch.md,ComponentSearch.md /win32icon:Retriever.ico "/out:Compiled Executables\Reference Retriever v2.0.exe" Program.cs PartModelBox.cs Lookup.cs CodexSearch.cs DraftPreview.cs DraftReview.cs "..\Hammill Common\ComSupport.cs"
exit /b %errorlevel%
