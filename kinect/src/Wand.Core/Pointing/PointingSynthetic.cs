using System;
using System.Collections.Generic;
using System.Globalization;
using Wand.Core.IrTip;

namespace Wand.Core.Pointing
{
    /// <summary>How a synthetic person aims the wand.</summary>
    public enum AimHabit
    {
        /// <summary>Puts the tape on the line from the eye to the target.</summary>
        Eye,

        /// <summary>Points the wand (hand -> tape) at the target.</summary>
        Hand,

        /// <summary>People alternate between the two.</summary>
        Mixed,
    }

    /// <summary>Settings for <see cref="PointingSynthetic.Generate"/>.</summary>
    public sealed class PointingSynthOptions
    {
        /// <summary>Random seed (the same seed gives the same file).</summary>
        public int Seed = 1;

        /// <summary>People, each doing one round per distance.</summary>
        public int People = 3;

        /// <summary>The people's aiming habit.</summary>
        public AimHabit Habit = AimHabit.Mixed;

        /// <summary>The Kinect below the TV (else above it).</summary>
        public bool KinectBelowTv = true;

        /// <summary>The rounds' distances from the TV (m).</summary>
        public float[] Distances = { 2f, 1.5f, 2.5f, 3f };

        /// <summary>Players stand up to this far off the TV's centre line (m).</summary>
        public float MaxOffCentre = 0.5f;

        /// <summary>The TV's diagonal (inches) and aspect.</summary>
        public float DiagonalInches = 65f, Aspect = 16f / 9f;

        /// <summary>The share of frames in which the tape is seen.</summary>
        public float TapeSeen = 0.85f;

        /// <summary>Joint noise (m, across the camera's view at 2 m; depth noise is 1.6 times this).</summary>
        public float JointNoise = 0.02f;

        /// <summary>The Kinect's largest tilt (degrees).</summary>
        public float MaxTiltDegrees = 10f;

        /// <summary>The camera's largest distance from the TV's edge (m).</summary>
        public float MaxGap = 0.15f;

        /// <summary>The spread of a person's aiming bias (degrees, per axis).</summary>
        public float PersonalBiasDegrees = 2.5f;

        /// <summary>The share of frames in which a reflection is taken for the tape.</summary>
        public float ReflectionShare = 0.01f;

        /// <summary>
        /// Scales every error of the person and the sensor that the options above do not set (the per-hold aim error and
        /// tremor, the hand joint's offset, the detector's length error, the tape pixel's noise): 1 = realistic, 0 = none.
        /// </summary>
        public float OtherErrors = 1f;

        /// <summary>Frames per second and the hold window (s) per dot.</summary>
        public double FrameRate = 30, HoldSeconds = 1.7;
    }

    /// <summary>What <see cref="PointingSynthetic.Generate"/> made.</summary>
    public sealed class PointingSynthResult
    {
        /// <summary>The samples.</summary>
        public readonly List<PointingSample> Samples = new List<PointingSample>();

        /// <summary>The TV in camera space (the truth the fit should find).</summary>
        public ScreenGeometry TrueScreen;

        /// <summary>Per person: "eye" or "hand".</summary>
        public readonly List<string> Habits = new List<string>();

        /// <summary>The '# key=value' metadata for the samples file.</summary>
        public readonly Dictionary<string, string> Metadata = new Dictionary<string, string>();
    }

    /// <summary>
    /// Synthetic calibration samples for tests and tools: a TV and a Kinect at its edge (below or above, tilted a little),
    /// people at several distances aiming at the 13 dots with an eye-tape or hand-tape habit and a personal bias, Kinect
    /// joint noise (more in depth), the wrist bent against the forearm, tape dropouts and the odd reflection.
    /// </summary>
    public static class PointingSynthetic
    {
        private const double Rad = Math.PI / 180.0;

        /// <summary>Makes the samples (deterministic for a seed).</summary>
        public static PointingSynthResult Generate(PointingSynthOptions o)
        {
            o = o ?? new PointingSynthOptions();
            var rng = new Rng(o.Seed);
            var result = new PointingSynthResult();
            ScreenGeometry.SizeFromDiagonal(o.DiagonalInches, o.Aspect, out float w, out float h);

            // The room: the TV's centre at the origin, x right, y up, z toward the players. The camera's pose in it.
            float gap = rng.Range(0.03f, Math.Max(0.031f, o.MaxGap));
            var kinect = new Vec3(rng.Range(-0.10f, 0.10f), o.KinectBelowTv ? -(h / 2 + gap) : h / 2 + gap, rng.Range(0.0f, 0.08f));
            float tilt = o.KinectBelowTv ? rng.Range(0f, Math.Min(6f, o.MaxTiltDegrees)) : -rng.Range(Math.Min(2f, o.MaxTiltDegrees), o.MaxTiltDegrees);
            float yaw = rng.Range(-3f, 3f), roll = rng.Range(-1f, 1f);
            Vec3 cx = new Vec3(1, 0, 0), cy = new Vec3(0, 1, 0), cz = new Vec3(0, 0, 1);
            cx = AimModels.Rotate(cx, new Vec3(1, 0, 0), -tilt * Rad); cy = AimModels.Rotate(cy, new Vec3(1, 0, 0), -tilt * Rad); cz = AimModels.Rotate(cz, new Vec3(1, 0, 0), -tilt * Rad);
            cx = AimModels.Rotate(cx, new Vec3(0, 1, 0), yaw * Rad); cy = AimModels.Rotate(cy, new Vec3(0, 1, 0), yaw * Rad); cz = AimModels.Rotate(cz, new Vec3(0, 1, 0), yaw * Rad);
            cx = AimModels.Rotate(cx, cz, roll * Rad); cy = AimModels.Rotate(cy, cz, roll * Rad);
            var cam = new Camera { K = kinect, X = cx.Normalized, Y = cy.Normalized, Z = cz.Normalized };
            result.TrueScreen = new ScreenGeometry
            {
                Center = cam.Point(Vec3.Zero), Right = cam.Direction(new Vec3(1, 0, 0)), Up = cam.Direction(new Vec3(0, 1, 0)),
                Width = w, Height = h,
            };
            float floor = -rng.Range(0.95f, 1.2f);

            var ci = CultureInfo.InvariantCulture;
            result.Metadata["synthetic"] = "1";
            result.Metadata["seed"] = o.Seed.ToString(ci);
            result.Metadata["kinect"] = o.KinectBelowTv ? "below" : "above";
            result.Metadata["kinect_tilt_deg"] = tilt.ToString("F1", ci);
            result.Metadata["kinect_gap_m"] = gap.ToString("F3", ci);
            result.Metadata["screen_inches"] = o.DiagonalInches.ToString("F0", ci);
            result.Metadata["left_handed"] = "0";
            result.Metadata["true_screen_center"] = V(result.TrueScreen.Center);
            result.Metadata["true_screen_right"] = V(result.TrueScreen.Right);
            result.Metadata["true_screen_up"] = V(result.TrueScreen.Up);
            result.Metadata["true_screen_size"] = w.ToString("F4", ci) + " " + h.ToString("F4", ci);

            double time = 10.0;
            bool firstEye = rng.Next() < 0.5;
            var habits = new List<string>();
            for (int person = 0; person < Math.Max(1, o.People); person++)
            {
                bool eye = o.Habit == AimHabit.Eye || (o.Habit == AimHabit.Mixed && ((person % 2 == 0) == firstEye));
                string id = "p" + (person + 1).ToString("00", ci);
                result.Habits.Add(eye ? "eye" : "hand");
                habits.Add(id + ":" + (eye ? "eye" : "hand"));
                var me = new Person
                {
                    Eye = eye,
                    Height = rng.Range(1.62f, 1.90f),
                    BiasYaw = rng.Gauss() * o.PersonalBiasDegrees,
                    BiasPitch = rng.Gauss() * o.PersonalBiasDegrees,
                    EyeOffset = new Vec3(rng.Next() < 0.7 || o.OtherErrors == 0f ? 0.032f : -0.032f, -0.02f + 0.01f * o.OtherErrors * rng.Gauss(), 0.07f + 0.01f * o.OtherErrors * rng.Gauss()),
                    Length = rng.Range(0.36f, 0.44f),
                    WristBend = rng.Range(8f, 22f),
                    WristYaw = 5f * rng.Gauss(),
                    WandYaw = 3f * rng.Gauss(),
                    WandPitch = 3f * rng.Gauss(),
                    Reach = rng.Range(0.42f, 0.55f),
                    SightReach = rng.Range(0.82f, 0.95f),
                    HandOffset = new Vec3(0.01f * rng.Gauss(), 0.01f * rng.Gauss(), 0.01f * rng.Gauss()) * o.OtherErrors,
                };
                me.DetectorLength = me.Length + 0.015f * rng.Gauss() * o.OtherErrors;

                for (int round = 0; round < o.Distances.Length; round++)
                {
                    float distance = o.Distances[round];
                    float x0 = rng.Range(-o.MaxOffCentre, o.MaxOffCentre);
                    bool found = rng.Next() < o.TapeSeen;
                    for (int dot = 0; dot < PointingDots.Standard.Length; dot++)
                    {
                        float u = PointingDots.Standard[dot][0], v = PointingDots.Standard[dot][1];
                        var target = new Vec3((u - 0.5f) * w, (v - 0.5f) * h, 0f);
                        float k = o.OtherErrors;
                        float holdYaw = 0.6f * k * rng.Gauss(), holdPitch = 0.6f * k * rng.Gauss();
                        float sway = rng.Range(0f, 6.28f);
                        Vec3 holdHandOffset = new Vec3(0.008f * rng.Gauss(), 0.008f * rng.Gauss(), 0.012f * rng.Gauss()) * k;
                        int frames = (int)Math.Round(o.HoldSeconds * o.FrameRate);
                        for (int f = 0; f < frames; f++)
                        {
                            double t = f / o.FrameRate;
                            // The body, swaying a little.
                            var basePos = new Vec3(x0 + 0.01f * (float)Math.Sin(0.9 * t + sway), floor, distance + 0.01f * (float)Math.Cos(0.7 * t + sway));
                            Vec3 forward = new Vec3(-0.7f * basePos.X, 0f, -distance).Normalized;
                            Vec3 right = new Vec3(-forward.Z, 0f, forward.X);
                            Vec3 up = new Vec3(0, 1, 0);
                            float H = me.Height;
                            Vec3 spineBase = basePos + up * (0.53f * H);
                            Vec3 spineShoulder = basePos + up * (0.82f * H);
                            Vec3 neck = basePos + up * (0.86f * H);
                            Vec3 head = basePos + up * (0.935f * H);
                            Vec3 shoulderR = spineShoulder + right * 0.18f - up * 0.03f;
                            Vec3 shoulderL = spineShoulder - right * 0.18f - up * 0.03f;

                            float tremYaw = me.BiasYaw + holdYaw + k * (0.15f * rng.Gauss() + 0.2f * (float)Math.Sin(2.1 * t + sway));
                            float tremPitch = me.BiasPitch + holdPitch + k * (0.15f * rng.Gauss() + 0.2f * (float)Math.Cos(1.7 * t + sway));
                            Vec3 hand, tape, wand;
                            if (eye)
                            {
                                Vec3 e = head + right * me.EyeOffset.X + up * me.EyeOffset.Y + forward * me.EyeOffset.Z;
                                Vec3 sight = Deflect((target - e).Normalized, tremYaw, tremPitch);
                                tape = e + sight * me.SightReach;
                                wand = Deflect((tape - shoulderR).Normalized, me.WandYaw, me.WandPitch);
                                hand = tape - wand * me.Length;
                            }
                            else
                            {
                                hand = shoulderR + (target - shoulderR).Normalized * me.Reach - up * 0.03f;
                                wand = Deflect((target - hand).Normalized, tremYaw, tremPitch);
                                tape = hand + wand * me.Length;
                            }
                            Vec3 forearm = Deflect(wand, me.WristYaw, -me.WristBend);
                            Vec3 elbow = hand - forearm * 0.28f;
                            Vec3 wrist = hand - forearm * 0.06f;
                            Vec3 handTip = hand + Deflect(wand, 0f, -20f) * 0.07f;

                            float sigma = o.JointNoise * (0.6f + 0.2f * distance);
                            var a = new AimInput { Time = time };
                            Vec3 handMeasured = cam.Point(hand + me.HandOffset + holdHandOffset) + Noise(rng, sigma);
                            a.Hand = handMeasured;
                            a.HandTracked = true;
                            bool elbowInferred = rng.Next() < 0.05;
                            a.Elbow = cam.Point(elbow) + Noise(rng, sigma * (elbowInferred ? 2f : 1f));
                            a.ElbowTracked = !elbowInferred;
                            a.Wrist = cam.Point(wrist) + Noise(rng, sigma);
                            a.HandTip = cam.Point(handTip) + Noise(rng, sigma * 1.5f);
                            bool headLost = rng.Next() < 0.01;
                            a.Head = headLost ? Vec3.Zero : cam.Point(head) + Noise(rng, sigma * 0.5f);
                            a.HeadTracked = !headLost;
                            a.Neck = cam.Point(neck) + Noise(rng, sigma * 0.5f);
                            a.SpineShoulder = cam.Point(spineShoulder) + Noise(rng, sigma * 0.5f);
                            a.ShoulderLeft = cam.Point(shoulderL) + Noise(rng, sigma * 0.7f);
                            a.ShoulderRight = cam.Point(shoulderR) + Noise(rng, sigma * 0.7f);
                            a.SpineBase = cam.Point(spineBase) + Noise(rng, sigma * 0.5f);
                            a.WandLength = me.DetectorLength;

                            // The tape: seen in runs (a two-state chain), now and then a reflection instead.
                            found = found ? rng.Next() >= 0.05 : rng.Next() < 0.05 * o.TapeSeen / Math.Max(0.01f, 1f - o.TapeSeen);
                            if (o.TapeSeen >= 1f) found = true;
                            Vec3 tapeCam = cam.Point(tape);
                            if (rng.Next() < o.ReflectionShare)
                            {
                                tapeCam = cam.Point(new Vec3(x0 + 0.6f, floor + 1.0f, distance + 0.8f));
                                found = true;
                            }
                            if (found)
                            {
                                Vec3 ray = (tapeCam.Normalized + new Vec3(0.001f * rng.Gauss(), 0.001f * rng.Gauss(), 0.001f * rng.Gauss()) * k).Normalized;
                                if (IrTipDetector.TryTipOnRay(ray, handMeasured, me.DetectorLength, out Vec3 point))
                                {
                                    a.TapeFound = true;
                                    a.TapeRay = ray;
                                    a.TapePoint = point;
                                }
                            }

                            result.Samples.Add(new PointingSample
                            {
                                Person = id, Round = round + 1, DistanceHint = distance, Dot = dot, U = u, V = v, Input = a,
                            });
                            time += 1.0 / o.FrameRate;
                        }
                        time += 1.5; // moving to the next dot
                    }
                    time += 5.0;
                }
            }
            result.Metadata["habits"] = string.Join(",", habits);
            return result;
        }

        /// <summary>Turns a direction right by yaw and up by pitch (degrees), about the room's up and the direction's right.</summary>
        private static Vec3 Deflect(Vec3 d, float yawDegrees, float pitchDegrees)
        {
            var up = new Vec3(0, 1, 0);
            d = AimModels.Rotate(d, up, -yawDegrees * Rad);
            Vec3 right = Vec3.Cross(d, up).Normalized;
            if (right == Vec3.Zero) return d;
            return AimModels.Rotate(d, right, pitchDegrees * Rad).Normalized;
        }

        private static Vec3 Noise(Rng rng, float sigma) => new Vec3(sigma * rng.Gauss(), sigma * rng.Gauss(), 1.6f * sigma * rng.Gauss());

        private static string V(Vec3 v) =>
            v.X.ToString("F4", CultureInfo.InvariantCulture) + " " + v.Y.ToString("F4", CultureInfo.InvariantCulture) + " " + v.Z.ToString("F4", CultureInfo.InvariantCulture);

        private struct Camera
        {
            public Vec3 K, X, Y, Z;
            public Vec3 Point(Vec3 room) { Vec3 d = room - K; return new Vec3(Vec3.Dot(d, X), Vec3.Dot(d, Y), Vec3.Dot(d, Z)); }
            public Vec3 Direction(Vec3 room) => new Vec3(Vec3.Dot(room, X), Vec3.Dot(room, Y), Vec3.Dot(room, Z));
        }

        private sealed class Person
        {
            public bool Eye;
            public float Height, BiasYaw, BiasPitch, Length, DetectorLength, WristBend, WristYaw, WandYaw, WandPitch, Reach, SightReach;
            public Vec3 EyeOffset, HandOffset;
        }

        /// <summary>A small deterministic generator (SplitMix64), the same on every runtime.</summary>
        private sealed class Rng
        {
            private ulong _state;
            private bool _hasSpare;
            private double _spare;

            public Rng(int seed) { _state = 0x9E3779B97F4A7C15UL ^ (ulong)(uint)seed * 0xBF58476D1CE4E5B9UL; }

            private ulong NextBits()
            {
                ulong z = _state += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }

            /// <summary>Uniform 0..1.</summary>
            public double Next() => (NextBits() >> 11) * (1.0 / 9007199254740992.0);

            public float Range(float lo, float hi) => lo + (float)Next() * (hi - lo);

            /// <summary>Standard normal (Box-Muller).</summary>
            public float Gauss()
            {
                if (_hasSpare) { _hasSpare = false; return (float)_spare; }
                double u1 = Math.Max(Next(), 1e-300), u2 = Next();
                double r = Math.Sqrt(-2.0 * Math.Log(u1));
                _spare = r * Math.Sin(2 * Math.PI * u2);
                _hasSpare = true;
                return (float)(r * Math.Cos(2 * Math.PI * u2));
            }
        }
    }
}
