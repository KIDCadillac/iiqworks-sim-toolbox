@echo off
chcp 65001 >nul
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0LicenseAutomation\Invoke-IiqWorksLicenseAutomation.ps1"
set "toolbox_exit=%ERRORLEVEL%"
echo.
pause
exit /b %toolbox_exit%
