#!/bin/bash
# Builds the AmCAT Windows setup on Linux. The setup holds both routes: the simple route (runs directly
# on Windows, no WSL) and the Linux engine for WSL (a Debian rootfs with Docker Engine, used only when chosen).
# Needs: curl, unzip, python3 + pip, uv, node + pnpm (via npx), dotnet 8 SDK, makensis, docker.
# Behind a TLS-inspecting proxy set BUILD_CA=<ca bundle> and BASE_IMAGE=<debian:bookworm mirror>.
# Usage: windows-installer/build.sh <path to ccs-amsterdam/amcat4 checkout at the release tag> [version]
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
SRC="$(cd "$1" && pwd)"; VERSION="${2:-0.4.0}"
ES_VERSION=8.18.4; PY_VERSION=3.12.10; CADDY_VERSION=2.10.2
DOTNET="${DOTNET:-dotnet}"
W="$HERE/dist/work"; STAGE="$HERE/dist/stage"; rm -rf "$W" "$STAGE"; mkdir -p "$W" "$STAGE/runtime" "$STAGE/app/backend"

# downloads
curl -fsSL -o "$W/es.zip" "https://artifacts.elastic.co/downloads/elasticsearch/elasticsearch-$ES_VERSION-windows-x86_64.zip"
curl -fsSL -o "$W/py.zip" "https://www.python.org/ftp/python/$PY_VERSION/python-$PY_VERSION-embed-amd64.zip"
curl -fsSL -o "$W/caddy.zip" "https://github.com/caddyserver/caddy/releases/download/v$CADDY_VERSION/caddy_${CADDY_VERSION}_windows_amd64.zip"

# Elasticsearch, without the machine-learning binaries (ML is switched off; saves 170 MB)
unzip -q "$W/es.zip" -d "$W" && mv "$W/elasticsearch-$ES_VERSION" "$STAGE/runtime/elasticsearch"
rm -rf "$STAGE/runtime/elasticsearch/modules/x-pack-ml/platform"

# Caddy web server
mkdir -p "$STAGE/runtime/caddy" && unzip -q "$W/caddy.zip" caddy.exe -d "$STAGE/runtime/caddy"

# Python (embeddable) + AmCAT dependencies as Windows wheels, pinned by AmCAT's uv.lock
unzip -q "$W/py.zip" -d "$STAGE/runtime/python"
printf 'python312.zip\r\n.\r\nLib\\site-packages\r\n..\\..\\app\\backend\r\nimport site\r\n' > "$STAGE/runtime/python/python312._pth"
cp -r "$SRC/backend" "$W/be"; cp "$SRC/uv.lock" "$W/be/" 2>/dev/null || true
(cd "$W/be" && uv export --frozen --no-dev --no-hashes --no-emit-project --format requirements-txt) | grep -vE '^\s*#' \
  | grep -v "sys_platform != 'win32'" | sed 's/ *;.*//; s/^python-magic==.*/python-magic-bin==0.4.14/' > "$W/req.txt"
echo questionary >> "$W/req.txt"   # in pyproject but missing from uv.lock at 4.2.11
pip install -q --target "$STAGE/runtime/python/Lib/site-packages" --platform win_amd64 --python-version 3.12 \
  --implementation cp --only-binary=:all: -r "$W/req.txt"

# AmCAT backend from source (the 4.2.11 wheel misses subpackages) + package metadata for importlib
cp -r "$SRC/backend/amcat4" "$SRC/backend/templates" "$STAGE/app/backend/"
pip wheel -q --no-deps -w "$W/wheel" "$SRC/backend"
(cd "$W/wheel" && unzip -q -o amcat4-*.whl 'amcat4-*.dist-info/*' -d "$STAGE/app/backend")
find "$STAGE/app/backend" -name __pycache__ -prune -exec rm -rf {} +
cp "$HERE/native/run_amcat.py" "$HERE/native/Caddyfile" "$HERE/native/docker-compose.yml" "$STAGE/app/"

# web app
cp -r "$SRC/frontend" "$W/fe" && (cd "$W/fe" && npx -y pnpm@9 install --frozen-lockfile && npx -y pnpm@9 build)
cp -r "$W/fe/dist" "$STAGE/app/ui"

# Linux engine for the WSL route
echo "$VERSION" > "$HERE/engine/rootfs/etc/amcat-engine-version"
SECRET=(); [ -n "${BUILD_CA:-}" ] && SECRET=(--secret "id=ca,src=$BUILD_CA")
docker build --network host "${SECRET[@]}" ${https_proxy:+--build-arg https_proxy=$https_proxy} \
  --build-arg BASE="${BASE_IMAGE:-debian:bookworm}" -t "amcat-engine:$VERSION" "$HERE/engine"
mkdir -p "$STAGE/engine"; cid=$(docker create "amcat-engine:$VERSION" /bin/true)
docker export "$cid" | gzip -6 > "$STAGE/engine/amcat-engine.tar.gz"; docker rm "$cid" >/dev/null

# launcher + setup
"$DOTNET" build -c Release "$HERE/launcher" -p:Version="$VERSION"
cp "$HERE/launcher/bin/Release/net48/AmCAT.exe" "$HERE/launcher/bin/Release/net48/AmCAT.exe.config" "$STAGE/"
(cd "$HERE/installer" && makensis -V2 -DVERSION="$VERSION" -DSTAGE="$STAGE" amcat-setup.nsi)
mv "$HERE/installer/AmCAT-Setup-$VERSION.exe" "$HERE/dist/"
sha256sum "$HERE/dist/AmCAT-Setup-$VERSION.exe"
