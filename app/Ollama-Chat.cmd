@echo off
setlocal
title Ollama - Qwen 4
set "OLLAMA_HOST=127.0.0.1:11434"
set "OLLAMA=%LOCALAPPDATA%\Programs\Ollama\ollama.exe"
if not exist "%OLLAMA%" (
  echo Install Ollama for Windows first.
  pause
  exit /b 1
)
"%OLLAMA%" show qwen4:35b-a3b >nul 2>&1
if errorlevel 1 (
  echo Start Ollama and run ollama list to check whether qwen4:35b-a3b is installed.
  pause
  exit /b 1
)
echo Local Qwen 4 chat. Type /bye to exit.
echo Run Spielnotiz.exe on its own to record notes.
"%OLLAMA%" run qwen4:35b-a3b --keepalive 2m
if errorlevel 1 (
  echo Close any games and check available memory.
  pause
  exit /b 1
)
