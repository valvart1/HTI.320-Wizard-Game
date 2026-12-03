"""A small correction of the pointer (u, v) on top of the best geometric aim model, trained on its residuals.

  python train_correction.py PRED.tsv [--folds DIR] [--model M] [--out correction.txt]
                             [--calibration calib.txt --merged-out calib.corrected.txt [--force]]

The correction is ridge regression on a fixed list of named features (FEATURES; the same names and formulas as the
C# applier, kinect/src/Wand.Core/Pointing/PointingCorrection.cs): du, dv = bias + sum of
w * clamp(feature, lo, hi), each clamped to +-max_shift. It is trained on the frames where the base model has a
point (for a tape model: the tape was seen), without outliers, every dot hold weighted the same.

Judged ONLY leave-one-person-out: for every person, the correction is trained on the other people (its ridge
strength chosen by an inner leave-one-person-out among them) and scored on that person, against the base model on
the same frames. With --folds (run_all.sh) the base model's predictions come from a geometric fit without that
person too; without it they are in-sample (said in the report; then the test is pessimistic, as the in-sample fit's
residuals of the held-out person and of the others partly cancel). Leave-one-distance-out is a second check.
A heavier model (gradient boosting) is scored the same way, for comparison only (never exported). A flexible model
can learn to snap the pointer onto the 13 calibration dots, which looks good on the dots and is wrong everywhere
else, so the heavy model only "wins" if it also beats the ridge with the person's dots held out of training as
well (the dot check: each quarter of the dots predicted by models trained without those dots).

--out writes the `correction=` lines (fitted on all rows; the comment lines say what leave-one-person-out showed) and
<out>.check.tsv (rows with the features and the expected result, for a C# self test). --calibration CAL
--merged-out OUT writes CAL with its old correction lines replaced by the new ones, but only when the correction
helped leave-one-person-out (--force: anyway).
"""
import argparse
import datetime
import math
import os
import sys
from pathlib import Path

os.environ.setdefault("OMP_NUM_THREADS", "2")

import numpy as np

from common import (TAPE_MODELS, Screen, distance_groups, fmt, group_order, hold_ids, load_folds, median, pct,
                    read_tsv, safe_name)

FEATURES = ["u0", "v0", "u0v0", "u0sq", "v0sq", "hand_dx", "hand_dy", "hand_dz", "dist", "side", "tape_forearm"]
ALPHAS = [0.01, 0.1, 1.0, 10.0, 100.0]
DEFAULT_ALPHA = 1.0
MAX_SHIFT = 0.08          # viewport units (11.5 cm across, 6.5 cm up on a 65" TV)
DOT_FOLDS = 4
FORMAT_VERSION = 1


# ---------------------------------------------------------------- features (twin of PointingCorrection.Feature)

def _vec(t, name):
    """A joint as the C# reader sees it: empty cells are 0; Has = finite and not (0, 0, 0)."""
    v = np.nan_to_num(t.vec(name), nan=0.0, posinf=0.0, neginf=0.0)
    return v, np.any(v != 0.0, axis=1)


def tape_found(t):
    """TapeFound as the C# reader makes it: tape_found = 1 and a ray (or a point to make one from)."""
    _, has_ray = _vec(t, "tape_ray")
    _, has_point = _vec(t, "tape_point")
    return (np.nan_to_num(t["tape_found"]) > 0.5) & (has_ray | has_point)


def features(t, pu, pv):
    """The (n, len(FEATURES)) feature matrix exactly as PointingCorrection.Feature (C#): camera
    space, metres, radians; a missing joint (0, 0, 0) gives 0."""
    u0, v0 = pu - 0.5, pv - 0.5
    (hand, has_hand), (ss, has_s) = _vec(t, "hand"), _vec(t, "spine_shoulder")
    (elbow, has_elbow), (tape, _) = _vec(t, "elbow"), _vec(t, "tape_point")
    a, b = tape - hand, hand - elbow
    na, nb = np.linalg.norm(a, axis=1), np.linalg.norm(b, axis=1)
    ok = tape_found(t) & has_hand & has_elbow & (na >= 0.01) & (nb >= 0.01)
    with np.errstate(invalid="ignore", divide="ignore"):
        cos = np.sum(a * b, axis=1) / (na * nb)
    ang = np.where(ok, np.arccos(np.clip(np.nan_to_num(cos), -1.0, 1.0)), 0.0)
    d = hand - ss
    both = has_hand & has_s
    cols = {"u0": u0, "v0": v0, "u0v0": u0 * v0, "u0sq": u0 * u0, "v0sq": v0 * v0,
            "hand_dx": np.where(both, d[:, 0], 0.0), "hand_dy": np.where(both, d[:, 1], 0.0),
            "hand_dz": np.where(both, d[:, 2], 0.0),
            "dist": np.where(has_s, ss[:, 2] - 2.0, 0.0), "side": np.where(has_s, ss[:, 0], 0.0),
            "tape_forearm": ang}
    return np.stack([cols[f] for f in FEATURES], axis=1)


# ---------------------------------------------------------------- models

class RidgeCorrection:
    """Weighted ridge on standardised, clamped features; exported in raw units (the weights fold the scaling in).
    Zero-mean: the correction does not move the pointer on average over its training frames (the bias only offsets
    the features' means). A constant shift is the fit's job; in a leave-one-person-out test it looks useful for a
    spurious reason (without the held-out person the robust fit leans to the others, and their mean residual points
    toward people like the held-out one), and in the final fit on everybody that effect is gone."""

    def __init__(self, alpha=DEFAULT_ALPHA, max_shift=MAX_SHIFT):
        self.alpha, self.max_shift = alpha, max_shift

    def fit(self, X, Y, w):
        self.lo = _wpercentile(X, w, 1.0)
        self.hi = _wpercentile(X, w, 99.0)
        Xc = np.clip(X, self.lo, self.hi)
        sw = w / w.sum()
        mu = sw @ Xc
        sd = np.sqrt(sw @ (Xc - mu) ** 2)
        sd[sd < 1e-9] = 1.0
        Z = (Xc - mu) / sd
        ym = sw @ Y
        A = (Z * sw[:, None]).T @ Z + self.alpha * np.eye(X.shape[1])
        coef_z = np.linalg.solve(A, (Z * sw[:, None]).T @ (Y - ym))
        self.coef = coef_z / sd[:, None]            # (features, 2)
        self.bias = -(mu @ self.coef)               # zero mean over the training frames (see the class comment)
        return self

    def predict(self, X):
        d = np.clip(X, self.lo, self.hi) @ self.coef + self.bias
        return np.clip(d, -self.max_shift, self.max_shift)


class HeavyCorrection:
    """Gradient boosting per output (comparison only, never exported); zero-mean like the ridge."""

    def __init__(self, max_shift=MAX_SHIFT):
        self.max_shift = max_shift

    def fit(self, X, Y, w):
        from sklearn.ensemble import HistGradientBoostingRegressor
        self.models = [HistGradientBoostingRegressor(max_depth=3, max_iter=150, learning_rate=0.05,
                                                     min_samples_leaf=40, l2_regularization=1.0, random_state=0)
                       .fit(X, Y[:, k] - np.average(Y[:, k], weights=w), sample_weight=w) for k in range(2)]
        return self

    def predict(self, X):
        d = np.stack([m.predict(X) for m in self.models], axis=1)
        return np.clip(d, -self.max_shift, self.max_shift)


def _wpercentile(X, w, q):
    out = np.empty(X.shape[1])
    for j in range(X.shape[1]):
        o = np.argsort(X[:, j])
        cw = np.cumsum(w[o])
        out[j] = X[o[min(len(o) - 1, np.searchsorted(cw, q / 100.0 * cw[-1]))], j]
    return out


# ---------------------------------------------------------------- one prediction table, ready for many fits

class Prepared:
    """A pred table with the base model's features, residuals and errors computed once."""

    def __init__(self, t, model, screen):
        self.t = t
        self.pu, self.pv = t.pred(model)
        self.X = features(t, self.pu, self.pv)
        self.R = np.stack([t["u"] - self.pu, t["v"] - self.pv], axis=1)
        self.w_m, self.h_m = screen.width, screen.height
        self.err = self.cm(np.zeros((t.n, 2)), np.ones(t.n, dtype=bool))
        self.ok = np.isfinite(self.err) & np.all(np.isfinite(self.X), axis=1)
        if model in TAPE_MODELS:
            self.ok &= tape_found(t)
        self.holds = hold_ids(t)
        self.dot_fold = dot_folds(t)

    def cm(self, d, rows):
        """Error (cm) of the base + shift d (len(rows) x 2) on the rows."""
        du = self.pu[rows] + d[:, 0] - self.t["u"][rows]
        dv = self.pv[rows] + d[:, 1] - self.t["v"][rows]
        return np.hypot(du * self.w_m, dv * self.h_m) * 100.0

    def train_rows(self, mask):
        """Usable rows of mask without outliers (error > median + 4 MAD, at least 15 cm); weights 1 / hold size."""
        ok = self.ok & mask
        if ok.sum() < 50:
            return ok & False, None
        med = np.median(self.err[ok])
        mad = np.median(np.abs(self.err[ok] - med))
        ok &= self.err <= max(med + 4 * 1.4826 * mad, 15.0)
        _, inv, counts = np.unique(self.holds[ok], return_inverse=True, return_counts=True)
        w = np.zeros(self.t.n)
        w[ok] = 1.0 / counts[inv]
        return ok, w

    def fit(self, mask, make):
        rows, w = self.train_rows(mask)
        if not rows.any():
            return None
        return make().fit(self.X[rows], self.R[rows], w[rows])

    def score(self, corr, rows):
        rows = rows & self.ok
        return self.cm(corr.predict(self.X[rows]), rows), rows


def dot_folds(t):
    """Every row's dot group (0..DOT_FOLDS-1): the distinct dot positions sorted by (v, u), dealt out in turn, so
    every group has dots all over the TV (13 standard dots: 4/3/3/3)."""
    keys = np.round(t["v"] * 100) * 10000 + np.round(t["u"] * 100)
    positions = np.unique(keys[np.isfinite(keys)])
    if len(positions) < 2 * DOT_FOLDS:
        return np.zeros(t.n, dtype=int)
    rank = {k: i % DOT_FOLDS for i, k in enumerate(positions)}
    return np.array([rank.get(k, 0) for k in keys], dtype=int)


def held_out_errors(prep, groups, test_group, make, train_scope=None, dots_out=False):
    """Errors (cm) on test_group's usable rows by a correction trained on the other groups' rows (within
    train_scope); dots_out: each dot group by a correction trained also without those dots.
    Returns (base cm, corrected cm) or None."""
    scope = np.ones(prep.t.n, dtype=bool) if train_scope is None else train_scope
    base, corr = [], []
    folds = np.unique(prep.dot_fold) if dots_out else [None]
    for k in folds:
        dots = np.ones(prep.t.n, dtype=bool) if k is None else prep.dot_fold == k
        test = (groups == test_group) & dots & prep.ok
        if not test.any():
            continue
        c = prep.fit(scope & (groups != test_group) & (~dots if k is not None else True), make)
        if c is None:
            continue
        e, rows = prep.score(c, test)
        base.append(prep.err[rows])
        corr.append(e)
    if not base:
        return None
    return np.concatenate(base), np.concatenate(corr)


def choose_alpha(prep, groups, scope, max_shift):
    """The alpha with the lowest mean of per-group medians, each group held out in turn within the scope."""
    inner = group_order(groups[scope & prep.ok])
    if len(inner) < 2:
        return DEFAULT_ALPHA
    scores = []
    for a in ALPHAS:
        meds = []
        for g in inner:
            r = held_out_errors(prep, groups, g, lambda: RidgeCorrection(a, max_shift), scope)
            if r is not None:
                meds.append(median(r[1]))
        scores.append(np.mean(meds) if meds else math.inf)
    return ALPHAS[int(np.argmin(scores))]


def cross_validate(pred, folds, kind, model, screen, max_shift, heavy):
    """Per held-out group (person or distance): base / ridge / heavy errors (cm) on the same frames.
    folds = [(group, held, full)] from load_folds; without them the in-sample pred is split by group."""
    if folds:
        source = "base = geometry fitted without the held-out group"
        items = [(g, full) for g, _, full in folds]
    else:
        source = "base = geometry IN-SAMPLE (no --folds): the base is optimistic, the correction is still held out"
        keys = pred["person"] if kind == "lopo" else distance_groups(pred)
        items = [(safe_name(g), pred) for g in group_order(keys)]
    rows = []
    for g, t in items:
        if f"pred_{model}_u" not in t:
            continue
        prep = Prepared(t, model, screen)
        groups = np.array([safe_name(k) for k in (t["person"] if kind == "lopo" else distance_groups(t))],
                          dtype=object)
        scope = groups != g
        alpha = choose_alpha(prep, groups, scope, max_shift)
        r = held_out_errors(prep, groups, g, lambda: RidgeCorrection(alpha, max_shift))
        if r is None:
            continue
        row = {"group": g, "n": len(r[0]), "alpha": alpha, "base": r[0], "ridge": r[1]}
        if heavy:
            n = len(r[1])
            h = held_out_errors(prep, groups, g, lambda: HeavyCorrection(max_shift))
            row["heavy"] = h[1] if h is not None and len(h[1]) == n else np.full(n, np.nan)
            if kind == "lopo":       # the dot check (see the top)
                rd = held_out_errors(prep, groups, g, lambda: RidgeCorrection(alpha, max_shift), dots_out=True)
                hd = held_out_errors(prep, groups, g, lambda: HeavyCorrection(max_shift), dots_out=True)
                row["ridge_dots"] = rd[1] if rd is not None else np.array([np.nan])
                row["heavy_dots"] = hd[1] if hd is not None else np.array([np.nan])
        rows.append(row)
    return rows, source


# ---------------------------------------------------------------- report

def cv_table(rows, heavy, title, source):
    cols = ["base", "ridge"] + (["heavy"] if heavy else [])
    lines = [title, f"  ({source})",
             f"  {'held out':<14}{'frames':>7}{'alpha':>7}" + "".join(f"{c + ' med':>11}{'p90':>7}" for c in cols)]
    for r in rows:
        lines.append(f"  {r['group']:<14}{r['n']:7d}{r['alpha']:7g}"
                     + "".join(f"{fmt(median(r[c]), 1, 11)}{fmt(pct(r[c], 90), 1, 7)}" for c in cols))
    if rows:
        cat = {c: np.concatenate([r[c] for r in rows]) for c in cols}
        lines.append(f"  {'all':<14}{len(cat['base']):7d}{'':7}"
                     + "".join(f"{fmt(median(cat[c]), 1, 11)}{fmt(pct(cat[c], 90), 1, 7)}" for c in cols))
    return lines


def verdict(rows, heavy):
    """(helps, lines) from leave-one-person-out only."""
    if len(rows) < 2:
        return False, ["cannot be shown: it needs at least 2 people (one is always held out) -> no correction"]
    cat = {c: np.concatenate([r[c] for r in rows]) for c in ("base", "ridge", "heavy") if c in rows[0]}
    base, ridge = median(cat["base"]), median(cat["ridge"])
    b90, r90 = pct(cat["base"], 90), pct(cat["ridge"], 90)
    better = sum(median(r["ridge"]) < median(r["base"]) for r in rows)
    worse = [r["group"] for r in rows if median(r["ridge"]) > median(r["base"]) + 1.0]
    need = math.ceil(0.6 * len(rows))
    helps = base - ridge >= max(0.5, 0.05 * base) and r90 <= b90 + 1.0 and better >= need and not worse
    lines = [f"ridge leave-one-person-out: median {base:.1f} -> {ridge:.1f} cm, p90 {b90:.1f} -> {r90:.1f} cm, "
             f"better for {better} of {len(rows)} people"
             + (f", worse by > 1 cm for {' '.join(worse)}" if worse else "")
             + (" -> HELPS" if helps else " -> does NOT clearly help: do not use it")]
    if heavy and "heavy" in cat:
        hv = median(cat["heavy"])
        hbetter = sum(median(r["heavy"]) < median(r["base"]) for r in rows)
        ref = ridge if helps else base
        rd = median(np.concatenate([r.get("ridge_dots", [np.nan]) for r in rows]))
        hd = median(np.concatenate([r.get("heavy_dots", [np.nan]) for r in rows]))
        dots_ok = hd == hd and rd == rd and hd <= rd - max(0.5, 0.05 * rd)
        clearly = hv <= ref - max(1.0, 0.10 * ref) and hbetter >= max(better, need) and dots_ok
        lines.append(f"heavy (gradient boosting) leave-one-person-out: median {hv:.1f} cm, better for {hbetter} "
                     f"of {len(rows)}; dot check (dots held out too): ridge {rd:.1f}, heavy {hd:.1f} cm -> "
                     + ("wins CLEARLY: structure the ridge features miss (worth a look; it is not exported)"
                        if clearly else "no clear win: ridge stays the recommendation"))
    return helps, lines


def export_lines(model, ridge, alpha, n_frames, n_holds, people, max_shift, notes):
    today = datetime.date.today().isoformat()
    out = [f"# correction: ridge on the residuals of {model} (kinect/ml/pointing/train_correction.py, {today})",
           f"# trained on {n_frames} frames ({n_holds} dot holds) of {len(people)} people: {' '.join(people)}; "
           f"alpha {alpha:g}"]
    out += [f"# {s}" for s in notes]
    out += [f"correction=version {FORMAT_VERSION}", f"correction=base {model}",
            f"correction=max_shift {max_shift:g}",
            f"correction=bias {ridge.bias[0]:.6g} {ridge.bias[1]:.6g}"]
    for j, name in enumerate(FEATURES):
        out.append(f"correction=feature {name} {ridge.coef[j, 0]:.6g} {ridge.coef[j, 1]:.6g} "
                   f"{ridge.lo[j]:.6g} {ridge.hi[j]:.6g}")
    return out


def write_check(path, prep, model, ridge, rows, count=40):
    idx = np.flatnonzero(rows)
    if len(idx) == 0:
        return
    idx = idx[np.linspace(0, len(idx) - 1, min(count, len(idx))).astype(int)]
    d = ridge.predict(prep.X)
    header = prep.t.header + ["base_u", "base_v"] + [f"f_{f}" for f in FEATURES] + ["corr_u", "corr_v"]
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(f"# check rows of the correction (base model {model}): the features f_* from the row's inputs and "
                f"base_u/base_v, corr = base + the correction\n")
        f.write("\t".join(header) + "\n")
        for i in idx:
            vals = [prep.pu[i], prep.pv[i]] + list(prep.X[i]) + [prep.pu[i] + d[i, 0], prep.pv[i] + d[i, 1]]
            f.write(prep.t.lines[i] + "\t" + "\t".join(f"{x:.9g}" for x in vals) + "\n")


def merge_into(calibration, lines, out_path):
    """The calibration's lines without old correction lines / comments, then the new correction lines."""
    keep, in_comment = [], False
    with open(calibration, encoding="utf-8-sig") as f:
        for line in f:
            s = line.strip()
            if s.startswith("# correction"):
                in_comment = True            # our comment block: it and the '#' lines right after it go
                continue
            if in_comment and s.startswith("#"):
                continue
            in_comment = False
            if s.startswith("correction="):
                continue
            keep.append(line.rstrip("\r\n"))
    while keep and not keep[-1].strip():
        keep.pop()
    with open(out_path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(keep + lines) + "\n")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("pred")
    ap.add_argument("--folds", help="folder with lopo-*.pred.tsv / lodo-*.pred.tsv (run_all.sh)")
    ap.add_argument("--model", help="the base model (default: the fitter's choice, the best_model column)")
    ap.add_argument("--out", help="write the correction= lines here (+ <out>.check.tsv)")
    ap.add_argument("--calibration", help="the calibration file the correction goes into")
    ap.add_argument("--merged-out", help="write --calibration + the correction here (only if it helped)")
    ap.add_argument("--force", action="store_true", help="merge even if it did not help leave-one-person-out")
    ap.add_argument("--max-shift", type=float, default=MAX_SHIFT)
    ap.add_argument("--alpha", type=float, help="the exported ridge's strength (default: chosen leave-one-person-out)")
    ap.add_argument("--no-heavy", action="store_true", help="skip the gradient-boosting comparison")
    ap.add_argument("--report", help="also write the report here")
    args = ap.parse_args()

    pred = read_tsv(args.pred)
    screen = Screen(pred.meta)
    models = pred.models()
    model = args.model or pred.best_model() or (models[0] if models else None)
    if model not in models:
        sys.exit(f"base model {model!r} has no pred columns in {args.pred} (has: {' '.join(models)})")
    heavy = not args.no_heavy
    lopo, lodo = load_folds(args.folds, "lopo"), load_folds(args.folds, "lodo")
    chosen = "--model" if args.model else "the fitter's choice"
    out = [f"correction on top of {model} ({chosen}); features: {' '.join(FEATURES)}; max shift {args.max_shift:g}",
           ""]

    rows_p, src_p = cross_validate(pred, lopo, "lopo", model, screen, args.max_shift, heavy)
    out += cv_table(rows_p, heavy, "leave-one-person-out (median / p90 cm on the held-out person's frames):",
                    src_p)
    helps, lines = verdict(rows_p, heavy)
    rows_d, src_d = cross_validate(pred, lodo, "lodo", model, screen, args.max_shift, heavy)
    if len(rows_d) >= 2:
        out += [""] + cv_table(rows_d, heavy, "leave-one-distance-out (second check):", src_d)
    out += ["", "verdict:"] + [f"  {s}" for s in lines]

    if args.out:
        prep = Prepared(pred, model, screen)
        everything = np.ones(pred.n, dtype=bool)
        people = np.array([safe_name(p) for p in pred["person"]], dtype=object)
        alpha = args.alpha if args.alpha else choose_alpha(prep, people, everything, args.max_shift)
        ridge = prep.fit(everything, lambda: RidgeCorrection(alpha, args.max_shift))
        if ridge is None:
            sys.exit("too few usable rows to train a correction")
        used, _ = prep.train_rows(everything)
        d = ridge.predict(prep.X[used])
        shift = median(np.hypot(d[:, 0] * screen.width, d[:, 1] * screen.height) * 100)
        notes = [lines[0], src_p if rows_p else "no leave-one-person-out test",
                 f"typical shift (median over the training frames): {shift:.1f} cm"]
        exported = export_lines(model, ridge, alpha, int(used.sum()), len(np.unique(prep.holds[used])),
                                group_order(pred["person"][used]), args.max_shift, notes)
        Path(args.out).parent.mkdir(parents=True, exist_ok=True)
        with open(args.out, "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(exported) + "\n")
        check = str(Path(args.out).with_suffix("")) + ".check.tsv"
        write_check(check, prep, model, ridge, used)
        out.append(f"  wrote {args.out} (alpha {alpha:g}, typical shift {shift:.1f} cm) and {check}")
        if args.calibration and args.merged_out:
            if helps or args.force:
                merge_into(args.calibration, exported, args.merged_out)
                out.append(f"  wrote {args.merged_out} = {args.calibration} + the correction"
                           + ("" if helps else " (--force: it did NOT help leave-one-person-out)"))
            else:
                out.append(f"  NOT merged into {args.calibration}: not shown to help leave-one-person-out "
                           f"(--force to merge anyway)")
    text = "\n".join(out) + "\n"
    print(text, end="")
    if args.report:
        with open(args.report, "w", encoding="utf-8") as f:
            f.write(text)


if __name__ == "__main__":
    main()
