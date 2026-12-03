#!/bin/bash
# Copies the files Unity generates in the Kinect laptop's project
# (C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandDemo) back into the Mac mirror kinect/unity/WandDemo,
# so they can be versioned:
#   Assets/Demo: the scene (*.unity), materials (*.mat), other *.asset files and all *.meta files
#   ProjectSettings/ (all of it)
#   Packages/manifest.json
# Code (*.cs) is never pulled: the Mac copy is the source of truth, edit it there and run push-demo.sh.
# .meta files in the mirror whose asset no longer exists are removed.
# Usage: kinect/tools/pull-demo.sh
set -euo pipefail

kinect_dir="$(cd "$(dirname "$0")/.." && pwd)"
mirror="$kinect_dir/unity/WandDemo"
host="kinect-laptop"
project="C:/Users/Magnus/Desktop/wizard_game/kinect/unity/WandDemo"
ssh_opts=(-o BatchMode=yes)

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

echo "== fetching from $host:$project"
scp -q -p -r "${ssh_opts[@]}" "$host:$project/Assets/Demo" "$tmp/Demo"
scp -q -p -r "${ssh_opts[@]}" "$host:$project/ProjectSettings" "$tmp/ProjectSettings"
scp -q -p "${ssh_opts[@]}" "$host:$project/Packages/manifest.json" "$tmp/manifest.json"

mkdir -p "$mirror/Assets/Demo" "$mirror/ProjectSettings" "$mirror/Packages"
rsync -a --prune-empty-dirs --itemize-changes \
    --include='*/' --include='*.meta' --include='*.unity' --include='*.mat' --include='*.asset' --exclude='*' \
    "$tmp/Demo/" "$mirror/Assets/Demo/"
rsync -a --itemize-changes --exclude='.DS_Store' "$tmp/ProjectSettings/" "$mirror/ProjectSettings/"
cp "$tmp/manifest.json" "$mirror/Packages/manifest.json"

# Drop .meta files whose asset is gone from the mirror (deleted or renamed scripts).
find "$mirror/Assets/Demo" -name '*.meta' | while read -r meta; do
    if [ ! -e "${meta%.meta}" ]; then
        echo "removing orphan $meta"
        rm -f "$meta"
    fi
done
echo "== done: $mirror"
