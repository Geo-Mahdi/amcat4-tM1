# AmCAT for Windows (prototype)

One setup file for people who never used a terminal. No Docker Desktop, no administrator rights.

The launcher (`AmCAT.exe`, a tray app on .NET Framework 4.8, which ships with Windows 10/11) offers two routes:

- **Simple route (default):** AmCAT runs directly on Windows: Elasticsearch 8.18.4 (with its own Java),
  the AmCAT 4.2.11 server (embedded Python 3.12) and the web app (Caddy). No WSL, no administrator, no restart.
- **Linux engine (WSL), under More...:** AmCAT runs in containers inside its own WSL2 Linux (`engine/`: Debian with
  Docker Engine and `amcatctl`). Turning on WSL needs an administrator once and a restart. This route is what the
  PostgreSQL version of AmCAT will need, because ParadeDB's search extension has no Windows build.

Everything listens on 127.0.0.1 only, with login switched off (`no_auth`). Data: `%LOCALAPPDATA%\AmCAT`.
Backups (project exports as `.ndjson.gz`) go to `Documents\AmCAT backups`.

Layout: `launcher/` (C#), `native/` (Caddyfile, run_amcat.py), `engine/` (WSL rootfs Dockerfile), `installer/`
(NSIS, per-user install, uninstaller asks whether to delete the data), `build.sh` (builds it all on Linux).

Status: unsigned prototype; Windows SmartScreen warns. Plan: https://claude.ai/artifact/5dDJ8Vr7dCzw92X6ojjAXM
