using System;
using System.IO;
using Wand.Core.Pointing;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// --aim pointing: the pieces run and replay share (the calibration file, the start-up line, the log line) and the
    /// saving that calibrate-pointing and pointing-fit share. The maths is Wand.Core.Pointing's: the bridge only feeds
    /// PointingEstimator with the player's body and the infrared tip of every frame (<see cref="BridgePipeline"/>).
    /// </summary>
    internal static class PointingAim
    {
        /// <summary>Where calibrate-pointing saves the calibration and run --aim pointing looks for it by default.</summary>
        public const string DefaultCalibrationFile = @"C:\kinect\pointing\pointing.txt";

        /// <summary>
        /// The calibration for --aim pointing, or null after ONE clear warning when the file is missing or cannot be
        /// read: then the bridge uses the box pointer, as without --aim pointing. Never throws for a bad file.
        /// </summary>
        public static PointingCalibration TryLoad(string path, Action<string> warn)
        {
            string problem;
            try
            {
                if (!File.Exists(path))
                {
                    problem = "there is no file " + path + " (make one with: WandBridge calibrate-pointing)";
                }
                else
                {
                    PointingCalibration calibration = PointingCalibration.Load(path);
                    if (calibration != null)
                        return calibration;
                    problem = path + " gave no calibration";
                }
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                // FormatException from Load has a readable message; anything else gets its type too.
                problem = ex is FormatException || ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException
                    ? "cannot read " + path + ": " + ex.Message
                    : "cannot read " + path + " (" + ex.GetType().Name + ": " + ex.Message + ")";
            }
            warn?.Invoke("warning: --aim pointing: " + problem + ". The pointer is the old box pointer (--aim box) instead.");
            return null;
        }

        /// <summary>The start-up line that says which pointer the wand messages carry.</summary>
        public static string StartLine(AimMode requested, PointingCalibration calibration, string path, bool tipsAvailable)
        {
            if (calibration == null)
            {
                return requested == AimMode.Pointing
                    ? "Pointer: the wand tip in a box in front of the shoulders (--aim box), because the pointing calibration cannot be used."
                    : "Pointer: the wand tip in a box in front of the shoulders (--aim box, the default).";
            }
            string describe;
            try { describe = calibration.Describe(); }
            catch (Exception ex) when (!(ex is OutOfMemoryException)) { describe = "?"; }
            return "Pointer: where the wand points on the TV (--aim pointing, " + path + ": " + describe + ")"
                   + (tipsAvailable ? "" : ", from the arm alone (no infrared tips)")
                   + "; a line every 5 s says where it came from (tape / hold / arm).";
        }

        /// <summary>
        /// Saves <paramref name="calibration"/> to <paramref name="path"/> without ever leaving a half-written file: it is
        /// written next to it first and then moved into place. An existing file is kept as "path.bak" when
        /// <paramref name="keepBackup"/> (calibrate-pointing does that once per session, so the .bak is the calibration
        /// from before the session, not the previous round's). Missing folders are created.
        /// </summary>
        public static void SaveWithBackup(PointingCalibration calibration, string path, bool keepBackup)
        {
            string full = Path.GetFullPath(path);
            string folder = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);
            string fresh = full + ".new";
            calibration.Save(fresh);
            if (File.Exists(full))
            {
                if (keepBackup)
                    File.Copy(full, full + ".bak", true);
                File.Delete(full);
            }
            File.Move(fresh, full);
        }

        /// <summary>"tape", "hold", "arm" or "none" (logs, the calibration window).</summary>
        public static string SourceName(PointingSource source)
        {
            switch (source)
            {
                case PointingSource.Tape: return "tape";
                case PointingSource.Hold: return "hold";
                case PointingSource.Arm: return "arm";
                default: return "none";
            }
        }

        public static float Clamp01(float x) => float.IsNaN(x) ? 0.5f : x < 0f ? 0f : x > 1f ? 1f : x;

        public static bool IsFinite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
    }

    /// <summary>
    /// --aim pointing: where the pointer came from, for the log line every <see cref="Interval"/> seconds of run and replay
    /// ("aim: tape 81% hold 7% arm 12% (5 s)") and the totals at the end. Fed once per frame with the player.
    /// </summary>
    internal sealed class AimLog
    {
        /// <summary>Seconds between two log lines.</summary>
        public const double Interval = 5.0;

        private readonly long[] _window = new long[4];   // by PointingSource
        private readonly long[] _total = new long[4];

        /// <summary>Frames with the player since the start.</summary>
        public long TotalFrames { get; private set; }

        /// <summary>Frames in which the pointer came from <paramref name="source"/> since the start.</summary>
        public long Total(PointingSource source) => _total[Index(source)];

        public void Add(PointingSource source)
        {
            int i = Index(source);
            _window[i]++;
            _total[i]++;
            TotalFrames++;
        }

        /// <summary>The line for the last <paramref name="seconds"/> seconds; starts counting the next interval.</summary>
        public string TakeLine(double seconds)
        {
            string line = Format(_window) + Invariant($" ({seconds:0} s)");
            Array.Clear(_window, 0, _window.Length);
            return line;
        }

        /// <summary>The totals, for the end of a run.</summary>
        public string SummaryLine() =>
            TotalFrames == 0 ? "aim: no frame with the player" : Format(_total) + Invariant($" of the player's {TotalFrames} frames");

        private static string Format(long[] counts)
        {
            long all = counts[0] + counts[1] + counts[2] + counts[3];
            if (all == 0)
                return "aim: no player";
            string line = Invariant($"aim: tape {Percent(counts[Index(PointingSource.Tape)], all)}% hold {Percent(counts[Index(PointingSource.Hold)], all)}% arm {Percent(counts[Index(PointingSource.Arm)], all)}%");
            long none = counts[Index(PointingSource.None)];
            return none > 0 ? line + Invariant($" lost {Percent(none, all)}%") : line;
        }

        private static int Index(PointingSource source)
        {
            switch (source)
            {
                case PointingSource.Tape: return 1;
                case PointingSource.Hold: return 2;
                case PointingSource.Arm: return 3;
                default: return 0;
            }
        }

        private static long Percent(long part, long whole) => whole <= 0 ? 0 : (long)Math.Round(100.0 * part / whole);
    }
}
