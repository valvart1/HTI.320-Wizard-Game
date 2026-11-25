using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Wand;
using Wand.Core;
using Wand.Core.IrTip;

namespace WandBridge
{
    /// <summary>
    /// A recording loaded completely into memory for the offline commands (train, eval), plus the
    /// helpers they share: which gesture a recording shows, and running its frames through the pipeline
    /// as fast as possible. Loaded for --ir-tip, it also holds the tip recorded with each frame.
    /// </summary>
    internal sealed class OfflineRecording
    {
        private OfflineRecording(string path, IReadOnlyDictionary<string, string> metadata, List<SensorFrame> frames, bool truncated,
            List<IrTipObservation?> irTips)
        {
            Path = path;
            Metadata = metadata;
            Frames = frames;
            TruncatedLastLine = truncated;
            IrTips = irTips;
        }

        public string Path { get; }
        public string FileName => System.IO.Path.GetFileName(Path);
        public IReadOnlyDictionary<string, string> Metadata { get; }
        public List<SensorFrame> Frames { get; }
        public bool TruncatedLastLine { get; }

        /// <summary>
        /// Loaded with --ir-tip: parallel to <see cref="Frames"/>, the tip recorded with each frame or null where it
        /// has none. Null when the recording was loaded without --ir-tip.
        /// </summary>
        public IReadOnlyList<IrTipObservation?> IrTips { get; }

        /// <summary>Loaded with --ir-tip: the recorded tips as the pipeline's tip provider (null otherwise).</summary>
        public IIrTipProvider IrTipProvider() => IrTips == null ? null : new RecordedIrTips(Frames, IrTips);

        /// <summary>Recorded length in seconds; a backwards jump of the recorded clock adds nothing (see <see cref="ElapsedTimes"/>).</summary>
        public double Duration => Frames.Count == 0 ? 0 : ElapsedTimes(Frames)[Frames.Count - 1];

        /// <summary>The recording says the wand was in the left hand ("# hand=left").</summary>
        public bool LeftHanded =>
            Metadata.TryGetValue("hand", out string hand) && hand.Trim().Equals("left", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Reads the whole file. Throws (with the file name in the message) if it is not a valid recording, or,
        /// with <paramref name="irTips"/> (--ir-tip), if it has no infrared tip records.
        /// </summary>
        public static OfflineRecording Load(string path, bool irTips = false)
        {
            try
            {
                using (var reader = new RecordingReader(path))
                {
                    var metadata = reader.Metadata.ToDictionary(p => p.Key, p => p.Value);
                    if (!irTips)
                        return new OfflineRecording(path, metadata, reader.ReadFrames().ToList(), reader.TruncatedLastLine, null);

                    List<SensorFrame> frames = IrTipRecording.ReadFrames(reader, out List<IrTipObservation?> tips);
                    if (!IrTipSettings.HasTips(metadata, tips))
                        throw new InvalidDataException(IrTipSettings.NoTipsMessage);
                    return new OfflineRecording(path, metadata, frames, reader.TruncatedLastLine, tips);
                }
            }
            catch (Exception ex) when (IsFileProblem(ex))
            {
                throw new InvalidDataException(path + ": " + ex.Message, ex);
            }
        }

        /// <summary>
        /// The exceptions that opening or reading a recording throws for a bad file or file name, e.g. a
        /// missing file, no access, not a recording, "a|b.rec" (ArgumentException on .NET Framework) or
        /// "C:\x:y.rec" (NotSupportedException).
        /// </summary>
        public static bool IsFileProblem(Exception ex) =>
            ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException
            || ex is ArgumentException || ex is NotSupportedException;

        /// <summary>
        /// The gesture this recording shows. From the "# label=" metadata if there is one: used as written,
        /// except that a known gesture followed by "_..." is that gesture (circle_01 -> circle), so a new
        /// gesture may have a name like fire_ball. Otherwise from the file name, see <see cref="GestureName"/>.
        /// </summary>
        public string GestureLabel(IEnumerable<string> knownGestures)
        {
            if (Metadata.TryGetValue("label", out string value) && value.Trim().Length > 0)
                return KnownGesturePrefix(value.Trim(), knownGestures) ?? value.Trim();
            return GestureName(System.IO.Path.GetFileNameWithoutExtension(Path), knownGestures);
        }

        /// <summary>
        /// Gesture name from a file name: a known gesture, alone or followed by "_..." (swipe_up_03 ->
        /// swipe_up, circle_01 -> circle); anything else is cut at its first '_' (wave_02 -> wave).
        /// </summary>
        public static string GestureName(string fileName, IEnumerable<string> knownGestures)
        {
            string known = KnownGesturePrefix(fileName, knownGestures);
            if (known != null)
                return known;
            int underscore = fileName.IndexOf('_');
            return underscore > 0 ? fileName.Substring(0, underscore) : fileName;
        }

        /// <summary>The known gesture that <paramref name="name"/> is, or starts with followed by '_'; else null.</summary>
        private static string KnownGesturePrefix(string name, IEnumerable<string> knownGestures)
        {
            // Longest first, so swipe_up_2 is swipe_up even if a gesture "swipe" exists too.
            foreach (string gesture in knownGestures.Distinct().OrderByDescending(g => g.Length))
            {
                if (name.Equals(gesture, StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith(gesture + "_", StringComparison.OrdinalIgnoreCase))
                {
                    return gesture;
                }
            }
            return null;
        }

        /// <summary>
        /// Expands wildcards like recordings\*.rec (cmd.exe and PowerShell pass them on unexpanded to
        /// .NET Framework programs). Names without wildcards are kept as they are.
        /// </summary>
        public static List<string> ExpandWildcards(IEnumerable<string> names)
        {
            var result = new List<string>();
            foreach (string name in names)
            {
                if (name.IndexOfAny(new[] { '*', '?' }) < 0)
                {
                    result.Add(name);
                    continue;
                }
                CommandLine.CheckPath(name, wildcards: true);
                string folder = System.IO.Path.GetDirectoryName(name);
                string pattern = System.IO.Path.GetFileName(name);
                string searchIn = string.IsNullOrEmpty(folder) ? "." : folder;
                string[] matches = Directory.Exists(searchIn) ? Directory.GetFiles(searchIn, pattern) : new string[0];
                if (matches.Length == 0)
                    throw new FileNotFoundException("no files match " + name);
                Array.Sort(matches, StringComparer.OrdinalIgnoreCase);
                // Keep the folder exactly as typed (GetFiles adds ".\" for the current folder).
                result.AddRange(matches.Select(m => string.IsNullOrEmpty(folder) ? System.IO.Path.GetFileName(m) : m));
            }
            return result;
        }

        /// <summary>The gesture names every recording can be labeled with without surprises.</summary>
        public static IEnumerable<string> BuiltInGestures => SpellBook.GestureToSpell.Keys;

        /// <summary>
        /// The wand poses the live bridge would compute from these frames: the same player tracking
        /// (on the clock of <see cref="ElapsedTimes"/>) and wand estimation, without the timing. Frames
        /// without the player give untracked poses, like a lost hand. (The estimator restarts its filters
        /// by itself when the player's TrackingId changes.)
        /// With <paramref name="irTips"/> (--ir-tip, the recording loaded with its tips) the estimator gets the
        /// tip recorded with each frame in which the player's body is there, as the pipeline would.
        /// </summary>
        public List<WandPose> WandPoses(bool leftHanded, bool irTips = false)
        {
            if (irTips && IrTips == null)
                throw new InvalidOperationException("the recording was loaded without its infrared tips");
            var tracker = new PlayerTracker(new PipelineSettings().PlayerLostGrace);
            var estimator = new WandEstimator(PipelineSettings.EstimatorOptions(leftHanded));
            double[] times = ElapsedTimes(Frames);
            var poses = new List<WandPose>(Frames.Count);
            for (int i = 0; i < Frames.Count; i++)
            {
                BodyFrame body = tracker.Update(Frames[i], times[i]);
                if (!irTips)
                    poses.Add(estimator.Update(Frames[i].Time, body));
                else
                    poses.Add(estimator.Update(Frames[i].Time, body, body != null ? IrTips[i] : null));
            }
            return poses;
        }

        /// <summary>
        /// Every frame's time on a clock that starts at 0 with the first frame and never runs backwards:
        /// each frame adds the recorded time since the previous frame, and a backwards jump of the
        /// recorded clock (e.g. the Kinect's clock was reset) adds nothing.
        /// </summary>
        public static double[] ElapsedTimes(IReadOnlyList<SensorFrame> frames)
        {
            var times = new double[frames.Count];
            for (int i = 1; i < frames.Count; i++)
            {
                double step = frames[i].Time - frames[i - 1].Time;
                times[i] = times[i - 1] + (step > 0 ? step : 0); // also 0 for NaN
            }
            return times;
        }

        /// <summary>
        /// Runs the frames through <paramref name="pipeline"/> as fast as possible, with a simulated clock:
        /// "now" = <see cref="ElapsedTimes"/>. Between frames the pipeline is ticked every 10 ms of
        /// simulated time, exactly as the live loop would, so stalls in the recording are noticed when they
        /// would have been live. Returns the simulated end time.
        /// </summary>
        public double RunThrough(BridgePipeline pipeline)
        {
            const double TickStep = 0.01;
            const double MaxSimulatedGap = 5.0; // a longer gap behaves the same after this: no need to tick through hours

            double[] times = ElapsedTimes(Frames);
            double clock = 0;
            bool available = true;
            for (int i = 0; i < Frames.Count; i++)
            {
                // Tick through the gap since the previous frame, but only its first seconds when it is long.
                double now = times[i];
                double tickUntil = Math.Min(now, clock + MaxSimulatedGap);
                while (clock + TickStep < tickUntil)
                {
                    clock += TickStep;
                    pipeline.Tick(clock, available);
                }
                clock = now;

                available = Frames[i].SensorAvailable;
                pipeline.ProcessFrame(Frames[i], clock);
                pipeline.Tick(clock, available);
            }
            pipeline.Finish(clock);
            return clock;
        }
    }
}
