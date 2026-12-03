#!/bin/bash
# Gives the real project's new files their .meta from a private copy, so that their GUIDs stay the ones every copy
# and the generated scene already use (INTEGRATOR tool, before the real build and the commit). A file under
# Assets/Quest that Unity has never imported in the real project has no .meta; the next import there would give it
# a new random GUID. A private copy of Tools/mac-check.sh has imported it already: this copies that .meta.
#
# Usage: Tools/mac-meta-copy.sh <builder> [--apply] [--all-assets]
#   <builder>     the private copy whose .meta files to take (Tools/mac-check.sh <builder>; it must be synced and
#                 compiled with everyone's files, --all)
#   --apply       copy them (default: only list what would be copied)
#   --all-assets  also generated assets (Materials, Meshes, Textures, Settings, Scenes, ...); by default only source
#                 files (.cs, .shader, .hlsl, .cginc, .json, .md, .txt) and folders, since the real build regenerates
#                 the assets and their .meta with them
# Never overwrites a .meta the real project has; never touches Assets/Arena or Assets/KinectWand (synced by
# Tools/mac-setup.sh). Exit code 0 = nothing missing afterwards (or, without --apply, nothing to copy), 1 = otherwise.
set -euo pipefail
# (the body is one block: bash reads it whole before it runs, so editing this file during a run is safe)
{
source "$(dirname "$0")/mac-common.sh"

name=""
apply=0
all_assets=0
while [ $# -gt 0 ]; do
    case "$1" in
        --apply) apply=1 ;;
        --all-assets) all_assets=1 ;;
        -h|--help) sed -n '2,15p' "$0"; exit 0 ;;
        -*) echo "unknown option: $1" >&2; exit 2 ;;
        *) [ -z "$name" ] && name="$1" || { echo "one builder only" >&2; exit 2; } ;;
    esac
    shift
done
[ -n "$name" ] && [ "$name" != real ] || { sed -n '2,15p' "$0" >&2; exit 2; }
copy="$(mac_scratch_root)/$name/WandArena"
[ -d "$copy/Assets/Quest" ] || mac_die "no private copy at $copy (run Tools/mac-check.sh $name --all first)"

cd "$MAC_MIRROR"
source_file() {
    case "$1" in *.cs|*.shader|*.hlsl|*.cginc|*.json|*.md|*.txt|*.asmdef) return 0 ;; *) return 1 ;; esac
}
copied=0; missing=0; nocopy=()
while IFS= read -r path; do
    [ -e "$path.meta" ] && continue
    if [ -f "$path" ] && [ "$all_assets" = 0 ] && ! source_file "$path"; then continue; fi
    if [ -f "$copy/$path.meta" ]; then
        guid=$(sed -n 's/^guid: //p' "$copy/$path.meta" | head -n 1)
        if [ "$apply" = 1 ]; then
            cp "$copy/$path.meta" "$path.meta"
            echo "   copied   $path.meta  ($guid)"
        else
            echo "   to copy  $path.meta  ($guid)"
        fi
        copied=$((copied + 1))
    else
        nocopy+=("$path")
        missing=$((missing + 1))
    fi
done < <(find Assets/Quest \( -name '.*' -prune \) -o \( ! -name '*.meta' -print \) | sed '1d' | sort)
for path in ${nocopy[@]+"${nocopy[@]}"}; do echo "   no .meta in the copy either: $path (sync and compile it: Tools/mac-check.sh $name --all)"; done
if [ "$apply" = 1 ]; then
    echo "== RESULT: $copied .meta file(s) copied from '$name', $missing still without one"
    [ "$missing" = 0 ]
else
    echo "== RESULT: $copied .meta file(s) to copy from '$name' (--apply copies them), $missing without one in the copy"
    [ "$copied" = 0 ] && [ "$missing" = 0 ]
fi
exit
}
