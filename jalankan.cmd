@echo off
rem Membangun lalu menjalankan Lekuk memakai .NET SDK milik akun ini.
setlocal
if exist "%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe" set "DOTNET_ROOT=%LOCALAPPDATA%\Microsoft\dotnet"
if defined DOTNET_ROOT set "PATH=%DOTNET_ROOT%;%PATH%"
cd /d "%~dp0"
dotnet build src\Lekuk.App -c Release --nologo -v q || (pause & exit /b 1)
start "" "src\Lekuk.App\bin\Release\net10.0-windows10.0.22621.0\Lekuk.exe"
