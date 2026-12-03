using System;
using System.Collections.Generic;
using System.Linq;

namespace Wand.Gestures.Tests
{
    /// <summary>The template matcher on clean paths (no segmentation involved).</summary>
    public class ClassifierTests
    {
        private static readonly GestureClassifier Classifier = new GestureClassifier(GestureTemplates.CreateDefault());

        private static List<Vec3> CirclePath(double startDegrees, bool clockwise, double radius = 0.2, double turns = 1.05)
        {
            var points = new List<Vec3>();
            for (int i = 0; i <= 60; i++)
            {
                double a = (startDegrees + (clockwise ? -1 : 1) * 360 * turns * i / 60) * Math.PI / 180;
                points.Add(new Vec3((float)(radius * Math.Cos(a)), (float)(radius * Math.Sin(a)), 0.3f));
            }
            return points;
        }

        [Fact]
        public void Circle_AnyStartAngle_EitherDirection_IsRecognized()
        {
            for (int start = 0; start < 360; start += 20)
            {
                foreach (bool clockwise in new[] { false, true })
                {
                    Classification c = Classifier.Classify(CirclePath(start, clockwise));
                    Assert.True(c.Accepted && c.Gesture == SpellBook.Circle, $"start {start} clockwise {clockwise}: {c}");
                    Assert.True(c.Confidence > 0.8f, c.ToString());
                }
            }
        }

        [Theory]
        [InlineData(3, false)]
        [InlineData(3, true)]
        [InlineData(4, false)]
        [InlineData(4, true)]
        public void Zigzag_EitherStartingSide_IsRecognized(int strokes, bool startLeftward)
        {
            var path = GestureTemplates.Zigzag(0.3f, 0.5f, strokes);
            if (startLeftward)
                path = path.Select(p => new Vec3(-p.X, p.Y, p.Z)).ToList();
            Classification c = Classifier.Classify(path);
            Assert.True(c.Accepted && c.Gesture == SpellBook.Zigzag, c.ToString());
        }

        [Fact]
        public void StraightStrokes_DirectionDecides()
        {
            Classification thrust = Classifier.Classify(GestureTemplates.Line(new Vec3(0.2f, -0.1f, 0.1f), new Vec3(0.2f, -0.1f, 0.45f), Vec3.Zero));
            Classification swipe = Classifier.Classify(GestureTemplates.Line(new Vec3(0.2f, -0.3f, 0.3f), new Vec3(0.2f, 0.15f, 0.3f), Vec3.Zero));
            Classification down = Classifier.Classify(GestureTemplates.Line(new Vec3(0.2f, 0.15f, 0.3f), new Vec3(0.2f, -0.3f, 0.3f), Vec3.Zero));
            Assert.True(thrust.Accepted && thrust.Gesture == SpellBook.Thrust, thrust.ToString());
            Assert.True(swipe.Accepted && swipe.Gesture == SpellBook.SwipeUp, swipe.ToString());
            Assert.False(down.Accepted, down.ToString());
        }

        [Fact]
        public void SizeDoesNotMatter_ButOrientationDoes()
        {
            Classification small = Classifier.Classify(CirclePath(30, false, radius: 0.1));
            Classification large = Classifier.Classify(CirclePath(30, false, radius: 0.35));
            Assert.Equal(SpellBook.Circle, small.Gesture);
            Assert.Equal(SpellBook.Circle, large.Gesture);
            Assert.InRange(Math.Abs(small.Confidence - large.Confidence), 0f, 0.02f);
        }

        [Fact]
        public void DegeneratePaths_AreNotAccepted()
        {
            Assert.False(Classifier.Classify(new List<Vec3>()).Accepted);
            Assert.False(Classifier.Classify(new[] { Vec3.Zero }).Accepted);
            Classification still = Classifier.Classify(Enumerable.Repeat(new Vec3(0.1f, 0.2f, 0.3f), 20).ToList());
            Assert.False(still.Accepted);
            Assert.Equal("", still.Gesture);
        }

        [Fact]
        public void Scores_CoverEveryGesture_AndRunnerUpIsADifferentGesture()
        {
            Classification c = Classifier.Classify(CirclePath(0, false));
            Assert.Equal(TestUtil.AllGestures.OrderBy(g => g), c.Scores.Keys.OrderBy(g => g));
            Assert.NotEqual(c.Gesture, c.RunnerUp);
            Assert.True(c.Margin >= new RecognizerOptions().MinMargin);
            Assert.All(c.Scores.Values, v => Assert.InRange(v, 0f, 1f));
        }

        /// <summary>
        /// The arm raised into position right before a circle (no pause) and lowered right after it: the
        /// whole path is no circle, but it is with the lead-in or follow-through trimmed off (MaxTrim).
        /// </summary>
        [Fact]
        public void LeadInOrFollowThrough_IsTrimmedOff()
        {
            List<Vec3> circle = CirclePath(-90, false); // starts and ends at the bottom, (0, -0.2, 0.3)
            List<Vec3> raise = GestureTemplates.Line(new Vec3(0.15f, -0.65f, 0.05f), circle[0], Vec3.Zero);
            List<Vec3> lower = GestureTemplates.Line(circle[circle.Count - 1], new Vec3(0.15f, -0.6f, 0.05f), Vec3.Zero);
            var raised = raise.Concat(circle.Skip(1)).ToList();
            var lowered = circle.Concat(lower.Skip(1)).ToList();
            var noTrimming = new GestureClassifier(GestureTemplates.CreateDefault(), new RecognizerOptions { MaxTrim = 0 });

            foreach (List<Vec3> path in new[] { raised, lowered })
            {
                Classification c = Classifier.Classify(path);
                Assert.True(c.Accepted && c.Gesture == SpellBook.Circle, c.ToString());
                Assert.True(c.TrimmedStart > 0 || c.TrimmedEnd > 0, c.ToString());
                Assert.True(c.TrimmedStart + c.TrimmedEnd <= 2 * new RecognizerOptions().MaxTrim + 1e-4f);
                Assert.False(noTrimming.Classify(path).Accepted, "the test does not need trimming");
            }
            Assert.True(Classifier.Classify(raised).TrimmedStart > 0);
            Assert.True(Classifier.Classify(lowered).TrimmedEnd > 0);
        }

        [Fact]
        public void WholeGesture_IsMatchedWhole()
        {
            Classification c = Classifier.Classify(CirclePath(30, true));
            Assert.True(c.Accepted, c.ToString());
            Assert.Equal(0f, c.TrimmedStart);
            Assert.Equal(0f, c.TrimmedEnd);
        }

        [Fact]
        public void SubPath_CutsAtArcLengths()
        {
            var line = Enumerable.Range(0, 11).Select(i => new Vec3(i / 10f, 0f, 0f)).ToList(); // 1 m along x
            List<Vec3> part = PathMath.SubPath(line, 0.25f, 0.75f);
            Assert.True(Vec3.Distance(part[0], new Vec3(0.25f, 0f, 0f)) < 1e-5f);
            Assert.True(Vec3.Distance(part[part.Count - 1], new Vec3(0.75f, 0f, 0f)) < 1e-5f);
            Assert.InRange(PathMath.PathLength(part), 0.4999f, 0.5001f);
            Assert.Equal(line.Count, PathMath.SubPath(line, 0f, 1f).Count);
        }

        [Fact]
        public void TemplatesAddedLater_AreUsed()
        {
            var templates = new GestureTemplates();
            templates.AddTemplate(SpellBook.Thrust, GestureTemplates.Line(Vec3.Zero, new Vec3(0f, 0f, 0.3f), Vec3.Zero));
            var classifier = new GestureClassifier(templates);
            List<Vec3> circle = CirclePath(0, false);
            Assert.False(classifier.Classify(circle).Accepted);

            templates.AddTemplate(SpellBook.Circle, CirclePath(90, false));
            Classification c = classifier.Classify(circle);
            Assert.True(c.Accepted && c.Gesture == SpellBook.Circle, c.ToString());
        }
    }
}
