using System;
using System.Collections.Generic;
using Wand;
using Wand.Core.IrTip;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// --ir-tip: where the pipeline gets the wand tip that the Kinect's infrared camera saw (the retroreflective
    /// tape at the tip of the real wand). The live Kinect looks for it in the infrared image that came with the
    /// frame (<see cref="KinectIrBodySource"/>); a replay, eval or segments run hands out the tips that were
    /// recorded with the frames (<see cref="RecordedIrTips"/>, <see cref="ReplayBodySource"/>).
    /// <para>
    /// The pipeline asks once per frame in which the player's body is there, right after the player was picked,
    /// always for the frame the source returned last. The observation goes to the WandEstimator, which takes the
    /// wand's direction from it while the tape is seen and falls back to the skeleton smoothly when it is not.
    /// </para>
    /// </summary>
    internal interface IIrTipProvider
    {
        /// <summary>
        /// The tip seen for <paramref name="player"/> (whose wand is in <paramref name="hand"/>) in
        /// <paramref name="frame"/>, or null when there was nothing to look in: no infrared image came with the
        /// frame, the hand is not tracked or not in the image, or the recording has no tip for this frame.
        /// An observation with Found = false means the detector looked and did not see the tape.
        /// </summary>
        IrTipObservation? TipFor(SensorFrame frame, BodyFrame player, JointId hand);

        /// <summary>The wand length (grip to tape) the tips use now, meters; null while it is not known.</summary>
        float? WandLength { get; }

        /// <summary>How many stuck (always saturated) sensor pixels the detector has learned; null for recorded tips.</summary>
        int? StuckPixelCount { get; }
    }

    /// <summary>Settings shared by the commands that take --ir-tip.</summary>
    internal static class IrTipSettings
    {
        /// <summary>
        /// Metadata line written at the top of a recording made with run --ir-tip --record ("# ir_tip=on"), so a
        /// replay can tell such a recording from one without tips even if the tape was never seen.
        /// </summary>
        public const string MetadataKey = "ir_tip";

        /// <summary>Metadata line with the fixed wand length (--wand-length), meters; absent when it was calibrated.</summary>
        public const string WandLengthMetadataKey = "wand_length";

        /// <summary>
        /// Metadata line next to "ir_tip=on" that says whether the tips steered the wand live: "steer" (--ir-tip) or
        /// "record" (--ir-record: only recorded, the wand followed the skeleton). Replay, eval and segments with --ir-tip
        /// take the wand's direction from the tips in both cases; without --ir-tip they ignore them.
        /// </summary>
        public const string ModeMetadataKey = "ir_mode";

        /// <summary>The <see cref="ModeMetadataKey"/> values.</summary>
        public const string ModeSteer = "steer", ModeRecord = "record";

        /// <summary>The <see cref="ModeMetadataKey"/> value for a mode (null for <see cref="IrMode.Off"/>).</summary>
        public static string ModeValue(IrMode mode) => mode == IrMode.Steer ? ModeSteer : mode == IrMode.Record ? ModeRecord : null;

        /// <summary>True when a recording says its tips were only recorded live (--ir-record), not used to steer the wand.</summary>
        public static bool WasRecordOnly(IReadOnlyDictionary<string, string> metadata) =>
            metadata != null && metadata.TryGetValue(ModeMetadataKey, out string value)
            && value.Trim().Equals(ModeRecord, StringComparison.OrdinalIgnoreCase);

        /// <summary>Added to a fixed wand length for the search radius (m): the hand joint is the middle of the palm, not the grip.</summary>
        public const float ReachMargin = 0.05f;

        /// <summary>
        /// The detector's MinReach (m) for wand pointing (run --aim pointing and calibrate-pointing): the library's 0.08 m
        /// threw the tape away whenever the wand pointed near the Kinect, which is where the bottom of a TV above the
        /// sensor is (29 Nov: the 37 cm wand aimed at the TV's bottom middle from 2.2 m looks 5-7 cm long in the image,
        /// and that dot never saw the tape). Spots on the wrist (a watch) stay out through the pointer's 110 degree gate.
        /// </summary>
        public const float PointingMinReach = 0.03f;

        /// <summary>
        /// The wand length (m, hand joint -> tape's far end) for wand pointing when --wand-length is not given. The
        /// detector's own length calibration does not suit pointing: aimed at a TV above the Kinect the wand points nearly
        /// at the camera, the ray distance it measures stays short, and on 29 Nov it fell to its 0.25 m minimum during the
        /// calibration while the game ran with 0.37 m, so the two placed the tip 12 cm apart. 0.33 m: the 95th percentile of
        /// the hand's distance from the tape's ray in that evening's games (a 39.5 cm wand, its grip in the fist). With one
        /// fixed length in both, the refit's leave-one-dot-out error fell from 7.2 to 6.2 cm.
        /// </summary>
        public const float PointingWandLength = 0.33f;

        /// <summary>
        /// The detector's settings for wand pointing: <paramref name="options"/> with <see cref="PointingMinReach"/> and, unless
        /// --wand-length fixed one, the wand length <see cref="PointingWandLength"/>.
        /// </summary>
        public static IrTipOptions ForPointing(IrTipOptions options)
        {
            if (options != null)
            {
                options.MinReach = Math.Min(options.MinReach, PointingMinReach);
                if (!options.FixedWandLength.HasValue)
                    options.FixedWandLength = PointingWandLength;
            }
            return options;
        }

        /// <summary>
        /// The detector's settings: the library defaults, plus --wand-length (null = calibrate the length). The tape is at
        /// most the wand's length from the hand in the image, so a fixed length longer than the default search radius
        /// (MaxReach 0.45 m) opens the radius to the length plus <see cref="ReachMargin"/>; otherwise a longer wand would
        /// only be found while it points toward or away from the camera. A calibrated length stays within 0.45 m.
        /// </summary>
        public static IrTipOptions DetectorOptions(float? wandLength)
        {
            var options = new IrTipOptions();
            if (wandLength.HasValue)
            {
                options.FixedWandLength = wandLength.Value;
                options.MaxReach = Math.Max(options.MaxReach, wandLength.Value + ReachMargin);
            }
            return options;
        }

        /// <summary>For the start-up line: how the wand's direction is found (--ir-tip), or that the tips are only recorded (--ir-record).</summary>
        public static string DescribeLive(IrTipOptions options, IrMode mode = IrMode.Steer)
        {
            string length = options.FixedWandLength.HasValue
                ? Invariant($"wand length fixed at {options.FixedWandLength.Value:0.00} m")
                : Invariant($"wand length calibrated from {options.InitialWandLength:0.00} m");
            return mode == IrMode.Record
                ? "the tape is looked for and recorded, but the wand follows the skeleton as without infrared (--ir-record), " + length
                : "wand direction from the infrared tape (--ir-tip), " + length;
        }

        /// <summary>The error for --ir-tip on a recording that was made without it.</summary>
        public const string NoTipsMessage =
            "it has no infrared tip records (it was not made with --ir-tip or --ir-record); leave out --ir-tip to use the skeleton alone";

        /// <summary>
        /// True when a recording carries tips: its metadata says it was made with --ir-tip, or any frame has a tip
        /// record (also for a file whose metadata got lost).
        /// </summary>
        public static bool HasTips(IReadOnlyDictionary<string, string> metadata, IReadOnlyList<IrTipObservation?> tips)
        {
            if (metadata != null && metadata.TryGetValue(MetadataKey, out string value)
                && value.Trim().Equals("on", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (tips != null)
            {
                foreach (IrTipObservation? tip in tips)
                {
                    if (tip.HasValue)
                        return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// The tips recorded with a recording's frames (eval, segments): the same observation the live run passed on
    /// for the same frame, so the offline run reproduces it. Frames are matched by object identity.
    /// </summary>
    internal sealed class RecordedIrTips : IIrTipProvider
    {
        private readonly Dictionary<SensorFrame, IrTipObservation> _tips = new Dictionary<SensorFrame, IrTipObservation>();

        /// <param name="frames">The recording's frames.</param>
        /// <param name="tips">Parallel to <paramref name="frames"/>: the tip recorded with each frame, or null.</param>
        public RecordedIrTips(IReadOnlyList<SensorFrame> frames, IReadOnlyList<IrTipObservation?> tips)
        {
            if (frames == null) throw new ArgumentNullException(nameof(frames));
            if (tips == null) throw new ArgumentNullException(nameof(tips));
            if (tips.Count != frames.Count) throw new ArgumentException("one tip entry per frame is needed", nameof(tips));
            for (int i = 0; i < frames.Count; i++)
            {
                if (tips[i].HasValue && frames[i] != null)
                    _tips[frames[i]] = tips[i].Value; // SensorFrame has no Equals override: identity
            }
        }

        /// <summary>Number of frames with a tip record.</summary>
        public int Count => _tips.Count;

        public IrTipObservation? TipFor(SensorFrame frame, BodyFrame player, JointId hand)
        {
            if (frame == null || !_tips.TryGetValue(frame, out IrTipObservation tip))
                return null;
            WandLength = tip.WandLength;
            return tip;
        }

        /// <summary>The length of the latest tip handed out (recorded with it).</summary>
        public float? WandLength { get; private set; }

        public int? StuckPixelCount => null;
    }

    /// <summary>
    /// Counts how often the tape was seen, for the log line every <see cref="Interval"/> seconds of run and replay
    /// ("ir tip: seen 55% (5 s), wand length 0.37 m, stuck pixels 1") and the totals at the end. Fed once per
    /// frame in which the player's body was there to look for the tip.
    /// </summary>
    internal sealed class IrTipLog
    {
        /// <summary>Seconds between two log lines.</summary>
        public const double Interval = 5.0;

        private int _frames;
        private int _found;

        /// <summary>Frames with the player's body since the start.</summary>
        public long TotalFrames { get; private set; }

        /// <summary>Frames in which the tape was seen since the start.</summary>
        public long TotalFound { get; private set; }

        /// <summary>
        /// Frames in which the detector looked for the tape since the start (it had an infrared image and the wand
        /// hand inside it: an observation, found or not). <see cref="TotalFound"/> is part of these.
        /// </summary>
        public long TotalLooked { get; private set; }

        /// <summary>One frame with the player's body: <paramref name="tip"/> as the provider gave it (null = not looked for).</summary>
        public void Add(IrTipObservation? tip)
        {
            bool found = tip.HasValue && tip.Value.Found;
            _frames++;
            TotalFrames++;
            if (tip.HasValue)
                TotalLooked++;
            if (found)
            {
                _found++;
                TotalFound++;
            }
        }

        /// <summary>The line for the last <paramref name="seconds"/> seconds; starts counting the next interval.</summary>
        public string TakeLine(double seconds, float? wandLength, int? stuckPixels)
        {
            string seen = _frames == 0
                ? Invariant($"ir tip: no player ({seconds:0} s)")
                : Invariant($"ir tip: seen {Percent(_found, _frames)}% ({seconds:0} s)");
            _frames = 0;
            _found = 0;
            return seen + Details(wandLength, stuckPixels);
        }

        /// <summary>The totals, for the end of a run.</summary>
        public string SummaryLine(float? wandLength, int? stuckPixels)
        {
            string seen = TotalFrames == 0
                ? "ir tip: no frame with the player"
                : Invariant($"ir tip: seen in {Percent(TotalFound, TotalFrames)}% of the player's frames ({TotalFound} of {TotalFrames})");
            return seen + Details(wandLength, stuckPixels);
        }

        private static string Details(float? wandLength, int? stuckPixels) =>
            (wandLength.HasValue ? Invariant($", wand length {wandLength.Value:0.00} m") : "")
            + (stuckPixels.HasValue ? Invariant($", stuck pixels {stuckPixels.Value}") : "");

        private static long Percent(long part, long whole) => whole <= 0 ? 0 : (long)Math.Round(100.0 * part / whole);
    }
}
