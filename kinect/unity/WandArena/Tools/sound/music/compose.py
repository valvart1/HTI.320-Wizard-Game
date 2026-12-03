"""Wizard Quest main theme: three style demos (A dark orchestral, B mystical, C epic), written as General MIDI.

No dependencies: a small format-0 MIDI writer. The same theme (D minor) in all three, so the styles can be compared.
Run: python3 -I compose.py <outdir>
"""
import random
import struct
import sys

TPB = 480
OFFS = {'C': 0, 'D': 2, 'E': 4, 'F': 5, 'G': 7, 'A': 9, 'B': 11}


def P(n):
    """'D4' -> 62, 'Bb3', 'C#5'. C4 = 60."""
    if isinstance(n, int):
        return n
    i, acc = 1, 0
    while n[i] in 'b#':
        acc += -1 if n[i] == 'b' else 1
        i += 1
    return 12 * (int(n[i:]) + 1) + OFFS[n[0]] + acc


def V(*names):
    return [P(x) for x in names]


# ---------------------------------------------------------------------------------------------------- material
# The theme: 8 bars of 4 beats. D A G F | E D C | D F A Bb | A | D C Bb A | G A F | Bb A G E | D
THEME = [('D4', 2), ('A4', 1), ('G4', .5), ('F4', .5), ('E4', 1.5), ('D4', .5), ('C4', 2),
         ('D4', 1), ('F4', 1), ('A4', 1), ('Bb4', 1), ('A4', 4),
         ('D5', 2), ('C5', 1), ('Bb4', .5), ('A4', .5), ('G4', 1.5), ('A4', .5), ('F4', 2),
         ('Bb4', 1), ('A4', 1), ('G4', 1), ('E4', 1), ('D4', 4)]
THEME_UP = THEME[:-5] + [('Bb4', 1), ('C5', 1), ('C#5', 1), ('E5', 1), ('D5', 4)]   # the climax's rising cadence
BRIDGE = [('C5', 1.5), ('A4', .5), ('F5', 2), ('E5', 1), ('D5', 1), ('C5', 2),
          ('D5', 1.5), ('C5', .5), ('Bb4', 1), ('A4', 1), ('G4', 2), ('A4', 2)]
THEME_CH = [[(0, 4, 'Dm')], [(0, 4, 'C')], [(0, 4, 'Bb')], [(0, 4, 'A')],
            [(0, 4, 'Dm')], [(0, 4, 'Gm7')], [(0, 2, 'Gm6'), (2, 2, 'A7')], [(0, 4, 'Dm')]]
BRIDGE_CH = [[(0, 4, 'F')], [(0, 4, 'C')], [(0, 2, 'Bb'), (2, 2, 'F/A')], [(0, 2, 'Gm7'), (2, 2, 'A')]]
CH = {  # bass, middle voicing
    'Dm': ('D2', V('D3', 'A3', 'D4', 'F4')), 'C': ('C2', V('C3', 'G3', 'C4', 'E4')),
    'Bb': ('Bb1', V('Bb2', 'F3', 'Bb3', 'D4')), 'A': ('A1', V('A2', 'E3', 'A3', 'C#4')),
    'Gm7': ('G1', V('G2', 'D3', 'F3', 'Bb3')), 'Gm6': ('G1', V('G2', 'D3', 'E3', 'Bb3')),
    'A7': ('A1', V('A2', 'E3', 'G3', 'C#4')), 'F': ('F1', V('F2', 'C3', 'F3', 'A3')),
    'F/A': ('A1', V('A2', 'C3', 'F3', 'A3')), 'D': ('D2', V('D3', 'A3', 'D4', 'F#4')),
    'Dm9': ('D2', V('D3', 'A3', 'E4', 'F4')), 'Asus': ('A1', V('A2', 'D3', 'E3', 'A3')),
}


for _name, _mel in (('THEME', THEME), ('THEME_UP', THEME_UP), ('BRIDGE', BRIDGE)):
    _t = 0
    for _n, _d in _mel:
        assert int(_t // 4) == int((_t + _d - 1e-9) // 4), (_name, _n, _t)   # no note crosses a bar line
        _t += _d
    assert _t % 4 == 0, (_name, _t)


def flat(prog, start):
    """[(beat, dur, chord)] from bar lists, starting at beat `start`."""
    out = []
    for bar, items in enumerate(prog):
        for off, dur, name in items:
            out.append((start + bar * 4 + off, dur, name))
    return out


# ---------------------------------------------------------------------------------------------------- writer
class Song:
    def __init__(self, bpm, seed):
        self.bpm, self.ev, self.rnd, self.end = bpm, [], random.Random(seed), 0

    def t(self, beat):
        return max(0, int(round(beat * TPB)))

    def put(self, beat, prio, data):
        self.ev.append((self.t(beat), prio, bytes(data)))
        self.end = max(self.end, beat)

    def setup(self, ch, prog, vol=100, pan=64, rev=70, cho=0, expr=100, bank=0):
        self.put(0, -2, [0xB0 | ch, 0, bank])
        self.put(0, -1, [0xC0 | ch, prog])
        for cc, v in ((7, vol), (10, pan), (91, rev), (93, cho), (11, expr)):
            self.put(0, 1, [0xB0 | ch, cc, v])

    def cc(self, ch, num, val, beat):
        self.put(beat, 1, [0xB0 | ch, num, max(0, min(127, int(val)))])

    def ramp(self, ch, num, b0, b1, v0, v1, per_beat=8):
        n = max(1, int((b1 - b0) * per_beat))
        for i in range(n + 1):
            self.cc(ch, num, v0 + (v1 - v0) * i / n, b0 + (b1 - b0) * i / n)

    def note(self, ch, beat, dur, pitch, vel, human=0.0, legato=0.96):
        if human:
            beat += self.rnd.uniform(-human, human)
            vel += self.rnd.randint(-5, 5)
        p, v = P(pitch), max(1, min(127, int(vel)))
        self.put(beat, 2, [0x90 | ch, p, v])
        self.put(beat + max(0.05, dur * legato), 0, [0x80 | ch, p, 0])

    def line(self, ch, start, notes, vel, tr=0, human=0.012, legato=0.97, accent=None):
        b = start
        for i, (n, d) in enumerate(notes):
            if n is not None:
                v = vel + (accent(i, b - start, d) if accent else (4 if d >= 2 else 0))
                self.note(ch, b, d, P(n) + tr, v, human, legato)
            b += d
        return b

    def chord(self, ch, beat, dur, pitches, vel, human=0.0, legato=0.98):
        for p in pitches:
            self.note(ch, beat, dur, p, vel, human, legato)

    def write(self, path, tail_beats=6, channels=None):
        if not getattr(self, '_tail', False):
            self.put(self.end + tail_beats, 1, [0xB0 | 15, 121, 0])  # a harmless event so the reverb tail renders
            self._tail = True
        evs = sorted(self.ev, key=lambda e: (e[0], e[1]))
        if channels is not None:   # a stem: only these channels (and the tail event)
            evs = [e for e in evs if (e[2][0] & 0x0F) in channels or e[2][:2] == bytes([0xB0 | 15, 121])]
        tempo = int(60_000_000 / self.bpm)
        body = bytearray(b'\x00\xFF\x51\x03' + tempo.to_bytes(3, 'big'))
        body += b'\x00\xFF\x58\x04\x04\x02\x18\x08'
        last = 0
        for tick, _, data in evs:
            body += vlq(tick - last) + data
            last = tick
        body += b'\x00\xFF\x2F\x00'
        with open(path, 'wb') as f:
            f.write(b'MThd' + struct.pack('>IHHH', 6, 0, 1, TPB))
            f.write(b'MTrk' + struct.pack('>I', len(body)) + body)
        return (self.end + tail_beats) * 60 / self.bpm


def vlq(n):
    out = [n & 0x7F]
    n >>= 7
    while n:
        out.append(0x80 | (n & 0x7F))
        n >>= 7
    return bytes(reversed(out))


# ---------------------------------------------------------------------------------------------------- helpers
def pads(s, ch, chords, vel, tr=0, top=False):
    for b, d, name in chords:
        bass, mid = CH[name]
        notes = [p + tr for p in mid] + ([mid[-1] + tr + 12] if top else [])
        s.chord(ch, b, d, notes, vel)


def basses(s, ch, chords, vel, tr=0):
    for b, d, name in chords:
        s.note(ch, b, d, P(CH[name][0]) + tr, vel)


def harp(s, ch, chords, vel, step=0.5, span=2, updown=True, ring=2.5):
    for b, d, name in chords:
        bass, mid = CH[name]
        tones = sorted(set([P(bass) + 12] + mid + [m + 12 for m in mid][:span + 1]))
        seq = tones + (tones[-2:0:-1] if updown else [])
        n = int(round(d / step))
        for i in range(n):
            s.note(ch, b + i * step, ring, seq[i % len(seq)], vel + (8 if i == 0 else 0) - (i % 2) * 4, human=0.006)


def roll(s, ch, b0, b1, pitch, v0, v1, step=1 / 8):
    n = int((b1 - b0) / step)
    for i in range(n):
        s.note(ch, b0 + i * step, step * 1.2, pitch, v0 + (v1 - v0) * i / n)


def troll(s, ch, b0, b1, pitch, v0, v1, step=1 / 6):
    """A timpani roll that breathes: alternating sticks, uneven strokes, a crescendo."""
    n = int((b1 - b0) / step)
    for i in range(n):
        v = v0 + (v1 - v0) * (i / n) ** 1.4 + (5 if i % 2 else -3)
        s.note(ch, b0 + i * step + s.rnd.uniform(-0.012, 0.012), step * 2.5, pitch, v)


RCY_RISE = 1.34   # seconds from the reverse cymbal's start to its peak (measured)


def rcy(s, ch, peak_beat, vel):
    lead = RCY_RISE * s.bpm / 60
    s.note(ch, peak_beat - lead, lead + 0.5 * s.bpm / 60, 'C4', vel, legato=1.0)


# ---------------------------------------------------------------------------------------------------- A: dark orchestral
def style_a():
    s = Song(76, 11)
    STR, BAS, CHO, HRN, BRS, TMP, HRP, OBO, TRM, DR, TPT, HRN2, OOH, TBN = 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13
    s.setup(STR, 49, 100, 64, 85); s.setup(BAS, 49, 104, 58, 60, bank=50); s.setup(CHO, 52, 92, 64, 105)
    s.setup(HRN, 60, 108, 52, 95); s.setup(BRS, 61, 88, 70, 85); s.setup(TMP, 47, 112, 64, 75)
    s.setup(HRP, 46, 96, 84, 85); s.setup(OBO, 68, 96, 74, 95); s.setup(TRM, 44, 96, 60, 95, bank=40)
    s.setup(DR, 48, 92, 64, 95); s.setup(TPT, 56, 96, 46, 90); s.setup(HRN2, 60, 100, 76, 95)
    VLA = 14; s.setup(VLA, 49, 100, 76, 90, bank=20)
    s.setup(OOH, 53, 88, 64, 110); s.setup(TBN, 57, 96, 60, 85); s.setup(15, 119, 96, 64, 70)
    # intro, bars 1-4: a low tremolo drone, distant voices, a far horn call, the timpani rolls in
    s.ramp(TRM, 11, 0, 16, 58, 100); s.chord(TRM, 0, 16, V('D2', 'A2', 'D3'), 70)
    s.ramp(OOH, 11, 3, 16, 45, 90); s.chord(OOH, 3, 13, V('D4', 'F4', 'A4'), 70)
    s.note(BAS, 0, 16, 'D2', 60)
    for b in (0, 4, 8, 12):
        s.note(HRP, b, 3, 'D2', 62); s.note(HRP, b + 2, 3, 'A2', 50)
    s.line(HRN, 7, [('D4', 2), ('A4', 3)], 58)
    troll(s, TMP, 12, 16, 'D2', 22, 92)
    # theme 1, bars 5-12: the horn sings, strings and harp under it
    t1 = flat(THEME_CH, 16)
    s.note(TMP, 16, 1, 'D2', 92); s.note(TMP, 32, 1, 'D2', 78)
    s.ramp(HRN, 11, 16, 48, 92, 112)
    s.line(HRN, 16, THEME, 84)
    s.ramp(STR, 11, 16, 48, 62, 96); pads(s, STR, t1, 64)
    basses(s, BAS, t1, 72)
    harp(s, HRP, t1, 56)
    s.ramp(TRM, 11, 16, 20, 95, 0)
    # bridge, bars 13-16: F major, the oboe; the choir comes in; a timpani roll into the climax
    br = flat(BRIDGE_CH, 48)
    s.line(OBO, 48, BRIDGE, 82)
    s.ramp(STR, 11, 48, 64, 90, 118); pads(s, STR, br, 72)
    s.ramp(CHO, 11, 48, 64, 35, 100); pads(s, CHO, br, 76, tr=12)
    basses(s, BAS, br, 80); harp(s, HRP, br, 60)
    troll(s, TMP, 60, 64, 'A1', 30, 108)
    rcy(s, 15, 64, 104)
    # theme 2, bars 17-24: everyone; trumpets and horns in unison, violins an octave up, choir and brass chords
    t2 = flat(THEME_CH, 64)
    s.note(DR, 64, 4, 57, 112); s.note(DR, 64, 1, 36, 112); s.note(DR, 88, 4, 59, 96)
    s.line(TPT, 64, THEME_UP, 102); s.line(HRN2, 64, THEME_UP, 98); s.line(HRN, 64, THEME_UP, 94)
    s.cc(STR, 11, 118, 64); pads(s, STR, t2, 84)
    s.line(VLA, 64, THEME_UP, 92, tr=12)
    s.cc(CHO, 11, 112, 64); pads(s, CHO, t2, 96, tr=12)
    for b, d, name in t2:
        s.chord(BRS, b, min(d, 2), CH[name][1], 88); s.chord(BRS, b + 2, d - 2, CH[name][1], 80) if d > 2 else None
        s.note(TBN, b, d, P(CH[name][0]) + 12, 96); s.note(BAS, b, d, CH[name][0], 98)
        s.note(TMP, b, 1, P(CH[name][0]) + 12 if P(CH[name][0]) + 12 <= P('F2') else P(CH[name][0]), 112)
        if d == 4:
            s.note(TMP, b + 2, 1, P(CH[name][0]) + 7 if P(CH[name][0]) + 7 <= P('F2') else P(CH[name][0]) - 5, 92)
    harp(s, HRP, t2, 70, step=0.25)
    # coda, bars 25-28: D major, the dawn: choir and strings hold, the horn remembers the call, all fade
    s.ramp(STR, 11, 96, 112, 110, 30); s.chord(STR, 96, 16, CH['D'][1] + [P('D5'), P('F#5')], 78)
    s.ramp(OOH, 11, 96, 112, 90, 25); s.chord(OOH, 96, 16, V('D4', 'F#4', 'A4', 'D5'), 76)
    s.note(BAS, 96, 16, 'D2', 74)
    s.line(HRN, 98, [('D4', 2), ('A4', 1.5), ('F#4', .5), ('D4', 6)], 70)
    tones = V('D3', 'F#3', 'A3', 'D4', 'F#4', 'A4', 'D5', 'F#5', 'A5', 'D6')
    for i, p in enumerate(tones * 2):
        s.note(HRP, 96 + i * 0.4, 4, p if i < 10 else p, 58 - i)
    s.note(TMP, 104, 2, 'D2', 60)
    return s


# ---------------------------------------------------------------------------------------------------- B: mystical
def style_b():
    s = Song(66, 22)
    STR, HRP, CEL, FLT, CLO, GLK, OOH, PIZ = 0, 1, 2, 3, 4, 5, 6, 7
    s.setup(STR, 49, 82, 64, 95); s.setup(HRP, 46, 98, 76, 90); s.setup(CEL, 8, 112, 58, 55)
    s.setup(FLT, 73, 96, 70, 100); s.setup(CLO, 42, 86, 52, 95); s.setup(GLK, 9, 64, 90, 70)
    s.setup(OOH, 53, 76, 64, 115); s.setup(PIZ, 45, 92, 60, 80, bank=50)
    # intro, bars 1-2: harp alone, a sparkle
    intro = [(0, 4, 'Dm9'), (4, 4, 'Asus')]
    harp(s, HRP, intro, 54, step=0.25, span=3)
    s.ramp(STR, 11, 0, 8, 20, 70); pads(s, STR, intro, 52)
    s.note(GLK, 0, 2, 'D6', 46); s.note(GLK, 6, 2, 'A5', 40)
    # theme, bars 3-10: celesta melody an octave up; the flute joins for the second half
    th = flat(THEME_CH, 8)
    s.line(CEL, 8, THEME, 76, tr=12, legato=1.0)
    s.line(FLT, 24, THEME[12:], 70, tr=12)          # from bar 5 of the theme (the D5 phrase), a voice beside it
    s.ramp(FLT, 11, 24, 40, 70, 100)
    harp(s, HRP, th, 50, step=0.25)
    s.ramp(STR, 11, 8, 40, 60, 82); pads(s, STR, th, 50)
    for b, d, name in th:
        s.note(PIZ, b, 1, CH[name][0], 58); s.note(PIZ, b + 2, 1, P(CH[name][0]) + 7, 50) if d == 4 else None
    s.note(GLK, 8, 2, 'D6', 44); s.note(GLK, 24, 2, 'F6', 40)
    # bridge, bars 11-14: the cello sings it in F, voices underneath
    br = flat(BRIDGE_CH, 40)
    s.line(CLO, 40, BRIDGE, 88, tr=-12)
    s.ramp(CLO, 11, 40, 48, 78, 100); s.ramp(CLO, 11, 48, 56, 100, 86)
    s.ramp(OOH, 11, 40, 56, 30, 82); pads(s, OOH, br, 56, tr=12)
    harp(s, HRP, br, 48, step=0.5)
    s.ramp(STR, 11, 40, 56, 70, 88); pads(s, STR, br, 52)
    # reprise, bars 15-18: the theme's second half on the flute, celesta answering; it ends open (Dm9)
    rp = flat(THEME_CH[4:], 56)
    s.line(FLT, 56, THEME[12:], 84, tr=12)
    s.line(CEL, 58, [('A5', 2), ('F5', 4), ('D5', 2), ('E5', 4), ('F5', 4)], 54)
    harp(s, HRP, rp[:-1], 50, step=0.25)
    pads(s, STR, rp[:-1], 52)
    s.ramp(STR, 11, 68, 76, 82, 20); s.chord(STR, 68, 8, CH['Dm9'][1], 52)
    s.ramp(OOH, 11, 68, 76, 70, 15); s.chord(OOH, 68, 8, V('D4', 'E4', 'A4'), 50)
    for i, p in enumerate(V('D3', 'A3', 'E4', 'F4', 'A4', 'D5', 'E5', 'F5', 'A5', 'D6')):
        s.note(HRP, 68 + i * 0.125, 5, p, 56)
    s.note(CEL, 70, 4, 'D6', 60); s.note(GLK, 70, 3, 'A6', 36)
    return s


# ---------------------------------------------------------------------------------------------------- C: epic
def style_c():
    s = Song(104, 33)
    OST, CLO, CHO, HRN, TBN, TMP, TUB, TPT, VLN, DR, BRS = 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10
    s.setup(OST, 48, 100, 70, 70, bank=30); s.setup(CLO, 48, 104, 56, 60, bank=40); s.setup(CHO, 52, 96, 64, 100)
    s.setup(HRN, 60, 108, 52, 85); s.setup(TBN, 57, 104, 60, 80); s.setup(TMP, 47, 116, 64, 70)
    s.setup(TUB, 58, 96, 62, 70); s.setup(TPT, 56, 100, 46, 85); s.setup(VLN, 49, 100, 80, 90, bank=20)
    s.setup(DR, 48, 100, 64, 85); s.setup(BRS, 61, 100, 66, 85); s.setup(15, 119, 100, 64, 70)
    TAI, CBD = 11, 12; s.setup(TAI, 116, 110, 64, 70); s.setup(CBD, 116, 110, 64, 80, bank=8)

    def gallop(chords, vel, ch=OST, tr=0):
        for b, d, name in chords:
            r = P(CH[name][0]) + 12 + tr
            for beat in range(int(d)):
                p = [r, r, r + 7, r + 12][(beat + int(b)) % 4]
                for off, acc in ((0, 10), (0.5, 0), (0.75, 2)):
                    s.note(ch, b + beat + off, 0.22, p, vel + acc, human=0.004, legato=1.0)

    def drums(b0, bars, vel=100, half=False):
        for bar in range(bars):
            b = b0 + bar * 4
            lo, hi = P('G2'), P('D3')
            hits = [(0, lo, 1), (2, lo, .9)] if half else \
                   [(0, lo, 1), (1.5, hi, .7), (2, lo, .92), (3, hi, .78), (3.5, hi, .7), (3.75, hi, .78)]
            for off, key, f in hits:
                s.note(TAI, b + off, 1.5, key, vel * f, human=0.004)
            for off in ((0, 2) if not half else (0,)):
                s.note(CBD, b + off, 2, 'C3', vel * 0.9)

    def timp(chords, vel):
        for b, d, name in chords:
            r = P(CH[name][0])
            r = r + 12 if r + 12 <= P('F2') else r
            s.note(TMP, b, 0.5, r, vel)
            if d == 4:
                s.note(TMP, b + 1.5, 0.5, r, vel * 0.7); s.note(TMP, b + 2, 0.5, r - 5 if r - 5 >= P('E1') else r + 7, vel * 0.85)
                s.note(TMP, b + 3.5, 0.25, r, vel * 0.7); s.note(TMP, b + 3.75, 0.25, r, vel * 0.8)
    # intro, bars 1-4: the gallop alone, drums and timpani join, a snare roll
    intro = [(b, 4, 'Dm') for b in (0, 4, 8, 12)]
    s.ramp(OST, 11, 0, 16, 55, 110); gallop(intro, 80); gallop(intro, 76, CLO, -12)
    s.ramp(CLO, 11, 0, 16, 55, 110)
    drums(8, 2, 80); rcy(s, 15, 16, 104)
    # theme 1, bars 5-12: low brass, horns
    t1 = flat(THEME_CH, 16)
    s.note(DR, 16, 4, 57, 110)
    s.cc(OST, 11, 100, 16); gallop(t1, 82); gallop(t1, 80, CLO, -12)
    s.line(TBN, 16, THEME, 100, tr=-12); s.line(VLN, 16, THEME, 92)
    basses(s, TUB, t1, 90)
    timp(t1, 104); drums(16, 8, 96)
    # theme 2, bars 13-20: trumpets, horns, violins an octave up, the choir's chords, the rising cadence
    t2 = flat(THEME_CH, 48)
    s.note(DR, 48, 4, 57, 118); s.note(DR, 76, 4, 59, 100)
    s.cc(OST, 11, 116, 48); gallop(t2, 88); gallop(t2, 86, CLO, -12)
    s.line(TPT, 48, THEME_UP, 108); s.line(VLN, 48, THEME_UP, 96, tr=12)
    s.line(TBN, 48, THEME_UP, 98, tr=-12)
    s.cc(CHO, 11, 115, 48); pads(s, CHO, t2, 98, tr=12)
    basses(s, TUB, t2, 96); timp(t2, 112); drums(48, 8, 106)
    # bridge, bars 21-24: F major, the choir sings it, the drums in half time, then a roll
    br = flat(BRIDGE_CH, 80)
    s.cc(OST, 11, 92, 80); gallop(br, 70); gallop(br, 68, CLO, -12)
    s.line(CHO, 80, BRIDGE, 100)
    pads(s, VLN, br, 80, tr=12)
    for b, d, name in br:
        s.chord(HRN, b, d, CH[name][1][1:], 62)
    basses(s, TUB, br, 84); drums(80, 3, 90, half=True)
    troll(s, TMP, 92, 96, 'A1', 40, 112); rcy(s, 15, 96, 108)
    # finale, bars 25-28: the motif once more, huge, then Bb - C - D
    fin = [(96, 4, 'Dm'), (100, 4, 'C')]
    s.note(DR, 96, 4, 57, 120)
    s.cc(OST, 11, 120, 96); gallop(fin, 92); gallop(fin, 90, CLO, -12)
    for ch, tr, v in ((TPT, 0, 110), (VLN, 12, 100), (TBN, -12, 102)):
        s.line(ch, 96, THEME[:7], v, tr=tr)
    pads(s, CHO, fin, 100, tr=12); basses(s, TUB, fin, 98); timp(fin, 114); drums(96, 2, 110)
    for b, d, name, dyn in ((104, 2, 'Bb', 112), (106, 2, 'C', 116), (108, 4, 'D', 124)):
        bass, mid = CH[name]
        for ch, tr in ((BRS, 0), (CHO, 12), (VLN, 12), (TPT, 12)):
            notes = mid if ch != TPT else mid[-2:]
            s.chord(ch, b, d * (0.9 if name != 'D' else 1), [p + tr for p in notes], dyn - (4 if ch == TPT else 0))
        s.note(TUB, b, d, bass, dyn); s.note(CLO, b, d, P(bass) + 12, dyn); s.note(TBN, b, d, P(bass) + 12, dyn - 4)
        r = P(bass) + 12 if P(bass) + 12 <= P('F2') else P(bass)
        s.note(TMP, b, 1, r, dyn); s.note(CBD, b, 2, 'C3', dyn); s.note(TAI, b, 1.5, 'G2', dyn - 6)
    s.note(DR, 108, 6, 57, 120); troll(s, TMP, 109, 111.5, 'D2', 96, 58)
    s.note(TMP, 111.5, 1, 'D2', 120); s.note(CBD, 111.5, 2, 'C3', 120)
    return s


if __name__ == '__main__':
    out = sys.argv[1] if len(sys.argv) > 1 else '.'
    import os
    os.makedirs(f'{out}/stems', exist_ok=True)
    for key, fn, name in (('A', style_a, 'A-dark-orchestral'), ('B', style_b, 'B-mystical'), ('C', style_c, 'C-epic')):
        song = fn()
        secs = song.write(f'{out}/{name}.mid')
        if key == 'B':
            song.write(f'{out}/stems/{name}.bell.mid', channels={2, 5})
            song.write(f'{out}/stems/{name}.rest.mid', channels=set(range(16)) - {2, 5})
        print(f'{name}.mid  {secs:.1f} s')
