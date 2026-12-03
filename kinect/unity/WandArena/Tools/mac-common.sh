# Shared helpers of the Mac tools (mac-setup.sh, mac-check.sh, mac-run.sh). INTEGRATOR. Source it, do not run it.
#
#   UNITY            the editor binary. Only 6000.3.28f1 is allowed: another version (this Mac also has 6000.6.7f1)
#                    would upgrade the project so the Kinect laptop could no longer open it.
#   mac_require_editor <project>     refuses any editor or project version but 6000.3.28f1
#   mac_scratch_root                 where mac-check.sh keeps the builders' private copies (see below)
#   mac_lock <key> <who> / mac_unlock <key> / mac_unlock_all   one Unity per project folder: a lock per copy
#   mac_unity <project> <log> [args]  Unity in batch mode on that project, with a timeout ($MAC_TIMEOUT, s)
#   mac_log_summary <log>            the compile errors, warnings and [Quest]/[Arena] lines of a Unity log
#
# Private copies: $WANDARENA_MAC_SCRATCH, else the path in Tools/.mac-scratch-root (one line, git-ignored, for a
# machine that wants them somewhere else), else $TMPDIR/wandarena-mac-scratch. They must be on the same APFS
# volume as the project: they are made with clones (cp -c), which cost no space and take seconds.

MAC_UNITY_VERSION="6000.3.28f1"
UNITY="${UNITY:-/Applications/Unity/Hub/Editor/$MAC_UNITY_VERSION/Unity.app/Contents/MacOS/Unity}"
MAC_TOOLS="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
MAC_MIRROR="$(cd "$MAC_TOOLS/.." && pwd)"
MAC_WAND="$(cd "$MAC_MIRROR/../KinectWand" 2>/dev/null && pwd || echo "$MAC_MIRROR/../KinectWand")"

mac_die() { echo "!! $*" >&2; exit 1; }

# Refuses to go on unless $UNITY is the 6000.3.28f1 editor and the project says 6000.3.28f1.
mac_require_editor() {
    local project="$1" app plist version wanted
    case "$UNITY" in
        */Hub/Editor/"$MAC_UNITY_VERSION"/Unity.app/Contents/MacOS/Unity) ;;
        *) mac_die "refusing editor $UNITY: only $MAC_UNITY_VERSION may open this project (/Applications/Unity/Hub/Editor/$MAC_UNITY_VERSION/Unity.app). Another version upgrades the project and the laptop can no longer open it." ;;
    esac
    [ -x "$UNITY" ] || mac_die "no editor at $UNITY (install $MAC_UNITY_VERSION with Mac and Windows Build Support (Mono))"
    app="${UNITY%/Contents/MacOS/Unity}"
    plist="$app/Contents/Info.plist"
    version=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleVersion' "$plist" 2>/dev/null || echo "?")
    [ "$version" = "$MAC_UNITY_VERSION" ] || mac_die "refusing editor $app: its Info.plist says version '$version', not $MAC_UNITY_VERSION"
    wanted=$(sed -n 's/^m_EditorVersion: //p' "$project/ProjectSettings/ProjectVersion.txt" 2>/dev/null | tr -d '\r')
    [ "$wanted" = "$MAC_UNITY_VERSION" ] || mac_die "refusing: $project/ProjectSettings/ProjectVersion.txt says '$wanted', not $MAC_UNITY_VERSION (was the project upgraded by another editor?)"
}

mac_scratch_root() {
    if [ -n "${WANDARENA_MAC_SCRATCH:-}" ]; then echo "$WANDARENA_MAC_SCRATCH"; return; fi
    if [ -s "$MAC_TOOLS/.mac-scratch-root" ]; then head -n 1 "$MAC_TOOLS/.mac-scratch-root"; return; fi
    echo "${TMPDIR:-/tmp}/wandarena-mac-scratch" | sed 's|//*|/|g'
}

# The lock of one project folder: a directory that mkdir makes atomically, with the holder in it. A lock whose
# process is gone is taken over. Waits (and says so every 30 s) while another check or run holds it.
mac_lock() {
    local key="$1" who="$2" dir waited=0 holder
    dir="$(mac_scratch_root)/.locks/$key"
    mkdir -p "$(dirname "$dir")"
    while ! mkdir "$dir" 2>/dev/null; do
        holder=$(cat "$dir/holder" 2>/dev/null || true)
        local pid="${holder%% *}"
        if [ -n "$pid" ] && ! kill -0 "$pid" 2>/dev/null; then
            echo "   taking over a lock left by a dead process ($holder)"
            rm -rf "$dir"
            continue
        fi
        if [ $((waited % 30)) -eq 0 ]; then echo "   waiting for the lock of '$key', held by ${holder:-?} ($waited s)"; fi
        sleep 2
        waited=$((waited + 2))
    done
    echo "$$ $who since $(date +%H:%M:%S)" > "$dir/holder"
    MAC_LOCKS="${MAC_LOCKS:-} $dir"
}

mac_unlock() {
    local dir
    dir="$(mac_scratch_root)/.locks/$1"
    if [ "$(cut -d' ' -f1 "$dir/holder" 2>/dev/null)" = "$$" ]; then rm -rf "$dir"; fi
    MAC_LOCKS=$(echo " ${MAC_LOCKS:-} " | sed "s| $dir | |")
    return 0
}

mac_unlock_all() {
    local dir
    for dir in ${MAC_LOCKS:-}; do
        if [ "$(cut -d' ' -f1 "$dir/holder" 2>/dev/null)" = "$$" ]; then rm -rf "$dir"; fi
    done
    MAC_LOCKS=""
    return 0
}

# The key of a project folder for mac_lock: its path with / replaced.
mac_lock_key() { echo "$1" | sed 's|^/||; s|[/ ]|_|g'; }

# Fails if an editor (started by hand or by another tool) has this project open.
mac_no_editor_on() {
    local project="$1" waited=0
    while pgrep -f "Unity.app/Contents/MacOS/Unity.*-projectPath $project( |$)" > /dev/null 2>&1 \
          || pgrep -f "Unity.app/Contents/MacOS/Unity.*-projectpath $project( |$)" > /dev/null 2>&1; do
        if [ $((waited % 30)) -eq 0 ]; then echo "   an editor has $project open; waiting ($waited s)"; fi
        sleep 2
        waited=$((waited + 2))
        [ "$waited" -lt 1800 ] || mac_die "an editor has kept $project open for 30 minutes"
    done
}

# Runs Unity in batch mode on <project>, log to <log>, extra arguments after. Kills it after $MAC_TIMEOUT s.
# Sets MAC_UNITY_CODE (exit code, 124 = timeout) and MAC_UNITY_SECONDS.
# At most $MAC_UNITY_SLOTS (default 4) batch editors at once on this Mac, whoever starts them: each takes 2-3 GB, and
# many builders working in parallel would otherwise run the Mac out of memory. A slot is a directory holding the
# owner's pid; a slot whose owner has died is freed by the next one who looks.
MAC_SLOT_DIR="${MAC_SLOT_DIR:-/private/tmp/claude-501/wizard-unity-slots}"
mac_slot_take() {
    local i n="${MAC_UNITY_SLOTS:-4}" waited=0 owner
    mkdir -p "$MAC_SLOT_DIR"
    while :; do
        for i in $(seq 1 "$n"); do
            if mkdir "$MAC_SLOT_DIR/$i" 2>/dev/null; then echo $$ > "$MAC_SLOT_DIR/$i/pid"; MAC_SLOT=$i; return 0; fi
            owner=$(cat "$MAC_SLOT_DIR/$i/pid" 2>/dev/null || true)
            if [ -n "$owner" ] && ! kill -0 "$owner" 2>/dev/null; then rm -rf "$MAC_SLOT_DIR/$i"; fi
        done
        if [ $((waited % 60)) -eq 0 ] && [ "$waited" -gt 0 ]; then echo "   waiting for a Unity slot ($n in use), $waited s"; fi
        sleep 5; waited=$((waited + 5))
    done
}
mac_slot_give() { [ -n "${MAC_SLOT:-}" ] && rm -rf "$MAC_SLOT_DIR/$MAC_SLOT"; MAC_SLOT=""; }

mac_unity() {
    local project="$1" log="$2" pid start waited=0
    shift 2
    mac_no_editor_on "$project"
    mac_slot_take
    start=$(date +%s)
    "$UNITY" -batchmode -quit -projectPath "$project" -logFile "$log" "$@" > /dev/null 2>&1 &
    pid=$!
    while kill -0 "$pid" 2>/dev/null; do
        sleep 2
        waited=$(( $(date +%s) - start ))
        if [ "$waited" -gt "${MAC_TIMEOUT:-2400}" ]; then
            echo "   TIMEOUT after ${MAC_TIMEOUT:-2400} s: stopping Unity (pid $pid)"
            kill "$pid" 2>/dev/null; sleep 5; kill -9 "$pid" 2>/dev/null
            break
        fi
        if [ $((waited % 60)) -lt 2 ] && [ "$waited" -ge 60 ]; then echo "   Unity running, $waited s"; fi
    done
    MAC_UNITY_CODE=0
    if [ "$waited" -gt "${MAC_TIMEOUT:-2400}" ]; then MAC_UNITY_CODE=124; else wait "$pid" || MAC_UNITY_CODE=$?; fi
    mac_slot_give
    MAC_UNITY_SECONDS=$(( $(date +%s) - start ))
}

# The short form of a Unity editor log: errors and warnings (each once), then the lines that tell what happened.
# Sets MAC_ERRORS and MAC_WARNINGS (counts).
mac_log_summary() {
    local log="$1"
    MAC_ERRORS=0; MAC_WARNINGS=0
    [ -f "$log" ] || { echo "   no log file was written: $log"; return 0; }
    # (grep finds nothing in a clean log: "|| true" keeps set -e -o pipefail callers alive)
    MAC_ERRORS=$( { grep -E 'error CS[0-9]+' "$log" || true; } | sed 's/^ *//' | sort -u | wc -l | tr -d ' ')
    MAC_WARNINGS=$( { grep -E 'warning CS[0-9]+' "$log" || true; } | sed 's/^ *//' | sort -u | wc -l | tr -d ' ')
    { grep -E 'error CS[0-9]+' "$log" || true; } | sed 's/^ *//' | awk '!seen[$0]++' | head -n 60 | sed 's/^/   /'
    { grep -E 'warning CS[0-9]+' "$log" || true; } | sed 's/^ *//' | awk '!seen[$0]++' | head -n 40 | sed 's/^/   /'
    { grep -E 'Scripts have compiler errors|Aborting batchmode|another Unity instance|It looks like another Unity|Shader error|Shader warning|Exception:|threw exception|^\[Quest|^\[Arena|Build completed with a result|Error building Player|No valid Unity Editor license|executeMethod method' "$log" || true; } \
        | { grep -vE '(error|warning) CS[0-9]+' || true; } | sed 's/^ *//' | awk '!seen[$0]++' | head -n 60 | sed 's/^/   /'
    if ! grep -qE 'error CS[0-9]+|warning CS[0-9]+' "$log"; then
        echo "   (no compiler message: the scripts were already compiled, or compiled without a warning)"
    fi
    return 0
}
