# Wand pointing: which aim model points best, and does a small correction help?

With `--aim pointing` the game's pointer is where the wand points on the TV. The bridge's `calibrate-pointing`
shows dots on the TV, records where the player's joints and the wand's infrared tape are while they point at each
dot (the samples file), and fits geometric aim models to them: `hand-tape` (the line from the hand through the
tape), `eye-tape` (from the eye over the tape), `elbow-tape`, and `forearm` (elbow to hand, the fallback while the
tape is not seen). The fitted calibration file says where the TV is and which model is used.

The fit chooses its model on the people who calibrated. These tools check what matters for the game: how well each
model points for a person the fit has **not** seen, and whether a small trained correction on top of the best model
makes that better. Offline Python on the Mac; the bridge needs nothing new (the correction is a few `correction=`
lines in the calibration file, read by `Wand.Core/Pointing/PointingCorrection.cs`).

```
pointing/
  run_all.sh            everything for one folder of samples -> one summary (below)
  folds.py              merges the samples files; training files for the leave-one-out fits
  evaluate.py           the error of every model in cm on the TV and in degrees: per person, distance, dot region,
                        leave-one-person-out, leave-one-distance-out
  train_correction.py   the ridge correction, its leave-one-person-out test, the export (correction= lines)
  synth.py              simple synthetic samples to test these tools (PointingTool synth is the better generator)
  common.py             reading the files, the TV size, the groups, the errors
```

Python: the environment of `kinect/ml` (`kinect/ml/.venv`, numpy and scikit-learn; see `kinect/ml/README.md`).

## Running it on a calibration session

1. Copy the session folder from the laptop (`C:\kinect\class\recordings\pointing-YYYYMMDD\`, one sub-folder per
   person with `calib-HHmmss.samples.tsv`) to the Mac, e.g. to `kinect/ml/work/pointing-data/`.
2. Run (from the course project folder):

   ```bash
   kinect/ml/pointing/run_all.sh kinect/ml/work/pointing-data/pointing-YYYYMMDD
   ```

   It needs the C# `PointingTool` (`kinect/src/PointingTool`) for the fits: with the .NET SDK installed it is built
   automatically; otherwise set `POINTING_TOOL` to a command that runs it (`POINTING_TOOL="dotnet /path/PointingTool.dll"`),
   or `MCS` and `MRUN` to a compiler script and runner (`$MCS out.exe files.cs...`, `$MRUN out.exe args`). Without a
   tool the fit step is skipped and only predictions already in the folder (`pred.tsv`) are evaluated.
3. Output in `kinect/ml/work/pointing/<folder name>/`: `evaluate.txt`, `correction-report.txt`, `calibration.txt`
   (the fit on everybody), `correction.txt`, and `calibration.corrected.txt` only if the correction helped.

What it does: one fit on everybody (`calibration.txt`, `pred.tsv` = every model's prediction for every frame); for
every person a fit without that person, and for every distance a fit without that distance, each predicting all
frames (`folds/`); then `evaluate.py` and `train_correction.py` on those.

Person ids must be unique across the files (the calibration numbers people per session folder: p01, p02, ...).
Rounds keep their asked distance (`distance_hint`); without one the measured distance is rounded to 0.5 m.

## Reading the summary

- **in-sample**: every model on the frames it was fitted on: optimistic. `valid` = frames with a prediction (tape
  models need the tape), `bias` = the typical error of a dot hold's median point (what a correction could remove),
  `jitter` = how much the frames of a hold scatter around it (noise; the live filter smooths it).
- **leave-one-person-out**: each person scored with a fit that did not see them. This is the number to compare models
  by. If another model than the fitter's choice is clearly better here, refit with `--models <name>`.
- **correction**: the base (the chosen model, fitted without the person) against base + ridge correction (trained
  without the person), per held-out person. The verdict says **HELPS** only if, leave-one-person-out, the median
  error drops by at least 0.5 cm and 5 %, the 90th percentile does not get worse by more than 1 cm, at least 60 % of
  the people get better and nobody gets worse by more than 1 cm. Otherwise: do not use it.
- **heavy**: gradient boosting on the same features, for comparison only (never exported). It counts as a clear win
  only if it also beats the ridge in the dot check: a flexible model can learn to pull the pointer onto the 13
  calibration dots, which looks good on the dots and is wrong elsewhere, so the check holds the person's dots out of
  training too (in four groups).
- **C# check-correction**: the C# code computes the same features and corrected pointer as the Python (to 1e-5).

## Using the correction

Only when the verdict says HELPS: copy `calibration.corrected.txt` to the laptop as the pointing calibration
(`C:\kinect\pointing\pointing.txt`). The correction belongs to that fit: it is only applied when the file's `model=`
is its `correction=base` (the calibration's one-line description then ends in "correction on"). After a new
calibration on the
laptop, run the tools again instead of copying old `correction=` lines into the new file.

The correction (`train_correction.py`, `FEATURES`): `du, dv = bias + sum of w * clamp(feature, lo, hi)`, each clamped
to +-0.08 of the screen, on the base model's (u, v) (after its fitted affine, before the live filter); for a tape
model only on the frames where the tape is seen. The features, Kinect camera space in metres:

| name | value |
|---|---|
| `u0`, `v0`, `u0v0`, `u0sq`, `v0sq` | the pointer from the screen centre (u - 0.5, v - 0.5), their product and squares |
| `hand_dx`, `hand_dy`, `hand_dz` | the hand relative to the spine at the shoulders |
| `dist` | the player's distance from the sensor - 2 m |
| `side` | the player's sideways place |
| `tape_forearm` | the angle between the wand (hand to tape) and the forearm (elbow to hand), radians |

Ridge regression on standardised features, every dot hold weighted the same, outliers (error above median + 4 MAD,
at least 15 cm) left out, the ridge strength chosen by an inner leave-one-person-out. The correction is zero-mean:
on its training frames it does not move the pointer on average, it only makes the error depend less on where the
player stands, how they hold the arm and where on the TV they point. (A constant shift is the fit's job. In a
leave-one-person-out test it looks useful for a false reason: without the held-out person the fit leans toward the
others, and their mean error then points toward people like the held-out one; in the final fit on everybody that is
gone.) `<out>.check.tsv` holds rows
with the inputs, features and expected results for the C# check (`PointingTool check-correction`).

## Results on synthetic data (29 Nov; no real data yet)

`PointingTool synth`: people at 1.5-3 m with an aiming habit (along the wand or sighting over it), a personal aiming
offset (about 2.5 degrees), joint noise, tape dropouts and reflections. Leave-one-person-out median error in cm, with
the fitter as it was on 29 Nov afternoon (the numbers move when the fitter changes):

| synthetic set | people | fitter's choice | hand-tape | eye-tape | elbow-tape | forearm | ridge correction | heavy |
|---|---|---|---|---|---|---|---|---|
| sighting habit, Kinect below the TV | 3 | eye-tape | 21.0 | **12.2** | 20.6 | 41.8 | 12.2 -> 12.3, no | 9.9, clear win |
| wand habit, Kinect above | 3 | eye-tape | 16.5 | **9.4** | 14.2 | 32.8 | 9.4 -> 8.8, HELPS | 7.2, clear win |
| mixed habits, below | 4 | eye-tape | **30.1** | 33.3 | 33.6 | 49.5 | 33.3 -> 32.5, no | 30.6, no |
| mixed habits, above | 4 | eye-tape | 41.9 | **41.0** | 45.3 | 57.5 | 41.0 -> 34.8, HELPS | 39.1, no |

- A new player is pointed at worse than the people who calibrated (in-sample eye-tape 8.9 and 7.0 cm per frame in
  the first two sets, 12.2 and 9.4 cm for a new person): a personal aiming offset cannot be learned from other people.
  The error the calibration shows after a round is about the people who calibrated, not about the next player.
- With mixed habits no model is good for everybody (30-40 cm). One person on their own calibration: 5.2 cm
  (sighting habit, leave-one-distance-out). For a demo, the player calibrating themselves is the biggest gain.
- The ridge correction helped in 2 of the 4 sets, by 0.6 and 6 cm.
  A control with an error that generalises on purpose (added, depending on the distance and the hand height) is
  found: 10.0 -> 8.6 cm, HELPS; the same data without it: no help, as it should be.
- The heavy model wins clearly in the single-habit sets. In the one checked (wand habit) the gain comes mostly from
  the pointer position (u, v); extra cubic (u, v) terms in the ridge did not reproduce it robustly (worse with the
  dots held out), so the feature list stays.
