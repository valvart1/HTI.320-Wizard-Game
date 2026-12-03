#!/bin/bash
# Brings the Kinect laptop's copy of the project (C:\Users\Magnus\Desktop\wizard_game) up to date with this Mac:
#   kinect/KinectCheck, src, tools, unity/KinectWand -> wizard_game\kinect\...   mirrored: changed files are
#                    copied, files deleted here are deleted there (bin\, obj\ and .vs\ on the laptop are left alone)
#   kinect/*.md, kinect/.gitignore, kinect/recordings -> wizard_game\kinect\...  copied, nothing is deleted
#                    (recordings made on the laptop stay)
#   unity/WandArena + unity/WandDemo: only README.md, QUEST-README.md, CREDITS.md, .gitignore and WandArena's
#                    Tools\ (copied)
#   kinect/tools/*.ps1 and *.cmd -> C:\kinect\tools   (where the laptop runs its helper scripts from)
#   "Start Wizard Game.cmd" (next to this kinect folder) -> wizard_game\
# The Unity projects' own files (Assets, Packages, ProjectSettings, Library) and wizard_game\builds are never
# touched: Unity generates part of them on the laptop. Tools/push-arena.sh and tools/push-demo.sh copy code
# into the Unity projects, pull-arena.sh and pull-demo.sh bring the generated files back. See kinect/LAPTOP.md.
#
# Usage: kinect/tools/sync-laptop.sh [--dry-run]
#   --dry-run   only list what would be copied or deleted
set -euo pipefail

dry=""
case "${1:-}" in
    "") ;;
    --dry-run) dry="-DryRun" ;;
    -h|--help) sed -n '2,15p' "$0"; exit 0 ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
esac

kinect_dir="$(cd "$(dirname "$0")/.." && pwd)"
project_dir="$(dirname "$kinect_dir")"
host="kinect-laptop"
laptop_project='C:\Users\Magnus\Desktop\wizard_game'
ssh_opts=(-o BatchMode=yes)

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

# --- runs on the laptop: unpack, then copy each part with robocopy
cat > "$tmp/sync-laptop.ps1" <<'PS1'
param([Parameter(Mandatory = $true)][string]$Project, [switch]$DryRun)
$ErrorActionPreference = 'Stop'
$Project = [IO.Path]::GetFullPath($Project)
$kinect = Join-Path $Project 'kinect'
$files = Join-Path $PSScriptRoot 'files'
if (Test-Path $files) { Remove-Item -Recurse -Force $files }
New-Item -ItemType Directory -Force $files | Out-Null
tar -xzf (Join-Path $PSScriptRoot 'sync.tgz') -C $files
if ($LASTEXITCODE -ne 0) { throw "tar failed (exit code $LASTEXITCODE)" }

$common = @('/XD', 'bin', 'obj', '.vs', '/XF', '.DS_Store', '/NJH', '/NJS', '/NDL', '/NP', '/NS', '/R:1', '/W:1')
if ($DryRun) { $common += '/L' }   # list only

# robocopy <from> <to> [file names] [options]; it prints one line per copied or deleted file.
function Copy-Part([string]$From, [string]$To, [string[]]$Options) {
    robocopy $From $To @Options @common | Where-Object { $_.Trim() } | ForEach-Object { '  ' + $_.Trim() }
    if ($LASTEXITCODE -ge 8) { throw "robocopy $From -> $To failed (exit code $LASTEXITCODE)" }   # below 8 = ok
}

foreach ($dir in 'KinectCheck', 'src', 'tools', 'unity\KinectWand') {
    Copy-Part "$files\kinect\$dir" "$kinect\$dir" @('/MIR')
}
Copy-Part "$files\kinect\recordings" "$kinect\recordings" @('/E')
Copy-Part "$files\kinect" $kinect @('*.md', '.gitignore')
Copy-Part "$files\kinect\unity\WandArena" "$kinect\unity\WandArena" @('README.md', 'QUEST-README.md', 'CREDITS.md', '.gitignore')
Copy-Part "$files\kinect\unity\WandArena\Tools" "$kinect\unity\WandArena\Tools" @('/E')
Copy-Part "$files\kinect\unity\WandDemo" "$kinect\unity\WandDemo" @('README.md', '.gitignore')
Copy-Part "$files\kinect\tools" 'C:\kinect\tools' @('*.ps1', '*.cmd')
Copy-Part $files $Project @('Start Wizard Game.cmd')
exit 0
PS1

echo "== packing $project_dir"
cd "$project_dir"
COPYFILE_DISABLE=1 tar -czf "$tmp/sync.tgz" \
    --exclude bin --exclude obj --exclude .vs --exclude .DS_Store --exclude .last-push --exclude kinect/recordings/class \
    'Start Wizard Game.cmd' kinect/*.md kinect/.gitignore kinect/KinectCheck kinect/src kinect/tools kinect/recordings \
    kinect/unity/KinectWand kinect/unity/WandArena/README.md kinect/unity/WandArena/QUEST-README.md \
    kinect/unity/WandArena/CREDITS.md \
    kinect/unity/WandArena/.gitignore kinect/unity/WandArena/Tools kinect/unity/WandDemo/README.md \
    kinect/unity/WandDemo/.gitignore

echo "== syncing to $host:$laptop_project ${dry:+(dry run: nothing is changed)}"
ssh "${ssh_opts[@]}" "$host" "New-Item -ItemType Directory -Force C:/kinect/tmp/sync-laptop | Out-Null"
scp -q "${ssh_opts[@]}" "$tmp/sync.tgz" "$tmp/sync-laptop.ps1" "$host:C:/kinect/tmp/sync-laptop/"
ssh "${ssh_opts[@]}" "$host" "powershell -NoProfile -ExecutionPolicy Bypass -File C:\\kinect\\tmp\\sync-laptop\\sync-laptop.ps1 -Project $laptop_project $dry" | tr -d '\r'
echo "== done"
