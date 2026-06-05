@echo off
setlocal
cd /d "%~dp0"
if not exist ".venv\Scripts\python.exe" (
  echo GPU virtual environment was not found.
  echo Run install-gpu.bat first.
  pause
  exit /b 1
)
".venv\Scripts\python.exe" server.py
