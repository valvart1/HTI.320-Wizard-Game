using System;
using System.Linq;
using Wand.Core.IrTip;

namespace Wand.Core.Tests
{
    /// <summary>The IR tip detector's rules on synthetic infrared frames (IrTipTestScene: a pinhole Kinect).</summary>
    public class IrTipDetectorTests
    {
        private const double Frame = 1.0 / 30.0;

        // The player's wand hand 2 m from the sensor, a little to the right: image position (292.6, 212).
        private static readonly Vec3 Hand = new Vec3(0.2f, 0f, 2.0f);

        private static (float X, float Y) HandPixel => IrTipTestScene.Project(Hand);

        /// <summary>The image position <paramref name="meters"/> from the hand (in the image at the hand's depth) toward (dx, dy).</summary>
        private static (float X, float Y) FromHand(float dx, float dy, float meters) =>
            IrTipTestScene.Offset(HandPixel.X, HandPixel.Y, dx, dy, meters, Hand.Z);

        [Fact]
        public void TapeSpot_NearTheHand_IsFound_WithItsPixelSizePeakAndLength()
        {
            var scene = new IrTipTestScene();
            var (x, y) = FromHand(1f, -0.5f, 0.25f);
            int size = scene.Disc(x, y, 2.2f);
            scene.Pixel((int)Math.Round(x), (int)Math.Round(y) + 4, 20000); // a bright, unsaturated neighbour is not part of it

            var detector = new IrTipDetector();
            IrTipObservation tip = detector.Detect(0.0, scene.Image, IrTipTestScene.Joints(Hand), IrTipTestScene.Ray);

            Assert.True(tip.Found);
            Assert.Equal(size, tip.Size);
            Assert.Equal((ushort)65535, tip.Peak);
            // The tip pixel is the disc's far end (its pixels within 1.5 px of the one farthest from the hand), 1-2.2 px
            // beyond its centre; the image length is the hand to that point.
            var spot = scene.SpotAt(x, y);
            Assert.Equal(size, spot.Count);
            var farEnd = IrTipTestScene.FarEnd(spot, HandPixel.X, HandPixel.Y);
            Assert.Equal(farEnd.X, tip.PixelX, 1e-3f);
            Assert.Equal(farEnd.Y, tip.PixelY, 1e-3f);
            float beyond = IrTipTestScene.PixelDistance(farEnd, HandPixel) - IrTipTestScene.PixelDistance((x, y), HandPixel);
            Assert.InRange(beyond, 1f, 2.2f);
            Assert.Equal(0.25f + beyond / IrTipTestScene.PixelsPerMeter(Hand.Z), tip.ImpliedLength, 0.003f);
            // Its length along the wand: nearest to farthest pixel from the hand, plus one pixel (the disc's diameter).
            float nearest = spot.Min(p => IrTipTestScene.PixelDistance((p.X, p.Y), HandPixel));
            float farthest = spot.Max(p => IrTipTestScene.PixelDistance((p.X, p.Y), HandPixel));
            Assert.Equal((farthest - nearest + 1f) / IrTipTestScene.PixelsPerMeter(Hand.Z), tip.SpotLength, 1e-4f);
            Assert.Equal(0.37f, tip.WandLength, 1e-6f); // InitialWandLength until calibrated

            // In 3D: on the spot's ray, the wand length from the hand, on the camera's side of the hand.
            Assert.Equal(0.37f, Vec3.Distance(tip.TipCamera, Hand), 1e-4f);
            var (px, py) = IrTipTestScene.Project(tip.TipCamera);
            Assert.Equal(tip.PixelX, px, 0.01f);
            Assert.Equal(tip.PixelY, py, 0.01f);
            Assert.True(tip.TipCamera.Z < Hand.Z, "the nearer root (toward the camera) is taken");
        }

        [Fact]
        public void NothingSaturated_IsNotFound_ButReportsTheWandLength()
        {
            var scene = new IrTipTestScene();
            var (x, y) = FromHand(1f, 0f, 0.25f);
            scene.Disc(x, y, 3f, 29999); // just under SaturatedLevel: skin, cloth, glasses most of the time

            IrTipObservation tip = new IrTipDetector().Detect(0.0, scene.Image, IrTipTestScene.Joints(Hand), IrTipTestScene.Ray);

            Assert.False(tip.Found);
            Assert.Equal(0, tip.Size);
            Assert.Equal(Vec3.Zero, tip.TipCamera);
            Assert.Equal(0.37f, tip.WandLength, 1e-6f);
        }

        [Fact]
        public void GlassesGlint_NearTheHead_IsIgnored()
        {
            // The head 0.25 m above the hand in the image (closer than real, so its glint is within reach).
            var (headX, headY) = FromHand(0f, -1f, 0.25f);
            var scene = new IrTipTestScene();
            scene.Disc(headX + 6f, headY + 4f, 1.5f); // 0.04 m from the head: a glint on the glasses

            var detector = new IrTipDetector();
            Assert.False(detector.Detect(0.0, scene.Image, IrTipTestScene.Joints(Hand, headX, headY), IrTipTestScene.Ray).Found);

            // The same spot is the tip when the head is unknown ...
            Assert.True(new IrTipDetector().Detect(0.0, scene.Image, IrTipTestScene.Joints(Hand), IrTipTestScene.Ray).Found);

            // ... a tape-sized spot (radius 4 px, about 50 px) at the same place in front of the face is the tip ...
            scene.Clear();
            scene.Disc(headX + 6f, headY + 4f, 4f);
            Assert.True(new IrTipDetector().Detect(0.0, scene.Image, IrTipTestScene.Joints(Hand, headX, headY), IrTipTestScene.Ray).Found);

            // ... and a spot 0.14 m from the head (outside EyeRadius 0.11 m) is not masked.
            scene.Clear();
            var (x, y) = IrTipTestScene.Offset(headX, headY, 1f, 0f, 0.14f, Hand.Z);
            scene.Disc(x, y, 1.5f);
            Assert.True(new IrTipDetector().Detect(0.0, scene.Image, IrTipTestScene.Joints(Hand, headX, headY), IrTipTestScene.Ray).Found);
        }

        [Theory]
        [InlineData(0.05f, false)]  // nearer than MinReach 0.08: the hand or the wrist
        [InlineData(0.10f, true)]
        [InlineData(0.40f, true)]
        [InlineData(0.50f, false)]  // beyond MaxReach 0.45: a reflection in the room
        [InlineData(0.80f, false)]
        public void ReachGate_InTheImageAtTheHandsDepth(float meters, bool found)
        {
            var scene = new IrTipTestScene();
            var (x, y) = FromHand(-0.3f, 1f, meters);
            scene.Disc(x, y, 1.5f);

            IrTipObservation tip = new IrTipDetector().Detect(0.0, scene.Image, IrTipTestScene.Joints(Hand), IrTipTestScene.Ray);

            Assert.Equal(found, tip.Found);
        }

        [Fact]
        public void ReachGate_ScalesWithTheHandsDepth()
        {
            // 60 px from the hand is 0.49 m at 3 m (too far) but 0.25 m at 1.5 m.
            foreach (var (z, found) in new[] { (3.0f, false), (1.5f, true) })
            {
                Vec3 hand = new Vec3(0.1f, 0f, z);
                var (hx, hy) = IrTipTestScene.Project(hand);
                var scene = new IrTipTestScene();
                scene.Disc(hx + 60f, hy, 1.5f);
                Assert.Equal(found, new IrTipDetector().Detect(0.0, scene.Image, IrTipTestScene.Joints(hand), IrTipTestScene.Ray).Found);
            }
        }

        [Fact]
        public void LargeSaturatedArea_IsNotTheTape()
        {
            // A white sweater right in front of the sensor: 40 x 40 px at 2 m is 0.048 m², far above MaxBlobArea.
            var scene = new IrTipTestScene();
            var (x, y) = FromHand(1f, 0f, 0.30f);
            scene.Rect((int)x - 20, (int)y - 20, (int)x + 19, (int)y + 19);

            Assert.False(new IrTipDetector().Detect(0.0, scene.Image, IrTipTestScene.Joints(Hand), IrTipTestScene.Ray).Found);

            // The tape next to it is still found (at its far end).
            var (tx, ty) = FromHand(-1f, 0f, 0.30f);
            scene.Disc(tx, ty, 2f);
            IrTipObservation tip = new IrTipDetector().Detect(0.0, scene.Image, IrTipTestScene.Joints(Hand), IrTipTestScene.Ray);
            Assert.True(tip.Found);
            Assert.Equal(FarEndX(scene, tx, ty), tip.PixelX, 1e-3f);
        }

        [Fact]
        public void Spots_Are8Connected()
        {
            // Two pixels that touch only at a corner are one spot of 2 pixels.
            var scene = new IrTipTestScene();
            var (x, y) = FromHand(1f, 0f, 0.25f);
            int ix = (int)x, iy = (int)y;
            scene.Pixel(ix, iy).Pixel(ix + 1, iy + 1);

            IrTipObservation tip = new IrTipDetector().Detect(0.0, scene.Image, IrTipTestScene.Joints(Hand), IrTipTestScene.Ray);

            Assert.True(tip.Found);
            Assert.Equal(2, tip.Size);
            Assert.Equal(ix + 0.5f, tip.PixelX, 1e-4f);
            Assert.Equal(iy + 0.5f, tip.PixelY, 1e-4f);
        }

        [Fact]
        public void StuckPixel_IsLearnedWhenTheWindowFillsUp_AndThenSkipped()
        {
            // A single pixel within reach that is saturated in every frame (the probe's Kinect has one at 235,179).
            var scene = new IrTipTestScene();
            var (x, y) = FromHand(0f, 1f, 0.2f);
            int sx = (int)Math.Round(x), sy = (int)Math.Round(y);
            scene.Pixel(sx, sy);

            // MinSpotPixels 1: a single pixel may be the tip here (by default it never is), to see the learner at work.
            var detector = new IrTipDetector(new IrTipOptions { MinSpotPixels = 1 }); // StuckWindowFrames 300, StuckShare 0.9: stuck after 270 frames
            IrJoints joints = IrTipTestScene.Joints(Hand);
            for (int frame = 1; frame <= 269; frame++)
            {
                Assert.True(detector.Detect(frame * Frame, scene.Image, joints, IrTipTestScene.Ray).Found, "frame " + frame);
                Assert.Equal(0, detector.StuckPixelCount);
            }

            Assert.False(detector.Detect(270 * Frame, scene.Image, joints, IrTipTestScene.Ray).Found);
            Assert.Equal(1, detector.StuckPixelCount);
            Assert.True(detector.IsStuckPixel(sx, sy));
            Assert.False(detector.IsStuckPixel(sx + 1, sy));

            // The real tape elsewhere is still found while the stuck pixel is skipped (once the stuck pixel, the
            // tip until a frame ago, is older than ContinuitySeconds: the tape is 0.36 m from it).
            var (tx, ty) = FromHand(1f, 0f, 0.3f);
            scene.Disc(tx, ty, 2f);
            Assert.False(detector.Detect(271 * Frame, scene.Image, joints, IrTipTestScene.Ray).Found);
            IrTipObservation tip = detector.Detect(269 * Frame + 0.2, scene.Image, joints, IrTipTestScene.Ray);
            Assert.True(tip.Found);
            Assert.Equal(FarEndX(scene, tx, ty), tip.PixelX, 1e-3f);
        }

        [Fact]
        public void StuckPixels_ComeBack_WhenTheyStopBeingSaturated_AndNeighboursDoNotMatter()
        {
            var options = new IrTipOptions { StuckWindowFrames = 20, StuckShare = 0.9f }; // stuck at 18 of 20 frames
            var detector = new IrTipDetector(options);
            var scene = new IrTipTestScene();
            var (x, y) = FromHand(0f, 1f, 0.2f);
            int sx = (int)x, sy = (int)y;
            scene.Rect(sx - 1, sy - 1, sx + 1, sy + 1); // a saturated 3 x 3 spot that never moves: all 9 pixels get stuck
            IrJoints joints = IrTipTestScene.Joints(Hand);

            int frame = 0;
            for (; frame < 17; frame++)
                Assert.True(detector.Detect(frame * Frame, scene.Image, joints, IrTipTestScene.Ray).Found);
            Assert.False(detector.Detect(frame++ * Frame, scene.Image, joints, IrTipTestScene.Ray).Found);
            Assert.Equal(9, detector.StuckPixelCount);

            // Dark from now on: after 3 dark frames only 17 of the last 20 are saturated.
            scene.Clear();
            for (int dark = 1; dark <= 3; dark++, frame++)
            {
                detector.Detect(frame * Frame, scene.Image, joints, IrTipTestScene.Ray);
                Assert.Equal(dark < 3 ? 9 : 0, detector.StuckPixelCount);
            }
            Assert.False(detector.IsStuckPixel(sx, sy));
        }

        [Fact]
        public void StuckPixels_AreLearnedWithoutAPlayer_And_WithBadJoints()
        {
            var options = new IrTipOptions { StuckWindowFrames = 10, StuckShare = 0.9f };
            var scene = new IrTipTestScene();
            scene.Pixel(235, 179);

            var detector = new IrTipDetector(options);
            for (int i = 0; i < 5; i++)
                detector.ObserveWithoutPlayer(scene.Image);
            var noHand = new IrJoints { HandX = float.NaN, HandY = float.NaN, HandCamera = Hand };
            for (int i = 0; i < 4; i++)
                Assert.False(detector.Detect(i * Frame, scene.Image, noHand, IrTipTestScene.Ray).Found);

            Assert.Equal(1, detector.StuckPixelCount);
            Assert.True(detector.IsStuckPixel(235, 179));
            Assert.Equal(4, detector.TakeStats().Frames); // only Detect counts for the stats
        }

        [Fact]
        public void TwoCandidates_TheLargestWins_ThenContinuityKeepsTheTrackedOne()
        {
            var scene = new IrTipTestScene();
            IrJoints joints = IrTipTestScene.Joints(Hand);
            var detector = new IrTipDetector();
            var (bx, by) = FromHand(1f, 0f, 0.25f);   // the small spot B, right of the hand
            var (ax, ay) = FromHand(-1f, 0f, 0.25f);  // the larger spot A, left of the hand: 0.5 m from B

            // No previous tip: the largest spot (each one reported at its far end).
            scene.Disc(bx, by, 1f);
            scene.Disc(ax, ay, 3f);
            Assert.Equal(FarEndX(scene, ax, ay), detector.Detect(0.0, scene.Image, joints, IrTipTestScene.Ray).PixelX, 1e-3f);

            // Start over with B alone, then A appears: B (nearest to the previous tip) wins although A is larger.
            detector.Reset();
            scene.Clear().Disc(bx, by, 1f);
            Assert.Equal(FarEndX(scene, bx, by), detector.Detect(1.0, scene.Image, joints, IrTipTestScene.Ray).PixelX, 1e-3f);
            scene.Clear().Disc(bx + 2f, by, 1f);
            scene.Disc(ax, ay, 3f);
            IrTipObservation tip = detector.Detect(1.0 + Frame, scene.Image, joints, IrTipTestScene.Ray);
            Assert.True(tip.Found);
            Assert.Equal(FarEndX(scene, bx + 2f, by), tip.PixelX, 1e-3f);

            // B is gone: A is 0.5 m away, more than MaxJump, so nothing while B's last sighting is recent ...
            scene.Clear().Disc(ax, ay, 3f);
            double lastB = 1.0 + Frame;
            Assert.False(detector.Detect(lastB + 1 * Frame, scene.Image, joints, IrTipTestScene.Ray).Found);
            Assert.False(detector.Detect(lastB + 2 * Frame, scene.Image, joints, IrTipTestScene.Ray).Found);
            Assert.False(detector.Detect(lastB + 0.149, scene.Image, joints, IrTipTestScene.Ray).Found);

            // ... and A once B is older than ContinuitySeconds (0.15 s).
            tip = detector.Detect(lastB + 0.16, scene.Image, joints, IrTipTestScene.Ray);
            Assert.True(tip.Found);
            Assert.Equal(FarEndX(scene, ax, ay), tip.PixelX, 1e-3f);
        }

        [Fact]
        public void Continuity_AcceptsSmallJumps_AndRejectsBigOnes()
        {
            var scene = new IrTipTestScene();
            IrJoints joints = IrTipTestScene.Joints(Hand);
            var detector = new IrTipDetector();
            var (x, y) = FromHand(1f, 0f, 0.15f);
            float pixelsPerMeter = IrTipTestScene.PixelsPerMeter(Hand.Z);

            scene.Disc(x, y, 1.5f);
            Assert.True(detector.Detect(0.0, scene.Image, joints, IrTipTestScene.Ray).Found);

            // 0.18 m in one frame (fast, but within MaxJump 0.20 m): followed.
            scene.Clear().Disc(x, y - 0.18f * pixelsPerMeter, 1.5f);
            Assert.True(detector.Detect(Frame, scene.Image, joints, IrTipTestScene.Ray).Found);

            // 0.24 m: rejected.
            scene.Clear().Disc(x, y - 0.18f * pixelsPerMeter + 0.24f * pixelsPerMeter, 1.5f);
            Assert.False(detector.Detect(2 * Frame, scene.Image, joints, IrTipTestScene.Ray).Found);
        }

        [Fact]
        public void Continuity_IgnoresAJumpOfTheHandJoint()
        {
            // The Kinect's hand joint often jumps while the tape stays put: continuity is about the tape.
            var scene = new IrTipTestScene();
            var detector = new IrTipDetector();
            var (x, y) = FromHand(-1f, 0f, 0.25f);
            scene.Disc(x, y, 2f);

            Assert.True(detector.Detect(0.0, scene.Image, IrTipTestScene.Joints(Hand), IrTipTestScene.Ray).Found);
            Vec3 jumped = Hand + new Vec3(-0.12f, 0.02f, -0.15f);
            Assert.True(detector.Detect(Frame, scene.Image, IrTipTestScene.Joints(jumped), IrTipTestScene.Ray).Found);
        }

        [Fact]
        public void Reset_ForgetsThePreviousTip()
        {
            var scene = new IrTipTestScene();
            IrJoints joints = IrTipTestScene.Joints(Hand);
            var detector = new IrTipDetector();
            var (bx, by) = FromHand(1f, 0f, 0.25f);
            var (ax, ay) = FromHand(-1f, 0f, 0.25f);

            scene.Disc(bx, by, 1.5f);
            Assert.True(detector.Detect(0.0, scene.Image, joints, IrTipTestScene.Ray).Found);
            detector.Reset();
            scene.Clear().Disc(ax, ay, 1.5f);
            Assert.True(detector.Detect(Frame, scene.Image, joints, IrTipTestScene.Ray).Found);
        }

        [Fact]
        public void Tip3D_IsTheNearerRoot_OnTheSpotsRay()
        {
            // The real tip: 0.37 m from the hand, pointing right, up and toward the sensor.
            Vec3 direction = new Vec3(0.6f, 0.3f, -0.74f).Normalized;
            Vec3 real = Hand + direction * 0.37f;
            Vec3 ray = (real - Vec3.Zero).Normalized;

            Assert.True(IrTipDetector.TryTipOnRay(ray, Hand, 0.37f, out Vec3 tip));
            AssertVec.Near(real, tip, 1e-4f);

            // The other root (behind the hand) is on the same ray, also 0.37 m from the hand, but farther away.
            float b = Vec3.Dot(ray, Hand);
            float far = b + (b - Vec3.Dot(tip, ray));
            Vec3 other = ray * far;
            Assert.Equal(0.37f, Vec3.Distance(other, Hand), 1e-3f);
            Assert.True(other.Z > tip.Z);

            // Through the detector, with the tape where the real tip projects.
            var (px, py) = IrTipTestScene.Project(real);
            var scene = new IrTipTestScene();
            scene.Disc(px, py, 1.2f);
            var detector = new IrTipDetector(new IrTipOptions { FixedWandLength = 0.37f });
            IrTipObservation seen = detector.Detect(0.0, scene.Image, IrTipTestScene.Joints(Hand), IrTipTestScene.Ray);
            Assert.True(seen.Found);
            Assert.True(Vec3.Distance(real, seen.TipCamera) < 0.01f, "3D tip " + seen.TipCamera + " vs the real " + real);
        }

        [Fact]
        public void Tip3D_IsTheClosestPoint_WhenTheRayMissesTheWandLength()
        {
            // The spot is 0.40 m from the hand in the image but the wand is (fixed) 0.30 m long.
            var scene = new IrTipTestScene();
            var (x, y) = FromHand(1f, 0f, 0.40f);
            scene.Disc(x, y, 1.2f);
            var detector = new IrTipDetector(new IrTipOptions { FixedWandLength = 0.30f });

            IrTipObservation tip = detector.Detect(0.0, scene.Image, IrTipTestScene.Joints(Hand), IrTipTestScene.Ray);

            Assert.True(tip.Found);
            Assert.Equal(0.30f, tip.WandLength, 1e-6f);
            Vec3 ray = IrTipTestScene.RayThrough(tip.PixelX, tip.PixelY);
            Assert.Equal(0f, Vec3.Dot(tip.TipCamera - Hand, ray), 1e-4f); // the closest point: perpendicular to the ray
            float distance = Vec3.Distance(tip.TipCamera, Hand);
            Assert.True(distance > 0.30f && distance < 0.41f, "distance " + distance);
            var (px, py) = IrTipTestScene.Project(tip.TipCamera);
            Assert.Equal(tip.PixelX, px, 0.01f);
        }

        [Fact]
        public void RayDistance_IsTheShortestWandThePixelAllows()
        {
            // The hand 0.5 m off the optical axis (0.3, 0.4) at 2 m: 0.5 m from the axis' ray, whatever the ray's length.
            Assert.Equal(0.5f, IrTipDetector.RayDistance(new Vec3(0f, 0f, 3f), new Vec3(0.3f, 0.4f, 2f)), 1e-5f);

            // A wand 0.40 m long, tilted toward the camera from square to the hand's ray: by asin(0.40 / |hand|) (11.5
            // degrees) it is square to its tip's ray, and the hand's distance from that ray is the wand's length (while the
            // image distance at the hand's depth is 2% more: the tip is nearer the camera than the hand); tilted 50 degrees,
            // it is less. The image distance at the hand's depth is never less: it is the distance to one point of the ray.
            Vec3 up = new Vec3(0f, 1f, 0f), toCamera = -Hand.Normalized; // square to the hand's ray, and along it
            foreach (double tilt in new[] { Math.Asin(0.40 / Hand.Length), 50.0 * Math.PI / 180.0 })
            {
                Vec3 tip = Hand + (up * (float)Math.Cos(tilt) + toCamera * (float)Math.Sin(tilt)) * 0.40f;
                float rayDistance = IrTipDetector.RayDistance(tip.Normalized, Hand);
                var (tx, ty) = IrTipTestScene.Project(tip);
                float imageDistance = IrTipTestScene.PixelDistance((tx, ty), HandPixel) / IrTipTestScene.PixelsPerMeter(Hand.Z);
                string where = FormattableString.Invariant($"tilt {tilt * 180 / Math.PI:0.0} deg");
                Assert.True(rayDistance <= 0.40f + 1e-5f, where + ": " + rayDistance);
                Assert.True(imageDistance > rayDistance, where + ": image distance " + imageDistance + " vs " + rayDistance);
                if (tilt < 0.3)
                {
                    Assert.Equal(0.40f, rayDistance, 1e-4f);
                    Assert.True(imageDistance > 0.405f, where + ": image distance " + imageDistance);
                }
                else
                {
                    Assert.True(rayDistance < 0.35f, where + ": " + rayDistance);
                }

                // At that length the tip on the ray is the ray's closest point to the hand: square to the ray.
                Assert.True(IrTipDetector.TryTipOnRay(tip.Normalized, Hand, rayDistance, out Vec3 placed));
                Assert.Equal(0f, Vec3.Dot(placed - Hand, tip.Normalized), 1e-3f);
            }
        }

        /// <summary>
        /// A wand of the given length turning around the hand in front of the player, tilted toward the sensor by
        /// up to ~35 degrees: the tape position in camera space at time t.
        /// </summary>
        private static Vec3 TurningWandTip(double t, float length)
        {
            double angle = 2 * Math.PI * 0.5 * t;                 // half a turn per second in the image plane
            double tilt = 0.6 * Math.Abs(Math.Sin(0.37 * t));     // toward the sensor
            var direction = new Vec3((float)(Math.Cos(angle) * Math.Cos(tilt)), (float)(Math.Sin(angle) * Math.Cos(tilt)), (float)-Math.Sin(tilt));
            return Hand + direction * length;
        }

        [Fact]
        public void Calibration_ConvergesToTheWandLength_AndThe3DTipFollowsTheRealOne()
        {
            var detector = new IrTipDetector();
            var scene = new IrTipTestScene();
            IrJoints joints = IrTipTestScene.Joints(Hand);
            float worst = 0f, worstMirrored = 0f;
            int towardSensor = 0;
            for (int i = 0; i < 900; i++)
            {
                double t = i * Frame;
                Vec3 real = TurningWandTip(t, 0.40f);
                var (px, py) = IrTipTestScene.Project(real);
                scene.Clear().Disc(px, py, 1.5f);
                IrTipObservation tip = detector.Detect(t, scene.Image, joints, IrTipTestScene.Ray);
                Assert.True(tip.Found, "frame " + i);
                if (i < 59)
                    Assert.Equal(0.37f, detector.WandLength, 1e-6f); // CalibrationMinFrames 60
                if (i < 300)
                    continue;

                // One camera ray meets the wand's sphere twice; the detector takes the root nearer to the camera.
                // That is the real tip when the wand points toward the sensor along the ray (here: by 25 degrees
                // or more). Within ~17 degrees of square to the ray the real tip is the farther root, and the
                // detector reports its mirror image (same ray, same distance from the hand, nearer the camera).
                Vec3 ray = real.Normalized;
                float towardCamera = -Vec3.Dot((real - Hand).Normalized, ray); // sin of the wand's angle to the ray's normal plane
                if (towardCamera > 0.42f)
                {
                    towardSensor++;
                    worst = Math.Max(worst, Vec3.Distance(real, tip.TipCamera));
                }
                else
                {
                    worstMirrored = Math.Max(worstMirrored, Vec3.Distance(real, tip.TipCamera));
                }
            }

            Assert.InRange(detector.WandLength, 0.39f, 0.42f);
            Assert.True(towardSensor > 40, towardSensor + " frames with the wand toward the sensor");
            // A few mm of error in the calibrated length (the 95th percentile of the hand's distance from the tip's ray; the
            // disc's far end is 1-1.5 px past the real tip) move the tip along the ray by several times that near 25 degrees:
            // up to ~4 cm (6 degrees of direction).
            Assert.True(worst < 0.05f, "3D tip error up to " + worst + " m with the wand pointing toward the sensor");
            Assert.True(worstMirrored < 2 * 0.42f * 0.42f + 0.03f, "mirrored 3D tip error up to " + worstMirrored + " m");
        }

        [Fact]
        public void Calibration_IsClamped()
        {
            // A wand that never looks longer than 0.15 m: MinWandLength 0.25.
            var shortWand = new IrTipDetector();
            // A 0.7 m wand (the reach gate opened up for it): MaxWandLength 0.60.
            var longWand = new IrTipDetector(new IrTipOptions { MaxReach = 0.9f });
            var scene = new IrTipTestScene();
            IrJoints joints = IrTipTestScene.Joints(Hand);
            for (int i = 0; i < 200; i++)
            {
                double t = i * Frame;
                var (sx, sy) = IrTipTestScene.Project(TurningWandTip(t, 0.15f));
                scene.Clear().Disc(sx, sy, 1.2f);
                Assert.True(shortWand.Detect(t, scene.Image, joints, IrTipTestScene.Ray).Found);
                var (lx, ly) = IrTipTestScene.Project(TurningWandTip(t, 0.70f));
                scene.Clear().Disc(lx, ly, 1.2f);
                Assert.True(longWand.Detect(t, scene.Image, joints, IrTipTestScene.Ray).Found);
            }

            Assert.Equal(0.25f, shortWand.WandLength, 1e-6f);
            Assert.Equal(0.60f, longWand.WandLength, 1e-6f);
        }

        [Fact]
        public void FixedWandLength_IsNeverCalibrated()
        {
            var detector = new IrTipDetector(new IrTipOptions { FixedWandLength = 0.33f });
            var scene = new IrTipTestScene();
            IrJoints joints = IrTipTestScene.Joints(Hand);
            for (int i = 0; i < 200; i++)
            {
                var (px, py) = IrTipTestScene.Project(TurningWandTip(i * Frame, 0.40f));
                scene.Clear().Disc(px, py, 1.5f);
                IrTipObservation tip = detector.Detect(i * Frame, scene.Image, joints, IrTipTestScene.Ray);
                Assert.True(tip.Found);
                Assert.Equal(0.33f, tip.WandLength, 1e-6f);
                // 0.33 m from the hand on the ray, or the ray's closest point when it passes farther away.
                Vec3 ray = IrTipTestScene.RayThrough(tip.PixelX, tip.PixelY);
                float distance = Vec3.Distance(tip.TipCamera, Hand);
                Assert.True(Math.Abs(distance - 0.33f) < 1e-4f || Math.Abs(Vec3.Dot(tip.TipCamera - Hand, ray)) < 1e-4f,
                    "frame " + i + ": " + distance + " m from the hand");
            }
            Assert.Equal(0.33f, detector.WandLength, 1e-6f);
        }

        [Fact]
        public void TakeStats_CountsSinceTheLastCall()
        {
            var detector = new IrTipDetector();
            var scene = new IrTipTestScene();
            IrJoints joints = IrTipTestScene.Joints(Hand);
            var (x, y) = FromHand(1f, 0f, 0.25f);
            for (int i = 0; i < 10; i++)
            {
                scene.Clear();
                if (i < 6)
                    scene.Disc(x, y, 1.5f);
                detector.Detect(i * Frame, scene.Image, joints, IrTipTestScene.Ray);
            }

            IrTipStats stats = detector.TakeStats();
            Assert.Equal(10, stats.Frames);
            Assert.Equal(6, stats.FoundFrames);
            Assert.Equal(0.6f, stats.FoundShare, 1e-6f);
            Assert.Equal(0.37f, stats.WandLength, 1e-6f);
            Assert.Equal(0, stats.StuckPixels);

            IrTipStats next = detector.TakeStats();
            Assert.Equal(0, next.Frames);
            Assert.Equal(0f, next.FoundShare);
        }

        [Fact]
        public void ATapeHeldStill_StaysFound_AndIsNotLearnedAsStuckPixels()
        {
            // A player holding the wand up during a long narrated scene: 20 s at the same place. A hand never holds
            // perfectly still: the spot's centre jitters by 0.3 px (1.6 mm at 2 m). The stuck-pixel learner must not
            // learn the tape (it did, once 90% of the window was full: its core pixels were skipped and the centre moved).
            // The tip pixel is the spot's far end; it must stay where the whole spot's far end is.
            var detector = new IrTipDetector();
            var scene = new IrTipTestScene();
            var random = new Random(3);
            var (cx, cy) = FromHand(1f, -0.3f, 0.3f);
            IrJoints joints = IrTipTestScene.Joints(Hand);
            float worst = 0f;
            for (int i = 0; i < 600; i++)
            {
                double u1 = 1.0 - random.NextDouble(), u2 = random.NextDouble(), r = Math.Sqrt(-2.0 * Math.Log(u1));
                float x = cx + (float)(0.3 * r * Math.Cos(2 * Math.PI * u2)), y = cy + (float)(0.3 * r * Math.Sin(2 * Math.PI * u2));
                scene.Clear().Disc(x, y, 2.5f);
                IrTipObservation tip = detector.Detect(i * Frame, scene.Image, joints, IrTipTestScene.Ray);
                Assert.True(tip.Found, "frame " + i);
                var farEnd = IrTipTestScene.FarEnd(scene.SpotAt(x, y), HandPixel.X, HandPixel.Y);
                worst = Math.Max(worst, IrTipTestScene.PixelDistance((tip.PixelX, tip.PixelY), farEnd));
            }
            Assert.Equal(0, detector.StuckPixelCount);
            Assert.True(worst < 1f, "the far end was up to " + worst + " px off");
        }

        /// <summary>The x of the far end (seen from the hand) of the saturated spot at (x, y) in <paramref name="scene"/>.</summary>
        private static float FarEndX(IrTipTestScene scene, float x, float y) =>
            IrTipTestScene.FarEnd(scene.SpotAt(x, y), HandPixel.X, HandPixel.Y).X;

        [Fact]
        public void Calibration_IgnoresASpotThatDoesNotMove()
        {
            // A reflection in the room 0.44 m from a still hand (inside the reach gate) taken for the tape: it never
            // moves, so it does not pull the wand length up to the gate (with every found frame counted, 60 frames of it
            // made the length 0.44 m). A moving tape then calibrates as usual.
            var detector = new IrTipDetector();
            var scene = new IrTipTestScene();
            var (rx, ry) = FromHand(-1f, -1f, 0.44f);
            scene.Disc(rx, ry, 2f);
            IrJoints joints = IrTipTestScene.Joints(Hand);
            for (int i = 0; i < 250; i++)
            {
                IrTipObservation tip = detector.Detect(i * Frame, scene.Image, joints, IrTipTestScene.Ray);
                Assert.True(tip.Found);
                Assert.Equal(0.44f, tip.ImpliedLength, 0.01f);
            }
            Assert.Equal(0.37f, detector.WandLength, 1e-6f);

            for (int i = 250; i < 600; i++)
            {
                double t = i * Frame + 1.0; // after a pause: no continuity with the reflection
                var (px, py) = IrTipTestScene.Project(TurningWandTip(t, 0.30f));
                scene.Clear().Disc(px, py, 1.5f);
                Assert.True(detector.Detect(t, scene.Image, joints, IrTipTestScene.Ray).Found);
            }
            Assert.InRange(detector.WandLength, 0.29f, 0.32f);
        }

        [Fact]
        public void Detect_AllocatesNothingOnceWarmedUp()
        {
            var detector = new IrTipDetector();
            var scene = new IrTipTestScene();
            var head = FromHand(0f, -1f, 0.6f);
            PixelRay ray = IrTipTestScene.Ray;
            scene.Pixel(235, 179);
            scene.Rect(20, 20, 60, 60); // far away: counted by the stuck learner, never a candidate

            void RunFrames(int from, int count)
            {
                for (int i = from; i < from + count; i++)
                {
                    double t = i * Frame;
                    Vec3 real = TurningWandTip(t, 0.37f);
                    var (px, py) = IrTipTestScene.Project(real);
                    scene.Rect((int)px - 3, (int)py - 3, (int)px + 3, (int)py + 3, 0);
                    scene.Disc(px, py, 1.5f);
                    detector.Detect(t, scene.Image, IrTipTestScene.Joints(Hand, head.X, head.Y), ray);
                    scene.Rect((int)px - 3, (int)py - 3, (int)px + 3, (int)py + 3, 0);
                }
            }

            RunFrames(0, 400); // fills the stuck window and the per-frame lists
            long before = GC.GetAllocatedBytesForCurrentThread();
            RunFrames(400, 300);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(0, allocated);
        }

        [Fact]
        public void Detect_RejectsAWrongImageSize()
        {
            var detector = new IrTipDetector();
            Assert.Throws<ArgumentException>(() => detector.Detect(0.0, new ushort[100], IrTipTestScene.Joints(Hand), IrTipTestScene.Ray));
            Assert.Throws<ArgumentNullException>(() => detector.Detect(0.0, null, IrTipTestScene.Joints(Hand), IrTipTestScene.Ray));
            Assert.Throws<ArgumentNullException>(() => detector.Detect(0.0, new ushort[512 * 424], IrTipTestScene.Joints(Hand), null));
        }
    }
}
