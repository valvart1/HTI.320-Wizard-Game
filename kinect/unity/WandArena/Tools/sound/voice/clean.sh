#!/bin/bash
# The narrator's light finish (no echo, no room: the user found the echo bad): slightly longer pauses (pace.py),
# a touch of warmth, a slightly softer top, gentle compression, one loudness. clean.sh <in> <out.wav> [rate] [channels]
set -euo pipefail
cd "$(dirname "$0")"
IN="$1"; OUT="$2"; RATE="${3:-48000}"; CH="${4:-1}"
TMP="$(mktemp -t narr).wav"
python3 -I pace.py "$IN" "$TMP" 0.3 0.1 >/dev/null
ffmpeg -v error -y -i "$TMP" -af "aresample=$RATE,lowshelf=f=120:g=2,highshelf=f=9000:g=-1.5,\
acompressor=threshold=-22dB:ratio=2.5:attack=10:release=150:makeup=1.5,apad=pad_dur=0.5,loudnorm=I=-15:TP=-1.5:LRA=7" \
  -ar "$RATE" -ac "$CH" "$OUT"
rm -f "$TMP"
