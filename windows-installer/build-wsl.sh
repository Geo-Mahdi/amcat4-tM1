#!/bin/bash
# Builds the AmCAT Windows setup on Linux: engine rootfs (docker), launcher (dotnet), setup (makensis).
# Usage: windows-installer/build.sh [version]   Output: windows-installer/dist/AmCAT-Setup-<version>.exe
# Behind a TLS-inspecting proxy, set BUILD_CA=<ca bundle> and BASE_IMAGE=<debian:bookworm mirror>.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
VERSION="${1:-0.1.0}"
DOTNET="${DOTNET:-dotnet}"
STAGE="$HERE/dist/stage"; rm -rf "$STAGE"; mkdir -p "$STAGE/engine"
echo "$VERSION" > "$HERE/engine/rootfs/etc/amcat-engine-version"
SECRET=(); [ -n "${BUILD_CA:-}" ] && SECRET=(--secret "id=ca,src=$BUILD_CA")
docker build --network host "${SECRET[@]}" ${https_proxy:+--build-arg https_proxy=$https_proxy} \
  --build-arg BASE="${BASE_IMAGE:-debian:bookworm}" -t "amcat-engine:$VERSION" "$HERE/engine"
cid=$(docker create "amcat-engine:$VERSION" /bin/true)
docker export "$cid" | gzip -6 > "$STAGE/engine/amcat-engine.tar.gz"; docker rm "$cid" >/dev/null
"$DOTNET" build -c Release "$HERE/launcher-wsl" -p:Version="$VERSION"
cp "$HERE/launcher-wsl/bin/Release/net48/AmCAT.exe" "$HERE/launcher-wsl/bin/Release/net48/AmCAT.exe.config" "$STAGE/"
(cd "$HERE/installer" && makensis -V2 -DVERSION="$VERSION" -DSTAGE="$STAGE" amcat-setup-wsl.nsi)
mv "$HERE/installer/AmCAT-Setup-$VERSION.exe" "$HERE/dist/"
sha256sum "$HERE/dist/AmCAT-Setup-$VERSION.exe"
