@echo off
setlocal
pushd "%~dp0"
dotnet restore MotorsportsApp.slnx --locked-mode || exit /b 1
dotnet build MotorsportsApp.slnx -c Release --no-restore
exit /b %errorlevel%
