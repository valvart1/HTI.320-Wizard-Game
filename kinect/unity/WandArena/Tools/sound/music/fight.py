"""The dragon fight and the dawn, as the adaptive music would play them for the final fight video
(scratchpad/build/b2-video/fight-final.mp4, its events file gives the times). Time is in SECONDS (Song at 60 bpm),
each section keeps its own musical tempo. B's palette (harp, voices, celli, flute) is the base; A's orchestra
(horns, low brass, choir, timpani) arrives with the dragon.
Run: python3 -I fight.py <outdir>
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))   # compose.py lives beside this file
import compose as c  # noqa: E402
from compose import P, V, CH

CH.update({
    'Eb': ('Eb2', V('Eb3', 'Bb3', 'Eb4', 'G4')),
    'A/C#': ('C#2', V('A2', 'E3', 'A3', 'C#4')),
    'G': ('G1', V('G2', 'D3', 'G3', 'B3')),
    'Asus7': ('A1', V('A2', 'D3', 'G3', 'A3')),
})
# the times of the fight video (seconds)
T_ARRIVE, T_LAND, T_FIRE_WIND, T_FIRE_ANS = 6.3, 10.4, 13.16, 15.9
T_ARMOUR, T_DIVE, T_DIVE_WIND, T_DIVE_ANS = 16.9, 29.3, 38.3, 41.15
T_CRASH, T_PINNED, T_SLAM, T_DYING = 42.9, 44.5, 54.0, 55.3
T_CRYSTAL, T_RESTORE, T_DAWN, T_VICTORY, T_END = 68.93, 74.27, 77.28, 83.28, 89.3

HARP, CEL, BAS, OOH, HRN, TBN, TUB, VTR, TMP, DR, BRS, TAI, CBD, CHO, VLN, RCY = range(16)
DRAGON = [('D2', 2), ('Eb2', 2), ('A1', 4)]          # the dragon motif (beats)
THEME_MAJ = [('D4', 2), ('A4', 1), ('G4', .5), ('F#4', .5), ('E4', 1.5), ('D4', .5), ('C#4', 2)]


def bars(t0, bpm, n):
    return [t0 + i * 4 * 60 / bpm for i in range(n)]


def groove_chords(t0, bpm, n):
    """Dm | Eb | Dm | A7, repeated: the dragon's Phrygian loop. [(sec, dur, chord)]"""
    names = ['Dm', 'Eb', 'Dm', 'A7']
    bl = 4 * 60 / bpm
    return [(t0 + i * bl, bl, names[i % 4]) for i in range(n)]


def ostinato(s, ch, chords, bpm, vel):
    """The harp's eighths: root, fifth, octave, ninth, tenth, ninth, octave, fifth."""
    e = 30 / bpm
    for t, d, name in chords:
        r = P(CH[name][0]) + 12
        third = 3 if name in ('Dm',) else 4
        pat = [r, r + 7, r + 12, r + 14, r + 12 + third, r + 14, r + 12, r + 7]
        for i in range(int(round(d / e))):
            s.note(ch, t + i * e, 1.1, pat[i % 8], vel + (6 if i % 4 == 0 else 0), human=0.008)


def pulse(s, ch, chords, bpm, vel):
    e = 30 / bpm
    for t, d, name in chords:
        r = P(CH[name][0]) + 12
        for i in range(int(round(d / e))):
            s.note(ch, t + i * e, e * 0.8, r if i % 8 != 7 else r + 7, vel + (10 if i % 4 == 0 else 0), human=0.005, legato=1.0)


def taiko(s, chords, bpm, vel, full=False):
    b = 60 / bpm
    lo, hi = P('G2'), P('D3')
    for t, d, name in chords:
        hits = [(0, lo, 1), (2, lo, .82), (3.5, hi, .6)] if not full else \
               [(0, lo, 1), (1, hi, .6), (1.5, hi, .7), (2, lo, .92), (3, hi, .7), (3.5, hi, .75), (3.75, hi, .8)]
        for off, k, f in hits:
            s.note(TAI, t + off * b, 1.2, k, vel * f, human=0.004)
        if full:
            s.note(CBD, t, 1.5, 'C3', vel * 0.85); s.note(CBD, t + 2 * b, 1.5, 'C3', vel * 0.75)


def duck(s, chans, t0, t1, depth=32, base=100):
    for ch in chans:
        s.ramp(ch, 11, t0 - 0.15, t0 + 0.25, base, base - depth, per_beat=20)
        s.ramp(ch, 11, t1, t1 + 0.6, base - depth, base, per_beat=20)


def hit(s, t, chord, vel, cym=57):
    bass, mid = CH[chord]
    for ch, tr in ((BRS, 0), (HRN, 0), (CHO, 12), (VLN, 12)):
        s.chord(ch, t, 2.2, [p + tr for p in mid], vel)
    s.note(TUB, t, 2.5, bass, vel); s.note(TBN, t, 2.5, P(bass) + 12, vel - 4); s.note(BAS, t, 3, bass, vel)
    r = P(bass) if P(bass) <= P('F2') else P(bass) - 12
    s.note(TMP, t, 1.5, r, vel); s.note(CBD, t, 3, 'C3', vel); s.note(DR, t, 4, cym, vel - 6)


def build():
    s = c.Song(60, 44)
    for ch, prog, vol, pan, rev, bank in (
            (HARP, 46, 98, 80, 85, 0), (CEL, 48, 100, 50, 60, 40), (BAS, 49, 104, 58, 60, 50), (OOH, 53, 84, 64, 105, 0),
            (HRN, 60, 98, 52, 90, 0), (TBN, 57, 100, 60, 80, 0), (TUB, 58, 96, 62, 70, 0), (VTR, 44, 90, 74, 90, 20),
            (TMP, 47, 112, 64, 75, 0), (DR, 48, 96, 64, 90, 0), (BRS, 61, 92, 66, 85, 0), (TAI, 116, 104, 64, 70, 0),
            (CBD, 116, 108, 64, 80, 8), (CHO, 52, 94, 64, 100, 0), (VLN, 49, 98, 78, 90, 20), (RCY, 119, 92, 64, 70, 0)):
        s.setup(ch, prog, vol, pan, rev, bank=bank)
    # 0 - 6.3: the walk into the yard: only the wind (the game's). A low tremolo starts under it.
    s.ramp(VTR, 11, 3.5, T_LAND, 20, 100, per_beat=10)
    s.chord(VTR, 3.5, T_LAND - 3.5, V('D3', 'A3'), 70)
    # 6.3 - 10.4: the arrival: the dragon motif in the low brass and basses, a swell into the landing
    for ch, tr, v in ((TBN, 0, 88), (TUB, 0, 84), (BAS, 0, 80), (HRN, 12, 70)):
        s.line(ch, T_ARRIVE + 0.1, [(n, d * 0.5) for n, d in DRAGON], v, tr=tr, human=0.0)
    c.troll(s, TMP, 8.6, T_LAND - 0.05, 'D2', 30, 100, step=0.1)
    c.rcy(s, RCY, T_LAND, 104)
    hit(s, T_LAND, 'Dm', 112)
    s.chord(CHO, T_LAND, 2.2, V('Eb5'), 90)                       # the clash on top: the dragon is here
    # 10.4 - 42.9: the fight groove, 100 bpm, Dm | Eb | Dm | A7; layers by phase on bar lines
    BPM = 100
    g = groove_chords(T_LAND, BPM, 14)                              # 14 bars = 33.6 s, to 44.0 (the crash cuts it)
    g = [x for x in g if x[0] < T_CRASH - 0.05]
    g[-1] = (g[-1][0], T_CRASH - g[-1][0], g[-1][2])
    ostinato(s, HARP, g, BPM, 66)
    pulse(s, CEL, g, BPM, 70)
    taiko(s, [x for x in g if x[0] < 29.6], BPM, 92)
    for t, d, name in g:
        s.note(BAS, t, d, CH[name][0], 74)
        s.chord(OOH, t, d, [p + 12 for p in CH[name][1][1:]], 58)
    # Fire (from the landing): horns hold the chords, the trombones answer with the dragon motif every 4 bars
    fire = [x for x in g if x[0] < 17.6]
    for t, d, name in fire:
        s.chord(HRN, t, d, CH[name][1][1:], 66)
    for t in bars(T_LAND, BPM, 14)[::4]:
        if t < T_CRASH - 2.4:
            s.line(TBN, t, [(n, d * 0.6) for n, d in DRAGON], 86, human=0.0)
    # Armour (from the bar after 16.9 = 17.6): violins tremolo high, timpani on 1 and 3
    arm = [x for x in g if x[0] >= 17.6]
    for t, d, name in arm:
        s.chord(VTR, t, d, [p + 24 for p in CH[name][1][1:]], 72)
        r = P(CH[name][0]); r = r if r <= P('F2') else r - 12
        s.note(TMP, t, 0.8, r, 96); s.note(TMP, t + 1.2, 0.8, r, 80)
        s.chord(HRN, t, d, CH[name][1][1:], 70)
    # Dive (from the bar after 29.3 = 29.6): full drums, brass stabs, the choir
    dive = [x for x in g if x[0] >= 29.6]
    taiko(s, dive, BPM, 100, full=True)
    for t, d, name in dive:
        s.chord(BRS, t, 0.5, CH[name][1], 92); s.chord(BRS, t + 1.5, 0.4, CH[name][1], 84)
        s.chord(CHO, t, d, [p + 12 for p in CH[name][1]], 84)
    s.note(DR, 29.6, 3, 59, 90)
    # the attacks: the music steps back so the breath and the dive read
    gch = (HARP, CEL, OOH, HRN, TBN, VTR, BRS, TAI, CBD, CHO, BAS)
    duck(s, gch, T_FIRE_WIND, T_FIRE_ANS)
    duck(s, gch, T_DIVE_WIND, T_DIVE_ANS)
    # 42.9: the crash: a hit on Bb (it falls), a rumble while it lies pinned
    c.rcy(s, RCY, T_CRASH, 100)
    hit(s, T_CRASH, 'Bb', 116, cym=59)
    s.chord(VTR, T_CRASH, T_PINNED - T_CRASH + 0.4, V('D2', 'A2', 'D3'), 76)
    c.troll(s, TMP, T_CRASH + 0.4, T_PINNED, 'D2', 90, 50, step=0.1)
    # 44.5 - 54.0: the portcullis: the choir and horns sing the main theme, strings above, building to the slam
    BP = 100
    pc = c.flat(c.THEME_CH[:4], 0)                                  # Dm C Bb A, in beats from 0
    b = 60 / BP
    pch = [(T_PINNED + bt * b, d * b, n) for bt, d, n in pc]
    for ch, tr, v in ((CHO, 0, 96), (HRN, 0, 92), (VLN, 12, 90)):
        s.line(ch, T_PINNED, [(n, d * b) for n, d in c.THEME[:12]], v, tr=tr, human=0.0)
    ostinato(s, HARP, pch, BP, 70)
    for t, d, name in pch:
        s.chord(BRS, t, d, CH[name][1], 74)
        s.note(BAS, t, d, CH[name][0], 88); s.note(TUB, t, d, CH[name][0], 80)
        r = P(CH[name][0]); r = r if r <= P('F2') else r - 12
        s.note(TMP, t, 0.8, r, 100)
        s.note(TAI, t, 1.2, 'G2', 96); s.note(TAI, t + 2 * b, 1.2, 'G2', 84)
    s.ramp(VLN, 11, T_PINNED, T_SLAM, 90, 124, per_beat=10); s.ramp(CHO, 11, T_PINNED, T_SLAM, 96, 124, per_beat=10)
    c.troll(s, TMP, T_SLAM - 1.3, T_SLAM - 0.05, 'A1', 50, 112, step=0.1)
    c.rcy(s, RCY, T_SLAM, 110)
    # 54.0: the slam (the kill): the biggest hit, on D minor; it rings, then everything stops as it dies
    hit(s, T_SLAM, 'Dm', 124)
    s.note(DR, T_SLAM, 5, 59, 110)
    # 55.3 - 64: the lament: a solo cello plays the theme's opening, slowly, over a low string pedal
    s.put(T_DYING + 0.2, -1, [0xC0 | CEL, 42]); s.put(T_DYING + 0.2, -2, [0xB0 | CEL, 0, 0])
    s.cc(CEL, 11, 100, T_DYING + 0.2); s.cc(CEL, 91, 95, T_DYING + 0.2); s.cc(CEL, 7, 96, T_DYING + 0.2)
    lb = 60 / 58
    s.line(CEL, 56.2, [(n, d * lb) for n, d in c.THEME[:7]] + [('D3', 4.5)], 84, tr=-12, human=0.0, legato=1.0)
    s.put(T_DYING + 0.2, -1, [0xC0 | VTR, 49]); s.put(T_DYING + 0.2, -2, [0xB0 | VTR, 0, 0])   # strings slow
    s.ramp(VTR, 11, 56.0, 58.0, 40, 78, per_beat=10); s.ramp(VTR, 11, 63.0, 67.0, 78, 0, per_beat=10)
    s.chord(VTR, 56.0, 4.2, V('D2', 'A2', 'F3'), 58); s.chord(VTR, 60.2, 2.2, V('C2', 'G2', 'E3'), 54)
    s.chord(VTR, 62.4, 4.6, V('D2', 'A2', 'D3'), 54)
    # 64 - 68.9: the cave: near silence; a few high harp notes and a low flute
    s.put(63.5, -1, [0xC0 | BRS, 73]); s.put(63.5, -2, [0xB0 | BRS, 0, 0]); s.cc(BRS, 91, 100, 63.5); s.cc(BRS, 7, 80, 63.5)
    for t, n in ((64.4, 'A5'), (65.9, 'D6'), (67.4, 'F5')):
        s.note(HARP, t, 3, n, 44)
    s.line(BRS, 65.2, [('D4', 1.5), ('E4', 0.8), ('F4', 2.2)], 52, human=0.0)
    # 68.9 - 74.3: the final crystal: strings and voices climb on A (the dominant), the harp speeds up
    s.ramp(VTR, 11, T_CRYSTAL, T_RESTORE, 30, 118, per_beat=10)
    s.chord(VTR, T_CRYSTAL, T_RESTORE - T_CRYSTAL, CH['Asus7'][1] + [P('E4'), P('A4')], 70)
    s.ramp(OOH, 11, T_CRYSTAL, T_RESTORE, 30, 110, per_beat=10)
    s.chord(OOH, T_CRYSTAL + 1.0, T_RESTORE - T_CRYSTAL - 1.0, V('A3', 'D4', 'E4', 'A4'), 70)
    s.note(BAS, T_CRYSTAL, T_RESTORE - T_CRYSTAL, 'A1', 70)
    tones = V('A2', 'D3', 'E3', 'A3', 'D4', 'E4', 'A4', 'D5', 'E5', 'A5')
    t, step = T_CRYSTAL + 0.5, 0.42
    i = 0
    while t < T_RESTORE - 0.1:
        s.note(HARP, t, 1.6, tones[i % len(tones)], 50 + int(20 * (t - T_CRYSTAL) / (T_RESTORE - T_CRYSTAL)))
        t += step; step = max(0.11, step * 0.93); i += 1
    c.troll(s, TMP, T_RESTORE - 1.4, T_RESTORE - 0.05, 'A1', 30, 96, step=0.1)
    c.rcy(s, RCY, T_RESTORE, 96)
    # 74.3: the light: D major, everyone, the harp sweeps up
    dm = CH['D']
    s.cc(CHO, 11, 112, T_RESTORE); s.cc(VLN, 11, 110, T_RESTORE); s.cc(HRN, 11, 110, T_RESTORE)
    for ch, notes, v in ((CHO, [p + 12 for p in dm[1]], 96), (VLN, [p + 12 for p in dm[1]] + [P('A5')], 92),
                         (HRN, dm[1][1:], 86), (OOH, [p + 12 for p in dm[1]], 76)):
        s.chord(ch, T_RESTORE, T_DAWN - T_RESTORE + 0.3, notes, v)
    s.ramp(VTR, 11, T_RESTORE, T_DAWN, 118, 90, per_beat=10); s.chord(VTR, T_RESTORE, T_DAWN - T_RESTORE + 0.3, dm[1], 76)
    s.note(BAS, T_RESTORE, T_DAWN - T_RESTORE + 0.3, 'D2', 84); s.note(TMP, T_RESTORE, 1.5, 'D2', 100)
    s.note(DR, T_RESTORE, 4, 57, 86)
    for j, p in enumerate(V('D3', 'F#3', 'A3', 'D4', 'F#4', 'A4', 'D5', 'F#5', 'A5', 'D6', 'F#6')):
        s.note(HARP, T_RESTORE + j * 0.07, 3, p, 70)
    # 77.3 - 84: the dawn: the theme in D major on the horn, violins an octave up, the strings and choir under it
    db = 60 / 72
    for ch, tr, v in ((HRN, 0, 96), (VLN, 12, 84)):
        s.line(ch, T_DAWN, [(n, d * db) for n, d in THEME_MAJ] + [('D4', 3.2)], v, tr=tr, human=0.0)
    for t, d, name in ((T_DAWN, 4 * db, 'D'), (T_DAWN + 4 * db, 4 * db, 'A/C#')):
        s.chord(VTR, t, d, CH[name][1], 70); s.note(BAS, t, d, CH[name][0], 76)
        s.chord(CHO, t, d, [p + 12 for p in CH[name][1]], 78)
        c.harp(s, HARP, [(t, d, name)], 58, step=db / 2)
    end = T_DAWN + 8 * db
    # 84 - 89.3: the end screen: D major, quiet, the harp and a flute's last word
    s.chord(VTR, end, T_END - end, CH['D'][1], 62); s.ramp(VTR, 11, end, T_END, 90, 20, per_beat=10)
    s.chord(CHO, end, T_END - end, V('D4', 'F#4', 'A4', 'D5'), 66); s.ramp(CHO, 11, end, T_END, 100, 15, per_beat=10)
    s.note(BAS, end, T_END - end, 'D2', 66)
    c.harp(s, HARP, [(end, T_END - end, 'D')], 50, step=db / 2)
    s.line(BRS, end + 0.6, [('A5', 1.2), ('F#5', 1.2), ('D5', 2.8)], 56, human=0.0)
    s.note(TMP, end, 1.5, 'D2', 60)
    return s


if __name__ == '__main__':
    out = sys.argv[1] if len(sys.argv) > 1 else '.'
    secs = build().write(f'{out}/F-dragon-fight.mid', tail_beats=1)
    print(f'F-dragon-fight.mid {secs:.1f} s')
