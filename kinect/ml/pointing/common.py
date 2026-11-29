"""Shared parts of the pointing tools: reading the samples / pred TSV files, the TV size, the groups
(person, distance, dot region, hold) and the error on the TV in cm and degrees.

The samples TSV (written by the bridge's calibrate-pointing, read by the C# fitter and these tools):
UTF-8, tab-separated, one header line, one row per frame of a dot's hold window, vectors as three columns
(hand_x hand_y hand_z), bools 0/1. Lines starting with '#' are comments; '# key=value' lines are metadata
(screen_inches=65, left_handed=0, ...). pred.tsv (the fitter's --predictions) = the same columns +
pred_<model>_u pred_<model>_v for every aim model + best_model.
"""
import math
import re
import sys
from pathlib import Path

import numpy as np

ML_DIR = Path(__file__).resolve().parent.parent

JOINTS = ["hand", "wrist", "elbow", "handtip", "head", "neck", "spine_shoulder",
          "shoulder_left", "shoulder_right", "spine_base"]
VECTORS = JOINTS + ["tape_ray", "tape_point"]
SAMPLE_COLUMNS = (["person", "round", "distance_hint", "dot", "u", "v", "t",
                   "hand_tracked", "elbow_tracked", "head_tracked"]
                  + [f"{j}_{a}" for j in JOINTS for a in "xyz"]
                  + ["tape_found"] + [f"tape_ray_{a}" for a in "xyz"] + [f"tape_point_{a}" for a in "xyz"]
                  + ["wand_length"])
REQUIRED = ["person", "round", "dot", "u", "v", "hand_x", "hand_y", "hand_z",
            "spine_shoulder_x", "spine_shoulder_y", "spine_shoulder_z", "tape_found"]
MODELS = ["hand-tape", "eye-tape", "elbow-tape", "forearm"]   # the order of the tables
TAPE_MODELS = {"hand-tape", "eye-tape", "elbow-tape"}
TEXT_COLUMNS = {"person", "best_model"}
_META = re.compile(r"^#\s*([A-Za-z_][\w.\-]*)\s*=\s*(.*?)\s*$")


def warn(msg):
    print(f"warning: {msg}", file=sys.stderr)


class Table:
    """The rows of one TSV file as columns: numbers as float arrays (NaN = empty/missing), text as str arrays.
    `lines` keeps every row's original text so filtered copies are written byte for byte."""

    def __init__(self, header, columns, lines, meta, path=""):
        self.header, self.columns, self.lines, self.meta, self.path = header, columns, lines, meta, path
        self.n = len(lines)

    def __contains__(self, name):
        return name in self.columns

    def __getitem__(self, name):
        return self.columns[name]

    def get(self, name, default=np.nan):
        return self.columns[name] if name in self.columns else np.full(self.n, default)

    def vec(self, name):
        """(n, 3) array of the vector columns name_x, name_y, name_z (NaN when absent)."""
        return np.stack([self.get(f"{name}_{a}") for a in "xyz"], axis=1)

    def subset(self, mask):
        idx = np.flatnonzero(mask)
        cols = {k: v[idx] for k, v in self.columns.items()}
        return Table(self.header, cols, [self.lines[i] for i in idx], self.meta, self.path)

    def models(self):
        """The aim models with prediction columns, in the order of MODELS, unknown ones after."""
        found = [c[5:-2] for c in self.header if c.startswith("pred_") and c.endswith("_u")
                 and f"pred_{c[5:-2]}_v" in self.columns]
        return sorted(found, key=lambda m: (MODELS.index(m) if m in MODELS else 99, m))

    def pred(self, model):
        return self.columns[f"pred_{model}_u"], self.columns[f"pred_{model}_v"]

    def best_model(self):
        """The fitter's choice (the best_model column's most common value), or None."""
        if "best_model" not in self.columns:
            return None
        vals, counts = np.unique([b for b in self.columns["best_model"] if b], return_counts=True)
        return str(vals[np.argmax(counts)]) if len(vals) else None


def _number(text):
    text = text.strip()
    if text == "":
        return math.nan
    low = text.lower()
    if low in ("true", "yes"):
        return 1.0
    if low in ("false", "no"):
        return 0.0
    return float(text)      # also NaN, Infinity, -Infinity


def read_tsv(path):
    """Read a samples or pred TSV. Skips comments and blank lines; empty cells are NaN."""
    path = Path(path)
    header, meta, rows, lines, bad = None, {}, [], [], 0
    with open(path, encoding="utf-8-sig", newline="") as f:
        for raw in f:
            line = raw.rstrip("\r\n")
            if not line.strip():
                continue
            if line.lstrip().startswith("#"):
                m = _META.match(line.strip())
                if m:
                    meta.setdefault(m.group(1), m.group(2))
                continue
            fields = line.split("\t")
            if header is None:
                header = [h.strip() for h in fields]
                continue
            if len(fields) != len(header):     # the C# reader takes short rows (missing cells = 0) and ignores extras
                bad += 1
                fields = (fields + [""] * len(header))[:len(header)]
            rows.append(fields)
            lines.append(line)
    if header is None:
        raise ValueError(f"{path}: no header line")
    missing = [c for c in REQUIRED if c not in header]
    if missing:
        raise ValueError(f"{path}: not a samples/pred file, missing columns {', '.join(missing)}")
    if bad:
        warn(f"{path.name}: {bad} rows with a wrong number of fields (padded / cut, as the C# reader does)")
    columns = {}
    for j, name in enumerate(header):
        vals = [r[j] for r in rows]
        if name in TEXT_COLUMNS:
            columns[name] = np.array([v.strip() for v in vals], dtype=object)
            continue
        try:
            columns[name] = np.array([_number(v) for v in vals], dtype=float)
        except ValueError:
            columns[name] = np.array([v.strip() for v in vals], dtype=object)
    columns["person"] = np.array([str(p) for p in columns["person"]], dtype=object)
    return Table(header, columns, lines, meta, str(path))


def is_samples_header(path):
    """True if the file's first non-comment line is a samples header (no pred_ columns)."""
    try:
        with open(path, encoding="utf-8-sig") as f:
            for line in f:
                if line.strip() and not line.lstrip().startswith("#"):
                    cols = line.rstrip("\r\n").split("\t")
                    return all(c in cols for c in REQUIRED) and not any(c.startswith("pred_") for c in cols)
    except (OSError, UnicodeDecodeError):
        return False
    return False


def find_samples(paths):
    """Samples files: the given files, and in the given folders every *.tsv (recursively) with a samples header."""
    out = []
    for p in map(Path, paths):
        if p.is_dir():
            out += [f for f in sorted(p.rglob("*.tsv")) if is_samples_header(f)]
        elif p.is_file():
            out.append(p)
        else:
            warn(f"{p}: not found")
    return out


def concat(tables):
    """One table from several with the same header (first header wins; files with another header: error)."""
    first = tables[0]
    for t in tables[1:]:
        if t.header != first.header:
            raise ValueError(f"{t.path}: other columns than {first.path}")
        for k, v in t.meta.items():
            if k in first.meta and first.meta[k] != v and k not in ("created",):
                warn(f"metadata {k} differs: {first.path} {first.meta[k]!r}, {t.path} {v!r} (the first is kept)")
    cols = {k: np.concatenate([t.columns[k] for t in tables]) for k in first.columns}
    lines = [line for t in tables for line in t.lines]
    return Table(first.header, cols, lines, dict(first.meta), first.path)


def write_tsv(path, table, extra_meta=None):
    """Write the table's original lines (a filtered copy of the file) with its metadata."""
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        for k, v in {**table.meta, **(extra_meta or {})}.items():
            f.write(f"# {k}={v}\n")
        f.write("\t".join(table.header) + "\n")
        for line in table.lines:
            f.write(line + "\n")


# ---------------------------------------------------------------- the TV

class Screen:
    """The TV's size (from # screen_inches, default 65" 16:9) and, if the pred file has it, its pose
    (# screen_center / screen_right / screen_up, camera space) for exact angles."""

    def __init__(self, meta):
        inches = _meta_float(meta, "screen_inches", 65.0)
        aspect = 16.0 / 9.0
        if "aspect" in meta:
            a = meta["aspect"].replace(":", "/").split("/")
            try:
                aspect = float(a[0]) / float(a[1]) if len(a) == 2 else float(a[0])
            except ValueError:
                pass
        diag = inches * 0.0254
        self.width = diag * aspect / math.hypot(aspect, 1.0)
        self.height = self.width / aspect
        size = _meta_vec(meta, "screen_size", 2)
        if size is not None:
            self.width, self.height = size
        self.center = _meta_vec(meta, "screen_center", 3)
        self.right = _meta_vec(meta, "screen_right", 3)
        self.up = _meta_vec(meta, "screen_up", 3)
        if self.right is not None and self.up is not None:
            self.right = self.right / np.linalg.norm(self.right)
            self.up = self.up - (self.up @ self.right) * self.right
            self.up = self.up / np.linalg.norm(self.up)
        self.has_pose = self.center is not None and self.right is not None and self.up is not None
        self.inches = inches

    def point(self, u, v):
        return (self.center[None, :] + ((u - 0.5) * self.width)[:, None] * self.right[None, :]
                + ((v - 0.5) * self.height)[:, None] * self.up[None, :])

    def describe(self):
        pose = "fitted screen pose (exact angles from the head)" if self.has_pose \
            else "angles = atan(error / distance from the sensor)"
        return f'TV {self.inches:g}" = {self.width * 100:.1f} x {self.height * 100:.1f} cm; {pose}'


def read_keys(path):
    """The key=value lines of a calibration file (for its screen pose: screen.center/right/up/size)."""
    out = {}
    with open(path, encoding="utf-8-sig") as f:
        for line in f:
            s = line.strip()
            if s and not s.startswith("#") and "=" in s:
                k, v = s.split("=", 1)
                out.setdefault(k.strip(), v.strip())
    return out


def _meta_float(meta, key, default):
    try:
        return float(meta[key])
    except (KeyError, ValueError):
        return default


def _meta_vec(meta, key, n):
    """A vector from '# screen_center=x y z' (pred metadata) or 'screen.center=x y z' (the calibration file)."""
    key = key if key in meta else key.replace("_", ".", 1)
    if key not in meta:
        return None
    try:
        vals = [float(x) for x in re.split(r"[\s,;]+", meta[key].strip()) if x]
    except ValueError:
        return None
    return np.array(vals) if len(vals) == n else None


def player_distance(t):
    """The player's distance from the sensor (m): SpineShoulder.Z, else SpineBase.Z, else Head.Z."""
    d = t.get("spine_shoulder_z").copy()
    for alt in ("spine_base_z", "head_z"):
        bad = ~(d > 0.3)
        d[bad] = t.get(alt)[bad]
    return d


def errors(t, pu, pv, screen):
    """Error of the predictions (pu, pv) against the dots (u, v): (cm on the TV, degrees seen from the player).
    NaN where the prediction is missing."""
    du, dv = (pu - t["u"]) * screen.width, (pv - t["v"]) * screen.height
    err_m = np.hypot(du, dv)
    if screen.has_pose:
        eye = t.vec("head")
        a = screen.point(pu, pv) - eye
        b = screen.point(t["u"], t["v"]) - eye
        cos = np.sum(a * b, axis=1) / (np.linalg.norm(a, axis=1) * np.linalg.norm(b, axis=1))
        deg = np.degrees(np.arccos(np.clip(cos, -1.0, 1.0)))
        deg[~np.isfinite(err_m)] = np.nan
    else:
        deg = np.degrees(np.arctan2(err_m, player_distance(t)))
    return err_m * 100.0, deg


# ---------------------------------------------------------------- groups

def hold_ids(t):
    """One id per dot hold: person / round / dot."""
    return np.array([f"{p}/{int(r) if r == r else -1}/{int(d) if d == d else -1}"
                     for p, r, d in zip(t["person"], t["round"], t["dot"])], dtype=object)


def distance_groups(t):
    """The distance group of every row, one per person's round: the round's distance_hint ('2.0m'), or, without
    a hint, its measured distance rounded to 0.5 m ('2.5m-measured')."""
    hint = t.get("distance_hint")
    dist = player_distance(t)
    keys = np.array([f"{p}/{r}" for p, r in zip(t["person"], t["round"])], dtype=object)
    out = np.empty(t.n, dtype=object)
    for k in np.unique(keys):
        m = keys == k
        h = np.nanmedian(hint[m]) if np.any(np.isfinite(hint[m])) else math.nan
        if h == h and h > 0:
            out[m] = f"{h:.1f}m"
        else:
            z = np.nanmedian(dist[m]) if np.any(np.isfinite(dist[m])) else math.nan
            out[m] = f"{round(z * 2) / 2:.1f}m-measured" if z == z else "unknown"
    return out


def dot_regions(t):
    """centre (0.5, 0.5), inner (the four at 0.3/0.7), edge (one coordinate 0.1/0.9, the other 0.5),
    corner (both 0.1/0.9), other."""
    out = np.empty(t.n, dtype=object)
    for i, (u, v) in enumerate(zip(t["u"], t["v"])):
        cu = _level(u)
        cv = _level(v)
        if cu == "mid" and cv == "mid":
            out[i] = "centre"
        elif cu == "in" and cv == "in":
            out[i] = "inner"
        elif {cu, cv} == {"mid", "out"}:
            out[i] = "edge"
        elif cu == "out" and cv == "out":
            out[i] = "corner"
        else:
            out[i] = "other"
    return out


def _level(x):
    if abs(x - 0.5) < 0.03:
        return "mid"
    if abs(x - 0.3) < 0.03 or abs(x - 0.7) < 0.03:
        return "in"
    if abs(x - 0.1) < 0.03 or abs(x - 0.9) < 0.03:
        return "out"
    return "?"


REGIONS = ["centre", "inner", "edge", "corner", "other"]


def group_order(values):
    """Groups sorted naturally (p2 before p10, 1.5m before 3.0m)."""
    def key(s):
        return [int(x) if x.isdigit() else x for x in re.split(r"(\d+)", str(s))]
    vals = list(dict.fromkeys(values))
    if all(v in REGIONS for v in vals):
        return [r for r in REGIONS if r in vals]
    return sorted(vals, key=key)


def safe_name(group):
    return re.sub(r"[^A-Za-z0-9.\-]+", "_", str(group))


# ---------------------------------------------------------------- statistics

def median(x):
    x = np.asarray(x, dtype=float)
    x = x[np.isfinite(x)]
    return float(np.median(x)) if len(x) else math.nan


def pct(x, q):
    x = np.asarray(x, dtype=float)
    x = x[np.isfinite(x)]
    return float(np.percentile(x, q)) if len(x) else math.nan


def fmt(x, digits=1, width=6):
    return f"{x:{width}.{digits}f}" if x == x else " " * (width - 1) + "-"


# ---------------------------------------------------------------- the folds made by folds.py / run_all.sh

def load_folds(folds_dir, kind):
    """The out-of-fold prediction files of one kind ('lopo' = one person left out, 'lodo' = one distance):
    folds_dir/<kind>-<group>.pred.tsv, each all rows predicted by a fit WITHOUT <group>.
    Returns [(group, table of only the held-out rows, full table)]."""
    out = []
    if not folds_dir:
        return out
    for f in sorted(Path(folds_dir).glob(f"{kind}-*.pred.tsv")):
        full = read_tsv(f)
        group = f.name[len(kind) + 1:-len(".pred.tsv")]
        keys = full["person"] if kind == "lopo" else distance_groups(full)
        held = np.array([safe_name(k) == group for k in keys])
        if not held.any():
            warn(f"{f.name}: no rows of {group}")
            continue
        out.append((group, full.subset(held), full))
    return out
