#!/bin/bash
# Copies a Windows player built on the Mac to the Kinect laptop (INTEGRATOR; QUEST-SPEC-ACTS-2-3.md section 10).
# By default it goes to C:\Users\Magnus\Desktop\wizard_game\builds\WandArena-next, which the launcher never starts,
# so the game the launcher starts (builds\WandArena) is only replaced when you say so with --live.
#
# Usage: Tools/deploy-laptop.sh [--from <folder> | --copy <builder>] [--live] [--start] [--dry-run]
#   --from <folder>   the player folder (WandArena.exe, WandArena_Data, ...). Default: the real project's Windows
#                     build, <repo>/builds/WandArena (QuestBuild.Scene or QuestBuild.BuildWindows writes it there)
#   --copy <builder>  the Windows player in a builder's private copy, <scratch>/<builder>/WandArena/Build
#                     (Tools/mac-check.sh <builder> --method QuestBuild.BuildWindows builds it)
#   --live            deploy to builds\WandArena, the folder the launcher (Start Wizard Game.cmd) starts. Only with
#                     this switch; without it the target is builds\WandArena-next
#   --start           afterwards start it in the laptop's desktop session (the Kinect needs that session):
#                     -next: its "start-next.cmd" (the bridge if it is not running, then this player full-screen at
#                     1280 x 720 with -quest-box wizard -quest-keypad on, like the launcher); --live: the launcher
#                     itself. The launcher (Start Wizard Game.cmd) reaches the laptop through kinect/tools/sync-laptop.sh,
#                     not through this script
#   --dry-run         every check and the archive, then print what would be done; no ssh, nothing on the laptop
#
# It refuses (exit 1, nothing copied) when:
#   - Tools/mac-setup.sh --check fails: a script GUID of Quest.unity or Arena.unity does not resolve (the arena would
#     lose WandInput and ArduinoLink in the player); with --copy also that copy's own GUID check
#   - the folder is not a 64-bit Windows Unity player (WandArena.exe PE32+ x86-64, WandArena_Data, UnityPlayer.dll,
#     MonoBleedingEdge)
#   - the laptop is offline, or a WandArena.exe from the target folder is running there
# On the laptop (Tools/deploy-laptop.ps1, copied there with the archive): the player is unpacked next to the target,
# the target becomes <target>.bak (an older .bak is deleted), the new one takes its place, DEPLOYED.txt in it says
# what was deployed. Going back: rename <target>.bak to <target>.
set -euo pipefail

source "$(dirname "$0")/mac-common.sh"

from=""
copy=""
live=0
start_it=0
dry=0
while [ $# -gt 0 ]; do
    case "$1" in
        --from) from="${2:?--from needs a folder}"; shift ;;
        --copy) copy="${2:?--copy needs a builder name}"; shift ;;
        --live) live=1 ;;
        --start) start_it=1 ;;
        --dry-run) dry=1 ;;
        -h|--help) sed -n '2,32p' "$0"; exit 0 ;;
        *) echo "unknown argument: $1" >&2; exit 2 ;;
    esac
    shift
done
[ -z "$from" ] || [ -z "$copy" ] || { echo "--from and --copy exclude each other" >&2; exit 2; }

host="kinect-laptop"
root_win='C:\Users\Magnus\Desktop\wizard_game'
target="WandArena-next"
[ "$live" = 0 ] || target="WandArena"
project="$MAC_MIRROR"
if [ -n "$copy" ]; then
    project="$(mac_scratch_root)/$copy/WandArena"
    from="$project/Build"
fi
[ -n "$from" ] || from="$(cd "$MAC_MIRROR/../../.." && pwd)/builds/WandArena"
[ -d "$from" ] || mac_die "no player folder $from (build one: QuestBuild.BuildWindows)"
from="$(cd "$from" && pwd)"

# ---- 1. the scenes' script GUIDs (spec 10: never deploy a player built while this fails)
echo "== GUID check of the real project (Tools/mac-setup.sh --check)"
"$MAC_TOOLS/mac-setup.sh" --check > "$(mktemp)" 2>&1 || mac_die "Tools/mac-setup.sh --check fails: not deploying (run it to see why)"
echo "   GUID CHECK OK"
if [ "$project" != "$MAC_MIRROR" ]; then
    python3 "$MAC_TOOLS/mac-guid-check.py" "$project" --quiet > /dev/null 2>&1 \
        || mac_die "the GUID check of $project fails (python3 Tools/mac-guid-check.py $project): not deploying"
    echo "   GUID check of the copy $project: OK"
fi

# ---- 2. is it a Windows x86-64 Unity player?
exe="$from/WandArena.exe"
[ -f "$exe" ] || mac_die "no WandArena.exe in $from"
kind=$(file -b "$exe")
case "$kind" in *PE32+*x86-64*) ;; *) mac_die "WandArena.exe is not a 64-bit Windows program: $kind" ;; esac
for part in WandArena_Data/globalgamemanagers UnityPlayer.dll MonoBleedingEdge; do
    [ -e "$from/$part" ] || mac_die "the player in $from lacks $part"
done
built=$(stat -f '%Sm' -t '%Y-%m-%d %H:%M' "$exe")
size=$(du -sh "$from" | cut -f1)
echo "== player $from ($size, built $built)"

# ---- 3. the archive, with a note of what it is
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
commit=$(git -C "$MAC_MIRROR" rev-parse --short HEAD 2>/dev/null || echo "?")
changed=$(git -C "$MAC_MIRROR" status --porcelain 2>/dev/null | wc -l | tr -d ' ')
{
    echo "Deployed $(date '+%Y-%m-%d %H:%M') from the Mac by Tools/deploy-laptop.sh"
    echo "Player built $built in $from"
    echo "Project $project"
    echo "Git $commit with $changed changed file(s) in the working tree"
    echo "GUID check: OK (Tools/mac-setup.sh --check)"
} > "$tmp/DEPLOYED.txt"
printf '@echo off\r\nrem Starts this player like the launcher does (Start Wizard Game.cmd), for a test of builds\\%s.\r\nrem Not while another WandArena.exe runs: only one program can listen on UDP 5065.\r\ntasklist /fi "imagename eq WandArena.exe" | find /i "WandArena.exe" >nul && (echo WandArena.exe is already running: close it first & exit /b 1)\r\ntasklist /fi "imagename eq WandBridge.exe" | find /i "WandBridge.exe" >nul || start "WandBridge - Kinect" "%%~dp0..\\WandBridge\\WandBridge.exe" run --swipe-from-rest\r\ntimeout /t 2 /nobreak >nul\r\nstart "" "%%~dp0WandArena.exe" -screen-fullscreen 1 -screen-width 1280 -screen-height 720 -quest-box wizard -quest-keypad on -quest-box-health\r\nexit /b 0\r\n' "$target" > "$tmp/start-next.cmd"
COPYFILE_DISABLE=1 tar -czf "$tmp/player.tgz" --exclude='.DS_Store' --exclude='*_BurstDebugInformation_DoNotShip' \
    -C "$from" . -C "$tmp" DEPLOYED.txt start-next.cmd
echo "== archive $(du -h "$tmp/player.tgz" | cut -f1) ($(tar -tzf "$tmp/player.tgz" | wc -l | tr -d ' ') entries)"

remote_dir='C:/kinect/tmp/deploy'
ps_args="-Archive C:\\kinect\\tmp\\deploy\\player.tgz -Root '$root_win' -Target $target"
[ "$live" = 0 ] || ps_args="$ps_args -Live"
[ "$start_it" = 0 ] || ps_args="$ps_args -Start"
if [ "$dry" = 1 ]; then
    echo "== --dry-run: would now"
    echo "   ssh -o ConnectTimeout=8 $host \"echo up\""
    echo "   scp player.tgz Tools/deploy-laptop.ps1 $host:$remote_dir/"
    echo "   ssh $host powershell -NoProfile -ExecutionPolicy Bypass -File C:\\kinect\\tmp\\deploy\\deploy-laptop.ps1 $ps_args"
    echo "   -> $root_win\\builds\\$target (the old one kept as $target.bak)"
    echo "== RESULT: DRY RUN OK"
    exit 0
fi

# ---- 4. the laptop
ssh -o ConnectTimeout=8 -o BatchMode=yes "$host" "echo up" > /dev/null 2>&1 \
    || mac_die "the laptop ($host) does not answer: nothing deployed"
ssh -o BatchMode=yes "$host" "New-Item -ItemType Directory -Force $remote_dir | Out-Null"
echo "== copying to $host:$remote_dir"
scp -q -o BatchMode=yes "$tmp/player.tgz" "$MAC_TOOLS/deploy-laptop.ps1" "$host:$remote_dir/"
set +e
ssh -o BatchMode=yes "$host" "powershell -NoProfile -ExecutionPolicy Bypass -File C:\\kinect\\tmp\\deploy\\deploy-laptop.ps1 $ps_args" | tr -d '\r'
code="${PIPESTATUS[0]}"
set -e
[ "$code" = 0 ] || mac_die "the laptop refused or failed (exit code $code): see above"
echo "== RESULT: OK | builds\\$target on $host"
