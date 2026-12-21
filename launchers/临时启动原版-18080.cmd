@echo off
setlocal
cd /d "%~dp0"
cd /d "%~dp0.."
if exist "PCRCalculatorServer.original.exe" (
  "PCRCalculatorServer.original.exe" --server --host 127.0.0.1 --port 18080
) else (
  "PCRCalculatorServer.exe" --server --host 127.0.0.1 --port 18080
)
set "saved_exit=%errorlevel%"
if not defined MZQ_TICK_NO_PAUSE pause
exit /b %saved_exit%
