#!/bin/bash
# Copies the WandArena mirror to the Kinect laptop's Unity project
# C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandArena:
#   kinect/unity/KinectWand              -> Assets/KinectWand   (the receiver scripts, always the latest)
#   kinect/unity/WandArena/Assets/Arena  -> Assets/Arena        (only files changed since the last push)
#   kinect/unity/WandArena/Assets/Quest  -> Assets/Quest        (the same)
#   kinect/unity/WandArena/Packages/manifest.json, Tools/*.ps1  -> Packages/, Tools/
# and then optionally runs Unity in batch mode inside the laptop's desktop session.
#
# Usage: Tools/push-arena.sh [--all] [--method Class.Method]... [--log name]
#   --all       copy every file, not just the ones changed since the last push
#   --method    run this editor method after copying (repeatable, run in order, stops at the first failure),
#               e.g. --method ArenaBuild.All   (setup + textures + meshes + materials + scene + player build)
# ProjectSettings are owned by the laptop project (ArenaProjectSetup writes them); pull-arena.sh mirrors them back.
# Files deleted on the Mac are NOT deleted on the laptop; remove those by hand (ssh kinect-laptop ...).
# The receiver scripts' .meta files go too and replace the laptop's: run Tools/mac-setup.sh --compare-laptop
# BEFORE the first push after the .meta files were written on the Mac (kinect/unity/KinectWand/README.md).
set -euo pipefail

all=0
methods=()
while [ $# -gt 0 ]; do
    case "$1" in
        --all) all=1 ;;
        --method) methods+=("$2"); shift ;;
        -h|--help) sed -n '2,14p' "$0"; exit 0 ;;
        *) echo "unknown argument: $1" >&2; exit 2 ;;
    esac
    shift
done

mirror="$(cd "$(dirname "$0")/.." && pwd)"
wand="$mirror/../KinectWand"
host="kinect-laptop"
project="C:/Users/Magnus/Desktop/wizard_game/kinect/unity/WandArena"
stamp="$mirror/Tools/.last-push"
ssh_opts=(-o BatchMode=yes)

[ -d "$wand/Scripts" ] || { echo "missing $wand/Scripts" >&2; exit 1; }

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
touch "$tmp/now"

# Changed files (or everything), as one tar: far faster than scp -r for many small files.
cd "$mirror"
if [ "$all" = 1 ] || [ ! -f "$stamp" ]; then
    find Assets/Arena Assets/Quest Packages/manifest.json Tools -type f ! -name '.DS_Store' ! -name '.last-push' > "$tmp/list"
else
    find Assets/Arena Assets/Quest Packages/manifest.json Tools -type f -newer "$stamp" ! -name '.DS_Store' ! -name '.last-push' > "$tmp/list"
fi
count=$(wc -l < "$tmp/list" | tr -d ' ')
echo "== pushing $count file(s) + KinectWand to $host:$project"
COPYFILE_DISABLE=1 tar -czf "$tmp/arena-push.tgz" -T "$tmp/list"
# KinectWand goes to Assets/KinectWand: pack it separately with the right prefix.
mkdir -p "$tmp/kw/Assets" && cp -R "$wand" "$tmp/kw/Assets/KinectWand"
find "$tmp/kw" -name '.DS_Store' -delete
COPYFILE_DISABLE=1 tar -czf "$tmp/arena-kw.tgz" -C "$tmp/kw" Assets

ssh "${ssh_opts[@]}" "$host" "New-Item -ItemType Directory -Force C:/kinect/tmp/arena | Out-Null"
scp -q "${ssh_opts[@]}" "$tmp/arena-push.tgz" "$tmp/arena-kw.tgz" "$mirror/Tools/arena-unity.ps1" "$host:C:/kinect/tmp/arena/"
# (Without the Test-Path check a missing project folder would unpack everything into the ssh home folder.)
ssh "${ssh_opts[@]}" "$host" "if (-not (Test-Path $project)) { 'missing $project'; exit 1 }; cd $project; tar -xzf C:/kinect/tmp/arena/arena-kw.tgz; tar -xzf C:/kinect/tmp/arena/arena-push.tgz; if (\$LASTEXITCODE -ne 0) { exit 1 }; 'extracted'" | tr -d '\r'
mv "$tmp/now" "$stamp"

for method in ${methods[@]+"${methods[@]}"}; do
    log="C:\\kinect\\tmp\\arena\\unity-${method//./-}.log"
    echo "== Unity: $method"
    set +e
    ssh "${ssh_opts[@]}" "$host" "powershell -NoProfile -ExecutionPolicy Bypass -File C:\\kinect\\tmp\\arena\\arena-unity.ps1 -Method $method -Log $log" | tr -d '\r'
    code="${PIPESTATUS[0]}"
    set -e
    if [ "$code" != "0" ]; then
        echo "!! $method failed (exit code $code). Full log: $log on $host" >&2
        exit "$code"
    fi
done
echo "== done"
