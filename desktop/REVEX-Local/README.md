# REVEX Desktop — Local AI MVP

A Windows x64 desktop prototype for testing WALLT against project data without sending project context to a hosted AI provider.

## Easiest setup — one file

1. Extract this folder on Windows 10/11 x64.
2. Double-click **INSTALL_REVEX.cmd**. You can also run it from Command Prompt or Windows Terminal.
3. The script checks for Python 3.11+, installs Python 3.12 with WinGet if missing, creates an isolated \`.venv\`, installs every Python build library from \`requirements-build.txt\`, runs the local tests, and builds the portable application.
4. It also installs Ollama through WinGet if missing, starts the local Ollama service, and downloads \`qwen3:4b\` for local AI inference.
5. The app launches automatically. The portable build and ZIP are in \`dist\\REVEX\\\` and \`dist\\REVEX-Desktop-Windows-x64.zip\`.

You need an internet connection for installing packages and downloading the AI model. The model download is several GB. If WinGet is unavailable or blocked by your organization, install Python 3.12 and Ollama manually, then run the same script again.

To build without trying to install Ollama or download a model:

\`\`\`cmd
INSTALL_REVEX.cmd /skip-ai
\`\`\`

To build without launching the app at the end:

\`\`\`cmd
INSTALL_REVEX.cmd /no-launch
\`\`\`

## Run after installation

Use \`dist\\REVEX\\START_REVEX.cmd\` or \`dist\\REVEX\\REVEX.exe\`. Ollama is separate from the portable application and must be installed on each workstation that will run local inference.

## Data boundary

**Inference is local.** The chat request and selected project text are sent only to an Ollama service bound to the same computer (\`127.0.0.1:11434\`). The app rejects non-loopback AI endpoints. Internet access is used to install dependencies and download the model weights. Source model files are never uploaded by this desktop MVP. Ollama's own model-download behavior and telemetry settings remain subject to its installation/configuration.

Project metadata is stored in a \`.revex\` folder when possible. When a project is on a mapped network or UNC drive, each workstation stores its own SQLite index locally, avoiding shared-database locking. Source files are not moved, renamed or rewritten.

## What works in this MVP

- Windows desktop user interface.
- Local or mapped/UNC project folder selection.
- Project file indexing for RVT, RFA, IFC, DWG, PDF, XLSX, DOCX, OSM, IDF, source code and common documentation formats.
- Read-only extraction of selected text, PDF, DOCX and XLSX contents into bounded WALLT context.
- Local model discovery and local Ollama chat.
- Local model pull action and source-integrity/privacy self-tests.

## Current MVP boundaries

- Revit API control is not part of this preview. It must be connected through the existing \`src/Liber.Revex.Revit\` add-in and its supported ExternalEvent authority. This desktop app does not mutate RVT files.
- Binary RVT/RFA/DWG/IFC geometry is indexed by metadata only. Native element geometry and parameter inspection still require the Revit/IFC connectors.
- LAN discovery, LAN chat, multi-user permissions and document locking are not yet implemented. A shared drive can be used for storage, but users should not edit the same RVT simultaneously.
- The Energy packager is not yet integrated into this desktop executable. The existing \`EnergyPlusReviewPackager\` and REVEX Energy pipeline remain the source implementations for integration.

## Manual build commands

\`\`\`cmd
py -3.12 -m venv .venv
.venv\\Scripts\\python.exe -m pip install --upgrade pip setuptools wheel
.venv\\Scripts\\python.exe -m pip install -r requirements-build.txt
.venv\\Scripts\\python.exe revex_local.py --self-test
.venv\\Scripts\\python.exe -m PyInstaller --noconfirm --clean --windowed --onedir --name REVEX --collect-all pypdf revex_local.py
\`\`\`
