# Approach B: the trained stroke classifier (`--classifier ml`)

This file is the detailed write-up of approach B, written by the workstream that built it. The overall
comparison, the decision (the bridge default is `combined`: the templates with a veto model trained
exactly like this one, see `train_veto.py`) and how to retrain everything are in [`../README.md`](../README.md).

A small neural network that names a finished movement (none, thrust, circle, zigzag, swipe_up) instead
of the template matcher. Only the step "which spell is this movement?" changes: the bridge's segmenter,
the quiet casts (rest pose, follow-through), the minimum spell size (`too_short`) and the messages are
the same. It is trained here in Python and shipped as a text file of numbers
(`src/WandBridge/models/gesture-mlp.txt`); the bridge computes it in plain C# (`src/Wand.Gestures/Ml`,
no packages). It is not the default (see `../README.md`, "The decision"); try it with
`WandBridge eval recordings\real\*.rec --classifier ml` or `WandBridge run --classifier ml`.

```bash
cd kinect/ml/model
../.venv/bin/python evaluate.py                 # the agreed protocol (about 1 min on 10 cores), tables below
../.venv/bin/python evaluate.py --bridge-baseline   # the same tables for the dataset's bridge_* fields (templates of session 1)
../.venv/bin/python train_final.py              # train on all strokes, write the model and the C# check file
../.venv/bin/python train_veto.py               # the veto model of the default classifier (same recipe + synthetic strokes)
# then rebuild and test (the check file is used by the C# test), and copy the bridge as usual:
kinect/tools/remote-build.sh <workspace> test Wand.slnx -c Release
```

Everything is deterministic (fixed seeds): running a script again gives the same numbers and files.

## How it works

1. **Input: what the bridge's classifier gets.** The tracked wand-tip positions of the movement, with
   short gaps filled in at 1/30 s steps, as the Segmenter does (`features.segment_from_frames`), and their
   times. Movements the segmenter fails (`too_long`, `lost_tracking`) are never classified, in the
   bridge or here.
2. **Features** (`features.py`, 80 numbers). The path is cleaned up like the template matcher does it
   (smoothed, jitter at the ends removed). Then:
   - absolute, in meters (not normalised): start and end point, how far it went, bounding box, lowest
     and highest point, path length, closedness;
   - turns back in x, y, z; winding around in the front plane (a circle: about once); total turning;
   - share of the path going up, down, toward the screen, back, sideways: the direction of travel, so a
     return stroke (a spell played backwards) looks different from the spell;
   - how far the wand went toward the screen *in front of the chest* (above y = -0.45 m) and up *above
     the shoulders* (above y = 0): a thrust and a swipe up do this, an arm raise does not;
   - duration, mean and peak speed;
   - the shape: 16 points evenly spaced along the path, centred and scaled to size 1.
3. **Model.** scikit-learn: logistic regression (C = 0.1, 1) and a one-hidden-layer MLP (16 units,
   alpha 0.1; 32 units, alpha 1), 5 classes, features standardised. The shipped one is the MLP with 16
   hidden units: 80 x 16 + 16 x 5 weights.
4. **Decision** (`models.decide`, `MlStrokeClassifier`): the most likely spell is cast if it is more
   likely than "none" and its probability is at least the threshold; then the bridge's minimum size
   rule (thrust 17 cm, swipe up 22 cm) still applies.
5. **Choosing model and threshold on the training strokes only** (`models.select`). Inner
   cross-validation: leave one session out if the training strokes come from both sessions, else 5
   folds of whole repetitions. For each candidate model and each threshold 0.30-0.95 it counts
   *correct spells - 3 x (false + wrong spells)* on the inner test folds, and takes the best (one spell
   the player did not make costs as much as three missed ones). This runs inside every evaluation fold.
6. **Augmentation, on the training strokes of each fold only** (`augment.py`; about 11 new strokes per
   real one): small rotations (+-10 degrees turn, +-7 tilt), scale 0.85-1.15, a shift of the whole stroke
   (+-5 cm sideways and in depth, +-8 cm up/down), 3 mm noise, faster/slower and uneven timing, mirrored
   left/right about the stroke's own centre (a circle the other way round, a zigzag from the other side);
   spells with a real arm raise in front and/or a real lowering after them, taken from the same training
   fold and bent to join (the segmenter cuts "raise+zigzag+lower" as one stroke); spells without part of
   their own lead-in or follow-through (only where the label says there is one); swipe ups and thrusts
   played backwards as "none" (return strokes); and arm raises bent to end at another ready position in
   front of the chest, as "none".

## Results: the agreed protocol

Model and threshold were chosen inside each fold on its training strokes (see 5.). "Missed" = no cast
or `cast_fail`. The uncertain stroke `circle_192319/8` is left out of the tables (the segmenter fails it
with `too_long`, so no classifier can cast it). `evaluate.py` writes the per-stroke results (probabilities,
chosen model and threshold) to `work/eval_<variant>.jsonl`.

Summary (spells correct / wrong spell / missed; false spells on the non-spell strokes):

| | train 1, test 2 | train 2, test 1 | pooled leave-one-repetition-out |
|---|---|---|---|
| **ML, as shipped (augmented)** | **26/34, 0 wrong, 8 missed; 0 of 42 false** | **20/22, 0 wrong, 2 missed; 1 of 27 false** | **54/56, 1 wrong, 1 missed; 1 of 69 false** |
| templates as shipped before this work (trained on session 1) | 15/34, 0 wrong, 19 missed; 3 of 42 false | not measured here | not measured here |

The template row is the current bridge (the dataset's `bridge_*` fields, `evaluate.py --bridge-baseline`; the templates as shipped *now* were evaluated with the same protocol in `../templates/README.md` and `../README.md`).
Its own leave-one-out on session 1 was 19/22 with no false spells (src/WandBridge/README.md).

**Train on session 1, test on session 2** (chosen: logistic regression C = 1, threshold 0.9):

| gesture | strokes | correct | wrong spell | missed |
|---|---|---|---|---|
| thrust | 10 | 7 | 0 | 3 |
| circle | 7 | 5 | 0 | 2 |
| zigzag | 9 | 9 | 0 | 0 |
| swipe_up | 8 | 5 | 0 | 3 |
| all spells | 34 | 26 | 0 | 8 |

| non-spell stroke | strokes | false spells |
|---|---|---|
| raise | 8 | 0 |
| lower | 14 | 0 |
| return | 13 | 0 |
| adjust | 3 | 0 |
| fidget | 3 | 0 |
| move | 1 | 0 |
| all non-spell | 42 | 0 |

All 8 misses are classified and rejected: the threshold chosen inside session 1 (0.9) is high for
session 2's style. 6 of them had the right spell at 0.70-0.88. Two would have been wrong spells at
a lower threshold (`circle_192319/2` thrust 0.55, `swipe_up_192319/4` thrust 0.80). `thrust_192319/14`
(raise+thrust) was "none" 0.65.

**Train on session 2, test on session 1** (chosen: MLP 32 units, threshold 0.45):

| gesture | strokes | correct | wrong spell | missed |
|---|---|---|---|---|
| thrust | 6 | 5 | 0 | 1 |
| circle | 5 | 5 | 0 | 0 |
| zigzag | 5 | 5 | 0 | 0 |
| swipe_up | 6 | 5 | 0 | 1 |
| all spells | 22 | 20 | 0 | 2 |

| non-spell stroke | strokes | false spells |
|---|---|---|
| raise | 7 | 1 (`idle_162804/0` swipe_up) |
| lower | 15 | 0 |
| return | 1 | 0 |
| fidget | 2 | 0 |
| walk_out | 2 | 0 |
| all non-spell | 27 | 1 |

The missed thrust is `thrust_162804/6`, which the segmenter fails (`lost_tracking`): never classified.
The missed swipe up `swipe_up_162804/10` was "none" 0.51, swipe_up 0.43.

**Pooled leave-one-repetition-out** (83 folds; chosen per fold: MLP 16 units in 41, logistic regression
in 26, MLP 32 units in 16; thresholds 0.35-0.75, most often 0.55):

| gesture | strokes | correct | wrong spell | missed |
|---|---|---|---|---|
| thrust | 16 | 15 | 0 | 1 |
| circle | 12 | 12 | 0 | 0 |
| zigzag | 14 | 14 | 0 | 0 |
| swipe_up | 14 | 13 | 1 (thrust) | 0 |
| all spells | 56 | 54 | 1 | 1 |

| non-spell stroke | strokes | false spells |
|---|---|---|
| raise | 15 | 1 (`idle_162804/0` swipe_up) |
| lower | 29 | 0 |
| return | 14 | 0 |
| adjust | 3 | 0 |
| fidget | 5 | 0 |
| move | 1 | 0 |
| walk_out | 2 | 0 |
| all non-spell | 69 | 1 |

The missed thrust is again `thrust_162804/6` (`lost_tracking`). The wrong spell is
`swipe_up_192319/4` (swipe_up+return, 2.7 s), taken for a thrust (0.67).

**The one false spell** in both directions is `idle_162804/0`: in the idle recording the student raised
the arm from hanging *above the head* ("raised above the head" in the review). That is the same movement
as session 1's raise+swipe_up strokes, so a levitate there is hard to avoid from the path alone. The
templates do not cast it (swipe_up 0.53, under their 0.65). The three arm raises the templates turn into
levitate (`idle_192319/1`, `raise_192319/1`, `/11`) are not cast by the model in any fold.

## What the augmentation and the synthetic strokes bring

The same protocol with one thing changed (`evaluate.py --no-augment`, `--synthetic FILE`,
`--no-ready-raises`):

| | train 1, test 2 | train 2, test 1 | pooled LORO |
|---|---|---|---|
| as shipped | 26/34, 0 wrong; 0 false | 20/22, 0 wrong; 1 false | 54/56, 1 wrong; 1 false |
| no augmentation | 17/34, 0 wrong; 0 false | 1/22, 0 wrong; 3 false | 43/56, 1 wrong; 0 false |
| + 119 synthetic strokes | 32/34, 0 wrong; **3 false** | 5/22, 0 wrong; 0 false | 54/56, 1 wrong; 2 false |
| without the "raise to another ready position" strokes | 29/34, 0 wrong; 0 false | 14/22, 0 wrong; **6 false** | 52/56, 0 wrong; 1 false |

- **The ready-position raises** stop session 1's raises forward to the chest from becoming thrusts
  when training on session 2 (6 false spells without them, 1 with them).
- **Augmentation is what makes it work across sessions.** Without it, a model trained on one session
  (22 or 35 spells) is either unsure about everything in the other session or, trained on session 2,
  turns session 1's arm raises into spells.
- **Synthetic strokes do not help**: 3 more false spells (a return stroke, a fidget and a move in session 2 became thrust / zigzag), one more in LORO, and train 2 / test 1 drops to 5/22 because the threshold chosen with them is 0.9. They were made with `WandBridge synth` (24 recordings,
  4 gestures x 6 seeds x 5 repetitions) and cut with `WandBridge segments`, exactly like the real
  strokes, and added to every training fold. GestureSynth's gestures are small and quick (a 0.4 m circle,
  a 0.45 m swipe from the chest) and look little like this player's (1-1.4 m arcs, raised from the
  hanging arm), so they mostly change what the threshold selection sees. They are not used for the
  shipped model.
- **How the features and augmentations came about (honesty note).** Model and threshold are always
  chosen inside the folds. The *design* was not: with only two sessions, looking at any error means
  looking at the test data. The first version (jitter, composites, crops, reversed strokes; no zone
  features, no ready-position raises) gave, during development, 27/34 with 2 wrong and 0 false (train 1, test 2) and 18/22
  with 1 wrong and **5 false** (train 2, test 1): session 1's four arm raises forward to the chest
  before the circles became thrusts, because session 2 has no such raise. Two changes followed, both
  general rather than tuned: the zone features (toward the screen in front of the chest, up above the
  shoulders), and raises to other ready positions as "none" (players hold the wand ready at different
  places; the box covers both sessions' ready positions and a circle's start). With the zone features
  alone it was 29/34, 0 false and 14/22, 6 false; with both, the table above. Treat the numbers as
  optimistic for a new player until new recordings (other players) confirm them.

## Three sessions (19 November 2026)

With session 3 (paper wand) the protocol has three cross-session folds and 152 LORO folds; the recipe did
not change. `evaluate.py` (this model) and `evaluate.py --synthetic ../data/synthetic_strokes.jsonl` (the
recipe of the default classifier's veto, `train_veto.py`), as classifiers on their own:

| | test session 1 (train 2, 3) | test session 2 (train 1, 3) | test session 3 (train 1, 2) | LORO |
|---|---|---|---|---|
| ml (`gesture-mlp.txt`) | 20/22, 1 false | 32/34 (2 wrong), 2 false | 42/48, 3 false | 102/104, 2 false |
| veto recipe (+ synthetic strokes) | 17/22, 1 false | 31/34, 1 false | 40/48, 27 false | 93/104, 1 false |

- ml: the false spells are `idle_162804/0` (a raise above the head -> swipe up), `idle_192319/0` and `/5`
  (-> circle, zigzag) and, cross-session, 3 zigzag pieces of session 3 taken for a zigzag (an early
  lightning rather than a wrong spell). The two wrong spells are session 2 thrusts raised from the hanging
  arm, taken for swipe ups. Chosen on the training strokes: MLP 16 (threshold 0.9) / logistic regression C = 1
  (0.4) / MLP 16 (0.55).
- The veto recipe trained on sessions 1 and 2 calls 23 of session 3's 26 zigzag pieces a zigzag, and 4 other
  small movements spells: it has not seen small, careful movements of a real player. As a veto this does no
  harm (it can only remove spells), and in the combination it removed 2 of session 3's 11 swipe ups
  cross-session and no spell in any other fold (`../README.md`, "Retraining on all three sessions").
- The shipped files (`train_final.py`, `train_veto.py`, all 247 usable strokes): this model is an MLP with 16
  hidden units, threshold 0.45; the veto an MLP with 32 hidden units (before: a logistic regression).

## The C# inference gives the same numbers as Python

`train_final.py` writes `src/Wand.Gestures.Tests/TestData/gesture-mlp-check.jsonl`: for every one of the
257 records (126 before session 3) the classifier's input (times, and the points as the float32 values the
bridge's `Vec3` holds), the 80 features and the 5 probabilities, computed with a numpy forward pass of the
*written file* (which equals scikit-learn's `predict_proba` to 1e-15). The C# test
`MlStrokeClassifierTests.ShippedModel_GivesThePythonProbabilitiesOnEveryDatasetStroke` recomputes all of it
(required: probabilities within 1e-4, features within the 12 digits the file keeps; with the first model the
largest differences were 1.7e-15 and 4.5e-12) and must give the same gesture and accept/reject on every
record. The two feature implementations must be changed together (both files say so); a model trained with
other feature names is refused when loaded.

End to end (checked with the first model, sessions 1 and 2), `WandBridge segments recordings\real\*.rec
--classifier ml` agreed with the Python decisions on all 126 strokes (its confidences to 0.0005, the 3
decimals it prints), and `WandBridge eval --classifier ml` on the 13 recordings of that time cast the 55
spells the segmenter completes and nothing else. These are the model's own training data, so this checks
the integration, not the accuracy.

## Limits and open points

- **One player, three sessions.** All numbers come from one student. The sessions already differ a lot
  (ready position 20 cm higher in session 2, different swipe up), and the threshold chosen inside one
  session was too strict for the other (train 1, test 2: 8 misses, all rejected by the threshold).
- **Specialised to this player's large gestures.** On GestureSynth's small synthetic gestures the shipped
  model casts only the thrust (circle, zigzag and swipe up: `cast_fail`), while the templates recognize
  them. A new player with small gestures will probably get many misses. Record other players and
  retrain before shipping it as the default.
- **Raising the arm above the head looks like a swipe up** to any path-based classifier; the model
  learned the difference only from the strokes in the dataset.
- The quiet-cast rules (rest pose, follow-through) and the minimum size apply as with the templates.
  The model never sees twitches under 12 cm or movements the segmenter fails.
- Retrain (`train_final.py`) whenever the dataset, the segmenter or the wand filter changes, then rebuild
  and run the tests; the check file and the model must always be written together.
