@echo off
setlocal
title Unsloth Studio - Qwen 4
cd /d "%~dp0"
set "STUDIOPY=%USERPROFILE%\.unsloth\studio\unsloth_studio\Scripts\python.exe"
if not exist "%STUDIOPY%" (
  echo Unsloth Studio fehlt. Bitte zuerst die Web-Version von Studio installieren.
  pause
  exit /b 1
)
"%STUDIOPY%" -I -X utf8 -u Studio.py chat
if errorlevel 1 pause
