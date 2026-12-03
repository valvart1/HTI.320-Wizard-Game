using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Wand;
using Wand.Gestures;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// eval REC_FILES... : runs each recording offline through the same pipeline as run/replay (with a
    /// simulated clock, so it takes a moment instead of the recording's length) and prints every event
    /// the game would have received, with the classifier's scores. For tuning templates and thresholds.
    /// A file that cannot be read is reported and counted as a mismatch; the other files are still evaluated.
    /// </summary>
    internal static class EvalCommand
    {
        /// <summary>Exit code when some recording did not give exactly its labeled spell.</summary>
        public const int MismatchExitCode = 3;

        public static int Run(CommandLine cmd)
        {
            GestureTemplates templates = LiveCommands.LoadTemplates(cmd) ?? GestureTemplates.CreateDefault();
            IStrokeClassifier classifier = ClassifierOption.Load(cmd, templates);
            List<string> known = OfflineRecording.BuiltInGestures.Concat(templates.Gestures).Distinct().ToList();
            if (ClassifierOption.Kind(cmd) == ClassifierOption.Ml)
            {
                Console.WriteLine("Classifier: " + ClassifierOption.Describe(classifier, cmd));
            }
            else
            {
                Console.WriteLine(LiveCommands.TemplatesPath(cmd) != null
                    ? Invariant($"Templates: {templates.Count} from {LiveCommands.TemplatesPath(cmd)} ({string.Join(", ", templates.Gestures)})")
                    : Invariant($"Templates: {templates.Count} built-in ({string.Join(", ", templates.Gestures)})"));
                if (classifier != null)
                    Console.WriteLine("With the " + ClassifierOption.Describe(classifier, cmd) + ": a spell is dropped when it says 'none'");
            }
            if (cmd.Has("swipe-from-rest"))
                Console.WriteLine("Swipe up from the rest pose: on (--swipe-from-rest)");
            bool irTip = cmd.Has("ir-tip");
            if (irTip)
                Console.WriteLine("Infrared tip: the wand direction comes from the tips recorded with the frames (--ir-tip)");

            var summary = new List<string>();
            int checkCount = 0;
            foreach (string file in OfflineRecording.ExpandWildcards(cmd.Args))
            {
                // An unreadable file is reported and counted as a mismatch, and eval goes on with the next one.
                // With --ir-tip, so is a recording without tip records.
                OfflineRecording recording;
                try
                {
                    recording = OfflineRecording.Load(file, irTip);
                }
                catch (InvalidDataException ex)
                {
                    Console.WriteLine();
                    Console.Out.Flush();
                    Console.Error.WriteLine("error: " + ex.Message);
                    string reason = (ex.InnerException ?? ex).Message; // Load's message starts with the path
                    summary.Add(Invariant($"{file,-28} CHECK (unreadable: {reason})"));
                    checkCount++;
                    continue;
                }

                string label = recording.GestureLabel(known);
                bool leftHanded = cmd.Has("left-handed") || recording.LeftHanded;
                Console.WriteLine();
                Console.WriteLine(Invariant($"== {recording.FileName}: label '{label}', {recording.Frames.Count} frames, {recording.Duration:F1} s")
                                  + (leftHanded ? ", left hand" : "") + (recording.TruncatedLastLine ? ", last line cut off" : "")
                                  + (irTip && IrTipSettings.WasRecordOnly(recording.Metadata) ? ", tips recorded with --ir-record (they steer the wand here)" : ""));

                var pipeline = new BridgePipeline(
                    new PipelineSettings
                    {
                        LeftHanded = leftHanded, Templates = templates, StrokeClassifier = classifier, Replay = true,
                        SwipeFromRest = cmd.Has("swipe-from-rest"), IrTips = recording.IrTipProvider(),
                    }, null);
                var spells = new List<string>();
                var fails = new List<string>();
                int casts = 0;
                pipeline.GestureEventSent += e =>
                {
                    string details = "";
                    if (e.Kind == GestureEventKind.CastStarted)
                        casts++;
                    else if (e.Kind == GestureEventKind.Recognized)
                        spells.Add(e.Gesture);
                    else
                        fails.Add(e.Reason);

                    // Recognized and unrecognized results come from the classifier: show how close it was.
                    bool classified = e.Kind == GestureEventKind.Recognized || e.Reason == "unrecognized" || e.Reason == "too_short";
                    if (classified && pipeline.Recognizer.LastClassification != null)
                        details = "   [" + Scores(pipeline.Recognizer.LastClassification) + "]";
                    Console.WriteLine(Invariant($"  {e.Time,8:F3}  {BridgeLoop.EventText(e)}{details}"));
                };
                pipeline.PlayerChanged += (now, present, id) =>
                    Console.WriteLine(Invariant($"  {now,8:F3}  player {id} {(present ? "appeared" : "left")}"));
                pipeline.SensorChanged += (now, up) =>
                {
                    if (!up)
                        Console.WriteLine(Invariant($"  {now,8:F3}  sensor stalled or unavailable"));
                };

                recording.RunThrough(pipeline);
                if (pipeline.IrTipLog != null)
                    Console.WriteLine("  " + pipeline.IrTipLog.SummaryLine(pipeline.IrTips.WandLength, null));

                // A recording of one known gesture should give that spell for every cast and nothing else,
                // and as many of them as the recording says it contains ("# repeat=", written by synth).
                string verdict;
                int expected = recording.Metadata.TryGetValue("repeat", out string r)
                               && int.TryParse(r, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n) ? n : -1;
                if (!templates.Gestures.Contains(label))
                {
                    verdict = "no verdict ('" + label + "' is not a gesture in the templates)";
                }
                else
                {
                    bool ok = casts > 0 && spells.Count == casts && spells.All(s => s == label)
                              && (expected < 0 || spells.Count == expected);
                    string expectation = expected < 0 ? "only '" + label + "'" : Invariant($"{expected}x '{label}' and nothing else");
                    verdict = ok ? "OK" : "CHECK (expected " + expectation + ")";
                    if (!ok) checkCount++;
                }
                string result = Invariant($"{casts} cast(s), spells: {Group(spells)}, fails: {Group(fails)} -> {verdict}");
                Console.WriteLine("  " + result);
                summary.Add(Invariant($"{recording.FileName,-28} {result}"));
            }

            Console.WriteLine();
            Console.WriteLine("Summary:");
            foreach (string line in summary)
                Console.WriteLine("  " + line);
            return checkCount == 0 ? 0 : MismatchExitCode;
        }

        private static string Scores(Classification c)
        {
            if (c.Scores == null || c.Scores.Count == 0)
                return "no templates matched";
            return string.Join(", ", c.Scores.OrderByDescending(p => p.Value).Select(p => Invariant($"{p.Key} {p.Value:F2}")))
                   + Invariant($"; margin {c.Margin:F2}");
        }

        private static string Group(List<string> names) =>
            names.Count == 0 ? "none" : string.Join(", ", names.GroupBy(n => n).Select(g => g.Count() + "x " + g.Key));
    }
}
