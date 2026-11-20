#!/bin/bash
# Exports every movement of the real recordings with the bridge's "segments" command and saves it as
# kinect/ml/work/segments_raw.jsonl (the input of label_strokes.py).
# Usage (from anywhere on the Mac):  kinect/ml/labeling/export_segments.sh [workspace]
#   workspace  scratch folder on the Kinect laptop (C:\kinect\build\<workspace>), default ml-data
# The bridge only builds on the laptop: this builds it there (tools/remote-build.sh), copies this Mac's
# kinect/recordings/real/*.rec next to it, runs "WandBridge segments" with the shipped templates
# (src/WandBridge/templates/gestures.txt, so the bridge_* fields say what the current bridge does)
# and copies the result back.
set -euo pipefail
kinect_dir="$(cd "$(dirname "$0")/../.." && pwd)"
ws="${1:-ml-data}"
remote="C:/kinect/build/$ws"
exe="$remote/src/WandBridge/bin/Release/net48/WandBridge.exe"

"$kinect_dir/tools/remote-build.sh" "$ws" build WandBridge/WandBridge.csproj -c Release | tail -3

ssh -o BatchMode=yes kinect-laptop "if (Test-Path '$remote/recordings') { Remove-Item -Recurse -Force '$remote/recordings' }; New-Item -ItemType Directory -Force '$remote/recordings' | Out-Null"
scp -q -o BatchMode=yes "$kinect_dir"/recordings/real/*.rec "kinect-laptop:$remote/recordings/"
ssh -o BatchMode=yes kinect-laptop "Set-Location '$remote/recordings'; & '$exe' segments *.rec --out '$remote/segments_raw.jsonl'; exit \$LASTEXITCODE" | tr -d '\r'

mkdir -p "$kinect_dir/ml/work"
scp -q -o BatchMode=yes "kinect-laptop:$remote/segments_raw.jsonl" "$kinect_dir/ml/work/segments_raw.jsonl"
echo "Saved $kinect_dir/ml/work/segments_raw.jsonl ($(wc -l < "$kinect_dir/ml/work/segments_raw.jsonl" | tr -d ' ') strokes)."
