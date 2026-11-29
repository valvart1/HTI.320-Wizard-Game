"""Labels the exported strokes and writes the dataset ml/data/strokes.jsonl.

Input: ml/work/segments_raw.jsonl, written by export_segments.sh (the bridge's 'segments' command:
every movement the real pipeline found in kinect/recordings/real/*.rec).

How the labels were made (November 2026): every stroke of every recording was looked at, as numbers
(inspect_strokes.py) and as front/side/top plots (inspect_strokes.py --plot), in timing order. The
result is the table REVIEWED below: for each stroke, what it contains, in order ("parts"), e.g.
"raise+circle+lower" = the arm raised from the rest pose, a circle, the arm lowered, all without a
pause. The label follows from the parts: a stroke that contains the recording's spell gets that spell,
everything else is "none". The current classifier's output was NOT used for labeling.

A spell drawn with short stops (session 3 drew most zigzags with a stop at each corner) is cut by the
segmenter into several strokes, "pieces". Each piece is "none" on its own (part "zigzag_piece"); the
table SPLIT_SPELLS says which pieces form one spell, and the dataset gets one extra record per such spell
with the pieces' frames joined (label = the spell, "joined" = the pieces' stroke numbers). The bridge
classifies such joins too (RecognizerOptions.JoinGap).

The script also checks every reviewed label against simple shape rules (proposed_label) and against
the stroke's start time, so a re-export with different stroke boundaries cannot silently get the old
labels: it stops and names the strokes to review again.

    ml/.venv/bin/python ml/labeling/label_strokes.py [INPUT ...] [--variant irtip] [--skip-unreviewed] [--out FILE]
    (default INPUT: ml/work/segments_raw.jsonl and the class exports that have a reviewed table, see below)

The class recordings (27 Nov 2026 and later, class_common.py): their strokes come from
export_class_segments.sh (ml/work/class/class-YYYYMMDD/segments.jsonl), are proposed by propose_labels.py and
reviewed into data/reviewed/class-YYYYMMDD.tsv (one row per stroke: file, stroke, start, end, parts, uncertain,
split, note; pieces of one spell share a split tag). That table is the class sessions' REVIEWED + SPLIT_SPELLS.
Each class person is one session (class_common.session_number: class-20261127/p01 -> 112701); their records also
get person, class_session, take, variant, hand, wand, ir_mode and export. Without class tables the output is exactly
the dataset of the first three sessions.
  --variant irtip    the class strokes of the --ir-tip export (segments.irtip.jsonl, reviewed tables
                     *.irtip.tsv) with the first three sessions as usual -> data/strokes.irtip.jsonl
  --skip-unreviewed  leave out class recordings that have no reviewed rows yet (default: stop)
"""
import argparse
import csv
import json
import sys
from collections import Counter, defaultdict
from pathlib import Path

from class_common import LABELED_GESTURES, is_class_file, person_of_file
from class_common import session_number as class_session_number
from strokes_common import ML_DIR, RAW_EXPORT, read_jsonl, session_of, summary, tracked_points

SPELLS = ("thrust", "circle", "zigzag", "swipe_up")
OUTPUT = ML_DIR / "data" / "strokes.jsonl"

# The recording sessions: the time stamp at the end of the file names (circle_165505.rec -> "165505")
# and the session's number, in the order they were recorded. A new session: add its stamp here.
SESSIONS = {
    "162804": 1,  # 11 Nov 2026, bare hand
    "192319": 2,  # 11 Nov 2026, bare hand, asked to start every spell from the chest
    "165505": 3,  # 19 Nov 2026, holding a paper wand
}


REVIEWED_DIR = ML_DIR / "data" / "reviewed"   # the class sessions' reviewed tables (propose_labels.py --accept)
CLASS_WORK = ML_DIR / "work" / "class"         # the class exports (export_class_segments.sh)
CLASS_FIELDS = ["person", "class_session", "take", "variant", "hand", "wand", "ir_mode", "export"]


def session_number(file):
    """The session number of a recording, from the time stamp in its name (a class person: class_common)."""
    if is_class_file(file):
        return class_session_number(*person_of_file(file))
    stamp = session_of(file)
    if stamp not in SESSIONS:
        raise SystemExit(f"{file}: unknown session '{stamp}'; add it to SESSIONS in label_strokes.py")
    return SESSIONS[stamp]

# What each part means:
#   thrust, circle, zigzag, swipe_up  the spell itself
#   raise     the arm comes up from the rest pose (hanging arm) into position
#   lower     the arm goes down into the rest pose
#   return    the wand comes back to the ready position after a spell without going to rest
#             (a thrust pulled back, the arm coming down from a swipe up to the chest)
#   adjust    a small move of the wand in front of the body (getting into the start position)
#   fidget    a small move with the arm hanging
#   move      other natural movement (idle recordings)
#   walk_out  the player walking out of view (empty recordings)
#   zigzag_piece  part of a zigzag that the segmenter cut off at a stop in a corner (see SPLIT_SPELLS)
#
# REVIEWED[file] = [(start seconds, parts, uncertain, note), ...] in stroke order.
REVIEWED = {
    "circle_162804.rec": [
        (0.50, "raise", False, ""),
        (1.30, "circle", False, "a few hand-joint jumps at the top"),
        (5.07, "lower", False, ""),
        (6.00, "raise+circle+lower", False, ""),
        (10.20, "raise", False, ""),
        (11.13, "circle", False, ""),
        (13.60, "lower", False, ""),
        (14.73, "raise", False, ""),
        (15.70, "circle+lower", False, ""),
        (18.60, "raise", False, ""),
        (19.53, "circle", False, ""),
        (21.90, "lower", False, ""),
    ],
    "circle_192319.rec": [
        (2.23, "adjust", False, "0.4 m arc in front of the chest before the first circle"),
        (3.33, "adjust", False, "wand moved down 0.45 m to the start of the first circle"),
        (4.27, "circle", False, "starts with a short move up from below"),
        (7.97, "circle", False, ""),
        (11.83, "circle", False, ""),
        (14.90, "circle", False, ""),
        (18.03, "circle", False, "small circle (0.5 m)"),
        (20.27, "circle", False, "big circle (1.4 m wide)"),
        (23.23, "circle+circle", True,
         "about two circles (1.5-2 loops) drawn without a pause; the segmenter failed it with too_long (4 s)"),
        (29.47, "circle+lower", False, ""),
    ],
    "swipe_up_162804.rec": [
        (0.57, "swipe_up+lower", False,
         "swipe up, held high (hand-joint glitches kept it moving), then lowered, all in one stroke"),
        (3.73, "raise+swipe_up", False, ""),
        (5.10, "lower", False, ""),
        (7.57, "raise+swipe_up", False, ""),
        (8.87, "lower", False, ""),
        (10.60, "raise+swipe_up", False, ""),
        (11.67, "lower", False, ""),
        (13.07, "raise", False, "raised to the chest only"),
        (13.73, "swipe_up", False, ""),
        (14.73, "lower", False, ""),
        (16.53, "raise+swipe_up", False, ""),
        (17.90, "lower", False, ""),
        (19.03, "fidget", False, ""),
    ],
    "swipe_up_192319.rec": [
        (1.67, "adjust", False, "the arm is already up when the player is found: an earlier swipe up is not in the data"),
        (3.07, "return", False, ""),
        (5.23, "swipe_up", False, "this session's style: dips down and forward, then sweeps up and back"),
        (6.80, "return", False, ""),
        (8.83, "swipe_up+return", False, "held at the top only briefly, then down to the chest"),
        (11.93, "swipe_up", False, ""),
        (14.63, "return", False, ""),
        (16.47, "swipe_up", False, ""),
        (18.57, "return", False, ""),
        (20.03, "swipe_up", False, ""),
        (22.40, "return", False, ""),
        (23.90, "swipe_up", False, ""),
        (26.10, "return", False, ""),
        (27.90, "swipe_up", False, ""),
        (29.73, "return", False, ""),
        (31.37, "swipe_up", False, ""),
        (33.70, "lower", False, "from the top down to the rest pose"),
    ],
    "thrust_162804.rec": [
        (0.67, "thrust+return", False, ""),
        (2.83, "thrust+return", False, ""),
        (5.93, "thrust+return", False, "extra wiggle while pulling back"),
        (8.70, "thrust", False, ""),
        (9.50, "return", False, ""),
        (11.73, "thrust+return", False, ""),
        (14.50, "thrust+return", False, "the Kinect lost the hand at the end (segmenter: lost_tracking)"),
        (16.50, "lower", False, ""),
    ],
    "thrust_192319.rec": [
        (2.17, "raise+thrust+return", False, ""),
        (4.37, "lower", False, ""),
        (6.23, "raise+thrust+return+lower", False, ""),
        (10.00, "raise+thrust+return", False, ""),
        (13.60, "thrust+return", False, ""),
        (16.17, "thrust", False, ""),
        (17.07, "return", False, ""),
        (19.00, "thrust", False, ""),
        (19.87, "return", False, ""),
        (21.90, "thrust", False, ""),
        (22.77, "return", False, ""),
        (24.50, "thrust", False, ""),
        (25.47, "return", False, ""),
        (26.53, "lower", False, ""),
        (27.87, "raise+thrust", False, ""),
        (29.47, "return", False, ""),
        (31.03, "thrust", False, ""),
        (32.70, "return+lower", False, ""),
    ],
    "zigzag_162804.rec": [
        (0.50, "raise", False, "raised to the upper left, where the zigzag starts"),
        (1.30, "zigzag", False, ""),
        (2.87, "lower", False, ""),
        (4.77, "raise+zigzag", False, ""),
        (7.43, "lower", False, ""),
        (9.17, "raise+zigzag", False, ""),
        (11.50, "lower", False, ""),
        (12.83, "raise+zigzag", False, ""),
        (15.13, "lower", False, ""),
        (16.30, "raise+zigzag", False, ""),
        (19.13, "lower", False, ""),
    ],
    "zigzag_192319.rec": [
        (2.10, "lower", False, ""),
        (4.47, "raise+zigzag+lower", False, ""),
        (9.93, "raise+zigzag+lower", False, ""),
        (14.47, "raise+zigzag+lower", False, ""),
        (19.43, "raise+zigzag+lower", False, ""),
        (23.00, "raise+zigzag+lower", False, ""),
        (27.80, "raise+zigzag+lower", False, ""),
        (32.83, "raise+zigzag+lower", False, ""),
        (36.53, "raise+zigzag+lower", False, ""),
        (41.43, "raise+zigzag", False, ""),
        (44.33, "lower", False, ""),
    ],
    # Recordings without spells: every stroke is "none" whatever it looks like.
    "empty_162804.rec": [
        (4.93, "walk_out", False, "arm lowered while walking out of view (lost_tracking)"),
        (9.87, "walk_out", False, "lost_tracking"),
    ],
    "empty_192319.rec": [],
    "idle_162804.rec": [
        (3.57, "raise", False, "raised above the head"),
        (6.47, "lower", False, ""),
        (15.47, "fidget", False, ""),
    ],
    "idle_192319.rec": [
        (2.37, "move+lower", False, "arm high at the start, moved around, then lowered"),
        (6.23, "raise", False, "raised straight up above the shoulders: looks like a swipe up"),
        (9.17, "lower", False, ""),
        (12.37, "fidget", False, ""),
        (18.67, "fidget", False, ""),
        (22.17, "fidget", False, ""),
    ],
    "raise_192319.rec": [
        (2.57, "lower", False, "the arm is already up when the player is found: the first raise is not in the data"),
        (4.70, "raise", False, ""),
        (6.67, "lower", False, ""),
        (8.70, "raise", False, ""),
        (10.57, "lower", False, ""),
        (12.23, "raise", False, ""),
        (13.70, "lower", False, ""),
        (16.03, "raise", False, ""),
        (17.50, "lower", False, ""),
        (19.50, "raise", False, ""),
        (21.10, "lower", False, ""),
        (22.97, "raise", False, ""),
        (24.80, "lower", False, ""),
        (26.97, "raise", False, ""),
        (29.23, "lower", False, ""),
    ],
    # Session 3 (19 Nov 2026, the same student holding a paper wand). The gestures are smaller and more
    # careful than in sessions 1 and 2; between the spells the wand mostly stays in front of the body.
    "circle_165505.rec": [
        (0.70, "circle", False, "the wand stays up between the circles: no raise or lowering strokes in this recording"),
        (4.33, "circle", False, ""),
        (8.43, "circle", False, ""),
        (12.73, "circle", False, ""),
        (17.17, "circle", False, ""),
        (21.03, "circle", False, "small circle (0.2 m wide, 0.3 m high)"),
        (24.47, "circle", False, ""),
        (28.77, "circle", False, ""),
        (32.90, "circle", False, "small circle (0.2 m wide, 0.3 m high)"),
        (36.70, "circle", False, ""),
        (41.13, "circle", False, "small circle (0.3 m wide, 0.4 m high)"),
        (44.90, "circle", False, ""),
        (48.40, "circle", False, ""),
        (52.70, "circle", False, ""),
        (57.20, "circle", False, ""),
    ],
    "empty_165505.rec": [],
    "idle_165505.rec": [
        (5.17, "fidget", False, "the hanging arm swung forward and back twice"),
        (7.70, "fidget", False, ""),
        (24.93, "fidget", False, "hand-joint jump with the arm down (lost_tracking)"),
    ],
    "raise_165505.rec": [
        (0.50, "raise", False, "9 raises from the hanging arm to chest height (tip at y = 0.0 m), each lowered right after"),
        (1.73, "lower", False, ""),
        (2.97, "raise", False, ""),
        (4.30, "lower", False, ""),
        (5.80, "raise", False, ""),
        (7.23, "lower", False, ""),
        (8.57, "raise", False, ""),
        (10.17, "lower", False, ""),
        (11.43, "raise", False, ""),
        (12.87, "lower", False, ""),
        (14.23, "raise", False, ""),
        (15.63, "lower", False, ""),
        (17.00, "raise", False, ""),
        (18.30, "lower", False, ""),
        (19.70, "raise", False, ""),
        (21.20, "lower", False, ""),
        (22.87, "raise", False, ""),
        (24.43, "lower", False, ""),
    ],
    "swipe_up_165505.rec": [
        (0.50, "swipe_up", False, "starts in front of the chest (y -0.4), dips to -0.65, then sweeps up to +0.4"),
        (3.37, "return", False, "held at the top for 1.5 s, then down to the chest"),
        (6.00, "swipe_up", False, ""),
        (8.60, "return", False, ""),
        (12.03, "swipe_up", False, ""),
        (15.50, "return", False, ""),
        (17.37, "lower", False, "from the chest down to the rest pose"),
        (18.53, "raise+swipe_up", False, "from the rest pose (tip at y -0.72) straight up to +0.42"),
        (21.00, "return", False, ""),
        (23.87, "swipe_up", False, ""),
        (27.30, "return", False, ""),
        (28.77, "swipe_up", False, ""),
        (31.27, "return", False, ""),
        (33.10, "swipe_up", False, ""),
        (35.77, "lower", False, "from the top down to the rest pose"),
        (37.53, "raise+swipe_up", False, "from the rest pose (tip at y -0.79) straight up to +0.44"),
        (38.67, "lower", False, "from the top down to the rest pose"),
        (39.73, "raise+swipe_up", False, "from the rest pose (tip at y -0.84) straight up to +0.49"),
        (41.40, "return", False, ""),
        (42.57, "swipe_up", False, ""),
        (47.47, "return", False, "held at the top for 3.5 s"),
        (49.40, "adjust", False, "wand moved 0.2 m down and forward to the start of the next swipe"),
        (51.40, "swipe_up", False, ""),
        (54.00, "return", False, "the recording ends during it (lost_tracking)"),
    ],
    "thrust_165505.rec": [
        (1.47, "thrust", False, "the wand is already up when the recording starts; every thrust starts at z 0.25 and ends at 0.9"),
        (4.33, "return", False, "pulled back 1-2 s after each thrust, as its own stroke"),
        (7.17, "thrust", False, "pulled back too slowly to be a stroke"),
        (11.47, "thrust", False, ""),
        (13.90, "return", False, ""),
        (16.13, "thrust", False, ""),
        (18.13, "return", False, ""),
        (20.53, "thrust", False, ""),
        (23.00, "return", False, ""),
        (25.27, "thrust", False, ""),
        (27.27, "return", False, ""),
        (29.57, "thrust", False, ""),
        (32.10, "return", False, ""),
        (34.23, "thrust", False, ""),
        (36.60, "return", False, ""),
        (38.67, "thrust", False, ""),
        (41.20, "return", False, ""),
        (43.10, "thrust", False, ""),
        (45.47, "return", False, ""),
        (47.83, "thrust", False, ""),
        (49.83, "return", False, "hand-joint jump at the start"),
        (52.30, "thrust", False, ""),
    ],
    # Zigzags 0.5 m wide and 0.45 m high, three legs (right, left and down, right and down). Mostly drawn
    # with a 0.2-0.3 s stop at each corner, which ends a stroke: the pieces are listed in SPLIT_SPELLS.
    # After each zigzag the wand goes back up-left to where the zigzags start ("return").
    "zigzag_165505.rec": [
        (0.73, "zigzag_piece", False, "leg 1 (to the right)"),
        (1.60, "zigzag_piece", False, "legs 2 and 3"),
        (4.40, "return", False, "back up and to the left, to where the next zigzag starts"),
        (5.40, "zigzag_piece", False, "legs 1 and 2"),
        (7.07, "zigzag_piece", False, "leg 3"),
        (8.87, "return", False, ""),
        (10.03, "zigzag", False, "the only zigzag drawn without stopping at the corners"),
        (13.93, "return", False, ""),
        (15.37, "zigzag_piece", False, "leg 1"),
        (16.27, "zigzag_piece", False, "leg 2"),
        (17.13, "zigzag_piece", False, "leg 3"),
        (18.87, "return", False, ""),
        (20.17, "zigzag_piece", False, "legs 1 and 2"),
        (21.83, "zigzag_piece", False, "leg 3"),
        (23.70, "return", False, ""),
        (24.70, "zigzag_piece", False, "leg 1"),
        (25.60, "zigzag_piece", False, "leg 2"),
        (26.33, "zigzag_piece", False, "leg 3"),
        (28.37, "return", False, ""),
        (29.30, "zigzag_piece", False, "leg 1"),
        (30.23, "zigzag_piece", False, "leg 2"),
        (31.13, "zigzag_piece", False, "leg 3"),
        (33.03, "return", False, ""),
        (34.10, "zigzag_piece", False, "leg 1"),
        (34.97, "zigzag_piece", False, "leg 2"),
        (35.70, "zigzag_piece", False, "leg 3"),
        (37.87, "return", False, ""),
        (38.80, "zigzag_piece", False, "leg 1"),
        (39.60, "zigzag_piece", False, "leg 2"),
        (40.40, "zigzag_piece", False, "leg 3"),
        (41.90, "return", False, ""),
        (42.93, "zigzag_piece", False,
         "legs 1 and 2, then the hand joint jumped at the corner (lost_tracking): leg 3 is in no stroke"),
        (46.00, "return", False, ""),
        (46.97, "zigzag_piece", False,
         "leg 1, then lost_tracking; legs 2 and 3 were drawn while the segmenter waited for the wand to rest"),
        (50.00, "return", False, ""),
        (51.03, "zigzag_piece", False, "legs 1 and 2"),
        (52.63, "zigzag_piece", False, "leg 3"),
        (54.63, "return", False, ""),
        (55.73, "zigzag_piece", False, "leg 1, then lost_tracking (legs 2 and 3 are in no stroke)"),
        (59.13, "return", False, "the recording ends during it (lost_tracking)"),
    ],
}

# Spells that the segmenter cut into several strokes ("pieces", parts "zigzag_piece"):
# SPLIT_SPELLS[file] = [(stroke numbers of the pieces, in order), ...]. Each becomes one extra record with
# the pieces' frames joined, labeled with the recording's spell. Pieces of a spell that tracking cut short
# (zigzag_165505/31, 33, 38) are in no group: that spell can never be recognized.
SPLIT_SPELLS = {
    "zigzag_165505.rec": [(0, 1), (3, 4), (8, 9, 10), (12, 13), (15, 16, 17), (19, 20, 21), (23, 24, 25),
                          (27, 28, 29), (35, 36)],
}

START_TOLERANCE = 0.05  # seconds: a reviewed start time must match the exported one this closely


def label_from_parts(parts, recording_label):
    """The spell the stroke contains, or 'none'. Only the recording's own spell can occur in it."""
    spells = {p for p in parts.split("+") if p in SPELLS}
    if not spells:
        return "none"
    if spells != {recording_label}:
        raise ValueError(f"parts '{parts}' contain {spells}, but the recording is of '{recording_label}'")
    return recording_label


def proposed_label(stroke):
    """
    A second opinion from simple shape rules, only to catch mistakes in the reviewed table (it is not
    used as the label). Each rule only says whether a stroke of a spell recording contains that spell.
    """
    gesture = stroke["recording_label"]
    m = summary(stroke)
    if gesture not in SPELLS or m is None:
        return "none"
    pts = tracked_points(stroke)
    if gesture == "thrust":
        # The tip goes at least 35 cm toward the screen while in front of the chest (not hanging).
        front = [p for p in pts if p[2] > -0.45]
        reach = max((front[j][3] - min(q[3] for q in front[: j + 1]) for j in range(len(front))), default=0)
        return "thrust" if reach >= 0.35 else "none"
    if gesture == "swipe_up":
        # The tip rises at least 60 cm and ends up above the shoulders.
        rise = max(pts[j][2] - min(q[2] for q in pts[: j + 1]) for j in range(len(pts)))
        return "swipe_up" if rise >= 0.6 and m["ymax"] >= 0.3 else "none"
    # Circles and zigzags: sizes that also fit session 3's smaller gestures (circles of 1-2 m path, zigzags
    # 0.5 m wide); left/right reversals tell them from raises and lowerings.
    if gesture == "circle":
        return "circle" if m["length"] >= 0.9 and m["wy"] >= 0.3 and m["xrev"] >= 2 else "none"
    if gesture == "zigzag":
        return "zigzag" if m["length"] >= 1.2 and m["wx"] >= 0.4 and m["xrev"] >= 2 else "none"
    return "none"


def joined_record(pieces, spell):
    """One record for a spell the segmenter cut into pieces: the pieces' frames joined, as the bridge joins them."""
    first, last = pieces[0], pieces[-1]
    numbers = [p["stroke"] for p in pieces]
    return dict(
        last,  # what the bridge did at the end of the last piece (bridge_*), where it classifies the join
        stroke=last["stroke"], start=first["start"], end=last["end"],
        announced=first["announced"], quiet=first["quiet"],
        parts=spell, label=spell, uncertain=any(p["uncertain"] for p in pieces),
        note=f"strokes {', '.join(map(str, numbers))} joined: one {spell} drawn with stops in between",
        joined=numbers, frames=[f for p in pieces for f in p["frames"]],
    )


def with_joined_records(strokes, split_spells):
    """The strokes of one recording in order, each split spell's joined record right after its last piece."""
    by_number = {s["stroke"]: s for s in strokes}
    after = {}
    for numbers in split_spells:
        pieces = [by_number[n] for n in numbers]
        bad = [p["stroke"] for p in pieces if not p["parts"].endswith("_piece") or p["segmenter"] != "completed"]
        if bad:
            raise SystemExit(f"{strokes[0]['file']}: SPLIT_SPELLS lists strokes {bad}, which are no completed pieces "
                             "(parts zigzag_piece or another <spell>_piece)")
        after[numbers[-1]] = joined_record(pieces, strokes[0]["recording_label"])
    out = []
    for s in strokes:
        out.append(s)
        if s["stroke"] in after:
            out.append(after[s["stroke"]])
    return out


def rep_groups(strokes):
    """
    Ties each stroke to one repetition, for leave-one-repetition-out: a spell stroke starts its own
    group; a raise or adjust belongs to the next spell, any other none stroke (lower, return, fidget)
    to the previous one (or the next, before the first spell). The pieces of a split spell belong to its
    joined record. In recordings without spells every stroke is its own group.
    """
    spell_index = [i for i, s in enumerate(strokes) if s["label"] != "none"]
    piece_owner = {n: i for i, s in enumerate(strokes) for n in s.get("joined", [])}
    groups = []
    for i, s in enumerate(strokes):
        name = s["file"].rsplit(".", 1)[0]
        if not spell_index:
            groups.append(f"{name}/s{s['stroke']}")
            continue
        if s["label"] != "none":
            owner = i
        elif s["stroke"] in piece_owner:
            owner = piece_owner[s["stroke"]]
        else:
            before = [k for k in spell_index if k < i]
            after = [k for k in spell_index if k > i]
            first_part = s["parts"].split("+")[0]
            if first_part in ("raise", "adjust") and after:
                owner = after[0]
            else:
                owner = before[-1] if before else after[0]
        groups.append(f"{name}/r{spell_index.index(owner) + 1}")
    return groups


def load_class_reviewed(variant):
    """The class sessions' reviewed tables: {file: [(start, parts, uncertain, note), ...]} in stroke order (as
    REVIEWED), {file: [(piece stroke numbers), ...]} (as SPLIT_SPELLS) and {session: table path}."""
    reviewed, splits, tables = {}, {}, {}
    if not REVIEWED_DIR.is_dir():
        return reviewed, splits, tables
    for path in sorted(REVIEWED_DIR.glob("class-*.tsv")):
        if path.name.endswith(".irtip.tsv") != (variant == "irtip"):
            continue
        rows = defaultdict(list)
        with open(path, encoding="utf-8") as f:
            for row in csv.DictReader(f, delimiter="\t"):
                rows[row["file"]].append(row)
        for file, mine in rows.items():
            mine.sort(key=lambda r: int(r["stroke"]))
            numbers = [int(r["stroke"]) for r in mine]
            if numbers != list(range(len(mine))):
                raise SystemExit(f"{path}: {file} has strokes {numbers}; every stroke 0, 1, 2 ... needs one row")
            reviewed[file] = [(float(r["start"]), r["parts"], r["uncertain"].strip() == "1", r["note"]) for r in mine]
            groups = defaultdict(list)
            for r in mine:
                if r["split"].strip():
                    groups[r["split"].strip()].append(int(r["stroke"]))
            if groups:
                splits[file] = sorted(tuple(g) for g in groups.values())
            tables[file.split("/")[0]] = path
    return reviewed, splits, tables


def default_inputs(variant, class_tables):
    """The real recordings' export and the export of every class session that has a reviewed table."""
    inputs = [RAW_EXPORT]
    name = "segments.irtip.jsonl" if variant == "irtip" else "segments.jsonl"
    for session, table in sorted(class_tables.items()):
        export = CLASS_WORK / session / name
        if not export.exists():
            raise SystemExit(f"{table} is reviewed, but its export {export} is missing: run "
                             "labeling/export_class_segments.sh, or relabel from the dataset (label_strokes.py "
                             "data/strokes.jsonl, which holds every exported field)")
        inputs.append(export)
    return inputs


def class_fields(s):
    """The class metadata of a stroke (from the export; from the file name where the export has none)."""
    session, person = person_of_file(s["file"])
    fields = {k: s.get(k, "") for k in CLASS_FIELDS}
    fields["person"] = fields["person"] or person
    fields["class_session"] = fields["class_session"] or session
    return fields


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("inputs", nargs="*", help="exports or the dataset itself (default: see above)")
    ap.add_argument("--variant", choices=["default", "irtip"], default="default",
                    help="irtip: the class strokes of the --ir-tip export and its reviewed tables")
    ap.add_argument("--skip-unreviewed", action="store_true", help="leave out class recordings without reviewed rows")
    ap.add_argument("--out", help="default: data/strokes.jsonl (--variant irtip: data/strokes.irtip.jsonl)")
    args = ap.parse_args()
    output = OUTPUT if not args.out and args.variant == "default" else (
        OUTPUT.with_name("strokes.irtip.jsonl") if not args.out else Path(args.out))

    class_reviewed, class_splits, class_tables = load_class_reviewed(args.variant)
    inputs = args.inputs or default_inputs(args.variant, class_tables)
    # The dataset holds every field of the export too, so it can be relabeled without the laptop:
    # label_strokes.py ml/data/strokes.jsonl (its joined records are made again from the pieces).
    raw = []
    seen = set()
    for path in inputs:
        for s in read_jsonl(path):
            if s.get("joined"):
                continue
            key = (s["file"], s["stroke"])
            if key in seen:
                raise SystemExit(f"{s['file']} stroke {s['stroke']} is in two inputs; give each export once")
            seen.add(key)
            raw.append(s)
    by_file = defaultdict(list)
    for s in raw:
        by_file[s["file"]].append(s)
    in_inputs = {f.split("/")[0] for f in by_file if is_class_file(f)}
    for session in sorted(set(class_tables) - in_inputs):
        print(f"note: {class_tables[session]} is not used: none of the inputs holds {session}")
    class_reviewed = {f: rows for f, rows in class_reviewed.items() if f.split("/")[0] in in_inputs}
    reviewed_all = dict(REVIEWED, **class_reviewed)
    splits_all = dict(SPLIT_SPELLS, **class_splits)

    problems, skipped = [], []
    for file in sorted(set(by_file) | set(reviewed_all)):
        exported = by_file.get(file, [])
        reviewed = reviewed_all.get(file)
        if reviewed is None and is_class_file(file) and (
                args.skip_unreviewed or exported[0]["recording_label"] not in LABELED_GESTURES):
            skipped.append(file)
            del by_file[file]
            continue
        if reviewed is None:
            problems.append(f"{file}: not reviewed yet ({len(exported)} strokes)")
            continue
        if len(reviewed) != len(exported):
            problems.append(f"{file}: {len(exported)} strokes exported, {len(reviewed)} reviewed")
            continue
        for s, (start, parts, uncertain, note) in zip(exported, reviewed):
            if abs(s["start"] - start) > START_TOLERANCE:
                problems.append(f"{file} stroke {s['stroke']}: starts at {s['start']:.2f} s, reviewed one at {start:.2f} s")
            s["parts"], s["uncertain"], s["note"] = parts, uncertain, note
            try:
                s["label"] = label_from_parts(parts, s["recording_label"])
            except ValueError as e:
                problems.append(f"{file} stroke {s['stroke']}: {e}")
    if problems:
        print("The export does not match the reviewed labels; look at these strokes again (inspect_strokes.py --plot):")
        for p in problems:
            print("  " + p)
        sys.exit(1)
    if skipped:
        print(f"left out (no reviewed rows, or a take without labels such as play): {len(skipped)} recordings: "
              + ", ".join(skipped))

    records = []
    for file in sorted(by_file, key=lambda f: (is_class_file(f), f)):
        strokes = with_joined_records(by_file[file], splits_all.get(file, []))
        records += [(s, group) for s, group in zip(strokes, rep_groups(strokes))]

    for s, _ in records:
        if proposed_label(s) != s["label"]:
            print(f"note: shape rules say '{proposed_label(s)}' for {s['file']} stroke "
                  f"{'+'.join(map(str, s['joined'])) if s.get('joined') else s['stroke']} "
                  f"({s['start']:.2f} s, parts {s['parts']}), the review says '{s['label']}'")

    output.parent.mkdir(parents=True, exist_ok=True)
    with open(output, "w", encoding="utf-8", newline="\n") as out:
        for s, group in records:
            name = s["file"].rsplit(".", 1)[0]
            joined = s.get("joined", [])
            is_class = is_class_file(s["file"])
            record = {
                "id": f"{name}/{'+'.join(map(str, joined))}" if joined else f"{name}/{s['stroke']}",
                "file": s["file"],
                "session": session_number(s["file"]),
                "session_id": "/".join(p for p in person_of_file(s["file"]) if p) if is_class else session_of(s["file"]),
                "recording_label": s["recording_label"],
                "stroke": s["stroke"],
                "joined": joined,
                "start": s["start"],
                "end": s["end"],
                "label": s["label"],
                "uncertain": s["uncertain"],
                "parts": s["parts"],
                "note": s["note"],
                "rep_group": group,
                "segmenter": s["segmenter"],
                "announced": s["announced"],
                "quiet": s["quiet"],
                "bridge": s["bridge"],
                "bridge_gesture": s["bridge_gesture"],
                "bridge_confidence": s["bridge_confidence"],
                "bridge_reason": s["bridge_reason"],
                "bridge_joined": s.get("bridge_joined", 1),
            }
            if is_class:
                record.update(class_fields(s))
            record["frames"] = s["frames"]
            out.write(json.dumps(record, separators=(",", ":")) + "\n")
    print(f"wrote {len(records)} records to {output}")
    print_counts([json.loads(line) for line in open(output, encoding="utf-8")])


def print_counts(records):
    sessions = sorted({r["session"] for r in records if not r.get("class_session")})
    class_sessions = {r["session"] for r in records if r.get("class_session")}
    columns = [(f"session {k}", {k}) for k in sessions]
    if class_sessions:
        people = len({r["session_id"] for r in records if r.get("class_session") and r.get("person")})
        columns.append((f"class ({people} p.)", class_sessions))
    columns.append(("total", None))
    labels = list(SPELLS) + ["none"]
    print("\nrecords per label and session (uncertain ones in brackets; joined records of split spells in the spells):")
    print(f"{'label':10s} " + " ".join(f"{name:>10s}" for name, _ in columns))
    for label in labels:
        row = []
        for _, session in columns:
            chosen = [r for r in records if r["label"] == label and (session is None or r["session"] in session)]
            unsure = sum(1 for r in chosen if r["uncertain"])
            joined = sum(1 for r in chosen if r["joined"])
            row.append(f"{len(chosen)}" + (f" ({unsure})" if unsure else "") + (f" [{joined}j]" if joined else ""))
        print(f"{label:10s} " + " ".join(f"{cell:>10s}" for cell in row))
    print(f"{'all':10s} " + " ".join(f"{sum(session is None or r['session'] in session for r in records):>10d}"
                                     for _, session in columns))

    print("\nnone strokes by recording and what they are:")
    for file in sorted({r["file"] for r in records}):
        parts = Counter(r["parts"] for r in records if r["file"] == file and r["label"] == "none")
        print(f"  {file:22s} " + ", ".join(f"{n}x {p}" for p, n in sorted(parts.items())))
    if class_sessions:
        print("\nclass people (session number = MMDD * 100 + person): spells / none strokes, uncertain")
        for sid in sorted({r["session_id"] for r in records if r.get("class_session")}):
            mine = [r for r in records if r.get("class_session") and r["session_id"] == sid]
            spells = Counter(r["label"] for r in mine if r["label"] != "none")
            print(f"  {sid:20s} session {mine[0]['session']}: {sum(spells.values())} spells ("
                  + ", ".join(f"{g} {spells[g]}" for g in SPELLS if spells[g]) + f"), "
                  f"{sum(r['label'] == 'none' for r in mine)} none, {sum(r['uncertain'] for r in mine)} uncertain, "
                  f"hand {mine[0].get('hand') or '?'}")


if __name__ == "__main__":
    main()
