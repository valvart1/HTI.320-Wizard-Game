using System;
using System.Collections.Generic;
using System.IO;
using Wand.Core.Pointing;

namespace Wand.Core.Tests
{
    /// <summary>Wand.Core.Pointing: geometry, models, files, the fit on synthetic samples, the live estimator.</summary>
    public class PointingTests
    {
        private const double Frame = 1 / 30.0;

        /// <summary>An exact frame: the wand (0.4 m) from <paramref name="hand"/> at (u, v), the forearm bent down by <paramref name="bend"/> degrees.</summary>
        private static AimInput Aim(ScreenGeometry screen, Vec3 hand, float u, float v, double time, float bend = 0f)
        {
            Vec3 d = (screen.PointAt(u, v) - hand).Normalized;
            Vec3 tape = hand + d * 0.4f;
            Vec3 forearm = d;
            if (bend != 0f)
                forearm = Rotate(d, Vec3.Cross(d, new Vec3(0, 1, 0)).Normalized, -bend * Math.PI / 180.0);
            return new AimInput
            {
                Time = time, HandTracked = true, ElbowTracked = true, HeadTracked = true,
                Hand = hand, Elbow = hand - forearm * 0.28f, Wrist = hand - forearm * 0.06f, HandTip = hand + d * 0.07f,
                SpineShoulder = hand + new Vec3(-0.2f, 0.05f, 0.45f), SpineBase = hand + new Vec3(-0.2f, -0.45f, 0.45f),
                Head = hand + new Vec3(-0.2f, 0.3f, 0.45f), Neck = hand + new Vec3(-0.2f, 0.1f, 0.45f),
                ShoulderLeft = hand + new Vec3(-0.38f, 0.02f, 0.45f), ShoulderRight = hand + new Vec3(-0.02f, 0.02f, 0.45f),
                TapeFound = true, TapeRay = tape.Normalized, TapePoint = tape, WandLength = 0.4f,
            };
        }

        private static Vec3 Rotate(Vec3 v, Vec3 axis, double angle)
        {
            float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
            return v * cos + Vec3.Cross(axis, v) * sin + axis * (Vec3.Dot(axis, v) * (1f - cos));
        }

        private static float CornerError(ScreenGeometry a, ScreenGeometry b)
        {
            float sum = 0f;
            for (int i = 0; i < 4; i++)
                sum += Vec3.Distance(a.PointAt(i % 2, i / 2), b.PointAt(i % 2, i / 2));
            return sum / 4f;
        }

        private static PointingSynthOptions Clean(AimHabit habit, bool below, int seed) => new PointingSynthOptions
        {
            Seed = seed, People = 2, Habit = habit, KinectBelowTv = below, OtherErrors = 0f, JointNoise = 0f,
            PersonalBiasDegrees = 0f, ReflectionShare = 0f, TapeSeen = 1f,
        };

        [Fact]
        public void Screen_PointAt_and_TryIntersect_round_trip()
        {
            var s = new ScreenGeometry { Center = new Vec3(0.1f, 0.5f, -0.05f), Width = 1.44f, Height = 0.81f };
            Vec3 axis = new Vec3(1, 0.3f, 0.1f).Normalized;
            s.Right = Rotate(new Vec3(1, 0, 0), axis, 0.15);
            s.Up = Rotate(new Vec3(0, 1, 0), axis, 0.15);
            var origin = new Vec3(0.3f, 0.2f, 2.2f);
            foreach (var uv in new[] { (0.5f, 0.5f), (0f, 0f), (1f, 1f), (-0.3f, 1.4f) })
            {
                Assert.True(s.TryIntersect(origin, s.PointAt(uv.Item1, uv.Item2) - origin, out float u, out float v));
                Assert.Equal(uv.Item1, u, 1e-4f);
                Assert.Equal(uv.Item2, v, 1e-4f);
            }
            Assert.False(s.TryIntersect(origin, origin - s.Center, out _, out _));
            Assert.False(s.TryIntersect(origin, s.Right, out _, out _));
            Assert.False(s.TryIntersect(new Vec3(float.NaN, 0, 0), new Vec3(0, 0, -1), out _, out _));
            ScreenGeometry prior = ScreenGeometry.Prior(false);
            Assert.Equal(1.439f, prior.Width, 0.002f);
            Assert.True(prior.Center.Y < -0.4f);
        }

        [Fact]
        public void Models_are_exact_on_exact_frames()
        {
            ScreenGeometry s = ScreenGeometry.Prior(true);
            var p = new AimModelParams();
            AimInput bent = Aim(s, new Vec3(0.25f, 0.1f, 1.8f), 0.1f, 0.9f, 0, 15f);
            Assert.True(AimModels.TryAim(AimModelKind.HandTape, p, s, bent, out float u, out float v));
            Assert.Equal(0.1f, u, 2e-4f);
            Assert.Equal(0.9f, v, 2e-4f);
            AimInput straight = Aim(s, new Vec3(0.25f, 0.1f, 1.8f), 0.7f, 0.3f, 0);
            Assert.True(AimModels.TryAim(AimModelKind.Forearm, p, s, straight, out u, out v));
            Assert.Equal(0.7f, u, 2e-4f);
            Assert.Equal(0.3f, v, 2e-4f);
            straight.TapeFound = false;
            Assert.False(AimModels.TryAim(AimModelKind.EyeTape, p, s, straight, out _, out _));
        }

        [Fact]
        public void Bounded_aim_keeps_the_pointer_near_the_screen()
        {
            ScreenGeometry s = ScreenGeometry.Prior(true);
            var p = new AimModelParams();
            var hand = new Vec3(0.25f, 0.1f, 1.8f);
            const float m = PointingCalibration.LiveMargin;

            // On the screen: exactly the unbounded aim.
            AimInput on = Aim(s, hand, 0.3f, 0.6f, 0);
            Assert.True(AimModels.TryAimBounded(AimModelKind.Forearm, p, s, on, m, out float u, out float v));
            Assert.Equal(0.3f, u, 2e-4f);
            Assert.Equal(0.6f, v, 2e-4f);

            // Far above the TV: held at the margin above it, still in the middle.
            AimInput above = Aim(s, hand, 0.5f, 6f, 0);
            Assert.True(AimModels.TryAimBounded(AimModelKind.Forearm, p, s, above, m, out u, out v));
            Assert.Equal(1f + m, v, 1e-3f);
            Assert.InRange(u, 0.45f, 0.55f);

            // Up and back toward the player (no hit on the plane): the top edge, not the other side.
            AimInput away = Aim(s, hand, 0.5f, 0.5f, 0);
            Vec3 upBack = (s.Up + s.Normal * 0.8f).Normalized;
            away.Elbow = hand - upBack * 0.28f;
            away.Wrist = hand - upBack * 0.06f;
            Assert.False(AimModels.TryAim(AimModelKind.Forearm, p, s, away, out _, out _));
            Assert.True(AimModels.TryAimBounded(AimModelKind.Forearm, p, s, away, m, out u, out v));
            Assert.Equal(1f + m, v, 1e-3f);
            Assert.InRange(u, 0.4f, 0.6f);

            // Down and back: the bottom edge.
            Vec3 downBack = (s.Up * -1f + s.Normal * 0.8f).Normalized;
            away.Elbow = hand - downBack * 0.28f;
            away.Wrist = hand - downBack * 0.06f;
            Assert.True(AimModels.TryAimBounded(AimModelKind.Forearm, p, s, away, m, out u, out v));
            Assert.Equal(-m, v, 1e-3f);
        }

        [Fact]
        public void Calibration_file_round_trips_in_Finnish_culture()
        {
            var c = new PointingCalibration { Screen = ScreenGeometry.Prior(false), Model = AimModelKind.EyeTape, LooMedianCm = 3.5f };
            c.Params.LengthOffset = -0.012f;
            c.Params.YawDegrees = -1.25f;
            c.Params.Affine[0] = 1.02f;
            c.Forearm.PitchDegrees = 9.5f;
            c.Correction = new PointingCorrection { Base = AimModelKind.EyeTape, BiasU = 0.004f };
            c.Correction.ParseLine("feature hand_dy -0.01 0.038 -0.25 0.35");
            string path = Path.Combine(Path.GetTempPath(), "pointing-test-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                using (CultureScope.Finnish())
                {
                    c.Save(path);
                    PointingCalibration d = PointingCalibration.Load(path);
                    Assert.Equal(AimModelKind.EyeTape, d.Model);
                    Assert.Equal(c.Screen.Center.Y, d.Screen.Center.Y, 1e-4f);
                    Assert.Equal(-0.012f, d.Params.LengthOffset, 1e-4f);
                    Assert.Equal(-1.25f, d.Params.YawDegrees, 1e-3f);
                    Assert.Equal(1.02f, d.Params.Affine[0], 1e-5f);
                    Assert.Equal(9.5f, d.Forearm.PitchDegrees, 1e-3f);
                    Assert.Equal(3.5f, d.LooMedianCm, 0.01f);
                    Assert.True(d.CorrectionApplies);
                    Assert.Single(d.Correction.Terms);
                    Assert.Contains("eye-tape", d.Describe());
                }
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void Calibration_errors_name_the_line()
        {
            var c = new PointingCalibration();
            var w = new StringWriter();
            c.Write(w);
            string good = w.ToString();
            Assert.Throws<FormatException>(() => PointingCalibration.Read(new StringReader(""), "x"));
            var e = Assert.Throws<FormatException>(() => PointingCalibration.Read(new StringReader(good.Replace("model=hand-tape", "model=nose")), "x"));
            Assert.Contains("line", e.Message);
            Assert.Contains("nose", e.Message);
            e = Assert.Throws<FormatException>(() => PointingCalibration.Read(new StringReader(good + "correction=feature banana 1 1 0 1\n"), "x"));
            Assert.Contains("banana", e.Message);
            Assert.Throws<FileNotFoundException>(() => PointingCalibration.Load(Path.Combine(Path.GetTempPath(), "no-such-pointing.txt")));
        }

        [Fact]
        public void Correction_applies_only_to_its_model_and_is_clamped()
        {
            var c = new PointingCalibration { Screen = ScreenGeometry.Prior(true), Model = AimModelKind.HandTape };
            AimInput a = Aim(c.Screen, new Vec3(0.2f, 0.1f, 2f), 0.5f, 0.5f, 0);
            c.Correction = new PointingCorrection { Base = AimModelKind.EyeTape, BiasU = 0.05f };
            c.TryAim(a, out float u, out _);
            Assert.Equal(0.5f, u, 2e-4f);
            c.Correction.Base = AimModelKind.HandTape;
            c.TryAim(a, out u, out _);
            Assert.Equal(0.55f, u, 2e-4f);
            c.Correction.BiasU = 1f;
            c.TryAim(a, out u, out _);
            Assert.Equal(0.58f, u, 2e-4f); // max_shift 0.08
        }

        [Fact]
        public void Samples_file_round_trips()
        {
            PointingSynthResult r = PointingSynthetic.Generate(new PointingSynthOptions { Seed = 5, People = 1, Distances = new[] { 2f } });
            string path = Path.Combine(Path.GetTempPath(), "pointing-test-" + Guid.NewGuid().ToString("N") + ".tsv");
            try
            {
                using (CultureScope.Finnish())
                {
                    PointingSamplesTsv.Write(path, r.Samples.GetRange(0, 50), r.Metadata);
                    PointingSamplesTsv.Append(path, r.Samples.GetRange(50, r.Samples.Count - 50));
                    List<PointingSample> back = PointingSamplesTsv.Read(path, out var meta);
                    Assert.Equal(r.Samples.Count, back.Count);
                    Assert.Equal("5", meta["seed"]);
                    for (int i = 0; i < back.Count; i += 37)
                    {
                        Assert.Equal(r.Samples[i].Dot, back[i].Dot);
                        Assert.Equal(r.Samples[i].Input.TapeFound, back[i].Input.TapeFound);
                        Assert.True(Vec3.Distance(r.Samples[i].Input.Hand, back[i].Input.Hand) < 1e-4f);
                    }
                }
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void Fit_recovers_a_clean_screen_and_the_hand_tape_model()
        {
            PointingSynthResult r = PointingSynthetic.Generate(Clean(AimHabit.Hand, true, 7));
            PointingFitResult f = PointingFitter.Fit(r.Samples, new PointingFitOptions());
            Assert.NotNull(f.Best);
            Assert.Equal(AimModelKind.HandTape, f.Best.Model);
            Assert.True(CornerError(f.Best.Screen, r.TrueScreen) < 0.01f, f.Summary());
            Assert.True(f.BestErrorCm < 0.5f);
        }

        [Fact]
        public void Fit_finds_the_eye_tape_model_and_the_Kinect_above_the_TV()
        {
            PointingSynthOptions o = Clean(AimHabit.Eye, false, 22);
            o.JointNoise = 0.008f;
            o.OtherErrors = 0.3f;
            o.TapeSeen = 0.85f;
            o.ReflectionShare = 0.01f;
            PointingSynthResult r = PointingSynthetic.Generate(o);
            PointingFitResult f = PointingFitter.Fit(r.Samples, new PointingFitOptions());
            Assert.NotNull(f.Best);
            Assert.Equal(AimModelKind.EyeTape, f.Best.Model);
            Assert.False(f.Best.KinectBelowTv);
            Assert.True(CornerError(f.Best.Screen, r.TrueScreen) < 0.08f, f.Summary());
            Assert.True(f.Best.ForearmLooMedianCm > 0f);
        }

        [Theory]
        [InlineData(false, null)]
        [InlineData(true, null)]
        [InlineData(false, "p02")]
        public void Fit_reports_the_error_of_the_saved_calibration(bool personBias, string person)
        {
            PointingSynthResult r = PointingSynthetic.Generate(new PointingSynthOptions { Seed = 41, People = 2, Distances = new[] { 2f, 3f } });
            PointingFitResult f = PointingFitter.Fit(r.Samples, new PointingFitOptions { PersonBias = personBias, BiasPerson = person, LeaveOneDotOut = false });
            Assert.NotNull(f.Best);
            var w = new StringWriter();
            f.Best.Write(w);
            PointingCalibration saved = PointingCalibration.Read(new StringReader(w.ToString()));
            var frame = new List<float>();
            foreach (PointingSample s in r.Samples)
            {
                if (person != null && s.Person != person) continue;
                if (saved.TryAim(s.Input, out float u, out float v))
                    frame.Add((float)Math.Sqrt((u - s.U) * saved.Screen.Width * (u - s.U) * saved.Screen.Width
                                               + (v - s.V) * saved.Screen.Height * (v - s.V) * saved.Screen.Height) * 100f);
            }
            frame.Sort();
            float median = frame.Count % 2 == 1 ? frame[frame.Count / 2] : 0.5f * (frame[frame.Count / 2 - 1] + frame[frame.Count / 2]);
            Assert.Equal(median, saved.FrameMedianCm, 0.01f);
        }

        [Fact]
        public void Fit_without_data_has_no_best()
        {
            Assert.Null(PointingFitter.Fit(new List<PointingSample>(), null).Best);
        }

        [Fact]
        public void Estimator_holds_the_tape_offset_then_fades_to_the_arm()
        {
            var c = new PointingCalibration { Screen = ScreenGeometry.Prior(true), Model = AimModelKind.HandTape };
            var e = new PointingEstimator(c, new PointingEstimatorOptions { KeepMeanSeconds = 0 });
            var hand = new Vec3(0.25f, 0.1f, 2.0f);
            double t = 0;
            PointingOutput o = default;
            for (int i = 0; i < 30; i++, t += Frame) o = e.Update(Aim(c.Screen, hand, 0.3f, 0.6f, t, 15f));
            Assert.Equal(PointingSource.Tape, o.Source);
            Assert.Equal(0.6f, o.V, 0.005f);
            double lost = t;
            AimInput a = default;
            for (; t < lost + 0.5; t += Frame)
            {
                a = Aim(c.Screen, hand, 0.3f, 0.6f, t, 15f);
                a.TapeFound = false;
                o = e.Update(a);
            }
            Assert.Equal(PointingSource.Hold, o.Source);
            Assert.Equal(0.6f, o.V, 0.01f);
            for (; t < lost + 1.6; t += Frame) { a.Time = t; o = e.Update(a); }
            Assert.Equal(PointingSource.Arm, o.Source);
            c.TryAimForearm(a, out _, out float armV);
            Assert.Equal(armV, o.V, 0.01f);
            Assert.True(Math.Abs(armV - 0.6f) > 0.1f);
        }

        [Fact]
        public void Estimator_keeps_the_average_offset_after_a_longer_loss()
        {
            var c = new PointingCalibration { Screen = ScreenGeometry.Prior(true), Model = AimModelKind.HandTape };
            var e = new PointingEstimator(c);
            var hand = new Vec3(0.25f, 0.1f, 2.0f);
            double t = 0;
            PointingOutput o = default;
            // 4 s with the wand bent 15 degrees from the forearm, at (0.3, 0.6).
            for (int i = 0; i < 120; i++, t += Frame) o = e.Update(Aim(c.Screen, hand, 0.3f, 0.6f, t, 15f));
            double lost = t;
            AimInput a = Aim(c.Screen, hand, 0.3f, 0.6f, t, 15f);
            a.TapeFound = false;
            // 3 s and 8 s later: still near the wand's aim (the bend kept), not the bare forearm.
            for (; t < lost + 3.0; t += Frame) { a.Time = t; o = e.Update(a); }
            Assert.Equal(PointingSource.Hold, o.Source);
            Assert.Equal(0.6f, o.V, 0.02f);
            for (; t < lost + 8.0; t += Frame) { a.Time = t; o = e.Update(a); }
            Assert.Equal(0.6f, o.V, 0.02f);
            // Long after (hold + fade + keep + fade = 10.2 s): the forearm alone.
            for (; t < lost + 10.5; t += Frame) { a.Time = t; o = e.Update(a); }
            Assert.Equal(PointingSource.Arm, o.Source);
            c.TryAimForearm(a, out _, out float armV);
            Assert.Equal(armV, o.V, 0.01f);
        }

        [Fact]
        public void Estimator_smooths_a_shaking_tape_more_than_the_final_filter_alone()
        {
            var c = new PointingCalibration { Screen = ScreenGeometry.Prior(true), Model = AimModelKind.HandTape };
            var hand = new Vec3(0.25f, 0.1f, 2.0f);
            float Shake(PointingEstimatorOptions options)
            {
                var e = new PointingEstimator(c, options);
                double t = 0;
                float min = float.MaxValue, max = float.MinValue;
                for (int i = 0; i < 90; i++, t += Frame)
                {
                    // the tip shaking by 2 % of the TV's width from frame to frame
                    PointingOutput o = e.Update(Aim(c.Screen, hand, i % 2 == 0 ? 0.51f : 0.49f, 0.5f, t));
                    Assert.Equal(PointingSource.Tape, o.Source);
                    if (i >= 60) { min = Math.Min(min, o.U); max = Math.Max(max, o.U); }
                }
                return max - min;
            }
            float without = Shake(new PointingEstimatorOptions { TapeMinCutoff = 0f });
            float with = Shake(new PointingEstimatorOptions());
            Assert.True(with < 0.5f * without, $"shake {with:0.00000} with the tape filter, {without:0.00000} without");
        }

        [Fact]
        public void Estimator_with_the_tape_filter_still_follows_a_quick_move()
        {
            var c = new PointingCalibration { Screen = ScreenGeometry.Prior(true), Model = AimModelKind.HandTape };
            var e = new PointingEstimator(c);
            var hand = new Vec3(0.25f, 0.1f, 2.0f);
            double t = 0;
            for (int i = 0; i < 30; i++, t += Frame) e.Update(Aim(c.Screen, hand, 0.3f, 0.5f, t));
            double moved = t, arrived = double.NaN;
            for (; t < moved + 1.5; t += Frame)
            {
                PointingOutput o = e.Update(Aim(c.Screen, hand, 0.7f, 0.5f, t));
                if (Math.Abs(o.U - 0.7f) < 0.02f) { arrived = t - moved; break; }
            }
            Assert.True(arrived < 0.6, $"a jump of 40 % of the width arrived after {arrived:0.00} s");
        }

        [Fact]
        public void Estimator_ignores_a_one_frame_spike_and_reflections_behind_the_hand()
        {
            var c = new PointingCalibration { Screen = ScreenGeometry.Prior(true), Model = AimModelKind.HandTape };
            var e = new PointingEstimator(c);
            var hand = new Vec3(0.25f, 0.1f, 2.0f);
            double t = 0;
            PointingOutput o = default;
            for (int i = 0; i < 30; i++, t += Frame) o = e.Update(Aim(c.Screen, hand, 0.3f, 0.6f, t));
            AimInput spike = Aim(c.Screen, hand, 0.95f, 0.1f, t);
            AimInput steady = Aim(c.Screen, hand, 0.3f, 0.6f, t);
            spike.Elbow = steady.Elbow;
            o = e.Update(spike);
            Assert.NotEqual(PointingSource.Tape, o.Source);
            Assert.Equal(0.3f, o.U, 0.02f);

            var g = new PointingEstimator(c);
            for (int i = 0; i < 10; i++, t += Frame)
            {
                AimInput a = Aim(c.Screen, hand, 0.5f, 0.5f, t);
                a.TapePoint = a.Hand - (a.Hand - a.Elbow).Normalized * 0.4f;
                a.TapeRay = a.TapePoint.Normalized;
                o = g.Update(a);
            }
            Assert.Equal(PointingSource.Arm, o.Source);
        }

        [Fact]
        public void Estimator_never_throws_on_NaN_and_holds_without_a_body()
        {
            var c = new PointingCalibration { Screen = ScreenGeometry.Prior(true), Model = AimModelKind.EyeTape };
            var e = new PointingEstimator(c);
            double t = 10;
            PointingOutput o = default;
            for (int i = 0; i < 10; i++, t += Frame) o = e.Update(Aim(c.Screen, new Vec3(0.25f, 0.1f, 2f), 0.5f, 0.5f, t));
            AimInput nan = Aim(c.Screen, new Vec3(0.25f, 0.1f, 2f), 0.5f, 0.5f, t);
            nan.Hand = new Vec3(float.NaN, float.NaN, float.NaN);
            nan.Head = new Vec3(float.PositiveInfinity, 0, 0);
            o = e.Update(nan);
            Assert.False(float.IsNaN(o.U) || float.IsNaN(o.V));
            o = e.Update(new AimInput { Time = t + Frame });
            Assert.False(float.IsNaN(o.U));
            Assert.True(e.NoBody(t + 0.3).Tracked);
            o = e.NoBody(t + 3);
            Assert.False(o.Tracked);
            Assert.Equal(PointingSource.None, o.Source);
        }

        [Fact]
        public void Synthetic_samples_and_the_fit_are_deterministic()
        {
            var o = new PointingSynthOptions { Seed = 77, People = 1, Distances = new[] { 2f, 3f } };
            List<PointingSample> a = PointingSynthetic.Generate(o).Samples, b = PointingSynthetic.Generate(o).Samples;
            Assert.Equal(a.Count, b.Count);
            for (int i = 0; i < a.Count; i += 11)
                Assert.Equal(PointingSamplesTsv.FormatRow(a[i]), PointingSamplesTsv.FormatRow(b[i]));
            PointingCalibration x = PointingFitter.Fit(a, new PointingFitOptions()).Best, y = PointingFitter.Fit(a, new PointingFitOptions()).Best;
            x.Created = y.Created = "";
            var wx = new StringWriter();
            var wy = new StringWriter();
            x.Write(wx);
            y.Write(wy);
            Assert.Equal(wx.ToString(), wy.ToString());
        }
    }
}
