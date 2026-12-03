using System;
using System.Collections.Generic;
using System.Linq;
using Xunit.Abstractions;

namespace Wand.Gestures.Tests
{
    /// <summary>
    /// Manual tool for re-tuning RecognizerOptions (e.g. after training templates from real recordings):
    /// remove the Skip, add option variants to the list and run
    ///   dotnet test Wand.Gestures.Tests --filter FullyQualifiedName~TuningReport --logger "console;verbosity=detailed"
    /// For each gesture it prints the outcomes and the match distances of correct trials; for each
    /// non-gesture the outcomes and how close its best guess came. A good setting keeps the
    /// non-gesture distances well above the gestures' p95 distances.
    /// </summary>
    public class TuningReport
    {
        private readonly ITestOutputHelper _output;

        public TuningReport(ITestOutputHelper output) { _output = output; }

        [Fact(Skip = "manual tuning report")]
        public void Report()
        {
            var configs = new List<(string name, Action<RecognizerOptions> change)>
            {
                ("defaults", o => { }),
                ("no direction term", o => o.DirectionWeight = 0f),
                ("no warping", o => o.WarpBand = 0),
                ("no tilt tolerance", o => o.TiltToleranceDegrees = 0),
            };
            const int trials = 150;
            foreach (var config in configs)
            {
                var options = new RecognizerOptions();
                config.change(options);
                var classifier = new GestureClassifier(GestureTemplates.CreateDefault(), options);
                _output.WriteLine("== " + config.name);

                foreach (string gesture in TestUtil.AllGestures)
                {
                    var outcomes = new Dictionary<string, int>();
                    var distances = new List<float>();
                    for (int i = 0; i < trials; i++)
                    {
                        var recognizer = new TemplateGestureRecognizer(classifier);
                        string outcome = TestUtil.Outcome(TestUtil.Run(recognizer, TestUtil.Trial(gesture, 777000 + i * 7 + gesture.Length, out _)));
                        Count(outcomes, outcome);
                        if (recognizer.LastClassification != null && recognizer.LastClassification.Gesture == gesture)
                            distances.Add(recognizer.LastClassification.Distance);
                    }
                    distances.Sort();
                    _output.WriteLine($"  {gesture,-12} {Format(outcomes)}; distance p50 {Q(distances, 0.5)} p95 {Q(distances, 0.95)} max {Q(distances, 1)}");
                }

                var strokes = new List<string>();
                foreach (double angle in new[] { 20.0, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70 })
                {
                    var outcomes = new Dictionary<string, int>();
                    for (int i = 0; i < 50; i++)
                        Count(outcomes, TestUtil.Outcome(TestUtil.Run(new TemplateGestureRecognizer(classifier), NonGestures.TiltedStroke(angle, 7000 + i))));
                    strokes.Add($"{angle}: {Format(outcomes)}");
                }
                _output.WriteLine("  strokes between +z (0) and +y (90): " + string.Join(" | ", strokes));

                foreach (string kind in NonGestures.All)
                {
                    var outcomes = new Dictionary<string, int>();
                    var distances = new Dictionary<string, List<float>>();
                    for (int i = 0; i < trials; i++)
                    {
                        var recognizer = new TemplateGestureRecognizer(classifier);
                        Count(outcomes, TestUtil.Outcome(TestUtil.Run(recognizer, NonGestures.Make(kind, 555000 + i))));
                        Classification c = recognizer.LastClassification;
                        if (c != null && c.Gesture.Length > 0)
                        {
                            if (!distances.ContainsKey(c.Gesture)) distances[c.Gesture] = new List<float>();
                            distances[c.Gesture].Add(c.Distance);
                        }
                    }
                    foreach (List<float> list in distances.Values) list.Sort();
                    _output.WriteLine($"  {kind,-12} {Format(outcomes)}; best guess distance: " +
                                      string.Join(" ", distances.Select(p => $"{p.Key}(n{p.Value.Count} min {Q(p.Value, 0)} p5 {Q(p.Value, 0.05)})")));
                }
            }
        }

        private static void Count(Dictionary<string, int> counts, string key) =>
            counts[key] = counts.TryGetValue(key, out int n) ? n + 1 : 1;

        private static string Format(Dictionary<string, int> counts) =>
            string.Join(" ", counts.OrderByDescending(p => p.Value).Select(p => p.Key + "=" + p.Value));

        private static string Q(List<float> sorted, double q) =>
            sorted.Count == 0 ? "-" : TestUtil.F(sorted[Math.Min(sorted.Count - 1, (int)(q * sorted.Count))]);
    }
}
