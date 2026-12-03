"""A footstep on stone, synthesised (the design for QuestSynth.Steps.cs): heel strike, toe a moment later, a scuff
and a little grit, only a hint of low weight. Matches the octave-band profile of real recorded steps.
Run: python3 -I synth_step.py <out dir>   -> synth-step1..6.wav (44.1 kHz mono, peak 0.5)
The same arithmetic is in C# (QuestSynth.SynthStep): keep the two in step.
"""
import math
import random
import struct
import sys
import wave

RATE = 44100


class Biquad:
    """RBJ biquad: 'bp' (constant peak gain) or 'hp'."""
    def __init__(self, kind, f, q):
        w = 2 * math.pi * f / RATE
        a = math.sin(w) / (2 * q)
        c = math.cos(w)
        if kind == 'bp':
            b0, b1, b2 = a, 0.0, -a
        else:  # hp
            b0, b1, b2 = (1 + c) / 2, -(1 + c), (1 + c) / 2
        a0, a1, a2 = 1 + a, -2 * c, 1 - a
        self.b = (b0 / a0, b1 / a0, b2 / a0)
        self.a = (a1 / a0, a2 / a0)
        self.x1 = self.x2 = self.y1 = self.y2 = 0.0

    def step(self, x):
        y = self.b[0] * x + self.b[1] * self.x1 + self.b[2] * self.x2 - self.a[0] * self.y1 - self.a[1] * self.y2
        self.x2, self.x1, self.y2, self.y1 = self.x1, x, self.y1, y
        return y


def room(dry, rt60, wet, damp=0.35, tail=0.5):
    """Schroeder reverb: 4 parallel damped combs + 2 series allpasses. Returns dry + wet*reverb, 'tail' s longer."""
    n = len(dry) + int(tail * RATE)
    x = dry + [0.0] * (n - len(dry))
    out = [0.0] * n
    for d_ms in (29.7, 37.1, 41.1, 43.7):
        d = int(d_ms * RATE / 1000)
        g = 10 ** (-3 * (d_ms / 1000) / rt60)        # -60 dB after rt60
        buf = [0.0] * d
        lp = 0.0
        for i in range(n):
            y = buf[i % d]
            lp = y * (1 - damp) + lp * damp
            buf[i % d] = x[i] + lp * g
            out[i] += y * 0.25
    for d_ms, g in ((5.0, 0.7), (1.7, 0.7)):
        d = int(d_ms * RATE / 1000)
        buf = [0.0] * d
        for i in range(n):
            b = buf[i % d]
            y = -g * out[i] + b
            buf[i % d] = out[i] + g * y
            out[i] = y
    return [x[i] + wet * out[i] for i in range(n)]


def step(seed, wood=False):
    rnd = random.Random(seed)
    n = int(0.26 * RATE)
    toe = rnd.uniform(0.052, 0.082)                     # heel to toe
    heel_f = rnd.uniform(1200, 1600) if wood else rnd.uniform(1450, 1900)
    heel = Biquad('bp', heel_f, 0.9); click = Biquad('hp', 4200, 0.7); body = Biquad('bp', rnd.uniform(330, 430) if wood else rnd.uniform(560, 760), 1.1); low = Biquad('bp', 190 if wood else 260, 1.0)
    toe_bp = Biquad('bp', heel_f * rnd.uniform(1.08, 1.25), 1.0); toe_body = Biquad('bp', 520 if wood else 950, 1.1)
    scuff = Biquad('bp', rnd.uniform(2600, 3400), 0.7); grit = Biquad('bp', 4300, 1.4)
    grains = sorted(rnd.uniform(0.0, 0.11) for _ in range(rnd.randint(3, 6)))
    toe_amp = rnd.uniform(0.45, 0.65)
    out, phase = [], 0.0
    f1 = rnd.uniform(108, 128)
    modes = [(f1, 0.13, 0.042), (f1 * rnd.uniform(1.42, 1.55), 0.09, 0.034), (f1 * rnd.uniform(1.8, 1.95), 0.06, 0.026)]
    mph = [0.0, 0.0, 0.0]
    for i in range(n):
        t = i / RATE
        w = rnd.uniform(-1, 1)
        s = heel.step(w) * 1.0 * math.exp(-t / (0.004 if wood else 0.011))
        s += click.step(w) * (0.08 if wood else 0.16) * math.exp(-t / 0.0025)
        s += body.step(w) * (0.35 if wood else 0.85) * math.exp(-t / (0.012 if wood else 0.028)) + low.step(w) * (0.15 if wood else 0.45) * math.exp(-t / 0.022)
        phase += 2 * math.pi * (110 + 55 * math.exp(-t / 0.01)) / RATE
        s += math.sin(phase) * 0.12 * math.exp(-t / 0.016)            # a hint of weight (the laptop can't play much lower)
        if wood:                                                        # the plank rings: three low modes
            for m, (f, a, tau) in enumerate(modes):
                mph[m] += 2 * math.pi * f / RATE
                s += math.sin(mph[m]) * a * 4.0 * math.exp(-t / tau) * min(1.0, t / 0.002)
        if t >= toe:
            u = t - toe
            s += (toe_bp.step(w) * toe_amp * math.exp(-u / 0.009) + toe_body.step(w) * 0.22 * math.exp(-u / 0.02)) * (0.5 if wood else 1.0)
        if 0.02 < t < 0.13:
            k = (t - 0.02) / 0.11
            s += scuff.step(w) * (0.05 if wood else 0.11) * math.sin(math.pi * k) ** 2
        g = sum(math.exp(-abs(t - gt) / 0.0008) for gt in grains)
        s += grit.step(w) * (0.0 if wood else 0.24) * g
        out.append(s)
    # the place: a stone hall for stone (the old step was dry), the chasm's cave, lighter, for the plank
    out = room(out, rt60=0.75, wet=0.5) if not wood else room(out, rt60=0.45, wet=0.22)
    peak = max(abs(x) for x in out)
    out = [x * 0.5 / peak for x in out]
    fade = int(RATE * 0.012)
    for i in range(fade):
        out[-1 - i] *= i / fade
    return out


if __name__ == '__main__':
    od = sys.argv[1]
    for k, wood in [(k, False) for k in range(1, 7)] + [(k, True) for k in range(1, 4)]:
        d = step((2000 if wood else 1000) + k, wood)
        with wave.open(f"{od}/synth-{'wood' if wood else 'step'}{k}.wav", 'wb') as w:
            w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE)
            w.writeframes(b''.join(struct.pack('<h', int(x * 32767)) for x in d))
    print('6 stone and 3 wood steps written')
