@echo off
setlocal
cd /d "%~dp0"
"Switch.exe" restore
set "saved_exit=%errorlevel%"
if not defined MZQ_TICK_NO_PAUSE pause
exit /b %saved_exit%
