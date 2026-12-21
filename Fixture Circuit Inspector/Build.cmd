@echo off
setlocal
cd /d "%~dp0"
set "SEPROGRAM=%ProgramFiles%\Siemens\Solid Edge 2026\Program"
set "RELEASE=Compiled Executables\Fixture Circuit Inspector v0.1.exe"
set "ART=Assets\Fixture Circuit Inspector"

rem Compile the same sources and embedded Solid Edge interfaces in both builds.
rem The optional console entry point never changes the installed macro.
set "TARGET=/target:winexe /main:FixtureInspector.Program"
set "OUTPUT=%RELEASE%"
set "TESTS="
if /i "%~1"=="--tests" (
    if not exist "tests\bin" mkdir "tests\bin"
    set "TARGET=/target:exe /debug:pdbonly /main:FixtureInspector.Tests"
    set "OUTPUT=tests\bin\Tests.exe"
    set "TESTS=tests\*.cs"
) else (
    if not exist "Compiled Executables" mkdir "Compiled Executables"
)

"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 %TARGET% ^
    /link:"%SEPROGRAM%\interop.SolidEdgeAssemblyLib.dll" ^
    /link:"%SEPROGRAM%\interop.SolidEdgeFrameworkLib.dll" ^
    /link:"%SEPROGRAM%\interop.SolidEdgeGeometryLib.dll" ^
    /link:"%SEPROGRAM%\interop.SolidEdgePartLib.dll" ^
    /link:"%SEPROGRAM%\interop.SolidEdgeFrameworkSupportLib.dll" ^
    /r:Microsoft.CSharp.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
    /win32icon:"%ART%.ico" /resource:"%ART%.ico",FixtureInspector.Icon ^
    /out:"%OUTPUT%" "..\Hammill Common\ComSupport.cs" *.cs %TESTS%
if errorlevel 1 exit /b 1
if defined TESTS exit /b 0

copy /y "%ART%.ico" "Compiled Executables\Fixture Circuit Inspector.ico" >nul
if errorlevel 1 exit /b 1
copy /y "%ART%.png" "Compiled Executables\Fixture Circuit Inspector.png" >nul
if errorlevel 1 exit /b 1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "..\Hammill Common\Package-CompiledMacro.ps1" -Project . -Executable "%RELEASE%" -Icon "%ART%.ico" -Image "%ART%.png"
exit /b %errorlevel%
