"""A Python copy of the bridge's template classifier (Wand.Gestures: PathMath, GestureClassifier).

Why a copy: the evaluation protocol trains and tunes the recognizer once per fold (85 folds, thousands
of option settings). That is quick in numpy on the Mac and slow over ssh on the laptop. The copy does the
same arithmetic as the C# code (only in double instead of float precision); verify_port.py checks it
against the bridge's own results.

What it mirrors, function by function:
  classifier_input   Segmenter: the tracked frames, gaps filled in at 1/30 s steps (InterpolationStep)
  prepare            PathMath.Prepare: 2 passes of [1 2 1]/4 smoothing, then TrimEnds (1.5 cm)
  resample           PathMath.Resample: evenly spaced points by arc length
  normalize          PathMath.Normalize: resample, centre, scale so the largest box side is 1
  directions         PathMath.Directions: travel direction over +-2 points
  sub_path           PathMath.SubPath: the part of a path between two arc lengths
  TemplateBank       GestureClassifier.EnsureVariants: every template mirrored, spun, turned and tilted
  match_part         GestureClassifier.ClassifyPart: strict distance to every variant, the 2 best variants
                     of each template matched elastically (DTW band), best distance per template
  decide             GestureClassifier.Classify: confidences, MinConfidence/MinMargin, the trimmed tries

Distances are kept PER TEMPLATE, so a fold's template set is just a mask over one big template bank,
and the thresholds can be tried without matching again (see protocol.py).
"""
import math

import numpy as np

SPELLS = ["thrust", "circle", "zigzag", "swipe_up"]
NONE = "none"  # name of the negative templates (movements that are not spells)

POINTS_PER_TEMPLATE = 32       # GestureTemplates.PointsPerTemplate
SMOOTHING_PASSES = 2           # PathMath.SmoothingPasses
END_TRIM_RADIUS = 0.015        # PathMath.EndTrimRadius
INTERPOLATION_STEP = 1.0 / 30  # SegmenterOptions.InterpolationStep
MAX_FRAME_GAP = 0.3            # SegmenterOptions.MaxFrameGap


class Options:
    """RecognizerOptions (only the fields the classifier uses). Defaults = the current C# defaults."""

    def __init__(self, **changes):
        self.min_confidence = 0.65
        self.min_margin = 0.1
        self.distance_scale = 0.5
        self.tolerance = {"thrust": 1.2, "circle": 1.3, "zigzag": 1.5}
        self.direction_weight = 0.3
        self.resample_count = 32
        self.warp_band = 2
        self.mirror_invariant = True
        self.spin_gestures = ["circle"]
        self.spin_step = 15.0
        self.tilt = 10.0
        self.extra_yaw = {"thrust": 10.0}
        self.min_size = {"thrust": 0.17, "swipe_up": 0.22}
        self.max_trim = 0.3
        self.trim_step = 0.1
        self.trim_penalty = 0.5
        # RecognizerOptions.RejectMargin (only with 'none' templates): a spell is accepted only if its
        # confidence beats the best 'none' template's confidence by at least this much. None = ignore them.
        self.reject_margin = 0.1
        for key, value in changes.items():
            if not hasattr(self, key):
                raise KeyError(key)
            setattr(self, key, value)

    def copy(self, **changes):
        o = Options()
        o.__dict__.update({k: (dict(v) if isinstance(v, dict) else v) for k, v in self.__dict__.items()})
        for key, value in changes.items():
            if not hasattr(o, key):
                raise KeyError(key)
            setattr(o, key, value)
        return o

    def tol(self, gesture):
        t = self.tolerance.get(gesture, 1.0)
        return t if t > 0 else 1.0


# ---------------------------------------------------------------- paths (PathMath)

def classifier_input(stroke, with_times=False):
    """The points the bridge's classifier gets for a stroke: tracked frames, short gaps filled in.
    with_times: (points, times), the times of the points (seconds, the dataset's clock)."""
    frames = [f for f in stroke["frames"] if f[8] == 1]
    points, times = [], []
    for k, f in enumerate(frames):
        p = np.array(f[1:4], dtype=float)
        if k > 0:
            prev = frames[k - 1]
            gap = f[0] - prev[0]
            if 1.5 * INTERPOLATION_STEP <= gap <= MAX_FRAME_GAP:
                q = np.array(prev[1:4], dtype=float)
                parts = int(round(gap / INTERPOLATION_STEP))
                for j in range(1, parts):
                    points.append(q + (p - q) * (j / parts))
                    times.append(prev[0] + gap * (j / parts))
        points.append(p)
        times.append(f[0])
    points = np.array(points).reshape(-1, 3)
    return (points, np.array(times)) if with_times else points


def path_length(path):
    return float(np.linalg.norm(np.diff(path, axis=0), axis=1).sum()) if len(path) > 1 else 0.0


def largest_extent(path):
    return float((path.max(axis=0) - path.min(axis=0)).max()) if len(path) else 0.0


def smooth(path, passes):
    current = np.array(path, dtype=float)
    if len(current) < 3:
        return current
    for _ in range(passes):
        nxt = np.empty_like(current)
        nxt[0] = (current[0] * 3 + current[1]) / 4
        nxt[-1] = (current[-1] * 3 + current[-2]) / 4
        nxt[1:-1] = (current[:-2] + current[1:-1] * 2 + current[2:]) / 4
        current = nxt
    return current


def trim_ends(path, radius):
    n = len(path)
    if n < 3:
        return np.array(path)
    first = 1
    while first < n - 1 and np.linalg.norm(path[first] - path[0]) < radius:
        first += 1
    last = n - 2
    while last > first and np.linalg.norm(path[last] - path[n - 1]) < radius:
        last -= 1
    return np.vstack([path[:1], path[first:last + 1], path[n - 1:]])


def prepare(raw_path):
    return trim_ends(smooth(raw_path, SMOOTHING_PASSES), END_TRIM_RADIUS)


def resample(path, count):
    path = np.asarray(path, dtype=float)
    seg = np.linalg.norm(np.diff(path, axis=0), axis=1)
    total = float(seg.sum())
    if len(path) == 1 or total < 1e-9 or count == 1:
        return np.repeat(path[:1], count, axis=0)
    cum = np.concatenate([[0.0], np.cumsum(seg)])
    step = total / (count - 1)
    result = np.empty((count, 3))
    result[0] = path[0]
    result[-1] = path[-1]
    targets = step * np.arange(1, count - 1)
    # The C# loop takes the first segment i (from point i-1 to i) whose end reaches the target.
    idx = np.searchsorted(cum[1:], targets, side="left") + 1
    ok = idx < len(path)
    i = idx[ok]
    s = seg[i - 1]
    t = np.where(s > 1e-12, (targets[ok] - cum[i - 1]) / np.where(s > 1e-12, s, 1.0), 0.0)
    result[1:-1][ok] = path[i - 1] + (path[i] - path[i - 1]) * t[:, None]
    result[1:-1][~ok] = path[-1]
    return result


def normalize(path, count):
    points = resample(path, count)
    points = points - points.mean(axis=0)
    size = largest_extent(points)
    return points / size if size > 1e-6 else points


def directions(points):
    n = len(points)
    hi = np.minimum(n - 1, np.arange(n) + 2)
    lo = np.maximum(0, np.arange(n) - 2)
    d = points[hi] - points[lo]
    length = np.linalg.norm(d, axis=1, keepdims=True)
    return np.where(length > 1e-6, d / np.where(length > 1e-6, length, 1.0), 0.0)


def sub_path(path, start, end):
    """PathMath.SubPath: the part between arc lengths start and end (meters from the first point)."""
    result = []
    walked = 0.0
    for i in range(1, len(path)):
        a, b = path[i - 1], path[i]
        segment = float(np.linalg.norm(b - a))
        nxt = walked + segment
        if not result and nxt >= start:
            result.append(a + (b - a) * ((start - walked) / segment if segment > 1e-12 else 0.0))
        if result:
            if nxt >= end:
                result.append(a + (b - a) * ((end - walked) / segment if segment > 1e-12 else 1.0))
                return np.array(result)
            result.append(b)
        walked = nxt
    if not result and len(path):
        result.append(path[-1])
    return np.array(result)


def make_template(raw_path, cut_start=0.0, cut_end=0.0):
    """GestureTemplates.AddTemplate: prepared, (optionally cut), resampled to 32 points, centred."""
    prepared = prepare(raw_path)
    if cut_start > 0 or cut_end > 0:
        length = path_length(prepared)
        prepared = sub_path(prepared, cut_start * length, (1 - cut_end) * length)
    points = resample(prepared, POINTS_PER_TEMPLATE)
    return points - points.mean(axis=0)


def trim_cuts(options):
    """The (cut_start, cut_end) pairs Classify tries, in its order: (0, 0) first = the whole path."""
    steps = int(math.floor(options.max_trim / options.trim_step + 1e-4)) if options.max_trim > 0 and options.trim_step > 0 else 0
    cuts = [(0.0, 0.0)]
    for a in range(steps + 1):
        for b in range(steps + 1):
            if a or b:
                cuts.append((a * options.trim_step, b * options.trim_step))
    return cuts


# ---------------------------------------------------------------- templates file (GestureTemplates.Save/Load)

def load_templates(path):
    templates, gesture, points = [], None, []
    with open(path, encoding="utf-8") as f:
        for line in f:
            text = line.strip()
            if text.startswith("#"):
                continue
            if not text:
                if gesture is not None:
                    templates.append((gesture, np.array(points)))
                gesture, points = None, []
                continue
            parts = text.split()
            if parts[0] == "template":
                if gesture is not None:
                    templates.append((gesture, np.array(points)))
                gesture, points = parts[1], []
            else:
                points.append([float(v) for v in parts])
    if gesture is not None:
        templates.append((gesture, np.array(points)))
    return templates


def format_templates(templates, header_lines=()):
    """The text of a templates file, exactly as GestureTemplates.Save writes it (plus extra '#' lines)."""
    out = ["# Wand gesture templates v1",
           "# \"template <gesture>\" starts a template; each following line is one point \"x y z\"",
           "# in meters (game space, '.' as decimal separator). A blank line ends the template."]
    out += ["# " + line if line else "#" for line in header_lines]
    for gesture, points in templates:
        out.append("")
        out.append("template " + gesture)
        for p in points:
            out.append(" ".join(_f4(v) for v in p))
    return "\n".join(out) + "\n"


def _f4(v):
    text = "%.4f" % v
    return text[1:] if text.startswith("-") and float(text) == 0 else text


def default_templates():
    """GestureTemplates.CreateDefault(): the 15 built-in (synthetic) templates."""
    def line(a, b, bulge):
        s = np.arange(65) / 64.0
        return np.array(a)[None] * (1 - s[:, None]) + np.array(b)[None] * s[:, None] + np.array(bulge)[None] * np.sin(np.pi * s)[:, None]

    def circle(radius, turns):
        n = int(96 * turns)
        a = -np.pi / 2 + 2 * np.pi * turns * np.arange(n + 1) / n
        return np.stack([radius * np.cos(a), radius * np.sin(a), np.zeros(n + 1)], axis=1)

    def zigzag(width, height, strokes):
        corners = [np.array([-width / 2 if i % 2 == 0 else width / 2, height / 2 - height * i / strokes, 0.0]) for i in range(strokes + 1)]
        pts = [corners[i] + (corners[i + 1] - corners[i]) * (j / 24.0) for i in range(strokes) for j in range(24)]
        pts.append(corners[strokes])
        return np.array(pts)

    t = [("thrust", make_template(line((0, 0, 0), (0, 0, 0.35), (0, 0, 0))))]
    for back in (0.17, 0.26):
        a = line((0, 0, 0), (0, 0, 0.35), (0, 0, 0))
        b = line((0, 0, 0.35), (0, -0.01, 0.35 - back), (0, 0, 0))[1:]
        t.append(("thrust", make_template(np.vstack([a, b]))))
    t.append(("swipe_up", make_template(line((0, -0.22, 0), (0, 0.23, 0), (0, 0, 0.03)))))
    t.append(("circle", make_template(circle(0.2, 1.0))))
    t.append(("circle", make_template(circle(0.2, 1.15))))
    for width in (0.22, 0.3, 0.38):
        for strokes in (3, 4, 5):
            t.append(("zigzag", make_template(zigzag(width, 0.5, strokes))))
    return t


# ---------------------------------------------------------------- the template bank (EnsureVariants)

def _rotation(axis, degrees):
    a = math.radians(degrees)
    c, s = math.cos(a), math.sin(a)
    if axis == 0:
        return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])
    if axis == 1:
        return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
    return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])


class TemplateBank:
    """Every template's matching variants (GestureClassifier.EnsureVariants), for one set of options."""

    def __init__(self, templates, options):
        self.gestures = [g for g, _ in templates]
        n = max(4, options.resample_count)
        tilts = [-options.tilt, 0.0, options.tilt] if options.tilt > 0 else [0.0]
        points, dirs, owner, tilted = [], [], [], []
        for index, (gesture, template) in enumerate(templates):
            shapes = [template]
            if options.mirror_invariant:
                shapes.append(template * np.array([-1.0, 1.0, 1.0]))
            spin = gesture in options.spin_gestures and options.spin_step > 0
            spins = list(np.arange(0, 360 - 1e-6, options.spin_step)) if spin else [0.0]
            extra = options.extra_yaw.get(gesture, 0.0)
            yaws = [-extra, 0.0, extra] if extra > 0 else [0.0]
            for shape in shapes:
                centred = shape - shape.mean(axis=0)
                for spin_angle in spins:
                    for yaw in yaws:
                        for tx in tilts:
                            for ty in tilts:
                                for tz in ([0.0] if spin else tilts):
                                    r = _rotation(2, spin_angle + tz) @ _rotation(1, yaw + ty) @ _rotation(0, tx)
                                    p = normalize(centred @ r.T, n)
                                    points.append(p)
                                    dirs.append(directions(p))
                                    owner.append(index)
                                    tilted.append(tx != 0 or ty != 0 or tz != 0)
        self.points = np.array(points)
        self.dirs = np.array(dirs)
        self.owner = np.array(owner)
        self.tilted = np.array(tilted)
        self.count = len(templates)
        self.n = n
        self.weight = options.direction_weight
        self.band = options.warp_band

    def match_part(self, part):
        """For one (prepared) path: per template, the elastic distance (full matching) and the strict
        distance to its untilted variants (Classify's quick estimate). Arrays of length self.count."""
        candidate = normalize(part, self.n)
        cdirs = directions(candidate)
        cost = (np.linalg.norm(self.points - candidate[None], axis=2)
                + self.weight * np.linalg.norm(self.dirs - cdirs[None], axis=2))  # (variants, n)
        strict = cost.mean(axis=1)
        elastic = np.full(self.count, np.inf)
        untilted = np.full(self.count, np.inf)
        # The 2 best variants of each template (stable order: the earlier variant wins a tie, as in C#).
        # Every template has at least 2 variants (itself and its mirror).
        order = np.lexsort((np.arange(len(strict)), strict, self.owner))
        starts = np.searchsorted(self.owner[order], np.arange(self.count))
        shortlist = np.concatenate([order[starts], order[starts + 1]])
        if self.band > 0:
            d = self._dtw(candidate, cdirs, shortlist)
        else:
            d = strict[shortlist]
        np.minimum.at(elastic, self.owner[shortlist], d)
        mask = ~self.tilted
        np.minimum.at(untilted, self.owner[mask], strict[mask])
        return elastic, untilted

    def _dtw(self, a, adirs, variants):
        """PathMath.MatchDistance with a warping band, for several variants at once."""
        n, band = self.n, self.band
        b = self.points[variants]
        bd = self.dirs[variants]
        k = len(variants)
        inf = np.inf
        previous = np.full((k, n), inf)
        for i in range(n):
            current = np.full((k, n), inf)
            for j in range(max(0, i - band), min(n, i + band + 1)):
                cost = (np.linalg.norm(a[i] - b[:, j], axis=1) + self.weight * np.linalg.norm(adirs[i] - bd[:, j], axis=1))
                if i == 0 and j == 0:
                    best = np.zeros(k)
                else:
                    best = np.full(k, inf)
                    if i > 0 and j > 0:
                        best = previous[:, j - 1]
                    if i > 0:
                        best = np.minimum(best, previous[:, j])
                    if j > 0:
                        best = np.minimum(best, current[:, j - 1])
                current[:, j] = cost + best
            previous = current
        return previous[:, n - 1] / n


def match_stroke(bank, raw_path, options):
    """Distances of one stroke to every template, for the whole path and each trimmed try.
    Returns (elastic[cuts, templates], untilted[cuts, templates], valid[cuts]); invalid = no extent."""
    cuts = trim_cuts(options)
    prepared = prepare(raw_path)
    elastic = np.full((len(cuts), bank.count), np.inf)
    untilted = np.full((len(cuts), bank.count), np.inf)
    valid = np.zeros(len(cuts), dtype=bool)
    if len(raw_path) < 2 or largest_extent(prepared) < 1e-3:
        return elastic, untilted, valid
    length = path_length(prepared)
    for c, (cut_start, cut_end) in enumerate(cuts):
        part = prepared if c == 0 else sub_path(prepared, cut_start * length, (1 - cut_end) * length)
        if largest_extent(part) < 1e-3:
            continue
        valid[c] = True
        elastic[c], untilted[c] = bank.match_part(part)
    return elastic, untilted, valid


def size_of(raw_path):
    """The size TemplateGestureRecognizer.IsTooSmall compares with MinSize: the bounding-box diagonal."""
    prepared = prepare(raw_path)
    return float(np.linalg.norm(prepared.max(axis=0) - prepared.min(axis=0))) if len(prepared) else 0.0


# ---------------------------------------------------------------- the decision (Classify)

def decide(elastic, untilted, valid, gestures, options, use, size=None):
    """GestureClassifier.Classify + the recognizer's MinSize check, from the per-template distances.

    elastic/untilted: [cuts, templates] (match_stroke); gestures: the gesture name of each template;
    use: a bool mask of the templates in this classifier. Returns (outcome, details): outcome is the
    spell's gesture, or '' when nothing is cast.
    """
    cuts = trim_cuts(options)
    names = [g for g in SPELLS if any(use[t] and gestures[t] == g for t in range(len(gestures)))]
    use_none = options.reject_margin is not None and any(use[t] and gestures[t] == NONE for t in range(len(gestures)))
    if not valid[0] or not names:
        return "", {"gesture": "", "confidence": 0.0}

    def scores(c, quick):
        dist = untilted[c] if quick else elastic[c]
        penalty = options.trim_penalty * (cuts[c][0] + cuts[c][1])
        out = {}
        for g in names + ([NONE] if use_none else []):
            mask = use & (np.array(gestures) == g)
            d = dist[mask].min()
            conf = min(1.0, max(0.0, 1.0 - d / max(1e-6, options.distance_scale * options.tol(g))))
            out[g] = max(0.0, conf - penalty)
        return out

    def result(c, quick=False):
        s = scores(c, quick)
        ranked = sorted(((v, -names.index(g), g) for g, v in s.items() if g != NONE), reverse=True)
        best_conf, _, best = ranked[0]
        runner = ranked[1][0] if len(ranked) > 1 else 0.0
        accepted = best_conf >= options.min_confidence and best_conf - runner >= options.min_margin
        if use_none and best_conf - s[NONE] < options.reject_margin:
            accepted = False
        return {"gesture": best, "confidence": best_conf, "accepted": accepted, "cut": cuts[c], "scores": s}

    best = result(0)
    if not best["accepted"] and len(cuts) > 1:
        estimates = [(result(c, quick=True)["confidence"], -c, c) for c in range(1, len(cuts)) if valid[c]]
        estimates.sort(key=lambda e: (-e[0], -e[1]))  # highest first; a tie keeps the earlier cut
        for _, _, c in estimates[:2]:
            r = result(c)
            if (r["accepted"] and not best["accepted"]) or (r["accepted"] == best["accepted"] and r["confidence"] > best["confidence"]):
                best = r
    if not best["accepted"]:
        return "", best
    minimum = options.min_size.get(best["gesture"], 0.0)
    if size is not None and minimum > 0 and size < minimum:
        best = dict(best, too_short=True)
        return "", best
    return best["gesture"], best
