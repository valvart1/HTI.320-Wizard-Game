#!/bin/bash
# The narrator's dark treatment: pitch down (formants too) -> EQ (weight, less mud, a darker top) -> compression ->
# stone-hall convolution reverb (~25 % wet) -> -16 LUFS. Then one clip per voice: the four lines with pauses.
set -euo pipefail
cd "$(dirname "$0")"
PITCH=${PITCH:-0.89}          # 0.89 = about -2 semitones; tempo is restored with atempo
mkdir -p dark out
CHAIN="aresample=48000,asetrate=48000*$PITCH,aresample=48000,atempo=$(python3 -c "print(round(1/$PITCH, 4))"),\
lowshelf=f=140:g=4,equalizer=f=350:t=q:w=1.2:g=-2.5,equalizer=f=3000:t=q:w=1:g=1.5,highshelf=f=8500:g=-4,\
acompressor=threshold=-20dB:ratio=3:attack=8:release=120:makeup=2,apad=pad_dur=1.6"
for f in raw/*.wav; do
  b=$(basename "$f" .wav)
  ffmpeg -v error -y -i "$f" -i hall-ir.wav -filter_complex \
    "[0]$CHAIN,asplit[d][w];[w][1]afir[r];[d]pan=stereo|c0=c0|c1=c0[ds];[ds][r]amix=inputs=2:weights=1 0.28:normalize=0" \
    -ar 48000 -c:a pcm_s16le "dark/$b.wav"
done
for v in $(ls raw | grep -E -- '-(opening|lantern|dragon|dawn)\.wav$' | sed 's/-[a-z]*\.wav$//' | sort -u); do   # the voice samples only
  : > "dark/$v.list"
  for key in opening lantern dragon dawn; do echo "file '$v-$key.wav'" >> "dark/$v.list"; done
  ffmpeg -v error -y -f concat -safe 0 -i "dark/$v.list" -af "loudnorm=I=-16:TP=-1.5:LRA=11" -ar 48000 -c:a libmp3lame -b:a 160k "out/$v.mp3"
  printf '%s %.1f s\n' "$v" "$(ffprobe -v error -show_entries format=duration -of csv=p=0 "out/$v.mp3")"
done
