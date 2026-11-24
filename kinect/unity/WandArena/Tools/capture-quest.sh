#!/bin/bash
# Runs Tools/capture-quest.ps1 on the Kinect laptop (an autopilot run of the quest in the built player, full
# screen 1280x720, a screenshot of every beat) and copies the screenshots and Player.log back to the Mac.
# Usage: Tools/capture-quest.sh [--fake] <tag> [-- <capture-quest.ps1 / fake-quest.ps1 options>]
#   --fake  instead runs Tools/fake-quest.ps1 in the laptop's desktop session: fake mode (no bridge), keys and
#           mouse pressed like a tester would (wrong spell, misses, Enter, F2, R), window captures of each step;
#           it starts the game with -quest-no-title (no title, the quest at the lantern). The autopilot run plays the
#           title itself (it draws the circle)
#   e.g. Tools/capture-quest.sh run1
#        Tools/capture-quest.sh mistakes -- -PlayerArgs "-quest-autopilot -quest-autopilot-mistakes"
#        Tools/capture-quest.sh fps -- -NoShots -PlayerArgs "-quest-autopilot -arena-volume 0"
# Output: Screenshots/capture/quest-<tag>/ inside the mirror. Exit code = the capture script's.
set -euo pipefail
script=capture-quest.ps1
if [ "${1:-}" = "--fake" ]; then script=fake-quest.ps1; shift; fi
tag="${1:?usage: capture-quest.sh <tag> [-- options]}"
shift
[ "${1:-}" = "--" ] && shift
mirror="$(cd "$(dirname "$0")/.." && pwd)"
out="$mirror/Screenshots/capture/quest-$tag"
host="kinect-laptop"
ssh_opts=(-o BatchMode=yes)
# An option with spaces is wrapped in double quotes for the laptop (a --fake option must not contain spaces).
options=""
for arg in "$@"; do
    case "$arg" in
        *" "*) options="$options \"$arg\"" ;;
        *) options="$options $arg" ;;
    esac
done
ssh "${ssh_opts[@]}" "$host" "New-Item -ItemType Directory -Force C:/kinect/tmp/quest | Out-Null"
scp -q "${ssh_opts[@]}" "$mirror/Tools/$script" "$mirror/Tools/desktop-check.ps1" "$host:C:/kinect/tmp/quest/"
set +e
if [ "$script" = fake-quest.ps1 ]; then
    # Keys and mouse only reach the game from inside the desktop session.
    ssh "${ssh_opts[@]}" "$host" "powershell -NoProfile -ExecutionPolicy Bypass -File C:\\kinect\\tools\\run-in-desktop.ps1 -Exe 'C:\\Windows\\System32\\WindowsPowerShell\\v1.0\\powershell.exe' -Arguments '-NoProfile -ExecutionPolicy Bypass -File C:\\kinect\\tmp\\quest\\fake-quest.ps1 -Tag $tag $options' -TimeoutSec 900" | tr -d '\r'
else
    ssh "${ssh_opts[@]}" "$host" "powershell -NoProfile -ExecutionPolicy Bypass -File C:\\kinect\\tmp\\quest\\capture-quest.ps1 -Tag $tag $options" | tr -d '\r'
fi
code="${PIPESTATUS[0]}"
set -e
rm -rf "$out" && mkdir -p "$out"
scp -q -r "${ssh_opts[@]}" "$host:C:/kinect/tmp/quest/capture/$tag/*" "$out/" || true
echo "== copied to $out: $(ls "$out" | wc -l | tr -d ' ') file(s)"
exit "$code"
