"""Trains the shipped stroke classifier on ALL real strokes and exports it for the bridge.

  1. chooses model and threshold with the same inner cross-validation as every evaluation fold
     (leave one session out: models.select), then fits that model on all strokes (with augmentation);
  2. writes the model as text: kinect/src/WandBridge/models/gesture-mlp.txt (read by Wand.Gestures.Ml.MlpModel);
  3. reads that file back and computes the probabilities with a plain numpy forward pass, which must
     equal scikit-learn's (so the file holds exactly the trained model);
  4. writes the check file kinect/src/Wand.Gestures.Tests/TestData/gesture-mlp-check.jsonl: for every
     stroke of the dataset the classifier's input (times, points), the features and the probabilities.
     The C# test MlStrokeClassifierTests recomputes them in C# and must agree within 1e-4.

Usage (from anywhere):  kinect/ml/.venv/bin/python kinect/ml/model/train_final.py [--dataset FILE] [--jobs N]
    [--out FILE --check-file FILE]
Running it again gives the same files (fixed seeds). --out writes the model elsewhere (then the check file only
with --check-file); --jobs N fits the inner folds of the model choice in N processes (default: all cores).
"""
import argparse
import datetime
import json
import os
import sys
from pathlib import Path

os.environ.setdefault("OMP_NUM_THREADS", "1")

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dataset import CLASSES, ML_DIR, load  # noqa: E402
from features import FEATURE_NAMES, stroke_features  # noqa: E402
from models import train  # noqa: E402

KINECT_DIR = ML_DIR.parent
MODEL_FILE = KINECT_DIR / "src" / "WandBridge" / "models" / "gesture-mlp.txt"
CHECK_FILE = KINECT_DIR / "src" / "Wand.Gestures.Tests" / "TestData" / "gesture-mlp-check.jsonl"
HEADER = "# Wand gesture model v1"
SEED = 0


def layers_of(model):
    """(activation, weights[out][in], bias[out]) per layer, for an MLP or a logistic regression."""
    net = model.net
    if hasattr(net, "coefs_"):  # MLPClassifier
        result = []
        for i, (w, b) in enumerate(zip(net.coefs_, net.intercepts_)):
            last = i == len(net.coefs_) - 1
            result.append(("softmax" if last else net.activation, w.T, b))
        return result
    return [("softmax", net.coef_, net.intercept_)]  # multinomial logistic regression


def num(v):
    """Shortest text that reads back as exactly the same double."""
    return repr(float(v))


ABOUT = [
    "# The trained stroke classifier for WandBridge --classifier ml (Wand.Gestures.Ml.MlpModel reads it).",
    "# Made by kinect/ml/model/train_final.py from kinect/ml/data/strokes.jsonl. Do not edit by hand:",
    "# change the Python code and run it again (kinect/ml/README.md).",
]


def write_model(model, path, strokes_used, about=ABOUT, extra_used=0):
    """The model as text. about: the comment lines that say what it is; extra_used: synthetic strokes."""
    lines = [HEADER] + list(about) + [
        f"# model: {model.candidate.name}, trained on {strokes_used} real strokes"
        + (f", {extra_used} synthetic ones" if extra_used else "")
        + f" and {model.info['training_rows'] - strokes_used - extra_used} augmented ones, {datetime.date.today().isoformat()}",
        "# chosen by leave-one-session-out on the training strokes: " + "; ".join(
            f"{name} threshold {t} utility {u:g}" for name, t, u in model.info["selection"]),
        "classes " + " ".join(CLASSES),
        f"threshold {model.threshold}",
        "features " + " ".join(FEATURE_NAMES),
        "mean " + " ".join(num(v) for v in model.scaler.mean_),
        "scale " + " ".join(num(v) for v in model.scaler.scale_),
    ]
    for activation, w, b in layers_of(model):
        lines.append(f"layer {activation} {w.shape[1]} {w.shape[0]}")
        lines += ["w " + " ".join(num(v) for v in row) for row in w]
        lines.append("b " + " ".join(num(v) for v in b))
    path.parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")


def read_model(path):
    """The model file read back (as the C# MlpModel does), for an independent forward pass."""
    model = {"layers": []}
    with open(path, encoding="utf-8") as f:
        for line in f:
            parts = line.split()
            if not parts or parts[0].startswith("#"):
                continue
            key, values = parts[0], parts[1:]
            if key in ("classes", "features"):
                model[key] = values
            elif key == "threshold":
                model[key] = float(values[0])
            elif key in ("mean", "scale"):
                model[key] = np.array([float(v) for v in values])
            elif key == "layer":
                model["layers"].append({"activation": values[0], "w": [], "b": None})
            elif key == "w":
                model["layers"][-1]["w"].append([float(v) for v in values])
            elif key == "b":
                model["layers"][-1]["b"] = np.array([float(v) for v in values])
    return model


def forward(model, features):
    x = (np.asarray(features) - model["mean"]) / model["scale"]
    for layer in model["layers"]:
        x = np.array(layer["w"]) @ x + layer["b"]
        if layer["activation"] == "relu":
            x = np.maximum(x, 0)
        elif layer["activation"] == "softmax":
            e = np.exp(x - x.max())
            x = e / e.sum()
        elif layer["activation"] != "identity":
            raise ValueError("activation " + layer["activation"])
    return x


def check_input(stroke):
    """The classifier's input for the check file, in short text that reads back exactly: times rounded to
    1 microsecond, points as float32 (what Vec3 holds) in their shortest form."""
    times = [round(float(t), 6) for t in stroke.times]
    points = [[float(str(np.float32(v))) for v in q] for q in stroke.points]
    assert all(np.float32(a) == np.float32(b) for q, r in zip(points, stroke.points) for a, b in zip(q, r))
    return times, points


def decision(model, p):
    """What MlStrokeClassifier decides: the best spell, and whether it is accepted."""
    best = 1 + int(np.argmax(p[1:]))
    return CLASSES[best], bool(int(np.argmax(p)) == best and p[best] >= model["threshold"])


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--dataset", help="the labeled strokes (default: data/strokes.jsonl)")
    ap.add_argument("--out", help="the model file to write (default: the shipped one)")
    ap.add_argument("--check-file", help="the C# check file to write (default: only with the shipped model)")
    ap.add_argument("--jobs", type=int, default=-1, help="processes for the inner folds (default: all cores)")
    args = ap.parse_args()
    model_file = Path(args.out) if args.out else MODEL_FILE
    check_file = Path(args.check_file) if args.check_file else (CHECK_FILE if not args.out else None)
    strokes = load(args.dataset) if args.dataset else load()
    usable = [s for s in strokes if s.classified and not s.uncertain]
    print(f"Training on {len(usable)} of {len(strokes)} strokes (the others are never classified by the bridge, "
          "or uncertain) plus their augmentations ...")
    model = train(strokes, seed=SEED, jobs=args.jobs)
    for name, t, u in model.info["selection"]:
        print(f"  {name:14s} best threshold {t:.2f}, utility {u:g} (leave one session out)")
    print(f"Chosen: {model.candidate.name}, threshold {model.threshold}")

    write_model(model, model_file, len(usable))
    exported = read_model(model_file)
    assert exported["features"] == FEATURE_NAMES and exported["classes"] == CLASSES
    if check_file is None:
        print(f"Wrote {model_file} (no check file)")
        return

    check_file.parent.mkdir(parents=True, exist_ok=True)
    worst = 0.0
    counts = {"strokes": 0, "accepted": 0}
    with open(check_file, "w", encoding="utf-8", newline="\n") as f:
        for s in strokes:
            times, points = check_input(s)
            features = stroke_features(times, np.array(points, dtype=np.float32).astype(np.float64))
            if features is None:
                continue
            p = forward(exported, features)
            worst = max(worst, float(np.max(np.abs(p - model.proba(features[None, :])[0]))))
            gesture, accepted = decision(exported, p)
            counts["strokes"] += 1
            counts["accepted"] += accepted
            f.write(json.dumps({
                "id": s.id,
                "label": s.label,
                "times": times,
                "points": points,
                "features": [float("%.12g" % v) for v in features],
                "probabilities": [float(v) for v in p],
                "gesture": gesture,
                "accepted": accepted,
            }, separators=(",", ":")) + "\n")
    assert worst < 1e-9, f"the exported model differs from scikit-learn's by {worst}"
    print(f"Wrote {model_file} ({model_file.stat().st_size // 1024} KB)")
    print(f"Wrote {check_file}: {counts['strokes']} strokes, {counts['accepted']} accepted as a spell "
          f"(on its own training data, so optimistic); file vs scikit-learn: max difference {worst:.1e}")


if __name__ == "__main__":
    main()
