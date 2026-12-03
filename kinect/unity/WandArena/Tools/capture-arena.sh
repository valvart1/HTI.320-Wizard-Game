#!/bin/bash
# Runs Tools/capture-arena.ps1 on the Kinect laptop (inside its desktop session) and copies the screenshots
# and logs back to the Mac.
# Usage: Tools/capture-arena.sh <tag> [<local output folder>] [-- <capture-arena.ps1 options>]
#   e.g. Tools/capture-arena.sh run1 ../shots -- -ExtraArgs "-arena-quality 2"
#        Tools/capture-arena.sh fps ../shots -- -NoShots              (clean fps numbers: no window captures)
#        Tools/capture-arena.sh fake ../shots -- -NoSender -QuitAfter 14
# Default output folder: Screenshots/capture/<tag> inside the mirror. Exit code = the capture script's.
set -euo pipefail
tag="${1:?usage: capture-arena.sh <tag> [out-folder] [-- options]}"
shift
out="$(cd "$(dirname "$0")/.." && pwd)/Screenshots/capture/$tag"
if [ $# -gt 0 ] && [ "$1" != "--" ]; then out="$1/$tag"; shift; fi
[ "${1:-}" = "--" ] && shift
host="kinect-laptop"
ssh_opts=(-o BatchMode=yes)
# Pass the options on; one with spaces (-ExtraArgs "-arena-quality 2") is wrapped in \" for the laptop
# (plain double quotes would be eaten when Windows PowerShell hands the string to powershell.exe).
options=""
for arg in "$@"; do
    case "$arg" in
        *" "*) options="$options \\\"$arg\\\"" ;;
        *) options="$options $arg" ;;
    esac
done
set +e
ssh "${ssh_opts[@]}" "$host" "powershell -NoProfile -ExecutionPolicy Bypass -File C:\\kinect\\tools\\run-in-desktop.ps1 -Exe 'C:\\Windows\\System32\\WindowsPowerShell\\v1.0\\powershell.exe' -Arguments '-NoProfile -ExecutionPolicy Bypass -File C:\\Users\\Magnus\\Desktop\\wizard_game\\kinect\\unity\\WandArena\\Tools\\capture-arena.ps1 -Tag $tag $options' -TimeoutSec 300" | tr -d '\r'
set -e
mkdir -p "$out"
scp -q "${ssh_opts[@]}" "$host:C:/kinect/tmp/arena/capture/$tag-*" "$out/"
echo "== copied to $out"
ls "$out"
