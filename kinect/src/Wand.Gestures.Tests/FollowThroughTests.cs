using System.Collections.Generic;
using System.Linq;
using Wand.Gestures.Synthetic;
using Xunit.Abstractions;

namespace Wand.Gestures.Tests
{
    /// <summary>
    /// Real players raise the arm into position before a gesture and bring it back afterwards (see the
    /// real recordings in kinect/recordings/real). The movement right after a cast is a "quiet" cast
    /// (RecognizerOptions.FollowThroughTime): reported only if it is a spell, so bringing the arm back
    /// flashes neither cast_start nor cast_fail.
    /// </summary>
    public class FollowThroughTests
    {
        private const int Trials = 40;
        private static readonly GestureClassifier SharedClassifier = new GestureClassifier(GestureTemplates.CreateDefault(), new RecognizerOptions());
        private readonly ITestOutputHelper _output;

        public FollowThroughTests(ITestOutputHelper output) { _output = output; }

        private static GestureShape Shape(GestureSynth synth, string gesture)
        {
            GestureShape shape = synth.RandomShape(gesture);
            shape.Duration = TestUtil.TrialDuration(synth, shape);
            return shape;
        }

        /// <summary>
        /// Rest, a gesture, a short hold, the arm brought back, rest. After a thrust or a swipe up the wand
        /// goes straight back to where it started; after a circle or a zigzag the arm is lowered (as in
        /// the real recordings: going "back" up after a zigzag would be a swipe up).
        /// </summary>
        private static List<WandPose> GestureAndReturn(string gesture, int seed)
        {
            var synth = new GestureSynth(seed);
            synth.StartAt(GestureSynth.DefaultRestPosition + synth.RandomOffset(0.1)).Idle(synth.Uniform(0.5, 1.0));
            Vec3 start = synth.Position;
            synth.Perform(Shape(synth, gesture)).Idle(synth.Uniform(0.2, 0.5));
            Vec3 back = gesture == SpellBook.Thrust || gesture == SpellBook.SwipeUp
                ? start - synth.Position
                : new Vec3(0f, (float)-synth.Uniform(0.3, 0.45), (float)-synth.Uniform(0.1, 0.2));
            return synth.Move(back, synth.Uniform(0.4, 0.8)).Idle(1.0).ToList();
        }

        [Theory]
        [InlineData(SpellBook.SwipeUp)]
        [InlineData(SpellBook.Thrust)]
        [InlineData(SpellBook.Zigzag)]
        [InlineData(SpellBook.Circle)]
        public void ArmBroughtBackAfterASpell_ProducesNoEvents(string gesture)
        {
            int clean = 0, oldStyleEvents = 0;
            // Also without the rest-pose rule: lowering the arm after a big zigzag can start below its limit. And
            // without the return rule, which also makes the way back after a thrust or a swipe up quiet.
            var withoutFollowThrough = new GestureClassifier(GestureTemplates.CreateDefault(),
                new RecognizerOptions { FollowThroughTime = 0, RestPoseMaxY = double.NaN, ReturnTime = 0 });
            for (int i = 0; i < Trials; i++)
            {
                List<WandPose> poses = GestureAndReturn(gesture, 61000 + i);
                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), poses);
                Assert.Null(TestUtil.CheckPairing(events));
                Assert.DoesNotContain(events, e => e.Kind == GestureEventKind.Recognized && e.Gesture != gesture);
                if (events.Count == 2 && events[1].Kind == GestureEventKind.Recognized)
                    clean++;
                // Without the follow-through rule the way back is a cast of its own (that is what it fixes).
                oldStyleEvents += TestUtil.Run(new TemplateGestureRecognizer(withoutFollowThrough), poses).Count - 2;
            }
            _output.WriteLine($"{gesture} and back: {clean}/{Trials} only cast_start + spell; without the rule {oldStyleEvents} more events");
            Assert.True(clean >= Trials * 9 / 10, $"{gesture}: only {clean}/{Trials} without extra events");
            Assert.True(oldStyleEvents >= Trials, "the test does not test the follow-through rule");
        }

        [Fact]
        public void QuickSecondSpell_IsRecognized_CastStartComesWithTheSpell()
        {
            int together = 0;
            for (int i = 0; i < Trials; i++)
            {
                var synth = new GestureSynth(62000 + i);
                synth.Idle(1.0).Perform(Shape(synth, SpellBook.Thrust)).Idle(0.4).Perform(Shape(synth, SpellBook.Circle)).Idle(1.0);
                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), synth.ToList());
                Assert.Null(TestUtil.CheckPairing(events));
                Assert.DoesNotContain(events, e => e.Kind == GestureEventKind.Recognized && e.Gesture != SpellBook.Thrust && e.Gesture != SpellBook.Circle);
                if (events.Count == 4 && events[1].Gesture == SpellBook.Thrust && events[3].Gesture == SpellBook.Circle)
                {
                    Assert.True(events[1].Time - events[0].Time > 0.1, "after a rest the cast is announced while it is drawn");
                    Assert.Equal(events[2].Time, events[3].Time); // quiet: announced together with the spell
                    together++;
                }
            }
            _output.WriteLine($"thrust, 0.4 s, circle: {together}/{Trials} both recognized");
            Assert.True(together >= Trials * 9 / 10, $"only {together}/{Trials}");
        }

        [Fact]
        public void AfterARest_TheNextCastIsAnnouncedAgain()
        {
            var synth = new GestureSynth(63000);
            synth.Idle(1.0).Perform(Shape(synth, SpellBook.Thrust)).Idle(new RecognizerOptions().FollowThroughTime + 0.5);
            synth.Perform(Shape(synth, SpellBook.SwipeUp)).Idle(1.0);
            List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), synth.ToList());
            Assert.Equal(new[] { GestureEventKind.CastStarted, GestureEventKind.Recognized, GestureEventKind.CastStarted, GestureEventKind.Recognized },
                events.Select(e => e.Kind));
            Assert.True(events[3].Time - events[2].Time > 0.1);
        }

        [Fact]
        public void ResetDuringAQuietCast_OwesNoResult()
        {
            List<WandPose> poses = GestureAndReturn(SpellBook.SwipeUp, 64000);
            var recognizer = new TemplateGestureRecognizer(SharedClassifier);
            var events = new List<GestureEvent>();
            bool reset = false;
            foreach (WandPose pose in poses)
            {
                events.AddRange(recognizer.Update(pose));
                if (!reset && events.Any(e => e.Kind == GestureEventKind.Recognized) && recognizer.Segmenter.IsCasting)
                {
                    Assert.False(recognizer.IsCasting); // the way back is quiet: nothing was announced
                    recognizer.Reset();
                    reset = true;
                }
            }
            Assert.True(reset);
            Assert.Equal(new[] { GestureEventKind.CastStarted, GestureEventKind.Recognized }, events.Select(e => e.Kind));
        }
    }
}
