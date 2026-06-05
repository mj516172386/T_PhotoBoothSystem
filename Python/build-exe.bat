@echo off
setlocal
chcp 65001 > nul
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-exe.ps1"
if errorlevel 1 (
  echo.
  echo Build failed. Please review the error above.
  pause
  exit /b 1
)
echo.
echo Build completed.
pause
