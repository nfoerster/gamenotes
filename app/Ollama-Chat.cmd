@echo off
setlocal
title Ollama - Qwen 4
set "OLLAMA_HOST=127.0.0.1:11434"
set "OLLAMA=%LOCALAPPDATA%\Programs\Ollama\ollama.exe"
if not exist "%OLLAMA%" (
  echo Bitte zuerst die Windows-App Ollama installieren.
  pause
  exit /b 1
)
"%OLLAMA%" show qwen4:35b-a3b >nul 2>&1
if errorlevel 1 (
  echo Bitte Ollama starten und mit ollama list pruefen, ob qwen4:35b-a3b installiert ist.
  pause
  exit /b 1
)
echo Lokaler Chat mit Qwen 4. Mit /bye beenden.
echo Fuer Spielnotizen reicht Spielnotiz.exe alleine aus.
"%OLLAMA%" run qwen4:35b-a3b --keepalive 2m
if errorlevel 1 (
  echo Bitte Spiele schliessen und freien Speicher pruefen.
  pause
  exit /b 1
)
