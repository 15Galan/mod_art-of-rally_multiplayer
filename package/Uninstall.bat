@echo off
chcp 65001 >nul
title art of rally - Multijugador
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0files\install.ps1" -Desinstalar
