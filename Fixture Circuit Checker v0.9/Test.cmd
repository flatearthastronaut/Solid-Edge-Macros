@echo off
setlocal
cd /d "%~dp0"
call Build.cmd --tests
if errorlevel 1 exit /b 1
"tests\bin\Tests.exe" %*
exit /b %errorlevel%
