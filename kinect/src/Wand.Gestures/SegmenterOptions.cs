namespace Wand.Gestures
{
    /// <summary>
    /// Settings for <see cref="Segmenter"/>. Times in seconds, distances in meters, speeds in m/s.
    /// The defaults are tuned for ~30 Hz wand poses with ~1 cm jitter.
    /// </summary>
    public sealed class SegmenterOptions
    {
        /// <summary>
        /// Tip speed is measured as the distance moved over this long (between 3-frame averaged positions).
        /// A window of a few frames keeps 1 cm jitter from looking like movement (it reads as ~0.1-0.2 m/s).
        /// </summary>
        public double SpeedWindow { get; set; } = 0.1;

        /// <summary>A movement starts when the speed is above this ...</summary>
        public double StartSpeed { get; set; } = 0.7;

        /// <summary>... for at least this many frames in a row.</summary>
        public int StartFrames { get; set; } = 2;

        /// <summary>A movement ends when the speed stays below this ...</summary>
        public double EndSpeed { get; set; } = 0.35;

        /// <summary>... for this long.</summary>
        public double EndHoldTime { get; set; } = 0.15;

        /// <summary>
        /// Pre-roll: from the start trigger we walk back while the wand was still moving (speed at least
        /// EndSpeed), but at most this far, so the slower first part of a stroke is not cut off.
        /// </summary>
        public double MaxPreRoll { get; set; } = 0.5;

        /// <summary>
        /// A movement only becomes a cast (CastStarted) once the tip has moved at least this far
        /// within <see cref="ConfirmWindow"/>. Smaller twitches and slow drifting never produce events.
        /// </summary>
        public double ConfirmDistance { get; set; } = 0.12;

        /// <summary>See <see cref="ConfirmDistance"/>.</summary>
        public double ConfirmWindow { get; set; } = 0.25;

        /// <summary>
        /// A cast still moving after this long fails with "too_long". Real circles (drawn 1 m across) took
        /// 2-2.9 s, and up to 3.8 s when the arm was raised before and lowered after without a pause.
        /// </summary>
        public double MaxDuration { get; set; } = 4.0;

        /// <summary>A cast fails with "lost_tracking" when the wand is untracked for longer than this.</summary>
        public double MaxUntrackedTime { get; set; } = 0.2;

        /// <summary>A cast fails with "lost_tracking" when no pose arrives for longer than this (sensor stall).</summary>
        public double MaxFrameGap { get; set; } = 0.3;

        /// <summary>
        /// A tip "moving" faster than this between two tracked samples is a tracking glitch (the skeleton
        /// jumped), not a movement: a real wand tip stays well below it.
        /// </summary>
        public double MaxTipSpeed { get; set; } = 10.0;

        /// <summary>
        /// A single jump between two tracked frames of at least this many meters, that is also
        /// <see cref="GlitchSpeedRatio"/> times faster than both the step before and the step after it, is
        /// a tracking glitch too (a Kinect hand joint snapping away, or back): it ends the movement like
        /// lost tracking. Real movements speed up and slow down over several frames. 0 = off.
        /// </summary>
        public double GlitchMinJump { get; set; } = 0.1;

        /// <summary>
        /// See <see cref="GlitchMinJump"/>. In synthetic tests real gestures reached at most ~3.6 (fast
        /// zigzag corners, joint noise), Kinect-like snaps of 20 cm or more at least ~5.
        /// </summary>
        public double GlitchSpeedRatio { get; set; } = 4.0;

        /// <summary>
        /// Gaps between tracked poses longer than 1.5 times this (up to <see cref="MaxFrameGap"/>) are
        /// filled in with straight-line samples this far apart. The averaging over 3 samples and the
        /// classifier's path smoothing work per sample, so without this a ~15 fps sensor or dropped frames
        /// would make them span twice the time and quick gestures would lose their speed and shape.
        /// 0 = off.
        /// </summary>
        public double InterpolationStep { get; set; } = 1.0 / 30.0;

        /// <summary>No new movement can start this soon after a cast ended.</summary>
        public double Cooldown { get; set; } = 0.25;

        /// <summary>
        /// A cast ends as soon as its path has drawn one closed loop (<see cref="ClosedLoopOptions"/>), even while the wand
        /// is still moving; the rest of the movement is used up (nothing new starts until the wand rests). null = off.
        /// <para>
        /// Why (1 Dec 2026 user study): a new player drew her circles slowly (2.7-3.9 s, against 1.3-1.8 s) and kept
        /// circling, 1.5-2 laps, waiting for the shield. 18 of her movements ran into <see cref="MaxDuration"/> and were
        /// dropped without a word; with a longer limit the extra laps made them zigzags. The loop closed 1.6-2.5 s in.
        /// </para>
        /// </summary>
        public ClosedLoopOptions ClosedLoop { get; set; } = new ClosedLoopOptions();
    }

    /// <summary>
    /// The closed-loop rule (<see cref="SegmenterOptions.ClosedLoop"/>, <see cref="ClosedLoopDetector"/>): the wand's path
    /// in the screen plane (x, y) has turned one way through <see cref="TurnDegrees"/>, it is round enough and big enough,
    /// it came back near where that turn began, and it has no more than <see cref="MaxCorners"/> sharp corner.
    /// <para>
    /// Tuned on the labeled strokes (kinect/ml/data/strokes.jsonl, 981 strokes, 9 people) and the study's game recording:
    /// it fires on 71 of the 79 labeled circles and on none of the 600 non-spell movements, 142 thrusts, 88 swipes up and
    /// 72 zigzags. A zigzag drawn straight up from the hanging arm also closes a loop
    /// (up, across, the diagonal back): its two sharp corners keep it out; small zigzags with round corners are kept out by
    /// <see cref="MinFullness"/> and <see cref="TurnDegrees"/>. 28 of the study player's 38 movements while the shield was
    /// wanted fire, 0.9-3.2 s in.
    /// </para>
    /// </summary>
    public sealed class ClosedLoopOptions
    {
        /// <summary>The path is followed at points this far apart (meters), so the turn is measured along the path, not per frame.</summary>
        public double Step { get; set; } = 0.025;

        /// <summary>
        /// How far the path must turn one way (degrees): a full turn, less a little for where it starts and ends. 340, not
        /// 320: a zigzag drawn with round corners (bottom, up the side, across the top) has turned 320 degrees as a clean
        /// round "C" before its diagonal comes; at 340 no labeled zigzag fires (labeled circles 71 of 79, the study
        /// player 28 of 38; a circle the rule misses is still judged as before when the wand rests).
        /// </summary>
        public double TurnDegrees { get; set; } = 340;

        /// <summary>At most this much turning the other way inside the loop (degrees).</summary>
        public double MaxReverseDegrees { get; set; } = 90;

        /// <summary>The loop's smaller side (meters): a quick twirl of the wrist is no spell.</summary>
        public double MinSize { get; set; } = 0.20;

        /// <summary>The loop's smaller side over its larger: an up-and-down stroke is no circle.</summary>
        public double MinAspect { get; set; } = 0.45;

        /// <summary>The newest point is at most this fraction of the loop's larger side from the loop's first quarter.</summary>
        public double MaxGap { get; set; } = 0.45;

        /// <summary>A corner: two neighbouring path steps turn more than this together (degrees).</summary>
        public double CornerDegrees { get; set; } = 70;

        /// <summary>At most this many corners (a raise joining the loop, or one tracking kink, is one).</summary>
        public int MaxCorners { get; set; } = 1;

        /// <summary>Single path steps turning more than this (degrees) ...</summary>
        public double SharpStepDegrees { get; set; } = 60;

        /// <summary>... may hold at most this share of all the loop's turning.</summary>
        public double MaxSharpShare { get; set; } = 0.35;

        /// <summary>
        /// Fullness: the area the loop encloses over the area of its convex hull. A circle hugs its outline (labeled
        /// circles 0.98-0.99, at least 0.87); a small zigzag drawn with round corners closes a loop too, but its diagonal
        /// cuts through the middle (0.82-0.86). A loop at least this full counts ...
        /// </summary>
        public double MinFullness { get; set; } = 0.92;

        /// <summary>
        /// ... and so does one whose smaller side is at least this big (meters), however full: those rounded zigzags were
        /// 0.31-0.36 m, the study player's circles 0.35 m and more (90 % from 0.45 m), wobbly as they were. 0.92 / 0.42
        /// lose no circle against 0.90 / 0.38 (labeled 74 of 79, the study player 29 of 38) and keep a margin.
        /// </summary>
        public double BigSize { get; set; } = 0.42;
    }
}
