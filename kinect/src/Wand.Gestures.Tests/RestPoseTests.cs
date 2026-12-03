using System;
using System.Collections.Generic;
using System.Linq;
using Wand.Gestures.Synthetic;
using Xunit.Abstractions;

namespace Wand.Gestures.Tests
{
    /// <summary>
    /// Getting ready (RecognizerOptions.RestPoseMaxY): a movement that starts with the arm hanging, such as
    /// raising the wand into position in front of the chest, is not a spell. It sends no cast_start, and no
    /// cast_fail either. In the real recordings (kinect/recordings/real) 3 of 10 arm raises used to flash
    /// cast_start + cast_fail. A spell the arm is raised straight into still counts (cast_start and spell
    /// then come together), so spells keep working for players who do not pause in front of the chest.
    /// </summary>
    public class RestPoseTests
    {
        private const int Trials = 40;
        private static readonly GestureClassifier SharedClassifier = new GestureClassifier(GestureTemplates.CreateDefault(), new RecognizerOptions());
        private static readonly GestureClassifier WithoutTheRule =
            new GestureClassifier(GestureTemplates.CreateDefault(), new RecognizerOptions { RestPoseMaxY = double.NaN });
        private readonly ITestOutputHelper _output;

        public RestPoseTests(ITestOutputHelper output) { _output = output; }

        /// <summary>The wand tip of a hanging arm (game space; the real recordings had y = -0.75 to -0.87).</summary>
        private static Vec3 Hanging(GestureSynth synth) =>
            new Vec3(0.2f, (float)synth.Uniform(-0.88, -0.72), (float)synth.Uniform(0.1, 0.25)) + synth.RandomOffset(0.03);

        /// <summary>
        /// The arm swings forward and up from hanging, the elbow bending, until the wand is in front of the
        /// chest, pointing at the screen: the tip goes around the shoulder, ending 0.6-0.75 m from it at
        /// 55-70 degrees from straight down (y about -0.35 m, z about 0.6 m, like the starts of the real
        /// circles). 0.5-1.0 s.
        /// </summary>
        private static GestureSynth RaiseArm(GestureSynth synth) => RaiseArm(synth, 0.6, 0.75, 55, 70);

        /// <summary>
        /// Raises the arm in an arc around the shoulder (side view): the tip ends <paramref name="minRadius"/>-
        /// <paramref name="maxRadius"/> m from the shoulder, <paramref name="minDegrees"/>-<paramref name="maxDegrees"/>
        /// from straight down (90 = straight forward).
        /// </summary>
        private static GestureSynth RaiseArm(GestureSynth synth, double minRadius, double maxRadius, double minDegrees, double maxDegrees)
        {
            Vec3 shoulder = new Vec3(0.18f, -0.05f, 0f);
            Vec3 from = synth.Position - shoulder;
            double startRadius = Math.Sqrt(from.Y * from.Y + from.Z * from.Z);
            double startAngle = Math.Atan2(from.Z, -from.Y); // 0 = straight down
            double endRadius = synth.Uniform(minRadius, maxRadius);
            double endAngle = synth.Uniform(minDegrees, maxDegrees) * Math.PI / 180;
            float endX = (float)synth.Uniform(-0.1, 0.05);
            var path = new List<Vec3>();
            for (int i = 0; i <= 20; i++)
            {
                double s = i / 20.0;
                double r = startRadius + (endRadius - startRadius) * s;
                double a = startAngle + (endAngle - startAngle) * s;
                var point = new Vec3(from.X + endX * (float)s, (float)(-r * Math.Cos(a)), (float)(r * Math.Sin(a)));
                path.Add(point - from);
            }
            return synth.MoveAlong(path, synth.Uniform(0.5, 1.0));
        }

        private static List<WandPose> ArmRaise(int seed)
        {
            var synth = new GestureSynth(seed);
            synth.StartAt(Hanging(synth)).Idle(synth.Uniform(0.5, 1.0));
            return RaiseArm(synth).Idle(synth.Uniform(1.2, 2.0)).ToList();
        }

        /// <summary>A spell's CastStarted is sent together with its result (same Update), i.e. it was quiet.</summary>
        private static bool AnnouncedTogether(List<GestureEvent> events) =>
            events.Where(e => e.Kind == GestureEventKind.CastStarted)
                  .All(start => events.Any(e => e.Kind == GestureEventKind.Recognized && e.Time == start.Time));

        [Fact]
        public void RaisingTheArmIntoPosition_SendsNoCastStartAndNoCastFail()
        {
            int silent = 0, spells = 0, oldStyleFails = 0;
            for (int i = 0; i < Trials; i++)
            {
                List<WandPose> poses = ArmRaise(71000 + i);
                Assert.True(poses[0].Position.Y < new RecognizerOptions().RestPoseMaxY, "the raise must start in the rest pose");

                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), poses);
                Assert.Null(TestUtil.CheckPairing(events));
                Assert.DoesNotContain(events, e => e.Kind == GestureEventKind.Failed);
                Assert.True(AnnouncedTogether(events), "getting ready must not be announced while it happens");
                if (events.Count == 0)
                    silent++;
                spells += events.Count(e => e.Kind == GestureEventKind.Recognized);

                // Without the rule the raise is an ordinary cast (this is what the rule fixes).
                oldStyleFails += TestUtil.Run(new TemplateGestureRecognizer(WithoutTheRule), poses).Count(e => e.Kind == GestureEventKind.Failed);
            }
            _output.WriteLine($"arm raises: {silent}/{Trials} sent nothing, {spells} became a spell; without the rule {oldStyleFails} cast_fail");
            Assert.True(silent >= Trials * 3 / 4, $"only {silent}/{Trials} arm raises sent nothing");
            Assert.True(oldStyleFails >= Trials / 2, "the test does not test the rest-pose rule");
        }

        [Fact]
        public void RaisingTheArmStraightUp_IsAtMostAQuietSwipeUp()
        {
            // Raised high in front of the face (the tip ends level with the shoulders), the raise has the
            // shape of a swipe up, and the classifier cannot tell the two apart (in the real "raise"
            // recording 2 of 7 raises became a swipe up). It may still become a levitate spell, but it never
            // flashes cast_start + cast_fail, and cast_start only comes together with the spell.
            int silent = 0, swipes = 0;
            for (int i = 0; i < Trials; i++)
            {
                var synth = new GestureSynth(75000 + i);
                synth.StartAt(Hanging(synth)).Idle(synth.Uniform(0.5, 1.0));
                List<WandPose> poses = RaiseArm(synth, 0.38, 0.48, 75, 95).Idle(1.5).ToList();

                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), poses);
                Assert.Null(TestUtil.CheckPairing(events));
                Assert.DoesNotContain(events, e => e.Kind == GestureEventKind.Failed);
                Assert.DoesNotContain(events, e => e.Kind == GestureEventKind.Recognized && e.Gesture != SpellBook.SwipeUp);
                Assert.True(AnnouncedTogether(events), "getting ready must not be announced while it happens");
                if (events.Count == 0)
                    silent++;
                swipes += events.Count(e => e.Kind == GestureEventKind.Recognized);
            }
            _output.WriteLine($"arm raised straight up: {swipes}/{Trials} swipe up, {silent}/{Trials} sent nothing");
        }

        [Fact]
        public void RaiseAndLowerRightAway_SendsNothing()
        {
            int silent = 0;
            for (int i = 0; i < Trials; i++)
            {
                var synth = new GestureSynth(72000 + i);
                Vec3 hanging = Hanging(synth);
                synth.StartAt(hanging).Idle(synth.Uniform(0.5, 1.0));
                RaiseArm(synth).Idle(synth.Uniform(0.2, 0.6));
                // Lowering the arm starts in front of the chest, so it is no rest-pose movement; it is quiet
                // because getting ready counts as a cast for the follow-through rule.
                synth.Move(hanging - synth.Position, synth.Uniform(0.5, 0.9)).Idle(1.0);

                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), synth.ToList());
                Assert.Null(TestUtil.CheckPairing(events));
                Assert.DoesNotContain(events, e => e.Kind == GestureEventKind.Failed);
                if (events.Count == 0)
                    silent++;
            }
            _output.WriteLine($"raise and lower: {silent}/{Trials} sent nothing");
            Assert.True(silent >= Trials * 3 / 4, $"only {silent}/{Trials} sent nothing");
        }

        [Theory]
        [InlineData(SpellBook.Thrust)]
        [InlineData(SpellBook.Circle)]
        [InlineData(SpellBook.Zigzag)]
        [InlineData(SpellBook.SwipeUp)]
        public void SpellAfterGettingReady_IsRecognized(string gesture)
        {
            int recognized = 0;
            for (int i = 0; i < Trials; i++)
            {
                var synth = new GestureSynth(73000 + 100 * gesture.Length + i);
                synth.StartAt(Hanging(synth)).Idle(synth.Uniform(0.5, 1.0));
                RaiseArm(synth).Idle(synth.Uniform(0.3, 1.5));
                GestureShape shape = synth.RandomShape(gesture);
                shape.Duration = TestUtil.TrialDuration(synth, shape);
                synth.Perform(shape).Idle(1.0);

                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), synth.ToList());
                Assert.Null(TestUtil.CheckPairing(events));
                List<GestureEvent> spells = events.Where(e => e.Kind == GestureEventKind.Recognized).ToList();
                if (spells.Count > 0 && spells.Last().Gesture == gesture)
                    recognized++;
            }
            _output.WriteLine($"get ready, then {gesture}: {recognized}/{Trials} recognized");
            Assert.True(recognized >= Trials * 9 / 10, $"{gesture}: only {recognized}/{Trials}");
        }

        [Theory]
        [InlineData(SpellBook.Thrust)]
        [InlineData(SpellBook.Zigzag)]
        public void SpellFromTheChest_IsAnnouncedWhileItIsDrawn(string gesture)
        {
            // Started just above the rest-pose limit: an ordinary cast, announced before its result.
            int announced = 0;
            for (int i = 0; i < Trials; i++)
            {
                var synth = new GestureSynth(74000 + 100 * gesture.Length + i);
                synth.StartAt(new Vec3(0.15f, (float)new RecognizerOptions().RestPoseMaxY + 0.12f, 0.35f)).Idle(1.0);
                GestureShape shape = synth.RandomShape(gesture);
                shape.Duration = TestUtil.TrialDuration(synth, shape);
                List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(SharedClassifier), synth.Perform(shape).Idle(1.0).ToList());
                Assert.Null(TestUtil.CheckPairing(events));
                if (events.Count == 2 && events[1].Gesture == gesture && events[1].Time - events[0].Time > 0.05)
                    announced++;
            }
            _output.WriteLine($"{gesture} from the chest: {announced}/{Trials} announced before the spell");
            Assert.True(announced >= Trials * 9 / 10, $"{gesture}: only {announced}/{Trials}");
        }
    }
}
