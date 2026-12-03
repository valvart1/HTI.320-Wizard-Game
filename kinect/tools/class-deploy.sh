#!/bin/bash
# Sets up the Kinect laptop for the class wand-training session (kinect/CLASS-TRAINING.md), from the Mac:
#   1. checks that the laptop answers (--wait: keeps trying until it does)
#   2. --tests: runs the C# test projects on the laptop (tools/remote-build.sh, workspace "class")
#   3. builds the bridge there (WandBridge.csproj, Release, workspace "class"); compiler errors stop here
#   4. copies the class files to C:\kinect\tmp\class-deploy and checks every .ps1 with the laptop's own
#      Windows PowerShell 5.1 parser (and the .cmd for CRLF / ASCII)
#   5. installs: the build -> C:\kinect\class\recorder (WandBridge.exe renamed KinectRecorder.exe, with
#      templates\ and models\; a running KinectRecorder is stopped first), class-training.ps1 -> C:\kinect\class\,
#      "Wand Training.cmd" (the window) and "Wand Training (text).cmd" (the text menu) -> C:\Users\Magnus\Desktop\
#   6. smoke test: records 5 s with --ir-record in the logged-in desktop session (run-in-desktop.ps1) and
#      reports exit code, frames, player frames, infrared records, tape seen and the [summary] line; the file is
#      deleted again. A failed smoke test is explained, but the install stays.
# Ends with one line: "== RESULT: OK | ..." or "== RESULT: FAIL | ...". Exit code 0 / 1 (2 = bad arguments).
# The game (builds\WandBridge, builds\WandArena, "Start Wizard Game.cmd") is never touched.
#
# Usage: kinect/tools/class-deploy.sh [--wait] [--tests] [--dry-run] [--smoke-only]
#   --wait        wait until the laptop answers (it must be on, logged in, on Wi-Fi with Tailscale running)
#   --tests       also run the test projects on the laptop first (about 2 more minutes); a failure stops the deploy
#   --dry-run     only print every step and command; nothing is sent to the laptop (local checks still run)
#   --smoke-only  skip build and install: only the smoke test (e.g. after logging in at the laptop)
# Environment: CLASS_LAPTOP (ssh host, default kinect-laptop), PWSH (a pwsh for an extra parse check on the Mac).
set -euo pipefail

kinect_dir="$(cd "$(dirname "$0")/.." && pwd)"
tools_dir="$kinect_dir/tools"
class_src="$tools_dir/class"
host="${CLASS_LAPTOP:-kinect-laptop}"
ssh_opts=(-o BatchMode=yes -o ConnectTimeout=10)
workspace="class"
build_win='C:\kinect\build\class\src\WandBridge\bin\Release\net48'
stage_win='C:\kinect\tmp\class-deploy'
stage_scp='C:/kinect/tmp/class-deploy'
helpers=(class-install.ps1 class-smoke.ps1 class-parsecheck.ps1 class-eval.ps1)

dry=0; wait_for=0; tests=0; smoke_only=0
for arg in "$@"; do
    case "$arg" in
        --wait) wait_for=1 ;;
        --tests) tests=1 ;;
        --dry-run) dry=1 ;;
        --smoke-only) smoke_only=1 ;;
        -h|--help) sed -n '2,22p' "$0"; exit 0 ;;
        *) echo "unknown argument: $arg (see --help)" >&2; exit 2 ;;
    esac
done

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

problems=()        # reasons for FAIL that do not stop the deploy
step_no=0
step() { step_no=$((step_no + 1)); printf '\n== %d. %s\n' "$step_no" "$*"; }
note() { printf '  %s\n' "$*"; }
result() {   # result OK|FAIL text...
    local verdict="$1"; shift
    printf '\n== RESULT: %s | %s\n' "$verdict" "$*"
    if [ "$verdict" = OK ]; then exit 0; else exit 1; fi
}
fail_now() { result FAIL "$*"; }
problems_text() {   # the problems joined with "; "
    local p out=""
    for p in "${problems[@]+"${problems[@]}"}"; do out="${out:+$out; }$p"; done
    printf '%s' "$out"
}

# Prints a command as it would be run (dry run); arguments with spaces in single quotes.
show() {
    local out="  [dry-run]" a
    for a in "$@"; do
        case "$a" in *[[:space:]]*) out="$out '$a'" ;; *) out="$out $a" ;; esac
    done
    printf '%s\n' "$out"
}

# One PowerShell command line on the laptop (its ssh shell is Windows PowerShell). Output without CRs.
remote() {
    if [ "$dry" = 1 ]; then printf '  [dry-run] ssh %s "%s"\n' "$host" "$1"; return 0; fi
    ssh "${ssh_opts[@]}" "$host" "$1" | tr -d '\r'
    return "${PIPESTATUS[0]}"
}

# Runs a staged helper script with -File (multi-line PowerShell over ssh stdin prints nothing, so never that).
remote_ps1() {
    local script="$1"; shift
    remote "powershell -NoProfile -ExecutionPolicy Bypass -File $stage_win\\$script $*"
}

copy_to_laptop() {   # copy_to_laptop <local files...>  -> C:\kinect\tmp\class-deploy\
    if [ "$dry" = 1 ]; then show scp -q "$@" "$host:$stage_scp/"; return 0; fi
    scp -q "${ssh_opts[@]}" "$@" "$host:$stage_scp/"
}

# --------------------------------------------------------------------------------------------- local checks
step "local files ($class_src)"
console_files=()
for f in "$class_src"/class-*.ps1; do
    [ -e "$f" ] || continue
    name="$(basename "$f")"
    case " ${helpers[*]} " in *" $name "*) ;; *) console_files+=("$f") ;; esac
done
launcher="$class_src/Wand Training.cmd"
launcher_text="$class_src/Wand Training (text).cmd"
missing=()
[ -f "$class_src/class-training.ps1" ] || missing+=("kinect/tools/class/class-training.ps1")
[ -f "$launcher" ] || missing+=("kinect/tools/class/Wand Training.cmd")
[ -f "$launcher_text" ] || missing+=("kinect/tools/class/Wand Training (text).cmd")
for h in "${helpers[@]}"; do [ -f "$class_src/$h" ] || missing+=("kinect/tools/class/$h"); done
[ -f "$tools_dir/run-in-desktop.ps1" ] || missing+=("kinect/tools/run-in-desktop.ps1")
missing_helpers=0
for m in "${missing[@]+"${missing[@]}"}"; do
    note "MISSING $m"
    case "$m" in *class-training.ps1|*"Wand Training.cmd"|*"Wand Training (text).cmd") ;; *) missing_helpers=1 ;; esac
done
if [ ${#missing[@]} -gt 0 ]; then
    if [ "$dry" = 1 ]; then problems+=("missing on the Mac: ${missing[*]}")
    elif [ "$smoke_only" = 0 ] || [ "$missing_helpers" = 1 ]; then fail_now "missing on the Mac: ${missing[*]}"; fi
fi
note "console: $(for f in "${console_files[@]+"${console_files[@]}"}"; do printf '%s ' "$(basename "$f")"; done)"
note "launchers: Wand Training.cmd, Wand Training (text).cmd; helpers: ${helpers[*]}"

# ASCII only (Windows PowerShell 5.1 reads a script without a BOM as ANSI) and CRLF for the .cmd.
check_files=("${console_files[@]+"${console_files[@]}"}")
for h in "${helpers[@]}"; do if [ -f "$class_src/$h" ]; then check_files+=("$class_src/$h"); fi; done
if [ -f "$launcher" ]; then check_files+=("$launcher"); fi
if [ -f "$launcher_text" ]; then check_files+=("$launcher_text"); fi
ascii_bad=0
for f in "${check_files[@]+"${check_files[@]}"}"; do
    lines="$(LC_ALL=C perl -ne 'print "$.," if /[^\x00-\x7F]/' "$f")"
    if [ -n "$lines" ]; then note "NON-ASCII $(basename "$f"), lines ${lines%,}"; ascii_bad=1; fi
done
if [ "$ascii_bad" = 0 ]; then note "all files are ASCII"; else problems+=("non-ASCII characters in the laptop scripts"); fi

# The launcher goes to the laptop with CRLF line endings whatever it has here, and under a name without a space.
mkdir -p "$tmp/stage"
if [ -f "$launcher" ]; then
    if LC_ALL=C perl -ne 'exit 1 if /(?<!\r)\n/' "$launcher"; then note "Wand Training.cmd has CRLF line endings"
    else note "Wand Training.cmd has LF line endings here: converted to CRLF for the laptop"; fi
    LC_ALL=C perl -pe 's/\r?\n/\r\n/' "$launcher" > "$tmp/stage/Wand-Training.cmd"
fi
if [ -f "$launcher_text" ]; then
    if LC_ALL=C perl -ne 'exit 1 if /(?<!\r)\n/' "$launcher_text"; then note "Wand Training (text).cmd has CRLF line endings"
    else note "Wand Training (text).cmd has LF line endings here: converted to CRLF for the laptop"; fi
    LC_ALL=C perl -pe 's/\r?\n/\r\n/' "$launcher_text" > "$tmp/stage/Wand-Training-text.cmd"
fi

# Optional: the PowerShell parser on the Mac too (pwsh 7; the laptop's 5.1 check below is the real one).
pwsh_bin="${PWSH:-$(command -v pwsh || true)}"
if [ -n "$pwsh_bin" ] && [ -x "$pwsh_bin" ]; then
    ps_files=()
    for f in "${check_files[@]+"${check_files[@]}"}"; do case "$f" in *.ps1) ps_files+=("$f") ;; esac; done
    if [ ${#ps_files[@]} -gt 0 ]; then
        cat > "$tmp/parse.ps1" <<'PS1'
$bad = 0
foreach ($f in $args) {
    $t = $null; $e = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($f, [ref]$t, [ref]$e)
    foreach ($x in $e) { "  pwsh: {0}:{1}: {2}" -f (Split-Path -Leaf $f), $x.Extent.StartLineNumber, $x.Message; $bad++ }
}
if ($bad) { exit 1 }
PS1
        if out="$("$pwsh_bin" -NoProfile -NonInteractive -File "$tmp/parse.ps1" "${ps_files[@]}" 2>&1)"; then
            note "pwsh on the Mac parses all ${#ps_files[@]} .ps1 files"
        else
            printf '%s\n' "$out"
            problems+=("parse errors (pwsh on the Mac)")
        fi
    fi
else
    note "no pwsh on the Mac: the parse check runs on the laptop only"
fi

# --------------------------------------------------------------------------------------------- the laptop
step "laptop ($host)"
if [ "$dry" = 1 ]; then
    show ssh "${ssh_opts[@]}" "$host" "Write-Output ok"
    if [ "$wait_for" = 1 ]; then note "[dry-run] --wait: repeated every 15 s until the laptop answers"; fi
else
    started=$(date +%s)
    attempt=0
    while :; do
        attempt=$((attempt + 1))
        answer="$(ssh "${ssh_opts[@]}" "$host" "Write-Output ok" 2>/dev/null | tr -d '\r' || true)"
        if [ "$answer" = ok ]; then break; fi
        if [ "$wait_for" = 0 ]; then
            fail_now "the laptop does not answer: is it on, logged in, on Wi-Fi with Tailscale running? (or rerun with --wait)"
        fi
        if [ $((attempt % 3)) = 1 ]; then
            note "waiting for the laptop ($(( ($(date +%s) - started) / 60 )) min so far; it must be on, on Wi-Fi, Tailscale running) ..."
        fi
        sleep 15
    done
    note "the laptop answers"
fi
who_cmd="New-Item -ItemType Directory -Force $stage_win | Out-Null; \$u = (Get-CimInstance Win32_ComputerSystem).UserName; if (\$u) { 'logged in at the screen: ' + \$u } else { 'logged in at the screen: NOBODY (the smoke test and the Wand Training icon need a login)' }"
if [ "$dry" = 1 ]; then remote "$who_cmd"
else remote "$who_cmd" | sed 's/^/  /' || fail_now "lost the connection to the laptop"; fi

# --------------------------------------------------------------------------------------------- tests + build
show_build_errors() {   # show_build_errors <log>: the compiler's error lines, paths relative to kinect/src
    local log="$1" errors
    errors="$(grep -E ': error [A-Z]+[0-9]*|error MSB[0-9]+|error NU[0-9]+|: error :' "$log" \
        | sed -E 's#C:[\\/]kinect[\\/]build[\\/][^\\/]+[\\/]src[\\/]##g; s# \[[^]]*\.csproj\]$##' | sort -u | head -40 || true)"
    if [ -n "$errors" ]; then
        printf '%s\n' "$errors" | sed 's/^/  /'
        note "($(printf '%s\n' "$errors" | wc -l | tr -d ' ') error lines; the whole log: rerun kinect/tools/remote-build.sh $workspace build WandBridge/WandBridge.csproj -c Release)"
    else
        note "no compiler error lines found; the end of the log:"
        tail -25 "$log" | sed 's/^/  | /'
    fi
}

if [ "$smoke_only" = 0 ]; then
    if [ "$tests" = 1 ]; then
        step "tests on the laptop (remote-build.sh $workspace test Wand.slnx -c Release)"
        if [ "$dry" = 1 ]; then
            show "$tools_dir/remote-build.sh" "$workspace" test Wand.slnx -c Release
        else
            note "(copies kinect/src to the laptop, builds and runs every test project: a few minutes)"
            rc=0
            "$tools_dir/remote-build.sh" "$workspace" test Wand.slnx -c Release > "$tmp/tests.log" 2>&1 || rc=$?
            grep -E 'Passed!|Failed!|Total tests|Test run summary|^[[:space:]]*[Ff]ailed [A-Za-z]' "$tmp/tests.log" | sed 's/^/  /' | head -40 || true
            if [ "$rc" = 255 ]; then fail_now "lost the connection to the laptop during the tests"; fi
            if [ "$rc" != 0 ]; then
                if grep -qE ': error ' "$tmp/tests.log"; then show_build_errors "$tmp/tests.log"; fi
                fail_now "the tests failed (exit code $rc); nothing was installed. Without --tests the deploy installs anyway"
            fi
            note "all tests passed"
        fi
    fi

    step "build the bridge on the laptop (remote-build.sh $workspace build WandBridge/WandBridge.csproj -c Release)"
    # --no-incremental: kinect/src on the Mac may hold bin/obj from Mac builds, which remote-build.sh copies
    # along; a full rebuild makes sure nothing stale from them ends up in the recorder.
    build_cmd=("$tools_dir/remote-build.sh" "$workspace" build WandBridge/WandBridge.csproj -c Release --no-incremental)
    if [ "$dry" = 1 ]; then
        show "${build_cmd[@]}"
    else
        note "(copies kinect/src to the laptop and builds it there: about a minute)"
        rc=0
        "${build_cmd[@]}" > "$tmp/build.log" 2>&1 || rc=$?
        if [ "$rc" = 255 ]; then tail -5 "$tmp/build.log" | sed 's/^/  | /'; fail_now "lost the connection to the laptop during the build"; fi
        if [ "$rc" != 0 ]; then
            show_build_errors "$tmp/build.log"
            fail_now "the bridge does not build (exit code $rc); nothing was installed"
        fi
        grep -E 'WandBridge -> |Warning\(s\)|Error\(s\)|Time Elapsed' "$tmp/build.log" | sed 's/^ *//; s/^/  /' || true
    fi
fi

# --------------------------------------------------------------------------------------------- stage + parse check
step "copy the class files to $stage_win"
stage_files=()
for h in "${helpers[@]}"; do if [ -f "$class_src/$h" ]; then stage_files+=("$class_src/$h"); fi; done
stage_files+=("$tools_dir/run-in-desktop.ps1")
if [ "$smoke_only" = 0 ]; then
    stage_files+=("${console_files[@]+"${console_files[@]}"}")
    if [ -f "$tmp/stage/Wand-Training.cmd" ]; then stage_files+=("$tmp/stage/Wand-Training.cmd"); fi
    if [ -f "$tmp/stage/Wand-Training-text.cmd" ]; then stage_files+=("$tmp/stage/Wand-Training-text.cmd"); fi
fi
remote "if (Test-Path $stage_win) { Get-ChildItem $stage_win -File | Where-Object { \$_.Extension -in '.ps1', '.cmd' } | Remove-Item -Force }" \
    || fail_now "lost the connection to the laptop"
copy_to_laptop "${stage_files[@]}" || fail_now "copying the class files to the laptop failed"
note "$(for f in "${stage_files[@]}"; do printf '%s ' "$(basename "$f")"; done)"

if [ "$smoke_only" = 0 ]; then
    step "check the scripts with the laptop's Windows PowerShell 5.1 parser"
    parse_out="$tmp/parse.txt"
    rc=0
    remote_ps1 class-parsecheck.ps1 "-Folder $stage_win" > "$parse_out" || rc=$?
    cat "$parse_out"
    if [ "$dry" = 0 ]; then
        if [ "$rc" = 255 ]; then fail_now "lost the connection to the laptop"; fi
        if ! grep -q '^PARSE=OK' "$parse_out"; then problems+=("parse check: $(grep '^PARSE=' "$parse_out" | sed 's/^PARSE=//' || echo 'no answer')"); fi
    fi

# --------------------------------------------------------------------------------------------- install
    step "install to C:\\kinect\\class (recorder, console, desktop launcher)"
    install_out="$tmp/install.txt"
    rc=0
    remote_ps1 class-install.ps1 "-Build $build_win -Stage $stage_win" > "$install_out" || rc=$?
    cat "$install_out"
    if [ "$dry" = 0 ]; then
        if [ "$rc" = 255 ]; then fail_now "lost the connection to the laptop during the install"; fi
        if ! grep -q '^INSTALL=OK' "$install_out"; then
            reason="$(grep '^INSTALL=' "$install_out" | sed 's/^INSTALL=FAIL *//' || true)"
            if [ -z "$reason" ]; then reason="no answer from class-install.ps1 (exit code $rc)"; fi
            if ! grep -q 'installed:' "$install_out"; then fail_now "install failed: $reason"; fi
            problems+=("install: $reason")
        fi
    fi
fi

# --------------------------------------------------------------------------------------------- smoke test
step "smoke test: 5 s with --ir-record in the desktop session"
smoke_out="$tmp/smoke.txt"
rc=0
remote_ps1 class-smoke.ps1 "-Seconds 5" > "$smoke_out" || rc=$?
grep -v '^SMOKE_' "$smoke_out" || true
smoke_line=""
if [ "$dry" = 0 ]; then
    if [ "$rc" = 255 ]; then fail_now "lost the connection to the laptop during the smoke test (the install stays)"; fi
    get() { grep "^SMOKE_$1=" "$smoke_out" | tail -1 | sed "s/^SMOKE_$1=//" || true; }
    if grep -q '^SMOKE_EXIT=' "$smoke_out"; then
        note "exit code:      $(get EXIT)"
        note "frames:         $(get FRAMES)"
        note "player frames:  $(get PLAYER_FRAMES)"
        note "#ir records:    $(get IR_RECORDS)"
        note "tape seen:      $(get TAPE) (frames with the tape / frames it was looked for)"
        note "summary line:   $(get SUMMARY)"
    fi
    smoke_result="$(get RESULT)"
    if [ -z "$smoke_result" ]; then
        problems+=("smoke test: no answer from class-smoke.ps1 (exit code $rc)")
    elif [ "${smoke_result%% *}" = OK ]; then
        smoke_line="smoke: ${smoke_result#OK }"
    else
        problems+=("smoke test: ${smoke_result#FAIL }")
    fi
fi

# --------------------------------------------------------------------------------------------- result
if [ "$dry" = 1 ]; then
    if [ ${#problems[@]} -gt 0 ]; then result FAIL "dry run, nothing sent; local problems: $(problems_text)"; fi
    result OK "dry run: $step_no steps printed, nothing was sent to the laptop"
fi
what="installed C:\\kinect\\class\\recorder + console + desktop icon"
if [ "$smoke_only" = 1 ]; then what="smoke test only"; fi
if [ ${#problems[@]} -gt 0 ]; then result FAIL "$what; $(problems_text)"; fi
result OK "$what; $smoke_line"
