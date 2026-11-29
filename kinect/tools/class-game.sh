#!/bin/bash
# Installs the game chooser on the Kinect laptop, from the Mac (team page: kinect/CLASS-TRAINING.md):
#   1. local checks: the files exist, ASCII only, an extra parse with pwsh if one is found
#   2. the laptop answers (--wait: keeps trying every 15 s until it does)
#   3. --player: the fresh Windows player from the Mac-scratch copy point48 -> wizard_game\builds\WandArena-next
#      (kinect/unity/WandArena/Tools/deploy-laptop.sh --copy point48; the old one is kept as WandArena-next.bak)
#   4. copies kinect/tools/class/{class-game-install.ps1, game-options.ps1, Wizard Game (choose).cmd,
#      Calibrate Wand Pointing.cmd} to C:\kinect\tmp\class-game and runs class-game-install.ps1 there (scp, then
#      -File; never ssh stdin), which checks game-options.ps1 with the laptop's Windows PowerShell 5.1 parser, then
#      installs
#        C:\kinect\class\recorder\*  -> wizard_game\builds\WandBridge-ir\  (KinectRecorder.exe -> WandBridge.exe)
#        game-options.ps1, "Wizard Game (choose).cmd", "Calibrate Wand Pointing.cmd" -> wizard_game\
#      and runs game-options.ps1 -SelfTest there (the choices and command lines; nothing starts).
#      It refuses when class-deploy.sh has not installed the recorder yet.
# "Start Wizard Game.cmd", builds\WandBridge and builds\WandArena are never touched.
# Ends with one line: "== RESULT: OK | ..." or "== RESULT: FAIL | ...". Exit code 0 / 1 (2 = bad arguments).
#
# Usage: kinect/tools/class-game.sh [--player] [--wait] [--dry-run]
#   --player    also deploy the Windows player built in the Mac-scratch copy point48 (build it first:
#               kinect/unity/WandArena/Tools/mac-check.sh point48 --method QuestBuild.SceneOnly --method QuestBuild.BuildWindows)
#   --wait      wait until the laptop answers
#   --dry-run   only print every step and command; nothing is sent (local checks, and deploy-laptop.sh --dry-run)
# Environment: CLASS_LAPTOP (ssh host, default kinect-laptop), PWSH (a pwsh for the Mac parse check),
#              CLASS_GAME_PLAYER_COPY (default point48: the 29 Nov player, 7-spell fight; class48 was 27 Nov's),
#              CLASS_GAME_DEPLOY (the deploy script, for tests).
set -euo pipefail

kinect_dir="$(cd "$(dirname "$0")/.." && pwd)"
class_src="$kinect_dir/tools/class"
host="${CLASS_LAPTOP:-kinect-laptop}"
ssh_opts=(-o BatchMode=yes -o ConnectTimeout=10)
copy_name="${CLASS_GAME_PLAYER_COPY:-point48}"
deploy_script="${CLASS_GAME_DEPLOY:-$kinect_dir/unity/WandArena/Tools/deploy-laptop.sh}"
stage_win='C:\kinect\tmp\class-game'
stage_scp='C:/kinect/tmp/class-game'

dry=0; wait_for=0; player=0
for arg in "$@"; do
    case "$arg" in
        --player) player=1 ;;
        --wait) wait_for=1 ;;
        --dry-run) dry=1 ;;
        -h|--help) sed -n '2,25p' "$0"; exit 0 ;;
        *) echo "unknown argument: $arg (see --help)" >&2; exit 2 ;;
    esac
done

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
step_no=0
step() { step_no=$((step_no + 1)); printf '\n== %d. %s\n' "$step_no" "$*"; }
note() { printf '  %s\n' "$*"; }
result() {
    local verdict="$1"; shift
    printf '\n== RESULT: %s | %s\n' "$verdict" "$*"
    if [ "$verdict" = OK ]; then exit 0; else exit 1; fi
}
remote() {   # one PowerShell command line on the laptop; output without CRs
    if [ "$dry" = 1 ]; then printf '  [dry-run] ssh %s "%s"\n' "$host" "$1"; return 0; fi
    ssh "${ssh_opts[@]}" "$host" "$1" | tr -d '\r'
    return "${PIPESTATUS[0]}"
}

# ------------------------------------------------------------------------------------------ 1. local checks
step "local files ($class_src)"
installer="$class_src/class-game-install.ps1"
options="$class_src/game-options.ps1"
chooser="$class_src/Wizard Game (choose).cmd"
calibrate="$class_src/Calibrate Wand Pointing.cmd"
for f in "$installer" "$options" "$chooser" "$calibrate"; do
    [ -f "$f" ] || result FAIL "missing on the Mac: ${f#"$kinect_dir/"}"
done
bad=0
for f in "$installer" "$options" "$chooser" "$calibrate"; do
    lines="$(LC_ALL=C perl -ne 'print "$.," if /[^\x00-\x7F]/' "$f")"
    if [ -n "$lines" ]; then note "NON-ASCII $(basename "$f"), lines ${lines%,}"; bad=1; fi
done
[ "$bad" = 0 ] || result FAIL "non-ASCII characters in the laptop scripts"
note "all four files are ASCII"
mkdir -p "$tmp/stage"
cp "$installer" "$options" "$tmp/stage/"
LC_ALL=C perl -pe 's/\r?\n/\r\n/' "$chooser" > "$tmp/stage/Wizard-Game-choose.cmd"   # CRLF, a name scp likes
LC_ALL=C perl -pe 's/\r?\n/\r\n/' "$calibrate" > "$tmp/stage/Calibrate-Wand-Pointing.cmd"
note "Wizard Game (choose).cmd and Calibrate Wand Pointing.cmd staged as Wizard-Game-choose.cmd and Calibrate-Wand-Pointing.cmd with CRLF"
pwsh_bin="${PWSH:-$(command -v pwsh || true)}"
if [ -n "$pwsh_bin" ] && [ -x "$pwsh_bin" ]; then
    cat > "$tmp/parse.ps1" <<'PS1'
$bad = 0
foreach ($f in $args) {
    $t = $null; $e = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($f, [ref]$t, [ref]$e)
    foreach ($x in $e) { "  pwsh: {0}:{1}: {2}" -f (Split-Path -Leaf $f), $x.Extent.StartLineNumber, $x.Message; $bad++ }
}
if ($bad) { exit 1 }
PS1
    if out="$("$pwsh_bin" -NoProfile -NonInteractive -File "$tmp/parse.ps1" "$installer" "$options" 2>&1)"; then
        note "pwsh on the Mac parses both .ps1 files"
    else
        printf '%s\n' "$out"; result FAIL "parse errors (pwsh on the Mac)"
    fi
else
    note "no pwsh on the Mac: the parse check runs on the laptop only"
fi

# ------------------------------------------------------------------------------------------ 2. the laptop
step "laptop ($host)"
if [ "$dry" = 1 ]; then
    printf '  [dry-run] ssh %s "Write-Output ok"\n' "$host"
    [ "$wait_for" = 0 ] || note "[dry-run] --wait: repeated every 15 s until the laptop answers"
else
    started=$(date +%s); attempt=0
    while :; do
        attempt=$((attempt + 1))
        answer="$(ssh "${ssh_opts[@]}" "$host" "Write-Output ok" 2>/dev/null | tr -d '\r' || true)"
        [ "$answer" != ok ] || break
        [ "$wait_for" = 1 ] || result FAIL "the laptop does not answer: is it on, on Wi-Fi with Tailscale running? (or rerun with --wait)"
        if [ $((attempt % 3)) = 1 ]; then note "waiting for the laptop ($(( ($(date +%s) - started) / 60 )) min so far) ..."; fi
        sleep 15
    done
    note "the laptop answers"
fi

# ------------------------------------------------------------------------------------------ 3. the player
player_note=""
if [ "$player" = 1 ]; then
    step "the player from the Mac-scratch copy $copy_name -> builds\\WandArena-next"
    [ -x "$deploy_script" ] || result FAIL "no $deploy_script"
    dargs=(--copy "$copy_name")
    [ "$dry" = 0 ] || dargs+=(--dry-run)
    note "$deploy_script ${dargs[*]}"
    set +e
    "$deploy_script" "${dargs[@]}" 2>&1 | sed 's/^/  | /'
    code="${PIPESTATUS[0]}"
    set -e
    [ "$code" = 0 ] || result FAIL "the player was not deployed (deploy-laptop.sh exit $code, see above); nothing else installed"
    player_note="; player deployed to WandArena-next"
    [ "$dry" = 0 ] || player_note="; player: deploy-laptop.sh dry run OK"
fi

# ------------------------------------------------------------------------------------------ 4. install
step "copy to $stage_win and install (class-game-install.ps1)"
mk_cmd="New-Item -ItemType Directory -Force $stage_win | Out-Null; Get-ChildItem $stage_win -File | Remove-Item -Force"
run_cmd="powershell -NoProfile -ExecutionPolicy Bypass -File $stage_win\\class-game-install.ps1 -Stage $stage_win"
if [ "$dry" = 1 ]; then
    remote "$mk_cmd"
    printf '  [dry-run] scp class-game-install.ps1 game-options.ps1 Wizard-Game-choose.cmd Calibrate-Wand-Pointing.cmd %s:%s/\n' "$host" "$stage_scp"
    remote "$run_cmd"
    note "-> C:\\Users\\Magnus\\Desktop\\wizard_game\\builds\\WandBridge-ir\\ (from C:\\kinect\\class\\recorder), game-options.ps1, Wizard Game (choose).cmd, Calibrate Wand Pointing.cmd"
    result OK "dry run: nothing sent$player_note"
fi
remote "$mk_cmd" > /dev/null || result FAIL "cannot create $stage_win on the laptop"
scp -q "${ssh_opts[@]}" "$tmp/stage/class-game-install.ps1" "$tmp/stage/game-options.ps1" "$tmp/stage/Wizard-Game-choose.cmd" \
    "$tmp/stage/Calibrate-Wand-Pointing.cmd" "$host:$stage_scp/" \
    || result FAIL "scp to the laptop failed"
note "copied"
set +e
remote "$run_cmd" > "$tmp/install.txt"
code=$?
set -e
sed 's/^/  /' "$tmp/install.txt"
last="$(grep '^GAMEINSTALL=' "$tmp/install.txt" | tail -n 1 || true)"
case "$code:$last" in
    0:GAMEINSTALL=OK*) result OK "${last#GAMEINSTALL=OK }$player_note; start it with \"Wizard Game (choose).cmd\" in wizard_game (wand pointing: \"Calibrate Wand Pointing.cmd\" first)" ;;
    3:*) result FAIL "refused: the recorder is not installed yet: run kinect/tools/class-deploy.sh first$player_note" ;;
    *) if [ -n "$last" ]; then why="${last#GAMEINSTALL=FAIL }"; else why="install exit $code, no GAMEINSTALL line"; fi
       result FAIL "$why$player_note" ;;
esac
