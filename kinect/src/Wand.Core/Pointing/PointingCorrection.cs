using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Wand.Core.Pointing
{
    /// <summary>
    /// A small linear correction of the base model's (u, v), trained offline (ridge regression, kinect/ml/pointing) and
    /// stored as <c>correction=</c> lines in the calibration file (format: correction-format.md):
    /// x_i = clamp(feature_i, lo_i, hi_i); du = bu + sum wu_i x_i; dv = bv + sum wv_i x_i; both clamped to +-MaxShift.
    /// (u, v) is the base model's output after its affine, unclamped. Applied only when <see cref="Base"/> is the
    /// calibration's model.
    /// </summary>
    public sealed class PointingCorrection
    {
        /// <summary>The correction format version this code reads and writes.</summary>
        public const int FormatVersion = 1;

        /// <summary>
        /// The known features (Kinect camera space, m): u0 = u - 0.5, v0 = v - 0.5, u0v0, u0sq, v0sq,
        /// hand_dx/dy/dz = Hand - SpineShoulder, dist = SpineShoulder.Z - 2, side = SpineShoulder.X,
        /// tape_forearm = the angle (radians) between TapePoint - Hand and Hand - Elbow (0 without the tape or with a
        /// vector shorter than 1 cm). Features of a missing joint (Zero) are 0.
        /// </summary>
        public static readonly string[] KnownFeatures =
            { "u0", "v0", "u0v0", "u0sq", "v0sq", "hand_dx", "hand_dy", "hand_dz", "dist", "side", "tape_forearm" };

        /// <summary>The model whose output this corrects.</summary>
        public AimModelKind Base;

        /// <summary>The largest shift either way (viewport units).</summary>
        public float MaxShift = 0.08f;

        /// <summary>The constant shift (bu, bv).</summary>
        public float BiasU, BiasV;

        /// <summary>One line per feature used.</summary>
        public readonly List<Term> Terms = new List<Term>();

        /// <summary>One feature's weights and clamp range.</summary>
        public struct Term
        {
            /// <summary>Index into <see cref="KnownFeatures"/>.</summary>
            public int Feature;

            /// <summary>Weights for du and dv.</summary>
            public float WeightU, WeightV;

            /// <summary>The feature is clamped to lo..hi first.</summary>
            public float Lo, Hi;
        }

        /// <summary>The index of a feature name, or -1.</summary>
        public static int FeatureIndex(string name)
        {
            for (int i = 0; i < KnownFeatures.Length; i++)
                if (string.Equals(KnownFeatures[i], name, StringComparison.Ordinal))
                    return i;
            return -1;
        }

        /// <summary>True when it changes nothing.</summary>
        public bool IsEmpty
        {
            get
            {
                if (BiasU != 0f || BiasV != 0f) return false;
                foreach (Term t in Terms)
                    if (t.WeightU != 0f || t.WeightV != 0f) return false;
                return true;
            }
        }

        /// <summary>One feature's value (before the clamp) for the model output (u, v) of <paramref name="input"/>.</summary>
        public static double Feature(int index, in AimInput input, float u, float v)
        {
            double u0 = u - 0.5, v0 = v - 0.5;
            Vec3 s = input.SpineShoulder;
            bool hasS = AimInput.Has(s), hasHand = hasS && AimInput.Has(input.Hand);
            double result;
            switch (index)
            {
                case 0: result = u0; break;
                case 1: result = v0; break;
                case 2: result = u0 * v0; break;
                case 3: result = u0 * u0; break;
                case 4: result = v0 * v0; break;
                case 5: result = hasHand ? (double)input.Hand.X - s.X : 0; break;
                case 6: result = hasHand ? (double)input.Hand.Y - s.Y : 0; break;
                case 7: result = hasHand ? (double)input.Hand.Z - s.Z : 0; break;
                case 8: result = hasS ? s.Z - 2.0 : 0; break;
                case 9: result = hasS ? s.X : 0; break;
                case 10:
                {
                    if (!input.TapeFound || !AimInput.Has(input.Hand) || !AimInput.Has(input.Elbow)) { result = 0; break; }
                    Vec3 a = input.TapePoint - input.Hand, b = input.Hand - input.Elbow;
                    if (a.Length < 0.01f || b.Length < 0.01f) { result = 0; break; }
                    double c = Vec3.Dot(a, b) / (a.Length * (double)b.Length);
                    result = Math.Acos(c > 1 ? 1 : c < -1 ? -1 : c);
                    break;
                }
                default: result = 0; break;
            }
            return double.IsNaN(result) || double.IsInfinity(result) ? 0 : result;
        }

        /// <summary>Shifts (u, v) by the correction (no allocations).</summary>
        public void Apply(in AimInput input, ref float u, ref float v)
        {
            double du = BiasU, dv = BiasV;
            for (int i = 0; i < Terms.Count; i++)
            {
                Term t = Terms[i];
                double x = Feature(t.Feature, input, u, v);
                if (x < t.Lo) x = t.Lo; else if (x > t.Hi) x = t.Hi;
                du += t.WeightU * x;
                dv += t.WeightV * x;
            }
            double m = MaxShift > 0f ? MaxShift : 0.0;
            u += (float)(du < -m ? -m : du > m ? m : du);
            v += (float)(dv < -m ? -m : dv > m ? m : dv);
        }

        /// <summary>A deep copy.</summary>
        public PointingCorrection Clone()
        {
            var c = new PointingCorrection { Base = Base, MaxShift = MaxShift, BiasU = BiasU, BiasV = BiasV };
            c.Terms.AddRange(Terms);
            return c;
        }

        /// <summary>Writes the correction= lines.</summary>
        public void Write(TextWriter w)
        {
            var ci = CultureInfo.InvariantCulture;
            w.WriteLine("correction=version " + FormatVersion.ToString(ci));
            w.WriteLine("correction=base " + AimModels.Name(Base));
            w.WriteLine("correction=max_shift " + MaxShift.ToString("R", ci));
            w.WriteLine("correction=bias " + BiasU.ToString("R", ci) + " " + BiasV.ToString("R", ci));
            foreach (Term t in Terms)
                w.WriteLine("correction=feature " + KnownFeatures[t.Feature] + " " + t.WeightU.ToString("R", ci) + " "
                            + t.WeightV.ToString("R", ci) + " " + t.Lo.ToString("R", ci) + " " + t.Hi.ToString("R", ci));
        }

        /// <summary>
        /// Reads one correction= value (the text after '='; a trailing '#' comment is ignored) into this correction.
        /// Throws FormatException with the reason.
        /// </summary>
        public void ParseLine(string value)
        {
            int hash = value.IndexOf('#');
            if (hash >= 0) value = value.Substring(0, hash);
            string[] p = value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 0) throw new FormatException("empty correction= line");
            switch (p[0])
            {
                case "version":
                    Count(p, 2);
                    if (p[1] != FormatVersion.ToString(CultureInfo.InvariantCulture))
                        throw new FormatException("correction version " + p[1] + " is not supported (this program reads " + FormatVersion + ")");
                    break;
                case "base":
                    Count(p, 2);
                    if (!AimModels.TryParse(p[1], out Base))
                        throw new FormatException("unknown correction base \"" + p[1] + "\"");
                    break;
                case "max_shift":
                    Count(p, 2);
                    MaxShift = Num(p[1]);
                    break;
                case "bias":
                    Count(p, 3);
                    BiasU = Num(p[1]);
                    BiasV = Num(p[2]);
                    break;
                case "feature":
                    Count(p, 6);
                    int index = FeatureIndex(p[1]);
                    if (index < 0)
                        throw new FormatException("unknown correction feature \"" + p[1] + "\" (known: " + string.Join(" ", KnownFeatures) + ")");
                    Terms.Add(new Term { Feature = index, WeightU = Num(p[2]), WeightV = Num(p[3]), Lo = Num(p[4]), Hi = Num(p[5]) });
                    break;
                default:
                    throw new FormatException("unknown correction line \"" + p[0] + "\" (version, base, max_shift, bias, feature)");
            }
        }

        private static void Count(string[] p, int n)
        {
            if (p.Length != n)
                throw new FormatException("correction=" + p[0] + " needs " + (n - 1) + " value" + (n == 2 ? "" : "s") + ", got " + (p.Length - 1));
        }

        private static float Num(string s)
        {
            if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) || float.IsNaN(f) || float.IsInfinity(f))
                throw new FormatException("\"" + s + "\" is not a number");
            return f;
        }
    }
}
