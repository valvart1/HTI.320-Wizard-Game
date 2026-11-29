"""The final comparison: the template recognizer (approach A), the trained classifier (approach B) and their
combinations, all scored with the agreed protocol on the SAME folds (ml/README.md, "The decision").

Nothing is trained or tuned here. Each approach's per-stroke results come from its own protocol run, where
every stroke was classified by templates / a model that never saw it:
  templates     templates/protocol.py, strategy whole+neg/fixed    -> work/templates/whole+neg_fixed.json
  ml            model/evaluate.py                                  -> work/eval_aug.jsonl
  veto model    model/evaluate.py --synthetic ../data/synthetic_strokes.jsonl -> work/eval_aug_synth.jsonl
                (trained like ml, plus the synthetic textbook gestures; only "is 'none' most likely?" is used)

The combinations are fixed rules (no parameters):
  combined       the templates' spell, unless the veto model's most likely class is "none" (the bridge default)
  combined, ml veto   the same with the ml model as the veto (no synthetic strokes in its training)
  both agree     a spell only if the templates and the ml model cast the same one
  ml + names     the ml model decides spell or not, the templates' best guess names it

Usage (after the three runs above):  kinect/ml/.venv/bin/python kinect/ml/compare.py
Writes work/compare.md and prints it.
  --swipe-from-rest   the templates' results of protocol.py --swipe-from-rest (the bridge option) -> work/compare.swipe-from-rest.md
  --strategy NAME     another template recipe of protocol.py (default: the shipped one)
  --all-spell-templates   the templates' results of protocol.py --all-spell-templates
  --ml FILE, --veto FILE   other evaluate.py outputs (e.g. eval_aug_synth_nopieces.jsonl)
  --dataset FILE      another dataset (e.g. data/strokes.irtip.jsonl); the inputs then end in .strokes.irtip
  --folds person      leave one PERSON out (the first student's three sessions = "old"); inputs end in .person

With the class recordings (every class person a session) run the three inputs without LORO, e.g.
  protocol.py --strategy "whole+neg/fixed" --no-loro --folds person
  evaluate.py --only cross --folds person;  evaluate.py --only cross --folds person --synthetic ../data/synthetic_strokes.jsonl
  compare.py --folds person            -> work/compare.person.md, with "old sessions vs class people" rows
"""
import argparse
import json
import sys
from collections import Counter, defaultdict
from pathlib import Path

import numpy as np

ML_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(ML_DIR / "templates"))
import matcher  # noqa: E402
import protocol  # noqa: E402

SPELLS = matcher.SPELLS
LORO = "pooled LORO"
# What ships in src/WandBridge/templates/gestures.txt, with the bridge's fixed options (RejectMargin 0.1).
# (whole+neg/reject is the same recipe with RejectMargin tuned inside each fold.)
STRATEGY = "whole+neg/fixed"


def session_fold(k):
    """The name both protocols give the fold that holds session k out (evaluate.py: folds; --folds person: person k)."""
    return protocol.fold_name(k)


def template_best_guess(strokes, info, decider, train_groups, test_idx, strategy):
    """The templates' best spell for each test stroke without any threshold (MinSize still applies)."""
    mask = protocol.template_mask(info, strategy, train_groups)
    test_idx = np.array(test_idx)
    de, du = decider.distances(test_idx, mask)
    tolerance = [protocol.DEFAULT_CHOICE["tolerance"][g] for g in SPELLS]
    out = decider.outcomes(test_idx, de, du, tolerance, [0.0], [-1.0], [np.nan])[0]
    return {strokes[i]["id"]: (SPELLS[o] if o >= 0 else None) for i, o in zip(test_idx, out)}


def ml_results(path):
    """{fold: {id: (cast, none_is_most_likely)}} from an evaluate.py output file."""
    out = defaultdict(dict)
    for line in open(path, encoding="utf-8"):
        r = json.loads(line)
        none_most_likely = r["proba"] is None or int(np.argmax(r["proba"])) == 0
        out[r["fold"]][r["id"]] = (r["cast"], none_most_likely)
    return out


def all_outcomes(args):
    strokes = protocol.load_strokes()
    options = matcher.Options()
    info, _, elastic, untilted, valid, size, _ = protocol.cached_bank(strokes, options, protocol.kinds_for([args.strategy]))
    decider = protocol.Decider(info, elastic, untilted, valid, size, options)
    saved = json.load(open(args.templates, encoding="utf-8"))
    ml = ml_results(args.ml)
    veto = ml_results(args.veto)
    with_loro = "loro" in saved and LORO in ml and LORO in veto
    if not with_loro:
        print("(no LORO results in the inputs: leave-one-session-out only)")

    # The folds, as both protocols define them: (name, training rep_groups, test stroke ids)
    groups = sorted({s["rep_group"] for s in strokes})
    folds = []
    for k in protocol.sessions_of(strokes):
        folds.append((session_fold(k), {s["rep_group"] for s in strokes if protocol.fold_key(s) != k},
                      [s["id"] for s in strokes if protocol.fold_key(s) == k]))
    for g in groups if with_loro else []:
        folds.append((LORO, set(groups) - {g}, [s["id"] for s in strokes if s["rep_group"] == g]))

    index = {s["id"]: i for i, s in enumerate(strokes)}
    rules = ["templates", "ml", "combined", "combined, ml veto", "both agree", "ml + names"]
    outcome = {r: defaultdict(dict) for r in rules}
    for name, train_groups, test_ids in folds:
        tmpl = saved["cross_session"] if name != LORO else saved["loro"]
        guess = template_best_guess(strokes, info, decider, train_groups, [index[i] for i in test_ids], args.strategy)
        for i in test_ids:
            t = tmpl.get(i) or None
            m, m_none = ml[name][i]
            _, v_none = veto[name][i]
            outcome["templates"][name][i] = t
            outcome["ml"][name][i] = m
            outcome["combined"][name][i] = t if t and not v_none else None
            outcome["combined, ml veto"][name][i] = t if t and not m_none else None
            outcome["both agree"][name][i] = t if t and t == m else None
            outcome["ml + names"][name][i] = guess.get(i) if m else None
    return strokes, rules, outcome, with_loro


def kind(stroke):
    """What a non-spell stroke is (the first of its parts; return+lower is a return), as evaluate.py counts it."""
    return stroke["parts"].split("+")[0]


# The kinds of non-spell strokes, in table order (move = other movement in the idle recordings,
# walk_out = walking out of view in an empty-room recording, zigzag_piece = part of a zigzag drawn with stops).
KINDS = ["raise", "lower", "return", "adjust", "fidget", "move", "walk_out", "zigzag_piece"]


def tally(strokes, results):
    """Per gesture correct / wrong / missed and the false spells, for one rule and fold."""
    by_id = {s["id"]: s for s in strokes}
    per = {g: Counter() for g in SPELLS}
    false, nones = [], 0
    for i, got in results.items():
        s = by_id[i]
        if s["uncertain"]:
            continue
        if s["label"] == "none":
            nones += 1
            if got:
                false.append(f"{i} {got} ({kind(s)})")
        else:
            c = per[s["label"]]
            c["n"] += 1
            c["correct" if got == s["label"] else "wrong" if got else "missed"] += 1
    return per, false, nones


def summary(per, false, nones):
    n = sum(c["n"] for c in per.values())
    ok = sum(c["correct"] for c in per.values())
    wrong = sum(c["wrong"] for c in per.values())
    return ok, n, wrong, len(false), nones


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--strategy", default=STRATEGY, help="the template recipe (protocol.py --strategy)")
    ap.add_argument("--swipe-from-rest", action="store_true", help="the templates' results with --swipe-from-rest")
    ap.add_argument("--all-spell-templates", action="store_true",
                    help="the templates' results of protocol.py --all-spell-templates")
    ap.add_argument("--templates", help="protocol.py's results file (default: the one of --strategy)")
    ap.add_argument("--ml", help="evaluate.py's results (default: work/eval_aug<suffix>.jsonl)")
    ap.add_argument("--veto", help="evaluate.py --synthetic's results (default: work/eval_aug_synth<suffix>.jsonl)")
    ap.add_argument("--out", help="the report to write (default: work/compare[.swipe-from-rest]<suffix>.md)")
    ap.add_argument("--dataset", default=str(protocol.DATASET), help="the labeled strokes (default: data/strokes.jsonl)")
    ap.add_argument("--folds", choices=["session", "person"], default="session",
                    help="cross-session folds: one per session (default) or one per person (the first student = 'old')")
    args = ap.parse_args()
    protocol.ALL_SPELL_TEMPLATES = args.all_spell_templates
    protocol.DATASET, protocol.FOLDS = Path(args.dataset), args.folds
    # what evaluate.py and protocol.py add to their file names for another dataset / --folds person
    suffix_data = (f".{protocol.DATASET.stem}" if protocol.DATASET.name != "strokes.jsonl" else "") + (
        ".person" if args.folds == "person" else "")
    args.ml = args.ml or str(ML_DIR / "work" / f"eval_aug{suffix_data}.jsonl")
    args.veto = args.veto or str(ML_DIR / "work" / f"eval_aug_synth{suffix_data}.jsonl")
    name = protocol.result_name(args.strategy, args.swipe_from_rest)
    args.templates = args.templates or str(ML_DIR / "work" / "templates" / (name + ".json"))
    suffix = ".swipe-from-rest" if args.swipe_from_rest else ""
    out = Path(args.out) if args.out else ML_DIR / "work" / f"compare{suffix}{suffix_data}.md"
    strokes, rules, outcome, with_loro = all_outcomes(args)
    sessions = protocol.sessions_of(strokes)
    folds = [session_fold(k) for k in sessions] + ([LORO] if with_loro else [])
    what = "session" if args.folds == "session" else "person"

    lines = ["# The final comparison (ml/compare.py)", "",
             f"Templates: {Path(args.templates).name}; ml: {Path(args.ml).name}; veto: {Path(args.veto).name}"
             + (f"; dataset: {protocol.DATASET.name}" if protocol.DATASET.name != "strokes.jsonl" else "") + ".",
             "Spells: correct of all (wrong spells in brackets); false: spells cast on non-spell strokes.",
             f"{what.capitalize()} k: trained on all other {what}s, tested on {what} k.", "",
             "| classifier | " + " | ".join(f"{what} {k}" for k in sessions)
             + f" | leave one {what} out | false ({what}s) |" + (" pooled LORO | false (LORO) |" if with_loro else ""),
             "|---|" + "---|" * (len(sessions) + 2 + 2 * with_loro)]
    w = lambda c: f" ({c[2]} wrong)" if c[2] else ""  # noqa: E731
    for rule in rules:
        cells = [summary(*tally(strokes, outcome[rule][fold])) for fold in folds]
        cross = cells[:len(sessions)]
        loro = cells[-1]
        lines.append(f"| {rule} | " + " | ".join(f"{c[0]}/{c[1]}{w(c)}, {c[3]} false" for c in cross)
                     + f" | {sum(c[0] for c in cross)}/{sum(c[1] for c in cross)} | {sum(c[3] for c in cross)} of "
                     f"{sum(c[4] for c in cross)} |" + (f" {loro[0]}/{loro[1]}{w(loro)} | {loro[3]} of {loro[4]} |"
                                                       if with_loro else ""))

    if any(protocol.group_of(s) == "class" for s in strokes):
        # Old sessions vs class people: the same leave-one-out results, summed per half.
        group = {s["id"]: protocol.group_of(s) for s in strokes}
        lines += ["", f"Leave one {what} out, old sessions (first student) vs class people:", "",
                  "| classifier | old sessions: correct | false | class people: correct | false | all: correct | false |",
                  "|---|---|---|---|---|---|---|"]
        for rule in rules:
            merged = {}
            for fold in folds[:len(sessions)]:
                merged.update(outcome[rule][fold])
            cells = []
            for half in ("old", "class", None):
                c = summary(*tally(strokes, {i: g for i, g in merged.items() if half is None or group[i] == half}))
                cells.append(f"{c[0]}/{c[1]}{w(c)} | {c[3]} of {c[4]}")
            lines.append(f"| {rule} | " + " | ".join(cells) + " |")

    kinds = KINDS + sorted({kind(s) for s in strokes if s["label"] == "none"} - set(KINDS))  # e.g. circle_piece
    lines += ["", "False spells per kind of non-spell stroke (false / strokes), per fold: "
              + " · ".join(f"{what} {k}" for k in sessions) + (" · pooled LORO" if with_loro else ""), "",
              "| classifier | " + " | ".join(kinds) + " |", "|---|" + "---|" * len(kinds)]
    by_id = {s["id"]: s for s in strokes}
    for rule in rules:
        cells = []
        for k in kinds:
            per_fold = []
            for fold in folds:
                mine = [i for i in outcome[rule][fold] if by_id[i]["label"] == "none" and not by_id[i]["uncertain"]
                        and kind(by_id[i]) == k]
                per_fold.append(f"{sum(bool(outcome[rule][fold][i]) for i in mine)}/{len(mine)}" if mine else "-")
            cells.append(" · ".join(per_fold))
        lines.append(f"| {rule} | " + " | ".join(cells) + " |")

    for rule in rules:
        lines += ["", f"## {rule}"]
        for fold in folds:
            per, false, nones = tally(strokes, outcome[rule][fold])
            lines += ["", f"{fold}:", "", "| gesture | n | correct | wrong spell | missed |", "|---|---|---|---|---|"]
            for g in SPELLS:
                c = per[g]
                lines.append(f"| {g} | {c['n']} | {c['correct']} | {c['wrong']} | {c['missed']} |")
            ok, n, wrong, nf, _ = summary(per, false, nones)
            lines.append(f"| all | {n} | {ok} | {wrong} | {n - ok - wrong} |")
            lines.append("")
            lines.append(f"False spells: {nf} of {nones}" + (": " + ", ".join(false) if false else ""))

    text = "\n".join(lines) + "\n"
    out.write_text(text, encoding="utf-8")
    print(text)
    print(f"Written to {out}")


if __name__ == "__main__":
    main()
