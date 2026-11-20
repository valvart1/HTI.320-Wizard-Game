using System.Collections.Generic;
using System.Linq;
using Wand.Gestures.Synthetic;
using Xunit.Abstractions;

namespace Wand.Gestures.Tests
{
    /// <summary>
    /// RecognizerOptions.SwipeFromRest (off by default; WandBridge --swipe-from-rest): a fast swipe up from the
    /// hanging arm that ends clearly above the head counts as a swipe up although a recorded arm raise (a "none"
    /// template) has the same shape. Every other movement from the hanging arm stays a quiet "getting ready".
    /// </summary>
    public class SwipeFromRestTests
    {
        private const int Trials = 30;
        private readonly ITestOutputHelper _output;

        public SwipeFromRestTests(ITestOutputHelper output) { _output = output; }

        /// <summary>The built-in templates plus one "none" template: the arm raised straight up from hanging to the chest.</summary>
        private static GestureTemplates WithArmRaise()
        {
            GestureTemplates templates = GestureTemplates.CreateDefault();
            templates.AddTemplate(GestureTemplates.NotASpell, new[] { new Vec3(0f, -0.82f, 0.30f), new Vec3(0f, -0.4f, 0.36f), new Vec3(0f, 0.05f, 0.4f) });
            return templates;
        }

        private static readonly GestureClassifier Default = new GestureClassifier(WithArmRaise(), new RecognizerOptions());
        private static readonly GestureClassifier On = new GestureClassifier(WithArmRaise(), new RecognizerOptions { SwipeFromRest = true });

        /// <summary>From the hanging arm straight up to <paramref name="endY"/> (game space y) in <paramref name="minSeconds"/>-<paramref name="maxSeconds"/>.</summary>
        private static List<WandPose> UpFromRest(int seed, double endY, double minSeconds, double maxSeconds)
        {
            var synth = new GestureSynth(seed);
            var hanging = new Vec3(0.15f, (float)synth.Uniform(-0.86, -0.72), (float)synth.Uniform(0.25, 0.35));
            synth.StartAt(hanging).Idle(synth.Uniform(0.5, 1.0));
            var top = new Vec3((float)synth.Uniform(0.0, 0.1), (float)endY, (float)synth.Uniform(0.4, 0.5));
            return synth.Move(top - hanging, synth.Uniform(minSeconds, maxSeconds)).Idle(1.5).ToList();
        }

        private static int Swipes(GestureClassifier classifier, List<WandPose> poses)
        {
            List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(classifier), poses);
            Assert.Null(TestUtil.CheckPairing(events));
            Assert.DoesNotContain(events, e => e.Kind == GestureEventKind.Recognized && e.Gesture != SpellBook.SwipeUp);
            return events.Count(e => e.Kind == GestureEventKind.Recognized);
        }

        [Fact]
        public void IsOffByDefault()
        {
            Assert.False(new RecognizerOptions().SwipeFromRest);
        }

        [Fact]
        public void FastSwipeFromTheHangingArmAboveTheHead_CountsOnlyWithTheOption()
        {
            int byDefault = 0, withOption = 0;
            for (int i = 0; i < Trials; i++)
            {
                List<WandPose> poses = UpFromRest(96000 + i, 0.5, 0.4, 0.7);
                byDefault += Swipes(Default, poses);
                withOption += Swipes(On, poses);
            }
            _output.WriteLine($"fast swipe from the hanging arm to y +0.5: {byDefault}/{Trials} by default, {withOption}/{Trials} with the option");
            Assert.True(byDefault <= Trials / 10, "the arm-raise template should veto it without the option");
            Assert.True(withOption >= Trials * 9 / 10, $"only {withOption}/{Trials} with the option");
        }

        [Theory]
        [InlineData(0.05, 0.4, 0.7)]  // a fast arm raise to the chest
        [InlineData(0.25, 0.4, 0.7)]  // a fast raise to the face: not above the head
        [InlineData(0.5, 2.6, 3.4)]   // slowly above the head (stretching; its slow start may even end up above the rest pose)
        public void OtherRaisesFromTheHangingArm_StayQuietWithTheOption(double endY, double minSeconds, double maxSeconds)
        {
            int swipes = 0;
            for (int i = 0; i < Trials; i++)
                swipes += Swipes(On, UpFromRest(97000 + i, endY, minSeconds, maxSeconds));
            _output.WriteLine($"up to y {endY} in {minSeconds}-{maxSeconds} s with the option: {swipes}/{Trials} swipes");
            Assert.Equal(0, swipes);
        }
    }
}
