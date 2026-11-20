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
