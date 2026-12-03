"""Approach A (template matching): train and tune the bridge's template recognizer per fold, and run
the agreed evaluation protocol (ml/data/README.md, "Training and evaluating with it").

    kinect/ml/.venv/bin/python kinect/ml/templates/protocol.py [--strategy NAME ...] [--quick]
        [--dataset FILE] [--folds session|person] [--no-loro] [--jobs N]

Folds:
  - leave-one-session-out ("cross-session"): train on all other sessions, test on one, for every session
    (with sessions 1 and 2 only: train 1 / test 2 and train 2 / test 1). Each class person is one session
    (labeling/class_common.py), so with class recordings this is also leave one person out for them.
    --folds person: the first student's three sessions are one fold ("old"), each class person one fold:
    leave one PERSON out, nobody is ever tested with their own other sessions in training.
  - leave-one-repetition-out (LORO) on the pooled data: one rep_group held out at a time (slow with the class
    recordings: thousands of folds; --no-loro)
With class people the summary also gives the old sessions and the class people separately ("old sessions vs
class people").

In each fold, only the training strokes are used, for everything:
  1. Templates: the labeled spell strokes of the training fold (whole, or cut to the spell, see
     TEMPLATE KINDS below), optionally with the 15 built-in synthetic templates, optionally with the
     training fold's 'none' strokes as negative templates (GestureTemplates.NotASpell).
  2. Options (see STRATEGIES, "tune"): MinConfidence, MinMargin, the per-gesture Tolerance and (with
     negatives) RejectMargin, or only RejectMargin, are chosen by an inner leave-one-repetition-out on
     the training fold: every training stroke is classified with the templates of the OTHER training
     repetitions, and the setting with the best score (SCORE below) wins. Ties: the middle one of the
     tied settings, sorted from strict to lenient.
  3. Test: the held-out strokes are classified with the fold's templates and options.
No augmentation (the classifier's mirrored / tilted / spun template variants apply to the fold's own
templates only).

--final prints the options the same tuning picks with ALL strokes as training data (what ships).
--swipe-from-rest: as the bridge with that option (RecognizerOptions.SwipeFromRest): a decisive swipe up from
the hanging arm may be a swipe up although the 'none' templates veto it (outputs: <strategy>.swipe-from-rest.*).
--all-spell-templates: every spell stroke may be a template; without it, the spell strokes the shipped file leaves
out (make_templates.NO_SPELL_TEMPLATES) are no templates in any fold either (outputs: <strategy>.all-spell-templates.*).

A stroke the segmenter failed (lost_tracking, too_long) is never classified: a spell there is missed,
a 'none' there is no false spell. The uncertain stroke is reported separately, never used for templates.

Outputs: a summary on stdout; the full tables in ml/work/templates/<strategy>.md; every test stroke's
outcome and the chosen options in ml/work/templates/<strategy>.json.
"""
import argparse
import itertools
import json
import os
import time
from collections import Counter, defaultdict
from pathlib import Path

import numpy as np

import make_templates
import matcher
from matcher import NONE, SPELLS

ML_DIR = Path(__file__).resolve().parent.parent
DATASET = ML_DIR / "data" / "strokes.jsonl"
WORK = ML_DIR / "work" / "templates"

# SCORE used to pick the options on the training fold: a correct spell +1, a wrong spell -2, a false
# spell on a 'none' stroke -4. A missed spell costs nothing extra: missing beats casting the wrong thing.
WRONG_COST = 2
FALSE_COST = 4

# The grid the options are chosen from (the C# defaults are in it: 0.65, 0.1, tolerances 1.2/1.3/1.5/1).
MIN_CONFIDENCE = [0.35, 0.4, 0.45, 0.5, 0.55, 0.6, 0.65, 0.7, 0.75, 0.8, 0.85]
MIN_MARGIN = [0.0, 0.05, 0.1, 0.15, 0.2]
TOLERANCE = [0.8, 1.0, 1.2, 1.3, 1.5, 1.8]
REJECT_MARGIN = [-0.05, 0.0, 0.05, 0.1, 0.15, 0.2]

# WandBridge --swipe-from-rest (RecognizerOptions.SwipeFromRest*, TemplateGestureRecognizer.IsDecisiveSwipeUp):
# a movement that starts in the rest pose, ends at least this high, rises at least this much and reaches this
# speed (over SPEED_WINDOW seconds) is a swipe up if the templates find a good enough swipe up apart from the
# 'none' templates (the reject margin is skipped; MinConfidence and MinMargin still apply).
SWIPE_FROM_REST_MIN_END_Y = 0.35
SWIPE_FROM_REST_MIN_RISE = 1.0
SWIPE_FROM_REST_MIN_SPEED = 2.0
SPEED_WINDOW = 0.1

# The C# defaults (RecognizerOptions), used when a strategy does not tune a value.
# reject_margin: RecognizerOptions.RejectMargin, which only matters with 'none' templates.
DEFAULT_CHOICE = {"tolerance": {"thrust": 1.2, "circle": 1.3, "zigzag": 1.5, "swipe_up": 1.0},
                  "min_confidence": 0.65, "min_margin": 0.1, "reject_margin": 0.1}

# TEMPLATE KINDS: per labeled spell stroke "whole" = the whole movement (what 'WandBridge train' does),
# "cut" = the part the built-in templates find most like the labeled spell (the classifier's own
# lead-in / follow-through trimming), so a raise+zigzag+lower stroke gives a zigzag template.
# negatives: False = no 'none' templates, True = every training non-spell stroke is one, NO_PIECES = all but
# the zigzag pieces (parts of real zigzags the segmenter cut at a stop in a corner, data/README.md: as 'none'
# templates they may teach that two thirds of a zigzag is no spell).
# "tune": which options the inner LORO chooses: "" = none (the C# defaults), "all" = MinConfidence,
# MinMargin, the 4 tolerances (and RejectMargin with negatives), "reject" = only RejectMargin (the
# others stay at the C# defaults, so they can ship without changing how the built-in templates behave).
NO_PIECES = "no pieces"

# Spell strokes become templates as in the shipped file (make_templates.NO_SPELL_TEMPLATES leaves some out);
# --all-spell-templates sets this to True, to measure what those exclusions change.
ALL_SPELL_TEMPLATES = False

STRATEGIES = {
    # name: (built-in templates?, spell template kind, negatives?, tune)
    "shipped-recipe":      (True, "whole", False, ""),  # today's recipe: labeled strokes of the fold, default options
    "whole":               (True, "whole", False, "all"),
    "whole-only":          (False, "whole", False, "all"),
    "cut":                 (True, "cut", False, "all"),
    "cut-only":            (False, "cut", False, "all"),
    "whole+neg":           (True, "whole", True, "all"),
    "whole-only+neg":      (False, "whole", True, "all"),
    "cut+neg":             (True, "cut", True, "all"),
    "cut-only+neg":        (False, "cut", True, "all"),
    "whole+neg/reject":    (True, "whole", True, "reject"),
    "whole+neg-pieces/reject": (True, "whole", NO_PIECES, "reject"),
    "whole+neg/fixed":     (True, "whole", True, ""),       # the shipped file with the C# defaults, as the bridge runs it
    "whole-only+neg/reject": (False, "whole", True, "reject"),
}


# ---------------------------------------------------------------- data and the template bank

# --folds: "session" = one fold per session (every class person is a session), "person" = the first student's
# three sessions together in one fold, every class person in one fold.
FOLDS = "session"
JOBS = int(os.environ.get("WAND_JOBS", "-1"))  # processes for building the template bank (--jobs)


def fold_key(s, by=None):
    """The fold a stroke belongs to in the cross-session folds (see FOLDS)."""
    by = by or FOLDS
    if by == "session":
        return s["session"]
    return s["session_id"] if s.get("class_session") else "old"


def fold_name(key, by=None):
    """The fold's name, the same in protocol.py, model/evaluate.py and compare.py."""
    return f"test session {key}" if (by or FOLDS) == "session" else f"test person {key}"


def group_of(s):
    """'old' for the first student's sessions, 'class' for the class people (the two halves of the report)."""
    return "class" if s.get("class_session") else "old"


def load_strokes():
    strokes = [json.loads(line) for line in open(DATASET, encoding="utf-8")]
    for s in strokes:
        s["path"] = matcher.classifier_input(s)
        s["classified"] = s["segmenter"] == "completed" and len(s["path"]) >= 2
        s["swipe_from_rest"] = is_decisive_swipe_from_rest(s)
    return strokes


def is_decisive_swipe_from_rest(stroke):
    """Would --swipe-from-rest look at this stroke: it started in the rest pose (the bridge's quiet reason),
    and it ends clearly above the head, much higher than it started, after moving fast at some point?
    (TemplateGestureRecognizer.IsDecisiveSwipeUp; a joined record is never a movement from the rest pose.)"""
    if stroke["joined"] or stroke["quiet"] != "rest_pose" or stroke["segmenter"] != "completed":
        return False
    points, times = matcher.classifier_input(stroke, with_times=True)
    if len(points) < 2:
        return False
    peak, j = 0.0, 0
    for i in range(len(points)):
        while j < len(points) and times[j] - times[i] < SPEED_WINDOW - 1e-6:
            j += 1
        if j == len(points):
            break
        peak = max(peak, float(np.linalg.norm(points[j] - points[i])) / (times[j] - times[i]))
    return bool(points[-1][1] >= SWIPE_FROM_REST_MIN_END_Y and points[-1][1] - points[0][1] >= SWIPE_FROM_REST_MIN_RISE
                and peak >= SWIPE_FROM_REST_MIN_SPEED)


def none_category(s):
    """What a 'none' stroke is, for the false-spell table."""
    if s["recording_label"] in ("idle", "raise", "empty"):
        return s["recording_label"] + " recording"
    parts = s["parts"]
    if parts.startswith("return"):
        return "return"
    return parts.split("+")[0]


def choose_cuts(strokes, options):
    """For each usable spell stroke: the trim (cut_start, cut_end) at which the built-in templates rate
    it most like its labeled gesture (confidence minus the trim penalty, as the classifier scores it)."""
    builtin = matcher.default_templates()
    bank = matcher.TemplateBank(builtin, options)
    gestures = np.array([g for g, _ in builtin])
    cuts = matcher.trim_cuts(options)
    chosen = {}
    for s in strokes:
        if s["label"] == NONE or not s["classified"] or s["uncertain"]:
            continue
        elastic, _, valid = matcher.match_stroke(bank, s["path"], options)
        d = elastic[:, gestures == s["label"]].min(axis=1)
        conf = np.clip(1 - d / (options.distance_scale * options.tol(s["label"])), 0, 1)
        conf -= options.trim_penalty * np.array([a + b for a, b in cuts])
        conf[~valid] = -1
        chosen[s["id"]] = cuts[int(np.argmax(conf))]
    return chosen


def kinds_for(strategies):
    """The spell template kinds the strategies use ("whole", "cut"): the bank only needs those."""
    return sorted({STRATEGIES[name][1] for name in strategies})


def _match_chunk(bank, paths, options):
    return [matcher.match_stroke(bank, p, options) if p is not None else None for p in paths]


def build_bank(strokes, options, kinds=("cut", "whole")):
    """One template bank with every candidate template; a fold uses a subset (a mask).
    Returns the templates' info and the distance cache of every stroke to every template.
    kinds: the spell template kinds to make (a strategy with "whole" templates never needs the "cut" ones)."""
    cut_of = choose_cuts(strokes, options) if "cut" in kinds else {}
    info = []      # per template: kind, gesture, group (rep_group of its stroke, None for built-in), session
    templates = []
    for g, t in matcher.default_templates():
        info.append({"kind": "builtin", "gesture": g, "group": None, "session": None, "id": "builtin"})
        templates.append((g, t))
    for s in strokes:
        if not s["classified"] or s["uncertain"]:
            continue
        if s["label"] == NONE:
            made = [("neg", (0.0, 0.0))]
        else:
            made = [(k, c) for k, c in (("whole", (0.0, 0.0)), ("cut", cut_of.get(s["id"]))) if k in kinds]
        for kind, (a, b) in made:
            info.append({"kind": kind, "gesture": s["label"], "group": s["rep_group"], "session": s["session"],
                         "id": s["id"], "cut": (a, b), "piece": s["parts"].endswith("_piece")})
            templates.append((s["label"], matcher.make_template(s["path"], a, b)))

    bank = matcher.TemplateBank(templates, options)
    n_cuts = len(matcher.trim_cuts(options))
    elastic = np.full((len(strokes), n_cuts, len(templates)), np.inf, dtype=np.float32)
    untilted = np.full_like(elastic, np.inf)
    valid = np.zeros((len(strokes), n_cuts), dtype=bool)
    size = np.zeros(len(strokes))
    todo = [i for i, s in enumerate(strokes) if s["classified"]]
    if JOBS == 1 or len(todo) < 200:
        matches = [matcher.match_stroke(bank, strokes[i]["path"], options) for i in todo]
    else:
        # The same arithmetic in several processes (the class recordings make the bank 10-50 times bigger).
        from joblib import Parallel, delayed
        jobs = JOBS if JOBS > 0 else (os.cpu_count() or 1)
        chunks = [todo[k::jobs * 4] for k in range(jobs * 4)]
        done = Parallel(n_jobs=jobs)(delayed(_match_chunk)(bank, [strokes[i]["path"] for i in c], options) for c in chunks)
        by_index = {i: m for c, ms in zip(chunks, done) for i, m in zip(c, ms)}
        matches = [by_index[i] for i in todo]
    for i, m in zip(todo, matches):
        elastic[i], untilted[i], valid[i] = m
        size[i] = matcher.size_of(strokes[i]["path"])
    return info, templates, elastic, untilted, valid, size, cut_of


def cached_bank(strokes, options, kinds=("cut", "whole")):
    """build_bank, kept in ml/work/templates/bank.pkl (bank.<dataset>.pkl for another dataset) until the dataset
    or matcher.py changes. A saved bank with more template kinds than needed is used as it is."""
    import hashlib
    import pickle
    key = hashlib.sha1(b"bank v2" + DATASET.read_bytes() + (Path(__file__).parent / "matcher.py").read_bytes()
                       + repr(sorted(options.__dict__.items())).encode()).hexdigest()
    path = WORK / ("bank.pkl" if DATASET.name == "strokes.jsonl" else f"bank.{DATASET.stem}.pkl")
    if path.exists():
        with open(path, "rb") as f:
            saved = pickle.load(f)
        if saved["key"] == key and set(kinds) <= set(saved.get("kinds", ("cut", "whole"))):
            return saved["bank"]
    bank = build_bank(strokes, options, kinds)
    WORK.mkdir(parents=True, exist_ok=True)
    with open(path, "wb") as f:
        pickle.dump({"key": key, "bank": bank, "kinds": tuple(sorted(kinds))}, f)
    return bank


# ---------------------------------------------------------------- fast decisions for many settings

GESTURE_COLUMNS = SPELLS + [NONE]


class Decider:
    """GestureClassifier.Classify + MinSize, vectorized over strokes and threshold settings.
    swipe_from_rest: per stroke, True if --swipe-from-rest applies to it (is_decisive_swipe_from_rest); None = off."""

    def __init__(self, info, elastic, untilted, valid, size, options, swipe_from_rest=None):
        self.swipe_from_rest = swipe_from_rest
        self.gesture_of = np.array([GESTURE_COLUMNS.index(t["gesture"]) for t in info])
        self.elastic, self.untilted, self.valid, self.size = elastic, untilted, valid, size
        cuts = matcher.trim_cuts(options)
        self.penalty = options.trim_penalty * np.array([a + b for a, b in cuts], dtype=np.float32)
        self.scale = options.distance_scale
        self.min_size = np.array([options.min_size.get(g, 0.0) for g in SPELLS])

    def distances(self, strokes_idx, use):
        """Best distance per gesture [n, cuts, 5] (elastic and quick) for the given strokes; use is
        [templates] or [n, templates]."""
        e = self.elastic[strokes_idx]
        u = self.untilted[strokes_idx]
        use = use if use.ndim == 2 else np.broadcast_to(use, (len(strokes_idx), len(use)))
        de = np.full(e.shape[:2] + (5,), np.inf, dtype=np.float32)
        du = np.full_like(de, np.inf)
        for g in range(5):
            cols = use & (self.gesture_of == g)[None, :]
            if cols.any():
                de[:, :, g] = np.where(cols[:, None, :], e, np.inf).min(axis=2)
                du[:, :, g] = np.where(cols[:, None, :], u, np.inf).min(axis=2)
        return de, du

    def outcomes(self, idx, de, du, tolerance, min_conf, min_margin, reject_margin):
        """Outcome per stroke and threshold setting: -1 = no spell, else the SPELLS index.
        tolerance: 4 values; min_conf, min_margin, reject_margin: arrays of the same length K
        (reject_margin NaN = negatives off). Returns [K, n]."""
        tol = np.array(list(tolerance) + [1.0], dtype=np.float32)

        def conf(d):
            c = np.clip(1 - d / (self.scale * tol), 0, 1) - self.penalty[None, :, None]
            return np.maximum(c, 0)

        cf, cq = conf(de), conf(du)                       # [n, cuts, 5]
        spells = cf[:, :, :4]
        order = np.argsort(-spells, axis=2, kind="stable")
        best_g = order[:, :, 0]
        best = np.take_along_axis(spells, order[:, :, :1], axis=2)[:, :, 0]
        runner = np.take_along_axis(spells, order[:, :, 1:2], axis=2)[:, :, 0]
        none = cf[:, :, 4]
        # the quick estimate picks the 2 most promising cuts (stable: a tie keeps the earlier cut)
        estimate = np.where(self.valid[idx], cq[:, :, :4].max(axis=2), -np.inf)
        estimate[:, 0] = -np.inf
        picks = np.argsort(-estimate, axis=1, kind="stable")[:, :2]           # [n, 2]
        rows = np.arange(len(idx))[:, None]
        cand = np.concatenate([np.zeros((len(idx), 1), dtype=int), picks], axis=1)  # whole, pick1, pick2
        c_best, c_runner, c_none, c_g = best[rows, cand], runner[rows, cand], none[rows, cand], best_g[rows, cand]
        c_valid = self.valid[idx][rows, cand]

        K = len(min_conf)
        mc = np.asarray(min_conf, dtype=np.float32)[:, None, None]
        mm = np.asarray(min_margin, dtype=np.float32)[:, None, None]
        rm = np.asarray(reject_margin, dtype=np.float32)[:, None, None]
        acc = (c_best[None] >= mc) & (c_best[None] - c_runner[None] >= mm) & c_valid[None]
        acc &= np.isnan(rm) | (c_best[None] - c_none[None] >= rm)                # [K, n, 3]
        # Classify: start with the whole path, then each of the 2 picks may replace it
        chosen_acc = acc[:, :, 0].copy()
        chosen_conf = np.broadcast_to(c_best[None, :, 0], (K, len(idx))).copy()
        chosen_g = np.broadcast_to(c_g[None, :, 0], (K, len(idx))).copy()
        chosen_runner = np.broadcast_to(c_runner[None, :, 0], (K, len(idx))).copy()
        chosen_none = np.broadcast_to(c_none[None, :, 0], (K, len(idx))).copy()
        for k in (1, 2):
            a = acc[:, :, k]
            cb = c_best[None, :, k]
            ok = estimate[rows[:, 0], picks[:, k - 1]] > -np.inf          # a valid cut was picked
            replace = ok[None] & ~acc[:, :, 0]                             # only when the whole was not accepted
            replace &= (a & ~chosen_acc) | ((a == chosen_acc) & (cb > chosen_conf))
            chosen_acc = np.where(replace, a, chosen_acc)
            chosen_conf = np.where(replace, cb, chosen_conf)
            chosen_g = np.where(replace, c_g[None, :, k], chosen_g)
            chosen_runner = np.where(replace, c_runner[None, :, k], chosen_runner)
            chosen_none = np.where(replace, c_none[None, :, k], chosen_none)
        if self.swipe_from_rest is not None:
            # TemplateGestureRecognizer.ClassifyAlone: a rejected swipe up that only the 'none' templates vetoed
            would_accept = (chosen_conf >= mc[:, :, 0]) & (chosen_conf - chosen_runner >= mm[:, :, 0]) & (chosen_none > 0)
            chosen_acc |= self.swipe_from_rest[idx][None] & (chosen_g == SPELLS.index("swipe_up")) & would_accept
        out = np.where(chosen_acc, chosen_g, -1)
        too_small = (self.size[idx][None] < self.min_size[np.maximum(out, 0)]) & (out >= 0)
        out = np.where(too_small, -1, out)
        out = np.where(self.valid[idx][:, 0][None], out, -1)
        return out


def score(outcome, labels):
    """SCORE of outcomes [K, n] against labels [n] (SPELLS index, -1 = none)."""
    spell = labels >= 0
    correct = ((outcome == labels[None]) & spell[None]).sum(axis=1)
    wrong = ((outcome >= 0) & (outcome != labels[None]) & spell[None]).sum(axis=1)
    false = ((outcome >= 0) & ~spell[None]).sum(axis=1)
    return correct - WRONG_COST * wrong - FALSE_COST * false


def tune(decider, idx, use_per_stroke, labels, negatives, what):
    """Inner LORO on the training strokes idx: returns the chosen options (dict).
    what: "all" or "reject" (see STRATEGIES)."""
    de, du = decider.distances(idx, use_per_stroke)
    reject = REJECT_MARGIN if negatives else [np.nan]
    if what == "all":
        grid = list(itertools.product(MIN_CONFIDENCE, MIN_MARGIN, reject))
        tolerances = list(itertools.product(TOLERANCE, repeat=4))
    else:
        grid = [(DEFAULT_CHOICE["min_confidence"], DEFAULT_CHOICE["min_margin"], r) for r in reject]
        tolerances = [tuple(DEFAULT_CHOICE["tolerance"][g] for g in SPELLS)]
    mc = np.array([g[0] for g in grid])
    mm = np.array([g[1] for g in grid])
    rm = np.array([g[2] for g in grid])
    best, tied = None, []  # the best score so far and the settings that reach it
    for tol in tolerances:
        out = decider.outcomes(idx, de, du, tol, mc, mm, rm)
        sc = score(out, labels)
        top = int(sc.max())
        if best is None or top > best:
            best, tied = top, []
        if top == best:
            tied += [(top, tol, mc[k], mm[k], rm[k]) for k in np.flatnonzero(sc == top)]

    # Middle of the tied settings, sorted from strict to lenient. Strictness: the distance a spell may
    # be from its templates, summed over the gestures (smaller = stricter), then the margins (larger =
    # stricter).
    def leniency(r):
        _, tol, mc_, mm_, rm_ = r
        return (round(sum((1 - mc_) * t for t in tol), 6), -mm_, -(0 if np.isnan(rm_) else rm_))

    tied.sort(key=leniency)
    pick = tied[len(tied) // 2]
    return {"score": pick[0], "tolerance": dict(zip(SPELLS, pick[1])), "min_confidence": float(pick[2]),
            "min_margin": float(pick[3]), "reject_margin": None if np.isnan(pick[4]) else float(pick[4]),
            "tied": len(tied)}



# ---------------------------------------------------------------- folds

def template_mask(info, strategy, train_groups):
    builtin, kind, negatives, _ = STRATEGIES[strategy]
    mask = np.zeros(len(info), dtype=bool)
    for t, ti in enumerate(info):
        if ti["kind"] == "builtin":
            mask[t] = builtin
        elif ti["kind"] == "neg":
            mask[t] = bool(negatives) and ti["group"] in train_groups and not (negatives == NO_PIECES and ti["piece"])
        else:
            mask[t] = (ti["kind"] == kind and ti["group"] in train_groups
                       and (ALL_SPELL_TEMPLATES or make_templates.is_spell_template(ti["session"], ti["gesture"])))
    return mask


def run_fold(strokes, info, decider, strategy, train_groups, test_idx):
    _, _, negatives, tuned = STRATEGIES[strategy]
    mask = template_mask(info, strategy, train_groups)
    group_of = np.array([t["group"] for t in info], dtype=object)
    labels_all = np.array([SPELLS.index(s["label"]) if s["label"] != NONE else -1 for s in strokes])

    if tuned:
        train_idx = np.array([i for i, s in enumerate(strokes) if s["rep_group"] in train_groups and s["classified"]
                              and not s["uncertain"]])
        # inner LORO: each training stroke without the templates of its own repetition
        use = np.array([mask & (group_of != strokes[i]["rep_group"]) for i in train_idx])
        choice = tune(decider, train_idx, use, labels_all[train_idx], negatives, tuned)
    else:
        choice = dict(DEFAULT_CHOICE, reject_margin=DEFAULT_CHOICE["reject_margin"] if negatives else None)

    test_idx = np.array(test_idx)
    de, du = decider.distances(test_idx, mask)
    out = decider.outcomes(test_idx, de, du, [choice["tolerance"][g] for g in SPELLS], [choice["min_confidence"]],
                           [choice["min_margin"]], [np.nan if choice["reject_margin"] is None else choice["reject_margin"]])[0]
    return {int(i): (SPELLS[o] if o >= 0 else "") for i, o in zip(test_idx, out)}, choice


def final_options(strokes, info, decider, strategy):
    """The options to ship: the same tuning as in a fold, with ALL strokes as the training data."""
    groups = {s["rep_group"] for s in strokes}
    _, choice = run_fold(strokes, info, decider, strategy, groups, [0])
    return choice


def sessions_of(strokes):
    """The cross-session folds' keys (sessions; with --folds person: 'old' and the class people), in order."""
    return sorted({fold_key(s) for s in strokes}, key=lambda k: (isinstance(k, str) and k != "old", str(k).zfill(9)))


def cross_session(strokes, info, decider, strategy):
    """Leave one session (--folds person: one person) out: for every one, train on all the others and test on it."""
    outcome, choices = {}, {}
    for test in sessions_of(strokes):
        train_groups = {s["rep_group"] for s in strokes if fold_key(s) != test}
        test_idx = [i for i, s in enumerate(strokes) if fold_key(s) == test]
        o, choice = run_fold(strokes, info, decider, strategy, train_groups, test_idx)
        outcome.update(o)
        choices[fold_name(test)] = choice
    return outcome, choices


def loro(strokes, info, decider, strategy):
    outcome, choices = {}, []
    groups = sorted({s["rep_group"] for s in strokes})
    for g in groups:
        train_groups = set(groups) - {g}
        test_idx = [i for i, s in enumerate(strokes) if s["rep_group"] == g]
        o, choice = run_fold(strokes, info, decider, strategy, train_groups, test_idx)
        outcome.update(o)
        choices.append(choice)
    return outcome, choices


# ---------------------------------------------------------------- tables

def tally(strokes, outcome, sessions=None, group=None):
    """Per gesture: correct / wrong / missed; per none category: false spells / strokes (sessions: fold keys, None
    = all; group: 'old' or 'class', None = both)."""
    spells = {g: Counter() for g in SPELLS}
    false = defaultdict(lambda: {"n": 0, "false": 0, "ids": []})
    uncertain = []
    for i, s in enumerate(strokes):
        if sessions is not None and fold_key(s) not in sessions:
            continue
        if group is not None and group_of(s) != group:
            continue
        got = outcome.get(i, "")
        if s["uncertain"]:
            uncertain.append((s["id"], got))
            continue
        if s["label"] != NONE:
            c = spells[s["label"]]
            c["n"] += 1
            c["correct" if got == s["label"] else "wrong" if got else "missed"] += 1
        else:
            cat = none_category(s)
            false[cat]["n"] += 1
            if got:
                false[cat]["false"] += 1
                false[cat]["ids"].append(f"{s['id']}={got}")
    return spells, false, uncertain


def format_tally(spells, false, uncertain):
    lines = ["| gesture | n | correct | wrong spell | missed |", "|---|---|---|---|---|"]
    tot = Counter()
    for g in SPELLS:
        c = spells[g]
        lines.append(f"| {g} | {c['n']} | {c['correct']} | {c['wrong']} | {c['missed']} |")
        tot.update({k: c[k] for k in ("n", "correct", "wrong", "missed")})
    lines.append(f"| **all spells** | {tot['n']} | **{tot['correct']}** | {tot['wrong']} | {tot['missed']} |")
    lines.append("")
    lines.append("| non-spell stroke | n | false spells | which |")
    lines.append("|---|---|---|---|")
    nf = nn = 0
    for cat in sorted(false):
        c = false[cat]
        nf += c["false"]
        nn += c["n"]
        lines.append(f"| {cat} | {c['n']} | {c['false']} | {', '.join(c['ids'])} |")
    lines.append(f"| **all non-spell** | {nn} | **{nf}** | |")
    if uncertain:
        lines.append("")
        lines.append("uncertain (not counted): " + ", ".join(f"{i} -> {g or 'no spell'}" for i, g in uncertain))
    return "\n".join(lines)


def summary_row(strokes, outcome, sessions=None, group=None):
    spells, false, _ = tally(strokes, outcome, sessions, group)
    n = sum(spells[g]["n"] for g in SPELLS)
    correct = sum(spells[g]["correct"] for g in SPELLS)
    wrong = sum(spells[g]["wrong"] for g in SPELLS)
    nf = sum(c["false"] for c in false.values())
    per = " ".join(f"{g[:2]} {spells[g]['correct']}/{spells[g]['n']}" for g in SPELLS)
    return f"{correct}/{n} correct, {wrong} wrong, {nf} false  ({per})"


def swipe_from_rest_flags(strokes, on):
    """The Decider's swipe_from_rest argument: per stroke, does --swipe-from-rest apply (None if it is off)."""
    return np.array([s["swipe_from_rest"] for s in strokes]) if on else None


def result_name(strategy, swipe_from_rest=False):
    """The file name (without .json / .md) of a strategy's results in ml/work/templates."""
    return (strategy.replace("/", "_") + (".all-spell-templates" if ALL_SPELL_TEMPLATES else "")
            + (".swipe-from-rest" if swipe_from_rest else "")
            + (f".{DATASET.stem}" if DATASET.name != "strokes.jsonl" else "")   # e.g. .strokes.irtip
            + (".person" if FOLDS == "person" else ""))


def main():
    global ALL_SPELL_TEMPLATES, DATASET, FOLDS, JOBS
    parser = argparse.ArgumentParser()
    parser.add_argument("--strategy", nargs="*", default=list(STRATEGIES))
    parser.add_argument("--no-loro", action="store_true", help="only the cross-session folds")
    parser.add_argument("--final", action="store_true", help="only print the options tuned on all strokes")
    parser.add_argument("--swipe-from-rest", action="store_true", help="as the bridge with --swipe-from-rest")
    parser.add_argument("--all-spell-templates", action="store_true",
                        help="every spell stroke may be a template (ignore make_templates.NO_SPELL_TEMPLATES)")
    parser.add_argument("--dataset", default=str(DATASET), help="the labeled strokes (default: data/strokes.jsonl)")
    parser.add_argument("--folds", choices=["session", "person"], default="session",
                        help="cross-session folds: one per session (default) or one per person (the first student = 'old')")
    parser.add_argument("--jobs", type=int, default=JOBS, help="processes for building the template bank")
    args = parser.parse_args()
    ALL_SPELL_TEMPLATES = args.all_spell_templates
    DATASET, FOLDS, JOBS = Path(args.dataset), args.folds, args.jobs
    unknown = [name for name in args.strategy if name not in STRATEGIES]
    if unknown:
        parser.error(f"unknown strategy {unknown}; choose from: {', '.join(STRATEGIES)}")

    t0 = time.time()
    options = matcher.Options()
    strokes = load_strokes()
    info, templates, elastic, untilted, valid, size, cut_of = cached_bank(strokes, options, kinds_for(args.strategy))
    print(f"template bank: {len(templates)} templates ({time.time() - t0:.0f} s)")
    decider = Decider(info, elastic, untilted, valid, size, options, swipe_from_rest_flags(strokes, args.swipe_from_rest))
    WORK.mkdir(parents=True, exist_ok=True)

    if args.final:
        for strategy in args.strategy:
            print(f"{strategy}: tuned on all strokes: {json.dumps(final_options(strokes, info, decider, strategy))}")
        return

    has_class = any(group_of(s) == "class" for s in strokes)
    n_groups = len({s["rep_group"] for s in strokes})
    if not args.no_loro and n_groups > 400:
        print(f"note: LORO has {n_groups} folds here (slow, especially with a tuned strategy); --no-loro skips it")
    what = "session" if FOLDS == "session" else "person"
    for strategy in args.strategy:
        t1 = time.time()
        xs, xs_choices = cross_session(strokes, info, decider, strategy)
        print(f"\n=== {strategy}   ({STRATEGIES[strategy]})")
        for k in sessions_of(strokes):
            print(f"leave out {what} {k} (train on the others): {summary_row(strokes, xs, (k,))}")
        print(f"all {what}s held out in turn:    {summary_row(strokes, xs)}")
        if has_class:
            print(f"   old sessions (first student):  {summary_row(strokes, xs, group='old')}")
            print(f"   class people:                  {summary_row(strokes, xs, group='class')}")
        for name, c in xs_choices.items():
            print(f"   options {name}: {json.dumps(c)}")
        result = {"strategy": strategy, "cross_session": {strokes[i]["id"]: g for i, g in xs.items()},
                  "cross_session_options": xs_choices}
        if not args.no_loro:
            lo, lo_choices = loro(strokes, info, decider, strategy)
            print(f"LORO pooled:                      {summary_row(strokes, lo)}")
            mcs = Counter(c["min_confidence"] for c in lo_choices)
            print(f"   LORO MinConfidence chosen: {dict(sorted(mcs.items()))}")
            result["loro"] = {strokes[i]["id"]: g for i, g in lo.items()}
            result["loro_options"] = lo_choices
        print(f"   ({time.time() - t1:.0f} s)")
        name = result_name(strategy, args.swipe_from_rest)
        with open(WORK / (name + ".json"), "w", encoding="utf-8") as f:
            json.dump(result, f, indent=1)
        tables = [f"# {strategy} {STRATEGIES[strategy]}" + (", --swipe-from-rest" if args.swipe_from_rest else "")
                  + (", --all-spell-templates" if ALL_SPELL_TEMPLATES else "")
                  + (f", {DATASET.name}" if DATASET.name != "strokes.jsonl" else "")
                  + (", --folds person" if FOLDS == "person" else ""), ""]
        for k in sessions_of(strokes):
            tables += [f"## Leave {what} {k} out: train on the other {what}s, test on {what} {k}", "",
                       format_tally(*tally(strokes, xs, (k,))), ""]
        if has_class:
            tables += [f"## Leave one {what} out: the old sessions (first student) together", "",
                       format_tally(*tally(strokes, xs, group="old")), ""]
            tables += [f"## Leave one {what} out: the class people together", "",
                       format_tally(*tally(strokes, xs, group="class")), ""]
        tables += [f"## Leave one {what} out, all {what}s together", "", format_tally(*tally(strokes, xs)), ""]
        if not args.no_loro:
            folds = len({s["rep_group"] for s in strokes})
            tables += [f"## Leave-one-repetition-out, pooled ({folds} folds)", "", format_tally(*tally(strokes, lo)), ""]
        (WORK / (name + ".md")).write_text("\n".join(tables), encoding="utf-8")


if __name__ == "__main__":
    main()
