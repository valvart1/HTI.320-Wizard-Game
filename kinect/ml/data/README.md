# Labeled wand strokes: `strokes.jsonl`

Every movement ("stroke") that the bridge's real pipeline (player selection, wand estimator, gesture
segmenter) finds in the 19 real recordings in `kinect/recordings/real`, with its wand frames and a
hand-checked label: `thrust`, `circle`, `zigzag`, `swipe_up` or `none`. This includes the strokes
the game never hears about: raising the arm from the rest pose and return strokes right after a
cast. Plus one extra record for each spell that the segmenter cut into pieces (`joined`, below).
One JSON object per line, 257 lines (248 strokes + 9 joined records), UTF-8.

All recordings show one student, right hand, about 1.5-2 m from the Kinect, 30 frames per second:

| session | files | what was recorded |
|---|---|---|
| 1 | `*_162804.rec` | empty room (the student is still in view for the first ~10 s), idle 30 s, thrust / circle / zigzag / swipe_up about 6 times each |
| 2 | `*_192319.rec` | empty room (really empty), raise (arm raised from hanging to chest height and lowered, 8 times), thrust / circle / zigzag / swipe_up 10 times each, asked to start from the chest (the zigzags and 4 thrusts were still raised straight from the hanging arm), idle 30 s |
| 3 | `*_165505.rec` | 19 Nov 2026, **holding a paper wand**: empty room (empty), raise (9 arm raises to chest height, each lowered right after), thrust 12, circle 15, zigzag 13, swipe_up 11 (3 of them straight from the hanging arm), idle 30 s. Smaller, more careful gestures; the wand mostly stays in front of the body between spells |

The session number comes from the time stamp in the file name (`label_strokes.py`, `SESSIONS`).

## Counts

Records per label and session (in brackets: how many of them are `uncertain`; session 3's zigzags
include 9 joined records):

| label | session 1 | session 2 | session 3 | total |
|---|---|---|---|---|
| thrust | 6 | 10 | 12 | 28 |
| circle | 5 | 8 (1) | 15 | 28 (1) |
| zigzag | 5 | 9 | 10 (9 joined) | 24 |
| swipe_up | 6 | 8 | 11 | 25 |
| none | 27 | 42 | 83 | 152 |
| all | 49 | 77 | 131 | 257 |

The `none` strokes, by what they are (`parts`, see below):

| parts | session 1 | session 2 | session 3 | where |
|---|---|---|---|---|
| raise | 7 | 8 | 9 | before spells (6); the raise recordings (7, 9); idle (1 + 1) |
| lower | 15 | 14 | 12 | after spells; the raise recordings (8, 9) |
| return | 1 | 12 | 32 | thrust pulled back as its own stroke; down from a swipe up to the chest; back up-left to the start after a zigzag |
| return+lower, move+lower | 0 | 2 | 0 | |
| adjust | 0 | 3 | 1 | small moves in front of the chest before a circle / swipe up |
| fidget | 2 | 3 | 3 | small moves with the arm hanging |
| walk_out | 2 | 0 | 0 | the student walking out of view at the start of empty_162804 |
| zigzag_piece | 0 | 0 | 26 | pieces of zigzags drawn with a stop at each corner (below) |

empty_192319.rec and empty_165505.rec have no strokes at all (nobody in view).

Session 2 has fewer spell strokes than the 10 repetitions asked for: 8 swipe ups, 8 circle strokes
(one of them about two circles), 9 zigzags. In swipe_up_192319 and raise_192319 the arm is already
up when the data starts, so one swipe up and the first arm raise were made before it. Movements
smaller than the segmenter's confirm distance (12 cm within 0.25 s) are never strokes, in the data
or in the game.

## Fields

| field | meaning |
|---|---|
| `id` | `<recording>/<stroke>`, e.g. `circle_162804/3`; a joined record: `<recording>/<pieces>`, e.g. `zigzag_165505/15+16+17` |
| `file` | the recording, e.g. `circle_162804.rec` |
| `session`, `session_id` | `1`, `2` or `3`; the recordings' time stamp `162804`, `192319` or `165505` |
| `recording_label` | what the student was asked to do: `thrust`, `circle`, `zigzag`, `swipe_up`, `idle`, `empty`, `raise` |
| `stroke` | 0, 1, 2 ... within the recording, in time order (a joined record: its last piece's number) |
| `joined` | `[]` for a stroke; for a joined record the stroke numbers of its pieces, e.g. `[15, 16, 17]` |
| `start`, `end` | seconds since the recording's first frame (the clock `WandBridge eval` prints). `start` includes the segmenter's pre-roll; `end` is when the wand came to rest (or when the segmenter gave up, for `too_long` / `lost_tracking`) |
| **`label`** | `thrust`, `circle`, `zigzag`, `swipe_up` if the stroke contains that spell, else `none` |
| **`uncertain`** | `true` if the label is doubtful; such strokes should be left out of training and reported separately in tests. Only 1 stroke: `circle_192319/8`, about two circles (1.5-2 loops) drawn without a pause, which the segmenter failed with `too_long` |
| `parts` | what the stroke contains, in order, joined with `+` (vocabulary below), e.g. `raise+zigzag+lower` |
| `note` | free text from the review, e.g. "extra wiggle while pulling back" |
| `rep_group` | the repetition this stroke belongs to, for leave-one-repetition-out (below), e.g. `thrust_192319/r5` or `raise_192319/s3` |
| `segmenter` | how the segmenter ended the stroke: `completed` (the wand came to rest), `too_long` (moving for more than 4 s) or `lost_tracking` (hand or player lost, sensor stalled, joint glitch) |
| `announced` | `true` if the bridge sent `cast_start` when the stroke began |
| `quiet` | why not: `rest_pose` (it started with the tip below y = -0.6 m: getting ready), `follow_through` (it started less than 1 s after the previous cast ended), `return` (it started within 3 s after a cast, where the cast ended, heading back toward where the cast started); `""` if announced |
| `bridge`, `bridge_gesture`, `bridge_confidence`, `bridge_reason` | what the bridge that exported the dataset did (the templates `src/WandBridge/templates/gestures.txt` + veto model `models/veto.txt` as shipped until 19 Nov 2026, both trained on sessions 1 and 2, with the current stroke rules; the files shipped now are trained on all three sessions): `spell` / `cast_fail` / `silent` (nothing sent), the classifier's best gesture and confidence, and the `cast_fail` reason. Information only: **not** the label; in-sample for sessions 1 and 2, held out for session 3 |
| `bridge_joined` | how many strokes the bridge's classification spanned: 1 = the stroke alone, 2-3 = joined with the pieces right before it (`RecognizerOptions.JoinGap`); a joined spell is reported on its last piece |
| `frames` | the stroke's wand frames, from `start` to `end` (below) |

`frames` is a list of `[t, x, y, z, dx, dy, dz, speed, tracked]`, one per Kinect frame (about 30 per second):

- `t`: seconds since the recording's first frame (same clock as `start` / `end`).
- `x, y, z`: the wand tip in game space (PROTOCOL.md), meters, relative to the centre between the
  shoulders: `+x` the player's right, `+y` up, `+z` toward the screen. 4 decimals.
- `dx, dy, dz`: the unit vector the wand points along, game space.
- `speed`: the WandEstimator's smoothed tip speed, m/s (0 while untracked). The segmenter measures
  its own speed from the positions (over 0.1 s), so do not expect its thresholds (0.7 / 0.35 m/s) in here.
- `tracked`: `1`, or `0` if the hand was not tracked in that frame (or a sudden joint jump was being
  checked). Untracked frames repeat the last good position and direction.

What the bridge's classifier sees is the tracked frames, with gaps filled in along straight lines at
1/30 s steps (`Segmenter`, `InterpolationStep`). Do the same in your feature code, so a model trained
here behaves the same inside the bridge.

## Labels

`parts` vocabulary:

| part | meaning |
|---|---|
| `thrust`, `circle`, `zigzag`, `swipe_up` | the spell itself |
| `raise` | the arm comes up from the rest pose (hanging arm) into position |
| `lower` | the arm goes down into the rest pose |
| `return` | the wand comes back to the ready position after a spell without going to rest: a thrust pulled back, the arm coming down from a swipe up to the chest |
| `adjust` | a small move of the wand in front of the body, e.g. into the start position |
| `fidget` | a small move with the arm hanging |
| `move` | other natural movement (idle recording) |
| `walk_out` | the player walking out of view (empty recording) |
| `zigzag_piece` | part of a zigzag that the segmenter cut off at a stop in a corner |

**Spells in pieces (session 3).** The student drew 9 of the 13 zigzags with a 0.2-0.3 s stop at each
corner. The segmenter ends a movement after 0.15 s of rest, so such a zigzag arrives as 2-3 strokes
("pieces": leg 1, leg 2, leg 3, or legs 1-2 and leg 3), none of which is a zigzag. Each piece is a `none`
record with part `zigzag_piece` (alone it is no spell), and the table `SPLIT_SPELLS` in
`label_strokes.py` says which pieces form one zigzag. For each such zigzag the dataset has one more
record, labeled `zigzag`, with `joined` = the pieces' stroke numbers and `frames` = the pieces' frames one
after the other (the classifier fills the short gaps between them along straight lines, as the bridge's
`GestureSegment.Join` does). The bridge does the same: a movement that is no spell is also classified
joined with the pieces right before it (`RecognizerOptions.JoinGap`, 0.4 s). 3 more zigzags
(`zigzag_165505/31, 33, 38`) were cut short by a hand-joint jump (`lost_tracking`): they are pieces in no
group and can never be recognized. Training: the pieces are parts of real spells; using them as `none`
examples (e.g. `none` templates) may teach a classifier that two thirds of a zigzag is no spell.

The label follows from the parts: a stroke whose parts contain the recording's spell gets that
spell; every other stroke is `none`. So in a spell recording the spell strokes get the spell, and the
raises, lowerings, returns and adjustments are `none`; in the idle, raise and empty recordings every
stroke is `none`, whatever it looks like (e.g. `idle_192319/1` and `raise_192319/1, /11`, arm raises
straight up that the current bridge turns into levitate).

**A spell stroke often contains more than the spell** (sessions 1 and 2; session 3 rarely: 3 swipe ups
raised straight from the hanging arm, `raise+swipe_up`). The student often raised the arm straight into
the spell or lowered it right after, without a pause, so the segmenter cut one stroke:

| parts of spell strokes | session 1 | session 2 |
|---|---|---|
| the spell alone | 6 | 18 |
| thrust+return (stab and pull back in one) | 5 | 1 |
| raise+spell | 8 | 2 |
| spell+lower, spell+return | 2 | 2 |
| raise+spell+lower, raise+thrust+return(+lower) | 1 | 11 |
| circle+circle (uncertain) | 0 | 1 |
| all spell strokes | 22 | 35 |

8 of the 9 session-2 zigzags are `raise+zigzag+lower` (2.7-3.8 s, 5.2-6.5 m of path). A classifier
must find the spell inside such strokes, as the bridge's does by trimming up to 30 % at either end.

**How the labels were made.** Every stroke was looked at by a person (not taken from the
classifier): printed summaries in time order (start and end position, extent, path length, direction
reversals, the gap to the previous stroke) and front / side / top plots of each stroke plus an
x/y/z-over-time overview per recording (`ml/labeling/inspect_strokes.py --plot`). The order of the
strokes makes most cases plain (raise, spell, lower, raise, spell, lower ...); direction and shape
settle the rest (a return goes back the way the spell went, a lowering ends in the rest pose). The
result is the table `REVIEWED` in `ml/labeling/label_strokes.py`, one row per stroke with its parts
and notes. As a second opinion, simple shape rules for each spell recording (thrust: 35 cm toward the
screen in front of the chest; swipe up: rises 60 cm and ends above the shoulders; circle: path of 0.9 m,
0.3 m high, 2 left/right reversals; zigzag: path of 1.2 m, 0.4 m wide, 2 left/right reversals; the
circle and zigzag rules were widened for session 3's smaller gestures) agree with the review on 256 of
257 records. The exception, `zigzag_165505/31`, is a piece (legs 1 and 2 of a zigzag, then a hand-joint
jump and `lost_tracking`) that the rule takes for a zigzag; the review keeps `zigzag_piece`.
Session 3 was labeled the same way (19 Nov 2026); the labels of sessions 1 and 2 did not change.

## Training and evaluating with it

The agreed protocol (everyone uses exactly this):

- **Leave one session out** ("cross-session"): for each session, train on all the other sessions and
  test on it (with two sessions this was train 1 / test 2 and train 2 / test 1).
- **Leave-one-repetition-out** within the pooled data: hold out one `rep_group` at a time. A spell
  stroke starts a group; the raise or adjustment before it and the lowering or return after it belong
  to the same group, so a test spell never has its own return stroke in the training data. In the
  idle, raise and empty recordings every stroke is its own group.
- Report per gesture: correct, wrong spell, missed (no cast or `cast_fail`), and **false spells** on
  the `none` strokes. False spells matter most: a model that misses a few spells beats one that casts
  spells the player did not make.
- Augment only the training folds.
- Report `uncertain` strokes separately (or leave them out); there is only one.
- A joined record and its pieces are one repetition (same `rep_group`), so a held-out joined zigzag
  never has its own pieces in the training data.

There are 105 spell groups (`/r<n>`) and 47 single-stroke groups (`/s<n>`) of the idle, raise and
empty recordings, 152 groups in all (sessions 1 and 2 alone: 57 + 26 = 83, as before).

Things to keep in mind:

- **The sessions differ in style**, so cross-session is the hard, honest test. Session 2's ready
  position is higher (the tip at about y = +0.1 m before a thrust, session 1: about -0.1 m). Session
  2's swipe up starts at the chest, first dips down and forward and then sweeps up and back (an arc in
  the side view); 4 of session 1's 6 swipes are raised straight from the hanging arm. Session 2's
  zigzags include the raise and the lowering. Session 3 (paper wand) draws smaller gestures (circles
  0.2-0.6 m wide, zigzags 0.5 m wide and 0.45 m high, three legs), keeps the wand in front of the body
  between spells, holds it still for 1-2 s after a thrust or swipe up before bringing it back, and
  starts most swipe ups at the chest with a dip to y = -0.65..-0.75 m before sweeping up to +0.45 m.
- **Arm raises look like swipe ups.** A raise in the raise recordings goes from y = -0.8 to +0.0..+0.1 m
  (85-90 cm up); the raise+swipe_up strokes go from -0.72..-0.84 to +0.42..+0.66 m (session 3:
  +0.42..+0.49). Both are upward strokes from the hanging arm; they differ mainly in how high they end
  (the highest arm raise: +0.29 m, `zigzag_162804/0`, raised to where the zigzag starts). Peak speed
  does not separate them: swipes 2.2-7.0 m/s, raises 1.5-3.4 m/s.
- **Return strokes are spells played backwards.** Of the 13 `return` strokes of sessions 1 and 2, 6 are
  thrusts pulled back (the thrust's path in reverse) and 7 come down from a swipe up to the chest (the
  swipe in reverse); session 3 adds 10 thrusts pulled back, 9 ways down from a swipe up and 13 ways back
  up-left after a zigzag. Features that ignore the direction of travel would turn them into false spells.
- **Two spell strokes can never be cast in the current pipeline**, whatever the classifier does,
  because the segmenter fails them before classification: `thrust_162804/6` (`lost_tracking`) and
  `circle_192319/8` (`too_long`, uncertain). Neither can the 3 zigzags of session 3 that tracking cut
  short (they are only pieces, no spell record).
- **Quiet strokes.** Of the 96 spell strokes (not counting joined records), 44 are quiet (`rest_pose`
  25, `follow_through` 19), so the bridge only reports them if they are a spell; a model that rejects a
  stroke sends nothing. Many of session 2's swipe ups began less than 1 s after the return stroke before
  it.

## What the bridge did with them (reference)

`bridge` fields: the templates + veto trained on sessions 1 and 2 (so those two are in-sample; session 3 is
held out; since 19 Nov 2026 the shipped files are trained on all three sessions, `ml/README.md`) and the
bridge's current rules (return strokes, joins; `--swipe-from-rest` off).
`labeling/bridge_report.py` prints these tables (and with `--export FILE` the same for another bridge):

| label | session 1: correct / wrong / missed | session 2 | session 3 (held out) |
|---|---|---|---|
| thrust | 5 / 0 / 1 (the `lost_tracking` one) | 10 / 0 / 0 | 12 / 0 / 0 |
| circle | 5 / 0 / 0 | 7 / 0 / 0 (+ the uncertain one: no spell) | 15 / 0 / 0 |
| zigzag | 5 / 0 / 0 | 9 / 0 / 0 | 10 / 0 / 0 (9 of them joined from pieces) |
| swipe_up | 6 / 0 / 0 | 8 / 0 / 0 | 2 / 0 / 9 |
| none: false spells | 0 of 27 | 0 of 42 | 0 of 83 |

Session 3's swipe ups are the weak spot: the dip-then-sweep ones are vetoed by the `none` templates or
the veto model, the 3 from the hanging arm by the arm-raise `none` templates (with `--swipe-from-rest`:
5 of 11, still 0 false spells).

## The synthetic strokes: `synthetic_strokes.jsonl`

119 textbook gestures from the bridge's own generator (`WandBridge synth`: thrust, circle, zigzag, swipe_up,
seeds 1-6, 5 repetitions each), cut by `WandBridge segments` exactly like the real recordings, with the
same fields (`recording_label` is the gesture; no `label`, `parts` or `rep_group`). They are part of the
training data of the bridge's veto model (`ml/model/train_veto.py`), so it knows that small, plain gestures
are spells too, and they are never used to evaluate. Made by `ml/labeling/export_synthetic.sh` (the same
bridge code gives the same frames).

## Making it again

From the Mac, in the course project folder (the bridge builds only on the Kinect laptop):

```bash
kinect/ml/labeling/export_segments.sh            # -> kinect/ml/work/segments_raw.jsonl (WandBridge segments)
kinect/ml/.venv/bin/python kinect/ml/labeling/label_strokes.py   # -> kinect/ml/data/strokes.jsonl + the counts
kinect/ml/.venv/bin/python kinect/ml/labeling/inspect_strokes.py --plot --input kinect/ml/data/strokes.jsonl
kinect/ml/.venv/bin/python kinect/ml/labeling/bridge_report.py   # what the bridge did with the labeled strokes
```

`label_strokes.py` stops if the export no longer matches the reviewed table (a different number of
strokes or a start time more than 0.05 s off), e.g. after the segmenter or the wand filter changed:
then look at the named strokes again and update `REVIEWED`. Without the laptop, relabel from the
dataset itself: `label_strokes.py kinect/ml/data/strokes.jsonl` (it holds every exported field).
The export is deterministic (two runs gave byte-identical files).

## The class recordings (27 Nov 2026 and later)

Once reviewed (`ml/README.md`, "Retraining with the class recordings"), the class recordings join this file after
the first three sessions; without reviewed tables it is exactly the dataset described above. A class record has the
same fields, with:

| field | class record |
|---|---|
| `file`, `id`, `rep_group` | the path below the class folder: `class-20261127/p01/circle.rec`, `class-20261127/p01/circle/3`, `class-20261127/p01/circle/r2` |
| `session`, `session_id` | one session per person: `MMDD * 100 + person` (`112701`) and `class-20261127/p01`; the session-level empty room is person 00 (`112700`, `class-20261127`) |
| `recording_label` | the take's gesture (`# gesture=`): `thrust` for both thrust-chest and thrust-hip, `raise`, `idle`, `empty` ... |
| `person`, `class_session`, `take`, `variant`, `hand`, `ir_mode`, `export` | from the recording's metadata: `p01`, `class-20261127`, `thrust-hip`, `hip` (chest, hip, mixed or empty), `right` / `left`, `record` / `steer` / empty (no tip recorded), `default` / `irtip` (which export the frames come from) |

The labels come from `data/reviewed/class-YYYYMMDD.tsv` (one row per stroke: `file`, `stroke`, `start`, `end`, `parts`,
`uncertain`, `split`, `note`; the pieces of one spell drawn with stops share a `split` tag and get a joined record, as
`SPLIT_SPELLS`; any spell may be in pieces: `circle_piece` ...), written by `labeling/propose_labels.py --accept` after
a person checked the proposal. `data/strokes.irtip.jsonl` (`label_strokes.py --variant irtip`) is the same with the
class strokes of the `--ir-tip` export and its tables `class-YYYYMMDD.irtip.tsv`. The class recordings themselves
are in `kinect/recordings/class/YYYYMMDD/` on the Mac (not in git).

