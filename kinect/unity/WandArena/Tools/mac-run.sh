#!/bin/bash
# Builds and runs a macOS player of the game on the Mac: the Mac's counterpart of Tools/quest-smoke.sh
# (INTEGRATOR; QUEST-SPEC-ACTS-2-3.md section 10). From a builder's private copy (Tools/mac-check.sh) or from the
# real project. The Windows player is never touched.
#
# Usage: Tools/mac-run.sh <builder|real> [--build | --scene] [--own | --all] [--window] [--sound] [--seconds <s>]
#                         [--log <file>] [--fake-box [</abs/link>]] [--] [player arguments...]
#   <builder>    the private copy of Tools/mac-check.sh <builder>; real = this mirror (the real project)
#   --build      build the player first. A builder's copy: Tools/mac-check.sh <builder> --method
#                QuestBuildMac.SceneAndMac (sync, compile, the quest scene, the player; --own/--all as there).
#                real: Tools/mac-setup.sh (sync and GUID check), then QuestBuildMac.BuildMac (the scene as it is).
#                Without --build or --scene the player is built only if <project>/BuildMac/WandArena.app is missing.
#   --scene      real: rebuild the quest scene too (QuestBuildMac.SceneAndMac). A builder's copy: as --build.
#   --window     a 960 x 540 window (-screen-fullscreen 0); the default is -batchmode: no window, the log only.
#                The game loop, the director and the autopilot all run in -batchmode, but it renders nothing (every
#                picture is black) and its screen is always 640 x 480 (4:3; -screen-width is ignored there). The aim
#                and the plank's drop zone are in screen space, so at 4:3 the trouble and stuck runs place the plank
#                at another moment than on the laptop (16:9). So use --window for screenshots, for the level tour and
#                for the reference runs of gate step 6 (Tools/reference/compare-act1.py); -batchmode for quick checks.
#                The size is in pixels: on a Retina screen the window is 480 x 270 points, and macOS centres it.
#                Tools/mac-window-guard.swift watches it and stops the player if its window ever reaches into the
#                left quarter of the screen (MAC_RUN_KEEP_LEFT=0.25; 0 = no guard), so it never hides what is there.
#                -quest-level-tour resizes the window to 1280 x 720 pixels (640 x 360 points) by itself.
#   --sound      do not add -arena-mute
#   --seconds    stop the player after this long (default 300)
#   --log <file> also copy Player.log there
#   --fake-box   talk to the fake box (Tools/fake-box/fake-box.py, started separately) instead of a board: adds
#                -arduino-port <link> (default <scratch>/fake-box/port, the fake box's default) and starts the
#                player with Tools/fake-box/pty-modem-shim.c's dylib (built here on first use), without which Mono's
#                serial port cannot open a pseudo-terminal. Add -quest-box wizard -quest-keypad on yourself.
#   player arguments, e.g. -quest-autopilot -quest-autopilot-mistakes (QUEST-README.md, "Player switches")
# Prints the [WandArena], [Quest] and exception lines of Player.log, then one RESULT line. Exit code 0 = no
# exception, and with -quest-autopilot "[Quest] AUTOPILOT DONE" (without it, running until --seconds is fine).
# The Player.log of each run stays in <scratch>/<builder|real>/runs/<run>/ (Tools/mac-common.sh).
set -euo pipefail

source "$(dirname "$0")/mac-common.sh"

usage() { sed -n '2,34p' "$0"; }
name=""
build=0
scene=0
mode=()
window=0
sound=0
seconds=300
copy_log=""
fake_box=""
player_args=()
while [ $# -gt 0 ]; do
    case "$1" in
        --build) build=1 ;;
        --scene) build=1; scene=1 ;;
        --own|--all) mode=("$1") ;;
        --window) window=1 ;;
        --sound) sound=1 ;;
        --seconds) seconds="${2:?--seconds needs a number}"; shift ;;
        --log) copy_log="${2:?--log needs a file}"; shift ;;
        --fake-box) fake_box="$(mac_scratch_root)/fake-box/port"
                    if [ $# -gt 1 ] && [ "${2#/}" != "$2" ]; then fake_box="$2"; shift; fi ;;   # an absolute path
        -h|--help) usage; exit 0 ;;
        --) shift; player_args+=("$@"); break ;;
        -*) if [ -n "$name" ]; then player_args+=("$1"); else echo "unknown option: $1" >&2; exit 2; fi ;;
        *) if [ -z "$name" ]; then name="$1"; else player_args+=("$1"); fi ;;
    esac
    shift
done
[ -n "$name" ] || { usage >&2; exit 2; }
[[ "$name" =~ ^[a-z0-9][a-z0-9-]{0,30}$ ]] || { echo "name must be 'real' or a builder name (lower-case letters, digits, '-'): $name" >&2; exit 2; }

root="$(mac_scratch_root)"
if [ "$name" = "real" ]; then project="$MAC_MIRROR"; else project="$root/$name/WandArena"; fi
app="$project/BuildMac/WandArena.app"
mac_require_editor "$MAC_MIRROR"

# ---- 1. the player
[ -d "$app" ] || build=1
if [ "$build" = 1 ]; then
    if [ "$name" = "real" ]; then
        setup=$("$MAC_TOOLS/mac-setup.sh" 2>&1) || { echo "$setup"; mac_die "Tools/mac-setup.sh failed: no player is built"; }
        echo "$setup" | grep -E '^!!|GUID CHECK|WandInput and ArduinoLink' || true
        method=QuestBuildMac.BuildMac
        [ "$scene" = 0 ] || method=QuestBuildMac.SceneAndMac
        mkdir -p "$root/real/runs"
        log="$root/real/runs/build-$(date +%m%d-%H%M%S).log"
        trap mac_unlock_all EXIT
        mac_lock "$(mac_lock_key "$project")" "mac-run real (build)"
        echo "== building the Mac player in the real project: -executeMethod $method"
        MAC_TIMEOUT=2400
        mac_unity "$project" "$log" -executeMethod "$method"
        mac_unlock_all
        mac_log_summary "$log" > "$log.summary"
        grep -vE '^   \[Quest(Level|LevelLighting|LevelRenderer|GestureIcons|WandModel|FxAssets|HudSkin|FxBuilder|GameplayBuilder)\]' "$log.summary" || true
        echo "   unity exit code $MAC_UNITY_CODE after $MAC_UNITY_SECONDS s (log: $log)"
        [ "$MAC_UNITY_CODE" = 0 ] && [ "$MAC_ERRORS" = 0 ] || mac_die "the Mac player build failed"
    else
        "$MAC_TOOLS/mac-check.sh" "$name" ${mode[@]+"${mode[@]}"} --method QuestBuildMac.SceneAndMac \
            | grep -vE '^   \[Quest(Level|LevelLighting|LevelRenderer|GestureIcons|WandModel|FxAssets|HudSkin|FxBuilder|GameplayBuilder)\]|^   removed' \
            || mac_die "the build in the copy of '$name' failed (Tools/mac-check.sh $name --last)"
    fi
fi
[ -d "$app" ] || mac_die "no player at $app"
exe=$(find "$app/Contents/MacOS" -type f -perm -u+x | head -n 1)
[ -n "$exe" ] || mac_die "no executable in $app/Contents/MacOS"
# The scenes in the player must find their scripts (the arena's WandInput and ArduinoLink above all).
python3 "$MAC_TOOLS/mac-guid-check.py" "$project" --quiet > "$(mktemp)" || mac_die "the GUID check of $project fails: python3 Tools/mac-guid-check.py $project"

# ---- 2. the run
run="$(date +%m%d-%H%M%S)-$$"
dir="$root/$name/runs/$run"
mkdir -p "$dir"
log="$dir/Player.log"
args=(-logFile "$log")
own_size=0
for arg in ${player_args[@]+"${player_args[@]}"}; do [ "$arg" = "-screen-width" ] && own_size=1; done
if [ "$window" = 1 ]; then
    args+=(-screen-fullscreen 0)
    [ "$own_size" = 1 ] || args+=(-screen-width 960 -screen-height 540)
else
    args+=(-batchmode)    # (its screen is 640 x 480 whatever -screen-width says: see --window above)
fi
[ "$sound" = 1 ] || args+=(-arena-mute)
[ -z "$fake_box" ] || args+=(-arduino-port "$fake_box")
args+=(${player_args[@]+"${player_args[@]}"})
autopilot=0
for arg in ${player_args[@]+"${player_args[@]}"}; do [ "$arg" = "-quest-autopilot" ] && autopilot=1; done

# A window must stay clear of the left of the screen: the guard (compiled once) stops the player otherwise.
keep_left="${MAC_RUN_KEEP_LEFT:-0.25}"
guard=""
if [ "$window" = 1 ] && [ "$keep_left" != 0 ]; then
    guard="$root/mac-window-guard"
    if [ ! -x "$guard" ] || [ "$MAC_TOOLS/mac-window-guard.swift" -nt "$guard" ]; then
        swiftc -O -o "$guard" "$MAC_TOOLS/mac-window-guard.swift" 2>&1 | tail -n 5 \
            || true
        [ -x "$guard" ] || mac_die "could not build the window guard (swiftc, Xcode command line tools); MAC_RUN_KEEP_LEFT=0 runs without it"
    fi
fi

# The fake box's pseudo-terminal needs the modem-line shim (Tools/fake-box/pty-modem-shim.c), for this player only.
shim=""
if [ -n "$fake_box" ]; then
    shim="$root/pty-modem-shim.dylib"
    if [ ! -f "$shim" ] || [ "$MAC_TOOLS/fake-box/pty-modem-shim.c" -nt "$shim" ]; then
        clang -arch arm64 -arch x86_64 -dynamiclib -O2 -Wall -o "$shim" "$MAC_TOOLS/fake-box/pty-modem-shim.c" 2>&1 | tail -n 5 || true
        [ -f "$shim" ] || mac_die "could not build $shim (clang, Xcode command line tools)"
    fi
    [ -L "$fake_box" ] || [ -e "$fake_box" ] || echo "   (no fake box at $fake_box yet: the player keeps retrying every 3 s)"
fi

echo "== mac-run '$name': $(basename "$exe") ${args[*]}$([ -n "$shim" ] && echo "  (with $(basename "$shim"))")"
start=$(date +%s)
if [ -n "$shim" ]; then
    DYLD_INSERT_LIBRARIES="$shim" "$exe" "${args[@]}" > "$dir/stdout.txt" 2>&1 &
else
    "$exe" "${args[@]}" > "$dir/stdout.txt" 2>&1 &
fi
pid=$!
guard_pid=""
if [ -n "$guard" ]; then "$guard" "$pid" "$keep_left" > "$dir/window.txt" 2>&1 & guard_pid=$!; fi
trap 'kill "$pid" 2>/dev/null || true' INT TERM
timed_out=0
while kill -0 "$pid" 2>/dev/null; do
    sleep 1
    if [ $(( $(date +%s) - start )) -ge "$seconds" ]; then
        timed_out=1
        kill "$pid" 2>/dev/null || true
        sleep 3
        kill -9 "$pid" 2>/dev/null || true
        wait "$pid" 2>/dev/null || true
        break
    fi
done
code=0
[ "$timed_out" = 1 ] || wait "$pid" || code=$?
elapsed=$(( $(date +%s) - start ))
guarded=0
if [ -n "$guard_pid" ]; then
    wait "$guard_pid" 2>/dev/null || guarded=$?
    sed 's/^/   /' "$dir/window.txt" | awk 'NR <= 3'
    [ "$guarded" = 3 ] && echo "!! the window guard stopped the player: its window reached into the left of the screen"
fi
[ -f "$log" ] || mac_die "the player wrote no log ($log); its output: $(tail -n 5 "$dir/stdout.txt")"
[ -z "$copy_log" ] || cp "$log" "$copy_log"

# awk, not head: head would close the pipe after 200 lines and pipefail + set -e would end the script before its RESULT
{ grep -E '^\[WandArena\]|^\[Quest|^\[ArduinoLink\]|[A-Za-z]Exception(:| )|^Crash!!!|Received signal' "$log" || true; } | sed 's/^/   /' | awk 'NR <= 200'
exceptions=$( { grep -E '[A-Za-z]Exception(:| )|^Crash!!!|Received signal' "$log" || true; } | wc -l | tr -d ' ')
done_line=$(grep -c '^\[Quest\] AUTOPILOT DONE' "$log" || true)
ok=1
reason=""
[ "$exceptions" = 0 ] || { ok=0; reason="$exceptions exception line(s)"; }
[ "$guarded" != 3 ] || { ok=0; reason="${reason:+$reason, }stopped by the window guard"; }
if [ "$autopilot" = 1 ] && [ "$done_line" = 0 ]; then ok=0; reason="${reason:+$reason, }no AUTOPILOT DONE"; fi
if [ "$autopilot" = 1 ] && [ "$timed_out" = 1 ]; then ok=0; reason="${reason:+$reason, }stopped after $seconds s"; fi
echo "== RESULT: $([ "$ok" = 1 ] && echo OK || echo "FAILED ($reason)") | $name | $elapsed s$([ "$timed_out" = 1 ] && echo ", stopped after $seconds s" || echo ", exit code $code") | log: $log"
[ "$ok" = 1 ]
