@echo off
rem Builds MyTools. Type MYRELOAD in Civil 3D to load the published build.
setlocal
set "DOTNET=dotnet"
if exist "%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe" set "DOTNET=%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe"
if exist "%~dp0..\build\use-system-dotnet" set "DOTNET=dotnet"
"%DOTNET%" build "%~dp0..\MyTools.sln" -nologo %*
exit /b %ERRORLEVEL%
