@echo off
setlocal DisableDelayedExpansion
set "PS=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
if exist "%SystemRoot%\Sysnative\WindowsPowerShell\v1.0\powershell.exe" set "PS=%SystemRoot%\Sysnative\WindowsPowerShell\v1.0\powershell.exe"
echo Closing Lertaro in this folder and removing its service...
"%PS%" -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "%~dp0portable-cleanup.ps1" -Action Cleanup
set "CODE=%ERRORLEVEL%"
if %CODE% neq 0 (
    echo [ERROR] Cleanup failed. Do not delete this folder yet.
) else (
    echo Cleanup completed.
)
pause
exit /b %CODE%
