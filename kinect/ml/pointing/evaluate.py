"""How well each aim model points: the error on the TV in cm and degrees, per person, per distance, per dot region,
and leave-one-person-out / leave-one-distance-out.

  python evaluate.py PRED.tsv [--folds DIR] [--calibration calib.txt] [--out report.txt]

PRED.tsv = the fitter's --predictions (pred_<model>_u/v for every model, fitted on ALL rows: in-sample).
--folds DIR: the out-of-fold predictions made by run_all.sh (DIR/lopo-<person>.pred.tsv: fitted without that
person; DIR/lodo-<distance>.pred.tsv: without that distance); only their held-out rows are scored. These are the
honest numbers: a model is only better if it is better there.

Error = the distance on the TV between the predicted point and the dot (65" 16:9 = 143.9 x 80.9 cm unless the file
says # screen_inches=...). Degrees = that error seen from the player: exact from the head with the fitted screen pose
(--calibration: the fit's calibration file, or # screen_center/right/up in PRED), else atan(error / the player's
distance from the sensor).
Columns: valid = rows with a prediction (tape models need the tape); median / p90 over frames;
bias = the median over dot holds of the hold's median point's error (what a correction could remove);
jitter = the median distance of a hold's frames from the hold's median point (noise; the live filter's job).
"""
import argparse
import sys

import numpy as np

from common import (Screen, distance_groups, dot_regions, errors, fmt, group_order, hold_ids, load_folds,
                    median, pct, read_keys, read_tsv)


def hold_bias_jitter(t, pu, pv, screen):
    """Median over holds of the hold-median error (bias, cm) and of the within-hold spread (jitter, cm)."""
    ok = np.isfinite(pu) & np.isfinite(pv)
    holds = hold_ids(t)
    bias, jitter = [], []
    for h in np.unique(holds[ok]):
        m = ok & (holds == h)
        mu, mv = np.median(pu[m]), np.median(pv[m])
        bias.append(np.hypot((mu - t["u"][m][0]) * screen.width, (mv - t["v"][m][0]) * screen.height))
        jitter.append(np.median(np.hypot((pu[m] - mu) * screen.width, (pv[m] - mv) * screen.height)))
    return median(bias) * 100, median(jitter) * 100


def summary_table(t, models, screen, title):
    lines = [title, f"  {'model':<12}{'valid':>7}{'median':>8}{'p90':>7}{'deg':>6}{'bias':>7}{'jitter':>7}"
                    "   (cm on the TV; deg = median)"]
    for m in models:
        pu, pv = t.pred(m)
        cm, deg = errors(t, pu, pv, screen)
        b, j = hold_bias_jitter(t, pu, pv, screen)
        lines.append(f"  {m:<12}{np.mean(np.isfinite(cm)) * 100:6.0f}%{fmt(median(cm), 1, 8)}{fmt(pct(cm, 90), 1, 7)}"
                     f"{fmt(median(deg), 2, 6)}{fmt(b, 1, 7)}{fmt(j, 1, 7)}")
    return lines


def breakdown(t, groups, models, screen, title):
    """Median cm per group (rows) and model (columns)."""
    lines = [title, f"  {'':<16}{'rows':>6}" + "".join(f"{m:>12}" for m in models)]
    err = {m: errors(t, *t.pred(m), screen)[0] for m in models}
    for g in group_order(groups):
        sel = groups == g
        lines.append(f"  {str(g):<16}{int(sel.sum()):6d}" + "".join(fmt(median(err[m][sel]), 1, 12) for m in models))
    return lines


def folds_table(folds, models, screen, title):
    """Per held-out group: median cm of every model on that group's rows (from the fit without it); then pooled."""
    if not folds:
        return [], None
    lines = [title, f"  {'held out':<16}{'rows':>6}" + "".join(f"{m:>12}" for m in models)]
    pooled = {m: [] for m in models}
    pooled_deg = {m: [] for m in models}
    per_group = {m: [] for m in models}
    for group, held, _ in folds:
        row = f"  {group:<16}{held.n:6d}"
        for m in models:
            if f"pred_{m}_u" not in held:
                row += fmt(np.nan, 1, 12)
                continue
            cm, deg = errors(held, *held.pred(m), screen)
            pooled[m].append(cm)
            pooled_deg[m].append(deg)
            per_group[m].append(median(cm))
            row += fmt(median(cm), 1, 12)
        lines.append(row)
    cat = {m: np.concatenate(pooled[m]) if pooled[m] else np.array([np.nan]) for m in models}
    catd = {m: np.concatenate(pooled_deg[m]) if pooled_deg[m] else np.array([np.nan]) for m in models}
    lines.append(f"  {'all, median':<22}" + "".join(fmt(median(cat[m]), 1, 12) for m in models))
    lines.append(f"  {'all, p90':<22}" + "".join(fmt(pct(cat[m], 90), 1, 12) for m in models))
    lines.append(f"  {'all, median deg':<22}" + "".join(fmt(median(catd[m]), 2, 12) for m in models))
    lines.append(f"  {'mean of groups':<22}" + "".join(fmt(float(np.mean(per_group[m])) if per_group[m] else np.nan,
                                                         1, 12) for m in models))
    best = min(models, key=lambda m: (median(cat[m]) if median(cat[m]) == median(cat[m]) else 1e9))
    return lines, (best, median(cat[best]), pct(cat[best], 90))


def report(pred_path, folds_dir=None, calibration=None):
    t = read_tsv(pred_path)
    models = t.models()
    if not models:
        sys.exit(f"{pred_path}: no pred_<model>_u/v columns (run the fitter with --predictions)")
    screen = Screen({**t.meta, **(read_keys(calibration) if calibration else {})})
    dists = distance_groups(t)
    people = group_order(t["person"])
    out = [f"pointing evaluation: {pred_path}",
           f"  {t.n} frames, {len(people)} people ({' '.join(people)}), distances {' '.join(group_order(dists))}, "
           f"{len(np.unique(hold_ids(t)))} dot holds; {screen.describe()}"]
    if "predictions" in t.meta:
        out.append(f"  NOTE: predictions = {t.meta['predictions']}")
    out.append("")
    out += summary_table(t, models, screen, "in-sample (the fit saw every row; optimistic):")
    out.append("")
    out += breakdown(t, t["person"], models, screen, "in-sample median cm per person:")
    out += breakdown(t, dists, models, screen, "in-sample median cm per distance:")
    out += breakdown(t, dot_regions(t), models, screen, "in-sample median cm per dot region:")
    verdict, best_p = [], None
    lopo = load_folds(folds_dir, "lopo")
    lodo = load_folds(folds_dir, "lodo")
    lines, best_p = folds_table(lopo, models, screen,
                                "leave-one-person-out (fit without the person, median cm on that person):")
    if lines:
        out += [""] + lines
        verdict.append(f"best leave-one-person-out: {best_p[0]} (median {best_p[1]:.1f} cm, p90 {best_p[2]:.1f} cm)")
    lines, best_d = folds_table(lodo, models, screen,
                                "leave-one-distance-out (fit without the distance, median cm on it):")
    if lines:
        out += [""] + lines
        verdict.append(f"best leave-one-distance-out: {best_d[0]} (median {best_d[1]:.1f} cm, p90 {best_d[2]:.1f} cm)")
    if not lopo and not lodo:
        verdict.append("no out-of-fold predictions (--folds): only in-sample numbers, which flatter every model")
    fitter = t.best_model()
    if fitter:
        verdict.append(f"the fitter chose: {fitter}")
        if best_p and best_p[0] != fitter:
            verdict.append(f"  ({best_p[0]} is better on held-out people; to force it: fit ... --models {best_p[0]})")
    out += ["", "verdict:"] + [f"  {v}" for v in verdict]
    return out


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("pred")
    ap.add_argument("--folds", help="folder with lopo-*.pred.tsv / lodo-*.pred.tsv (run_all.sh)")
    ap.add_argument("--calibration", help="the fit's calibration file (its screen pose gives exact angles)")
    ap.add_argument("--out", help="also write the report here")
    args = ap.parse_args()
    text = "\n".join(report(args.pred, args.folds, args.calibration)) + "\n"
    print(text, end="")
    if args.out:
        with open(args.out, "w", encoding="utf-8") as f:
            f.write(text)


if __name__ == "__main__":
    main()
