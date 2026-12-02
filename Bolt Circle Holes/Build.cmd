@echo off
setlocal
cd /d "%~dp0"
set "SEPROGRAM=%ProgramFiles%\Siemens\Solid Edge 2026\Program"
if not exist "Compiled Executables" mkdir "Compiled Executables"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /win32icon:BoltCircleHoles.ico /resource:BoltCircleHoles.ico,BoltCircleHoles.Icon /platform:x64 /link:"%SEPROGRAM%\interop.SolidEdgePartLib.dll" /link:"%SEPROGRAM%\interop.SolidEdgeFrameworkLib.dll" /link:"%SEPROGRAM%\interop.SolidEdgeGeometryLib.dll" /link:"%SEPROGRAM%\interop.SolidEdgeFrameworkSupportLib.dll" /r:Accessibility.dll /r:System.Xml.dll /r:System.Xml.Linq.dll /resource:Previews\BoltCircleHoles.preview-layout.xml,BoltCircleHoles.Layout.xml /resource:CounterboreChart.xml,BoltCircleHoles.CounterboreChart.xml /r:System.Data.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /out:"Compiled Executables\BoltCircleHoles-v1.0.exe" BoltCircleHoles.cs WindowLayout.cs HoleEngine.cs HoleEditor.cs RunLog.cs PortableChart.cs A2Chart.cs HoleSymbol.cs ThreadChart.cs
if errorlevel 1 exit /b 1
copy /y "C'bore Chart.xls" "Compiled Executables\C'bore Chart.xls" >nul || exit /b 1
copy /y "BoltCircleHoles.ico" "Compiled Executables\BoltCircleHoles.ico" >nul || exit /b 1
copy /y "BoltCircleHoles.png" "Compiled Executables\BoltCircleHoles.png" >nul || exit /b 1
echo Built BoltCircleHoles-v1.0.exe

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "..\Hammill Common\Package-CompiledMacro.ps1" -Project . -Executable "Compiled Executables\BoltCircleHoles-v1.0.exe" -Icon "BoltCircleHoles.ico" -Image "BoltCircleHoles.png" -DataFiles "C'bore Chart.xls"
exit /b %errorlevel%
