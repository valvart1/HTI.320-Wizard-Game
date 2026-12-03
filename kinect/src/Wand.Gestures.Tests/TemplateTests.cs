using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Wand.Gestures.Synthetic;
using Xunit.Abstractions;

namespace Wand.Gestures.Tests
{
    public class TemplateTests
    {
        private readonly ITestOutputHelper _output;

        public TemplateTests(ITestOutputHelper output) { _output = output; }

        private static string SaveToString(GestureTemplates templates)
        {
            var writer = new StringWriter();
            templates.Save(writer);
            return writer.ToString();
        }

        private static void AssertSameTemplates(GestureTemplates expected, GestureTemplates actual)
        {
            Assert.Equal(expected.Count, actual.Count);
            for (int i = 0; i < expected.Count; i++)
            {
                Assert.Equal(expected.All[i].Gesture, actual.All[i].Gesture);
                Assert.Equal(expected.All[i].Points.Count, actual.All[i].Points.Count);
                for (int k = 0; k < expected.All[i].Points.Count; k++)
                    Assert.True(Vec3.Distance(expected.All[i].Points[k], actual.All[i].Points[k]) < 1e-4f);
            }
        }

        [Fact]
        public void SaveLoad_RoundTrip_UnderFinnishCulture()
        {
            TestUtil.WithFinnishCulture(() =>
            {
                Assert.Equal(",", System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator);
                GestureTemplates original = GestureTemplates.CreateDefault();
                string text = SaveToString(original);

                // Every point line is three invariant numbers: '.' decimals, never a decimal comma.
                string[] pointLines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && (char.IsDigit(l[0]) || l[0] == '-')).ToArray();
                Assert.Equal(original.All.Sum(t => t.Points.Count), pointLines.Length);
                Assert.All(pointLines, l => Assert.Matches(@"^-?\d+\.\d{4} -?\d+\.\d{4} -?\d+\.\d{4}$", l));

                GestureTemplates loaded = GestureTemplates.Load(new StringReader(text));
                AssertSameTemplates(original, loaded);
                Assert.Equal(text, SaveToString(loaded)); // stable
            });
        }

        [Fact]
        public void LoadedTemplates_ClassifyLikeTheOriginals()
        {
            GestureTemplates original = GestureTemplates.CreateDefault();
            GestureTemplates loaded = null;
            TestUtil.WithFinnishCulture(() => loaded = GestureTemplates.Load(new StringReader(SaveToString(original))));
            var a = new GestureClassifier(original);
            var b = new GestureClassifier(loaded);
            foreach (string gesture in TestUtil.AllGestures)
            {
                GestureSegment segment = Segmenter.SegmentAll(GestureSynth.Recording(gesture, 77)).Single();
                Classification ca = a.Classify(segment.Points), cb = b.Classify(segment.Points);
                Assert.Equal(ca.Gesture, cb.Gesture);
                Assert.Equal(ca.Confidence, cb.Confidence, 2);
            }
        }

        [Fact]
        public void FileHelpers_RoundTrip()
        {
            string path = Path.Combine(Path.GetTempPath(), "wand-templates-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                GestureTemplates original = GestureTemplates.CreateDefault();
                TestUtil.WithFinnishCulture(() => original.SaveToFile(path));
                AssertSameTemplates(original, GestureTemplates.LoadFromFile(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void Load_AcceptsCommentsBlankLinesAndHandEditedTemplates()
        {
            string text = "# my templates\n\n  template thrust  \n0 0 0\n0.0 0.01 0.1\n\t0 0 0.3\n# done\n\ntemplate circle\n1 0 0\n0 1 0\n-1 0 0\n0 -1 0\n1 0 0\n";
            GestureTemplates t = GestureTemplates.Load(new StringReader(text));
            Assert.Equal(2, t.Count);
            Assert.Equal(new[] { "thrust", "circle" }, t.Gestures);
            Assert.Equal(new Vec3(0f, 0.01f, 0.1f), t.All[0].Points[1]);
        }

        [Theory]
        [InlineData("template thrust\n0,1 0 0\n0 0 1\n")]        // decimal comma
        [InlineData("0 0 0\n")]                                 // point before any template
        [InlineData("template thrust\n0 0\n0 0 1\n")]           // two numbers
        [InlineData("template thrust\n0 0 0\n")]                // single point
        [InlineData("template\n0 0 0\n0 0 1\n")]                // no name
        [InlineData("template thrust\n0 0 NaN\n0 0 1\n")]       // not a usable number
        public void Load_RejectsBadFiles_WithTheLineNumber(string text)
        {
            TestUtil.WithFinnishCulture(() =>
            {
                var e = Assert.Throws<FormatException>(() => GestureTemplates.Load(new StringReader(text)));
                Assert.Contains("line", e.Message);
            });
        }

        [Fact]
        public void TemplateNames_MustBeSingleWords()
        {
            var points = new[] { Vec3.Zero, Vec3.Forward };
            Assert.Throws<ArgumentException>(() => new GestureTemplate("two words", points));
            Assert.Throws<ArgumentException>(() => new GestureTemplate("", points));
            Assert.Throws<ArgumentException>(() => new GestureTemplate("thrust", new[] { Vec3.Zero }));
        }

        [Fact]
        public void AddTemplate_ResamplesAndCenters()
        {
            var templates = new GestureTemplates();
            int version = templates.Version;
            GestureTemplate t = templates.AddTemplate(SpellBook.Thrust, GestureTemplates.Line(new Vec3(0.2f, -0.1f, 0.1f), new Vec3(0.2f, -0.1f, 0.5f), Vec3.Zero));
            Assert.Equal(GestureTemplates.PointsPerTemplate, t.Points.Count);
            Vec3 center = new Vec3(t.Points.Average(p => p.X), t.Points.Average(p => p.Y), t.Points.Average(p => p.Z));
            Assert.True(center.Length < 1e-4f);
            Assert.True(templates.Version > version);
            Assert.Equal(1, templates.RemoveGesture(SpellBook.Thrust));
            Assert.Equal(0, templates.Count);
        }

        /// <summary>
        /// A recording like the real ones: from rest with the arm low, the arm is raised into position, the
        /// circle is drawn, and the arm is lowered again, three times. Only the circles become templates.
        /// A new gesture (no built-in templates to compare with) keeps every movement.
        /// </summary>
        [Fact]
        public void Training_LeavesOutTheArmRaisedBeforeAndLoweredAfter()
        {
            var synth = new GestureSynth(51000);
            synth.StartAt(new Vec3(0.2f, -0.6f, 0.1f)).Idle(1.0);
            var circleTimes = new List<(double from, double to)>();
            for (int k = 0; k < 3; k++)
            {
                synth.Move(new Vec3(-0.1f, 0.45f, 0.35f), synth.Uniform(0.4, 0.6)).Idle(synth.Uniform(0.3, 0.5));
                double from = synth.Time;
                GestureShape circle = synth.RandomShape(SpellBook.Circle);
                circle.Duration = synth.Uniform(0.8, 1.2);
                synth.Perform(circle);
                circleTimes.Add((from, synth.Time));
                synth.Idle(synth.Uniform(0.3, 0.5)).Move(new Vec3(0.1f, -0.45f, -0.35f), synth.Uniform(0.4, 0.6)).Idle(1.0);
            }

            List<GestureSegment> kept = GestureTemplates.SelectTrainingSegments(SpellBook.Circle, synth.Poses, null, out List<GestureSegment> skipped);
            Assert.Equal(3, kept.Count);
            Assert.Equal(6, skipped.Count);
            for (int k = 0; k < 3; k++)
            {
                double middle = (kept[k].StartTime + kept[k].EndTime) / 2;
                Assert.InRange(middle, circleTimes[k].from, circleTimes[k].to);
            }

            var templates = new GestureTemplates();
            Assert.Equal(3, templates.AddFromRecording(SpellBook.Circle, synth.Poses).Count);
            Assert.Equal(9, templates.AddFromRecording("wave", synth.Poses).Count);
            Assert.Equal(12, templates.Count);
        }

        /// <summary>
        /// The templates shipped with the bridge (WandBridge/templates/gestures.txt: the built-in ones plus
        /// templates trained from real recordings) load, and still recognize the synthetic gestures.
        /// </summary>
        [Fact]
        public void ShippedTemplates_LoadAndRecognizeSyntheticGestures()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "shipped-gestures.txt");
            GestureTemplates shipped = GestureTemplates.LoadFromFile(path);
            Assert.Equal(TestUtil.AllGestures.OrderBy(g => g), shipped.Gestures.OrderBy(g => g));
            Assert.True(shipped.Count > GestureTemplates.CreateDefault().Count, "no trained templates in the shipped file");

            var classifier = new GestureClassifier(shipped, new RecognizerOptions());
            foreach (string gesture in TestUtil.AllGestures)
            {
                int ok = 0, wrong = 0;
                for (int i = 0; i < 50; i++)
                {
                    string outcome = TestUtil.Outcome(TestUtil.Run(new TemplateGestureRecognizer(classifier), TestUtil.Trial(gesture, 65000 + i * 5 + gesture.Length, out _)));
                    if (outcome == gesture) ok++;
                    else if (TestUtil.AllGestures.Contains(outcome)) wrong++;
                }
                _output.WriteLine($"shipped templates, {gesture}: {ok}/50, wrong spell {wrong}");
                Assert.True(ok >= 45 && wrong <= 1, $"{gesture}: {ok}/50 recognized, {wrong} wrong spells with the shipped templates");
            }
        }

        [Fact]
        public void Training_FromRecordings_GivesAWorkingRecognizer()
        {
            // "train": 8 synthetic recordings per gesture, each holding 3 repetitions separated by pauses.
            var trained = new GestureTemplates();
            foreach (string gesture in TestUtil.AllGestures)
            {
                for (int r = 0; r < 8; r++)
                {
                    var synth = new GestureSynth(50000 + r * 10 + Array.IndexOf(TestUtil.AllGestures, gesture));
                    synth.Idle(0.8);
                    for (int k = 0; k < 3; k++)
                        synth.Perform(gesture).Idle(0.8);
                    List<GestureSegment> added = trained.AddFromRecording(gesture, synth.Poses);
                    Assert.Equal(3, added.Count);
                }
            }
            Assert.Equal(4 * 8 * 3, trained.Count);

            // ... and it survives a save/load round trip
            var text = new StringWriter();
            trained.Save(text);
            trained = GestureTemplates.Load(new StringReader(text.ToString()));

            var classifier = new GestureClassifier(trained, new RecognizerOptions());
            int total = 0, correct = 0;
            foreach (string gesture in TestUtil.AllGestures)
            {
                int ok = 0;
                for (int i = 0; i < 50; i++)
                {
                    List<WandPose> poses = TestUtil.Trial(gesture, 60000 + i * 5 + gesture.Length, out _);
                    if (TestUtil.Outcome(TestUtil.Run(new TemplateGestureRecognizer(classifier), poses)) == gesture)
                        ok++;
                }
                _output.WriteLine($"trained templates, {gesture}: {ok}/50");
                total += 50;
                correct += ok;
                Assert.True(ok >= 40, $"{gesture}: only {ok}/50 with trained templates");
            }
            Assert.True(correct >= total * 9 / 10, $"{correct}/{total} with trained templates");
        }
    }
}
