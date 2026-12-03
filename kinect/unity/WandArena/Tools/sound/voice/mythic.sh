#!/bin/bash
# The "mythical" narrator treatments, for comparing: mythic.sh <in (mp3/wav)> <out-prefix>
#   <prefix>-hall.wav    ancient hall: a long dark cathedral echo (RT60 ~3.2 s), more warmth, a softer top
#   <prefix>-legend.wav  the hall + a faint voice an octave lower underneath (a giant speaking along)
#   <prefix>-ages.wav    the hall + a distant echo (380 ms, dark), as if from far back in time
# Needs cathedral-ir.wav beside it (python3 -I make_ir.py-style: see make_cathedral_ir.py).
set -euo pipefail
cd "$(dirname "$0")"
IN="$1"; P="$2"
PRE="aresample=48000,lowshelf=f=110:g=3,equalizer=f=320:t=q:w=1.2:g=-1.5,highshelf=f=7500:g=-3,apad=pad_dur=3.2"
NORM="loudnorm=I=-16:TP=-1.5:LRA=11"
# ancient hall
ffmpeg -v error -y -i "$IN" -i cathedral-ir.wav -filter_complex \
  "[0]$PRE,asplit[d][w];[w][1]afir[r];[d]pan=stereo|c0=c0|c1=c0[ds];[ds][r]amix=inputs=2:weights=1 0.34:normalize=0,$NORM" -ar 48000 "$P-hall.wav"
# legend: + an octave-down shadow (formants down too: a giant), -20 dB, low-passed, into the same hall
ffmpeg -v error -y -i "$IN" -i cathedral-ir.wav -filter_complex \
  "[0]$PRE,asplit[a][b];[b]asetrate=48000*0.5,aresample=48000,atempo=2.0,lowpass=f=1800,volume=0.11[g];[a][g]amix=inputs=2:normalize=0,asplit[d][w];[w][1]afir[r];[d]pan=stereo|c0=c0|c1=c0[ds];[ds][r]amix=inputs=2:weights=1 0.34:normalize=0,$NORM" -ar 48000 "$P-legend.wav"
# echo of ages: + a dark distant echo
ffmpeg -v error -y -i "$IN" -i cathedral-ir.wav -filter_complex \
  "[0]$PRE,asplit[a][b];[b]adelay=380|380,lowpass=f=2200,volume=0.18[e];[a][e]amix=inputs=2:normalize=0,asplit[d][w];[w][1]afir[r];[d]pan=stereo|c0=c0|c1=c0[ds];[ds][r]amix=inputs=2:weights=1 0.30:normalize=0,$NORM" -ar 48000 "$P-ages.wav"
