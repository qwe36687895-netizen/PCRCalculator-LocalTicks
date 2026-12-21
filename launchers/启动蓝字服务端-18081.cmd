@echo off
setlocal
cd /d "%~dp0"
cd /d "%~dp0.."
"PCRCalculatorServer.blue.exe" --server --host 127.0.0.1 --port 18081
set "saved_exit=%errorlevel%"
if not defined MZQ_TICK_NO_PAUSE pause
exit /b %saved_exit%
