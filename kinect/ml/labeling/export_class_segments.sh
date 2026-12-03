#!/bin/bash
# Exports every movement of one class session's recordings with the bridge's "segments" command, twice:
#   kinect/ml/work/class/class-YYYYMMDD/segments.jsonl        the wand tip from the skeleton's hand (as the game runs now)
#   kinect/ml/work/class/class-YYYYMMDD/segments.irtip.jsonl  --ir-tip: the recorded infrared tip steers the wand
#                                                             (only the takes recorded with the tip)
# Each stroke keeps its person, take, variant and hand (labeling/class_export.py). Next step: propose_labels.py.
#
# Usage (from anywhere on the Mac):
#   kinect/ml/labeling/export_class_segments.sh CLASS_DIR [--workspace WS] [--exe LAPTOP_EXE] [--all] [--dry-run]
#     CLASS_DIR    the pulled session, e.g. kinect/recordings/class/20261127 (kinect/tools/class-pull.sh)
#     --workspace  scratch folder on the Kinect laptop (C:\kinect\build\<WS>), default ml-data; the bridge is built
#                  there from this Mac's kinect/src (tools/remote-build.sh), as export_segments.sh does
#     --exe        use this bridge on the laptop instead of building one, e.g. C:/kinect/class/recorder/KinectRecorder.exe
#     --all        also export the tape check and the practice games (no labels: for looking only)
#     --dry-run    stage the files and print the laptop commands without running them
# The recordings are copied from this Mac to the laptop (unique flat names such as p01__raise.rec), so the export
# always matches the Mac's copy. Left-handed takes get --left-handed (the bridge also reads '# hand=left').
set -euo pipefail
ml_dir="$(cd "$(dirname "$0")/.." && pwd)"
kinect_dir="$(cd "$ml_dir/.." && pwd)"
py="$ml_dir/.venv/bin/python"
[ -x "$py" ] || py=python3

class_dir=""; ws="ml-data"; exe=""; all=""; dry=""
while [ $# -gt 0 ]; do
    case "$1" in
        --workspace) ws="$2"; shift 2 ;;
        --exe) exe="$2"; shift 2 ;;
        --all) all="--all"; shift ;;
        --dry-run) dry=1; shift ;;
        -h|--help) sed -n '2,19p' "$0"; exit 0 ;;
        -*) echo "unknown option $1" >&2; exit 2 ;;
        *) class_dir="$1"; shift ;;
    esac
done
[ -n "$class_dir" ] || { sed -n '2,19p' "$0"; exit 2; }

remote="C:/kinect/build/$ws"
[ -n "$exe" ] || exe="$remote/src/WandBridge/bin/Release/net48/WandBridge.exe"
run() { if [ -n "$dry" ]; then printf '[dry-run]'; printf ' %q' "$@"; echo; else "$@"; fi; }

# 1. Stage: links with flat names, the manifest and the list of segments calls.
work="$("$py" "$ml_dir/labeling/class_export.py" stage "$class_dir" --work "$ml_dir/work/class" $all)"
rm -rf "$work/raw"; mkdir -p "$work/raw"

# 2. The bridge on the laptop (built from this Mac's source unless --exe).
if [ -z "$dry" ] && ! ssh -o BatchMode=yes -o ConnectTimeout=10 kinect-laptop "exit 0" 2>/dev/null; then
    echo "The Kinect laptop does not answer (ssh kinect-laptop). Staged in $work; run this again when it is online." >&2
    exit 1
fi
if [[ "$exe" == "$remote/src/"* ]]; then
    if [ -n "$dry" ]; then run "$kinect_dir/tools/remote-build.sh" "$ws" build WandBridge/WandBridge.csproj -c Release
    else "$kinect_dir/tools/remote-build.sh" "$ws" build WandBridge/WandBridge.csproj -c Release | tail -3; fi
fi

# 3. Copy the recordings (scp follows the links) and run the calls.
run ssh -o BatchMode=yes kinect-laptop "if (Test-Path '$remote/class') { Remove-Item -Recurse -Force '$remote/class' }; New-Item -ItemType Directory -Force '$remote/class/out' | Out-Null"
run scp -q -o BatchMode=yes "$work"/upload/*.rec "kinect-laptop:$remote/class/"
failed=""
while IFS=$'\t' read -r export hand name files; do
    flags=""
    [ "$hand" = left ] && flags="$flags --left-handed"
    [ "$export" = irtip ] && flags="$flags --ir-tip"
    echo "segments: $name ($(echo "$files" | wc -w | tr -d ' ') recordings)"
    if [ -n "$dry" ]; then
        run ssh -n -o BatchMode=yes kinect-laptop "Set-Location '$remote/class'; & '$exe' segments $files$flags --out '$remote/class/out/$name.jsonl'; exit \$LASTEXITCODE"
        continue
    fi
    if ssh -n -o BatchMode=yes kinect-laptop "Set-Location '$remote/class'; & '$exe' segments $files$flags --out '$remote/class/out/$name.jsonl'; exit \$LASTEXITCODE" | tr -d '\r' > "$work/raw/$name.log"; then
        scp -q -o BatchMode=yes "kinect-laptop:$remote/class/out/$name.jsonl" "$work/raw/"
        tail -1 "$work/raw/$name.log"
    else
        failed="$failed $name"
        echo "WARNING: segments failed for $name (see $work/raw/$name.log):" >&2
        tail -3 "$work/raw/$name.log" >&2
    fi
done < "$work/calls.tsv"

# 4. Back to the class names and metadata.
if [ -n "$dry" ]; then
    echo "[dry-run] then: $py $ml_dir/labeling/class_export.py merge $work"
    exit 0
fi
"$py" "$ml_dir/labeling/class_export.py" merge "$work"
if [ -n "$failed" ]; then
    echo "RESULT: incomplete, failed:$failed (a failed irtip call leaves the default export usable)"
    exit 1
fi
echo "RESULT: ok. Next: $py $ml_dir/labeling/propose_labels.py $work/segments.jsonl"
