#!/bin/bash
# Renders every .mid here with the MuseScore General soundfont: FluidSynth (float WAV, its reverb) -> trailing silence
# trimmed, a short fade -> loudness -16 LUFS (two-pass, linear) -> MP3 192k. Also a spectrum picture and the stats.
# A piece with stems/<name>.bell.mid + stems/<name>.rest.mid is rendered as two stems: the bell stem (celesta,
# glockenspiel) loses its metallic ring above ~4.5 kHz before the two are mixed.
set -euo pipefail
cd "$(dirname "$0")"
SF=../downloads/musescore-general/MuseScore_General.sf2
mkdir -p out
synth() {  # <mid> <wav>
  fluidsynth -ni -q -R 1 -C 0 -g 0.5 -r 48000 -O float -T wav -F "$2" \
    -o synth.polyphony=1024 -o synth.reverb.room-size=0.78 -o synth.reverb.damp=0.35 \
    -o synth.reverb.width=1.0 -o synth.reverb.level=0.8 "$SF" "$1"
}
MIDS=("$@"); [ ${#MIDS[@]} -eq 0 ] && MIDS=(*.mid)
for mid in "${MIDS[@]}"; do
  n="${mid%.mid}"
  if [ -f "stems/$n.bell.mid" ] && [ -f "stems/$n.rest.mid" ]; then
    synth "stems/$n.rest.mid" "out/$n.rest.wav"
    synth "stems/$n.bell.mid" "out/$n.bell.wav"
    ffmpeg -v error -y -i "out/$n.rest.wav" -i "out/$n.bell.wav" -filter_complex \
      "[1]highshelf=f=4500:g=-15,lowpass=f=9000:p=2,volume=0.95[b];[0][b]amix=inputs=2:normalize=0:duration=longest" \
      -c:a pcm_f32le "out/$n.raw.wav"
    rm -f "out/$n.rest.wav" "out/$n.bell.wav"
  else
    synth "$mid" "out/$n.raw.wav"
  fi
  # trim the silence at the end, fade the last 1.5 s
  ffmpeg -v error -y -i "out/$n.raw.wav" -af "areverse,silenceremove=start_periods=1:start_threshold=-62dB,areverse" -c:a pcm_f32le "out/$n.trim.wav"
  if [ -n "${PRELIMIT:-}" ]; then
    # opt-in (PRELIMIT=1 ./render.sh x.mid; off by default, older renders unchanged): a cue whose peaks sit far above
    # its loudness (quiet music with orchestral hits) pushes loudnorm into its dynamic mode, which rides the gain and
    # flattens the shape. Instead: a linear gain to -16 LUFS and a lookahead limiter on the few transients (-3 dBFS),
    # so the two-pass loudnorm below stays linear.
    i0=$(ffmpeg -hide_banner -i "out/$n.trim.wav" -af "loudnorm=I=-16:TP=-1.5:LRA=14:print_format=json" -f null - 2>&1 | sed -n '/^{/,/^}/p' | python3 -c "import json,sys; print(json.load(sys.stdin)['input_i'])")
    ffmpeg -v error -y -i "out/$n.trim.wav" -af "volume=$(python3 -c "print(-16.0 - $i0)")dB,alimiter=limit=0.708:attack=4:release=80:level=0:latency=1" \
      -c:a pcm_f32le "out/$n.lim.wav"
    mv "out/$n.lim.wav" "out/$n.trim.wav"
  fi
  dur=$(ffprobe -v error -show_entries format=duration -of csv=p=0 "out/$n.trim.wav")
  fade=$(python3 -c "print(max(0.0, $dur - 1.5))")
  # loudness, pass 1
  stats=$(ffmpeg -hide_banner -i "out/$n.trim.wav" -af "afade=t=out:st=$fade:d=1.5,loudnorm=I=-16:TP=-1.5:LRA=14:print_format=json" -f null - 2>&1 | sed -n '/^{/,/^}/p')
  mi=$(echo "$stats" | python3 -c "import json,sys; d=json.load(sys.stdin); print(d['input_i'], d['input_tp'], d['input_lra'], d['input_thresh'], d['target_offset'])")
  read -r ii itp ilra ith off <<< "$mi"
  ffmpeg -v error -y -i "out/$n.trim.wav" -af "afade=t=out:st=$fade:d=1.5,loudnorm=I=-16:TP=-1.5:LRA=14:measured_I=$ii:measured_TP=$itp:measured_LRA=$ilra:measured_thresh=$ith:offset=$off:linear=true,aresample=48000" \
    -c:a libmp3lame -b:a 192k "out/$n.mp3"
  ffmpeg -v error -y -i "out/$n.mp3" -lavfi "showspectrumpic=s=1200x400:legend=0:scale=log:fscale=log" "out/$n-spectrum.png"
  ffmpeg -v error -y -i "out/$n.mp3" -lavfi "showwavespic=s=1200x200:split_channels=0:colors=#88aacc" "out/$n-wave.png"
  echo "== $n: input I=$ii LUFS TP=$itp LRA=$ilra; length $(printf %.1f "$dur") s"
  ffmpeg -hide_banner -i "out/$n.mp3" -af "ebur128=peak=true" -f null - 2>&1 | grep -E "^\s+(I|LRA|Peak):" | tr -s ' ' | tr '\n' ' '; echo
  rm -f "out/$n.raw.wav" "out/$n.trim.wav"
done
