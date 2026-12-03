# The big dragon's voices, re-timed to its animation (22 Nov). The recipes are design.py's (the same layers, EQ,
# saturation and compression: the sound is unchanged); what changes is WHEN they end:
#  - the roars, the rage and the shriek are played at the Roar clip's roarFrom (the lunge; Dragon.clips.json): the
#    jaw is fully open 0.3 s later and stays open to roarTo, 1.7 s after roarFrom; it closes in the settle (to 3.0).
#    So each call now holds for 1.65 s, falls with the closing jaw (-13 dB by 2.3 s) and dies out by 2.95 s. Before,
#    they held at full level 1.3-1.5 s past roarTo (the compressor had flattened design.py's slow fade), so the
#    dragon roared on with its mouth shut, into the take-off and over the next roar.
#  - the snarl is the armour phase's snap (Roar from 0.3 back to Idle at roarTo - 0.4): jaw open 1.3 s after
#    roarFrom, so it holds 1.15 s, falls with it and dies out by 2.3 s.
#  - the last breath follows the Death clip (played from Dying's first frame, speed 1): a choked cry as the
#    portcullis lands (0-0.25 s, the head jerks up, jaw at 40 degrees), two weakening groans with its heaves (0.6
#    and 1.1 s), quiet as the head drops (1.6-2.4 s), then the long rattling breath out (2.4-3.6 s) and stillness.
# The release envelope comes AFTER the compressor, so it is not flattened again.
# usage: venv/bin/python -I boss.py [Name ...]
import sys, os, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dsp import *

random.seed(1213)
COURT, CORRIDOR = irs()

GRIZ = "yell-YELLGrizzlyBearVocalizations20160520Android1"
GRIZC = "yell-YELLgrizzlyC20160626SM303143"
BISON = "yell-YELLMM8K2005914Bison"
BISON2 = "yell-YELLMM8K2005918Bison"
ELK1 = "yell-ElkBugle1"
ELK2 = "yell-ElkBugle2"
ELKB = "Elkbellow"
GATOR = "27alligator2bellow"
GATOR1 = "Alligatorbellow1"
GATORHISS = "Alligatorhiss"
STEAM = "yell-NorrisBlackGrowler"
MOUTH = "yell-DragonsMouth"
FUME = "yell-NorrisPorcelainBasinFumerole"
EAGLE = "nri-BaldEagleYELL"
FALCON = "nri-PeregrineandRaven"

VOICE_EQ = ("highpass=f=32:p=2,equalizer=f=110:t=q:w=0.9:g=3,equalizer=f=320:t=q:w=1.2:g=-3,"
            "equalizer=f=1900:t=q:w=1.0:g=2.5,equalizer=f=4200:t=q:w=1.5:g=-2,lowpass=f=9500:p=2")
COMP = "acompressor=threshold=-22dB:ratio=3:attack=12:release=180:makeup=3:knee=4"
# The Roar clip after roarFrom: jaw open to +1.7 s, closed by +2.4 s.
ROAR_RELEASE = [(0, 1.0), (1.65, 1.0), (1.9, 0.55), (2.3, 0.15), (2.7, 0.03), (2.95, 0.0)]
SNARL_RELEASE = [(0, 1.0), (1.15, 1.0), (1.4, 0.5), (1.75, 0.1), (2.1, 0.02), (2.3, 0.0)]
results = []


def done(name, path, **kw):
    r = finish(path, name, **kw)
    results.append((name,) + r[1:])
    return r[0]


def BossRoar1():
    body = layer(BISON, 1.0, 2.1, semis=-5, gain=0, fout=0.5)
    bawl = layer(GRIZ, 64.5, 3.0, semis=-4, gain=-4, hp=70, fout=0.9)
    rumble = layer(GATOR, 0.85, 1.6, semis=-3, gain=-3)
    scream = layer(ELKB, 0.9, 2.2, semis=-7, gain=-11, hp=350)
    sub = layer(BISON, 1.0, 2.1, semis=-17, gain=-6, lp=140)
    breath = layer(STEAM, 5.0, 2.6, semis=-3, gain=-18, hp=900)
    m = mix([(bawl, 0.0, 0), (body, 0.06, 0), (rumble, 0.18, 0), (scream, 0.3, 0), (sub, 0.06, 0), (breath, 0.45, 0)])
    m = envelope(m, [(0, 0.35), (0.12, 1.0), (1.7, 1.0), (3.0, 0.5), (3.8, 0.0)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 9, "tanh", 0.55)
    m = chain(m, COMP)
    m = envelope(m, ROAR_RELEASE)
    m = reverb(m, COURT, -11, tail=1.4)
    return done("BossRoar1", m, lufs=-15.5, mmax=-9.5, max_len=4.0, fade_out=0.3, trim_db=-62)


def BossRoar2():
    growl = layer(GRIZC, 9.3, 3.0, semis=-3, gain=0, hp=110, fout=0.6)
    body = layer(BISON2, 9.6, 1.3, semis=-5, gain=-1)
    rumble = layer(GATOR1, 1.6, 2.4, semis=-2, gain=-2)
    tone = layer(ELK2, 2.0, 3.4, semis=-6, gain=-12, hp=400)
    sub = layer(BISON2, 9.6, 1.3, semis=-17, gain=-7, lp=130)
    breath = layer(STEAM, 12.0, 3.0, semis=-3, gain=-19, hp=900)
    m = mix([(growl, 0.0, 0), (body, 0.55, 0), (rumble, 0.2, 0), (tone, 0.4, 0), (sub, 0.55, 0), (breath, 0.8, 0)])
    m = envelope(m, [(0, 0.2), (0.25, 1.0), (2.6, 0.9), (3.6, 0.0)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 9, "tanh", 0.55)
    m = chain(m, COMP)
    m = envelope(m, ROAR_RELEASE)
    m = reverb(m, COURT, -11, tail=1.4)
    return done("BossRoar2", m, lufs=-15.5, mmax=-9.5, max_len=4.0, fade_out=0.3, trim_db=-62)


def BossRoarRage():
    scream = layer(ELK2, 2.0, 3.0, semis=-4, gain=-1, hp=200)
    body = layer(BISON, 4.85, 1.6, semis=-3, gain=0)
    bawl = layer(GRIZ, 32.9, 2.6, semis=-3, gain=-5, hp=80)
    eagle = layer(EAGLE, 0.92, 1.0, semis=-9, gain=-9, hp=300)
    sub = layer(BISON, 4.85, 1.6, semis=-15, gain=-7, lp=140)
    m = mix([(body, 0.0, 0), (scream, 0.08, 0), (bawl, 0.02, 0), (eagle, 0.35, 0), (sub, 0.0, 0)])
    m = envelope(m, [(0, 0.3), (0.12, 1.0), (2.2, 0.85), (3.2, 0.0)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 10, "tanh", 0.6)
    m = chain(m, COMP)
    m = envelope(m, ROAR_RELEASE)
    m = reverb(m, COURT, -11, tail=1.3)
    return done("BossRoarRage", m, lufs=-15.0, mmax=-9.0, max_len=3.9, fade_out=0.3, trim_db=-62)


def BossSnarl():
    growl = layer(GRIZC, 25.0, 1.8, semis=-2, gain=0, hp=110)
    huff = layer(GRIZ, 54.3, 1.4, semis=-4, gain=-4, hp=90)
    hiss = layer(GATORHISS, 5.75, 0.7, semis=-2, gain=-4, hp=1200)
    grunt = layer(BISON2, 6.04, 1.3, semis=-6, gain=-6)
    m = mix([(growl, 0.0, 0), (huff, 0.05, 0), (grunt, 0.1, 0), (hiss, 0.25, 0)])
    m = envelope(m, [(0, 0.4), (0.08, 1.0), (1.4, 0.7), (2.1, 0.0)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 9, "tanh", 0.55)
    m = chain(m, COMP)
    m = envelope(m, SNARL_RELEASE)
    m = reverb(m, COURT, -12, tail=1.0)
    return done("BossSnarl", m, lufs=-17.0, mmax=-11.0, max_len=2.9, fade_out=0.3, trim_db=-62)


def BossShriek():
    # The rage's second voice (played with BossRoarRage at roarFrom) and the dive's bank: the same release.
    bugle = layer(ELK1, 2.9, 2.2, semis=-5, gain=0, hp=250)
    falcon = layer(FALCON, 4.75, 1.5, semis=-10, gain=-5, hp=250)
    eagle = layer(EAGLE, 0.92, 1.0, semis=-8, gain=-6, hp=250)
    body = layer(BISON, 1.0, 1.6, semis=-3, gain=-6)
    sub = layer(BISON, 1.0, 1.6, semis=-15, gain=-10, lp=130)
    m = mix([(bugle, 0.0, 0), (falcon, 0.15, 0), (eagle, 0.05, 0), (body, 0.0, 0), (sub, 0.0, 0)])
    m = envelope(m, [(0, 0.3), (0.1, 1.0), (2.0, 0.8), (2.9, 0.0)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 8, "tanh", 0.5)
    m = chain(m, COMP)
    m = envelope(m, ROAR_RELEASE)
    m = reverb(m, COURT, -10, tail=1.3)
    return done("BossShriek", m, lufs=-15.5, mmax=-9.5, max_len=3.9, fade_out=0.3, trim_db=-62)


def LastBreath():
    # Timed to the Death clip from its first frame (the portcullis lands at 0.0).
    # 0-0.7 s: the blow knocks a choked cry out of it as its head jerks up with the jaw at 40 degrees.
    cry = layer(BISON2, 9.64, 0.9, semis=-5, gain=0)                       # the bellow's hard onset, cut short
    gasp = layer(GRIZ, 33.05, 0.8, semis=-4, gain=-7, hp=150)               # breath forced out of it
    bawl = layer(GRIZ, 64.6, 0.9, semis=-6, gain=-4, hp=80)                 # the heave's growl, strangled
    c = mix([(cry, 0.0, 0), (gasp, 0.0, 0), (bawl, 0.03, 0)])
    c = envelope(c, [(0, 0.0), (0.02, 1.0), (0.22, 0.85), (0.5, 0.35), (0.75, 0.0)])
    # 0.6 s and 1.1 s: two weakening groans with its last two heaves.
    g1 = envelope(layer(BISON, 9.3, 0.6, semis=-6, gain=0, hp=60), [(0, 0.0), (0.05, 1.0), (0.3, 0.5), (0.55, 0.0)])
    g2 = envelope(layer(BISON2, 20.4, 0.6, semis=-7, gain=0, hp=60), [(0, 0.0), (0.06, 1.0), (0.3, 0.4), (0.55, 0.0)])
    # 2.35-3.7 s: the last breath out: design.py's long moan sinking as it slows, the spring's gurgle as a rattle,
    # steam thinning out; then nothing moves.
    moan = layer(GRIZ, 41.2, 2.0, semis=-6, tempo=0.95, gain=0, hp=60)
    rattle = layer(MOUTH, 50.0, 3.4, semis=-5, gain=-5, lp=800)
    steam = layer(FUME, 10.0, 2.0, semis=-3, gain=-14, hp=1200)
    low = layer(GRIZ, 41.2, 2.0, semis=-18, gain=-8, lp=140)
    b = mix([(moan, 0.0, 0), (steam, 0.1, 0), (low, 0.0, 0)])
    b = envelope(b, [(0, 0.0), (0.15, 1.0), (0.6, 0.8), (1.1, 0.35), (1.45, 0.0)])
    r = envelope(rattle, [(0, 0.0), (0.4, 0.25), (1.6, 0.15), (2.35, 0.6), (3.0, 0.4), (3.75, 0.0)])     # under it all, low
    m = mix([(c, 0.0, -2), (g1, 0.6, -6), (g2, 1.1, -9), (r, 0.0, -4), (b, 2.35, 2)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 7, "tanh", 0.45)
    m = chain(m, "acompressor=threshold=-20dB:ratio=2:attack=10:release=150:makeup=2:knee=4")
    m = reverb(m, COURT, -11, tail=1.3)
    return done("LastBreath", m, lufs=-18.0, mmax=-12.0, max_len=5.0, fade_out=0.6)


ALL = [BossRoar1, BossRoar2, BossRoarRage, BossSnarl, BossShriek, LastBreath]

if __name__ == "__main__":
    want = set(sys.argv[1:])
    for f in ALL:
        if not want or f.__name__ in want:
            f()
    for name, I, M, T, d in results:
        print("%-18s I %6.1f  Mmax %6.1f  TP %5.1f  %5.2fs" % (name, I, M, T, d))
