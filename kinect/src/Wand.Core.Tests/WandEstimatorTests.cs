using System;
using static Wand.Core.Tests.TestBodies;

namespace Wand.Core.Tests
{
    public class WandEstimatorTests
    {
        private const double Dt = 1.0 / 30.0;
        private static readonly Vec3 Shoulder = new Vec3(0.0f, 0.4f, 2.0f); // SpineShoulder in Kinect space

        [Fact]
        public void ToGameSpaceFollowsTheProtocol()
        {
            // game = (kx - sx, ky - sy, -(kz - sz))
            var game = WandEstimator.ToGameSpace(new Vec3(0.5f, 0.3f, 1.5f), new Vec3(0.1f, 0.4f, 2.0f));
            AssertVec.Near(new Vec3(0.4f, -0.1f, 0.5f), game);

            // A point closer to the sensor than the shoulders is in front of the player: +z.
            Assert.True(WandEstimator.ToGameSpace(new Vec3(0f, 0f, 1.0f), new Vec3(0f, 0f, 2.0f)).Z > 0f);

            Assert.Equal(new Vec3(0.1f, 0.2f, 0.9f), WandEstimator.ToGameDirection(new Vec3(0.1f, 0.2f, -0.9f)));
        }

        [Fact]
        public void ArmPointingAtTheSensorGivesForwardWand()
        {
            // Elbow (0.2, 0.2, 1.8) -> hand (0.2, 0.2, 1.5): pointing at the sensor (-Z Kinect = +z game).
            // Tip (Kinect) = hand + (0,0,-1)*0.25 = (0.2, 0.2, 1.25); game = (0.2, -0.2, 0.75).
            // Screen: x = (0.2 + 0.55) / 1.1 = 0.6818, y = (-0.2 + 0.35) / 0.8 = 0.1875.
            var estimator = new WandEstimator();
            var body = Arm(1, Shoulder, new Vec3(0.2f, 0.2f, 1.8f), new Vec3(0.2f, 0.2f, 1.5f));

            WandPose pose = estimator.Update(5.0, body);

            Assert.True(pose.Tracked);
            Assert.Equal(5.0, pose.Time);
            AssertVec.Near(new Vec3(0.2f, -0.2f, 0.75f), pose.Position);
            AssertVec.Near(new Vec3(0f, 0f, 1f), pose.Direction);
            Assert.Equal(0.75f / 1.1f, pose.ScreenX, 1e-5);
            Assert.Equal(0.1875f, pose.ScreenY, 1e-5);
            Assert.Equal(0f, pose.Speed);
        }

        [Fact]
        public void AngledArmHandComputed()
        {
            // Forearm (0.3,0.1,1.9) -> (0.3,0.4,1.5) = (0, 0.3, -0.4), length 0.5, unit (0, 0.6, -0.8).
            // Tip (Kinect) = (0.3, 0.4 + 0.15, 1.5 - 0.2) = (0.3, 0.55, 1.3); game = (0.3, 0.15, 0.7).
            // Direction (game) = (0, 0.6, 0.8). Screen = (0.85 / 1.1, 0.5 / 0.8) = (0.7727, 0.625).
            var estimator = new WandEstimator();
            var body = Arm(1, Shoulder, new Vec3(0.3f, 0.1f, 1.9f), new Vec3(0.3f, 0.4f, 1.5f));

            WandPose pose = estimator.Update(1.0, body);

            AssertVec.Near(new Vec3(0.3f, 0.15f, 0.7f), pose.Position);
            AssertVec.Near(new Vec3(0f, 0.6f, 0.8f), pose.Direction);
            Assert.Equal(0.85f / 1.1f, pose.ScreenX, 1e-5);
            Assert.Equal(0.625f, pose.ScreenY, 1e-5);
        }

        [Fact]
        public void WandLengthOptionMovesTheTip()
        {
            var estimator = new WandEstimator(new WandEstimatorOptions { WandLength = 0.5f });
            var body = Arm(1, Shoulder, new Vec3(0.2f, 0.2f, 1.8f), new Vec3(0.2f, 0.2f, 1.5f));
            AssertVec.Near(new Vec3(0.2f, -0.2f, 1.0f), estimator.Update(1.0, body).Position);
        }

        [Fact]
        public void LeftHandedUsesTheLeftArm()
        {
            // Mirror image of AngledArmHandComputed on the left arm; the right arm is not tracked.
            var body = Arm(1, Shoulder, new Vec3(-0.3f, 0.1f, 1.9f), new Vec3(-0.3f, 0.4f, 1.5f), left: true);

            var leftEstimator = new WandEstimator(new WandEstimatorOptions { LeftHanded = true });
            Assert.Equal(JointId.HandLeft, leftEstimator.HandJoint);
            WandPose pose = leftEstimator.Update(1.0, body);
            Assert.True(pose.Tracked);
            AssertVec.Near(new Vec3(-0.3f, 0.15f, 0.7f), pose.Position);
            AssertVec.Near(new Vec3(0f, 0.6f, 0.8f), pose.Direction);
            Assert.Equal(0.25f / 1.1f, pose.ScreenX, 1e-5);

            var rightEstimator = new WandEstimator();
            Assert.Equal(JointId.HandRight, rightEstimator.HandJoint);
            Assert.False(rightEstimator.Update(1.0, body).Tracked);
        }

        [Fact]
        public void ScreenCoordinatesAreClamped()
        {
            var estimator = new WandEstimator();
            // Far up and right: tip game (1.5, 0.8, 0.65) is outside the box -> (1, 1).
            var upRight = PointingAtSensor(1, Shoulder, new Vec3(1.5f, 1.2f, 1.6f));
            WandPose pose = estimator.Update(1.0, upRight);
            Assert.Equal(1f, pose.ScreenX);
            Assert.Equal(1f, pose.ScreenY);

            estimator.Reset();
            var downLeft = PointingAtSensor(1, Shoulder, new Vec3(-1.5f, -0.6f, 1.6f));
            pose = estimator.Update(1.0, downLeft);
            Assert.Equal(0f, pose.ScreenX);
            Assert.Equal(0f, pose.ScreenY);
        }

        [Fact]
        public void CustomScreenBoxIsUsed()
        {
            var options = new WandEstimatorOptions { ScreenMinX = 0f, ScreenMaxX = 0.4f, ScreenMinY = -0.4f, ScreenMaxY = 0f };
            var estimator = new WandEstimator(options);
            WandPose pose = estimator.Update(1.0, Arm(1, Shoulder, new Vec3(0.2f, 0.2f, 1.8f), new Vec3(0.2f, 0.2f, 1.5f)));
            Assert.Equal(0.5f, pose.ScreenX, 1e-5);   // tip x 0.2 in [0, 0.4]
            Assert.Equal(0.5f, pose.ScreenY, 1e-5);   // tip y -0.2 in [-0.4, 0]
        }

        [Fact]
        public void UntrackedHandHoldsTheLastGoodValuesWithZeroSpeed()
        {
            var estimator = new WandEstimator();
            WandPose good = default;
            for (int i = 0; i < 10; i++)
            {
                // Moving to the right at 1 m/s so that speed is clearly non-zero.
                var hand = new Vec3(0.2f + (float)(i * Dt), 0.2f, 1.5f);
                good = estimator.Update(i * Dt, PointingAtSensor(1, Shoulder, hand));
            }
            Assert.True(good.Speed > 0.3f);

            var lostHand = PointingAtSensor(1, Shoulder, new Vec3(0.5f, 0.2f, 1.5f));
            lostHand[JointId.HandRight] = new JointSample(new Vec3(9f, 9f, 9f), TrackingLevel.NotTracked);
            AssertHeld(good, estimator.Update(10 * Dt, lostHand), 10 * Dt);

            AssertHeld(good, estimator.Update(11 * Dt, null), 11 * Dt);

            var noShoulder = PointingAtSensor(1, Shoulder, new Vec3(0.5f, 0.2f, 1.5f));
            noShoulder[JointId.SpineShoulder] = new JointSample(Shoulder, TrackingLevel.NotTracked);
            AssertHeld(good, estimator.Update(12 * Dt, noShoulder), 12 * Dt);
        }

        private static void AssertHeld(WandPose good, WandPose held, double time)
        {
            Assert.False(held.Tracked);
            Assert.Equal(time, held.Time);
            Assert.Equal(good.Position, held.Position);
            Assert.Equal(good.Direction, held.Direction);
            Assert.Equal(good.ScreenX, held.ScreenX);
            Assert.Equal(good.ScreenY, held.ScreenY);
            Assert.Equal(0f, held.Speed);
        }

        [Fact]
        public void BeforeTheFirstTrackedFrameTheWandPointsForwardFromTheShoulders()
        {
            var estimator = new WandEstimator();
            WandPose pose = estimator.Update(0.0, null);
            Assert.False(pose.Tracked);
            Assert.Equal(Vec3.Zero, pose.Position);
            Assert.Equal(Vec3.Forward, pose.Direction);
            Assert.Equal(0f, pose.Speed);
        }

        [Fact]
        public void InferredHandStillCountsAsTracked()
        {
            var estimator = new WandEstimator();
            var body = PointingAtSensor(1, Shoulder, new Vec3(0.2f, 0.2f, 1.5f));
            body[JointId.HandRight] = new JointSample(body[JointId.HandRight].Position, TrackingLevel.Inferred);
            Assert.True(estimator.Update(1.0, body).Tracked);
        }

        [Fact]
        public void SpeedFollowsASteadyMovement()
        {
            var estimator = new WandEstimator();
            WandPose pose = default;
            for (int i = 0; i <= 60; i++)
            {
                var hand = new Vec3(-0.5f + (float)(i * Dt), 0.2f, 1.5f); // 1 m/s to the right
                pose = estimator.Update(i * Dt, PointingAtSensor(1, Shoulder, hand));
            }
            Assert.InRange(pose.Speed, 0.95f, 1.05f);
        }

        [Fact]
        public void NoSpeedSpikeAcrossATenSecondStall()
        {
            var estimator = new WandEstimator();
            double t = 0;
            for (int i = 0; i <= 30; i++, t = i * Dt)
                estimator.Update(t, PointingAtSensor(1, Shoulder, new Vec3(0.5f * (float)t, 0.2f, 1.5f)));

            // The sensor stalls for 10 s; meanwhile the player moved the hand 1 m.
            t += 10.0;
            var moved = PointingAtSensor(1, Shoulder, new Vec3(-0.5f, -0.3f, 1.5f));
            WandPose resumed = estimator.Update(t, moved);

            Assert.True(resumed.Tracked);
            Assert.Equal(0f, resumed.Speed);
            // The filter restarted at the new pose instead of sliding over from the old one.
            AssertVec.Near(new Vec3(-0.5f, -0.7f, 0.75f), resumed.Position);

            for (int i = 1; i <= 30; i++)
            {
                WandPose pose = estimator.Update(t + i * Dt, moved);
                Assert.True(pose.Speed < 0.01f, $"speed {pose.Speed} at frame {i} after the stall");
            }
        }

        [Fact]
        public void NoSpeedSpikeWhenTrackingReturnsAfterALongLoss()
        {
            var estimator = new WandEstimator();
            for (int i = 0; i <= 30; i++)
                estimator.Update(i * Dt, PointingAtSensor(1, Shoulder, new Vec3(0.2f, 0.2f, 1.5f)));

            // Frames keep coming but nobody is tracked for 10 s.
            double t = 1.0;
            for (; t < 11.0; t += Dt)
                Assert.Equal(0f, estimator.Update(t, null).Speed);

            var back = PointingAtSensor(1, Shoulder, new Vec3(-0.6f, 0.0f, 1.5f));
            WandPose resumed = estimator.Update(t, back);
            Assert.Equal(0f, resumed.Speed);
            AssertVec.Near(new Vec3(-0.6f, -0.4f, 0.75f), resumed.Position);
        }

        [Fact]
        public void ShortDropoutKeepsSmoothing()
        {
            var estimator = new WandEstimator();
            for (int i = 0; i <= 30; i++)
                estimator.Update(i * Dt, PointingAtSensor(1, Shoulder, new Vec3(0.2f, 0.2f, 1.5f)));

            estimator.Update(31 * Dt, null);
            // Back after 2 frames with a 20 cm jump: smoothed, so the tip has not reached it yet.
            WandPose pose = estimator.Update(32 * Dt, PointingAtSensor(1, Shoulder, new Vec3(0.4f, 0.2f, 1.5f)));
            Assert.True(pose.Tracked);
            Assert.InRange(pose.Position.X, 0.2001f, 0.3999f);
            Assert.True(pose.Speed > 0f);
        }

        [Fact]
        public void SingleFrameJointSwapIsCappedAtMaxSpeed()
        {
            // Glitch guard off, so the speed cap itself is tested.
            var estimator = new WandEstimator(new WandEstimatorOptions { GlitchMinJump = 0f });
            estimator.Update(0.0, PointingAtSensor(1, Shoulder, new Vec3(0.2f, 0.2f, 1.5f)));
            estimator.Update(Dt, PointingAtSensor(1, Shoulder, new Vec3(0.2f, 0.2f, 1.5f)));
            WandPose pose = estimator.Update(2 * Dt, PointingAtSensor(1, Shoulder, new Vec3(-3.0f, 0.2f, 1.5f)));
            Assert.True(pose.Tracked);
            Assert.InRange(pose.Speed, 0f, estimator.Options.MaxSpeed);
        }

        // ------------------------------------------------------------------ glitch guard

        [Fact]
        public void OneFrameHandSnap_IsNeverShown()
        {
            // The hand rests, then the Kinect hand joint snaps 30 cm toward the sensor for one frame.
            var estimator = new WandEstimator();
            var rest = new Vec3(0.2f, 0.2f, 1.5f);
            WandPose before = default;
            for (int i = 0; i <= 30; i++)
                before = estimator.Update(i * Dt, PointingAtSensor(1, Shoulder, rest));

            WandPose snap = estimator.Update(31 * Dt, PointingAtSensor(1, Shoulder, rest + new Vec3(0f, 0f, -0.3f)));
            Assert.False(snap.Tracked);
            Assert.Equal(before.Position, snap.Position);

            for (int i = 32; i <= 45; i++)
            {
                WandPose pose = estimator.Update(i * Dt, PointingAtSensor(1, Shoulder, rest));
                Assert.True(pose.Tracked);
                AssertVec.Near(before.Position, pose.Position, 1e-4f); // the filter never saw the snap
                Assert.True(pose.Speed < 0.01f);
            }
        }

        [Fact]
        public void HandSnapThatStays_RestartsTheFilterThere()
        {
            // The hand joint snaps 30 cm up and stays there. Smoothing would turn the snap into a fast
            // upward stroke; instead the wand jumps there in one step (the gesture recognizer treats such a
            // clean jump as a glitch), with no speed.
            var estimator = new WandEstimator();
            var rest = new Vec3(0.2f, 0.2f, 1.5f);
            for (int i = 0; i <= 30; i++)
                estimator.Update(i * Dt, PointingAtSensor(1, Shoulder, rest));

            var moved = PointingAtSensor(1, Shoulder, rest + new Vec3(0f, 0.3f, 0f));
            Assert.False(estimator.Update(31 * Dt, moved).Tracked);
            for (int i = 32; i <= 40; i++)
            {
                WandPose pose = estimator.Update(i * Dt, moved);
                Assert.True(pose.Tracked);
                AssertVec.Near(new Vec3(0.2f, 0.1f, 0.75f), pose.Position, 1e-4f); // rest was y = -0.2
                Assert.Equal(0f, pose.Speed);
            }
        }

        [Fact]
        public void VeryFastStartThatKeepsGoing_IsSmoothedInOneFrameLate()
        {
            // From rest the tip suddenly moves 15 cm per frame (4.5 m/s) and keeps going: held back for one
            // frame, then smoothed in (not restarted), so the speed carries on.
            var estimator = new WandEstimator();
            var rest = new Vec3(0.2f, 0.2f, 1.5f);
            for (int i = 0; i <= 30; i++)
                estimator.Update(i * Dt, PointingAtSensor(1, Shoulder, rest));

            Assert.False(estimator.Update(31 * Dt, PointingAtSensor(1, Shoulder, rest + new Vec3(0.15f, 0f, 0f))).Tracked);
            WandPose pose = estimator.Update(32 * Dt, PointingAtSensor(1, Shoulder, rest + new Vec3(0.30f, 0f, 0f)));
            Assert.True(pose.Tracked);
            Assert.InRange(pose.Position.X, 0.2f + 0.05f, 0.2f + 0.2999f);
            Assert.True(pose.Speed > 1f);
        }

        [Fact]
        public void FastRealMovement_IsNeverHeldBack()
        {
            // A quick 50 cm stab at the sensor in 0.2 s (minimum-jerk profile, peak ~4.7 m/s) from rest.
            var estimator = new WandEstimator();
            var rest = new Vec3(0.2f, 0.2f, 1.5f);
            for (int i = 0; i <= 30; i++)
                estimator.Update(i * Dt, PointingAtSensor(1, Shoulder, rest));
            for (int f = 1; f <= 12; f++)
            {
                double u = Math.Min(1.0, f / 6.0);
                float s = (float)(u * u * u * (10 - 15 * u + 6 * u * u));
                WandPose pose = estimator.Update((30 + f) * Dt, PointingAtSensor(1, Shoulder, rest + new Vec3(0f, 0f, -0.5f * s)));
                Assert.True(pose.Tracked, $"frame {f} was held back");
            }
        }

        [Fact]
        public void GlitchGuardCanBeTurnedOff()
        {
            var estimator = new WandEstimator(new WandEstimatorOptions { GlitchMinJump = 0f });
            var rest = new Vec3(0.2f, 0.2f, 1.5f);
            for (int i = 0; i <= 30; i++)
                estimator.Update(i * Dt, PointingAtSensor(1, Shoulder, rest));
            Assert.True(estimator.Update(31 * Dt, PointingAtSensor(1, Shoulder, rest + new Vec3(0f, 0f, -0.3f))).Tracked);
        }

        // ------------------------------------------------------------------ default filter tuning

        [Fact]
        public void DefaultFilter_KeepsUpWithQuickMovements_AndIsQuietAtRest()
        {
            Assert.Equal(10f, new WandEstimatorOptions().PositionBeta);

            // Steady 2 m/s to the right: the tip may trail the true position by only a little
            // (beta 1 would trail by ~10 cm and round off every zigzag corner).
            var estimator = new WandEstimator();
            WandPose pose = default;
            for (int i = 0; i <= 20; i++)
                pose = estimator.Update(i * Dt, PointingAtSensor(1, Shoulder, new Vec3(-0.5f + 2f * (float)(i * Dt), 0.2f, 1.5f)));
            float trueX = -0.5f + 2f * (float)(20 * Dt) - Shoulder.X;
            Assert.InRange(trueX - pose.Position.X, 0f, 0.03f);

            // At rest with 1 cm of Gaussian jitter per axis, most of the jitter is still removed
            // (beta 10 keeps ~45% of it, beta 1 ~33%).
            var random = new Random(5);
            float Noise() => (float)(0.01 * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble()));
            estimator = new WandEstimator();
            var rest = new Vec3(0.2f, 0.2f, 1.5f);
            var raw = new System.Collections.Generic.List<Vec3>();
            var filtered = new System.Collections.Generic.List<Vec3>();
            for (int i = 0; i < 300; i++)
            {
                var hand = rest + new Vec3(Noise(), Noise(), Noise());
                pose = estimator.Update(i * Dt, Arm(1, Shoulder, hand + new Vec3(0f, 0f, 0.3f), hand));
                Assert.True(pose.Tracked); // jitter is never mistaken for a glitch
                if (i >= 30)
                {
                    raw.Add(hand);
                    filtered.Add(pose.Position);
                }
            }
            Assert.InRange(Rms(filtered), 0.0, 0.6 * Rms(raw));
        }

        /// <summary>Root mean square distance from the mean point.</summary>
        private static double Rms(System.Collections.Generic.List<Vec3> points)
        {
            var mean = new Vec3(0f, 0f, 0f);
            foreach (Vec3 p in points) mean += p / points.Count;
            double sum = 0;
            foreach (Vec3 p in points) sum += (p - mean).LengthSquared;
            return Math.Sqrt(sum / points.Count);
        }

        [Fact]
        public void NewTrackingIdRestartsTheFilters()
        {
            var estimator = new WandEstimator();
            for (int i = 0; i <= 10; i++)
                estimator.Update(i * Dt, PointingAtSensor(1, Shoulder, new Vec3(0.2f, 0.2f, 1.5f)));

            WandPose pose = estimator.Update(11 * Dt, PointingAtSensor(2, Shoulder, new Vec3(-0.3f, 0.3f, 1.5f)));
            AssertVec.Near(new Vec3(-0.3f, -0.1f, 0.75f), pose.Position);
            Assert.Equal(0f, pose.Speed);
        }

        [Fact]
        public void DuplicateOrOlderFramesAreIgnored()
        {
            var estimator = new WandEstimator();
            estimator.Update(1.0, PointingAtSensor(1, Shoulder, new Vec3(0.2f, 0.2f, 1.5f)));
            WandPose last = estimator.Update(1.0 + Dt, PointingAtSensor(1, Shoulder, new Vec3(0.21f, 0.2f, 1.5f)));

            WandPose duplicate = estimator.Update(1.0 + Dt, PointingAtSensor(1, Shoulder, new Vec3(0.9f, 0.9f, 1.0f)));
            Assert.Equal(last, duplicate);
            WandPose older = estimator.Update(1.0, null);
            Assert.Equal(last, older);
        }

        [Fact]
        public void TimeJumpingFarBackwardsStartsFresh()
        {
            // e.g. a replay that loops back to its beginning.
            var estimator = new WandEstimator();
            for (int i = 0; i <= 10; i++)
                estimator.Update(50.0 + i * Dt, PointingAtSensor(1, Shoulder, new Vec3(0.2f, 0.2f, 1.5f)));

            WandPose pose = estimator.Update(0.0, PointingAtSensor(1, Shoulder, new Vec3(-0.3f, 0.3f, 1.5f)));
            Assert.True(pose.Tracked);
            AssertVec.Near(new Vec3(-0.3f, -0.1f, 0.75f), pose.Position);
            Assert.Equal(0f, pose.Speed);
        }

        [Fact]
        public void HandTipNudgesTheDirectionOnlyWhenReliable()
        {
            // Forearm points straight at the sensor; the fingers (wrist -> hand tip) point 30 degrees up.
            var elbow = new Vec3(0.2f, 0.2f, 1.8f);
            var wrist = new Vec3(0.2f, 0.2f, 1.6f);
            var hand = new Vec3(0.2f, 0.2f, 1.5f);
            var tipUp = wrist + new Vec3(0f, 0.5f, -0.8660254f) * 0.15f;

            BodyFrame Body(Vec3 handTip, TrackingLevel tipState)
            {
                var body = WithShoulder(1, Shoulder);
                body[JointId.ElbowRight] = new JointSample(elbow, TrackingLevel.Tracked);
                body[JointId.WristRight] = new JointSample(wrist, TrackingLevel.Tracked);
                body[JointId.HandRight] = new JointSample(hand, TrackingLevel.Tracked);
                body[JointId.HandTipRight] = new JointSample(handTip, tipState);
                return body;
            }

            // Tracked hand tip: forearm + 0.3 * fingers = (0, 0.15, -1.2598) -> 6.8 degrees up.
            Vec3 nudged = new WandEstimator().Update(1.0, Body(tipUp, TrackingLevel.Tracked)).Direction;
            AssertVec.Near(new Vec3(0f, 0.11821f, 0.99299f), nudged, 1e-4f);

            // Inferred hand tip is ignored.
            Vec3 inferred = new WandEstimator().Update(1.0, Body(tipUp, TrackingLevel.Inferred)).Direction;
            AssertVec.Near(Vec3.Forward, inferred);

            // A hand tip pointing backwards (> 60 degrees off the forearm) is a glitch and is ignored.
            var tipBack = wrist + new Vec3(0f, 0.1f, 0.15f);
            Vec3 glitch = new WandEstimator().Update(1.0, Body(tipBack, TrackingLevel.Tracked)).Direction;
            AssertVec.Near(Vec3.Forward, glitch);

            // HandTipWeight = 0 turns the nudge off.
            var forearmOnly = new WandEstimator(new WandEstimatorOptions { HandTipWeight = 0f });
            AssertVec.Near(Vec3.Forward, forearmOnly.Update(1.0, Body(tipUp, TrackingLevel.Tracked)).Direction);
        }

        [Fact]
        public void FallsBackToWristWhenTheElbowIsLostAndThenKeepsTheLastDirection()
        {
            var estimator = new WandEstimator();
            var body = Arm(1, Shoulder, new Vec3(0.3f, 0.1f, 1.9f), new Vec3(0.3f, 0.4f, 1.5f));
            WandPose first = estimator.Update(0.0, body);

            // Elbow lost: wrist (70% along the forearm) -> hand gives the same line.
            body[JointId.ElbowRight] = new JointSample(Vec3.Zero, TrackingLevel.NotTracked);
            WandPose second = estimator.Update(Dt, body);
            Assert.True(second.Tracked);
            AssertVec.Near(first.Direction, second.Direction, 1e-4f);

            // Elbow and wrist lost: keep pointing the same way.
            body[JointId.WristRight] = new JointSample(Vec3.Zero, TrackingLevel.NotTracked);
            WandPose third = estimator.Update(2 * Dt, body);
            Assert.True(third.Tracked);
            AssertVec.Near(first.Direction, third.Direction, 1e-4f);
            AssertVec.Near(first.Position, third.Position, 1e-4f);
        }

        [Fact]
        public void OutputIsAlwaysFiniteWithGarbageJoints()
        {
            var estimator = new WandEstimator();
            var body = PointingAtSensor(1, Shoulder, new Vec3(0.2f, 0.2f, 1.5f));
            body[JointId.HandRight] = new JointSample(new Vec3(float.NaN, 0f, 0f), TrackingLevel.Tracked);
            WandPose pose = estimator.Update(0.0, body);
            Assert.False(pose.Tracked);
            Assert.True(pose.Position.IsFinite && pose.Direction.IsFinite);

            // Elbow at the same spot as the hand: no direction, falls back without NaN.
            var collapsed = PointingAtSensor(1, Shoulder, new Vec3(0.2f, 0.2f, 1.5f));
            collapsed[JointId.ElbowRight] = new JointSample(new Vec3(0.2f, 0.2f, 1.5f), TrackingLevel.Tracked);
            collapsed[JointId.WristRight] = new JointSample(new Vec3(0.2f, 0.2f, 1.5f), TrackingLevel.Tracked);
            pose = estimator.Update(Dt, collapsed);
            Assert.True(pose.Tracked);
            Assert.True(pose.Position.IsFinite && pose.Direction.IsFinite);
            Assert.False(float.IsNaN(pose.Speed));
        }
    }
}
