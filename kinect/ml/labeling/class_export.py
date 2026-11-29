"""The Mac side of export_class_segments.sh: prepares a class session's recordings for "WandBridge segments" on
the laptop, and turns the bridge's output back into stroke exports with the class metadata.

    class_export.py session CLASS_DIR                 prints the session name (class-YYYYMMDD)
    class_export.py stage CLASS_DIR --work DIR [--all]
        DIR/upload/<flat name>  links to the recordings, with unique flat names (p01__raise.rec), to copy to the laptop
        DIR/manifest.tsv        flat name -> file in the dataset (class-20261127/p01/raise.rec) and the take's metadata
        DIR/calls.tsv           the segments calls to make: export (default|irtip), hand, output name, files
    class_export.py merge DIR
        reads DIR/raw/<output name>.jsonl (what the laptop wrote) and writes
        DIR/segments.jsonl        every stroke, cut with the skeleton's hand as the wand tip (as the game runs now)
        DIR/segments.irtip.jsonl  the same takes cut with --ir-tip (the recorded infrared tip steers the wand)
                                  - only takes recorded with the tip

Exported takes: raise, thrust-chest, thrust-hip, circle, zigzag, swipe_up, idle (also redone ones) and the empty
room; --all adds the tape check and the practice games (no labels: for looking only). The bridge reads each
recording's '# hand=left' itself; left-handed takes also get --left-handed. In the merged files every stroke
has the fields of WandBridge segments (data/README.md) with "file" = the path below the class folder,
"recording_label" = the take's gesture, plus class_session, person, take, variant, hand, wand, ir_mode and export.
"""
import argparse
import csv
import json
import re
import sys
from collections import Counter, defaultdict
from pathlib import Path

from class_common import LABELED_GESTURES, class_takes, find_class_folder

FLAT_OK = re.compile(r"^[A-Za-z0-9_.\-]+$")
MANIFEST_FIELDS = ["flat", "rel", "session", "person", "take", "gesture", "variant", "hand", "wand", "ir_mode", "has_tips"]
CLASS_FIELDS = ["class_session", "person", "take", "variant", "hand", "wand", "ir_mode", "export"]


def selected_takes(class_dir, everything):
    takes = class_takes(class_dir)
    chosen = [t for t in takes if everything or t["gesture"] in LABELED_GESTURES]
    for t in chosen:
        if not FLAT_OK.match(t["flat"]):
            raise SystemExit(f"{t['path']}: unexpected characters in the file name (only letters, digits, - _ .)")
    return takes, chosen


def stage(args):
    takes, chosen = selected_takes(args.class_dir, args.all)
    if not chosen:
        raise SystemExit(f"{args.class_dir}: no takes to export")
    session = chosen[0]["session"]
    work = Path(args.work) / session
    upload = work / "upload"
    if upload.exists():
        for f in upload.iterdir():
            f.unlink()
    upload.mkdir(parents=True, exist_ok=True)
    for t in chosen:
        (upload / t["flat"]).symlink_to(Path(t["path"]).resolve())
    with open(work / "manifest.tsv", "w", encoding="utf-8", newline="") as f:
        w = csv.writer(f, delimiter="\t", lineterminator="\n")
        w.writerow(MANIFEST_FIELDS)
        for t in chosen:
            w.writerow([t[k] if k != "has_tips" else int(t[k]) for k in MANIFEST_FIELDS])

    calls = []
    for export in ("default", "irtip"):
        for hand in ("right", "left"):
            files = [t["flat"] for t in chosen if t["hand"] == hand and (export == "default" or t["has_tips"])]
            if files:
                calls.append((export, hand, f"{export}-{hand}", files))
    with open(work / "calls.tsv", "w", encoding="utf-8", newline="") as f:
        for export, hand, name, files in calls:
            f.write("\t".join([export, hand, name, " ".join(files)]) + "\n")

    people = sorted({t["person"] for t in chosen if t["person"]})
    no_tips = [t["rel"] for t in chosen if not t["has_tips"]]
    left = sorted({t["person"] for t in chosen if t["hand"] == "left" and t["person"]})
    skipped = Counter(t["gesture"] for t in takes if t not in chosen)
    print(f"{session}: {len(chosen)} takes of {len(people)} people ({', '.join(people)}) staged in {work}", file=sys.stderr)
    print(f"  per gesture: {dict(sorted(Counter(t['gesture'] for t in chosen).items()))}", file=sys.stderr)
    if left:
        print(f"  left-handed: {', '.join(left)}", file=sys.stderr)
    print(f"  with the infrared tip: {len(chosen) - len(no_tips)} of {len(chosen)} takes"
          + (f"; without (not in the --ir-tip export): {', '.join(no_tips)}" if no_tips else ""), file=sys.stderr)
    if skipped:
        print(f"  not exported (no labels; --all exports them too): {dict(sorted(skipped.items()))}", file=sys.stderr)
    print(work)


def merge(args):
    work = Path(args.work)
    with open(work / "manifest.tsv", encoding="utf-8") as f:
        manifest = {row["flat"]: row for row in csv.DictReader(f, delimiter="\t")}
    order = {flat: i for i, flat in enumerate(manifest)}
    calls = [line.rstrip("\n").split("\t") for line in open(work / "calls.tsv", encoding="utf-8") if line.strip()]
    per_export = defaultdict(list)
    missing = []
    for export, hand, name, files in calls:
        raw = work / "raw" / f"{name}.jsonl"
        if not raw.exists():
            missing.append(str(raw))
            continue
        expected = set(files.split())
        with open(raw, encoding="utf-8") as f:
            for line in f:
                if not line.strip():
                    continue
                s = json.loads(line)
                flat = s["file"]
                if flat not in expected:
                    raise SystemExit(f"{raw}: stroke of '{flat}', which this call did not export")
                t = manifest[flat]
                s["file"] = t["rel"]
                s["recording_label"] = t["gesture"]
                s.update(class_session=t["session"], person=t["person"], take=t["take"], variant=t["variant"],
                         hand=t["hand"], wand=t.get("wand", "tip"), ir_mode=t["ir_mode"], export=export)
                per_export[export].append((order[flat], s["stroke"], s))
    if missing and not per_export:
        raise SystemExit("no bridge output found: " + ", ".join(missing))
    for export, name in (("default", "segments.jsonl"), ("irtip", "segments.irtip.jsonl")):
        rows = sorted(per_export.get(export, []), key=lambda r: (r[0], r[1]))
        if not rows:
            continue
        with open(work / name, "w", encoding="utf-8", newline="\n") as out:
            for _, _, s in rows:
                out.write(json.dumps(s, separators=(",", ":")) + "\n")
        files = Counter(s["file"] for _, _, s in rows)
        print(f"wrote {work / name}: {len(rows)} strokes from {len(files)} recordings")
    for m in missing:
        print(f"WARNING: no bridge output {m} (that export is incomplete)")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="command", required=True)
    p = sub.add_parser("session")
    p.add_argument("class_dir")
    p = sub.add_parser("stage")
    p.add_argument("class_dir")
    p.add_argument("--work", required=True, help="parent folder of the session's work folder (ml/work/class)")
    p.add_argument("--all", action="store_true", help="also the tape check and the practice games")
    p = sub.add_parser("merge")
    p.add_argument("work", help="the session's work folder (what 'stage' printed)")
    args = ap.parse_args()
    if args.command == "session":
        find_class_folder(args.class_dir)
        print(class_takes(args.class_dir)[0]["session"])
    elif args.command == "stage":
        stage(args)
    else:
        merge(args)


if __name__ == "__main__":
    main()
