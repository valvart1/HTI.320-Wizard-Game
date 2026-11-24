"""Slower pacing without touching the voice: lengthens the pauses between phrases.
python3 -I pace.py <in> <out.wav> [long_extra=0.35] [short_extra=0.12]
A pause of 0.4 s or more (between sentences) gets long_extra seconds more, a shorter one (a comma) short_extra; the
silence is inserted at the pause's middle, so no word is cut. The trailing silence is left as it is.
"""
import re
import subprocess
import sys

src, out = sys.argv[1], sys.argv[2]
long_extra = float(sys.argv[3]) if len(sys.argv) > 3 else 0.35
short_extra = float(sys.argv[4]) if len(sys.argv) > 4 else 0.12
dur = float(subprocess.run(['ffprobe', '-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', src],
                           capture_output=True, text=True).stdout)
log = subprocess.run(['ffmpeg', '-hide_banner', '-i', src, '-af', 'silencedetect=n=-38dB:d=0.18', '-f', 'null', '-'],
                     capture_output=True, text=True).stderr
starts = [float(x) for x in re.findall(r'silence_start: ([\d.]+)', log)]
lens = [float(x) for x in re.findall(r'silence_duration: ([\d.]+)', log)]
cuts = [(s + d / 2, long_extra if d >= 0.4 else short_extra) for s, d in zip(starts, lens) if s + d < dur - 0.05]
parts, labels, t0 = [], [], 0.0
for k, (mid, extra) in enumerate(cuts):
    parts.append(f'[0]atrim={t0:.3f}:{mid:.3f},asetpts=PTS-STARTPTS[p{k}]')
    parts.append(f'aevalsrc=0:d={extra:.3f}:s=44100:c=mono,aformat=sample_rates=44100:channel_layouts=mono[s{k}]')
    labels += [f'[p{k}]', f'[s{k}]']
    t0 = mid
parts.append(f'[0]atrim={t0:.3f},asetpts=PTS-STARTPTS[pend]')
labels.append('[pend]')
graph = ';'.join(['[0:a]aresample=44100,aformat=sample_rates=44100:channel_layouts=mono[m]'] +
                 [p.replace('[0]', '[m]', 1) if p.startswith('[0]') else p for p in parts])
# [m] is used several times: split it first
n_uses = sum(1 for p in parts if p.startswith('[0]'))
graph = graph.replace('[m];', f'[m0];[m0]asplit={n_uses}' + ''.join(f'[m{i}]' for i in range(1, n_uses + 1)) + ';', 1)
use = iter(range(1, n_uses + 1))
graph = re.sub(r'\[m\]atrim', lambda _: f'[m{next(use)}]atrim', graph)
graph += ';' + ''.join(labels) + f'concat=n={len(labels)}:v=0:a=1[o]'
subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', src, '-filter_complex', graph, '-map', '[o]', out], check=True)
new = float(subprocess.run(['ffprobe', '-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', out],
                           capture_output=True, text=True).stdout)
print(f'{out}: {dur:.2f} s -> {new:.2f} s ({len(cuts)} pauses lengthened)')
