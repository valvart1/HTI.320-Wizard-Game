# Wand recording format (`wandrec v1`)

A recording stores the **raw** `SensorFrame`s the Kinect produced (bodies and joints in Kinect
camera space, before player selection, wand estimation or filtering). Record a session once, then
replay it offline as often as you like: tune the filters, test the gesture recognizer, or run the
bridge without a Kinect (`sensor` = `replay` in the status message).

Code: `Wand.Core.RecordingWriter`, `Wand.Core.RecordingReader`, `Wand.Core.RecordingFormat`.
Suggested place and name: `kinect/recordings/<label>_<nn>.rec`, e.g. `circle_01.rec`.

## Layout

```
# wandrec v1                     <- header, must be the exact first line
# label=circle_01                <- optional metadata, "# key=value", before the first frame
# created=2026-11-11T10:41:00Z
0.000000 1 0                     <- one line per SensorFrame
0.033367 1 1 | 72057594037930000 2 3 0.0123,-0.4567,2.1000,2 0.0130,-0.1000,2.0900,2 ...
0.066700 0 0
```

- Text, UTF-8 without BOM, lines end with `\n` (the reader also accepts `\r\n` and a BOM).
- All numbers use `.` as the decimal separator (invariant culture), never the Finnish `,`.
- Blank lines are ignored. `#` lines after the first frame are comments and are ignored.
- Metadata keys are free-form (no `=` or line breaks in a key). Useful ones: `label`, `created`,
  `gesture` (what the player was asked to do), `player`, `hand` (`right`/`left`), `notes`.
  Line breaks inside a value are written as spaces. A reader splits each line at its first `=` and
  trims both sides; if a key appears twice, the last one wins.

## Metadata written by the bridge

`record` and `run --record` write, in this order:

| key | value |
|---|---|
| `label` | the gesture (`record` only): `--label`, else `--meta gesture=`, else from the file name |
| `created` | UTC time the recording started, `2026-11-27T09:12:52Z` |
| `source` | `kinect` |
| `hand` | `right` or `left` (`--left-handed`); `replay`, `eval`, `segments` and `train` use it |
| `tool` | `WandBridge record` or `WandBridge run` |
| `ir_tip` | `on` with `--ir-tip` or `--ir-record` (see below); absent without infrared |
| `ir_mode` | `steer` (`--ir-tip`: the tips steered the wand live) or `record` (`--ir-record`: only recorded, the wand followed the skeleton); absent without infrared |
| `wand_length` | the fixed `--wand-length`, meters; absent when the length was calibrated |
| ... | then the `--meta "k=v;k=v"` items in the order given (see `src/WandBridge/README.md`) |

Keys the class training kit passes with `--meta` (`kinect/tools/class`, people anonymous):

| key | values |
|---|---|
| `person` | `p01`, `p02`, ...; absent for the session-level `tapecheck` and `empty` takes |
| `take` | the take's name as the console gives it, e.g. `raise`, `thrust-chest`, `thrust-hip`, `circle`, `zigzag`, `swipe_up`, `idle`, `tapecheck`, `empty`, `play` (a redone take's file gets a suffix, `thrust-hip-2.rec`) |
| `gesture` | `thrust`, `circle`, `zigzag`, `swipe_up`, `raise`, `idle`, `empty`, `tapecheck` or `play` |
| `variant` | `chest`, `hip` or `mixed`; absent when the take has none (the console leaves empty values out) |
| `hand` | `right` or `left`; must agree with `--left-handed` and is written once (the bridge's own line) |
| `session` | `class-YYYYMMDD` |

Example header of a class take:

```
# wandrec v1
# label=thrust
# created=2026-11-27T10:15:02Z
# source=kinect
# hand=right
# tool=WandBridge record
# ir_tip=on
# ir_mode=record
# person=p01
# take=thrust-hip
# gesture=thrust
# variant=hip
# session=class-20261127
```

## Frame line

```
<time> <available> <bodyCount>[ | <body>]...
<body>  = <trackingId> <leftHand> <rightHand> <joint0> <joint1> ... <joint24>
<joint> = <x>,<y>,<z>,<state>
```

| field | meaning |
|---|---|
| `time` | `SensorFrame.Time`, seconds, 6 decimals (Kinect `RelativeTime`; monotonic, not starting at 0) |
| `available` | `SensorFrame.SensorAvailable`: `1` or `0` |
| `bodyCount` | number of `|` body sections that follow (0..6); lets the reader detect a cut-off line |
| `trackingId` | Kinect `TrackingId` (unsigned 64-bit integer) |
| `leftHand`, `rightHand` | `HandPose`: 0 Unknown, 1 NotTracked, 2 Open, 3 Closed, 4 Lasso |
| `x`,`y`,`z` | joint position in Kinect camera space, meters, 4 decimals (0.1 mm); NaN/Infinity are written as 0 |
| `state` | `TrackingLevel`: 0 NotTracked, 1 Inferred, 2 Tracked |

All 25 joints are always written, in `JointId` order (same numbering as `Microsoft.Kinect.JointType`):

| # | joint | # | joint | # | joint | # | joint | # | joint |
|---|---|---|---|---|---|---|---|---|---|
| 0 | SpineBase | 5 | ElbowLeft | 10 | WristRight | 15 | FootLeft | 20 | SpineShoulder |
| 1 | SpineMid | 6 | WristLeft | 11 | HandRight | 16 | HipRight | 21 | HandTipLeft |
| 2 | Neck | 7 | HandLeft | 12 | HipLeft | 17 | KneeRight | 22 | ThumbLeft |
| 3 | Head | 8 | ShoulderRight | 13 | KneeLeft | 18 | AnkleRight | 23 | HandTipRight |
| 4 | ShoulderLeft | 9 | ElbowRight | 14 | AnkleLeft | 19 | FootRight | 24 | ThumbRight |

Size: about 620 bytes per body per frame, so one player at 30 fps is roughly 1.1 MB per minute.

## Infrared tip records (`--ir-tip` or `--ir-record` with `run --record` or `record`)

With `--ir-tip` or `--ir-record` the bridge also saves what the infrared tip detector saw (the
retroreflective tape at the real wand's tip, see `src/WandBridge/README.md`, "--ir-tip"), so `replay`,
`eval` and `segments` with `--ir-tip` reproduce the live run. A recording made without either has none of
this and is exactly as described above. The records are the same in both modes; only `ir_mode` says
whether the tips steered the wand live (`steer`, `--ir-tip`) or were only recorded (`record`,
`--ir-record`: the wand followed the skeleton, so the file without `--ir-tip` replays exactly what the
player saw). `replay`, `eval` and `segments` with `--ir-tip` let the tips steer in both cases.

```
# ir_tip=on                      <- metadata: made with --ir-tip or --ir-record (even if the tape was never seen)
# ir_mode=record                 <- metadata: steer (--ir-tip) or record (--ir-record); absent in older files (= steer)
# wand_length=0.38               <- metadata, only when --wand-length fixed the length
...
714848.640686 1 1 | ...          <- a frame line
#ir 2 1 312.40 188.15 21 65535 -0.1204,0.3178,1.9122 0.2861 0.3700 0.0340   <- its tip record (tape seen)
714848.674019 1 1 | ...
#ir 2 0 0.00 0.00 0 0 0.0000,0.0000,0.0000 0.0000 0.3700 0.0000             <- looked, tape not seen
```

`#ir <version> <found> <pixelX> <pixelY> <size> <peak> <x>,<y>,<z> <impliedLength> <wandLength> <spotLength>`,
right after its frame line (comments may sit in between), only for frames in which the player's body was there:

| field | meaning |
|---|---|
| `version` | `2` (written now); `1` in recordings made before `spotLength` was added. A later version may only append fields, and a reader ignores fields it does not know (a version 1 reader reads a version 2 record without its `spotLength`) |
| `found` | `1` the tape was seen, `0` the detector looked and did not see it (the other fields are 0 then, except `wandLength`) |
| `pixelX`, `pixelY` | the tip in depth/infrared image pixels, 2 decimals: the tape spot's far end (the mean of its pixels within 1.5 px of its pixel farthest from the hand; in version 1 records made before the far end, the spot's centre) |
| `size`, `peak` | saturated pixels in the spot, its brightest value |
| `x`,`y`,`z` | the tip in Kinect camera space, meters, 4 decimals |
| `impliedLength` | hand to the tip pixel in the image at the hand's depth, meters (the reach gate's measure; the length calibration uses the hand's distance from the tip's camera ray instead, which a recording gives back as \|hand × tip\| / \|tip\| from `x`,`y`,`z` and the frame's hand joint) |
| `wandLength` | the wand length (hand joint to tape) the detector used, meters |
| `spotLength` | (version 2) the spot's length along the wand in the image at the hand's depth, meters: its nearest to its farthest pixel from the hand, plus one pixel (about 0.08 for an 8 cm band of tape across the camera); read as 0 from version 1 records |

The line starts with `#`, so readers that do not know it skip it as a comment (`ReadFrames` does). A frame
without a record (no player, or no infrared image for that frame) gets no tip in a replay, as it got none
live. A cut-off record on the last line keeps its frame; a bad record anywhere else throws
`InvalidDataException` with its line number. Code: `RecordingWriter.Write(frame, tip)`,
`RecordingReader.ReadFramesWithTips()` (gives `RecordedFrame { Frame, Tip }`), `RecordingFormat.FormatIrTip` /
`TryParseIrTip`.

## Interrupted recordings and errors

- The writer flushes every line, so a crash or Ctrl+C loses at most the line being written.
- The reader skips a cut-off or garbled **last** line and sets `TruncatedLastLine = true`.
- A bad line anywhere else throws `InvalidDataException` with its line number
  (e.g. `Recording line 57: body 1: bad joint ElbowRight '0.1;0.2'`).
- A missing or different first line (not a recording, or a future `v2`) throws
  `InvalidDataException` that names the expected header `# wandrec v1`.
- Frames with stalls show up as time gaps or `available` = 0 lines; they are kept as recorded so a
  replay reproduces the faulty sensor faithfully.

## Usage

```csharp
// Recording (e.g. in WandBridge with --record):
var meta = new Dictionary<string, string> { ["label"] = "circle_01", ["created"] = DateTime.UtcNow.ToString("o") };
using (var writer = new RecordingWriter(@"recordings\circle_01.rec", meta))
{
    while (recording)
        if (source.TryGetFrame(out SensorFrame frame))
            writer.Write(frame);
}

// Replaying / offline tests:
using (var reader = new RecordingReader(@"recordings\circle_01.rec"))
{
    string label = reader.Metadata.TryGetValue("label", out var l) ? l : "";
    List<SensorFrame> frames = reader.ReadFrames().ToList();   // ReadFrames can be enumerated once
    if (reader.TruncatedLastLine) Console.WriteLine("note: last line was cut off");
}
```
