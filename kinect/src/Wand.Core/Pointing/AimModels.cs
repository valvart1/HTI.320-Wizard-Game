using System;
using Wand.Core.IrTip;

namespace Wand.Core.Pointing
{
    /// <summary>
    /// How a player's pointing is turned into a ray to the TV (see <see cref="AimModels"/>). File names: hand-tape,
    /// eye-tape, elbow-tape, forearm.
    /// </summary>
    public enum AimModelKind
    {
        /// <summary>From the hand joint through the tape.</summary>
        HandTape,

        /// <summary>From an eye point (the head joint moved by <see cref="AimModelParams.EyeOffset"/>) through the tape.</summary>
        EyeTape,

        /// <summary>From the elbow through the tape.</summary>
        ElbowTape,

        /// <summary>No tape: the elbow -> hand line, from the hand (the fallback while the tape is lost).</summary>
        Forearm,
    }

    /// <summary>
    /// The parameters of one aim model: the tape length used to place the tape on its camera ray, a bias rotation of the
    /// ray, the eye offset (eye-tape), and an affine map of (u, v) about the screen's centre.
    /// </summary>
    public sealed class AimModelParams
    {
        /// <summary>
        /// Hand joint to tape (m): the tape is put on its camera ray this far from the hand (the nearer root, as the
        /// detector does). 0 (the default): the frame's own <see cref="AimInput.WandLength"/> (the detector's live
        /// calibration) plus <see cref="LengthOffset"/>; the detector's TapePoint when the frame has no length.
        /// </summary>
        public float Length;

        /// <summary>Added to the detector's wand length when <see cref="Length"/> is 0 (m).</summary>
        public float LengthOffset;

        /// <summary>Bias rotation of the ray (degrees): + yaw moves the pointer right, + pitch moves it up.</summary>
        public float YawDegrees, PitchDegrees;

        /// <summary>
        /// Eye-tape: the eye relative to the head joint (m), in the screen's axes: X along Right, Y along Up, Z toward the
        /// screen (along -Normal).
        /// </summary>
        public Vec3 EyeOffset = DefaultEyeOffset;

        /// <summary>
        /// u' = 0.5 + A[0] (u - 0.5) + A[1] (v - 0.5) + A[4]; v' = 0.5 + A[2] (u - 0.5) + A[3] (v - 0.5) + A[5].
        /// Identity: 1 0 0 1 0 0.
        /// </summary>
        public readonly float[] Affine = { 1f, 0f, 0f, 1f, 0f, 0f };

        /// <summary>The eye offset the fit starts from: 2 cm below and 7 cm in front of the head joint.</summary>
        public static readonly Vec3 DefaultEyeOffset = new Vec3(0f, -0.02f, 0.07f);

        /// <summary>A deep copy.</summary>
        public AimModelParams Clone()
        {
            var p = new AimModelParams { Length = Length, LengthOffset = LengthOffset, YawDegrees = YawDegrees, PitchDegrees = PitchDegrees, EyeOffset = EyeOffset };
            Array.Copy(Affine, p.Affine, 6);
            return p;
        }
    }

    /// <summary>The aim models' rays (cheap, no allocations, never throw).</summary>
    public static class AimModels
    {
        private const float MinLever = 0.05f; // m; a shorter origin -> target line has no direction
        private const float MinLength = 0.15f, MaxLength = 1.0f; // m; the tape length is kept in this range
        private const double DegToRad = Math.PI / 180.0;

        /// <summary>All models, in the order the fitter reports them.</summary>
        public static readonly AimModelKind[] All = { AimModelKind.HandTape, AimModelKind.EyeTape, AimModelKind.ElbowTape, AimModelKind.Forearm };

        /// <summary>The file name of a model: hand-tape, eye-tape, elbow-tape, forearm.</summary>
        public static string Name(AimModelKind kind)
        {
            switch (kind)
            {
                case AimModelKind.HandTape: return "hand-tape";
                case AimModelKind.EyeTape: return "eye-tape";
                case AimModelKind.ElbowTape: return "elbow-tape";
                default: return "forearm";
            }
        }

        /// <summary>Parses a file name (case ignored; underscores allowed).</summary>
        public static bool TryParse(string text, out AimModelKind kind)
        {
            kind = AimModelKind.HandTape;
            if (text == null) return false;
            string t = text.Trim().ToLowerInvariant().Replace('_', '-');
            foreach (AimModelKind k in All)
            {
                if (Name(k) == t) { kind = k; return true; }
            }
            return false;
        }

        /// <summary>True for the models that need the tape.</summary>
        public static bool UsesTape(AimModelKind kind) => kind != AimModelKind.Forearm;

        /// <summary>
        /// The model's ray for one frame (before the bias rotation): its origin and a direction (not unit). False when a
        /// joint or the tape it needs is missing.
        /// </summary>
        public static bool TryRay(AimModelKind kind, AimModelParams p, ScreenGeometry screen, in AimInput input,
            out Vec3 origin, out Vec3 direction)
        {
            origin = Vec3.Zero;
            direction = Vec3.Zero;
            if (!AimInput.Has(input.Hand))
                return false;

            if (kind == AimModelKind.Forearm)
            {
                if (!AimInput.Has(input.Elbow))
                    return false;
                origin = input.Hand;
                direction = input.Hand - input.Elbow;
                return direction.LengthSquared >= MinLever * MinLever && direction.IsFinite;
            }

            if (!TryTapePoint(p, input, out Vec3 tape))
                return false;

            switch (kind)
            {
                case AimModelKind.HandTape:
                    origin = input.Hand;
                    break;
                case AimModelKind.ElbowTape:
                    if (!AimInput.Has(input.Elbow)) return false;
                    origin = input.Elbow;
                    break;
                default: // EyeTape
                    if (!AimInput.Has(input.Head)) return false;
                    Vec3 e = p.EyeOffset;
                    origin = input.Head + screen.Right * e.X + screen.Up * e.Y - screen.Normal * e.Z;
                    break;
            }
            direction = tape - origin;
            return direction.LengthSquared >= MinLever * MinLever && direction.IsFinite;
        }

        /// <summary>The tape point the model uses: on the tape's camera ray at <see cref="AimModelParams.Length"/> from the hand.</summary>
        public static bool TryTapePoint(AimModelParams p, in AimInput input, out Vec3 tape)
        {
            tape = Vec3.Zero;
            if (!input.TapeFound || !AimInput.Has(input.Hand))
                return false;
            if (AimInput.Has(input.TapeRay))
            {
                float length = p.Length > 0f ? p.Length : input.WandLength > 0.1f ? input.WandLength + p.LengthOffset : 0f;
                if (length > 0f)
                {
                    length = length < MinLength ? MinLength : length > MaxLength ? MaxLength : length;
                    return IrTipDetector.TryTipOnRay(input.TapeRay, input.Hand, length, out tape);
                }
            }
            tape = input.TapePoint;
            return AimInput.Has(tape);
        }

        /// <summary>
        /// Where the model points on the screen for one frame, (u, v) not clamped, after the bias and the affine (no
        /// correction). False when the model cannot aim in this frame.
        /// </summary>
        public static bool TryAim(AimModelKind kind, AimModelParams p, ScreenGeometry screen, in AimInput input,
            out float u, out float v)
        {
            u = 0f;
            v = 0f;
            if (p == null || screen == null || !TryRay(kind, p, screen, input, out Vec3 origin, out Vec3 direction))
                return false;
            direction = ApplyBias(direction, screen, p.YawDegrees, p.PitchDegrees);
            if (!screen.TryIntersect(origin, direction, out float ru, out float rv))
                return false;
            ApplyAffine(p.Affine, ru, rv, out u, out v);
            return true;
        }

        /// <summary>
        /// Like <see cref="TryAim"/>, but the pointer stays within <paramref name="margin"/> (viewport units) of the
        /// screen, for the live pointer. A ray that meets the plane farther out is pulled back toward the screen's centre
        /// onto that box (its direction kept), and a ray parallel to the plane or pointing away from it (the wand held
        /// up, down, or toward the player) goes to the box's edge on the side it points to. Without this, a wand pointed
        /// above or below the TV gave pointers many screens away, flipping from one edge to the other as the ray crossed
        /// the plane's direction (seen live, 29 Nov), and the hold offset and the filter carried those values on.
        /// False only when the model cannot aim or the ray points straight away from the screen.
        /// </summary>
        public static bool TryAimBounded(AimModelKind kind, AimModelParams p, ScreenGeometry screen, in AimInput input,
            float margin, out float u, out float v)
        {
            u = 0f;
            v = 0f;
            if (p == null || screen == null || !TryRay(kind, p, screen, input, out Vec3 origin, out Vec3 direction))
                return false;
            direction = ApplyBias(direction, screen, p.YawDegrees, p.PitchDegrees);
            if (screen.TryIntersect(origin, direction, out float ru, out float rv))
            {
                ApplyAffine(p.Affine, ru, rv, out u, out v);
            }
            else
            {
                // Parallel or behind: the side the ray points to, in viewport units (as a far hit would be).
                if (!direction.IsFinite || !(screen.Width > 0f) || !(screen.Height > 0f))
                    return false;
                float dr = Vec3.Dot(direction, screen.Right) / screen.Width;
                float du = Vec3.Dot(direction, screen.Up) / screen.Height;
                float len = (float)Math.Sqrt(dr * dr + du * du);
                if (!(len > 1e-6f))
                    return false;
                const float Far = 1000f;
                ApplyAffine(p.Affine, 0.5f + dr / len * Far, 0.5f + du / len * Far, out u, out v);
            }
            if (float.IsNaN(u) || float.IsNaN(v))
                return false;
            float half = 0.5f + Math.Max(0f, margin);
            float ou = u - 0.5f, ov = v - 0.5f;
            if (float.IsInfinity(ou) || float.IsInfinity(ov))
            {
                ou = float.IsInfinity(ou) ? Math.Sign(ou) : 0f;
                ov = float.IsInfinity(ov) ? Math.Sign(ov) : 0f;
            }
            float m = Math.Max(Math.Abs(ou), Math.Abs(ov)) / half;
            if (m > 1f)
            {
                ou /= m;
                ov /= m;
            }
            u = 0.5f + ou;
            v = 0.5f + ov;
            return true;
        }

        /// <summary>Rotates <paramref name="direction"/> by -yaw about the screen's Up and by pitch about its Right.</summary>
        public static Vec3 ApplyBias(Vec3 direction, ScreenGeometry screen, float yawDegrees, float pitchDegrees)
        {
            if (yawDegrees != 0f)
                direction = Rotate(direction, screen.Up, -yawDegrees * DegToRad);
            if (pitchDegrees != 0f)
                direction = Rotate(direction, screen.Right, pitchDegrees * DegToRad);
            return direction;
        }

        /// <summary>The affine map of <see cref="AimModelParams.Affine"/>.</summary>
        public static void ApplyAffine(float[] a, float u, float v, out float uo, out float vo)
        {
            float du = u - 0.5f, dv = v - 0.5f;
            uo = 0.5f + a[0] * du + a[1] * dv + a[4];
            vo = 0.5f + a[2] * du + a[3] * dv + a[5];
        }

        /// <summary>Rodrigues: <paramref name="v"/> rotated by <paramref name="angle"/> radians about the unit <paramref name="axis"/>.</summary>
        internal static Vec3 Rotate(Vec3 v, Vec3 axis, double angle)
        {
            float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
            return v * cos + Vec3.Cross(axis, v) * sin + axis * (Vec3.Dot(axis, v) * (1f - cos));
        }

        /// <summary>Degrees between two directions (180 when either is zero).</summary>
        public static float AngleDegrees(Vec3 a, Vec3 b)
        {
            float la = a.Length, lb = b.Length;
            if (!(la > 1e-6f) || !(lb > 1e-6f)) return 180f;
            double c = Vec3.Dot(a, b) / (la * lb);
            if (c > 1) c = 1; else if (c < -1) c = -1;
            return (float)(Math.Acos(c) / DegToRad);
        }
    }
}
