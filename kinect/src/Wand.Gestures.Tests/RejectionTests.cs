using System.Collections.Generic;
using System.Linq;
using Xunit.Abstractions;

namespace Wand.Gestures.Tests
{
    /// <summary>Things that are not spells must not become spells; borderline strokes go to the closer gesture.</summary>
    public class RejectionTests
    {
        private const int Trials = 100;
        private static readonly GestureClassifier SharedClassifier = new GestureClassifier(GestureTemplates.CreateDefault(), new RecognizerOptions());
        private readonly ITestOutputHelper _output;

        public RejectionTests(ITestOutputHelper output) { _output = output; }

        [Theory]
        [InlineData(NonGestures.Diagonal)]
        [InlineData(NonGestures.SwipeDown)]
        [InlineData(NonGestures.Sideways)]
        [InlineData(NonGestures.PullBack)]
        [InlineData(NonGestures.ZigzagUp)]
        [InlineData(NonGestures.FlatCircle)]
        public void NonGestureMovements_AreNotRecognized(string kind)
        {
            var outcomes = new Dictionary<string, int>();
            for (int i = 0; i < Trials; i++)
            {
                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), NonGestures.Make(kind, 5000 + i));
                Assert.Null(TestUtil.CheckPairing(events));
                string outcome = TestUtil.Outcome(events);
                outcomes[outcome] = outcomes.TryGetValue(outcome, out int n) ? n + 1 : 1;
            }
            _output.WriteLine(kind + ": " + string.Join(" ", outcomes.Select(p => p.Key + "=" + p.Value)));
            int accepted = outcomes.Where(p => TestUtil.AllGestures.Contains(p.Key)).Sum(p => p.Value);
            Assert.True(accepted <= Trials / 20, $"{kind}: {accepted}/{Trials} accepted as a spell (max 5%)");
        }

        [Fact]
        public void RandomScribbles_AreRarelyRecognized()
        {
            int accepted = 0;
            for (int i = 0; i < Trials; i++)
            {
                string outcome = TestUtil.Outcome(TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), NonGestures.Make(NonGestures.Scribble, 6000 + i)));
                if (TestUtil.AllGestures.Contains(outcome))
                    accepted++;
            }
            _output.WriteLine($"scribbles accepted: {accepted}/{Trials}");
            Assert.True(accepted <= Trials / 10, $"{accepted}/{Trials} random scribbles accepted as a spell (max 10%)");
        }

        /// <summary>
        /// Straight strokes up to ~25 degrees off the thrust (+z) axis or ~20 degrees off the swipe (+y) axis
        /// still count. (Until the tuning on real recordings this was 25 degrees for the swipe too. But a
        /// real player raised the arm to the upper left before every zigzag, about 25 degrees off vertical,
        /// and that must not be a levitate: see RecognizerOptions.TiltToleranceDegrees.)
        /// </summary>
        [Theory]
        [InlineData(0, SpellBook.Thrust)]
        [InlineData(10, SpellBook.Thrust)]
        [InlineData(20, SpellBook.Thrust)]
        [InlineData(25, SpellBook.Thrust)]
        [InlineData(70, SpellBook.SwipeUp)]
        [InlineData(80, SpellBook.SwipeUp)]
        [InlineData(90, SpellBook.SwipeUp)]
        public void SlightlyTiltedStrokes_GoToTheCloserGesture(double degreesFromForward, string expected)
        {
            int correct = 0;
            var wrongSpell = new List<string>();
            for (int i = 0; i < Trials; i++)
            {
                string outcome = TestUtil.Outcome(TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), NonGestures.TiltedStroke(degreesFromForward, 7000 + i)));
                if (outcome == expected) correct++;
                else if (TestUtil.AllGestures.Contains(outcome)) wrongSpell.Add(outcome);
            }
            _output.WriteLine($"{degreesFromForward} degrees: {correct}/{Trials} {expected}, wrong spell: {wrongSpell.Count}");
            Assert.Empty(wrongSpell);
            Assert.True(correct >= Trials * 9 / 10, $"{degreesFromForward} degrees: only {correct}/{Trials} recognized as {expected}");
        }

        /// <summary>Strokes clearly between thrust and swipe up are ambiguous and must be rejected.</summary>
        [Theory]
        [InlineData(37)]
        [InlineData(45)]
        [InlineData(53)]
        public void StrokesBetweenThrustAndSwipe_AreRejected(double degreesFromForward)
        {
            int accepted = 0;
            for (int i = 0; i < Trials; i++)
            {
                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), NonGestures.TiltedStroke(degreesFromForward, 7500 + i));
                if (events.Any(e => e.Kind == GestureEventKind.Recognized))
                    accepted++;
            }
            _output.WriteLine($"{degreesFromForward} degrees: {accepted}/{Trials} accepted");
            Assert.True(accepted <= Trials / 20, $"{degreesFromForward} degrees: {accepted}/{Trials} accepted as a spell");
        }

        [Fact]
        public void SloppyDiagonal_BetweenThrustAndSwipe_IsRejectedWithABestGuess()
        {
            for (int i = 0; i < 20; i++)
            {
                var recognizer = new TemplateGestureRecognizer(SharedClassifier);
                List<GestureEvent> events = TestUtil.Run(recognizer, NonGestures.TiltedStroke(45, 8000 + i));
                Assert.Equal(new[] { GestureEventKind.CastStarted, GestureEventKind.Failed }, events.Select(e => e.Kind));
                GestureEvent failed = events[1];
                Assert.Equal("unrecognized", failed.Reason);
                Assert.Contains(failed.Gesture, new[] { SpellBook.Thrust, SpellBook.SwipeUp });
                Assert.InRange(failed.Confidence, 0f, 1f);
                Assert.True(failed.Duration > 0.1f);
                Assert.Equal("", failed.Spell);
            }
        }

        /// <summary>
        /// Game space uses the sensor's axes: a player at the side of the Kinect's view (up to ~35 degrees)
        /// who faces the screen thrusts at that angle. That is still a thrust; a mostly sideways stroke is not.
        /// </summary>
        [Theory]
        [InlineData(30, 0.9, 1.0)]
        [InlineData(35, 0.9, 1.0)]
        [InlineData(60, 0.0, 0.05)]
        [InlineData(75, 0.0, 0.05)]
        public void TurnedStrokes_ThrustFromTheSideOfTheView(double degreesFromForward, double minThrust, double maxAccepted)
        {
            int thrusts = 0, accepted = 0;
            for (int i = 0; i < Trials; i++)
            {
                string outcome = TestUtil.Outcome(TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), NonGestures.TurnedStroke(degreesFromForward * (i % 2 == 0 ? 1 : -1), 7700 + i)));
                if (outcome == SpellBook.Thrust) thrusts++;
                if (TestUtil.AllGestures.Contains(outcome)) accepted++;
            }
            _output.WriteLine($"turned {degreesFromForward} degrees: {thrusts}/{Trials} thrust, {accepted} accepted as any spell");
            Assert.True(thrusts >= minThrust * Trials && accepted <= maxAccepted * Trials,
                $"turned {degreesFromForward} degrees: {thrusts}/{Trials} thrust, {accepted} accepted");
        }

        /// <summary>
        /// Shapes are matched size-free, so a quick flick up of 13-17 cm (e.g. aiming the wand higher) or
        /// forward of 12.5-14 cm has the perfect shape of a swipe up or a thrust. It is too small to be meant
        /// as a spell (RecognizerOptions.MinSize: 22 and 17 cm): too_short.
        /// </summary>
        [Theory]
        [InlineData(SpellBook.SwipeUp, 0.13, 0.17)]
        [InlineData(SpellBook.Thrust, 0.125, 0.14)]
        public void SmallFlick_FailsTooShort(string shapeLike, double minLength, double maxLength)
        {
            Vec3 direction = shapeLike == SpellBook.SwipeUp ? Vec3.Up : Vec3.Forward;
            var noMinimum = new GestureClassifier(GestureTemplates.CreateDefault(), new RecognizerOptions { MinSize = null });
            int tooShort = 0, withoutMinimum = 0;
            for (int i = 0; i < 40; i++)
            {
                List<WandPose> poses = NonGestures.SmallFlick(direction, minLength, maxLength, 7900 + i);
                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), poses);
                Assert.Null(TestUtil.CheckPairing(events));
                Assert.DoesNotContain(events, e => e.Kind == GestureEventKind.Recognized);
                if (events.Any(e => e.Reason == "too_short" && e.Gesture == shapeLike))
                    tooShort++;
                if (TestUtil.Outcome(TestUtil.Run(new TemplateGestureRecognizer(noMinimum), poses)) == shapeLike)
                    withoutMinimum++;
            }
            _output.WriteLine($"{shapeLike}-shaped flicks: {tooShort}/40 too_short; without MinSize {withoutMinimum}/40 became the spell");
            Assert.True(tooShort >= 30, $"only {tooShort}/40 small flicks failed with too_short");
            Assert.True(withoutMinimum >= 30, $"without MinSize only {withoutMinimum}/40 small flicks matched {shapeLike}: the test does not test the size rule");
        }

        [Fact]
        public void ThrustPulledStraightBack_IsStillAThrust()
        {
            int correct = 0;
            for (int i = 0; i < Trials; i++)
            {
                if (TestUtil.Outcome(TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), NonGestures.ThrustWithPullBack(9000 + i))) == SpellBook.Thrust)
                    correct++;
            }
            _output.WriteLine($"thrust with pull back: {correct}/{Trials}");
            Assert.True(correct >= Trials * 9 / 10, $"only {correct}/{Trials} thrusts with pull back recognized");
        }
    }
}
