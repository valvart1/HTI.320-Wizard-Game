#!/bin/bash
# Copies what Unity generates in the Kinect laptop's project
# (C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandArena) back into this Mac mirror, so it can be
# versioned and opened elsewhere without running the build steps first:
#   Assets/Arena and Assets/Quest: all *.meta files, the scenes, materials, meshes, settings, the generated textures
#   and masks
#   ProjectSettings/ (all of it), Packages/manifest.json + packages-lock.json
# Code, shaders and downloaded assets are never pulled: the Mac copy is the source of truth for those
# (edit here, then Tools/push-arena.sh). .meta files in the mirror whose asset no longer exists are removed.
# Usage: Tools/pull-arena.sh
set -euo pipefail

mirror="$(cd "$(dirname "$0")/.." && pwd)"
host="kinect-laptop"
ssh_opts=(-o BatchMode=yes)

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

echo "== packing on $host"
ssh "${ssh_opts[@]}" "$host" "New-Item -ItemType Directory -Force C:/kinect/tmp/arena | Out-Null"
scp -q "${ssh_opts[@]}" "$mirror/Tools/arena-pack.ps1" "$host:C:/kinect/tmp/arena/arena-pack.ps1"
ssh "${ssh_opts[@]}" "$host" "powershell -NoProfile -ExecutionPolicy Bypass -File C:\\kinect\\tmp\\arena\\arena-pack.ps1" | tr -d '\r'
scp -q "${ssh_opts[@]}" "$host:C:/kinect/tmp/arena/arena-pull.tgz" "$tmp/arena-pull.tgz"
mkdir "$tmp/x"
tar -xzf "$tmp/arena-pull.tgz" -C "$tmp/x"

echo "== updating $mirror"
mkdir -p "$mirror/Assets/Arena" "$mirror/Assets/Quest" "$mirror/ProjectSettings" "$mirror/Packages"
rsync -a --itemize-changes "$tmp/x/Assets/" "$mirror/Assets/" | grep -v '^\.' | sed 's/^/   /' | tail -n 40 || true
rsync -a --delete --exclude='.DS_Store' "$tmp/x/ProjectSettings/" "$mirror/ProjectSettings/"
cp "$tmp/x/Packages/"*.json "$mirror/Packages/"

# Drop .meta files whose asset is gone from the mirror (deleted or renamed files).
find "$mirror/Assets/Arena" "$mirror/Assets/Quest" -name '*.meta' | while read -r meta; do
    if [ ! -e "${meta%.meta}" ]; then
        echo "   removing orphan ${meta#$mirror/}"
        rm -f "$meta"
    fi
done
echo "== done"
