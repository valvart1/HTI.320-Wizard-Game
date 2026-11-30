using System;
using System.Collections.Generic;
using System.Linq;
using Wand.Core.IrTip;
using Xunit.Abstractions;

namespace Wand.Core.Tests
{
    /// <summary>
    /// The tip pixel is the spot's far end (<see cref="IrTipOptions.FarEndBand"/>): tape wrapped round the last 8 cm of a
    /// 0.40 m wand, with or without a reflective end cap, the player 1.6 m from the sensor (the length calibration also at
    /// 1.2 and 2.0 m, and with a noisy hand joint). The wand is drawn by the
    /// pinhole camera of <see cref="IrTipTestScene"/> as a round rod (<see cref="IrTipTestScene.Rod"/>: the tape saturates
    /// any pixel it covers in part), so the band is 3-5 px wide like the real one. "The end" is where the wand's end
    /// (its axis) projects. A detector with <see cref="IrTipOptions.FarEndBand"/> = 1e6 takes the spot's centre (the rule
    /// before the far end) for comparison.
    /// </summary>
    public class IrTipFarEndTests
    {
        private const double Frame = 1.0 / 30.0;
        private const float Length = 0.40f, BandLength = 0.08f, CapLength = 0.015f, CapExtraRadius = 0.0015f;

        // The wand hand 1.6 m from the sensor, a little right of and above the image centre.
        private static readonly Vec3 Hand = new Vec3(0.10f, 0.05f, 1.6f);

        private static readonly float PixelsPerMeter = IrTipTestScene.PixelsPerMeter(Hand.Z); // 229 px/m: 1 px = 4.4 mm

        private readonly ITestOutputHelper _output;

        public IrTipFarEndTests(ITestOutputHelper output) => _output = output;

        private static IrTipDetector CentreDetector(IrTipOptions options = null)
        {
            options = options ?? new IrTipOptions();
            options.FarEndBand = 1e6f;
            return new IrTipDetector(options);
        }

        /// <summary>
        /// The wand's unit direction: <paramref name="imageDegrees"/> around the image (0 = to the image's right, 90 = up),
        /// <paramref name="towardSensorDegrees"/> out of the image plane toward the sensor (negative: away from it).
        /// </summary>
        private static Vec3 Direction(float towardSensorDegrees, float imageDegrees)
        {
            double tilt = towardSensorDegrees * Math.PI / 180.0, angle = imageDegrees * Math.PI / 180.0;
            return new Vec3((float)(Math.Cos(tilt) * Math.Cos(angle)), (float)(Math.Cos(tilt) * Math.Sin(angle)), (float)-Math.Sin(tilt));
        }

        /// <summary>
        /// The taped end of a wand from <paramref name="hand"/> along <paramref name="direction"/>: the band (the wand's
        /// <paramref name="radius"/>) over the last <see cref="BandLength"/>, and with <paramref name="cap"/> an end cap
        /// 1.5 mm thicker over the last 1.5 cm. <paramref name="onlyCap"/>: the band is hidden (behind the hand, turned
        /// away), only the cap is seen.
        /// </summary>
        private static void DrawWand(IrTipTestScene scene, Vec3 hand, Vec3 direction, float radius, bool cap, bool onlyCap = false, float length = Length)
        {
            Vec3 end = hand + direction * length;
            if (!onlyCap)
                scene.Rod(hand + direction * (length - BandLength), end, radius);
            if (cap || onlyCap)
                scene.Rod(hand + direction * (length - CapLength), end, radius + CapExtraRadius);
        }

        [Theory]
        [InlineData(0.005f, false)]   // a 1 cm wand: the band is about 3 px wide
        [InlineData(0.005f, true)]
        [InlineData(0.0065f, false)]  // a 1.3 cm wand: about 4 px (the cap 1-1.5 px wider)
        [InlineData(0.0065f, true)]
        public void LongBand_WithOrWithoutEndCap_TheTipIsTheWandsEnd_AtSeveralAngles(float radius, bool cap)
        {
            // FixedWandLength: the 3D tip on the far end's ray is then the wand's real end (when the wand points toward the
            // sensor along the ray; otherwise the detector reports the other root, see IrTipDetectorTests).
            var options = new IrTipOptions { FixedWandLength = Length };
            IrJoints joints = IrTipTestScene.Joints(Hand);
            float worst = 0f, worst3D = 0f, nearestCentre = float.MaxValue, widest = 0f, narrowest = float.MaxValue;
            int checked3D = 0;
            foreach (float tilt in new[] { -30f, 0f, 25f, 40f })
            {
                for (int k = 0; k < 9; k++)
                {
                    Vec3 direction = Direction(tilt, 40f * k), end = Hand + direction * Length;
                    var scene = new IrTipTestScene();
                    DrawWand(scene, Hand, direction, radius, cap);
                    IrTipObservation tip = new IrTipDetector(options).Detect(0.0, scene.Image, joints, IrTipTestScene.Ray);
                    string where = FormattableString.Invariant($"tilt {tilt}, image angle {40 * k}");
                    Assert.True(tip.Found, where);

                    // The far end: the wand's end, within a pixel.
                    var endPixel = IrTipTestScene.Project(end);
                    float error = IrTipTestScene.PixelDistance((tip.PixelX, tip.PixelY), endPixel);
                    Assert.True(error <= 1.0f, where + FormattableString.Invariant($": tip pixel {error:0.00} px from the wand's end"));
                    worst = Math.Max(worst, error);

                    // The slow, obvious far end of the same spot agrees; its centre is the band's middle, far from the end.
                    List<(int X, int Y)> spot = scene.SpotAt(tip.PixelX, tip.PixelY);
                    Assert.Equal(spot.Count, tip.Size);
                    var expected = IrTipTestScene.FarEnd(spot, joints.HandX, joints.HandY);
                    Assert.Equal(expected.X, tip.PixelX, 1e-3f);
                    Assert.Equal(expected.Y, tip.PixelY, 1e-3f);
                    nearestCentre = Math.Min(nearestCentre, IrTipTestScene.PixelDistance(IrTipTestScene.Centre(spot), endPixel));

                    // The band's width in the image: its pixels over its length.
                    float bandPixels = tip.SpotLength * PixelsPerMeter - 1f;
                    if (!cap && tilt == 0f)
                    {
                        widest = Math.Max(widest, spot.Count / bandPixels);
                        narrowest = Math.Min(narrowest, spot.Count / bandPixels);
                    }

                    // Toward the sensor along the ray, where the nearer root is the real end (see IrTipDetectorTests).
                    Vec3 ray = end.Normalized;
                    if (-Vec3.Dot(direction, ray) > 0.42f)
                    {
                        checked3D++;
                        float error3D = Vec3.Distance(tip.TipCamera, end);
                        Assert.True(error3D < 0.012f, where + FormattableString.Invariant($": 3D tip {error3D:0.0000} m from the wand's end"));
                        worst3D = Math.Max(worst3D, error3D);
                    }
                }
            }
            string width = cap ? "" : FormattableString.Invariant($"band {narrowest:0.0}-{widest:0.0} px wide; ");
            _output.WriteLine(FormattableString.Invariant(
                $"radius {radius * 1000:0.0} mm, cap {cap}: {width}tip pixel up to {worst:0.00} px from the wand's end; spot centre at least {nearestCentre:0.0} px from it; 3D tip up to {worst3D * 1000:0.0} mm off ({checked3D} poses toward the sensor)"));
            Assert.True(nearestCentre > 5f, "the spot's centre was only " + nearestCentre + " px from the end");
            if (!cap)
                Assert.InRange((narrowest + widest) / 2f, 3f, 5f);
            Assert.True(checked3D >= 5, checked3D + " poses with the wand toward the sensor");
        }

        /// <summary>A wand turning round the hand in front of the player, tilted toward the sensor by up to ~35 degrees.</summary>
        private static Vec3 TurningWand(double t)
        {
            double angle = 2 * Math.PI * 0.5 * t;
            double tilt = 0.6 * Math.Abs(Math.Sin(0.37 * t));
            return new Vec3((float)(Math.Cos(angle) * Math.Cos(tilt)), (float)(Math.Sin(angle) * Math.Cos(tilt)), (float)-Math.Sin(tilt));
        }

        /// <summary>A standard normal sample (Box-Muller).</summary>
        private static float Gauss(Random random)
        {
            double u1 = 1.0 - random.NextDouble(), u2 = random.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2));
        }

        /// <summary>The angle between two directions, degrees.</summary>
        private static float Degrees(Vec3 a, Vec3 b) =>
            (float)(Math.Atan2(Vec3.Cross(a.Normalized, b.Normalized).Length, Vec3.Dot(a.Normalized, b.Normalized)) * 180.0 / Math.PI);

        private static float Median(List<float> values)
        {
            var sorted = values.OrderBy(v => v).ToList();
            return sorted[sorted.Count / 2];
        }

        [Theory]
        [InlineData(1.6f, 0f, false)]
        [InlineData(1.2f, 0f, true)]
        [InlineData(1.6f, 0f, true)]
        [InlineData(2.0f, 0f, true)]   // the planned play distance
        [InlineData(1.2f, 0.01f, true)]
        [InlineData(1.6f, 0.01f, true)]
        [InlineData(2.0f, 0.01f, true)]
        public void LongBand_CalibratesTheWandsLength_WithinTwoCentimetres(float distance, float jointNoise, bool cap)
        {
            // The wand turning in front of the player, the hand joint 'jointNoise' off per axis (Gaussian, every frame). The
            // estimator uses the direction hand -> TipCamera, and TipCamera is the point on the far end's ray at the
            // calibrated length: a length too long tilts a wand held square to the ray toward the camera, so the direction
            // is checked over all frames (flat poses included) against a detector given the true length.
            var hand = new Vec3(0.10f, 0.05f, distance);
            var farEnd = new IrTipDetector();
            var centre = CentreDetector();
            var trueLength = new IrTipDetector(new IrTipOptions { FixedWandLength = Length });
            var scene = new IrTipTestScene();
            var random = new Random(7);
            float worst3D = 0f;
            int frames = 0, found = 0, centreFound = 0, towardSensor = 0;
            var error = new List<float>();          // degrees, hand joint -> TipCamera against the wand's direction
            var trueLengthError = new List<float>();
            var implied = new List<float>();        // the hand-to-tip distance in the image at the hand's depth (m)
            for (int i = 0; i < 1500; i++)
            {
                double t = i * Frame;
                Vec3 direction = TurningWand(t), end = hand + direction * Length;
                scene.Clear();
                DrawWand(scene, hand, direction, 0.0055f, cap);
                Vec3 seenHand = hand + new Vec3(Gauss(random), Gauss(random), Gauss(random)) * jointNoise;
                IrJoints joints = IrTipTestScene.Joints(seenHand);
                IrTipObservation tip = farEnd.Detect(t, scene.Image, joints, IrTipTestScene.Ray);
                IrTipObservation tipCentre = centre.Detect(t, scene.Image, joints, IrTipTestScene.Ray);
                IrTipObservation tipTrue = trueLength.Detect(t, scene.Image, joints, IrTipTestScene.Ray);
                if (jointNoise == 0f)
                {
                    Assert.True(tip.Found && tipCentre.Found, "frame " + i);
                    if (i >= 300 && -Vec3.Dot(direction, end.Normalized) > 0.42f)
                    {
                        towardSensor++;
                        worst3D = Math.Max(worst3D, Vec3.Distance(tip.TipCamera, end));
                    }
                }
                if (i < 600)
                    continue; // the calibration's window (600 frames) filled with this wand

                frames++;
                if (tipCentre.Found)
                    centreFound++;
                if (tipTrue.Found)
                    trueLengthError.Add(Degrees(tipTrue.TipCamera - seenHand, direction));
                if (!tip.Found)
                    continue;
                found++;
                error.Add(Degrees(tip.TipCamera - seenHand, direction));
                implied.Add(tip.ImpliedLength);
            }

            implied.Sort();
            float median = Median(error), trueMedian = Median(trueLengthError);
            _output.WriteLine(FormattableString.Invariant(
                $"{distance:0.0} m, joint noise {jointNoise * 100:0} cm, cap {cap}: calibrated wand length {farEnd.WandLength:0.000} m from the far end, {centre.WandLength:0.000} m from the spot's centre (true {Length:0.000}; 95% of the image distance at the hand's depth {implied[(int)(0.95 * implied.Count)]:0.000} m); found {found}/{frames}; direction error median {median:0.0} deg (true length {trueMedian:0.0}); 3D tip up to {worst3D:0.000} m off in {towardSensor} frames toward the sensor"));

            // The hand-to-ray distance is never more than the wand's length and equals it square to the ray: without noise
            // the length is a few mm short at most. (The image distance at the hand's depth, the sample before, calibrated
            // 0.410-0.436 m here, its 95th percentile is printed: a tip nearer the camera than the hand looks longer.) Joint
            // noise makes it longer, ~1 cm.
            if (jointNoise == 0f)
                Assert.InRange(farEnd.WandLength, Length - 0.01f, Length + 0.005f);
            Assert.InRange(farEnd.WandLength, Length - 0.02f, Length + 0.02f);
            // The centre of an 8 cm band is ~4 cm short of the end: the length it calibrates is that much short.
            Assert.True(centre.WandLength < Length - 0.02f, "centre-calibrated length " + centre.WandLength);
            // At 1.2 m with joint noise a few far ends tilted toward the sensor look farther than the 0.45 m reach gate.
            Assert.True(found >= 0.97f * frames && centreFound >= 0.97f * frames, found + " / " + centreFound + " of " + frames);
            // The direction, all frames: close to what the true length gives (0.5-0.8 degrees median without noise, 4.5-6.6
            // with it). With the image distance as the sample this far end gave 5-19 and 9-21, the centre 4-16 and 9-19.
            Assert.True(median <= 1.5f * trueMedian + 0.5f, FormattableString.Invariant($"direction error median {median:0.00} deg, {trueMedian:0.00} with the true length"));
            // Without noise, where the wand points toward the sensor along the ray (the nearer root is the real end), the
            // 3D tip is the wand's end (at 1.2 m this wand never points that far toward the sensor along its ray).
            if (jointNoise == 0f && distance >= 1.6f)
            {
                Assert.True(towardSensor >= 5, towardSensor + " frames toward the sensor");
                Assert.True(worst3D < 0.03f, "3D tip error up to " + worst3D + " m");
            }
        }

        [Theory]
        [InlineData(60f)]
        [InlineData(70f)]
        [InlineData(78f)]
        public void EndOnCap_TheTipMovesLittleWithAJitteringHandJoint(float towardSensor)
        {
            // The wand held still, pointing 60-78 degrees toward the sensor, the hand joint jittering 2 cm per axis. Only the
            // cap seen: a round spot whose far end is its rim on the side away from the hand, so it moves a little with the
            // hand joint (the centre does not move at all). The band and cap seen: the band is foreshortened, and the far end
            // is still much nearer the wand's end than the centre.
            Vec3 direction = Direction(towardSensor, 30f), end = Hand + direction * Length;
            var endPixel = IrTipTestScene.Project(end);
            foreach (bool onlyCap in new[] { true, false })
            {
                var scene = new IrTipTestScene();
                DrawWand(scene, Hand, direction, 0.0055f, cap: true, onlyCap: onlyCap);
                var farEnd = new IrTipDetector(new IrTipOptions { FixedWandLength = Length });
                var random = new Random(11);
                var steps = new List<float>();
                float fromEnd = 0f;
                (float X, float Y)? previous = null;
                for (int i = 0; i < 240; i++) // 8 s: the image never changes, and a spot that never moves is learned as stuck pixels after 9 s
                {
                    Vec3 seenHand = Hand + new Vec3(Gauss(random), Gauss(random), Gauss(random)) * 0.02f;
                    IrTipObservation tip = farEnd.Detect(i * Frame, scene.Image, IrTipTestScene.Joints(seenHand), IrTipTestScene.Ray);
                    Assert.True(tip.Found, "frame " + i);
                    if (previous.HasValue)
                        steps.Add(IrTipTestScene.PixelDistance((tip.PixelX, tip.PixelY), previous.Value));
                    previous = (tip.PixelX, tip.PixelY);
                    fromEnd = Math.Max(fromEnd, IrTipTestScene.PixelDistance((tip.PixelX, tip.PixelY), endPixel));
                }
                steps.Sort();
                float step95 = steps[(int)(0.95 * steps.Count)], stepMax = steps[steps.Count - 1];
                var spot = scene.SpotAt(previous.Value.X, previous.Value.Y);
                float centreFromEnd = IrTipTestScene.PixelDistance(IrTipTestScene.Centre(spot), endPixel);
                _output.WriteLine(FormattableString.Invariant(
                    $"{towardSensor} deg toward the sensor, {(onlyCap ? "cap only" : "band and cap")} ({spot.Count} px): tip step 95% {step95:0.00} px, max {stepMax:0.00} px; tip up to {fromEnd:0.00} px from the wand's end, the centre {centreFromEnd:0.00} px"));
                Assert.True(step95 <= 0.8f && stepMax <= 1.5f, FormattableString.Invariant($"tip steps 95% {step95:0.00} px, max {stepMax:0.00} px"));
                Assert.True(fromEnd <= 2f, FormattableString.Invariant($"tip up to {fromEnd:0.00} px from the wand's end"));
                if (!onlyCap)
                    Assert.True(centreFromEnd > fromEnd + 1.5f, FormattableString.Invariant($"centre {centreFromEnd:0.00} px from the end, tip up to {fromEnd:0.00} px"));
            }
        }

        [Fact]
        public void SmallSpots_StayWithinAPixelOfTheirCentre()
        {
            // The tape strip seen end-on: a spot of 1-4 pixels, at 0.25 m from the hand in 8 directions. A single pixel, a
            // pair, an L of 3 and the 2 x 2 square are exactly their centre (all their pixels are within 1.5 px of the
            // farthest one); every other spot of 3 or 4 is within 1 px of it (a row of 4 along the hand's direction: 1 px).
            var shapes = new Dictionary<string, (int X, int Y)[]>
            {
                ["single"] = new[] { (0, 0) },
                ["pair across"] = new[] { (0, 0), (1, 0) },
                ["pair down"] = new[] { (0, 0), (0, 1) },
                ["pair diagonal"] = new[] { (0, 0), (1, 1) },
                ["L of 3"] = new[] { (0, 0), (1, 0), (0, 1) },
                ["row of 3"] = new[] { (0, 0), (1, 0), (2, 0) },
                ["column of 3"] = new[] { (0, 0), (0, 1), (0, 2) },
                ["diagonal of 3"] = new[] { (0, 0), (1, 1), (2, 2) },
                ["square of 4"] = new[] { (0, 0), (1, 0), (0, 1), (1, 1) },
                ["T of 4"] = new[] { (0, 0), (1, 0), (2, 0), (1, 1) },
                ["S of 4"] = new[] { (1, 0), (2, 0), (0, 1), (1, 1) },
                ["row of 4"] = new[] { (0, 0), (1, 0), (2, 0), (3, 0) },
                ["column of 4"] = new[] { (0, 0), (0, 1), (0, 2), (0, 3) },
            };
            IrJoints joints = IrTipTestScene.Joints(Hand);
            float metersPerPixel = Hand.Z / IrTipTestScene.Focal;
            foreach (var shape in shapes)
            {
                bool exact = shape.Key.StartsWith("single") || shape.Key.StartsWith("pair") || shape.Key == "L of 3" || shape.Key == "square of 4";
                float worst = 0f;
                for (int k = 0; k < 8; k++)
                {
                    var (x, y) = IrTipTestScene.Offset(joints.HandX, joints.HandY, (float)Math.Cos(k * Math.PI / 4), (float)Math.Sin(k * Math.PI / 4), 0.25f, Hand.Z);
                    var scene = new IrTipTestScene();
                    foreach (var (dx, dy) in shape.Value)
                        scene.Pixel((int)Math.Round(x) + dx, (int)Math.Round(y) + dy);
                    // MinSpotPixels 1: the single pixel counts here (by default a 1 px spot is never the tape).
                    IrTipObservation farEnd = new IrTipDetector(new IrTipOptions { MinSpotPixels = 1 }).Detect(0.0, scene.Image, joints, IrTipTestScene.Ray);
                    IrTipObservation centre = CentreDetector(new IrTipOptions { MinSpotPixels = 1 }).Detect(0.0, scene.Image, joints, IrTipTestScene.Ray);
                    Assert.True(farEnd.Found && centre.Found, shape.Key);
                    Assert.Equal(shape.Value.Length, farEnd.Size);
                    float shift = IrTipTestScene.PixelDistance((farEnd.PixelX, farEnd.PixelY), (centre.PixelX, centre.PixelY));
                    Assert.True(shift <= (exact ? 1e-4f : 1.0f + 1e-4f), FormattableString.Invariant($"{shape.Key}, direction {k}: {shift:0.000} px from its centre"));
                    Assert.True(Math.Abs(farEnd.ImpliedLength - centre.ImpliedLength) <= shift * metersPerPixel + 1e-5f);
                    worst = Math.Max(worst, shift);
                }
                _output.WriteLine(FormattableString.Invariant($"{shape.Key}: far end up to {worst:0.00} px from the centre"));
            }

            // A diagonal streak of 4 is a line, not a small spot: seen along its length its far end is its last two pixels,
            // 1.41 px out from its centre.
            {
                var (x, y) = IrTipTestScene.Offset(joints.HandX, joints.HandY, 1f, 1f, 0.25f, Hand.Z);
                var scene = new IrTipTestScene();
                for (int i = 0; i < 4; i++)
                    scene.Pixel((int)Math.Round(x) + i, (int)Math.Round(y) + i);
                IrTipObservation farEnd = new IrTipDetector().Detect(0.0, scene.Image, joints, IrTipTestScene.Ray);
                IrTipObservation centre = CentreDetector().Detect(0.0, scene.Image, joints, IrTipTestScene.Ray);
                Assert.Equal(1.414f, IrTipTestScene.PixelDistance((farEnd.PixelX, farEnd.PixelY), (centre.PixelX, centre.PixelY)), 0.01f);
            }
        }

        [Fact]
        public void TheReachGate_IsOnTheFarEnd()
        {
            // The band across the camera (in the image plane) to the image's right: its end 'reach' from the hand.
            IrJoints joints = IrTipTestScene.Joints(Hand);
            Vec3 right = Direction(0f, 0f);
            IrTipObservation Seen(IrTipDetector detector, float length)
            {
                var scene = new IrTipTestScene();
                DrawWand(scene, Hand, right, 0.0055f, cap: false, length: length);
                return detector.Detect(0.0, scene.Image, joints, IrTipTestScene.Ray);
            }

            // The end 0.44 m from the hand (inside MaxReach 0.45), the band's centre at 0.40 m: found, at its end.
            IrTipObservation inside = Seen(new IrTipDetector(), 0.44f);
            Assert.True(inside.Found);
            Assert.Equal(0.44f, inside.ImpliedLength, 0.005f);
            Assert.Equal(0.40f, Seen(CentreDetector(), 0.44f).ImpliedLength, 0.006f);

            // The end 0.47 m away, the centre at 0.43 m: the tip is out of reach, so it is not this hand's wand. (The
            // centre rule took it, and a calibration fed with it would grow toward the gate.)
            Assert.False(Seen(new IrTipDetector(), 0.47f).Found);
            Assert.True(Seen(CentreDetector(), 0.47f).Found);

            // A short (or foreshortened) wand: the band from 0.03 to 0.11 m, its centre 0.07 m from the hand (inside
            // MinReach 0.08, the hand's own zone) but its end beyond it: found, at its end.
            IrTipObservation near = Seen(new IrTipDetector(), 0.11f);
            Assert.True(near.Found);
            Assert.Equal(0.11f, near.ImpliedLength, 0.005f);
            Assert.False(Seen(CentreDetector(), 0.11f).Found);

            // A saturated streak across the reach circle, 0.38-0.60 m from the hand (a lamp's edge, a window frame): the
            // search box cuts it off near 0.46 m, and the cut piece's far end is still beyond MaxReach: not taken.
            var streak = new IrTipTestScene();
            var (sx0, sy) = IrTipTestScene.Offset(joints.HandX, joints.HandY, -1f, 0f, 0.38f, Hand.Z);
            var (sx1, _) = IrTipTestScene.Offset(joints.HandX, joints.HandY, -1f, 0f, 0.60f, Hand.Z);
            streak.Rect((int)Math.Round(sx1), (int)Math.Round(sy) - 1, (int)Math.Round(sx0), (int)Math.Round(sy) + 1);
            Assert.False(new IrTipDetector().Detect(0.0, streak.Image, joints, IrTipTestScene.Ray).Found);
            // ... while the same streak ending at 0.44 m is taken, at its end (the mean of its last two columns).
            streak.Clear();
            var (ex, _) = IrTipTestScene.Offset(joints.HandX, joints.HandY, -1f, 0f, 0.44f, Hand.Z);
            streak.Rect((int)Math.Round(ex), (int)Math.Round(sy) - 1, (int)Math.Round(sx0), (int)Math.Round(sy) + 1);
            IrTipObservation streakTip = new IrTipDetector().Detect(0.0, streak.Image, joints, IrTipTestScene.Ray);
            Assert.True(streakTip.Found);
            Assert.Equal((float)Math.Round(ex) + 0.5f, streakTip.PixelX, 0.01f);
            Assert.Equal((float)Math.Round(sy), streakTip.PixelY, 0.01f);
        }

        [Theory]
        [InlineData(0f)]
        [InlineData(30f)]
        public void PartlyHidden_OnlyTheCapSeen_GivesTheSameTip_AndContinuityKeepsIt(float towardSensor)
        {
            // Frame by frame the band is seen whole, then only its cap (the rest behind the hand or turned away), and back.
            // The far end stays at the wand's end; the centre jumped ~4 cm each time.
            var farEnd = new IrTipDetector(new IrTipOptions { FixedWandLength = Length });
            var centre = CentreDetector(new IrTipOptions { FixedWandLength = Length });
            IrJoints joints = IrTipTestScene.Joints(Hand);
            Vec3 direction = Direction(towardSensor, 55f), end = Hand + direction * Length;
            var endPixel = IrTipTestScene.Project(end);
            var scene = new IrTipTestScene();
            IrTipObservation previous = default(IrTipObservation), previousCentre = default(IrTipObservation);
            float largestMove = 0f, largestCentreMove = 0f, longestWhole = 0f, longestCap = 0f;
            for (int i = 0; i < 12; i++)
            {
                bool onlyCap = i % 3 == 2;
                scene.Clear();
                DrawWand(scene, Hand, direction, 0.0055f, cap: true, onlyCap: onlyCap);
                IrTipObservation tip = farEnd.Detect(i * Frame, scene.Image, joints, IrTipTestScene.Ray);
                IrTipObservation tipCentre = centre.Detect(i * Frame, scene.Image, joints, IrTipTestScene.Ray);
                Assert.True(tip.Found && tipCentre.Found, "frame " + i);
                Assert.True(IrTipTestScene.PixelDistance((tip.PixelX, tip.PixelY), endPixel) <= 1.0f, "frame " + i);
                if (onlyCap)
                    longestCap = Math.Max(longestCap, tip.SpotLength);
                else
                    longestWhole = Math.Max(longestWhole, tip.SpotLength);
                if (i > 0)
                {
                    largestMove = Math.Max(largestMove, IrTipTestScene.PixelDistance((tip.PixelX, tip.PixelY), (previous.PixelX, previous.PixelY)));
                    largestCentreMove = Math.Max(largestCentreMove, IrTipTestScene.PixelDistance((tipCentre.PixelX, tipCentre.PixelY), (previousCentre.PixelX, previousCentre.PixelY)));
                }
                previous = tip;
                previousCentre = tipCentre;
            }
            _output.WriteLine(FormattableString.Invariant(
                $"toward the sensor {towardSensor} deg: tip moved up to {largestMove:0.00} px (the centre {largestCentreMove:0.0} px); spot length whole {longestWhole:0.000} m, cap only {longestCap:0.000} m"));
            Assert.True(largestMove <= 1.0f, "the tip moved " + largestMove + " px");
            Assert.True(largestCentreMove > 5f, "the centre moved only " + largestCentreMove + " px");
            Assert.True(longestCap < 0.035f && longestWhole > 0.06f, "spot lengths " + longestWhole + " / " + longestCap);
        }

        [Fact]
        public void SpotLength_IsTheBandsLength_AcrossTheCamera()
        {
            // The band across the camera in five directions: 8 cm, plus the partly covered pixels at both ends and the one
            // pixel the measure adds. (Only the cap seen: see PartlyHidden_OnlyTheCapSeen_GivesTheSameTip_AndContinuityKeepsIt.)
            IrJoints joints = IrTipTestScene.Joints(Hand);
            var scene = new IrTipTestScene();
            foreach (float angle in new[] { 0f, 20f, 45f, 90f, 160f })
            {
                scene.Clear();
                DrawWand(scene, Hand, Direction(0f, angle), 0.0055f, cap: false);
                IrTipObservation across = new IrTipDetector().Detect(0.0, scene.Image, joints, IrTipTestScene.Ray);
                Assert.True(across.Found);
                Assert.InRange(across.SpotLength, 0.08f, 0.08f + 3f / PixelsPerMeter);
            }
        }
    }
}
