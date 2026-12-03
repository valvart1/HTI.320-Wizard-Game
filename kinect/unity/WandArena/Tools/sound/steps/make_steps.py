"""Footsteps for Wizard Quest from CC0 recordings (OpenGameArt: Fantozzi's Footsteps, kdd's Different Steps).
- StepStone1..6 (L1 R1 L2 R2 L3 R3: odd = left foot, even = right), StepWood1..3: mono 44.1 kHz WAV, rumble cut,
  leading silence trimmed, a short fade, all at one loudness that matches the old synthesised step's walk.
- before/after walks (MP3) to listen to: the old synth step, the stone steps, the wood steps.
Run: python3 -I make_steps.py <fantozzi flac dir> <kdd dir> <out dir>
"""
import math
import os
import random
import struct
import subprocess
import sys
import wave

FAN, KDD, OUT = sys.argv[1], sys.argv[2], sys.argv[3]
os.makedirs(f"{OUT}/game", exist_ok=True)
os.makedirs(f"{OUT}/tmp", exist_ok=True)
RATE = 44100


def ff(*args):
    subprocess.run(["ffmpeg", "-v", "error", "-y", *args], check=True)


def lufs(path):
    r = subprocess.run(["ffmpeg", "-hide_banner", "-i", path, "-af", "ebur128", "-f", "null", "-"], capture_output=True, text=True)
    lines = [l for l in r.stderr.splitlines() if l.strip().startswith("I:")]
    return float(lines[-1].split()[1])


def write_wav(path, samples, rate=RATE):
    with wave.open(path, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(rate)
        w.writeframes(b"".join(struct.pack("<h", int(max(-1, min(1, s)) * 32767)) for s in samples))


def read_wav(path):
    with wave.open(path, "rb") as w:
        raw = w.readframes(w.getnframes())
    return [v / 32768 for v in struct.unpack("<%dh" % (len(raw) // 2), raw)]


# the old step, as QuestSynth.Step() makes it (normalised to a 0.5 peak, short fades)
rnd = random.Random(3)
n = int(0.2 * RATE)
low, phase, old = 0.0, 0.0, []
for i in range(n):
    t = i / RATE
    low += 0.08 * (rnd.uniform(-1, 1) - low)
    f = 90 + 50 * math.exp(-t * 60)
    phase += 2 * math.pi * f / RATE
    old.append(low * 2 * math.exp(-t * 38) + math.sin(phase) * math.exp(-t * 30) * 0.6 + rnd.uniform(-1, 1) * math.exp(-t * 400) * 0.15)
peak = max(abs(x) for x in old)
old = [x * 0.5 / peak for x in old]
for i in range(int(RATE * 0.012)):
    old[-1 - i] *= i / (RATE * 0.012)
write_wav(f"{OUT}/tmp/old-step.wav", old)

# the recordings, cleaned
src = [(f"StepStone{k + 1}", f"{FAN}/Fantozzi-Stone{side}{num}.flac")
       for k, (side, num) in enumerate([("L", 1), ("R", 1), ("L", 2), ("R", 2), ("L", 3), ("R", 3)])]
src += [(f"StepWood{k}", f"{KDD}/wood0{k}.ogg") for k in (1, 2, 3)]
for name, path in src:
    ff("-i", path, "-af", "pan=mono|c0=0.5*c0+0.5*c1,aresample=44100,highpass=f=70,"
       "silenceremove=start_periods=1:start_threshold=-42dB:start_silence=0.003,"
       "areverse,silenceremove=start_periods=1:start_threshold=-60dB,afade=t=in:d=0.04,areverse",
       "-c:a", "pcm_s16le", f"{OUT}/tmp/{name}.wav")


def walk(path, clips, gap=0.56, count=8):
    """A walk: the clips one after another, a step every 'gap' seconds."""
    total = int((gap * count + 0.6) * RATE)
    buf = [0.0] * total
    for k in range(count):
        c = clips[k % len(clips)]
        at = int((0.2 + k * gap) * RATE)
        for i, v in enumerate(c):
            if at + i < total:
                buf[at + i] += v
    write_wav(path, buf)


oldc = [read_wav(f"{OUT}/tmp/old-step.wav")]
walk(f"{OUT}/tmp/walk-old.wav", oldc)
target = lufs(f"{OUT}/tmp/walk-old.wav")
def level(clips):
    """Each clip to the group's median loudness (RMS over its loud part), so no variant jumps out."""
    def rms(c):
        top = sorted((abs(v) for v in c), reverse=True)[: max(1, len(c) // 4)]
        return math.sqrt(sum(v * v for v in top) / len(top))
    target_r = sorted(rms(c) for c in clips)[len(clips) // 2]
    return [[v * target_r / rms(c) for v in c] for c in clips]


stones = level([read_wav(f"{OUT}/tmp/StepStone{k}.wav") for k in range(1, 7)])
woods = level([read_wav(f"{OUT}/tmp/StepWood{k}.wav") for k in range(1, 4)])
walk(f"{OUT}/tmp/walk-stone-raw.wav", stones)
walk(f"{OUT}/tmp/walk-wood-raw.wav", woods)
gs = 10 ** ((target - lufs(f"{OUT}/tmp/walk-stone-raw.wav")) / 20)
gw = 10 ** ((target - 1.5 - lufs(f"{OUT}/tmp/walk-wood-raw.wav")) / 20)      # the bridge a touch softer
print(f"old walk {target:.1f} LUFS; stone gain {20 * math.log10(gs):+.1f} dB, wood gain {20 * math.log10(gw):+.1f} dB")
def save(name, c, g):
    pk = max(abs(v) for v in c) * g
    g2 = g * min(1.0, 0.89 / pk)               # a peak above -1 dBFS is turned down, never clipped
    if g2 < g:
        print(f"{name}: peak {pk:.2f}, turned down {20 * math.log10(g2 / g):.1f} dB")
    write_wav(f"{OUT}/game/{name}.wav", [v * g2 for v in c])


for k, c in enumerate(stones, 1):
    save(f"StepStone{k}", c, gs)
for k, c in enumerate(woods, 1):
    save(f"StepWood{k}", c, gw)
# the walks to listen to, as the game plays them: volume 0.2 (wood 0.18), left and right alternating
stones_g = [read_wav(f"{OUT}/game/StepStone{k}.wav") for k in (1, 2, 3, 4, 5, 6, 1, 4)]
walk(f"{OUT}/tmp/walk-new.wav", stones_g)
walk(f"{OUT}/tmp/walk-wood.wav", [read_wav(f"{OUT}/game/StepWood{k}.wav") for k in (1, 2, 3, 2, 1, 3, 2, 1)])
for nm in ("walk-old", "walk-new", "walk-wood"):
    ff("-i", f"{OUT}/tmp/{nm}.wav", "-af", "volume=6dB", "-c:a", "libmp3lame", "-b:a", "160k", f"{OUT}/{nm}.mp3")
    print(nm, f"{lufs(f'{OUT}/tmp/{nm}.wav'):.1f} LUFS")
