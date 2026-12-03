@echo off
setlocal
cd /d "%~dp0"
set "out=Compiled Executables"
set "program=%ProgramFiles%\Siemens\Solid Edge 2026\Program"
set "compiler=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "refs=/r:Microsoft.CSharp.dll /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll"
set sources="Source\*.cs" "..\Hammill Common\ComSupport.cs" "..\DraftingStandards\BaseOriginConstraints.cs"
set cad=/link:"%program%\interop.SolidEdgeDraftLib.dll" /link:"%program%\interop.SolidEdgeFrameworkSupportLib.dll" /link:"%program%\interop.SolidEdgeFrameworkLib.dll"
set resources=/win32icon:"Assets\App.ico" /resource:"Assets\App.ico",BasicDetailAssist.App.ico /resource:"Assets\Icon-Credit.txt",BasicDetailAssist.Icon-Credit.txt
if /i "%~1"=="test" goto test
if not exist "%out%\Template" mkdir "%out%\Template" || exit /b 1
"%compiler%" /nologo /target:winexe /platform:x64 /optimize+ /out:"%out%\Basic Detail Assist v0.10.0.exe" %refs% %cad% %resources% %sources% || exit /b 1
copy /y "..\normal (new design).dft" "%out%\Template\normal (new design).dft" >nul || exit /b 1
copy /y "..\normal (new design).dft" "Template\normal (new design).dft" >nul || exit /b 1
copy /y "%out%\Basic Detail Assist v0.10.0.exe" "Basic Detail Assist Start Tool for Round Parts.exe" >nul || exit /b 1
exit /b 0
:test
if not exist "tests\bin" mkdir "tests\bin" || exit /b 1
"%compiler%" /nologo /target:exe /platform:x64 /main:ReviewTests /out:"tests\bin\ReviewTests.exe" %refs% %cad% %resources% %sources% "tests\*.cs" || exit /b 1
"tests\bin\ReviewTests.exe" %2
exit /b %errorlevel%
