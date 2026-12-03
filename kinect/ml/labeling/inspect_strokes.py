"""Prints a one-line summary of every exported stroke, per recording, and (with --plot) draws each
recording's strokes as PNGs: front view (x-y, as the player draws on the screen), side view (z-y) and
top view (x-z). Used to label the strokes by looking at them.

    ml/.venv/bin/python ml/labeling/inspect_strokes.py [--plot] [--file circle_162804.rec] [--input FILE]
        [--proposal PROPOSAL.tsv] [--out DIR]

Class recordings (file names like class-20261127/p01/circle.rec): --file also takes the end of the name
(p01/circle.rec, or p01/ for one person); --proposal shows propose_labels.py's proposal in the table and in
the plot titles ('?' = to look at); the plots go next to the export (plots/) unless --out says otherwise.
"""
import argparse
import csv
from pathlib import Path

from strokes_common import RAW_EXPORT, ML_DIR, read_jsonl, summary, tracked_points

PROPOSAL = {}  # (file, stroke) -> proposal row, from --proposal


def proposal_text(s, short=False):
    row = PROPOSAL.get((s["file"], s["stroke"]))
    if row is None:
        return ""
    text = f"{row['parts']}{' ?' if row['check'] == '?' else ''}"
    if row["split"]:
        text += f" [{row['split']}]"
    if row["why"] and not short:
        text += f"  ({row['why']})"
    return text


def number(s):
    """The stroke number, or e.g. '15+16+17' for a joined record of the dataset (a spell in pieces)."""
    return "+".join(map(str, s["joined"])) if s.get("joined") else str(s["stroke"])


def print_table(strokes):
    current = None
    previous_end = None
    for s in strokes:
        if s["file"] != current:
            current = s["file"]
            previous_end = None
            print(f"\n== {current}")
            print("  #  start   end   dur  gap  seg/quiet          bridge                start(x,y,z)          end(x,y,z)            "
                  "wx   wy   wz   len  xr yr zr unt")
        m = summary(s)
        gap = s["start"] - previous_end if previous_end is not None else float("nan")
        previous_end = s["end"]
        seg = s["segmenter"] + ("/" + s["quiet"] if s["quiet"] else "")
        bridge = s["bridge"] + (":" + s["bridge_gesture"] if s["bridge_gesture"] else "") + (f" {s['bridge_confidence']:.2f}" if s["bridge_gesture"] else "")
        if s["bridge_reason"]:
            bridge += " " + s["bridge_reason"]
        label = f"  [{s['label']}{'?' if s.get('uncertain') else ''}]" if "label" in s else ""
        if PROPOSAL:
            label += "  " + proposal_text(s)
        if m is None:
            print(f"{number(s):>3s} {s['start']:6.2f} {s['end']:6.2f} {s['end'] - s['start']:4.2f} {gap:4.1f}  {seg:18s} {bridge:21s} (no tracked frames){label}")
            continue
        sx, sy, sz = m["start"]
        ex, ey, ez = m["end"]
        print(f"{number(s):>3s} {s['start']:6.2f} {s['end']:6.2f} {m['dur']:4.2f} {gap:4.1f}  {seg:18s} {bridge:21s} "
              f"({sx:5.2f},{sy:5.2f},{sz:5.2f})  ({ex:5.2f},{ey:5.2f},{ez:5.2f})  "
              f"{m['wx']:4.2f} {m['wy']:4.2f} {m['wz']:4.2f} {m['length']:4.2f} {m['xrev']:2d} {m['yrev']:2d} {m['zrev']:2d} {m['untracked']:3d}{label}")


def stroke_title(s):
    label = f" label={s['label']}{'?' if s.get('uncertain') else ''}" if "label" in s else ""
    quiet = f"/{s['quiet']}" if s["quiet"] else ""
    proposal = f"\nproposed: {proposal_text(s, short=True)}" if PROPOSAL else ""
    return (f"#{number(s)} {s['start']:.1f}-{s['end']:.1f}s {s['segmenter']}{quiet}\n"
            f"{s['bridge']}:{s['bridge_gesture']} {s['bridge_confidence']:.2f}{label}{proposal}")


def plot_file(strokes, out_dir, per_image=6):
    """Writes <recording>_overview.png (x, y, z over time, strokes shaded) and <recording>_<n>.png
    (each stroke from the front, the side and above; green dot = start, red square = end)."""
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    name = strokes[0]["file"].rsplit(".", 1)[0].replace("/", "_")  # class-20261127/p01/circle -> class-20261127_p01_circle
    paths = []

    # Overview: the tip over time, stroke by stroke (the wand is still between strokes).
    fig, axes = plt.subplots(3, 1, figsize=(14, 6), sharex=True)
    for axis, (column, label) in enumerate([(1, "x (right)"), (2, "y (up)"), (3, "z (to screen)")]):
        ax = axes[axis]
        for s in strokes:
            pts = tracked_points(s)
            if not pts:
                continue
            ax.plot([p[0] for p in pts], [p[column] for p in pts], "-", linewidth=1.2)
            ax.axvspan(s["start"], s["end"], color="#dddddd", alpha=0.5)
            if axis == 0:
                ax.text(s["start"], 0.98, str(s["stroke"]), transform=ax.get_xaxis_transform(), fontsize=8, va="top")
        if column == 2:
            ax.axhline(-0.6, color="#999999", linewidth=0.6, linestyle="--")
        ax.set_ylabel(label, fontsize=8)
        ax.grid(True, linewidth=0.3)
    axes[-1].set_xlabel("seconds since the recording started", fontsize=8)
    fig.suptitle(name, fontsize=10)
    fig.tight_layout()
    paths.append(out_dir / f"{name}_overview.png")
    fig.savefig(paths[-1], dpi=70)
    plt.close(fig)

    views = [("x (right)", "y (up)", 1, 2), ("z (to screen)", "y (up)", 3, 2), ("x (right)", "z (to screen)", 1, 3)]
    for chunk_start in range(0, len(strokes), per_image):
        chunk = strokes[chunk_start:chunk_start + per_image]
        rows = (len(chunk) + 1) // 2
        fig, axes = plt.subplots(rows, 6, figsize=(16, 3.0 * rows), squeeze=False)
        for k, s in enumerate(chunk):
            pts = tracked_points(s)
            for c, (xl, yl, a, b) in enumerate(views):
                ax = axes[k // 2][(k % 2) * 3 + c]
                if pts:
                    xs = [p[a] for p in pts]
                    ys = [p[b] for p in pts]
                    ax.plot(xs, ys, "-", color="#4a6fa5", linewidth=1.0)
                    ax.scatter(xs, ys, c=range(len(xs)), cmap="viridis", s=7, zorder=3)
                    ax.plot(xs[0], ys[0], "o", color="#2a9d4a", markersize=7, zorder=4)
                    ax.plot(xs[-1], ys[-1], "s", color="#c0392b", markersize=6, zorder=4)
                ax.set_aspect("equal", adjustable="datalim")
                ax.grid(True, linewidth=0.3)
                ax.set_xlabel(xl, fontsize=7)
                ax.set_ylabel(yl, fontsize=7)
                ax.tick_params(labelsize=6)
                if b == 2:
                    ax.axhline(-0.6, color="#999999", linewidth=0.6, linestyle="--")  # rest-pose line
                if c == 0:
                    ax.set_title(stroke_title(s), fontsize=7, loc="left")
        for k in range(len(chunk), rows * 2):
            for c in range(3):
                axes[k // 2][(k % 2) * 3 + c].axis("off")
        fig.tight_layout()
        paths.append(out_dir / f"{name}_{chunk_start // per_image + 1}.png")
        fig.savefig(paths[-1], dpi=70)
        plt.close(fig)
    return paths


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--input", default=str(RAW_EXPORT), help="segments export or labeled dataset (JSON lines)")
    parser.add_argument("--file", help="only this recording, e.g. circle_162804.rec")
    parser.add_argument("--plot", action="store_true", help="also write PNGs to ml/work/plots/ (class: plots/ next to the export)")
    parser.add_argument("--proposal", help="propose_labels.py's proposal (TSV): shown in the table and the plot titles")
    parser.add_argument("--out", help="folder for the PNGs")
    args = parser.parse_args()

    strokes = read_jsonl(args.input)
    if args.file:
        strokes = [s for s in strokes if s["file"] == args.file or (s["file"].endswith(args.file) and "/" in s["file"]
                   and s["file"][len(s["file"]) - len(args.file) - 1] == "/")
                   or (args.file.endswith("/") and "/" + args.file in "/" + s["file"])]
    if args.proposal:
        with open(args.proposal, encoding="utf-8") as f:
            for row in csv.DictReader(f, delimiter="\t"):
                PROPOSAL[(row["file"], int(row["stroke"]))] = row
    print_table(strokes)
    if args.plot:
        if args.out:
            out_dir = Path(args.out)
        elif any("/" in s["file"] for s in strokes):
            out_dir = Path(args.input).resolve().parent / "plots"
        else:
            out_dir = ML_DIR / "work" / "plots"
        out_dir.mkdir(parents=True, exist_ok=True)
        for file in dict.fromkeys(s["file"] for s in strokes):
            for path in plot_file([s for s in strokes if s["file"] == file], out_dir):
                print("wrote", path)


if __name__ == "__main__":
    main()
