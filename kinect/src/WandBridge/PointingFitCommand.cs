using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Wand.Core.Pointing;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// pointing-fit SAMPLES_TSV... --out FILE [--predictions PRED_TSV] [--screen-inches N]: fits the pointing again from
    /// samples files that calibrate-pointing saved (any number of people and sessions together) and saves the calibration
    /// (an existing file kept as .bak). The same fit as after each calibration round (Wand.Core.Pointing.PointingFitter).
    /// </summary>
    internal static class PointingFitCommand
    {
        public static int Run(CommandLine cmd)
        {
            var console = new ConsoleOutput();
            string outPath = cmd.GetString("out", null);
            if (outPath == null)
                throw new UsageException("pointing-fit needs --out FILE (where to save the calibration, e.g. " + PointingAim.DefaultCalibrationFile + ")");
            CommandLine.CheckPath(outPath);
            string predictions = cmd.GetString("predictions", null);
            if (predictions != null)
                CommandLine.CheckPath(predictions);
            float inches = cmd.GetScreenInches();
            List<string> paths = OfflineRecording.ExpandWildcards(cmd.Args);

            var samples = new List<PointingSample>();
            var metadata = new Dictionary<string, string>(); // the first file's value of each key
            foreach (string path in paths)
            {
                List<PointingSample> read;
                try
                {
                    read = PointingSamplesTsv.Read(path, out Dictionary<string, string> meta);
                    foreach (KeyValuePair<string, string> kv in meta)
                    {
                        if (!metadata.ContainsKey(kv.Key))
                            metadata[kv.Key] = kv.Value;
                    }
                }
                catch (Exception ex) when (OfflineRecording.IsFileProblem(ex) || ex is FormatException)
                {
                    throw new InvalidDataException(path + ": " + ex.Message, ex);
                }
                console.Line(Invariant($"{path}: {read.Count} samples") + Describe(read));
                samples.AddRange(read);
            }
            if (samples.Count == 0)
                throw new InvalidDataException("the samples files have no samples");
            // Without --screen-inches: the TV the samples were recorded with ("# screen_inches=" of the first file that says).
            if (!cmd.HasValue("screen-inches") && metadata.TryGetValue("screen_inches", out string recorded)
                && float.TryParse(recorded.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float d) && d >= 20f && d <= 200f)
            {
                inches = d;
            }
            console.Line(Invariant($"Fitting {samples.Count} samples from {paths.Count} file(s)") + Describe(samples) + Invariant($", a {inches:0.#} inch TV..."));

            PointingFitResult result = PointingFitter.Fit(samples, new PointingFitOptions { DiagonalInches = inches });
            if (result == null)
                throw new InvalidOperationException("the fit gave no result");
            foreach (string line in (result.Summary() ?? "").Replace("\r", "").Split('\n'))
            {
                if (line.Trim().Length > 0)
                    console.Line(line.TrimEnd());
            }
            if (result.Best == null)
            {
                console.Error("No calibration: not enough dots with the player (and the tape) seen; nothing was written.");
                return 1;
            }
            PointingAim.SaveWithBackup(result.Best, outPath, keepBackup: true);
            console.Line("Saved the calibration to " + outPath + ": " + result.Best.Describe());

            if (predictions != null)
            {
                WritePredictions(predictions, samples, metadata, result);
                console.Line(Invariant($"Wrote every model's prediction for the {samples.Count} samples to {predictions}."));
            }
            return 0;
        }

        /// <summary>", 3 people (p01, p02, p03), 2 rounds, 13 dots" for the console.</summary>
        private static string Describe(List<PointingSample> samples)
        {
            if (samples.Count == 0)
                return "";
            List<string> people = samples.Select(s => s.Person ?? "?").Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();
            int rounds = samples.Select(s => (s.Person, s.Round)).Distinct().Count();
            int dots = samples.Select(s => s.Dot).Distinct().Count();
            string who = people.Count <= 6 ? " (" + string.Join(", ", people) + ")" : "";
            return Invariant($", {people.Count} {(people.Count == 1 ? "person" : "people")}{who}, {rounds} round(s), {dots} dots");
        }

        /// <summary>
        /// --predictions: the samples' metadata and columns, plus for every model tried pred_MODEL_u / pred_MODEL_v (that
        /// model's own fit, no live filter, NaN where it cannot aim) and best_model, for kinect/ml/pointing. Written by
        /// Wand.Core (PointingFitResult.WritePredictions), so it is the same file PointingTool fit --predictions writes.
        /// </summary>
        internal static void WritePredictions(string path, IReadOnlyList<PointingSample> rows, IDictionary<string, string> metadata, PointingFitResult result)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);
            result.WritePredictions(path, rows, metadata);
        }
    }
}
