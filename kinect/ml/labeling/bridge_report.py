"""What the bridge did with the labeled strokes: spells, false spells and cast noise, per session.

The dataset's bridge_* fields say what the bridge that exported it did (WandBridge segments, the shipped
templates + veto). --export FILE takes them from another export of the same recordings instead (e.g. a
bridge with other rules, or --swipe-from-rest), matched by recording and stroke number, so two bridges can
be compared stroke by stroke on the same labels.

Scoring, per record of the dataset (uncertain ones left out):
  spell records    correct / wrong spell / missed (no spell, cast_fail or nothing at all). A spell the
                   segmenter cut into pieces (a "joined" record) counts as cast if the bridge cast it when the
                   last piece ended by joining the pieces (bridge_joined >= 2 on that piece).
  none records     a false spell if the bridge cast any spell on it (except the joined spell above);
                   noise: cast_start (announced) and cast_fail sent for a movement that is no spell.

    kinect/ml/.venv/bin/python kinect/ml/labeling/bridge_report.py [--export FILE ...] [--dataset FILE]

With class people in the dataset: one table per old session, one for all class people together (and a line per
person), then all. --export takes several files (e.g. the class export work/class/class-YYYYMMDD/segments.jsonl
and work/segments_raw.jsonl); an export of the --ir-tip strokes goes with data/strokes.irtip.jsonl.
"""
import argparse
from collections import Counter, defaultdict

from strokes_common import ML_DIR, read_jsonl

SPELLS = ("thrust", "circle", "zigzag", "swipe_up")
DATASET = ML_DIR / "data" / "strokes.jsonl"


def kind(record):
    """What a none record is: the first of its parts (return+lower counts as return)."""
    return record["parts"].split("+")[0]


def outcomes(records):
    """{id: spell cast on it or None}, crediting a joined spell to its joined record, not to its last piece."""
    by_stroke = {(r["file"], r["stroke"]): r for r in records if not r["joined"]}
    cast = {}
    credited = set()  # pieces whose spell went to their joined record
    for r in records:
        if r["joined"]:
            last = by_stroke[(r["file"], r["joined"][-1])]
            joined_spell = last["bridge"] == "spell" and last["bridge_joined"] >= 2
            cast[r["id"]] = last["bridge_gesture"] if joined_spell else None
            if joined_spell:
                credited.add(last["id"])
    for r in records:
        if not r["joined"]:
            cast[r["id"]] = r["bridge_gesture"] if r["bridge"] == "spell" and r["id"] not in credited else None
    return cast


def tables(records, cast, title):
    usable = [r for r in records if not r["uncertain"]]
    lines = [f"### {title}", "", "| gesture | n | correct | wrong spell | missed | missed with cast_fail |", "|---|---|---|---|---|---|"]
    total = Counter()
    for g in SPELLS:
        mine = [r for r in usable if r["label"] == g]
        c = Counter(n=len(mine))
        for r in mine:
            got = cast[r["id"]]
            c["correct" if got == g else "wrong" if got else "missed"] += 1
            if not got and r["bridge"] == "cast_fail" and not r["joined"]:
                c["fail"] += 1
        total.update(c)
        lines.append(f"| {g} | {c['n']} | {c['correct']} | {c['wrong']} | {c['missed']} | {c['fail']} |")
    lines.append(f"| **all** | {total['n']} | **{total['correct']}** | {total['wrong']} | {total['missed']} | {total['fail']} |")

    lines += ["", "| non-spell stroke | n | false spells | cast_start | cast_fail | which false |", "|---|---|---|---|---|---|"]
    nones = [r for r in usable if r["label"] == "none"]
    by_kind = defaultdict(list)
    for r in nones:
        by_kind[kind(r)].append(r)
    tot = Counter()
    for k in sorted(by_kind):
        mine = by_kind[k]
        false = [f"{r['id']}={cast[r['id']]}" for r in mine if cast[r["id"]]]
        c = Counter(n=len(mine), false=len(false), start=sum(r["announced"] for r in mine),
                    fail=sum(r["bridge"] == "cast_fail" for r in mine))
        tot.update(c)
        lines.append(f"| {k} | {c['n']} | {c['false']} | {c['start']} | {c['fail']} | {', '.join(false)} |")
    lines.append(f"| **all** | {tot['n']} | **{tot['false']}** | {tot['start']} | {tot['fail']} | |")
    unsure = [r for r in records if r["uncertain"]]
    if unsure:
        lines += ["", "uncertain (not counted): " + ", ".join(f"{r['id']} -> {cast[r['id']] or 'no spell'}" for r in unsure)]
    return "\n".join(lines)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--dataset", default=str(DATASET))
    ap.add_argument("--export", nargs="+", help="take the bridge_* fields from this segments export instead")
    args = ap.parse_args()

    records = read_jsonl(args.dataset)
    if args.export:
        exported = {(s["file"], s["stroke"]): s for path in args.export for s in read_jsonl(path)}
        for r in records:
            if r["joined"]:
                continue
            s = exported.get((r["file"], r["stroke"]))
            if s is None or abs(s["start"] - r["start"]) > 0.05:
                raise SystemExit(f"{r['id']}: not in {args.export} (another segmentation?)")
            for field in ("announced", "quiet", "bridge", "bridge_gesture", "bridge_confidence", "bridge_reason"):
                r[field] = s[field]
            r["bridge_joined"] = s.get("bridge_joined", 1)
        for r in records:  # joined records: what happened at their first / last piece
            if r["joined"]:
                first = exported[(r["file"], r["joined"][0])]
                r["announced"], r["quiet"] = first["announced"], first["quiet"]

    cast = outcomes(records)
    sessions = sorted({r["session"] for r in records if not r.get("class_session")})
    for k in sessions:
        print(tables([r for r in records if r["session"] == k], cast, f"session {k}"), end="\n\n")
    class_records = [r for r in records if r.get("class_session")]
    if class_records:
        people = sorted({r["session_id"] for r in class_records})
        print(tables(class_records, cast, f"class people ({sum('/' in p for p in people)}, and the empty room)"),
              end="\n\n")
        for p in people:
            mine = [r for r in class_records if r["session_id"] == p and not r["uncertain"]]
            spells = [r for r in mine if r["label"] != "none"]
            print(f"- {p}: {sum(cast[r['id']] == r['label'] for r in spells)}/{len(spells)} spells correct, "
                  f"{sum(bool(cast[r['id']]) for r in mine if r['label'] == 'none')} false spells of "
                  f"{sum(r['label'] == 'none' for r in mine)}")
        print()
    print(tables(records, cast, "all sessions"))


if __name__ == "__main__":
    main()
