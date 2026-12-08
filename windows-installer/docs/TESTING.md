# Testing

## Tested (8 December 2026, in a Linux cloud machine)

- Simple route, same files as in the setup but with Linux builds of Elasticsearch, Python and Caddy:
  Elasticsearch 8.18.4 starts without its machine-learning binaries; the AmCAT server starts with `run_amcat.py`;
  Caddy serves the web app and `/api`; `/api/config` answers (`api_version 4.2.11`, `no_auth`); test data loads with
  `python -m amcat4 create-test-index`; the project list and the project export (`/api/index/{id}/download`) work.
- Linux engine: the image builds; booted with systemd in a container, Docker Engine starts, `amcatctl status` and
  `configure` work, and `docker compose config` shows the port bound to `127.0.0.1` and the memory setting.
  The AmCAT images could not be pulled there (Docker Hub rate limit), so the full stack inside the engine is untested.
- Launcher and setup: compile without errors (`dotnet build`, `makensis`).
- Docker, Rancher and Podman Desktop routes (0.4.0): code only. They use the same compose file as the Linux engine;
  not run against a real Docker, Rancher or Podman Desktop.

## Not tested yet

Everything on real Windows. Test PC available: Windows 11 Education (build 26300), 28 GB, user without administrator
rights, no WSL, no Docker.

## Windows test checklist

Setup page:

- [ ] "How should AmCAT run?" shows five choices, Simple ticked; a reinstall preselects the route in use

Simple route:

- [ ] Join script produces a file with the checksum in `setup/SHA256SUMS.txt`
- [ ] Setup runs without administrator; shortcuts and uninstall entry appear
- [ ] First start: search engine, server and web start; browser opens <http://localhost>
- [ ] No Windows firewall prompt appears
- [ ] Load test data; the project shows in the browser
- [ ] Back up now writes `.ndjson.gz` files to `Documents\AmCAT backups`
- [ ] Close window: AmCAT keeps running in the tray; Quit stops all programs (no `java.exe` left)
- [ ] Port 80 taken (e.g. by another web server): AmCAT moves to 8080
- [ ] Restart the launcher: data is still there
- [ ] Uninstall, keep data; reinstall: projects are back
- [ ] Uninstall, delete data: `%LOCALAPPDATA%\AmCAT` is gone

Linux engine:

- [ ] More... > Change how AmCAT runs > Linux engine: Turn on WSL asks for an administrator, then restart
- [ ] After the restart AmCAT continues, imports the engine and downloads the images
- [ ] AmCAT opens in the browser; test data and backup work
- [ ] Switch back to the simple route works; uninstall with "delete data" removes the `AmCAT` distro

Docker Desktop route (on a PC with Docker Desktop):

- [ ] Without Docker Desktop: the window shows "Docker Desktop is not installed" and the Download button
- [ ] Docker Desktop installed but closed: AmCAT starts it and waits
- [ ] Images download, AmCAT opens in the browser; test data and backup work
- [ ] Stop stops the containers; uninstall with "delete data" removes the `amcat_*` volumes

Rancher Desktop and Podman Desktop routes:

- [ ] Rancher Desktop with dockerd (moby): AmCAT starts at <http://localhost>; with containerd AmCAT explains the setting
- [ ] Podman Desktop: first start runs `podman machine init`; AmCAT opens at <http://localhost:8080>
- [ ] Podman without Compose: AmCAT explains how to set it up
