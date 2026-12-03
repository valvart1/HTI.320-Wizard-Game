# IR tip test data

`run4-bright.irfix.gz` holds real Kinect v2 infrared frames for `Wand.Core.Tests/IrTipReplayTests.cs`: 919 frames
from an IR probe run (24 November 2026, the real wand with retroreflective tape at its tip, the real room). For
each frame: the time, the probe step (1 hold still pointing at the screen, 2 slow spells, 3 fast spells), the
tracked body's hand depth (`hand_z`, m), its hand, wrist, elbow, head and hand tip in depth-image pixels, and every
infrared pixel of at least 30000 (the detector's saturation level), as runs per image row. The format is described
at the top of `convert_bright.py`, which made it from the probe's `bright.csv` (23 MB, every pixel of at least
15000):

```bash
python3 convert_bright.py <probe output>/bright.csv run4-bright.irfix.gz
```

What is in it:

- the tape's spot (saturated, 65535) in about half of the spell frames;
- one stuck sensor pixel at (235, 179), saturated in every frame;
- room reflections, some about 0.5 m from the tracked hand in the image;
- at the end of step 3, a white sweater right in front of the sensor fills a large part of the image.

**Caveat.** In this run the body the Kinect tracked (the probe took the most central body 1-3.5 m away) was a person
standing behind the wand holder; the wand was held by someone nearer the sensor at the left of the image (the probe's
snapshots show it). So the hand in the fixture is not the hand that holds the wand. The replay test checks the
detector's mechanics on real infrared frames: finding the spot, learning the stuck pixel, ignoring reflections
beyond the reach and the sweater, continuity, the calibration. It does not show the wand's real length or how often
the tape is seen at the hand that holds it. Probe run 2 (a player at 1.6 m holding the wand; only the probe's own
per-frame summary was kept, not the pixels) had the tape 0.26-0.27 m from the hand in the image (median), and within
0.31-0.33 m in 95% of the frames.
