#!/bin/bash
# usage: overview.sh OUT.png FILE[:START:DUR] ...  -> per file: spectrogram (0-5 kHz linear, 70 dB range) over a waveform, stacked
out=$1; shift; tmp=$(mktemp -d); i=0; inputs=()
for spec in "$@"; do
  IFS=: read -r f s d <<< "$spec"; s=${s:-0}; d=${d:-9999}
  ffmpeg -v error -y -ss "$s" -t "$d" -i "$f" -ac 1 -ar 22050 -filter_complex "asplit[a][b];[a]showspectrumpic=s=1600x150:legend=0:scale=log:stop=5000:drange=70:color=magma[s];[b]showwavespic=s=1600x50:colors=white:scale=sqrt[w];[s][w]vstack" "$tmp/$i.png"
  inputs+=(-i "$tmp/$i.png"); i=$((i+1))
done
if [ $i -eq 1 ]; then cp "$tmp/0.png" "$out"; else ffmpeg -v error -y "${inputs[@]}" -filter_complex "vstack=inputs=$i" "$out"; fi
rm -rf "$tmp"
