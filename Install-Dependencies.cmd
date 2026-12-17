@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-Dependencies.ps1"
set "result=%ERRORLEVEL%"
echo.
if not "%result%"=="0" echo Setup did not complete successfully.
pause
exit /b %result%
