using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Wand;
using Wand.Core.IrTip;
using Wand.Core.Pointing;

namespace PointingTool
{
    /// <summary>
    /// <c>PointingTool selftest</c>: plain checks of Wand.Core.Pointing (no xunit on the Mac). Exit code 1 when one fails.
    /// The same checks, fewer of them, are xunit tests in Wand.Core.Tests/PointingTests.cs.
    /// </summary>
    internal static class SelfTest
    {
        private static int _failed, _passed;

        public static int Run()
        {
            var tests = new (string, Action)[]
            {
                ("geometry round trips", Geometry),
                ("aim models are exact on exact frames", ModelsExact),
                ("AimInput.From", AimInputFrom),
                ("calibration file round trip (fi-FI culture)", CalibrationRoundTrip),
                ("calibration file errors are readable", CalibrationErrors),
                ("correction lines", Correction),
                ("samples TSV round trip", SamplesRoundTrip),
                ("fit: clean hand habit -> hand-tape, exact screen", FitCleanHand),
                ("fit: low-noise eye habit, Kinect below and above -> eye-tape, screen within 8 cm", FitEye),
                ("fit: realistic single person -> a tape model within 8 cm", FitRealistic),
                ("fit: the reported errors are the saved file's (as eval measures it)", FitReportsSavedFile),
                ("fit: no tape -> forearm", FitNoTape),
                ("fit: nothing usable -> no Best, no throw", FitEmpty),
                ("estimator: tape, hold, fade to the arm", EstimatorHoldFade),
                ("estimator: spike guard and the 110 degree gate", EstimatorSpikeAndGate),
                ("estimator: NaN and missing joints, no body", EstimatorRobust),
                ("estimator: no allocations per frame", EstimatorAllocations),
                ("determinism: synth and fit", Determinism),
            };
            foreach (var (name, test) in tests)
            {
                int before = _failed;
                try { test(); }
                catch (Exception e) { Fail(name + ": threw " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace); }
                Console.WriteLine((_failed == before ? "ok    " : "FAIL  ") + name);
            }
            Console.WriteLine(_failed == 0 ? "selftest: all " + _passed + " checks passed" : "selftest: " + _failed + " checks FAILED, " + _passed + " passed");
            return _failed == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------ checks

        private static void Check(bool condition, string what)
        {
            if (condition) _passed++;
            else Fail(what);
        }

        private static void Near(double actual, double expected, double tolerance, string what) =>
            Check(Math.Abs(actual - expected) <= tolerance && !double.IsNaN(actual),
                what + ": " + actual.ToString("G6", CultureInfo.InvariantCulture) + " (expected " + expected.ToString("G6", CultureInfo.InvariantCulture) + " +- " + tolerance.ToString("G3", CultureInfo.InvariantCulture) + ")");

        private static void Fail(string what)
        {
            _failed++;
            Console.WriteLine("  FAILED: " + what);
        }

        // ------------------------------------------------------------------ scenes

        /// <summary>An exact frame: the hand at <paramref name="hand"/> pointing the wand (length 0.4) at (u, v), the forearm bent by <paramref name="bendDegrees"/> (down).</summary>
        internal static AimInput Frame(ScreenGeometry screen, Vec3 hand, float u, float v, double time, float bendDegrees = 0f, float length = 0.4f)
        {
            Vec3 target = screen.PointAt(u, v);
            Vec3 d = (target - hand).Normalized;
            Vec3 tape = hand + d * length;
            Vec3 forearm = d;
            if (bendDegrees != 0f)
            {
                Vec3 right = Vec3.Cross(d, new Vec3(0, 1, 0)).Normalized;
                forearm = AimModels.Rotate(d, right, -bendDegrees * Math.PI / 180.0).Normalized;
            }
            var a = new AimInput
            {
                Time = time,
                HandTracked = true, ElbowTracked = true, HeadTracked = true,
                Hand = hand,
                Elbow = hand - forearm * 0.28f,
                Wrist = hand - forearm * 0.06f,
                HandTip = hand + d * 0.07f,
                SpineShoulder = hand + new Vec3(-0.2f, 0.05f, 0.45f),
                Neck = hand + new Vec3(-0.2f, 0.1f, 0.45f),
                Head = hand + new Vec3(-0.2f, 0.3f, 0.45f),
                ShoulderLeft = hand + new Vec3(-0.38f, 0.02f, 0.45f),
                ShoulderRight = hand + new Vec3(-0.02f, 0.02f, 0.45f),
                SpineBase = hand + new Vec3(-0.2f, -0.45f, 0.45f),
                TapeFound = true,
                TapeRay = tape.Normalized,
                TapePoint = tape,
                WandLength = length,
            };
            return a;
        }

        private static PointingCalibration HandTapeCalibration()
        {
            var c = new PointingCalibration { Screen = ScreenGeometry.Prior(true), Model = AimModelKind.HandTape };
            return c;
        }

        // ------------------------------------------------------------------ tests

        private static void Geometry()
        {
            foreach (bool below in new[] { true, false })
            {
                ScreenGeometry s = ScreenGeometry.Prior(below);
                Near(s.Width, 1.439, 0.002, "65 inch width");
                Near(s.Height, 0.809, 0.002, "65 inch height");
                Check(below ? s.Center.Y > 0.4f : s.Center.Y < -0.4f, "prior centre above/below the camera");
                Near(Vec3.Dot(s.Normal, new Vec3(0, 0, 1)), 1, 1e-6, "normal toward the player (+Z)");
                // Tilted screen, rays from a player.
                var t = new ScreenGeometry { Center = new Vec3(0.1f, 0.5f, -0.05f), Width = 1.44f, Height = 0.81f };
                Vec3 axis = new Vec3(1, 0.3f, 0.1f).Normalized;
                t.Right = AimModels.Rotate(new Vec3(1, 0, 0), axis, 0.15);
                t.Up = AimModels.Rotate(new Vec3(0, 1, 0), axis, 0.15);
                var origin = new Vec3(0.3f, 0.2f, 2.2f);
                foreach (var uv in new[] { (0.5f, 0.5f), (0f, 0f), (1f, 1f), (0.1f, 0.9f), (-0.3f, 1.4f) })
                {
                    Vec3 p = t.PointAt(uv.Item1, uv.Item2);
                    Check(t.TryIntersect(origin, p - origin, out float u, out float v), "intersect " + uv);
                    Near(u, uv.Item1, 1e-4, "u round trip");
                    Near(v, uv.Item2, 1e-4, "v round trip");
                    Near(t.DistanceTo(p), 0, 1e-5, "point on the plane");
                }
                Check(!t.TryIntersect(origin, origin - t.Center, out _, out _), "a ray away from the screen does not hit it");
                Check(!t.TryIntersect(origin, t.Right, out _, out _), "a ray parallel to the screen does not hit it");
                Check(!t.TryIntersect(new Vec3(float.NaN, 0, 1), new Vec3(0, 0, -1), out _, out _), "NaN origin");
                Check(t.DistanceTo(origin) > 2f, "the player is in front of the screen");
            }
        }

        private static void ModelsExact()
        {
            ScreenGeometry s = ScreenGeometry.Prior(true);
            var hand = new Vec3(0.25f, 0.1f, 1.8f);
            var p = new AimModelParams();
            foreach (var uv in new[] { (0.5f, 0.5f), (0.1f, 0.9f), (0.9f, 0.1f), (0.3f, 0.7f) })
            {
                AimInput a = Frame(s, hand, uv.Item1, uv.Item2, 0, 15f);
                Check(AimModels.TryAim(AimModelKind.HandTape, p, s, a, out float u, out float v), "hand-tape aims");
                Near(u, uv.Item1, 2e-4, "hand-tape u");
                Near(v, uv.Item2, 2e-4, "hand-tape v");
                // Eye-tape: put the head so that the eye is on the wand's line behind the hand.
                Vec3 d = (a.TapePoint - a.Hand).Normalized;
                Vec3 eye = a.Hand - d * 0.3f;
                a.Head = eye - (s.Right * p.EyeOffset.X + s.Up * p.EyeOffset.Y - s.Normal * p.EyeOffset.Z);
                Check(AimModels.TryAim(AimModelKind.EyeTape, p, s, a, out u, out v), "eye-tape aims");
                Near(u, uv.Item1, 2e-4, "eye-tape u");
                Near(v, uv.Item2, 2e-4, "eye-tape v");
                // Forearm without a bend.
                AimInput straight = Frame(s, hand, uv.Item1, uv.Item2, 0, 0f);
                Check(AimModels.TryAim(AimModelKind.Forearm, p, s, straight, out u, out v), "forearm aims");
                Near(u, uv.Item1, 2e-4, "forearm u");
                Near(v, uv.Item2, 2e-4, "forearm v");
                // The length: the detector's, the fixed one, the offset.
                var fixedLength = new AimModelParams { Length = 0.4f };
                Check(AimModels.TryAim(AimModelKind.HandTape, fixedLength, s, a, out u, out v) && Math.Abs(u - uv.Item1) < 2e-4, "fixed length");
                var longer = new AimModelParams { LengthOffset = 0.05f };
                Check(AimModels.TryAim(AimModelKind.HandTape, longer, s, a, out u, out v) && Math.Abs(u - uv.Item1) + Math.Abs(v - uv.Item2) > 1e-3, "a length offset moves the pointer");
            }
            // Bias: + yaw = right, + pitch = up.
            AimInput c = Frame(s, hand, 0.5f, 0.5f, 0);
            var biased = new AimModelParams { YawDegrees = 3f, PitchDegrees = 2f };
            AimModels.TryAim(AimModelKind.HandTape, biased, s, c, out float bu, out float bv);
            Check(bu > 0.55f && bv > 0.55f, "bias moves right and up");
            // Affine.
            var affine = new AimModelParams();
            affine.Affine[0] = 1.1f; affine.Affine[4] = 0.02f; affine.Affine[5] = -0.03f;
            AimModels.TryAim(AimModelKind.HandTape, affine, s, Frame(s, hand, 0.7f, 0.5f, 0), out float au, out float av);
            Near(au, 0.5 + 1.1 * 0.2 + 0.02, 3e-4, "affine u");
            Near(av, 0.47, 3e-4, "affine v");
            // Missing pieces.
            AimInput none = c;
            none.TapeFound = false;
            Check(!AimModels.TryAim(AimModelKind.HandTape, p, s, none, out _, out _), "no tape, no tape model");
            Check(AimModels.TryAim(AimModelKind.Forearm, p, s, none, out _, out _), "no tape, still the forearm");
            none.Elbow = Vec3.Zero;
            Check(!AimModels.TryAim(AimModelKind.Forearm, p, s, none, out _, out _), "no elbow, no forearm");
            AimInput nan = c;
            nan.Hand = new Vec3(float.NaN, 0, 0);
            Check(!AimModels.TryAim(AimModelKind.HandTape, p, s, nan, out _, out _), "NaN hand");
            Check(AimModels.Name(AimModelKind.EyeTape) == "eye-tape" && AimModels.TryParse("elbow_tape", out var k) && k == AimModelKind.ElbowTape, "names");
        }

        private static void AimInputFrom()
        {
            var body = new BodyFrame { TrackingId = 7 };
            body[JointId.HandRight] = new JointSample(new Vec3(0.3f, 0.1f, 1.8f), TrackingLevel.Inferred);
            body[JointId.ElbowRight] = new JointSample(new Vec3(0.35f, 0f, 2.0f), TrackingLevel.Inferred);
            body[JointId.HandLeft] = new JointSample(new Vec3(-0.3f, 0.1f, 1.8f), TrackingLevel.Tracked);
            body[JointId.Head] = new JointSample(new Vec3(0f, 0.6f, 2.1f), TrackingLevel.Tracked);
            body[JointId.SpineShoulder] = new JointSample(new Vec3(float.NaN, 0.4f, 2.1f), TrackingLevel.Tracked);
            var tip = new IrTipObservation { Found = true, TipCamera = new Vec3(0.25f, 0.15f, 1.45f), WandLength = 0.41f };
            AimInput a = AimInput.From(3.5, body, tip, false);
            Check(a.Time == 3.5 && a.HandTracked && !a.ElbowTracked && a.HeadTracked, "flags (Inferred hand counts, Inferred elbow does not)");
            Check(a.Hand == new Vec3(0.3f, 0.1f, 1.8f) && a.Elbow == new Vec3(0.35f, 0f, 2.0f), "Inferred joints keep their positions");
            Check(a.SpineShoulder == Vec3.Zero && a.Wrist == Vec3.Zero, "NaN and NotTracked joints are Zero");
            Check(a.TapeFound && Math.Abs(a.TapeRay.Length - 1f) < 1e-5f && a.TapePoint == tip.TipCamera && a.WandLength == 0.41f, "the tape");
            AimInput left = AimInput.From(1, body, null, true);
            Check(left.Hand.X < 0f && !left.TapeFound && left.WandLength == 0f, "left-handed, no detector");
            AimInput nobody = AimInput.From(1, null, new IrTipObservation { Found = false, WandLength = 0.4f }, false);
            Check(!nobody.HandTracked && !nobody.TapeFound && nobody.WandLength == 0.4f, "no body");
        }

        private static PointingCalibration SampleCalibration()
        {
            var c = new PointingCalibration
            {
                Screen = new ScreenGeometry { Center = new Vec3(0.0123f, 0.4567f, -0.0321f), Width = 1.439f, Height = 0.8094f },
                Model = AimModelKind.EyeTape,
                Created = "2026-11-29T20:00:00",
                MedianErrorCm = 3.21f, P90ErrorCm = 6.5f, MedianErrorDegrees = 0.9f, P90ErrorDegrees = 1.8f,
                LooMedianCm = 3.5f, LooP90Cm = 7.1f, ForearmLooMedianCm = 11.2f, MeanDistance = 2.2f, Samples = 1234, Dots = 39,
            };
            Vec3 axis = new Vec3(0.9f, 0.2f, 0.1f).Normalized;
            c.Screen.Right = AimModels.Rotate(new Vec3(1, 0, 0), axis, 0.08);
            c.Screen.Up = AimModels.Rotate(new Vec3(0, 1, 0), axis, 0.08);
            c.Params.LengthOffset = -0.012f;
            c.Params.YawDegrees = -1.25f;
            c.Params.PitchDegrees = 2.5f;
            c.Params.EyeOffset = new Vec3(0.031f, -0.018f, 0.066f);
            float[] a = { 1.02f, -0.01f, 0.005f, 0.98f, 0.011f, -0.007f };
            Array.Copy(a, c.Params.Affine, 6);
            c.Forearm.YawDegrees = 3f;
            c.Forearm.PitchDegrees = 9.5f;
            c.Forearm.Affine[3] = 0.9f;
            var corr = new PointingCorrection { Base = AimModelKind.EyeTape, MaxShift = 0.05f, BiasU = 0.004f, BiasV = -0.01f };
            corr.Terms.Add(new PointingCorrection.Term { Feature = PointingCorrection.FeatureIndex("u0"), WeightU = 0.02f, WeightV = -0.001f, Lo = -0.4f, Hi = 0.4f });
            corr.Terms.Add(new PointingCorrection.Term { Feature = PointingCorrection.FeatureIndex("hand_dy"), WeightU = -0.01f, WeightV = 0.038f, Lo = -0.25f, Hi = 0.35f });
            c.Correction = corr;
            return c;
        }

        private static void CalibrationRoundTrip()
        {
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("fi-FI");
                Check(1.5.ToString(CultureInfo.CurrentCulture) == "1,5", "fi-FI really formats with a comma");
                PointingCalibration c = SampleCalibration();
                string path = Path.Combine(Path.GetTempPath(), "pointing-selftest-" + Guid.NewGuid().ToString("N") + ".txt");
                c.Save(path);
                string text = File.ReadAllText(path);
                Check(!text.Contains("0,") && text.Contains("version=1"), "the file is InvariantCulture");
                PointingCalibration d = PointingCalibration.Load(path);
                File.Delete(path);
                Near(Vec3.Distance(d.Screen.Center, c.Screen.Center), 0, 1e-4, "centre");
                Near(Vec3.Distance(d.Screen.Right, c.Screen.Right), 0, 2e-6, "right");
                Near(Vec3.Distance(d.Screen.Up, c.Screen.Up), 0, 2e-6, "up");
                Near(d.Screen.Width, c.Screen.Width, 1e-4, "width");
                Check(d.Model == AimModelKind.EyeTape, "model");
                Near(d.Params.LengthOffset, c.Params.LengthOffset, 1e-4, "length offset");
                Near(d.Params.YawDegrees, c.Params.YawDegrees, 1e-3, "yaw");
                Near(Vec3.Distance(d.Params.EyeOffset, c.Params.EyeOffset), 0, 1e-4, "eye");
                for (int i = 0; i < 6; i++) Near(d.Params.Affine[i], c.Params.Affine[i], 1e-5, "affine " + i);
                Near(d.Forearm.PitchDegrees, 9.5, 1e-3, "forearm pitch");
                Near(d.Forearm.Affine[3], 0.9, 1e-5, "forearm affine");
                Near(d.LooMedianCm, 3.5, 0.01, "stats");
                Check(d.Samples == 1234 && d.Dots == 39, "counts");
                Check(d.Correction != null && d.CorrectionApplies && d.Correction.Terms.Count == 2, "correction kept");
                Near(d.Correction.BiasV, -0.01, 1e-7, "correction bias");
                Near(d.Correction.Terms[1].Hi, 0.35, 1e-7, "correction clamp");
                // The loaded calibration aims as the original does.
                AimInput a = Frame(c.Screen, new Vec3(0.2f, 0.1f, 2f), 0.4f, 0.6f, 0);
                c.TryAim(a, out float u1, out float v1);
                d.TryAim(a, out float u2, out float v2);
                Near(u2, u1, 2e-4, "same aim u");
                Near(v2, v1, 2e-4, "same aim v");
                Check(d.Describe().Contains("eye-tape") && d.Describe().Contains("correction on"), "Describe: " + d.Describe());
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        private static void CalibrationErrors()
        {
            string good;
            using (var w = new StringWriter()) { SampleCalibration().Write(w); good = w.ToString(); }
            ExpectFormat("", "no version");
            ExpectFormat(good.Replace("version=1", "version=7"), "version 7");
            ExpectFormat(good.Replace("model=eye-tape", "model=nose-tape"), "nose-tape");
            ExpectFormat(good.Replace("screen.size=1.4390 0.8094", "screen.size=1,439 0,8094"), "screen.size");
            ExpectFormat(good.Replace("correction=feature u0", "correction=feature banana"), "banana");
            ExpectFormat(good.Replace("correction=bias 0.004", "correction=bias"), "correction=bias");
            ExpectFormat(good.Replace("version=1", "version=1\nthis line is junk"), "line");
            try
            {
                PointingCalibration.Load("/no/such/pointing.txt");
                Fail("a missing file throws");
            }
            catch (FileNotFoundException) { _passed++; }
            // Old files without correction lines are valid.
            string noCorrection = string.Join("\n", Array.FindAll(good.Split('\n'), l => !l.StartsWith("correction=", StringComparison.Ordinal)));
            PointingCalibration c = PointingCalibration.Read(new StringReader(noCorrection));
            Check(c.Correction == null && !c.CorrectionApplies, "no correction lines: no correction");
        }

        private static void ExpectFormat(string text, string mention)
        {
            try
            {
                PointingCalibration.Read(new StringReader(text), "test.txt");
                Fail("expected a FormatException mentioning " + mention);
            }
            catch (FormatException e)
            {
                Check(e.Message.Contains(mention) && e.Message.StartsWith("test.txt", StringComparison.Ordinal), "readable message for " + mention + ": " + e.Message);
            }
        }

        private static void Correction()
        {
            var corr = new PointingCorrection { Base = AimModelKind.HandTape, MaxShift = 0.05f, BiasU = 0.01f, BiasV = -0.02f };
            corr.ParseLine("feature u0 0.1 0 -0.2 0.2  # comment");
            corr.ParseLine("feature dist 0 0.02 -1 1");
            var a = new AimInput { Hand = new Vec3(0.2f, 0.3f, 1.6f), SpineShoulder = new Vec3(0f, 0.4f, 2.5f), Elbow = new Vec3(0.25f, 0.2f, 1.85f) };
            float u = 0.9f, v = 0.5f;
            corr.Apply(a, ref u, ref v);
            Near(u, 0.9 + 0.01 + 0.1 * 0.2, 1e-6, "u: bias + clamped u0 feature");
            Near(v, 0.5 - 0.02 + 0.02 * 0.5, 1e-6, "v: bias + dist feature");
            Near(PointingCorrection.Feature(PointingCorrection.FeatureIndex("hand_dy"), a, 0.5f, 0.5f), -0.1, 1e-6, "hand_dy");
            Near(PointingCorrection.Feature(PointingCorrection.FeatureIndex("tape_forearm"), a, 0.5f, 0.5f), 0, 0, "tape_forearm without the tape");
            a.TapeFound = true;
            a.TapePoint = a.Hand + (a.Hand - a.Elbow);
            Near(PointingCorrection.Feature(PointingCorrection.FeatureIndex("tape_forearm"), a, 0.5f, 0.5f), 0, 1e-3, "tape_forearm along the forearm");
            var big = new PointingCorrection { BiasU = 1f, MaxShift = 0.08f };
            float bu = 0.5f, bv = 0.5f;
            big.Apply(a, ref bu, ref bv);
            Near(bu, 0.58, 1e-6, "max_shift clamps");
            // A correction for another model is not applied.
            var c = HandTapeCalibration();
            c.Correction = new PointingCorrection { Base = AimModelKind.EyeTape, BiasU = 0.05f };
            AimInput f = Frame(c.Screen, new Vec3(0.2f, 0.1f, 2f), 0.5f, 0.5f, 0);
            c.TryAim(f, out float u0, out _);
            Near(u0, 0.5, 2e-4, "another model's correction is ignored");
            c.Correction.Base = AimModelKind.HandTape;
            c.TryAim(f, out float u1, out _);
            Near(u1, 0.55, 2e-4, "the model's own correction is applied");
        }

        private static void SamplesRoundTrip()
        {
            PointingSynthResult r = PointingSynthetic.Generate(new PointingSynthOptions { Seed = 5, People = 1, Distances = new[] { 2f } });
            string path = Path.Combine(Path.GetTempPath(), "pointing-selftest-" + Guid.NewGuid().ToString("N") + ".tsv");
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("fi-FI");
                PointingSamplesTsv.Write(path, r.Samples.GetRange(0, 100), r.Metadata);
                PointingSamplesTsv.Append(path, r.Samples.GetRange(100, r.Samples.Count - 100));
                List<PointingSample> back = PointingSamplesTsv.Read(path, out var meta);
                Check(back.Count == r.Samples.Count, "row count " + back.Count);
                Check(meta.TryGetValue("seed", out string seed) && seed == "5", "metadata");
                double maxDiff = 0;
                bool same = true;
                for (int i = 0; i < back.Count; i++)
                {
                    PointingSample a = r.Samples[i], b = back[i];
                    same &= a.Person == b.Person && a.Round == b.Round && a.Dot == b.Dot && a.Input.TapeFound == b.Input.TapeFound
                            && a.Input.HandTracked == b.Input.HandTracked && a.Input.ElbowTracked == b.Input.ElbowTracked;
                    maxDiff = Math.Max(maxDiff, Vec3.Distance(a.Input.Hand, b.Input.Hand));
                    maxDiff = Math.Max(maxDiff, Vec3.Distance(a.Input.TapePoint, b.Input.TapePoint));
                    maxDiff = Math.Max(maxDiff, Vec3.Distance(a.Input.TapeRay, b.Input.TapeRay) * 10);
                    maxDiff = Math.Max(maxDiff, Math.Abs(a.Input.Time - b.Input.Time));
                }
                Check(same, "ids and flags survive");
                Check(maxDiff < 1e-4, "values survive to 0.1 mm: " + maxDiff);
                File.WriteAllText(path, "# nothing\nfoo\tbar\n1\t2\n");
                try { PointingSamplesTsv.Read(path); Fail("a wrong header throws"); }
                catch (FormatException e) { Check(e.Message.Contains("person"), "header message: " + e.Message); }
                File.WriteAllText(path, PointingSamplesTsv.Header + "\n" + PointingSamplesTsv.FormatRow(r.Samples[0]).Replace("\t2.00\t", "\tx\t") + "\n");
                try { PointingSamplesTsv.Read(path); Fail("a bad number throws"); }
                catch (FormatException e) { Check(e.Message.Contains("line 2") && e.Message.Contains("distance_hint"), "number message: " + e.Message); }
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
                File.Delete(path);
            }
        }

        private static PointingSynthOptions Clean(AimHabit habit, bool below, int seed) => new PointingSynthOptions
        {
            Seed = seed, People = 2, Habit = habit, KinectBelowTv = below, OtherErrors = 0f, JointNoise = 0f,
            PersonalBiasDegrees = 0f, ReflectionShare = 0f, TapeSeen = 1f,
        };

        private static void FitCleanHand()
        {
            PointingSynthResult r = PointingSynthetic.Generate(Clean(AimHabit.Hand, true, 7));
            PointingFitResult f = PointingFitter.Fit(r.Samples, new PointingFitOptions());
            Check(f.Best != null && f.Best.Model == AimModelKind.HandTape, "hand-tape chosen\n" + f.Summary());
            if (f.Best == null) return;
            Check(Program.CornerError(f.Best.Screen, r.TrueScreen) < 0.01f, "corners within 1 cm: " + Program.CornerError(f.Best.Screen, r.TrueScreen));
            Check(f.Report(AimModelKind.HandTape).LooMedianCm < 0.5f, "leave-one-dot-out under 0.5 cm");
            Check(f.Best.KinectBelowTv, "Kinect below");
        }

        private static void FitEye()
        {
            foreach (bool below in new[] { true, false })
            {
                PointingSynthOptions o = Clean(AimHabit.Eye, below, below ? 21 : 22);
                o.JointNoise = 0.008f;
                o.OtherErrors = 0.3f;
                o.ReflectionShare = 0.01f;
                o.TapeSeen = 0.85f;
                PointingSynthResult r = PointingSynthetic.Generate(o);
                PointingFitResult f = PointingFitter.Fit(r.Samples, new PointingFitOptions());
                Check(f.Best != null && f.Best.Model == AimModelKind.EyeTape, "eye-tape chosen\n" + f.Summary());
                if (f.Best == null) continue;
                float corners = Program.CornerError(f.Best.Screen, r.TrueScreen);
                Check(corners < 0.08f, "corners within 8 cm (Kinect " + (below ? "below" : "above") + "): " + corners);
                Check(f.Best.KinectBelowTv == below, "the Kinect's place found");
                Check(f.Best.LooMedianCm < 3f, "leave-one-dot-out under 3 cm: " + f.Best.LooMedianCm);
            }
        }

        private static void FitRealistic()
        {
            PointingSynthResult r = PointingSynthetic.Generate(new PointingSynthOptions { Seed = 31, People = 1, Distances = new[] { 2f, 1.5f, 3f }, Habit = AimHabit.Hand });
            PointingFitResult f = PointingFitter.Fit(r.Samples, new PointingFitOptions());
            Check(f.Best != null && AimModels.UsesTape(f.Best.Model), "a tape model chosen");
            if (f.Best == null) return;
            Check(f.Best.LooMedianCm < 8f, "leave-one-dot-out under 8 cm: " + f.Best.LooMedianCm);
            Check(f.Best.ForearmLooMedianCm > 0f, "the forearm fallback is calibrated");
            Check(f.Summary().Contains("<- best"), "summary marks the best");
        }

        private static void FitReportsSavedFile()
        {
            PointingSynthResult r = PointingSynthetic.Generate(new PointingSynthOptions { Seed = 41, People = 2, Distances = new[] { 2f, 3f }, Habit = AimHabit.Mixed });
            foreach (var (personBias, person) in new[] { (false, (string)null), (true, (string)null), (false, "p02") })
            {
                var o = new PointingFitOptions { PersonBias = personBias, BiasPerson = person, LeaveOneDotOut = false };
                PointingFitResult f = PointingFitter.Fit(r.Samples, o);
                Check(f.Best != null, "fitted");
                if (f.Best == null) continue;
                // Through the file, as the bridge and eval use it.
                string path = Path.Combine(Path.GetTempPath(), "pointing-selftest-" + Guid.NewGuid().ToString("N") + ".txt");
                f.Best.Save(path);
                PointingCalibration saved = PointingCalibration.Load(path);
                File.Delete(path);
                List<PointingSample> rows = person == null ? r.Samples : r.Samples.FindAll(x => x.Person == person);
                Program.EvalReport e = Program.Evaluate(saved, rows);
                string what = (personBias ? "person bias, mean" : person != null ? "person bias, " + person : "shared") + ": ";
                Near(saved.FrameMedianCm, e.ModelMedianCm, 0.01, what + "stats.frame_cm = eval");
                Near(f.Report(saved.Model).FrameMedianCm, e.ModelMedianCm, 0.01, what + "the report = eval");
                Check(saved.MedianErrorCm < e.ModelMedianCm + 0.5f, what + "the per-dot error is not below what the frames show by much ("
                      + saved.MedianErrorCm + " vs " + e.ModelMedianCm + ")" );
                if (person != null) Check(f.Summary().Contains("keeps p02's"), what + "summary says whose bias");
            }
            // A single person: the file keeps that person's own bias.
            PointingSynthResult one = PointingSynthetic.Generate(new PointingSynthOptions { Seed = 42, People = 1, Distances = new[] { 2f, 3f } });
            PointingFitResult g = PointingFitter.Fit(one.Samples, new PointingFitOptions { PersonBias = true });
            Check(g.Best != null && g.BiasPerson == null, "one person: the file keeps that person's own bias");
            if (g.Best != null)
                Near(g.Best.FrameMedianCm, Program.Evaluate(g.Best, one.Samples).ModelMedianCm, 0.01, "one person: stats = eval");
        }

        private static void FitNoTape()
        {
            PointingSynthOptions o = Clean(AimHabit.Hand, true, 8);
            o.TapeSeen = 0f;
            PointingSynthResult r = PointingSynthetic.Generate(o);
            var samples = r.Samples.ConvertAll(s => { s.Input.TapeFound = false; s.Input.TapeRay = Vec3.Zero; s.Input.TapePoint = Vec3.Zero; return s; });
            PointingFitResult f = PointingFitter.Fit(samples, new PointingFitOptions());
            Check(f.Best != null && f.Best.Model == AimModelKind.Forearm, "forearm chosen without the tape");
            Check(f.Report(AimModelKind.HandTape) != null && !f.Report(AimModelKind.HandTape).Ok, "tape models not fitted");
        }

        private static void FitEmpty()
        {
            PointingFitResult f = PointingFitter.Fit(new List<PointingSample>(), new PointingFitOptions());
            Check(f.Best == null && f.Summary().Length > 0, "empty input");
            var junk = new List<PointingSample>();
            for (int i = 0; i < 50; i++)
                junk.Add(new PointingSample { Person = "p01", Round = 1, Dot = i % 13, U = 0.5f, V = 0.5f, Input = new AimInput { Time = i, Hand = new Vec3(float.NaN, 0, 0) } });
            f = PointingFitter.Fit(junk, null);
            Check(f.Best == null, "junk input");
        }

        private static void EstimatorHoldFade()
        {
            PointingCalibration c = HandTapeCalibration();
            var e = new PointingEstimator(c, new PointingEstimatorOptions { KeepMeanSeconds = 0 });
            var hand = new Vec3(0.25f, 0.1f, 2.0f);
            double t = 0;
            PointingOutput o = default;
            // The wand at (0.3, 0.6), the forearm bent 15 degrees (it points lower).
            for (int i = 0; i < 30; i++, t += 1 / 30.0)
                o = e.Update(Frame(c.Screen, hand, 0.3f, 0.6f, t, 15f));
            Check(o.Tracked && o.Source == PointingSource.Tape, "tape source");
            Near(o.U, 0.3, 0.005, "pointer u");
            Near(o.V, 0.6, 0.005, "pointer v");
            AimInput armOnly = Frame(c.Screen, hand, 0.3f, 0.6f, t, 15f);
            c.TryAimForearm(armOnly, out float armU, out float armV);
            Check(Math.Abs(armV - 0.6f) > 0.1f, "the forearm alone points elsewhere (v " + armV + ")");
            // The tape is lost: 0.5 s later still where the wand points (Hold).
            double lost = t;
            for (; t < lost + 0.5; t += 1 / 30.0)
            {
                AimInput a = Frame(c.Screen, hand, 0.3f, 0.6f, t, 15f);
                a.TapeFound = false;
                o = e.Update(a);
            }
            Check(o.Source == PointingSource.Hold, "hold source");
            Near(o.U, 0.3, 0.01, "held u");
            Near(o.V, 0.6, 0.01, "held v");
            // The arm sweeps right during the hold: the pointer moves with it.
            AimInput moved = default;
            for (int i = 0; i < 6; i++, t += 1 / 30.0)
            {
                moved = Frame(c.Screen, hand, 0.45f, 0.6f, t, 15f);
                moved.TapeFound = false;
                o = e.Update(moved);
            }
            Check(o.U > 0.36f, "the held pointer follows the arm (u " + o.U + ")");
            // After hold + fade: the forearm alone.
            for (; t < lost + 1.6; t += 1 / 30.0)
            {
                moved.Time = t;
                o = e.Update(moved);
            }
            c.TryAimForearm(moved, out armU, out armV);
            Check(o.Source == PointingSource.Arm, "arm source after hold + fade");
            Near(o.V, armV, 0.01, "the forearm's v");
            // The tape comes back: the pointer slides back to it within a few frames.
            for (int i = 0; i < 20; i++, t += 1 / 30.0)
                o = e.Update(Frame(c.Screen, hand, 0.45f, 0.6f, t, 15f));
            Check(o.Source == PointingSource.Tape, "tape again");
            Near(o.V, 0.6, 0.01, "back on the tape");
        }

        private static void EstimatorSpikeAndGate()
        {
            PointingCalibration c = HandTapeCalibration();
            var e = new PointingEstimator(c);
            var hand = new Vec3(0.25f, 0.1f, 2.0f);
            double t = 0;
            PointingOutput o = default;
            for (int i = 0; i < 30; i++, t += 1 / 30.0)
                o = e.Update(Frame(c.Screen, hand, 0.3f, 0.6f, t));
            // One frame with the tape somewhere else (another spot taken for it): ignored.
            AimInput spike = Frame(c.Screen, hand, 0.95f, 0.1f, t);
            AimInput steady = Frame(c.Screen, hand, 0.3f, 0.6f, t);
            spike.Elbow = steady.Elbow; spike.Wrist = steady.Wrist;
            o = e.Update(spike);
            t += 1 / 30.0;
            Check(o.Source == PointingSource.Hold, "a spike is not the tape (" + o.Source + ")");
            Near(o.U, 0.3, 0.02, "the pointer does not jump");
            o = e.Update(Frame(c.Screen, hand, 0.3f, 0.6f, t));
            t += 1 / 30.0;
            Check(o.Source == PointingSource.Tape, "back to the tape");
            // A real jump: the same new place for several frames is believed.
            for (int i = 0; i < 12; i++, t += 1 / 30.0)
            {
                AimInput j = Frame(c.Screen, hand, 0.95f, 0.1f, t);
                j.Elbow = steady.Elbow; j.Wrist = steady.Wrist;
                o = e.Update(j);
            }
            Check(o.Source == PointingSource.Tape, "a lasting jump is believed");
            Check(o.U > 0.85f, "and followed (u " + o.U + ")");
            // The gate: a tape behind the hand (more than 110 degrees from the forearm) is a reflection.
            var g = new PointingEstimator(c);
            for (int i = 0; i < 10; i++, t += 1 / 30.0)
            {
                AimInput a = Frame(c.Screen, hand, 0.5f, 0.5f, t);
                a.TapePoint = a.Hand + (a.Hand - a.Elbow).Normalized * -0.4f;
                a.TapeRay = a.TapePoint.Normalized;
                o = g.Update(a);
            }
            Check(o.Source == PointingSource.Arm, "the gate rejects a tape behind the hand (" + o.Source + ")");
        }

        private static void EstimatorRobust()
        {
            PointingCalibration c = HandTapeCalibration();
            var e = new PointingEstimator(c);
            var hand = new Vec3(0.25f, 0.1f, 2.0f);
            double t = 10;
            PointingOutput o = default;
            for (int i = 0; i < 10; i++, t += 1 / 30.0)
                o = e.Update(Frame(c.Screen, hand, 0.5f, 0.5f, t));
            var nan = Frame(c.Screen, hand, 0.5f, 0.5f, t);
            nan.Hand = new Vec3(float.NaN, float.NaN, float.NaN);
            nan.Elbow = new Vec3(float.PositiveInfinity, 0, 0);
            nan.TapeRay = new Vec3(float.NaN, 0, 0);
            o = e.Update(nan);
            t += 1 / 30.0;
            Check(o.Tracked && o.Source == PointingSource.Hold && !float.IsNaN(o.U), "a NaN frame holds the last pointer");
            o = e.Update(new AimInput { Time = t });
            t += 1 / 30.0;
            Check(!float.IsNaN(o.U) && !float.IsNaN(o.V), "an empty frame does not make NaN");
            o = e.Update(new AimInput { Time = double.NaN });
            Check(!float.IsNaN(o.U), "a NaN time");
            o = e.NoBody(t + 0.3);
            Check(o.Tracked && o.Source == PointingSource.Hold, "no body: hold a while");
            o = e.NoBody(t + 2);
            Check(!o.Tracked && o.Source == PointingSource.None, "no body for long: none");
            // Time going backwards (a replay restarting) starts over.
            o = e.Update(Frame(c.Screen, hand, 0.2f, 0.8f, 0.0));
            Check(o.Tracked && o.Source == PointingSource.Tape && Math.Abs(o.U - 0.2f) < 0.01f, "a restart");
            // A forearm-only calibration never uses the tape.
            var arm = HandTapeCalibration();
            arm.Model = AimModelKind.Forearm;
            o = new PointingEstimator(arm).Update(Frame(arm.Screen, hand, 0.5f, 0.5f, 1));
            Check(o.Source == PointingSource.Arm, "forearm model: arm source");
        }

        private static void EstimatorAllocations()
        {
            PointingCalibration c = SampleCalibration();
            var e = new PointingEstimator(c);
            var frames = new AimInput[64];
            for (int i = 0; i < frames.Length; i++)
            {
                frames[i] = Frame(c.Screen, new Vec3(0.25f, 0.1f, 2f), 0.3f + 0.005f * i, 0.5f, 0);
                frames[i].TapeFound = i % 5 != 0;
            }
            double t = 0;
            for (int i = 0; i < 100; i++, t += 1 / 30.0) { frames[i % 64].Time = t; e.Update(frames[i % 64]); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++, t += 1 / 30.0) { frames[i % 64].Time = t; e.Update(frames[i % 64]); }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(bytes < 1024, "10000 frames allocate " + bytes + " bytes");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 30000; i++, t += 1 / 30.0) { frames[i % 64].Time = t; e.Update(frames[i % 64]); }
            double us = watch.Elapsed.TotalMilliseconds * 1000 / 30000;
            Check(us < 50, "an update takes " + us.ToString("F2", CultureInfo.InvariantCulture) + " us");
        }

        private static void Determinism()
        {
            var o = new PointingSynthOptions { Seed = 77, People = 2, Distances = new[] { 2f, 3f } };
            string a = Text(PointingSynthetic.Generate(o).Samples), b = Text(PointingSynthetic.Generate(o).Samples);
            Check(a == b, "the same seed gives the same samples");
            Check(a != Text(PointingSynthetic.Generate(new PointingSynthOptions { Seed = 78, People = 2, Distances = new[] { 2f, 3f } }).Samples), "another seed differs");
            List<PointingSample> s = PointingSynthetic.Generate(o).Samples;
            string c1 = Calib(PointingFitter.Fit(s, new PointingFitOptions()).Best), c2 = Calib(PointingFitter.Fit(s, new PointingFitOptions()).Best);
            Check(c1 == c2, "the same samples give the same calibration");
        }

        private static string Text(List<PointingSample> samples)
        {
            var sb = new StringBuilder();
            foreach (var s in samples) sb.AppendLine(PointingSamplesTsv.FormatRow(s));
            return sb.ToString();
        }

        private static string Calib(PointingCalibration c)
        {
            c.Created = "";
            using (var w = new StringWriter()) { c.Write(w); return w.ToString(); }
        }
    }
}
