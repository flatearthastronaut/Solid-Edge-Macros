@echo off
setlocal
rem Compile the main source and support helpers, not the duplicate commented copy.
rem Keep runnable artifacts in the required subfolder.
cd /d "%~dp0"
if not exist "Compiled Executables" mkdir "Compiled Executables"
if errorlevel 1 exit /b 1
set "SEPART=%ProgramFiles%\Siemens\Solid Edge 2026\Program\interop.SolidEdgePartLib.dll"
if not exist "%SEPART%" (
  echo Cannot find Solid Edge 2026 part automation library: %SEPART%
  exit /b 1
)
rem Embed the existing multi-size ICO so Explorer and shortcuts use the macro icon.
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /win32icon:"SketchToModels.ico" /target:winexe /platform:x64 /link:"%SEPART%" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" /r:Microsoft.CSharp.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:"Compiled Executables\SketchToModels.exe" "..\Hammill Common\ComSupport.cs" SketchToModels.cs ComSupport.cs ORingWorkflow.cs AutoSketchSelection.cs DocumentPaths.cs
if errorlevel 1 exit /b 1
rem Bundle the template setting and matching ribbon images beside the executable.
copy /y "Compiled Executables\SketchToModels.exe" "Compiled Executables\SketchToModels-v2.37.exe" >nul
if errorlevel 1 exit /b 1
copy /y "template.txt" "Compiled Executables\template.txt" >nul
if errorlevel 1 exit /b 1
copy /y "SketchToModels.png" "Compiled Executables\SketchToModels.png" >nul
if errorlevel 1 exit /b 1
copy /y "SketchToModels.png" "Compiled Executables\SketchToModels-v2.37.png" >nul
if errorlevel 1 exit /b 1
copy /y "SketchToModels.ico" "Compiled Executables\SketchToModels.ico" >nul
if errorlevel 1 exit /b 1
echo Built Compiled Executables\SketchToModels-v2.37.exe

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "..\Hammill Common\Package-CompiledMacro.ps1" -Project . -Executable "Compiled Executables\SketchToModels-v2.37.exe" -Icon "SketchToModels.ico" -Image "SketchToModels.png" -DataFiles "template.txt" -OptionalFiles "Compiled Executables\oring-template.txt"
exit /b %errorlevel%
