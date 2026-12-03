# The young dragon's calls, redesigned (22 Nov): a young beast's hiss, snarl and rasping screech, the big dragon's
# kin. The same recordings as the big dragon's voice (bison bellows, grizzly roars and growls, the alligator's
# hiss; CREDITS.md), pitched UP a little (+2 to +5 semitones; the big dragon's are 3-6 DOWN), so it is a smaller
# throat of the same family, with more hiss and less weight. No elk bugle and no bird: their clean whistle was
# what made the old screeches sound like a child screaming.
# Shaped to the Roar clip at the young dragon's Animator speed 1.15: the call starts at roarFrom (the lunge), the
# jaw is open for (2.3 - 0.6) / 1.15 = 1.48 s while the head shakes at 6 x 1.15 = 6.9 Hz, then it settles.
# usage: venv/bin/python -I young.py [Name ...]
import sys, os, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dsp import *
from npfx import rough, tremble, sweep, ring, rasp

random.seed(1213)
COURT, CORRIDOR = irs()

GRIZ = "yell-YELLGrizzlyBearVocalizations20160520Android1"
GRIZC = "yell-YELLgrizzlyC20160626SM303143"
BISON = "yell-YELLMM8K2005914Bison"
BISON2 = "yell-YELLMM8K2005918Bison"
ELK1 = "yell-ElkBugle1"
ELKB = "Elkbellow"
GATORHISS = "Alligatorhiss"
FUME = "yell-NorrisPorcelainBasinFumerole"

# The big dragon's voice bus (design.py VOICE_EQ) moved up for a smaller body: weight at 200 instead of 110, the
# mud cut at 520, presence at 2.2 kHz, the fizz above 5 kHz tamed.
YOUNG_EQ = ("highpass=f=95:p=2,equalizer=f=200:t=q:w=0.9:g=3,equalizer=f=520:t=q:w=1.2:g=-3,"
            "equalizer=f=2200:t=q:w=1.0:g=2,equalizer=f=5200:t=q:w=1.5:g=-3,lowpass=f=10500:p=2")
COMP = "acompressor=threshold=-22dB:ratio=3:attack=8:release=150:makeup=3:knee=4"
OPEN = 1.48          # seconds the jaw is open (roarFrom to roarTo at speed 1.15)
SHAKE = 6.9          # the head's shake (6 Hz at speed 1.15)
results = []


def done(name, path, **kw):
    r = finish(path, name, **kw)
    results.append((name,) + r[1:])
    return r[0]


def screech_layer(name, start, dur, semis, seed, gain):
    """The screech in it: an elk's cry pitched DOWN (the big dragon's shriek uses the same bugle 5 steps down), its
    pitch lines smeared into bands of noise (rasp) and broken by growl pulses: it still rises and falls like a cry,
    but as a hissed rasp, with no clean pitch line left (the clean line was the child's scream)."""
    s = layer(name, start, dur, semis=semis, gain=0, hp=500, lp=4200)
    s = rasp(s, smooth_hz=170, seed=seed)
    s = rough(s, rate=46, depth=0.55, jitter=0.4, shimmer=0.4, seed=seed + 1)
    return chain(s, "volume=%gdB" % gain)


def YoungScreech1():
    # A snarl that tears open into a rasping screech, the jaw trembling, and breaks off in a hiss as it shuts.
    snap = layer(BISON2, 9.64, 0.9, semis=4, gain=0, hp=120)                    # a bellow's hard onset: the snap
    growl = layer(BISON2, 6.18, 1.12, semis=4, tempo=0.85, gain=-1, hp=120)     # a bison's pulsed bellow: the growl in it
    growl2 = layer(BISON, 1.62, 1.15, semis=5, tempo=0.85, gain=-2, hp=140)     # ... and another as the head shakes
    bawl = layer(GRIZ, 16.4, 2.0, semis=4, gain=-5, hp=150)                     # a grizzly's bawl: voice under the rasp
    breath = layer(GRIZ, 89.05, 1.3, semis=3, gain=-9, hp=400)                  # air roaring through the throat
    cry = screech_layer(ELK1, 2.9, 1.3, -6, 21, -6)
    body = mix([(snap, 0.0, 0), (growl, 0.06, 0), (growl2, 0.55, 0), (bawl, 0.05, 0), (breath, 0.03, 0), (cry, 0.1, 0)])
    body = rough(body, rate=58, depth=0.25, jitter=0.35, seed=7)                 # irregular pulses over the bison's own
    # The screech's band: the same throat through a band that sweeps up as the jaw opens and sinks as it shakes.
    scr = sweep(body, [(0, 1200), (0.3, 2500), (0.9, 2000), (1.5, 1100)], q=1.3)
    shape = [(0, 0.6), (0.05, 1.0), (0.32, 0.9), (0.55, 0.75), (0.95, 0.9), (OPEN - 0.2, 0.75), (OPEN + 0.1, 0.25), (OPEN + 0.32, 0.0)]
    body = envelope(mix([(body, 0, 0), (scr, 0, 1)]), shape)
    body = tremble(body, SHAKE, 0.3, 0.3, OPEN)
    hiss = layer(GATORHISS, 0.3, 2.0, semis=0, gain=-6, hp=2200)
    hiss = envelope(hiss, [(0, 0.0), (0.015, 1.0), (0.18, 0.3), (OPEN - 0.25, 0.25), (OPEN + 0.02, 0.8), (OPEN + 0.42, 0.0)])
    m = mix([(body, 0.0, 0), (hiss, 0.0, 0)])
    m = chain(m, YOUNG_EQ)
    m = saturate(m, 9, "tanh", 0.55)
    m = chain(m, COMP)
    m = reverb(m, CORRIDOR, -9, tail=0.8)
    return done("YoungScreech1", m, lufs=-15.5, mmax=-10.0, max_len=2.5, fade_out=0.3)


def YoungScreech2():
    # A growling roar-snarl, rougher and lower: a grizzly's pulsed snarl and a bison's bellow a few steps up.
    snarl = layer(GRIZ, 64.52, 1.6, semis=3, gain=0, hp=150)                    # pulsed, broadband bursts
    bellow = layer(BISON, 1.62, 1.15, semis=3, tempo=0.78, gain=-1, hp=120)
    bawl = layer(GRIZ, 66.4, 1.7, semis=4, gain=-4, hp=150)
    growl = layer(BISON2, 26.3, 1.5, semis=4, gain=-5, hp=120)
    cry = screech_layer(ELKB, 0.5, 1.2, -5, 31, -8)
    body = mix([(snarl, 0.0, 0), (bellow, 0.06, 0), (bawl, 0.35, 0), (growl, 0.2, 0), (cry, 0.15, 0)])
    body = rough(body, rate=50, depth=0.3, jitter=0.35, seed=11)
    scr = sweep(body, [(0, 1400), (0.25, 2300), (1.0, 1900), (1.5, 1300)], q=2.0)
    shape = [(0, 0.7), (0.04, 1.0), (0.4, 0.8), (0.8, 0.95), (OPEN - 0.25, 0.75), (OPEN + 0.08, 0.25), (OPEN + 0.3, 0.0)]
    body = envelope(mix([(body, 0, 0), (scr, 0, 0)]), shape)
    body = tremble(body, SHAKE, 0.28, 0.3, OPEN)
    hiss = layer(GATORHISS, 2.3, 1.7, semis=0, gain=-6, hp=2200)
    hiss = envelope(hiss, [(0, 0.0), (0.02, 0.8), (0.2, 0.2), (OPEN - 0.25, 0.2), (OPEN, 0.85), (OPEN + 0.4, 0.0)])
    m = mix([(body, 0.0, 0), (hiss, 0.0, 0)])
    m = chain(m, YOUNG_EQ)
    m = saturate(m, 9, "tanh", 0.55)
    m = chain(m, COMP)
    m = reverb(m, CORRIDOR, -9, tail=0.8)
    return done("YoungScreech2", m, lufs=-15.5, mmax=-10.0, max_len=2.5, fade_out=0.3)


ALL = [YoungScreech1, YoungScreech2]

if __name__ == "__main__":
    want = set(sys.argv[1:])
    for f in ALL:
        if not want or f.__name__ in want:
            f()
    for name, I, M, T, d in results:
        print("%-18s I %6.1f  Mmax %6.1f  TP %5.1f  %5.2fs" % (name, I, M, T, d))
