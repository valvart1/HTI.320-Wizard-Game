"""Checks that matcher.py (the Python copy of the classifier) gives what the bridge gave.

The dataset holds, for every stroke, the best gesture and confidence of the bridge's classifier with
the shipped templates (bridge_gesture, bridge_confidence) and whether it became a spell. This script
classifies the same strokes with matcher.py, the same templates and the default options, and prints
every stroke where the two disagree.

    kinect/ml/.venv/bin/python kinect/ml/templates/verify_port.py [--templates FILE]
"""
import argparse
import json
from pathlib import Path

import numpy as np

import matcher

ML_DIR = Path(__file__).resolve().parent.parent
KINECT_DIR = ML_DIR.parent
DATASET = ML_DIR / "data" / "strokes.jsonl"
SHIPPED = KINECT_DIR / "src" / "WandBridge" / "templates" / "gestures.txt"


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--templates", default=str(SHIPPED))
    parser.add_argument("--dataset", default=str(DATASET))
    args = parser.parse_args()

    strokes = [json.loads(line) for line in open(args.dataset, encoding="utf-8")]
    templates = matcher.load_templates(args.templates)
    options = matcher.Options()
    bank = matcher.TemplateBank(templates, options)
    gestures = [g for g, _ in templates]
    use = np.ones(len(templates), dtype=bool)

    worst, same_gesture, same_spell, compared = 0.0, 0, 0, 0
    for s in strokes:
        s.setdefault("id", f"{s['file'][:-4]}/{s['stroke']}")  # the raw export has no id
        if s["segmenter"] != "completed":
            continue
        path = matcher.classifier_input(s)
        e, u, v = matcher.match_stroke(bank, path, options)
        outcome, d = matcher.decide(e, u, v, gestures, options, use, matcher.size_of(path))
        bridge_spell = s["bridge_gesture"] if s["bridge"] == "spell" else ""
        diff = abs(d["confidence"] - s["bridge_confidence"])
        compared += 1
        same_gesture += d["gesture"] == s["bridge_gesture"]
        same_spell += outcome == bridge_spell
        worst = max(worst, diff)
        if d["gesture"] != s["bridge_gesture"] or diff > 0.005 or outcome != bridge_spell:
            print(f"{s['id']:22} bridge {s['bridge_gesture']:9} {s['bridge_confidence']:.3f} spell={bridge_spell or '-':9}"
                  f" | python {d['gesture']:9} {d['confidence']:.3f} spell={outcome or '-':9} cut={d.get('cut')}")
    print(f"{compared} classified strokes: same best gesture {same_gesture}, same spell/no spell {same_spell}, "
          f"largest confidence difference {worst:.4f}")


if __name__ == "__main__":
    main()
