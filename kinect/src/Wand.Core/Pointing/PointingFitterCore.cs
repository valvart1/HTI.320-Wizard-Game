using System;
using System.Collections.Generic;
using System.Globalization;

namespace Wand.Core.Pointing
{
    /// <remarks>
    /// How the fit works:
    /// <list type="number">
    /// <item>The frames are grouped into dot holds (person, round, dot). Per hold and per kind of model, one robust
    /// frame: the component-wise median of the usable frames (tape models: the tape found, the hand there and the tape
    /// within the 110 degree gate of the forearm; the forearm: hand and elbow there). A hold needs
    /// <see cref="PointingFitOptions.MinFramesPerDot"/> such frames.</item>
    /// <item>Per tape model: Levenberg-Marquardt (numeric Jacobian) on the residuals in meters on the TV, Huber-weighted
    /// per hold, over the screen's pose (6 dof; the size is fixed by the diagonal), the tape length, a yaw/pitch bias, the
    /// eye offset (eye-tape) and an affine of (u, v). Everything is mildly regularised toward a prior (the TV square to
    /// the Kinect, its edge just above or below it; no bias; the affine the identity). Started with the Kinect below and
    /// above the TV; the lower cost wins.</item>
    /// <item>Leave-one-dot-out: for every dot index, a refit without that dot's holds (from the full fit) predicts them.</item>
    /// <item>The forearm fallback is fitted on the best tape model's screen (bias + a freer affine); without any tape
    /// model it fits the screen itself.</item>
    /// <item>The model with the lowest leave-one-dot-out median error wins.</item>
    /// </list>
    /// </remarks>
    public static partial class PointingFitter
    {
        // The parameter vector.
        private const int Cx = 0, Cy = 1, Cz = 2, Wx = 3, Wy = 4, Wz = 5, Len = 6, Yaw = 7, Pitch = 8, Ex = 9, Ey = 10, Ez = 11, A0 = 12;
        private const int ParamCount = 18;
        private const double NoiseScale = 0.03; // m: the prior residuals are scaled as if a hold's error were this
        private const double FailResidual = 1.0; // m per axis when a model cannot aim at a hold
        private const float MinLength = 0.25f, MaxLength = 0.60f;
        private const double Rad = Math.PI / 180.0;

        private sealed class Hold
        {
            public string Person;
            public int PersonIndex;  // 0.. over all the fit's holds
            public int Round, Dot;
            public float U, V, DistanceHint;
            public AimInput Tape, Arm;
            public int TapeFrames, ArmFrames, Frames;
        }

        private sealed class Problem
        {
            public AimModelKind Kind;
            public List<Hold> Holds;
            public double[] Prior, Sigma;
            public bool[] Free;
            public int Count;             // ParamCount + 2 per person when PersonBias
            public bool PersonBias;       // a yaw/pitch offset per person (several people): their own aiming habits
            public int BiasPerson = -1;   // PersonBias: the person whose own bias the file keeps (-1: the shared + the mean)
            public float Width, Height;
            public double Huber;
            public ScreenGeometry Screen = new ScreenGeometry();
            public AimModelParams Params = new AimModelParams();
            public bool UseTape => AimModels.UsesTape(Kind);
        }

        private static PointingFitResult FitCore(IReadOnlyList<PointingSample> samples, PointingFitOptions options)
        {
            var result = new PointingFitResult { Samples = samples?.Count ?? 0 };
            AimModelKind[] kinds = options.Models ?? AimModels.All;
            if (samples == null || samples.Count == 0)
            {
                foreach (AimModelKind k in kinds)
                    result.Models.Add(new PointingModelReport { Model = k, Note = "no samples" });
                return result;
            }

            ScreenGeometry.SizeFromDiagonal(options.DiagonalInches, options.Aspect, out float width, out float height);
            List<Hold> holds = BuildHolds(samples, options.MinFramesPerDot);
            result.Holds = holds.Count;
            float length0 = MedianWandLength(samples);

            var reports = new Dictionary<AimModelKind, PointingModelReport>();
            var thetas = new Dictionary<AimModelKind, double[]>();

            // The tape models.
            foreach (AimModelKind kind in kinds)
            {
                if (!AimModels.UsesTape(kind)) continue;
                var report = new PointingModelReport { Model = kind };
                reports[kind] = report;
                List<Hold> used = holds.FindAll(h => h.TapeFrames >= options.MinFramesPerDot);
                report.Dots = used.Count;
                report.Frames = Sum(used, true);
                if (used.Count < 6) { report.Note = "only " + used.Count + " dots with the tape seen (6 needed)"; continue; }

                double[] best = null;
                double bestCost = double.PositiveInfinity;
                foreach (bool below in Starts(options))
                {
                    Problem p = NewProblem(kind, used, width, height, options, length0, below, null);
                    double[] theta = (double[])p.Prior.Clone();
                    double cost = Solve(p, theta, options.MaxIterations);
                    if (cost < bestCost) { bestCost = cost; best = theta; }
                }
                thetas[kind] = best;
                Problem final = NewProblem(kind, used, width, height, options, length0, Below(best), null);
                Score(final, best, used, options, report);
                report.Calibration = MakeCalibration(final, best, kind, options);
                Stats(report);
                report.KinectBelowTv = Below(best);
                report.Ok = true;
            }

            // The best tape model.
            PointingModelReport bestTape = null;
            foreach (var r in reports.Values)
                if (r.Ok && (bestTape == null || r.Score < bestTape.Score)) bestTape = r;

            // The forearm (always fitted: it is the fallback).
            var arm = new PointingModelReport { Model = AimModelKind.Forearm };
            double[] armTheta = null;
            {
                List<Hold> used = holds.FindAll(h => h.ArmFrames >= options.MinFramesPerDot);
                arm.Dots = used.Count;
                arm.Frames = Sum(used, false);
                if (used.Count < 6)
                {
                    arm.Note = "only " + used.Count + " dots with the hand and elbow seen (6 needed)";
                }
                else
                {
                    double[] fixedScreen = bestTape != null ? thetas[bestTape.Model] : null;
                    double bestCost = double.PositiveInfinity;
                    foreach (bool below in fixedScreen != null ? new[] { Below(fixedScreen) } : Starts(options))
                    {
                        Problem p = NewProblem(AimModelKind.Forearm, used, width, height, options, length0, below, fixedScreen);
                        double[] theta = (double[])p.Prior.Clone();
                        double cost = Solve(p, theta, options.MaxIterations);
                        if (cost < bestCost) { bestCost = cost; armTheta = theta; }
                    }
                    Problem final = NewProblem(AimModelKind.Forearm, used, width, height, options, length0, Below(armTheta), fixedScreen);
                    Score(final, armTheta, used, options, arm);
                    arm.Calibration = MakeCalibration(final, armTheta, AimModelKind.Forearm, options);
                    Stats(arm);
                    arm.KinectBelowTv = Below(armTheta);
                    arm.Ok = true;
                    if (fixedScreen != null) arm.Note = "on the " + AimModels.Name(bestTape.Model) + " screen";
                }
            }
            reports[AimModelKind.Forearm] = arm;

            foreach (AimModelKind k in AimModels.All)
                if (reports.TryGetValue(k, out var r) && (Array.IndexOf(kinds, k) >= 0 || k == AimModelKind.Forearm))
                    result.Models.Add(r);

            // Per frame, as `PointingTool eval` measures the saved calibration (the named person's frames with BiasPerson).
            bool named = options.BiasPerson != null && holds.Exists(h => h.Person == options.BiasPerson);
            foreach (var r in result.Models)
            {
                if (!r.Ok) continue;
                var frame = new List<float>();
                foreach (PointingSample sample in samples)
                {
                    if (named && sample.Person != options.BiasPerson) continue;
                    if (r.TryPredict(sample.Input, out float u, out float v))
                        frame.Add((float)Math.Sqrt((u - sample.U) * width * (u - sample.U) * width + (v - sample.V) * height * (v - sample.V) * height) * 100f);
                }
                r.FrameMedianCm = Median(frame);
                r.FrameP90Cm = Percentile(frame, 0.9);
                if (r.Calibration != null)
                {
                    r.Calibration.FrameMedianCm = r.FrameMedianCm;
                    r.Calibration.FrameP90Cm = r.FrameP90Cm;
                }
            }
            result.PersonBias = options.PersonBias || options.BiasPerson != null;
            result.BiasPerson = named ? options.BiasPerson : null;
            if (options.BiasPerson != null && !named)
                result.Notes.Add("--person " + options.BiasPerson + ": nobody of that name in the samples; the file keeps the shared + mean bias.");

            // The choice.
            PointingModelReport chosen = null;
            foreach (var r in result.Models)
                if (r.Ok && Array.IndexOf(kinds, r.Model) >= 0 && (chosen == null || r.Score < chosen.Score)) chosen = r;
            if (chosen != null && options.PreferEyeTapeCm > 0f)
            {
                // A tape model over the bare forearm, then eye-tape, on near ties (see PointingFitOptions.PreferEyeTapeCm).
                PointingModelReport bestTapeChoice = null, eye = null;
                foreach (var r in result.Models)
                {
                    if (!r.Ok || Array.IndexOf(kinds, r.Model) < 0 || !AimModels.UsesTape(r.Model)) continue;
                    if (bestTapeChoice == null || r.Score < bestTapeChoice.Score) bestTapeChoice = r;
                    if (r.Model == AimModelKind.EyeTape) eye = r;
                }
                PointingModelReport was = chosen;
                // A near tie: within PreferEyeTapeCm and within 1.5 times the best score (clean data: all models are close in cm).
                Func<PointingModelReport, bool> near = r => r.Score <= was.Score + options.PreferEyeTapeCm && r.Score <= 1.5f * was.Score;
                if (chosen.Model == AimModelKind.Forearm && bestTapeChoice != null && near(bestTapeChoice))
                    chosen = bestTapeChoice;
                if (eye != null && chosen != eye && near(eye))
                    chosen = eye;
                if (chosen != was)
                    result.Notes.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "{0} chosen over {1} ({2:0.0} vs {3:0.0} cm): a near tie; {4}",
                        AimModels.Name(chosen.Model), AimModels.Name(was.Model), chosen.Score, was.Score,
                        chosen.Model == AimModelKind.EyeTape ? "eye-tape held up best across grips." : "the tape follows the wrist, the forearm does not."));
            }
            if (chosen == null && arm.Ok) chosen = arm;
            if (chosen == null)
                return result;

            PointingCalibration calibration = chosen.Calibration.Clone();
            if (arm.Ok)
            {
                calibration.Forearm = arm.Calibration.Params.Clone();
                calibration.Forearm.Length = 0f;
                calibration.ForearmLooMedianCm = arm.Score;
                // The other models' calibrations get the same fallback (used by test tools only).
                foreach (var r in result.Models)
                    if (r.Ok && r.Calibration != null && r.Model != AimModelKind.Forearm)
                        r.Calibration.Forearm = calibration.Forearm.Clone();
            }
            result.Best = calibration;
            result.MeanDistance = calibration.MeanDistance;
            return result;
        }

        private static IEnumerable<bool> Starts(PointingFitOptions options)
        {
            if (options.KinectBelowTv.HasValue)
                return new[] { options.KinectBelowTv.Value };
            return new[] { true, false };
        }

        private static bool Below(double[] theta)
        {
            Screen(theta, 1f, 1f, out Vec3 c, out _, out Vec3 up);
            return Vec3.Dot(c, up) > 0f;
        }

        private static int Sum(List<Hold> holds, bool tape)
        {
            int n = 0;
            foreach (Hold h in holds) n += tape ? h.TapeFrames : h.ArmFrames;
            return n;
        }

        // ---------------------------------------------------------------- holds

        private static List<Hold> BuildHolds(IReadOnlyList<PointingSample> samples, int minFrames)
        {
            var groups = new Dictionary<string, List<int>>();
            var order = new List<string>();
            for (int i = 0; i < samples.Count; i++)
            {
                PointingSample s = samples[i];
                string key = (s.Person ?? "") + "\u0001" + s.Round.ToString(CultureInfo.InvariantCulture) + "\u0001" + s.Dot.ToString(CultureInfo.InvariantCulture);
                if (!groups.TryGetValue(key, out var list))
                {
                    list = new List<int>();
                    groups[key] = list;
                    order.Add(key);
                }
                list.Add(i);
            }

            var holds = new List<Hold>();
            var persons = new Dictionary<string, int>(StringComparer.Ordinal);
            var tape = new List<AimInput>();
            var arm = new List<AimInput>();
            foreach (string key in order)
            {
                List<int> idx = groups[key];
                PointingSample first = samples[idx[0]];
                tape.Clear();
                arm.Clear();
                foreach (int i in idx)
                {
                    AimInput a = samples[i].Input;
                    if (!AimInput.Has(a.Hand)) continue;
                    bool hasElbow = AimInput.Has(a.Elbow);
                    if (hasElbow && (a.Hand - a.Elbow).Length >= 0.05f)
                        arm.Add(a);
                    if (a.TapeFound && AimInput.Has(a.TapeRay))
                    {
                        Vec3 point = AimInput.Has(a.TapePoint) ? a.TapePoint : a.TapeRay;
                        if (!hasElbow || AimModels.AngleDegrees(point - a.Hand, a.Hand - a.Elbow) <= 110f)
                            tape.Add(a);
                    }
                }
                var hold = new Hold
                {
                    Person = first.Person, Round = first.Round, Dot = first.Dot, U = first.U, V = first.V,
                    DistanceHint = first.DistanceHint, Frames = idx.Count, TapeFrames = tape.Count, ArmFrames = arm.Count,
                };
                if (tape.Count > 0) hold.Tape = MedianInput(tape, true);
                if (arm.Count > 0) hold.Arm = MedianInput(arm, false);
                if (hold.TapeFrames >= minFrames || hold.ArmFrames >= minFrames)
                {
                    string person = hold.Person ?? "";
                    if (!persons.TryGetValue(person, out int index))
                    {
                        index = persons.Count;
                        persons[person] = index;
                    }
                    hold.PersonIndex = index;
                    holds.Add(hold);
                }
            }
            return holds;
        }

        private static float MedianWandLength(IReadOnlyList<PointingSample> samples)
        {
            var lengths = new List<float>();
            foreach (PointingSample s in samples)
                if (s.Input.WandLength > 0.05f && s.Input.WandLength < 1.5f) lengths.Add(s.Input.WandLength);
            float l = lengths.Count > 0 ? Median(lengths) : 0.40f;
            return l < MinLength ? MinLength : l > MaxLength ? MaxLength : l;
        }

        /// <summary>A frame made of the component-wise medians of <paramref name="frames"/>.</summary>
        private static AimInput MedianInput(List<AimInput> frames, bool tape)
        {
            int n = frames.Count;
            var buffer = new float[n];
            Vec3 Med(Func<AimInput, Vec3> get)
            {
                // A joint missing (Zero) in some frames: the median of the frames that have it.
                var have = new List<AimInput>(n);
                foreach (AimInput f in frames) if (AimInput.Has(get(f))) have.Add(f);
                if (have.Count == 0) return Vec3.Zero;
                float[] b = have.Count == n ? buffer : new float[have.Count];
                for (int i = 0; i < have.Count; i++) b[i] = get(have[i]).X;
                float x = MedianInPlace(b, have.Count);
                for (int i = 0; i < have.Count; i++) b[i] = get(have[i]).Y;
                float y = MedianInPlace(b, have.Count);
                for (int i = 0; i < have.Count; i++) b[i] = get(have[i]).Z;
                float z = MedianInPlace(b, have.Count);
                return new Vec3(x, y, z);
            }

            var m = new AimInput
            {
                Hand = Med(f => f.Hand), Wrist = Med(f => f.Wrist), Elbow = Med(f => f.Elbow), HandTip = Med(f => f.HandTip),
                Head = Med(f => f.Head), Neck = Med(f => f.Neck), SpineShoulder = Med(f => f.SpineShoulder),
                ShoulderLeft = Med(f => f.ShoulderLeft), ShoulderRight = Med(f => f.ShoulderRight), SpineBase = Med(f => f.SpineBase),
            };
            int hand = 0, elbow = 0, head = 0;
            foreach (AimInput f in frames)
            {
                if (f.HandTracked) hand++;
                if (f.ElbowTracked) elbow++;
                if (f.HeadTracked) head++;
            }
            m.HandTracked = 2 * hand >= n;
            m.ElbowTracked = 2 * elbow >= n;
            m.HeadTracked = 2 * head >= n;
            m.Time = frames[n / 2].Time;
            for (int i = 0; i < n; i++) buffer[i] = frames[i].WandLength;
            m.WandLength = MedianInPlace(buffer, n);
            if (tape)
            {
                m.TapeFound = true;
                m.TapeRay = Med(f => f.TapeRay).Normalized;
                m.TapePoint = Med(f => f.TapePoint);
                if (!AimInput.Has(m.TapePoint))
                    m.TapePoint = m.TapeRay;
            }
            return m;
        }

        // ---------------------------------------------------------------- the problem

        private static Problem NewProblem(AimModelKind kind, List<Hold> holds, float width, float height, PointingFitOptions options,
            float length0, bool below, double[] fixedScreen)
        {
            var p = new Problem { Kind = kind, Holds = holds, Width = width, Height = height, Huber = Math.Max(0.005, options.HuberCm / 100.0) };
            int persons = 0;
            var seen = new HashSet<int>();
            foreach (Hold h in holds) { seen.Add(h.PersonIndex); persons = Math.Max(persons, h.PersonIndex + 1); }
            p.PersonBias = (options.PersonBias || options.BiasPerson != null) && seen.Count >= 2;
            if (p.PersonBias && options.BiasPerson != null)
                foreach (Hold h in holds)
                    if (h.Person == options.BiasPerson) { p.BiasPerson = h.PersonIndex; break; }
            p.Count = ParamCount + (p.PersonBias ? 2 * persons : 0);
            p.Prior = new double[p.Count];
            p.Sigma = new double[p.Count];
            p.Free = new bool[p.Count];
            ScreenGeometry prior = ScreenGeometry.Prior(below, options.DiagonalInches, options.Aspect);
            double[] th = p.Prior, sg = p.Sigma;
            // The TV is upright: its Up is the room's up, which the players' spines show (the Kinect's tilt).
            Vec3 c0 = prior.Center;
            if (TryRoomUp(holds, out Vec3 roomUp))
            {
                Vec3 axis = Vec3.Cross(new Vec3(0f, 1f, 0f), roomUp);
                double angle = Math.Asin(Math.Min(1.0, axis.Length));
                if (axis.Length > 1e-6f)
                {
                    axis = axis.Normalized;
                    th[Wx] = axis.X * angle; th[Wy] = axis.Y * angle; th[Wz] = axis.Z * angle;
                    c0 = AimModels.Rotate(c0, axis, angle);
                }
                sg[Wx] = sg[Wz] = 5 * Rad;
            }
            else
            {
                sg[Wx] = sg[Wz] = 12 * Rad;
            }
            sg[Wy] = 12 * Rad;
            th[Cx] = c0.X; th[Cy] = c0.Y; th[Cz] = c0.Z;
            sg[Cx] = 0.30; sg[Cy] = 0.15; sg[Cz] = 0.15;
            th[Len] = 0; sg[Len] = 0.03; // the offset added to the detector's wand length
            bool tape = AimModels.UsesTape(kind);
            bool armAlone = !tape && fixedScreen == null; // the forearm also places the screen (no tape model): keep it tame
            sg[Yaw] = sg[Pitch] = (tape ? 4 : armAlone ? 8 : 20) * Rad;
            Vec3 eye = AimModelParams.DefaultEyeOffset;
            th[Ex] = eye.X; th[Ey] = eye.Y; th[Ez] = eye.Z;
            sg[Ex] = 0.04; sg[Ey] = sg[Ez] = 0.03; // the dominant eye is ~3 cm to either side
            th[A0] = 1; th[A0 + 1] = 0; th[A0 + 2] = 0; th[A0 + 3] = 1; th[A0 + 4] = 0; th[A0 + 5] = 0;
            double lin = tape ? 0.05 : armAlone ? 0.10 : 0.30, off = tape ? 0.03 : armAlone ? 0.05 : 0.20;
            sg[A0] = sg[A0 + 1] = sg[A0 + 2] = sg[A0 + 3] = lin;
            sg[A0 + 4] = sg[A0 + 5] = off;

            for (int i = ParamCount; i < p.Count; i++)
                sg[i] = (tape ? 3 : 5) * Rad; // a person's own aiming bias, around the shared one
            for (int i = 0; i < p.Count; i++) p.Free[i] = true;
            if (p.PersonBias)
                for (int i = ParamCount; i < p.Count; i++)
                    p.Free[i] = seen.Contains((i - ParamCount) / 2);
            if (!tape) p.Free[Len] = false;
            if (kind != AimModelKind.EyeTape) p.Free[Ex] = p.Free[Ey] = p.Free[Ez] = false;
            if (fixedScreen != null)
                for (int i = Cx; i <= Wz; i++) { th[i] = fixedScreen[i]; p.Free[i] = false; }
            return p;
        }

        /// <summary>
        /// The room's up in camera space from the players' spines (SpineBase -> SpineShoulder, averaged over the holds; people
        /// stand upright). False with fewer than 3 holds or a mean more than 25 degrees from the camera's up.
        /// </summary>
        private static bool TryRoomUp(List<Hold> holds, out Vec3 up)
        {
            up = new Vec3(0f, 1f, 0f);
            Vec3 sum = Vec3.Zero;
            int n = 0;
            foreach (Hold h in holds)
            {
                AimInput a = h.ArmFrames > 0 ? h.Arm : h.Tape;
                if (!AimInput.Has(a.SpineShoulder) || !AimInput.Has(a.SpineBase)) continue;
                Vec3 d = a.SpineShoulder - a.SpineBase;
                if (d.Length < 0.2f) continue;
                sum += d.Normalized;
                n++;
            }
            if (n < 3) return false;
            Vec3 mean = sum.Normalized;
            if (AimModels.AngleDegrees(mean, up) > 25f) return false;
            up = mean;
            return true;
        }

        /// <summary>The screen of a parameter vector: the centre and the base axes turned by the rotation vector.</summary>
        private static void Screen(double[] theta, float width, float height, out Vec3 center, out Vec3 right, out Vec3 up)
        {
            center = new Vec3((float)theta[Cx], (float)theta[Cy], (float)theta[Cz]);
            double wx = theta[Wx], wy = theta[Wy], wz = theta[Wz];
            double angle = Math.Sqrt(wx * wx + wy * wy + wz * wz);
            right = new Vec3(1f, 0f, 0f);
            up = new Vec3(0f, 1f, 0f);
            if (angle > 1e-12)
            {
                var axis = new Vec3((float)(wx / angle), (float)(wy / angle), (float)(wz / angle));
                right = AimModels.Rotate(right, axis, angle).Normalized;
                up = AimModels.Rotate(up, axis, angle).Normalized;
            }
        }

        private static void Apply(Problem p, double[] theta)
        {
            Screen(theta, p.Width, p.Height, out Vec3 c, out Vec3 r, out Vec3 u);
            p.Screen.Center = c;
            p.Screen.Right = r;
            p.Screen.Up = u;
            p.Screen.Width = p.Width;
            p.Screen.Height = p.Height;
            AimModelParams m = p.Params;
            m.Length = 0f;
            m.LengthOffset = p.UseTape ? (float)theta[Len] : 0f;
            m.YawDegrees = (float)(theta[Yaw] / Rad);
            m.PitchDegrees = (float)(theta[Pitch] / Rad);
            m.EyeOffset = new Vec3((float)theta[Ex], (float)theta[Ey], (float)theta[Ez]);
            for (int i = 0; i < 6; i++) m.Affine[i] = (float)theta[A0 + i];
        }

        /// <summary>The data residuals (2 per hold, m on the TV) for <paramref name="theta"/>.</summary>
        private static void Residuals(Problem p, double[] theta, List<Hold> holds, double[] r)
        {
            Apply(p, theta);
            for (int i = 0; i < holds.Count; i++)
            {
                Hold h = holds[i];
                AimInput input = p.UseTape ? h.Tape : h.Arm;
                if (p.PersonBias)
                {
                    int k = ParamCount + 2 * h.PersonIndex;
                    p.Params.YawDegrees = (float)((theta[Yaw] + theta[k]) / Rad);
                    p.Params.PitchDegrees = (float)((theta[Pitch] + theta[k + 1]) / Rad);
                }
                if (AimModels.TryAim(p.Kind, p.Params, p.Screen, input, out float u, out float v))
                {
                    r[2 * i] = (u - h.U) * (double)p.Width;
                    r[2 * i + 1] = (v - h.V) * (double)p.Height;
                }
                else
                {
                    r[2 * i] = FailResidual;
                    r[2 * i + 1] = FailResidual;
                }
            }
        }

        private static double RobustCost(Problem p, double[] r, double[] theta)
        {
            double cost = 0, d = p.Huber;
            for (int i = 0; i < r.Length / 2; i++)
            {
                double e = Math.Sqrt(r[2 * i] * r[2 * i] + r[2 * i + 1] * r[2 * i + 1]);
                cost += e <= d ? 0.5 * e * e : d * (e - 0.5 * d);
            }
            for (int j = 0; j < p.Count; j++)
            {
                if (!p.Free[j]) continue;
                double z = NoiseScale * (theta[j] - p.Prior[j]) / p.Sigma[j];
                cost += 0.5 * z * z;
            }
            return cost;
        }

        /// <summary>Levenberg-Marquardt with Huber (IRLS) weights; <paramref name="theta"/> is improved in place. Returns the cost.</summary>
        private static double Solve(Problem p, double[] theta, int maxIterations)
        {
            List<Hold> holds = p.Holds;
            int m = 2 * holds.Count;
            var free = new List<int>();
            for (int j = 0; j < p.Count; j++) if (p.Free[j]) free.Add(j);
            int n = free.Count;
            var r = new double[m];
            var r2 = new double[m];
            var w = new double[m];
            var jac = new double[n, m];
            var a = new double[n, n];
            var g = new double[n];
            var step = new double[n];
            var trial = new double[p.Count];
            double lambda = 1e-3;

            Residuals(p, theta, holds, r);
            double cost = RobustCost(p, r, theta);
            for (int iteration = 0; iteration < maxIterations; iteration++)
            {
                // Huber weights at the current residuals.
                for (int i = 0; i < holds.Count; i++)
                {
                    double e = Math.Sqrt(r[2 * i] * r[2 * i] + r[2 * i + 1] * r[2 * i + 1]);
                    double wi = e <= p.Huber ? 1.0 : p.Huber / e;
                    w[2 * i] = w[2 * i + 1] = wi;
                }
                // Numeric Jacobian.
                for (int k = 0; k < n; k++)
                {
                    int j = free[k];
                    double h = 2e-4;
                    double keep = theta[j];
                    theta[j] = keep + h;
                    Residuals(p, theta, holds, r2);
                    theta[j] = keep;
                    for (int i = 0; i < m; i++) jac[k, i] = (r2[i] - r[i]) / h;
                }
                // Normal equations: (J'WJ + P) and J'Wr + P(theta - prior).
                for (int k = 0; k < n; k++)
                {
                    double gk = 0;
                    for (int i = 0; i < m; i++) gk += jac[k, i] * w[i] * r[i];
                    int jk = free[k];
                    double pk = NoiseScale / p.Sigma[jk];
                    gk += pk * pk * (theta[jk] - p.Prior[jk]);
                    g[k] = gk;
                    for (int l = 0; l <= k; l++)
                    {
                        double s = 0;
                        for (int i = 0; i < m; i++) s += jac[k, i] * w[i] * jac[l, i];
                        if (l == k) s += pk * pk;
                        a[k, l] = s;
                        a[l, k] = s;
                    }
                }

                bool improved = false;
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    if (!SolveDamped(a, g, lambda, step, n))
                    {
                        lambda *= 10;
                        continue;
                    }
                    Array.Copy(theta, trial, p.Count);
                    for (int k = 0; k < n; k++) trial[free[k]] -= step[k];
                    Residuals(p, trial, holds, r2);
                    double trialCost = RobustCost(p, r2, trial);
                    if (trialCost < cost)
                    {
                        double gain = cost - trialCost;
                        Array.Copy(trial, theta, p.Count);
                        Array.Copy(r2, r, m);
                        cost = trialCost;
                        lambda = Math.Max(lambda / 3, 1e-9);
                        improved = true;
                        if (gain < 1e-10 * (1 + cost)) return cost;
                        break;
                    }
                    lambda *= 4;
                }
                if (!improved)
                    break;
            }
            return cost;
        }

        /// <summary>Solves (A + lambda diag(A)) x = g by Cholesky. False when not positive definite.</summary>
        private static bool SolveDamped(double[,] a, double[] g, double lambda, double[] x, int n)
        {
            var l = new double[n, n];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j <= i; j++)
                {
                    double s = a[i, j];
                    if (i == j) s += lambda * a[i, i] + 1e-12;
                    for (int k = 0; k < j; k++) s -= l[i, k] * l[j, k];
                    if (i == j)
                    {
                        if (!(s > 0)) return false;
                        l[i, i] = Math.Sqrt(s);
                    }
                    else
                    {
                        l[i, j] = s / l[j, j];
                    }
                }
            }
            var y = new double[n];
            for (int i = 0; i < n; i++)
            {
                double s = g[i];
                for (int k = 0; k < i; k++) s -= l[i, k] * y[k];
                y[i] = s / l[i, i];
            }
            for (int i = n - 1; i >= 0; i--)
            {
                double s = y[i];
                for (int k = i + 1; k < n; k++) s -= l[k, i] * x[k];
                x[i] = s / l[i, i];
            }
            for (int i = 0; i < n; i++) if (double.IsNaN(x[i]) || double.IsInfinity(x[i])) return false;
            return true;
        }

        // ---------------------------------------------------------------- errors

        private static void Score(Problem p, double[] theta, List<Hold> holds, PointingFitOptions options, PointingModelReport report)
        {
            var cm = new List<float>();
            var deg = new List<float>();
            // With the file keeping one named person's bias, the errors are that person's (the file is theirs).
            Predicate<Hold> reported = h => p.BiasPerson < 0 || h.PersonIndex == p.BiasPerson;
            HoldErrors(p, theta, holds.FindAll(reported), cm, deg);
            report.MedianCm = Median(cm);
            report.P90Cm = Percentile(cm, 0.9);
            report.MedianDegrees = Median(deg);
            report.P90Degrees = Percentile(deg, 0.9);

            if (!options.LeaveOneDotOut)
                return;
            var dots = new List<int>();
            foreach (Hold h in holds) if (!dots.Contains(h.Dot)) dots.Add(h.Dot);
            if (dots.Count < 3)
                return;
            var looCm = new List<float>();
            var looDeg = new List<float>();
            var original = p.Holds;
            foreach (int dot in dots)
            {
                List<Hold> train = holds.FindAll(h => h.Dot != dot);
                List<Hold> test = holds.FindAll(h => h.Dot == dot && reported(h));
                if (train.Count < 6 || test.Count == 0) continue;
                var t = (double[])theta.Clone();
                p.Holds = train;
                Solve(p, t, Math.Max(10, options.MaxIterations / 3));
                HoldErrors(p, t, test, looCm, looDeg);
            }
            report.LooMedianCm = Median(looCm);
            report.LooP90Cm = Percentile(looCm, 0.9);
            report.LooMedianDegrees = Median(looDeg);

            // Leave one round (a person at one place) out.
            var rounds = new List<string>();
            foreach (Hold h in holds) { string k = RoundKey(h); if (reported(h) && !rounds.Contains(k)) rounds.Add(k); }
            if (rounds.Count >= 2)
            {
                var loroCm = new List<float>();
                var loroDeg = new List<float>();
                const int MaxRounds = 12; // many rounds (the class): 12 of them, spread over the list, bound the time
                var chosen = new List<string>();
                for (int i = 0; i < Math.Min(MaxRounds, rounds.Count); i++)
                    chosen.Add(rounds[(int)((long)i * rounds.Count / Math.Min(MaxRounds, rounds.Count))]);
                foreach (string round in chosen)
                {
                    List<Hold> train = holds.FindAll(h => RoundKey(h) != round);
                    List<Hold> test = holds.FindAll(h => RoundKey(h) == round);
                    if (train.Count < 6) continue;
                    var t = (double[])theta.Clone();
                    p.Holds = train;
                    Solve(p, t, Math.Max(10, options.MaxIterations / 3));
                    HoldErrors(p, t, test, loroCm, loroDeg);
                }
                report.LoroMedianCm = Median(loroCm);
                report.LoroP90Cm = Percentile(loroCm, 0.9);
            }
            p.Holds = original;
            Apply(p, theta);
        }

        private static string RoundKey(Hold h) => (h.Person ?? "") + "\u0001" + h.Round.ToString(CultureInfo.InvariantCulture);

        private static void HoldErrors(Problem p, double[] theta, List<Hold> holds, List<float> cm, List<float> deg)
        {
            var r = new double[2 * holds.Count];
            Residuals(p, Shared(p, theta), holds, r);
            for (int i = 0; i < holds.Count; i++)
            {
                double e = Math.Sqrt(r[2 * i] * r[2 * i] + r[2 * i + 1] * r[2 * i + 1]);
                cm.Add((float)(e * 100));
                double d = PlayerDistance(p.Screen, p.UseTape ? holds[i].Tape : holds[i].Arm);
                deg.Add((float)(Math.Atan2(e, Math.Max(d, 0.5)) / Rad));
            }
        }

        /// <summary>
        /// The parameters the calibration file keeps: with per-person biases, the shared bias plus the people's mean one
        /// and no personal part (the errors are reported for whoever plays, not for each person with their own bias).
        /// </summary>
        private static double[] Shared(Problem p, double[] theta)
        {
            if (!p.PersonBias) return theta;
            var t = (double[])theta.Clone();
            double yaw = 0, pitch = 0;
            int n = 0;
            if (p.BiasPerson >= 0)
            {
                int k = ParamCount + 2 * p.BiasPerson;
                t[Yaw] += t[k];
                t[Pitch] += t[k + 1];
                for (int j = ParamCount; j < p.Count; j++) t[j] = 0;
                return t;
            }
            for (int k = ParamCount; k + 1 < p.Count; k += 2)
            {
                if (!p.Free[k]) continue;
                yaw += t[k];
                pitch += t[k + 1];
                n++;
            }
            for (int k = ParamCount; k < p.Count; k++) t[k] = 0;
            if (n > 0) { t[Yaw] += yaw / n; t[Pitch] += pitch / n; }
            return t;
        }

        /// <summary>The player's (the head's, else the spine's, else the hand's) distance from the screen's plane (m).</summary>
        private static double PlayerDistance(ScreenGeometry screen, in AimInput a)
        {
            Vec3 at = AimInput.Has(a.Head) ? a.Head : AimInput.Has(a.SpineShoulder) ? a.SpineShoulder : a.Hand;
            return AimInput.Has(at) ? screen.DistanceTo(at) : 2.0;
        }

        private static PointingCalibration MakeCalibration(Problem p, double[] theta, AimModelKind kind, PointingFitOptions options)
        {
            // The bias the file keeps: the fit's own (one person, or no per-person biases), else the shared one plus the
            // people's mean or the named person's own (Shared). The reported errors use the same (HoldErrors).
            Apply(p, Shared(p, theta));
            var c = new PointingCalibration
            {
                Screen = p.Screen.Clone(),
                Model = kind,
                Params = p.Params.Clone(),
                ScreenInches = options.DiagonalInches,
                Created = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                Samples = kind == AimModelKind.Forearm ? Sum(p.Holds, false) : Sum(p.Holds, true),
                Dots = p.Holds.Count,
            };
            if (kind == AimModelKind.Forearm)
            {
                c.Forearm = p.Params.Clone();
                c.Params.Length = 0f;
                c.Forearm.Length = 0f;
            }
            double sum = 0;
            foreach (Hold h in p.Holds) sum += PlayerDistance(c.Screen, p.UseTape ? h.Tape : h.Arm);
            c.MeanDistance = p.Holds.Count > 0 ? (float)(sum / p.Holds.Count) : 0f;
            return c;
        }

        /// <summary>Copies a report's errors into its calibration's stats.</summary>
        private static void Stats(PointingModelReport r)
        {
            if (r.Calibration == null) return;
            r.Calibration.MedianErrorCm = r.MedianCm;
            r.Calibration.P90ErrorCm = r.P90Cm;
            r.Calibration.MedianErrorDegrees = r.MedianDegrees;
            r.Calibration.P90ErrorDegrees = r.P90Degrees;
            r.Calibration.LooMedianCm = r.LooMedianCm;
            r.Calibration.LooP90Cm = r.LooP90Cm;
        }

        // ---------------------------------------------------------------- small statistics

        private static float Median(List<float> values) => Percentile(values, 0.5);

        private static float Percentile(List<float> values, double q)
        {
            if (values.Count == 0) return 0f;
            var sorted = values.ToArray();
            Array.Sort(sorted);
            double pos = q * (sorted.Length - 1);
            int lo = (int)Math.Floor(pos);
            int hi = Math.Min(lo + 1, sorted.Length - 1);
            return (float)(sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo));
        }

        private static float MedianInPlace(float[] b, int count)
        {
            if (count <= 0) return 0f;
            Array.Sort(b, 0, count);
            return count % 2 == 1 ? b[count / 2] : 0.5f * (b[count / 2 - 1] + b[count / 2]);
        }
    }
}
