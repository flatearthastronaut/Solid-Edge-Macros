@echo off
setlocal
cd /d "%~dp0"
if not exist "tests\bin" mkdir "tests\bin"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /main:Tests /resource:"Assets\ManagerIcon.ico",ManagerIcon.ico /resource:Assets\MacroRibbonHelp.png,MacroRibbonHelp.png /resource:Assets\WindowsExplorerHelp.png,WindowsExplorerHelp.png /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xml.Linq.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /out:"tests\bin\Tests.exe" Core.cs Program.cs Diagnostics.cs PackageIcons.cs Categories.cs UiArtwork.cs Publishing.cs ImplementationHelp.cs StableMacros.cs SupportingFiles.cs DirectPublisher.cs MacroPayload.cs "..\Hammill Common\ComSupport.cs" tests\Tests.cs tests\DirectPublisherTests.cs tests\PublishingTests.cs tests\PublicationRecoveryTests.cs tests\RegistrationCancellationTests.cs tests\ImplementationHelpTests.cs tests\StableMacroTests.cs tests\SupportingFileTests.cs
if errorlevel 1 exit /b 1
"tests\bin\Tests.exe"
if errorlevel 1 exit /b 1
if /i not "%~1"=="release" exit /b 0
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /r:System.Windows.Forms.dll /r:System.Xml.Linq.dll /out:tests\bin\AdminWindowProbe.exe tests\AdminWindowProbe.cs
if errorlevel 1 exit /b 1
"tests\bin\AdminWindowProbe.exe"
exit /b %errorlevel%
