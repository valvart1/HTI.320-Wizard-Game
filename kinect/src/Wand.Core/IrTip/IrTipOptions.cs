namespace Wand.Core.IrTip
{
    /// <summary>
    /// Settings for <see cref="IrTipDetector"/>. They are read once, when the detector is created: set them all
    /// before creating it. Distances "in the image" are pixel distances in the depth/infrared image converted to
    /// meters at the hand's depth (pixels * handZ / <see cref="FocalLengthPixels"/>).
    /// <para>
    /// The values come from a probe with the real wand in the real room (November 2026): the retroreflective tape
    /// saturates the infrared sensor (65535) whenever it is seen, skin reads 1,000-2,000, glasses glints mostly up to
    /// ~10,000 (but they can saturate too), the room has other saturated reflections about 0.5-1.2 m from the hand,
    /// and one sensor pixel is stuck saturated in every frame.
    /// </para>
    /// </summary>
    public sealed class IrTipOptions
    {
        /// <summary>Infrared/depth image width, pixels (Kinect v2: 512).</summary>
        public int Width { get; set; } = 512;

        /// <summary>Infrared/depth image height, pixels (Kinect v2: 424).</summary>
        public int Height { get; set; } = 424;

        /// <summary>A pixel at least this bright counts as saturated (the tape reads 65535).</summary>
        public ushort SaturatedLevel { get; set; } = 30000;

        /// <summary>A spot closer than this to the Head joint in the image is a glasses glint, not the tape (m).</summary>
        public float EyeRadius { get; set; } = 0.11f;

        /// <summary>
        /// Only a spot smaller than this (m², at the hand's depth) is dropped by the glasses gate (<see cref="EyeRadius"/>):
        /// a glint on glasses is 1-2 pixels (under 1 cm²), the tape seen in front of the face is 33 pixels or more (about
        /// 12 cm² at 2.2 m; 29 Nov evening: 6486 found spots near the head, none under 10 pixels). From a Kinect below the
        /// TV the tape is in front of the face whenever the player aims at the TV's middle or bottom, and the old gate
        /// (every spot) threw it away there: 714 of the 1043 frames without tape in that evening's calibration dots.
        /// </summary>
        public float EyeGlintMaxArea { get; set; } = 0.0003f;

        /// <summary>
        /// A spot of fewer saturated pixels than this is never the tape: the sensor's stuck pixel at (235, 179) while the
        /// learner has not caught it yet, and 1 px glints (29 Nov evening: in the rounds where it was taken for the tip,
        /// leaving 1 px spots out took the 3 m round from 39 to 12 cm and the frames more than 30 cm off from 50 % to 0;
        /// 98.8 % of the found tape spots had 10 px or more). 1 = every spot (the old rule).
        /// </summary>
        public int MinSpotPixels { get; set; } = 2;

        /// <summary>
        /// The tape's far end (the tip pixel, see <see cref="FarEndBand"/>) is at least this far from the hand in the image
        /// (m); nearer is the hand or the wrist.
        /// </summary>
        public float MinReach { get; set; } = 0.08f;

        /// <summary>
        /// The tape's far end is at most this far from the hand in the image (m). 0.45, not the 0.55 first planned: on the
        /// probe recording (TestData/ir), 0.55 let a room reflection about 0.5 m from the hand in as the tip (while
        /// the wand pointed at the screen, the spots found were a median 0.50 m from the hand), and the calibrated
        /// length then followed the gate (0.53 m) instead of the wand (0.39 m with 0.45). The probe's own rule was
        /// 0.45, and a player holding the wand (1.6 m from the sensor) had the tape within 0.33 m of the hand in 95%
        /// of the frames. The calibrated wand length can never exceed this gate. The bridge widens it for a fixed wand
        /// length (--wand-length) longer than 0.40 m, to that length + 0.05 m.
        /// </summary>
        public float MaxReach { get; set; } = 0.45f;

        /// <summary>
        /// A saturated spot larger than this (m², at the hand's depth) is not the tape: a white sweater right in front
        /// of the sensor, a lamp. The tape's spot was 3-15 cm² in the probe, so 30 cm² leaves a wide margin.
        /// </summary>
        public float MaxBlobArea { get; set; } = 0.003f;

        /// <summary>
        /// The tip pixel is the spot's far end: the mean of its pixels at most this far (pixels) inside its pixel farthest
        /// from the hand in the image. A band of tape wrapped round the last 5-10 cm of the wand, or an end cap, is a long
        /// spot whose centre lies several cm short of the wand's end; its far end is the end (within a pixel on synthetic
        /// bands 3-5 px wide, see IrTipFarEndTests). 1.5 px takes the last row or two of pixels across the band at any angle
        /// (neighbours along the band are 1 or 1.41 px apart, the next ones 2 or more). A small spot (the strip seen
        /// end-on) stays at its centre: exactly for a single pixel, a pair, an L of 3 or a 2 x 2 square (all within the
        /// band), within 1 px for any other compact spot of up to 4 pixels (a row of 4 along the hand's direction: 1 px);
        /// a diagonal streak of 4 along the hand's direction, a line rather than a spot, moves 1.41 px toward its end.
        /// <para>
        /// What comes with the farthest pixel: the end cap seen end-on (the wand pointing at the sensor) is a round spot,
        /// and its far end is the cap's rim on the side away from the hand, about the cap's radius past the end of the
        /// wand's axis, so it moves a little with the hand joint where the centre does not (with 2 cm of joint jitter, under
        /// 1.5 px a frame at 1.6 m, see IrTipFarEndTests). A small reflection that touches the band beyond its end joins
        /// the spot and becomes its far end for as long as they touch: 2-4.5 px out, where the centre moved 0.4-1 px (one
        /// touching it on the hand's side no longer matters). A very large value gives the spot's centre (the rule before
        /// the far end; for comparisons only).
        /// </para>
        /// </summary>
        public float FarEndBand { get; set; } = 1.5f;

        /// <summary>Depth camera focal length, pixels (Kinect v2: about 366, 512 px over 70.6 degrees).</summary>
        public float FocalLengthPixels { get; set; } = 366f;

        /// <summary>A pixel saturated in at least this share of the last <see cref="StuckWindowFrames"/> frames is stuck (0..1].</summary>
        public float StuckShare { get; set; } = 0.9f;

        /// <summary>Frames over which stuck pixels are learned; 0 turns the learner off.</summary>
        public int StuckWindowFrames { get; set; } = 300;

        /// <summary>The wand length (hand joint to tape, m) used until the calibration has enough samples.</summary>
        public float InitialWandLength { get; set; } = 0.37f;

        /// <summary>A fixed wand length (m, e.g. measured with a tape measure); null = calibrate it from the image.</summary>
        public float? FixedWandLength { get; set; }

        /// <summary>The calibrated length is clamped to at least this (m).</summary>
        public float MinWandLength { get; set; } = 0.25f;

        /// <summary>The calibrated length is clamped to at most this (m).</summary>
        public float MaxWandLength { get; set; } = 0.60f;

        /// <summary>
        /// While the previous tip is at most this old (s), the candidate nearest to it is taken (or none, if even that
        /// one jumped more than <see cref="MaxJump"/>); after that the largest candidate.
        /// </summary>
        public double ContinuitySeconds { get; set; } = 0.15;

        /// <summary>The largest jump from the previous tip that continuity accepts (m, in the image at the hand's depth).</summary>
        public float MaxJump { get; set; } = 0.20f;

        /// <summary>
        /// Calibration: the wand length is this percentile of the hand's distance from the tip pixel's camera ray
        /// (<see cref="IrTipDetector.RayDistance"/>) over the last <see cref="CalibrationFrames"/> frames in which the tape
        /// was found. That distance is the wand's length when the wand is held square to the ray (across the camera), less
        /// otherwise. On a synthetic wand turning in front of the player 1.2-2.5 m from the sensor (IrTipFarEndTests) the
        /// 95th percentile is 1-3 mm short of the true length; hand-joint noise makes it longer, up to about 1 cm with 1 cm
        /// of noise per axis (0.90 would take half of that off, but needs the wand square to the ray in more of the frames).
        /// </summary>
        public float CalibrationPercentile { get; set; } = 0.95f;

        /// <summary>How many of the latest found frames the calibration looks at.</summary>
        public int CalibrationFrames { get; set; } = 600;

        /// <summary>The calibration replaces <see cref="InitialWandLength"/> once it has this many found frames.</summary>
        public int CalibrationMinFrames { get; set; } = 60;

        /// <summary>
        /// A found frame only goes into the calibration when its spot continues the tracked one (continuity) and moved at
        /// least this far since the previous found frame (m, in the image at the hand's depth; 0.004 m is about 1 pixel at
        /// 1.6 m). A reflection in the room does not move; the tape on a wand in use does, and the calibration needs the
        /// moments the wand is swung across the camera anyway. 0: every found frame counts.
        /// </summary>
        public float CalibrationMinMotion { get; set; } = 0.004f;

        /// <summary>
        /// The tip spot moved by less than this since the previous found frame (pixels, in x and in y): it is not a tape in
        /// a hand (a hand always jitters), so its pixels count for the stuck-pixel learner like any other. A moving tip
        /// spot is taken back out of the learner's counts for that frame, so a tape held still for a long time is never
        /// learned as stuck pixels, while a stuck pixel is learned even while it is taken for the tip.
        /// </summary>
        public float StaticSpotTolerance { get; set; } = 0.01f;
    }
}
