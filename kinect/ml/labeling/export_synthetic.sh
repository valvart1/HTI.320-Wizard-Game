#!/bin/bash
# Makes the synthetic training strokes kinect/ml/data/synthetic_strokes.jsonl: textbook gestures from the
# bridge's own generator ("WandBridge synth": thrust, circle, zigzag, swipe_up, seeds 1-6, 5 repetitions
# each), cut into movements by "WandBridge segments" exactly like the real recordings. train_veto.py adds
# them to the real strokes, so the veto model knows that small, plain gestures are spells too.
# Usage (from anywhere on the Mac):  kinect/ml/labeling/export_synthetic.sh [workspace]
#   workspace  scratch folder on the Kinect laptop (C:\kinect\build\<workspace>), default ml-data
# The same bridge code always gives the same file (fixed seeds).
set -euo pipefail
kinect_dir="$(cd "$(dirname "$0")/../.." && pwd)"
ws="${1:-ml-data}"
remote="C:/kinect/build/$ws"
exe="$remote/src/WandBridge/bin/Release/net48/WandBridge.exe"

"$kinect_dir/tools/remote-build.sh" "$ws" build WandBridge/WandBridge.csproj -c Release | tail -3

ssh -o BatchMode=yes kinect-laptop "if (Test-Path '$remote/synthetic') { Remove-Item -Recurse -Force '$remote/synthetic' }; New-Item -ItemType Directory -Force '$remote/synthetic' | Out-Null"
for g in circle swipe_up thrust zigzag; do
    for seed in 1 2 3 4 5 6; do
        ssh -o BatchMode=yes kinect-laptop "& '$exe' synth '$remote/synthetic/synth_${g}_$seed.rec' $g --seed $seed --repeat 5 | Out-Null; exit \$LASTEXITCODE"
    done
done
# --classifier templates: the bridge_* fields say what the templates alone did (only the frames are used).
ssh -o BatchMode=yes kinect-laptop "Set-Location '$remote/synthetic'; & '$exe' segments *.rec --out '$remote/synthetic_strokes.jsonl' --classifier templates; exit \$LASTEXITCODE" | tr -d '\r' | tail -2

scp -q -o BatchMode=yes "kinect-laptop:$remote/synthetic_strokes.jsonl" "$kinect_dir/ml/data/synthetic_strokes.jsonl"
echo "Saved $kinect_dir/ml/data/synthetic_strokes.jsonl ($(wc -l < "$kinect_dir/ml/data/synthetic_strokes.jsonl" | tr -d ' ') strokes)."
