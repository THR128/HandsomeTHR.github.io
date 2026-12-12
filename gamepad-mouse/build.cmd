@echo off
setlocal
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
if errorlevel 1 (
    echo.
    echo Build FAILED - see compiler output above.
    if not "%~1"=="--no-pause" pause
    exit /b 1
)
if not "%~1"=="--no-pause" pause
exit /b 0
