using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Wand.Gestures;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// segments REC_FILES... --out FILE : writes every movement the Segmenter finds in the recordings, with
    /// its wand frames and what the bridge did with it, as JSON lines (one movement per line, see
    /// <see cref="StrokeExport"/>). For building labeled datasets (kinect/ml); nothing is classified differently.
    /// With --ir-tip the wand poses use the tips recorded with the frames.
    /// </summary>
    internal static class SegmentsCommand
    {
        public static int Run(CommandLine cmd)
        {
            if (!cmd.HasValue("out"))
                throw new UsageException("segments needs --out FILE (the JSON lines file to write)");
            string output = cmd.GetString("out", null);
            CommandLine.CheckPath(output);
            List<string> files = OfflineRecording.ExpandWildcards(cmd.Args);
            foreach (string file in files)
                CommandLine.CheckPath(file);

            GestureTemplates templates = LiveCommands.LoadTemplates(cmd) ?? GestureTemplates.CreateDefault();
            IStrokeClassifier classifier = ClassifierOption.Load(cmd, templates);
            List<string> known = OfflineRecording.BuiltInGestures.Concat(templates.Gestures).Distinct().ToList();
            bool irTip = cmd.Has("ir-tip");

            // Everything is read before the output is written, so a bad file leaves no half-written output.
            // With --ir-tip a recording without tip records is such a bad file.
            var lines = new StringBuilder();
            foreach (string file in files)
            {
                OfflineRecording recording = OfflineRecording.Load(file, irTip);
                bool leftHanded = cmd.Has("left-handed") || recording.LeftHanded;
                string label = recording.GestureLabel(known);
                List<ExportedStroke> strokes = StrokeExport.Run(recording, templates, leftHanded, classifier, cmd.Has("swipe-from-rest"), irTip);
                double t0 = recording.Frames.Count > 0 ? recording.Frames[0].Time : 0;
                foreach (ExportedStroke stroke in strokes)
                    lines.Append(StrokeExport.ToJsonLine(recording.FileName, label, stroke, t0)).Append('\n');

                Console.WriteLine(Invariant($"{recording.FileName}: {strokes.Count} movement(s): ")
                                  + Invariant($"{strokes.Count(s => s.Announced)} announced, {strokes.Count(s => s.Quiet == "rest_pose")} from the rest pose, ")
                                  + Invariant($"{strokes.Count(s => s.Quiet == "follow_through")} follow-through, {strokes.Count(s => s.Quiet == "return")} return(s); ")
                                  + Invariant($"{strokes.Count(s => s.Bridge == "spell")} spell(s) ({strokes.Count(s => s.Bridge == "spell" && s.Joined > 1)} joined), ")
                                  + Invariant($"{strokes.Count(s => s.Bridge == "cast_fail")} cast_fail(s)"));
            }

            string folder = Path.GetDirectoryName(Path.GetFullPath(output));
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);
            File.WriteAllText(output, lines.ToString(), new UTF8Encoding(false));
            Console.WriteLine("Wrote " + output + ".");
            return 0;
        }
    }
}
