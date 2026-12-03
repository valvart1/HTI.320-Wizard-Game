# Approach A: the template recognizer, retrained and retuned on the labeled strokes

These templates are the first step of the bridge's default classifier (`--classifier combined`: the templates
name the spell, a small trained veto model may say "not a spell"); `--classifier templates` uses them alone.
The comparison with approach B and the decision are in [`../README.md`](../README.md).

The bridge recognizes spells by comparing each movement with example paths ("templates",
`Wand.Gestures/GestureClassifier.cs`). This folder trains and tunes that recognizer on the labeled
strokes in `../data/strokes.jsonl`, evaluates it with the agreed protocol (`../data/README.md`), and
makes the template file the bridge ships (`src/WandBridge/templates/gestures.txt`).

```
matcher.py         a Python copy of the C# classifier (same arithmetic; distances kept per template)
verify_port.py     checks the copy against what the bridge itself did with every stroke
protocol.py        the evaluation protocol for several template recipes ("strategies")
make_templates.py  all labeled strokes -> src/WandBridge/templates/gestures.txt
```

```bash
cd kinect/ml/templates
../.venv/bin/python verify_port.py              # the copy matches the bridge (shipped templates)
../.venv/bin/python protocol.py                 # every strategy, ~12 min; tables in ../work/templates/*.md
../.venv/bin/python protocol.py --strategy "whole+neg/reject" --final   # the options that ship
../.venv/bin/python make_templates.py           # writes the shipped template file
```

## Why a Python copy of the C# classifier

The protocol trains and tunes once per fold (2 cross-session folds and 83 leave-one-out folds, a few
thousand option settings each). Over ssh on the laptop that would take hours; in numpy it takes
minutes. `matcher.py` does exactly what the C# code does (resampling, smoothing, mirrored / tilted /
spun template variants, elastic matching, the lead-in / follow-through trimming, MinSize). It was
checked against the bridge:

- with the old shipped templates, against the `bridge_*` fields of the dataset, and
- with the new shipped templates, against `WandBridge segments` run on all 13 recordings:

both times the same best gesture and the same spell / no spell on all 122 classified strokes, and
the same confidence within 0.005 on 121 of them (0.027 on `idle_192319/1`, whose movement began on
a filled-in sample just before the first exported frame). The untuned "shipped-recipe" strategy
below, trained on session 1, also reproduces the bridge's own session-2 numbers exactly.

## The protocol, as run here

- **Folds.** Cross-session (train on session 1, test on 2; train on 2, test on 1) and
  leave-one-repetition-out on the pooled data (`rep_group`, 83 folds).
- **Training uses the training fold only.** Templates come from its labeled strokes. The options are
  chosen by an *inner* leave-one-repetition-out on the training fold: each training stroke is
  classified with the templates of the other training repetitions, and the setting with the best
  score wins (correct spell +1, wrong spell -2, false spell -4; a missed spell 0). Ties: the middle
  of the tied settings, sorted from strict to lenient. No augmentation.
- **Scoring.** Each stroke as the game would see it: a spell stroke is correct, a wrong spell, or
  missed (rejected, too small, or failed by the segmenter: `thrust_162804/6` can never be cast); a
  non-spell stroke is a false spell if it becomes any spell. The uncertain stroke `circle_192319/8`
  is left out of training and counted separately (the segmenter fails it, so it is always missed).
  56 spell strokes and 69 non-spell strokes are scored.

Strategies (template recipe x what is tuned):

| strategy | templates per fold | tuned on the training fold |
|---|---|---|
| shipped-recipe | built-in + every training spell stroke, whole (what `train` does, with labels) | nothing (the C# defaults) |
| whole / whole-only | built-in + spell strokes (whole) / without the built-in ones | MinConfidence, MinMargin, Tolerance per gesture |
| cut / cut-only | spell strokes cut to the part the built-in templates rate most like the labeled spell | the same |
| X+neg | X plus every training **non-spell** stroke as a `none` template (negative) | the same + RejectMargin |
| X+neg/reject | X plus `none` templates | **only RejectMargin**; the other options stay at the C# defaults |

Grids: MinConfidence 0.35-0.85, MinMargin 0-0.2, Tolerance 0.8-1.8 per gesture, RejectMargin -0.05-0.2.

## Results with sessions 1 and 2

Spells: correct of 56 (wrong spells in brackets when there were any); false: false spells of 69 non-spell
strokes. "1->2" = trained on session 1, tested on session 2 (34 spells, 42 non-spell strokes).

| strategy | cross 1->2 | cross 2->1 | cross, both | false | LORO pooled | false |
|---|---|---|---|---|---|---|
| shipped-recipe | 15/34 | 13/22 | 28/56 | 4 | 48/56 | 4 |
| whole | 22/34 | 16/22 (1 wrong) | 38/56 (1) | 7 | 46/56 | 2 |
| whole-only | 12/34 | 14/22 (3 wrong) | 26/56 (3) | 10 | 45/56 | 0 |
| cut | 16/34 | 2/22 | 18/56 | 10 | 41/56 | 13 |
| cut-only | 15/34 | 2/22 | 17/56 | 8 | 43/56 | 13 |
| whole+neg | 28/34 | 18/22 | 46/56 | 7 | 52/56 (2 wrong) | 0 |
| whole-only+neg | 25/34 | 13/22 (1 wrong) | 38/56 (1) | 5 | 51/56 (1) | 0 |
| cut+neg | 17/34 | 21/22 | 38/56 | 13 | 53/56 (1) | 2 |
| cut-only+neg | 25/34 | 20/22 (1 wrong) | 45/56 (1) | 7 | 54/56 (1) | 1 |
| **whole+neg/reject (shipped)** | 15/34 | 13/22 | 28/56 | **2** | 48/56 | **1** |
| whole-only+neg/reject | 15/34 | 11/22 | 26/56 | 1 | 47/56 | 0 |

What the numbers say:

- **`none` templates work.** With the same spell templates and thresholds, they remove false spells
  without losing a single spell (shipped-recipe vs whole+neg/reject: false 4 -> 1 in LORO, 4 -> 2
  cross-session).
- **Do not cut templates down to the spell.** Session 2's swipe up dips before it sweeps up; without
  the dip it is a straight upward stroke, exactly like raising the arm (in a check on session 2 with
  the default options, all 8 of its arm raises became levitates; cut: 13 false spells in LORO).
- **The sessions differ in style**, so cross-session recall stays low: session 1's swipe ups (raised
  from the hanging arm) teach nothing about session 2's (dip, then arc), and the other way round.
- **Fully tuned thresholds look better but cannot ship.** whole+neg recognizes 52 of 56 (LORO) and
  46 of 56 (cross-session), but the tuning drives MinConfidence to the bottom of the grid (0.35 in 79
  of 83 folds; 0.35 with tolerances 0.8-1.3 on all data) because the recorded `none` strokes do all
  the rejecting. Movements that are not in the recordings then get through: cross-session, session 1's
  arm raises forward to the chest became 5 thrusts (session 2 has no such raise to veto them), and
  with these thresholds as the C# defaults 13 synthetic tests fail (scratching the head, hand to
  chest, raising the wand from the side, swiping down become spells). RecognizerOptions holds global
  defaults, so the shipped recipe keeps the existing thresholds and tunes only RejectMargin.
- **The built-in templates** add a little (48 vs 47 spells in LORO, 28 vs 26 cross-session) for one
  false spell more; they are kept because they also cover a new player's plain, textbook gestures
  (the synthetic tests check that the shipped file still recognizes them).

### The shipped recipe (whole+neg/reject), full tables

RejectMargin chosen per fold: 0.0 (train on session 1), 0.15 (train on session 2), 0.1 in 82 of the
83 LORO folds (0.0 in one). On all data: 0.1 (the only best value), which ships.

**Cross-session, train on session 1, test on session 2**

| gesture | n | correct | wrong spell | missed |
|---|---|---|---|---|
| thrust | 10 | 6 | 0 | 4 |
| circle | 7 | 5 | 0 | 2 |
| zigzag | 9 | 4 | 0 | 5 |
| swipe_up | 8 | 0 | 0 | 8 |
| all spells | 34 | 15 | 0 | 19 |

False spells: 1 of 42 non-spell strokes (idle recording 1 of 6: `idle_192319/1`, an arm raise -> levitate;
raise recording 0 of 15; returns 0 of 13; lowerings 0 of 5; adjustments 0 of 3). The uncertain
`circle_192319/8`: no spell.

**Cross-session, train on session 2, test on session 1**

| gesture | n | correct | wrong spell | missed |
|---|---|---|---|---|
| thrust | 6 | 4 | 0 | 2 |
| circle | 5 | 3 | 0 | 2 |
| zigzag | 5 | 5 | 0 | 0 |
| swipe_up | 6 | 1 | 0 | 5 |
| all spells | 22 | 13 | 0 | 9 |

False spells: 1 of 27 (arm raises in the spell recordings 1 of 6: `swipe_up_162804/7` -> bolt; lowerings
0 of 14; idle recording 0 of 3; empty recording 0 of 2; return 0 of 1; fidget 0 of 1).

**Leave-one-repetition-out, pooled (83 folds)**

| gesture | n | correct | wrong spell | missed |
|---|---|---|---|---|
| thrust | 16 | 12 | 0 | 4 |
| circle | 12 | 11 | 0 | 1 |
| zigzag | 14 | 14 | 0 | 0 |
| swipe_up | 14 | 11 | 0 | 3 |
| all spells | 56 | 48 | 0 | 8 |

False spells: 1 of 69 (idle recording 1 of 9: `idle_192319/1` -> levitate; raise recording 0 of 15; arm
raises in the spell recordings 0 of 6; lowerings 0 of 19; returns 0 of 14; adjustments 0 of 3; fidget
0 of 1; empty recording 0 of 2). The 8 misses: `thrust_162804/6` (lost tracking, can never be cast),
`thrust_162804/2` (extra wiggle), `thrust_192319/2` and `/14` (raised from the hanging arm into the
thrust), `swipe_up_162804/0` (held high with hand-joint glitches), `swipe_up_192319/4` and `/5`,
`circle_192319/9` (circle + lowering). The uncertain `circle_192319/8`: no spell.

For comparison, the bridge before this work (templates from session 1 only, so only the session-2
column is honest): thrust 6/10, circle 5/8, zigzag 4/9, swipe_up 0/8 and 3 false levitates on arm
raises. The full tables of every strategy are written to `../work/templates/<strategy>.md`.

## Three sessions (19 November 2026)

With session 3 (paper wand) the dataset has 257 records. The same strategy, the same folds (one per
session, 152 LORO folds); `whole+neg/fixed` is the shipped recipe with the bridge's fixed options
(`RejectMargin` 0.1), `whole+neg-pieces/reject` leaves the zigzag pieces out of the `none` templates:

| strategy | leave out 1 | leave out 2 | leave out 3 | all, held out in turn | false | LORO | false |
|---|---|---|---|---|---|---|---|
| shipped-recipe (no `none` templates) | 17/22 | 20/34 | 47/48 | 84/104 | 10 | 97/104 | 19 |
| **whole+neg/fixed (shipped)** | 17/22 | 20/34 | 41/48 | 78/104 | **1** | 93/104 | **0** |
| whole+neg/reject | 17/22 | 20/34 | 41/48 | 78/104 | 2 | 93/104 | 1 |
| whole+neg-pieces/reject | 17/22 | 20/34 | 41/48 | 78/104 | 2 | 93/104 | 1 |
| whole+neg/fixed, `--swipe-from-rest` | 17/22 | 20/34 | 44/48 | 81/104 | 1 | 96/104 | 0 |

Every row is the same with `--all-spell-templates` (session 3's thrusts as templates too, see below).

No wrong spells anywhere. The false spells: `swipe_up_162804/7` (an arm raise forward to the chest ->
thrust; the veto of the default classifier removes it) and, with `RejectMargin` 0.05 (chosen in 146 of 152
LORO folds and on all data, a tie with 0.1), `idle_192319/1` (an arm raise straight up -> swipe up). The
`none` templates are still what keeps arm raises out: without them, 10 and 19 false spells. Leaving the zigzag
pieces out of the `none` templates changes nothing. `--swipe-from-rest` (the bridge option, `protocol.py
--swipe-from-rest`) adds exactly the 3 swipe ups of session 3 raised from the hanging arm. The whole
comparison with the veto and the bridge's own numbers are in [`../README.md`](../README.md), "Retraining on
all three sessions".

## The shipped template file

`make_templates.py` writes `src/WandBridge/templates/gestures.txt` from all labeled records (257; 126
before session 3), 250 templates:

1. the 15 built-in templates (`GestureTemplates.CreateDefault`, computed by the Python copy; equal to the
   C# ones within 0.0001 m),
2. 91 spell templates (55 with sessions 1 and 2): every spell record of the three sessions except the
   uncertain one, the one the segmenter failed and session 3's 12 thrusts (15 thrust, 27 circle, 24 zigzag
   including the 9 joined from pieces, 25 swipe_up), the whole movement, made exactly as
   `GestureTemplates.AddTemplate` does (checked: it reproduces the old file's 20 trained templates within
   0.0001 m). Session 3's thrusts (`NO_SPELL_TEMPLATES`) are short pushes forward from the chest: as templates
   they turned the synthetic "hand to chest and back" movement into a bolt (96 of 100 with the templates
   alone), and without them every result on the recordings is the same (`protocol.py --all-spell-templates`,
   the table above: identical numbers); `../README.md` has the details,
3. 144 `none` templates (67 before): every non-spell stroke the segmenter completed, including the zigzag
   pieces (the 2 `walk_out` strokes of the empty recording and the strokes that ended in `lost_tracking`
   are left out).

`make_templates.py --leave-out-session K` writes the file of one leave-one-session-out fold (for
`../bridge_loso.sh`).

A comment above each template names its stroke. Two runs give byte-identical files. The options that
go with it are the C# defaults, with the new `RecognizerOptions.RejectMargin = 0.1`
(`protocol.py --final --strategy "whole+neg/reject"`).

The in-sample check (`WandBridge eval recordings\real\*.rec` with the new file; optimistic, since every
stroke is now a template): all 55 usable spell strokes become the right spell, and the idle, raise and
empty recordings give no spell.

## Limits

- One player, three sessions, 104 spells: the numbers have wide error bars. A new player will differ
  from these sessions at least as much as they differ from each other, so the cross-session column is
  the better guess for a new player.
- `none` templates only veto movements like the ones recorded. For other everyday movements the
  thresholds (`MinConfidence` 0.65 and the rest) still do the work, as before.
- The template matcher sees only the shape of a movement, not where it is: an arm raise and this
  player's raise-into-swipe-up differ mainly in how high they end. Telling them apart reliably needs
  information about position (the ML classifier in `../model` has it).
