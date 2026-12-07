@echo off
setlocal
if not exist "%~dp0scripts\setup.ps1" (
  echo Setup can't find its files. Extract the ZIP first and run Setup.cmd from the extracted folder.
  pause
  exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\setup.ps1" %*
set "SETUP_RESULT=%ERRORLEVEL%"
pause
exit /b %SETUP_RESULT%
