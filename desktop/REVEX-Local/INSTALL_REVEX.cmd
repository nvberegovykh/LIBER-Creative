@echo off
setlocal EnableExtensions EnableDelayedExpansion
cd /d "%~dp0"
title REVEX Desktop - Install, Build and Configure Local AI

echo.
echo  ==========================================================
echo   REVEX DESKTOP - ONE-COMMAND WINDOWS SETUP
echo  ==========================================================
echo   Installs Python build tools, Python libraries, Ollama,
echo   downloads a local model, runs tests and builds REVEX.
echo   Project data stays local. Model download uses the internet.
echo.

set "PYTHON_CMD="
set "OLLAMA_EXE="
set "SKIP_AI=0"
set "NO_LAUNCH=0"
if /I "%~1"=="/skip-ai" set "SKIP_AI=1"
if /I "%~2"=="/skip-ai" set "SKIP_AI=1"
if /I "%~1"=="/no-launch" set "NO_LAUNCH=1"
if /I "%~2"=="/no-launch" set "NO_LAUNCH=1"

echo [1/7] Checking Python 3.11+...
for %%V in (3.12 3.13 3.11) do (
  py -%%V -c "import sys; raise SystemExit(0 if sys.version_info >= (3,11) else 1)" >nul 2>&1
  if not errorlevel 1 if not defined PYTHON_CMD set "PYTHON_CMD=py -%%V"
)
if not defined PYTHON_CMD (
  python -c "import sys; raise SystemExit(0 if sys.version_info >= (3,11) else 1)" >nul 2>&1
  if not errorlevel 1 set "PYTHON_CMD=python"
)
if not defined PYTHON_CMD (
  where winget >nul 2>nul
  if errorlevel 1 (
    echo ERROR: Python 3.11+ and WinGet were not found.
    echo Install Python from https://www.python.org/downloads/windows/
    goto :failed
  )
  echo Python is missing. Installing Python 3.12 through WinGet...
  winget install --id Python.Python.3.12 --exact --scope user --accept-source-agreements --accept-package-agreements
  if errorlevel 1 echo WinGet returned a non-zero code; checking whether Python was installed anyway...
  for %%P in ("%LOCALAPPDATA%\Programs\Python\Python312\python.exe" "%ProgramFiles%\Python312\python.exe") do (
    if exist "%%~P" if not defined PYTHON_CMD set "PYTHON_CMD="%%~P""
  )
  if not defined PYTHON_CMD (
    py -3.12 --version >nul 2>&1
    if not errorlevel 1 set "PYTHON_CMD=py -3.12"
  )
)
if not defined PYTHON_CMD (
  echo ERROR: Python installation could not be located.
  echo Close this terminal, reopen it, and run INSTALL_REVEX.cmd again.
  goto :failed
)
echo Using Python: !PYTHON_CMD!

echo.
echo [2/7] Creating isolated REVEX build environment...
if not exist ".venv\Scripts\python.exe" (
  call !PYTHON_CMD! -m venv .venv
  if errorlevel 1 goto :failed
)
set "VENV_PY=%~dp0.venv\Scripts\python.exe"
if not exist "%VENV_PY%" (
  echo ERROR: The Python virtual environment was not created.
  goto :failed
)

echo.
echo [3/7] Installing all Python build libraries...
"%VENV_PY%" -m pip install --upgrade pip setuptools wheel
if errorlevel 1 goto :failed
"%VENV_PY%" -m pip install -r requirements-build.txt
if errorlevel 1 goto :failed

echo.
echo [4/7] Running REVEX source and local-storage tests...
"%VENV_PY%" -m py_compile revex_local.py
if errorlevel 1 goto :failed
"%VENV_PY%" revex_local.py --self-test
if errorlevel 1 goto :failed

echo.
echo [5/7] Building portable Windows x64 application...
"%VENV_PY%" -m PyInstaller --noconfirm --clean --windowed --onedir --name REVEX --collect-all pypdf revex_local.py
if errorlevel 1 goto :failed
if not exist "dist\REVEX\REVEX.exe" (
  echo ERROR: PyInstaller finished without producing REVEX.exe.
  goto :failed
)
copy /Y "README.md" "dist\REVEX\README-REVEX-LOCAL.md" >nul
copy /Y "START_REVEX.cmd" "dist\REVEX\START_REVEX.cmd" >nul

echo.
echo [6/7] Setting up local WALLT AI...
if "%SKIP_AI%"=="1" goto :package
for /f "delims=" %%P in ('where ollama 2^>nul') do if not defined OLLAMA_EXE set "OLLAMA_EXE=%%P"
if not defined OLLAMA_EXE if exist "%LOCALAPPDATA%\Programs\Ollama\ollama.exe" set "OLLAMA_EXE=%LOCALAPPDATA%\Programs\Ollama\ollama.exe"
if not defined OLLAMA_EXE if exist "%ProgramFiles%\Ollama\ollama.exe" set "OLLAMA_EXE=%ProgramFiles%\Ollama\ollama.exe"

if not defined OLLAMA_EXE (
  where winget >nul 2>nul
  if errorlevel 1 (
    echo Ollama was not found and WinGet is unavailable.
    echo Install Ollama manually from https://ollama.com/download/windows
    goto :package
  )
  echo Ollama is missing. Installing it through WinGet...
  winget install --id Ollama.Ollama --exact --accept-source-agreements --accept-package-agreements
  if errorlevel 1 echo WinGet returned a non-zero code; checking standard Ollama locations...
  for /f "delims=" %%P in ('where ollama 2^>nul') do if not defined OLLAMA_EXE set "OLLAMA_EXE=%%P"
  if not defined OLLAMA_EXE if exist "%LOCALAPPDATA%\Programs\Ollama\ollama.exe" set "OLLAMA_EXE=%LOCALAPPDATA%\Programs\Ollama\ollama.exe"
  if not defined OLLAMA_EXE if exist "%ProgramFiles%\Ollama\ollama.exe" set "OLLAMA_EXE=%ProgramFiles%\Ollama\ollama.exe"
)
if not defined OLLAMA_EXE (
  echo WARNING: Ollama could not be located. REVEX is built, but local AI will remain offline.
  echo Install Ollama from https://ollama.com/download/windows and run this installer again.
  goto :package
)
echo Using Ollama: !OLLAMA_EXE!
set "OLLAMA_HOST=http://127.0.0.1:11434"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; try { Invoke-RestMethod 'http://127.0.0.1:11434/api/tags' -TimeoutSec 2 | Out-Null; exit 0 } catch { Start-Process -FilePath '!OLLAMA_EXE!' -ArgumentList 'serve' -WindowStyle Hidden; exit 0 }"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$deadline=(Get-Date).AddSeconds(40); do { try { Invoke-RestMethod 'http://127.0.0.1:11434/api/tags' -TimeoutSec 2 | Out-Null; exit 0 } catch { Start-Sleep -Seconds 2 } } while ((Get-Date) -lt $deadline); exit 1"
if errorlevel 1 (
  echo WARNING: Ollama did not start. The REVEX application will still be built.
  echo Start Ollama, then launch START_REVEX.cmd.
  goto :package
)
echo Downloading local model qwen3:4b. This is a several-GB internet download...
"!OLLAMA_EXE!" pull qwen3:4b
if errorlevel 1 (
  echo WARNING: Model download failed. You can retry later with PULL_LOCAL_MODEL.cmd.
) else (
  echo Local model qwen3:4b is ready.
)

:package
echo.
echo [7/7] Packaging the portable ZIP...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; Compress-Archive -Path 'dist\REVEX\*' -DestinationPath 'dist\REVEX-Desktop-Windows-x64.zip' -Force"
if errorlevel 1 (
  echo WARNING: ZIP packaging failed. The portable folder is still available at dist\REVEX.
) else (
  echo Portable ZIP created: %CD%\dist\REVEX-Desktop-Windows-x64.zip
)

echo.
echo  ==========================================================
echo   REVEX BUILD COMPLETE
echo  ==========================================================
echo   App:     %CD%\dist\REVEX\REVEX.exe
echo   Package: %CD%\dist\REVEX-Desktop-Windows-x64.zip
echo.
if "%NO_LAUNCH%"=="0" (
  echo Launching REVEX...
  start "" "%~dp0dist\REVEX\REVEX.exe"
)
echo.
echo You can move the complete dist\REVEX folder to another Windows x64 PC.
echo Ollama and the model are installed separately on each PC.
echo.
pause
exit /b 0

:failed
echo.
echo REVEX setup/build did not complete. Review the error above.
pause
exit /b 1
