@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install-gpu.ps1"
if errorlevel 1 (
  echo.
  echo Installation failed. Please review the error above.
  pause
  exit /b 1
)
echo.
echo Installation completed.
pause
