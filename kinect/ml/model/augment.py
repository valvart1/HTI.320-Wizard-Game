"""Augmentation: more training strokes made from the training strokes (NEVER from test strokes).

Every function takes and returns (times, points) arrays like dataset.Stroke.times / .points. The
evaluation calls `augment_fold` once per training fold, with only that fold's strokes, so nothing of a
test stroke can leak into training.

What is made, and why (see ../README.md for the measured effect):
  - jitter:      small rotations (the player turned a little), scale (a bigger or smaller gesture),
                 a shift of the whole stroke (another ready position), noise on every point, faster or
                 slower and unevenly timed movement, and the stroke mirrored left/right about its own
                 centre (a circle the other way round, a zigzag starting on the other side; the hand
                 stays on its side of the body).
  - composites:  a spell with an arm raise in front and/or a lowering after it, without a pause (the
                 segmenter then cuts one stroke: "raise+zigzag+lower"). The raises and lowerings are
                 real ones from the same training fold, bent so they join the spell.
  - crops:       a spell without part of its own lead-in or follow-through (only strokes labelled
                 e.g. raise+swipe_up or thrust+return; a crop never cuts into the spell itself).
  - reversed:    a swipe up or thrust played backwards is a return stroke or a lowering: "none".
  - other raises: an arm raise that ends at another ready position in front of the chest (READY_BOX):
                 still "none". (Without it, a model trained on one player's raises straight up takes a
                 raise forward to the chest for a thrust.)
"""
import math
import os

import numpy as np

REST_Y = -0.6  # RecognizerOptions.RestPoseMaxY: below this the arm hangs

# Where the wand may be held ready in front of the chest (x, y, z ranges, meters): around both
# sessions' ready positions (README: y about -0.1 and +0.1) and the start of a circle drawn far in front.
READY_BOX = ((-0.2, 0.3), (-0.45, 0.15), (0.1, 0.75))
# evaluate.py --no-ready-raises switches them off (to measure what they bring).
RAISE_TARGETS = os.environ.get("WAND_READY_RAISES", "1") == "1"


def as_float32(points):
    """Positions as the bridge has them (Vec3 = float)."""
    return np.asarray(points, dtype=np.float32).astype(np.float64)


def rotation_matrix(yaw, pitch, roll):
    """Rotation about y (yaw), x (pitch) and z (roll), radians."""
    cy, sy = math.cos(yaw), math.sin(yaw)
    cp, sp = math.cos(pitch), math.sin(pitch)
    cr, sr = math.cos(roll), math.sin(roll)
    ry = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    rx = np.array([[1, 0, 0], [0, cp, -sp], [0, sp, cp]])
    rz = np.array([[cr, -sr, 0], [sr, cr, 0], [0, 0, 1]])
    return ry @ rx @ rz


def jitter(times, points, rng, mirror=True):
    """Small random rotation, scale, shift, noise, time warp and (half the time) a mirror image."""
    p = np.array(points, dtype=np.float64)
    centre = p.mean(axis=0)
    p = p - centre
    if mirror and rng.random() < 0.5:
        p[:, 0] = -p[:, 0]
    deg = math.pi / 180
    p = p @ rotation_matrix(rng.uniform(-10, 10) * deg, rng.uniform(-7, 7) * deg, rng.uniform(-7, 7) * deg).T
    p = p * rng.uniform(0.85, 1.15) * rng.uniform(0.95, 1.05, size=3)
    p = p + centre + np.array([rng.uniform(-0.05, 0.05), rng.uniform(-0.08, 0.08), rng.uniform(-0.05, 0.05)])
    p = p + rng.normal(0, 0.003, size=p.shape)

    # Time: the whole stroke 0.8-1.25 times as fast, and unevenly (up to 10 % of the duration earlier or later).
    t = np.asarray(times, dtype=np.float64)
    duration = t[-1] - t[0]
    u = (t - t[0]) / duration if duration > 0 else np.zeros_like(t)
    warped = u + rng.uniform(-0.1, 0.1) * np.sin(math.pi * u)
    t = t[0] + warped * duration * rng.uniform(0.8, 1.25)
    return t, as_float32(p)


def join(first_times, first_points, second_times, second_points):
    """Two movements one after the other without a pause (the second starts one frame after the first)."""
    assert len(first_times) == len(first_points) and len(second_times) == len(second_points)
    step = 1.0 / 30.0
    shifted = second_times - second_times[0] + first_times[-1] + step
    return np.concatenate([first_times, shifted]), as_float32(np.vstack([first_points, second_points]))


def bend_to_end_at(points, target):
    """Bends a path so it ends at `target` while its start stays put (the shift grows along the path)."""
    p = np.array(points, dtype=np.float64)
    lengths = np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))])
    weight = lengths / lengths[-1] if lengths[-1] > 0 else np.linspace(0, 1, len(p))
    return p + np.outer(weight, target - p[-1])


def bend_to_start_at(points, target):
    """Bends a path so it starts at `target` while its end stays put."""
    return bend_to_end_at(points[::-1], target)[::-1]


def with_raise(times, points, raise_stroke):
    """A real raise (from the training fold) that ends where this stroke starts, then this stroke."""
    rt, rp = raise_stroke
    lead = bend_to_end_at(rp, points[0])
    # The raise's last point is where this stroke starts: keep only one of the two.
    return join(rt[:-1], lead[:-1], times, points) if len(lead) > 1 else (times, points)


def with_lowering(times, points, lower_stroke):
    """This stroke, then a real lowering (from the training fold) that starts where this stroke ends."""
    lt, lp = lower_stroke
    tail = bend_to_start_at(lp, points[-1])
    # The lowering's first point is where this stroke ends: keep only one of the two.
    return join(times, points, lt[1:], tail[1:]) if len(tail) > 1 else (times, points)


def crop(times, points, start_fraction, end_fraction):
    """The stroke without the first / last fraction of its path length."""
    p = np.asarray(points)
    lengths = np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))])
    total = lengths[-1]
    keep = (lengths >= start_fraction * total) & (lengths <= (1 - end_fraction) * total)
    if keep.sum() < 4:
        return times, points
    return np.asarray(times)[keep], p[keep]


def reverse(times, points):
    """The movement played backwards."""
    t = np.asarray(times)
    return (t[-1] - t)[::-1] + t[0], np.asarray(points)[::-1].copy()


# ----------------------------------------------------------------------------------------------


def crop_allowed(parts):
    """Which ends may be cropped: only a lead-in (raise, adjust) or a follow-through (lower, return)."""
    names = parts.split("+")
    return names[0] in ("raise", "adjust"), names[-1] in ("lower", "return")


def reversible_to_none(stroke):
    """A swipe up or thrust that turns into a return stroke or a lowering when played backwards."""
    return stroke.parts in ("swipe_up", "raise+swipe_up", "thrust")


def augment_fold(strokes, rng, copies=8, composites=4, crops=3):
    """Augmented (times, points, y) for one training fold. `strokes` are that fold's training strokes."""
    out = []
    raises = [(s.times, s.points) for s in strokes if s.parts == "raise"]
    lowers = [(s.times, s.points) for s in strokes if s.parts == "lower"]
    for s in strokes:
        y = s.y
        for _ in range(copies):
            out.append((*jitter(s.times, s.points, rng), y))
        if s.label == "none":
            # An arm raise into another ready position (players hold the wand higher or lower, nearer
            # or farther in front): the same raise, bent to end at a random point in front of the chest.
            if s.parts == "raise" and RAISE_TARGETS:
                for _ in range(copies // 2):
                    target = np.array([rng.uniform(*r) for r in READY_BOX])
                    out.append((*jitter(s.times, bend_to_end_at(s.points, target), rng), y))
            continue

        # Spell strokes: composites with a real raise / lowering of the fold.
        starts_at_rest = s.points[0][1] < REST_Y
        ends_at_rest = s.points[-1][1] < REST_Y
        for _ in range(composites):
            t, p = s.times, s.points
            add_raise = raises and not starts_at_rest and rng.random() < 0.7
            add_lower = lowers and not ends_at_rest and rng.random() < 0.7
            if not add_raise and not add_lower:
                continue
            if add_raise:
                t, p = with_raise(t, p, raises[rng.integers(len(raises))])
            if add_lower:
                t, p = with_lowering(t, p, lowers[rng.integers(len(lowers))])
            out.append((*jitter(t, p, rng), y))

        # Crops of the stroke's own lead-in / follow-through.
        crop_start, crop_end = crop_allowed(s.parts)
        if crop_start or crop_end:
            for _ in range(crops):
                a = rng.uniform(0.05, 0.25) if crop_start else 0.0
                b = rng.uniform(0.05, 0.25) if crop_end else 0.0
                out.append((*jitter(*crop(s.times, s.points, a, b), rng), y))

        # Played backwards: not a spell.
        if reversible_to_none(s):
            for _ in range(copies // 2):
                out.append((*jitter(*reverse(s.times, s.points), rng), 0))
    return out
