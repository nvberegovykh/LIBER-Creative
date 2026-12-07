# REVEX Desktop Local AI — Quick Start

Open Command Prompt or Windows Terminal in this repository folder and run:

```cmd
INSTALL_REVEX.cmd
```

This wrapper starts `desktop\REVEX-Local\INSTALL_REVEX.cmd`.

The setup script installs or locates Python, installs the Python build libraries, runs local self-tests, builds the portable Windows x64 app, installs Ollama when WinGet is available, and downloads the `qwen3:4b` local model.

The Windows executable and portable ZIP are produced under:

- `desktop\REVEX-Local\dist\REVEX\REVEX.exe`
- `desktop\REVEX-Local\dist\REVEX-Desktop-Windows-x64.zip`

Use `INSTALL_REVEX.cmd /skip-ai` to build without installing Ollama or downloading model weights.
