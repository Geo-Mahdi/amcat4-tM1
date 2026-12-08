# AmCAT for Windows: user guide

## What you need

- Windows 10 (22H2) or Windows 11, 64-bit.
- At least 4 GB of memory (8 GB or more is better) and about 2 GB of free disk space, plus room for your documents.
- No administrator rights for the normal (simple) route.
- Only for routes 3 to 5: Docker Desktop, Rancher Desktop or Podman Desktop, installed by you (see below).

## Install

1. Get the `setup` folder from this repository and double-click **Join setup file.cmd**. When it says *Done*, press a key.
2. Double-click **AmCAT-Setup-0.4.0.exe**.
   - The file is not signed yet, so Windows may show **"Windows protected your PC"**. Click **More info**, then **Run anyway**.
3. Click **Next**. The page **How should AmCAT run?** offers five choices:
   - **Simple (recommended)**: directly on Windows. Nothing else to install, no administrator, no restart.
   - Under *Advanced, only if you need it*:
     - **Linux engine (WSL)**: needs an administrator once and a restart (see below).
     - **Docker Desktop**, **Rancher Desktop** or **Podman Desktop**: only if you already have that app (see below).
   If you are not sure, keep **Simple**.
4. Click **Install**, then **Finish** (leave "Start AmCAT now" ticked).

AmCAT installs for you only, in `%LOCALAPPDATA%\Programs\AmCAT`, with a shortcut on the desktop and in the Start menu.

## First start

The AmCAT window opens and shows what it is doing:

1. *Checking this PC* (memory, disk space).
2. *Starting the search engine*: about half a minute.
3. *Starting the AmCAT server*.
4. *AmCAT is running*: your browser opens <http://localhost>. If port 80 is taken, AmCAT picks another one,
   for example <http://localhost:8080>; the window shows the address.

Login is switched off, because only this PC can reach AmCAT.

To try AmCAT with example data: **More... > Load test data (State of the Union speeches)**, then refresh the browser.

## Every day

- **Open AmCAT**: the button in the window, the tray icon (bottom right, near the clock) or the desktop shortcut.
- **Closing the window** keeps AmCAT running in the tray. To stop it: **Stop**, or **Quit** in the tray menu.
- **Start AmCAT when I log in**: under **More...** (off by default).

## Back up your projects

Click **Back up now**. Every project is exported to `Documents\AmCAT backups\<date and time>` as an
`.ndjson.gz` file, the standard AmCAT project export. Import such a file in AmCAT to restore a project, on this PC or on
any AmCAT server.

## Change the route later

**More... > Change how AmCAT runs** lists the five routes; the ticked one is in use. Projects do not move between routes
by themselves: click **Back up now** before switching, and import the backup files afterwards.

## The Linux engine (WSL), optional

With this route AmCAT runs to running in containers inside its own small Linux.
You need this only for special cases now, and later for the PostgreSQL version of AmCAT.

- If WSL is not on yet, AmCAT shows **Turn on WSL**. Windows asks for an administrator: click Yes, or ask someone with an
  administrator account to type their password. Then click **Restart the PC now**. After the restart AmCAT continues by
  itself.
- The first start downloads AmCAT's containers (about 1 GB).
- Projects do not move between the routes by themselves. Click **Back up now** before switching, and import the backup
  files afterwards.
- To go back: **More... > Change how AmCAT runs > Simple**.

## Docker Desktop, Rancher Desktop or Podman Desktop, optional

With these routes AmCAT runs the official AmCAT containers (the same as on a server) in an app you already have.
They work the same way; only the app differs:

- **Docker Desktop**: see the licence note below.
- **Rancher Desktop** (free): in Rancher Desktop, **Preferences > Container Engine** must be **dockerd (moby)**.
- **Podman Desktop** (free): Compose must be set up in Podman Desktop (it offers this under Settings or Extensions).
  The first start prepares Podman's Linux system, which takes a few minutes. AmCAT uses <http://localhost:8080> here.

For Docker Desktop:

- Install Docker Desktop yourself from docker.com, with the **.exe installer**, and start it once. Its licence is free for
  personal use, education and small organisations; organisations with 250 or more staff or more than $10 million
  revenue, and government bodies, need a paid Docker subscription. AmCAT's setup never installs it for you.
- If the app is missing, AmCAT shows a **Download** button for it. If it is installed but not running, AmCAT starts it
  and waits.
- The first start downloads AmCAT's containers (about 1 GB).
- Your data is kept in volumes named `amcat_...` inside the app. Uninstalling AmCAT with "delete data" removes them.
- If the containers stay at "created" or Docker says "Engine stopped", Docker itself is broken: restart Docker Desktop or
  the PC, or reinstall Docker Desktop. Or switch to **Simple**. The same holds for Rancher and Podman Desktop.

## Uninstall

Windows **Settings > Apps > AmCAT > Uninstall**. The uninstaller asks:
*"Also delete all AmCAT data on this PC?"*

- **No**: the data stays in `%LOCALAPPDATA%\AmCAT`; a new install finds it again.
- **Yes**: the data is deleted, including the Linux engine and the Docker volumes if you used them.

Backups in `Documents\AmCAT backups` are never deleted.

## When something goes wrong

The window says in plain words what went wrong. Common cases:

| You see | What to do |
| --- | --- |
| "Windows protected your PC" | More info, then Run anyway (the file is not signed yet) |
| "The search engine did not start" | Close other programs to free memory, then Start. Antivirus software can also block Java; ask IT |
| "This PC has too little memory" | Use an AmCAT server of your organisation instead |
| "Your organisation has blocked WSL" (Linux engine only) | Switch back to the simple route, or send IT the page [FOR-IT-DEPARTMENTS.md](FOR-IT-DEPARTMENTS.md) |
| "Docker/Rancher/Podman Desktop is not installed" or "not working" | Install or restart that app, or switch to Simple under More... |
| "Rancher Desktop has no docker command" | Rancher Desktop: Preferences > Container Engine > dockerd (moby) |
| "Podman Desktop has no compose support" | Set up Compose in Podman Desktop, then Start |
| Anything else | **More... > Copy diagnostic report**, paste it into an email to the AmCAT team |

Log files are in `%LOCALAPPDATA%\AmCAT\logs` (**More... > Open log folder**).
