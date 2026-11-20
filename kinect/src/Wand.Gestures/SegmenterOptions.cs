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
    }
}
