"""The agreed evaluation protocol (kinect/ml/data/README.md) for the trained stroke classifier.

  (a) leave one session out ("cross-session"): for every session, train on the others and test on it
      (with sessions 1 and 2 only: train 1 / test 2 and train 2 / test 1);
  (b) leave-one-repetition-out (rep_group) on the pooled data.

In every fold, model and threshold are chosen on the training strokes only (models.select, inner
cross-validation) and augmentation only uses the training strokes. Strokes the bridge never classifies
(segmenter too_long / lost_tracking) count as "no cast". The uncertain stroke is reported on its own.

Usage (from kinect/ml/model):
  ../.venv/bin/python evaluate.py                    # the full protocol, with augmentation
  ../.venv/bin/python evaluate.py --no-augment       # the same without augmentation
  ../.venv/bin/python evaluate.py --synthetic ../data/synthetic_strokes.jsonl   # + synthetic strokes (the veto model's recipe)
  ../.venv/bin/python evaluate.py --only cross       # only the cross-session part
  ../.venv/bin/python evaluate.py --no-ready-raises  # without the "raise into another ready position" augmentation
  ../.venv/bin/python evaluate.py --without-pieces   # the zigzag pieces left out of training (still tested)
  ../.venv/bin/python evaluate.py --bridge-baseline  # the same tables for what the current bridge did (bridge_* fields)
  ../.venv/bin/python evaluate.py --only cross --folds person   # leave one PERSON out (the first student's 3 sessions = "old")
  ../.venv/bin/python evaluate.py --dataset ../data/strokes.irtip.jsonl   # another dataset (the --ir-tip strokes)
Writes the per-stroke results to ../work/eval_<name>.jsonl and prints the tables.

With the class recordings every class person is one session (labeling/class_common.py), so the cross-session
folds are leave one person out for them; the summary then also gives the old sessions and the class people
separately. LORO (one fold per repetition) is far too slow with them: use --only cross. With more than 5 sessions
in a training fold the inner model choice uses 5 folds of whole sessions (models.inner_folds).
"""
import argparse
import json
import os
from collections import Counter, defaultdict
from pathlib import Path

os.environ.setdefault("OMP_NUM_THREADS", "1")  # one thread per worker: the folds run in parallel

import numpy as np
from joblib import Parallel, delayed

from dataset import DATASET, ML_DIR, SPELLS, fold_key, fold_keys, fold_name, load
from features import segment_from_frames
from models import CANDIDATES, decide, train

NONE_KINDS = ["raise", "lower", "return", "adjust", "fidget", "move", "walk_out", "zigzag_piece"]


def load_synthetic(path):
    """Strokes exported from 'WandBridge synth' recordings with 'WandBridge segments' (label = the recording's gesture)."""
    out = []
    with open(path, encoding="utf-8") as f:
        for line in f:
            row = json.loads(line)
            if row["segmenter"] != "completed":
                continue
            t, p = segment_from_frames(row["frames"])
            out.append((t, p, ["none", "thrust", "circle", "zigzag", "swipe_up"].index(row["recording_label"])))
    return out


def run_fold(name, train_strokes, test_strokes, seed, augment, extra, candidates):
    model = train(train_strokes, candidates, seed, augment, extra)
    results = []
    for s in test_strokes:
        p = model.proba(s.features[None, :])[0] if s.classified else None
        results.append({
            "fold": name, "id": s.id, "session": s.session, "label": s.label, "kind": s.kind,
            "uncertain": s.uncertain, "classified": s.classified,
            "cast": decide(s, p, model.threshold),
            "proba": None if p is None else [round(float(v), 4) for v in p],
            "threshold": model.threshold, "model": model.candidate.name,
        })
    return results


def folds(strokes, only, trainable=lambda s: True, by="session"):
    """(name, training strokes, test strokes); trainable: which strokes may be in a training fold.
    by: the cross-session folds per "session" or per "person" (dataset.fold_key)."""
    if only in ("all", "cross"):
        for k in fold_keys(strokes, by):
            yield (fold_name(k, by), [s for s in strokes if fold_key(s, by) != k and trainable(s)],
                   [s for s in strokes if fold_key(s, by) == k])
    if only in ("all", "loro"):
        for g in sorted({s.group for s in strokes}):
            yield "pooled LORO", [s for s in strokes if s.group != g and trainable(s)], [s for s in strokes if s.group == g]


def table(results):
    """Per gesture correct / wrong / missed, and the false spells on non-spell strokes."""
    lines = []
    rows = [r for r in results if not r["uncertain"]]
    lines.append("| gesture | strokes | correct | wrong spell | missed |")
    lines.append("|---|---|---|---|---|")
    total = Counter()
    for g in SPELLS:
        mine = [r for r in rows if r["label"] == g]
        correct = sum(r["cast"] == g for r in mine)
        wrong = [r["cast"] for r in mine if r["cast"] not in (None, g)]
        missed = sum(r["cast"] is None for r in mine)
        total.update(n=len(mine), c=correct, w=len(wrong), m=missed)
        wrong_text = f"{len(wrong)}" + (f" ({', '.join(f'{k} {v}' for k, v in Counter(wrong).items())})" if wrong else "")
        lines.append(f"| {g} | {len(mine)} | {correct} | {wrong_text} | {missed} |")
    lines.append(f"| all spells | {total['n']} | {total['c']} | {total['w']} | {total['m']} |")
    lines.append("")
    lines.append("| non-spell stroke | strokes | false spells |")
    lines.append("|---|---|---|")
    nones = [r for r in rows if r["label"] == "none"]
    for k in NONE_KINDS + sorted({r["kind"] for r in nones} - set(NONE_KINDS)):  # e.g. circle_piece (class)
        mine = [r for r in nones if r["kind"] == k]
        if not mine:
            continue
        false = [r for r in mine if r["cast"] is not None]
        detail = ", ".join(f"{r['id']} {r['cast']}" for r in false)
        lines.append(f"| {k} | {len(mine)} | {len(false)}{' (' + detail + ')' if detail else ''} |")
    false_total = sum(r["cast"] is not None for r in nones)
    lines.append(f"| all non-spell | {len(nones)} | {false_total} |")
    unc = [r for r in results if r["uncertain"]]
    for r in unc:
        lines.append("")
        lines.append(f"Uncertain stroke {r['id']} ({r['label']}): "
                     + ("not classified (segmenter did not complete it)" if not r["classified"] else f"cast {r['cast']}"))
    return "\n".join(lines)


def summary_line(results):
    rows = [r for r in results if not r["uncertain"]]
    spells = [r for r in rows if r["label"] != "none"]
    correct = sum(r["cast"] == r["label"] for r in spells)
    wrong = sum(r["cast"] not in (None, r["label"]) for r in spells)
    false = sum(r["cast"] is not None for r in rows if r["label"] == "none")
    return f"{correct}/{len(spells)} correct, {wrong} wrong, {len(spells) - correct - wrong} missed, {false} false spells"


def bridge_baseline(strokes):
    """The tables for what the bridge that exported the dataset did (bridge_* fields), per session. Sessions in the
    shipped files' training data are in-sample (ml/README.md says which); the others are held out. A joined spell
    (a zigzag in pieces) counts here only through its own record's bridge_* fields (those of its last piece):
    labeling/bridge_report.py scores joins exactly."""
    for session in sorted({s.session for s in strokes}):
        title = f"current bridge, session {session}"
        results = [{
            "fold": title, "id": s.id, "session": s.session, "label": s.label, "kind": s.kind,
            "uncertain": s.uncertain, "classified": s.classified,
            "cast": s.bridge_gesture if s.bridge == "spell" else None,
        } for s in strokes if s.session == session]
        print(f"\n### {title}: {summary_line(results)}\n")
        print(table(results))


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--no-augment", action="store_true")
    ap.add_argument("--synthetic", help="JSON lines of synthetic strokes to add to every training fold")
    ap.add_argument("--only", choices=["all", "cross", "loro"], default="all")
    ap.add_argument("--candidate", help="evaluate only this candidate (by name) instead of choosing")
    ap.add_argument("--name", default=None, help="name of the output file in ../work")
    ap.add_argument("--no-ready-raises", action="store_true")
    ap.add_argument("--without-pieces", action="store_true",
                    help="leave the zigzag pieces (parts zigzag_piece) out of every training fold; they are still tested")
    ap.add_argument("--bridge-baseline", action="store_true",
                    help="print the tables for what the current bridge did (shipped templates, trained on session 1)")
    ap.add_argument("--seed", type=int, default=0)
    ap.add_argument("--jobs", type=int, default=-1)
    ap.add_argument("--dataset", default=str(DATASET), help="the labeled strokes (default: data/strokes.jsonl)")
    ap.add_argument("--folds", choices=["session", "person"], default="session",
                    help="cross-session folds: one per session (default) or one per person (the first student = 'old')")
    args = ap.parse_args()

    if args.no_ready_raises:
        os.environ["WAND_READY_RAISES"] = "0"  # read by augment.py, also in the worker processes
        import augment
        augment.RAISE_TARGETS = False
    strokes = load(args.dataset)
    if args.bridge_baseline:
        bridge_baseline(strokes)
        return
    extra = load_synthetic(args.synthetic) if args.synthetic else None
    candidates = [c for c in CANDIDATES if c.name == args.candidate] if args.candidate else CANDIDATES
    if not candidates:
        raise SystemExit("unknown candidate; choose from: " + ", ".join(c.name for c in CANDIDATES))

    trainable = (lambda s: s.parts != "zigzag_piece") if args.without_pieces else (lambda s: True)
    jobs = list(folds(strokes, args.only, trainable, args.folds))
    outputs = Parallel(n_jobs=args.jobs)(
        delayed(run_fold)(name, tr, te, args.seed, not args.no_augment, extra, candidates) for name, tr, te in jobs)
    results = [r for out in outputs for r in out]

    name = args.name or ("noaug" if args.no_augment else "aug") + ("_synth" if extra else "") + (
        "_noready" if args.no_ready_raises else "") + ("_nopieces" if args.without_pieces else "") + (
        "_" + args.candidate.replace(" ", "_").replace("=", "") if args.candidate else "")
    name += (f".{Path(args.dataset).stem}" if Path(args.dataset).name != "strokes.jsonl" else "") + (
        ".person" if args.folds == "person" else "")
    out_path = ML_DIR / "work" / f"eval_{name}.jsonl"
    out_path.parent.mkdir(exist_ok=True)
    with open(out_path, "w", encoding="utf-8") as f:
        for r in results:
            f.write(json.dumps(r) + "\n")

    by_fold = defaultdict(list)
    choices = defaultdict(Counter)  # per protocol part: how often each (model, threshold) was chosen
    for out in outputs:
        if out:
            choices[out[0]["fold"]][(out[0]["model"], out[0]["threshold"])] += 1
        for r in out:
            by_fold[r["fold"]].append(r)
    for fold, rs in by_fold.items():
        chosen = choices[fold]
        print(f"\n### {fold}: {summary_line(rs)}")
        print("chosen on the training strokes: " + ", ".join(f"{m} threshold {t}" + (f" ({n} folds)" if len(chosen) > 1 else "")
                                                           for (m, t), n in chosen.most_common()))
        print()
        print(table(rs))
    person = {s.id: s.person for s in strokes}
    cross = [r for fold, rs in by_fold.items() if fold != "pooled LORO" for r in rs]
    if cross and any(person[r["id"]] != "old" for r in cross):
        what = "session" if args.folds == "session" else "person"
        print(f"\n### leave one {what} out, old sessions vs class people")
        print(f"old sessions (first student): {summary_line([r for r in cross if person[r['id']] == 'old'])}")
        print(f"class people:                 {summary_line([r for r in cross if person[r['id']] != 'old'])}")
        print(f"all:                          {summary_line(cross)}")
        for p in sorted({person[r["id"]] for r in cross} - {"old"}):
            print(f"   {p}: {summary_line([r for r in cross if person[r['id']] == p])}")
    print(f"\nPer-stroke results: {out_path}")


if __name__ == "__main__":
    main()
