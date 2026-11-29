#!/bin/bash
# Leave one session out, through the bridge itself (the default classifier: templates + veto model).
#
# For every session K of ml/data/strokes.jsonl, the templates and the veto model are made from the OTHER
# sessions only (templates/make_templates.py and model/train_veto.py with --leave-out-session K), and
# "WandBridge segments" runs session K's recordings with them, once with the default rules and once with
# --swipe-from-rest. The exports of all folds together are then scored with labeling/bridge_report.py, so
# every stroke is judged by a bridge that never saw its session, with everything the bridge really does
# (return strokes, joined zigzag pieces, the fixed RecognizerOptions such as RejectMargin 0.1).
#
# Usage (from anywhere on the Mac):  kinect/ml/bridge_loso.sh [workspace]
#   workspace  scratch folder on the Kinect laptop (C:\kinect\build\<workspace>), default ml-loso
# Writes kinect/ml/work/loso/<K>/{gestures.txt,veto.txt}, work/loso/segments.jsonl and
# work/loso/segments.swipe-from-rest.jsonl, and the two reports work/loso/report*.md (also printed).
set -euo pipefail
ml_dir="$(cd "$(dirname "$0")" && pwd)"
kinect_dir="$(cd "$ml_dir/.." && pwd)"
py="$ml_dir/.venv/bin/python"
ws="${1:-ml-loso}"
remote="C:/kinect/build/$ws"
exe="$remote/src/WandBridge/bin/Release/net48/WandBridge.exe"
out="$ml_dir/work/loso"

# The sessions and the time stamps of their recordings ("1 162804"), from the dataset. Only the first student's
# sessions (kinect/recordings/real): the class people are not run through the bridge here (their folds' files
# would have to be exported per person); each fold's files are still made from ALL other sessions, class included.
sessions="$("$py" -c "
import json
seen = {}
for line in open('$ml_dir/data/strokes.jsonl', encoding='utf-8'):
    r = json.loads(line)
    if r.get('class_session'):
        continue
    seen[r['session']] = r['session_id']
for k in sorted(seen):
    print(k, seen[k])
")"

# 1. The fold files (the folds train in parallel; each is deterministic).
rm -rf "$out"
for k in $(echo "$sessions" | cut -d' ' -f1); do
    mkdir -p "$out/$k"
    "$py" "$ml_dir/templates/make_templates.py" --leave-out-session "$k" --out "$out/$k/gestures.txt" > "$out/$k/make_templates.log" &
    "$py" "$ml_dir/model/train_veto.py" --leave-out-session "$k" --out "$out/$k/veto.txt" > "$out/$k/train_veto.log" &
done
wait
for k in $(echo "$sessions" | cut -d' ' -f1); do
    echo "fold $k: $(tail -1 "$out/$k/make_templates.log")"
    echo "fold $k: $(grep '^Chosen' "$out/$k/train_veto.log")"
done

# 2. Build the bridge and copy the recordings and the fold files to the laptop.
"$kinect_dir/tools/remote-build.sh" "$ws" build WandBridge/WandBridge.csproj -c Release | tail -3
ssh -o BatchMode=yes kinect-laptop "if (Test-Path '$remote/recordings') { Remove-Item -Recurse -Force '$remote/recordings' }; if (Test-Path '$remote/loso') { Remove-Item -Recurse -Force '$remote/loso' }; New-Item -ItemType Directory -Force '$remote/recordings' | Out-Null"
scp -q -o BatchMode=yes "$kinect_dir"/recordings/real/*.rec "kinect-laptop:$remote/recordings/"
scp -q -r -o BatchMode=yes "$out" "kinect-laptop:$remote/"

# 3. Each session's recordings with its fold's files, with the default rules and with --swipe-from-rest.
while read -r k stamp; do
    for variant in default swipe-from-rest; do
        flag=""; [ "$variant" = swipe-from-rest ] && flag="--swipe-from-rest"
        ssh -n -o BatchMode=yes kinect-laptop "Set-Location '$remote/recordings'; & '$exe' segments *_$stamp.rec --templates '$remote/loso/$k/gestures.txt' --model '$remote/loso/$k/veto.txt' $flag --out '$remote/loso/$k/segments.$variant.jsonl'; exit \$LASTEXITCODE" | tr -d '\r' > "$out/$k/segments.$variant.log"
        scp -q -o BatchMode=yes "kinect-laptop:$remote/loso/$k/segments.$variant.jsonl" "$out/$k/"
    done
done <<< "$sessions"

# 4. All folds together, scored against the labels.
for variant in default swipe-from-rest; do
    name="segments"; [ "$variant" = swipe-from-rest ] && name="segments.swipe-from-rest"
    cat "$out"/*/segments.$variant.jsonl > "$out/$name.jsonl"
    report="$out/report${name#segments}.md"
    "$py" "$ml_dir/labeling/bridge_report.py" --export "$out/$name.jsonl" > "$report"
    echo; echo "## Leave one session out through the bridge ($variant)"; echo
    cat "$report"
done
