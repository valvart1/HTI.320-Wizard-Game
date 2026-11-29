"""Proposes a label for every stroke of a class export, for a person (or agent) to confirm: the reviewed table
(data/reviewed/<session>.tsv) stays the source of truth for training, as REVIEWED in label_strokes.py is for the
first three sessions.

    propose_labels.py EXPORT [--out FILE]
        EXPORT: work/class/class-YYYYMMDD/segments.jsonl (export_class_segments.sh). Writes proposal.tsv next to it
        (proposal.irtip.tsv for segments.irtip.jsonl) and prints a summary per take.
    propose_labels.py EXPORT --from-reviewed data/reviewed/class-YYYYMMDD.tsv
        the --ir-tip export: copies the labels of the reviewed default export to the strokes that cover the same
        time (the infrared tip can cut the movements differently); strokes without such a match get the rules.
    propose_labels.py --accept work/class/class-YYYYMMDD/proposal.tsv [--to FILE]
        checks the reviewed proposal and writes the reviewed table data/reviewed/class-YYYYMMDD.tsv
        (data/reviewed/class-YYYYMMDD.irtip.tsv for proposal.irtip.tsv). Only recordings with no '?' left are
        written; the others are listed (label_strokes.py --skip-unreviewed trains without them).
    propose_labels.py --check-old [--dataset data/strokes.jsonl]
        runs the proposer on the first three sessions and compares it with their reviewed labels.

How a stroke is proposed (the same reasoning as the hand review of the first sessions, data/README.md):
  1. The take says which spell can occur (thrust-chest/-hip: thrust, circle, zigzag, swipe_up); raise, idle and
     the empty room have no spell, so every stroke there is "none", whatever it looks like.
  2. In a spell take, the simple shape rules of label_strokes.py (proposed_label: thrust 35 cm toward the screen
     in front of the chest; swipe up rises 60 cm and ends above the shoulders; circle and zigzag by path length,
     size and left/right turns) decide whether a stroke holds the spell. They agreed with the hand review on 256 of
     257 records of the first sessions.
  3. The order and the rest pose give the other parts: a stroke that starts with the arm hanging (tip below
     y = -0.55 m) begins with a raise, one that ends there ends with a lowering; a stroke soon after a spell that
     goes back against the spell's direction is a return; other small moves are adjustments (fidgets with the arm
     hanging; move in idle; walk_out in the empty room).
  4. A spell the bridge put together from 2-3 strokes (bridge_joined, a zigzag drawn with stops at the corners)
     becomes pieces (<spell>_piece) with one split tag: label_strokes.py makes the joined record, as SPLIT_SPELLS.

The columns of the proposal (edit parts, uncertain, split, note and check; the rest is information):
  file, stroke, start, end   which stroke (label_strokes.py checks the start time against the export)
  parts                      e.g. raise+thrust+return; the label follows from it (the take's spell, else none)
  uncertain                  1 = doubtful: left out of training, reported separately
  split                      the same tag (e.g. j12) on every piece of one spell drawn in pieces; else empty
  note                       free text
  check                      '?' = look at this stroke (why says why); write ok after looking. --accept refuses '?'
  proposed, why              the proposal as made, and the reasons for '?'
  bridge, shape              what the bridge did; numbers of the shape (length, width, height, turns, rise, reach)
Plots for the review: inspect_strokes.py --plot --input EXPORT --proposal PROPOSAL (titles show the proposal).
"""
import argparse
import csv
import json
import statistics
import sys
from collections import Counter, defaultdict
from pathlib import Path

from class_common import LABELED_GESTURES, SPELLS
from label_strokes import proposed_label
from strokes_common import ML_DIR, read_jsonl, summary, tracked_points

REVIEWED_DIR = ML_DIR / "data" / "reviewed"
REST_Y = -0.55          # the tip below this: the arm hangs (RecognizerOptions.RestPoseMaxY is -0.6)
RETURN_WINDOW = 3.5     # seconds after a spell in which a move back against it is a return
EXPECTED = (4, 12)      # spell strokes per spell take outside this range: a note (fewer: big moves are flagged)
COLUMNS = ["file", "stroke", "start", "end", "parts", "uncertain", "split", "note", "check", "proposed", "why",
           "bridge", "shape"]
REVIEWED_COLUMNS = ["file", "stroke", "start", "end", "parts", "uncertain", "split", "note"]
PART_WORDS = set(SPELLS) | {"raise", "lower", "return", "adjust", "fidget", "move", "walk_out"} | {
    g + "_piece" for g in SPELLS}


def rule_says(stroke, gesture):
    """Does the shape rule of `gesture` (label_strokes.proposed_label) find that spell in the stroke?"""
    return proposed_label(dict(stroke, recording_label=gesture)) == gesture


def shape_text(stroke, m):
    pts = tracked_points(stroke)
    rise = max((pts[j][2] - min(q[2] for q in pts[: j + 1]) for j in range(len(pts))), default=0)
    front = [p for p in pts if p[2] > -0.45]
    reach = max((front[j][3] - min(q[3] for q in front[: j + 1]) for j in range(len(front))), default=0)
    return (f"len {m['length']:.2f} w {m['wx']:.2f} h {m['wy']:.2f} xrev {m['xrev']} rise {rise:.2f} reach {reach:.2f} "
            f"y {m['start'][1]:+.2f}>{m['end'][1]:+.2f} untracked {m['untracked']}/{m['n']}")


def bridge_text(s):
    text = s["bridge"]
    if s.get("bridge_gesture"):
        text += f":{s['bridge_gesture']} {s.get('bridge_confidence', 0):.2f}"
    if s.get("bridge_reason"):
        text += f" {s['bridge_reason']}"
    if s.get("bridge_joined", 1) > 1:
        text += f" joined{s['bridge_joined']}"
    return text


def propose_file(strokes, gesture):
    """[(parts, split, why list)] for the strokes of one recording, in order."""
    spell_take = gesture in SPELLS
    out = [None] * len(strokes)

    # Pieces: a spell of this take that the bridge cast on a join of 2-3 strokes.
    piece_of = {}
    for k, s in enumerate(strokes):
        n = s.get("bridge_joined", 1)
        if spell_take and n > 1 and s["bridge"] == "spell" and s["bridge_gesture"] == gesture and k - n + 1 >= 0:
            for j in range(k - n + 1, k + 1):
                piece_of[j] = f"j{s['stroke']}"

    spell_lengths = []
    previous_spell = None  # (end time, displacement) of the last spell stroke
    for k, s in enumerate(strokes):
        m = summary(s)
        why = []
        if m is None:
            out[k] = ("move" if gesture == "idle" else "adjust", "", ["no tracked frames"])
            continue
        starts_low, ends_low = m["start"][1] < REST_Y, m["end"][1] < REST_Y
        displacement = (m["dx"], m["dy"], m["dz"])
        if m["untracked"] > 0.3 * m["n"]:
            why.append(f"hand untracked in {m['untracked']} of {m['n']} frames")
        cast = s["bridge_gesture"] if s["bridge"] == "spell" else ""

        if k in piece_of:
            out[k] = (f"{gesture}_piece", piece_of[k], why + [f"the bridge joined strokes into one {gesture} "
                                                              "(drawn in pieces?)"])
            if piece_of.get(k + 1) != piece_of[k]:
                previous_spell = (s["end"], displacement)
            continue

        is_spell = spell_take and rule_says(s, gesture)
        if is_spell:
            parts = (["raise"] if starts_low else []) + [gesture]
            if ends_low:
                parts.append("lower")
            elif gesture == "thrust" and m["zmax"] - m["end"][2] >= 0.2:
                parts.append("return")
            elif gesture == "swipe_up" and m["ymax"] - m["end"][1] >= 0.35:
                parts.append("return")
            if cast != gesture:
                why.append(f"the rules find a {gesture}, the bridge " + (f"cast {cast}" if cast else "cast nothing"))
            if s["segmenter"] != "completed":
                why.append(f"segmenter: {s['segmenter']} (never classified)")
            spell_lengths.append((k, m["length"]))
            previous_spell = (s["end"], displacement)
        else:
            if starts_low and ends_low:
                parts = ["fidget"] if m["wy"] < 0.35 and m["length"] < 0.8 else ["raise", "lower"]
            elif starts_low:
                parts = ["raise"]
            elif ends_low:
                parts = ["lower"]
            elif gesture == "idle":
                parts = ["move"]
            elif gesture == "empty":
                parts = ["walk_out"]
            else:
                parts = ["adjust"]
                if previous_spell and s["start"] - previous_spell[0] <= RETURN_WINDOW:
                    back = sum(a * b for a, b in zip(displacement, previous_spell[1]))
                    size = sum(v * v for v in previous_spell[1]) ** 0.5
                    if size >= 0.15 and back < 0:
                        parts = ["return"]
            if gesture == "empty":
                parts = ["walk_out"]
            if cast:
                if spell_take and cast == gesture:
                    why.append(f"the bridge cast {cast}, the rules find no {gesture}")
                else:
                    why.append(f"the bridge casts {cast} here" + ("" if spell_take else f" ({gesture} take: a false spell?)"))
            elif spell_take and m["length"] >= 0.8 and not starts_low and not ends_low and parts != ["return"]:
                why.append(f"a big movement ({m['length']:.1f} m) that the rules do not call a {gesture}")
            elif gesture == "thrust" and s.get("variant") == "hip" and starts_low and not ends_low:
                pts = tracked_points(s)
                gain = pts[-1][3] - min(p[3] for p in pts)
                if gain >= 0.25:
                    why.append(f"a thrust from the hip? (from the hanging arm {gain:.2f} m toward the screen; "
                               "the thrust rule wants 0.35 m in front of the chest)")
        if cast and cast != gesture and spell_take and is_spell:
            why.append(f"the bridge cast another spell: {cast}")
        out[k] = ("+".join(parts), "", why)

    # A spell stroke much longer than the take's others may hold two spells (e.g. two circles in one).
    if len(spell_lengths) >= 3:
        median = statistics.median(v for _, v in spell_lengths)
        for k, v in spell_lengths:
            if v > 2.2 * median:
                out[k][2].append(f"path {v:.1f} m, the take's median {median:.1f} m: two spells in one?")
    return out


def propose(strokes):
    """Proposal rows (dicts with COLUMNS) and per-take notes, for the strokes of an export (any order)."""
    by_file = defaultdict(list)
    for s in strokes:
        by_file[s["file"]].append(s)
    rows, take_notes = [], []
    for file, mine in by_file.items():
        mine.sort(key=lambda s: s["stroke"])
        gesture = mine[0]["recording_label"]
        if gesture not in LABELED_GESTURES:
            take_notes.append(f"{file}: '{gesture}' has no labels; left out")
            continue
        proposals = propose_file(mine, gesture)
        n_spells = sum(1 for p, _, _ in proposals if gesture in p.split("+"))
        n_spells += len({split for _, split, _ in proposals if split})
        too_few = gesture in SPELLS and n_spells < EXPECTED[0]
        if gesture in SPELLS and not EXPECTED[0] <= n_spells <= EXPECTED[1]:
            take_notes.append(f"{file}: {n_spells} {gesture}s proposed (about 6 were asked for): look at the whole take")
        for s, (parts, split, why) in zip(mine, proposals):
            m = summary(s)
            if too_few and not why and parts != "lower" and m and m["length"] >= 0.5:
                why = why + [f"only {n_spells} {gesture}s in the take: is this one?"]
            rows.append({
                "file": file, "stroke": s["stroke"], "start": f"{s['start']:.2f}", "end": f"{s['end']:.2f}",
                "parts": parts, "uncertain": "0", "split": split, "note": "", "check": "?" if why else "",
                "proposed": parts, "why": "; ".join(why), "bridge": bridge_text(s),
                "shape": shape_text(s, m) if m else "",
            })
    return rows, take_notes


def transfer(strokes, reviewed_path):
    """The --ir-tip export: labels copied from the reviewed default export where a stroke covers the same time."""
    reviewed = defaultdict(list)
    with open(reviewed_path, encoding="utf-8") as f:
        for row in csv.DictReader(f, delimiter="\t"):
            reviewed[row["file"]].append(row)
    rows, notes = propose(strokes)
    for row in rows:
        a, b = float(row["start"]), float(row["end"])
        best, best_ratio = None, 0.0
        for r in reviewed.get(row["file"], []):
            c, d = float(r["start"]), float(r["end"])
            overlap = min(b, d) - max(a, c)
            ratio = overlap / max(b - a, d - c, 1e-6)
            if ratio > best_ratio:
                best, best_ratio = r, ratio
        rules = row["parts"]
        if best is not None and best_ratio >= 0.7:
            row.update(parts=best["parts"], uncertain=best["uncertain"], split=best["split"], note=best["note"])
            label_now = label_of(best["parts"])
            why = []
            if label_of(rules) != label_now and not best["split"]:
                why.append(f"from the default export ({best['parts']}), the rules here say {rules}")
            row["why"] = "; ".join(why)
            row["proposed"] = f"{best['parts']} (default stroke {best['stroke']}, overlap {best_ratio:.0%})"
        else:
            row["why"] = "; ".join(filter(None, [f"no stroke of the default export covers the same time"
                                                  f" (best overlap {best_ratio:.0%}); the rules' proposal",
                                                  row["why"]]))
        row["check"] = "?" if row["why"] else ""
    # A split group that lost pieces (the tip cut the movement differently) must be looked at.
    groups = Counter((row["file"], row["split"]) for row in rows if row["split"])
    for row in rows:
        if row["split"] and groups[(row["file"], row["split"])] < 2:
            row["check"] = "?"
            row["why"] = "; ".join(filter(None, [row["why"], "the other pieces of this split spell are gone"]))
    return rows, notes


def label_of(parts):
    spells = [p for p in parts.split("+") if p in SPELLS]
    return spells[0] if spells else "none"


def write_tsv(path, rows, columns):
    path.parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, columns, delimiter="\t", lineterminator="\n", extrasaction="ignore")
        w.writeheader()
        w.writerows(rows)


def print_summary(rows, notes):
    by_file = defaultdict(list)
    for r in rows:
        by_file[r["file"]].append(r)
    print(f"{'recording':44s} strokes spells  look  bridge spells")
    for file, mine in by_file.items():
        gesture_spells = Counter(label_of(r["parts"]) for r in mine if label_of(r["parts"]) != "none")
        joined = len({r["split"] for r in mine if r["split"]})
        cast = Counter(r["bridge"].split(":")[1].split()[0] for r in mine if r["bridge"].startswith("spell:"))
        spells = sum(gesture_spells.values()) + joined
        print(f"{file:44s} {len(mine):7d} {spells:6d} {sum(r['check'] == '?' for r in mine):5d}  "
              + ", ".join(f"{g} x{n}" for g, n in sorted(cast.items())))
    flagged = sum(r["check"] == "?" for r in rows)
    print(f"\n{len(rows)} strokes, {flagged} to look at ('?' in the check column).")
    for n in notes:
        print("note: " + n)


def accept(args):
    path = Path(args.accept)
    with open(path, encoding="utf-8") as f:
        rows = list(csv.DictReader(f, delimiter="\t"))
    problems, open_files = [], set()
    groups = Counter()
    for r in rows:
        where = f"{r['file']} stroke {r['stroke']}"
        if r["check"].strip() == "?":
            open_files.add(r["file"])
        words = r["parts"].split("+")
        bad = [w for w in words if w not in PART_WORDS]
        if bad:
            problems.append(f"{where}: unknown part(s) {bad} in '{r['parts']}'")
        if len({w for w in words if w in SPELLS}) > 1:
            problems.append(f"{where}: two different spells in '{r['parts']}'")
        take_spell = r["file"].rsplit("/", 1)[-1].split("-")[0].split(".")[0]
        spells_here = {w for w in words if w in SPELLS}
        if spells_here and take_spell in SPELLS and spells_here != {take_spell}:
            problems.append(f"{where}: '{r['parts']}' in a {take_spell} take (only the take's spell can be a label;"
                            " call another spell 'adjust' or 'move' and note it)")
        if spells_here and take_spell not in SPELLS:
            problems.append(f"{where}: a spell in '{r['parts']}' in a take without spells (raise, idle, empty: every"
                            " stroke there is none, data/README.md)")
        if r["uncertain"] not in ("0", "1"):
            problems.append(f"{where}: uncertain must be 0 or 1, not '{r['uncertain']}'")
        if r["split"]:
            groups[(r["file"], r["split"])] += 1
            if not r["parts"].endswith("_piece"):
                problems.append(f"{where}: split tag '{r['split']}' on a stroke that is no piece ('{r['parts']}')")
    for (file, tag), n in groups.items():
        if n < 2:
            problems.append(f"{file}: split tag '{tag}' on only one stroke")
    if problems:
        print("The proposal has problems; fix them and run --accept again:")
        for p in problems:
            print("  " + p)
        sys.exit(1)
    done = [r for r in rows if r["file"] not in open_files]
    if not done:
        raise SystemExit(f"{path}: no recording is fully checked yet ('?' left in every one)")
    session = rows[0]["file"].split("/")[0]
    irtip = ".irtip" if path.name.endswith(".irtip.tsv") else ""
    to = Path(args.to) if args.to else REVIEWED_DIR / f"{session}{irtip}.tsv"
    for r in done:
        r["note"] = r["note"].replace("\t", " ")
    write_tsv(to, done, REVIEWED_COLUMNS)
    print(f"wrote {to}: {len(done)} strokes of {len({r['file'] for r in done})} recordings")
    if open_files:
        print(f"not written ('?' left): {len(open_files)} recordings: " + ", ".join(sorted(open_files)))


def check_old(args):
    """The proposer on the first three sessions, against their reviewed parts."""
    strokes = [s for s in read_jsonl(args.dataset) if not s.get("joined") and not s.get("class_session")]
    truth = {(s["file"], s["stroke"]): s for s in strokes}
    rows, notes = propose(strokes)
    label_ok = parts_ok = flagged = 0
    wrong = []
    confusion = Counter()
    for r in rows:
        t = truth[(r["file"], int(r["stroke"]))]
        same_label = label_of(r["parts"]) == t["label"]
        label_ok += same_label
        parts_ok += r["parts"] == t["parts"]
        flagged += r["check"] == "?"
        confusion[(t["parts"].split("+")[0] if t["label"] == "none" else "spell",
                   r["parts"].split("+")[0] if label_of(r["parts"]) == "none" else "spell")] += 1
        if not same_label:
            wrong.append(f"{r['file']} {r['stroke']}: proposed {r['parts']} ({'flagged: ' + r['why'] if r['check'] else 'NOT flagged'}),"
                         f" reviewed {t['parts']}")
    n = len(rows)
    print(f"first three sessions: {n} strokes; label (spell or none) as reviewed: {label_ok}; parts exactly as reviewed: "
          f"{parts_ok}; flagged for a look: {flagged}")
    for w in wrong:
        print("  label differs: " + w)
    print("reviewed kind -> proposed kind (first part; 'spell' = a spell stroke):")
    for (a, b), c in sorted(confusion.items()):
        print(f"  {a:12s} -> {b:12s} {c}")
    for note in notes:
        print("note: " + note)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("export", nargs="?", help="a class export (segments.jsonl or segments.irtip.jsonl)")
    ap.add_argument("--out", help="the proposal to write (default: proposal[.irtip].tsv next to the export)")
    ap.add_argument("--from-reviewed", help="the reviewed table of the default export, to copy labels from")
    ap.add_argument("--accept", metavar="PROPOSAL", help="check a reviewed proposal and write the reviewed table")
    ap.add_argument("--to", help="with --accept: the reviewed table to write")
    ap.add_argument("--check-old", action="store_true", help="the proposer against the first three sessions' review")
    ap.add_argument("--dataset", default=str(ML_DIR / "data" / "strokes.jsonl"))
    args = ap.parse_args()
    if args.accept:
        accept(args)
        return
    if args.check_old:
        check_old(args)
        return
    if not args.export:
        ap.error("give an export, --accept PROPOSAL or --check-old")
    strokes = [s for s in read_jsonl(args.export) if not s.get("joined")]
    if args.from_reviewed:
        rows, notes = transfer(strokes, args.from_reviewed)
    else:
        rows, notes = propose(strokes)
    export = Path(args.export)
    out = Path(args.out) if args.out else export.parent / ("proposal.irtip.tsv" if "irtip" in export.name else "proposal.tsv")
    write_tsv(out, rows, COLUMNS)
    print_summary(rows, notes)
    print(f"\nwrote {out}")
    print(f"plots: {sys.executable} {ML_DIR / 'labeling' / 'inspect_strokes.py'} --plot --input {export} "
          f"--proposal {out}")


if __name__ == "__main__":
    main()
