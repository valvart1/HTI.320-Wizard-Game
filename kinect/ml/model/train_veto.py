"""Trains the veto model of the bridge's default classifier (WandBridge --classifier combined) and exports it.

The default classifier works in two steps (Wand.Gestures.Ml.TemplatesWithVeto):
  1. the template recognizer names the movement and decides whether it is a spell, as on its own;
  2. this small model may veto that spell: if "none" is its most likely class, the movement is no spell.
The veto never casts a spell and never changes which spell it is; it only removes spells.

The model is trained exactly like the --classifier ml model (train_final.py: the same 80 features,
candidates, augmentation and leave-one-session-out selection), on ALL real strokes PLUS the synthetic
textbook gestures in data/synthetic_strokes.jsonl (labeling/export_synthetic.sh). Those matter: trained on
the real strokes only, the model has seen one player's big gestures and calls a smaller, textbook zigzag
"none", which vetoed two thirds of the synthetic gestures (ml/README.md, "The decision").
The threshold in the file is not used by the veto (only "is none the most likely class?").

Writes:
  kinect/src/WandBridge/models/veto.txt                         (read by Wand.Gestures.Ml.MlpModel)
  kinect/src/Wand.Gestures.Tests/TestData/veto-check.jsonl      (id, probabilities, veto for every dataset
      stroke; the C# test TemplatesWithVetoTests recomputes them, with the inputs of gesture-mlp-check.jsonl)

Usage (from anywhere):  kinect/ml/.venv/bin/python kinect/ml/model/train_veto.py [--leave-out-session K --out FILE]
Running it again gives the same files (fixed seeds). Run train_final.py first if the dataset changed (the
check file of this model reuses its stroke inputs).
--leave-out-session K trains the model of one leave-one-session-out fold (all sessions but K) and writes only
the model, to FILE (for running the bridge itself on session K: ml/bridge_loso.sh). K is a session number
(1, 2, 3, a class person's 112701 ...), a class person (class-20261127/p01) or "old" (the first student's three
sessions: a leave-one-person-out fold).
--dataset FILE trains on another dataset (e.g. data/strokes.irtip.jsonl). The C# check file is only written with
the shipped model (no --out), or to --check-file.
--jobs N fits the inner folds of the model choice in N processes (default: all cores; the same model).
"""
import argparse
import json
import os
import sys
from collections import Counter
from pathlib import Path

os.environ.setdefault("OMP_NUM_THREADS", "1")

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dataset import DATASET, ML_DIR, load  # noqa: E402
from evaluate import load_synthetic  # noqa: E402
from features import stroke_features  # noqa: E402
from models import train  # noqa: E402
import train_final  # noqa: E402

KINECT_DIR = ML_DIR.parent
SYNTHETIC = ML_DIR / "data" / "synthetic_strokes.jsonl"
VETO_FILE = KINECT_DIR / "src" / "WandBridge" / "models" / "veto.txt"
CHECK_FILE = KINECT_DIR / "src" / "Wand.Gestures.Tests" / "TestData" / "veto-check.jsonl"
SEED = 0
ABOUT = [
    "# The veto model of WandBridge's default classifier (--classifier combined, Wand.Gestures.Ml.TemplatesWithVeto):",
    "# the templates name the spell, and if 'none' is this model's most likely class the movement is no spell.",
    "# Made by kinect/ml/model/train_veto.py from kinect/ml/data/strokes.jsonl and synthetic_strokes.jsonl.",
    "# Do not edit by hand: change the Python code and run it again (kinect/ml/README.md).",
]


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--leave-out-session", help="train without this session (a cross-session fold): a session "
                    "number, a class person (class-20261127/p01) or 'old' (the first student's three sessions)")
    ap.add_argument("--out", help="the model file to write (required with --leave-out-session)")
    ap.add_argument("--dataset", default=str(DATASET), help="the labeled strokes (default: data/strokes.jsonl)")
    ap.add_argument("--check-file", help="write the C# check file here (default: only with the shipped model)")
    ap.add_argument("--jobs", type=int, default=-1, help="processes for the inner folds (default: all cores)")
    args = ap.parse_args()
    if args.leave_out_session is not None and not args.out:
        ap.error("--leave-out-session needs --out (the shipped model is trained on every session)")
    strokes = load(args.dataset)
    if args.leave_out_session is not None:
        k = args.leave_out_session
        left = [s for s in strokes if str(s.session) == k or s.session_id == k or s.person == k]
        if not left:
            ap.error(f"no session '{k}' in {args.dataset}")
        left_ids = {s.id for s in left}
        strokes = [s for s in strokes if s.id not in left_ids]
    synthetic = load_synthetic(SYNTHETIC)
    usable = [s for s in strokes if s.classified and not s.uncertain]
    print(f"Training on {len(usable)} real strokes and {len(synthetic)} synthetic ones, plus the augmentations ...")
    model = train(strokes, seed=SEED, extra=synthetic, jobs=args.jobs)
    for name, t, u in model.info["selection"]:
        print(f"  {name:14s} utility {u:g} (leave one session out, as a classifier)")
    print(f"Chosen: {model.candidate.name}")

    out = Path(args.out) if args.out else VETO_FILE
    train_final.write_model(model, out, len(usable), about=ABOUT, extra_used=len(synthetic))
    exported = train_final.read_model(out)
    check_file = Path(args.check_file) if args.check_file else (CHECK_FILE if not args.out else None)
    if args.leave_out_session is not None or check_file is None:
        print(f"Wrote {out}" + (f" (trained without session {args.leave_out_session}" if args.leave_out_session else " (")
              + "; no check file)")
        return

    worst, vetoed = 0.0, Counter()
    with open(check_file, "w", encoding="utf-8", newline="\n") as f:
        for s in strokes:
            times, points = train_final.check_input(s)
            features = stroke_features(times, np.array(points, dtype=np.float32).astype(np.float64))
            if features is None:
                continue
            p = train_final.forward(exported, features)
            worst = max(worst, float(np.max(np.abs(p - model.proba(features[None, :])[0]))))
            veto = bool(int(np.argmax(p)) == 0)
            vetoed[(s.label != "none", veto)] += 1
            f.write(json.dumps({"id": s.id, "probabilities": [float(v) for v in p], "veto": veto},
                               separators=(",", ":")) + "\n")
    assert worst < 1e-9, f"the exported model differs from scikit-learn's by {worst}"
    print(f"Wrote {out} ({out.stat().st_size // 1024} KB)")
    print(f"Wrote {check_file}; on its own training data the model vetoes {vetoed[(False, True)]} of "
          f"{vetoed[(False, True)] + vetoed[(False, False)]} non-spell strokes and {vetoed[(True, True)]} of "
          f"{vetoed[(True, True)] + vetoed[(True, False)]} spell strokes (optimistic); file vs scikit-learn: {worst:.1e}")


if __name__ == "__main__":
    main()
