# REVEX Desktop — Local AI MVP

A Windows x64 desktop prototype for testing WALLT against project data without uploading project files to a hosted AI service.

## What this build does

- Opens a project folder, including a mapped drive or UNC network share.
- Indexes project file names, sizes, types and timestamps into a SQLite project index.
- Leaves RVT/RFA/IFC/DWG/PDF and other source files in place; it does not move or rewrite them.
- Reads selected text-based files and supported PDF/DOCX/XLSX content into a bounded local AI context.
- Connects only to an Ollama endpoint on loopback (127.0.0.1, ::1, or localhost). Remote model endpoints are deliberately rejected.
- Lets the user pull a model through Ollama; the downloaded weights remain in the local Ollama model store.

## Data boundary

**Inference is local.** The chat request is sent to the local Ollama service on the same Windows computer. Project context is not sent to OpenAI, Firebase, Google Cloud, or another hosted AI endpoint by this application. Internet access is used only when the user chooses to download a model through Ollama. Ollama's own model-download behavior and telemetry settings remain subject to the Ollama installation/configuration.

For shared project storage, select a mapped drive or UNC path such as \\SERVER\Projects\Building-01. SQLite index data stays on each workstation for network shares, avoiding shared-database locking. This MVP does not yet provide user discovery, LAN chat, file locking, or multi-user session orchestration.

## Windows quick start

1. Install Ollama for Windows and start it.
2. Open Command Prompt and run: ollama pull qwen3:4b (or pull another model appropriate to the workstation's RAM/VRAM).
3. On a Windows machine with Python 3.11+, run BUILD_PORTABLE.cmd in this directory.
4. Launch dist\REVEX\REVEX.exe.
5. Choose a local folder or a mapped network project folder, select source files to provide context, and chat with WALLT.

The model is not bundled in the application archive because model weights are several gigabytes and should be selected for the host machine. The application is portable; the Ollama runtime/model store is installed separately.

## Build and test

Run these commands in PowerShell from this directory:

    py -3 -m pip install -r requirements-build.txt
    py -3 revex_local.py --self-test
    pyinstaller --noconfirm --clean --windowed --onedir --name REVEX --collect-all pypdf revex_local.py

## Current MVP boundaries

- Revit API control is not part of this preview. It will be connected through the existing src/Liber.Revex.Revit add-in and its ExternalEvent authority; this desktop app does not mutate RVT files.
- Binary RVT/RFA/DWG/IFC geometry is indexed by metadata only. Native extraction and operations must be provided by the Revit/IFC connectors.
- LAN multi-user collaboration and document locking are not yet implemented. A shared drive can be used for shared project storage, but users should not edit the same RVT simultaneously.
- The Energy packager is not copied into this MVP; the existing EnergyPlusReviewPackager and REVEX Energy pipeline remain the source implementations to integrate after local AI validation.
