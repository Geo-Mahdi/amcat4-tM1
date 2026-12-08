# AmCAT for Windows: information for IT departments

## What the setup changes

- Installs for the current user only: `%LOCALAPPDATA%\Programs\AmCAT` (about 1.3 GB unpacked).
- Writes data and logs to `%LOCALAPPDATA%\AmCAT`.
- Creates shortcuts on the desktop and in the user's Start menu, and an uninstall entry under
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\AmCAT`.
- Optional: `HKCU\...\Run\AmCAT` when the user chooses "Start AmCAT when I log in".
- Needs **no administrator rights** and installs **no services, drivers or Windows features** (simple route).

## Network

- All programs listen on `127.0.0.1` only: web (80 or the next free of 8080, 8081, 8180), AmCAT server (5000+),
  Elasticsearch (9200+, transport 9300+). Nothing is reachable from other machines; no firewall rule is needed.
- Outbound internet is not needed for the simple route. The Linux engine and the Docker Desktop route download container images from Docker Hub
  (`ccsamsterdam/amcat4_*`) and `docker.elastic.co` on first start.
- Login is switched off (`no_auth`), which is acceptable only because of the localhost binding.

## Programs that run

`AmCAT.exe` (launcher), `java.exe` (Elasticsearch, from the bundled JDK), `python.exe` (AmCAT server), `caddy.exe`
(web server), all from the install folder. Antivirus or application control (AppLocker, WDAC) must allow them.
The files are **not code-signed yet**.

## Silent install and removal

```
AmCAT-Setup-0.4.0.exe /S                                     (route: simple, or the one chosen before)
"%LOCALAPPDATA%\Programs\AmCAT\Uninstall AmCAT.exe" /S      (keeps the user's data)
```

## Linux engine (optional, WSL route)

Only when the user chooses it: needs WSL2 (`Microsoft-Windows-Subsystem-Linux` and `VirtualMachinePlatform`),
virtualisation enabled in the firmware, and Intune/Group Policy that allows WSL (`AllowWSL`) and custom distributions.
The launcher runs `wsl --install --no-distribution` elevated once, then imports a distro named `AmCAT` for the user.
It uses Docker Engine (Apache-2.0) inside that distro; **Docker Desktop is not used**, so no Docker Desktop licence is
needed. See [Microsoft's WSL settings for Intune](https://learn.microsoft.com/en-us/windows/wsl/intune).

To preset the route for a silent install, write `simple`, `wsl`, `docker`, `rancher` or `podman` to `%LOCALAPPDATA%\AmCAT\route.txt`
before running the setup.

## Docker Desktop, Rancher Desktop, Podman Desktop (optional routes)

Only when the user chooses it. The setup does **not** install Docker Desktop or accept its licence. Docker Desktop is
free for personal use, education and small organisations; organisations with 250 or more employees or more than
$10 million annual revenue, and government entities, need a paid Docker subscription. AmCAT uses the `docker` CLI of
the installed Docker Desktop with compose project `amcat`; images come from Docker Hub (`ccsamsterdam/amcat4_*`,
`busybox`) and `docker.elastic.co`. Web port bound to `127.0.0.1`.

Rancher Desktop (SUSE) and Podman Desktop (Red Hat) are free, open-source (Apache-2.0) alternatives with no paid seats.
AmCAT needs Rancher Desktop's engine set to dockerd (moby), or Podman with Compose set up. Like Docker Desktop, both use
WSL2 and need an administrator to install. The setup installs neither.

## Contact

AmCAT team, Societal Analytics Lab, VU Amsterdam.
