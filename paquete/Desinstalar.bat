@echo off
chcp 65001 >nul
title art of rally - Multijugador
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0archivos\instalar.ps1" -Desinstalar
