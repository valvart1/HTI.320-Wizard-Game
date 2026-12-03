"""Merge the samples files and write the training files of the leave-one-out fits.

  python folds.py <samples.tsv or folder>... --out DIR

writes DIR/all.samples.tsv (every row), DIR/folds/lopo-<person>.train.tsv (every person but one) and
DIR/folds/lodo-<distance>.train.tsv (every distance group but one; common.distance_groups). run_all.sh then fits
each training file with the C# tool and predicts all rows: DIR/folds/<name>.pred.tsv, which evaluate.py and
train_correction.py read (only the held-out rows count as test rows). Person ids must be unique across files.
"""
import argparse
import sys
from pathlib import Path

import numpy as np

from common import concat, distance_groups, find_samples, group_order, read_tsv, safe_name, write_tsv


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("inputs", nargs="+")
    ap.add_argument("--out", required=True)
    args = ap.parse_args()
    files = find_samples(args.inputs)
    if not files:
        sys.exit("no samples files found (a samples TSV has the columns person round ... hand_x ... tape_found)")
    table = concat([read_tsv(f) for f in files])
    out = Path(args.out)
    write_tsv(out / "all.samples.tsv", table)
    people = group_order(table["person"])
    dists = distance_groups(table)
    print(f"{len(files)} files, {table.n} rows, people: {' '.join(people)}; "
          f"distances: {' '.join(group_order(dists))}")
    folds = out / "folds"
    folds.mkdir(parents=True, exist_ok=True)
    for old in folds.glob("*.tsv"):
        old.unlink()
    for kind, keys in (("lopo", table["person"]), ("lodo", dists)):
        groups = group_order(keys)
        if len(groups) < 2:
            print(f"{kind}: only one group ({groups[0] if groups else '-'}), no folds")
            continue
        for g in groups:
            write_tsv(folds / f"{kind}-{safe_name(g)}.train.tsv", table.subset(np.asarray(keys != g)))
        print(f"{kind}: {len(groups)} folds")


if __name__ == "__main__":
    main()
