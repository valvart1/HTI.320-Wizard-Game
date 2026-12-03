"""The candidate models, fitting with augmentation, and the decision rule (threshold + bridge rules).

Model and threshold are always chosen on the TRAINING strokes only (`select`), with an inner
cross-validation, so the evaluation in evaluate.py stays honest.
"""
import warnings
from dataclasses import dataclass, field

import numpy as np
from sklearn.exceptions import ConvergenceWarning
from sklearn.linear_model import LogisticRegression
from sklearn.model_selection import GroupKFold
from sklearn.neural_network import MLPClassifier
from sklearn.preprocessing import StandardScaler

from augment import augment_fold
from dataset import CLASSES, MIN_SIZE
from features import FEATURE_NAMES, stroke_features

# More sessions than this in the training strokes (the class people are sessions too): the inner model choice
# uses 5 folds of whole sessions instead of leaving out each session in turn (inner_folds).
MAX_SESSION_FOLDS = 5

# Thresholds tried for "probability of the best spell" (below it the stroke is no spell).
THRESHOLDS = [round(0.30 + 0.05 * i, 2) for i in range(14)]  # 0.30 ... 0.95

# How bad a false or wrong spell is compared with a missed one, when choosing model and threshold:
# one spell the player did not make costs as much as three missed spells.
FALSE_SPELL_COST = 3.0

SIZE_INDEX = [FEATURE_NAMES.index(n) for n in ("size_x", "size_y", "size_z")]


@dataclass(frozen=True)
class Candidate:
    name: str
    kind: str              # "mlp" or "logreg"
    hidden: tuple = ()     # MLP hidden layer sizes
    alpha: float = 1e-2    # MLP L2 penalty
    c: float = 1.0         # logistic regression: inverse regularisation strength

    def make(self, seed):
        if self.kind == "mlp":
            return MLPClassifier(self.hidden, activation="relu", alpha=self.alpha, max_iter=600,
                                 random_state=seed, tol=1e-5)
        return LogisticRegression(C=self.c, max_iter=5000)


CANDIDATES = [
    Candidate("logreg C=0.1", "logreg", c=0.1),
    Candidate("logreg C=1", "logreg", c=1.0),
    Candidate("mlp 16 a=0.1", "mlp", hidden=(16,), alpha=0.1),
    Candidate("mlp 32 a=1", "mlp", hidden=(32,), alpha=1.0),
]


@dataclass
class Model:
    candidate: Candidate
    scaler: StandardScaler
    net: object
    threshold: float = 0.5
    info: dict = field(default_factory=dict)

    def proba(self, features):
        """Class probabilities (columns in CLASSES order) for a feature matrix."""
        return self.net.predict_proba(self.scaler.transform(features))


def training_set(strokes, seed, augment=True, extra=None):
    """Feature matrix and labels for training: the usable strokes, their augmentations, extra strokes."""
    usable = [s for s in strokes if s.classified and not s.uncertain]
    xs = [s.features for s in usable]
    ys = [s.y for s in usable]
    if augment:
        rng = np.random.default_rng(seed)
        for t, p, y in augment_fold(usable, rng):
            f = stroke_features(t, p)
            if f is not None:
                xs.append(f)
                ys.append(y)
    for t, p, y in extra or []:
        f = stroke_features(t, p)
        if f is not None:
            xs.append(f)
            ys.append(y)
    return np.vstack(xs), np.array(ys)


def fit(candidate, strokes, seed=0, augment=True, extra=None):
    x, y = training_set(strokes, seed, augment, extra)
    scaler = StandardScaler().fit(x)
    scaler.scale_[scaler.scale_ < 1e-9] = 1.0  # a constant feature stays 0 after scaling
    net = candidate.make(seed)
    with warnings.catch_warnings():
        warnings.simplefilter("ignore", ConvergenceWarning)
        net.fit(scaler.transform(x), y)
    return Model(candidate, scaler, net, info={"training_rows": len(y)})


# ----------------------------------------------------------------------------------------------
# What the bridge does with the probabilities


def decide(stroke, probabilities, threshold):
    """The spell the bridge casts for this stroke, or None.

    No spell if the segmenter did not complete the stroke (it is never classified), if "none" is the
    most likely class, if the best spell is less likely than `threshold`, or if the stroke is smaller
    than the spell's minimum size (RecognizerOptions.MinSize: the recognizer sends too_short).
    """
    if not stroke.classified or probabilities is None:
        return None
    best = int(np.argmax(probabilities))
    if best == 0 or probabilities[best] < threshold:
        return None
    spell = CLASSES[best]
    diagonal = float(np.linalg.norm(stroke.features[SIZE_INDEX]))
    if spell in MIN_SIZE and diagonal < MIN_SIZE[spell]:
        return None
    return spell


def utility(strokes, probabilities, threshold):
    """correct spells - FALSE_SPELL_COST * (false + wrong spells): what the selection maximises."""
    correct = bad = 0
    for s, p in zip(strokes, probabilities):
        cast = decide(s, p, threshold)
        if cast is None:
            continue
        if cast == s.label:
            correct += 1
        else:
            bad += 1
    return correct - FALSE_SPELL_COST * bad


# ----------------------------------------------------------------------------------------------
# Choosing model and threshold on training strokes only


def inner_folds(strokes):
    """Inner cross-validation folds (lists of indices) within the training strokes.

    Several sessions: leave one session out (the model must work for a style it was not trained on); with
    more than MAX_SESSION_FOLDS sessions (the class people are sessions too) 5 folds of whole sessions instead,
    so the choice stays quick. One session: 5 folds of whole repetitions (rep_group), so a spell is never
    tested with its own raise or return stroke in training.
    """
    sessions = sorted({s.session for s in strokes})
    idx = np.arange(len(strokes))
    if len(sessions) > MAX_SESSION_FOLDS:
        return list(GroupKFold(n_splits=5).split(idx, groups=[s.session for s in strokes]))
    if len(sessions) > 1:
        return [(idx[[s.session != k for s in strokes]], idx[[s.session == k for s in strokes]]) for k in sessions]
    groups = [s.group for s in strokes]
    return list(GroupKFold(n_splits=5).split(idx, groups=groups))


def out_of_fold(candidate, strokes, seed=0, augment=True, extra=None, jobs=1):
    """Inner-CV probabilities for every training stroke (None for strokes the bridge never classifies).
    jobs > 1 (or -1): the inner folds are fitted in parallel processes (the same models, only faster)."""
    probs = [None] * len(strokes)
    splits = inner_folds(strokes)
    if jobs != 1:
        from joblib import Parallel, delayed
        models = Parallel(n_jobs=jobs)(delayed(fit)(candidate, [strokes[i] for i in train_idx], seed, augment, extra)
                                       for train_idx, _ in splits)
    else:
        models = None
    for k, (train_idx, test_idx) in enumerate(splits):
        model = models[k] if models else fit(candidate, [strokes[i] for i in train_idx], seed, augment, extra)
        test = [strokes[i] for i in test_idx if strokes[i].classified]
        if test:
            p = model.proba(np.vstack([s.features for s in test]))
            k = 0
            for i in test_idx:
                if strokes[i].classified:
                    probs[i] = p[k]
                    k += 1
    return probs


def best_threshold(strokes, probs):
    """The threshold with the highest utility; if several tie, the middle one of them."""
    scores = [utility(strokes, probs, t) for t in THRESHOLDS]
    best = max(scores)
    tied = [t for t, sc in zip(THRESHOLDS, scores) if sc == best]
    middle = tied[len(tied) // 2]
    return middle, best


def select(strokes, candidates=CANDIDATES, seed=0, augment=True, extra=None, jobs=1):
    """(candidate, threshold, report) chosen by inner cross-validation on these (training) strokes."""
    report = []
    best = None
    for c in candidates:
        probs = out_of_fold(c, strokes, seed, augment, extra, jobs)
        threshold, score = best_threshold(strokes, probs)
        report.append((c.name, threshold, score))
        if best is None or score > best[2]:
            best = (c, threshold, score)
    return best[0], best[1], report


def train(strokes, candidates=CANDIDATES, seed=0, augment=True, extra=None, jobs=1):
    """Chooses model and threshold on `strokes` (inner CV), then fits that model on all of them.
    jobs: processes for the inner folds (train_final.py / train_veto.py; evaluate.py parallelizes its folds)."""
    candidate, threshold, report = select(strokes, candidates, seed, augment, extra, jobs)
    model = fit(candidate, strokes, seed, augment, extra)
    model.threshold = threshold
    model.info["selection"] = report
    return model
