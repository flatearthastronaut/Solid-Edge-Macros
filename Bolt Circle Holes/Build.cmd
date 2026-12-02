@echo off
setlocal
cd /d "%~dp0"
set "SEPROGRAM=%ProgramFiles%\Siemens\Solid Edge 2026\Program"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /win32icon:BoltCircleHoles.ico /resource:BoltCircleHoles.ico,BoltCircleHoles.Icon /platform:x64 /link:"%SEPROGRAM%\interop.SolidEdgePartLib.dll" /link:"%SEPROGRAM%\interop.SolidEdgeFrameworkLib.dll" /link:"%SEPROGRAM%\interop.SolidEdgeGeometryLib.dll" /link:"%SEPROGRAM%\interop.SolidEdgeFrameworkSupportLib.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" /r:System.Xml.dll /resource:CounterboreChart.xml,BoltCircleHoles.CounterboreChart.xml /r:System.Data.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /out:BoltCircleHoles-v0.25.exe BoltCircleHoles.cs HoleEngine.cs HoleEditor.cs RunLog.cs PortableChart.cs A2Chart.cs HoleSymbol.cs ThreadChart.cs
if errorlevel 1 exit /b 1
if not exist "Compiled Executables" mkdir "Compiled Executables"
copy /y "BoltCircleHoles-v0.25.exe" "Compiled Executables\BoltCircleHoles-v0.25.exe" >nul
copy /y "C'bore Chart.xls" "Compiled Executables\C'bore Chart.xls" >nul
copy /y "BoltCircleHoles.ico" "Compiled Executables\BoltCircleHoles.ico" >nul
copy /y "BoltCircleHoles.png" "Compiled Executables\BoltCircleHoles.png" >nul
echo Built BoltCircleHoles-v0.25.exe

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "..\Hammill Common\Package-CompiledMacro.ps1" -Project . -Executable "Compiled Executables\BoltCircleHoles-v0.25.exe" -Icon "BoltCircleHoles.ico" -Image "BoltCircleHoles.png" -DataFiles "C'bore Chart.xls"
exit /b %errorlevel%
