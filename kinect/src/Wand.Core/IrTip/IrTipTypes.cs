using System.Globalization;

namespace Wand.Core.IrTip
{
    /// <summary>
    /// The player's joints as the detector needs them: the wand hand and the head in depth-image pixels (the
    /// infrared image has the same pixels; Kinect CoordinateMapper.MapCameraPointToDepthSpace), and the hand in
    /// Kinect camera space. All of the same body, and the hand is the one that holds the wand.
    /// </summary>
    public struct IrJoints
    {
        /// <summary>The wand hand in depth-image pixels (x to the right, y down).</summary>
        public float HandX, HandY;

        /// <summary>False when the head is not tracked or not in the image: no glasses mask then.</summary>
        public bool HasHead;

        /// <summary>The Head joint in depth-image pixels.</summary>
        public float HeadX, HeadY;

        /// <summary>The wand hand in Kinect camera space, meters.</summary>
        public Vec3 HandCamera;
    }

    /// <summary>
    /// The unit ray in Kinect camera space through a depth-image position (x, y in pixels), from the camera's origin.
    /// The bridge makes it from CoordinateMapper.MapDepthPointToCameraSpace at 1000 mm, normalised.
    /// </summary>
    public delegate Vec3 PixelRay(float x, float y);

    /// <summary>What <see cref="IrTipDetector.Detect"/> saw in one frame.</summary>
    public struct IrTipObservation
    {
        /// <summary>True when the tape was found; the other fields except <see cref="WandLength"/> are 0 otherwise.</summary>
        public bool Found;

        /// <summary>
        /// The tip pixel in depth-image pixels: the tape spot's far end, the mean of its pixels next to its pixel farthest
        /// from the hand (<see cref="IrTipOptions.FarEndBand"/>). For a band of tape along the wand's end that is the
        /// wand's end; for a small spot (a strip seen end-on) it is the spot's centre.
        /// </summary>
        public float PixelX, PixelY;

        /// <summary>Saturated pixels in the spot.</summary>
        public int Size;

        /// <summary>The brightest pixel in the spot.</summary>
        public ushort Peak;

        /// <summary>
        /// The tip in Kinect camera space (m): the point on the tip pixel's camera ray that is <see cref="WandLength"/>
        /// from the hand, the nearer one to the camera (or the ray's closest point to the hand when it passes farther away).
        /// </summary>
        public Vec3 TipCamera;

        /// <summary>
        /// Hand to tip pixel in the image at the hand's depth (m): the wand's length as the camera sees it, and the reach
        /// gate's measure. Not the calibration's sample: that is the hand's distance from the tip pixel's camera ray
        /// (<see cref="IrTipDetector.RayDistance"/>), which this overestimates when the tip is nearer the camera than the hand.
        /// </summary>
        public float ImpliedLength;

        /// <summary>The wand length (hand joint to tape, m) used for <see cref="TipCamera"/>.</summary>
        public float WandLength;

        /// <summary>
        /// The spot's length along the wand in the image at the hand's depth (m): from its pixel nearest to the hand to
        /// its pixel farthest from it, plus one pixel (a single pixel is one pixel long). About 8 cm for an 8 cm band of
        /// tape seen across the camera, much less for the band seen end-on or mostly hidden (only the end cap seen).
        /// 0 in recordings made before it was recorded (tip record version 1).
        /// </summary>
        public float SpotLength;

        public override string ToString() =>
            Found
                ? string.Format(CultureInfo.InvariantCulture, "tip at ({0:F1}, {1:F1}) px, {2} px, peak {3}, {4}, image length {5:F3} m, wand {6:F3} m, spot length {7:F3} m",
                    PixelX, PixelY, Size, Peak, TipCamera, ImpliedLength, WandLength, SpotLength)
                : string.Format(CultureInfo.InvariantCulture, "no tip, wand {0:F3} m", WandLength);
    }

    /// <summary>How the infrared tape steers the wand's direction in <see cref="Wand.Core.WandEstimator"/> (for logs and tests).</summary>
    public enum IrTipSteering
    {
        /// <summary>The skeleton direction alone: no tape seen yet, or back to the skeleton after a loss.</summary>
        None,

        /// <summary>The direction turns toward the tape at the turn rate: the tape appeared, came back or jumped.</summary>
        Turning,

        /// <summary>The direction is the tape's direction itself.</summary>
        Following,

        /// <summary>The tape is lost; its last direction relative to the arm is kept.</summary>
        Holding,

        /// <summary>The tape has been lost for longer than the hold time; the direction turns back to the skeleton.</summary>
        Fading,
    }

    /// <summary>The detector's counts since the previous <see cref="IrTipDetector.TakeStats"/> (for the bridge's log line).</summary>
    public struct IrTipStats
    {
        /// <summary>Frames passed to Detect (frames with a player).</summary>
        public int Frames;

        /// <summary>Of those, the frames in which the tape was found.</summary>
        public int FoundFrames;

        /// <summary>FoundFrames / Frames (0 without frames).</summary>
        public float FoundShare;

        /// <summary>The wand length now (m).</summary>
        public float WandLength;

        /// <summary>Stuck pixels known now.</summary>
        public int StuckPixels;
    }
}
