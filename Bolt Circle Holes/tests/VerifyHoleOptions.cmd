@echo off
setlocal
cd /d "%~dp0.."
set "SEPROGRAM=%ProgramFiles%\Siemens\Solid Edge 2026\Program"
call Build.cmd
if errorlevel 1 exit /b 1
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" /r:BoltCircleHoles-v0.26.exe /link:"%SEPROGRAM%\interop.SolidEdgePartLib.dll" /link:"%SEPROGRAM%\interop.SolidEdgeFrameworkLib.dll" /link:"%SEPROGRAM%\interop.SolidEdgeGeometryLib.dll" /link:"%SEPROGRAM%\interop.SolidEdgeFrameworkSupportLib.dll" /main:VerifyHoleOptions /out:tests\VerifyHoleOptions.exe tests\VerifyHoleOptions.cs tests\VerifyNativeThreads.cs
if errorlevel 1 exit /b 1
copy /y BoltCircleHoles-v0.26.exe tests\BoltCircleHoles-v0.26.exe >nul
tests\VerifyHoleOptions.exe %*
exit /b %errorlevel%
