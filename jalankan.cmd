@echo off
rem Membangun lalu menjalankan HanzDeck memakai .NET SDK yang tersedia.
setlocal
set "BIN=%~dp0src\Lekuk.App\bin\Release\net10.0-windows10.0.22621.0"
set "APP=%BIN%\HanzDeck.exe"
rem Bila sudah berjalan, cukup buka notch-nya.
tasklist /FI "IMAGENAME eq HanzDeck.exe" 2>nul | find /I "HanzDeck.exe" >nul && (start "" "%APP%" & exit /b 0)
rem Dulu bernama Lekuk: yang lama ditutup baik-baik, lalu programnya dibuang supaya tidak terbuka lagi.
if exist "%BIN%\Lekuk.exe" (
    start "" /wait "%BIN%\Lekuk.exe" --tutup
    del /q "%BIN%\Lekuk.exe" "%BIN%\Lekuk.dll" "%BIN%\Lekuk.pdb" "%BIN%\Lekuk.deps.json" "%BIN%\Lekuk.runtimeconfig.json" 2>nul
)
if not exist "%ProgramFiles%\dotnet\sdk" if exist "%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe" set "DOTNET_ROOT=%LOCALAPPDATA%\Microsoft\dotnet"
if defined DOTNET_ROOT set "PATH=%DOTNET_ROOT%;%PATH%"
set "PATH=%ProgramFiles%\dotnet;%PATH%"
cd /d "%~dp0"
dotnet build src\Lekuk.App -c Release --nologo -v q || (pause & exit /b 1)
start "" "%APP%"
