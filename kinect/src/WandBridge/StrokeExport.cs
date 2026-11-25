using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Wand;
using Wand.Gestures;

namespace WandBridge
{
    /// <summary>One movement the gesture Segmenter cut out of a recording, and what the bridge did with it.</summary>
    internal sealed class ExportedStroke
    {
        /// <summary>0, 1, 2 ... in the order the movements started.</summary>
        public int Index;

        /// <summary>First and last moment of the movement, seconds since the recording's first frame.</summary>
        public double Start, End;

        /// <summary>How the Segmenter ended it: "completed" (the wand came to rest), "too_long" or "lost_tracking".</summary>
        public string Segmenter = "";

        /// <summary>True if cast_start went out when the movement began (false for a quiet movement).</summary>
        public bool Announced;

        /// <summary>
        /// Why it was quiet: "rest_pose" (arm hanging: getting ready), "follow_through" (soon after a cast) or "return"
        /// (going back the way the previous cast went); "" if announced (TemplateGestureRecognizer.QuietReason).
        /// </summary>
        public string Quiet = "";

        /// <summary>What the game got at the end: "spell", "cast_fail" or "silent" (nothing at all).</summary>
        public string Bridge = "";

        /// <summary>The classifier's best gesture ("" if the movement was not classified, e.g. lost_tracking).</summary>
        public string Gesture = "";

        /// <summary>The classifier's confidence for <see cref="Gesture"/>, 0..1.</summary>
        public float Confidence;

        /// <summary>cast_fail only: its reason (unrecognized, too_short, too_long, lost_tracking).</summary>
        public string Reason = "";

        /// <summary>
        /// How many movements the classification spanned: 1 = this movement alone; 2 or more = joined with the
        /// pieces right before it (RecognizerOptions.JoinGap), e.g. a zigzag with a stop at each corner.
        /// </summary>
        public int Joined = 1;

        /// <summary>The wand poses from <see cref="Start"/> to <see cref="End"/> (Time = sensor time, untracked ones included).</summary>
        public List<WandPose> Frames = new List<WandPose>();
    }

    /// <summary>
    /// The "segments" command's work: runs a recording through the bridge's player selection, wand estimator
    /// and gesture recognizer (as "train" does) and lists EVERY movement the Segmenter confirmed, including
    /// the quiet ones the game never hears about (raising the arm from the rest pose, return strokes right
    /// after a cast). Used to build labeled datasets for training other classifiers (kinect/ml).
    /// <para>
    /// The recognizer keeps the Segmenter's events to itself, so a second Segmenter with the same options
    /// gets the same poses: it cuts exactly the same movements, and the recognizer's events at the same pose
    /// say what the game was sent for each one. Movements that never got confirmed (twitches smaller than
    /// SegmenterOptions.ConfirmDistance) can never become a cast, and are not listed.
    /// </para>
    /// </summary>
    internal static class StrokeExport
    {
        /// <param name="strokeClassifier">--classifier ml: names the movements instead of the templates (null = templates).</param>
        /// <param name="swipeFromRest">--swipe-from-rest (RecognizerOptions.SwipeFromRest).</param>
        /// <param name="irTips">--ir-tip: the wand poses use the tips recorded with the frames (the recording must be loaded with them).</param>
        public static List<ExportedStroke> Run(OfflineRecording recording, GestureTemplates templates, bool leftHanded,
            IStrokeClassifier strokeClassifier = null, bool swipeFromRest = false, bool irTips = false)
        {
            List<WandPose> poses = recording.WandPoses(leftHanded, irTips);
            var recognizer = new TemplateGestureRecognizer(templates ?? GestureTemplates.CreateDefault(), PipelineSettings.GestureOptions(swipeFromRest))
            {
                StrokeClassifier = strokeClassifier,
            };
            var segmenter = new Segmenter(recognizer.Options.Segmenter);
            double t0 = recording.Frames.Count > 0 ? recording.Frames[0].Time : 0;

            var strokes = new List<ExportedStroke>();
            ExportedStroke open = null;
            double openStart = 0; // sensor time of the open stroke's first sample

            // Handles the segmenter's events for the pose at poses[last] (results = the recognizer's events then).
            void Handle(IReadOnlyList<SegmentEvent> events, IReadOnlyList<GestureEvent> results, int last)
            {
                foreach (SegmentEvent e in events)
                {
                    if (e.Kind == SegmentEventKind.Started)
                    {
                        openStart = segmenter.CastStartTime;
                        bool announced = results.Any(r => r.Kind == GestureEventKind.CastStarted);
                        open = new ExportedStroke
                        {
                            Index = strokes.Count,
                            Start = openStart - t0,
                            Announced = announced,
                            Quiet = recognizer.QuietReason,
                        };
                        strokes.Add(open);
                        continue;
                    }
                    if (open == null)
                        continue; // cannot happen: every Completed/Failed follows a Started

                    double end = e.Segment != null ? e.Segment.EndTime : e.Time;
                    open.End = end - t0;
                    open.Segmenter = e.Kind == SegmentEventKind.Completed ? "completed" : e.Reason;
                    GestureEvent result = results.FirstOrDefault(r => r.Kind != GestureEventKind.CastStarted);
                    open.Bridge = result == null ? "silent" : result.Kind == GestureEventKind.Recognized ? "spell" : "cast_fail";
                    open.Reason = result != null && result.Kind == GestureEventKind.Failed ? result.Reason : "";
                    if (e.Kind == SegmentEventKind.Completed && recognizer.LastClassification != null)
                    {
                        open.Gesture = recognizer.LastClassification.Gesture;
                        open.Confidence = recognizer.LastClassification.Confidence;
                        open.Joined = recognizer.LastSegmentPieces;
                    }

                    // The poses of the movement: walk back from the pose that ended it.
                    for (int k = last; k >= 0 && poses[k].Time >= openStart; k--)
                    {
                        if (poses[k].Time <= end)
                            open.Frames.Insert(0, poses[k]);
                    }
                    open = null;
                }
            }

            for (int i = 0; i < poses.Count; i++)
            {
                IReadOnlyList<GestureEvent> results = recognizer.Update(poses[i]);
                Handle(segmenter.Update(poses[i]), results, i);
            }
            IReadOnlyList<GestureEvent> flushed = recognizer.Flush();
            Handle(segmenter.Flush(), flushed, poses.Count - 1);
            return strokes;
        }

        /// <summary>
        /// One stroke as a line of JSON (kinect/ml/README.md describes the fields). Each frame is
        /// [t, x, y, z, dx, dy, dz, speed, tracked]: t in seconds since the recording's first frame, the
        /// wand tip and its direction in game space, the estimator's smoothed speed in m/s, tracked 1 or 0.
        /// </summary>
        public static string ToJsonLine(string file, string recordingLabel, ExportedStroke s, double recordingStartTime)
        {
            var sb = new StringBuilder(256 + 80 * s.Frames.Count);
            sb.Append("{\"file\":").Append(Quote(file))
              .Append(",\"recording_label\":").Append(Quote(recordingLabel))
              .Append(",\"stroke\":").Append(s.Index.ToString(CultureInfo.InvariantCulture))
              .Append(",\"start\":").Append(Num(s.Start, 3))
              .Append(",\"end\":").Append(Num(s.End, 3))
              .Append(",\"segmenter\":").Append(Quote(s.Segmenter))
              .Append(",\"announced\":").Append(s.Announced ? "true" : "false")
              .Append(",\"quiet\":").Append(Quote(s.Quiet))
              .Append(",\"bridge\":").Append(Quote(s.Bridge))
              .Append(",\"bridge_gesture\":").Append(Quote(s.Gesture))
              .Append(",\"bridge_confidence\":").Append(Num(s.Confidence, 3))
              .Append(",\"bridge_reason\":").Append(Quote(s.Reason))
              .Append(",\"bridge_joined\":").Append(s.Joined.ToString(CultureInfo.InvariantCulture))
              .Append(",\"frames\":[");
            for (int i = 0; i < s.Frames.Count; i++)
            {
                WandPose p = s.Frames[i];
                if (i > 0)
                    sb.Append(',');
                sb.Append('[').Append(Num(p.Time - recordingStartTime, 4))
                  .Append(',').Append(Num(p.Position.X, 4)).Append(',').Append(Num(p.Position.Y, 4)).Append(',').Append(Num(p.Position.Z, 4))
                  .Append(',').Append(Num(p.Direction.X, 3)).Append(',').Append(Num(p.Direction.Y, 3)).Append(',').Append(Num(p.Direction.Z, 3))
                  .Append(',').Append(Num(p.Speed, 3))
                  .Append(',').Append(p.Tracked ? '1' : '0').Append(']');
            }
            return sb.Append("]}").ToString();
        }

        /// <summary>Invariant culture ('.' even on the Finnish laptop), NaN/Infinity as 0, never "-0.000".</summary>
        private static string Num(double value, int decimals)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                value = 0;
            string text = value.ToString("F" + decimals, CultureInfo.InvariantCulture);
            if (text.StartsWith("-") && double.Parse(text, CultureInfo.InvariantCulture) == 0)
                text = text.Substring(1); // e.g. -0.00001 printed as "-0.0000"
            return text;
        }

        private static string Quote(string text)
        {
            var sb = new StringBuilder(text.Length + 2).Append('"');
            foreach (char c in text)
            {
                if (c == '"' || c == '\\')
                    sb.Append('\\').Append(c);
                else if (c < 0x20)
                    sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else
                    sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
