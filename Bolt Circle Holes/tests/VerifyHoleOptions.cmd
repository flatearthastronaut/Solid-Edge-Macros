@echo off
setlocal
cd /d "%~dp0.."
set "SEPROGRAM=%ProgramFiles%\Siemens\Solid Edge 2026\Program"
call Build.cmd
if errorlevel 1 exit /b 1
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /r:System.Windows.Forms.dll /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" /r:"Compiled Executables\BoltCircleHoles-v1.0.exe" /link:"%SEPROGRAM%\interop.SolidEdgePartLib.dll" /link:"%SEPROGRAM%\interop.SolidEdgeFrameworkLib.dll" /link:"%SEPROGRAM%\interop.SolidEdgeGeometryLib.dll" /link:"%SEPROGRAM%\interop.SolidEdgeFrameworkSupportLib.dll" /main:VerifyHoleOptions /out:tests\VerifyHoleOptions.exe tests\VerifyHoleOptions.cs tests\VerifyNativeThreads.cs tests\VerifyShutdown.cs
if errorlevel 1 exit /b 1
copy /y "Compiled Executables\BoltCircleHoles-v1.0.exe" tests\BoltCircleHoles-v1.0.exe >nul || exit /b 1
tests\VerifyHoleOptions.exe %*
exit /b %errorlevel%
