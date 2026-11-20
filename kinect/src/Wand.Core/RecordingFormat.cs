using System;
using System.Globalization;
using System.Text;

namespace Wand.Core
{
    /// <summary>
    /// The text format of one recorded SensorFrame line (see kinect/RECORDING.md):
    /// <code>
    /// &lt;time&gt; &lt;available 0|1&gt; &lt;bodyCount&gt;[ | &lt;trackingId&gt; &lt;leftHand&gt; &lt;rightHand&gt; &lt;joint0&gt; ... &lt;joint24&gt;]...
    /// joint = &lt;x&gt;,&lt;y&gt;,&lt;z&gt;,&lt;state&gt;
    /// </code>
    /// Invariant culture everywhere; time has 6 decimals, joint coordinates 4 (0.1 mm).
    /// </summary>
    public static class RecordingFormat
    {
        /// <summary>Required first line of every recording.</summary>
        public const string Header = "# wandrec v1";

        private const int TokensPerBody = 3 + BodyFrame.JointCount;

        /// <summary>One frame as a single line (without the line break).</summary>
        public static string FormatFrame(SensorFrame frame)
        {
            if (frame == null) throw new ArgumentNullException(nameof(frame));

            int bodyCount = 0;
            foreach (var body in frame.Bodies)
                if (body != null) bodyCount++;

            var sb = new StringBuilder(32 + bodyCount * 700);
            sb.Append(Fixed(frame.Time, "F6")).Append(' ')
              .Append(frame.SensorAvailable ? '1' : '0').Append(' ')
              .Append(bodyCount.ToString(CultureInfo.InvariantCulture));

            foreach (var body in frame.Bodies)
            {
                if (body == null) continue;
                sb.Append(" | ")
                  .Append(body.TrackingId.ToString(CultureInfo.InvariantCulture)).Append(' ')
                  .Append(((int)body.LeftHand).ToString(CultureInfo.InvariantCulture)).Append(' ')
                  .Append(((int)body.RightHand).ToString(CultureInfo.InvariantCulture));
                foreach (var joint in body.Joints)
                {
                    sb.Append(' ')
                      .Append(Fixed(joint.Position.X, "F4")).Append(',')
                      .Append(Fixed(joint.Position.Y, "F4")).Append(',')
                      .Append(Fixed(joint.Position.Z, "F4")).Append(',')
                      .Append(((int)joint.State).ToString(CultureInfo.InvariantCulture));
                }
            }
            return sb.ToString();
        }

        /// <summary>Parses one frame line. On failure returns false with a short reason in <paramref name="error"/>.</summary>
        public static bool TryParseFrame(string line, out SensorFrame frame, out string error)
        {
            frame = null;
            if (line == null)
            {
                error = "line is null";
                return false;
            }

            string[] sections = line.Split('|');
            string[] head = SplitWords(sections[0]);
            if (head.Length != 3)
            {
                error = "expected '<time> <available> <bodyCount>' at the start";
                return false;
            }

            if (!TryParseDouble(head[0], out double time))
            {
                error = "bad time '" + head[0] + "'";
                return false;
            }
            if (head[1] != "0" && head[1] != "1")
            {
                error = "available must be 0 or 1";
                return false;
            }
            if (!int.TryParse(head[2], NumberStyles.None, CultureInfo.InvariantCulture, out int bodyCount)
                || bodyCount != sections.Length - 1)
            {
                error = "body count '" + head[2] + "' does not match the " + (sections.Length - 1) + " body sections";
                return false;
            }

            var result = new SensorFrame { Time = time, SensorAvailable = head[1] == "1" };
            for (int b = 1; b < sections.Length; b++)
            {
                if (!TryParseBody(sections[b], out BodyFrame body, out error))
                {
                    error = "body " + b + ": " + error;
                    return false;
                }
                result.Bodies.Add(body);
            }

            frame = result;
            error = null;
            return true;
        }

        private static bool TryParseBody(string section, out BodyFrame body, out string error)
        {
            body = null;
            string[] tokens = SplitWords(section);
            if (tokens.Length != TokensPerBody)
            {
                error = "expected " + TokensPerBody + " fields, found " + tokens.Length;
                return false;
            }

            if (!ulong.TryParse(tokens[0], NumberStyles.None, CultureInfo.InvariantCulture, out ulong trackingId))
            {
                error = "bad tracking id '" + tokens[0] + "'";
                return false;
            }
            if (!TryParseEnum(tokens[1], 4, out int leftHand) || !TryParseEnum(tokens[2], 4, out int rightHand))
            {
                error = "hand states must be 0..4";
                return false;
            }

            var result = new BodyFrame
            {
                TrackingId = trackingId,
                LeftHand = (HandPose)leftHand,
                RightHand = (HandPose)rightHand,
            };

            for (int j = 0; j < BodyFrame.JointCount; j++)
            {
                string[] parts = tokens[3 + j].Split(',');
                if (parts.Length != 4
                    || !TryParseFloat(parts[0], out float x)
                    || !TryParseFloat(parts[1], out float y)
                    || !TryParseFloat(parts[2], out float z)
                    || !TryParseEnum(parts[3], 2, out int state))
                {
                    error = "bad joint " + (JointId)j + " '" + tokens[3 + j] + "'";
                    return false;
                }
                result.Joints[j] = new JointSample(new Vec3(x, y, z), (TrackingLevel)state);
            }

            body = result;
            error = null;
            return true;
        }

        private static string[] SplitWords(string text) =>
            text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

        /// <summary>Fixed-point invariant text; NaN/Infinity are written as 0 and "-0.0000" as "0.0000".</summary>
        private static string Fixed(double value, string format)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                value = 0;
            string text = value.ToString(format, CultureInfo.InvariantCulture);
            return text.StartsWith("-", StringComparison.Ordinal) && text.Trim('-', '0', '.').Length == 0
                ? text.Substring(1)
                : text;
        }

        private static bool TryParseDouble(string text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && !double.IsNaN(value) && !double.IsInfinity(value);

        private static bool TryParseFloat(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && !float.IsNaN(value) && !float.IsInfinity(value);

        private static bool TryParseEnum(string text, int max, out int value) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value <= max;
    }
}
