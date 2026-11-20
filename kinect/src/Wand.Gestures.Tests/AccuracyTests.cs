using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Wand.Gestures.Synthetic;
using Xunit.Abstractions;

namespace Wand.Gestures.Tests
{
    /// <summary>
    /// End-to-end accuracy on randomized synthetic gestures (pose stream in, events out). A trial is
    /// correct only if it produced exactly one CastStarted followed by Recognized with the right gesture.
    /// </summary>
    public class AccuracyTests
    {
        private const int TrialsPerGesture = 250;
        private readonly ITestOutputHelper _output;

        public AccuracyTests(ITestOutputHelper output) { _output = output; }

        [Fact]
        public void RandomizedTrials_AtLeast95PercentCorrectPerGesture()
        {
            string[] columns = TestUtil.AllGestures.Concat(new[] { "unrecognized", "other fail", "none", "multi", "open" }).ToArray();
            var classifier = new GestureClassifier(GestureTemplates.CreateDefault(), new RecognizerOptions()); // shared: building its cache takes a moment
            var matrix = TestUtil.AllGestures.ToDictionary(g => g, g => columns.ToDictionary(c => c, c => 0));
            var correctConfidence = TestUtil.AllGestures.ToDictionary(g => g, g => new List<float>());
            var correctMargin = TestUtil.AllGestures.ToDictionary(g => g, g => new List<float>());
            var misses = new List<string>();
            var pairingErrors = new List<string>();

            for (int gi = 0; gi < TestUtil.AllGestures.Length; gi++)
            {
                string gesture = TestUtil.AllGestures[gi];
                for (int trial = 0; trial < TrialsPerGesture; trial++)
                {
                    int seed = 10000 * (gi + 1) + trial;
                    List<WandPose> poses = TestUtil.Trial(gesture, seed, out GestureShape shape);
                    var recognizer = new TemplateGestureRecognizer(classifier);
                    List<GestureEvent> events = TestUtil.Run(recognizer, poses);
                    string pairingError = TestUtil.CheckPairing(events);
                    if (pairingError != null)
                        pairingErrors.Add($"{gesture} seed {seed}: {pairingError}: {string.Join(", ", events.Select(e => e.Kind + "@" + TestUtil.F(e.Time)))}");

                    string outcome = TestUtil.Outcome(events);
                    string column = columns.Contains(outcome) ? outcome
                        : outcome == "fail:unrecognized" ? "unrecognized"
                        : outcome.StartsWith("fail:") ? "other fail" : outcome;
                    matrix[gesture][column]++;

                    if (outcome == gesture)
                    {
                        correctConfidence[gesture].Add(recognizer.LastClassification.Confidence);
                        correctMargin[gesture].Add(recognizer.LastClassification.Margin);
                    }
                    else
                    {
                        misses.Add($"{gesture} seed {seed}: {outcome} [{recognizer.LastClassification}] {Describe(shape)}");
                    }
                }
            }

            _output.WriteLine(FormatMatrix(matrix, columns));
            foreach (string gesture in TestUtil.AllGestures)
            {
                List<float> c = correctConfidence[gesture].OrderBy(v => v).ToList();
                List<float> m = correctMargin[gesture].OrderBy(v => v).ToList();
                if (c.Count > 0)
                {
                    _output.WriteLine($"{gesture,-9} correct: confidence min {TestUtil.F(c[0])} p5 {TestUtil.F(c[c.Count / 20])} median {TestUtil.F(c[c.Count / 2])}; " +
                                      $"margin min {TestUtil.F(m[0])} p5 {TestUtil.F(m[m.Count / 20])} median {TestUtil.F(m[m.Count / 2])}");
                }
            }
            foreach (string miss in misses.Take(60))
                _output.WriteLine(miss);
            foreach (string error in pairingErrors.Take(20))
                _output.WriteLine("PAIRING: " + error);
            Assert.Empty(pairingErrors);

            foreach (string gesture in TestUtil.AllGestures)
            {
                double accuracy = (double)matrix[gesture][gesture] / TrialsPerGesture;
                Assert.True(accuracy >= 0.95, $"{gesture}: {accuracy:P1} correct (need 95%)");
            }
        }

        internal static string Describe(GestureShape s) =>
            $"scale {TestUtil.F(s.Scale)} dur {TestUtil.F(s.Duration)} rot {s.RotationDegrees:F0} axis {s.RotationAxis} " +
            $"mirror {s.Mirrored} start {s.StartAngleDegrees:F0} turns {TestUtil.F(s.Turns)} aspect {TestUtil.F(s.Aspect)} " +
            $"strokes {s.Strokes} bow {TestUtil.F(s.Bow)} wobble {TestUtil.F(s.Wobble)} return {TestUtil.F(s.ReturnFraction)}";

        internal static string FormatMatrix(Dictionary<string, Dictionary<string, int>> matrix, string[] columns)
        {
            var sb = new StringBuilder();
            sb.Append("true \\ got ".PadRight(12));
            foreach (string c in columns)
                sb.Append(c.PadLeft(13));
            sb.Append("   correct").AppendLine();
            foreach (var row in matrix)
            {
                sb.Append(row.Key.PadRight(12));
                foreach (string c in columns)
                    sb.Append(row.Value[c].ToString().PadLeft(13));
                int total = row.Value.Values.Sum();
                double correct = row.Value.TryGetValue(row.Key, out int n) ? (double)n / Math.Max(1, total) : 0;
                sb.Append((correct * 100).ToString("F1", System.Globalization.CultureInfo.InvariantCulture).PadLeft(9)).Append('%').AppendLine();
            }
            return sb.ToString();
        }
    }
}
