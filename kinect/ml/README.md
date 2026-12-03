# Machine learning on the wand strokes: which classifier names the spells

The bridge cuts the wand's path into movements ("strokes") and then has to decide, for each one, whether
it is a spell and which. Two teams improved that decision with the labeled real recordings:

- **A, templates:** the existing template matcher, retrained on all labeled strokes, with the non-spell
  strokes as "none" templates that can veto a spell ([`templates/README.md`](templates/README.md)).
- **B, a trained classifier:** 80 numbers per stroke and a small neural network
  ([`model/README.md`](model/README.md)).

Both were then re-run and checked independently, with one fixed protocol, through the real bridge.
**The bridge default is now `combined`: the templates (A) name the spell, and a small trained model
(B's recipe, also trained on synthetic textbook gestures) may veto it.** `--classifier templates` and
`--classifier ml` remain selectable. Everything is offline Python on the Mac; the bridge stays C# without
new packages (the models are text files of numbers read by `Wand.Gestures/Ml`).

```
ml/
  README.md                 this file: data, both approaches, protocol, comparison, decision, retraining
  compare.py                the final comparison on the same folds -> work/compare.md
  bridge_loso.sh            leave one session out through the bridge itself (fold files made here, run on the laptop)
  data/
    strokes.jsonl           the labeled dataset: every stroke of the 19 real recordings (data/README.md)
                            (+ the reviewed class recordings, see "Retraining with the class recordings")
    reviewed/               the class sessions' reviewed labels, class-YYYYMMDD[.irtip].tsv (the source of truth)
    synthetic_strokes.jsonl 119 synthetic textbook gestures, cut by the bridge (training data of the veto model)
    README.md               the dataset's fields, labels and counts
  labeling/
    export_segments.sh      real recordings -> work/segments_raw.jsonl ("WandBridge segments", on the laptop)
    export_synthetic.sh     "WandBridge synth" + "segments" -> data/synthetic_strokes.jsonl (on the laptop)
    export_class_segments.sh  a class session -> work/class/class-YYYYMMDD/segments[.irtip].jsonl (on the laptop)
    class_export.py, class_common.py  the class layout and metadata (used by the scripts around them)
    propose_labels.py       a label proposal per class stroke for review; --accept -> data/reviewed/<session>.tsv
    inspect_strokes.py      stroke summaries; --plot draws every stroke to work/plots/*.png
    label_strokes.py        the reviewed labels (REVIEWED, SESSIONS, SPLIT_SPELLS) -> data/strokes.jsonl
    bridge_report.py        what the bridge did with the labeled strokes (spells, false spells, cast noise)
  templates/                approach A (README.md): matcher.py (a Python copy of the C# matcher),
                            protocol.py (its evaluation), make_templates.py (-> src/WandBridge/templates/gestures.txt)
  model/                    approach B (README.md): features.py (twin of Wand.Gestures/Ml/StrokeFeatures.cs),
                            augment.py, models.py, evaluate.py (its evaluation),
                            train_final.py (-> src/WandBridge/models/gesture-mlp.txt, for --classifier ml),
                            train_veto.py  (-> src/WandBridge/models/veto.txt, the veto of the default)
  work/                     regenerated outputs: exports, plots, per-stroke results, tables (not in git)
  .venv/                    the Python environment (not in git)
```

Setting up Python (Homebrew's Python 3.13; only numpy, scikit-learn and matplotlib for the plots):

```bash
/opt/homebrew/bin/python3.13 -m venv kinect/ml/.venv
kinect/ml/.venv/bin/pip install numpy scikit-learn matplotlib
```

## The data and how it was labeled

All recordings show one student, right hand, about 2 m from the Kinect, 30 frames per second:

| session | files | what was recorded |
|---|---|---|
| 1 | `*_162804.rec` | empty room (the student still in view for the first ~10 s), idle 30 s, thrust / circle / zigzag / swipe_up about 6 times each |
| 2 | `*_192319.rec` | empty room, 8 arm raises from the hanging arm to chest height, thrust / circle / zigzag / swipe_up 10 times each started from the chest, idle 30 s |
| 3 | `*_165505.rec` | 19 Nov 2026, holding a paper wand: empty room, 9 arm raises, thrust 12, circle 15, zigzag 13 (most with a stop at each corner), swipe_up 11 (3 from the hanging arm), idle 30 s |

The comparison and the decision below were first made with sessions 1 and 2 (11 November). Session 3 first
changed the bridge's stroke rules ("Session 3 and the bridge's stroke rules"); then the shipped files were
retrained on all three sessions and evaluated again with the same protocol ("Retraining on all three
sessions", the current state).

1. **Cutting.** The bridge's new `segments` command runs each recording through the real pipeline (player
   selection, wand estimator, segmenter) and writes every movement it finds, also the ones the game never
   hears about (raising the arm from the rest pose, return strokes), with its wand frames and what the
   bridge did with it (`labeling/export_segments.sh`).
2. **Looking.** Every stroke was looked at by a person, not taken from a classifier: summaries in time
   order (start and end position, size, path length, turns, gap to the previous stroke) and front / side /
   top plots of each stroke (`labeling/inspect_strokes.py --plot`). The order makes most cases plain
   (raise, spell, lower, raise, spell, ...); direction and shape settle the rest (a return goes back along
   the spell's path, a lowering ends in the rest pose).
3. **Labels.** The result is the table `REVIEWED` in `labeling/label_strokes.py`: per stroke its parts,
   e.g. `raise+zigzag+lower`. A stroke that contains the recording's spell gets that spell, everything
   else is `none`. Simple shape rules per spell agree on 125 of 126 strokes (the exception is a small but
   complete circle, kept as circle). One stroke is marked uncertain (`circle_192319/8`, about two circles
   in one, which the segmenter fails with `too_long` anyway).

The dataset of sessions 1 and 2 (what the work below used): 126 strokes, 57 spells (16 thrust, 13 circle,
14 zigzag, 14 swipe_up) and 69 non-spell strokes (15 arm raises, 29 lowerings, 14 return strokes, 3
adjustments, 5 fidgets, 1 other movement, 2 walking out). With session 3 it has 257 records: 104 spells
(9 of them zigzags joined from pieces) and 152 non-spell strokes; the labels of sessions 1 and 2 did not
change. Fields, counts and pitfalls: [`data/README.md`](data/README.md).

## The two approaches, and the combination

**A, templates** (`--classifier templates`). Each stroke is resampled to 32 points, scaled to size 1 and
compared with example paths ("templates"), also mirrored and slightly tilted; the closest one wins if it is
close enough (`MinConfidence` 0.65) and clearly closer than the next gesture. The shipped file
`src/WandBridge/templates/gestures.txt` holds 250 templates: 15 built-in ones, the labeled spells of the three
sessions (91: all but session 3's thrusts, see "Retraining on all three sessions"; the 9 zigzags drawn in pieces
joined) and every non-spell stroke as a `none` template (144; with sessions 1 and 2: 137 = 15 + 55 + 67). A
spell is accepted only if it beats
the best `none` template by `RejectMargin` 0.1, the only option that was retuned (lower thresholds looked
better on the recordings but let everyday movements through in the synthetic tests). It sees only the
**shape** of a movement, not where it is: an arm raised straight up and a swipe up look alike.

**B, trained classifier** (`--classifier ml`). 80 numbers describe a stroke: where it starts and ends (in
meters, relative to the shoulders), its size, the share of travel up / down / forward / back, how far it
went toward the screen in front of the chest and up above the shoulders, turns, speed, and its shape at 16
points. A small neural network (80-16-5, 1381 numbers) gives probabilities for none, thrust, circle, zigzag
and swipe_up; the best spell is cast if it beats "none" and reaches the threshold (0.55). Trained with
augmented copies of the training strokes (rotations, size, timing, spells with a raise or lowering glued
on, spells played backwards as "none", arm raises bent to other ready positions as "none").

**Combined** (`--classifier combined`, the default, `Wand.Gestures.Ml.TemplatesWithVeto`). The templates
decide exactly as in A. Then a **veto model** looks at the same stroke: if its most likely class is "none",
the spell is dropped. The veto never casts a spell and never changes which spell it is, so it can only
remove spells. The veto model (`src/WandBridge/models/veto.txt`) is trained with B's code and recipe on all
real strokes **plus 119 synthetic textbook gestures** (`data/synthetic_strokes.jsonl`, from the bridge's own
generator). The synthetic gestures matter: B's model has only seen this player's big gestures and calls a
40 cm textbook zigzag "none", so as a veto it removed two thirds of the synthetic spells; with them it
removes 6 %. With sessions 1 and 2 the selection picked a logistic regression (405 numbers, 13 KB); with all
three sessions it picks an MLP with 32 hidden units (2757 numbers, 61 KB).

## The evaluation protocol

Agreed for everyone, and applied identically to all classifiers here:

- **Cross-session (leave one session out):** for each session, train on all the others and test on it
  (with two sessions: train on 1, test on 2, and the other way round). The sessions differ in style, so
  this is the best guess for a new player. `templates/protocol.py`, `model/evaluate.py` and `compare.py`
  make one fold per session in the dataset.
- **Leave-one-repetition-out (LORO)** on the pooled data: 152 folds (83 with sessions 1 and 2); a spell, its
  own raise before it and its own lowering or return after it are held out together (`rep_group`), and so are
  the pieces of a zigzag and their joined record.
- **Training folds only:** templates, models, thresholds and augmentation use only the training strokes of
  each fold. Options are tuned by an inner cross-validation inside the training fold (A: inner LORO, tuning
  only `RejectMargin`; B: leave one session out, or 5 group folds, choosing model and threshold).
- **Scoring**, per stroke as the game sees it: a spell stroke is correct, a wrong spell, or missed (no cast
  or `cast_fail`); a non-spell stroke that gives any spell is a **false spell**. Strokes the segmenter fails
  (`lost_tracking`, `too_long`) are never classified, so they count as no cast. The uncertain stroke is
  reported separately (no classifier casts it: the segmenter fails it).
- **What matters most:** fewest false spells on non-spell movements; then most correct spells
  cross-session; then simplicity.

Because the combination needs both approaches' answers for the same stroke, `compare.py` takes A's and B's
per-stroke results from their own protocol runs (same folds) and applies fixed rules; nothing is tuned there.

Extra checks, outside the agreed protocol, on movements that are in nobody's training data: synthetic
everyday movements (scratching the head, waving, hand to chest, ...) and non-gesture strokes from the C# test
suite, and synthetic textbook gestures (`TemplatesWithVetoTests.ThreeClassifiers_OnSyntheticMovements`), plus
120 held-out synthetic gestures cut by the bridge (seeds 101-110; the veto model was trained on seeds 1-6).

## Results with sessions 1 and 2 (11 November)

The tables of this section and "The decision" are the work done with two sessions; "Retraining on all three
sessions" below has the current numbers.

### Real recordings, agreed protocol

Spells correct (wrong spells in brackets); false = spells cast on non-spell strokes (69 in each column pair).

| classifier | train 1, test 2 | train 2, test 1 | cross-session | false, cross | LORO | false, LORO |
|---|---|---|---|---|---|---|
| templates (A, as shipped) | 15/34, 1 false | 13/22, 1 false | 28/56 | 2 | 48/56 | 1 |
| ml (B, as shipped) | 26/34, 0 false | 20/22, 1 false | 46/56 | 1 | 54/56 (1 wrong) | 1 |
| **combined (default)** | **15/34, 0 false** | **13/22, 0 false** | **28/56** | **0** | **48/56** | **0** |
| combined with B's model as the veto | 15/34, 0 false | 13/22, 0 false | 28/56 | 0 | 48/56 | 0 |
| both must agree (A and B) | 14/34, 0 false | 13/22, 0 false | 27/56 | 0 | 48/56 | 0 |
| B decides, A names the spell | 21/34 (5 wrong) | 18/22 (2 wrong), 1 false | 39/56 | 1 | 51/56 (4 wrong) | 1 |
| templates before this work (session 1 only) | 15/34, 3 false | (trained on it) | | | | |

Per gesture, correct / wrong spell / missed, in the order train 1 test 2 · train 2 test 1 · LORO:

| gesture | strokes | templates (A) | ml (B) | combined (default) |
|---|---|---|---|---|
| thrust | 10 · 6 · 16 | 6/0/4 · 4/0/2 · 12/0/4 | 7/0/3 · 5/0/1 · 15/0/1 | 6/0/4 · 4/0/2 · 12/0/4 |
| circle | 7 · 5 · 12 | 5/0/2 · 3/0/2 · 11/0/1 | 5/0/2 · 5/0/0 · 12/0/0 | 5/0/2 · 3/0/2 · 11/0/1 |
| zigzag | 9 · 5 · 14 | 4/0/5 · 5/0/0 · 14/0/0 | 9/0/0 · 5/0/0 · 14/0/0 | 4/0/5 · 5/0/0 · 14/0/0 |
| swipe_up | 8 · 6 · 14 | 0/0/8 · 1/0/5 · 11/0/3 | 5/0/3 · 5/0/1 · 13/1/0 | 0/0/8 · 1/0/5 · 11/0/3 |
| all | 34 · 22 · 56 | 15/0/19 · 13/0/9 · 48/0/8 | 26/0/8 · 20/0/2 · 54/1/1 | 15/0/19 · 13/0/9 · 48/0/8 |

False spells per kind of non-spell stroke, same order (strokes: train 1 test 2 · train 2 test 1 · LORO):

| non-spell stroke | strokes | templates (A) | ml (B) | combined (default) |
|---|---|---|---|---|
| arm raise | 8 · 7 · 15 | 1 · 1 · 1 | 0 · 1 · 1 | 0 · 0 · 0 |
| lowering | 14 · 15 · 29 | 0 · 0 · 0 | 0 · 0 · 0 | 0 · 0 · 0 |
| return stroke | 13 · 1 · 14 | 0 · 0 · 0 | 0 · 0 · 0 | 0 · 0 · 0 |
| adjustment | 3 · 0 · 3 | 0 · - · 0 | 0 · - · 0 | 0 · - · 0 |
| fidget | 3 · 2 · 5 | 0 · 0 · 0 | 0 · 0 · 0 | 0 · 0 · 0 |
| other movement (idle) | 1 · 0 · 1 | 0 · - · 0 | 0 · - · 0 | 0 · - · 0 |
| walking out (empty room) | 0 · 2 · 2 | - · 0 · 0 | - · 0 · 0 | - · 0 · 0 |
| all | 42 · 27 · 69 | 1 · 1 · 1 | 0 · 1 · 1 | 0 · 0 · 0 |

The false spells are all arm raises: `idle_192319/1` (raised straight up, templates: levitate),
`swipe_up_162804/7` (raised forward to the chest, templates: bolt), `idle_162804/0` (raised above the head,
ml: levitate). The missed spells of the combination are the templates' misses: mostly session 2's swipe ups
(they start at the chest and dip before sweeping up; session 1's start from the hanging arm) and strokes
with a raise or lowering joined on. The uncertain `circle_192319/8` and `thrust_162804/6` (`lost_tracking`)
are failed by the segmenter and can never be cast.

### Synthetic movements that no classifier was trained on

100 trials of each kind (C# test suite, bridge filter included):

| | templates (A) | ml (B) | combined (default) |
|---|---|---|---|
| everyday movements and non-gesture strokes (11 kinds, 1100 trials): spells | 0 | **192** (waving 81 %, scratching the head 55 %, mostly "circle"; flat circles 32 %; diagonal strokes 23 %) | 0 |
| raising the hand high / aiming higher on the screen (spell-shaped, 200 trials): spells | 20 (aiming higher: swipe up) | 100 (raising the hand: swipe up) | 0 |
| textbook gestures, about 40 cm (thrust / circle / zigzag / swipe up, 400 trials): recognized | 393 (100/100/100/93) | 118 (81/32/0/5) | 371 (100/96/94/81) |
| held-out synthetic gestures cut by the bridge (120): recognized | 117 | 32 | 113 |

### Checked through the real bridge

- `WandBridge eval recordings\real\*.rec` on all 13 recordings: templates, ml and combined each cast the 55
  spells the segmenter completes and no spell in the idle, raise and empty recordings. This is in-sample (all
  three were trained on these strokes): it checks the integration, not the accuracy.
- Cross-session through the bridge (`segments` with files trained on one session, run on the other):
  - **ml:** the same decision as Python on every one of the 126 strokes (26/34 with 0 false; 20/22 with 1 false).
  - **templates:** the bridge has `RejectMargin` fixed at 0.1 where the protocol tuned it per fold (0.0 / 0.15):
    15/34 with 0 false and 12/22 with 1 false.
  - **combined:** exactly the templates' result minus the Python veto, stroke by stroke: 15/34 and 12/22, 0 false.
- C# against Python: the veto model's probabilities agree to 4e-16 on all 126 strokes (`TemplatesWithVetoTests`),
  B's model to 2e-15 (`MlStrokeClassifierTests`).

## The decision

**Default: `combined`.** Following the agreed priority:

1. **Fewest false spells.** The combination cast no spell on any non-spell stroke, in either cross-session
   direction or in LORO, and none on 1300 synthetic everyday and spell-shaped movements. The templates alone
   cast 2 (cross-session) and 1 (LORO) on real arm raises and 20 on "aiming higher". B's model alone cast 1
   and 1 on the recordings, but **192 of 1100 synthetic everyday movements** became spells (waving becomes a
   shield): it rejects only movements like the ones it was trained on, and the recordings have no waving or
   head scratching.
2. **Correct spells cross-session.** B's model is clearly best here (46 of 56 against 28), but it already lost
   on the first criterion; it also recognizes only 118 of 400 textbook gestures, so a new player who draws
   smaller gestures than this student would mostly get `cast_fail`. The combination recognizes exactly the
   templates' 28 of 56 real spells (no real spell was vetoed) and 371 of 400 textbook gestures (the templates
   393: the veto costs some swipe ups, the gesture closest to an arm raise).
3. **Simplicity.** The templates alone are simpler, but simplicity only breaks ties. The combination is one
   small class (`TemplatesWithVeto`, ~80 lines) and a 13 KB logistic regression; it can only ever remove a
   spell, which is the safe direction for this priority.

"Both must agree" is as safe on the recordings but recognizes fewer spells; "B decides, A names" inherits B's
false spells and adds wrong ones. **How strong is the evidence?** The real-data difference between the
templates and the combination is 3 false spells (2 cross-session, 1 LORO), all on arm raises, out of 69
non-spell strokes from one player: small, but the combination was never worse in any check, and it fixes
the known weakness "a fast raise straight up can look like a swipe up".

## What was checked, and leakage

- **Both reports reproduce exactly.** `templates/protocol.py` (all 11 recipes, template cache rebuilt from
  scratch) and `model/evaluate.py` (with and without synthetic strokes) gave per-stroke results identical to
  the reports' files. Bridge `eval` on all recordings matched both reports' in-sample claims.
- **No leakage in the fold code.** Templates, `none` templates and the inner tuning use only the training
  fold's repetition groups; the inner LORO also leaves out the test stroke's own repetition. Augmentation
  is built per fold from that fold's strokes only (the glued-on raises and lowerings too); the scaler,
  model and threshold are fit on the training fold.
- **Design-level leakage (not in the code, in the people).** With only two sessions, every error anyone
  looked at was test data:
  - B's zone features and its "arm raise to another ready position" augmentation were added after seeing
    session 1's forward arm raises become thrusts in train 2 / test 1, and the ready-position box covers
    both sessions' ready heights. Without that augmentation B's model gives 14/22 with **6 false** in that
    direction (cross-session 43/56, 6 false; re-run here, `evaluate.py --no-ready-raises`); B's report says its
    first version gave 5. B's 1 false spell is optimistic.
  - The default's veto uses the same recipe. Trained without the ready-position raises, the combination
    still gives 28/56 with 1 false cross-session (templates: 2) and 0 in LORO; trained with no augmentation
    at all, 26/56 with 2 false (as the templates) and 0 in LORO. The veto never adds a false spell; how many it
    removes depends on the augmentation.
  - A's thresholds (`MinConfidence`, tolerances, tilt) were tuned on session 1 before session 2 existed, so
    A's train 2 / test 1 column is optimistic too. Its shipped `RejectMargin` (0.1) was chosen on all data;
    the protocol tuned it inside each fold.
  - The synthetic gestures come from the bridge's generator (`GestureSynth`), which was not tuned on these
    recordings; the checks use other seeds than the training.
- **Thresholds are fragile across sessions:** B's threshold chosen inside one session was 0.9 for one
  direction and 0.45 for the other. The veto avoids a threshold ("is none the most likely class?").

## Using the classifiers in the bridge

```bat
WandBridge run                                   :: default: --classifier combined (templates + models\veto.txt)
WandBridge eval recordings\real\*.rec            :: prints the templates' scores and "veto" = the model's p(none)
WandBridge eval recordings\real\*.rec --classifier templates   :: the templates alone
WandBridge eval recordings\real\*.rec --classifier ml          :: B's model alone (models\gesture-mlp.txt)
WandBridge run --model C:\kinect\tmp\veto.txt    :: another veto model; with --classifier ml another ml model
```

`run`, `replay`, `record`, `eval` and `segments` take `--classifier combined|templates|ml`; `--templates
FILE` still picks the templates. Deploy the whole `bin\Release\net48` folder: it holds `templates\` and
`models\` (a missing model file stops the bridge with an error naming the file).

## Adding new recordings and retraining

From the Mac, in the course project folder, unless a step says "laptop". Builds and tests run on the
laptop (`kinect/tools/remote-build.sh`).

1. **Record** (laptop, desktop session, standing in front of the Kinect; stop the game and the bridge first):

   ```bat
   powershell -NoProfile -ExecutionPolicy Bypass -File C:\Users\Magnus\Desktop\wizard_game\kinect\tools\record-session.ps1
   ```

   It saves `C:\kinect\recordings\real\<gesture>_<time>.rec` (empty room, idle, the four spells). Record
   other players too: one player's two sessions are all the data there is.
2. **Copy the takes to the Mac** and to the laptop's project copy:

   ```bash
   scp 'kinect-laptop:C:/kinect/recordings/real/*_<time>.rec' kinect/recordings/real/
   kinect/tools/sync-laptop.sh
   ```

3. **Cut them into strokes** with the bridge (builds it on the laptop, workspace `ml-data`):

   ```bash
   kinect/ml/labeling/export_segments.sh                 # -> kinect/ml/work/segments_raw.jsonl
   kinect/ml/.venv/bin/python kinect/ml/labeling/inspect_strokes.py --plot --file circle_<time>.rec
   ```

4. **Label them** in `kinect/ml/labeling/label_strokes.py`: add the session's time stamp to `SESSIONS`
   (e.g. `"101530": 4`) and one row per stroke to `REVIEWED` (start time, parts such as `raise+circle+lower`,
   uncertain, note), looking at the plots in `kinect/ml/work/plots/`. A spell the segmenter cut into pieces
   (stops at the corners of a zigzag): the pieces get `zigzag_piece`, and `SPLIT_SPELLS` lists which
   pieces form one spell. Then:

   ```bash
   kinect/ml/.venv/bin/python kinect/ml/labeling/label_strokes.py   # -> kinect/ml/data/strokes.jsonl
   ```

   It stops if an existing stroke moved (e.g. after a segmenter change) and names the rows to check again.
5. **Evaluate** before shipping (the cross-session folds leave one session out, for every session in the
   dataset; `labeling/bridge_report.py` shows what the current bridge does with the labeled strokes):

   ```bash
   cd kinect/ml/templates
   ../.venv/bin/python protocol.py --strategy "whole+neg/fixed" "whole+neg/reject"       # A (fixed: as shipped)
   ../.venv/bin/python protocol.py --strategy "whole+neg/fixed" --swipe-from-rest       # A with --swipe-from-rest
   cd ../model && ../.venv/bin/python evaluate.py                                        # B (~20 min)
   ../.venv/bin/python evaluate.py --synthetic ../data/synthetic_strokes.jsonl           # the veto's recipe (~20 min)
   cd .. && .venv/bin/python compare.py                                                  # -> work/compare.md
   .venv/bin/python compare.py --swipe-from-rest                                         # -> work/compare.swipe-from-rest.md
   ./bridge_loso.sh ml-loso          # leave one session out through the bridge itself (laptop workspace ml-loso, ~10 min)
   ```

   `whole+neg/fixed` is the shipped recipe with the bridge's fixed options (`RejectMargin` 0.1);
   `whole+neg/reject` also tunes `RejectMargin` inside each fold. `bridge_loso.sh` makes the template and
   veto files of each fold (`make_templates.py` / `train_veto.py --leave-out-session K`), runs `WandBridge
   segments` on the held-out session's recordings with them (default rules and `--swipe-from-rest`) and
   scores all folds with `labeling/bridge_report.py` (`work/loso/report*.md`).

6. **Retrain the shipped files** (each is deterministic; run them in this order):

   ```bash
   kinect/ml/.venv/bin/python kinect/ml/templates/make_templates.py   # src/WandBridge/templates/gestures.txt
   kinect/ml/.venv/bin/python kinect/ml/model/train_final.py          # src/WandBridge/models/gesture-mlp.txt + C# check file
   kinect/ml/.venv/bin/python kinect/ml/model/train_veto.py           # src/WandBridge/models/veto.txt + C# check file
   cd kinect/ml/templates && ../.venv/bin/python protocol.py --final --strategy "whole+neg/reject"
   ```

   The last line prints the `RejectMargin` the tuning picks on all data. If it is not 0.1, look at what each
   value does on all data before changing `RecognizerOptions.RejectMargin` (fewest false spells first): with
   the three sessions it ties 0.05 and 0.1 on its score and prints 0.05, but 0.05 turns the arm raise
   `idle_192319/1` into a levitate, so 0.1 stays. Only if the bridge's segmenter, wand filter or `GestureSynth` changed:
   `kinect/ml/labeling/export_synthetic.sh` first (it rewrites `data/synthetic_strokes.jsonl`).
7. **Test** (all three suites; the C# tests compare the models with Python's check files):

   ```bash
   kinect/tools/remote-build.sh ml-retrain test Wand.slnx -c Release
   ```

   `MlStrokeClassifierTests` and `TemplatesWithVetoTests` check that the check files hold every record of
   the dataset (257): change that number when the dataset changes.

   Then the synthetic report (a new session's spell templates can make everyday movements spells; that is
   why session 3's thrusts are no templates, `make_templates.py`, `NO_SPELL_TEMPLATES`): in a scratch copy of
   `kinect/src` and `kinect/tools` with the `Skip` of `TemplatesWithVetoTests.ThreeClassifiers_OnSyntheticMovements` removed,

   ```bash
   <copy>/tools/remote-build.sh ml-report test Wand.Gestures.Tests -c Release --filter "FullyQualifiedName~ThreeClassifiers" --logger "'console;verbosity=detailed'"
   ```

   (the inner single quotes keep PowerShell from splitting the logger argument at the `;`). The default
   must stay at 0 spells on the 1100 everyday and non-gesture movements.

8. **Check with the bridge** (laptop, in `C:\Users\Magnus\Desktop\wizard_game\kinect`, after the build):

   ```bat
   C:\kinect\build\ml-retrain\src\WandBridge\bin\Release\net48\WandBridge.exe eval recordings\real\*.rec
   ```

9. **Deploy:** build the bridge, stop it, copy the whole output folder, start the game again; then the
   recorder copy and the laptop's project copy:

   ```bash
   kinect/tools/remote-build.sh ml-retrain build WandBridge/WandBridge.csproj -c Release
   ssh kinect-laptop "Get-Process WandBridge | where Path -like 'C:\Users\Magnus\Desktop\wizard_game\builds\WandBridge\*' | Stop-Process"
   ssh kinect-laptop "robocopy C:\kinect\build\ml-retrain\src\WandBridge\bin\Release\net48 C:\Users\Magnus\Desktop\wizard_game\builds\WandBridge /E"
   ssh kinect-laptop "powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\run-in-desktop.ps1 -Exe 'C:\Users\Magnus\Desktop\wizard_game\Start Wizard Game.cmd' -TimeoutSec 30"
   ssh kinect-laptop "robocopy C:\kinect\build\ml-retrain\src\WandBridge\bin\Release\net48 C:\kinect\recorder /E /XF WandBridge.exe WandBridge.exe.config"
   ssh kinect-laptop "Copy-Item C:\kinect\build\ml-retrain\src\WandBridge\bin\Release\net48\WandBridge.exe C:\kinect\recorder\KinectRecorder.exe -Force; Copy-Item C:\kinect\build\ml-retrain\src\WandBridge\bin\Release\net48\WandBridge.exe.config C:\kinect\recorder\KinectRecorder.exe.config -Force"
   kinect/tools/sync-laptop.sh
   ```

   (`robocopy` exit codes below 8 mean success.) `WandBridge train` still makes quick template files for
   experiments and new gestures, but they have no `none` templates; the shipped file comes from step 6.

## Retraining with the class recordings

The class of 27 Nov 2026 (`kinect/CLASS-TRAINING.md`) records several people, anonymous as p01, p02 ..., each with
the guided takes raise, thrust-chest, thrust-hip, circle, zigzag, swipe_up and idle, plus the empty room per session,
with the infrared tip recorded alongside (`# ir_mode=record`). The pipeline above takes them as they are:

- **Names.** A class stroke is named by its path, `class-20261127/p01/circle.rec` (id `class-20261127/p01/circle/3`),
  so people never collide. **Each person is one session** (number `MMDD * 100 + person`: p01 of 27 Nov is session
  112701; the empty room 112700), so every leave-one-session-out fold above is also leave one person out for the
  class. `--folds person` makes the first student's three sessions one fold ("old"), for a strict leave one person out.
- **Labels.** A script proposes a label for every stroke from the take (which spell can occur at all), the shape rules
  that agreed with the hand review (247 of 248 strokes of the first sessions: `propose_labels.py --check-old`) and the
  order (raise, spell, lower or return ...), and marks the strokes to look at with `?` (the bridge and the rules
  disagree, a spell in pieces, a take with too few spells, poor tracking, a false spell in raise or idle). A person
  confirms them; the reviewed table `data/reviewed/class-YYYYMMDD.tsv` is the source of truth, as `REVIEWED`
  is for the first three sessions.
- **Two exports.** `segments.jsonl` cuts the movements as the game runs now (the skeleton's hand); `segments.irtip.jsonl`
  with `--ir-tip` (the recorded tip steers the wand), for deciding whether the tip should steer. Their labels are
  reviewed separately, but the tip export's proposal copies the reviewed labels of the same time span, so only the
  strokes the tip cut differently need a look.

From the Mac, in the course project folder (`py=kinect/ml/.venv/bin/python`; `D=20261127`, `C=kinect/ml/work/class/class-$D`):

1. **Pull** the session: `kinect/tools/class-pull.sh` (-> `kinect/recordings/class/$D/`, not in git).
2. **Cut** (laptop online; builds the bridge in workspace `ml-data`, or `--exe C:/kinect/class/recorder/KinectRecorder.exe`
   to use the recorder as it is; `--dry-run` shows the commands):

   ```bash
   kinect/ml/labeling/export_class_segments.sh kinect/recordings/class/$D    # -> $C/segments.jsonl, $C/segments.irtip.jsonl
   ```

   Left-handed people get `--left-handed`; takes recorded without the tip are only in the first export.
   Best run after class, with the Wand Training console closed: it competes with a take for the laptop's CPU.
   (The console stops leftover WandBridge/KinectRecorder processes only on its own desktop; ones started over
   ssh, like this export's, are left alone.)
3. **Propose and plot:**

   ```bash
   $py kinect/ml/labeling/propose_labels.py $C/segments.jsonl                 # -> $C/proposal.tsv + a table per take
   $py kinect/ml/labeling/inspect_strokes.py --plot --input $C/segments.jsonl --proposal $C/proposal.tsv   # -> $C/plots/
   ```

4. **Review** `$C/proposal.tsv` (tab-separated; a spreadsheet or an editor): every row with `?` in `check` (`why` says
   why), on its plot; fix `parts` (e.g. `raise+thrust+return`), `uncertain` (1 = left out of training), `split` (the
   same tag on the pieces of one spell) and `note`, then write `ok` in `check`. Read the take notes the script printed
   (too few spells: a spell may hide in a stroke called `adjust`). Rules as in `data/README.md`: only the take's spell
   can be a label; every stroke of raise, idle and the empty room is none. Then:

   ```bash
   $py kinect/ml/labeling/propose_labels.py --accept $C/proposal.tsv         # -> kinect/ml/data/reviewed/class-$D.tsv
   ```

   Only recordings without a `?` are written; review the rest and accept again (it rewrites the table).
5. **The dataset:** `$py kinect/ml/labeling/label_strokes.py` (the first three sessions + every reviewed class session;
   `--skip-unreviewed` leaves out recordings not reviewed yet). It prints the counts per person, and stops if a
   reviewed stroke no longer matches the export.
6. **The tip's strokes** (to decide whether the tip should steer the wand):

   ```bash
   $py kinect/ml/labeling/propose_labels.py $C/segments.irtip.jsonl --from-reviewed kinect/ml/data/reviewed/class-$D.tsv
   #   look at the few '?' rows of $C/proposal.irtip.tsv, then:
   $py kinect/ml/labeling/propose_labels.py --accept $C/proposal.irtip.tsv  # -> data/reviewed/class-$D.irtip.tsv
   $py kinect/ml/labeling/label_strokes.py --variant irtip                  # -> data/strokes.irtip.jsonl
   ```

7. **Evaluate, leave one person out** (nothing is shipped yet; LORO is too slow with thousands of strokes):

   ```bash
   $py kinect/ml/labeling/bridge_report.py           # the shipped files on the class people (never trained on them)
   cd kinect/ml/templates && ../.venv/bin/python protocol.py --strategy "whole+neg/fixed" --no-loro --folds person
   cd ../model && ../.venv/bin/python evaluate.py --only cross --folds person
   ../.venv/bin/python evaluate.py --only cross --folds person --synthetic ../data/synthetic_strokes.jsonl
   cd .. && .venv/bin/python compare.py --folds person   # -> work/compare.person.md: old sessions vs class people
   ```

   For the tip: the same with `--dataset ../data/strokes.irtip.jsonl` (compare.py: `--dataset data/strokes.irtip.jsonl`),
   and `bridge_report.py --dataset kinect/ml/data/strokes.irtip.jsonl`; compare the class people's rows of the two.
   Decide as before: fewest false spells, then most correct spells for the class people, then simplicity. The
   template bank is built once per dataset and cached (`work/templates/bank*.pkl`, several hundred MB). On a test with
   514 strokes the bank took about 70 s and each evaluate.py run about 75 s; both grow roughly with the square of the
   number of strokes, so with a class of about 15 people (about 2500 strokes) expect 20-30 minutes for each.
8. **Retrain and ship** only if step 7 says so: "Adding new recordings and retraining", steps 6-9 (make_templates.py,
   train_final.py, train_veto.py, the C# tests, the synthetic report, deploy). Two things change with the class data:
   the check files hold every record, so change 257 in `MlStrokeClassifierTests` and `TemplatesWithVetoTests` to the
   new count; and new spell templates can make everyday movements spells (session 3's thrusts did): if the synthetic
   report casts any spell on the 1100 everyday movements, find the person and gesture with `make_templates.py
   --leave-out-session` files and add them to `NO_SPELL_TEMPLATES` (keyed by session number, e.g. `(112704, "thrust")`).

Notes: the old sessions' outputs are unchanged by all this (`data/strokes.jsonl`, templates, models and every report
are byte-identical without class tables). `bridge_loso.sh` still runs the first three sessions only. Left-handed
people draw on the other side of the body; the templates do not care, the model's position features do: look at
their rows in the per-person results.

## Session 3 and the bridge's stroke rules (19 November 2026)

The third session (paper wand) was labeled like the others (`data/README.md`) and run through the bridge
with the shipped templates + veto (trained on sessions 1 and 2, so session 3 is held out). Three changes to
how the bridge treats movements (not to the classifiers), each measured on all three sessions with
`labeling/bridge_report.py` (a spell on a non-spell movement is a false spell; noise = `cast_start` /
`cast_fail` sent for a non-spell movement):

| bridge | spells (of 104) | session 3 (of 48) | false spells (of 152) | noise: cast_start / cast_fail |
|---|---|---|---|---|
| before | 85 | 30 | 0 | 57 / 57 |
| + return strokes only | 85 | 30 | 0 | 31 / 31 |
| + joins only | 94 | 39 | 0 | 57 / 54 |
| **+ both (the default now)** | **94** | **39** | **0** | **26 / 23** |
| + both + `--swipe-from-rest` (off by default) | 97 | 42 | 0 | 26 / 23 |

- **Return strokes** (`RecognizerOptions.ReturnTime`): a movement up to 3 s after a cast that starts where
  the cast ended and heads back toward where it started is quiet. The 1 s follow-through already followed
  every announced cast, spells and `cast_fail`s alike; session 3's ways back failed because the player held
  the wand still for 1.1-2.1 s first.
- **Joins** (`RecognizerOptions.JoinGap`): 9 of session 3's zigzags came in 2-3 pieces (stops of 0.20-0.30
  s at the corners); joined they are zigzags (10 of 10 instead of 1). Not a classifier problem: no piece
  holds a zigzag.
- **`--swipe-from-rest`** (`RecognizerOptions.SwipeFromRest`, off): a fast swipe from the hanging arm that
  ends at least 0.35 m above the shoulders. Its thresholds were read off all three sessions (arm raises ended
  at most +0.29 m, swipes from the hanging arm at +0.42 m or higher), so the 0 false spells are in-sample.
- Synthetic movements (`TemplatesWithVetoTests.ThreeClassifiers_OnSyntheticMovements`): the default and the
  default with `--swipe-from-rest` both give 0 spells on the 1300 everyday and spell-shaped movements and
  371 of 400 textbook gestures, as before. With `--classifier ml` the joins add 11 spells (192 -> 203).
- Session 3's swipe ups stayed weak here (2 of 11): the templates and veto of that time had not seen this
  style. The retraining below adds it.

## Retraining on all three sessions (19 November 2026)

The shipped files were made again from all 257 records (248 strokes and the 9 zigzags joined from pieces),
with the same recipes as before (nothing was retuned) and one exclusion: session 3's thrusts are no templates
(below, "Synthetic movements").

| file | what it holds now | before (sessions 1 and 2) |
|---|---|---|
| `src/WandBridge/templates/gestures.txt` (`make_templates.py`) | 250 templates: 15 built-in, 91 spells (15 thrust of sessions 1 and 2, 27 circle, 24 zigzag, 25 swipe up), 144 `none` | 137: 15 + 55 + 67 |
| `src/WandBridge/models/veto.txt` (`train_veto.py`) | MLP, 32 hidden units, chosen by leave one session out on the training strokes | logistic regression C = 0.1 |
| `src/WandBridge/models/gesture-mlp.txt` (`train_final.py`, `--classifier ml`) | MLP, 16 hidden units, threshold 0.45 | MLP, 16 hidden units, threshold 0.55 |

The options stay the C# defaults (`RejectMargin` 0.1, see step 6 above: on all data 0.05 ties with 0.1 on
the tuning score but casts a levitate on the arm raise `idle_192319/1`). The zigzag pieces stay `none`
examples, as every other non-spell stroke: leaving them out of the `none` templates changed no decision in
any fold (`protocol.py --strategy "whole+neg-pieces/reject"`), and a veto trained without them
(`evaluate.py --synthetic ... --without-pieces`) gives exactly the same combined results; on its own, as a
classifier, it then takes 15 pieces for zigzags in LORO (19 false spells instead of 1).

### Leave one session out, through the bridge

`bridge_loso.sh`: for each session, templates and veto made from the other two sessions, the bridge itself run
on the held-out session's recordings (all its rules: rest pose, follow-through, return strokes, joins). Fold 3
uses exactly the files shipped before (trained on sessions 1 and 2, byte-identical apart from comments and the
date), so its column is also the old bridge on session 3.

Correct / wrong spell / missed per gesture; false = spells on non-spell strokes; noise = `cast_start` /
`cast_fail` sent for non-spell strokes.

| test session (trained on) | thrust | circle | zigzag | swipe up | all spells | false spells | noise |
|---|---|---|---|---|---|---|---|
| 1 (2, 3) | 3/0/3 | 3/0/2 | 5/0/0 | 5/0/1 | 16/22 | 0 of 27 | 2 / 2 |
| 2 (1, 3) | 6/0/4 | 7/0/0 | 4/0/5 | 3/0/5 | 20/34 | 0 of 42 | 10 / 10 |
| 3 (1, 2) | 12/0/0 | 15/0/0 | 10/0/0 | 2/0/9 | 39/48 | 0 of 83 | 17 / 14 |
| **all, default** | 21/0/7 | 25/0/2 | 19/0/5 | 10/0/15 | **75/104** | **0 of 152** | 29 / 26 |
| all, `--swipe-from-rest` | 21/0/7 | 25/0/2 | 19/0/5 | 13/0/12 (session 3: 5/0/6) | 78/104 | 0 of 152 | 29 / 26 |

False spells per kind of non-spell stroke, both variants: raise 0 of 24, lower 0 of 41, return 0 of 46, adjust
0 of 4, fidget 0 of 8, move (idle) 0 of 1, walk_out (empty room) 0 of 2, zigzag_piece 0 of 26.

The missed thrusts are raised straight from the hanging arm into the thrust (session 2, `raise+thrust+return`)
or pulled back in the same movement (session 1); the missed zigzags are session 2's `raise+zigzag+lower`; the
missed swipe ups are each session's own style (session 2 and 3 start at the chest and dip first, session 1 is
raised from the hanging arm). One thrust (`thrust_162804/6`) can never be cast (lost tracking).

### The agreed protocol in Python (compare.py), leave one session out and LORO

The same folds for every classifier, the shipped options (`whole+neg/fixed`); "LORO" = 152 folds over the pooled
data. Per session: correct of all, false spells.

| classifier | session 1 | session 2 | session 3 | leave one session out | false | LORO | false (LORO) |
|---|---|---|---|---|---|---|---|
| templates | 17/22, 1 false | 20/34, 0 false | 41/48, 0 false | 78/104 | 1 of 152 | 93/104 | 0 of 152 |
| ml | 20/22, 1 false | 32/34 (2 wrong), 2 false | 42/48, 3 false | 94/104 | 6 of 152 | 102/104 | 2 of 152 |
| **combined (default)** | **17/22, 0 false** | **20/34, 0 false** | **39/48, 0 false** | **76/104** | **0 of 152** | **93/104** | **0 of 152** |
| combined, `--swipe-from-rest` | 17/22, 0 false | 20/34, 0 false | 42/48, 0 false | 79/104 | 0 of 152 | 96/104 | 0 of 152 |
| templates, `--swipe-from-rest` | 17/22, 1 false | 20/34, 0 false | 44/48, 0 false | 81/104 | 1 of 152 | 96/104 | 0 of 152 |

Per gesture for the default (correct / wrong / missed; session 1 · 2 · 3 · LORO): thrust 4/0/2 · 6/0/4 ·
12/0/0 · 24/0/4; circle 3/0/2 · 7/0/0 · 15/0/0 · 27/0/0; zigzag 5/0/0 · 4/0/5 · 10/0/0 · 24/0/0; swipe up
5/0/1 · 3/0/5 · 2/0/9 · 18/0/7 (with `--swipe-from-rest`: session 3 5/0/6, LORO 21/0/4). In LORO, session 3's
swipe ups are 7 of 11 (10 of 11 with `--swipe-from-rest`): once the paper-wand style is in the training data,
its dip-then-sweep swipes are recognized; the 3 raised straight from the hanging arm still need the option.

The false spells: templates `swipe_up_162804/7` (an arm raise forward to the chest -> bolt; the veto removes
it). ml `idle_162804/0` (a raise above the head -> levitate), `idle_192319/0` (-> shield), `idle_192319/5` (->
lightning), and 3 zigzag pieces taken for a zigzag (an early lightning, not a wrong spell). The combination
cast none. Python and the bridge agree stroke by stroke except `thrust_162804/5`, whose confidence is 0.650
(the threshold) and falls on the other side in single precision. With `RejectMargin` tuned in each fold
(`whole+neg/reject`, 0.05 in 146 of the 152 LORO folds) the templates give 78/104 with 2 false and 93/104 with 1
false (`idle_192319/1`); the combination is unchanged (76/104 and 93/104, 0 false).

### What the third session brings, and the paper wand

- **More training data helps the other sessions.** The same rule (combined, shipped options) trained on one
  session against two: session 1 13/22 (trained on 2) -> 17/22 (trained on 2 and 3); session 2 15/34 (trained
  on 1) -> 20/34 (trained on 1 and 3). 0 false spells in all four.
- **The paper wand needs almost nothing special.** Session 3's gestures are about half as big (circles 0.4-0.5 m
  across instead of about 1 m, zigzags 0.45 m instead of 1 m), half as fast and drawn farther in front, but the
  templates do not care about size: the files of sessions 1 and 2 recognized all 37 of its thrusts, circles
  and zigzags. What they did not know was its swipe up (from the chest, a dip, then up; 4 of 11 with the
  templates, 2 after the veto), and that is fixed by having it in the training data (LORO 7 of 11), not by a
  rule. Adding it did not cost sessions 1 and 2 anything (above). The one exception: its thrusts are left out
  of the templates (next section). Three of its zigzags were cut short by the hand joint jumping at a corner
  (`lost_tracking`): a tracking problem that no training changes.
- **`--swipe-from-rest`** recognizes the 3 swipe ups of session 3 raised straight from the hanging arm (also
  cross-session) and changes nothing else on the real data: no non-spell stroke of any session passes its
  height, rise and speed test. It stays off by default: its thresholds were read off these same recordings,
  and nobody stretched or waved above the head in them.

### Synthetic movements, session 3's thrusts, and the in-sample check

100 trials of each kind (`TemplatesWithVetoTests.ThreeClassifiers_OnSyntheticMovements`, with the shipped files;
textbook gestures per gesture: thrust / circle / zigzag / swipe up):

| | templates | ml | **combined (default)** | combined, `--swipe-from-rest` | combined, files of sessions 1 and 2 |
|---|---|---|---|---|---|
| everyday and non-gesture movements (1100): spells | 0 | 179 (waving 90, scratching the head 61, diagonal strokes 15, flat circles 11, ...) | **0** | 0 | 0 |
| raising the hand high / aiming higher (200): spells | 20 (aiming higher) | 100 (raising the hand) | **0** | 0 | 0 |
| textbook gestures (400): recognized | 392 (100/100/100/92) | 88 (76/5/0/7) | **375 (100/92/97/86)** | 375 | 371 (100/96/94/81) |

**Why session 3's thrusts are no templates.** The first template file made from all three sessions (all spell
strokes, 262 templates) cast 101 spells on the 1100 everyday movements with the templates alone (96 of 100
"hand to chest" movements and 5 "scratching the head" became bolts) and 3 with the veto (2 and 1). Template
files each without one gesture of session 3 found the cause: session 3's thrust templates. They are short
pushes forward from the chest, the same shape as bringing the wand back out after pulling it to the chest.
Without them the templates alone cast 0 of 1100 and the default 0, and every honest result on the recordings
is identical with and without them (all the tables above, Python and bridge; `protocol.py
--all-spell-templates` measures with them), because the other templates recognize all 12 of session 3's
thrusts (12 of 12 cross-session). So `make_templates.py` leaves them out (`NO_SPELL_TEMPLATES`); they stay in
the dataset and in the veto's and ml model's training data. A logistic regression as the veto (the model type
of before, trained on the three sessions) was also tried instead: the same results on the recordings, but
with session 3's thrust templates 5 synthetic false spells instead of 3, and 341 of 400 textbook gestures
with or without them (the MLP: 375). Honesty note: this exclusion was chosen by looking at the synthetic
check, so for it the synthetic 0 is no longer an independent test.

**In-sample** (the bridge on all 20 recordings with the shipped files, which were trained on all of them: this
checks the integration, not the accuracy): 103 of 104 spells (the miss is `thrust_162804/6`, lost tracking), no
wrong spell, 0 false spells on 152 non-spell strokes, and `cast_start` / `cast_fail` for 24 / 21 non-spell
movements (with the files of sessions 1 and 2: 94 of 104 and 26 / 23); the same with `--swipe-from-rest`. The
C# test suites pass with the new check files (all 257 records, `MlStrokeClassifierTests`, `TemplatesWithVetoTests`).

## Limits and open points

- **One player, three sessions.** Every number above comes from 104 spells and 152 non-spell strokes of one
  student; a difference of one or two strokes is not significant. More players are the most valuable next step.
- **Cross-session recall is moderate (75-76 of 104)** with the default: each session's own swipe up (from the
  chest with a dip in sessions 2 and 3, raised from the hanging arm in session 1), thrusts and zigzags raised
  straight from the hanging arm (session 2) and a few circles with a raise or lowering joined on are not
  recognized from the other sessions' templates. B's model recognizes far more (94 of 104) but is not safe
  against everyday movements (179 of 1100). Once recordings of several players exist, re-run `compare.py`,
  `bridge_loso.sh` and the C# report to decide again.
- **The veto costs some textbook gestures** (375 of 400 against 392 with the templates alone; circles 92, swipe
  ups 86).
- **B's design choices were made after looking at test errors** (see "leakage"), and so was leaving session 3's
  thrusts out of the templates (on the synthetic check): those numbers are optimistic.
- **`--swipe-from-rest`** has thresholds read off these recordings; stretching or waving above the head was
  never recorded.
- `RecognizerOptions` thresholds are global; per-template-file options would let a retuned recipe ship (see
  `templates/README.md`).

## For the course report

**The question.** Our Kinect bridge must decide, for every arm movement, whether the player cast a spell
(thrust, circle, zigzag, swipe up) or just moved. A spell the player did not make is worse than a missed one.

**What we did.** We recorded one player in three sessions (the third holding a paper wand), cut the
recordings into 248 movements with the bridge itself and labeled every movement by hand (104 spells, 152
non-spells such as raising or lowering the arm). Two methods were improved on this data: matching against
example paths ("templates", with recorded non-spell movements as counter-examples), and a small neural network
trained on 80 numbers per movement. Both were evaluated the same honest way: train on two sessions and test
on the third (each in turn), and leave one repetition out at a time, never letting a test movement or its
augmentations into training.

**Key numbers** (trained on two sessions, tested on the third, all three in turn):

| | spells recognized | non-spell movements that became spells | synthetic everyday movements that became spells |
|---|---|---|---|
| templates | 78 of 104 | 1 of 152 | 0 of 1100 |
| neural network | 94 of 104 | 6 of 152 | 179 of 1100 |
| **templates + network veto (shipped)** | **76 of 104** (75 through the bridge) | **0 of 152** | **0 of 1100** |

(With the first two sessions only, trained on one and tested on the other: 28, 46 and 28 of 56 spells; 2, 1 and
0 of 69 false spells; 0, 192 and 0 of 1100.)

**In plain words.** The neural network recognized many more of the real spells, but it had only seen this
one player's movements: waving a hand or scratching the head often became a spell, and small, textbook
gestures were not recognized. The templates are safer but sometimes mistake raising the arm for a spell. We
ship the templates with the network as a second opinion that can only say "no": a spell is cast when the
templates recognize it and the network does not think the movement is "nothing". On every test this cast no
spell the player did not make, while recognizing nearly as many real spells as the templates alone. The main
limitation is the data: one player, 104 spells. Recording more players is the next step.
