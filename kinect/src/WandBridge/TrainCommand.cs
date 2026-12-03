using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Wand.Gestures;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// train OUT_TEMPLATES REC_FILES... : builds gesture templates from labeled recordings.
    /// Each recording is replayed offline through the player tracking and wand estimator (exactly as
    /// live) and cut into movements by the gesture Segmenter. The movements that are the recording's
    /// gesture become templates (<see cref="GestureTemplates.SelectTrainingSegments"/>: for a built-in
    /// gesture, arm raises and return strokes are left out; for a new gesture every complete movement
    /// counts). The built-in templates are kept unless --no-defaults is given.
    /// </summary>
    internal static class TrainCommand
    {
        public static int Run(CommandLine cmd)
        {
            string output = cmd.Args[0];
            CommandLine.CheckPath(output);
            List<string> files = OfflineRecording.ExpandWildcards(cmd.Args.Skip(1));
            foreach (string file in files)
                CommandLine.CheckPath(file);
            if (files.Any(f => string.Equals(Path.GetFullPath(f), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase)))
                throw new UsageException("the output file " + output + " is also listed as a recording (the output comes first)");

            GestureTemplates templates = cmd.Has("no-defaults") ? new GestureTemplates() : GestureTemplates.CreateDefault();
            List<string> known = OfflineRecording.BuiltInGestures.Concat(templates.Gestures).Distinct().ToList();
            Console.WriteLine(cmd.Has("no-defaults")
                ? "Starting from no templates (--no-defaults)."
                : Invariant($"Starting from the {templates.Count} built-in templates."));

            // Load and check everything first, so a bad file does not leave a half-written output: the
            // first unreadable recording stops train with an error and nothing is written.
            var added = new Dictionary<string, int>();
            var fileCounts = new Dictionary<string, int>();
            foreach (string file in files)
            {
                OfflineRecording recording = OfflineRecording.Load(file);
                string gesture = recording.GestureLabel(known);
                if (gesture.Length == 0 || gesture.Any(char.IsWhiteSpace))
                    throw new InvalidDataException(file + ": label '" + gesture + "' is not one word; fix the '# label=' line");

                bool leftHanded = cmd.Has("left-handed") || recording.LeftHanded;
                List<GestureSegment> segments = GestureTemplates.SelectTrainingSegments(
                    gesture, recording.WandPoses(leftHanded), null, out List<GestureSegment> skipped);
                foreach (GestureSegment segment in segments)
                    templates.AddSegment(gesture, segment);

                string durations = string.Join(" ", segments.Select(s => Invariant($"{s.Duration:F2}s")));
                Console.WriteLine(Invariant($"{recording.FileName}: '{gesture}', {recording.Frames.Count} frames ({recording.Duration:F1} s)")
                                  + (leftHanded ? ", left hand" : "")
                                  + Invariant($" -> {segments.Count} template(s)") + (segments.Count > 0 ? " [" + durations + "]" : ""));
                if (skipped.Count > 0)
                {
                    // Times from the start of the recording, as eval prints them.
                    double t0 = recording.Frames[0].Time;
                    Console.WriteLine(Invariant($"  left out {skipped.Count} other movement(s) (arm raised before / lowered after the gesture?), at ")
                                      + string.Join(" ", skipped.Select(s => Invariant($"{s.StartTime - t0:F1}-{s.EndTime - t0:F1}s"))));
                }
                if (segments.Count == 0 && skipped.Count == 0)
                    Console.WriteLine("  warning: no complete movement found. Hold the wand still before and after each gesture, and move fast enough (over 0.7 m/s).");
                else if (segments.Count == 0)
                    Console.WriteLine("  warning: no movement looked enough like '" + gesture + "'. Is the label right? Check the file with eval.");
                if (recording.TruncatedLastLine)
                    Console.WriteLine("  note: the last line was cut off and skipped.");

                added[gesture] = (added.TryGetValue(gesture, out int a) ? a : 0) + segments.Count;
                fileCounts[gesture] = (fileCounts.TryGetValue(gesture, out int f) ? f : 0) + 1;
            }

            int total = added.Values.Sum();
            if (total == 0)
            {
                Console.Error.WriteLine("error: no gestures found in the recordings, nothing written.");
                return 1;
            }

            string folder = Path.GetDirectoryName(Path.GetFullPath(output));
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);
            templates.SaveToFile(output);

            Console.WriteLine();
            Console.WriteLine("gesture      files  new  total");
            foreach (string gesture in templates.Gestures)
            {
                int fileCount = fileCounts.TryGetValue(gesture, out int fc) ? fc : 0;
                int newCount = added.TryGetValue(gesture, out int nc) ? nc : 0;
                int allCount = templates.All.Count(t => t.Gesture == gesture);
                Console.WriteLine(Invariant($"{gesture,-12} {fileCount,5} {newCount,4} {allCount,6}"));
            }
            Console.WriteLine(Invariant($"Saved {templates.Count} templates ({total} new) to {output}."));
            Console.WriteLine("Use them with: WandBridge run --templates " + output + "   (check first: WandBridge eval <recordings> --templates " + output + ")");
            return 0;
        }
    }
}
