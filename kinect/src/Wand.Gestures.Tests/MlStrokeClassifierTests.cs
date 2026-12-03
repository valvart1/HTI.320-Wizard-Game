using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Wand.Gestures.Ml;
using Wand.Gestures.Synthetic;
using Xunit.Abstractions;

namespace Wand.Gestures.Tests
{
    /// <summary>
    /// The trained stroke classifier (Wand.Gestures.Ml): the C# inference must give the same numbers as the
    /// Python code that trained the model (kinect/ml/model), and the recognizer must use it when it is set.
    /// </summary>
    public class MlStrokeClassifierTests
    {
        private readonly ITestOutputHelper _output;

        public MlStrokeClassifierTests(ITestOutputHelper output) => _output = output;

        /// <summary>The model shipped with the bridge (src/WandBridge/models/gesture-mlp.txt, copied next to the tests).</summary>
        private static MlStrokeClassifier ShippedModel() =>
            MlStrokeClassifier.LoadFromFile(Path.Combine(AppContext.BaseDirectory, "shipped-gesture-mlp.txt"));

        /// <summary>
        /// One line of TestData/gesture-mlp-check.jsonl, written by kinect/ml/model/train_final.py together with
        /// the model: a dataset stroke as the classifier gets it, and what Python computed for it.
        /// </summary>
        private sealed class CheckStroke
        {
            public string Id;
            public GestureSegment Segment;
            public double[] Features;
            public double[] Probabilities;
            public string Gesture;
            public bool Accepted;
        }

        private static List<CheckStroke> CheckStrokes()
        {
            var result = new List<CheckStroke>();
            foreach (string line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "TestData", "gesture-mlp-check.jsonl")))
            {
                if (line.Trim().Length == 0)
                    continue;
                using (JsonDocument doc = JsonDocument.Parse(line))
                {
                    JsonElement e = doc.RootElement;
                    // The points are float32 values (what Vec3 holds), written so that they read back exactly.
                    var points = e.GetProperty("points").EnumerateArray()
                        .Select(p => p.EnumerateArray().Select(v => v.GetSingle()).ToArray())
                        .Select(v => new Vec3(v[0], v[1], v[2])).ToList();
                    var times = e.GetProperty("times").EnumerateArray().Select(v => v.GetDouble()).ToList();
                    result.Add(new CheckStroke
                    {
                        Id = e.GetProperty("id").GetString(),
                        Segment = new GestureSegment(points, times),
                        Features = e.GetProperty("features").EnumerateArray().Select(v => v.GetDouble()).ToArray(),
                        Probabilities = e.GetProperty("probabilities").EnumerateArray().Select(v => v.GetDouble()).ToArray(),
                        Gesture = e.GetProperty("gesture").GetString(),
                        Accepted = e.GetProperty("accepted").GetBoolean(),
                    });
                }
            }
            return result;
        }

        [Fact]
        public void ShippedModel_GivesThePythonProbabilitiesOnEveryDatasetStroke()
        {
            MlStrokeClassifier classifier = ShippedModel();
            List<CheckStroke> strokes = CheckStrokes();
            Assert.Equal(257, strokes.Count); // every record of kinect/ml/data/strokes.jsonl (3 sessions, 9 joined zigzags)

            double worstFeature = 0, worstProbability = 0;
            string worstFeatureAt = "";
            foreach (CheckStroke s in strokes)
            {
                double[] features = StrokeFeatures.Compute(s.Segment.Points, s.Segment.Times);
                Assert.NotNull(features);
                Assert.Equal(StrokeFeatures.Names.Count, features.Length);
                for (int i = 0; i < features.Length; i++)
                {
                    // Python wrote the features with 12 significant digits.
                    double difference = Math.Abs(features[i] - s.Features[i]) / Math.Max(1.0, Math.Abs(s.Features[i]));
                    if (difference > worstFeature)
                    {
                        worstFeature = difference;
                        worstFeatureAt = s.Id + " " + StrokeFeatures.Names[i];
                    }
                }

                double[] p = classifier.Probabilities(s.Segment);
                Assert.Equal(s.Probabilities.Length, p.Length);
                for (int k = 0; k < p.Length; k++)
                    worstProbability = Math.Max(worstProbability, Math.Abs(p[k] - s.Probabilities[k]));

                Classification c = classifier.Classify(s.Segment);
                Assert.True(s.Gesture == c.Gesture && s.Accepted == c.Accepted,
                    $"{s.Id}: Python {s.Gesture} accepted={s.Accepted}, C# {c}");
            }
            _output.WriteLine($"{strokes.Count} strokes: largest feature difference {worstFeature:E1} ({worstFeatureAt}), "
                              + $"largest probability difference {worstProbability:E1}");
            Assert.True(worstFeature < 1e-9, $"features differ from Python by {worstFeature:E1} ({worstFeatureAt})");
            Assert.True(worstProbability < 1e-4, $"probabilities differ from Python by {worstProbability:E1}");
        }

        [Fact]
        public void ShippedModel_LoadsWithItsClassesFeaturesAndThreshold()
        {
            MlStrokeClassifier classifier = null;
            TestUtil.WithFinnishCulture(() => classifier = ShippedModel()); // the laptop's decimal comma must not matter

            Assert.Equal(new[] { "none", "thrust", "circle", "zigzag", "swipe_up" }, classifier.Model.Classes);
            Assert.Equal(StrokeFeatures.Names, classifier.Model.FeatureNames);
            Assert.InRange(classifier.Threshold, 0.3, 0.95);
            Assert.True(classifier.Model.ParameterCount < 5000, "a small model: " + classifier.Model.ParameterCount + " parameters");
        }

        [Theory]
        [InlineData("", "not a gesture model")]
        [InlineData("classes none thrust\nthreshold 0.5\n", "incomplete")]
        [InlineData("classes none thrust\nfeatures a b\nmean 0 0\nscale 1 1\nlayer softmax 2 2\nw 1 2\nb 0 0\n", "'b' must follow")]
        [InlineData("classes none thrust\nfeatures a b\nmean 0 0\nscale 1 1\nlayer softmax 2 2\nw 1 2\nw 1 x\nb 0 0\n", "model line 8: 'x' is not a number")]
        [InlineData("classes none thrust\nfeatures a b\nmean 0 0\nscale 1 1\nlayer softmax 3 2\nw 1 2 3\nw 1 2 3\nb 0 0\n", "3 inputs, but there are 2")]
        [InlineData("classes none thrust\nfeatures a b\nmean 0 0\nscale 1 0\nlayer softmax 2 2\nw 1 2\nw 1 2\nb 0 0\n", "greater than 0")]
        [InlineData("classes none thrust\nfeatures a b\nmean 0 0\nscale 1 1\nlayer relu 2 2\nw 1 2\nw 1 2\nb 0 0\n", "must be softmax")]
        public void BrokenModelFile_GivesAClearError(string body, string message)
        {
            string text = body.Length == 0 ? "hello\n" : MlpModel.Header + "\n" + body;
            var ex = Assert.Throws<InvalidDataException>(() => MlpModel.Load(new StringReader(text)));
            Assert.Contains(message, ex.Message);
        }

        [Fact]
        public void ModelForOtherFeatures_IsRefused()
        {
            // A tiny but complete model whose features are not the ones StrokeFeatures computes.
            string text = MlpModel.Header + "\nclasses none thrust\nthreshold 0.5\nfeatures a b\nmean 0 0\nscale 1 1\n"
                          + "layer softmax 2 2\nw 1 2\nw -1 0.5\nb 0 0\n";
            MlpModel model = MlpModel.Load(new StringReader(text));
            double[] p = model.Probabilities(new[] { 1.0, 0.0 });
            Assert.Equal(1.0, p.Sum(), 9);
            Assert.True(p[0] > p[1]); // logits 1 and -1

            var ex = Assert.Throws<InvalidDataException>(() => new MlStrokeClassifier(model));
            Assert.Contains("other features", ex.Message);
        }

        /// <summary>A stroke classifier that always says the same thing (to test the recognizer's hook).</summary>
        private sealed class FixedClassifier : IStrokeClassifier
        {
            private readonly string _gesture;
            private readonly bool _accepted;
            public int Calls;

            public FixedClassifier(string gesture, bool accepted)
            {
                _gesture = gesture;
                _accepted = accepted;
            }

            public Classification Classify(GestureSegment segment)
            {
                Calls++;
                Assert.Equal(segment.Points.Count, segment.Times.Count);
                return new Classification(_gesture, 0.9f, "none", 0.1f, _accepted, new Dictionary<string, float> { [_gesture] = 0.9f });
            }
        }

        [Fact]
        public void Recognizer_UsesTheStrokeClassifierWhenOneIsSet()
        {
            // A thrust: a circle would be cast by the closed-loop rule (SegmenterOptions.ClosedLoop) before any classifier.
            List<WandPose> circle = GestureSynth.Recording(SpellBook.Thrust, 11);

            // Without one: the templates.
            Assert.Equal(SpellBook.Thrust, TestUtil.Outcome(TestUtil.Run(new TemplateGestureRecognizer(), circle)));

            // With one: whatever it says, with the same pairing rules.
            var zigzag = new FixedClassifier(SpellBook.Zigzag, accepted: true);
            List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer { StrokeClassifier = zigzag }, circle);
            Assert.Equal(SpellBook.Zigzag, TestUtil.Outcome(events));
            Assert.Equal("lightning", events.Last().Spell);
            Assert.Equal(1, zigzag.Calls);
            Assert.Null(TestUtil.CheckPairing(events));

            var rejecting = new FixedClassifier(SpellBook.Zigzag, accepted: false);
            events = TestUtil.Run(new TemplateGestureRecognizer { StrokeClassifier = rejecting }, circle);
            Assert.Equal("fail:unrecognized", TestUtil.Outcome(events));
            Assert.Equal(SpellBook.Zigzag, events.Last().Gesture); // cast_fail's "best"
        }

        [Fact]
        public void Recognizer_WithTheStrokeClassifier_StillFailsSpellsThatAreTooSmall()
        {
            // A quick 16 cm flick upward (re-aiming the wand): even if the classifier calls it a swipe up, it is
            // smaller than RecognizerOptions.MinSize (22 cm) and fails with too_short.
            var synth = new GestureSynth(5).StartAt(GestureSynth.DefaultRestPosition);
            List<WandPose> flick = synth.Idle(0.8).Move(new Vec3(0f, 0.16f, 0f), 0.2).Idle(0.8).ToList();

            List<GestureEvent> events = TestUtil.Run(
                new TemplateGestureRecognizer { StrokeClassifier = new FixedClassifier(SpellBook.SwipeUp, accepted: true) }, flick);

            Assert.Equal("fail:too_short", TestUtil.Outcome(events));
        }

        [Fact]
        public void ShippedModel_InTheRecognizer_IsDeterministicAndKeepsThePairing()
        {
            // Synthetic gestures do not look like this player's real ones (the model was trained on real strokes
            // only), so only check that the recognizer runs the model on every movement and keeps its rules.
            MlStrokeClassifier model = ShippedModel();
            foreach (string gesture in TestUtil.AllGestures)
            {
                List<WandPose> poses = GestureSynth.Recording(gesture, 3);
                List<GestureEvent> first = TestUtil.Run(new TemplateGestureRecognizer { StrokeClassifier = model }, poses);
                List<GestureEvent> second = TestUtil.Run(new TemplateGestureRecognizer { StrokeClassifier = model }, poses);
                Assert.Null(TestUtil.CheckPairing(first));
                Assert.Equal(first.Select(e => e.Kind + e.Gesture + e.Reason), second.Select(e => e.Kind + e.Gesture + e.Reason));
                _output.WriteLine($"synthetic {gesture}: {TestUtil.Outcome(first)}");
            }
        }
    }
}
