#!/bin/bash
# Runs the Build 2 automatic runs of QUEST-SPEC-ACTS-2-3.md 12.2 on the Mac with a Mac player, under THE PLAYER DOES IT
# (nothing completes an action for the player; Enter is the operator's skip), and says pass or fail per run, then one
# summary table (INTEGRATOR). The frame rate, the Kinect, the COM port and the Windows player are the laptop's.
#
# Usage: Tools/b2-runs.sh <builder|real> [--build] [--batch] [--built] [--out <dir>] [--code dddd]
#                         [--tour-only <a,b>] [--fight <spec>] [<run|group>...]
#   <builder|real>  whose Mac player: a private copy (Tools/mac-check.sh <builder>) or the real project
#   runs            medium-plain medium-mistakes medium-trouble medium-stuck
#                       the complete medium storyline: thirteen stages, the acts, the result line; stuck (help x 0.2,
#                       -quest-budget off): every help level, nothing solved by itself, Enter as the operator.
#                       Gate step 6 (since 23 Nov 2026): their Act I part, Tools/reference/compare-act1.py --strict
#                       against Tools/reference/act1-medium (recorded after decision 48, see Tools/reference/README.md)
#                   medium-budget     -quest-budget over: only a "[Quest] budget" line for the operator
#                   medium-fake       fake mode (8.7: -quest-autopilot-fake): a virtual mouse is the wand, the keys 1-4
#                                     cast, the code typed on the keyboard (-quest-keypad off), all thirteen stages
#                   medium-nokeypad   -quest-keypad off: the door stays shut 30 s past the code, then the keyboard
#                   medium-stuck-nokeypad  stuck without a keypad: two wrong codes typed on the keyboard, the code's
#                                     help, then Enter as the operator (code=skip); the rest as medium-stuck
#                   medium-unplug     the fake box pulled 2 s after SHOW CODE ____ and plugged back 6 s later: shut,
#                                     the box is back (SHOW CODE ____ again), then the keyboard
#                   medium-fakebox    the fake box (Tools/fake-box) types the code, presses ** at the chasm (it must
#                                     skip nothing); every [Quest] arduino X answered "Spell cast: X" (HEAL, WIN, HIT,
#                                     SHOW X too); Levitation is HEAL / SHOW HEAL on this box (decision 48)
#                   full-plain        -quest-length full plays as medium and says once that the Shades are not built
#                   act2 act3         -quest-start-act 2 / 3: the jump, then GateKey / the yard to the dawn
#                   act3-classic act3-norage act3-noarmourdive act3-minimal act3-groundveer act3-armourlast act3-firelast
#                                     the fight plan (25 Nov 2026, QuestFightPlan; README "Changing the fight"): act3 with
#                                     -quest-fight, each proving one thing; b2-check.py derives every count from the plan
#                                     line the run logs and checks that it is the run's own:
#                                       act3-classic       classic: the long fight of 22-24 Nov, through the plan
#                                       act3-norage        demo,rage=off: the dive veers into the gatehouse
#                                       act3-noarmourdive  demo,armour=off,dive=off: stunned after the fire, then the rage
#                                       act3-minimal       fire=b,armour=off,dive=d,rage=d: every phase 1 step (a 1-step
#                                                          rage: one leap); the fire's take-off
#                                       act3-groundveer    demo,dive=off,rage=sbbs.fixed: a fixed rage (a shuffle could
#                                                          only play b,s,b,s) without a dive; it takes off, rises and
#                                                          veers into the gatehouse from the ground
#                                       act3-armourlast    demo,dive=off,rage=off: the armour's last plates, then the rise and veer
#                                       act3-firelast      demo,armour=off,dive=off,rage=off: the shortest plan
#                   tour              the level tour (-quest-level-tour 3, windowed 1280 x 720): every view with its
#                                     fps, every render check OK; the pictures are copied to <out>/tour/
#                   short-plain short-mistakes short-trouble short-stuck
#                                     a HIDDEN TEST MODE since 23 Nov 2026 (the demo plays the full story): runnable by
#                                     name or as the group "short", not in "all"; short's own checks, no gate step 6
#                                     (it moved to the medium runs; Tools/reference/act1 is from before decision 48)
#                   selftest          QuestBuild.SceneOnly (it writes QuestSpells.asset from the rows; the copy's sync
#                                     brings back the mirror's asset), then QuestGameplaySelfTest.Run and
#                                     QuestDragonCheck.RunSelfTest (Dragon.fbx and the grey-box dragon):
#                                     mac-check.sh <builder>, or under the real project's lock (it rebuilds its scene)
#   groups          medium (4), extra (budget, nokeypad, fake, stuck-nokeypad, full-plain), fakebox
#                   (fakebox, unplug), acts (act2, act3), fight (the seven act3-* runs, about 15 minutes),
#                   short (4, the hidden test mode), all (the default: every run but short's four, about 85 minutes)
#   --build         build the player first (Tools/mac-run.sh <name> --build; real: the real project's player)
#   --batch         -batchmode instead of the 960 x 540 window: quicker, but the 4:3 screen moves the plank's timing,
#                   so gate step 6 needs the window; the tour always takes its window
#   --built         check only the stages this build plays (the log's "[Quest] length medium (N stage(s): ...)"),
#                   for the days while Build 2's stages arrive; without it medium must play all thirteen
#   --out <dir>     where the logs go (default <scratch>/b2-runs/<date>-<time>): <run>.log (Player.log),
#                   <run>.timed.log (each line with its second), <run>.box.log (the fake box), <run>.check.txt,
#                   summary.txt
#   --code dddd     the code the medium runs force (-quest-code; default 4721)
#   --tour-only a,b the tour's views (-quest-level-tour-only), e.g. stair,gate,yard,cave
#   --fight <spec>  play every game run with -quest-fight <spec> (a preset, demo or classic, or a custom spec; no
#                   spaces), e.g. --fight classic medium: the long fight in the four medium runs. A run that sets its
#                   own -quest-fight (the act3-* fight runs) keeps it (the last switch wins in the game) and says so;
#                   b2-check.py then accepts any logged plan (--any-plan) and derives the counts from it
# Every run's checks are printed (Tools/b2-check.py), then one table. Exit code 0 = every run passed.
set -euo pipefail
# (the body is one block: bash reads it whole before it runs, so editing this file during a run is safe)
{

source "$(dirname "$0")/mac-common.sh"

name=""
build=0
batch=0
built=0
out=""
code="4721"
tour_only=""
fight=""
wanted=()
while [ $# -gt 0 ]; do
    case "$1" in
        --build) build=1 ;;
        --batch) batch=1 ;;
        --built) built=1 ;;
        --out) out="${2:?--out needs a folder}"; shift ;;
        --code) code="${2:?--code needs four digits}"; shift ;;
        --tour-only) tour_only="${2:?--tour-only needs view names}"; shift ;;
        --fight) fight="${2:?--fight needs a spec (demo, classic or e.g. demo,rage=off)}"; shift ;;
        -h|--help) awk 'NR > 1 && /^set -euo pipefail/ { exit } NR > 1' "$0"; exit 0 ;;
        -*) echo "unknown option: $1" >&2; exit 2 ;;
        *) if [ -z "$name" ]; then name="$1"; else wanted+=("$1"); fi ;;
    esac
    shift
done
[ -n "$name" ] || { awk 'NR > 1 && /^set -euo pipefail/ { exit } NR > 1' "$0" >&2; exit 2; }
[[ "$code" =~ ^[1-9]{4}$ ]] || { echo "--code needs four digits 1-9" >&2; exit 2; }
[ -z "$fight" ] || [[ "$fight" =~ ^[A-Za-z0-9,.:=_+/-]+$ ]] || { echo "--fight: letters, digits and , . : = _ + / - only, no spaces" >&2; exit 2; }

# "all" (23 Nov 2026): every run but short's, a hidden test mode; known_runs are the names one may ask for.
# "fight" (25 Nov 2026): the fight plan's runs (act3 with -quest-fight), also in "all".
fight_runs=(act3-classic act3-norage act3-noarmourdive act3-minimal act3-groundveer act3-armourlast act3-firelast)
all_runs=(medium-plain medium-mistakes medium-trouble medium-stuck
          medium-budget medium-nokeypad medium-fake medium-stuck-nokeypad medium-unplug medium-fakebox full-plain act2 act3
          "${fight_runs[@]}" tour selftest)
known_runs=("${all_runs[@]}" short-plain short-mistakes short-trouble short-stuck)
runs=()
[ ${#wanted[@]} -gt 0 ] || wanted=(all)
for w in "${wanted[@]}"; do
    case "$w" in
        all) runs+=("${all_runs[@]}") ;;
        short) runs+=(short-plain short-mistakes short-trouble short-stuck) ;;
        medium) runs+=(medium-plain medium-mistakes medium-trouble medium-stuck) ;;
        extra) runs+=(medium-budget medium-nokeypad medium-fake medium-stuck-nokeypad full-plain) ;;
        fakebox) runs+=(medium-fakebox medium-unplug) ;;
        acts) runs+=(act2 act3) ;;
        fight) runs+=("${fight_runs[@]}") ;;
        *) printf '%s\n' "${known_runs[@]}" | grep -qx "$w" || { echo "unknown run: $w (runs: ${known_runs[*]})" >&2; exit 2; }
           runs+=("$w") ;;
    esac
done

root="$(mac_scratch_root)"
[ -n "$out" ] || out="$root/b2-runs/$(date +%m%d-%H%M%S)"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
echo "== Build 2 runs on '$name': ${runs[*]}$([ "$built" = 1 ] && echo " (--built: only the stages this build plays)")$([ -n "$fight" ] && echo " (--fight $fight)")"
echo "   logs in $out"

# The player arguments of each run (the window and the log are mac-run's).
args_of() {
    local m="-quest-length medium -quest-code $code"
    case "$1" in
        short-plain) echo "-quest-autopilot -quest-length short" ;;
        short-mistakes) echo "-quest-autopilot -quest-autopilot-mistakes -quest-length short" ;;
        short-trouble) echo "-quest-autopilot -quest-autopilot-trouble -quest-length short" ;;
        short-stuck) echo "-quest-autopilot -quest-autopilot-stuck -quest-length short" ;;
        medium-plain) echo "-quest-autopilot $m" ;;
        medium-mistakes) echo "-quest-autopilot -quest-autopilot-mistakes $m" ;;
        medium-trouble) echo "-quest-autopilot -quest-autopilot-trouble $m" ;;
        medium-stuck) echo "-quest-autopilot -quest-autopilot-stuck $m -quest-budget off" ;;
        medium-budget) echo "-quest-autopilot $m -quest-budget over" ;;
        medium-nokeypad) echo "-quest-autopilot $m -quest-keypad off" ;;
        medium-fake) echo "-quest-autopilot -quest-autopilot-fake $m -quest-keypad off" ;;
        medium-stuck-nokeypad) echo "-quest-autopilot -quest-autopilot-stuck $m -quest-budget off -quest-keypad off" ;;
        medium-fakebox|medium-unplug) echo "-quest-autopilot $m -quest-box wizard -quest-keypad on" ;;
        full-plain) echo "-quest-autopilot -quest-length full -quest-code $code" ;;
        act2) echo "-quest-autopilot -quest-length medium -quest-start-act 2" ;;
        act3) echo "-quest-autopilot -quest-length medium -quest-start-act 3" ;;
        act3-classic) echo "-quest-autopilot -quest-length medium -quest-start-act 3 -quest-fight classic" ;;
        act3-norage) echo "-quest-autopilot -quest-length medium -quest-start-act 3 -quest-fight demo,rage=off" ;;
        act3-noarmourdive) echo "-quest-autopilot -quest-length medium -quest-start-act 3 -quest-fight demo,armour=off,dive=off" ;;
        act3-minimal) echo "-quest-autopilot -quest-length medium -quest-start-act 3 -quest-fight fire=b,armour=off,dive=d,rage=d" ;;
        act3-groundveer) echo "-quest-autopilot -quest-length medium -quest-start-act 3 -quest-fight demo,dive=off,rage=sbbs.fixed" ;;
        act3-armourlast) echo "-quest-autopilot -quest-length medium -quest-start-act 3 -quest-fight demo,dive=off,rage=off" ;;
        act3-firelast) echo "-quest-autopilot -quest-length medium -quest-start-act 3 -quest-fight demo,armour=off,dive=off,rage=off" ;;
        tour) echo "-quest-level-tour 3 -quest-level-tour-dir b2-$(basename "$out") -arena-no-hud${tour_only:+ -quest-level-tour-only $tour_only}" ;;
    esac
}

check_opts=()
[ "$built" = 0 ] || check_opts+=(--built)
[ -z "$fight" ] || check_opts+=(--any-plan)

# The run's player arguments with --fight: -quest-fight <spec> appended, unless the run sets its own (the act3-* fight runs).
game_args_of() {
    local a
    a="$(args_of "$1")"
    if [ -n "$fight" ] && [ "$1" != tour ]; then
        case " $a " in
            *" -quest-fight "*) echo "   --fight $fight: $1 keeps its own -quest-fight" >&2 ;;
            *) a="$a -quest-fight $fight" ;;
        esac
    fi
    echo "$a"
}

# The editor self tests: in the builder's copy (mac-check.sh syncs it first), or under the real project's lock.
run_selftest() {
    local log="$out/selftest.log" txt="$out/selftest.run.txt"
    if [ "$name" = real ]; then
        local project="$MAC_MIRROR" ulog
        ulog="$root/real/runs/unity-selftest-$(date +%m%d-%H%M%S).log"
        mkdir -p "$(dirname "$ulog")"
        "$MAC_TOOLS/mac-setup.sh" > "$txt" 2>&1 || true
        (
            trap mac_unlock_all EXIT
            mac_lock "$(mac_lock_key "$project")" "integrator b2-runs selftest"
            MAC_TIMEOUT=2400
            bad=0
            for m in QuestBuild.SceneOnly QuestDragonCheck.RunSelfTest QuestGameplaySelfTest.Run; do
                mac_unity "$project" "$ulog.$m" -executeMethod "$m"
                mac_log_summary "$ulog.$m"
                echo "   $m: unity exit $MAC_UNITY_CODE, $MAC_ERRORS error(s) (log: $ulog.$m)"
                { [ "$MAC_UNITY_CODE" = 0 ] && [ "$MAC_ERRORS" = 0 ]; } || bad=1
            done
            [ "$bad" = 0 ] && echo "== RESULT: OK | real project self tests" || echo "== RESULT: FAILED | real project self tests"
        ) >> "$txt" 2>&1 || true
        { cat "$ulog".* 2>/dev/null | grep -hE '^\[QuestSelfTest\]|^\[QuestDragonCheck\]|InvalidOperationException' || true
          grep '== RESULT' "$txt" || true; } > "$log"
    else
        "$MAC_TOOLS/mac-check.sh" "$name" --method QuestBuild.SceneOnly --method QuestDragonCheck.RunSelfTest \
            --method QuestGameplaySelfTest.Run > "$txt" 2>&1 || true
        local logs
        logs=$(sed -n 's/.*(log: \(.*unity-[0-9]*\.log\)).*/\1/p' "$txt")
        { for l in $logs; do grep -hE '^\[QuestSelfTest\]|^\[QuestDragonCheck\]|InvalidOperationException' "$l" 2>/dev/null || true; done
          grep '== RESULT' "$txt" || true; } > "$log"
    fi
}

declare -a table=()
failed=0
first=1
for run in "${runs[@]}"; do
    echo
    echo "======== $run"
    started=$(date +%s)
    if [ "$run" = selftest ]; then
        run_selftest
        elapsed=$(( $(date +%s) - started ))
        if python3 -I "$MAC_TOOLS/b2-check.py" selftest "$out/selftest.log" > "$out/selftest.check.txt" 2>&1; then verdict=PASS
        else verdict=FAIL; failed=$((failed + 1)); fi
        cat "$out/selftest.check.txt"
        fails=$(grep -c '^   FAIL' "$out/selftest.check.txt" || true)
        table+=("$run|$verdict|$elapsed s|$fails failed check(s)")
        continue
    fi

    seconds=300
    case "$run" in medium-*|full-*|act*) seconds=900 ;; tour) seconds=1200 ;; esac
    opts=(--seconds "$seconds")
    [ "$batch" = 1 ] && [ "$run" != tour ] || opts+=(--window)
    if [ "$build" = 1 ] && [ "$first" = 1 ]; then opts+=(--build); fi
    first=0

    box_pid=""
    box_log="$out/$run.box.log"
    if [ "$run" = medium-fakebox ] || [ "$run" = medium-unplug ]; then
        link="$out/$run.port"
        box_args=(--link "$link" --log "$box_log" --quiet)
        if [ "$run" = medium-fakebox ]; then
            # The code, then ** at the chasm (outside the code door): the keypad no longer skips. The chasm's SHOW is
            # Levitation's, SHOW HEAL (decision 48: the rising arrow), the run's first: the title shows SHOW SHIELD, the
            # lantern SHOW FIRE, the code door SHOW CODE ____ and its right code OPEN (no SHOW).
            box_args+=(--code "$code" --script "wait SHOW HEAL; sleep 0.6; type ** 0.4")
        else
            # Pulled 2 s after the code shows, plugged back 6 s later: the door stays shut, the box is back (it shows
            # the code again), and the autopilot still types it on the keyboard 30 s after the code.
            box_args+=(--script "wait SHOW CODE ____; sleep 2; unplug; sleep 6; replug")
        fi
        rm -f "$box_log"
        python3 -I "$MAC_TOOLS/fake-box/fake-box.py" "${box_args[@]}" > "$out/$run.box.out" 2>&1 &
        box_pid=$!
        for _ in $(seq 1 100); do [ -L "$link" ] && break; sleep 0.1; done
        [ -L "$link" ] || { echo "!! the fake box did not start: $(cat "$out/$run.box.out")"; }
        opts+=(--fake-box "$link")
    fi

    game_args="$(game_args_of "$run")"
    # shellcheck disable=SC2086
    "$MAC_TOOLS/mac-run.sh" "$name" "${opts[@]}" -- $game_args > "$out/$run.run.txt" 2>&1 &
    run_pid=$!
    # mac-run keeps the log in <scratch>/<name>/runs/<date>-<its pid>/Player.log: follow it with timestamps.
    player_log=""
    for _ in $(seq 1 6000); do
        player_log=$(ls -d "$root/$name/runs/"*"-$run_pid" 2>/dev/null | head -n 1 || true)
        [ -n "$player_log" ] && break
        kill -0 "$run_pid" 2>/dev/null || break
        sleep 0.2
    done
    follow_pid=""
    if [ -n "$player_log" ]; then
        python3 -I "$MAC_TOOLS/b2-check.py" follow "$player_log/Player.log" "$out/$run.timed.log" "$((seconds + 60))" &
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
    check_args=("$run" "$out/$run.log" --timed "$out/$run.timed.log" "${check_opts[@]+"${check_opts[@]}"}")
    case "$run" in medium-*|full-*) check_args+=(--code "$code") ;; esac
    [ -z "$box_pid" ] || check_args+=(--box "$box_log")
    if [ "$run" = tour ]; then
        # The tour saves into <persistentDataPath>/level-tour-<dir>: its DONE line names the folder.
        folder=$(sed -n 's/^\[QuestLevelTour\] DONE \(.*\)$/\1/p' "$out/$run.log" | sed 's/ ([0-9]* render check(s) FAILED)$//' | tail -n 1)
        if [ -n "$folder" ] && [ -d "$folder" ]; then
            mkdir -p "$out/tour"
            cp "$folder"/* "$out/tour/" 2>/dev/null || true
            check_args+=(--tour-dir "$out/tour")
        fi
    fi
    if python3 -I "$MAC_TOOLS/b2-check.py" "${check_args[@]}" > "$out/$run.check.txt" 2>&1; then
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
echo "======== Build 2 runs on '$name' ($(date '+%Y-%m-%d %H:%M'); logs in $out)$([ "$built" = 1 ] && echo " --built")$([ -n "$fight" ] && echo " --fight $fight")"
{
    printf '%-22s %-5s %-7s %s\n' run result time notes
    for row in "${table[@]}"; do IFS='|' read -r r v t n <<< "$row"; printf '%-22s %-5s %-7s %s\n' "$r" "$v" "$t" "$n"; done
} > "$out/summary.txt"
sed 's/^/   /' "$out/summary.txt"
echo "== RESULT: $([ "$failed" = 0 ] && echo "OK, all ${#runs[@]} run(s) passed" || echo "FAILED, $failed of ${#runs[@]} run(s)")"
echo "   not on the Mac (the laptop's, deferred): the frame rate (8.5), the Kinect, the box on COM, fake-quest, the D3D11 compile"
[ "$failed" = 0 ]
exit
}
