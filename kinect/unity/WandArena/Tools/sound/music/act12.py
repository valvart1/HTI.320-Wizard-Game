"""Acts I and II as the adaptive music would play them for one recorded run: a LINEAR MOCKUP of 0 - 113.8 s of
scratchpad/steps-out/medium-newsteps.mp4 (times from medium-newsteps-events.txt). From 113.8 s on, fight.py's cue
(F-dragon-fight, its 0 = 6.314 s before the big dragon's "dragon Arriving" at 120.114) takes over.

Time is in SECONDS (Song at 60 bpm); each section keeps its own musical tempo. Style B (mystical) is the base:
harp, celesta, flute, solo cello, slow strings, voices, pizzicato. The young dragon brings the celli tremolo, taiko
and low brass with the DRAGON motif (D Eb A). Celesta + glockenspiel sit on channels 2 and 5 = the "bell" stem.
Run: python3 -I act12.py <outdir>   (writes A12-acts-1-2.mid and stems/A12-acts-1-2.{bell,rest}.mid)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))   # compose.py lives beside this file
import compose as c  # noqa: E402
from compose import P, V, CH  # noqa: E402

CH.update({
    'Bbmaj7': ('Bb1', V('Bb2', 'F3', 'A3', 'D4')),
    'Gm9': ('G1', V('G2', 'D3', 'F3', 'A3', 'Bb3')),
    'C/E': ('E2', V('C3', 'G3', 'C4', 'E4')),
    'Ebmaj7': ('Eb2', V('Eb3', 'G3', 'Bb3', 'D4')),
    'Asus7': ('A1', V('A2', 'D3', 'G3', 'A3')),
})

# ------------------------------------------------------------------------------------------- the run's events (s)
T_IGNITE, T_CODE, T_CODE_DONE = 5.649, 11.719, 15.325
T_CHASM, T_PLANK = 18.984, 29.535
T_BARRIER, T_BARRIER_DONE, T_CAM_DRAGON = 37.301, 42.668, 45.501
T_DRAGON, T_IDLE1, T_WIND1, T_ANS1, T_HIT1 = 48.034, 52.501, 53.501, 55.434, 56.035
T_IDLE2, T_WIND2, T_ANS2, T_HIT2, T_FLEE, T_HIDDEN = 56.968, 59.468, 60.902, 61.503, 62.413, 64.934
T_CRYSTAL, T_RESTORE, T_VISION, T_ACT1_END = 71.468, 76.835, 80.868, 83.868
T_ACT2, T_GATE, T_LEV2, T_KEY = 85.868, 100.931, 106.268, 110.959
T_FIGHT = 113.80          # where F-dragon-fight.mp3 starts in the run

STR, HARP, CEL, FLT, CLO, GLK, OOH, PIZ, BAS, DR, VTR, HRN, TBN, TMP, TAI, RCY = range(16)
BELL = {CEL, GLK}
THEME, BRIDGE = c.THEME, c.BRIDGE
DRAGON = [('D2', 2), ('Eb2', 2), ('A1', 4)]


# ------------------------------------------------------------------------------------------- helpers (seconds)
def mel(s, ch, t0, bpm, notes, vel, tr=0, legato=0.97):
    """A melody written in beats at `bpm`, placed at t0 seconds."""
    b = 60 / bpm
    return s.line(ch, t0, [(n, d * b) for n, d in notes], vel, tr=tr, human=0.0, legato=legato)


def prog_chords(t0, bpm, bars):
    """[[(beat offset, beats, chord)] per bar] -> [(sec, sec, chord)]."""
    b = 60 / bpm
    return [(t0 + (i * 4 + off) * b, d * b, name) for i, bar in enumerate(bars) for off, d, name in bar]


def program(s, ch, t, prog, bank=0):
    s.put(t, -2, [0xB0 | ch, 0, bank])
    s.put(t, -1, [0xC0 | ch, prog])


def tones(pcs, lo, hi):
    pcs = {P(x + '4') % 12 for x in pcs}
    return [p for p in range(P(lo), P(hi) + 1) if p % 12 in pcs]


def gliss(s, t, pcs, lo, hi, vel, step=0.04, ring=2.4):
    """A harp glissando set to the chord's tones (the pedals), bottom to top."""
    seq = tones(pcs, lo, hi)
    for i, p in enumerate(seq):
        s.note(HARP, t + i * step, ring, p, vel + int(10 * i / max(1, len(seq) - 1)))
    return t + len(seq) * step


def flourish(s, t, pcs, lo, hi, vel, frag, glk=None, cvel=62):
    """The 'step solved' flourish: a harp gliss, then a celesta fragment (notes in seconds after t), a glock ping."""
    top = gliss(s, t, pcs, lo, hi, vel)
    for off, n, d in frag:
        s.note(CEL, t + off, d, n, cvel, legato=1.0)
    if glk:
        s.note(GLK, top, 1.5, glk, 34)


def duck(s, chans, t0, t1, depth=24):
    """The music steps back during a wind-up/attack so the game's sound reads (chans: [(ch, base CC11)])."""
    for ch, base in chans:
        s.ramp(ch, 11, t0 - 0.15, t0 + 0.25, base, base - depth, per_beat=20)
        s.ramp(ch, 11, t1, t1 + 0.6, base - depth, base, per_beat=20)


def pizz(s, chords, vel, fifth_vel):
    for t, d, name in chords:
        root = P(CH[name][0])
        s.note(PIZ, t, 0.6, root, vel)
        if d > 3.0:
            s.note(PIZ, t + d / 2, 0.6, root + 7, fifth_vel)


# ------------------------------------------------------------------------------------------- the cue
def build():
    s = c.Song(60, 1212)
    for ch, prg, vol, pan, rev, bank in (
            (STR, 49, 84, 64, 95, 0), (HARP, 46, 98, 76, 88, 0), (CEL, 8, 104, 58, 40, 0), (FLT, 73, 94, 70, 96, 0),
            (CLO, 42, 90, 52, 92, 0), (GLK, 9, 60, 88, 50, 0), (OOH, 53, 80, 64, 112, 0), (PIZ, 45, 92, 60, 80, 50),
            (BAS, 49, 100, 58, 70, 50), (DR, 48, 90, 64, 90, 0), (VTR, 44, 88, 70, 92, 20), (HRN, 60, 94, 52, 92, 0),
            (TBN, 57, 96, 60, 82, 0), (TMP, 47, 106, 64, 75, 0), (TAI, 116, 96, 64, 72, 0), (RCY, 119, 86, 64, 70, 0)):
        s.setup(ch, prg, vol, pan, rev, bank=bank)

    # ---- 0.3 - 5.65 the dark hall: a low string drone, a cello's sigh (A Bb A), harp "harmonics" high and soft
    s.cc(BAS, 11, 30, 0); s.ramp(BAS, 11, 0.3, 3.2, 30, 80)
    s.note(BAS, 0.3, T_IGNITE + 1.0 - 0.3, 'D2', 58)
    s.cc(STR, 11, 22, 0); s.ramp(STR, 11, 0.3, 4.0, 22, 54)
    s.chord(STR, 0.3, T_IGNITE - 0.3, V('D2', 'A2', 'D3'), 50)
    s.cc(CLO, 11, 72, 0)
    s.line(CLO, 1.6, [('A3', 1.6), ('Bb3', 1.2), ('A3', 1.6)], 50, human=0.0, legato=1.0)
    for t, n, v in ((0.9, 'A5', 38), (2.3, 'E6', 34), (3.7, 'D6', 36), (4.9, 'A5', 34)):
        s.note(HARP, t, 3.5, n, v)

    # ---- 5.65 the lantern (done Lantern): a gliss on Dm9, the celesta sings the theme's head; Act I's loop begins
    B1 = 60 / 66
    LOOP = [[(0, 4, 'Dm9')], [(0, 4, 'C')], [(0, 2, 'Bbmaj7'), (2, 2, 'F/A')], [(0, 2, 'Gm7'), (2, 1, 'Asus'), (3, 1, 'A')],
            [(0, 4, 'Dm')], [(0, 4, 'Bbmaj7')], [(0, 2, 'Gm9'), (2, 2, 'C')], [(0, 2, 'Asus'), (2, 2, 'A')]]
    loop = prog_chords(T_IGNITE, 66, [LOOP[i % 8] for i in range(11)])    # bars 1-11, to 45.65

    def bars_(i0, i1):
        return [x for x in loop if T_IGNITE + i0 * 4 * B1 - 0.01 <= x[0] < T_IGNITE + i1 * 4 * B1 - 0.01]
    gliss(s, T_IGNITE, ['D', 'F', 'A', 'C', 'E'], 'D3', 'D6', 50)
    s.note(GLK, T_IGNITE + 0.62, 1.5, 'D6', 36)
    mel(s, CEL, T_IGNITE + 0.02, 66, THEME[:7], 64, tr=12, legato=1.0)
    s.ramp(STR, 11, T_IGNITE, T_IGNITE + 4 * B1, 54, 84)
    c.pads(s, STR, loop, 48)
    pizz(s, loop, 54, 46)
    # the harp: eighths in bars 2-4, quarters under the cello (bars 5-8), eighths again (9-11)
    c.harp(s, HARP, bars_(1, 4), 40, step=B1 / 2, ring=2.0)
    c.harp(s, HARP, bars_(4, 8), 40, step=B1, ring=2.4)
    c.harp(s, HARP, bars_(8, 10), 40, step=B1 / 2, ring=2.0)
    c.harp(s, HARP, bars_(10, 11), 36, step=B1 / 2, ring=1.6)          # bar 11 softer: the loop is leaving
    # bars 3-4 (the code door, 11.7-15.3): the flute enters with long notes
    L = lambda i: T_IGNITE + i * 4 * B1   # noqa: E731
    s.cc(FLT, 11, 78, 0)
    mel(s, FLT, L(2), 66, [('D5', 2), ('C5', 2), ('Bb4', 2), ('A4', 2)], 60)
    # 15.33 done CodeDoor (on F/A): gliss on F major, the celesta rises A C F
    flourish(s, T_CODE_DONE, ['F', 'A', 'C'], 'F3', 'F6', 50,
             [(0.48, 'A5', 0.3), (0.70, 'C6', 0.3), (0.92, 'F6', 1.1)], glk='C6')
    # bars 5-8 (the chasm, 19-29.5): the solo cello sings the theme's second half; the basses come in
    s.ramp(CLO, 11, L(4) - 0.5, L(4), 72, 86)
    s.ramp(CLO, 11, L(4), L(5), 86, 92); s.ramp(CLO, 11, L(6), L(8), 92, 80)
    cello = THEME[12:-1] + [('D4', 2), ('C#4', 2)]
    mel(s, CLO, L(4), 66, cello, 72, tr=-12, legato=1.0)
    c.basses(s, BAS, bars_(4, 11), 50)
    # 29.54 done Chasm, the plank placed (on C): gliss on C major, the celesta G C E
    flourish(s, T_PLANK, ['C', 'E', 'G'], 'C3', 'C6', 50,
             [(0.46, 'G5', 0.3), (0.68, 'C6', 0.3), (0.90, 'E6', 1.1)], glk='C6')
    # bars 9-10 (the walk to the barrier): the flute plays the bridge's first half over Dm9 | C
    mel(s, FLT, L(8), 66, BRIDGE[:6], 62)
    # 37.3 - 42.67 the barrier: a high violin tremolo shimmers (A E) and grows; it breaks with the spell
    program(s, VTR, 36.8, 44, 20)
    s.cc(VTR, 11, 25, 36.9); s.ramp(VTR, 11, T_BARRIER, T_BARRIER_DONE - 0.2, 25, 80)
    s.chord(VTR, T_BARRIER, T_BARRIER_DONE - T_BARRIER + 0.35, V('A4', 'E5'), 58, legato=1.0)
    s.ramp(VTR, 11, T_BARRIER_DONE, T_BARRIER_DONE + 0.3, 80, 0, per_beat=20)
    # 42.67 done Barrier (on Bbmaj7): gliss on Bbmaj7, the celesta plays the theme's D F A Bb A
    flourish(s, T_BARRIER_DONE, ['Bb', 'D', 'F', 'A'], 'Bb2', 'Bb5', 50,
             [(0.50, 'D5', 0.2), (0.67, 'F5', 0.2), (0.84, 'A5', 0.2), (1.01, 'Bb5', 0.2), (1.18, 'A5', 1.3)],
             glk='D6')
    # the loop thins out on the walk to the corridor (45.5 - 48)
    for ch in (STR, PIZ, BAS):
        s.ramp(ch, 11, 44.6, 47.2, {STR: 84, PIZ: 100, BAS: 92}[ch], 0)

    # ---- 45.65 - 62.4 the young dragon: celli tremolo, taiko heartbeat, the DRAGON motif in low brass and horns
    program(s, VTR, 44.0, 44, 40)
    s.cc(VTR, 11, 35, 44.1); s.ramp(VTR, 11, 44.8, T_DRAGON, 35, 85)
    s.chord(VTR, 44.8, 63.5 - 44.8, V('D2', 'A2'), 84, legato=1.0)
    c.troll(s, TMP, 46.4, T_DRAGON - 0.05, 'D2', 18, 52, step=0.12)
    s.chord(VTR, T_IDLE2, 63.5 - T_IDLE2, V('D3'), 74, legato=1.0)
    s.note(HARP, 46.3, 2.5, 'D2', 52); s.note(HARP, 47.1, 2.5, 'Eb2', 50)
    for ch, v in ((BAS, 92), (PIZ, 100)):
        s.cc(ch, 11, v, 47.9)
    BD = 60 / 92
    for ch, tr, v in ((TBN, 0, 78), (BAS, 0, 72), (HRN, 12, 62)):
        s.line(ch, T_DRAGON, [('D2', 2 * BD), ('Eb2', 2 * BD), ('A1', 3 * BD)], v, tr=tr, human=0.0)
    # the harp's music box above it: A D Eb D (eighths), resting while the dragon winds up
    quiet = [(T_WIND1 - 0.2, T_ANS1), (T_WIND2 - 0.2, T_ANS2 + 0.3)]
    t, i = T_DRAGON, 0
    while t < T_HIT2 - 0.1:
        if not any(a <= t < b for a, b in quiet):
            pat = ['A4', 'D5', 'Eb5', 'D5'] if t < T_IDLE2 else ['A4', 'D5', 'Eb5', 'F5', 'Eb5', 'D5']
            s.note(HARP, t, 1.0, pat[i % len(pat)], 40 + (6 if i % 4 == 0 else 0), human=0.006)
        t += BD / 2; i += 1
    for t, n, v in ((50.64, 'A5', 46), (T_IDLE2 + 0.05, 'D6', 46), (58.27, 'Eb6', 40)):
        s.note(CEL, t, 1.6, n, v, legato=1.0)
    s.cc(OOH, 11, 40, 50.5); s.ramp(OOH, 11, 50.64, 53.2, 40, 80)
    s.chord(OOH, 50.64, T_HIT1 - 0.1 - 50.64, V('A4', 'D5'), 54)
    s.note(OOH, T_WIND1, T_HIT1 - 0.1 - T_WIND1, 'Eb5', 46)
    s.ramp(VTR, 11, T_IDLE1, T_IDLE1 + 0.7, 85, 100)
    # taiko: a heartbeat every two beats while it arrives, every beat after the first hit
    t = T_DRAGON
    k = 0
    while t < T_WIND1 - 0.25:
        s.note(TAI, t, 1.2, 'G2', 62 if k % 2 == 0 else 52, human=0.004); t += 2 * BD; k += 1
    t = T_IDLE2
    k = 0
    while t < T_WIND2 - 0.25:
        s.note(TAI, t, 1.2, 'G2' if k % 2 == 0 else 'D3', 54 + 2 * k, human=0.004); t += BD; k += 1
    # the second statement: quicker (its second wind-up is quicker); the A is held under the duck to the hit
    for ch, tr, v in ((TBN, 0, 80), (BAS, 0, 76), (HRN, 12, 66)):
        s.line(ch, T_IDLE2, [('D2', 1.5 * BD), ('Eb2', 1.5 * BD), ('A1', T_HIT2 - 0.1 - (T_IDLE2 + 3 * BD))], v,
               tr=tr, human=0.0)
    # the wind-ups: the music steps back; the shield's answer brings it back; a hit when the fireball strikes it
    dch = [(VTR, 100), (HARP, 100), (OOH, 80), (BAS, 92), (TBN, 100), (HRN, 100)]
    duck(s, dch, T_WIND1, T_ANS1)
    duck(s, dch, T_WIND2, T_ANS2)
    s.note(TMP, T_HIT1, 1.4, 'D2', 62); s.note(TAI, T_HIT1, 0.9, 'G2', 66)
    s.note(TBN, T_HIT1, 0.7, 'D2', 72); s.note(BAS, T_HIT1, 0.8, 'D2', 80)
    s.chord(HRN, T_HIT1, 0.6, V('D3', 'A3'), 58)
    s.note(TMP, T_HIT2, 1.6, 'D2', 66); s.note(TAI, T_HIT2, 1.6, 'G2', 70)
    s.note(TBN, T_HIT2, 0.9, 'D2', 74); s.note(BAS, T_HIT2, 1.0, 'D2', 80)
    s.chord(HRN, T_HIT2, 0.8, V('D3', 'A3', 'D4'), 60)
    s.note(DR, T_HIT2, 3.5, 57, 56)
    # 62.41 it flees: the release (done CorridorDragon): F major, a gliss and the celesta, voices sigh
    s.ramp(VTR, 11, T_HIT2 + 0.1, 63.4, 100, 0, per_beat=10)
    s.cc(STR, 11, 40, T_FLEE - 0.05); s.ramp(STR, 11, T_FLEE, T_FLEE + 1.2, 40, 88)
    s.chord(STR, T_FLEE, T_HIDDEN - T_FLEE, CH['F'][1] + [P('C5')], 52)
    s.note(BAS, T_FLEE, T_HIDDEN - T_FLEE, 'F1', 56)
    s.cc(OOH, 11, 60, T_FLEE); s.ramp(OOH, 11, T_FLEE + 0.2, T_FLEE + 1.2, 60, 84); s.ramp(OOH, 11, 64.0, 65.2, 84, 50)
    s.chord(OOH, T_FLEE + 0.2, 65.2 - T_FLEE - 0.2, V('F4', 'A4', 'C5'), 52)
    flourish(s, T_FLEE, ['F', 'A', 'C'], 'C3', 'C6', 48,
             [(0.48, 'F5', 0.3), (0.70, 'C6', 0.3), (0.92, 'A5', 1.3)], glk='F6')

    # ---- 64.9 - 71.5 the walk to the sanctum: Bbmaj7 | Gm7 Asus, the flute finishes the bridge
    BT = (T_CRYSTAL - T_HIDDEN) / 8
    walk = [(T_HIDDEN, 4 * BT, 'Bbmaj7'), (T_HIDDEN + 4 * BT, 2 * BT, 'Gm7'), (T_HIDDEN + 6 * BT, 2 * BT, 'Asus')]
    c.pads(s, STR, walk, 48)
    s.ramp(STR, 11, 70.6, T_CRYSTAL, 88, 50)
    c.harp(s, HARP, walk, 42, step=BT / 2, ring=2.0)
    pizz(s, walk, 50, 44)
    c.basses(s, BAS, walk, 48)
    mel(s, FLT, T_HIDDEN, 60 / BT, BRIDGE[6:], 66)
    program(s, VTR, 64.6, 49, 20)            # the violins, slow, for the crystal and the climb

    # ---- 71.47 - 76.84 the crystal: strings and voices climb on A (Asus7), the harp speeds up, a roll and a swell
    s.ramp(STR, 11, T_CRYSTAL, T_RESTORE - 0.05, 50, 106, per_beat=10)
    s.chord(STR, T_CRYSTAL, T_RESTORE - T_CRYSTAL, CH['Asus7'][1] + V('E4', 'A4'), 64)
    s.cc(VTR, 11, 20, 72.3); s.ramp(VTR, 11, 72.4, T_RESTORE - 0.05, 20, 100, per_beat=10)
    s.chord(VTR, 72.4, T_RESTORE - 72.4, V('A4', 'D5', 'E5'), 60)
    s.cc(OOH, 11, 25, 72.4); s.ramp(OOH, 11, 72.5, T_RESTORE - 0.05, 25, 100, per_beat=10)
    s.chord(OOH, 72.5, T_RESTORE - 72.5, V('A3', 'D4', 'E4', 'A4'), 62)
    s.note(BAS, T_CRYSTAL, T_RESTORE - T_CRYSTAL, 'A1', 64)
    seq = V('A2', 'D3', 'E3', 'A3', 'D4', 'E4', 'A4', 'D5', 'E5', 'A5')
    t, step, i = T_CRYSTAL + 0.5, 0.42, 0
    while t < T_RESTORE - 0.1:
        s.note(HARP, t, 1.6, seq[i % len(seq)], 46 + int(14 * (t - T_CRYSTAL) / (T_RESTORE - T_CRYSTAL)))
        t += step; step = max(0.11, step * 0.93); i += 1
    c.troll(s, TMP, T_RESTORE - 1.4, T_RESTORE - 0.05, 'A1', 22, 56, step=0.1)
    c.rcy(s, RCY, T_RESTORE, 72)

    # ---- 76.84 Restoration: the crystal fills with light: the theme's head in the B arrangement (84 bpm),
    #      Dm9 | Bbmaj7 | A, celesta and flute on the tune, the harp sweeps, voices and violins glow
    BC = 60 / 84
    light = [(T_RESTORE, 2 * BC, 'Dm9'), (T_RESTORE + 2 * BC, 2 * BC, 'Bbmaj7'),
             (T_RESTORE + 4 * BC, T_VISION - T_RESTORE - 4 * BC, 'A')]
    s.cc(STR, 11, 100, T_RESTORE); s.cc(OOH, 11, 95, T_RESTORE); s.cc(VTR, 11, 90, T_RESTORE)
    s.note(TMP, T_RESTORE, 1.5, 'D2', 54); s.note(DR, T_RESTORE, 3.5, 57, 50)
    s.note(GLK, T_RESTORE + 0.05, 2.0, 'D6', 42)
    for j, p in enumerate(V('D3', 'F3', 'A3', 'D4', 'E4', 'F4', 'A4', 'D5', 'E5', 'F5', 'A5')):
        s.note(HARP, T_RESTORE + j * 0.07, 3, p, 52)
    c.harp(s, HARP, [(T_RESTORE + 0.8, 2 * BC - 0.8, 'Dm9')] + light[1:], 50, step=BC / 4, ring=1.6)
    mel(s, CEL, T_RESTORE, 84, THEME[:6], 72, tr=12, legato=1.0)
    s.cc(FLT, 11, 100, T_RESTORE - 0.1)
    mel(s, FLT, T_RESTORE, 84, THEME[:5], 70, tr=12)
    s.note(FLT, T_RESTORE + 5.5 * BC, 82.7 - T_RESTORE - 5.5 * BC, 'D5', 68, legato=1.0)  # the D held into the vision
    s.ramp(FLT, 11, T_VISION, 82.7, 100, 35)
    c.pads(s, STR, light, 58)
    for t, d, name in light:
        s.chord(OOH, t, d, [p + 12 for p in CH[name][1]], 56)
        s.note(PIZ, t, 0.6, CH[name][0], 56); s.note(BAS, t, d, CH[name][0], 60)
    for (t, d, name), top in zip(light, (V('D5', 'F5', 'A5'), V('D5', 'F5', 'A5'), V('C#5', 'E5', 'A5'))):
        s.chord(VTR, t, d, top, 54)

    # ---- 80.87 the vision ("its heart lies above, in the dragon's cave"): voices hold Dm -> Ebmaj7 -> Asus,
    #      the DRAGON motif creeps underneath in the basses, trombone and low harp; it stays open into Act II
    BV = 1.333
    vis = [(T_VISION, BV, 'Dm', V('D4', 'F4', 'A4', 'D5')), (T_VISION + BV, BV, 'Ebmaj7', V('Eb4', 'G4', 'Bb4', 'D5')),
           (T_VISION + 2 * BV, 86.4 - T_VISION - 2 * BV, 'Asus', V('E4', 'A4', 'D5'))]
    s.ramp(VTR, 11, T_VISION, 82.0, 90, 0)
    s.ramp(STR, 11, T_VISION, T_VISION + 0.6, 100, 72)
    for t, d, name, voices in vis:
        s.chord(OOH, t, d, voices, 62)
        s.chord(STR, t, d, [P(CH[name][0]) + 12, P(CH[name][0]) + 19], 46)
    s.ramp(OOH, 11, 84.9, 86.6, 95, 0); s.ramp(STR, 11, 84.6, 86.4, 72, 0)
    for ch, v in ((BAS, 60), (TBN, 54)):
        s.line(ch, T_VISION, [('D2', BV), ('Eb2', BV), ('A1', 86.2 - T_VISION - 2 * BV)], v, human=0.0)
    for k, n in enumerate(('D2', 'Eb2', 'A1')):
        s.note(HARP, T_VISION + k * BV, 3.0, n, 56)
    s.ramp(BAS, 11, 85.0, 86.4, 92, 40); s.ramp(TBN, 11, 85.0, 86.4, 100, 40)

    # ---- 85.87 - 100.93 Act II, the climb: 6 bars at 95.6 bpm, the bass rises a whole octave (D E F G A Bb C -> D),
    #      pizzicato and harp ostinato from the start, strings, the flute (bars 3-6), cello, violins, voices build
    BAR = (T_GATE - T_ACT2) / 6
    BK = BAR / 4
    climb = prog_chords(T_ACT2, 60 / BK, [[(0, 4, 'Dm')], [(0, 4, 'C/E')], [(0, 4, 'F')], [(0, 4, 'Gm7')],
                                         [(0, 4, 'A')], [(0, 2, 'Bb'), (2, 2, 'C')]])
    s.cc(BAS, 11, 92, 87.0); s.cc(TBN, 11, 100, 87.0)
    piz = {'Dm': V('D2', 'A2', 'D3', 'A2'), 'C/E': V('E2', 'G2', 'C3', 'G2'), 'F': V('F2', 'C3', 'F3', 'C3'),
           'Gm7': V('G2', 'D3', 'G3', 'D3'), 'A': V('A2', 'E3', 'A3', 'E3'), 'Bb': V('Bb2', 'F3'), 'C': V('C3', 'G3')}
    roots = {'Dm': ('D3', 3), 'C/E': ('C3', 4), 'F': ('F3', 4), 'Gm7': ('G3', 3), 'A': ('A2', 4), 'Bb': ('Bb2', 4),
             'C': ('C3', 4)}
    for n, (t, d, name) in enumerate(climb):
        prog_v = (t - T_ACT2) / (T_GATE - T_ACT2)          # 0 -> 1 over the climb
        for q, p in enumerate(piz[name]):
            s.note(PIZ, t + q * BK, 0.5, p, 58 + int(14 * prog_v) + (6 if q == 0 else 0))
        r, third = P(roots[name][0]), roots[name][1]
        pat = [r, r + 7, r + 12, r + 12 + third, r + 19, r + 24, r + 19, r + 12 + third]
        for k in range(int(round(d / (BK / 2)))):
            s.note(HARP, t + k * BK / 2, 1.2, pat[k % 8], 42 + int(12 * prog_v) + (6 if k % 4 == 0 else 0), human=0.006)
    s.cc(STR, 11, 60, T_ACT2 + BAR - 0.1); s.ramp(STR, 11, T_ACT2 + BAR, T_GATE - 0.1, 60, 90, per_beat=6)
    c.pads(s, STR, climb[1:], 50)
    s.cc(FLT, 11, 88, T_ACT2); s.ramp(FLT, 11, T_ACT2 + 2 * BAR, T_GATE, 86, 98, per_beat=6)
    fl = [('A4', 1), ('C5', 1), ('F5', 2), ('Bb4', 1), ('D5', 1), ('G5', 1.5), ('F5', .5),
          ('C#5', 1), ('E5', 1), ('A5', 2), ('Bb5', 1), ('A5', 1), ('G5', 1), ('E5', 1), ('D5', 2)]
    mel(s, FLT, T_ACT2 + 2 * BAR, 60 / BK, fl, 64)
    s.cc(CLO, 11, 80, T_ACT2 + 3 * BAR - 0.1); s.ramp(CLO, 11, T_ACT2 + 3 * BAR, T_GATE, 80, 94, per_beat=6)
    mel(s, CLO, T_ACT2 + 3 * BAR, 60 / BK, [('G3', 4), ('A3', 4), ('Bb3', 2), ('C4', 2), ('D4', 2)], 72, legato=1.0)
    s.ramp(CLO, 11, T_GATE + 0.2, T_GATE + 1.4, 94, 40)
    s.cc(VTR, 11, 30, T_ACT2 + 3 * BAR - 0.1); s.ramp(VTR, 11, T_ACT2 + 3 * BAR, T_GATE, 30, 84, per_beat=6)
    for (t, d, name), top in zip(climb[3:], (V('D5', 'F5'), V('C#5', 'E5'), V('D5', 'F5'), V('E5', 'G5'))):
        s.chord(VTR, t, d, top, 50)
    s.ramp(VTR, 11, T_GATE, T_GATE + 0.9, 84, 0)
    s.cc(OOH, 11, 40, T_ACT2 + 4 * BAR - 0.1); s.ramp(OOH, 11, T_ACT2 + 4 * BAR, T_GATE, 40, 74, per_beat=6)
    for t, d, name in climb[4:]:
        s.chord(OOH, t, d, [p + 12 for p in CH[name][1]], 50)
    s.ramp(OOH, 11, T_GATE, T_GATE + 0.8, 74, 0)
    c.basses(s, BAS, climb[3:], 56)
    s.note(TMP, T_ACT2 + 3 * BAR, 1.2, 'D2', 50)
    s.note(TMP, T_ACT2 + 4 * BAR, 1.2, 'A1', 58); s.note(TMP, T_ACT2 + 4 * BAR + 2 * BK, 1.0, 'A1', 48)
    c.troll(s, TMP, T_GATE - 1.25, T_GATE - 0.05, 'D2', 22, 52, step=0.1)
    c.rcy(s, RCY, T_GATE, 60)

    # ---- 100.93 - 110.96 the gate key: lighter and curious: violin pizzicato on tiptoe, the celesta asks questions,
    #      the harp anchors the bass; Dm9 | Bbmaj7 | Gm6 (the key floats) | Asus A (it is carried to the lock)
    BG = (T_KEY - T_GATE) / 16
    gate = [(T_GATE, 4 * BG, 'Dm9'), (T_GATE + 4 * BG, 4 * BG, 'Bbmaj7'), (T_GATE + 8 * BG, 4 * BG, 'Gm6'),
            (T_GATE + 12 * BG, 3 * BG, 'Asus'), (T_GATE + 15 * BG, BG, 'A')]
    for j, p in enumerate(V('D3', 'A3', 'D4', 'F4', 'A4')):
        s.note(HARP, T_GATE + j * 0.03, 2.5, p, 54)
    program(s, PIZ, T_GATE - 0.02, 45, 20)
    tip = {'Dm9': ('D4', 3), 'Bbmaj7': ('Bb3', 4), 'Gm6': ('G3', 3), 'Asus': ('A3', 5), 'A': ('A3', 4)}
    for t, d, name in gate:
        r, third = P(tip[name][0]), tip[name][1]
        for off, p, v in ((0, r, 58), (1, r + 7, 50), (1.5, r + 12, 54), (2.5, r + 7, 50), (3, r + third, 52)):
            if off * BG < d - 0.01:
                s.note(PIZ, t + off * BG, 0.3, p, v, human=0.004)
        s.note(HARP, t, 2.0, P(CH[name][0]) + 12, 46)
    curious = [(None, 1), ('D5', .5), ('A5', .5), ('G5', .25), ('F5', .25), ('E5', .5), (None, 1),
               (None, 1), ('D5', .5), ('F5', .5), ('A5', .5), ('Bb5', .5), ('A5', 1),
               (None, .5), ('G5', .5), ('Bb5', .5), ('D6', .5), ('E6', 1.5), (None, .5),
               ('E5', .5), ('D5', .5), ('E5', .5), ('A5', .5), ('D6', 1), ('C#6', 1)]
    mel(s, CEL, T_GATE, 60 / BG, curious, 60, legato=0.9)
    for j, p in enumerate(V('G4', 'Bb4', 'D5', 'E5', 'G5', 'Bb5')):          # 106.27 the key floats up
        s.note(HARP, T_LEV2 + 0.1 + j * 0.06, 1.6, p, 40)
    s.cc(STR, 11, 60, T_GATE + 8 * BG - 0.1); s.ramp(STR, 11, T_GATE + 8 * BG, T_KEY, 60, 78, per_beat=6)
    c.pads(s, STR, gate[2:], 44)
    # 110.96 done GateKey, the gate opens: D major for a moment (the C# resolves), a gliss, then silence by ~112.8
    s.chord(STR, T_KEY, 1.8, V('D3', 'A3', 'D4', 'F#4'), 46)
    s.ramp(STR, 11, T_KEY + 0.4, 112.8, 78, 0, per_beat=10)
    s.cc(OOH, 11, 70, T_KEY - 0.05); s.ramp(OOH, 11, T_KEY + 0.3, 112.8, 70, 0, per_beat=10)
    s.chord(OOH, T_KEY, 1.8, V('D4', 'F#4', 'A4'), 44)
    s.note(CEL, T_KEY, 0.6, 'D6', 62, legato=1.0)
    flourish(s, T_KEY, ['D', 'F#', 'A'], 'D3', 'D6', 50, [(0.60, 'A5', 0.3), (0.82, 'F#6', 1.2)], glk='A6')
    s.ramp(HARP, 11, 112.0, 112.9, 100, 0, per_beat=10)
    return s


if __name__ == '__main__':
    out = sys.argv[1] if len(sys.argv) > 1 else '.'
    os.makedirs(f'{out}/stems', exist_ok=True)
    song = build()
    name = 'A12-acts-1-2'
    secs = song.write(f'{out}/{name}.mid', tail_beats=1)
    song.write(f'{out}/stems/{name}.bell.mid', tail_beats=1, channels=BELL)
    song.write(f'{out}/stems/{name}.rest.mid', tail_beats=1, channels=set(range(16)) - BELL)
    print(f'{name}.mid {secs:.1f} s (fight cue from {T_FIGHT} s)')
