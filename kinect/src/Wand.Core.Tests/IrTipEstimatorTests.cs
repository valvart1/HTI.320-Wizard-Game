using System;
using System.Collections.Generic;
using Wand.Core.IrTip;

namespace Wand.Core.Tests
{
    /// <summary>
    /// The WandEstimator with the infrared tip: no change without a tip; the direction turns to the tape slowly, follows
    /// it while it stays seen, keeps it through dropouts and hands back to the skeleton slowly; implausible tapes are
    /// ignored; the farther root is used when the arm points away from the camera.
    /// </summary>
    public class IrTipEstimatorTests
    {
        private const double Frame = 1.0 / 30.0;
        private const float TurnPerFrame = 2f;   // IrTipTurnRate 60 degrees/s at 30 fps
        private const float FadePerFrame = 1.5f; // IrTipFadeRate 45 degrees/s
        private static readonly Vec3 Shoulder = new Vec3(0f, 0.3f, 2.2f);
        // The forearm along +x (the skeleton points right), the hand left of the camera's axis: every tape below lies left
        // of the axis too, so the arm never points away from the camera along a tape's ray and the nearer root is kept.
        private static readonly Vec3 Elbow = new Vec3(-0.75f, 0.0f, 2.0f);
        private static readonly Vec3 Hand = new Vec3(-0.45f, 0.0f, 2.0f);
        private static readonly Vec3 Right = new Vec3(1f, 0f, 0f);

        /// <summary>A wand pointing up and toward the sensor: 90 degrees from the forearm; its tip is the root nearer the camera.</summary>
        private static readonly Vec3 TapeDirection = new Vec3(0f, 0.6f, -0.8f);

        private static IrTipObservation TipAt(Vec3 hand, Vec3 direction, float length = 0.37f) => new IrTipObservation
        {
            Found = true,
            PixelX = 300f,
            PixelY = 150f,
            Size = 12,
            Peak = 65535,
            TipCamera = hand + direction.Normalized * length,
            ImpliedLength = 0.3f,
            WandLength = length,
        };

        /// <summary>The direction <paramref name="degrees"/> from +x toward <see cref="TapeDirection"/>.</summary>
        private static Vec3 Between(float degrees)
        {
            double a = degrees * Math.PI / 180.0;
            return (Right * (float)Math.Cos(a) + TapeDirection * (float)Math.Sin(a)).Normalized;
        }

        private static BodyFrame ArmBody(ulong id = 1) => TestBodies.Arm(id, Shoulder, Elbow, Hand);

        private static float AngleDegrees(Vec3 a, Vec3 b) =>
            (float)(Math.Acos(Math.Max(-1f, Math.Min(1f, Vec3.Dot(a.Normalized, b.Normalized)))) * 180.0 / Math.PI);

        /// <summary>A realistic stream: the arm sweeps and wobbles, the body drops out twice and the hand glitches once.</summary>
        private static List<(double Time, BodyFrame Body)> MovingArm()
        {
            var random = new Random(5);
            var frames = new List<(double, BodyFrame)>();
            for (int i = 0; i < 240; i++)
            {
                double t = 10.0 + i * Frame;
                if (i == 50 || i == 51 || (i >= 120 && i < 140))
                {
                    frames.Add((t, null));
                    continue;
                }
                float sweep = (float)Math.Sin(t * 2.1);
                Vec3 elbow = new Vec3(0.15f, -0.05f + 0.1f * sweep, 2.0f);
                Vec3 hand = elbow + new Vec3(0.25f * (float)Math.Cos(t * 1.3), 0.2f * sweep, -0.15f)
                            + new Vec3((float)random.NextDouble() * 0.004f, (float)random.NextDouble() * 0.004f, 0f);
                if (i == 90)
                    hand += new Vec3(0f, 0f, -0.35f); // a one-frame snap of the hand joint (the glitch guard)
                BodyFrame body = TestBodies.Arm(7, Shoulder, elbow, hand);
                body[JointId.HandTipRight] = new JointSample(hand + (hand - elbow).Normalized * 0.08f + new Vec3(0f, 0.02f, 0f), TrackingLevel.Tracked);
                frames.Add((t, body));
            }
            return frames;
        }

        /// <summary>An estimator that has followed the tape at <paramref name="direction"/> for 2 s; returns the time of the next frame.</summary>
        private static double Following(WandEstimator estimator, Vec3 direction)
        {
            double t = 0;
            for (int i = 0; i < 60; i++, t += Frame)
                estimator.Update(t, ArmBody(), TipAt(Hand, direction));
            Assert.Equal(IrTipSteering.Following, estimator.IrTipSteering);
            Assert.Equal(AngleDegrees(direction, Right), estimator.IrTipAngle, 0.05f);
            return t;
        }

        [Fact]
        public void WithoutATip_TheOutputIsExactlyAsBefore()
        {
            var plain = new WandEstimator();
            var withNull = new WandEstimator();
            var withNotFound = new WandEstimator();
            var notFound = new IrTipObservation { Found = false, WandLength = 0.37f };

            foreach (var (time, body) in MovingArm())
            {
                WandPose a = plain.Update(time, body);
                WandPose b = withNull.Update(time, body, null);
                WandPose c = withNotFound.Update(time, body, notFound);
                foreach (WandPose other in new[] { b, c })
                {
                    Assert.Equal(a.Time, other.Time);
                    Assert.Equal(a.Tracked, other.Tracked);
                    Assert.Equal(a.Position, other.Position);   // exact, not approximately
                    Assert.Equal(a.Direction, other.Direction);
                    Assert.Equal(a.ScreenX, other.ScreenX);
                    Assert.Equal(a.ScreenY, other.ScreenY);
                    Assert.Equal(a.Speed, other.Speed);
                }
                Assert.Equal(IrTipSteering.None, withNotFound.IrTipSteering);
                Assert.Equal(0f, withNotFound.IrTipAngle);
            }
        }

        [Fact]
        public void TheTapeAppears_TheDirectionTurnsToItAtTheTurnRate_ThenFollowsIt()
        {
            var estimator = new WandEstimator();
            BodyFrame body = ArmBody();
            IrTipObservation tip = TipAt(Hand, TapeDirection);
            Vec3 tapeGame = WandEstimator.ToGameDirection(TapeDirection.Normalized);
            double t = 0;

            WandPose pose = default(WandPose);
            for (int i = 0; i < 30; i++, t += Frame)
                pose = estimator.Update(t, body);
            Assert.Equal(IrTipSteering.None, estimator.IrTipSteering);

            // Seen from now on: 2 degrees per frame toward it (a hard switch would be 90 degrees), then the tape itself.
            Vec3 previous = pose.Direction;
            for (int k = 1; k <= 55; k++, t += Frame)
            {
                pose = estimator.Update(t, body, tip);
                Assert.True(AngleDegrees(previous, pose.Direction) <= TurnPerFrame + 0.05f, "frame " + k);
                previous = pose.Direction;
                if (k < 45)
                {
                    Assert.Equal(IrTipSteering.Turning, estimator.IrTipSteering);
                    Assert.Equal(TurnPerFrame * k, estimator.IrTipAngle, 0.05f);
                }
                else
                {
                    Assert.Equal(IrTipSteering.Following, estimator.IrTipSteering);
                    Assert.Equal(90f, estimator.IrTipAngle, 0.05f);
                }
            }
            for (int i = 0; i < 30; i++, t += Frame)
                pose = estimator.Update(t, body, tip);
            Assert.True(AngleDegrees(pose.Direction, tapeGame) < 1f, "direction " + pose.Direction + " vs the tape " + tapeGame);

            // The published tip is still hand + direction * WandLength (0.25 m), in game space.
            Vec3 handGame = WandEstimator.ToGameSpace(Hand, Shoulder);
            Assert.Equal(0.25f, Vec3.Distance(pose.Position, handGame), 0.01f);
            AssertVec.Near(handGame + pose.Direction * 0.25f, pose.Position, 0.01f);
        }

        [Fact]
        public void TheTapeIsLost_ItsDirectionIsKeptForASecond_ThenTurnsBackSlowly()
        {
            var estimator = new WandEstimator();
            double t = Following(estimator, TapeDirection);
            Vec3 skeletonGame = WandEstimator.ToGameDirection(Right);

            // Lost (not found, or nobody looked): held for IrTipHoldTime = 1 s.
            WandPose pose = default(WandPose);
            for (int i = 1; i <= 30; i++, t += Frame)
            {
                pose = estimator.Update(t, ArmBody(), i % 2 == 0 ? (IrTipObservation?)null : new IrTipObservation { Found = false });
                Assert.Equal(IrTipSteering.Holding, estimator.IrTipSteering);
                Assert.Equal(90f, estimator.IrTipAngle, 0.05f);
            }

            // Then back to the skeleton at 1.5 degrees per frame: 60 frames for the 90 degrees.
            Vec3 previous = pose.Direction;
            int fading = 0;
            for (int i = 0; i < 80; i++, t += Frame)
            {
                pose = estimator.Update(t, ArmBody());
                Assert.True(AngleDegrees(previous, pose.Direction) <= FadePerFrame + 0.05f);
                previous = pose.Direction;
                if (estimator.IrTipSteering == IrTipSteering.Fading)
                {
                    fading++;
                    Assert.Equal(90f - FadePerFrame * fading, estimator.IrTipAngle, 0.1f);
                }
                else
                {
                    Assert.Equal(IrTipSteering.None, estimator.IrTipSteering);
                }
            }
            Assert.InRange(fading, 58, 60);
            Assert.Equal(0f, estimator.IrTipAngle);
            Assert.True(AngleDegrees(pose.Direction, skeletonGame) < 1f);
        }

        [Fact]
        public void TheTapeComesBackWhereItWas_ItIsFollowedAtOnce()
        {
            // The usual case: the tape flickers (lost a few frames, seen again) while the grip stays the same.
            var estimator = new WandEstimator();
            double t = Following(estimator, TapeDirection);
            for (int i = 0; i < 5; i++, t += Frame)
                estimator.Update(t, ArmBody());
            Assert.Equal(IrTipSteering.Holding, estimator.IrTipSteering);
            estimator.Update(t, ArmBody(), TipAt(Hand, TapeDirection));
            Assert.Equal(IrTipSteering.Following, estimator.IrTipSteering);
            Assert.Equal(90f, estimator.IrTipAngle, 0.05f);
        }

        [Fact]
        public void WhileHolding_TheTapesDirectionMovesWithTheArm()
        {
            var estimator = new WandEstimator();
            double t = Following(estimator, TapeDirection);

            // Lost, and the forearm swings 30 degrees toward the sensor (about the vertical) in 10 frames.
            WandPose pose = default(WandPose);
            Vec3 forearm = Right;
            for (int i = 1; i <= 10; i++, t += Frame)
            {
                double a = 3.0 * i * Math.PI / 180.0;
                forearm = new Vec3((float)Math.Cos(a), 0f, -(float)Math.Sin(a));
                pose = estimator.Update(t, TestBodies.Arm(1, Shoulder, Hand - forearm * 0.3f, Hand));
                Assert.Equal(IrTipSteering.Holding, estimator.IrTipSteering);
                Assert.Equal(90f, estimator.IrTipAngle, 0.05f);
            }

            // The tape's direction turned with the arm: rotated 30 degrees about the vertical, like the forearm.
            double turn = 30.0 * Math.PI / 180.0;
            Vec3 moved = new Vec3((float)(TapeDirection.Z * Math.Sin(turn)), TapeDirection.Y, (float)(TapeDirection.Z * Math.Cos(turn)));
            for (int i = 0; i < 20; i++, t += Frame)
                pose = estimator.Update(t, TestBodies.Arm(1, Shoulder, Hand - forearm * 0.3f, Hand));
            Assert.True(AngleDegrees(pose.Direction, WandEstimator.ToGameDirection(moved)) < 1f, "direction " + pose.Direction);
        }

        [Fact]
        public void WhileFollowing_TheWandMovesWithTheArm_EvenWhenTheArmMovesFast()
        {
            // The wand held 40 degrees up from the forearm; the arm swings toward the sensor and back about the vertical
            // through the elbow at up to 180 degrees/s (on the camera's side, so the given tip is the nearer root), the tape
            // seen every frame: once on the tape, the direction used is the tape's (40 degrees from the arm) in every frame.
            // (The published direction lags it through the direction filter, as it lags the arm without the tape.)
            var estimator = new WandEstimator();
            double t = 0;
            for (int i = 0; i < 150; i++, t += Frame)
            {
                double swing = i < 45 ? 0.0 : 0.9 * Math.Abs(Math.Sin((i - 45) * Frame * 2 * Math.PI * 0.55));
                Vec3 forearm = new Vec3((float)Math.Cos(swing), 0f, -(float)Math.Sin(swing));
                Vec3 hand = Elbow + forearm * 0.3f;
                Vec3 tape = (forearm * (float)Math.Cos(0.7) + Vec3.Up * (float)Math.Sin(0.7)).Normalized;
                estimator.Update(t, TestBodies.Arm(1, Shoulder, Elbow, hand), TipAt(hand, tape));
                if (i >= 45)
                {
                    Assert.Equal(IrTipSteering.Following, estimator.IrTipSteering);
                    Assert.Equal(40.1f, estimator.IrTipAngle, 0.1f);
                }
            }
        }

        [Fact]
        public void WhileFollowing_TheTapesOwnMovementPassesThrough_AJumpIsTurned()
        {
            var estimator = new WandEstimator();
            double t = Following(estimator, Between(30f));

            // A wrist flick: 20 degrees in one frame (600 degrees/s), followed at once.
            estimator.Update(t, ArmBody(), TipAt(Hand, Between(50f)));
            t += Frame;
            Assert.Equal(IrTipSteering.Following, estimator.IrTipSteering);
            Assert.Equal(50f, estimator.IrTipAngle, 0.05f);

            // 40 degrees in one frame (1200 degrees/s) is no wrist: the direction turns 2 degrees per frame instead.
            for (int k = 1; k <= 19; k++, t += Frame)
            {
                estimator.Update(t, ArmBody(), TipAt(Hand, Between(90f)));
                Assert.Equal(IrTipSteering.Turning, estimator.IrTipSteering);
                Assert.Equal(50f + TurnPerFrame * k, estimator.IrTipAngle, 0.05f);
            }
            estimator.Update(t, ArmBody(), TipAt(Hand, Between(90f)));
            Assert.Equal(IrTipSteering.Following, estimator.IrTipSteering);
            Assert.Equal(90f, estimator.IrTipAngle, 0.05f);
        }

        [Fact]
        public void ATipThatCannotBelongToThisWand_IsIgnored()
        {
            var faraway = TipAt(Hand, TapeDirection);
            faraway.TipCamera = Hand + new Vec3(2.5f, 0f, 0f); // another person's wand, 2.5 m away
            var behind = TipAt(Hand, new Vec3(-1f, 0.3f, 0f));  // 163 degrees from the forearm: a reflection behind the hand
            var wristLimit = TipAt(Hand, Between(105f));        // 105 degrees: a bent wrist, still taken
            foreach (var (tip, taken) in new[] { (faraway, false), (behind, false), (wristLimit, true) })
            {
                var estimator = new WandEstimator();
                double t = 0;
                for (int i = 0; i < 10; i++, t += Frame)
                    estimator.Update(t, ArmBody(), tip);
                Assert.Equal(taken ? IrTipSteering.Turning : IrTipSteering.None, estimator.IrTipSteering);
            }
        }

        [Fact]
        public void ArmPointingAwayFromTheCameraAlongTheRay_TakesTheFartherRoot()
        {
            // The hand above the optical axis, the forearm and the wand straight up: the tape's ray tilts up, so the wand
            // points away from the camera along it, and the detector's nearer root would be the mirror image (40 degrees
            // off, toward the camera).
            Vec3 hand = new Vec3(0.30f, 0.22f, 1.60f);
            Vec3 tape = hand + Vec3.Up * 0.37f;
            Assert.True(IrTipDetector.TryTipOnRay(tape.Normalized, hand, 0.37f, out Vec3 nearer));
            Assert.True(AngleDegrees(nearer - hand, Vec3.Up) > 35f);
            var tip = new IrTipObservation { Found = true, TipCamera = nearer, WandLength = 0.37f, ImpliedLength = 0.37f, Size = 9, Peak = 65535 };

            var estimator = new WandEstimator();
            BodyFrame upright = TestBodies.Arm(1, new Vec3(0.1f, 0.4f, 1.8f), hand - Vec3.Up * 0.3f, hand);
            double t = 0;
            WandPose pose = default(WandPose);
            for (int i = 0; i < 60; i++, t += Frame)
                pose = estimator.Update(t, upright, tip);
            Assert.Equal(IrTipSteering.Following, estimator.IrTipSteering);
            Assert.True(AngleDegrees(pose.Direction, WandEstimator.ToGameDirection(Vec3.Up)) < 1f, "direction " + pose.Direction);

            // The same tip with the forearm pointing at the sensor: the nearer root stays (the wand toward the camera).
            var pointing = new WandEstimator();
            BodyFrame atSensor = TestBodies.Arm(1, new Vec3(0.1f, 0.4f, 1.8f), hand + new Vec3(0f, -0.1f, 0.28f), hand);
            t = 0;
            for (int i = 0; i < 60; i++, t += Frame)
                pose = pointing.Update(t, atSensor, tip);
            Assert.Equal(IrTipSteering.Following, pointing.IrTipSteering);
            Assert.True(AngleDegrees(pose.Direction, WandEstimator.ToGameDirection((nearer - hand).Normalized)) < 1f, "direction " + pose.Direction);
        }

        [Fact]
        public void ANewPlayer_StartsFromTheSkeletonAgain()
        {
            var estimator = new WandEstimator();
            double t = Following(estimator, TapeDirection);

            estimator.Update(t, ArmBody(2), TipAt(Hand, TapeDirection));
            Assert.Equal(IrTipSteering.Turning, estimator.IrTipSteering);
            Assert.Equal(0f, estimator.IrTipAngle, 0.05f);
            t += Frame;
            estimator.Update(t, ArmBody(2), TipAt(Hand, TapeDirection));
            Assert.Equal(TurnPerFrame, estimator.IrTipAngle, 0.05f);

            estimator.Reset();
            Assert.Equal(IrTipSteering.None, estimator.IrTipSteering);
            Assert.Equal(0f, estimator.IrTipAngle);
        }

        [Fact]
        public void WithoutAHand_TheTapeCountsAsLost()
        {
            var estimator = new WandEstimator();
            double t = Following(estimator, TapeDirection);
            estimator.Update(t, null, TipAt(Hand, TapeDirection));
            Assert.Equal(IrTipSteering.Holding, estimator.IrTipSteering);
            Assert.Equal(90f, estimator.IrTipAngle, 0.05f); // the last frame's value: nothing moved
        }
    }
}
