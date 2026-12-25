@echo off
title Buat ZIP HanzDeck
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\zip.ps1" -Tanya
if errorlevel 1 echo. & echo Gagal. Baca pesan merah di atas.
echo.
pause
