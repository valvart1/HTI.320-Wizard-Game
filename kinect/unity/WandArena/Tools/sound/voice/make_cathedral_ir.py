"""A stone-hall impulse response for the narrator (stereo, 48 kHz, ~2.4 s): decaying noise, darker as it fades,
a few early reflections. Pure Python, no dependencies. Run: python3 -I make_ir.py <out.wav>"""
import math
import random
import struct
import sys
import wave

RATE, SECS, RT60 = 48000, 3.6, 3.2
rnd = random.Random(7)
n = int(RATE * SECS)
early = [(0.023, 0.45), (0.037, 0.38), (0.052, 0.31), (0.071, 0.26), (0.096, 0.2), (0.131, 0.15)]
chans = []
for c in range(2):
    lp, out = 0.0, []
    for i in range(n):
        t = i / RATE
        env = math.exp(-6.91 * t / RT60)                    # -60 dB at RT60
        alpha = 0.42 - 0.36 * min(1.0, t / SECS)            # the tail gets darker
        lp += alpha * (rnd.uniform(-1, 1) - lp)
        out.append(lp * env * (min(1.0, t / 0.004)))        # a soft onset
    for d, g in early:
        j = int((d + (0.003 if c else 0)) * RATE)
        out[j] += g * (1 if (j + c) % 2 else -1)
    out[0] = 1.0                                             # the direct sound
    chans.append(out)
peak = max(abs(x) for ch in chans for x in ch)
with wave.open(sys.argv[1], "wb") as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(RATE)
    w.writeframes(b"".join(struct.pack("<hh", int(chans[0][i] / peak * 32000), int(chans[1][i] / peak * 32000)) for i in range(n)))
print("ir written", n / RATE, "s")
