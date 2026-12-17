@echo off
setlocal
cd /d "%~dp0"
py -3 -m pip install -r requirements.txt
if errorlevel 1 (
  echo Failed to install the bridge dependency.
  pause
  exit /b 1
)
py -3 bridge.py
pause
