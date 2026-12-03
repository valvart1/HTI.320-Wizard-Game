"""Writes the bridge's shipped templates (src/WandBridge/templates/gestures.txt) from the labeled dataset.

    kinect/ml/.venv/bin/python kinect/ml/templates/make_templates.py [--out FILE] [--leave-out-session K]

--leave-out-session K makes the file of one leave-one-session-out fold (all sessions but K), to run the
bridge itself on session K with it (ml/bridge_loso.sh); the shipped file uses every session. K is a session
number (1, 2, 3, a class person's 112701 ...), a class person (class-20261127/p01) or "old" (the first student's
three sessions together: a leave-one-person-out fold). --dataset FILE: another dataset (data/strokes.irtip.jsonl).

The file holds, in this order:
  1. the 15 built-in templates (GestureTemplates.CreateDefault: synthetic thrust, swipe up, circle, zigzag),
  2. one template per labeled spell stroke of ml/data/strokes.jsonl (every session): the whole movement,
     as 'WandBridge train' would make it (GestureTemplates.AddTemplate: smoothed, end jitter trimmed,
     32 points, centred). Left out: the uncertain stroke, strokes the segmenter failed (they never
     reach the classifier) and the spells listed in NO_SPELL_TEMPLATES,
  3. one "none" template (GestureTemplates.NotASpell) per non-spell stroke: arm raises, lowerings, return
     strokes, fidgets (also only those the segmenter completed). They veto a spell that looks like them,
     see RecognizerOptions.RejectMargin.
A '#' comment above every template names the stroke it came from. The same dataset always gives the
same file. Why this recipe: ml/templates/README.md.
"""
import argparse
import json
from collections import Counter
from pathlib import Path

import matcher

ML_DIR = Path(__file__).resolve().parent.parent
DATASET = ML_DIR / "data" / "strokes.jsonl"
SHIPPED = ML_DIR.parent / "src" / "WandBridge" / "templates" / "gestures.txt"


# Spell strokes that are not made into templates, per (session, gesture), and why. They stay in the dataset,
# in the models' training data and in every evaluation; only the template file leaves them out.
NO_SPELL_TEMPLATES = {
    (3, "thrust"): "Session 3's thrusts (paper wand) are short pushes forward from the chest. As templates they "
                   "make bringing the wand back out after pulling it to the chest a thrust (the synthetic "
                   "hand_to_chest movement: 96 of 100 with the templates alone, 1 of 100 with the veto, 0 without "
                   "them), and they add no real spell: the other templates recognize all 12 of them (trained "
                   "without session 3), and every honest result on the recordings is the same without them.",
}


def is_spell_template(session, gesture):
    """May a labeled spell stroke of this session become a template (NO_SPELL_TEMPLATES)?"""
    return (session, gesture) not in NO_SPELL_TEMPLATES


def build(strokes):
    """[(gesture, points, comment)] in file order."""
    out = [(g, t, "built-in (GestureTemplates.CreateDefault)") for g, t in matcher.default_templates()]
    usable = [s for s in strokes if s["segmenter"] == "completed" and not s["uncertain"]]
    for s in usable:
        if s["label"] != matcher.NONE and is_spell_template(s["session"], s["label"]):
            out.append((s["label"], matcher.make_template(matcher.classifier_input(s)), f"{s['id']}: {s['parts']}"))
    for s in usable:
        if s["label"] == matcher.NONE:
            out.append((matcher.NONE, matcher.make_template(matcher.classifier_input(s)), f"{s['id']}: {s['parts']} (not a spell)"))
    return out


def text_of(templates, counts, sessions):
    """GestureTemplates.Save's format, with a comment above each template (Load skips '#' lines)."""
    header = matcher.format_templates([]).rstrip("\n").split("\n")
    lines = header + [
        "#",
        "# Made by kinect/ml/templates/make_templates.py from kinect/ml/data/strokes.jsonl (do not edit by hand):",
        f"# {counts['builtin']} built-in templates, {counts['spell']} spell templates (every labeled spell stroke of the",
        f"# recording sessions {', '.join(map(str, sessions))}, the whole movement) and {counts['none']} \"none\" templates (every non-spell stroke:",
        "# arm raises, lowerings, return strokes ...). \"none\" templates veto a spell that looks like them",
        "# (RecognizerOptions.RejectMargin). See kinect/ml/templates/README.md.",
    ] + [f"# Not templates: the {g} strokes of session {k} (make_templates.py, NO_SPELL_TEMPLATES)." for k, g in
         sorted(NO_SPELL_TEMPLATES) if k in sessions]
    for gesture, points, comment in templates:
        lines += ["", "# " + comment, "template " + gesture]
        lines += [" ".join(matcher._f4(v) for v in p) for p in points]
    return "\n".join(lines) + "\n"


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=str(SHIPPED))
    parser.add_argument("--leave-out-session", help="leave this session's strokes out (a cross-session fold): a "
                        "session number, a class person (class-20261127/p01) or 'old' (the first student's sessions)")
    parser.add_argument("--dataset", default=str(DATASET), help="the labeled strokes (default: data/strokes.jsonl)")
    args = parser.parse_args()
    strokes = [json.loads(line) for line in open(args.dataset, encoding="utf-8")]
    if args.leave_out_session is not None:
        k = args.leave_out_session
        kept = [s for s in strokes if not (str(s["session"]) == k or s["session_id"] == k
                                           or (k == "old" and not s.get("class_session")))]
        if len(kept) == len(strokes):
            parser.error(f"no session '{k}' in {args.dataset}")
        strokes = kept
    templates = build(strokes)
    kinds = Counter("builtin" if c.startswith("built-in") else "none" if g == matcher.NONE else "spell" for g, _, c in templates)
    with open(args.out, "w", encoding="utf-8", newline="\n") as f:
        f.write(text_of(templates, kinds, sorted({s["session"] for s in strokes})))
    per = Counter(g for g, _, c in templates if not c.startswith("built-in"))
    print(f"wrote {args.out}: {len(templates)} templates = {kinds['builtin']} built-in + "
          + ", ".join(f"{per[g]} {g}" for g in matcher.SPELLS + [matcher.NONE]))


if __name__ == "__main__":
    main()
