using System;
using System.Globalization;
using System.Text;
using Wand.Core.IrTip;

namespace Wand.Core
{
    /// <summary>
    /// The text format of one recorded SensorFrame line (see kinect/RECORDING.md):
    /// <code>
    /// &lt;time&gt; &lt;available 0|1&gt; &lt;bodyCount&gt;[ | &lt;trackingId&gt; &lt;leftHand&gt; &lt;rightHand&gt; &lt;joint0&gt; ... &lt;joint24&gt;]...
    /// joint = &lt;x&gt;,&lt;y&gt;,&lt;z&gt;,&lt;state&gt;
    /// </code>
    /// Invariant culture everywhere; time has 6 decimals, joint coordinates 4 (0.1 mm).
    /// <para>
    /// Optional infrared tip record (run --ir-tip --record): a line right after its frame line,
    /// <code>
    /// #ir &lt;version&gt; &lt;found 0|1&gt; &lt;pixelX&gt; &lt;pixelY&gt; &lt;size&gt; &lt;peak&gt; &lt;tipX&gt;,&lt;tipY&gt;,&lt;tipZ&gt; &lt;impliedLength&gt; &lt;wandLength&gt; &lt;spotLength&gt;
    /// </code>
    /// (an <see cref="IrTipObservation"/>; pixels with 2 decimals, meters with 4). It starts with '#', so readers
    /// that do not know it skip it as a comment, and a recording without tips is exactly what it was before.
    /// Version 1 has the fields up to wandLength; version 2 (written now) appends spotLength. A later version may only
    /// append fields, and this reader reads the ones it knows and ignores the rest (so a version 1 reader reads a
    /// version 2 record without its spotLength, and this reader reads a version 1 record with spotLength 0).
    /// </para>
    /// </summary>
    public static class RecordingFormat
    {
        /// <summary>Required first line of every recording.</summary>
        public const string Header = "# wandrec v1";

        /// <summary>First word of a tip record line.</summary>
        public const string IrTipTag = "#ir";

        /// <summary>The tip record version this code writes (2: version 1 + spotLength).</summary>
        public const int IrTipVersion = 2;

        private const int TokensPerBody = 3 + BodyFrame.JointCount;
        private const int IrTipTokensV1 = 10; // tag, version and the 8 fields of version 1
        private const int IrTipTokensV2 = 11; // + spotLength

        /// <summary>One tip record as a single line (without the line break).</summary>
        public static string FormatIrTip(IrTipObservation tip)
        {
            var sb = new StringBuilder(96);
            sb.Append(IrTipTag).Append(' ')
              .Append(IrTipVersion.ToString(CultureInfo.InvariantCulture)).Append(' ')
              .Append(tip.Found ? '1' : '0').Append(' ')
              .Append(Fixed(tip.PixelX, "F2")).Append(' ')
              .Append(Fixed(tip.PixelY, "F2")).Append(' ')
              .Append(Math.Max(0, tip.Size).ToString(CultureInfo.InvariantCulture)).Append(' ')
              .Append(tip.Peak.ToString(CultureInfo.InvariantCulture)).Append(' ')
              .Append(Fixed(tip.TipCamera.X, "F4")).Append(',')
              .Append(Fixed(tip.TipCamera.Y, "F4")).Append(',')
              .Append(Fixed(tip.TipCamera.Z, "F4")).Append(' ')
              .Append(Fixed(tip.ImpliedLength, "F4")).Append(' ')
              .Append(Fixed(tip.WandLength, "F4")).Append(' ')
              .Append(Fixed(tip.SpotLength, "F4"));
            return sb.ToString();
        }

        /// <summary>True when <paramref name="line"/> is a tip record ("#ir" followed by a space or tab).</summary>
        public static bool IsIrTipLine(string line)
        {
            if (line == null)
                return false;
            int start = 0;
            while (start < line.Length && (line[start] == ' ' || line[start] == '\t'))
                start++;
            return line.Length > start + IrTipTag.Length
                   && string.CompareOrdinal(line, start, IrTipTag, 0, IrTipTag.Length) == 0
                   && (line[start + IrTipTag.Length] == ' ' || line[start + IrTipTag.Length] == '\t');
        }

        /// <summary>Parses one tip record line. On failure returns false with a short reason in <paramref name="error"/>.</summary>
        public static bool TryParseIrTip(string line, out IrTipObservation tip, out string error)
        {
            tip = default(IrTipObservation);
            if (!IsIrTipLine(line))
            {
                error = "not a tip record (expected '" + IrTipTag + " <version> ...')";
                return false;
            }

            string[] t = SplitWords(line);
            if (t.Length < 2 || !int.TryParse(t[1], NumberStyles.None, CultureInfo.InvariantCulture, out int version) || version < 1)
            {
                error = "tip record: bad version '" + (t.Length > 1 ? t[1] : "") + "'";
                return false;
            }
            int needed = version >= 2 ? IrTipTokensV2 : IrTipTokensV1;
            if (t.Length < needed)
            {
                error = "tip record: expected " + (needed - 1) + " fields after '" + IrTipTag + " " + version + "', found " + (t.Length - 1);
                return false;
            }

            string[] position = t[7].Split(',');
            if ((t[2] != "0" && t[2] != "1")
                || !TryParseFloat(t[3], out float pixelX)
                || !TryParseFloat(t[4], out float pixelY)
                || !int.TryParse(t[5], NumberStyles.None, CultureInfo.InvariantCulture, out int size)
                || !ushort.TryParse(t[6], NumberStyles.None, CultureInfo.InvariantCulture, out ushort peak)
                || position.Length != 3
                || !TryParseFloat(position[0], out float x)
                || !TryParseFloat(position[1], out float y)
                || !TryParseFloat(position[2], out float z)
                || !TryParseFloat(t[8], out float implied)
                || !TryParseFloat(t[9], out float wandLength))
            {
                error = "tip record: bad field in '" + Shorten(line.Trim()) + "'";
                return false;
            }
            float spotLength = 0f;
            if (version >= 2 && !TryParseFloat(t[10], out spotLength))
            {
                error = "tip record: bad spot length in '" + Shorten(line.Trim()) + "'";
                return false;
            }

            tip = new IrTipObservation
            {
                Found = t[2] == "1",
                PixelX = pixelX,
                PixelY = pixelY,
                Size = size,
                Peak = peak,
                TipCamera = new Vec3(x, y, z),
                ImpliedLength = implied,
                WandLength = wandLength,
                SpotLength = spotLength,
            };
            error = null;
            return true;
        }

        private static string Shorten(string text) => text.Length <= 60 ? text : text.Substring(0, 60) + "...";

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
