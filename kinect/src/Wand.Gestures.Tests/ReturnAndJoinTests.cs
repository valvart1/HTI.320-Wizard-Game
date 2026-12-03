using System;
using System.Collections.Generic;
using System.Linq;
using Wand.Gestures.Synthetic;
using Xunit.Abstractions;

namespace Wand.Gestures.Tests
{
    /// <summary>
    /// Two rules for how a real player moves between spells (kinect/ml/data, session 3: a paper wand):
    /// <list type="bullet">
    /// <item>Return strokes (RecognizerOptions.ReturnTime): the player holds the wand still for 1-2 s after a thrust
    /// or a swipe up and then brings it back. That way back is quiet: nothing is sent unless it is a spell.</item>
    /// <item>Joins (RecognizerOptions.JoinGap): a zigzag drawn with a short stop at each corner arrives as several
    /// movements; joined, they are a zigzag.</item>
    /// </list>
    /// </summary>
    public class ReturnAndJoinTests
    {
        private const int Trials = 40;
        private static readonly GestureClassifier SharedClassifier = new GestureClassifier(GestureTemplates.CreateDefault(), new RecognizerOptions());
        private readonly ITestOutputHelper _output;

        public ReturnAndJoinTests(ITestOutputHelper output) { _output = output; }

        private static GestureShape Shape(GestureSynth synth, string gesture)
        {
            GestureShape shape = synth.RandomShape(gesture);
            shape.Duration = TestUtil.TrialDuration(synth, shape);
            return shape;
        }

        /// <summary>From the chest: a gesture, held still for longer than the follow-through time, then straight back.</summary>
        private static List<WandPose> HeldThenBroughtBack(string gesture, int seed)
        {
            var synth = new GestureSynth(seed);
            synth.StartAt(GestureSynth.DefaultRestPosition + synth.RandomOffset(0.1)).Idle(synth.Uniform(0.5, 1.0));
            Vec3 start = synth.Position;
            synth.Perform(Shape(synth, gesture)).Idle(synth.Uniform(1.3, 2.5));
            return synth.Move(start - synth.Position, synth.Uniform(0.5, 0.9)).Idle(1.0).ToList();
        }

        [Theory]
        [InlineData(SpellBook.Thrust)]
        [InlineData(SpellBook.SwipeUp)]
        public void SpellHeldThenBroughtBack_TheWayBackSendsNothing(string gesture)
        {
            var withoutTheRule = new GestureClassifier(GestureTemplates.CreateDefault(), new RecognizerOptions { ReturnTime = 0 });
            int clean = 0, oldStyleEvents = 0;
            for (int i = 0; i < Trials; i++)
            {
                List<WandPose> poses = HeldThenBroughtBack(gesture, 91000 + 100 * gesture.Length + i);
                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), poses);
                Assert.Null(TestUtil.CheckPairing(events));
                Assert.DoesNotContain(events, e => e.Kind == GestureEventKind.Recognized && e.Gesture != gesture);
                if (events.Count == 2 && events[1].Kind == GestureEventKind.Recognized)
                    clean++;
                // Without the rule the way back is announced and fails (that is what the rule fixes).
                oldStyleEvents += TestUtil.Run(new TemplateGestureRecognizer(withoutTheRule), poses).Count - 2;
            }
            _output.WriteLine($"{gesture}, held, back: {clean}/{Trials} only cast_start + spell; without the rule {oldStyleEvents} more events");
            Assert.True(clean >= Trials * 9 / 10, $"{gesture}: only {clean}/{Trials} without extra events");
            Assert.True(oldStyleEvents >= Trials, "the test does not test the return rule");
        }

        [Fact]
        public void AfterASilentReturn_TheNextThrustIsAnnouncedWhileItIsDrawn()
        {
            // The way back is no cast to go back from: the next thrust (the opposite way of the return) is an
            // ordinary cast again once the follow-through time has passed.
            int announced = 0;
            for (int i = 0; i < Trials; i++)
            {
                var synth = new GestureSynth(92000 + i);
                synth.StartAt(GestureSynth.DefaultRestPosition + synth.RandomOffset(0.1)).Idle(1.0);
                Vec3 start = synth.Position;
                synth.Perform(Shape(synth, SpellBook.Thrust)).Idle(synth.Uniform(1.3, 2.0));
                synth.Move(start - synth.Position, synth.Uniform(0.5, 0.8)).Idle(synth.Uniform(1.3, 2.0));
                synth.Perform(Shape(synth, SpellBook.Thrust)).Idle(1.0);

                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), synth.ToList());
                Assert.Null(TestUtil.CheckPairing(events));
                if (events.Count == 4 && events.Count(e => e.Gesture == SpellBook.Thrust) == 2 && events[3].Time - events[2].Time > 0.05)
                    announced++;
            }
            _output.WriteLine($"thrust, back, thrust: {announced}/{Trials} with the second thrust announced while drawn");
            Assert.True(announced >= Trials * 9 / 10, $"only {announced}/{Trials}");
        }

        [Fact]
        public void AMovementThatDoesNotGoBack_IsAnnounced()
        {
            // After a thrust, held: a swipe up from where the thrust ended goes up, not back toward the body.
            int announced = 0;
            for (int i = 0; i < Trials; i++)
            {
                var synth = new GestureSynth(93000 + i);
                synth.StartAt(GestureSynth.DefaultRestPosition + synth.RandomOffset(0.1)).Idle(1.0);
                synth.Perform(Shape(synth, SpellBook.Thrust)).Idle(synth.Uniform(1.3, 2.0));
                synth.Perform(Shape(synth, SpellBook.SwipeUp)).Idle(1.0);

                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), synth.ToList());
                Assert.Null(TestUtil.CheckPairing(events));
                if (events.Count == 4 && events[3].Gesture == SpellBook.SwipeUp && events[3].Time - events[2].Time > 0.05)
                    announced++;
            }
            _output.WriteLine($"thrust, then swipe up: {announced}/{Trials} swipes announced while drawn");
            Assert.True(announced >= Trials * 9 / 10, $"only {announced}/{Trials}");
        }

        /// <summary>
        /// A zigzag going down (the built-in shape: corners alternately left and right), drawn leg by leg with a
        /// stop of <paramref name="minStop"/>-<paramref name="maxStop"/> s at every corner.
        /// </summary>
        private static List<WandPose> ZigzagWithStops(int seed, double minStop, double maxStop)
        {
            var synth = new GestureSynth(seed);
            synth.StartAt(GestureSynth.DefaultRestPosition + new Vec3(-0.2f, 0.25f, 0.2f) + synth.RandomOffset(0.05)).Idle(1.0);
            double width = synth.Uniform(0.35, 0.55), height = synth.Uniform(0.4, 0.55);
            int legs = synth.Random.Next(3, 5);
            float direction = synth.Random.Next(2) == 0 ? 1f : -1f; // first leg to the right or to the left
            for (int leg = 0; leg < legs; leg++)
            {
                var delta = new Vec3(direction * (float)width, -(float)(height / legs), (float)synth.Uniform(-0.03, 0.03));
                synth.Move(delta, synth.Uniform(0.35, 0.6));
                if (leg < legs - 1)
                    synth.Idle(synth.Uniform(minStop, maxStop));
                direction = -direction;
            }
            return synth.Idle(1.0).ToList();
        }

        [Fact]
        public void ZigzagWithAStopAtEachCorner_IsRecognized()
        {
            var withoutJoins = new GestureClassifier(GestureTemplates.CreateDefault(), new RecognizerOptions { JoinGap = 0 });
            int recognized = 0, oldStyle = 0;
            for (int i = 0; i < Trials; i++)
            {
                List<WandPose> poses = ZigzagWithStops(94000 + i, 0.2, 0.3);
                Assert.True(Segmenter.SegmentAll(poses).Count >= 2, "the stops must cut the zigzag into pieces");

                var recognizer = new TemplateGestureRecognizer(SharedClassifier);
                var events = new List<GestureEvent>();
                int joinedSpells = 0;
                foreach (WandPose pose in poses)
                {
                    IReadOnlyList<GestureEvent> now = recognizer.Update(pose);
                    events.AddRange(now);
                    if (now.Any(e => e.Kind == GestureEventKind.Recognized) && recognizer.LastSegmentPieces >= 2)
                        joinedSpells++;
                }
                Assert.Null(TestUtil.CheckPairing(events));
                Assert.DoesNotContain(events, e => e.Kind == GestureEventKind.Recognized && e.Gesture != SpellBook.Zigzag);
                if (events.Count(e => e.Kind == GestureEventKind.Recognized) == 1 && joinedSpells == 1)
                    recognized++;
                oldStyle += TestUtil.Run(new TemplateGestureRecognizer(withoutJoins), poses).Count(e => e.Kind == GestureEventKind.Recognized);
            }
            _output.WriteLine($"zigzag with stops at the corners: {recognized}/{Trials} recognized from the joined pieces; without joins {oldStyle}");
            Assert.True(recognized >= Trials * 9 / 10, $"only {recognized}/{Trials}");
            Assert.True(oldStyle <= Trials / 10, "the test does not test the joins");
        }

        [Fact]
        public void MovementsWithLongerPausesInBetween_AreNotJoined()
        {
            int spells = 0;
            for (int i = 0; i < Trials; i++)
            {
                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), ZigzagWithStops(95000 + i, 0.8, 1.2));
                Assert.Null(TestUtil.CheckPairing(events));
                spells += events.Count(e => e.Kind == GestureEventKind.Recognized);
            }
            _output.WriteLine($"zigzag legs 0.8-1.2 s apart: {spells} spells in {Trials} trials");
            Assert.Equal(0, spells);
        }

        [Fact]
        public void Join_FillsShortGapsLikeTheSegmenter()
        {
            var a = new GestureSegment(new[] { new Vec3(0, 0, 0), new Vec3(0.1f, 0, 0) }, new[] { 1.0, 1.0 + 1 / 30.0 });
            var b = new GestureSegment(new[] { new Vec3(0.4f, 0, 0), new Vec3(0.5f, 0, 0) }, new[] { 1.0 + 4 / 30.0, 1.0 + 5 / 30.0 });
            GestureSegment joined = GestureSegment.Join(new[] { a, b }, 1 / 30.0, 0.3);
            Assert.Equal(6, joined.Points.Count); // 0.1 s gap: 2 points filled in along the straight line
            Assert.Equal(0.2f, joined.Points[2].X, 4);
            Assert.Equal(0.3f, joined.Points[3].X, 4);
            Assert.Equal(1.0 + 2 / 30.0, joined.Times[2], 9);

            var far = new GestureSegment(new[] { new Vec3(1, 0, 0), new Vec3(1.1f, 0, 0) }, new[] { 2.0, 2.0 + 1 / 30.0 });
            Assert.Equal(4, GestureSegment.Join(new[] { a, far }, 1 / 30.0, 0.3).Points.Count); // longer than MaxFrameGap: no filling
            Assert.Throws<ArgumentException>(() => GestureSegment.Join(new[] { b, a }, 1 / 30.0, 0.3)); // not in time order
        }
    }
}
