@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "..\Hammill Common\Build-Macro.ps1" -Project . -Name "Design Approval Export" -Version 1.2 -UseProjectIcon
exit /b %errorlevel%
