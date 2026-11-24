#!/bin/bash
# Runs the Build 1 automatic runs of QUEST-SPEC-ACTS-2-3.md 12.2 on the Mac with a Mac player and says pass or fail
# per run (INTEGRATOR). The frame rate, the Kinect, the COM port and the Windows player are the laptop's (deferred).
#
# Usage: Tools/b1-runs.sh <builder|real> [--build] [--batch] [--out <dir>] [--code dddd] [<run|group>...]
#   <builder|real>  whose Mac player: a builder's private copy (Tools/mac-check.sh <builder>) or the real project
#   runs            short-plain short-mistakes short-trouble short-stuck
#                       gate step 6: the reference logs Tools/reference/act1 (compare-act1.py --strict), and short
#                       has no code door and no dragon
#                   medium-plain medium-mistakes medium-trouble medium-stuck
#                       medium up to the sanctum (Build 1: it ends with today's victory there); stuck with
#                       -quest-budget off. The six stages in order, the code door's lines, the young dragon's, result
#                   medium-nokeypad   -quest-keypad off: the door opens by itself 8 s after the code shows
#                   medium-fakebox    the fake box (Tools/fake-box) types the code: -quest-box wizard -quest-keypad on;
#                                     the probe, real KEY lines, every [Quest] arduino X answered "Spell cast: X"
#                   medium-unplug     the same, the fake box pulled 2 s after SHOW CODE ____: the self-opening
#   groups          short, medium (the four), fakebox (the two), all (the default: every run, about 20 minutes)
#   --build         build the player first (Tools/mac-run.sh <name> --build; for real: the real project's player)
#   --batch         -batchmode instead of the 960 x 540 window: quicker, but the 4:3 screen moves the plank's timing,
#                   so trouble and stuck may differ from the reference (gate step 6 needs the window)
#   --out <dir>     where the logs go (default <scratch>/b1-runs/<date>-<time>): <run>.log (Player.log),
#                   <run>.timed.log (each line with its second), <run>.box.log (the fake box), <run>.check.txt
#   --code dddd     the code the medium runs force (-quest-code; default 4721)
# Every run's checks are printed (Tools/b1-check.py), then one table. Exit code 0 = every run passed.
set -euo pipefail

source "$(dirname "$0")/mac-common.sh"

name=""
build=0
batch=0
out=""
code="4721"
wanted=()
while [ $# -gt 0 ]; do
    case "$1" in
        --build) build=1 ;;
        --batch) batch=1 ;;
        --out) out="${2:?--out needs a folder}"; shift ;;
        --code) code="${2:?--code needs four digits}"; shift ;;
        -h|--help) sed -n '2,29p' "$0"; exit 0 ;;
        -*) echo "unknown option: $1" >&2; exit 2 ;;
        *) if [ -z "$name" ]; then name="$1"; else wanted+=("$1"); fi ;;
    esac
    shift
done
[ -n "$name" ] || { sed -n '2,29p' "$0" >&2; exit 2; }
[[ "$code" =~ ^[1-9]{4}$ ]] || { echo "--code needs four digits 1-9" >&2; exit 2; }

all_runs=(short-plain short-mistakes short-trouble short-stuck medium-plain medium-mistakes medium-trouble medium-stuck
          medium-nokeypad medium-fakebox medium-unplug)
runs=()
[ ${#wanted[@]} -gt 0 ] || wanted=(all)
for w in "${wanted[@]}"; do
    case "$w" in
        all) runs+=("${all_runs[@]}") ;;
        short) runs+=(short-plain short-mistakes short-trouble short-stuck) ;;
        medium) runs+=(medium-plain medium-mistakes medium-trouble medium-stuck) ;;
        fakebox) runs+=(medium-fakebox medium-unplug) ;;
        *) printf '%s\n' "${all_runs[@]}" | grep -qx "$w" || { echo "unknown run: $w (runs: ${all_runs[*]})" >&2; exit 2; }
           runs+=("$w") ;;
    esac
done

root="$(mac_scratch_root)"
[ -n "$out" ] || out="$root/b1-runs/$(date +%m%d-%H%M%S)"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
echo "== Build 1 runs on '$name': ${runs[*]}"
echo "   logs in $out"

# The player arguments of each run (the window and the log are mac-run's).
args_of() {
    case "$1" in
        short-plain) echo "-quest-autopilot -quest-length short" ;;
        short-mistakes) echo "-quest-autopilot -quest-autopilot-mistakes -quest-length short" ;;
        short-trouble) echo "-quest-autopilot -quest-autopilot-trouble -quest-length short" ;;
        short-stuck) echo "-quest-autopilot -quest-autopilot-stuck -quest-length short" ;;
        medium-plain) echo "-quest-autopilot -quest-length medium -quest-code $code" ;;
        medium-mistakes) echo "-quest-autopilot -quest-autopilot-mistakes -quest-length medium -quest-code $code" ;;
        medium-trouble) echo "-quest-autopilot -quest-autopilot-trouble -quest-length medium -quest-code $code" ;;
        medium-stuck) echo "-quest-autopilot -quest-autopilot-stuck -quest-length medium -quest-budget off -quest-code $code" ;;
        medium-nokeypad) echo "-quest-autopilot -quest-length medium -quest-keypad off -quest-code $code" ;;
        medium-fakebox|medium-unplug) echo "-quest-autopilot -quest-length medium -quest-box wizard -quest-keypad on -quest-code $code" ;;
    esac
}

declare -a table=()
failed=0
first=1
for run in "${runs[@]}"; do
    echo
    echo "======== $run"
    seconds=300
    case "$run" in medium-*) seconds=600 ;; esac
    opts=(--seconds "$seconds")
    [ "$batch" = 1 ] || opts+=(--window)
    if [ "$build" = 1 ] && [ "$first" = 1 ]; then opts+=(--build); fi
    first=0

    box_pid=""
    box_log="$out/$run.box.log"
    if [ "$run" = medium-fakebox ] || [ "$run" = medium-unplug ]; then
        link="$out/$run.port"
        box_args=(--link "$link" --log "$box_log" --quiet)
        if [ "$run" = medium-fakebox ]; then box_args+=(--code "$code"); else box_args+=(--unplug-after 2); fi
        rm -f "$box_log"
        python3 -I "$MAC_TOOLS/fake-box/fake-box.py" "${box_args[@]}" > "$out/$run.box.out" 2>&1 &
        box_pid=$!
        for _ in $(seq 1 100); do [ -L "$link" ] && break; sleep 0.1; done
        [ -L "$link" ] || { echo "!! the fake box did not start: $(cat "$out/$run.box.out")"; }
        opts+=(--fake-box "$link")
    fi

    started=$(date +%s)
    # shellcheck disable=SC2046
    "$MAC_TOOLS/mac-run.sh" "$name" "${opts[@]}" -- $(args_of "$run") > "$out/$run.run.txt" 2>&1 &
    run_pid=$!
    # mac-run keeps the log in <scratch>/<name>/runs/<date>-<its pid>/Player.log: follow it with timestamps.
    player_log=""
    for _ in $(seq 1 3000); do
        player_log=$(ls -d "$root/$name/runs/"*"-$run_pid" 2>/dev/null | head -n 1 || true)
        [ -n "$player_log" ] && break
        kill -0 "$run_pid" 2>/dev/null || break
        sleep 0.2
    done
    follow_pid=""
    if [ -n "$player_log" ]; then
        python3 -I "$MAC_TOOLS/b1-check.py" follow "$player_log/Player.log" "$out/$run.timed.log" "$((seconds + 60))" &
        follow_pid=$!
    fi
    code_run=0
    wait "$run_pid" || code_run=$?
    elapsed=$(( $(date +%s) - started ))
    [ -z "$follow_pid" ] || { sleep 1; kill "$follow_pid" 2>/dev/null || true; wait "$follow_pid" 2>/dev/null || true; }
    if [ -n "$box_pid" ]; then kill -TERM "$box_pid" 2>/dev/null || true; wait "$box_pid" 2>/dev/null || true; fi
    grep -E '^== RESULT|^!!' "$out/$run.run.txt" | sed 's/^/   mac-run: /' || true
    log=$(sed -n 's/.*| log: //p' "$out/$run.run.txt" | tail -n 1)
    if [ -z "$log" ] || [ ! -f "$log" ]; then
        echo "   no Player.log: $(tail -n 3 "$out/$run.run.txt")"
        table+=("$run|FAIL|$elapsed s|no player log")
        failed=$((failed + 1))
        continue
    fi
    cp "$log" "$out/$run.log"
    check_args=("$run" "$out/$run.log" --timed "$out/$run.timed.log")
    case "$run" in medium-*) check_args+=(--code "$code") ;; esac
    [ -z "$box_pid" ] || check_args+=(--box "$box_log")
    if python3 "$MAC_TOOLS/b1-check.py" "${check_args[@]}" > "$out/$run.check.txt" 2>&1; then
        verdict=PASS
    else
        verdict=FAIL
        failed=$((failed + 1))
    fi
    cat "$out/$run.check.txt"
    fails=$(grep -c '^   FAIL' "$out/$run.check.txt" || true)
    table+=("$run|$verdict|$elapsed s|$fails failed check(s), mac-run exit $code_run")
done

echo
echo "======== Build 1 runs on '$name' ($(date '+%Y-%m-%d %H:%M'); logs in $out)"
printf '   %-17s %-5s %-7s %s\n' run result time notes
for row in "${table[@]}"; do
    IFS='|' read -r r v t n <<< "$row"
    printf '   %-17s %-5s %-7s %s\n' "$r" "$v" "$t" "$n"
done
{
    printf '%-17s %-5s %-7s %s\n' run result time notes
    for row in "${table[@]}"; do IFS='|' read -r r v t n <<< "$row"; printf '%-17s %-5s %-7s %s\n' "$r" "$v" "$t" "$n"; done
} > "$out/summary.txt"
echo "== RESULT: $([ "$failed" = 0 ] && echo "OK, all ${#runs[@]} run(s) passed" || echo "FAILED, $failed of ${#runs[@]} run(s)")"
echo "   not on the Mac (the laptop's, deferred): the frame rate (8.5), the Kinect, the box on COM, fake-quest, the D3D11 compile"
[ "$failed" = 0 ]
