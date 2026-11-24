"""Wizard Quest's in-game music: every cue the game plays (QuestMusic), rendered from the same material as the approved
mockups (compose.py: the theme, the bridge, the chords, the MIDI writer; act12.py: Acts I-II; fight.py: the fight and
the dawn), as seamless LOOPS for states of unknown length and ONE-SHOTS for moments.

Style B ("mystical": harp, celesta, flute, solo cello, slow strings, voices); A's orchestra (horns, low brass, choir,
timpani, taiko) only for the dragons and the dawn. Lessons kept: no retriggered cymbal or snare rolls (reverse-cymbal
swells, single crashes, humanized timpani), the celesta and glockenspiel on a filtered "bell" stem, horns only on long
notes (never doubling a fast forte melody).

A loop is written three times in a row with the same random numbers and rendered once; the middle pass is cut out exactly
(bars x beats x 60 / bpm seconds: for the tempos used (60, 64, 75, 96, 100) a whole number of milliseconds and of
FluidSynth's 64-sample blocks at 48 kHz, so every pass is rendered alike), so it carries the first
pass's reverb and ringing at its start and the third pass's early notes at its end: played with loop on, it is seamless. The stems of a layered cue (the fight)
are rendered separately with identical lengths and share one gain, so their balance is the one written here.

Writes into <out dir>: Loops/*.ogg (long beds, streamed), Layers/*.ogg (the fight's synced stems, compressed in memory),
Stingers/*.ogg (one-shots) and QuestMusicCues.txt (the manifest QuestMusicBuilder reads: name | kind | bpm | bars |
stems | chord per beat). Needs numpy and scipy, FluidSynth and oggenc (brew install fluid-synth vorbis-tools) and the
MuseScore General soundfont (see Tools/sound/README.md).

Run: python3 -I cues.py <out dir> [--sf <MuseScore_General.sf2>] [--only Name,Name] [--wav <dir>]
"""
import argparse
import os
import random
import subprocess
import sys
import tempfile
import warnings

import numpy as np
from scipy.io import wavfile
from scipy.signal import lfilter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))   # compose.py lives beside this file
import compose as c  # noqa: E402
from compose import P, V, CH  # noqa: E402

SR = 48000
CH.update({
    'Bbmaj7': ('Bb1', V('Bb2', 'F3', 'A3', 'D4')), 'Gm9': ('G1', V('G2', 'D3', 'F3', 'A3', 'Bb3')),
    'C/E': ('E2', V('C3', 'G3', 'C4', 'E4')), 'Ebmaj7': ('Eb2', V('Eb3', 'G3', 'Bb3', 'D4')),
    'Asus7': ('A1', V('A2', 'D3', 'G3', 'A3')), 'Eb': ('Eb2', V('Eb3', 'Bb3', 'Eb4', 'G4')),
    'A/C#': ('C#2', V('A2', 'E3', 'A3', 'C#4')), 'G': ('G1', V('G2', 'D3', 'G3', 'B3')),
    'Gm': ('G1', V('G2', 'D3', 'G3', 'Bb3')), 'Bm': ('B1', V('B2', 'F#3', 'B3', 'D4')),
    'Em7': ('E2', V('E3', 'B3', 'D4', 'G4')), 'D/F#': ('F#1', V('A2', 'D3', 'F#3', 'A3')),
    'Dm9/A': ('A1', V('A2', 'D3', 'F3', 'A3', 'E4')), 'Bbmaj7/A': ('A1', V('A2', 'D3', 'F3', 'Bb3', 'D4')),
})

# name: (program, volume, pan, reverb send, bank) -- the presets of act12.py / fight.py
INST = {
    'str': (49, 84, 64, 95, 0), 'harp': (46, 98, 76, 88, 0), 'cel': (8, 104, 58, 40, 0), 'flt': (73, 94, 70, 96, 0),
    'clo': (42, 90, 52, 92, 0), 'glk': (9, 60, 88, 50, 0), 'ooh': (53, 80, 64, 112, 0), 'piz': (45, 92, 60, 80, 50),
    'bas': (49, 100, 58, 70, 50), 'vtr': (44, 88, 70, 92, 20), 'ctr': (44, 88, 58, 90, 40), 'hrn': (60, 94, 52, 92, 0),
    'tbn': (57, 96, 60, 82, 0), 'tub': (58, 96, 62, 70, 0), 'tmp': (47, 106, 64, 75, 0), 'tai': (116, 96, 64, 72, 0),
    'cbd': (116, 108, 64, 80, 8), 'rcy': (119, 86, 64, 70, 0), 'cho': (52, 94, 64, 100, 0), 'vln': (49, 98, 78, 90, 20),
    'brs': (61, 92, 66, 85, 0), 'pul': (48, 100, 50, 60, 40), 'spc': (48, 92, 74, 72, 0), 'vpz': (45, 92, 60, 80, 20),
    'dr': (48, 90, 64, 90, 0),
}
BELL = {'cel', 'glk'}
THEME, THEME_UP, BRIDGE = c.THEME, c.THEME_UP, c.BRIDGE
THEME_MAJ = [('D4', 2), ('A4', 1), ('G4', .5), ('F#4', .5), ('E4', 1.5), ('D4', .5), ('C#4', 2)]


# ------------------------------------------------------------------------------------------------ a stem (one MIDI)
class Stem:
    """One rendered file: a Song in seconds (60 bpm) with instruments set up by name on first use."""

    def __init__(self, seed):
        self.seed = seed
        self.s = c.Song(60, seed)
        self.ch = {}

    def __getitem__(self, inst):
        if inst not in self.ch:
            n = 9 if inst == 'dr' else next(i for i in range(16) if i != 9 and i not in self.ch.values())
            prog, vol, pan, rev, bank = INST[inst]
            self.s.setup(n, prog, vol, pan, rev, bank=bank)
            self.ch[inst] = n
        return self.ch[inst]

    def bell(self):
        return {n for k, n in self.ch.items() if k in BELL}

    def expr(self, t, values):
        """CC11 per instrument at t (every pass of a loop sets its own start)."""
        for inst, v in values.items():
            self.s.cc(self[inst], 11, v, t)


def bt(bpm):
    return 60.0 / bpm


def chart(t0, bpm, bars):
    """[[(beat offset, beats, chord)] per bar] -> [(sec, sec, chord)]."""
    b = bt(bpm)
    return [(t0 + (i * 4 + off) * b, d * b, name) for i, bar in enumerate(bars) for off, d, name in bar]


def per_beat(bars):
    out = []
    for bar in bars:
        for off, d, name in bar:
            out += [name] * int(round(d))
    return out


def whole(names):
    return [[(0, 4, n)] for n in names]


def mel(s, ch, t0, bpm, notes, vel, tr=0, legato=0.97, human=0.0):
    b = bt(bpm)
    return s.line(ch, t0, [(n, d * b) for n, d in notes], vel, tr=tr, human=human, legato=legato)


def tones(pcs, lo, hi):
    pcs = {P(x + '4') % 12 for x in pcs}
    return [p for p in range(P(lo), P(hi) + 1) if p % 12 in pcs]


def gliss(s, ch, t, pcs, lo, hi, vel, step=0.04, ring=2.4):
    seq = tones(pcs, lo, hi)
    for i, p in enumerate(seq):
        s.note(ch, t + i * step, ring, p, vel + int(10 * i / max(1, len(seq) - 1)))
    return t + len(seq) * step


def breathe(s, ch, t0, t1, lo, hi, per=8):
    """CC11 up to hi in the first half, back to lo by the end."""
    mid = (t0 + t1) / 2
    s.ramp(ch, 11, t0, mid, lo, hi, per_beat=per)
    s.ramp(ch, 11, mid, t1 - 0.02, hi, lo, per_beat=per)


def troll(s, ch, t0, t1, pitch, v0, v1, step=0.1):
    c.troll(s, ch, t0, t1, pitch, v0, v1, step=step)


def tpitch(name):
    """The chord's root for the timpani (D2 .. F2 range, else an octave down)."""
    r = P(CH[name][0])
    while r > P('F2'):
        r -= 12
    while r < P('D1'):
        r += 12
    return r


# ================================================================================================ ACT I (64 bpm)
P1 = [[(0, 4, 'Dm9')], [(0, 4, 'C')], [(0, 2, 'Bbmaj7'), (2, 2, 'F/A')], [(0, 2, 'Gm7'), (2, 1, 'Asus'), (3, 1, 'A')],
      [(0, 4, 'Dm')], [(0, 4, 'Bbmaj7')], [(0, 2, 'Gm9'), (2, 2, 'C')], [(0, 2, 'Asus'), (2, 2, 'A')]]
BR2 = [[(0, 4, 'F')], [(0, 4, 'C')], [(0, 2, 'Bb'), (2, 2, 'F/A')], [(0, 2, 'Gm7'), (2, 2, 'A')]] * 2
WARM_BARS = P1 + P1 + BR2 + P1


def act1_dark(st, t0):
    """NEW (from act12's dark hall): before the lantern: a low string drone, the cello's sighs, high harp 'harmonics',
    distant voices. 8 bars at 64 bpm."""
    s, bar = st.s, 4 * bt(64)
    st.expr(t0, {'bas': 64, 'str': 36, 'clo': 70, 'ooh': 20})
    for k in range(4):
        a = t0 + k * 2 * bar
        s.note(st['bas'], a, 2 * bar, 'D2', 54)
        s.chord(st['str'], a, 2 * bar, V('D2', 'A2', 'D3'), 50)
        breathe(s, st['str'], a, a + 2 * bar, 34, 58)
    mel(s, st['clo'], t0 + 1 * bar + 0.5, 64, [('A3', 1.5), ('Bb3', 1), ('A3', 2.5)], 50, legato=1.0)
    mel(s, st['clo'], t0 + 5 * bar + 0.5, 64, [('D4', 1.5), ('C4', 1), ('A3', 2.5)], 48, legato=1.0)
    for t, n, v in ((1.0, 'A5', 36), (5.6, 'E6', 32), (9.1, 'D6', 34), (13.3, 'A5', 32), (17.2, 'F6', 30),
                    (21.4, 'E6', 32), (25.3, 'D6', 34), (28.2, 'A5', 30)):
        s.note(st['harp'], t0 + t, 3.5, n, v)
    s.chord(st['ooh'], t0 + 3 * bar, 2 * bar, V('D4', 'A4'), 52)
    breathe(s, st['ooh'], t0 + 3 * bar, t0 + 5 * bar - 0.1, 20, 56)


def act1_warm(st, t0):
    """ADAPTED + NEW VARIATIONS (act12's Act I loop, 32 bars so a slow player does not hear it repeat for two minutes):
    A the celesta's theme head, the flute's long notes | B the cello sings the whole theme | C the bridge in F, flute then
    cello | D thinner: a violin line, the celesta's cadence back to A."""
    s, B, bar = st.s, bt(64), 4 * bt(64)
    L = lambda i: t0 + i * bar  # noqa: E731
    ch = chart(t0, 64, WARM_BARS)
    sec = lambda i0, i1: [x for x in ch if L(i0) - 0.01 <= x[0] < L(i1) - 0.01]  # noqa: E731
    st.expr(t0, {'str': 80, 'piz': 100, 'harp': 100, 'flt': 80, 'clo': 84, 'bas': 90, 'ooh': 60, 'vln': 80})
    c.pads(s, st['str'], sec(0, 16), 48)
    c.pads(s, st['str'], sec(16, 24), 46)
    c.pads(s, st['str'], sec(24, 32), 42)
    for t, d, name in ch:                                    # pizzicato: the root, the fifth halfway in a long chord
        root = P(CH[name][0])
        s.note(st['piz'], t, 0.6, root, 54 if t < L(24) else 48)
        if d > 3.0:
            s.note(st['piz'], t + d / 2, 0.6, root + 7, 46 if t < L(24) else 42)
    c.harp(s, st['harp'], sec(0, 4), 40, step=B / 2, ring=2.0)
    c.harp(s, st['harp'], sec(4, 16), 40, step=B, ring=2.4)
    c.harp(s, st['harp'], sec(16, 24), 40, step=B / 2, ring=2.0)
    c.harp(s, st['harp'], sec(24, 32), 38, step=B / 2, ring=1.8)
    # A: the celesta sings the theme's head (the light), the flute's long notes, the celesta's echo
    s.note(st['glk'], L(0) + 0.6, 1.5, 'D6', 34)
    mel(s, st['cel'], L(0) + 0.02, 64, THEME[:7], 64, tr=12, legato=1.0)
    mel(s, st['flt'], L(2), 64, [('D5', 2), ('C5', 2), ('Bb4', 2), ('A4', 2)], 60)
    mel(s, st['cel'], L(4), 64, [('F5', 1), ('A5', 1), ('D6', 2)], 52, legato=1.0)
    mel(s, st['cel'], L(6), 64, [('Bb5', 1), ('A5', 1), ('G5', 2), ('E5', 4)], 50, legato=1.0)
    # B: the solo cello sings the whole theme; the basses join
    s.ramp(st['clo'], 11, L(8) - 0.4, L(8), 84, 90); s.ramp(st['clo'], 11, L(12), L(16) - 0.1, 92, 80)
    mel(s, st['clo'], L(8), 64, THEME[:12] + THEME[12:-1] + [('D4', 2), ('C#4', 2)], 72, tr=-12, legato=1.0)
    c.basses(s, st['bas'], sec(12, 16), 50)
    # C: the bridge in F: the flute, then the cello with the flute's long notes above; the voices warm it
    s.note(st['glk'], L(16) + 0.4, 1.5, 'C6', 30)
    mel(s, st['flt'], L(16), 64, BRIDGE, 66)
    mel(s, st['clo'], L(20), 64, BRIDGE, 68, tr=-12, legato=1.0)
    mel(s, st['flt'], L(20), 64, [('A5', 4), ('G5', 4), ('F5', 2), ('A5', 2), ('G5', 2), ('E5', 2)], 52)
    c.pads(s, st['ooh'], sec(16, 24), 44, tr=12)
    breathe(s, st['ooh'], L(16), L(24), 40, 64)
    c.basses(s, st['bas'], sec(16, 24), 46)
    # D: thinner: a violin line, then the celesta's cadence leads back to the theme's head
    mel(s, st['vln'], L(24), 64, [('A5', 4), ('G5', 4), ('F5', 2), ('E5', 2), ('D5', 2), ('E5', 2)], 50, legato=1.0)
    breathe(s, st['vln'], L(24), L(28), 60, 84)
    mel(s, st['cel'], L(28), 64, [('F5', 1), ('A5', 1), ('D6', 2), ('D6', 2), ('C6', 2),
                                  ('Bb5', 1), ('A5', 1), ('G5', 1), ('E5', 1), ('D5', 2), ('E5', 2)], 50, legato=1.0)


# ------------------------------------------------------------------------------------- the flourishes (one-shots)
FLOURISH = {   # family: (pitch classes, gliss low, gliss high, celesta fragment (s, note, dur), glock)
    'Dm': (['D', 'F', 'A', 'C', 'E'], 'D3', 'D6', [(0.48, 'A5', 0.3), (0.70, 'D6', 0.3), (0.92, 'F6', 1.1)], 'D6'),
    'D': (['D', 'F#', 'A'], 'D3', 'D6', [(0.48, 'A5', 0.3), (0.70, 'D6', 0.3), (0.92, 'F#6', 1.1)], 'A6'),
    'C': (['C', 'E', 'G'], 'C3', 'C6', [(0.46, 'G5', 0.3), (0.68, 'C6', 0.3), (0.90, 'E6', 1.1)], 'C6'),
    'Bb': (['Bb', 'D', 'F', 'A'], 'Bb2', 'Bb5',
           [(0.50, 'D5', 0.2), (0.67, 'F5', 0.2), (0.84, 'A5', 0.2), (1.01, 'Bb5', 0.2), (1.18, 'A5', 1.3)], 'D6'),
    'F': (['F', 'A', 'C'], 'F3', 'F6', [(0.48, 'A5', 0.3), (0.70, 'C6', 0.3), (0.92, 'F6', 1.1)], 'C6'),
    'Gm': (['G', 'Bb', 'D', 'F'], 'G2', 'G5', [(0.46, 'D5', 0.3), (0.68, 'G5', 0.3), (0.90, 'Bb5', 1.1)], 'D6'),
    'G': (['G', 'B', 'D'], 'G2', 'G5', [(0.46, 'D5', 0.3), (0.68, 'G5', 0.3), (0.90, 'B5', 1.1)], 'D6'),
    'A': (['A', 'D', 'E'], 'A2', 'A5', [(0.46, 'E5', 0.3), (0.68, 'A5', 0.3), (0.90, 'E6', 1.1)], 'A6'),
}


def flourish(fam):
    """ADAPTED (act12's 'step solved' flourish): a harp glissando on the chord's tones, a celesta fragment, a glock
    ping; one per chord family, so it always fits the bar it lands in."""
    def write(st, t0):
        pcs, lo, hi, frag, glk = FLOURISH[fam]
        top = gliss(st.s, st['harp'], t0, pcs, lo, hi, 50)
        for off, n, d in frag:
            st.s.note(st['cel'], t0 + off, d, n, 62, legato=1.0)
        st.s.note(st['glk'], top, 1.5, glk, 34)
    return write


# ----------------------------------------------------------------------------------------- the young dragon (96 bpm)
def young_dragon(st, t0):
    """ADAPTED (act12's young dragon, as a loop of 8 bars at 96 bpm): celli tremolo, the DRAGON motif (D Eb A) in the
    trombone and basses with the horns an octave up (slow notes), a taiko heartbeat, the harp's music box, the voices'
    Eb rub, celesta pings; a humanized timpani roll leads back to the motif."""
    s, B, bar = st.s, bt(96), 4 * bt(96)
    L = lambda i: t0 + i * bar  # noqa: E731
    st.expr(t0, {'ctr': 90, 'tbn': 100, 'bas': 92, 'hrn': 100, 'harp': 100, 'ooh': 40})
    s.ramp(st['ctr'], 11, L(0), L(1), 86, 100)
    for k in (0, 4):
        s.chord(st['ctr'], L(k), 4 * bar, V('D2', 'A2'), 84, legato=0.99)
    s.chord(st['ctr'], L(4), 4 * bar, V('D3'), 72, legato=0.99)
    for ch, tr, v in (('tbn', 0, 78), ('bas', 0, 72), ('hrn', 12, 62)):
        s.line(st[ch], L(0), [('D2', 2 * B), ('Eb2', 2 * B), ('A1', 3.5 * B)], v, tr=tr, human=0.0)
        s.line(st[ch], L(4), [('D2', 1.5 * B), ('Eb2', 1.5 * B), ('A1', 4.5 * B)], v + 3, tr=tr, human=0.0)
    t, i = L(0), 0
    while t < L(8) - 0.05:
        rest = L(3) + 2 * B <= t < L(4) or L(7) + 2 * B <= t < L(8)
        if not rest:
            pat = ['A4', 'D5', 'Eb5', 'D5'] if t < L(4) else ['A4', 'D5', 'Eb5', 'F5', 'Eb5', 'D5']
            s.note(st['harp'], t, 1.0, pat[i % len(pat)], 40 + (6 if i % 4 == 0 else 0), human=0.006)
        t += B / 2
        i += 1
    for k, (t, n, v) in enumerate(((L(1), 'A5', 46), (L(4) + 0.05, 'D6', 46), (L(6) + 2 * B, 'Eb6', 40))):
        s.note(st['cel'], t, 1.6, n, v, legato=1.0)
    t, k = L(0), 0
    while t < L(4) - 0.1:
        s.note(st['tai'], t, 1.2, 'G2', 62 if k % 2 == 0 else 52, human=0.004)
        t += 2 * B
        k += 1
    t, k = L(4), 0
    while t < L(7) + 2 * B - 0.1:
        s.note(st['tai'], t, 1.2, 'G2' if k % 2 == 0 else 'D3', 54 + k, human=0.004)
        t += B
        k += 1
    for k in (2, 6):
        s.chord(st['ooh'], L(k), 2 * bar - 0.1, V('A4', 'D5'), 54)
        s.note(st['ooh'], L(k + 1), bar - 0.1, 'Eb5', 46)
        s.ramp(st['ooh'], 11, L(k), L(k) + 1.0, 40, 78); s.ramp(st['ooh'], 11, L(k + 2) - 0.8, L(k + 2) - 0.1, 78, 40)
    troll(s, st['tmp'], L(7) + B, L(8) - 0.04, 'D2', 18, 54, step=0.12)


def young_hit(st, t0):
    """ADAPTED (act12's hit when the fireball strikes the young dragon): timpani, taiko, trombone and basses, horns."""
    s = st.s
    s.note(st['tmp'], t0, 1.6, 'D2', 70); s.note(st['tai'], t0, 1.6, 'G2', 72)
    s.note(st['tbn'], t0, 0.9, 'D2', 76); s.note(st['bas'], t0, 1.0, 'D2', 82)
    s.chord(st['hrn'], t0, 0.8, V('D3', 'A3', 'D4'), 62)
    s.note(st['dr'], t0, 3.5, 57, 54)


def young_flee(st, t0):
    """ADAPTED (act12's release as the young dragon flees): F major, a gliss and the celesta, the voices sigh."""
    s = st.s
    st.expr(t0, {'str': 40, 'ooh': 60})
    s.ramp(st['str'], 11, t0, t0 + 1.2, 40, 88); s.ramp(st['str'], 11, t0 + 2.4, t0 + 3.4, 88, 0)
    s.chord(st['str'], t0, 3.4, CH['F'][1] + [P('C5')], 52)
    s.note(st['bas'], t0, 3.4, 'F1', 56)
    s.ramp(st['ooh'], 11, t0 + 0.2, t0 + 1.2, 60, 84); s.ramp(st['ooh'], 11, t0 + 2.2, t0 + 3.4, 84, 0)
    s.chord(st['ooh'], t0 + 0.2, 3.2, V('F4', 'A4', 'C5'), 52)
    flourish_notes = [(0.48, 'F5', 0.3), (0.70, 'C6', 0.3), (0.92, 'A5', 1.3)]
    top = gliss(s, st['harp'], t0, ['F', 'A', 'C'], 'C3', 'C6', 48)
    for off, n, d in flourish_notes:
        s.note(st['cel'], t0 + off, d, n, 62, legato=1.0)
    s.note(st['glk'], top, 1.5, 'F6', 34)


# ---------------------------------------------------------------------------------------- the crystals (64 bpm)
WAIT = ['Asus7', 'Dm9/A', 'Asus7', 'Bbmaj7/A']


def crystal_wait(final):
    """NEW (the build of act12/fight.py as a loop: the crystal waits for the player's spell, however long): an A pedal,
    the strings, voices and high violins breathe on Asus7 | Dm9/A | Asus7 | Bbmaj7/A (2 bars each), the harp's rising
    waves speed up and pause. final: the cave's version (lower, the choir, soft timpani, the flute hints the theme)."""
    def write(st, t0):
        s, B, bar = st.s, bt(64), 4 * bt(64)
        voices = 'cho' if final else 'ooh'
        st.expr(t0, {'bas': 70, 'str': 50, 'vtr': 20, voices: 30, 'harp': 100})
        for k, name in enumerate(WAIT):
            a = t0 + 2 * k * bar
            s.note(st['bas'], a, 2 * bar, 'A1', 62 if final else 60)
            breathe(s, st['bas'], a, a + 2 * bar, 66, 92)
            mid = CH[name][1]
            s.chord(st['str'], a, 2 * bar, mid if not final else [p - 12 if p > P('A3') else p for p in mid], 56)
            breathe(s, st['str'], a, a + 2 * bar, 46, 82)
            top = V('A4', 'D5', 'E5') if name == 'Asus7' else V('A4', 'D5', 'F5') if k == 1 else V('Bb4', 'D5', 'F5')
            s.chord(st['vtr'], a + 0.5, 2 * bar - 0.6, top if not final else [p - 12 for p in top], 50)
            breathe(s, st['vtr'], a + 0.4, a + 2 * bar, 16, 62)
            vo = V('A3', 'D4', 'E4', 'A4') if 'sus' in name else V('A3', 'D4', 'F4', 'A4')
            s.chord(st[voices], a + 0.3, 2 * bar - 0.4, vo, 58 if final else 54)
            breathe(s, st[voices], a + 0.2, a + 2 * bar, 24, 76)
            # the harp: a rising wave over the chord's tones, quicker as it climbs, then a rest
            seq = sorted(set(p for p in range(P('A1' if final else 'A2'), P('A5') + 1)
                             if p % 12 in {x % 12 for x in mid + [P('A1')]}))
            t, step, i = a + 0.2, 0.40, 0
            while t < a + 1.6 * bar and i < len(seq):
                s.note(st['harp'], t, 1.6, seq[i], 42 + int(14 * i / len(seq)), human=0.004)
                t += step
                step = max(0.11, step * 0.9)
                i += 1
            if not final:
                s.note(st['cel'], a + 1.5 * bar, 2.0, ['E6', 'F6', 'E6', 'D6'][k], 42, legato=1.0)
            else:
                s.note(st['tmp'], a, 1.2, 'A1', 44 + (6 if k % 2 == 0 else 0), human=0.004)
        if final:
            st.expr(t0, {'flt': 80})
            mel(s, st['flt'], t0 + 2 * bar, 64, [('D5', 2), ('A5', 2), ('A5', 4)], 54)
            mel(s, st['flt'], t0 + 6 * bar, 64, [('G5', 2), ('F5', 1), ('E5', 1), ('E5', 4)], 52)
        else:
            s.note(st['tmp'], t0, 1.2, 'A1', 40, human=0.004)
            s.note(st['tmp'], t0 + 4 * bar, 1.2, 'A1', 38, human=0.004)
    return write


def crystal_bloom(st, t0):
    """ADAPTED (act12 76.8 s: Restoration): the crystal fills with light: the theme's head (84 bpm) on the celesta and
    flute, Dm9 | Bbmaj7 | A, a harp sweep, voices and violins, timpani and one soft cymbal; it rests on A (the vision,
    or the end screen in D, follows)."""
    s, BC = st.s, bt(84)
    end = 6.2
    light = [(t0, 2 * BC, 'Dm9'), (t0 + 2 * BC, 2 * BC, 'Bbmaj7'), (t0 + 4 * BC, end - 4 * BC, 'A')]
    st.expr(t0, {'str': 100, 'ooh': 95, 'vln': 90, 'flt': 100, 'bas': 92, 'piz': 100})
    s.note(st['tmp'], t0, 1.5, 'D2', 62); s.note(st['dr'], t0, 3.5, 57, 50)
    s.note(st['glk'], t0 + 0.05, 2.0, 'D6', 42)
    for j, p in enumerate(V('D3', 'F3', 'A3', 'D4', 'E4', 'F4', 'A4', 'D5', 'E5', 'F5', 'A5')):
        s.note(st['harp'], t0 + j * 0.07, 3, p, 52)
    c.harp(s, st['harp'], [(t0 + 0.8, 2 * BC - 0.8, 'Dm9')] + light[1:], 50, step=BC / 4, ring=1.6)
    mel(s, st['cel'], t0, 84, THEME[:6], 72, tr=12, legato=1.0)
    mel(s, st['flt'], t0, 84, THEME[:5], 70, tr=12)
    s.note(st['flt'], t0 + 5.5 * BC, end - 5.5 * BC, 'D5', 68, legato=1.0)
    c.pads(s, st['str'], light, 58)
    for t, d, name in light:
        s.chord(st['ooh'], t, d, [p + 12 for p in CH[name][1]], 56)
        s.note(st['piz'], t, 0.6, CH[name][0], 56); s.note(st['bas'], t, d, CH[name][0], 60)
    for (t, d, name), top in zip(light, (V('D5', 'F5', 'A5'), V('D5', 'F5', 'A5'), V('C#5', 'E5', 'A5'))):
        s.chord(st['vln'], t, d, top, 54)
    for inst, v in (('str', 100), ('ooh', 95), ('vln', 90), ('flt', 100), ('bas', 92)):
        s.ramp(st[inst], 11, t0 + end - 1.6, t0 + end, v, 0)


def vision(st, t0):
    """ADAPTED (act12 80.9 s: the vision; longer, under the Keeper's k07): the voices hold Dm -> Ebmaj7 -> Asus, the
    DRAGON motif creeps in the basses, trombone and low harp, the flute's D fades; it stays open on A."""
    s, BV = st.s, 2.0
    st.expr(t0, {'ooh': 95, 'str': 72, 'bas': 92, 'tbn': 100, 'flt': 80})
    vis = [(t0, BV, 'Dm', V('D4', 'F4', 'A4', 'D5')), (t0 + BV, BV, 'Ebmaj7', V('Eb4', 'G4', 'Bb4', 'D5')),
           (t0 + 2 * BV, 6.0, 'Asus', V('E4', 'A4', 'D5'))]
    for t, d, name, voices in vis:
        s.chord(st['ooh'], t, d, voices, 62)
        s.chord(st['str'], t, d, [P(CH[name][0]) + 12, P(CH[name][0]) + 19], 46)
    for ch, v in (('bas', 60), ('tbn', 54)):
        s.line(st[ch], t0, [('D2', BV), ('Eb2', BV), ('A1', 5.8)], v, human=0.0)
    for k, n in enumerate(('D2', 'Eb2', 'A1')):
        s.note(st['harp'], t0 + k * BV, 3.0, n, 56)
    s.note(st['flt'], t0, 3.6, 'D5', 62, legato=1.0)
    s.ramp(st['flt'], 11, t0 + 0.5, t0 + 3.6, 80, 30)
    for inst, v in (('ooh', 95), ('str', 72), ('bas', 92), ('tbn', 100)):
        s.ramp(st[inst], 11, t0 + 7.0, t0 + 9.9, v, 0)


# ============================================================================================== ACT II (96 bpm)
CLIMB_BARS = whole(['Dm', 'C/E', 'F', 'Gm7', 'A', 'Bb', 'C', 'A7'])


def climb(st, t0):
    """ADAPTED (act12's climb, 6 bars -> a loop of 8 at 96 bpm): the bass rises an octave (D E F G A Bb C, A7 back to D);
    pizzicato and the harp's ostinato throughout, strings from bar 2, the flute's line, cello, violins, voices; a
    humanized timpani roll at the turn."""
    s, B, bar = st.s, bt(96), 4 * bt(96)
    L = lambda i: t0 + i * bar  # noqa: E731
    ch = chart(t0, 96, CLIMB_BARS)
    st.expr(t0, {'piz': 100, 'harp': 100, 'str': 60, 'flt': 86, 'clo': 80, 'vtr': 30, 'ooh': 40, 'bas': 92})
    piz = {'Dm': V('D2', 'A2', 'D3', 'A2'), 'C/E': V('E2', 'G2', 'C3', 'G2'), 'F': V('F2', 'C3', 'F3', 'C3'),
           'Gm7': V('G2', 'D3', 'G3', 'D3'), 'A': V('A2', 'E3', 'A3', 'E3'), 'Bb': V('Bb2', 'F3', 'Bb3', 'F3'),
           'C': V('C3', 'G3', 'C4', 'G3'), 'A7': V('A2', 'E3', 'G3', 'E3')}
    roots = {'Dm': ('D3', 3), 'C/E': ('C3', 4), 'F': ('F3', 4), 'Gm7': ('G3', 3), 'A': ('A2', 4), 'Bb': ('Bb2', 4),
             'C': ('C3', 4), 'A7': ('A2', 4)}
    for n, (t, d, name) in enumerate(ch):
        pv = n / 7.0
        for q, p in enumerate(piz[name]):
            s.note(st['piz'], t + q * B, 0.5, p, 58 + int(14 * pv) + (6 if q == 0 else 0))
        r, third = P(roots[name][0]), roots[name][1]
        pat = [r, r + 7, r + 12, r + 12 + third, r + 19, r + 24, r + 19, r + 12 + third]
        for k in range(8):
            s.note(st['harp'], t + k * B / 2, 1.2, pat[k], 42 + int(12 * pv) + (6 if k % 4 == 0 else 0), human=0.006)
    s.ramp(st['str'], 11, L(1), L(8) - 0.1, 60, 90, per_beat=6)
    c.pads(s, st['str'], ch[1:], 50)
    s.ramp(st['flt'], 11, L(2), L(8) - 0.1, 86, 98, per_beat=6)
    mel(s, st['flt'], L(2), 96, [('A4', 1), ('C5', 1), ('F5', 2), ('Bb4', 1), ('D5', 1), ('G5', 1.5), ('F5', .5),
                                 ('C#5', 1), ('E5', 1), ('A5', 2), ('Bb5', 2), ('A5', 1), ('F5', 1),
                                 ('E5', 1), ('G5', 1), ('C6', 2), ('A5', 2), ('G5', 1), ('E5', 1)], 64)
    s.ramp(st['clo'], 11, L(3), L(8) - 0.1, 80, 94, per_beat=6)
    mel(s, st['clo'], L(3), 96, [('G3', 4), ('A3', 4), ('Bb3', 4), ('C4', 4), ('C#4', 2), ('E4', 2)], 72, legato=1.0)
    s.ramp(st['vtr'], 11, L(3), L(8) - 0.1, 30, 84, per_beat=6)
    for (t, d, name), top in zip(ch[3:], (V('D5', 'F5'), V('C#5', 'E5'), V('D5', 'F5'), V('E5', 'G5'), V('E5', 'G5'))):
        s.chord(st['vtr'], t, d, top, 50)
    s.ramp(st['ooh'], 11, L(4), L(8) - 0.1, 40, 74, per_beat=6)
    for t, d, name in ch[4:]:
        s.chord(st['ooh'], t, d, [p + 12 for p in CH[name][1]], 50)
    c.basses(s, st['bas'], ch[3:], 56)
    s.note(st['tmp'], L(4), 1.2, 'A1', 58, human=0.004); s.note(st['tmp'], L(4) + 2 * B, 1.0, 'A1', 48, human=0.004)
    troll(s, st['tmp'], L(7) + 1.5 * B, L(8) - 0.04, 'A1', 22, 56)


GATE_BARS = [[(0, 4, 'Dm9')], [(0, 4, 'Bbmaj7')], [(0, 4, 'Gm6')], [(0, 3, 'Asus'), (3, 1, 'A')]] * 2


def gate_key(st, t0):
    """ADAPTED + NEW SECOND HALF (act12's gate key, a loop of 8 bars at 96 bpm): violin pizzicato on tiptoe, the harp
    anchors the bass, the celesta asks its questions; in the second half the flute answers them."""
    s, B, bar = st.s, bt(96), 4 * bt(96)
    L = lambda i: t0 + i * bar  # noqa: E731
    ch = chart(t0, 96, GATE_BARS)
    st.expr(t0, {'vpz': 100, 'harp': 100, 'str': 60, 'flt': 84, 'cel': 100})
    tip = {'Dm9': ('D4', 3), 'Bbmaj7': ('Bb3', 4), 'Gm6': ('G3', 3), 'Asus': ('A3', 5), 'A': ('A3', 4)}
    for t, d, name in ch:
        r, third = P(tip[name][0]), tip[name][1]
        for off, p, v in ((0, r, 58), (1, r + 7, 50), (1.5, r + 12, 54), (2.5, r + 7, 50), (3, r + third, 52)):
            if off * B < d - 0.01:
                s.note(st['vpz'], t + off * B, 0.3, p, v, human=0.004)
        s.note(st['harp'], t, 2.0, P(CH[name][0]) + 12, 46)
    curious = [(None, 1), ('D5', .5), ('A5', .5), ('G5', .25), ('F5', .25), ('E5', .5), (None, 1),
               (None, 1), ('D5', .5), ('F5', .5), ('A5', .5), ('Bb5', .5), ('A5', 1),
               (None, .5), ('G5', .5), ('Bb5', .5), ('D6', .5), ('E6', 1.5), (None, .5),
               ('E5', .5), ('D5', .5), ('E5', .5), ('A5', .5), ('D6', 1), ('C#6', 1)]
    mel(s, st['cel'], L(0), 96, curious, 60, legato=0.9)
    answer = [(None, 1), ('A4', .5), ('D5', .5), ('E5', 1), ('F5', 1), ('F5', 1), ('D5', 1), ('A4', 2),
              ('G4', 1), ('Bb4', 1), ('E5', 2), ('D5', 3), ('C#5', 1)]
    mel(s, st['flt'], L(4), 96, answer, 58)
    s.note(st['cel'], L(5) + 1.5 * B, 1.0, 'A5', 48, legato=1.0)
    s.note(st['cel'], L(7), 1.6, 'E6', 46, legato=1.0)
    for i0 in (2, 6):
        s.cc(st['str'], 11, 60, L(i0)); s.ramp(st['str'], 11, L(i0), L(i0 + 2) - 0.1, 60, 78, per_beat=6)
        c.pads(s, st['str'], [x for x in ch if L(i0) - 0.01 <= x[0] < L(i0 + 2) - 0.01], 44)


def gate_open(st, t0):
    """ADAPTED (act12 110.96 s: the gate opens): the C# resolves to D major: strings and voices, the celesta, a gliss,
    the glock; faded within two seconds (the gate's own sounds and the silence follow)."""
    s = st.s
    st.expr(t0, {'str': 78, 'ooh': 70, 'harp': 100})
    s.chord(st['str'], t0, 1.8, V('D3', 'A3', 'D4', 'F#4'), 46)
    s.ramp(st['str'], 11, t0 + 0.4, t0 + 1.9, 78, 0, per_beat=10)
    s.ramp(st['ooh'], 11, t0 + 0.3, t0 + 1.9, 70, 0, per_beat=10)
    s.chord(st['ooh'], t0, 1.8, V('D4', 'F#4', 'A4'), 44)
    s.note(st['cel'], t0, 0.6, 'D6', 62, legato=1.0)
    top = gliss(s, st['harp'], t0, ['D', 'F#', 'A'], 'D3', 'D6', 50)
    for off, n, d in ((0.60, 'A5', 0.3), (0.82, 'F#6', 1.2)):
        s.note(st['cel'], t0 + off, d, n, 62, legato=1.0)
    s.note(st['glk'], top, 1.5, 'A6', 34)


# ======================================================================================== the Keeper's pads (NEW)
def keeper_yard(st, t0):
    """NEW: under the Keeper's k08 in the yard ("This is where I fell..."): a dark low pad, celli tremolo and voices on D
    with the dragon's Eb passing through, a harp toll; far off, the trombone begins the DRAGON motif as he ends."""
    s = st.s
    st.expr(t0, {'ctr': 20, 'ooh': 30, 'bas': 70, 'tbn': 60})
    s.chord(st['ctr'], t0, 8.6, V('D2', 'A2'), 70, legato=1.0)
    s.ramp(st['ctr'], 11, t0, t0 + 2.5, 20, 70); s.ramp(st['ctr'], 11, t0 + 6.5, t0 + 8.6, 70, 0)
    s.note(st['bas'], t0, 8.6, 'D2', 50)
    s.ramp(st['bas'], 11, t0 + 6.5, t0 + 8.6, 70, 0)
    for t, d, notes in ((0.2, 2.9, V('D4', 'F4', 'A4')), (3.1, 2.4, V('Eb4', 'G4', 'Bb4')), (5.5, 3.0, V('D4', 'F4', 'A4'))):
        s.chord(st['ooh'], t0 + t, d, notes, 50)
    s.ramp(st['ooh'], 11, t0 + 0.2, t0 + 2.5, 30, 56); s.ramp(st['ooh'], 11, t0 + 6.0, t0 + 8.5, 56, 0)
    s.note(st['harp'], t0, 3.5, 'D2', 46); s.note(st['harp'], t0 + 3.1, 3.5, 'Eb2', 42)
    s.note(st['harp'], t0 + 5.5, 3.5, 'D2', 44)
    s.line(st['tbn'], t0 + 6.2, [('D2', 1.2), ('Eb2', 1.2), ('A1', 2.0)], 48, human=0.0)
    s.ramp(st['tbn'], 11, t0 + 9.0, t0 + 10.4, 60, 0)


def keeper_pad(st, t0):
    """NEW: a soft pad under one of the Keeper's lines when no other music plays: Dm9 in the strings and voices, two
    harp notes; it swells in and fades out over nine seconds."""
    s = st.s
    st.expr(t0, {'str': 20, 'ooh': 20})
    s.chord(st['str'], t0, 9.0, V('D3', 'A3', 'E4', 'F4'), 50, legato=1.0)
    breathe(s, st['str'], t0, t0 + 9.0, 12, 62)
    s.chord(st['ooh'], t0 + 0.5, 8.3, V('A3', 'D4', 'E4'), 46, legato=1.0)
    breathe(s, st['ooh'], t0 + 0.5, t0 + 8.8, 12, 50)
    s.note(st['harp'], t0 + 0.3, 3.5, 'A5', 40); s.note(st['harp'], t0 + 4.0, 3.5, 'E6', 36)


# ============================================================================================ ACT III: the dragon
DRAGON = [('D2', 2), ('Eb2', 2), ('A1', 4)]


def hit(st, t, chord, vel, cym=57, bass=True):
    """fight.py's orchestral hit: brass, horns, choir, violins on the chord; tuba, trombone, basses, timpani, bass drum,
    one cymbal."""
    s = st.s
    b, mid = CH[chord]
    for ch, tr in (('brs', 0), ('hrn', 0), ('cho', 12), ('vln', 12)):
        s.chord(st[ch], t, 2.2, [p + tr for p in mid], vel)
    if bass:
        s.note(st['tub'], t, 2.5, b, vel); s.note(st['tbn'], t, 2.5, P(b) + 12, vel - 4); s.note(st['bas'], t, 3, b, vel)
    s.note(st['tmp'], t, 1.5, tpitch(chord), vel); s.note(st['cbd'], t, 3, 'C3', vel)
    if cym:
        s.note(st['dr'], t, 4, cym, vel - 6)


def boss_arrival(st, t0):
    """ADAPTED (fight.py 6.3 - 10.4 s, from the dragon's Arriving): a low tremolo swells, the DRAGON motif in the low
    brass and basses (horns an octave up, slow), a humanized timpani roll and a reverse cymbal peaking at 4.1 s (the
    landing: the hit is BossLand, played on the landing itself)."""
    s = st.s
    land = 4.1
    st.expr(t0, {'vtr': 50, 'tbn': 100, 'tub': 100, 'bas': 100, 'hrn': 100})
    s.ramp(st['vtr'], 11, t0, t0 + land, 50, 100, per_beat=10)
    s.chord(st['vtr'], t0, land + 0.3, V('D3', 'A3'), 70)
    s.ramp(st['vtr'], 11, t0 + land, t0 + land + 0.3, 100, 0, per_beat=20)
    for ch, tr, v in (('tbn', 0, 88), ('tub', 0, 84), ('bas', 0, 80), ('hrn', 12, 70)):
        s.line(st[ch], t0 + 0.1, [(n, d * 0.5) for n, d in DRAGON], v, tr=tr, human=0.0)
    troll(s, st['tmp'], t0 + 2.3, t0 + land - 0.05, 'D2', 30, 100)
    c.rcy(s, st['rcy'], t0 + land, 104)


def boss_land(st, t0):
    """ADAPTED (fight.py 10.4 s): the dragon lands: the hit on D minor with the Eb clash on top."""
    hit(st, t0, 'Dm', 112)
    st.s.chord(st['cho'], t0, 2.2, V('Eb5'), 90)


FIGHT_CH = ['Dm', 'Eb', 'Dm', 'A7', 'Dm', 'Eb', 'Bb', 'A7', 'Gm', 'Eb', 'Gm', 'A7', 'Bb', 'Eb', 'Gm6', 'A7']
FIGHT_BPM = 100


def fchart(t0):
    bl = 4 * bt(FIGHT_BPM)
    return [(t0 + i * bl, bl, n) for i, n in enumerate(FIGHT_CH)]


def third_of(name):
    return 3 if name.startswith('Dm') or name.startswith('Gm') else 4


def fight_base(st, t0):
    """NEW (on fight.py's groove, 16 bars at 100 bpm: Dm Eb Dm A7 | Dm Eb Bb A7 | Gm Eb Gm A7 | Bb Eb Gm6 A7): the
    harp's eighths (root, fifth, octave, ninth, tenth...), the celli's pulse, the basses, low voices."""
    s, e = st.s, 30 / FIGHT_BPM
    st.expr(t0, {'harp': 100, 'pul': 100, 'bas': 100, 'ooh': 100})
    for t, d, name in fchart(t0):
        r = P(CH[name][0]) + 12
        third = third_of(name)
        pat = [r, r + 7, r + 12, r + 14, r + 12 + third, r + 14, r + 12, r + 7]
        rp = r
        for i in range(int(round(d / e))):
            s.note(st['harp'], t + i * e, 1.1, pat[i % 8], 64 + (6 if i % 4 == 0 else 0), human=0.008)
            s.note(st['pul'], t + i * e, e * 0.8, rp if i % 8 != 7 else rp + 7, 66 + (10 if i % 4 == 0 else 0),
                   human=0.005, legato=1.0)
        s.note(st['bas'], t, d, CH[name][0], 74)
        s.chord(st['ooh'], t, d, [p + 12 for p in CH[name][1][1:]], 54)


def fight_pad(st, t0):
    """NEW: the breather layer: slow strings on the chords and a long violin line above them (the 3rds and 5ths); it
    carries the music between the phases, when the drums are out."""
    s = st.s
    st.expr(t0, {'str': 90, 'vln': 80})
    ch = fchart(t0)
    c.pads(s, st['str'], ch, 56)
    tops = {'Dm': 'F5', 'Eb': 'G5', 'A7': 'E5', 'Bb': 'F5', 'Gm': 'D5', 'Gm6': 'E5'}
    for i in range(0, 16, 2):
        t, d, name = ch[i]
        n2 = ch[i + 1][2]
        s.note(st['vln'], t, d, tops[name], 52)
        s.note(st['vln'], t + d, d, tops[n2], 50)
        breathe(s, st['vln'], t, t + 2 * d, 62, 90)


def fight_drums(st, t0):
    """ADAPTED (fight.py's taiko): the heartbeat on 1, 3 and the and of 4; the concert bass drum softly every other bar."""
    s, b = st.s, bt(FIGHT_BPM)
    lo, hi = P('G2'), P('D3')
    for i, (t, d, name) in enumerate(fchart(t0)):
        for off, k, f in ((0, lo, 1), (2, lo, .82), (3.5, hi, .6)):
            s.note(st['tai'], t + off * b, 1.2, k, 88 * f, human=0.004)
        if i % 2 == 0:
            s.note(st['cbd'], t, 1.5, 'C3', 66, human=0.004)


def fight_fire(st, t0):
    """ADAPTED (fight.py's FIRE phase): the horns hold the chords (long notes), the trombones answer with the DRAGON
    motif (bars 1, 5 and, a fifth lower, 9; bars 13-14 a long low swell)."""
    s = st.s
    st.expr(t0, {'hrn': 100, 'tbn': 100})
    ch = fchart(t0)
    for t, d, name in ch:
        s.chord(st['hrn'], t, d, CH[name][1][1:], 64)
    for i, tr in ((0, 0), (4, 0), (8, 5)):
        s.line(st['tbn'], ch[i][0], [(P(n) + tr, d * 0.6) for n, d in DRAGON], 84, human=0.0)
    s.note(st['tbn'], ch[12][0], 2 * ch[12][1], 'Bb1', 72)
    breathe(s, st['tbn'], ch[12][0], ch[14][0], 70, 100)


def fight_armour(st, t0):
    """ADAPTED (fight.py's ARMOUR phase): high violin tremolo on the chords, the timpani on 1 and 3 (single strokes)."""
    s, b = st.s, bt(FIGHT_BPM)
    st.expr(t0, {'vtr': 96})
    for t, d, name in fchart(t0):
        s.chord(st['vtr'], t, d, [p + 24 for p in CH[name][1][1:]], 80)
        r = tpitch(name)
        s.note(st['tmp'], t, 0.8, r, 102, human=0.006)
        s.note(st['tmp'], t + 2 * b, 0.8, r, 86, human=0.006)


def fight_dive(st, t0):
    """ADAPTED (fight.py's DIVE phase): the full taiko pattern with the bass drum, brass stabs, the choir's chords."""
    s, b = st.s, bt(FIGHT_BPM)
    lo, hi = P('G2'), P('D3')
    st.expr(t0, {'cho': 90, 'brs': 100})
    for i, (t, d, name) in enumerate(fchart(t0)):
        for off, k, f in ((0, lo, 1), (1, hi, .6), (1.5, hi, .7), (2, lo, .92), (3, hi, .7), (3.5, hi, .75), (3.75, hi, .8)):
            s.note(st['tai'], t + off * b, 1.2, k, 98 * f, human=0.004)
        s.note(st['cbd'], t, 1.5, 'C3', 84); s.note(st['cbd'], t + 2 * b, 1.5, 'C3', 74)
        s.chord(st['brs'], t, 0.5, CH[name][1], 90); s.chord(st['brs'], t + 1.5 * b, 0.4, CH[name][1], 82)
        s.chord(st['cho'], t, d, [p + 12 for p in CH[name][1]], 80 + (6 if i >= 14 else 0))
    ch = fchart(t0)
    s.ramp(st['cho'], 11, ch[14][0], ch[15][0] + ch[15][1] - 0.05, 90, 112, per_beat=6)


def fight_rage(st, t0):
    """NEW (RAGE: the same tempo, twice the motion): violins in sixteenths on the chord, the DRAGON motif in eighths in
    the trombones (D Eb A on each bar's root), the horns' long high notes, the high choir, taiko fills every 4 bars."""
    s, b = st.s, bt(FIGHT_BPM)
    st.expr(t0, {'spc': 100, 'tbn': 100, 'hrn': 100, 'cho': 90})
    for i, (t, d, name) in enumerate(fchart(t0)):
        r = P(CH[name][0]) + 24
        while r > P('F4'):
            r -= 12
        third = third_of(name)
        arp = [r, r + 7, r + 12, r + 12 + third, r + 19, r + 12 + third, r + 12, r + 7]
        for k in range(16):
            s.note(st['spc'], t + k * b / 4, b / 4, arp[k % 8] + 12, 66 + (10 if k % 4 == 0 else 0), human=0.004,
                   legato=0.55)
        root = P(CH[name][0])
        while root < P('C2'):
            root += 12
        for off, p in ((0, root), (0.5, root + 1), (1, root - 5), (2, root), (2.5, root + 1), (3, root - 5)):
            s.note(st['tbn'], t + off * b, 0.5 * b if off % 1 else 0.9 * b, p, 86, human=0.004)
        s.chord(st['hrn'], t, d, [p + 12 for p in CH[name][1][-2:]], 72)
        s.chord(st['cho'], t, d, [P(CH[name][0]) + 36, P(CH[name][0]) + 43], 70)
        if i % 4 == 3:
            for off, k, f in ((3.0, 'D3', .7), (3.25, 'D3', .76), (3.5, 'G2', .86), (3.75, 'G2', .96)):
                s.note(st['tai'], t + off * b, 1.0, k, 100 * f, human=0.005)


FIGHT_STEMS = [('Base', fight_base), ('Pad', fight_pad), ('Drums', fight_drums), ('Fire', fight_fire),
               ('Armour', fight_armour), ('Dive', fight_dive), ('Rage', fight_rage)]

def finale(st, t0):
    """ADAPTED + NEW (fight.py's portcullis, as a loop of 16 bars at 100 bpm): the choir and the violins sing the main
    theme over Dm C Bb A | Dm Gm7 Gm6 A7 Dm, then the rising THEME_UP; the horns hold the harmony (long notes, never the
    tune), the harp's eighths, brass chords, basses, timpani and taiko; a humanized roll at the turn."""
    s, b = st.s, bt(FIGHT_BPM)
    bl = 4 * b
    st.expr(t0, {'cho': 96, 'vln': 90, 'hrn': 100, 'harp': 100, 'brs': 100, 'bas': 100, 'tub': 100, 'str': 90})
    chs = []
    for half in range(2):
        for bt_, d, n in c.flat(c.THEME_CH, 0):
            chs.append((t0 + half * 8 * bl + bt_ * b, d * b, n))
    for half, tune in ((0, THEME), (1, THEME_UP)):
        a = t0 + half * 8 * bl
        s.line(st['cho'], a, [(n, d * b) for n, d in tune], 92 + 4 * half, human=0.0)
        s.line(st['vln'], a, [(n, d * b) for n, d in tune], 86 + 4 * half, tr=12, human=0.0)
    e = 30 / FIGHT_BPM
    for t, d, name in chs:
        half = 1 if t >= t0 + 8 * bl - 0.01 else 0
        s.chord(st['hrn'], t, d, CH[name][1][1:], 72 + 4 * half)
        s.chord(st['brs'], t, d * 0.9, CH[name][1], 68 + 14 * half)
        s.chord(st['str'], t, d, CH[name][1], 52)
        s.note(st['bas'], t, d, CH[name][0], 86); s.note(st['tub'], t, d, CH[name][0], 76 + 6 * half)
        r = P(CH[name][0]) + 12
        third = third_of(name)
        pat = [r, r + 7, r + 12, r + 14, r + 12 + third, r + 14, r + 12, r + 7]
        for i in range(int(round(d / e))):
            s.note(st['harp'], t + i * e, 1.1, pat[i % 8], 66 + (6 if i % 4 == 0 else 0), human=0.008)
        s.note(st['tmp'], t, 0.8, tpitch(name), 92 + 6 * half, human=0.006)
    for i in range(16):
        t = t0 + i * bl
        hits = ((0, 'G2', 1), (2, 'G2', .86)) if i < 8 else ((0, 'G2', 1), (1.5, 'D3', .7), (2, 'G2', .9), (3, 'D3', .72), (3.5, 'D3', .78))
        for off, k, f in hits:
            s.note(st['tai'], t + off * b, 1.2, k, 94 * f, human=0.004)
        if i >= 8 and i % 2 == 0:
            s.note(st['cbd'], t, 1.5, 'C3', 80)
    troll(s, st['tmp'], t0 + 15 * bl + 1.5 * b, t0 + 16 * bl - 0.04, 'A1', 46, 104)


def hit_small(st, t0):
    """NEW: the dragon is hurt (a breath turned back, a plate, a blinding): an unpitched impact (taiko flam, bass drum,
    a short timpani stroke), so it sits on any bar of the fight."""
    s = st.s
    s.note(st['tai'], t0, 1.4, 'D3', 92); s.note(st['tai'], t0 + 0.03, 1.4, 'G2', 104)
    s.note(st['cbd'], t0, 2.0, 'C3', 96); s.note(st['tmp'], t0, 0.8, 'D2', 84)


def crash(st, t0):
    """ADAPTED (fight.py 42.9 s): it falls: the hit on Bb, a low tremolo and a fading timpani rumble while it lies there."""
    s = st.s
    hit(st, t0, 'Bb', 116, cym=59)
    st.expr(t0, {'ctr': 100})
    s.chord(st['ctr'], t0, 2.0, V('D2', 'A2', 'D3'), 76)
    s.ramp(st['ctr'], 11, t0 + 1.2, t0 + 2.0, 100, 0, per_beat=20)
    troll(s, st['tmp'], t0 + 0.4, t0 + 2.0, 'D2', 90, 40)


def slam_swell(st, t0):
    """ADAPTED (fight.py's lead into the slam): a reverse cymbal and a timpani roll grow for 1.7 s (the portcullis falls)."""
    troll(st.s, st['tmp'], t0 + 0.4, t0 + 1.65, 'A1', 50, 112)
    c.rcy(st.s, st['rcy'], t0 + 1.7, 110)


def slam(st, t0):
    """ADAPTED (fight.py 54.0 s): the portcullis comes down: the biggest hit, on D minor; it rings and stops."""
    hit(st, t0, 'Dm', 124, cym=59)


def lament(st, t0):
    """ADAPTED (fight.py 55.3 s): the dragon dies: a solo cello plays the theme's opening slowly (58 bpm) over a low
    string pedal, which fades."""
    s = st.s
    st.expr(t0, {'str': 40, 'clo': 100})
    s.ramp(st['str'], 11, t0, t0 + 2.0, 40, 78, per_beat=10); s.ramp(st['str'], 11, t0 + 7.0, t0 + 11.0, 78, 0, per_beat=10)
    s.chord(st['str'], t0, 4.2, V('D2', 'A2', 'F3'), 58); s.chord(st['str'], t0 + 4.2, 2.2, V('C2', 'G2', 'E3'), 54)
    s.chord(st['str'], t0 + 6.4, 4.6, V('D2', 'A2', 'D3'), 54)
    lb = 60 / 58
    s.line(st['clo'], t0 + 0.2, [(n, d * lb) for n, d in THEME[:7]] + [('D3', 4.5)], 84, tr=-12, human=0.0, legato=1.0)
    s.ramp(st['clo'], 11, t0 + 10.5, t0 + 13.0, 100, 0, per_beat=10)


def cave(st, t0):
    """ADAPTED + NEW (fight.py's cave, as a loop of 8 bars at 60 bpm): near silence: a low string pedal that breathes,
    high harp notes far apart, the low flute's two phrases, a few soft celesta drops."""
    s, bar = st.s, 4.0
    st.expr(t0, {'str': 30, 'flt': 80})
    for k in range(4):
        a = t0 + k * 8.0
        s.chord(st['str'], a, 8.0, V('D2', 'A2'), 46, legato=0.99)
        breathe(s, st['str'], a, a + 8.0, 26, 48)
    for t, n, v in ((0.4, 'A5', 42), (5.9, 'D6', 40), (11.4, 'F5', 42), (16.8, 'E6', 38), (21.6, 'A5', 40),
                    (26.5, 'D6', 38), (30.2, 'C6', 34)):
        s.note(st['harp'], t0 + t, 3.0, n, v)
    s.line(st['flt'], t0 + 4.8, [('D4', 1.5), ('E4', 0.8), ('F4', 2.4)], 52, human=0.0)
    s.line(st['flt'], t0 + 20.4, [('A4', 1.5), ('G4', 0.8), ('F4', 1.2), ('E4', 2.6)], 50, human=0.0)
    for t, n, v in ((9.0, 'A6', 30), (14.5, 'E6', 28), (25.0, 'F6', 28)):
        s.note(st['cel'], t0 + t, 1.4, n, v, legato=1.0)


def dawn(st, t0):
    """ADAPTED (fight.py 74.3 - 89.3 s, from the final crystal's spell): the light in D major, everyone, the harp sweeps
    up; the dawn: the theme in D major on the horn (72 bpm, slow) with the violins an octave up over D | A/C#; then
    quiet D major, the harp and the flute's last word."""
    s = st.s
    dm = CH['D']
    T_DAWN = 3.01
    st.expr(t0, {'cho': 112, 'vln': 110, 'hrn': 110, 'ooh': 100, 'str': 118, 'bas': 100, 'flt': 90})
    for ch, notes, v in (('cho', [p + 12 for p in dm[1]], 96), ('vln', [p + 12 for p in dm[1]] + [P('A5')], 92),
                         ('hrn', dm[1][1:], 86), ('ooh', [p + 12 for p in dm[1]], 76)):
        s.chord(st[ch], t0, T_DAWN + 0.3, notes, v)
    s.ramp(st['str'], 11, t0, t0 + T_DAWN, 118, 90, per_beat=10); s.chord(st['str'], t0, T_DAWN + 0.3, dm[1], 76)
    s.note(st['bas'], t0, T_DAWN + 0.3, 'D2', 84); s.note(st['tmp'], t0, 1.5, 'D2', 100)
    s.note(st['dr'], t0, 4, 57, 86)
    for j, p in enumerate(V('D3', 'F#3', 'A3', 'D4', 'F#4', 'A4', 'D5', 'F#5', 'A5', 'D6', 'F#6')):
        s.note(st['harp'], t0 + j * 0.07, 3, p, 70)
    db = 60 / 72
    a = t0 + T_DAWN
    for ch, tr, v in (('hrn', 0, 96), ('vln', 12, 84)):
        s.line(st[ch], a, [(n, d * db) for n, d in THEME_MAJ] + [('D4', 3.2)], v, tr=tr, human=0.0)
    for t, d, name in ((a, 4 * db, 'D'), (a + 4 * db, 4 * db, 'A/C#')):
        s.chord(st['str'], t, d, CH[name][1], 70); s.note(st['bas'], t, d, CH[name][0], 76)
        s.chord(st['cho'], t, d, [p + 12 for p in CH[name][1]], 78)
        c.harp(s, st['harp'], [(t, d, name)], 58, step=db / 2)
    end = a + 8 * db
    tail = 7.5
    s.chord(st['str'], end, tail, CH['D'][1], 62); s.ramp(st['str'], 11, end, end + tail, 90, 20, per_beat=10)
    s.chord(st['cho'], end, tail, V('D4', 'F#4', 'A4', 'D5'), 66); s.ramp(st['cho'], 11, end, end + tail, 100, 15, per_beat=10)
    s.note(st['bas'], end, tail, 'D2', 66)
    c.harp(s, st['harp'], [(end, tail, 'D')], 50, step=db / 2)
    s.line(st['flt'], end + 0.6, [('A5', 1.2), ('F#5', 1.2), ('D5', 3.4)], 56, human=0.0)
    s.note(st['tmp'], end, 1.5, 'D2', 60)


END_BARS = [[(0, 4, 'D')], [(0, 4, 'Bm')], [(0, 4, 'G')], [(0, 4, 'A')], [(0, 4, 'D/F#')], [(0, 4, 'G')],
            [(0, 4, 'Em7')], [(0, 2, 'Asus'), (2, 2, 'A')]]
END_BPM = 75


def end_screen(st, t0):
    """NEW (the end screen, a loop of 8 bars at 75 bpm): D major and at peace: the theme's head turned major on the
    flute, the cello's answer, the harp's eighths, strings and voices, a celesta sparkle."""
    s, B, bar = st.s, bt(END_BPM), 4 * bt(END_BPM)
    L = lambda i: t0 + i * bar  # noqa: E731
    ch = chart(t0, END_BPM, END_BARS)
    st.expr(t0, {'str': 70, 'ooh': 55, 'harp': 100, 'piz': 100, 'flt': 84, 'clo': 84})
    c.pads(s, st['str'], ch, 46)
    c.pads(s, st['ooh'], ch, 40, tr=12)
    breathe(s, st['ooh'], L(0), L(4), 40, 60); breathe(s, st['ooh'], L(4), L(8), 40, 60)
    c.harp(s, st['harp'], ch, 40, step=B / 2, ring=2.0)
    for t, d, name in ch:
        s.note(st['piz'], t, 0.6, CH[name][0], 46)
    mel(s, st['flt'], L(0), END_BPM, [('D5', 2), ('A5', 1), ('G5', .5), ('F#5', .5), ('E5', 1.5), ('D5', .5), ('C#5', 2),
                                 ('B4', 1), ('D5', 1), ('G5', 2), ('F#5', 1), ('E5', 1), ('C#5', 2)], 58)
    mel(s, st['clo'], L(4), END_BPM, [('A3', 2), ('F#3', 2), ('G3', 1), ('B3', 1), ('D4', 2), ('E4', 2), ('D4', 1), ('B3', 1),
                                 ('A3', 2), ('C#4', 2)], 64, legato=1.0)
    s.note(st['cel'], L(1) + 2 * B, 1.6, 'F#6', 40, legato=1.0)
    s.note(st['cel'], L(5) + 2 * B, 1.6, 'D6', 38, legato=1.0)
    s.note(st['cel'], L(7) + 2 * B, 1.6, 'E6', 36, legato=1.0)


# ================================================================================================ the cue list
# (name, kind, bpm, bars, folder, stems [(stem, fn)], chord bars or None, target LUFS of the whole cue, note)
# kind: loop / layers (synced stems) / shot. NEW = written for the game; ADAPTED = from the mockups.
CUES = [
    ('ActI_Dark', 'loop', 64, 8, 'Loops', [('', act1_dark)], whole(['Dm'] * 8), -24, 'NEW'),
    ('ActI_Warm', 'loop', 64, 32, 'Loops', [('', act1_warm)], WARM_BARS, -21, 'ADAPTED + NEW'),
    ('YoungDragon', 'loop', 96, 8, 'Loops', [('', young_dragon)], whole(['Dm'] * 8), -17, 'ADAPTED'),
    ('CrystalWait', 'loop', 64, 8, 'Loops', [('', crystal_wait(False))],
     [[(0, 4, n)] for n in WAIT for _ in (0, 1)], -22, 'NEW'),
    ('Climb', 'loop', 96, 8, 'Loops', [('', climb)], CLIMB_BARS, -19, 'ADAPTED'),
    ('GateKey', 'loop', 96, 8, 'Loops', [('', gate_key)], GATE_BARS, -22, 'ADAPTED + NEW'),
    ('Fight', 'layers', FIGHT_BPM, 16, 'Layers', FIGHT_STEMS, whole(FIGHT_CH), -14, 'NEW + ADAPTED'),
    ('Finale', 'loop', FIGHT_BPM, 16, 'Layers', [('', finale)], c.THEME_CH * 2, -14, 'ADAPTED + NEW'),
    ('Cave', 'loop', 60, 8, 'Loops', [('', cave)], whole(['Dm'] * 8), -28, 'ADAPTED + NEW'),
    ('FinalWait', 'loop', 64, 8, 'Loops', [('', crystal_wait(True))],
     [[(0, 4, n)] for n in WAIT for _ in (0, 1)], -21, 'NEW'),
    ('EndScreen', 'loop', END_BPM, 8, 'Loops', [('', end_screen)], END_BARS, -21, 'NEW'),
] + [('Flourish_' + f, 'shot', 0, 0, 'Stingers', [('', flourish(f))], None, -20, 'ADAPTED') for f in FLOURISH] + [
    ('YoungHit', 'shot', 0, 0, 'Stingers', [('', young_hit)], None, -18, 'ADAPTED'),
    ('YoungFlee', 'shot', 0, 0, 'Stingers', [('', young_flee)], None, -19, 'ADAPTED'),
    ('CrystalBloom', 'shot', 0, 0, 'Stingers', [('', crystal_bloom)], None, -16, 'ADAPTED'),
    ('Vision', 'shot', 0, 0, 'Stingers', [('', vision)], None, -20, 'ADAPTED'),
    ('GateOpen', 'shot', 0, 0, 'Stingers', [('', gate_open)], None, -20, 'ADAPTED'),
    ('KeeperYard', 'shot', 0, 0, 'Stingers', [('', keeper_yard)], None, -25, 'NEW'),
    ('KeeperPad', 'shot', 0, 0, 'Stingers', [('', keeper_pad)], None, -26, 'NEW'),
    ('BossArrival', 'shot', 0, 0, 'Stingers', [('', boss_arrival)], None, -17, 'ADAPTED'),
    ('BossLand', 'shot', 0, 0, 'Stingers', [('', boss_land)], None, -13, 'ADAPTED'),
    ('HitSmall', 'shot', 0, 0, 'Stingers', [('', hit_small)], None, -17, 'NEW'),
    ('Crash', 'shot', 0, 0, 'Stingers', [('', crash)], None, -13, 'ADAPTED'),
    ('SlamSwell', 'shot', 0, 0, 'Stingers', [('', slam_swell)], None, -19, 'ADAPTED'),
    ('Slam', 'shot', 0, 0, 'Stingers', [('', slam)], None, -12, 'ADAPTED'),
    ('Lament', 'shot', 0, 0, 'Stingers', [('', lament)], None, -19, 'ADAPTED'),
    ('Dawn', 'shot', 0, 0, 'Stingers', [('', dawn)], None, -15, 'ADAPTED'),
]


# ================================================================================================ rendering
def biquad_highshelf(f0, gain_db, sr=SR, s_=1.0):
    a = 10 ** (gain_db / 40)
    w0 = 2 * np.pi * f0 / sr
    alpha = np.sin(w0) / 2 * np.sqrt((a + 1 / a) * (1 / s_ - 1) + 2)
    cw = np.cos(w0)
    b = [a * ((a + 1) + (a - 1) * cw + 2 * np.sqrt(a) * alpha), -2 * a * ((a - 1) + (a + 1) * cw),
         a * ((a + 1) + (a - 1) * cw - 2 * np.sqrt(a) * alpha)]
    aa = [(a + 1) - (a - 1) * cw + 2 * np.sqrt(a) * alpha, 2 * ((a - 1) - (a + 1) * cw),
          (a + 1) - (a - 1) * cw - 2 * np.sqrt(a) * alpha]
    return np.array(b) / aa[0], np.array(aa) / aa[0]


def biquad_lowpass(f0, q=0.707, sr=SR):
    w0 = 2 * np.pi * f0 / sr
    alpha = np.sin(w0) / (2 * q)
    cw = np.cos(w0)
    b = [(1 - cw) / 2, 1 - cw, (1 - cw) / 2]
    aa = [1 + alpha, -2 * cw, 1 - alpha]
    return np.array(b) / aa[0], np.array(aa) / aa[0]


def bell_filter(x):
    """render.sh's bell stem: the celesta's metallic ring above ~4.5 kHz down 15 dB, a gentle low-pass at 9 kHz."""
    b, a = biquad_highshelf(4500, -15)
    x = lfilter(b, a, x, axis=0)
    b, a = biquad_lowpass(9000)
    return lfilter(b, a, x, axis=0) * 0.95


def synth(sf, mid, wav):
    subprocess.run(['fluidsynth', '-ni', '-q', '-R', '1', '-C', '0', '-g', '0.5', '-r', str(SR), '-O', 'float', '-T', 'wav',
                    '-F', wav, '-o', 'synth.polyphony=1024', '-o', 'synth.reverb.room-size=0.78',
                    '-o', 'synth.reverb.damp=0.35', '-o', 'synth.reverb.width=1.0', '-o', 'synth.reverb.level=0.8',
                    sf, mid], check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    with warnings.catch_warnings():
        warnings.simplefilter('ignore')          # FluidSynth's float WAV has a 'fact' chunk scipy skips
        rate, x = wavfile.read(wav)
    assert rate == SR
    return x.astype(np.float64)


def render_stem(sf, tmp, name, fn, seed, loop_s):
    """One stem as a float array (n, 2). loop_s > 0: three identical passes, the middle one cut out: its start carries
    the first pass's reverb and ringing, its end the third pass's notes that begin a hair early (humanized timing)."""
    st = Stem(seed)
    passes = 3 if loop_s else 1
    for p in range(passes):
        st.s.rnd = random.Random(seed)
        fn(st, p * loop_s)
    bell = st.bell()
    allch = set(st.ch.values())
    parts = []
    for chans, filt in ((allch - bell, False), (allch & bell, True)):
        if not chans:
            continue
        mid = os.path.join(tmp, f'{name}{"-bell" if filt else ""}.mid')
        st.s.write(mid, tail_beats=6, channels=chans)
        x = synth(sf, mid, mid[:-4] + '.wav')
        parts.append(bell_filter(x) if filt else x)
    n = max(len(x) for x in parts)
    out = np.zeros((n, 2))
    for x in parts:
        out[:len(x)] += x
    if loop_s:
        a = int(round(loop_s * SR))
        assert len(out) >= 3 * a, (name, len(out), 3 * a)
        # the seam: what follows the cut in the render (the third pass's start) against the cut's own start, which a
        # loop plays there instead; equal to the float's precision when the passes are identical
        n = int(0.05 * SR)
        diff = np.max(np.abs(out[2 * a:2 * a + n] - out[a:a + n]))
        SEAMS[name] = 20 * np.log10(max(diff, 1e-12) / max(np.max(np.abs(out[a:2 * a])), 1e-12))
        out = out[a:2 * a]
    return out


SEAMS = {}


K1 = (np.array([1.53512485958697, -2.69169618940638, 1.19839281085285]), np.array([1, -1.69065929318241, 0.73248077421585]))
K2 = (np.array([1.0, -2.0, 1.0]), np.array([1, -1.99004745483398, 0.99007225036621]))


def lufs(x):
    """ITU-R BS.1770 integrated loudness (48 kHz, stereo)."""
    y = lfilter(*K1, x, axis=0)
    y = lfilter(*K2, y, axis=0)
    blk, hop = int(0.4 * SR), int(0.1 * SR)
    if len(y) < blk:
        y = np.pad(y, ((0, blk - len(y)), (0, 0)))
    ms = np.array([np.mean(y[i:i + blk] ** 2, axis=0).sum() for i in range(0, len(y) - blk + 1, hop)])
    ld = -0.691 + 10 * np.log10(np.maximum(ms, 1e-12))
    g = ms[ld > -70]
    if len(g) == 0:
        return -99.0
    rel = -0.691 + 10 * np.log10(g.mean()) - 10
    g2 = ms[(ld > -70) & (ld > rel)]
    return float(-0.691 + 10 * np.log10(g2.mean()))


def trim_tail(x, floor_db=-66):
    env = np.max(np.abs(x), axis=1)
    above = np.nonzero(env > 10 ** (floor_db / 20))[0]
    end = int(above[-1]) + int(0.05 * SR) if len(above) else len(x)
    x = x[:min(len(x), end)].copy()
    f = min(len(x), int(0.08 * SR))
    x[len(x) - f:] *= np.linspace(1, 0, f)[:, None]
    return x


def encode(x, path, q):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with tempfile.NamedTemporaryFile(suffix='.wav', delete=False) as f:
        tmpwav = f.name
    wavfile.write(tmpwav, SR, x.astype(np.float32))
    subprocess.run(['oggenc', '-Q', '-q', str(q), '-o', path, tmpwav], check=True)
    os.unlink(tmpwav)


def seam(path, expect):
    """Decodes the OGG (oggdec) and checks a loop: its length in samples, and the jump from its last sample to its
    first against the largest step inside it (the 'click' measure, as a ratio: about 1 or less is seamless)."""
    with tempfile.NamedTemporaryFile(suffix='.wav', delete=False) as f:
        wav = f.name
    subprocess.run(['oggdec', '-Q', '-o', wav, path], check=True)
    with warnings.catch_warnings():
        warnings.simplefilter('ignore')
        _, x = wavfile.read(wav)
    os.unlink(wav)
    x = x.astype(np.float64) / (32768.0 if x.dtype == np.int16 else 1.0)
    d2 = np.abs(np.diff(x, n=2, axis=0)).max(axis=1)        # second difference: a click shows as a spike
    j = np.concatenate([x[-2:], x[:2]])
    jump = np.abs(np.diff(j, n=2, axis=0)).max()
    return len(x), len(x) == expect, jump / max(np.percentile(d2, 99.9), 1e-9), x


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    ap = argparse.ArgumentParser()
    ap.add_argument('out')
    ap.add_argument('--sf', default=os.path.join(here, '..', 'downloads', 'musescore-general', 'MuseScore_General.sf2'))
    ap.add_argument('--only', default='')
    ap.add_argument('--wav', default='', help='also keep each cue as a WAV here (for listening and measuring)')
    ap.add_argument('--loop-q', type=float, default=4.0)
    ap.add_argument('--shot-q', type=float, default=5.0)
    a = ap.parse_args()
    only = {x for x in a.only.split(',') if x}
    lines = ['# Wizard Quest music cues (Tools/sound/music/cues.py writes this; QuestMusicBuilder reads it).',
             '# name | kind (loop, layers, shot) | bpm | bars | folder | stems | chord per beat ("-" for a shot)']
    report = []
    with tempfile.TemporaryDirectory() as tmp:
        for k, (name, kind, bpm, bars, folder, stems, chord_bars, target, note) in enumerate(CUES):
            loop_s = bars * 4 * 60.0 / bpm if kind != 'shot' else 0.0
            stem_names = [sn for sn, _ in stems]
            chords = ' '.join(per_beat(chord_bars)) if chord_bars else '-'
            if chord_bars:
                assert len(per_beat(chord_bars)) == bars * 4, (name, len(per_beat(chord_bars)))
            lines.append(' | '.join([name, kind, str(bpm), str(bars), folder, ','.join(s or name for s in stem_names), chords]))
            if only and name not in only:
                continue
            seed = 7000 + 31 * k
            xs = [render_stem(a.sf, tmp, f'{name}_{sn or "x"}', fn, seed + j, loop_s) for j, (sn, fn) in enumerate(stems)]
            if kind == 'shot':
                xs = [trim_tail(x) for x in xs]
            n = max(len(x) for x in xs)
            full = np.zeros((n, 2))
            for x in xs:
                full[:len(x)] += x
            l0 = lufs(full)
            peak0 = np.max(np.abs(full))
            gain_db = target - l0
            limit_db = -1.5 - 20 * np.log10(max(peak0, 1e-9))
            gdb = min(gain_db, limit_db)
            g = 10 ** (gdb / 20)
            for (sn, _), x in zip(stems, xs):
                fname = f'{name}_{sn}' if sn else name
                encode(x * g, os.path.join(a.out, folder, fname + '.ogg'), a.loop_q if kind != 'shot' else a.shot_q)
                if a.wav:
                    os.makedirs(a.wav, exist_ok=True)
                    wavfile.write(os.path.join(a.wav, fname + '.wav'), SR, (x * g).astype(np.float32))
            if a.wav and len(xs) > 1:
                wavfile.write(os.path.join(a.wav, name + '_ALL.wav'), SR, (full * g).astype(np.float32))
            if kind != 'shot':
                for (sn, _) in stems:
                    fname = f'{name}_{sn}' if sn else name
                    nsamp, ok, ratio, _ = seam(os.path.join(a.out, folder, fname + '.ogg'), int(round(loop_s * SR)))
                    print(f'   seam {fname}: {nsamp} samples ({"exact" if ok else "WRONG LENGTH"}); the loop against the '
                          f'render going on: {SEAMS[f"{name}_{sn or chr(120)}"]:.0f} dB under its peak; the step at the '
                          f'seam / the 99.9th percentile step inside: {ratio:.2f}', flush=True)
            lf = lufs(full * g)
            pk = 20 * np.log10(max(np.max(np.abs(full * g)), 1e-9))
            msg = (f'{name:14s} {kind:6s} {n / SR:6.2f} s  {lf:6.1f} LUFS (target {target}{", peak-limited" if limit_db < gain_db else ""})'
                   f'  peak {pk:5.1f} dBFS  {note}')
            print(msg, flush=True)
            report.append(msg)
    with open(os.path.join(a.out, 'QuestMusicCues.txt'), 'w') as f:
        f.write('\n'.join(lines) + '\n')


if __name__ == '__main__':
    main()
