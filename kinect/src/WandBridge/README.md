# WandBridge

`WandBridge.exe` runs on the Kinect laptop. It reads the Kinect v2 (or a recording), picks the
player, estimates the wand pose, recognizes spell gestures and sends JSON messages over UDP to
Unity. The message format is in [`kinect/PROTOCOL.md`](../../PROTOCOL.md) and the recording format
is in [`kinect/RECORDING.md`](../../RECORDING.md).

```
IBodySource ──> PlayerTracker ──> WandEstimator ──> TemplateGestureRecognizer ──> ProtocolWriter ──> UDP / console
(Kinect or       (+ PlayerSelector  (Wand.Core)       (Wand.Gestures; by default    (Wand.Core)      ▲
 recording)       from Wand.Core)        ▲              templates + veto model)                     │ --aim pointing:
                                         │ --ir-tip: the wand's tape seen in the infrared image      │ "screen" = where the wand
                                         │ (IrTipDetector in Wand.Core) or recorded with the frames  │ points (PointingEstimator,
                                                                                                    │ Wand.Core.Pointing)
```

`WandBridge --help` prints the full reference. This file gives examples and explains the
design.

## Building

This builds on the Kinect laptop (.NET SDK plus the Kinect SDK 2.0). The exe targets .NET Framework
4.8 x64, because `Microsoft.Kinect.dll` is a .NET Framework assembly.

```bash
# from the Mac (copies kinect/src to the laptop and builds there)
kinect/tools/remote-build.sh bridge build WandBridge/WandBridge.csproj -c Release
# -> C:\kinect\build\bridge\src\WandBridge\bin\Release\net48\WandBridge.exe

# the bridge's own tests
kinect/tools/remote-build.sh bridge test WandBridge/Tests/WandBridge.Tests.csproj

# on the laptop itself, everything at once (all libraries, tests and the bridge)
dotnet build kinect\src\Wand.slnx -c Release
dotnet test kinect\src\Wand.slnx
```

The tests are in `Tests/` (the `WandBridge.Tests` project, .NET 10 + xunit). A .NET 10 project
cannot reference the .NET Framework exe, so it compiles the bridge's Kinect-free source files
directly (see `Tests/WandBridge.Tests.csproj`); `WandBridge.csproj` leaves the `Tests/` folder out.

The Kinect SDK location comes from `KINECTSDK20_DIR`. The default is
`C:\Program Files\Microsoft SDKs\Kinect\v2.0_1409\`.

The live Kinect only works from the logged-in desktop session, not from an ssh session. Over
ssh, start the exe through `C:\kinect\tools\run-in-desktop.ps1`. replay, eval, train, segments,
synth and listen work anywhere.

The copy the game uses on the Kinect laptop is `C:\Users\Magnus\Desktop\wizard_game\builds\WandBridge`
(`Start Wizard Game.cmd` in `wizard_game` starts it). To update it, stop the bridge and copy everything
in `bin\Release\net48` (including `templates\` and `models\`) into that folder.

## Commands

All examples assume the current folder holds `WandBridge.exe` (or that it is on the PATH).

### run: live Kinect to Unity (the default command)

```bat
WandBridge                                    :: live, to Unity on this PC (127.0.0.1:5065)
WandBridge run --host 192.168.1.20 --port 5065
WandBridge run --verbose                      :: also print every message except "wand"
WandBridge run --verbose-wand                 :: ... including the 30-per-second wand messages
WandBridge run --left-handed --templates my_templates.txt
WandBridge run --classifier templates         :: the templates without the veto model (see --classifier below)
WandBridge run --classifier ml                :: the trained model names the spells instead of the templates
WandBridge run --swipe-from-rest              :: a fast swipe up from the hanging arm counts (off by default, below)
WandBridge run --record recordings\session_01.rec   :: also save the raw session
WandBridge run --ir-tip                       :: wand direction from the tape on the real wand (below)
WandBridge run --ir-record --record play.rec  :: record the tape's tips, but the wand follows the arm (below)
WandBridge run --aim pointing                 :: the pointer = where the wand points on the TV (calibrate-pointing first, below)
WandBridge run --record play.rec --meta "person=p01;gesture=play"   :: extra "# k=v" lines in the recording
WandBridge run --seconds 15                   :: stop by itself (e.g. for run-in-desktop.ps1)
WandBridge run --skip-mic-check               :: leave out the Kinect microphone check (below)
```

Stop it with Ctrl+C. On exit, any open cast gets its `cast_fail` and Unity is told the player
left. With `--record` the last line is the [summary line](#the-summary-line-record-and-run---record).

#### The Kinect microphone check (Windows 11)

On Windows 11 the Kinect stalls and resets every 10-15 s while Windows' audio enhancements are on
for its microphone, and Windows Update can turn them back on (see
[`KINECT-WIN11-NOTES.md`](../../KINECT-WIN11-NOTES.md)). So `run` and `record` check that setting
before they open the Kinect, and turn the enhancements off if they are on:

```
Kinect microphone (Microphone Array (Xbox NUI Sensor)): audio enhancements are off. Good.
```

- The microphone is found by name ("Xbox NUI Sensor") with Windows' MMDevice API, so its id is
  not hard-coded. The setting (`PKEY_AudioEndpoint_Disable_SysFx`) is read and written through
  `IPolicyConfig`, like `kinect/tools/kinect-mic-enhancements.ps1` and the Sound control panel
  (`KinectMicCheck.cs`, `WindowsAudioEndpoints.cs`).
- On the Kinect laptop the bridge could turn them off without administrator rights. The Kinect then
  needed about 40 s to deliver frames again, without a restart (tested November 2026).
- If it fails, the bridge prints a warning that says how to fix it by hand, and starts anyway. It
  never waits more than 5 s for Windows.
- `--skip-mic-check` leaves the check out (for example on a PC without a Kinect).

### record: make a recording for training and tests

```bat
WandBridge record recordings\circle_01.rec --seconds 30
WandBridge record recordings\wave_01.rec --label wave       :: a new gesture
```

- The label (the gesture name) defaults to one taken from the file name: `circle_01.rec` gives
  `circle` and `swipe_up_02.rec` gives `swipe_up`. It is saved as `# label=` in the file.
- The recognizer runs during recording and prints every spell it sees, so you get feedback right
  away. Nothing is sent to Unity.
- Every frame is written immediately, so Ctrl+C never loses the recording.
- An existing file is never overwritten. A recording that got no frames at all (no sensor) is
  deleted again, so you can simply retry with the same name.
- At the end it prints in how many frames a player was tracked, and warns if nobody was (such a
  recording is of no use for `train` or `eval`).
- `--ir-tip`, `--ir-record` (and `--wand-length`) as for `run`: the infrared tips are saved with the
  frames (see "--ir-tip" and "--ir-record" below).
- `--meta "k=v;k=v"` adds metadata lines (`# k=v`) to the file, after the bridge's own ones. Items
  are split at `;` (empty items are skipped), each at its first `=`, and both sides are trimmed;
  values may be empty and may contain `=` and spaces. Keys: letters, digits, `_`, `-`, `.`, each
  once, and not one the bridge writes itself (`label`, `created`, `source`, `tool`, `ir_tip`,
  `ir_mode`, `wand_length`). A `hand=` item must agree with `--left-handed` (it is not written twice).
  Line breaks, tabs and other control characters are refused. A mistake is a usage error (exit 2)
  before the Kinect is opened. `run` takes `--meta` only together with `--record`.
- The label defaults to `--meta gesture=` when that is given (`thrust-hip.rec` with
  `gesture=thrust` is labelled `thrust`); `--label` always wins.
- The last line is the [summary line](#the-summary-line-record-and-run---record).
- For the class training kit (`kinect/tools/class`), each take looks like:

  ```bat
  KinectRecorder record C:\kinect\class\recordings\class-20261127\p01\thrust-hip.rec --seconds 35 --ir-record --skip-mic-check --label thrust --meta "person=p01;take=thrust-hip;gesture=thrust;variant=hip;hand=right;session=class-20261127"
  ```

  (`KinectRecorder.exe` is a renamed copy of `WandBridge.exe` with its `.exe.config`; templates and
  models are looked up next to the program, whatever its name.)
- How to record good takes:
  - Stand in front of the sensor before the recording starts and hold still for the first second:
    the bridge needs 0.5 s to pick you as the player, and a movement in that time is lost.
  - Do the gesture 5 to 10 times.
  - Hold the wand still for a moment before and after each one.
  - Raising the arm into position before each one and lowering it afterwards is fine for the four
    built-in gestures: `train` leaves those movements out (see below). For a new gesture, bring the
    arm back slowly: there every complete movement becomes a template.

### replay: the run pipeline from a recording

```bat
WandBridge replay recordings\circle_01.rec --verbose
WandBridge replay recordings\session_01.rec --loop --speed 0.5
```

- Frames are played in real time at their recorded timestamps.
- Status messages say `"sensor":"replay"`.
- A long sensor stall in the recording is shortened to 2 s (of recorded time). That is still long
  enough to count as a stall.
- `--speed` divides all the waiting, and the bridge's stall and player timeouts (1 s, 0.2 s and
  0.5 s, see below) are divided by it too. So the replay sees exactly the stalls and body drops
  that are in the recording, at any speed. (Very high speeds depend on the PC keeping up.)
- `--loop` starts again after a 0.75 s pause: longer than the wand filter's 0.5 s reset gap,
  shorter than the 1 s stall timeout. Timestamps keep increasing, as they would with a live sensor.
- A recording marked `# hand=left` is replayed left-handed.
- `--ir-tip` takes the wand's direction from the tips recorded with the frames (a recording made with
  `--ir-tip` or `--ir-record`), as the live run did; on a recording without tips it stops with an error.
  On a recording made with `--ir-record` it says so: live the tips did not steer, here they do.

Use replay to work on Unity without a Kinect.

### synth: a synthetic recording (no Kinect needed)

```bat
WandBridge synth recordings\synth_circle.rec circle --seed 7 --repeat 5
WandBridge synth recordings\synth_zigzag.rec zigzag
```

A person stands 2 m in front of the sensor and performs the gesture (`thrust`, `circle`, `zigzag`
or `swipe_up`) K times, with pauses in between. How it is made:

- The wand tip path comes from the gestures library's generator, `GestureSynth`. That gives
  realistic noise, speed changes and random size and tilt.
- The path is converted back into Kinect camera space with the inverse of the game-space mapping:
  `k = (gx + sx, gy + sy, sz - gz)`.
- A two-bone arm is then placed so that the WandEstimator measures exactly that tip again.
- The same seed always gives the same file.

### eval: offline check of recordings (for tuning)

```bat
WandBridge eval recordings\*.rec
WandBridge eval recordings\circle_01.rec --templates my_templates.txt
```

Eval runs every recording through the same pipeline as `run`, as fast as possible. A simulated
clock makes stalls behave as they would live. It runs on the recorded time, and a jump of the
recorded clock backwards (a Kinect clock reset) simply adds nothing.

A file that cannot be read gets an `error:` line and a `CHECK (unreadable: ...)` line in the
summary, and eval goes on with the next file. `--ir-tip` uses the tips recorded with the frames (see
"--ir-tip" below) and prints in how many of the player's frames the tape was seen; with it, a
recording without tips counts as unreadable.

For each file it prints every event the game would get, with the classifier's scores, and then a
verdict:

- `OK`: every cast gave the labeled spell. For synthetic files it also checks the number of casts
  against `# repeat=`.
- `CHECK`: something else happened.

The exit code is 3 if any file needs a check. Example output:

```
== synth_circle.rec: label 'circle', 524 frames, 17.4 s
     0.000  player 72057594037927943 appeared
     1.800  cast_start
     2.667  spell shield (circle, confidence 0.82, 1.00 s)   [circle 0.82, zigzag 0.00, ...; margin 0.82]
  ...
  5 cast(s), spells: 5x circle, fails: none -> OK
```

### train: gesture templates from recordings

```bat
WandBridge train my_templates.txt recordings\circle_*.rec recordings\zigzag_*.rec
WandBridge train only_mine.txt recordings\*.rec --no-defaults
WandBridge eval recordings\*.rec --templates my_templates.txt     :: check before using them
WandBridge run --templates my_templates.txt
```

Each recording goes through the live player selection and wand estimation. The gesture
`Segmenter` cuts it into movements, and the movements that are the gesture become templates
(`GestureTemplates.SelectTrainingSegments`):

- For the built-in gestures (thrust, swipe_up, circle, zigzag) a movement is kept only if the
  built-in templates rate it closest to the recording's gesture, with a confidence of at least 0.4
  (`GestureTemplates.TrainMinConfidence`). This leaves out raising the arm into position before
  each repetition, lowering it afterwards, and other stray movements. A gesture with the arm raised
  or lowered without a pause still counts (the classifier trims a lead-in or follow-through).
- For a new gesture every complete movement becomes a template, so record only its repetitions.
- It prints the durations of the movements that were kept, and when the left-out ones happened
  (seconds from the start of the recording, as `eval` prints them). Check the result with `eval`.

Only list recordings of gestures: `idle_*.rec` or `empty_*.rec` would become gestures named
`idle` and `empty`.

Where the gesture name comes from:

- The `# label=` line, used as written. A label like `circle_01` also counts as `circle`.
- Otherwise the file name: `swipe_up_03.rec` gives `swipe_up` and `wave_1.rec` gives `wave`.

A new name becomes a new gesture. Its spell name is the gesture name, until it is added to
`SpellBook` and PROTOCOL.md.

The built-in templates are kept unless you pass `--no-defaults`. Wildcards (`*.rec`) are expanded
by WandBridge itself, because cmd.exe and PowerShell do not expand them.

All recordings are read before anything is written: the first one that cannot be read stops
`train` with an error, and the output file is not written (or changed).

#### The templates shipped with the bridge: `templates\gestures.txt`

`run`, `replay`, `record`, `eval` and `segments` use `templates\gestures.txt` next to
`WandBridge.exe` when no `--templates` is given (the build copies `src\WandBridge\templates\gestures.txt`
there); without that file they fall back to the built-in templates. By default a veto model checks the
templates' spells (`--classifier` below). The file holds 250 templates,
made from the labeled strokes of the three recording sessions in `kinect/recordings/real` (one player,
right hand, about 2 m from the sensor, the third session with a paper wand; the dataset is
`kinect/ml/data/strokes.jsonl`):

- the 15 built-in templates,
- 91 spell templates: every labeled spell movement (15 thrust, 27 circle, 24 zigzag, 25 swipe up), the
  whole movement as the segmenter cut it, also when the arm was raised into it or lowered after it (a
  zigzag drawn with stops at the corners: its pieces joined). Not the third session's thrusts: those short
  pushes forward from the chest made bringing the wand back out after pulling it to the chest a bolt, and
  the other templates recognize them anyway,
- 144 `none` templates (`GestureTemplates.NotASpell`): every movement that is not a spell (arm raises,
  lowerings, return strokes, fidgets, pieces of zigzags). A movement that matches a `none` template about as well as a
  spell is not that spell: the spell must be at least `RecognizerOptions.RejectMargin` (0.1)
  confidence better. This is what stops this player's arm raises from becoming levitates.

`train` cannot make this file, because it does not know which movements are not spells. It is
made from the labeled dataset, on the Mac, with (the same dataset always gives the same file; a
comment above each template names the movement it came from):

```bash
kinect/ml/.venv/bin/python kinect/ml/templates/make_templates.py
```

How the recipe was chosen, and the honest results (cross-session and leave-one-repetition-out),
are in [`kinect/ml/templates/README.md`](../../ml/templates/README.md). In short, with templates
trained without the movements they are tested on (three sessions, the templates alone): 93 of 104 real
spells recognized and no false spell in 152 non-spell movements (leave-one-repetition-out); trained on two
sessions and tested on the third, 78 of 104 and 1 false spell, because the sessions differ in style. The
default classifier (with the veto) gives 93 and 76 of 104, with no false spell.

To add a new player's style: record new takes, export and label their movements
(`kinect/ml/README.md`), run `make_templates.py`, rebuild, and check with
`WandBridge eval recordings\real\*.rec`. `train` still works for quick experiments and for new
gestures, but its output has no `none` templates.

### segments: every movement as JSON lines (for datasets)

```bat
WandBridge segments recordings\real\*.rec --out C:\kinect\tmp\segments.jsonl
```

Runs each recording through the same player selection, wand estimation and recognizer as `train`
and `eval`, and writes every movement the gesture `Segmenter` found, one JSON object per line. It
lists also the movements the game never hears about: raising the arm from the rest pose and return
strokes right after a cast (the quiet ones, see "Getting ready is not a spell" below); with `--ir-tip`
the wand poses use the tips recorded with the frames (a recording without them stops it). Each line has
the movement's wand frames (time, tip, direction, speed, tracked), how the segmenter ended it
(`completed`, `too_long`, `lost_tracking`), why it was quiet (`rest_pose`, `follow_through`, `return`),
what the game got (`spell`, `cast_fail` or `silent`) and how many movements the classification spanned
(`bridge_joined`: 1, or 2-3 when it was joined with the pieces before it). Twitches smaller than the
segmenter's 12 cm confirm distance are not listed: they can never become a cast. `--swipe-from-rest`
exports what the bridge does with that option.

The labeled dataset in `kinect/ml/data` is made from it (`kinect/ml/labeling/export_segments.sh`);
`kinect/ml/data/README.md` describes the fields. The code is in `StrokeExport.cs`: a second
`Segmenter` with the recognizer's options gets the same poses, so it cuts exactly the same movements,
and the recognizer's events at the same pose say what the game was sent. The tests check that the
casts it lists are exactly the ones `eval` sends.

### --classifier: which classifier names the movements

```bat
WandBridge run                                       :: the default: --classifier combined
WandBridge eval recordings\real\*.rec --classifier templates
WandBridge eval recordings\real\*.rec --classifier ml
WandBridge replay recordings\real\circle_192319.rec --classifier ml --model my-model.txt
```

`run`, `replay`, `record`, `eval` and `segments` take `--classifier combined|templates|ml` and, with
`combined` or `ml`, `--model FILE`. Only the step that names a finished movement changes; the segmenter,
the quiet casts (rest pose, follow-through, return), the joins, the minimum spell size (`too_short`) and
the messages are the same for all three.

### --swipe-from-rest: a swipe up straight from the hanging arm (off by default)

Raising the arm from the hanging position has the shape of a swipe up, so the recorded arm raises among
the `none` templates veto a swipe up that starts with the arm hanging (the rest pose: the tip more than
0.6 m below the shoulders). With `--swipe-from-rest` (`run`, `replay`, `record`, `eval`, `segments`), such
a movement is a `levitate` if it ends clearly above the head (at least 0.35 m above the shoulder centre),
at least 1 m higher than it started, after reaching 2 m/s, the templates find it a good enough swipe up
apart from the `none` templates, and the veto model does not object (`RecognizerOptions.SwipeFromRest`).
Everything else from the rest pose stays a quiet "getting ready". Measured with the shipped templates +
veto on the 3 real sessions (`kinect/ml/labeling/bridge_report.py`): the 3 swipes from the hanging arm of
session 3 become levitates (11 swipe ups: 2 -> 5), no false spell on the 152 non-spell movements (24 arm
raises, 41 lowerings, idle, empty), and none on the 1300 synthetic everyday and spell-shaped movements.
It is off by default anyway: other big, fast upward movements (stretching, waving above the head, raising
a hand to ask a question) were not recorded and could become levitates.

- **`combined` (the default).** The templates (`templates\gestures.txt` or `--templates`) decide as they
  would on their own. Then a small trained model, the veto (`models\veto.txt` next to `WandBridge.exe`, or
  `--model FILE`), looks at the same movement: if "none" (not a spell) is its most likely class, the spell is
  dropped and the movement gives `cast_fail` `unrecognized` (or nothing, for a quiet movement), with the
  templates' best guess as `best`. The veto never casts a spell and never changes which one it is.
  `eval` shows its probability for "none" as `veto` among the scores. Code: `Wand.Gestures.Ml.TemplatesWithVeto`;
  the model is a small neural network (one hidden layer of 32 units) on 80 numbers that describe the
  movement (where it starts and ends, its size, direction of travel, turns, speed, its shape), trained by
  `kinect/ml/model/train_veto.py` on the labeled real strokes and on synthetic textbook gestures.
- **`templates`.** The templates alone (what the bridge did before; see "The templates shipped with the
  bridge" above).
- **`ml`.** A small neural network (`models\gesture-mlp.txt`, or `--model FILE`; one hidden layer of 16
  units) names the movement instead of the templates: it gives a probability for none, thrust, circle, zigzag
  and swipe_up, and the most likely spell is cast if it is more likely than "none" and at least as likely as
  the model's threshold. `eval` prints the probabilities. Trained by `kinect/ml/model/train_final.py`.

Why `combined` is the default (the agreed evaluation on the real recordings, trained on one session and
tested on the other, and synthetic movements no classifier was trained on; details in
[`kinect/ml/README.md`](../../ml/README.md)):

| | real spells recognized | real non-spell movements that became spells | synthetic everyday movements that became spells | synthetic textbook gestures recognized |
|---|---|---|---|---|
| `templates` | 28 of 56 | 2 of 69 | 0 of 1100 | 393 of 400 |
| `ml` | 46 of 56 | 1 of 69 | 192 of 1100 | 118 of 400 |
| `combined` | 28 of 56 | 0 of 69 | 0 of 1100 | 371 of 400 |

A model file that is missing or broken stops the command with an error that names the file, so deploy the
whole output folder (`templates\` and `models\`). The inference is plain C# in `Wand.Gestures/Ml`
(`StrokeFeatures`, `MlpModel`, `MlStrokeClassifier`, `TemplatesWithVeto`), no packages; tests check that
it gives the same probabilities as Python on every stroke of the dataset.

### --ir-tip: the wand's direction from the infrared tape (off by default)

```bat
WandBridge run --ir-tip                                     :: live: the wand points from the hand to the tape
WandBridge run --ir-tip --wand-length 0.38                  :: the same, with the wand's length fixed
WandBridge run --ir-tip --record recordings\session_ir.rec  :: also save the session, with the tips
WandBridge replay recordings\session_ir.rec --ir-tip        :: replay it with the recorded tips
WandBridge eval recordings\session_ir.rec --ir-tip
```

Without the option the Kinect cannot see the wand: the bridge infers its direction from the arm (elbow to
hand, nudged by the hand tip) and puts the tip 0.25 m from the hand along it (`WandEstimator`). The players
now hold a real wand with retroreflective tape at its tip. The Kinect lights the room with its own infrared,
and the tape sends it straight back: it saturates the infrared sensor (65535) whenever it is seen, while
skin reads 1,000-2,000. With `--ir-tip` the bridge finds the tape near the player's wand hand in every frame
and points the wand from the hand toward it. Without `--ir-tip` everything is exactly as before.

How it works:

- **Reading the Kinect** (`KinectIrBodySource.cs`). `run --ir-tip` opens one `MultiSourceFrameReader` for
  bodies, infrared and depth instead of the body reader, so each infrared image belongs to the bodies it came
  with (the reader setup of the infrared probe that ran on the laptop; the depth frame is read and dropped).
  All three frames are acquired, copied and disposed first thing, before any processing: a frame held too
  long expires and an undisposed one blocks the reader; a missing frame reference or an expired (null) frame
  never throws. The infrared image goes into one of two reused buffers (the other keeps the previous image
  until the stuck-pixel learner has had it). A frame whose infrared image is missing (expired, unreadable)
  still delivers its bodies, it just has no tip. Without `--ir-tip` the bridge opens exactly the body reader
  it always did (`KinectBodySource.cs`).
- **Finding the tape** (`IrTipDetector` in `Wand.Core/IrTip`). Once the pipeline has picked the player, their
  hand and head joints are mapped to infrared pixels with the `CoordinateMapper`. The tape is a saturated
  spot (at least 30000), and the tip is the spot's far end: the mean of its pixels within 1.5 px of its pixel
  farthest from the hand, so tape wrapped round the last 5-10 cm of the wand, or a reflective end cap, gives
  the wand's end and not the middle of the band (a small spot, a strip seen end-on, gives its centre as
  before). That end lies 0.08-0.45 m from the hand in the image (measured at the hand's depth); the spot is not
  within 0.11 m of the head (glasses glint, and can saturate when they face the camera), at most 30 cm² (not a
  white sweater or a lamp), without stuck pixels. Of several such spots, the one whose end is nearest the
  previous tip (if that is at most 0.15 s old and the jump at most 0.2 m), else the largest. Stuck pixels (saturated in at least 90%
  of the last 300 frames; the laptop's Kinect has one) are learned while the bridge runs, also from the
  frames before a player steps in, never hard-coded. The spot taken for the tape is left out of that count
  whenever it moved since the previous frame (a hand always jitters), so a tape held still through a long
  scene is not learned as stuck pixels, while a stuck pixel taken for the tip (it never moves) still is.
- **Where the tip is.** The depth at the tape's own pixels is mostly invalid, and the pixels around a thin
  tip read the wall behind it, so the depth image is not used: the tip lies on the camera ray through the
  spot's far end (from the mapper's depth-frame-to-camera-space table, `PixelRayTable.cs`), at the wand's
  length from the hand. The ray meets that sphere twice, at mirror images across the plane through the hand
  square to the ray. The detector reports the point nearer the camera; the estimator takes the farther one
  when the arm points away from the camera along the ray, so the tip is on the arm's side. (Always taking
  the nearer point put a wand in line with the arm more than 20 degrees off in 8.6% of the raised-arm frames
  of the real recordings, in 20% during swipe up; an upright wand above the camera's axis already points
  away from it along its ray.)
- **The wand's length.** Measured while playing: the 95th percentile of the hand's distance from the camera
  ray through the tape's far end over the last 600 frames in which it was seen and moved (the tape is on that
  ray at the wand's length from the hand, so the distance is the wand's length when the wand is square to the
  ray, as when it is swung across the camera, and less otherwise; a reflection in the room stands still, so it
  cannot pull the length up to the search radius), kept within 0.25-0.60 m (and never more than the 0.45 m
  search radius), starting at 0.37 m until 60 such frames. Not the distance in the image at the hand's depth:
  a tip nearer the camera than the hand looks longer there, and on a synthetic 0.40 m wand that came out
  0.5-3.6 cm long (2.5 m to 1.2 m from the sensor), which tilts a wand held across the camera toward it.
  Hand-joint jitter still makes it up to about 1 cm long (with 1 cm of jitter). `--wand-length M` (0.2-0.8 m, `run` and `record`) fixes it instead; a length over
  0.40 m also widens the search radius to the length + 0.05 m, so a longer wand is found across the camera.
- **Only the direction changes, and only slowly on its own.** The tape is seen in about half of the
  frames, so how the estimator (`WandEstimator`) takes it over and hands back matters most: every turn of
  the direction moves the published tip, and a quick one looks like a stroke. (A first version blended the
  tape in over 0.1 s and out over 0.2 s; with the wand 35 degrees off the arm and the tape coming and going,
  a raised, still arm gave 24 cast_start + cast_fail a minute.) Now:
  - the tape appears or comes back: within 10 degrees of the wand's direction it is taken at once, else the
    wand turns to it at most 60 degrees a second (the tip at most 0.26 m/s), and only while the hand is
    still (below 0.15 m/s), so a turn never adds its own movement to a stroke; once there, the wand follows
    the tape, wrist flicks included (a change faster than 900 degrees a second is a jumping hand joint or
    another spot: turned, not followed);
  - the tape is lost: the wand keeps its direction relative to the arm (it turns with the arm) for 1 s,
    then turns back to the arm's direction at 45 degrees a second, again only while the hand is still;
  - a spot more than 110 degrees from the arm's direction is ignored (a reflection behind the hand).

  The tip sent to Unity stays hand + direction x 0.25 m, the lever the gesture templates were made with,
  and the usual filters smooth it. What gets better: a bent wrist and a wand held at an angle to the
  forearm now show. In the synthetic tests (tape records added to the real recordings) the arm held still
  with the tape flickering at any angle gives no cast; the spell recordings lose a few spells against the
  skeleton alone when the wand is held 25-45 degrees off the arm (the templates were trained on the arm),
  none when it is in line.
- **The log line.** Every 5 s, for example `ir tip: seen 55% (5 s), wand length 0.37 m, stuck pixels 1`: in
  how many of the player's frames the tape was seen, the wand length in use, and the stuck pixels found.
  The totals come at the end. A replay prints the same line from the recorded tips (without stuck pixels).
- **Robustness.** An exception in the tip search (mapping or detector) only means "no tip" for that frame
  (the first 3 are printed); the skeleton keeps the wand going and the player is not reset.
- **Recordings.** `run --ir-tip --record FILE` and `record --ir-tip` save each frame's tip in the recording
  with its frame, and `# ir_tip=on`, `# ir_mode=steer` (plus `# wand_length=` when it was fixed) at the top.
  `replay`, `eval` and `segments` with `--ir-tip` use those tips, so they reproduce the live run; on a
  recording without tips they stop with an error (`eval` counts that file as unreadable and goes on). Without
  `--ir-tip` they ignore the tips, and a recording made without `--ir-tip` is the same as before
  (`kinect/RECORDING.md`).

What a probe measured with the real wand in the real room (November 2026): with these rules the tape was
found in 52-55% of the frames during spells, but in 13% while the wand pointed at the screen (the tip faces
the camera end-on or hides behind the hand), with no frame-to-frame jump of the tape over 15 cm, and the
calibrated length came out at 0.39 m. The room had other saturated reflections 0.5-1.2 m from the hand, and
one sensor pixel was saturated in every frame. **Caveat:** in that probe run (the one with the full infrared
images, `src/TestData/ir`) the Kinect tracked a person standing behind the wand holder, so these rates show
that the detector works on real infrared images, not how often the tape is seen at the hand that holds it.
In an earlier run with the wand holder tracked (one player at about 1.6 m), the tape was about 0.26 m
(median) from the hand in the image and within 0.31-0.33 m in 95% of the frames: the wand is about
0.35-0.40 m from grip to tape. Measure the real share with the first live check below.

#### --ir-record: record the tips, but the wand follows the arm

```bat
WandBridge record p01\circle.rec --seconds 45 --ir-record --label circle   :: collect data: tips saved, poses as without infrared
WandBridge run --ir-record --record p01\play.rec                          :: play as usual, tips saved
WandBridge eval p01\circle.rec                                            :: what the player got live (the skeleton)
WandBridge eval p01\circle.rec --ir-tip                                   :: what --ir-tip would have given
```

`--ir-record` (`run`, `record`) opens the infrared reader and looks for the tape exactly as `--ir-tip` does,
logs and counts it and saves each frame's tip, but the tips never reach the estimator: the wand poses and
the spells are exactly those without infrared (`PipelineSettings.IrTipsRecordOnly`; a test checks the
messages are byte for byte the same). The file says `# ir_tip=on` and `# ir_mode=record`. So one take gives
both versions offline: without `--ir-tip` what the player saw, with it what the tip would have done. Not
together with `--ir-tip` (usage error). `--wand-length` works with both.

#### Before recording: the infrared check (exit code 4)

With `--ir-tip` or `--ir-record`, `run` and `record` first check that the infrared image arrives, before
anything is written (`IrStartCheck.cs`):

- the infrared reader cannot be opened (any exception from the Kinect SDK), or
- frames arrive but 45 in a row come without an infrared image (about 1.5 s; e.g. the image cannot be
  copied, or has another size), or the reader fails on 15 reads before the first frame and keeps failing
  for 2 s (a short burst of read errors right after opening is not a broken reader)

stops the command with **exit code 4**, a one-line reason on stderr ("error: no infrared image: ...",
"Nothing was recorded (exit code 4). Repeat without --ir-record / --ir-tip ..."), no file, and the
summary line with `frames=0 ... file=-`. A script can then repeat the take without infrared. The frame
that proved the image works is not lost: it is the first one processed and recorded. No frame at all in
the first 10 s is not blamed on the infrared image (the Kinect starts slowly or stalls, as it does without
infrared): the command goes on as usual, with a note. `--seconds` of `run` and `record` counts from the end
of this check (the start of the recording loop), so opening the Kinect and the check do not shorten a take.

#### The summary line (record and run --record)

The last line of `record` and of `run --record`, on every way out once the command line was accepted (the
end of `--seconds`, Ctrl+C, no frames, exit code 4, the recorder failing, an error while recording):

```
[summary] frames=1032 player_frames=1001 tape_seen=702 tape_looked=954 wand_length=0.37 spells=5 fizzles=1 file=C:\kinect\class\recordings\class-20261127\p01\circle.rec
```

| field | meaning |
|---|---|
| `frames` | frames saved in the recording (0 when nothing was kept) |
| `player_frames` | frames in which the player's body was seen |
| `tape_looked` | player frames in which the infrared detector looked for the tape (an infrared image came and the wand hand was inside it); 0 without infrared |
| `tape_seen` | of those, the frames in which it found the tape; 0 without infrared |
| `wand_length` | the wand length (hand to tape) at the end, meters with 2 decimals; `0` when unknown or without infrared |
| `spells`, `fizzles` | `spell` and `cast_fail` events the recognizer produced |
| `file` | the recording's path as given, or `-` when no file was kept; always last, so everything after `file=` is the path (spaces included) |

Numbers never use a decimal comma. The spells themselves are in the event lines above it, e.g.
`[  12.34s] spell shield (circle, confidence 0.88, 0.97 s)` and `[  15.02s] cast_fail unrecognized, best circle 0.85 (0.93 s)`.
`run` without `--record` prints no summary line.

**How to tape the wand:**

- Wrap the retroreflective tape all the way round the last 5-10 cm of the wand, so it shows whichever way
  the wand is turned, and over the end, so it also shows when the tip points at the Kinect (end-on was the
  hardest case in the probe).
- Nothing else reflective on the wand or the wand hand: no tape near the grip, no shiny watch, ring or
  bracelet. Keep the tape clean and smooth.
- Hold the wand at its other end. The length is measured from the hand joint (the middle of the palm).

**The first live check:** run `WandBridge run --ir-tip` and cast a few spells. The 5 s line should say the tape
was seen in about half of the frames or more while casting, a wand length close to the real one, and
1 stuck pixel. If the length is clearly off, give `--wand-length`. If the share stays low, check the
taping, and that nothing else bright is near the hand.

### Wand pointing: --aim pointing, calibrate-pointing, pointing-fit

```bat
WandBridge calibrate-pointing                               :: the calibration on the TV (about a minute per round)
WandBridge run --aim pointing                               :: play with it (C:\kinect\pointing\pointing.txt)
WandBridge run --aim pointing --pointing D:\cal\pointing.txt --record play.rec
WandBridge replay play.rec --aim pointing                   :: the same pointer offline, from the recorded tips
WandBridge pointing-fit C:\kinect\class\recordings\pointing-20261129\p*\*.samples.tsv --out pointing.txt --predictions pred.tsv
```

The game's pointer is the `screen` field of the `wand` message. With `--aim box` (the default) it is the wand
tip's place in a fixed box in front of the shoulders, so it is not where the wand points. With
`--aim pointing` it is where the real wand points on the real TV: Wand.Core.Pointing's `PointingEstimator`
gets the player's body and the infrared tip of every frame, casts the ray of the calibrated aim model
(hand -> tape, eye -> tape, elbow -> tape, or the forearm while the tape is not seen) and meets it with the
TV, whose place and size the calibration found. The maths, the models and the file format are Wand.Core's
(`kinect/src/Wand.Core/Pointing/`); the bridge only feeds it and sends the result.

- **Only `screen` changes.** The pointer runs after the recognizer has had the pose: `pos`, `dir`, `tracked`,
  `speed` and every `cast_start` / `spell` / `cast_fail` are exactly those of `--aim box` (a test compares
  the two runs message by message). The recognizer never reads `screen` anyway. `screen` is clamped to 0..1;
  while the pointer has no position (the body missing for a moment), the last one is sent again, and a new
  player starts at the centre.
- **The infrared.** Without `--ir-tip` / `--ir-record`, `--aim pointing` looks for the tape as `--ir-record`
  does: the tips aim the pointer, the wand itself follows the arm as always. With `--ir-tip` the tips also
  steer the wand, as before. If the infrared image cannot be opened, run goes on without it (the pointer
  follows the arm; never exit code 4 for that), with a warning.
- **A missing or bad calibration file** gives one warning and the old box pointer until the game's attunement
  has made one (the infrared stays on for it, record-only). `--pointing FILE` alone means `--aim pointing`;
  `--aim box --pointing FILE` is a usage error.
- **The attunement** (30 Nov): the game's title option (or its C key) runs the `--auto` rounds below with the
  run's own frames over UDP 5066/5067 (`AttuneChannel.cs`, PROTOCOL.md "Attunement"); every saved round is in
  use at once, no spells meanwhile. `run --aim pointing --demo-aimer` is a synthetic player for videos (no Kinect).
- **The lines.** The start-up line says which pointer is used (and the calibration's model and error); every
  5 s `aim: tape 81% hold 7% arm 12% (5 s)` says where the pointer came from (tape = the tape model, hold =
  the tape was lost and its last offset is held, arm = the forearm alone; `lost` = frames without a pointer);
  the end has the totals. A pointer that throws only costs that frame's pointer (the error is printed, at
  most three times), never the player's turn.
- `replay --aim pointing` uses the tips recorded with the frames (also without `--ir-tip`); on a recording
  without tips the pointer follows the arm. run `--record` with a pointing calibration writes `# aim=pointing`.

#### calibrate-pointing

A full-screen window on the TV (the primary display, or `--display N` from the list it prints), dark, with
text large enough to read from 3 m. The Kinect runs with the infrared tape detector (as `--ir-record`).

1. **Intro**: where to stand ("about 2 m from the TV, in front of its middle"), the wand hand, and the live
   status: whether the player is seen (and how far from the Kinect) and how often the tape is seen.
   ENTER (or SPACE) starts; a 4 s countdown shows the first dot (ENTER skips it).
2. **A round**: 13 dots one at a time, the centre first (the 3 x 3 grid at 0.1 / 0.5 / 0.9 and the four at
   0.3 / 0.7, `PointingDots.Standard`; shown in an order that jumps across the screen). Each dot: 1.2 s to
   point at it (a ring shrinks onto it), then 2.0 s to hold (the dot fills: green while the tape is seen,
   orange while not). The hold's frames after its first 0.3 s that have the player's body become samples.
   A dot whose sample window had the tape less than 30 % of the time is shown once more at the end of the
   round. If the player is not seen for 1 s, the round pauses ("I cannot see you") and the dot starts again
   when they have been back for 0.5 s; the interrupted dot gives no samples.
3. **After the round**: all rounds so far are fitted (`PointingFitter`, in the background: "Computing the
   calibration..."), the window shows the chosen model's error on the TV in cm and the table of all models,
   and the calibration is saved to `--out` (default `C:\kinect\pointing\pointing.txt`; written next to it and
   then moved into place, and the file that was there before the session is kept as `pointing.txt.bak`).
   ENTER = another round (it asks to stand elsewhere: 1.5 m, 3 m, 2 m a step to the left / right, then
   anywhere), T = the test mode, ESC = finish.
4. **Test mode** (not with `--no-test`): a cursor where the wand points (the PointingEstimator on the saved
   calibration, coloured by its source: green tape, yellow hold, orange arm) and a target circle that jumps
   elsewhere once the cursor has stayed on it for 1 s. ESC goes back.

**`--auto`** (what "Calibrate Wand Pointing.cmd" uses): no keys. A round starts once the instructions have been up
for 5 s (the first round's 8 s) and the player has been seen for 2 s ("Starting in N s"; "Step in front of the TV" until then). Each round
asks for another grip (as you play; arm stretched out; wand near the chest, aiming with the wrist; a step to the
left; a step to the right), because in play the grip changes from spell to spell and a fit over several grips holds
best. After a round the results stay up for 6 s (the last ones 3 s), then the next round starts, or the session ends: once the chosen
model's score (the mean of its leave-one-dot-out and leave-one-round-out errors) is at most 8 cm after at least 3 rounds, or after
5 rounds (the best calibration so far is saved either way). No test mode. ENTER (start now) and ESC still work.

ESC finishes at any time (during a round the dots so far are kept in the files but not fitted; during the
fit the console waits for it and still saves the result). Alt+F4 and Ctrl+C in the console finish too, and
ENTER / T / ESC also work in the console window when the TV window does not have the focus. However it ends,
the Kinect is released, the recording closed and the samples written. Exit code 0 when a calibration was
saved, 1 when none was, 4 when the infrared image could not be opened.

The files go to `--dir\PERSON\` (default `C:\kinect\class\recordings\pointing-YYYYMMDD\`, the person
`--person` or the next free `pNN` there):

| file | what |
|---|---|
| `calib-HHmmss.rec` | every frame with its infrared tip (the usual recording format, `# aim=calibration`, `# ir_mode=record`, `# person=`) |
| `calib-HHmmss.samples.tsv` | the samples (Wand.Core's `PointingSamplesTsv`: one row per hold frame, `# screen_inches=`, `# left_handed=` ...) |
| `calib-HHmmss.dots.tsv` | one row per dot held to the end: `dot u v round t_start t_end tape_share repeat frames samples distance_hint person` (times on the recording's clock) |
| `calib-HHmmss.pointing.txt` | a copy of the calibration saved last |

Threads: the Kinect is read on a background thread (`CalibrationSensorLoop`: the same player selection as
run, the tip search, the recording), the window runs on its own STA thread and only draws and passes keys on;
the logic (`CalibrationSession`: dots, timing, samples, repeats, pauses, test mode) and the glue
(`CalibrationRunner`: frames in, fit in the background, files) have no WinForms or Kinect in them and are tested.

#### pointing-fit

Fits again from saved samples files, e.g. everyone's of a session together, prints the models' table and saves
the calibration (an existing file kept as .bak). `--screen-inches` defaults to the samples' `# screen_inches=`.
`--predictions PRED.tsv` writes every sample with every model's (u, v) and `best_model`, the input of
`kinect/ml/pointing` (written by Wand.Core, the same file as `PointingTool fit --predictions`).

### listen: a stand-in for Unity (debugging)

```bat
WandBridge listen --seconds 20        :: in one window
WandBridge replay recordings\synth_circle.rec   :: in another
```

It prints every datagram, then counts the messages by type and reports gaps in `seq`. Do not run
it while Unity is using the same port.

## Console output

- A status line once per second: bridge time, sensor (`ok`, `unavailable` or `replay`), frames per
  second, the player's tracking id, whether the wand hand is tracked, and the last event.
- Each event also gets a line of its own: `cast_start`, `spell`, `cast_fail`, player changes and
  sensor changes.
- In a console window the status line updates in place. When the output is redirected (a file,
  a pipe or run-in-desktop.ps1), every status is a plain line.

## How it behaves (design notes)

- **Clock.** The protocol `t` is seconds since the bridge started, from a monotonic `Stopwatch`.
  The Kinect's own frame times (`RelativeTime`) are used only inside the filters and the
  recognizer.
- **Sensor state.**
  - The sensor counts as unavailable after 1 s without frames. If the Kinect itself reports
    `IsAvailable = false`, the limit is 0.2 s.
  - When that happens, the open cast is resolved, the player is reported gone, and the selector,
    estimator and recognizer are reset.
  - Frames always win: if frames arrive, the sensor counts as `ok`.
- **Player** (`PlayerTracker`).
  - The player keeps control while their body (TrackingId) is tracked. A new player is chosen by
    the `PlayerSelector`, which prefers the person nearest the middle at about 2 m.
  - A player who leaves the play area loses the wand: farther than 3.8 m from the sensor or more
    than 1.3 m to the side (the play area plus `LeaveMargin` 0.3 m) for more than 1.5 s
    (`LeaveTime`). Then a person who stands in the play area can take over. Stepping out for a
    moment and back keeps the wand, and so does coming very close to the sensor.
  - Only a real person in the play area can become the player (`PlayerSelectorOptions`): the
    SpineShoulder 0.8-3.5 m from the sensor and at most 1 m to the side, and a torso
    (SpineShoulder to SpineBase) 0.42-0.8 m long, in every frame for 0.5 s (a body missing for up
    to 0.25 s in between keeps waiting). This keeps out phantom bodies: in the test room the Kinect
    reported a small "person" in every frame, 1.4 m to the side, with a torso of 0.25-0.40 m (the
    real player's was 0.52-0.68 m), and it used to become the player as soon as the real player
    left. The Kinect's own Tracked/Inferred flags do not help: the phantom's spine joints were
    "Tracked" in every frame. People shorter than about 1.35 m are not picked either; lower
    `MinTorsoLength` for children.
  - The selector watches every frame, also while someone is playing, so a person who has been
    waiting in the play area can take over at once when the player has left.
  - If the player's body vanishes for up to 0.5 s (the faulty Kinect does this), the player is
    kept and the wand is sent with `"tracked":false`. Nobody else can take over during that time:
    the selector is asked only after it. (Asked earlier, it would pick a bystander on a single
    dropped frame and keep them.)
  - A body that cannot be real is ignored as if it were not there: its SpineShoulder is not a
    number or is nearer than 0.5 m to the sensor (e.g. a glitch frame with every joint at 0,0,0).
  - If a different person takes over, Unity gets `player present=false` for the old id, then
    `present=true` for the new one.
- **Getting ready is not a spell.** A movement that starts with the arm hanging (the wand tip
  more than 0.6 m below the shoulders, `RecognizerOptions.RestPoseMaxY`), such as raising the wand
  into position, sends nothing. If the arm is raised straight into a spell, `cast_start` and
  `spell` come together. Spells start with the wand in front of the chest (PROTOCOL.md). In the
  real recordings the hanging arm's tip was at -0.75 to -0.87 m when a movement started (once
  -0.66 m), the wand in front of the chest at -0.45 m or higher. (`--swipe-from-rest` lets a fast swipe
  from there that ends above the head be a swipe up, see above.)
- **The way back is not a spell either.** A movement less than 1 s after a cast (`FollowThroughTime`),
  or up to 3 s after it if it starts where the cast ended and heads back toward where it started
  (`ReturnTime`: the wand pulled back after a thrust, brought down after a swipe up), is quiet: only a
  spell is sent, with its `cast_start`. A silent way back keeps the 1 s follow-through time going but is
  no cast to go back from, so the next thrust is announced as usual.
- **Gestures in pieces.** A movement that is no spell is also classified joined with the movements just
  before it that were no spell either, each less than 0.4 s after the previous one (`JoinGap`, at most
  4 s in all): a zigzag with a stop at each corner arrives in pieces. The joined spell is the result of
  the last piece; the earlier pieces may have sent `cast_start`/`cast_fail` already.
- **Casts are always paired.**
  - Every `cast_start` gets exactly one `spell` or `cast_fail`.
  - Before the recognizer is reset (player change, stall, exit), it is flushed. A gesture whose
    movement had already stopped still completes, because the faulty Kinect often stalls right
    after a gesture. Otherwise the result is `cast_fail` `lost_tracking`.
  - A result without a `cast_start` is never sent.
- **Robustness.**
  - The Kinect source disposes every frame at once and reuses its `Body[]` array.
  - SDK exceptions skip that one frame.
  - An exception anywhere in the pipeline is logged (the first 5 in full), resets the tracking and
    the bridge keeps running. Even if something throws again while the cast and the player's turn
    are being closed, the open cast still gets its `cast_fail` and Unity still gets
    `player present=false`.
  - UDP send errors are counted, and only the first one is printed.
  - QuickEdit is turned off in the console window while WandBridge runs (and back on at the end).
    Otherwise a click into a classic console window pauses the program at its next console write,
    which would freeze the whole bridge until Enter or Esc is pressed.
- **Wand filter.** `PipelineSettings.EstimatorOptions` uses the `WandEstimatorOptions` defaults
  of `Wand.Core`; live, replay, eval and train all use them. `WandEstimatorOptions` explains the
  tuning: `PositionBeta` 10 (beta 1 smoothed away the shape and speed of quick zigzags) and the
  glitch guard that holds a sudden hand-joint jump back for one frame (`"tracked":false`).
  Checked on real recordings (player at 2 m): while the hand is still, the tip moves 0.4-1 mm
  from frame to frame across the screen (under 2 pixels on a 1920-pixel-wide screen; the raw
  Kinect tip 2-6 pixels). Ordinary arm movements that start a `cast_start` are real movements of 0.5 m
  or more at 1-2.5 m/s, not jitter: no smoothing can hide them without spoiling the spells.
- **Culture.** Every number is formatted and parsed with the invariant culture. On the command
  line, `--speed 0,5` is accepted as well as `0.5`.

## Files

| file | what |
|---|---|
| `Program.cs` | entry point, Ctrl+C, exit codes |
| `CommandLine.cs` | the small hand-written argument parser |
| `HelpText.cs` | `--help` |
| `LiveCommands.cs` | run, replay, record |
| `TrainCommand.cs`, `EvalCommand.cs`, `SegmentsCommand.cs`, `SynthCommand.cs`, `ListenCommand.cs` | the other commands |
| `StrokeExport.cs` | the `segments` command's work: every movement of a recording and what the bridge did with it |
| `ClassifierOption.cs` | `--classifier combined\|templates\|ml` and `--model`: loads the veto model or the trained classifier |
| `BridgePipeline.cs` | per-frame processing and the protocol rules (no clock inside, so it runs live and offline) |
| `PlayerTracker.cs` | who controls the wand: the grace period for a vanished body, then the `PlayerSelector` |
| `KinectMicCheck.cs` | the Windows 11 microphone check at startup (the logic and its messages) |
| `WindowsAudioEndpoints.cs` | finds the Kinect microphone and reads/changes its enhancement setting (COM) |
| `BridgeLoop.cs` | the real-time loop: polling, recording, status line |
| `KinectBodySource.cs` | live Kinect as `IBodySource` |
| `KinectIrBodySource.cs` | live Kinect with `--ir-tip`/`--ir-record`: bodies + infrared image, the tip search for the player |
| `KinectLiveSensor.cs` | the real Kinect for run and record (`ILiveSensor`); `LiveCommands.cs` itself has no Kinect code, so the tests run it with stand-ins |
| `IrStartCheck.cs` | the check that the infrared image arrives before anything is written (exit code 4) |
| `RecordSummary.cs` | the `[summary]` line of record and run --record |
| `IrTip.cs` | `--ir-tip` plumbing: the tip provider interface, recorded tips, `ir_mode`, the 5 s log line |
| `IrTipRecording.cs` | writing and reading the tip records of a recording (the only place that knows that API) |
| `PixelRayTable.cs` | the camera ray through any depth-image pixel, from the mapper's table |
| `PointingAim.cs` | `--aim pointing`: loading the calibration, the start-up and 5 s lines (`AimLog`), saving with a .bak |
| `CalibratePointingCommand.cs` | `calibrate-pointing`: the Kinect, the threads, the files, the end |
| `CalibrationWindow.cs` | its full-screen WinForms window (drawing and keys only) |
| `CalibrationSession.cs` | its logic: dots, timing, samples, repeats, pauses, results, test mode (tested) |
| `CalibrationRunner.cs` | its glue: the Kinect thread's loop, the fit in the background, the session files (tested) |
| `PointingFitCommand.cs` | `pointing-fit` |
| `AttuneChannel.cs` | run --aim pointing: the game's attunement (UDP 5066/5067, the session, the pointer switch; tested) |
| `DemoAimer.cs` | `--demo-aimer`: the synthetic player that points at the title's option and the crystals (tested) |
| `ReplayBodySource.cs` | a recording as `IBodySource`, in real time |
| `OfflineRecording.cs` | loading recordings for train/eval, label rules, wildcard expansion |
| `SyntheticSkeleton.cs` | wand pose to a whole Kinect body, for `synth` |
| `UdpMessageSink.cs` | UDP sender and the `--verbose` console sink |
| `ConsoleOutput.cs` | status line and log lines |
| `QuickEditOff.cs` | turns off the console's QuickEdit while the bridge runs |
| `templates/gestures.txt` | the default gesture templates: built-in, real spells and real non-spell ("none") movements (made by `kinect/ml/templates/make_templates.py`, see train) |
| `models/veto.txt` | the veto model of the default classifier, `--classifier combined` (made by `kinect/ml/model/train_veto.py`) |
| `models/gesture-mlp.txt` | the trained stroke classifier for `--classifier ml` (made by `kinect/ml/model/train_final.py`) |
| `Tests/` | the `WandBridge.Tests` project (xunit) |

Exit codes: 0 ok, 1 error (file, sensor, network), 2 bad command line (also a file name that
cannot exist, like `a|b.rec`), 3 eval found a mismatch, 4 `run`/`record` with `--ir-tip` or
`--ir-record` and `calibrate-pointing`: the infrared image could not be opened or does not arrive,
nothing was recorded (see "Before recording: the infrared check"). `calibrate-pointing`: 0 = a
calibration was saved, 1 = none was. The whole command line is checked before the Kinect is opened
or a recording is read.

## What changed: tuning on real recordings (November 2026)

The first live test gave three complaints: the bridge "picks up my body when there is none", it is
"way too sensitive", and it "doesn't recognize the spells". The six recordings in
`kinect/recordings/real` (one player, right hand, 2 m from the sensor) were analysed and the
bridge was tuned on them. What changed, and why:

- **Phantom bodies.** The Kinect reported a small "person" 1.4 m to the side in every frame,
  even with the room empty, and it became the player as soon as the real player left. A new
  player must now stand in the play area with the body size of a real person for 0.5 s
  (`PlayerSelectorOptions`; details under "How it behaves"). `PlayerTracker` lets the selector
  watch every frame. The phantom never becomes the player any more. Everyone is picked 0.5 s
  later than before.
- **Too sensitive.** This was not jitter. A still wand moves less than 2 pixels on the screen,
  so the wand filter (`WandEstimatorOptions`) is unchanged. The extra `cast_start`/`cast_fail`
  pairs came from real arm movements: raising the arm into position and lowering it after each
  spell. A movement that starts less than 1 s after the previous cast is now only announced if it
  is a spell (`RecognizerOptions.FollowThroughTime`, see PROTOCOL.md). Lowering the arm right
  after a spell no longer makes the wand fizzle. After a pause of more than 1 s it still can.
- **Spells not recognized.** The player's real spells look different from the built-in
  templates. Their swipe up is a 1.4 m arc, their thrust is pulled all the way back, and the arm
  is raised straight into the zigzag. Changes:
  - The bridge now ships `templates\gestures.txt`: the 15 built-in templates plus 5 trained per
    gesture from the recordings.
  - The classifier may cut up to 30 % off the start or end of a movement (an arm raise or
    lowering without a pause).
  - A movement may last 4 s (was 3 s).
  - The tilt tolerance is now 10° (was 15°), and the thrust and zigzag tolerances changed
    (`RecognizerOptions`).
- **train** now leaves out the movements that are not the gesture (arm raises and return
  strokes) and prints which ones it left out.
- Nothing in the message format changed. PROTOCOL.md explains the 0.5 s before
  `player present:true` and the quiet follow-through casts.

Results with the shipped templates (`WandBridge eval recordings\real\*.rec`). The spell counts are
optimistic, because the templates were trained on these files. The leave-one-out result below is
the honest number.

| recording | spells | cast_fail | phantom player | before the tuning |
|---|---|---|---|---|
| circle | 5 shield | 2 (arm raises) | no | 3 shield, 9 fails |
| swipe_up | 5 levitate | 3 (arm raises) | no | 0 levitate, 1 false bolt, 12 fails |
| thrust | 5 bolt | 1 lost_tracking | no | 0 bolt, 8 fails |
| zigzag | 5 lightning | 1 (arm raise) | no | 1 lightning, 1 false levitate, 9 fails |
| idle (no spells) | none | 2 | no | 3 fails |
| empty room | none | 2 lost_tracking (the player walking out) | no: nobody after the player left | phantom player for the last 4.3 s, 2 fails |

- **Leave-one-out.** Each repetition was scored with templates trained without it. 19 of 22 real
  repetitions are recognized (was 4 of 22), with no false spells. The 18 return strokes send
  nothing (they sent 15 `cast_start`/`cast_fail` pairs).
- **The 3 misses.** A thrust with an extra wiggle; a thrust where the Kinect lost the hand; and a
  swipe joined with the arm held high and lowered because of hand-joint glitches.
- **Live check after deploying.** The bridge ran at 30 fps and picked no player while nobody was
  playing.

Keep in mind:

- The margins are thin: 22 repetitions of one player. Some non-spell movements score 0.59-0.64,
  just under the 0.65 threshold, and the lowest correct ones 0.66-0.69. Record more takes (10+
  per gesture, several players) and retrain.
- **Retrain whenever the wand filter or the player timing changes.** The templates are made from
  the estimator's output. Export and relabel the strokes and run `make_templates.py` (see "The
  templates shipped with the bridge"), rebuild, and check with eval. The bridge test
  `RealRecordingTests.ShippedTemplates_NoSpellWhenThePlayerCastsNone` checks that the shipped
  templates find no spell in the idle and empty-room recordings.
- **Deploy the whole `bin\Release\net48` folder**, including `templates\` and `models\`. Without
  `templates\gestures.txt` the bridge silently uses only the built-in templates, which recognize
  6 of the 22 real repetitions.
- Arm raises after a rest used to start a cast that fizzles (3 of 10 in the recordings). Since the
  "getting ready" rule they send nothing (see below). But for this player swipe up and "raise the
  arm into position" are almost the same movement: a raise that goes straight up can still be a
  levitate.
- A quick spell right after another cast gets its `cast_start` at the same moment as the `spell`.

## What changed: templates and models retrained on three sessions (19 November 2026)

`templates\gestures.txt`, `models\veto.txt` and `models\gesture-mlp.txt` are now made from all three
sessions (`kinect/ml/README.md`, "Retraining on all three sessions"); the recipes and options did not change,
except that the third session's thrusts are no templates (they made "hand to chest and back" a bolt in the
synthetic tests). On 1100 synthetic everyday movements: still no spell; textbook gestures 375 of 400 (was 371).
Leave one session out through the bridge itself (`kinect/ml/bridge_loso.sh`: files made without the session,
the bridge run on it): 75 of 104 spells, 78 with `--swipe-from-rest`, and no spell on any of the 152 non-spell
movements. In the Python protocol, trained on two sessions instead of one, sessions 1 and 2 got 17 of 22 and
20 of 34 spells instead of 13 and 15 (no false spells either way). The third session's own swipe ups (from the chest, with a dip first) were the gap: the files
of sessions 1 and 2 recognized 2 of 11; with them in the training data, 7 of 11 (leave one repetition out).

## What changed: return strokes, zigzags in pieces, --swipe-from-rest (November 2026)

A third session (`*_165505.rec`, the same student with a paper wand) was labeled
(`kinect/ml/data`). Measured with the shipped templates + veto on all three sessions
(`kinect/ml/labeling/bridge_report.py`; sessions 1 and 2 are their training data, session 3 is held out):

- **Return strokes** (`RecognizerOptions.ReturnTime`, 3 s): with the paper wand the player held the wand
  still for 1.1-2.1 s after a thrust or a swipe up before bringing it back, longer than the 1 s
  follow-through, so every way back sent `cast_start` + `cast_fail` (session 3: 31 of 32 return
  strokes). A movement that starts where the last cast ended and heads back toward where it started is
  now quiet. Non-spell movements that sent `cast_start`/`cast_fail`, all sessions: 57 -> 26 / 57 -> 23
  (returns 34 -> 6, lowerings 8 -> 4). No spell changed; it can only move a spell's `cast_start` to the
  moment of the `spell`.
- **Zigzags in pieces** (`RecognizerOptions.JoinGap`, 0.4 s): 9 of session 3's 13 zigzags were drawn
  with a 0.2-0.3 s stop at each corner, which ends a movement; no piece is a zigzag, so 1 of 10 was
  recognized. A movement that is no spell is now also classified joined with the movements right before
  it: 10 of 10 (the other 3 zigzags were cut short by lost tracking). No join became a spell anywhere
  else (every gap from 0.25 to 1.0 s joined exactly these 9). Waiting longer before ending every
  movement was tried and dropped: 0.25 s instead of 0.15 s glued session 1's swipe ups to the lowering
  after them (6 -> 2 levitates) and delays every spell.
- **`--swipe-from-rest`** (above), off by default.
- Over all three sessions: 85 -> 94 of 104 spells, 0 false spells before and after on 152 non-spell
  movements, and 0 of 1300 synthetic everyday / spell-shaped movements, 371 of 400 textbook gestures
  (unchanged; `TemplatesWithVetoTests.ThreeClassifiers_OnSyntheticMovements`). With `--classifier ml`
  the joins add 11 spells on the synthetic movements (192 -> 203): that classifier was already unsafe there.
- Session 3's swipe ups stay weak (2 of 11; 5 of 11 with `--swipe-from-rest`): the templates and the veto
  model have not seen this player's paper-wand style yet. That is for retraining, not for these rules.

## What changed: getting ready, leaving the play area, the Kinect microphone (November 2026)

- **Getting ready** (`RecognizerOptions.RestPoseMaxY`, see "How it behaves"). Leave-one-out on the
  labeled session-1 recordings: still 19 of 22 spells and no false spells. The arm raises now send
  nothing: none of the 10 raises before a spell (3 of them sent `cast_start`/`cast_fail`), nothing in
  the idle recording (was 2 pairs), and nothing for the 2 other arm movements in the swipe-up
  recording (was 2 pairs). The 18 return strokes stay silent. Over all 13 real recordings (`eval`, including the session-2 takes `*_192319.rec`) the
  `cast_fail`s went from 45 to 24 with the same 38 spells. In the session-2 `raise` recording
  (the arm raised to the chest and lowered again, 7 times) 5 raises sent nothing (they sent
  `cast_start` and `cast_fail`); 2 still became a levitate, as before, and the 4 lowerings that came
  more than 1 s after the raise still fizzle. A strict version, where a movement from the rest pose can never be a
  spell, was tried and dropped: it recognized only 10 of 22, because this player raised the arm
  straight into most swipe-ups, zigzags and one circle.
- **Leaving the play area** (`PlayerSelectorOptions.LeaveMargin`, `LeaveTime`, see "How it
  behaves"). None of the real recordings changed: nobody in them was out of the play area for long
  while the Kinect still tracked them.
- **The Kinect microphone check** at startup (see `run`).

## What changed: templates from both sessions and "none" templates (November 2026)

The second recording session (`*_192319.rec`) showed that the templates trained on the first one do
not carry over: session 2's swipe ups (start at the chest, dip, then sweep up) were never recognized,
and 3 arm raises became levitates. All movements of both sessions were labeled by hand
(`kinect/ml/data`), and the template recognizer was retrained and retuned on them with a fixed
protocol (train on one session and test on the other; leave one repetition out; options chosen
on the training part only). Details and every number: [`kinect/ml/templates/README.md`](../../ml/templates/README.md).

- **`templates\gestures.txt`** now holds every labeled spell of both sessions (whole movements) and
  every labeled non-spell movement as a `none` template (see "The templates shipped with the bridge").
- **`none` templates** (`GestureTemplates.NotASpell`, new): they never become a gesture, but a spell
  is accepted only if its confidence beats the best `none` template by `RecognizerOptions.RejectMargin`
  (new, 0.1, tuned). `eval` shows their score as `none` among the gesture scores. Without `none`
  templates nothing changes.
- **The other thresholds** (`MinConfidence`, `MinMargin`, `Tolerance`) stay as they were. Retuned on the
  labeled strokes they went much lower (MinConfidence 0.35), because the `none` templates did all the
  rejecting there, but then everyday movements that are not in the recordings (scratching the head,
  hand to chest, raising the wand from the side) became spells in the synthetic tests.
- **Cutting templates down to the spell** (without the arm raise or lowering around it) was tried and
  dropped: a swipe up without its dip looks exactly like raising the arm (session 2's 8 arm raises all
  became levitates).
- Leave-one-repetition-out over both sessions: 48 of 56 spells, 0 wrong spells, 1 false spell in 69
  non-spell movements (an arm raise in the idle recording became a levitate). The previous recipe
  with the same training data: 48 spells, 4 false spells. Nothing in the message format changed.

## What changed: the default classifier is templates + veto model (November 2026)

Two approaches were built on the labeled strokes (`kinect/ml`): the templates with "none" templates (above)
and a small trained classifier (`--classifier ml`). Both were re-run and compared with the same protocol,
through this bridge, and the default became their combination, `--classifier combined`: the templates name
the spell, the veto model may say "not a spell" (see `--classifier` above; the numbers and the reasons are
in [`kinect/ml/README.md`](../../ml/README.md), "The decision").

- New: `Wand.Gestures.Ml.TemplatesWithVeto`, `models\veto.txt` (copied next to the exe by the build),
  `kinect/ml/model/train_veto.py`, `kinect/ml/compare.py`.
- `ClassifierOption.Load` gets the recognizer's templates, so the combination uses the same `--templates`.
- `eval` prints the templates line and, for `combined`, the veto model; the start-up line of `run`,
  `replay` and `record` names both.
- With the default, `--model` now picks the veto model; `--classifier templates` gives the previous
  behaviour exactly. Nothing in the message format changed.
- On the real recordings the veto removed every false spell the templates cast (all on arm raises) and no
  real spell; on synthetic textbook gestures it costs some swipe ups (81 of 100 recognized against 93).

## What changed: the class training kit (27 November 2026)

For a class session in which many people record guided takes with the real wand (`kinect/tools/class`):

- `--ir-record` (run, record): the infrared tips are detected and recorded exactly as with `--ir-tip`, but
  do not steer the wand, so the poses and spells are those without infrared (`# ir_mode=record`; `--ir-tip`
  now writes `# ir_mode=steer`). Replay, eval and segments with `--ir-tip` work on both.
- `--meta "k=v;k=v"` (run --record, record): extra metadata lines (`person`, `take`, `gesture`, `variant`,
  `hand`, `session`, ...); record's label defaults to `--meta gesture=`.
- Exit code 4 when the infrared image cannot be opened or does not arrive (nothing written), and the
  `[summary]` line at the end of record and run --record.
- `--seconds` of run and record now counts from the start of the recording loop, not from the program
  start, so opening the Kinect and the infrared check no longer shorten a take (replay is unchanged).
- The live infrared reader acquires and disposes all frames of a moment before any processing, keeps the
  infrared image in two buffers, never throws on a missing frame reference, closes the sensor if its reader
  cannot be opened, and survives a mapper without a ray table. `LiveCommands.cs` no longer contains Kinect
  code (`KinectLiveSensor.cs` does), so run and record are tested end to end with stand-ins.

## What changed: wand pointing (29 November 2026)

- `--aim pointing` (run, replay): the `screen` field is where the wand points on the TV, from a calibration
  (Wand.Core.Pointing); the gestures and every other field stay exactly as with the box pointer (`--aim box`,
  the default). It turns on the record-only infrared when no infrared option is given, and falls back to the
  arm (no infrared) or to the box pointer (no calibration) instead of stopping.
- `calibrate-pointing`: the full-screen dot calibration on the TV, with rounds at several distances, the fit
  after each round, a test mode, and the session's recording, samples and dots files.
- `pointing-fit`: the same fit offline from samples files, with `--predictions` for kinect/ml/pointing.
- `replay` can read a recording's tips without `--ir-tip` (for the pointer only), and a recording without
  them still replays with `--aim pointing`.
