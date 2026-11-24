"""Walks at the new pace (a step every 0.5 s, the feet alternating) to compare: the old synthesised step, the new one,
the recordings; on stone and on the plank. All at the old walk's loudness. Prints the peak the new synthesised step
needs for that loudness. Run: python3 -I compare_walks.py <steps-out dir>"""
import math, os, struct, subprocess, sys, wave
O = sys.argv[1]; R = 44100
def rd(p):
    with wave.open(p) as w: raw = w.readframes(w.getnframes())
    return [v / 32768 for v in struct.unpack('<%dh' % (len(raw) // 2), raw)]
def wr(p, d):
    with wave.open(p, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(R)
        w.writeframes(b''.join(struct.pack('<h', int(max(-1, min(1, x)) * 32767)) for x in d))
def lufs(p):
    e = subprocess.run(['ffmpeg', '-hide_banner', '-i', p, '-af', 'ebur128', '-f', 'null', '-'], capture_output=True, text=True).stderr
    return float([l for l in e.splitlines() if l.strip().startswith('I:')][-1].split()[1])
def walk(clips, n=10, gap=0.5):
    buf = [0.0] * int((gap * n + 0.8) * R)
    for k in range(n):
        at = int((0.25 + k * gap) * R)
        for i, v in enumerate(clips[k % len(clips)]):
            if at + i < len(buf): buf[at + i] += v
    return buf
sets = {
    'old': [rd(f'{O}/tmp/old-step.wav')],
    'synth': [rd(f'{O}/synth/synth-step{k}.wav') for k in (1, 2, 3, 4, 5, 6)],
    'recorded': [rd(f'{O}/game/StepStone{k}.wav') for k in (1, 2, 3, 4, 5, 6)],
    'synth-wood': [rd(f'{O}/synth/synth-wood{k}.wav') for k in (1, 2, 3)],
    'recorded-wood': [rd(f'{O}/game/StepWood{k}.wav') for k in (1, 2, 3)],
}
os.makedirs(f'{O}/compare', exist_ok=True)
for name, clips in sets.items():
    wr(f'{O}/compare/{name}.wav', walk(clips))
target = lufs(f'{O}/compare/old.wav')
for name in sets:
    L = lufs(f'{O}/compare/{name}.wav')
    g = 10 ** (((target - (1.5 if 'wood' in name else 0)) - L) / 20)
    if name.startswith('synth'):
        print(f'{name}: {L:.1f} LUFS at peak 0.5 -> peak {0.5 * g:.2f} for the old walk loudness')
    d = rd(f'{O}/compare/{name}.wav')
    wr(f'{O}/compare/{name}.wav', [x * g for x in d])
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', f'{O}/compare/{name}.wav', '-af', 'volume=8dB', '-c:a', 'libmp3lame', '-b:a', '160k', f'{O}/compare/walk-{name}.mp3'], check=True)
print('old walk', round(target, 1), 'LUFS; walks written')
