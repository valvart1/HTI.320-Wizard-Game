#!/bin/bash
# Compile-checks this mirror on the Mac in a PRIVATE copy of the Unity project per builder: the Mac's twin of
# Tools/quest-check.sh (QUEST-SPEC.md section 9), with the same options. INTEGRATOR tool. It never runs Unity on
# the real project and never runs two Unity editors on the same copy; different builders run in parallel.
#
# Usage: Tools/mac-check.sh <builder-name> [--own | --all | --own-as <builder>] [--method Class.Method]... [--fresh]
#                           [--timeout <s>] [--graphics]
#        Tools/mac-check.sh <builder-name> --last          show the output of this builder's latest check again
#   <builder-name>  lower-case name of your private copy: <scratch>/<builder-name>/WandArena (the folder is printed;
#                   see Tools/mac-common.sh for <scratch>). It is made on first use from the real project WITH its
#                   Library, as APFS clones (cp -c: seconds, no extra disk space). Run Tools/mac-setup.sh --import
#                   once first: the real project needs its Library.
#   --own           check only the shared code plus YOUR folders: the other builders' folders are left out, so their
#                   half-written files cannot break your check. Default for the names level, gameplay, fx. For any
#                   other name (integrator) --own is the shared code alone: Level, Gameplay and Fx all left out.
#   --own-as <b>    in this copy, the file set of builder <b>'s --own (level, gameplay or fx): e.g. the INTEGRATOR's
#                   test copy with only the contract and GAMEPLAY's folders, without touching GAMEPLAY's own copy.
#   --all           check everything that is in the mirror right now. Default for every other name.
#   --method X.Y    after compiling, run this static editor method (-executeMethod); repeatable, run in order, stops
#                   at the first failure. Without --method Unity only compiles the scripts.
#                   Useful ones: QuestBuild.SceneOnly (build the quest scene), QuestShaderCheck.Run (compile the
#                   shaders; on the Mac for Metal: the D3D11 compile is still the laptop's, quest-check.sh),
#                   QuestBuildMac.BuildMac (a macOS player into <copy>/BuildMac; Tools/mac-run.sh runs it).
#   --fresh         delete the private copy first and clone the real project again
#   --timeout <s>   seconds one Unity run may take (default 2400)
#   --graphics      run Unity with a graphics device (the default is -nographics, as quest-check)
#
# Who owns which folder (QUEST-SPEC.md, "File ownership"): a folder named Level, Gameplay or Fx anywhere under
# Assets/Quest belongs to that builder. Everything else (Assets/Arena, Assets/Quest/*/Contract, KinectWand) is shared.
#
# Before each check the copy is synced from the mirror: Assets (without Assets/KinectWand, which comes from
# kinect/unity/KinectWand with --delete), ProjectSettings and Packages, by rsync (changed files only). In --own mode
# the other builders' folders are not sent. Source files (.cs, .shader, .hlsl, ...) under Assets/Arena, Assets/Quest
# and Assets/KinectWand that are not in the set are deleted from the copy with their .meta; generated files stay.
#
# Output: the 'error CS' / 'warning CS' lines of the Unity log, the [Quest...] / [Arena...] / exception lines, then
#   == RESULT: OK | 0 error(s), 2 warning(s) | builder 'level' | 36 s | copy: <scratch>/level/WandArena
# Exit code 0 = OK, 1 = failed. The two CS0618 warnings in Assets/Arena/Editor are old and not yours.
set -euo pipefail

source "$(dirname "$0")/mac-common.sh"

usage() { sed -n '2,38p' "$0"; }
builder=""
mode=""
own_as=""
methods=()
fresh=0
last=0
graphics=0
MAC_TIMEOUT=2400
while [ $# -gt 0 ]; do
    case "$1" in
        --own) mode="own" ;;
        --all) mode="all" ;;
        --own-as) mode="own"; own_as="${2:?--own-as needs level, gameplay or fx}"; shift ;;
        --method) methods+=("${2:?--method needs Class.Method}"); shift ;;
        --fresh) fresh=1 ;;
        --last) last=1 ;;
        --graphics) graphics=1 ;;
        --timeout) MAC_TIMEOUT="${2:?--timeout needs seconds}"; shift ;;
        -h|--help) usage; exit 0 ;;
        -*) echo "unknown option: $1" >&2; exit 2 ;;
        *) if [ -z "$builder" ]; then builder="$1"; else echo "unexpected argument: $1" >&2; exit 2; fi ;;
    esac
    shift
done
[ -n "$builder" ] || { usage >&2; exit 2; }
[[ "$builder" =~ ^[a-z0-9][a-z0-9-]{0,30}$ ]] || { echo "builder name must be lower-case letters, digits or '-': $builder" >&2; exit 2; }
[ "$builder" != "real" ] || { echo "'real' is the name mac-run.sh uses for the real project; pick another" >&2; exit 2; }

mirror="$MAC_MIRROR"
root="$(mac_scratch_root)"
copy="$root/$builder/WandArena"
runs="$root/$builder/runs"

if [ "$last" = 1 ]; then
    # The newest check: mac-run.sh keeps its player runs (Player.log, no output.txt) in the same folder.
    latest=$(ls -1 "$runs" 2>/dev/null | sort | while read -r d; do [ -f "$runs/$d/output.txt" ] && echo "$d"; done | tail -n 1 || true)
    [ -n "$latest" ] && [ -f "$runs/$latest/output.txt" ] || { echo "no check of '$builder' found in $runs" >&2; exit 1; }
    echo "== mac-check '$builder': run $latest"
    cat "$runs/$latest/output.txt"
    grep -q '^== RESULT: OK' "$runs/$latest/output.txt"
    exit $?
fi

owners=(Level Gameplay Fx)
case "${own_as:-$builder}" in
    level) mine="Level" ;;
    gameplay) mine="Gameplay" ;;
    fx) mine="Fx" ;;
    *) mine="" ;;
esac
if [ -n "$own_as" ] && [ -z "$mine" ]; then echo "--own-as needs level, gameplay or fx (got '$own_as')" >&2; exit 2; fi
[ -n "$mode" ] || { if [ -n "$mine" ]; then mode="own"; else mode="all"; fi; }
if [ "$mode" = "own" ] && [ -z "$mine" ]; then
    echo "== --own for '$builder': the shared code alone (the contract, Assets/Arena, KinectWand); Level, Gameplay and Fx are left out"
fi
mac_require_editor "$mirror"
[ -d "$MAC_WAND/Scripts" ] || mac_die "missing $MAC_WAND/Scripts"
[ -d "$mirror/Library" ] || mac_die "the real project has no Library yet: run Tools/mac-setup.sh --import first"

run="$(date +%m%d-%H%M%S)-$$"
mkdir -p "$runs/$run"
out="$runs/$run/output.txt"
tmp="$(mktemp -d)"
trap 'mac_unlock_all; rm -rf "$tmp"' EXIT

# Everything below is printed and saved for --last.
exec > >(tee "$out") 2>&1
started=$(date +%s)
mac_lock "$(mac_lock_key "$copy")" "mac-check $builder"

# ---- 1. the private copy: clones of the real project (its Library included)
if [ "$fresh" = 1 ] && [ -d "$copy" ]; then echo "== --fresh: deleting $copy"; rm -rf "$copy"; fi
if [ ! -d "$copy/Library" ]; then
    rm -rf "$copy"
    mkdir -p "$copy"
    # Not while Unity works on the real project (its Library would be half written).
    mac_lock "$(mac_lock_key "$mirror")" "mac-check $builder (cloning)"
    clone_start=$(date +%s)
    for part in Assets Library Packages ProjectSettings; do
        cp -cR "$mirror/$part" "$copy/$part"
    done
    mac_unlock "$(mac_lock_key "$mirror")"
    echo "== new private copy $copy (cloned in $(( $(date +%s) - clone_start )) s)"
fi

# ---- 2. the file set: Assets without KinectWand, and without the other builders' folders in --own mode
cd "$mirror"
excludes=(--exclude='.DS_Store' --exclude='/KinectWand/' --exclude='/KinectWand.meta')
if [ "$mode" = "own" ]; then
    for owner in "${owners[@]}"; do
        [ "$owner" = "$mine" ] && continue
        excludes+=(--exclude="/Quest/$owner/" --exclude="/Quest/**/$owner/")
    done
fi
find Assets -type f ! -name '.DS_Store' ! -path 'Assets/KinectWand/*' ! -name 'KinectWand.meta' | sort > "$tmp/all"
if [ "$mode" = "own" ]; then
    for owner in "${owners[@]}"; do
        [ "$owner" = "$mine" ] && continue
        { grep -v -E "^Assets/Quest/(.*/)?$owner/" "$tmp/all" || true; } > "$tmp/filtered"
        mv "$tmp/filtered" "$tmp/all"
    done
fi
{ grep -E '\.(cs|shader|hlsl|cginc|compute|asmdef|asmref)$' "$tmp/all" || true; } > "$tmp/sources.txt"
(cd "$MAC_WAND/.." && find KinectWand -type f \( -name '*.cs' -o -name '*.asmdef' \) | sed 's|^|Assets/|') >> "$tmp/sources.txt"
sources=$(wc -l < "$tmp/sources.txt" | tr -d ' ')

sent=$(rsync -a --itemize-changes "${excludes[@]}" "$mirror/Assets/" "$copy/Assets/" | { grep -c '^>f' || true; })
sent_kw=$(rsync -a --delete --exclude='.DS_Store' --itemize-changes "$MAC_WAND/" "$copy/Assets/KinectWand/" | { grep -c '^>f' || true; })
rsync -a --exclude='.DS_Store' "$mirror/ProjectSettings/" "$copy/ProjectSettings/"
rsync -a --exclude='.DS_Store' "$mirror/Packages/" "$copy/Packages/"
removed=0
while IFS= read -r file; do
    relative="${file#$copy/}"
    grep -qxF "$relative" "$tmp/sources.txt" && continue
    rm -f "$file" "$file.meta"
    removed=$((removed + 1))
    [ "$removed" -le 12 ] && echo "   removed (not in this check's file set): $relative"
done < <(cd "$copy" && find "$copy/Assets/Arena" "$copy/Assets/Quest" "$copy/Assets/KinectWand" -type f \
         \( -name '*.cs' -o -name '*.shader' -o -name '*.hlsl' -o -name '*.cginc' -o -name '*.compute' -o -name '*.asmdef' -o -name '*.asmref' \) 2>/dev/null)
echo "== mac-check '$builder' ($mode): sent $((sent + sent_kw)) changed file(s), $sources source file(s) in the set$([ "$removed" -gt 0 ] && echo ", $removed removed from the copy") (run $run)"

# ---- 3. Unity, once per method (or once to compile only)
[ ${#methods[@]} -gt 0 ] || methods=("")
ok=1; errors=0; warnings=0; n=0
for method in "${methods[@]}"; do
    n=$((n + 1))
    log="$runs/$run/unity-$n.log"
    args=()
    [ "$graphics" = 1 ] || args+=(-nographics)
    [ -z "$method" ] || args+=(-executeMethod "$method")
    echo "== Unity run $n of ${#methods[@]}: $([ -n "$method" ] && echo "-executeMethod $method" || echo "compile only")"
    mac_unity "$copy" "$log" ${args[@]+"${args[@]}"}
    mac_log_summary "$log"
    errors=$((errors + MAC_ERRORS)); warnings=$((warnings + MAC_WARNINGS))
    echo "   unity exit code $MAC_UNITY_CODE after $MAC_UNITY_SECONDS s (log: $log)"
    if [ "$MAC_UNITY_CODE" != 0 ] || [ "$MAC_ERRORS" != 0 ]; then ok=0; break; fi
done
total=$(( $(date +%s) - started ))
echo "== RESULT: $([ "$ok" = 1 ] && echo OK || echo FAILED) | $errors error(s), $warnings warning(s) | builder '$builder' | $total s | copy: $copy"
[ "$ok" = 1 ]
