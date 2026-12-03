using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Wand.Core.Pointing
{
    /// <summary>
    /// The pointing calibration of one set-up: where the TV is in Kinect camera space, the aim model that fits the
    /// players best with its parameters, the forearm fallback's parameters, an optional trained correction, and the fit's
    /// errors. A text file of key=value lines ('#' comments, InvariantCulture numbers), see <see cref="Save"/>.
    /// </summary>
    public sealed class PointingCalibration
    {
        /// <summary>The file format version this code writes and reads.</summary>
        public const int FormatVersion = 1;

        /// <summary>The TV.</summary>
        public ScreenGeometry Screen = ScreenGeometry.Prior(true);

        /// <summary>The aim model used while the tape is seen (Forearm: the tape is not used).</summary>
        public AimModelKind Model = AimModelKind.HandTape;

        /// <summary>The model's parameters.</summary>
        public AimModelParams Params = new AimModelParams();

        /// <summary>The forearm fallback's parameters (its Length and EyeOffset are not used).</summary>
        public AimModelParams Forearm = new AimModelParams();

        /// <summary>A trained correction applied after the model's affine (null: none).</summary>
        public PointingCorrection Correction;

        /// <summary>The TV's diagonal (inches) the size came from.</summary>
        public float ScreenInches = 65f;

        /// <summary>When it was made (free text, ISO time).</summary>
        public string Created = "";

        /// <summary>Fit statistics (cm on the TV, degrees at the player's distance); 0 when unknown.</summary>
        public float MedianErrorCm, P90ErrorCm, MedianErrorDegrees, P90ErrorDegrees, LooMedianCm, LooP90Cm, ForearmLooMedianCm, MeanDistance;

        /// <summary>Fit statistics: the error per frame (cm, median and 90th), as <c>PointingTool eval</c> measures this file.</summary>
        public float FrameMedianCm, FrameP90Cm;

        /// <summary>Fit statistics: frames and dot holds used.</summary>
        public int Samples, Dots;

        /// <summary>True when the screen's centre is above the camera (the Kinect below the TV).</summary>
        public bool KinectBelowTv => Vec3.Dot(Screen.Center, Screen.Up) > 0f;

        /// <summary>True when the correction is present and was trained for <see cref="Model"/>.</summary>
        public bool CorrectionApplies => Correction != null && Correction.Base == Model && !Correction.IsEmpty;

        /// <summary>
        /// How far outside the screen (viewport units) the live pointer may go before it is held at that box's edge
        /// (<see cref="AimModels.TryAimBounded"/>): the bridge clamps the message to the screen anyway; the margin keeps
        /// the hold offset and the filter sane when the wand points above, below or away from the TV.
        /// </summary>
        public const float LiveMargin = 0.5f;

        /// <summary>
        /// Where the calibrated model points for one frame (u, v not clamped), with the correction. False when the model
        /// cannot aim in this frame (the tape or a joint is missing).
        /// </summary>
        public bool TryAim(in AimInput input, out float u, out float v)
        {
            if (!AimModels.TryAim(Model, Params, Screen, input, out u, out v))
                return false;
            if (CorrectionApplies)
                Correction.Apply(input, ref u, ref v);
            return true;
        }

        /// <summary>
        /// Where the calibrated forearm fallback points (u, v not clamped); with the correction when the model itself is
        /// the forearm.
        /// </summary>
        public bool TryAimForearm(in AimInput input, out float u, out float v)
        {
            if (!AimModels.TryAim(AimModelKind.Forearm, Forearm, Screen, input, out u, out v))
                return false;
            if (Model == AimModelKind.Forearm && CorrectionApplies)
                Correction.Apply(input, ref u, ref v);
            return true;
        }

        /// <summary>
        /// <see cref="TryAim"/> for the live pointer: within <see cref="LiveMargin"/> of the screen
        /// (<see cref="AimModels.TryAimBounded"/>), also when the ray misses the screen's plane. The fit and the
        /// evaluation keep using <see cref="TryAim"/>.
        /// </summary>
        public bool TryAimLive(in AimInput input, out float u, out float v)
        {
            if (!AimModels.TryAimBounded(Model, Params, Screen, input, LiveMargin, out u, out v))
                return false;
            if (CorrectionApplies)
                Correction.Apply(input, ref u, ref v);
            return true;
        }

        /// <summary><see cref="TryAimForearm"/> for the live pointer (see <see cref="TryAimLive"/>).</summary>
        public bool TryAimForearmLive(in AimInput input, out float u, out float v)
        {
            if (!AimModels.TryAimBounded(AimModelKind.Forearm, Forearm, Screen, input, LiveMargin, out u, out v))
                return false;
            if (Model == AimModelKind.Forearm && CorrectionApplies)
                Correction.Apply(input, ref u, ref v);
            return true;
        }

        /// <summary>A deep copy.</summary>
        public PointingCalibration Clone()
        {
            var c = (PointingCalibration)MemberwiseClone();
            c.Screen = Screen.Clone();
            c.Params = Params.Clone();
            c.Forearm = Forearm.Clone();
            c.Correction = Correction?.Clone();
            return c;
        }

        /// <summary>One line: the model, its errors, the TV's size and place.</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            sb.Append(AimModels.Name(Model));
            if (MedianErrorCm > 0f)
                sb.AppendFormat(CultureInfo.InvariantCulture, ", error {0:F1} cm ({1:F1} deg) median, {2:F1} cm 90th", MedianErrorCm, MedianErrorDegrees, P90ErrorCm);
            if (LooMedianCm > 0f)
                sb.AppendFormat(CultureInfo.InvariantCulture, ", leave-one-dot-out {0:F1} cm", LooMedianCm);
            if (FrameMedianCm > 0f)
                sb.AppendFormat(CultureInfo.InvariantCulture, ", per frame {0:F1} cm", FrameMedianCm);
            if (ForearmLooMedianCm > 0f && Model != AimModelKind.Forearm)
                sb.AppendFormat(CultureInfo.InvariantCulture, ", arm fallback {0:F1} cm", ForearmLooMedianCm);
            sb.AppendFormat(CultureInfo.InvariantCulture, "; TV {0:F2} x {1:F2} m at ({2:F2}, {3:F2}, {4:F2}) m, Kinect {5} it",
                Screen.Width, Screen.Height, Screen.Center.X, Screen.Center.Y, Screen.Center.Z, KinectBelowTv ? "below" : "above");
            if (Correction != null)
                sb.Append(CorrectionApplies ? "; correction on" : "; correction ignored (another model)");
            return sb.ToString();
        }

        /// <summary>Writes the file (UTF-8, InvariantCulture). The directory must exist.</summary>
        public void Save(string path)
        {
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false)))
                Write(writer);
        }

        /// <summary>Writes the file's text.</summary>
        public void Write(TextWriter w)
        {
            w.WriteLine("# Wand pointing calibration (Wand.Core.Pointing). Kinect camera space, meters, angles in degrees.");
            w.WriteLine("# " + Describe());
            w.WriteLine("version=" + FormatVersion.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(Created)) w.WriteLine("created=" + Created);
            w.WriteLine("screen_inches=" + F(ScreenInches, 1));
            w.WriteLine("screen.center=" + V(Screen.Center, 4));
            w.WriteLine("screen.right=" + V(Screen.Right, 6));
            w.WriteLine("screen.up=" + V(Screen.Up, 6));
            w.WriteLine("screen.size=" + F(Screen.Width, 4) + " " + F(Screen.Height, 4));
            w.WriteLine("model=" + AimModels.Name(Model));
            WriteParams(w, "model", Params, true);
            WriteParams(w, "forearm", Forearm, false);
            w.WriteLine("stats.samples=" + Samples.ToString(CultureInfo.InvariantCulture));
            w.WriteLine("stats.dots=" + Dots.ToString(CultureInfo.InvariantCulture));
            w.WriteLine("stats.error_cm=" + F(MedianErrorCm, 2) + " " + F(P90ErrorCm, 2));
            w.WriteLine("stats.error_deg=" + F(MedianErrorDegrees, 2) + " " + F(P90ErrorDegrees, 2));
            w.WriteLine("stats.loo_cm=" + F(LooMedianCm, 2) + " " + F(LooP90Cm, 2));
            w.WriteLine("stats.forearm_loo_cm=" + F(ForearmLooMedianCm, 2));
            w.WriteLine("stats.frame_cm=" + F(FrameMedianCm, 2) + " " + F(FrameP90Cm, 2));
            w.WriteLine("stats.distance_m=" + F(MeanDistance, 2));
            if (Correction != null)
                Correction.Write(w);
        }

        private static void WriteParams(TextWriter w, string prefix, AimModelParams p, bool tapeParams)
        {
            if (tapeParams)
            {
                w.WriteLine(prefix + ".length=" + F(p.Length, 4));
                w.WriteLine(prefix + ".length_offset=" + F(p.LengthOffset, 4));
                w.WriteLine(prefix + ".eye=" + V(p.EyeOffset, 4));
            }
            w.WriteLine(prefix + ".bias=" + F(p.YawDegrees, 3) + " " + F(p.PitchDegrees, 3));
            var a = p.Affine;
            w.WriteLine(prefix + ".affine=" + F(a[0], 5) + " " + F(a[1], 5) + " " + F(a[2], 5) + " " + F(a[3], 5) + " " + F(a[4], 5) + " " + F(a[5], 5));
        }

        /// <summary>Reads a calibration file. Throws FileNotFoundException, or FormatException with a readable message.</summary>
        public static PointingCalibration Load(string path)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("The pointing calibration file " + path + " does not exist.", path);
            using (var reader = new StreamReader(path, Encoding.UTF8))
                return Read(reader, path);
        }

        /// <summary>Reads a calibration's text (<paramref name="name"/> is used in error messages).</summary>
        public static PointingCalibration Read(TextReader reader, string name = "calibration")
        {
            var c = new PointingCalibration { Screen = new ScreenGeometry() };
            bool hasVersion = false, hasCenter = false, hasRight = false, hasUp = false, hasSize = false, hasModel = false;
            PointingCorrection correction = null;
            string line;
            int lineNumber = 0;
            while ((line = reader.ReadLine()) != null)
            {
                lineNumber++;
                string t = line.Trim();
                if (t.Length == 0 || t[0] == '#')
                    continue;
                int eq = t.IndexOf('=');
                if (eq <= 0)
                    throw Error(name, lineNumber, "expected key=value, got \"" + t + "\"");
                string key = t.Substring(0, eq).Trim().ToLowerInvariant();
                string value = t.Substring(eq + 1).Trim();
                try
                {
                    switch (key)
                    {
                        case "version":
                            int version = int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
                            if (version != FormatVersion)
                                throw Error(name, lineNumber, "version " + value + " is not supported (this program reads version " + FormatVersion + ")");
                            hasVersion = true;
                            break;
                        case "created": c.Created = value; break;
                        case "screen_inches": c.ScreenInches = Floats(value, 1)[0]; break;
                        case "screen.center": c.Screen.Center = Vector(value); hasCenter = true; break;
                        case "screen.right": c.Screen.Right = Vector(value); hasRight = true; break;
                        case "screen.up": c.Screen.Up = Vector(value); hasUp = true; break;
                        case "screen.size":
                            float[] size = Floats(value, 2);
                            if (!(size[0] > 0.1f) || !(size[1] > 0.1f))
                                throw Error(name, lineNumber, "screen.size must be two sizes in meters above 0.1");
                            c.Screen.Width = size[0];
                            c.Screen.Height = size[1];
                            hasSize = true;
                            break;
                        case "model":
                            if (!AimModels.TryParse(value, out c.Model))
                                throw Error(name, lineNumber, "unknown model \"" + value + "\" (hand-tape, eye-tape, elbow-tape or forearm)");
                            hasModel = true;
                            break;
                        case "model.length": c.Params.Length = Floats(value, 1)[0]; break;
                        case "model.length_offset": c.Params.LengthOffset = Floats(value, 1)[0]; break;
                        case "model.eye": c.Params.EyeOffset = Vector(value); break;
                        case "model.bias": Bias(value, c.Params); break;
                        case "model.affine": Affine(value, c.Params); break;
                        case "forearm.bias": Bias(value, c.Forearm); break;
                        case "forearm.affine": Affine(value, c.Forearm); break;
                        case "stats.samples": c.Samples = int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture); break;
                        case "stats.dots": c.Dots = int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture); break;
                        case "stats.error_cm": { float[] f = Floats(value, 2); c.MedianErrorCm = f[0]; c.P90ErrorCm = f[1]; break; }
                        case "stats.error_deg": { float[] f = Floats(value, 2); c.MedianErrorDegrees = f[0]; c.P90ErrorDegrees = f[1]; break; }
                        case "stats.loo_cm": { float[] f = Floats(value, 2); c.LooMedianCm = f[0]; c.LooP90Cm = f[1]; break; }
                        case "stats.forearm_loo_cm": c.ForearmLooMedianCm = Floats(value, 1)[0]; break;
                        case "stats.frame_cm": { float[] f = Floats(value, 2); c.FrameMedianCm = f[0]; c.FrameP90Cm = f[1]; break; }
                        case "stats.distance_m": c.MeanDistance = Floats(value, 1)[0]; break;
                        case "correction":
                            if (correction == null) correction = new PointingCorrection { Base = (AimModelKind)(-1) };
                            correction.ParseLine(value);
                            break;
                        default: break; // unknown keys are ignored (a newer writer may add some)
                    }
                }
                catch (FormatException e) when (!e.Message.StartsWith(name + ":", StringComparison.Ordinal))
                {
                    throw Error(name, lineNumber, key + ": " + e.Message);
                }
            }

            if (!hasVersion) throw new FormatException(name + ": not a pointing calibration (no version= line).");
            if (!hasCenter || !hasRight || !hasUp || !hasSize)
                throw new FormatException(name + ": the screen is incomplete (screen.center, screen.right, screen.up and screen.size are needed).");
            if (!hasModel) throw new FormatException(name + ": no model= line.");

            // Orthonormalise the screen's axes (a hand-edited file may be a little off).
            Vec3 right = c.Screen.Right.Normalized;
            Vec3 up = (c.Screen.Up - right * Vec3.Dot(c.Screen.Up, right)).Normalized;
            if (right == Vec3.Zero || up == Vec3.Zero)
                throw new FormatException(name + ": screen.right and screen.up must be two different directions.");
            c.Screen.Right = right;
            c.Screen.Up = up;
            if (!(c.Params.Length >= 0f) || c.Params.Length > 1.5f)
                throw new FormatException(name + ": model.length must be 0..1.5 m.");

            if (correction != null && (int)correction.Base < 0)
                correction.Base = c.Model; // no correction=base line: it corrects the file's model
            c.Correction = correction;
            return c;
        }

        private static FormatException Error(string name, int line, string message) =>
            new FormatException(name + ": line " + line.ToString(CultureInfo.InvariantCulture) + ": " + message + ".");

        private static void Bias(string value, AimModelParams p)
        {
            float[] f = Floats(value, 2);
            p.YawDegrees = f[0];
            p.PitchDegrees = f[1];
        }

        private static void Affine(string value, AimModelParams p)
        {
            float[] f = Floats(value, 6);
            Array.Copy(f, p.Affine, 6);
        }

        private static Vec3 Vector(string value)
        {
            float[] f = Floats(value, 3);
            return new Vec3(f[0], f[1], f[2]);
        }

        private static float[] Floats(string value, int count)
        {
            string[] parts = value.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != count)
                throw new FormatException("expected " + count + " number" + (count == 1 ? "" : "s") + ", got \"" + value + "\"");
            var result = new float[count];
            for (int i = 0; i < count; i++)
                result[i] = Number(parts[i]);
            return result;
        }

        private static float Number(string s)
        {
            if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) || float.IsNaN(f) || float.IsInfinity(f))
                throw new FormatException("\"" + s + "\" is not a number");
            return f;
        }

        private static string F(float value, int decimals) => value.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

        private static string V(Vec3 v, int decimals) => F(v.X, decimals) + " " + F(v.Y, decimals) + " " + F(v.Z, decimals);
    }
}
