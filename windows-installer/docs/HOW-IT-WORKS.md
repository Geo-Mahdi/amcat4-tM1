# How it works

## Parts

```
AmCAT-Setup.exe (NSIS, per user)
  └─ %LOCALAPPDATA%\Programs\AmCAT
       AmCAT.exe                    launcher: tray app, .NET Framework 4.8
       runtime\elasticsearch\       Elasticsearch 8.18.4 for Windows, bundled Java (machine-learning binaries removed)
       runtime\python\              embeddable Python 3.12 + AmCAT's dependencies (Windows wheels)
       runtime\caddy\caddy.exe      web server
       app\backend\                 AmCAT 4.2.11 server source (amcat4 package, templates, package metadata)
       app\ui\                      AmCAT web app (built with pnpm/vite)
       app\Caddyfile, run_amcat.py
       engine\amcat-engine.tar.gz   Linux engine for the WSL route (Debian + Docker Engine + compose stack)
```

Data lives in `%LOCALAPPDATA%\AmCAT`:

| Folder | Content |
| --- | --- |
| `data\elasticsearch`, `data\snapshots` | simple route: the search index with all projects |
| `wsl-engine\` | Linux engine: its virtual disk (`ext4.vhdx`) with containers and data |
| `logs\` | `launcher.log`, `elasticsearch.log`, `amcat-server.log`, `web.log` |
| `route.txt` | `simple`, `wsl`, `docker`, `rancher` or `podman`; written by the setup page "How should AmCAT run?", changed by More... |
| `docker\` | Docker, Rancher and Podman Desktop routes: copy of the compose file and the `.env` the launcher writes |

## Simple route

The launcher starts three programs, hidden, in a Windows *job object* (so they always end with the launcher):

1. **Elasticsearch** (`elasticsearch.bat`) with `-E` settings: single node, security off, machine learning off, disk
   watermarks off, `http.host` and `transport.host` = `127.0.0.1`, data under `%LOCALAPPDATA%`. Heap 2 GB on PCs with
   16 GB or more, else 1 GB. The launcher waits until `/_cluster/health` is not red.
2. **AmCAT server**: `python.exe app\run_amcat.py <port>`. This does what `amcat4 run` does (check Elasticsearch,
   migrate system indices) but listens on `127.0.0.1` instead of `0.0.0.0`, so the Windows firewall does not ask.
   Settings by environment: `amcat4_elastic_host`, `amcat4_host`, `amcat4_auth=no_auth`.
3. **Caddy** with `app\Caddyfile`: serves the web app and passes `/api` to the server, bound to `127.0.0.1`,
   admin endpoint and automatic HTTPS off.

Ports: web 80 (else 8080, 8081, 8180, ...), server 5000 (else 5001, ...), search 9200 (else 9201, ...).
The launcher checks which ports are free before every start. A timer notices when one of the programs stops by itself.

## Linux engine (WSL route)

`engine/Dockerfile` builds a Debian 12 root filesystem with systemd, Docker Engine and the compose plugin
(`iptables-legacy`), plus:

- `/opt/amcat/docker-compose.yml`: the AmCAT 4.2.11 compose file with the web port bound to `127.0.0.1`, no port 443,
  no profiles, pinned versions in `/opt/amcat/.env`;
- `/usr/local/bin/amcatctl`: `configure`, `start`, `stop`, `status`, `logs`, `testdata`, `backup`, `diag`;
- `vm.max_map_count=262144` for Elasticsearch, set at boot;
- `/etc/wsl.conf`: systemd on, default user root, Windows PATH not appended.

The launcher imports it with `wsl --import AmCAT %LOCALAPPDATA%\AmCAT\wsl-engine <tar> --version 2`, keeps the distro
alive with a hidden `sleep infinity` process while AmCAT runs, and calls `amcatctl` through `wsl.exe -d AmCAT`.
If WSL is missing it runs `wsl --install --no-distribution` elevated (one UAC prompt), then asks for a restart and
continues after it through the `RunOnce` registry key. No Docker Desktop, so no Docker Desktop licence question.

## Docker Desktop, Rancher Desktop and Podman Desktop routes

One code path for three apps. It uses the app's command line tool: `docker.exe` from Docker Desktop, `docker.exe` from
Rancher Desktop (`resources\resources\win32\bin`, engine dockerd/moby) or `podman.exe` (`C:\Program Files\RedHat\Podman`),
falling back to PATH. Compose files use full image names (`docker.io/...`) so Podman does not ask for a registry. The launcher copies `app\docker-compose.yml` (same stack as in the Linux engine: web bound to `127.0.0.1`,
pinned 4.2.11 and Elasticsearch 8.18.4) to `%LOCALAPPDATA%\AmCAT\docker`, writes `.env` there (port, URL, heap
1 GB or 2 GB from 16 GB RAM), and runs `docker compose -p amcat ... pull`, `up -d`, then waits for `/api/config`.

- Docker Desktop missing: the window shows **Download Docker Desktop** and the licence note. Nothing is installed.
- Installed but not running: it starts `Docker Desktop.exe` or `Rancher Desktop.exe`, or for Podman runs
  `podman machine init` (first time) and `podman machine start`; then waits up to 5 minutes for `info`.
- `compose version` must work; otherwise a plain message says how to set up Compose.
- `vm.max_map_count=262144` is set best-effort: a privileged `busybox` container (Docker, Rancher) or
  `podman machine ssh sudo sysctl` (Podman).
- Podman runs rootless inside its machine, so the web port starts at 8080 instead of 80.
- Stop: `docker compose stop`. Test data: `docker exec amcat4 amcat4 create-test-index`. Backup: over HTTP as in the
  other routes. Diagnostics include `docker version`, `compose ps -a` and the last log lines.
- Uninstall with "delete data": `docker compose -p amcat down -v` and `podman compose -p amcat down -v` (containers and
  volumes `amcat_*`); without "delete data" only `down` (volumes stay).

## Why five routes

- Containers need Linux, so any container route on Windows needs WSL2 (Docker Desktop uses it too), and turning WSL on
  needs an administrator and a restart. That is the hardest step for the target users.
- The current AmCAT (Elasticsearch) runs fine natively, so the simple route avoids that step.
- The PostgreSQL version of AmCAT uses ParadeDB `pg_search`, which has no Windows build; porting it would take weeks.
  So that version will need the Linux engine, or a plain-PostgreSQL search fallback.
- Some users and IT departments already run Docker Desktop, Rancher Desktop or Podman Desktop and prefer the official
  containers. Rancher and Podman Desktop are free alternatives without paid seats. Docker Desktop is not
  the default because of its licence (paid for large organisations and government bodies) and because a broken Docker
  Desktop is a common cause of failed AmCAT installs.

## Gotchas found while building

- The `amcat4` 4.2.11 wheel lists only `amcat4` and `amcat4.api` as packages, so subpackages are missing.
  The installer therefore ships the source tree plus the wheel's `dist-info` (needed by `importlib.metadata.version`).
- `questionary` is a dependency in `pyproject.toml` but missing from `uv.lock` at 4.2.11.
- `python-magic` needs `libmagic`; on Windows the installer uses `python-magic-bin`, which bundles it.
- `amcat4 run` binds `0.0.0.0`; hence `run_amcat.py`.
- The project download endpoint returns gzip data; backups are saved as `.ndjson.gz`.
- `wsl.exe` prints UTF-16 unless `WSL_UTF8=1` is set.
- The NSIS installer is 32-bit, so it must call `%WINDIR%\Sysnative\wsl.exe`.
