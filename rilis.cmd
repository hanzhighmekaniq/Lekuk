@echo off
title Rilis HanzDeck
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\rilis.ps1"
if errorlevel 1 echo. & echo Gagal. Baca pesan merah di atas.
echo.
pause
