namespace Wand.Core
{
    /// <summary>
    /// Settings for <see cref="WandEstimator"/>. LeftHanded, ResetGap and the filter settings are
    /// read when the estimator is created, the rest on every update. Set them all before creating it.
    /// </summary>
    public sealed class WandEstimatorOptions
    {
        /// <summary>True: the wand is in the player's left hand.</summary>
        public bool LeftHanded { get; set; } = false;

        /// <summary>Distance from the Kinect hand joint (palm center) to the wand tip, meters.</summary>
        public float WandLength { get; set; } = 0.25f;

        /// <summary>
        /// How much the wrist->hand-tip direction bends the forearm direction (0 = forearm only).
        /// See <see cref="WandEstimator"/> for why this is small.
        /// </summary>
        public float HandTipWeight { get; set; } = 0.3f;

        // Tip position One Euro filter (meters, game space). At rest the cutoff is ~1 Hz (kills
        // the Kinect's ~1 cm jitter); while moving it rises by PositionBeta Hz per m/s, so at 1 m/s
        // it is ~11 Hz and gestures keep their shape and speed.
        // Beta 10, not 1: with beta 1 the filter lagged so much that quick zigzags lost their shape
        // and speed (zigzag recognition fell from ~98% to ~75% in the gesture tests). The price is a
        // little more jitter while the wand is still: about 4 mm instead of 2.7 mm with 1 cm of raw noise.
        // Checked on real recordings (player 2 m from the sensor, hand still): the raw tip jitters
        // 2-3 mm, the filtered tip 1-1.7 mm (0.4-1 mm from frame to frame across the screen, under
        // 2 pixels on a 1920-pixel-wide screen). MinCutoff 0.5 would make that only ~20% calmer, and a lower beta
        // would lag in gestures (in fast strokes the tip is ~44 mm off the path with beta 5, ~34 mm
        // with beta 10), so these values stay.
        public float PositionMinCutoff { get; set; } = 1.0f;
        public float PositionBeta { get; set; } = 10.0f;
        public float PositionDCutoff { get; set; } = 1.0f;

        // Direction One Euro filter (unit vector, so "speed" is roughly rad/s).
        public float DirectionMinCutoff { get; set; } = 1.0f;
        public float DirectionBeta { get; set; } = 0.3f;
        public float DirectionDCutoff { get; set; } = 1.0f;

        // --ir-tip: how the direction from the infrared tape takes over from the skeleton direction and hands back to it
        // (see WandEstimator). The limits keep the published tip (0.25 m from the hand) well below the gesture Segmenter's
        // start speed (0.7 m/s) whenever the direction turns on its own, so the tape appearing, flickering or being lost
        // never looks like a stroke: 60 degrees/s moves the tip at most 0.26 m/s, 45 degrees/s at most 0.2 m/s.

        /// <summary>
        /// --ir-tip: the fastest the direction turns toward the tape (degrees/s) when it does not follow the tape itself:
        /// when the tape appears or comes back after a dropout, and after a jump faster than <see cref="IrTipFollowRate"/>.
        /// </summary>
        /// <remarks>
        /// 60 rather than 90: in the synthetic tests on the real recordings (tape records added at 0-50 degrees from the arm,
        /// seen always, in runs or at random) 60 recognized as many spells or more in every case and gave fewer casts in
        /// the recordings without spells; with the arm held still and the tape flickering, the published tip peaked at
        /// 0.48 m/s instead of 0.65 m/s.
        /// </remarks>
        public float IrTipTurnRate { get; set; } = 60f;

        /// <summary>
        /// --ir-tip: while the tape stays seen, its own movement relative to the arm (a wrist flick) is followed directly,
        /// up to this fast (degrees/s; 900 is 30 degrees per frame at 30 fps). A faster change is not a wrist: the Kinect's
        /// hand joint jumped, or another bright spot was taken for the tape; then the direction turns at
        /// <see cref="IrTipTurnRate"/> instead.
        /// </summary>
        public float IrTipFollowRate { get; set; } = 900f;

        /// <summary>
        /// --ir-tip: when the tape is seen again after a dropout (or for the first time) within this angle (degrees) of the
        /// direction in use, the direction takes it at once instead of turning to it: the usual case of a flickering tape
        /// on a wand whose grip did not change. 10 degrees moves the published tip 4 cm, no more than the tape's own
        /// frame-to-frame jitter while it is followed.
        /// </summary>
        public float IrTipSnapAngle { get; set; } = 10f;

        /// <summary>
        /// --ir-tip: once the tape is lost, its direction relative to the arm is kept this long (s): the wrist rarely
        /// changes much in a second, and the tape is lost often (pointing at the sensor, hidden behind the hand).
        /// </summary>
        public float IrTipHoldTime { get; set; } = 1.0f;

        /// <summary>--ir-tip: after <see cref="IrTipHoldTime"/>, the direction turns back to the skeleton direction this fast (degrees/s).</summary>
        public float IrTipFadeRate { get; set; } = 45f;

        /// <summary>
        /// --ir-tip: the direction only turns on its own (toward the tape, or back to the skeleton) while the hand joint
        /// moves slower than this (m/s: its displacement over the last 5 frame intervals, so joint jitter does not read as
        /// movement). While the hand moves, a turn waits, so it never adds its own movement to a stroke; following the tape
        /// is not affected. On the real recordings a resting hand reads 0.01-0.06 m/s, and the hand is below 0.15 m/s in
        /// about half of the frames; in the synthetic tests on them, 0.15 gave the fewest casts in the recordings without
        /// spells (as many as the skeleton alone).
        /// </summary>
        public float IrTipQuietSpeed { get; set; } = 0.15f;

        /// <summary>
        /// --ir-tip: a tape farther than this from the skeleton direction (degrees) is ignored: no wrist bends that far,
        /// so it is a reflection behind or beside the hand, not this wand's tip.
        /// </summary>
        public float IrTipMaxAngle { get; set; } = 110f;

        /// <summary>
        /// --ir-tip: which of the two tips the image allows is taken. One camera ray meets the sphere of the wand's length
        /// around the hand twice, at mirror images across the plane through the hand square to the ray; the detector
        /// reports the root nearer the camera. When the skeleton direction points away from the camera along the tape's
        /// ray by at least this much (the cosine of its angle to the ray), the farther root is taken instead, so the tip is
        /// on the arm's side of that plane; once on the farther root, it stays there until the cosine drops 0.1 below this
        /// (no flicker between the two). Above 1: always the nearer root.
        /// <para>
        /// Why 0.05, not "the nearer root" (players face the sensor): on the 20 real recordings (12,974 frames with the arm
        /// raised) a wand in line with the arm came out more than 20 degrees off in 8.6% of the frames with the nearer root
        /// (swipe up 20%: the wand tilts back over the head; an upright wand above the camera's axis already points away
        /// from it along its ray), and in none with the arm's side; with the wand 25 or 45 degrees off the arm (8 directions
        /// around it) the arm's side was still the better guess (mean error 3-10 degrees against 7.5-14).
        /// </para>
        /// </summary>
        public float IrTipFarRootMinAlong { get; set; } = 0.05f;

        /// <summary>Time constant (s) of the light exponential smoothing applied to the tip speed.</summary>
        public float SpeedSmoothingTime { get; set; } = 0.05f;

        /// <summary>Sanity cap on the reported speed (m/s); a joint swap in one frame cannot exceed it.</summary>
        public float MaxSpeed { get; set; } = 15f;

        /// <summary>A tracking gap longer than this (s) restarts the filters instead of smoothing across it.</summary>
        public double ResetGap { get; set; } = 0.5;

        /// <summary>
        /// Glitch guard: a raw tip jump from one frame to the next of at least this many meters, at least
        /// <see cref="GlitchMinSpeed"/> fast and <see cref="GlitchSpeedRatio"/> times faster than the step
        /// before it (a hand cannot start that abruptly; a Kinect hand joint snapping away can) is held back
        /// for one frame, during which the wand is reported as not tracked. 0 turns the guard off.
        /// See <see cref="WandEstimator"/>.
        /// </summary>
        public float GlitchMinJump { get; set; } = 0.1f;

        /// <summary>See <see cref="GlitchMinJump"/>. m/s; 4 m/s is 13 cm per frame at 30 fps, 27 cm at 15 fps.</summary>
        public float GlitchMinSpeed { get; set; } = 4f;

        /// <summary>See <see cref="GlitchMinJump"/>.</summary>
        public float GlitchSpeedRatio { get; set; } = 2.5f;

        // Screen box in game space (meters, relative to the shoulder center). The tip's x/y inside
        // this box map linearly to 0..1 viewport coordinates.
        public float ScreenMinX { get; set; } = -0.55f;
        public float ScreenMaxX { get; set; } = 0.55f;
        public float ScreenMinY { get; set; } = -0.35f;
        public float ScreenMaxY { get; set; } = 0.45f;
    }
}
