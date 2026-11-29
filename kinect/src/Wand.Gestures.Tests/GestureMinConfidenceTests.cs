using System;
using System.Collections.Generic;
using System.Linq;
using Xunit.Abstractions;

namespace Wand.Gestures.Tests
{
    /// <summary>
    /// RecognizerOptions.GestureMinConfidence: with "none" templates (as in the shipped template file) a gesture may have
    /// its own minimum confidence. By default the zigzag and the swipe up are accepted from 0.58 (real ones kept landing
    /// at 0.59-0.64), the thrust and the circle from MinConfidence (0.65). Without "none" templates MinConfidence applies
    /// to every gesture.
    /// </summary>
    public class GestureMinConfidenceTests
    {
        private readonly ITestOutputHelper _output;

        public GestureMinConfidenceTests(ITestOutputHelper output) { _output = output; }

        /// <summary>
        /// The built-in templates plus one "none" template that resembles neither probe below (a flat loop in the floor
        /// plane), so the classifier works as with "none" templates without them vetoing anything here.
        /// </summary>
        private static GestureTemplates WithNegative()
        {
            GestureTemplates templates = GestureTemplates.CreateDefault();
            var loop = Enumerable.Range(0, 25)
                .Select(i => new Vec3(0.2f * (float)Math.Cos(Math.PI * 2 * i / 24), -0.3f, 0.4f + 0.2f * (float)Math.Sin(Math.PI * 2 * i / 24)))
                .ToList();
            templates.AddTemplate(GestureTemplates.NotASpell, loop);
            return templates;
        }

        [Fact]
        public void Defaults_TheFourSpellsFrom050_OthersFromMinConfidence()
        {
            var options = new RecognizerOptions();
            Assert.Equal(0.65f, options.MinConfidence);
            Assert.Equal(0.50f, options.MinConfidenceFor(SpellBook.Zigzag));
            Assert.Equal(0.50f, options.MinConfidenceFor(SpellBook.SwipeUp));
            Assert.Equal(0.50f, options.MinConfidenceFor(SpellBook.Thrust));
            Assert.Equal(0.50f, options.MinConfidenceFor(SpellBook.Circle));
            Assert.Equal(0.65f, options.MinConfidenceFor("other"));
            Assert.Equal(0.65f, options.MinConfidenceFor(null));
            Assert.Equal(0.65f, new RecognizerOptions { GestureMinConfidence = null }.MinConfidenceFor(SpellBook.Zigzag));
        }

        /// <summary>
        /// The same wobbly zigzag (confidence 0.59-0.64) is a zigzag with the default options and "none" templates, and
        /// no spell when the zigzag has no minimum of its own or when there are no "none" templates. Trimming is off so
        /// that only the minimum decides.
        /// </summary>
        [Fact]
        public void AZigzagJustBelowMinConfidence_IsAcceptedWithItsOwnMinimum_OnlyWithNoneTemplates()
        {
            List<Vec3> path = Wobbly(GestureTemplates.Zigzag(0.3f, 0.5f, 3), new Vec3(0f, 0f, 1f), SpellBook.Zigzag, out Classification probe);
            _output.WriteLine("probe: " + probe);

            Classification withOwn = Classify(WithNegative(), path, new RecognizerOptions { MaxTrim = 0 });
            Classification without = Classify(WithNegative(), path, new RecognizerOptions { MaxTrim = 0, GestureMinConfidence = new Dictionary<string, float>() });
            Classification noNegatives = Classify(GestureTemplates.CreateDefault(), path, new RecognizerOptions { MaxTrim = 0 });
            Assert.True(withOwn.Accepted && withOwn.Gesture == SpellBook.Zigzag, withOwn.ToString());
            Assert.False(without.Accepted, without.ToString());
            Assert.Equal(SpellBook.Zigzag, without.Gesture);
            Assert.False(noNegatives.Accepted, noNegatives.ToString());
            Assert.Equal(SpellBook.Zigzag, noNegatives.Gesture);
        }

        /// <summary>A thrust with the same confidence is still rejected: the lower minimum is only the zigzag's and the swipe up's.</summary>
        [Fact]
        public void OtherGestures_KeepMinConfidence()
        {
            List<Vec3> line = Enumerable.Range(0, 31).Select(i => new Vec3(0.2f, -0.1f, 0.1f + 0.35f * i / 30f)).ToList();
            List<Vec3> path = Wobbly(line, new Vec3(1f, 0f, 0f), SpellBook.Thrust, out Classification probe);
            _output.WriteLine("probe: " + probe);

            // Without a minimum of its own (the four spells all have one since 29 Nov), MinConfidence decides.
            var noOwn = new RecognizerOptions { MaxTrim = 0, GestureMinConfidence = new Dictionary<string, float>() };
            Classification c = Classify(WithNegative(), path, noOwn);
            Assert.Equal(SpellBook.Thrust, c.Gesture);
            Assert.False(c.Accepted, c.ToString());
        }

        private static Classification Classify(GestureTemplates templates, IReadOnlyList<Vec3> path, RecognizerOptions options) =>
            new GestureClassifier(templates, options).Classify(path);

        /// <summary>
        /// <paramref name="clean"/> with a wobble along <paramref name="axis"/> just strong enough that the templates of
        /// <see cref="WithNegative"/> rate it <paramref name="gesture"/> at 0.59-0.64, clearly ahead of the next gesture
        /// and of the "none" template (probed with every minimum at 0, no trimming).
        /// </summary>
        private static List<Vec3> Wobbly(IReadOnlyList<Vec3> clean, Vec3 axis, string gesture, out Classification probe)
        {
            List<Vec3> dense = PathMath.Resample(clean, 120).ToList();
            var probeOptions = new RecognizerOptions { MinConfidence = 0, MaxTrim = 0, GestureMinConfidence = new Dictionary<string, float>() };
            var classifier = new GestureClassifier(WithNegative(), probeOptions);
            for (int step = 1; step <= 200; step++)
            {
                float amplitude = 0.002f * step;
                List<Vec3> path = dense.Select((p, i) => p + axis * (amplitude * (float)Math.Sin(2 * Math.PI * 6 * i / (dense.Count - 1)))).ToList();
                probe = classifier.Classify(path);
                if (probe.Gesture == gesture && probe.Accepted && probe.Confidence >= 0.59f && probe.Confidence <= 0.64f)
                    return path; // Accepted with every minimum at 0: the margin and the reject margin hold
            }
            throw new InvalidOperationException("no wobble gives " + gesture + " a confidence of 0.59-0.64");
        }
    }
}
