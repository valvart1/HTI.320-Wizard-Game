"""The full demo preview: a recorded medium run (game sound) + the music + the narrator, each placed by the run's
own [Quest] events, so a run with slightly different timing still lines up.
Run: python3 -I mix_preview.py <run.mp4> <run-events.txt> <A12 music mp3> <fight music mp3> <narr dir> <out.mp4>
 - A12 (Acts I-II) was written against medium-newsteps, where "act 1" is at 0.211 s: its 0 goes 0.211 s before "act 1".
 - The fight cue's 0 is 6.314 s before the big dragon's "dragon Arriving" (fight video timing).
 - Each narrator line: an anchor event + an offset (narration.txt's times in medium-newsteps, re-expressed).
Music sits about 5 dB under the game and ducks under loud game sounds and under the narrator.
"""
import os
import re
import subprocess
import sys

run, events, a12, fight, narr, out = sys.argv[1:7]
ev = []
for line in open(events):
    m = re.match(r'\s*([\d.]+) \[Quest\] (.*)', line)
    if m:
        ev.append((float(m.group(1)), m.group(2).strip()))


def at(pattern, nth=1):
    hits = [t for t, s in ev if re.fullmatch(pattern, s)]
    if len(hits) < nth:
        raise SystemExit(f'no event {pattern!r} (#{nth})')
    return hits[nth - 1]


# narrator lines: (key, anchor pattern, nth match, offset s)
ALL_LINES = [
    ('n01', r'done Lantern .*', 1, -5.25), ('n02', r'camera 0 -> 5 .*', 1, 0.05), ('n03', r'camera 5 -> 1 .*', 1, 0.07),
    ('n04', r'camera 1 -> 2 .*', 1, 0.06), ('n05', r'camera 2 -> 6 .*', 1, 0.1), ('n06', r'camera 6 -> 3 .*', 1, 0.07),
    ('n07', r'done Crystal .*', 1, 0.77), ('n08', r'act 2', 1, 0.63), ('n09', r'camera arrived 7', 1, 0.47),
    ('n10', r'act 3', 1, 0.43), ('n11', r'dragon Dead', 1, 0.66), ('n12', r'act 3 ended', 1, 0.27),
]
# The user (22 Nov): "there is too much narration. Only start and maybe the end?" -> the opening and the dawn; then, with
# the ElevenLabs voice he liked ("More can be added if you think its good"), the vision and the yard too: four lines.
KEEP = os.environ.get('NARR_KEEP', 'n01,n07,n10,n12').split(',')
LINES = [l for l in ALL_LINES if l[0] in KEEP]
a12_at = at(r'done Lantern .*') - 5.649     # the lantern is the first event every recording has (A12 was timed to medium-newsteps)
arrivals = [t for t, s in ev if s == 'dragon Arriving']
fight_at = arrivals[-1] - 6.314          # the big dragon's arrival is the last "dragon Arriving"
inputs = ['-i', run, '-i', a12, '-i', fight]
parts, labels = [], []
for k, (key, pat, nth, off) in enumerate(LINES):
    t = at(pat, nth) + off
    inputs += ['-i', f'{narr}/{key}.wav']
    ms = int(t * 1000)
    parts.append(f'[{3 + k}]adelay={ms}|{ms}[v{k}]')
    labels.append(f'[v{k}]')
    print(f'{key} at {t:7.2f} s ({pat} + {off})')
print(f'A12 at {a12_at:.2f} s, fight cue at {fight_at:.2f} s')
n = len(LINES)
graph = ';'.join(parts) + ';' + ''.join(labels) + f'amix=inputs={n}:normalize=0:duration=longest,apad=whole_dur=400,asplit=3[vo][vs1][vs2];'
graph += (f'[1]volume=0.75,adelay={int(a12_at * 1000)}|{int(a12_at * 1000)}[ma];[2]adelay={int(fight_at * 1000)}|{int(fight_at * 1000)}[mf];'
          '[ma][mf]amix=inputs=2:normalize=0:duration=longest,aresample=48000,volume=0.38[m];'
          '[0:a]aresample=48000,asplit[g1][g2];[g1][vs1]sidechaincompress=threshold=0.03:ratio=4:attack=20:release=500[gd];'
          '[m][g2]sidechaincompress=threshold=0.05:ratio=3:attack=15:release=400[m1];'
          '[m1][vs2]sidechaincompress=threshold=0.02:ratio=6:attack=20:release=700[m2];'
          '[gd][m2][vo]amix=inputs=3:weights=1 1 1.05:normalize=0:duration=first,loudnorm=I=-16:TP=-1.5:LRA=16[a]')
tmp = out + '.mix.mp4'
cmd = ['ffmpeg', '-v', 'error', '-y', *inputs, '-filter_complex', graph, '-map', '0:v', '-map', '[a]',
       '-vf', 'scale=960:-2', '-c:v', 'libx264', '-crf', '18', '-preset', 'fast', '-pix_fmt', 'yuv420p',
       '-c:a', 'aac', '-b:a', '160k', tmp]
subprocess.run(cmd, check=True)
# two passes at a bitrate that keeps the file under ~14 MB (an artifact page takes 15 MB a file)
dur = float(subprocess.run(['ffprobe', '-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', tmp],
                           capture_output=True, text=True).stdout)
vk = max(250, int(14 * 8 * 1024 / dur - 170))
log = out + '.2pass'
for ps in (1, 2):
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', tmp, '-c:v', 'libx264', '-b:v', f'{vk}k', '-pass', str(ps),
                    '-passlogfile', log, '-preset', 'slow', '-pix_fmt', 'yuv420p']
                   + (['-an', '-f', 'mp4', '/dev/null'] if ps == 1 else ['-c:a', 'copy', '-movflags', '+faststart', out]),
                   check=True)
import glob, os
for f in glob.glob(log + '*') + [tmp]:
    os.remove(f)
print('written', out, f'(video {vk} kb/s)')
