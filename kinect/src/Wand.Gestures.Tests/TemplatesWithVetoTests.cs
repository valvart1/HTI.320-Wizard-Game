using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Wand.Gestures.Ml;
using Xunit.Abstractions;

namespace Wand.Gestures.Tests
{
    /// <summary>
    /// The bridge's default classifier (WandBridge --classifier combined): the shipped templates name the spell,
    /// and the shipped veto model (src/WandBridge/models/veto.txt, kinect/ml/model/train_veto.py) may say "not a
    /// spell". The veto must compute what Python computed, may only ever remove a spell, and the combination
    /// must still keep everyday movements out and recognize plain textbook gestures (synthetic movements that
    /// are in neither the templates nor the veto model's real training data).
    /// </summary>
    public class TemplatesWithVetoTests
    {
        private const int Trials = 50;
        private readonly ITestOutputHelper _output;

        public TemplatesWithVetoTests(ITestOutputHelper output) { _output = output; }

        // One classifier for the whole class (xunit runs the tests of one class one after another).
        private static readonly GestureClassifier ShippedTemplates = new GestureClassifier(
            GestureTemplates.LoadFromFile(Path.Combine(AppContext.BaseDirectory, "shipped-gestures.txt")), new RecognizerOptions());

        private static MlStrokeClassifier ShippedVeto() =>
            MlStrokeClassifier.LoadFromFile(Path.Combine(AppContext.BaseDirectory, "shipped-veto.txt"));

        private static readonly TemplatesWithVeto Default = new TemplatesWithVeto(ShippedTemplates, ShippedVeto());

        private static TemplateGestureRecognizer DefaultRecognizer() => new TemplateGestureRecognizer(ShippedTemplates) { StrokeClassifier = Default };

        [Fact]
        public void ShippedVeto_GivesThePythonProbabilitiesOnEveryDatasetStroke()
        {
            // The inputs (as the bridge's Segmenter hands them over) are in the --classifier ml check file, the veto
            // model's probabilities in veto-check.jsonl; train_veto.py writes the second from the first.
            var inputs = new Dictionary<string, GestureSegment>();
            foreach (JsonElement e in JsonLines("gesture-mlp-check.jsonl"))
            {
                var points = e.GetProperty("points").EnumerateArray()
                    .Select(p => p.EnumerateArray().Select(v => v.GetSingle()).ToArray())
                    .Select(v => new Vec3(v[0], v[1], v[2])).ToList();
                var times = e.GetProperty("times").EnumerateArray().Select(v => v.GetDouble()).ToList();
                inputs[e.GetProperty("id").GetString()] = new GestureSegment(points, times);
            }

            MlStrokeClassifier veto = ShippedVeto();
            var classifier = new TemplatesWithVeto(ShippedTemplates, veto);
            int strokes = 0, vetoed = 0;
            double worst = 0;
            foreach (JsonElement e in JsonLines("veto-check.jsonl"))
            {
                string id = e.GetProperty("id").GetString();
                double[] expected = e.GetProperty("probabilities").EnumerateArray().Select(v => v.GetDouble()).ToArray();
                double[] p = veto.Probabilities(inputs[id]);
                for (int k = 0; k < p.Length; k++)
                    worst = Math.Max(worst, Math.Abs(p[k] - expected[k]));
                bool shouldVeto = e.GetProperty("veto").GetBoolean();
                Assert.True(shouldVeto == classifier.Vetoes(inputs[id]), $"{id}: Python veto={shouldVeto}");
                strokes++;
                if (shouldVeto) vetoed++;
            }
            _output.WriteLine($"{strokes} strokes, {vetoed} vetoed (training data), largest probability difference {worst:E1}");
            Assert.Equal(257, strokes); // every record of kinect/ml/data/strokes.jsonl (3 sessions, 9 joined zigzags)
            Assert.True(worst < 1e-4, $"probabilities differ from Python by {worst:E1}");
            Assert.Equal("veto", TemplatesWithVeto.VetoScore);
        }

        [Fact]
        public void Veto_OnlyEverRemovesASpell_AndKeepsTheTemplatesBestGuess()
        {
            var never = new TemplatesWithVeto(ShippedTemplates, new MlStrokeClassifier(ConstantModel(noneMostLikely: false)));
            var always = new TemplatesWithVeto(ShippedTemplates, new MlStrokeClassifier(ConstantModel(noneMostLikely: true)));
            int spells = 0;
            foreach (List<WandPose> poses in TestUtil.AllGestures.Select((g, i) => TestUtil.Trial(g, 81000 + i, out _))
                         .Concat(NonGestures.All.Select((k, i) => NonGestures.Make(k, 82000 + i))))
            {
                var recognizer = new TemplateGestureRecognizer(ShippedTemplates);
                TestUtil.Run(recognizer, poses);
                GestureSegment segment = recognizer.LastSegment;
                if (segment == null)
                    continue; // the movement never reached the classifier (e.g. too small to be a cast)

                Classification alone = ShippedTemplates.Classify(segment.Points);
                Classification kept = never.Classify(segment);
                Classification removed = always.Classify(segment);
                Assert.Equal((alone.Gesture, alone.Confidence, alone.Accepted), (kept.Gesture, kept.Confidence, kept.Accepted));
                Assert.Equal((alone.Gesture, alone.Confidence), (removed.Gesture, removed.Confidence)); // cast_fail keeps the best guess
                Assert.False(removed.Accepted);
                if (alone.Accepted)
                {
                    spells++;
                    Assert.True(removed.Scores[TemplatesWithVeto.VetoScore] > 0.2f, "the veto's 'none' probability is in the scores");
                }
            }
            Assert.True(spells >= 3, "the test needs some strokes the templates accept, got " + spells);
        }

        [Theory]
        [InlineData("raise_wand_from_side")]
        [InlineData("lower_wand_to_side")]
        [InlineData("scratch_head")]
        [InlineData("wave_hello")]
        [InlineData("hand_to_chest")]
        public void DefaultClassifier_EverydayMovements_RarelyBecomeSpells(string movement)
        {
            // As AdversarialTests.EverydayMovements_RarelyBecomeSpells (built-in templates), with what the bridge ships.
            int withSpell = 0;
            for (int i = 0; i < Trials; i++)
            {
                List<GestureEvent> events = TestUtil.Run(DefaultRecognizer(),
                    AdversarialTests.EstimatorSim.Run(AdversarialTests.Everyday(movement, 39000 + i), 10f));
                Assert.Null(TestUtil.CheckPairing(events));
                if (events.Any(e => e.Kind == GestureEventKind.Recognized)) withSpell++;
            }
            _output.WriteLine($"{movement}: spell in {withSpell}/{Trials} trials");
            Assert.True(withSpell <= Trials / 20, $"{movement}: spell in {withSpell}/{Trials} trials (max 5%)");
        }

        [Theory]
        [InlineData(NonGestures.SwipeDown)]
        [InlineData(NonGestures.Sideways)]
        [InlineData(NonGestures.PullBack)]
        [InlineData(NonGestures.ZigzagUp)]
        [InlineData(NonGestures.FlatCircle)]
        [InlineData(NonGestures.Diagonal)]
        public void DefaultClassifier_NonGestureMovements_AreNotRecognized(string kind)
        {
            int accepted = 0;
            for (int i = 0; i < Trials; i++)
            {
                List<GestureEvent> events = TestUtil.Run(DefaultRecognizer(), NonGestures.Make(kind, 5000 + i));
                Assert.Null(TestUtil.CheckPairing(events));
                if (TestUtil.AllGestures.Contains(TestUtil.Outcome(events))) accepted++;
            }
            _output.WriteLine($"{kind}: {accepted}/{Trials} accepted as a spell");
            Assert.True(accepted <= Trials / 20, $"{kind}: {accepted}/{Trials} accepted as a spell (max 5%)");
        }

        [Fact]
        public void DefaultClassifier_RecognizesPlainTextbookGestures()
        {
            // A new player who draws the gestures as the instructions say (about 40 cm) must still get spells: the
            // veto model was trained with synthetic gestures for this reason (without them it vetoed most of them).
            // The veto costs some circles and swipe ups: in 100 trials each the templates alone recognize
            // 100/100/100/92, the combination 100/92/97/86 (thrust, circle, zigzag, swipe up; files trained on the
            // three sessions; ThreeClassifiers_OnSyntheticMovements).
            foreach (string gesture in TestUtil.AllGestures)
            {
                int ok = 0, wrong = 0;
                for (int i = 0; i < Trials; i++)
                {
                    string outcome = TestUtil.Outcome(TestUtil.Run(DefaultRecognizer(), TestUtil.Trial(gesture, 65000 + i * 5 + gesture.Length, out _)));
                    if (outcome == gesture) ok++;
                    else if (TestUtil.AllGestures.Contains(outcome)) wrong++;
                }
                _output.WriteLine($"{gesture}: {ok}/{Trials}, wrong spell {wrong}");
                Assert.True(ok >= 0.8 * Trials && wrong <= 1, $"{gesture}: {ok}/{Trials} recognized, {wrong} wrong spells");
            }
        }

        /// <summary>
        /// The three classifiers the bridge can use, side by side on synthetic movements (numbers for
        /// kinect/ml/README.md). Remove the Skip and run:
        ///   dotnet test Wand.Gestures.Tests --filter FullyQualifiedName~ThreeClassifiers --logger "console;verbosity=detailed"
        /// </summary>
        [Theory(Skip = "manual report (about 2 minutes)")]
        [InlineData("templates")]
        [InlineData("ml")]
        [InlineData("combined")]
        [InlineData("combined, swipe from rest")] // the default with RecognizerOptions.SwipeFromRest (--swipe-from-rest)
        public void ThreeClassifiers_OnSyntheticMovements(string kind)
        {
            MlStrokeClassifier ml = MlStrokeClassifier.LoadFromFile(Path.Combine(AppContext.BaseDirectory, "shipped-gesture-mlp.txt"));
            var swipeFromRest = new GestureClassifier(ShippedTemplates.Templates, new RecognizerOptions { SwipeFromRest = true });
            Func<TemplateGestureRecognizer> make = () => kind == "templates" ? new TemplateGestureRecognizer(ShippedTemplates)
                : kind == "ml" ? new TemplateGestureRecognizer { StrokeClassifier = ml }
                : kind == "combined" ? DefaultRecognizer()
                : new TemplateGestureRecognizer(swipeFromRest) { StrokeClassifier = Default };
            const int n = 100;
            int falseSpells = 0, movements = 0, correct = 0;
            foreach (string movement in new[] { "raise_wand_from_side", "lower_wand_to_side", "scratch_head", "wave_hello", "hand_to_chest", "raise_hand_up", "aim_higher_on_screen" })
            {
                int spells = 0;
                for (int i = 0; i < n; i++)
                    spells += TestUtil.Run(make(), AdversarialTests.EstimatorSim.Run(AdversarialTests.Everyday(movement, 39000 + i), 10f)).Count(e => e.Kind == GestureEventKind.Recognized);
                _output.WriteLine($"{kind}: everyday {movement}: {spells}/{n} spells");
                if (movement != "raise_hand_up" && movement != "aim_higher_on_screen") { falseSpells += spells; movements += n; } // those two are spell-shaped
            }
            foreach (string non in NonGestures.All.Where(k => k != NonGestures.Scribble))
            {
                int spells = 0;
                for (int i = 0; i < n; i++)
                    spells += TestUtil.AllGestures.Contains(TestUtil.Outcome(TestUtil.Run(make(), NonGestures.Make(non, 5000 + i)))) ? 1 : 0;
                _output.WriteLine($"{kind}: non-gesture {non}: {spells}/{n} spells");
                falseSpells += spells;
                movements += n;
            }
            foreach (string gesture in TestUtil.AllGestures)
            {
                int ok = 0;
                for (int i = 0; i < n; i++)
                    ok += TestUtil.Outcome(TestUtil.Run(make(), TestUtil.Trial(gesture, 65000 + i * 5 + gesture.Length, out _))) == gesture ? 1 : 0;
                _output.WriteLine($"{kind}: synthetic {gesture}: {ok}/{n} recognized");
                correct += ok;
            }
            _output.WriteLine($"{kind}: SUMMARY spells on {movements} non-spell movements: {falseSpells}; textbook gestures recognized: {correct}/{4 * n}");
        }

        /// <summary>A model that ignores the features: "none" is always (or never) the most likely class.</summary>
        private static MlpModel ConstantModel(bool noneMostLikely)
        {
            int count = StrokeFeatures.Names.Count;
            string zeros = string.Join(" ", Enumerable.Repeat("0", count));
            string text = MlpModel.Header + "\n"
                          + "classes none thrust circle zigzag swipe_up\nthreshold 0.5\n"
                          + "features " + string.Join(" ", StrokeFeatures.Names) + "\n"
                          + "mean " + zeros + "\nscale " + string.Join(" ", Enumerable.Repeat("1", count)) + "\n"
                          + "layer softmax " + count + " 5\n"
                          + string.Concat(Enumerable.Repeat("w " + zeros + "\n", 5))
                          + (noneMostLikely ? "b 1 0 0 0 0\n" : "b -1 0 0 0 0\n");
            return MlpModel.Load(new StringReader(text));
        }

        private static IEnumerable<JsonElement> JsonLines(string name)
        {
            foreach (string line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "TestData", name)))
            {
                if (line.Trim().Length == 0)
                    continue;
                using (JsonDocument doc = JsonDocument.Parse(line))
                    yield return doc.RootElement.Clone();
            }
        }
    }
}
