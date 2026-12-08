# Building the setup file

Everything is built on Linux (tested on Ubuntu 24.04).

## Requirements

`curl`, `unzip`, Python 3 with `pip` and [`uv`](https://docs.astral.sh/uv/), Node.js (pnpm is fetched with `npx`),
the .NET 8 SDK (it builds the .NET Framework 4.8 launcher on Linux through reference-assembly packages), `makensis`
(NSIS 3) and Docker (for the Linux engine).

## Build

```bash
git clone --branch v4.2.11 https://github.com/ccs-amsterdam/amcat4 ../amcat4
./build.sh ../amcat4 0.4.0
# result: dist/AmCAT-Setup-0.4.0.exe
```

Behind a TLS-inspecting proxy: `BUILD_CA=/path/to/ca-bundle.crt BASE_IMAGE=<mirror of debian:bookworm> ./build.sh ...`
(the CA is passed as a Docker build secret and does not end up in the engine).

## What `build.sh` does

1. Downloads Elasticsearch 8.18.4 for Windows, embeddable Python 3.12.10 and Caddy 2.10.2.
2. Removes Elasticsearch's machine-learning binaries (machine learning is switched off; saves 170 MB).
3. Installs AmCAT's dependencies as Windows wheels (`pip --platform win_amd64`), pinned by AmCAT's `uv.lock`, with
   `python-magic-bin` instead of `python-magic` and `questionary` added.
4. Copies the AmCAT server source and its package metadata; builds the web app with pnpm.
5. Builds the Linux engine with Docker and exports it as `amcat-engine.tar.gz`.
6. Builds `AmCAT.exe` with `dotnet build` and packs everything with `makensis`.

## Splitting for GitHub

```bash
cd setup && split -b 45M -d -a 2 ../dist/AmCAT-Setup-0.4.0.exe AmCAT-Setup-0.4.0.exe.part
sha256sum ../dist/AmCAT-Setup-0.4.0.exe | sed 's|.*/||; s|^|&|' > SHA256SUMS.txt
```

A GitHub release (up to 2 GB per file) is the better place for the setup file once releases can be made.

## Change the AmCAT version

Use another AmCAT tag in step 1 of the build, and change `AMCAT4_VERSION` in `engine/rootfs/opt/amcat/.env`. For a
new Elasticsearch version change `ES_VERSION` in `build.sh` and `ELASTIC_VERSION` in the engine `.env`.
