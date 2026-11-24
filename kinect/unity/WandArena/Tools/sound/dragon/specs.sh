#!/bin/bash
# usage: specs.sh OUT.png FILE:START:DUR [FILE:START:DUR ...]  -> one spectrogram per segment (0-8 kHz, log freq), stacked
out=$1; shift; tmp=$(mktemp -d); i=0; inputs=()
for spec in "$@"; do
  IFS=: read -r f s d <<< "$spec"
  ffmpeg -v error -y -ss "$s" -t "$d" -i "$f" -ac 1 -lavfi "showspectrumpic=s=900x220:legend=0:scale=log:fscale=log:stop=8000:start=40:color=intensity,drawtext=text='$(basename "$f" | cut -c1-40) $s+$d':x=5:y=5:fontcolor=white:fontsize=16" "$tmp/$i.png" 2>/dev/null || ffmpeg -v error -y -ss "$s" -t "$d" -i "$f" -ac 1 -lavfi "showspectrumpic=s=900x220:legend=0:scale=log:fscale=log:stop=8000:start=40:color=intensity" "$tmp/$i.png"
  inputs+=(-i "$tmp/$i.png"); i=$((i+1))
done
if [ $i -eq 1 ]; then cp "$tmp/0.png" "$out"; else ffmpeg -v error -y "${inputs[@]}" -filter_complex "vstack=inputs=$i" "$out"; fi
rm -rf "$tmp"
