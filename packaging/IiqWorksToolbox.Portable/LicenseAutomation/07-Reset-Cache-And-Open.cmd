@echo off
chcp 65001 >nul
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Invoke-IiqWorksLicenseAutomation.ps1" -Operation ResetCacheAndOpen
pause
