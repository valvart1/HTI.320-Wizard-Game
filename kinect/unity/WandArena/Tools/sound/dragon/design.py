# The dragons' designed sounds, built from public-domain and CC0 recordings (see sources at the bottom).
# usage: python3 -I design.py [Name ...]   (no names: all). Writes sd/out/<Name>.wav and prints the levels.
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
ELKB = "Elkbellow"                      # FWS
GATOR = "27alligator2bellow"            # FWS
GATOR1 = "Alligatorbellow1"             # FWS
GATORHISS = "Alligatorhiss"             # FWS
STEAM = "yell-NorrisBlackGrowler"
STEAM2 = "yell-050301NorrisGeyserBasinBlackGrowlerSteamVentBinaural0101"
VENT = "yell-050101NorrisGeyserBasinPorcelainBasinOverlookingHurricaneVentBinaural0101"
FIRE = "yell-YELLMapleFire20160814T08ms"
FIRE2 = "yell-YELLMapleFire20160814T04ms3"
MOUTH = "yell-DragonsMouth"
FUME = "yell-NorrisPorcelainBasinFumerole"
EAGLE = "nri-BaldEagleYELL"
FALCON = "nri-PeregrineandRaven"
CANNON = "nri-cannon"
AVAL = "nri-AvalancheDENA"
JET = "nri-JetYOSE"
THUNDER = "yell-Thunderandbirds140704"
FLAPS = "wings_flap_large"              # OpenGameArt CC0
BIGFLAP = "dragonflap"                  # OpenGameArt CC0

# The big dragon's voice bus: weight at 90-140 Hz, less mud at 300, presence at 1.5-2.5 kHz, no fizz above 9 kHz.
VOICE_EQ = ("highpass=f=32:p=2,equalizer=f=110:t=q:w=0.9:g=3,equalizer=f=320:t=q:w=1.2:g=-3,"
            "equalizer=f=1900:t=q:w=1.0:g=2.5,equalizer=f=4200:t=q:w=1.5:g=-2,lowpass=f=9500:p=2")
COMP = "acompressor=threshold=-22dB:ratio=3:attack=12:release=180:makeup=3:knee=4"
YOUNG_EQ = ("highpass=f=70:p=2,equalizer=f=220:t=q:w=1:g=1.5,equalizer=f=420:t=q:w=1.2:g=-2,"
            "equalizer=f=2600:t=q:w=1:g=2.5,lowpass=f=11000:p=2")
results = []


def thump(f0=62, f1=34, dur=0.7, decay=7.0, gain=0.0):
    """A body/ground thump: a falling sine with its octave, exponential decay (a sub layer; saturation later
    gives it harmonics that small speakers can play)."""
    e = "(sin(2*PI*(%g*t+(%g-%g)*(1-exp(-6*t))/6))+0.45*sin(4*PI*(%g*t+(%g-%g)*(1-exp(-6*t))/6)))*exp(-%g*t)*min(1,t*120)" % (f1, f0, f1, f1, f0, f1, decay)
    return gen(e, dur, gain)


def whoosh(dur, peak_at, lo=250, hi=900, gain=0.0, seed=None, color="pink"):
    """Air pushed by a wing: band-passed noise that swells to 'peak_at' and dies away."""
    n = noise(dur, color, 0, "highpass=f=%g:p=2,lowpass=f=%g:p=2" % (lo, hi), seed)
    return envelope(n, [(0, 0.0), (peak_at, 1.0), (peak_at + (dur - peak_at) * 0.35, 0.45), (dur, 0.0)]) if gain == 0 else \
        chain(envelope(n, [(0, 0.0), (peak_at, 1.0), (peak_at + (dur - peak_at) * 0.35, 0.45), (dur, 0.0)]), "volume=%gdB" % gain)


def done(name, path, **kw):
    r = finish(path, name, **kw)
    results.append((name,) + r[1:])
    return r[0]


# ---------------------------------------------------------------- the big dragon's voice

def BossRoar1():
    body = layer(BISON, 1.0, 2.1, semis=-5, gain=0, fout=0.5)           # the bison's bellow, a fourth down: the throat
    bawl = layer(GRIZ, 64.5, 3.0, semis=-4, gain=-4, hp=70, fout=0.9)    # a grizzly's bawl under it: the chest
    rumble = layer(GATOR, 0.85, 1.6, semis=-3, gain=-3)                  # the alligator's bellow: the rumble
    scream = layer(ELKB, 0.9, 2.2, semis=-7, gain=-11, hp=350)           # an elk's bugle, far down: the tone on top
    sub = layer(BISON, 1.0, 2.1, semis=-17, gain=-6, lp=140)             # the bellow an octave lower: the weight
    breath = layer(STEAM, 5.0, 2.6, semis=-3, gain=-18, hp=900)          # fire in the throat
    m = mix([(bawl, 0.0, 0), (body, 0.06, 0), (rumble, 0.18, 0), (scream, 0.3, 0), (sub, 0.06, 0), (breath, 0.45, 0)])
    m = envelope(m, [(0, 0.35), (0.12, 1.0), (1.7, 1.0), (3.0, 0.5), (3.8, 0.0)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 9, "tanh", 0.55)
    m = chain(m, COMP)
    m = reverb(m, COURT, -11, tail=1.4)
    return done("BossRoar1", m, lufs=-15.5, mmax=-9.5, max_len=4.6, fade_out=0.5)


def BossRoar2():
    growl = layer(GRIZC, 9.3, 3.0, semis=-3, gain=0, hp=110, fout=0.6)   # a long grizzly growl (above its recording's hum)
    body = layer(BISON2, 9.6, 1.3, semis=-5, gain=-1)                    # a bison bellow on its peak
    rumble = layer(GATOR1, 1.6, 2.4, semis=-2, gain=-2)
    tone = layer(ELK2, 2.0, 3.4, semis=-6, gain=-12, hp=400)
    sub = layer(BISON2, 9.6, 1.3, semis=-17, gain=-7, lp=130)
    breath = layer(STEAM, 12.0, 3.0, semis=-3, gain=-19, hp=900)
    m = mix([(growl, 0.0, 0), (body, 0.55, 0), (rumble, 0.2, 0), (tone, 0.4, 0), (sub, 0.55, 0), (breath, 0.8, 0)])
    m = envelope(m, [(0, 0.2), (0.25, 1.0), (2.6, 0.9), (3.6, 0.0)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 9, "tanh", 0.55)
    m = chain(m, COMP)
    m = reverb(m, COURT, -11, tail=1.4)
    return done("BossRoar2", m, lufs=-15.5, mmax=-9.5, max_len=4.6)


def BossRoarRage():
    scream = layer(ELK2, 2.0, 3.0, semis=-4, gain=-1, hp=200)            # an elk's rough bugle: the rage (BossShriek, played with it, has the other)
    body = layer(BISON, 4.85, 1.6, semis=-3, gain=0)
    bawl = layer(GRIZ, 32.9, 2.6, semis=-3, gain=-5, hp=80)
    eagle = layer(EAGLE, 0.92, 1.0, semis=-9, gain=-9, hp=300)
    sub = layer(BISON, 4.85, 1.6, semis=-15, gain=-7, lp=140)
    m = mix([(body, 0.0, 0), (scream, 0.08, 0), (bawl, 0.02, 0), (eagle, 0.35, 0), (sub, 0.0, 0)])
    m = envelope(m, [(0, 0.3), (0.12, 1.0), (2.2, 0.85), (3.2, 0.0)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 10, "tanh", 0.6)
    m = chain(m, COMP)
    m = reverb(m, COURT, -11, tail=1.3)
    return done("BossRoarRage", m, lufs=-15.0, mmax=-9.0, max_len=4.2)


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
    m = reverb(m, COURT, -12, tail=1.0)
    return done("BossSnarl", m, lufs=-17.0, mmax=-11.0, max_len=3.0)


def BossShriek():
    # The dive: it banks and screams. An elk's bugle and a falcon's cry, pitched far down, on a bison's bellow.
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
    m = reverb(m, COURT, -10, tail=1.3)
    return done("BossShriek", m, lufs=-15.5, mmax=-9.5, max_len=3.8)


def EyeFlare():
    # The flare burns its eyes: a searing hiss of fire and a short, pained shriek.
    sizzle = layer(STEAM, 2.0, 1.2, semis=2, gain=-3, hp=2500)
    crackle = layer(FIRE, 20.0, 1.2, semis=0, gain=-4, hp=2000)
    cry = layer(ELKB, 0.6, 1.4, semis=-3, gain=0, hp=300)
    eagle = layer(EAGLE, 0.92, 0.9, semis=-6, gain=-5, hp=300)
    body = layer(BISON, 4.85, 1.1, semis=-4, gain=-8)
    s = envelope(mix([(sizzle, 0, 0), (crackle, 0, 0)]), [(0, 0.0), (0.02, 1.0), (0.4, 0.5), (1.2, 0.0)])
    v = envelope(mix([(cry, 0, 0), (eagle, 0.05, 0), (body, 0.0, 0)]), [(0, 0.0), (0.08, 1.0), (0.9, 0.7), (1.6, 0.0)])
    m = mix([(s, 0.0, 0), (v, 0.1, 0)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 7, "tanh", 0.45)
    m = chain(m, COMP)
    m = reverb(m, COURT, -11, tail=1.1)
    return done("EyeFlare", m, lufs=-16.0, mmax=-10.5, max_len=2.8)


# ---------------------------------------------------------------- landing, wings, crash

def BossLand():
    boom = layer(CANNON, 0.1, 2.0, semis=-10, gain=0, lp=1800)           # the cannon's boom, an octave down: the weight landing
    rubble = layer(AVAL, 0.6, 2.4, semis=-3, gain=-7, lp=3500)           # snow and rock sliding: grit and scuffle
    t = thump(58, 30, 1.0, 5.0, -2)
    flap = layer(FLAPS, 2.08, 0.54, semis=-8, gain=-5)                   # the wings folding in
    rubble = envelope(rubble, [(0, 1.0), (0.3, 0.7), (1.2, 0.3), (2.6, 0.0)])
    m = mix([(boom, 0.0, 0), (t, 0.0, 0), (rubble, 0.03, 0), (flap, 0.0, 0)])
    m = chain(m, "highpass=f=28:p=2,equalizer=f=85:t=q:w=1:g=3,equalizer=f=400:t=q:w=1:g=-3,lowpass=f=7000")
    m = saturate(m, 8, "tanh", 0.5)
    m = chain(m, COMP)
    m = reverb(m, COURT, -10, tail=1.4)
    return done("BossLand", m, lufs=-17.0, mmax=-11.5, max_len=3.0)


def BossCrash():
    # It crashes into the gatehouse: a huge boom, stone cracking and a long fall of rubble, a grunt knocked out of it.
    boom = layer(CANNON, 0.1, 2.2, semis=-7, gain=0, lp=3000)
    boom2 = layer(CANNON, 0.1, 2.2, semis=-14, gain=-3, lp=500)
    crack = layer(THUNDER, 11.3, 1.6, semis=-2, gain=-4, hp=200)
    rubble = layer(AVAL, 0.6, 5.0, semis=-1, gain=-3, lp=6000)
    t = thump(55, 28, 1.2, 4.0, -1)
    grunt = layer(BISON, 9.3, 0.68, semis=-6, gain=-9)
    m = mix([(boom, 0.0, 0), (boom2, 0.0, 0), (t, 0.0, 0), (crack, 0.02, 0), (rubble, 0.08, 0), (grunt, 0.12, 0)])
    m = envelope(m, [(0, 1.0), (0.6, 0.85), (2.5, 0.45), (5.0, 0.0)])
    m = chain(m, "highpass=f=28:p=2,equalizer=f=80:t=q:w=1:g=2,equalizer=f=350:t=q:w=1:g=-2,lowpass=f=9000")
    m = saturate(m, 8, "tanh", 0.5)
    m = chain(m, COMP)
    m = reverb(m, COURT, -9, tail=1.6)
    return done("BossCrash", m, lufs=-16.0, mmax=-11.0, max_len=5.0)


def wing(name, flap_at, semis, seed, air_gain, thump_gain, peak_at=0.16, dur=1.0, room=-12, lufs=-17.0, ir=None, young=False):
    """One heavy stroke: a flap (leather/cloth snap, pitched down), the air it pushes (a whoosh that swells and
    dies), a low thump of the downstroke; never two alike (different flap, pitch, noise)."""
    flap = layer(FLAPS, flap_at, 0.74 if flap_at < 2 else 0.54, semis=semis, gain=0)
    air = whoosh(dur, peak_at, 180 if not young else 350, 1100 if not young else 2200, air_gain, seed)
    t = thump(70 if not young else 110, 42 if not young else 70, 0.45, 15.0, thump_gain)
    m = mix([(flap, 0.0, 0), (air, 0.0, 0), (t, peak_at * 0.6, 0)])
    m = chain(m, "highpass=f=%d:p=2,equalizer=f=%d:t=q:w=1:g=2,lowpass=f=%d" % ((35, 90, 8000) if not young else (70, 180, 11000)))
    m = saturate(m, 6, "tanh", 0.4)
    m = reverb(m, ir or COURT, room, tail=0.9)
    return done(name, m, lufs=lufs, mmax=lufs + 5, max_len=dur + 0.6)


def BossWings():
    wing("BossWing1", 0.0, -6, 11, -4, -3, 0.15)
    wing("BossWing2", 1.04, -7, 23, -3, -2, 0.18)
    wing("BossWing3", 2.08, -5, 37, -5, -4, 0.13)
    wing("BossWing4", 0.0, -8, 41, -3, -1, 0.2, dur=1.15, lufs=-16.5)


# ---------------------------------------------------------------- the breath

def BossInhale():
    # The wind-up: it draws a huge breath through the teeth; the fire in its throat wakes (a reversed exhale and
    # steam sucked in, rising; crackle growing).
    suck = layer(STEAM, 4.0, 2.4, semis=-4, gain=0, reverse=True, hp=200)
    huff = layer(GRIZ, 1.0, 3.0, semis=-5, gain=-4, reverse=True, hp=90)
    crackle = layer(FIRE, 30.0, 2.6, semis=-2, gain=-8, hp=1800)
    throat = layer(GRIZC, 25.0, 1.6, semis=-6, gain=-10, lp=1200)
    air = mix([(suck, 0.0, -3), (huff, 0.0, 3)])
    dark = envelope(chain(air, "lowpass=f=700:p=2"), [(0, 1.0), (1.7, 0.0)])
    bright = envelope(chain(air, "highpass=f=500:p=2"), [(0, 0.0), (1.7, 1.0)])
    m = mix([(dark, 0.0, 2), (bright, 0.0, 0), (crackle, 0.0, 0), (throat, 1.4, 0)])
    m = envelope(m, [(0, 0.0), (1.6, 1.0), (2.3, 0.9), (2.7, 0.0)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 6, "tanh", 0.4)
    m = reverb(m, COURT, -12, tail=0.8)
    return done("BossInhale", m, lufs=-18.0, mmax=-12.0, max_len=3.0, fade_out=0.3)


def BreathIgnite():
    # The breath bursts from the jaws: a blast of steam-fire, a low "whoom", crackle, and the roar of its exhale.
    blast = layer(STEAM, 6.0, 1.6, semis=-3, gain=0, hp=120)
    whoom = layer(CANNON, 0.1, 1.4, semis=-12, gain=-2, lp=400)
    crackle = layer(FIRE, 10.0, 1.6, semis=0, gain=-7, hp=1500)
    roar = layer(BISON, 1.0, 1.6, semis=-7, gain=-9)
    m = mix([(blast, 0.0, 0), (whoom, 0.0, 0), (crackle, 0.02, 0), (roar, 0.05, 0)])
    m = envelope(m, [(0, 0.0), (0.03, 1.0), (0.5, 0.75), (1.6, 0.25), (2.0, 0.0)])
    m = chain(m, "highpass=f=35:p=2,equalizer=f=120:t=q:w=1:g=3,equalizer=f=3500:t=q:w=1.5:g=-2,lowpass=f=10000")
    m = saturate(m, 7, "tanh", 0.45)
    m = chain(m, COMP)
    m = reverb(m, COURT, -11, tail=1.1)
    return done("BreathIgnite", m, lufs=-17.5, mmax=-12.5, max_len=2.6)


def BreathRoarLoop():
    # The stream of fire: steam vents roaring (pitched down: a bigger jet), a forest fire's crackle, a churning low.
    jet = layer(STEAM, 3.0, 4.6, semis=-4, gain=0, hp=60, chain="tremolo=f=0.6667:d=0.3")
    vent = layer(VENT, 20.0, 4.4, semis=-2, gain=-4, hp=80, chain="tremolo=f=1.6667:d=0.35")
    crackle = layer(FIRE, 5.0, 4.2, semis=0, gain=-7, hp=1200)
    low = layer(FIRE2, 10.0, 4.2, semis=-3, gain=-6, lp=300)
    m = mix([(jet, 0, 0), (vent, 0, 0), (crackle, 0, 0), (low, 0, 0)], length=4.1)
    m = chain(m, "highpass=f=40:p=2,equalizer=f=150:t=q:w=1:g=3,equalizer=f=900:t=q:w=1:g=1.5,equalizer=f=4500:t=q:w=1.2:g=-3,lowpass=f=9000")
    m = saturate(m, 6, "tanh", 0.4)
    r = finish_loop(m, "BreathRoarLoop", 3.0, 1.0, lufs=-18.0)
    results.append(("BreathRoarLoop",) + r[1:])


def FireTurnedBack():
    # The ward throws the fire back down its throat: the roar sucked in (reversed), swallowed with a muffled boom
    # and a choked grunt inside the dragon.
    suck = layer(STEAM, 8.0, 0.9, semis=-2, gain=0, reverse=True, hp=200)
    fire = layer(FIRE, 40.0, 0.9, semis=0, gain=-6, reverse=True, hp=1000)
    boom = layer(CANNON, 0.1, 1.2, semis=-14, gain=-1, lp=350)
    choke = layer(BISON, 9.3, 0.68, semis=-6, gain=-6, lp=1500)
    s = envelope(mix([(suck, 0, 0), (fire, 0, 0)]), [(0, 0.0), (0.75, 1.0), (0.82, 0.0)])
    m = mix([(s, 0.0, 0), (boom, 0.8, 0), (choke, 0.85, 0)])
    m = chain(m, "highpass=f=35:p=2,equalizer=f=110:t=q:w=1:g=2,lowpass=f=9000")
    m = saturate(m, 6, "tanh", 0.4)
    m = chain(m, COMP)
    m = reverb(m, COURT, -11, tail=1.0)
    return done("FireTurnedBack", m, lufs=-17.5, mmax=-13.5, max_len=2.6)


def Cough():
    # It chokes on its own fire: two rough barks (bison grunts, down a third), each with a puff of steam and smoke.
    b1 = envelope(layer(BISON, 0.02, 0.44, semis=-4, gain=0), [(0, 0.0), (0.01, 1.0), (0.12, 0.8), (0.45, 0.0)])
    b2 = envelope(layer(BISON, 9.3, 0.68, semis=-5, gain=-2), [(0, 0.0), (0.01, 1.0), (0.15, 0.7), (0.6, 0.0)])
    p1 = layer(STEAM, 14.0, 0.5, semis=0, gain=-8, hp=700)
    p2 = layer(STEAM, 16.0, 0.7, semis=-1, gain=-9, hp=700)
    p1 = envelope(p1, [(0, 0), (0.02, 1), (0.5, 0)]); p2 = envelope(p2, [(0, 0), (0.02, 1), (0.7, 0)])
    m = mix([(b1, 0.0, 0), (p1, 0.0, 0), (b2, 0.42, 0), (p2, 0.42, 0)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 8, "tanh", 0.5)
    m = chain(m, COMP)
    m = reverb(m, COURT, -13, tail=0.9)
    return done("Cough", m, lufs=-19.0, mmax=-14.0, max_len=2.2)


# ---------------------------------------------------------------- the dive

def DiveRushLoop():
    # The air torn by the diving dragon: a jet's roar far down, a steam vent's rush, a low rumble.
    jet = layer(JET, 0.4, 4.6, semis=-5, gain=0, hp=60)
    vent = layer(VENT, 40.0, 4.6, semis=-6, gain=-5, hp=60)
    rumble = layer(AVAL, 1.0, 4.0, semis=-6, gain=-10, lp=250)
    flutter = layer(VENT, 60.0, 4.6, semis=-3, gain=-7, hp=300, lp=1400, chain="tremolo=f=11:d=0.5")
    m = mix([(jet, 0, 0), (vent, 0, 0), (rumble, 0, 0), (flutter, 0, 0)], length=4.1)
    m = chain(m, "highpass=f=40:p=2,equalizer=f=180:t=q:w=1:g=2,equalizer=f=3000:t=q:w=1:g=-2,lowpass=f=8000")
    r = finish_loop(m, "DiveRushLoop", 3.0, 1.0, lufs=-18.5)
    results.append(("DiveRushLoop",) + r[1:])


# ---------------------------------------------------------------- the pinned dragon and its death

def Heave():
    # Pinned under the gatehouse, it strains to rise: a growl that rises and tightens, breath through the teeth,
    # the hot spring's gurgle as the rumble in its chest.
    growl = layer(GRIZ, 64.6, 2.0, semis=-6, gain=0, hp=80)
    strain = layer(BISON2, 23.0, 2.0, semis=-4, gain=-3)
    chest = layer(MOUTH, 30.0, 2.6, semis=-3, gain=-9, hp=60, lp=500)
    breath = layer(BISON2, 20.4, 1.4, semis=-5, gain=-6)
    hiss = layer(FUME, 5.0, 2.4, semis=-2, gain=-14, hp=1500)
    m = mix([(growl, 0.0, 0), (strain, 0.4, 0), (chest, 0.0, 0), (breath, 1.3, 0), (hiss, 0.3, 0)])
    m = envelope(m, [(0, 0.25), (1.6, 1.0), (2.2, 0.9), (2.7, 0.0)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 8, "tanh", 0.5)
    m = chain(m, COMP)
    m = reverb(m, COURT, -12, tail=1.0)
    return done("Heave", m, lufs=-18.0, mmax=-12.5, max_len=3.2)


def LastBreath():
    # The last breath: a long moan sinking as it slows, a rattle of the spring's gurgle, steam thinning out.
    moan = layer(GRIZ, 41.2, 3.4, semis=-6, tempo=0.95, gain=0, hp=60)
    rattle = layer(MOUTH, 50.0, 3.6, semis=-5, gain=-5, lp=800)
    steam = layer(FUME, 10.0, 3.6, semis=-3, gain=-14, hp=1200)
    low = layer(GRIZ, 41.2, 3.4, semis=-18, gain=-8, lp=140)
    m = mix([(moan, 0.0, 0), (rattle, 0.0, 0), (steam, 0.2, 0), (low, 0.0, 0)])
    m = envelope(m, [(0, 0.0), (0.25, 1.0), (1.4, 0.75), (3.2, 0.25), (4.2, 0.0)])
    m = chain(m, VOICE_EQ)
    m = saturate(m, 7, "tanh", 0.45)
    m = chain(m, COMP)
    m = reverb(m, COURT, -11, tail=1.3)
    return done("LastBreath", m, lufs=-18.5, mmax=-13.0, max_len=5.0, fade_out=0.6)


# ---------------------------------------------------------------- the young dragon (a third of the size, stone corridor)

def YoungScreech1():
    bugle = layer(ELK1, 2.9, 1.8, semis=-1, gain=0, hp=300)
    eagle = layer(EAGLE, 0.92, 1.0, semis=-3, gain=-3, hp=400)
    growl = layer(BISON, 1.0, 1.4, semis=2, gain=-8, hp=150)
    m = mix([(bugle, 0.0, 0), (eagle, 0.05, 0), (growl, 0.0, 0)])
    m = envelope(m, [(0, 0.3), (0.06, 1.0), (1.2, 0.75), (1.8, 0.0)])
    m = chain(m, YOUNG_EQ)
    m = saturate(m, 7, "tanh", 0.45)
    m = chain(m, COMP)
    m = reverb(m, CORRIDOR, -8, tail=0.9)
    return done("YoungScreech1", m, lufs=-15.5, mmax=-10.0, max_len=2.6)


def YoungScreech2():
    cry = layer(ELKB, 0.5, 1.8, semis=0, gain=0, hp=300)
    falcon = layer(FALCON, 5.1, 1.1, semis=-4, gain=-4, hp=400)
    growl = layer(GRIZ, 32.9, 1.5, semis=1, gain=-13, hp=150)
    m = mix([(cry, 0.0, 0), (falcon, 0.1, 0), (growl, 0.0, 0)])
    m = envelope(m, [(0, 0.3), (0.06, 1.0), (1.3, 0.75), (1.9, 0.0)])
    m = chain(m, YOUNG_EQ)
    m = saturate(m, 7, "tanh", 0.45)
    m = chain(m, COMP)
    m = reverb(m, CORRIDOR, -8, tail=0.9)
    return done("YoungScreech2", m, lufs=-15.5, mmax=-10.0, max_len=2.6)


def YoungWings():
    wing("YoungWing1", 0.0, -2, 51, -6, -8, 0.1, dur=0.6, room=-9, lufs=-19.0, ir=CORRIDOR, young=True)
    wing("YoungWing2", 1.04, -3, 63, -5, -8, 0.12, dur=0.6, room=-9, lufs=-19.0, ir=CORRIDOR, young=True)
    wing("YoungWing3", 2.08, -1, 77, -6, -9, 0.09, dur=0.55, room=-9, lufs=-19.0, ir=CORRIDOR, young=True)


def YoungFireball():
    # The fireball leaves its jaws: a whoosh of steam-fire, crackle and a small boom.
    blast = layer(STEAM, 6.0, 0.9, semis=2, gain=0, hp=250)
    crackle = layer(FIRE, 12.0, 0.9, semis=2, gain=-6, hp=1800)
    boom = layer(CANNON, 0.1, 1.0, semis=-6, gain=-5, lp=900)
    m = mix([(blast, 0.0, 0), (crackle, 0.0, 0), (boom, 0.0, 0)])
    m = envelope(m, [(0, 0.0), (0.02, 1.0), (0.3, 0.6), (0.9, 0.0)])
    m = chain(m, "highpass=f=60:p=2,equalizer=f=200:t=q:w=1:g=2,lowpass=f=11000")
    m = saturate(m, 6, "tanh", 0.4)
    m = reverb(m, CORRIDOR, -9, tail=0.8)
    return done("YoungFireball", m, lufs=-16.5, mmax=-11.0, max_len=1.8)


def FireballRoarLoop():
    # The fireball in flight: the breath's fire, lighter and higher.
    jet = layer(STEAM, 20.0, 4.2, semis=1, gain=0, hp=150)
    crackle = layer(FIRE2, 30.0, 4.2, semis=2, gain=-6, hp=1500)
    m = mix([(jet, 0, 0), (crackle, 0, 0)], length=4.1)
    m = chain(m, "highpass=f=80:p=2,equalizer=f=300:t=q:w=1:g=2,equalizer=f=4500:t=q:w=1.2:g=-3,lowpass=f=10000")
    r = finish_loop(m, "FireballRoarLoop", 3.0, 1.0, lufs=-19.0)
    results.append(("FireballRoarLoop",) + r[1:])


ALL = [BossRoar1, BossRoar2, BossRoarRage, BossSnarl, BossShriek, EyeFlare, BossLand, BossCrash, BossWings, BossInhale,
       BreathIgnite, BreathRoarLoop, FireTurnedBack, Cough, DiveRushLoop, Heave, LastBreath, YoungScreech1, YoungScreech2,
       YoungWings, YoungFireball, FireballRoarLoop]

if __name__ == "__main__":
    want = set(sys.argv[1:])
    for f in ALL:
        if not want or f.__name__ in want:
            f()
    for name, I, M, T, d in results:
        print("%-18s I %6.1f  Mmax %6.1f  TP %5.1f  %5.2fs" % (name, I, M, T, d))
