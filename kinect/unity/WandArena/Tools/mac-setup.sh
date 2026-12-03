#!/bin/bash
# Sets up this WandArena mirror as a Unity project on the Mac (INTEGRATOR; QUEST-SPEC-ACTS-2-3.md section 10):
#   1. refuses any editor but 6000.3.28f1 (the editor's path and Info.plist, and ProjectSettings/ProjectVersion.txt):
#      this Mac also has 6000.6.7f1, which would upgrade the project so the laptop could no longer open it
#   2. kinect/unity/KinectWand/ -> Assets/KinectWand/ (rsync -a --delete; README.md included, as push-arena.sh and
#      quest-check.sh copy the whole folder), after checking that every file there has its .meta: without one, Unity
#      would make up a new GUID that the next sync deletes again, and the scenes would lose WandInput and ArduinoLink
#   3. checks that every m_Script GUID in Quest.unity and Arena.unity resolves to a .meta under Assets or under
#      Library/PackageCache (Tools/mac-guid-check.py) and fails loudly if one does not
#
# Usage: Tools/mac-setup.sh [--import] [--timeout <s>]
#        Tools/mac-setup.sh --check                    only step 3: no sync, no Unity
#        Tools/mac-setup.sh --compare-laptop [<dir>]   compare kinect/unity/KinectWand's .meta GUIDs with the
#                                                      laptop's Assets/KinectWand (or a copy of that folder in <dir>)
#   --import     after step 3, the first import exactly as section 10 says, in batch mode:
#                  Unity -batchmode -projectPath . -executeMethod QuestBuild.SceneOnly -logFile Logs/mac-setup-import.log -quit
#                It creates Library (about 2 GB; 5-15 minutes the first time) and rebuilds Quest.unity; then step 3
#                runs again, now against Library/PackageCache. Use it again whenever Library was deleted.
#   --timeout    seconds the Unity run may take (default 3600)
# Before the first import, the packages' scripts (URP, uGUI) are found in the editor's own built-in packages.
set -euo pipefail

source "$(dirname "$0")/mac-common.sh"
project="$MAC_MIRROR"
import=0
check_only=0
compare=0
compare_dir=""
MAC_TIMEOUT=3600
while [ $# -gt 0 ]; do
    case "$1" in
        --import) import=1 ;;
        --check) check_only=1 ;;
        --compare-laptop) compare=1; if [ $# -gt 1 ] && [ "${2#-}" = "$2" ]; then compare_dir="$2"; shift; fi ;;
        --timeout) MAC_TIMEOUT="${2:?--timeout needs seconds}"; shift ;;
        -h|--help) sed -n '2,20p' "$0"; exit 0 ;;
        *) echo "unknown argument: $1" >&2; exit 2 ;;
    esac
    shift
done
builtin_packages="${UNITY%/MacOS/Unity}/Resources/PackageManager/BuiltInPackages"

# ---- the laptop's GUIDs against ours (section 10: "check against the laptop's Assets/KinectWand/**/*.meta")
if [ "$compare" = 1 ]; then
    tmp="$(mktemp -d)"
    trap 'rm -rf "$tmp"' EXIT
    laptop_path="C:/Users/Magnus/Desktop/wizard_game/kinect/unity/WandArena/Assets/KinectWand"
    if [ -z "$compare_dir" ]; then
        echo "== fetching kinect-laptop:$laptop_path"
        scp -q -r -o BatchMode=yes -o ConnectTimeout=10 "kinect-laptop:$laptop_path" "$tmp/" \
            || mac_die "could not copy $laptop_path from kinect-laptop"
        compare_dir="$tmp/KinectWand"
    fi
    [ -d "$compare_dir" ] || mac_die "no folder $compare_dir"
    guid_of() { [ -f "$1" ] || return 0; sed -n 's/^guid: *\([0-9a-f]*\).*/\1/p' "$1" | tr -d '\r' | head -n 1; }
    differs=0
    echo "== kinect/unity/KinectWand (ours) against $compare_dir (laptop)"
    for meta in $(cd "$MAC_WAND" && find . -name '*.meta' | sed 's|^\./||' | sort); do
        ours=$(guid_of "$MAC_WAND/$meta")
        theirs=$(guid_of "$compare_dir/$meta")
        if [ -z "$theirs" ]; then state="not on the laptop"
        elif [ "$ours" = "$theirs" ]; then state="same"
        else state="DIFFERS (laptop $theirs)"; case "$meta" in *.cs.meta) differs=$((differs + 1)) ;; esac; fi
        printf '   %-34s %s  %s\n' "$meta" "$ours" "$state"
    done
    for meta in $(cd "$compare_dir" && find . -name '*.meta' | sed 's|^\./||' | sort); do
        [ -f "$MAC_WAND/$meta" ] || printf '   %-34s %s  only on the laptop\n' "$meta" "$(guid_of "$compare_dir/$meta")"
    done
    if [ "$differs" -gt 0 ]; then
        echo "!! $differs script .meta file(s) differ. The laptop's are the originals: copy its .cs.meta over ours"
        echo "   (scp kinect-laptop:$laptop_path/Scripts/<name>.cs.meta $MAC_WAND/Scripts/), then run Tools/mac-setup.sh."
        exit 1
    fi
    echo "== the script GUIDs agree (a different folder or README GUID is harmless: nothing refers to it)"
    exit 0
fi

mac_require_editor "$project"
echo "== editor $UNITY ($MAC_UNITY_VERSION), project $project"

if [ "$check_only" = 0 ]; then
    [ -d "$MAC_WAND/Scripts" ] || mac_die "missing $MAC_WAND/Scripts"
    missing=$(cd "$MAC_WAND" && find . -type f ! -name '*.meta' ! -name '.DS_Store' | while read -r file; do
        [ -f "$file.meta" ] || echo "$file"; done)
    for dir in $(cd "$MAC_WAND" && find . -mindepth 1 -type d); do
        [ -f "$MAC_WAND/$dir.meta" ] || missing="$missing $dir/"
    done
    [ -z "$missing" ] || mac_die "these files in $MAC_WAND have no .meta: $missing. Copy the laptop's (Assets/KinectWand/**/*.meta) or, for a new file nobody refers to yet, write one with a fresh GUID, before Unity opens the project."
    mkdir -p "$project/Assets/KinectWand"
    # grep -c exits 1 on no match: keep that from hiding a failed rsync (pipefail).
    changed=$(rsync -a --delete --exclude='.DS_Store' --itemize-changes "$MAC_WAND/" "$project/Assets/KinectWand/" | { grep -vc '^\.' || true; })
    echo "== synced kinect/unity/KinectWand -> Assets/KinectWand ($changed change(s))"
fi

guid_check() {
    local extra=() out code=0 script
    [ -d "$project/Library/PackageCache" ] || extra=(--editor-packages "$builtin_packages")
    out=$(python3 "$MAC_TOOLS/mac-guid-check.py" "$project" ${extra[@]+"${extra[@]}"}) || code=$?
    echo "$out"
    [ "$code" = 0 ] || return 1
    # The two the practice arena cannot do without (Arena.unity is never rebuilt by QuestBuild.Scene).
    for script in WandInput ArduinoLink; do
        echo "$out" | grep -qE "Arena\.unity +$script +[0-9a-f]{32} +Assets/KinectWand/Scripts/$script\.cs\.meta" \
            || { echo "!! Arena.unity's $script does not resolve to Assets/KinectWand/Scripts/$script.cs.meta"; return 1; }
    done
    echo "   Arena.unity: WandInput and ArduinoLink resolve to Assets/KinectWand"
}
guid_check || exit 1

if [ "$import" = 1 ]; then
    mkdir -p "$project/Logs"
    log="$project/Logs/mac-setup-import.log"
    key=$(mac_lock_key "$project")
    trap mac_unlock_all EXIT
    mac_lock "$key" "mac-setup"
    echo "== first import: Unity -batchmode -projectPath $project -executeMethod QuestBuild.SceneOnly -logFile $log -quit"
    echo "   (Library is made now; follow it with: tail -f $log)"
    mac_unity "$project" "$log" -executeMethod QuestBuild.SceneOnly
    mac_log_summary "$log"
    echo "   unity exit code $MAC_UNITY_CODE after $MAC_UNITY_SECONDS s; Library: $(du -sh "$project/Library" 2>/dev/null | cut -f1)"
    mac_unlock_all
    [ "$MAC_UNITY_CODE" = 0 ] && [ "$MAC_ERRORS" = 0 ] || { echo "== RESULT: FAILED (import) | $MAC_ERRORS error(s) | log: $log"; exit 1; }
    guid_check || exit 1
    echo "== what the import changed in git (generated files):"
    git -C "$project" status --short -- . | sed 's/^/   /' | head -n 40
fi
echo "== RESULT: OK"
