@echo off
setlocal
pushd "%~dp0"
set "PROJECT=src\MotorsportsApp.Desktop\MotorsportsApp.Desktop.csproj"
set "FLAGS=-p:BuildPortable=true"
dotnet restore "%PROJECT%" --locked-mode %FLAGS% || exit /b 1
dotnet publish "%PROJECT%" -c Release --no-restore %FLAGS% -o artifacts\portable
exit /b %errorlevel%
