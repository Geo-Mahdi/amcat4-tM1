# AmCAT for Windows (prototype)

One setup file for people who never used a terminal. No Docker Desktop needed.

- `engine/`: the "AmCAT engine", a small Debian Linux for WSL2 with Docker Engine and the AmCAT 4.2.11 stack
  (`/opt/amcat/docker-compose.yml`, `.env`) plus `amcatctl`, the control script the launcher calls.
- `launcher/`: `AmCAT.exe`, a tray app (.NET Framework 4.8, ships with Windows 10/11). It checks the PC, turns on WSL
  once (administrator prompt and restart), imports the engine as WSL distro `AmCAT`, starts AmCAT, opens the browser,
  and offers stop, backup (project export as NDJSON to `Documents\AmCAT backups`), test data, logs and a diagnostic report.
- `installer/`: NSIS script for a per-user setup (`%LOCALAPPDATA%\Programs\AmCAT`, Start menu and desktop shortcuts,
  uninstaller that asks whether to delete the AmCAT data).
- `build.sh`: builds everything on Linux (needs docker, dotnet 8 SDK, makensis).

Data lives in `%LOCALAPPDATA%\AmCAT\engine` (the WSL disk). AmCAT listens on `127.0.0.1` only, with login switched off.

Status: prototype, unsigned (Windows SmartScreen warns). Plan: https://claude.ai/artifact/5dDJ8Vr7dCzw92X6ojjAXM
