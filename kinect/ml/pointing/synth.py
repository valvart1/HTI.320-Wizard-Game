"""Synthetic calibration samples, only to test these tools without real data (the C# PointingTool has its own,
better `synth`; use that when it exists).

  python synth.py --out DIR [--people 4] [--seed 1] [--habits hand,eye,mix] [--standin]

A 65" TV with the Kinect below it (tilted up 5 degrees), players at 1.5 / 2 / 3 m who aim with different habits:
along the wand (hand-tape), sighting from the eye over the tape (eye-tape) or in between, each with a personal
aim offset; joint noise ~1-2 cm, tape dropouts and a few reflections. The tape's length is 0.34 m, the detector
assumes 0.37 m. Writes DIR/<person>/calib-synth.samples.tsv.

--standin also writes stand-in predictions (DIR/standin/pred.tsv and DIR/standin/folds/*.pred.tsv) of a crude
"fit": the four aim rays intersected with a slightly wrong TV, then a least-squares affine on (u, v) fitted on the
training rows (all rows, or all but one person / distance). It only stands in for the C# fitter so that
evaluate.py and train_correction.py can be tested; its numbers say nothing about the real models.
"""
import argparse
import math
from pathlib import Path

import numpy as np

from common import (SAMPLE_COLUMNS, distance_groups, find_samples, concat, read_tsv, errors, Screen,
                    group_order, safe_name, median)

FPS = 30.0
DOTS = ([(0.5, 0.5)] + [(u, v) for v in (0.1, 0.5, 0.9) for u in (0.1, 0.5, 0.9) if (u, v) != (0.5, 0.5)]
        + [(0.3, 0.3), (0.7, 0.3), (0.3, 0.7), (0.7, 0.7)])
HABITS = ["hand", "eye", "mix", "hand", "eye", "mix"]


def unit(x):
    return x / np.linalg.norm(x, axis=-1, keepdims=True)


class World:
    def __init__(self, rng, inches=65.0):
        diag = inches * 0.0254
        self.w, self.h = diag * 16 / math.hypot(16, 9), diag * 9 / math.hypot(16, 9)
        self.k = np.array([0.0, 0.80, 0.0])                  # the Kinect in the room (floor y=0, TV plane z=0)
        th = math.radians(5.0)                               # tilted up
        self.axes = np.array([[1, 0, 0], [0, math.cos(th), -math.sin(th)], [0, math.sin(th), math.cos(th)]])
        yaw = math.radians(1.5)
        self.c = np.array([0.04, 1.36, -0.03])               # the TV centre in the room
        self.r = np.array([math.cos(yaw), 0.0, math.sin(yaw)])
        self.u = np.array([0.0, 1.0, 0.0])

    def cam(self, p):
        return (np.asarray(p) - self.k) @ self.axes.T

    def tv(self, u, v):
        return self.c + (u - 0.5) * self.w * self.r + (v - 0.5) * self.h * self.u

    def tv_cam(self, perturb=None):
        """The TV in camera space (centre, right, up), optionally moved a little (the stand-in's 'fit error')."""
        c, r, u = self.cam(self.c), self.axes @ self.r, self.axes @ self.u
        if perturb is not None:
            c = c + perturb[:3]
            a = perturb[3]
            r, u = math.cos(a) * r + math.sin(a) * u, -math.sin(a) * r + math.cos(a) * u
        return c, r, u


def sphere_far(origin, direction, centre, radius):
    """The point on origin + s*direction at `radius` from `centre`, the root farther along; the closest point if none."""
    oc = origin - centre
    b = np.dot(direction, oc)
    disc = b * b - (np.dot(oc, oc) - radius * radius)
    s = -b + math.sqrt(disc) if disc > 0 else -b
    return origin + s * direction


def detector_point(ray, hand, length):
    """IrTipDetector: the point on the camera ray at `length` from the hand, the root nearer the camera."""
    b = np.dot(ray, hand)
    disc = b * b - (np.dot(hand, hand) - length * length)
    s = b - math.sqrt(disc) if disc > 0 else b
    return s * ray


def person_params(rng, i, habits=HABITS):
    return {
        "id": f"p{i + 1:02d}",
        "height": rng.uniform(1.62, 1.92),
        "habit": habits[i % len(habits)],
        "bias": rng.normal(0, 0.03, 2),            # personal aim offset on the TV (m, right / up)
        "reach": rng.uniform(0.42, 0.55),
        "aim_sd": rng.uniform(0.008, 0.02),         # per hold, on the TV (m)
        "tremor_deg": rng.uniform(0.2, 0.6),
    }


def simulate(world, rng, person, rounds, wand_true=0.34, wand_detector=0.37):
    rows, t = [], 0.0
    for rnd, hint in enumerate(rounds, start=1):
        z_d = hint + rng.normal(0, 0.08)
        x_s = rng.uniform(-0.35, 0.35)
        h = person["height"]
        order = [DOTS[0]] + [DOTS[i] for i in rng.permutation(np.arange(1, len(DOTS)))]
        for dot_idx, (u, v) in enumerate(order):
            dot = DOTS.index((u, v))
            t += 1.2 + 0.3
            target = world.tv(u, v) + person["bias"][0] * world.r + person["bias"][1] * world.u \
                + rng.normal(0, person["aim_sd"], 3) * np.array([1, 1, 0])
            p_drop = min(0.6, rng.uniform(0.0, 0.2) + (0.12 if hint >= 3.0 else 0.0))
            hold_bias = {j: rng.normal(0, 0.012, 3) for j in ("hand", "elbow", "wrist", "handtip", "head", "neck",
                                                             "ss", "sl", "sr", "sb")}
            for _ in range(int(round(1.7 * FPS))):
                t += 1.0 / FPS
                sway = rng.normal(0, 0.004, 3)
                sb = np.array([x_s, 0.53 * h, z_d]) + sway
                ss = np.array([x_s, 0.82 * h, z_d]) + sway
                neck = np.array([x_s, 0.86 * h, z_d]) + sway
                head = np.array([x_s, 0.93 * h, z_d + 0.01]) + sway
                eye = head + np.array([0.0, -0.03, -0.09])
                sr, sl = ss + np.array([0.19, -0.02, 0.0]), ss + np.array([-0.19, -0.02, 0.0])
                hand_arm = sr + person["reach"] * unit(target - sr) + np.array([0.0, -0.04, 0.0])
                sight = eye + 0.5 * unit(target - eye) + np.array([0.04, -0.10, 0.02])
                habit = person["habit"]
                hand = hand_arm if habit == "hand" else 0.5 * (hand_arm + sight) if habit == "eye" \
                    else 0.75 * hand_arm + 0.25 * sight
                hand = hand + rng.normal(0, 0.003, 3)
                tape_hand = hand + wand_true * unit(target - hand)
                tape_eye = sphere_far(eye, unit(target - eye), hand, wand_true)
                tape = tape_hand if habit == "hand" else tape_eye if habit == "eye" else \
                    hand + wand_true * unit(0.5 * (tape_hand + tape_eye) - hand)
                wobble = rng.normal(0, math.radians(person["tremor_deg"]), 3) * wand_true
                tape = hand + wand_true * unit(tape + wobble - hand)
                elbow = 0.5 * (sr + hand) + np.array([0.03, -0.10, 0.03])
                wrist = hand + 0.06 * unit(elbow - hand)
                handtip = hand + 0.08 * unit(tape - hand)
                true = {"hand": hand, "wrist": wrist, "elbow": elbow, "handtip": handtip, "head": head,
                        "neck": neck, "spine_shoulder": ss, "shoulder_left": sl, "shoulder_right": sr,
                        "spine_base": sb}
                short = {"spine_shoulder": "ss", "shoulder_left": "sl", "shoulder_right": "sr", "spine_base": "sb"}
                obs = {j: world.cam(p) + hold_bias[short.get(j, j)] + rng.normal(0, 0.006, 3)
                       for j, p in true.items()}
                found = rng.random() > p_drop
                ray = np.zeros(3)
                point = np.zeros(3)
                if found:
                    tc = world.cam(tape)
                    if rng.random() < 0.01:                      # a reflection somewhere near the body
                        tc = obs["hand"] + rng.normal(0, 0.25, 3)
                    ray = unit(unit(tc) + rng.normal(0, math.radians(0.08), 3))
                    point = detector_point(ray, obs["hand"], wand_detector)
                row = {"person": person["id"], "round": rnd, "distance_hint": hint, "dot": dot, "u": u, "v": v,
                       "t": round(t, 4), "hand_tracked": 1, "elbow_tracked": int(rng.random() > 0.03),
                       "head_tracked": 1, "tape_found": int(found), "wand_length": wand_detector}
                for j in true:
                    for a, val in zip("xyz", obs[j]):
                        row[f"{j}_{a}"] = val
                for a, rv, pv in zip("xyz", ray, point):
                    row[f"tape_ray_{a}"], row[f"tape_point_{a}"] = rv, pv
                rows.append(row)
    return rows


def write_samples(path, rows, meta):
    path.parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        for k, v in meta.items():
            f.write(f"# {k}={v}\n")
        f.write("\t".join(SAMPLE_COLUMNS) + "\n")
        for r in rows:
            f.write("\t".join(_fmt(r[c]) for c in SAMPLE_COLUMNS) + "\n")


def _fmt(x):
    if isinstance(x, str):
        return x
    if isinstance(x, (int, np.integer)):
        return str(int(x))
    return f"{x:.5f}".rstrip("0").rstrip(".") if abs(x) < 1e6 else repr(float(x))


# ---------------------------------------------------------------- the stand-in "fitter"

def raw_predictions(t, screen_c, screen_r, screen_u, w, h):
    """(u, v) where each model's ray meets the given TV (NaN: no tape / parallel / behind)."""
    normal = np.cross(screen_r, screen_u)
    hand, elbow, head, tape = t.vec("hand"), t.vec("elbow"), t.vec("head"), t.vec("tape_point")
    found = t["tape_found"] > 0.5
    eye = head + np.array([0.0, -0.03, -0.09])
    rays = {"hand-tape": (hand, tape - hand), "eye-tape": (eye, tape - eye),
            "elbow-tape": (elbow, tape - elbow), "forearm": (elbow, hand - elbow)}
    out = {}
    for m, (o, d) in rays.items():
        denom = d @ normal
        s = ((screen_c - o) @ normal) / np.where(np.abs(denom) < 1e-9, np.nan, denom)
        p = o + s[:, None] * d
        uu = (p - screen_c) @ screen_r / w + 0.5
        vv = (p - screen_c) @ screen_u / h + 0.5
        bad = ~(s > 0)
        if m != "forearm":
            bad |= ~found
        uu[bad] = np.nan
        vv[bad] = np.nan
        out[m] = (uu, vv)
    return out


def fit_affine(ru, rv, u, v, train):
    """Least squares (u, v) ~ A [ru, rv, 1], mildly regularised toward identity, trimmed refits."""
    X = np.stack([ru, rv, np.ones_like(ru)], axis=1)
    base = train & np.all(np.isfinite(X), axis=1) & (np.abs(ru - 0.5) < 1.0) & (np.abs(rv - 0.5) < 1.0)
    ok = base.copy()
    prior = np.array([[1.0, 0.0], [0.0, 1.0], [0.0, 0.0]])
    lam = 5.0
    for _ in range(5):
        Xo, Y = X[ok], np.stack([u[ok], v[ok]], axis=1)
        A = np.linalg.solve(Xo.T @ Xo + lam * np.eye(3), Xo.T @ Y + lam * prior)
        res = np.linalg.norm(X @ A - np.stack([u, v], axis=1), axis=1)
        ok = base & (res < max(2.5 * np.median(res[ok]), 0.03))
    P = X @ A
    return P[:, 0], P[:, 1]


def standin(t, world, train, perturb):
    c, r, u = world.tv_cam(perturb)
    raw = raw_predictions(t, c, r, u, world.w, world.h)
    return {m: fit_affine(ru, rv, t["u"], t["v"], train) for m, (ru, rv) in raw.items()}


def write_pred(path, t, preds, best):
    path.parent.mkdir(parents=True, exist_ok=True)
    models = list(preds)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        for k, v in t.meta.items():
            f.write(f"# {k}={v}\n")
        f.write("# predictions=stand-in (synth.py), not the C# fitter\n")
        f.write("\t".join(t.header + [f"pred_{m}_{a}" for m in models for a in "uv"] + ["best_model"]) + "\n")
        for i, line in enumerate(t.lines):
            vals = [preds[m][k][i] for m in models for k in (0, 1)]
            f.write(line + "\t" + "\t".join("NaN" if not np.isfinite(x) else f"{x:.6f}" for x in vals)
                    + f"\t{best}\n")


def write_standin(out, world, rng):
    t = concat([read_tsv(f) for f in find_samples([out])])
    perturb = np.concatenate([rng.normal(0, 0.015, 3), [math.radians(0.5)]])
    screen = Screen(t.meta)
    allrows = np.ones(t.n, dtype=bool)
    preds = standin(t, world, allrows, perturb)
    best = min(preds, key=lambda m: median(errors(t, *preds[m], screen)[0]))
    write_pred(out / "standin" / "pred.tsv", t, preds, best)
    for kind, keys in (("lopo", t["person"]), ("lodo", distance_groups(t))):
        for g in group_order(keys):
            p = standin(t, world, np.asarray(keys != g), perturb)
            write_pred(out / "standin" / "folds" / f"{kind}-{safe_name(g)}.pred.tsv", t, p, best)
    print(f"stand-in predictions: {out / 'standin'} (best in-sample: {best})")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--out", required=True)
    ap.add_argument("--people", type=int, default=4)
    ap.add_argument("--rounds", default="2.0,1.5,3.0", help="the rounds' distances (m)")
    ap.add_argument("--seed", type=int, default=1)
    ap.add_argument("--habits", default=",".join(HABITS[:3]),
                    help="aim habits, one per person in turn: hand (along the wand), eye (sighting), mix")
    ap.add_argument("--standin", action="store_true", help="also write stand-in predictions (see above)")
    args = ap.parse_args()
    rng = np.random.default_rng(args.seed)
    world = World(rng)
    out = Path(args.out)
    rounds = [float(x) for x in args.rounds.split(",")]
    meta = {"screen_inches": 65, "left_handed": 0, "created": "synthetic (kinect/ml/pointing/synth.py)"}
    for i in range(args.people):
        person = person_params(rng, i, args.habits.split(","))
        rows = simulate(world, rng, person, rounds)
        write_samples(out / person["id"] / "calib-synth.samples.tsv", rows, meta)
        print(f"{person['id']}: habit {person['habit']}, offset {person['bias'][0] * 100:+.1f} "
              f"{person['bias'][1] * 100:+.1f} cm, {len(rows)} rows")
    if args.standin:
        write_standin(out, world, rng)


if __name__ == "__main__":
    main()
