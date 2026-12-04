@echo off
setlocal
pushd "%~dp0"
dotnet run --project src\MotorsportsApp.Desktop -c Release
exit /b %errorlevel%
