#!/bin/bash
# Runs the player a builder built in its PRIVATE copy on the Kinect laptop for a few seconds (small window,
# muted, quits by itself) and prints the [WandArena] / [Quest] lines and any exception from Player.log.
# The quick answer to "does my part work when the game runs?", without touching the real project or build.
#
# Usage: Tools/quest-smoke.sh <builder-name> [seconds] [player arguments...]
#   first:   Tools/quest-check.sh <builder-name> --method QuestBuild.Scene     (builds <copy>\Build\WandArena.exe)
#   then:    Tools/quest-smoke.sh gameplay 150 -quest-autopilot -quest-length short   (the autopilot plays a short quest after the title)
#            Tools/quest-smoke.sh fx 15                                        (just start, look for exceptions)
# Exit code 0 = the player reached "[WandArena] Ready" and logged no exception. It never stops a running game:
# if a WandArena.exe is already running it waits two minutes for it and then gives up.
set -euo pipefail
builder="${1:?usage: quest-smoke.sh <builder-name> [seconds] [player arguments...]}"
shift
seconds=20
if [ $# -gt 0 ] && [[ "$1" =~ ^[0-9]+$ ]]; then seconds="$1"; shift; fi
[[ "$builder" =~ ^[a-z0-9][a-z0-9-]{0,30}$ ]] || { echo "builder name must be lower-case letters, digits or '-': $builder" >&2; exit 2; }
mirror="$(cd "$(dirname "$0")/.." && pwd)"
host="kinect-laptop"
ssh_opts=(-o BatchMode=yes -o ConnectTimeout=20 -o ServerAliveInterval=10 -o ServerAliveCountMax=6)
stage="C:/kinect/tmp/quest-check/$builder"
ssh "${ssh_opts[@]}" "$host" "New-Item -ItemType Directory -Force $stage | Out-Null"
scp -q "${ssh_opts[@]}" "$mirror/Tools/quest-smoke.ps1" "$mirror/Tools/desktop-check.ps1" "$host:$stage/"
player_args=""
[ $# -gt 0 ] && player_args="-PlayerArgs '$*'"
set +e
ssh "${ssh_opts[@]}" "$host" "powershell -NoProfile -ExecutionPolicy Bypass -File $stage/quest-smoke.ps1 -Builder $builder -Seconds $seconds $player_args" | tr -d '\r'
code="${PIPESTATUS[0]}"
set -e
exit "$code"
