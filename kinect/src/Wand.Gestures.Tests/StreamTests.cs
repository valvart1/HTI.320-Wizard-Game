using System;
using System.Collections.Generic;
using System.Linq;
using Wand.Gestures.Synthetic;
using Xunit.Abstractions;

namespace Wand.Gestures.Tests
{
    /// <summary>
    /// Stream behaviour: no events for idle/drift/twitches, lost tracking, sensor stalls, too_long,
    /// Reset, and the CastStarted -> exactly-one-result pairing under random abuse.
    /// </summary>
    public class StreamTests
    {
        private static readonly GestureClassifier SharedClassifier = new GestureClassifier(GestureTemplates.CreateDefault(), new RecognizerOptions());
        private readonly ITestOutputHelper _output;

        public StreamTests(ITestOutputHelper output) { _output = output; }

        private static TemplateGestureRecognizer NewRecognizer() => new TemplateGestureRecognizer(SharedClassifier);

        private static GestureShape Circle(GestureSynth synth, double duration = 0.9)
        {
            GestureShape shape = synth.RandomShape(SpellBook.Circle);
            shape.Duration = duration;
            shape.Scale = 1.0;
            return shape;
        }

        // ------------------------------------------------------------------ nothing happens

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void IdleJitter_60Seconds_NoEvents(int seed)
        {
            List<WandPose> poses = new GestureSynth(seed).Idle(60).ToList();
            Assert.Empty(TestUtil.Run(NewRecognizer(), poses));
        }

        [Theory]
        [InlineData(11)]
        [InlineData(12)]
        [InlineData(13)]
        [InlineData(14)]
        [InlineData(15)]
        public void SlowMovement_60Seconds_NoEvents(int seed)
        {
            var synth = new GestureSynth(seed);
            List<WandPose> poses = synth.Drift(60, maxSpeed: 0.3).ToList();
            Assert.True(poses.Last().Time > 59.5);
            Assert.Empty(TestUtil.Run(NewRecognizer(), poses));
        }

        [Fact]
        public void SlowMovement_NeverExceedsTheRequestedSpeed()
        {
            var synth = new GestureSynth(21) { NoiseStdDev = 0 };
            List<WandPose> poses = synth.Drift(20, maxSpeed: 0.3).ToList();
            double maxSpeed = 0;
            for (int i = 1; i < poses.Count; i++)
                maxSpeed = Math.Max(maxSpeed, Vec3.Distance(poses[i].Position, poses[i - 1].Position) / (poses[i].Time - poses[i - 1].Time));
            Assert.InRange(maxSpeed, 0.2, 0.3 + 1e-3);
        }

        [Fact]
        public void GestureStraightOutOfSlowMovement_IsRecognized()
        {
            int correct = 0;
            for (int seed = 0; seed < 40; seed++)
            {
                var synth = new GestureSynth(50 + seed);
                synth.Drift(synth.Uniform(1, 4), maxSpeed: 0.3); // ends while still drifting
                string gesture = TestUtil.AllGestures[seed % 4];
                GestureShape shape = synth.RandomShape(gesture);
                List<GestureEvent> events = TestUtil.Run(NewRecognizer(), synth.Perform(shape).Idle(1).ToList());
                Assert.Null(TestUtil.CheckPairing(events));
                if (TestUtil.Outcome(events) == gesture)
                {
                    correct++;
                    Assert.InRange(events.Last().Duration, 0.1f, (float)shape.Duration + 0.6f); // no long drift prefix
                }
            }
            Assert.True(correct >= 36, $"only {correct}/40 gestures recognized right after slow movement");
        }

        [Fact]
        public void SmallFastTwitches_NoEvents()
        {
            var synth = new GestureSynth(31);
            for (int i = 0; i < 100; i++)
            {
                synth.Idle(synth.Uniform(0.3, 0.8));
                // 2-9 cm in a random direction, fast (peak speed up to ~2 m/s)
                Vec3 direction = synth.RandomOffset(1).Normalized;
                synth.Move(direction * (float)synth.Uniform(0.02, 0.09), synth.Uniform(0.08, 0.2));
            }
            Assert.Empty(TestUtil.Run(NewRecognizer(), synth.Idle(1).ToList()));
        }

        [Fact]
        public void IdleWithStallsAndTrackingLoss_NoEvents()
        {
            var synth = new GestureSynth(41);
            synth.Idle(2).Gap(10).Idle(1).Untracked(3).Idle(1).Gap(0.5).Untracked(0.1).Idle(2);
            // the hand reappears 40 cm away (tracking glitch) while idle
            synth.StartAt(synth.Position + new Vec3(0.5f, 0.3f, 0f)).Idle(2);
            Assert.Empty(TestUtil.Run(NewRecognizer(), synth.ToList()));
        }

        [Fact]
        public void HandJointSnapsAwayAndBack_NoEvents()
        {
            // A Kinect glitch: the hand joint snaps 25 cm toward the screen (7.5 m/s, below MaxTipSpeed),
            // stays there for a moment and snaps back. Without the glitch rule that is a perfect thrust.
            for (int seed = 0; seed < 20; seed++)
            {
                var synth = new GestureSynth(42 + seed);
                Vec3 rest = synth.Position;
                synth.Idle(1).StartAt(rest + new Vec3(0f, 0f, 0.25f)).Idle(synth.Uniform(0.25, 0.6)).StartAt(rest).Idle(1);
                Assert.Empty(TestUtil.Run(NewRecognizer(), synth.ToList()));
            }
        }

        // ------------------------------------------------------------------ lost tracking / stalls

        [Fact]
        public void TrackingLostMidGesture_FailsWithLostTracking()
        {
            for (int seed = 0; seed < 10; seed++)
            {
                var synth = new GestureSynth(100 + seed);
                synth.Idle(0.5);
                double start = synth.Time;
                List<WandPose> poses = synth.Perform(Circle(synth)).Idle(1.5).ToList();
                // lose the hand for 0.5 s in the middle of the circle
                GestureSynth.DropTracking(poses, start + 0.45, start + 0.95);
                double lastTracked = poses.Last(p => p.Time < start + 0.45).Time;

                List<GestureEvent> events = TestUtil.Run(NewRecognizer(), poses);
                Assert.Equal(new[] { GestureEventKind.CastStarted, GestureEventKind.Failed }, events.Select(e => e.Kind));
                Assert.Equal("lost_tracking", events[1].Reason);
                // reported as soon as the hand has been gone for > 0.2 s, not when it comes back
                Assert.InRange(events[1].Time, lastTracked + 0.2, lastTracked + 0.2 + 0.034);
                Assert.True(events[1].Duration > 0.2f);
            }
        }

        [Theory]
        [InlineData(0.5)]
        [InlineData(1.0)]
        [InlineData(10.0)]
        public void SensorStallMidGesture_FailsWithLostTracking(double stallSeconds)
        {
            for (int seed = 0; seed < 10; seed++)
            {
                var synth = new GestureSynth(200 + seed);
                synth.Idle(0.5);
                double start = synth.Time;
                List<WandPose> poses = synth.Perform(Circle(synth)).Idle(1.5).ToList();
                // frames stop arriving in the middle of the circle; time jumps when they come back
                double stallAt = start + 0.45;
                int index = poses.FindIndex(p => p.Time >= stallAt);
                for (int i = index; i < poses.Count; i++)
                {
                    WandPose p = poses[i];
                    p.Time += stallSeconds;
                    poses[i] = p;
                }

                List<GestureEvent> events = TestUtil.Run(NewRecognizer(), poses);
                Assert.Equal(new[] { GestureEventKind.CastStarted, GestureEventKind.Failed }, events.Select(e => e.Kind));
                Assert.Equal("lost_tracking", events[1].Reason);
                Assert.Equal(poses[index].Time, events[1].Time, 6); // the first pose after the stall
            }
        }

        [Fact]
        public void ShortDropoutMidGesture_IsTolerated()
        {
            int recognized = 0;
            for (int seed = 0; seed < 20; seed++)
            {
                var synth = new GestureSynth(300 + seed);
                synth.Idle(0.5);
                double start = synth.Time;
                List<WandPose> poses = synth.Perform(Circle(synth)).Idle(1.5).ToList();
                GestureSynth.DropTracking(poses, start + 0.4, start + 0.5); // 0.1 s: 3 frames

                List<GestureEvent> events = TestUtil.Run(NewRecognizer(), poses);
                Assert.Null(TestUtil.CheckPairing(events));
                Assert.Equal(2, events.Count);
                if (TestUtil.Outcome(events) == SpellBook.Circle)
                    recognized++;
            }
            Assert.True(recognized >= 18, $"only {recognized}/20 circles with a 0.1 s dropout recognized");
        }

        [Fact]
        public void StallAfterTheMovementStopped_StillCompletesTheGesture()
        {
            var synth = new GestureSynth(400);
            synth.Idle(0.5);
            GestureShape shape = synth.RandomShape(SpellBook.SwipeUp);
            shape.Duration = 0.4;
            shape.Scale = 1.0;
            shape.RotationDegrees = 0;
            synth.Perform(shape).Idle(0.13).Gap(5).Idle(1); // the sensor stalls during the end-hold
            List<GestureEvent> events = TestUtil.Run(NewRecognizer(), synth.ToList());
            Assert.Equal(SpellBook.SwipeUp, TestUtil.Outcome(events));
        }

        [Fact]
        public void AfterLostTracking_TheRestOfTheMovementIsNotANewCast()
        {
            var synth = new GestureSynth(500);
            synth.Idle(0.5);
            double start = synth.Time;
            GestureShape shape = Circle(synth, duration: 2.0);
            shape.Turns = 2.0; // long circling
            List<WandPose> poses = synth.Perform(shape).Idle(1.5).ToList();
            GestureSynth.DropTracking(poses, start + 0.5, start + 0.9);

            List<GestureEvent> events = TestUtil.Run(NewRecognizer(), poses);
            Assert.Equal(new[] { GestureEventKind.CastStarted, GestureEventKind.Failed }, events.Select(e => e.Kind));
        }

        [Fact]
        public void GestureAfterLongStall_IsRecognized()
        {
            var synth = new GestureSynth(600);
            synth.Idle(1).Gap(10).Idle(0.5);
            GestureShape shape = synth.RandomShape(SpellBook.Thrust);
            shape.Duration = 0.3;
            shape.RotationDegrees = 0;
            List<GestureEvent> events = TestUtil.Run(NewRecognizer(), synth.Perform(shape).Idle(1).ToList());
            Assert.Equal(SpellBook.Thrust, TestUtil.Outcome(events));
        }

        // ------------------------------------------------------------------ too long

        [Fact]
        public void EndlessCircling_CastsTheCircleAfterItsFirstLoop_ThenNothingUntilTheWandRests()
        {
            // SegmenterOptions.ClosedLoop: the first lap is the spell, the other five are used up (1 Dec user study:
            // slow circles drawn again and again used to run into MaxDuration and fail with too_long).
            var synth = new GestureSynth(700);
            synth.Idle(0.5);
            GestureShape shape = Circle(synth, duration: 5.0);
            shape.Turns = 6;
            shape.Ease = 0.05;
            synth.Perform(shape).Idle(1.0);
            GestureShape thrust = synth.RandomShape(SpellBook.Thrust);
            thrust.Duration = 0.3;
            thrust.RotationDegrees = 0;
            synth.Perform(thrust).Idle(1.0);

            List<GestureEvent> events = TestUtil.Run(NewRecognizer(), synth.ToList());
            Assert.Equal(new[] { GestureEventKind.CastStarted, GestureEventKind.Recognized, GestureEventKind.CastStarted, GestureEventKind.Recognized },
                events.Select(e => e.Kind));
            Assert.Equal(SpellBook.Circle, events[1].Gesture);
            Assert.InRange(events[1].Time - events[0].Time, 0.0, 1.5); // a lap takes 5/6 s
            Assert.Equal(SpellBook.Thrust, events[3].Gesture);
        }

        [Fact]
        public void EndlessCircling_WithoutTheLoopRule_FailsTooLong_ThenNothingUntilTheWandRests()
        {
            var synth = new GestureSynth(700);
            synth.Idle(0.5);
            GestureShape shape = Circle(synth, duration: 5.0);
            shape.Turns = 6;
            shape.Ease = 0.05;
            synth.Perform(shape).Idle(1.0);
            GestureShape thrust = synth.RandomShape(SpellBook.Thrust);
            thrust.Duration = 0.3;
            thrust.RotationDegrees = 0;
            synth.Perform(thrust).Idle(1.0);

            var options = new RecognizerOptions();
            options.Segmenter.ClosedLoop = null;
            List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(GestureTemplates.CreateDefault(), options), synth.ToList());
            Assert.Equal(new[] { GestureEventKind.CastStarted, GestureEventKind.Failed, GestureEventKind.CastStarted, GestureEventKind.Recognized },
                events.Select(e => e.Kind));
            Assert.Equal("too_long", events[1].Reason);
            double maxDuration = new SegmenterOptions().MaxDuration; // 4 s
            Assert.InRange(events[1].Duration, maxDuration, maxDuration + 0.1);
            Assert.InRange(events[1].Time - events[0].Time, maxDuration - 0.5, maxDuration + 0.1);
            Assert.Equal(SpellBook.Thrust, events[3].Gesture);
        }

        // ------------------------------------------------------------------ reset / flush / time jumps

        [Fact]
        public void ResetDuringCast_NextUpdateReturnsLostTracking()
        {
            var synth = new GestureSynth(800);
            synth.Idle(0.5);
            List<WandPose> poses = synth.Perform(Circle(synth)).Idle(1).ToList();
            var recognizer = NewRecognizer();
            var events = new List<GestureEvent>();
            bool reset = false;
            foreach (WandPose pose in poses)
            {
                events.AddRange(recognizer.Update(pose));
                if (!reset && recognizer.IsCasting)
                {
                    recognizer.Reset();
                    reset = true;
                    Assert.True(recognizer.IsCasting); // the result is still owed
                }
            }
            Assert.True(reset);
            Assert.Null(TestUtil.CheckPairing(events));
            Assert.Equal(GestureEventKind.Failed, events[1].Kind);
            Assert.Equal("lost_tracking", events[1].Reason);
            Assert.False(recognizer.IsCasting);
        }

        [Fact]
        public void Flush_FinishesAnOpenCast()
        {
            var synth = new GestureSynth(900);
            synth.Idle(0.5);
            double start = synth.Time;
            List<WandPose> poses = synth.Perform(Circle(synth)).ToList();
            var recognizer = NewRecognizer();
            var events = TestUtil.Run(recognizer, poses.Where(p => p.Time < start + 0.5));
            Assert.Single(events); // CastStarted
            events.AddRange(recognizer.Flush());
            Assert.Null(TestUtil.CheckPairing(events));
            Assert.Equal("lost_tracking", events[1].Reason);
            Assert.Empty(recognizer.Flush());
        }

        [Fact]
        public void TimeJumpingBack_EndsTheCastAndStartsFresh()
        {
            var synth = new GestureSynth(950);
            synth.Idle(0.5);
            double start = synth.Time;
            List<WandPose> first = synth.Perform(Circle(synth)).ToList().Where(p => p.Time < start + 0.5).ToList();
            List<WandPose> replay = new GestureSynth(951).Idle(0.5).Perform(SpellBook.Thrust).Idle(1).ToList(); // starts at t = 0 again
            var recognizer = NewRecognizer();
            List<GestureEvent> events = TestUtil.Run(recognizer, first.Concat(replay));
            Assert.Equal(new[] { GestureEventKind.CastStarted, GestureEventKind.Failed, GestureEventKind.CastStarted, GestureEventKind.Recognized },
                events.Select(e => e.Kind));
            Assert.Equal("lost_tracking", events[1].Reason);
            Assert.Equal(SpellBook.Thrust, events[3].Gesture);
        }

        [Fact]
        public void DuplicateAndNaNPoses_AreIgnored()
        {
            var synth = new GestureSynth(960);
            synth.Idle(0.5);
            List<WandPose> poses = synth.Perform(SpellBook.SwipeUp).Idle(1).ToList();
            var noisy = new List<WandPose>();
            foreach (WandPose p in poses)
            {
                noisy.Add(p);
                noisy.Add(p); // duplicate frame
                WandPose bad = p;
                bad.Position = new Vec3(float.NaN, 0f, 0f);
                bad.Time += 0.001;
                noisy.Add(bad); // garbage position
            }
            Assert.Equal(SpellBook.SwipeUp, TestUtil.Outcome(TestUtil.Run(NewRecognizer(), noisy)));
        }

        // ------------------------------------------------------------------ pairing under random abuse

        [Fact]
        public void PairingInvariant_HoldsForRandomSequences()
        {
            int casts = 0, recognized = 0;
            for (int seed = 0; seed < 60; seed++)
            {
                var synth = new GestureSynth(10000 + seed);
                var random = synth.Random;
                var recognizer = NewRecognizer();
                var events = new List<GestureEvent>();
                for (int step = 0; step < 25; step++)
                {
                    int before = synth.Poses.Count;
                    switch (random.Next(9))
                    {
                        case 0: synth.Idle(synth.Uniform(0.05, 1.5)); break;
                        case 1: synth.Drift(synth.Uniform(0.5, 3), 0.3); break;
                        case 2: synth.Untracked(synth.Uniform(0.03, 1.0)); break;
                        case 3: synth.Gap(synth.Uniform(0.05, 10)); break;
                        case 4: synth.Move(synth.RandomOffset(0.08), synth.Uniform(0.05, 0.3)); break;
                        case 5: synth.StartAt(synth.Position + synth.RandomOffset(0.5)); break; // tracking glitch jump
                        default: synth.Perform(TestUtil.AllGestures[random.Next(4)]); break;
                    }
                    for (int i = before; i < synth.Poses.Count; i++)
                    {
                        events.AddRange(recognizer.Update(synth.Poses[i]));
                        if (random.Next(400) == 0)
                            recognizer.Reset();
                    }
                }
                foreach (WandPose pose in new GestureSynth(seed, startTime: synth.Time).StartAt(synth.Position).Idle(1).Poses)
                    events.AddRange(recognizer.Update(pose));

                string error = TestUtil.CheckPairing(events);
                Assert.True(error == null, $"seed {seed}: {error}");
                Assert.False(recognizer.IsCasting);
                casts += events.Count(e => e.Kind == GestureEventKind.CastStarted);
                recognized += events.Count(e => e.Kind == GestureEventKind.Recognized);
            }
            _output.WriteLine($"{casts} casts, {recognized} recognized");
            Assert.True(casts > 100); // the sequences really exercised the recognizer
        }
    }
}
