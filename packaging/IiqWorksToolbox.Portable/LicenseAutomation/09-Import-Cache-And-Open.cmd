@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Invoke-IiqWorksLicenseAutomation.ps1" -Operation ImportCacheAndOpen
endlocal
