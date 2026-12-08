# AmCAT for Windows: one-click installer (prototype)

A setup file that installs [AmCAT 4](https://github.com/ccs-amsterdam/amcat4) on a Windows PC for people who have
never used a terminal. No commands to type. Setup asks which of five routes to use; the default needs no Docker,
no administrator rights and no restart.

> **Status: prototype 0.4.0, 8 December 2026.** It builds cleanly, and its parts were tested on Linux, but it is not
> yet tested end to end on Windows. The setup file is **not signed**, so Windows SmartScreen shows a warning.
> It is not an official AmCAT release.

## Download and install

The setup file is in [`setup/`](setup/), split into parts because GitHub accepts files up to 100 MB only.

1. Download the whole `setup` folder (or clone this repository).
2. Double-click **`Join setup file.cmd`**. It joins the parts into `AmCAT-Setup-0.4.0.exe` (537 MB).
   The SHA-256 checksum is in [`setup/SHA256SUMS.txt`](setup/SHA256SUMS.txt).
3. Double-click **`AmCAT-Setup-0.4.0.exe`**. If Windows says "Windows protected your PC", click **More info**, then
   **Run anyway**. Click **Next**, choose how AmCAT should run (keep **Simple** if unsure), then **Install** and **Finish**.
4. AmCAT starts and opens in your browser at <http://localhost> after about a minute.

Details, with what to do when something goes wrong: [docs/USER-GUIDE.md](docs/USER-GUIDE.md).

## What it does

The setup asks which route to use (page "How should AmCAT run?"). You can change it later in AmCAT under
**More... > Change how AmCAT runs**.

| Route | How AmCAT runs | You need | Licence note |
| --- | --- | --- | --- |
| **1. Simple** (default, recommended) | Directly on Windows: Elasticsearch 8.18.4 with its own Java, the AmCAT 4.2.11 server on embedded Python 3.12, the web app served by Caddy | Nothing else. No administrator, no restart | None |
| 2. Linux engine (WSL) | Official AmCAT containers on Docker Engine inside AmCAT's own small Linux on WSL2 | An administrator once to turn on WSL, then a restart | None (Docker Engine is Apache-2.0) |
| 3. Docker Desktop | Official AmCAT containers in your Docker Desktop | Docker Desktop, installed by you | Free for personal use, education and small organisations; organisations with 250+ staff or $10M+ revenue and government bodies need a paid Docker subscription |
| 4. Rancher Desktop | Official AmCAT containers in your Rancher Desktop (engine set to dockerd/moby) | Rancher Desktop, installed by you | Free and open source (Apache-2.0) |
| 5. Podman Desktop | Official AmCAT containers in your Podman machine, through `podman compose` | Podman Desktop with Compose set up, installed by you | Free and open source (Apache-2.0) |

Routes 3 to 5 use one compose file ([native/docker-compose.yml](native/docker-compose.yml)), the same stack as in the
Linux engine. The setup never installs Docker, Rancher or Podman Desktop and never accepts a licence for you. If the
chosen app is missing, AmCAT shows a **Download** button, and you can always switch back to Simple.

Why five: Simple is friendliest today. The Linux engine is needed later, because the PostgreSQL version of AmCAT uses
ParadeDB `pg_search`, which has no Windows build. Routes 3 to 5 are for people who already have one of those apps.

In all routes AmCAT listens on `127.0.0.1` only (nobody else on the network can reach it) with login switched off.
A tray icon (bottom right) keeps AmCAT running when the window is closed and offers Open, Start, Stop, Back up and Quit.

How it is built inside: [docs/HOW-IT-WORKS.md](docs/HOW-IT-WORKS.md).

## Documentation

- [docs/USER-GUIDE.md](docs/USER-GUIDE.md): install, use, back up, switch routes, uninstall, troubleshooting
- [docs/HOW-IT-WORKS.md](docs/HOW-IT-WORKS.md): architecture, ports, folders, design choices, known gotchas
- [docs/FOR-IT-DEPARTMENTS.md](docs/FOR-IT-DEPARTMENTS.md): what the installer changes on a PC, silent install, policies for WSL
- [docs/BUILD.md](docs/BUILD.md): how to build the setup file from source on Linux
- [docs/TESTING.md](docs/TESTING.md): what has been tested and the test checklist for Windows
- [docs/ROADMAP.md](docs/ROADMAP.md): next steps (signing, updates, PostgreSQL, CI) and open questions
- [docs/THIRD-PARTY.md](docs/THIRD-PARTY.md): bundled software and its licences

## Repository layout

```
setup/       the setup file in parts, join scripts, checksum
launcher/    AmCAT.exe: tray app in C# (.NET Framework 4.8, ships with Windows 10 and 11)
native/      files for the simple route: Caddyfile (web server), run_amcat.py (starts the AmCAT server on 127.0.0.1);
             docker-compose.yml for the Docker, Rancher and Podman Desktop routes
engine/      the Linux engine for WSL: Dockerfile and files for a Debian rootfs with Docker Engine and amcatctl
installer/   NSIS script for the per-user setup and uninstaller
build.sh     builds everything on Linux
docs/        documentation
```

Made by the AmCAT team, Societal Analytics Lab, VU Amsterdam.
