#!/usr/bin/env python3
"""Turns an IR probe's bright.csv into the compact replay fixture of the IR tip tests.

    python3 convert_bright.py <bright.csv> <out.irfix.gz>

bright.csv (written by the IR probe on the Kinect laptop) has one row per frame with a player:
    t,step,hand_z,hand_px,hand_py,wrist_px,wrist_py,elbow_px,elbow_py,head_px,head_py,handtip_px,handtip_py,pixels
where t is seconds since the start of the probe's step, the joints are depth-image pixels, hand_z is the hand's
depth (m) and pixels lists every infrared pixel >= 15000 as x:y:value;...

The fixture keeps the joints, hand_z and only the pixels >= 30000 (the detector's saturation level), as runs per
image row, gzip-compressed (about 0.6 MB instead of 23 MB). Text format, one record per line:

    # comment lines
    F <t> <step> <hand_z> <hand_px> <hand_py> <wrist_px> <wrist_py> <elbow_px> <elbow_py> <head_px> <head_py> <handtip_px> <handtip_py>
    R <y> <x0> <x1> [<v0>,<v1>,...]

F starts a frame; t is monotonic here: each step's time is shifted to start where the previous step's last
frame was (the probe restarts its clock at every step, and a step ends on the first frame past its length,
8, 14 and 12 s for steps 1-3, so this is within a frame of the real time). Each R line that follows is a run of
pixels >= 30000 in row y from x0 to x1 (inclusive); the values are listed only when one of them is not 65535,
otherwise they are all 65535.
"""
import gzip
import io
import sys
from collections import defaultdict

LEVEL = 30000


def convert(src, dst):
    with open(src, encoding="utf-8") as f:
        header = f.readline().strip().split(",")
        if header[:3] != ["t", "step", "hand_z"]:
            raise SystemExit("not a bright.csv: " + ",".join(header[:5]))
        records = [line.rstrip("\n").split(",", 13) for line in f]
    records = [parts for parts in records if len(parts) == 14]

    # Each step starts where the previous step's last frame was.
    last_in_step = {}
    for parts in records:
        step = int(parts[1])
        last_in_step[step] = max(last_in_step.get(step, 0.0), float(parts[0]))
    step_start, origin = {}, 0.0
    for step in sorted(last_in_step):
        step_start[step] = origin
        origin += last_in_step[step]

    out = io.StringIO()
    out.write("# wand ir fixture v1\n")
    out.write("# from an IR probe bright.csv: joints in depth-image pixels, hand_z in m, pixels >= %d as row runs\n" % LEVEL)
    out.write("# steps: 1 hold still pointing at the screen (8 s), 2 slow spells (14 s), 3 fast spells (12 s)\n")
    frames = runs = 0
    last_t = -1.0
    for parts in records:
        step = int(parts[1])
        t = float(parts[0]) + step_start[step]
        if t < last_t:
            raise SystemExit("time goes back at %.3f" % t)
        last_t = t
        out.write("F %.3f %d %s\n" % (t, step, " ".join(parts[2:13])))
        frames += 1

        by_row = defaultdict(dict)
        for item in parts[13].split(";"):
            if not item:
                continue
            x, y, v = (int(n) for n in item.split(":"))
            if v >= LEVEL:
                by_row[y][x] = v
        for y in sorted(by_row):
            values_at = by_row[y]
            xs = sorted(values_at)
            first = last = xs[0]
            for x in xs[1:] + [None]:
                if x is not None and x == last + 1:
                    last = x
                    continue
                values = [values_at[i] for i in range(first, last + 1)]
                extra = "" if all(v == 65535 for v in values) else " " + ",".join(str(v) for v in values)
                out.write("R %d %d %d%s\n" % (y, first, last, extra))
                runs += 1
                if x is not None:
                    first = last = x

    data = out.getvalue().encode("utf-8")
    with open(dst, "wb") as raw:
        with gzip.GzipFile(filename="", mode="wb", fileobj=raw, mtime=0, compresslevel=9) as gz:
            gz.write(data)
    print("%d frames, %d runs, %d bytes text -> %s" % (frames, runs, len(data), dst))


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    convert(sys.argv[1], sys.argv[2])
