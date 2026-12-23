@echo off
rem Membangun lalu menjalankan Lekuk memakai .NET SDK yang tersedia.
setlocal
set "APP=%~dp0src\Lekuk.App\bin\Release\net10.0-windows10.0.22621.0\Lekuk.exe"
rem Bila sudah berjalan, cukup buka notch-nya.
tasklist /FI "IMAGENAME eq Lekuk.exe" 2>nul | find /I "Lekuk.exe" >nul && (start "" "%APP%" & exit /b 0)
if not exist "%ProgramFiles%\dotnet\sdk" if exist "%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe" set "DOTNET_ROOT=%LOCALAPPDATA%\Microsoft\dotnet"
if defined DOTNET_ROOT set "PATH=%DOTNET_ROOT%;%PATH%"
set "PATH=%ProgramFiles%\dotnet;%PATH%"
cd /d "%~dp0"
dotnet build src\Lekuk.App -c Release --nologo -v q || (pause & exit /b 1)
start "" "%APP%"
