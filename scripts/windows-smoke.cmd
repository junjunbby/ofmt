@echo off
setlocal
set "SCRIPT=%~dp0windows-smoke.ps1"
if not exist "%SCRIPT%" (
  echo ERROR: windows-smoke.ps1 was not found next to this .cmd file.
  exit /b 1
)
where powershell >nul 2>nul
if errorlevel 1 (
  echo ERROR: Windows PowerShell was not found. Install PowerShell or run the script manually.
  exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT%" %*
exit /b %ERRORLEVEL%
