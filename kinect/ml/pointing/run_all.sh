#!/bin/bash
# Wand pointing, offline: fit the aim models (C# PointingTool), compare them on held-out people and distances,
# train the small correction and say whether it helps. One summary at the end; the full reports stay in OUT.
#
#   kinect/ml/pointing/run_all.sh <folder-with-samples> [OUT]      (OUT default: kinect/ml/work/pointing/<folder name>)
#
# The folder is searched for samples TSV files (calib-*.samples.tsv; any *.tsv with the samples header).
# The C# fit, the first that works:
#   1. $POINTING_TOOL, a command that runs the tool (e.g. "dotnet /path/PointingTool.dll"),
#   2. the .NET SDK (dotnet build kinect/src/PointingTool),
#   3. $MCS and $MRUN, a C# compiler script and runner without the SDK (compile: $MCS out.exe files.cs...).
# Without any of them the fit is skipped (said so); predictions already in the folder (pred.tsv and folds/*.pred.tsv
# next to it) are used instead, if there are any.
# OUT: all.samples.tsv, calibration.txt + fit.txt (all people), pred.tsv, folds/ (fits without one person / one
# distance), evaluate.txt, correction.txt (+ .check.tsv), correction-report.txt, calibration.corrected.txt (only
# when the correction helped leave-one-person-out).
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
KINECT=$(cd "$HERE/../.." && pwd)
PY=${PY:-$KINECT/ml/.venv/bin/python}
[ -x "$PY" ] || PY=python3
[ $# -ge 1 ] && [ -d "$1" ] || { sed -n '2,8p' "$0"; exit 2; }
DATA=$(cd "$1" && pwd)
OUT=${2:-$KINECT/ml/work/pointing/$(basename "$DATA")}
mkdir -p "$OUT"
OUT=$(cd "$OUT" && pwd)
LOG="$OUT/run.log"; : > "$LOG"
say() { echo "$@" | tee -a "$LOG"; }

say "== samples: $DATA"
"$PY" "$HERE/folds.py" "$DATA" --out "$OUT" | tee -a "$LOG"
rm -f "$OUT"/folds/*.pred.tsv "$OUT"/folds/*.calib.txt "$OUT"/folds/*.fit.txt "$OUT/pred.tsv" "$OUT/calibration.txt" \
      "$OUT/calibration.corrected.txt"

# ---- the C# tool
tool=()
TOOLSRC="$KINECT/src/PointingTool"
sources() { find "$KINECT/src/Wand.Contracts" "$KINECT/src/Wand.Core" "$TOOLSRC" -name '*.cs' \
              -not -path '*/obj/*' -not -path '*/bin/*' | sort; }
if [ -n "${POINTING_TOOL:-}" ]; then
  read -ra tool <<< "$POINTING_TOOL"
elif command -v dotnet >/dev/null 2>&1 && dotnet --list-sdks 2>/dev/null | grep -q . && [ -f "$TOOLSRC/PointingTool.csproj" ]; then
  if dotnet build "$TOOLSRC/PointingTool.csproj" -c Release -o "$OUT/tool" >>"$LOG" 2>&1; then
    tool=(dotnet "$OUT/tool/PointingTool.dll")
  else say "PointingTool: dotnet build failed (see $LOG)"; fi
elif [ -n "${MCS:-}" ] && [ -n "${MRUN:-}" ] && [ -f "$TOOLSRC/Program.cs" ]; then
  mkdir -p "$OUT/tool"
  # shellcheck disable=SC2046
  if "$MCS" "$OUT/tool/PointingTool.exe" $(sources) >>"$LOG" 2>&1; then
    tool=("$MRUN" "$OUT/tool/PointingTool.exe")
  else say "PointingTool: compiling with $MCS failed (see $LOG)"; fi
fi

rows() { grep -v '^#' "$1" | grep -c . ; }
if [ ${#tool[@]} -gt 0 ]; then
  say "== fit (C# PointingTool): all people"
  if "${tool[@]}" fit "$OUT/all.samples.tsv" --out "$OUT/calibration.txt" --predictions "$OUT/pred.tsv" \
       > "$OUT/fit.txt" 2>&1; then
    grep -i -E 'chosen|best' "$OUT/fit.txt" | head -3 | sed 's/^/  /' | tee -a "$LOG" || true
  else
    say "  the fit failed:"; tail -5 "$OUT/fit.txt" | sed 's/^/  /' | tee -a "$LOG"; exit 1
  fi
  n_all=$(rows "$OUT/all.samples.tsv")
  n_ok=0; n_bad=0
  for train in "$OUT"/folds/*.train.tsv; do
    [ -e "$train" ] || continue
    name=${train%.train.tsv}
    if "${tool[@]}" fit "$train" --predict "$OUT/all.samples.tsv" --out "$name.calib.txt" \
         --predictions "$name.pred.tsv" > "$name.fit.txt" 2>&1 && [ -f "$name.pred.tsv" ] \
         && [ "$(rows "$name.pred.tsv")" -eq "$n_all" ]; then
      n_ok=$((n_ok + 1))
    else
      n_bad=$((n_bad + 1)); rm -f "$name.pred.tsv"
      say "  fold $(basename "$name"): no predictions for all rows (see $name.fit.txt)"
    fi
  done
  say "  held-out fits: $n_ok ok, $n_bad failed"
else
  say "== fit: SKIPPED (no PointingTool: set POINTING_TOOL, install the .NET SDK, or set MCS and MRUN)"
  found=$(find "$DATA" -name pred.tsv -type f | sort | head -1)
  if [ -z "$found" ]; then
    say "   and there is no pred.tsv in $DATA: nothing to evaluate"; exit 1
  fi
  say "   using the predictions in $found"
  cp "$found" "$OUT/pred.tsv"
  if compgen -G "$(dirname "$found")/folds/*.pred.tsv" > /dev/null; then
    cp "$(dirname "$found")"/folds/*.pred.tsv "$OUT/folds/"
  fi
fi

# ---- evaluate and train
cal=(); [ -f "$OUT/calibration.txt" ] && cal=(--calibration "$OUT/calibration.txt")
"$PY" "$HERE/evaluate.py" "$OUT/pred.tsv" --folds "$OUT/folds" ${cal[@]+"${cal[@]}"} --out "$OUT/evaluate.txt" > /dev/null
merge=(); [ -f "$OUT/calibration.txt" ] && merge=(--calibration "$OUT/calibration.txt" --merged-out "$OUT/calibration.corrected.txt")
"$PY" "$HERE/train_correction.py" "$OUT/pred.tsv" --folds "$OUT/folds" --out "$OUT/correction.txt" ${merge[@]+"${merge[@]}"} \
  --report "$OUT/correction-report.txt" > /dev/null

# ---- the C# side computes the same correction?
if [ ${#tool[@]} -gt 0 ] && [ -f "$OUT/calibration.txt" ] && [ -f "$OUT/correction.check.tsv" ]; then
  cat "$OUT/calibration.txt" "$OUT/correction.txt" > "$OUT/check.calib.txt"
  if "${tool[@]}" check-correction "$OUT/check.calib.txt" "$OUT/correction.check.tsv" > "$OUT/check.txt" 2>&1; then
    check="C# check-correction: OK ($(tail -1 "$OUT/check.txt"))"
  else
    check="C# check-correction: FAILED, the C# and the Python correction differ (see $OUT/check.txt)"
  fi
  rm -f "$OUT/check.calib.txt"
else
  check="C# check-correction: not run (no PointingTool)"
fi

# ---- one summary (paragraphs of the two reports)
para() { awk -v RS= -v pat="$2" 'index($0, pat) == 1 { print; print "" }' "$1"; }
{
  echo
  echo "================ summary: $DATA"
  sed -n '2p' "$OUT/evaluate.txt"
  grep '^  NOTE' "$OUT/evaluate.txt" || true
  echo
  para "$OUT/evaluate.txt" "in-sample (the fit"
  para "$OUT/evaluate.txt" "leave-one-person-out"
  para "$OUT/evaluate.txt" "verdict:"
  sed -n '1p' "$OUT/correction-report.txt"
  para "$OUT/correction-report.txt" "leave-one-person-out"
  awk '/^verdict:/,0' "$OUT/correction-report.txt"
  echo "  $check"
  echo
  echo "full reports: $OUT/evaluate.txt  $OUT/correction-report.txt"
  [ -f "$OUT/calibration.txt" ] && echo "calibration (all people): $OUT/calibration.txt"
  [ -f "$OUT/calibration.corrected.txt" ] && echo "calibration + correction: $OUT/calibration.corrected.txt"
  true
} | tee -a "$LOG"
