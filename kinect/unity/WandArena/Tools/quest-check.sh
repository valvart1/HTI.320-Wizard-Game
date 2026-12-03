#!/bin/bash
# Compile-checks the WandArena mirror on the Kinect laptop in a PRIVATE copy of the Unity project, so several
# builders can check their code in parallel. It never touches the real project
# (C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandArena) and never runs two Unity editors at once:
# every check takes one laptop-wide lock and waits its turn.
#
# Usage: Tools/quest-check.sh <builder-name> [--own | --all] [--method Class.Method]... [--fresh] [--timeout <s>]
#        Tools/quest-check.sh <builder-name> --last          show the output of this builder's latest check again
#   <builder-name>  lower-case name of your private copy: C:\kinect\unity-scratch\<builder-name>\WandArena.
#                   It is created on first use by copying the real project WITH its Library (2 GB, under a minute).
#   --own           check only the shared code plus YOUR folders: the other builders' folders are left out, so
#                   their half-written files cannot break your check. Default for the names level, gameplay, fx.
#   --all           check everything that is in the mirror right now. Default for every other name.
#   --method X.Y    after compiling, run this static editor method (-executeMethod); repeatable, run in order,
#                   stops at the first failure. Without --method Unity only compiles the scripts.
#                   Useful ones: QuestBuild.SceneOnly (build the quest scene), QuestShaderCheck.Run (compile shaders).
#   --fresh         delete the private copy first and copy the real project again
#   --timeout <s>   seconds one Unity run may take (default 2400; start-up sometimes waits ~5 min for the network)
#
# Who owns which folder (QUEST-SPEC.md, "File ownership"): a folder named Level, Gameplay or Fx anywhere under
# Assets/Quest belongs to that builder, e.g. Assets/Quest/Scripts/Level, Assets/Quest/Editor/Fx,
# Assets/Quest/Shaders/Fx. Everything else (Assets/Arena, Assets/Quest/*/Contract, KinectWand) is shared.
#
# What is copied: kinect/unity/KinectWand -> Assets/KinectWand, and from this mirror Assets/Arena + Assets/Quest:
# every small file always, files over 256 KB only when changed since this builder's last check. Source files
# (.cs, .shader, .hlsl, ...) that are not in the set are deleted from the private copy.
#
# Output: the 'error CS' / 'warning CS' lines of the Unity log, then
#   == RESULT: OK | 0 error(s), 2 warning(s) | builder 'level' | 36 s | copy: C:\kinect\unity-scratch\level\WandArena
# Exit code 0 = OK, 1 = failed. A check takes under a minute when Unity starts quickly, several minutes when it
# does not, and longer while others are queued: run it in the background (or with a long timeout) and wait.
# The check runs on the laptop by itself: if this script is interrupted or the connection breaks, it still
# finishes there (and holds the lock until it does); see its result with --last.
set -euo pipefail

usage() { sed -n '2,32p' "$0"; }

builder=""
mode=""
methods=()
fresh=0
last=0
timeout=2400
while [ $# -gt 0 ]; do
    case "$1" in
        --own) mode="own" ;;
        --all) mode="all" ;;
        --method) methods+=("${2:?--method needs Class.Method}"); shift ;;
        --fresh) fresh=1 ;;
        --last) last=1 ;;
        --timeout) timeout="${2:?--timeout needs seconds}"; shift ;;
        -h|--help) usage; exit 0 ;;
        -*) echo "unknown option: $1" >&2; exit 2 ;;
        *) if [ -z "$builder" ]; then builder="$1"; else echo "unexpected argument: $1" >&2; exit 2; fi ;;
    esac
    shift
done
[ -n "$builder" ] || { usage >&2; exit 2; }
[[ "$builder" =~ ^[a-z0-9][a-z0-9-]{0,30}$ ]] || { echo "builder name must be lower-case letters, digits or '-': $builder" >&2; exit 2; }

mirror="$(cd "$(dirname "$0")/.." && pwd)"
wand="$mirror/../KinectWand"
host="kinect-laptop"
ssh_opts=(-o BatchMode=yes -o ConnectTimeout=20 -o ServerAliveInterval=10 -o ServerAliveCountMax=3)
base="C:/kinect/tmp/quest-check/$builder"
stamp_dir="$mirror/.quest-check"      # next to .gitignore: push-arena.sh and sync-laptop.sh never copy it

# Prints the job's new output lines and follows it until it is done. Each poll is its own short SSH call, so a
# dropped connection only costs one poll. Sets $code to the job's exit code.
follow() {
    local run="$1" skip=0 fails=0 dead=0 out state n
    code=1
    while true; do
        if out=$(ssh "${ssh_opts[@]}" "$host" "powershell -NoProfile -ExecutionPolicy Bypass -File $base/$run/quest-check.ps1 -Builder $builder -RunId $run -Poll -Skip $skip" 2>/dev/null | tr -d '\r'); then
            fails=0
            n=$(printf '%s\n' "$out" | grep -c '^QC| ' || true)
            if [ "$n" -gt 0 ]; then printf '%s\n' "$out" | grep '^QC| ' | sed 's/^QC| //'; fi
            skip=$((skip + n))
            state=$(printf '%s\n' "$out" | grep '^QC-STATE ' | tail -n 1 || true)
            case "$state" in
                "QC-STATE done "*) code="${state#QC-STATE done }"; [[ "$code" =~ ^-?[0-9]+$ ]] || code=1; return 0 ;;
                "QC-STATE dead")
                    dead=$((dead + 1))
                    if [ "$dead" -ge 4 ]; then echo "!! the check stopped on the laptop without a result (run $run)" >&2; return 0; fi ;;
                *) dead=0 ;;
            esac
        else
            fails=$((fails + 1))
            if [ "$fails" -eq 3 ]; then echo "   (the laptop does not answer; the check goes on there, still trying)" >&2; fi
            if [ "$fails" -ge 60 ]; then
                echo "!! lost the laptop for too long. The check finishes by itself; see it with: Tools/quest-check.sh $builder --last" >&2
                return 0
            fi
        fi
        sleep 5
    done
}

if [ "$last" = 1 ]; then
    run=$(ssh "${ssh_opts[@]}" "$host" "Get-ChildItem $base -Directory -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1 -ExpandProperty Name" | tr -d '\r')
    [ -n "$run" ] || { echo "no check of '$builder' found on the laptop" >&2; exit 1; }
    echo "== quest-check '$builder': run $run"
    follow "$run"
    exit "$code"
fi

# The folder names of the three builders. --own leaves out the folders of the two others.
owners=(Level Gameplay Fx)
case "$builder" in
    level) mine="Level" ;;
    gameplay) mine="Gameplay" ;;
    fx) mine="Fx" ;;
    *) mine="" ;;
esac
[ -n "$mode" ] || { if [ -n "$mine" ]; then mode="own"; else mode="all"; fi; }
# One stamp per mode: an --own check leaves the other builders' big files out, so it must not mark them as
# sent for a later --all check of the same builder.
stamp="$stamp_dir/$builder-$mode.stamp"
if [ "$mode" = "own" ] && [ -z "$mine" ]; then
    echo "--own needs one of the builder names level, gameplay, fx (got '$builder')" >&2; exit 2
fi
[ -d "$wand/Scripts" ] || { echo "missing $wand/Scripts" >&2; exit 1; }

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
touch "$tmp/now"
cd "$mirror"

# ---- the file set: Assets/Arena + Assets/Quest, without the other builders' folders in --own mode
roots=(Assets/Arena)
[ -d Assets/Quest ] && roots+=(Assets/Quest)
find "${roots[@]}" -type f ! -name '.DS_Store' | sort > "$tmp/all"
if [ "$mode" = "own" ]; then
    for owner in "${owners[@]}"; do
        [ "$owner" = "$mine" ] && continue
        grep -v -E "^Assets/Quest/(.*/)?$owner/" "$tmp/all" > "$tmp/filtered" || true
        mv "$tmp/filtered" "$tmp/all"
    done
fi

# Source files of the set: the laptop deletes every other source file from the private copy.
grep -E '\.(cs|shader|hlsl|cginc|compute|asmdef|asmref)$' "$tmp/all" > "$tmp/sources.txt" || true
(cd "$wand/.." && find KinectWand -type f \( -name '*.cs' -o -name '*.asmdef' \) | sed 's|^|Assets/|') >> "$tmp/sources.txt"

# What to send: small files always; big ones (textures, models) only when changed since this builder's last
# check. A new private copy already holds the real project's Assets/Arena as of the last push-arena.sh.
if [ "$fresh" = 1 ]; then rm -f "$stamp"; fi
: > "$tmp/list"
while IFS= read -r file; do
    size=$(stat -f %z "$file")
    if [ "$size" -le 262144 ]; then echo "$file" >> "$tmp/list"; continue; fi
    if [ -f "$stamp" ]; then reference="$stamp"
    elif [[ "$file" == Assets/Arena/* ]] && [ -f "$mirror/Tools/.last-push" ]; then reference="$mirror/Tools/.last-push"
    else reference=""; fi
    if [ -z "$reference" ] || [ "$file" -nt "$reference" ]; then echo "$file" >> "$tmp/list"; fi
done < "$tmp/all"

count=$(wc -l < "$tmp/list" | tr -d ' ')
sources=$(wc -l < "$tmp/sources.txt" | tr -d ' ')
run="$(date +%m%d-%H%M%S)-$$"
echo "== quest-check '$builder' ($mode): sending $count file(s), $sources source file(s) in the set (run $run)"
COPYFILE_DISABLE=1 tar -czf "$tmp/sync.tgz" -T "$tmp/list"
mkdir -p "$tmp/kw/Assets" && cp -R "$wand" "$tmp/kw/Assets/KinectWand"
find "$tmp/kw" -name '.DS_Store' -delete
COPYFILE_DISABLE=1 tar -czf "$tmp/kw.tgz" -C "$tmp/kw" Assets

# Upload and start. Nothing runs on the laptop before the start call succeeds, so these may simply be retried.
options="-TimeoutSec $timeout"
[ "$fresh" = 1 ] && options="$options -Fresh"
if [ ${#methods[@]} -gt 0 ]; then
    joined=$(IFS=,; echo "${methods[*]}")
    options="$options -Methods '$joined'"
fi
started=0
for attempt in 1 2 3 4; do
    if ssh "${ssh_opts[@]}" "$host" "New-Item -ItemType Directory -Force $base/$run | Out-Null" \
        && scp -q "${ssh_opts[@]}" "$tmp/sync.tgz" "$tmp/kw.tgz" "$tmp/sources.txt" "$mirror/Tools/quest-check.ps1" "$host:$base/$run/" \
        && reply=$(ssh "${ssh_opts[@]}" "$host" "powershell -NoProfile -ExecutionPolicy Bypass -File $base/$run/quest-check.ps1 -Builder $builder -RunId $run -Start $options") \
        && [[ "$reply" == *QC-STARTED* ]]; then
        started=1
        break
    fi
    echo "   (could not reach the laptop, attempt $attempt of 4)" >&2
    sleep 10
done
[ "$started" = 1 ] || { echo "!! could not start the check on $host" >&2; exit 1; }

follow "$run" | tee "$tmp/output"
code="${PIPESTATUS[0]}"
# follow runs in a pipeline (a subshell), so take the result from what it printed.
if grep -q '^== RESULT: OK' "$tmp/output"; then code=0; else code=1; fi
# Only a check that reached Unity counts as "synced": otherwise the big files are sent again next time.
if grep -q '^== RESULT:' "$tmp/output"; then
    mkdir -p "$stamp_dir"
    mv "$tmp/now" "$stamp"
fi
exit "$code"
