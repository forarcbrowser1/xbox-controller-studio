@echo off
setlocal
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" %*
if %ERRORLEVEL% neq 0 (
    echo Build failed with exit code %ERRORLEVEL%.
    exit /b %ERRORLEVEL%
)
exit /b 0
