"""Shared helpers for the stroke labeling scripts: reading the export and simple shape summaries.

A stroke's frames are lists [t, x, y, z, dx, dy, dz, speed, tracked] (see ../data/README.md).
Game space: +x = the player's right, +y = up, +z = toward the screen, meters, origin = shoulder centre.
"""
import json
import math
from pathlib import Path

ML_DIR = Path(__file__).resolve().parent.parent
RAW_EXPORT = ML_DIR / "work" / "segments_raw.jsonl"


def session_of(file_name):
    """'circle_162804.rec' -> '162804' (the recording session's time stamp)."""
    return file_name.rsplit(".", 1)[0].rsplit("_", 1)[1]


def read_jsonl(path):
    with open(path, encoding="utf-8") as f:
        return [json.loads(line) for line in f if line.strip()]


def tracked_points(stroke):
    """(t, x, y, z) of the tracked frames."""
    return [(f[0], f[1], f[2], f[3]) for f in stroke["frames"] if f[8] == 1]


def summary(stroke):
    """A few numbers that describe the shape of a stroke, for printing and for the labeling rules."""
    pts = tracked_points(stroke)
    if not pts:
        return None
    xs = [p[1] for p in pts]
    ys = [p[2] for p in pts]
    zs = [p[3] for p in pts]
    length = sum(math.dist(pts[i][1:], pts[i + 1][1:]) for i in range(len(pts) - 1))
    # Direction reversals in x and y (a zigzag has several x reversals while y goes down).
    def reversals(values, min_step=0.04):
        count, direction, anchor = 0, 0, values[0]
        for v in values[1:]:
            if direction >= 0 and v < anchor - min_step:
                if direction > 0:
                    count += 1
                direction, anchor = -1, v
            elif direction <= 0 and v > anchor + min_step:
                if direction < 0:
                    count += 1
                direction, anchor = 1, v
            elif (direction > 0 and v > anchor) or (direction < 0 and v < anchor):
                anchor = v
        return count

    return {
        "n": len(stroke["frames"]),
        "untracked": sum(1 for f in stroke["frames"] if f[8] == 0),
        "dur": stroke["end"] - stroke["start"],
        "start": (xs[0], ys[0], zs[0]),
        "end": (xs[-1], ys[-1], zs[-1]),
        "dx": xs[-1] - xs[0], "dy": ys[-1] - ys[0], "dz": zs[-1] - zs[0],
        "wx": max(xs) - min(xs), "wy": max(ys) - min(ys), "wz": max(zs) - min(zs),
        "ymin": min(ys), "ymax": max(ys), "zmax": max(zs),
        "length": length,
        "xrev": reversals(xs), "yrev": reversals(ys), "zrev": reversals(zs),
    }
