using System;
using System.Collections.Generic;
using System.Linq;
using Wand.Gestures.Synthetic;
using Xunit.Abstractions;

namespace Wand.Gestures.Tests
{
    /// <summary>
    /// Adversarial review of the spell recognizer: realistic human variation, the WandEstimator's
    /// smoothing in front of it, a slow or faulty sensor (15 Hz, dropped frames, stalls), gestures
    /// back to back, everyday movements that must not cast, and the cast_start/result pairing.
    /// Every test prints what it measured (run with --logger "console;verbosity=detailed").
    /// A failing test here points at a real weakness; the assertion message has the numbers.
    /// <para>
    /// The test project does not reference Wand.Core, so <see cref="EstimatorSim"/> copies the part of
    /// WandEstimator that changes what the recognizer sees: the tip One Euro filter with its restart and
    /// hold rules and the glitch guard. PositionBeta 10 is both the library default
    /// (WandEstimatorOptions) and what WandBridge uses.
    /// </para>
    /// </summary>
    public class AdversarialTests
    {
        private const int Trials = 100;
        private static readonly GestureClassifier SharedClassifier =
            new GestureClassifier(GestureTemplates.CreateDefault(), new RecognizerOptions());
        private static readonly Vec3 XAxis = new Vec3(1f, 0f, 0f);
        private readonly ITestOutputHelper _output;

        public AdversarialTests(ITestOutputHelper output) { _output = output; }

        private static TemplateGestureRecognizer NewRecognizer() => new TemplateGestureRecognizer(SharedClassifier);

        // =================================================================== 1. the estimator's smoothing

        /// <summary>
        /// The standard randomized trials as the bridge would see them: raw, through the bridge's tip filter
        /// (beta 10), through the filter with joint-level noise (elbow/wrist/hand/hand tip jitter, which the
        /// 25 cm wand lever amplifies), and through the library default filter (anything that builds a
        /// WandEstimator with default options; beta 10 since the review, it was 1).
        /// </summary>
        [Theory]
        [InlineData("raw", 0.95)]
        [InlineData("bridge-filter", 0.95)]
        [InlineData("bridge-filter+joint-noise", 0.95)]
        [InlineData("library-default-filter", 0.95)]
        public void RandomGestures_ThroughTheEstimatorFilter(string pipeline, double minRate)
        {
            var problems = new List<string>();
            for (int g = 0; g < 4; g++)
            {
                string gesture = TestUtil.AllGestures[g];
                Tally tally = Measure($"{pipeline} {gesture}", gesture, Trials, i =>
                {
                    int seed = 31000 + 1000 * g + i;
                    return Pipeline(pipeline, Trial(gesture, seed, noise: TipNoiseFor(pipeline)), seed);
                });
                Check(tally, minRate, problems);
            }
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        }

        // =================================================================== 2. slow / faulty sensor

        /// <summary>
        /// At 30 Hz every gesture is recognized 98-100% of the time. At half the frame rate some loss is
        /// fair (zigzag corners fall between frames), but not the 70% zigzags get today.
        /// </summary>
        private const double HalfFrameRateMinRate = 0.85;

        /// <summary>The faulty Kinect delivered ~16 fps. Same trials at a steady 15 Hz.</summary>
        [Theory]
        [InlineData("raw")]
        [InlineData("bridge-filter")]
        public void RandomGestures_At15Hz(string pipeline)
        {
            var problems = new List<string>();
            for (int g = 0; g < 4; g++)
            {
                string gesture = TestUtil.AllGestures[g];
                Tally tally = Measure($"15 Hz {pipeline} {gesture}", gesture, Trials, i =>
                {
                    int seed = 32000 + 1000 * g + i;
                    return Pipeline(pipeline, Trial(gesture, seed, fps: 15), seed);
                });
                Check(tally, HalfFrameRateMinRate, problems);
            }
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        }

        /// <summary>30 Hz with ~45% of the frames randomly lost (at most 3 in a row): irregular ~16 fps.</summary>
        [Fact]
        public void RandomGestures_RandomFrameDrops_About16Fps()
        {
            var problems = new List<string>();
            for (int g = 0; g < 4; g++)
            {
                string gesture = TestUtil.AllGestures[g];
                Tally tally = Measure($"~16 fps drops, bridge-filter {gesture}", gesture, Trials, i =>
                {
                    int seed = 33000 + 1000 * g + i;
                    return EstimatorSim.Run(DropFrames(Trial(gesture, seed), 0.45, 3, seed), 10f);
                });
                Check(tally, HalfFrameRateMinRate, problems);
            }
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        }

        /// <summary>
        /// Same scenario as StreamTests.AfterLostTracking_TheRestOfTheMovementIsNotANewCast (a long circle,
        /// tracking lost for 0.4 s in the middle), at other frame rates. The Segmenter promises that after
        /// lost_tracking it waits until the wand is still before arming again.
        /// </summary>
        [Theory]
        [InlineData(30.0, "hand untracked 0.4 s")]          // control: the existing 30 Hz case
        [InlineData(15.0, "hand untracked 0.4 s")]
        [InlineData(15.0, "sensor stall 0.4 s")]
        [InlineData(30.0, "sensor stall 0.4 s, then 1 frame lost")]
        public void LostTrackingMidGesture_RestOfTheMovementIsNotANewCast(double fps, string fault)
        {
            int extraCasts = 0, extraSpells = 0;
            var examples = new List<string>();
            for (int seed = 0; seed < 20; seed++)
            {
                var synth = new GestureSynth(500 + seed, fps);
                synth.Idle(0.5);
                double start = synth.Time;
                GestureShape shape = synth.RandomShape(SpellBook.Circle);
                shape.Duration = 2.0;
                shape.Turns = 2.0;
                shape.Scale = 1.0;
                List<WandPose> poses = synth.Perform(shape).Idle(1.5).ToList();
                if (fault.StartsWith("hand"))
                {
                    GestureSynth.DropTracking(poses, start + 0.5, start + 0.9);
                }
                else
                {
                    GestureSynth.RemoveFrames(poses, start + 0.5, start + 0.9);
                    if (fault.EndsWith("1 frame lost"))
                        poses.RemoveAt(poses.FindIndex(p => p.Time >= start + 0.9) + 1);
                }

                List<GestureEvent> events = TestUtil.Run(NewRecognizer(), poses);
                Assert.Null(TestUtil.CheckPairing(events));
                int casts = events.Count(e => e.Kind == GestureEventKind.CastStarted);
                if (casts != 1)
                {
                    extraCasts++;
                    if (events.Any(e => e.Kind == GestureEventKind.Recognized))
                        extraSpells++;
                    if (examples.Count < 3)
                        examples.Add($"seed {500 + seed}: " + Describe(events));
                }
            }
            string summary = $"{TestUtil.F(fps)} Hz, {fault}: {extraCasts}/20 circles produced a second cast for the rest of the movement " +
                             $"({extraSpells} of them a spell). {string.Join(" | ", examples)}";
            _output.WriteLine(summary);
            Assert.True(extraCasts == 0, summary);
        }

        /// <summary>
        /// The same with ordinary circles and zigzags at 15 Hz (the faulty unit's rate) and GestureSynth's own
        /// durations (circle 0.5-1.2 s, zigzag 0.6-1.4 s): the hand is lost for 0.3 s starting 25% into the
        /// gesture. Expected: cast_start + cast_fail(lost_tracking), nothing more.
        /// </summary>
        [Fact]
        public void LostTrackingMidGesture_15Hz_OrdinaryGestures_NoSecondCast()
        {
            int trials = 0, extraCasts = 0;
            var examples = new List<string>();
            foreach (string gesture in new[] { SpellBook.Circle, SpellBook.Zigzag })
            {
                for (int i = 0; i < Trials; i++)
                {
                    List<WandPose> poses = Trial(gesture, 42000 + i, out double start, out double end, fps: 15,
                        tweak: (s, shape) => shape.Duration = gesture == SpellBook.Circle ? s.Uniform(0.5, 1.2) : s.Uniform(0.6, 1.4));
                    double from = start + 0.25 * (end - start);
                    GestureSynth.DropTracking(poses, from, from + 0.3);
                    List<GestureEvent> events = TestUtil.Run(NewRecognizer(), poses);
                    Assert.Null(TestUtil.CheckPairing(events));
                    trials++;
                    if (events.Count(e => e.Kind == GestureEventKind.CastStarted) > 1)
                    {
                        extraCasts++;
                        if (examples.Count < 3)
                            examples.Add($"{gesture} seed {42000 + i}: " + Describe(events));
                    }
                }
            }
            string summary = $"15 Hz, hand lost 0.3 s mid-gesture: {extraCasts}/{trials} gestures produced a second cast. {string.Join(" | ", examples)}";
            _output.WriteLine(summary);
            Assert.True(extraCasts == 0, summary);
        }

        /// <summary>
        /// A short stall (no frames, below MaxFrameGap 0.3 s) in the middle of a gesture: events stay paired
        /// and it never becomes a different spell. A circle or zigzag may fail (part of its shape is really
        /// missing), but a thrust or swipe_up is a straight line before and after the gap, so it must still
        /// be recognized (minRate 0.9) and never vanish without any event.
        /// </summary>
        [Theory]
        [InlineData(15.0, 2)]   // 0.2 s between frames
        [InlineData(15.0, 3)]   // 0.27 s
        [InlineData(30.0, 7)]   // 0.27 s
        public void ShortStallMidGesture_StrokesSurvive_NeverAWrongSpell(double fps, int missingFrames)
        {
            var problems = new List<string>();
            for (int g = 0; g < 4; g++)
            {
                string gesture = TestUtil.AllGestures[g];
                Tally tally = Measure($"{TestUtil.F(fps)} Hz, {missingFrames} frames lost mid-{gesture}", gesture, Trials, i =>
                {
                    int seed = 34000 + 1000 * g + i;
                    List<WandPose> poses = Trial(gesture, seed, out double start, out double end, fps);
                    int middle = poses.FindIndex(p => p.Time >= (start + end) / 2);
                    poses.RemoveRange(middle, missingFrames);
                    return EstimatorSim.Run(poses, 10f);
                });
                bool stroke = gesture == SpellBook.Thrust || gesture == SpellBook.SwipeUp;
                Check(tally, stroke ? 0.9 : 0.0, problems);
            }
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        }

        // =================================================================== 3. human variation

        /// <summary>
        /// Realistic ways of drawing each spell, through the bridge's filter. minRate 0 = report only
        /// (borderline shapes), but no variant may ever become a different spell.
        /// </summary>
        [Theory]
        [InlineData("circle_wobbly", 0.9)]
        [InlineData("circle_ellipse_wide", 0.9)]
        [InlineData("circle_ellipse_tall", 0.9)]
        [InlineData("circle_partial_300deg", 0.8)]
        [InlineData("circle_overdrawn_1.3_turns", 0.9)]
        [InlineData("circle_slow_start_fast_end", 0.9)]
        [InlineData("circle_fast_start_slow_end", 0.9)]
        [InlineData("zigzag_5_strokes", 0.9)]
        [InlineData("zigzag_sharp_corners", 0.9)]
        [InlineData("zigzag_corner_pause_0.1s", 0.9)]
        [InlineData("zigzag_slow_start_fast_end", 0.9)]
        [InlineData("zigzag_fast_start_slow_end", 0.9)]
        [InlineData("thrust_up_20deg", 0.9)]
        [InlineData("thrust_rising_arc", 0.9)]
        [InlineData("thrust_slow_start_fast_end", 0.9)]
        [InlineData("swipe_up_arm_raise_arc", 0.9)]
        [InlineData("swipe_up_curving_sideways", 0.9)]
        [InlineData("swipe_up_slow_start_fast_end", 0.9)]
        [InlineData("zigzag_2_strokes", 0.0)]
        [InlineData("zigzag_corner_pause_0.2s", 0.0)]
        [InlineData("thrust_up_30deg", 0.0)]
        [InlineData("zigzag_very_slow_start", 0.0)]
        [InlineData("circle_very_slow_start", 0.0)]
        public void HumanVariation_IsRecognized(string variant, double minRate)
        {
            string expected = ExpectedGesture(variant);
            Tally raw = Measure("raw            " + variant, expected, Trials, i => Variant(variant, 35000 + i));
            Tally filtered = Measure("bridge-filter  " + variant, expected, Trials, i => EstimatorSim.Run(Variant(variant, 35000 + i), 10f));
            var problems = new List<string>();
            Check(filtered, minRate, problems);
            if (raw.WrongSpell > 0 || raw.PairingErrors > 0)
                problems.Add(raw.ToString());
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        }

        /// <summary>
        /// Game space is not rotated with the player: a player standing off-center who turns toward the
        /// screen, or a sensor pitched up/down, rotates every gesture.
        /// </summary>
        [Theory]
        [InlineData("player_turned", 15.0, 0.95)]
        [InlineData("player_turned", 25.0, 0.9)]
        [InlineData("player_turned", 35.0, 0.0)]
        [InlineData("sensor_pitched", 15.0, 0.9)]
        [InlineData("sensor_pitched", -15.0, 0.9)]
        [InlineData("sensor_pitched", 25.0, 0.0)]
        public void PlayerOrSensorOrientation(string kind, double degrees, double minRate)
        {
            var problems = new List<string>();
            for (int g = 0; g < 4; g++)
            {
                string gesture = TestUtil.AllGestures[g];
                Tally tally = Measure($"{kind} {TestUtil.F(degrees)} deg {gesture}", gesture, Trials / 2, i =>
                {
                    int seed = 36000 + 1000 * g + i;
                    List<WandPose> poses = Trial(gesture, seed, tweak: (s, shape) => shape.RotationDegrees = s.Uniform(0, 10));
                    Vec3 axis = kind == "player_turned" ? Vec3.Up : XAxis;
                    double angle = kind == "player_turned" && i % 2 == 1 ? -degrees : degrees;
                    return EstimatorSim.Run(RotateAll(poses, axis, angle), 10f);
                });
                Check(tally, minRate, problems);
            }
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        }

        // =================================================================== 4. back to back

        [Theory]
        [InlineData(0.15, 0.0)]
        [InlineData(0.25, 0.0)]
        [InlineData(0.35, 0.9)]
        [InlineData(0.5, 0.95)]
        public void BackToBack_TwoGesturesWithAShortPause_BothRecognized(double pause, double minRate)
        {
            int both = 0, wrongSpell = 0, pairing = 0;
            var misses = new List<string>();
            for (int i = 0; i < Trials; i++)
            {
                string first = TestUtil.AllGestures[i % 4], second = TestUtil.AllGestures[(i / 4) % 4];
                var synth = new GestureSynth(37000 + i);
                synth.StartAt(GestureSynth.DefaultRestPosition + synth.RandomOffset(0.15)).Idle(synth.Uniform(0.3, 1.0));
                for (int k = 0; k < 2; k++)
                {
                    GestureShape shape = synth.RandomShape(k == 0 ? first : second);
                    shape.Duration = TestUtil.TrialDuration(synth, shape);
                    synth.Perform(shape).Idle(k == 0 ? pause : 1.0);
                }
                List<GestureEvent> events = TestUtil.Run(NewRecognizer(), EstimatorSim.Run(synth.ToList(), 10f));
                if (TestUtil.CheckPairing(events) != null) pairing++;
                List<string> spells = events.Where(e => e.Kind == GestureEventKind.Recognized).Select(e => e.Gesture).ToList();
                if (spells.SequenceEqual(new[] { first, second })) both++;
                else if (misses.Count < 4) misses.Add($"{first}+{second}: {Describe(events)}");
                if (spells.Any(s => s != first && s != second)) wrongSpell++;
            }
            string summary = $"pause {TestUtil.F(pause)} s: both recognized {both}/{Trials}, wrong spell {wrongSpell}, pairing errors {pairing}. " + string.Join(" | ", misses);
            _output.WriteLine(summary);
            Assert.True(pairing == 0 && wrongSpell == 0 && both >= minRate * Trials, summary);
        }

        /// <summary>Rapid fire: three thrusts, each pulled back, with a short pause between them.</summary>
        [Theory]
        [InlineData(0.2, 0.0)]
        [InlineData(0.35, 0.9)]
        public void RapidFire_ThreeThrustsInARow(double pause, double minRate)
        {
            int thrusts = 0, other = 0;
            for (int i = 0; i < Trials; i++)
            {
                var synth = new GestureSynth(38000 + i);
                synth.StartAt(GestureSynth.DefaultRestPosition + synth.RandomOffset(0.15)).Idle(synth.Uniform(0.3, 1.0));
                for (int k = 0; k < 3; k++)
                {
                    GestureShape shape = synth.RandomShape(SpellBook.Thrust);
                    shape.Duration = TestUtil.TrialDuration(synth, shape);
                    shape.ReturnFraction = synth.Uniform(0.8, 1.0);
                    shape.Duration *= 1 + shape.ReturnFraction;
                    synth.Perform(shape).Idle(k < 2 ? pause : 1.0);
                }
                List<GestureEvent> events = TestUtil.Run(NewRecognizer(), EstimatorSim.Run(synth.ToList(), 10f));
                Assert.Null(TestUtil.CheckPairing(events));
                thrusts += events.Count(e => e.Kind == GestureEventKind.Recognized && e.Gesture == SpellBook.Thrust);
                other += events.Count(e => e.Kind == GestureEventKind.Recognized && e.Gesture != SpellBook.Thrust);
            }
            string summary = $"rapid fire, pause {TestUtil.F(pause)} s: {thrusts}/{3 * Trials} thrusts recognized, {other} other spells";
            _output.WriteLine(summary);
            Assert.True(other == 0 && thrusts >= minRate * 3 * Trials, summary);
        }

        // =================================================================== 5. everyday movements

        /// <summary>
        /// Natural arm movements (shoulder/elbow kinematics, the wand continuing the forearm, 1 cm tip
        /// jitter, bridge filter). maxSpellRate 1 = report only: those movements are shaped like a spell.
        /// </summary>
        [Theory]
        [InlineData("raise_wand_from_side", 0.05)]
        [InlineData("lower_wand_to_side", 0.05)]
        [InlineData("scratch_head", 0.05)]
        [InlineData("wave_hello", 0.05)]
        [InlineData("hand_to_chest", 0.05)]
        [InlineData("raise_hand_up", 1.0)]
        [InlineData("aim_higher_on_screen", 1.0)]
        public void EverydayMovements_RarelyBecomeSpells(string movement, double maxSpellRate)
        {
            int withSpell = 0, casts = 0;
            var spells = new Dictionary<string, int>();
            for (int i = 0; i < Trials; i++)
            {
                List<GestureEvent> events = TestUtil.Run(NewRecognizer(), EstimatorSim.Run(Everyday(movement, 39000 + i), 10f));
                Assert.Null(TestUtil.CheckPairing(events));
                casts += events.Count(e => e.Kind == GestureEventKind.CastStarted);
                List<GestureEvent> recognized = events.Where(e => e.Kind == GestureEventKind.Recognized).ToList();
                if (recognized.Count > 0) withSpell++;
                foreach (GestureEvent e in recognized)
                    spells[e.Gesture] = spells.TryGetValue(e.Gesture, out int n) ? n + 1 : 1;
            }
            string summary = $"{movement}: spell in {withSpell}/{Trials} trials ({string.Join(" ", spells.Select(p => p.Key + "=" + p.Value))}), " +
                             $"{casts} cast_start in total";
            _output.WriteLine(summary);
            Assert.True(withSpell <= maxSpellRate * Trials, summary);
        }

        /// <summary>
        /// Kinect skeleton glitch: the hand joint snaps D meters away and stays there for 0.25-0.6 s (or one
        /// frame), then snaps back. A sensor glitch must never cast a spell.
        /// </summary>
        [Theory]
        [InlineData("raw", "toward_screen", "1 frame")]
        [InlineData("raw", "up", "1 frame")]
        [InlineData("bridge-filter", "toward_screen", "1 frame")]
        [InlineData("bridge-filter", "up", "1 frame")]
        [InlineData("raw", "toward_screen", "held")]
        [InlineData("raw", "up", "held")]
        [InlineData("bridge-filter", "toward_screen", "held")]
        [InlineData("bridge-filter", "up", "held")]
        public void HandJointSnapsAwayAndBack_NeverCastsASpell(string pipeline, string direction, string hold)
        {
            Vec3 unit = direction == "up" ? Vec3.Up : Vec3.Forward;
            bool oneFrame = hold == "1 frame";
            int totalSpells = 0;
            var lines = new List<string>();
            {
                foreach (double distance in new[] { 0.2, 0.3, 0.4, 0.5 })
                {
                    int spells = 0, casts = 0;
                    var names = new SortedDictionary<string, int>();
                    for (int i = 0; i < 40; i++)
                    {
                        var p = new Player(40000 + i);
                        p.At(GestureSynth.DefaultRestPosition + p.Offset(0.1)).Idle(p.U(0.5, 1.0));
                        p.Jump(unit * (float)distance);
                        if (oneFrame) p.Frames(1); else p.Idle(p.U(0.25, 0.6));
                        p.Jump(unit * (float)-distance).Idle(1.0);
                        List<GestureEvent> events = TestUtil.Run(NewRecognizer(), Pipeline(pipeline, p.Poses, i));
                        Assert.Null(TestUtil.CheckPairing(events));
                        casts += events.Count(e => e.Kind == GestureEventKind.CastStarted);
                        foreach (GestureEvent e in events.Where(e => e.Kind == GestureEventKind.Recognized))
                        {
                            spells++;
                            names[e.Spell] = names.TryGetValue(e.Spell, out int n) ? n + 1 : 1;
                        }
                    }
                    totalSpells += spells;
                    lines.Add($"{pipeline} {direction} {hold} {TestUtil.F(distance)} m: {casts} cast_start, {spells} spells /40" +
                              (names.Count > 0 ? " (" + string.Join(" ", names.Select(n => n.Key + "=" + n.Value)) + ")" : ""));
                }
            }
            string summary = string.Join(Environment.NewLine, lines);
            _output.WriteLine(summary);
            Assert.True(totalSpells == 0, summary);
        }

        // =================================================================== 6. pairing under abuse

        /// <summary>
        /// Random faulty-sensor streams (15 Hz, or 30 Hz with 30% frames lost), through the estimator
        /// filter, with the bridge's own resets (Flush + Reset when the player is lost) and plain Resets.
        /// </summary>
        [Fact]
        public void PairingInvariant_FaultySensorStreams_WithBridgeStyleResets()
        {
            int casts = 0, results = 0;
            for (int seed = 0; seed < 60; seed++)
            {
                double fps = seed % 2 == 0 ? 15 : 30;
                var synth = new GestureSynth(52000 + seed, fps);
                Random random = synth.Random;
                for (int step = 0; step < 25; step++)
                {
                    switch (random.Next(10))
                    {
                        case 0: synth.Idle(synth.Uniform(0.05, 1.0)); break;
                        case 1: synth.Drift(synth.Uniform(0.5, 2), 0.3); break;
                        case 2: synth.Untracked(synth.Uniform(0.03, 0.6)); break;
                        case 3: synth.Gap(synth.Uniform(0.05, 2)); break;
                        case 4: synth.StartAt(synth.Position + synth.RandomOffset(0.4)); break;
                        case 5: synth.Move(synth.RandomOffset(0.3), synth.Uniform(0.1, 0.5)); break;
                        default: synth.Perform(TestUtil.AllGestures[random.Next(4)]); break;
                    }
                }
                List<WandPose> poses = synth.Idle(1.5).ToList();
                if (fps == 30)
                    poses = poses.Where(_ => random.NextDouble() > 0.3).ToList();

                var estimator = new EstimatorSim(10f);
                TemplateGestureRecognizer recognizer = NewRecognizer();
                var events = new List<GestureEvent>();
                foreach (WandPose raw in poses)
                {
                    events.AddRange(recognizer.Update(estimator.Update(raw)));
                    int roll = random.Next(300);
                    if (roll == 0)
                    {
                        events.AddRange(recognizer.Flush()); // BridgePipeline.CloseCast, then the reset
                        recognizer.Reset();
                        estimator.Reset();
                    }
                    else if (roll == 1)
                    {
                        recognizer.Reset();
                    }
                }
                events.AddRange(recognizer.Flush());

                string error = TestUtil.CheckPairing(events);
                Assert.True(error == null, $"seed {seed}: {error}: {Describe(events)}");
                Assert.False(recognizer.IsCasting);
                casts += events.Count(e => e.Kind == GestureEventKind.CastStarted);
                results += events.Count(e => e.Kind != GestureEventKind.CastStarted);
            }
            _output.WriteLine($"{casts} cast_start, {results} results");
            Assert.Equal(casts, results);
            Assert.True(casts > 100);
        }

        // =================================================================== helpers: measuring

        private sealed class Tally
        {
            public readonly string Name;
            public int Trials, Correct, WrongSpell, Unrecognized, OtherFail, None, Multi, PairingErrors;
            public readonly List<string> Misses = new List<string>();

            public Tally(string name) { Name = name; }

            public double Rate => Trials == 0 ? 0 : (double)Correct / Trials;

            public void Add(string expected, List<GestureEvent> events)
            {
                Trials++;
                if (TestUtil.CheckPairing(events) != null) PairingErrors++;
                string outcome = TestUtil.Outcome(events);
                if (outcome == expected) { Correct++; return; }
                if (TestUtil.AllGestures.Contains(outcome)) WrongSpell++;
                else if (outcome == "fail:unrecognized") Unrecognized++;
                else if (outcome.StartsWith("fail:")) OtherFail++;
                else if (outcome == "none") None++;
                else Multi++;
                if (Misses.Count < 3) Misses.Add(Describe(events));
            }

            public override string ToString() =>
                $"{Name,-50} correct {Correct,3}/{Trials,-3} wrong-spell {WrongSpell,2} unrecognized {Unrecognized,3} " +
                $"other-fail {OtherFail,2} none {None,2} multi/open {Multi,2} pairing-errors {PairingErrors}" +
                (Misses.Count > 0 ? "  e.g. " + string.Join(" | ", Misses) : "");
        }

        private Tally Measure(string name, string expected, int trials, Func<int, List<WandPose>> make)
        {
            var tally = new Tally(name);
            for (int i = 0; i < trials; i++)
                tally.Add(expected, TestUtil.Run(NewRecognizer(), make(i)));
            _output.WriteLine(tally.ToString());
            return tally;
        }

        private static void Check(Tally tally, double minRate, List<string> problems)
        {
            if (tally.Rate < minRate || tally.WrongSpell > 0 || tally.PairingErrors > 0)
                problems.Add($"{tally} (need {TestUtil.F(minRate)}, no wrong spell, no pairing error)");
        }

        private static string Describe(IEnumerable<GestureEvent> events) =>
            string.Join(", ", events.Select(e =>
                e.Kind == GestureEventKind.CastStarted ? "start@" + TestUtil.F(e.Time)
                : e.Kind == GestureEventKind.Recognized ? $"{e.Gesture}({TestUtil.F(e.Confidence)})@{TestUtil.F(e.Time)}"
                : $"fail:{e.Reason}[{e.Gesture} {TestUtil.F(e.Confidence)}]@{TestUtil.F(e.Time)}"));

        // =================================================================== helpers: streams

        /// <summary>WandEstimatorOptions.PositionBeta's default (the test project does not reference Wand.Core).</summary>
        private const float LibraryDefaultBeta = 10f;

        private static double TipNoiseFor(string pipeline) => pipeline.EndsWith("joint-noise") ? 0 : 0.01;

        private static List<WandPose> Pipeline(string pipeline, List<WandPose> poses, int seed)
        {
            switch (pipeline)
            {
                case "raw": return poses;
                case "bridge-filter": return EstimatorSim.Run(poses, 10f);
                case "bridge-filter+joint-noise": return EstimatorSim.Run(ArmModel.JointNoise(poses, 0.007, seed), 10f);
                case "library-default-filter": return EstimatorSim.Run(poses, LibraryDefaultBeta);
                default: throw new ArgumentException(pipeline);
            }
        }

        /// <summary>Like TestUtil.Trial, with a frame rate, a noise level and a hook to change the shape.</summary>
        private static List<WandPose> Trial(string gesture, int seed, double fps = 30, double noise = 0.01,
            Action<GestureSynth, GestureShape> tweak = null) =>
            Trial(gesture, seed, out _, out _, fps, noise, tweak);

        private static List<WandPose> Trial(string gesture, int seed, out double start, out double end, double fps = 30,
            double noise = 0.01, Action<GestureSynth, GestureShape> tweak = null)
        {
            var synth = new GestureSynth(seed, fps) { NoiseStdDev = noise };
            synth.StartAt(GestureSynth.DefaultRestPosition + synth.RandomOffset(0.15));
            GestureShape shape = synth.RandomShape(gesture);
            shape.Duration = TestUtil.TrialDuration(synth, shape);
            tweak?.Invoke(synth, shape);
            synth.Idle(synth.Uniform(0.3, 1.0));
            start = synth.Time;
            synth.Perform(shape);
            end = synth.Time;
            return synth.Idle(synth.Uniform(0.6, 1.0)).ToList();
        }

        private static string ExpectedGesture(string variant) =>
            variant.StartsWith("circle") ? SpellBook.Circle
            : variant.StartsWith("zigzag") ? SpellBook.Zigzag
            : variant.StartsWith("thrust") ? SpellBook.Thrust
            : SpellBook.SwipeUp;

        private static List<WandPose> Variant(string variant, int seed)
        {
            string g = ExpectedGesture(variant);
            switch (variant)
            {
                case "circle_wobbly": return Trial(g, seed, tweak: (s, shape) => shape.Wobble = s.Uniform(0.08, 0.12));
                case "circle_ellipse_wide": return Trial(g, seed, tweak: (s, shape) => shape.Aspect = s.Uniform(0.6, 0.7));
                case "circle_ellipse_tall": return Trial(g, seed, tweak: (s, shape) => shape.Aspect = s.Uniform(1.45, 1.65));
                case "circle_partial_300deg": return Trial(g, seed, tweak: (s, shape) => shape.Turns = s.Uniform(0.8, 0.86));
                case "circle_overdrawn_1.3_turns":
                    return Trial(g, seed, tweak: (s, shape) => { shape.Turns = s.Uniform(1.25, 1.4); shape.Duration *= 1.2; });
                case "zigzag_5_strokes":
                    return Trial(g, seed, tweak: (s, shape) => { shape.Strokes = 5; shape.Duration *= 1.25; });
                case "zigzag_2_strokes": return Trial(g, seed, tweak: (s, shape) => shape.Strokes = 2);
                case "zigzag_sharp_corners": return ZigzagStoppingAtCorners(seed, 0.0);
                case "zigzag_corner_pause_0.1s": return ZigzagStoppingAtCorners(seed, 0.1);
                case "zigzag_corner_pause_0.2s": return ZigzagStoppingAtCorners(seed, 0.2);
                case "thrust_up_20deg":
                case "thrust_up_30deg":
                {
                    double up = variant.EndsWith("20deg") ? 20 : 30;
                    return RotateAll(Trial(g, seed, tweak: (s, shape) => shape.RotationDegrees = s.Uniform(0, 10)), XAxis, -up);
                }
                case "thrust_rising_arc":
                    return Trial(g, seed, tweak: (s, shape) =>
                    {
                        shape.Bow = s.Uniform(0.12, 0.2);
                        shape.BowAngleDegrees = 90; // bulges upward
                        shape.RotationDegrees = s.Uniform(0, 10);
                    });
                case "swipe_up_arm_raise_arc": return SwipeUpByRaisingTheArm(seed);
                case "swipe_up_curving_sideways":
                    return Trial(g, seed, tweak: (s, shape) =>
                    {
                        shape.Bow = s.Uniform(0.12, 0.2) * (s.Random.Next(2) == 0 ? -1 : 1);
                        shape.BowAngleDegrees = 0; // bulges toward +-x
                        shape.RotationDegrees = s.Uniform(0, 10);
                    });
                default:
                    if (variant.EndsWith("slow_start_fast_end")) return Retimed(g, seed, Profiles.SlowStartFastEnd);
                    if (variant.EndsWith("fast_start_slow_end")) return Retimed(g, seed, Profiles.FastStartSlowEnd);
                    if (variant.EndsWith("very_slow_start")) return Retimed(g, seed, Profiles.VerySlowStart);
                    throw new ArgumentException(variant);
            }
        }

        /// <summary>
        /// A random gesture shape with its natural timing (incl. slowing down in turns) warped:
        /// <paramref name="warp"/> maps the original time fraction to the new one.
        /// </summary>
        private static List<WandPose> Retimed(string gesture, int seed, Func<double, double> warp)
        {
            var synth = new GestureSynth(seed);
            Vec3 rest = GestureSynth.DefaultRestPosition + synth.RandomOffset(0.15);
            GestureShape shape = synth.RandomShape(gesture);
            shape.Duration = TestUtil.TrialDuration(synth, shape);

            // The noise-free movement sampled at 1 kHz: fine[j] is where the tip is at time fraction j / (n - 1).
            var fine = new List<Vec3> { rest };
            fine.AddRange(new GestureSynth(seed + 1, 1000) { NoiseStdDev = 0 }.StartAt(rest).Perform(shape).Poses.Select(p => p.Position));

            var player = new Player(seed);
            player.At(rest).Idle(player.U(0.3, 1.0));
            player.Animate(shape.Duration, v =>
            {
                double u = InverseOf(warp, v) * (fine.Count - 1);
                int j = Math.Min(fine.Count - 2, (int)u);
                return Vec3.Lerp(fine[j], fine[j + 1], (float)(u - j));
            });
            return player.Idle(player.U(0.6, 1.0)).Poses;
        }

        /// <summary>u in [0, 1] with warp(u) = v, for a monotonic warp with warp(0) = 0 and warp(1) = 1.</summary>
        private static double InverseOf(Func<double, double> warp, double v)
        {
            double lo = 0, hi = 1;
            for (int k = 0; k < 40; k++)
            {
                double mid = (lo + hi) / 2;
                if (warp(mid) < v) lo = mid; else hi = mid;
            }
            return (lo + hi) / 2;
        }

        /// <summary>
        /// A zigzag with straight strokes where the hand stops at every corner (min-jerk strokes) and
        /// optionally rests there for <paramref name="pause"/> seconds. Sizes and tilt as in RandomShape.
        /// </summary>
        private static List<WandPose> ZigzagStoppingAtCorners(int seed, double pause)
        {
            var p = new Player(seed);
            double scale = p.U(0.6, 1.5), aspect = p.U(0.8, 1.25);
            int strokes = 3 + p.Random.Next(2);
            double w = GestureSynth.ZigzagWidth * scale * aspect, h = GestureSynth.ZigzagHeight * scale;
            float mirror = p.Random.Next(2) == 0 ? 1f : -1f;
            Vec3 axis = Geo.RandomUnit(p.Random);
            double tilt = p.U(0, 20);
            Vec3 rest = GestureSynth.DefaultRestPosition + p.Offset(0.15);

            var corners = new List<Vec3>();
            for (int i = 0; i <= strokes; i++)
            {
                bool inner = i > 0 && i < strokes;
                double x = (i % 2 == 0 ? -w / 2 : w / 2) + (inner ? p.U(-0.1, 0.1) * w : 0);
                double y = h / 2 - h * i / strokes + (inner ? p.U(-0.05, 0.05) * h : 0);
                corners.Add(PathMath.Rotate(new Vec3(mirror * (float)x, (float)y, 0f), axis, tilt));
            }
            Vec3 shift = rest - corners[0];

            double strokeTime = p.U(0.6, 1.2) / strokes;
            p.At(rest).Idle(p.U(0.3, 1.0));
            for (int i = 0; i < strokes; i++)
            {
                p.Follow(new[] { corners[i] + shift, corners[i + 1] + shift }, strokeTime, Profiles.MinJerk);
                if (i < strokes - 1)
                    p.Idle(pause);
            }
            return p.Idle(p.U(0.6, 1.0)).Poses;
        }

        /// <summary>
        /// Levitate the natural way: the straight arm (plus wand) swings up about the shoulder, so the tip
        /// moves along an arc of 45-95 degrees with radius 0.55-0.8 m, 1-2 m/s on average.
        /// </summary>
        private static List<WandPose> SwipeUpByRaisingTheArm(int seed)
        {
            var p = new Player(seed);
            double radius = p.U(0.55, 0.8);
            double from = p.U(-40, -20), to = p.U(25, 55); // elevation of arm + wand, degrees
            Vec3 pivot = ArmModel.Shoulder + new Vec3((float)p.U(-0.05, 0.05), 0f, 0f);
            float sideways = (float)p.U(-0.08, 0.08);
            var path = new List<Vec3>();
            for (int i = 0; i <= 100; i++)
            {
                double a = (from + (to - from) * i / 100.0) * Math.PI / 180;
                path.Add(pivot + new Vec3(sideways * i / 100f, (float)(radius * Math.Sin(a)), (float)(radius * Math.Cos(a))));
            }
            double seconds = radius * (to - from) * Math.PI / 180 / p.U(1.0, 2.0);
            return p.At(path[0]).Idle(p.U(0.3, 1.0)).Follow(path, seconds, Profiles.MinJerk).Idle(p.U(0.6, 1.0)).Poses;
        }

        // Arm poses for everyday movements: (shoulder -> elbow, elbow -> hand) directions, game space.
        private static readonly Arm Hanging = new Arm(new Vec3(0.05f, -1f, 0.05f), new Vec3(0.05f, -0.95f, 0.3f));
        private static readonly Arm Ready = new Arm(new Vec3(0.1f, -1f, 0.25f), new Vec3(0f, 0.15f, 1f));
        private static readonly Arm AtHead = new Arm(new Vec3(0.6f, 0.6f, 0.15f), new Vec3(-0.85f, 0.45f, -0.25f));
        private static readonly Arm Raised = new Arm(new Vec3(0.35f, 0.9f, 0.1f), new Vec3(0.05f, 1f, 0.1f));
        private static readonly Arm AtChest = new Arm(new Vec3(0.2f, -0.9f, 0.2f), new Vec3(-0.84f, 0.45f, 0.31f));

        internal static List<WandPose> Everyday(string movement, int seed)
        {
            var p = new Player(seed);
            Random r = p.Random;
            Arm ready = Ready.Jitter(r, 10);
            switch (movement)
            {
                case "raise_wand_from_side":
                    p.SetArm(Hanging.Jitter(r, 10)).Idle(p.U(0.5, 1)).MoveArm(ready, p.U(0.5, 1.1));
                    break;
                case "lower_wand_to_side":
                    p.SetArm(ready).Idle(p.U(0.5, 1)).MoveArm(Hanging.Jitter(r, 10), p.U(0.5, 1.1));
                    break;
                case "scratch_head":
                    p.SetArm(ready).Idle(p.U(0.5, 1)).MoveArm(AtHead.Jitter(r, 10), p.U(0.5, 0.9));
                    p.Swing(p.U(1, 2), Vec3.Cross(p.CurrentArm.F, p.CurrentArm.U), p.U(3, 8), p.U(3, 4));
                    p.MoveArm(ready, p.U(0.6, 1.0));
                    break;
                case "wave_hello":
                    p.SetArm(ready).Idle(p.U(0.5, 1)).MoveArm(Raised.Jitter(r, 10), p.U(0.6, 1.0));
                    p.Swing(p.U(1.2, 2), Vec3.Forward, p.U(20, 30), p.U(1.5, 2.5));
                    p.MoveArm(ready, p.U(0.7, 1.1));
                    break;
                case "hand_to_chest":
                    p.SetArm(ready).Idle(p.U(0.5, 1)).MoveArm(AtChest.Jitter(r, 10), p.U(0.4, 0.8)).Idle(p.U(0.3, 1)).MoveArm(ready, p.U(0.4, 0.8));
                    break;
                case "raise_hand_up":
                    p.SetArm(ready).Idle(p.U(0.5, 1)).MoveArm(Raised.Jitter(r, 10), p.U(0.5, 0.9)).Idle(p.U(0.5, 1)).MoveArm(Hanging.Jitter(r, 10), p.U(0.8, 1.2));
                    break;
                case "aim_higher_on_screen":
                {
                    var up = new Arm(ready.U, PathMath.Rotate(ready.F, XAxis, -p.U(20, 35)));
                    p.SetArm(ready).Idle(p.U(0.5, 1)).MoveArm(up, p.U(0.3, 0.6)).Idle(p.U(0.5, 1)).MoveArm(ready, p.U(0.6, 1.0));
                    break;
                }
                default:
                    throw new ArgumentException(movement);
            }
            return p.Idle(1.0).Poses;
        }

        /// <summary>Drops each frame with the given probability, but never more than maxInARow in a row.</summary>
        private static List<WandPose> DropFrames(List<WandPose> poses, double probability, int maxInARow, int seed)
        {
            var random = new Random(seed * 7 + 1);
            var kept = new List<WandPose>();
            int dropped = 0;
            foreach (WandPose pose in poses)
            {
                if (dropped < maxInARow && random.NextDouble() < probability) { dropped++; continue; }
                dropped = 0;
                kept.Add(pose);
            }
            return kept;
        }

        /// <summary>Rotates every position about the shoulder center (the game-space origin).</summary>
        private static List<WandPose> RotateAll(List<WandPose> poses, Vec3 axis, double degrees)
        {
            var result = new List<WandPose>(poses.Count);
            foreach (WandPose pose in poses)
            {
                WandPose q = pose;
                q.Position = PathMath.Rotate(pose.Position, axis.Normalized, degrees);
                result.Add(q);
            }
            return result;
        }

        // =================================================================== helpers: models

        /// <summary>
        /// Copy of Wand.Core's WandEstimator tip handling (WandEstimator.Update + Vec3OneEuroFilter):
        /// MinCutoff 1 Hz, DCutoff 1 Hz, ResetGap 0.5 s; restart on the first tracked frame and after a gap
        /// longer than ResetGap; untracked frames repeat the last pose with Tracked = false; frames with
        /// dt &lt;= 0 return the previous pose; glitch guard (GlitchMinJump 0.1 m, GlitchMinSpeed 4 m/s,
        /// GlitchSpeedRatio 2.5): a sudden raw jump is held back for one frame (Tracked = false), then
        /// dropped if the tip came back, the filter restarted there if it stayed, or fed to the filter late
        /// if it moved on. Keep in sync with Wand.Core if the estimator changes.
        /// </summary>
        internal sealed class EstimatorSim
        {
            private const float MinCutoff = 1f, DCutoff = 1f;
            private const double ResetGap = 0.5;
            private const float GlitchMinJump = 0.1f, GlitchMinSpeed = 4f, GlitchSpeedRatio = 2.5f;
            private readonly float _beta;

            private bool _filterInitialized;
            private double _filterTime;
            private Vec3 _value, _lastRaw, _derivative;

            private bool _hasFrame, _hasGoodPose;
            private double _lastFrameTime, _lastGoodTime;
            private WandPose _pose;

            private Vec3 _lastRawTip;
            private double _lastRawTime;
            private float _lastRawSpeed;
            private bool _hasHeldJump;
            private WandPose _held;

            public EstimatorSim(float beta)
            {
                _beta = beta;
                Reset();
            }

            public static List<WandPose> Run(IEnumerable<WandPose> raw, float beta)
            {
                var estimator = new EstimatorSim(beta);
                return raw.Select(estimator.Update).ToList();
            }

            public void Reset()
            {
                ResetFilter();
                _hasFrame = false;
                _hasGoodPose = false;
                _hasHeldJump = false;
                _pose = new WandPose { Position = Vec3.Zero, Direction = Vec3.Forward, ScreenX = 0.5f, ScreenY = 0.4375f };
            }

            public WandPose Update(WandPose raw)
            {
                double time = raw.Time;
                if (double.IsNaN(time) || double.IsInfinity(time))
                    return _pose;
                if (_hasFrame)
                {
                    double dt = time - _lastFrameTime;
                    if (dt < -ResetGap) Reset();
                    else if (dt <= 0) return _pose;
                }
                _hasFrame = true;
                _lastFrameTime = time;

                if (!raw.Tracked || !raw.Position.IsFinite)
                {
                    _hasHeldJump = false;
                    return Hold(time);
                }

                bool restart = !_hasGoodPose || time - _lastGoodTime > ResetGap;
                if (restart)
                {
                    _hasHeldJump = false;
                    ResetFilter();
                }
                else if (_hasHeldJump)
                {
                    _hasHeldJump = false;
                    float heldJump = Vec3.Distance(_held.Position, _lastRawTip);
                    if (Vec3.Distance(raw.Position, _held.Position) <= 0.5f * heldJump)
                    {
                        ResetFilter(); // stayed: restart there
                        Accept(_held, true);
                    }
                    else if (Vec3.Distance(raw.Position, _lastRawTip) > 0.5f * heldJump)
                    {
                        Accept(_held, false); // moved on: smooth it in late
                    }
                }
                else
                {
                    float jump = Vec3.Distance(raw.Position, _lastRawTip);
                    double speed = jump / (time - _lastRawTime);
                    if (jump >= GlitchMinJump && speed >= GlitchMinSpeed && speed >= GlitchSpeedRatio * _lastRawSpeed)
                    {
                        _hasHeldJump = true;
                        _held = raw;
                        return Hold(time);
                    }
                }
                Accept(raw, restart);
                return _pose;
            }

            private WandPose Hold(double time)
            {
                _pose.Time = time;
                _pose.Tracked = false;
                _pose.Speed = 0f;
                return _pose;
            }

            private void Accept(WandPose raw, bool restart)
            {
                double time = raw.Time;
                Vec3 tip = Filter(time, raw.Position);
                _lastRawSpeed = restart ? 0f : (float)(Vec3.Distance(raw.Position, _lastRawTip) / (time - _lastRawTime));
                _lastRawTip = raw.Position;
                _lastRawTime = time;
                _pose = raw;
                _pose.Time = time;
                _pose.Tracked = true;
                _pose.Position = tip;
                _hasGoodPose = true;
                _lastGoodTime = time;
            }

            private void ResetFilter()
            {
                _filterInitialized = false;
                _value = _lastRaw = _derivative = Vec3.Zero;
            }

            private Vec3 Filter(double time, Vec3 value)
            {
                double dt = time - _filterTime;
                if (_filterInitialized && Math.Abs(dt) <= ResetGap)
                {
                    if (dt <= 0)
                        return _value;
                    Vec3 rawDerivative = (value - _lastRaw) / (float)dt;
                    _derivative += (rawDerivative - _derivative) * Alpha(dt, DCutoff);
                    double cutoff = MinCutoff + _beta * _derivative.Length;
                    _value += (value - _value) * Alpha(dt, cutoff);
                }
                else
                {
                    _value = value;
                    _derivative = Vec3.Zero;
                    _filterInitialized = true;
                }
                _lastRaw = value;
                _filterTime = time;
                return _value;
            }

            private static float Alpha(double dt, double cutoff)
            {
                double r = 2.0 * Math.PI * Math.Max(cutoff, 1e-4) * dt;
                return (float)(r / (r + 1.0));
            }
        }

        /// <summary>
        /// Joint-level noise, as WandBridge's SyntheticSkeleton builds the arm: elbow, wrist, hand and hand
        /// tip on one line through the wand tip (elbow from a two-bone IK), then each joint jitters and the
        /// tip is rebuilt the WandEstimator way (forearm direction, nudged 0.3 toward wrist -> hand tip).
        /// </summary>
        internal static class ArmModel
        {
            public static readonly Vec3 Shoulder = new Vec3(0.17f, -0.04f, 0f); // right shoulder, game space
            public const float UpperArm = 0.30f, Forearm = 0.27f, WandLength = 0.25f;

            public static List<WandPose> JointNoise(List<WandPose> clean, double sigma, int seed)
            {
                var random = new Random(seed * 31 + 7);
                var result = new List<WandPose>(clean.Count);
                foreach (WandPose pose in clean)
                {
                    if (!pose.Tracked) { result.Add(pose); continue; }
                    Vec3 tip = pose.Position;
                    Vec3 along = (tip - SolveElbow(Shoulder, tip, UpperArm, Forearm + WandLength, new Vec3(0.5f, -1f, -0.2f))).Normalized;
                    if (along == Vec3.Zero) along = Vec3.Forward;
                    Vec3 hand = tip - along * WandLength;
                    Vec3 elbow = hand - along * Forearm + Geo.Gaussian3(random) * (float)sigma;
                    Vec3 wrist = hand - along * 0.07f + Geo.Gaussian3(random) * (float)sigma;
                    Vec3 handTip = hand + along * 0.07f + Geo.Gaussian3(random) * (float)(1.5 * sigma);
                    hand = hand + Geo.Gaussian3(random) * (float)sigma;

                    Vec3 direction = (hand - elbow).Normalized;
                    Vec3 fingers = handTip - wrist;
                    if (fingers.Length >= 0.04f && Vec3.Dot(fingers.Normalized, direction) >= 0.5f)
                        direction = (direction + fingers.Normalized * 0.3f).Normalized;
                    WandPose noisy = pose;
                    noisy.Position = hand + direction * WandLength;
                    result.Add(noisy);
                }
                return result;
            }

            /// <summary>Same two-bone IK as WandBridge.SyntheticSkeleton.SolveElbow.</summary>
            private static Vec3 SolveElbow(Vec3 shoulder, Vec3 end, float a, float b, Vec3 pole)
            {
                Vec3 toEnd = end - shoulder;
                float d = toEnd.Length;
                Vec3 u = d > 1e-4f ? toEnd / d : new Vec3(0f, 0f, 1f);
                d = Math.Max(Math.Abs(a - b) + 1e-3f, Math.Min(a + b - 1e-3f, d));
                float cos = Math.Max(-1f, Math.Min(1f, (a * a + d * d - b * b) / (2 * a * d)));
                float sin = (float)Math.Sqrt(1 - cos * cos);
                Vec3 bend = (pole - u * Vec3.Dot(pole, u)).Normalized;
                if (bend == Vec3.Zero) bend = Vec3.Cross(u, Vec3.Forward).Normalized;
                return shoulder + (u * cos + bend * sin) * a;
            }
        }

        /// <summary>Upper arm and forearm directions; the wand continues the forearm.</summary>
        internal struct Arm
        {
            public readonly Vec3 U; // shoulder -> elbow, unit
            public readonly Vec3 F; // elbow -> hand, unit

            public Arm(Vec3 u, Vec3 f) { U = u.Normalized; F = f.Normalized; }

            public Vec3 Tip => ArmModel.Shoulder + U * ArmModel.UpperArm + F * (ArmModel.Forearm + ArmModel.WandLength);

            public Arm Jitter(Random random, double maxDegrees) =>
                new Arm(Geo.Tilt(U, random, maxDegrees), Geo.Tilt(F, random, maxDegrees));
        }

        internal static class Profiles
        {
            /// <summary>Minimum-jerk: smooth start and stop, speed peak in the middle.</summary>
            public static double MinJerk(double u) => u * u * u * (10 - 15 * u + 6 * u * u);

            // Time warps (original time fraction -> new time fraction) for Retimed: the slope is how much
            // slower that part of the movement becomes.

            /// <summary>Start 1.67x slower, end 3x faster than the gesture's natural timing.</summary>
            public static double SlowStartFastEnd(double u) => 0.33 * u + 0.67 * (1 - (1 - u) * (1 - u));

            /// <summary>Start 3x faster, end 1.67x slower.</summary>
            public static double FastStartSlowEnd(double u) => 0.33 * u + 0.67 * u * u;

            /// <summary>Start 2.6x slower, end 5x faster (a very hesitant start).</summary>
            public static double VerySlowStart(double u) => 0.2 * u + 0.8 * (1 - (1 - u) * (1 - u) * (1 - u));
        }

        internal static class Geo
        {
            public static float Gaussian(Random random)
            {
                double u1 = 1.0 - random.NextDouble(), u2 = random.NextDouble();
                return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2));
            }

            public static Vec3 Gaussian3(Random random) => new Vec3(Gaussian(random), Gaussian(random), Gaussian(random));

            public static Vec3 RandomUnit(Random random)
            {
                while (true)
                {
                    var v = new Vec3((float)(random.NextDouble() * 2 - 1), (float)(random.NextDouble() * 2 - 1), (float)(random.NextDouble() * 2 - 1));
                    if (v.Length > 0.1f && v.Length <= 1f)
                        return v.Normalized;
                }
            }

            /// <summary>v rotated by up to maxDegrees about a random axis.</summary>
            public static Vec3 Tilt(Vec3 v, Random random, double maxDegrees) =>
                PathMath.Rotate(v, RandomUnit(random), maxDegrees * random.NextDouble());

            public static Vec3 Slerp(Vec3 a, Vec3 b, double s)
            {
                double theta = Math.Acos(Math.Max(-1.0, Math.Min(1.0, Vec3.Dot(a, b))));
                if (theta < 1e-4)
                    return Vec3.Lerp(a, b, (float)s).Normalized;
                double wa = Math.Sin((1 - s) * theta) / Math.Sin(theta), wb = Math.Sin(s * theta) / Math.Sin(theta);
                return (a * (float)wa + b * (float)wb).Normalized;
            }
        }

        /// <summary>Hand-made pose streams (game space, 1 cm jitter per axis): paths with any speed profile, arm movements, jumps.</summary>
        internal sealed class Player
        {
            private readonly double _frameTime;
            private readonly double _noise;

            public Player(int seed, double fps = 30, double noise = 0.01)
            {
                Random = new Random(seed);
                _frameTime = 1.0 / fps;
                _noise = noise;
                Position = GestureSynth.DefaultRestPosition;
            }

            public Random Random { get; }
            public List<WandPose> Poses { get; } = new List<WandPose>();
            public double Time { get; private set; }
            public Vec3 Position { get; private set; }
            public Arm CurrentArm { get; private set; }

            public double U(double min, double max) => min + (max - min) * Random.NextDouble();

            public Vec3 Offset(double size) => new Vec3((float)U(-size, size), (float)U(-size, size), (float)U(-size, size));

            public Player At(Vec3 position) { Position = position; return this; }

            public Player SetArm(Arm arm) { CurrentArm = arm; Position = arm.Tip; return this; }

            /// <summary>The tip jumps (a skeleton glitch): the next frame is already there.</summary>
            public Player Jump(Vec3 offset) { Position += offset; return this; }

            public Player Idle(double seconds) => seconds <= 0 ? this : Animate(seconds, u => Position);

            public Player Frames(int count) => Animate(count * _frameTime, u => Position);

            /// <summary>Moves along an absolute path; profile maps the time fraction to the fraction of the path length.</summary>
            public Player Follow(IReadOnlyList<Vec3> path, double seconds, Func<double, double> profile)
            {
                var arc = new double[path.Count];
                for (int i = 1; i < path.Count; i++)
                    arc[i] = arc[i - 1] + Vec3.Distance(path[i - 1], path[i]);
                return Animate(seconds, u => PointAt(path, arc, profile(u) * arc[arc.Length - 1]));
            }

            /// <summary>Joint-space move (both arm segments turn together, min-jerk timing).</summary>
            public Player MoveArm(Arm target, double seconds)
            {
                Arm from = CurrentArm;
                return Animate(seconds, u =>
                {
                    double s = Profiles.MinJerk(u);
                    CurrentArm = new Arm(Geo.Slerp(from.U, target.U, s), Geo.Slerp(from.F, target.F, s));
                    return CurrentArm.Tip;
                });
            }

            /// <summary>The forearm swings about an axis by +-amplitude degrees (waving, scratching).</summary>
            public Player Swing(double seconds, Vec3 axis, double amplitudeDegrees, double hz)
            {
                Arm from = CurrentArm;
                Vec3 unitAxis = axis.Normalized;
                return Animate(seconds, u =>
                {
                    double angle = amplitudeDegrees * Math.Sin(2 * Math.PI * hz * u * seconds);
                    CurrentArm = new Arm(from.U, PathMath.Rotate(from.F, unitAxis, angle));
                    return CurrentArm.Tip;
                });
            }

            /// <summary>Emits frames for the given time; tipAt(u) is the noise-free tip at time fraction u in (0, 1].</summary>
            public Player Animate(double seconds, Func<double, Vec3> tipAt)
            {
                int frames = Math.Max(1, (int)Math.Round(seconds / _frameTime));
                for (int f = 1; f <= frames; f++)
                {
                    Position = tipAt((double)f / frames);
                    Poses.Add(new WandPose
                    {
                        Time = Time,
                        Tracked = true,
                        Position = Position + Geo.Gaussian3(Random) * (float)_noise,
                        Direction = Vec3.Forward,
                        ScreenX = 0.5f,
                        ScreenY = 0.5f,
                    });
                    Time += _frameTime;
                }
                return this;
            }

            private static Vec3 PointAt(IReadOnlyList<Vec3> path, double[] arc, double distance)
            {
                if (distance <= 0) return path[0];
                int last = path.Count - 1;
                if (distance >= arc[last]) return path[last];
                int i = 1;
                while (arc[i] < distance) i++;
                double span = arc[i] - arc[i - 1];
                return Vec3.Lerp(path[i - 1], path[i], span > 1e-12 ? (float)((distance - arc[i - 1]) / span) : 0f);
            }
        }
    }
}
