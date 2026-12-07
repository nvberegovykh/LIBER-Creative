@echo off
setlocal
where ollama >nul 2>nul
if errorlevel 1 (
  echo Ollama is not installed or is not on PATH.
  echo Install Ollama for Windows, then run this file again.
  exit /b 1
)
echo Downloading qwen3:4b into the local Ollama model store.
echo This is the only step here that needs internet access.
ollama pull qwen3:4b
endlocal
