using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Wand;
using Wand.Core.Pointing;

namespace PointingTool
{
    /// <summary>
    /// The wand pointing's offline tool (runs on the Mac and on the laptop):
    /// <code>
    /// fit &lt;samples.tsv&gt;... --out &lt;file&gt; [--predictions pred.tsv] [--predict test.tsv] [--screen-inches 65] [--kinect below|above] [--models a,b] [--no-loo]
    ///     [--person-bias] [--person pNN]   (a bias per person; the file keeps the shared + mean bias, or pNN's own)
    /// synth --out &lt;samples.tsv&gt; [--seed N] [--people N] [--habit eye|hand|mixed] [--kinect below|above] [--distances 1.5,2,2.5,3]
    ///       [--tape 0.85] [--noise 0.02] [--tilt 10] [--gap 0.15] [--bias 2.5] [--reflections 0.01] [--off-centre 0.5]
    /// eval &lt;calibration&gt; &lt;samples.tsv&gt;...          the calibration's errors and the live estimator's sources on samples
    /// check-correction &lt;calibration&gt; &lt;check.tsv&gt;   the C# correction against the ML tools' check file
    /// merge-correction &lt;calibration&gt; &lt;correction.txt&gt; --out &lt;file&gt;
    /// selftest
    /// </code>
    /// </summary>
    internal static class Program
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        private static int Main(string[] args)
        {
            if (args.Length == 0 || args[0] == "help" || args[0] == "--help" || args[0] == "-h")
            {
                Console.WriteLine(Usage);
                return args.Length == 0 ? 2 : 0;
            }
            try
            {
                string[] rest = args.Skip(1).ToArray();
                switch (args[0])
                {
                    case "fit": return Fit(rest);
                    case "synth": return Synth(rest);
                    case "eval": return Eval(rest);
                    case "check-correction": return CheckCorrection(rest);
                    case "merge-correction": return MergeCorrection(rest);
                    case "selftest": return SelfTest.Run();
                    default:
                        Console.Error.WriteLine("unknown command " + args[0]);
                        Console.Error.WriteLine(Usage);
                        return 2;
                }
            }
            catch (Exception e) when (e is FormatException || e is IOException || e is ArgumentException || e is UnauthorizedAccessException)
            {
                Console.Error.WriteLine("error: " + e.Message);
                return 1;
            }
        }

        private const string Usage =
@"PointingTool: the wand pointing's calibration fit and test data.
  fit <samples.tsv>... --out <file> [--predictions pred.tsv] [--predict test.tsv] [--screen-inches 65]
      [--kinect below|above] [--models hand-tape,eye-tape,...] [--no-loo] [--person-bias] [--person pNN]
  synth --out <samples.tsv> [--seed N] [--people N] [--habit eye|hand|mixed] [--kinect below|above]
      [--distances 1.5,2,2.5,3] [--tape 0.85] [--noise 0.02] [--tilt 10] [--gap 0.15] [--bias 2.5]
      [--reflections 0.01] [--off-centre 0.5] [--other-errors 1] [--clean]
  eval <calibration> <samples.tsv>...
  check-correction <calibration> <check.tsv>
  merge-correction <calibration> <correction.txt> --out <file>
  selftest";

        // ------------------------------------------------------------------ fit

        private static int Fit(string[] args)
        {
            var files = new List<string>();
            string output = null, predictions = null, predict = null;
            var options = new PointingFitOptions();
            bool inchesGiven = false;
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--out": output = Value(args, ref i); break;
                    case "--predictions": predictions = Value(args, ref i); break;
                    case "--predict": predict = Value(args, ref i); break;
                    case "--screen-inches": options.DiagonalInches = Float(Value(args, ref i), "--screen-inches"); inchesGiven = true; break;
                    case "--kinect": options.KinectBelowTv = Placement(Value(args, ref i)); break;
                    case "--no-loo": options.LeaveOneDotOut = false; break;
                    case "--person-bias": options.PersonBias = true; break;
                    case "--person": options.BiasPerson = Value(args, ref i); break;
                    case "--models":
                        options.Models = Value(args, ref i).Split(',').Select(s =>
                            AimModels.TryParse(s, out AimModelKind k) ? k : throw new ArgumentException("unknown model " + s)).ToArray();
                        break;
                    default:
                        if (args[i].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException("unknown option " + args[i]);
                        files.Add(args[i]);
                        break;
                }
            }
            if (files.Count == 0 || output == null)
                throw new ArgumentException("fit needs samples files and --out <file>");

            var samples = new List<PointingSample>();
            var metadata = new Dictionary<string, string>();
            foreach (string f in files)
            {
                samples.AddRange(PointingSamplesTsv.Read(f, out var meta));
                foreach (var kv in meta) if (!metadata.ContainsKey(kv.Key)) metadata[kv.Key] = kv.Value;
            }
            if (options.BiasPerson != null && !samples.Exists(x => x.Person == options.BiasPerson))
                throw new ArgumentException("--person " + options.BiasPerson + ": no such person in the samples ("
                    + string.Join(" ", samples.Select(x => x.Person).Distinct()) + ")");
            if (!inchesGiven && metadata.TryGetValue("screen_inches", out string inches)
                && float.TryParse(inches, NumberStyles.Float, Ci, out float d) && d > 10f)
                options.DiagonalInches = d;

            var watch = System.Diagnostics.Stopwatch.StartNew();
            PointingFitResult result = PointingFitter.Fit(samples, options);
            Console.Write(result.Summary());
            Console.WriteLine("fit took " + watch.Elapsed.TotalSeconds.ToString("F1", Ci) + " s");
            ReportTruth(result, metadata);
            if (result.Best == null)
            {
                Console.Error.WriteLine("no calibration written.");
                return 1;
            }
            result.Best.Save(output);
            Console.WriteLine("wrote " + output);

            if (predictions != null)
            {
                List<PointingSample> rows = samples;
                var rowMeta = metadata;
                if (predict != null)
                {
                    rows = PointingSamplesTsv.Read(predict, out var pm);
                    rowMeta = pm;
                }
                result.WritePredictions(predictions, rows, rowMeta);
                Console.WriteLine("wrote " + predictions + " (" + rows.Count + " rows)");
            }
            return 0;
        }

        /// <summary>For synthetic samples: how far the fitted screen is from the true one.</summary>
        private static void ReportTruth(PointingFitResult result, Dictionary<string, string> metadata)
        {
            if (result.Best == null || !metadata.TryGetValue("true_screen_center", out string c)
                || !metadata.TryGetValue("true_screen_right", out string r) || !metadata.TryGetValue("true_screen_up", out string u))
                return;
            var truth = new ScreenGeometry { Center = Vec(c), Right = Vec(r), Up = Vec(u) };
            ScreenGeometry s = result.Best.Screen;
            Console.WriteLine(string.Format(Ci, "truth: centre off by {0:F1} cm, normal off by {1:F2} deg, corners off by {2:F1} cm (mean); habits {3}",
                Vec3.Distance(s.Center, truth.Center) * 100, AimModels.AngleDegrees(s.Normal, truth.Normal), CornerError(s, truth) * 100,
                metadata.TryGetValue("habits", out string h) ? h : "?"));
            foreach (var m in result.Models)
                if (m.Ok && m.Calibration != null)
                    Console.WriteLine(string.Format(Ci, "  {0,-11} screen: corners off by {1:F1} cm, normal {2:F1} deg; {3}", AimModels.Name(m.Model),
                        CornerError(m.Calibration.Screen, truth) * 100, AimModels.AngleDegrees(m.Calibration.Screen.Normal, truth.Normal), Params(m.Calibration)));
        }

        private static string Params(PointingCalibration c)
        {
            AimModelParams p = c.Model == AimModelKind.Forearm ? c.Forearm : c.Params;
            return string.Format(Ci, "length offset {0:F3} m, bias {1:F1} {2:F1} deg, eye {3}, affine {4:F3} {5:F3} {6:F3} {7:F3} {8:F3} {9:F3}",
                p.LengthOffset, p.YawDegrees, p.PitchDegrees, p.EyeOffset, p.Affine[0], p.Affine[1], p.Affine[2], p.Affine[3], p.Affine[4], p.Affine[5]);
        }

        /// <summary>Mean distance of the four corners (m).</summary>
        internal static float CornerError(ScreenGeometry a, ScreenGeometry b)
        {
            float sum = 0f;
            for (int i = 0; i < 4; i++)
            {
                float u = i % 2, v = i / 2;
                sum += Vec3.Distance(a.PointAt(u, v), b.PointAt(u, v));
            }
            return sum / 4f;
        }

        // ------------------------------------------------------------------ synth

        private static int Synth(string[] args)
        {
            string output = null;
            var o = new PointingSynthOptions();
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--out": output = Value(args, ref i); break;
                    case "--seed": o.Seed = (int)Float(Value(args, ref i), "--seed"); break;
                    case "--people": o.People = (int)Float(Value(args, ref i), "--people"); break;
                    case "--habit":
                        string h = Value(args, ref i);
                        o.Habit = h == "eye" ? AimHabit.Eye : h == "hand" ? AimHabit.Hand : h == "mixed" ? AimHabit.Mixed
                            : throw new ArgumentException("--habit is eye, hand or mixed");
                        break;
                    case "--kinect": o.KinectBelowTv = Placement(Value(args, ref i)); break;
                    case "--distances": o.Distances = Value(args, ref i).Split(',').Select(s => Float(s, "--distances")).ToArray(); break;
                    case "--tape": o.TapeSeen = Float(Value(args, ref i), "--tape"); break;
                    case "--noise": o.JointNoise = Float(Value(args, ref i), "--noise"); break;
                    case "--tilt": o.MaxTiltDegrees = Float(Value(args, ref i), "--tilt"); break;
                    case "--gap": o.MaxGap = Float(Value(args, ref i), "--gap"); break;
                    case "--bias": o.PersonalBiasDegrees = Float(Value(args, ref i), "--bias"); break;
                    case "--reflections": o.ReflectionShare = Float(Value(args, ref i), "--reflections"); break;
                    case "--off-centre": o.MaxOffCentre = Float(Value(args, ref i), "--off-centre"); break;
                    case "--screen-inches": o.DiagonalInches = Float(Value(args, ref i), "--screen-inches"); break;
                    case "--other-errors": o.OtherErrors = Float(Value(args, ref i), "--other-errors"); break;
                    case "--clean": o.OtherErrors = 0f; o.JointNoise = 0f; o.PersonalBiasDegrees = 0f; o.ReflectionShare = 0f; o.TapeSeen = 1f; break;
                    default: throw new ArgumentException("unknown option " + args[i]);
                }
            }
            if (output == null) throw new ArgumentException("synth needs --out <samples.tsv>");
            PointingSynthResult r = PointingSynthetic.Generate(o);
            PointingSamplesTsv.Write(output, r.Samples, r.Metadata);
            Console.WriteLine(string.Format(Ci, "wrote {0}: {1} frames, {2} people ({3}), Kinect {4} the TV, true screen {5}",
                output, r.Samples.Count, o.People, string.Join(",", r.Habits), o.KinectBelowTv ? "below" : "above", r.TrueScreen));
            return 0;
        }

        // ------------------------------------------------------------------ eval

        private static int Eval(string[] args)
        {
            if (args.Length < 2) throw new ArgumentException("eval <calibration> <samples.tsv>...");
            PointingCalibration calibration = PointingCalibration.Load(args[0]);
            Console.WriteLine("calibration: " + calibration.Describe());
            var samples = new List<PointingSample>();
            foreach (string f in args.Skip(1)) samples.AddRange(PointingSamplesTsv.Read(f));
            EvalReport e = Evaluate(calibration, samples);
            Console.WriteLine(e.ToString());
            return 0;
        }

        internal sealed class EvalReport
        {
            public int Frames, Tape, Hold, Arm, None;
            public float ModelMedianCm, ForearmMedianCm, LiveMedianCm, LiveP90Cm, JitterCm, RawJitterCm;
            public override string ToString() => string.Format(Ci,
                "{0} frames: model {1:F1} cm, forearm {2:F1} cm (per-frame medians); live estimator {3:F1} cm median, {4:F1} cm 90th; " +
                "sources tape {5:P0} hold {6:P0} arm {7:P0} none {8:P0}; frame-to-frame motion while holding a dot {9:F2} cm (raw model {10:F2} cm)",
                Frames, ModelMedianCm, ForearmMedianCm, LiveMedianCm, LiveP90Cm,
                Share(Tape), Share(Hold), Share(Arm), Share(None), JitterCm, RawJitterCm);
            private double Share(int n) => Frames > 0 ? (double)n / Frames : 0;
        }

        /// <summary>Per-frame errors of the model and the forearm, and the live estimator run over the frames in time order.</summary>
        internal static EvalReport Evaluate(PointingCalibration calibration, List<PointingSample> samples)
        {
            var report = new EvalReport { Frames = samples.Count };
            var model = new List<float>();
            var arm = new List<float>();
            var live = new List<float>();
            float w = calibration.Screen.Width, h = calibration.Screen.Height;
            var estimator = new PointingEstimator(calibration);
            string lastPerson = null;
            var jitter = new List<float>();
            var rawJitter = new List<float>();
            PointingOutput previous = default;
            float prevRawU = float.NaN, prevRawV = float.NaN;
            int previousDot = -1;
            double previousTime = double.NaN;
            foreach (PointingSample s in samples.OrderBy(x => x.Person, StringComparer.Ordinal).ThenBy(x => x.Input.Time))
            {
                if (s.Person != lastPerson) { estimator.Reset(); lastPerson = s.Person; }
                bool sameHold = s.Dot == previousDot && s.Input.Time - previousTime < 0.05;
                if (calibration.TryAim(s.Input, out float u, out float v))
                {
                    model.Add(Cm(u - s.U, v - s.V, w, h));
                    if (sameHold && !float.IsNaN(prevRawU)) rawJitter.Add(Cm(u - prevRawU, v - prevRawV, w, h));
                    prevRawU = u;
                    prevRawV = v;
                }
                else
                {
                    prevRawU = prevRawV = float.NaN;
                }
                if (calibration.TryAimForearm(s.Input, out u, out v)) arm.Add(Cm(u - s.U, v - s.V, w, h));
                PointingOutput o = estimator.Update(s.Input);
                switch (o.Source)
                {
                    case PointingSource.Tape: report.Tape++; break;
                    case PointingSource.Hold: report.Hold++; break;
                    case PointingSource.Arm: report.Arm++; break;
                    default: report.None++; break;
                }
                if (o.Tracked) live.Add(Cm(o.U - s.U, o.V - s.V, w, h));
                if (sameHold && o.Tracked && previous.Tracked) jitter.Add(Cm(o.U - previous.U, o.V - previous.V, w, h));
                previous = o;
                previousDot = s.Dot;
                previousTime = s.Input.Time;
            }
            report.JitterCm = Percentile(jitter, 0.5);
            report.RawJitterCm = Percentile(rawJitter, 0.5);
            report.ModelMedianCm = Percentile(model, 0.5);
            report.ForearmMedianCm = Percentile(arm, 0.5);
            report.LiveMedianCm = Percentile(live, 0.5);
            report.LiveP90Cm = Percentile(live, 0.9);
            return report;
        }

        // ------------------------------------------------------------------ correction

        private static int CheckCorrection(string[] args)
        {
            if (args.Length != 2) throw new ArgumentException("check-correction <calibration> <check.tsv>");
            PointingCalibration calibration = PointingCalibration.Load(args[0]);
            if (calibration.Correction == null) throw new ArgumentException(args[0] + " has no correction= lines");
            List<PointingSample> samples = PointingSamplesTsv.Read(args[1]);
            List<Dictionary<string, string>> table = ReadTable(args[1]);
            if (table.Count != samples.Count) throw new FormatException(args[1] + ": row count mismatch");
            double maxFeature = 0, maxCorrected = 0, maxBase = 0;
            int baseCompared = 0;
            for (int i = 0; i < samples.Count; i++)
            {
                var row = table[i];
                float bu = Float(row["base_u"], "base_u"), bv = Float(row["base_v"], "base_v");
                AimInput input = samples[i].Input;
                for (int f = 0; f < PointingCorrection.KnownFeatures.Length; f++)
                {
                    if (!row.TryGetValue("f_" + PointingCorrection.KnownFeatures[f], out string cell)) continue;
                    double expected = double.Parse(cell, NumberStyles.Float, Ci);
                    maxFeature = Math.Max(maxFeature, Math.Abs(PointingCorrection.Feature(f, input, bu, bv) - expected));
                }
                float cu = bu, cv = bv;
                calibration.Correction.Apply(input, ref cu, ref cv);
                maxCorrected = Math.Max(maxCorrected, Math.Max(Math.Abs(cu - Float(row["corr_u"], "corr_u")), Math.Abs(cv - Float(row["corr_v"], "corr_v"))));
                if (AimModels.TryAim(calibration.Correction.Base,
                        calibration.Correction.Base == AimModelKind.Forearm ? calibration.Forearm : calibration.Params,
                        calibration.Screen, input, out float mu, out float mv))
                {
                    baseCompared++;
                    maxBase = Math.Max(maxBase, Math.Max(Math.Abs(mu - bu), Math.Abs(mv - bv)));
                }
            }
            bool ok = maxFeature < 1e-4 && maxCorrected < 1e-4;
            Console.WriteLine(string.Format(Ci, "{0} rows: features max diff {1:E2}, corrected (u, v) max diff {2:E2}; this calibration's base model vs base_u/v max diff {3:E2} over {4} rows -> {5}",
                samples.Count, maxFeature, maxCorrected, maxBase, baseCompared, ok ? "OK" : "MISMATCH"));
            return ok ? 0 : 1;
        }

        private static int MergeCorrection(string[] args)
        {
            string output = null;
            var files = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--out") output = Value(args, ref i);
                else files.Add(args[i]);
            }
            if (files.Count != 2 || output == null) throw new ArgumentException("merge-correction <calibration> <correction.txt> --out <file>");
            var text = new StringBuilder();
            foreach (string line in File.ReadAllLines(files[0]))
                if (!line.TrimStart().StartsWith("correction=", StringComparison.Ordinal)) text.AppendLine(line);
            foreach (string line in File.ReadAllLines(files[1]))
                if (line.TrimStart().StartsWith("correction=", StringComparison.Ordinal)) text.AppendLine(line.Trim());
            PointingCalibration merged = PointingCalibration.Read(new StringReader(text.ToString()), files[0] + " + " + files[1]);
            merged.Save(output);
            Console.WriteLine("wrote " + output + ": " + merged.Describe());
            return 0;
        }

        // ------------------------------------------------------------------ helpers

        internal static List<Dictionary<string, string>> ReadTable(string path)
        {
            var rows = new List<Dictionary<string, string>>();
            string[] header = null;
            foreach (string line in File.ReadLines(path))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] cells = line.Split('\t');
                if (header == null) { header = cells; continue; }
                var row = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int i = 0; i < header.Length && i < cells.Length; i++) row[header[i].Trim()] = cells[i].Trim();
                rows.Add(row);
            }
            return rows;
        }

        internal static float Cm(float du, float dv, float w, float h) => (float)Math.Sqrt(du * w * du * w + dv * h * dv * h) * 100f;

        internal static float Percentile(List<float> values, double q)
        {
            if (values.Count == 0) return 0f;
            var s = values.ToArray();
            Array.Sort(s);
            double pos = q * (s.Length - 1);
            int lo = (int)Math.Floor(pos), hi = Math.Min(lo + 1, s.Length - 1);
            return (float)(s[lo] + (s[hi] - s[lo]) * (pos - lo));
        }

        private static bool Placement(string s) =>
            s == "below" ? true : s == "above" ? false : throw new ArgumentException("--kinect is below or above");

        private static string Value(string[] args, ref int i)
        {
            if (i + 1 >= args.Length) throw new ArgumentException(args[i] + " needs a value");
            return args[++i];
        }

        private static float Float(string s, string what)
        {
            if (!float.TryParse(s, NumberStyles.Float, Ci, out float f) || float.IsNaN(f))
                throw new ArgumentException(what + ": \"" + s + "\" is not a number");
            return f;
        }

        private static Vec3 Vec(string s)
        {
            float[] f = s.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => float.Parse(x, NumberStyles.Float, Ci)).ToArray();
            return new Vec3(f[0], f[1], f[2]);
        }

        private static string V(Vec3 v) => v.X.ToString("F4", Ci) + " " + v.Y.ToString("F4", Ci) + " " + v.Z.ToString("F4", Ci);

        private static string N(float x) => float.IsNaN(x) || float.IsInfinity(x) ? "NaN" : x.ToString("F6", Ci);
    }
}
