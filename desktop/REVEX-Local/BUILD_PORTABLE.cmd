@echo off
setlocal
cd /d "%~dp0"
where py >nul 2>nul
if errorlevel 1 (
  echo Python 3.11+ is required to build REVEX locally.
  exit /b 1
)
py -3 -m venv .build-venv
if errorlevel 1 exit /b 1
call .build-venv\Scripts\activate.bat
python -m pip install --upgrade pip
if errorlevel 1 exit /b 1
python -m pip install -r requirements-build.txt
if errorlevel 1 exit /b 1
pyinstaller --noconfirm --clean --windowed --onedir --name REVEX --collect-all pypdf revex_local.py
if errorlevel 1 exit /b 1
echo.
echo Portable build is in: %CD%\dist\REVEX\
echo Run REVEX.exe. Ollama must be installed separately for local model inference.
endlocal
