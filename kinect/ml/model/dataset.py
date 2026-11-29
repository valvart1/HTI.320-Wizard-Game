"""Reading the labeled strokes (kinect/ml/data/strokes.jsonl) for training and evaluation."""
import json
from pathlib import Path

import numpy as np

from features import segment_from_frames, stroke_features

ML_DIR = Path(__file__).resolve().parent.parent
DATASET = ML_DIR / "data" / "strokes.jsonl"

# The classes the model tells apart. "none" = everything that is not a spell (raises, lowerings, ...).
CLASSES = ["none", "thrust", "circle", "zigzag", "swipe_up"]
SPELLS = CLASSES[1:]

# RecognizerOptions.MinSize: a match smaller than this (bounding-box diagonal of the prepared path,
# meters) fails with too_short in the bridge, whatever the classifier says.
MIN_SIZE = {"thrust": 0.17, "swipe_up": 0.22}


class Stroke:
    """One stroke of the dataset, with what the classifier needs and the fields the evaluation reports."""

    def __init__(self, row):
        self.id = row["id"]
        self.session = row["session"]
        self.session_id = row.get("session_id", "")
        self.class_session = row.get("class_session", "")   # "" for the first student's three sessions
        self.label = row["label"]
        self.y = CLASSES.index(row["label"])
        self.uncertain = row["uncertain"]
        self.parts = row["parts"]
        self.group = row["rep_group"]
        self.segmenter = row["segmenter"]
        self.recording_label = row["recording_label"]
        self.bridge = row["bridge"]
        self.bridge_gesture = row["bridge_gesture"]
        self.times, self.points = segment_from_frames(row["frames"])
        self.features = stroke_features(self.times, self.points)

    @property
    def classified(self):
        """The bridge only classifies strokes the segmenter completed (too_long / lost_tracking fail before)."""
        return self.segmenter == "completed" and self.features is not None

    @property
    def person(self):
        """The person for leave-one-person-out: 'old' for the first student's three sessions, else the class person
        (class-20261127/p01)."""
        return self.session_id if self.class_session else "old"

    @property
    def kind(self):
        """What a none stroke is, for the false-spell table: raise, lower, return, adjust, fidget, move, walk_out."""
        if self.label != "none":
            return self.label
        return self.parts.split("+")[0] if self.parts != "return+lower" else "return"


def fold_key(stroke, by="session"):
    """The cross-session fold of a stroke: its session, or with by="person" its person (Stroke.person)."""
    return stroke.session if by == "session" else stroke.person


def fold_name(key, by="session"):
    """The fold's name, the same in templates/protocol.py, evaluate.py and compare.py."""
    return f"test session {key}" if by == "session" else f"test person {key}"


def fold_keys(strokes, by="session"):
    """The fold keys in order: sessions by number; with by="person" 'old' first, then the class people."""
    return sorted({fold_key(s, by) for s in strokes}, key=lambda k: (isinstance(k, str) and k != "old", str(k).zfill(9)))


def load(path=DATASET):
    with open(path, encoding="utf-8") as f:
        return [Stroke(json.loads(line)) for line in f if line.strip()]


def feature_matrix(strokes):
    return np.vstack([s.features for s in strokes])
