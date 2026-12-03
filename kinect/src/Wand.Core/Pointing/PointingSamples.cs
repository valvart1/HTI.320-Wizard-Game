using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Wand.Core.Pointing
{
    /// <summary>One frame of a calibration dot's hold window: who, which round and dot, the dot's place, and the frame.</summary>
    public struct PointingSample
    {
        /// <summary>The person's id (pNN).</summary>
        public string Person;

        /// <summary>The round (1, 2, ...) of that person.</summary>
        public int Round;

        /// <summary>The distance the round asked for (m; 0 when unknown).</summary>
        public float DistanceHint;

        /// <summary>The dot's index in the round's layout (<see cref="PointingDots.Standard"/>).</summary>
        public int Dot;

        /// <summary>The dot's viewport position.</summary>
        public float U, V;

        /// <summary>The frame (Input.Time is the t column).</summary>
        public AimInput Input;
    }

    /// <summary>The calibration's dot layout.</summary>
    public static class PointingDots
    {
        /// <summary>
        /// The 13 dots of a round, in the order shown: the centre first, then the 3 x 3 grid at 0.1 / 0.5 / 0.9 and the
        /// 4 dots at 0.3 / 0.7. (u, v) pairs.
        /// </summary>
        public static readonly float[][] Standard =
        {
            new[] { 0.5f, 0.5f },
            new[] { 0.1f, 0.9f }, new[] { 0.5f, 0.9f }, new[] { 0.9f, 0.9f },
            new[] { 0.9f, 0.5f }, new[] { 0.9f, 0.1f }, new[] { 0.5f, 0.1f },
            new[] { 0.1f, 0.1f }, new[] { 0.1f, 0.5f },
            new[] { 0.3f, 0.7f }, new[] { 0.7f, 0.7f }, new[] { 0.7f, 0.3f }, new[] { 0.3f, 0.3f },
        };
    }

    /// <summary>
    /// The samples file: UTF-8, tab-separated, one header line, one row per frame, InvariantCulture numbers, vectors as 3
    /// columns, bools 0/1, '#' lines are comments (metadata like <c># screen_inches=65</c>). Columns (by name, any order
    /// when read): person round distance_hint dot u v t hand_tracked elbow_tracked head_tracked hand_* wrist_* elbow_*
    /// handtip_* head_* neck_* spine_shoulder_* shoulder_left_* shoulder_right_* spine_base_* tape_found tape_ray_*
    /// tape_point_* wand_length.
    /// </summary>
    public static class PointingSamplesTsv
    {
        private static readonly string[] Vectors =
            { "hand", "wrist", "elbow", "handtip", "head", "neck", "spine_shoulder", "shoulder_left", "shoulder_right", "spine_base" };

        /// <summary>The header line's columns.</summary>
        public static readonly string[] Columns = BuildColumns();

        private static string[] BuildColumns()
        {
            var c = new List<string> { "person", "round", "distance_hint", "dot", "u", "v", "t", "hand_tracked", "elbow_tracked", "head_tracked" };
            foreach (string v in Vectors) { c.Add(v + "_x"); c.Add(v + "_y"); c.Add(v + "_z"); }
            c.Add("tape_found");
            c.Add("tape_ray_x"); c.Add("tape_ray_y"); c.Add("tape_ray_z");
            c.Add("tape_point_x"); c.Add("tape_point_y"); c.Add("tape_point_z");
            c.Add("wand_length");
            return c.ToArray();
        }

        /// <summary>The header line (tab-separated).</summary>
        public static string Header => string.Join("\t", Columns);

        /// <summary>Writes a new file: the metadata comments (key=value, may be null), the header and the rows.</summary>
        public static void Write(string path, IEnumerable<PointingSample> samples, IEnumerable<KeyValuePair<string, string>> metadata = null)
        {
            using (var w = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                if (metadata != null)
                    foreach (var kv in metadata)
                        w.WriteLine("# " + Clean(kv.Key).Replace('=', '_') + "=" + Clean(kv.Value));
                w.WriteLine(Header);
                foreach (PointingSample s in samples)
                    w.WriteLine(FormatRow(s));
            }
        }

        /// <summary>Appends rows to a file, writing the header first when the file does not exist yet (or is empty).</summary>
        public static void Append(string path, IEnumerable<PointingSample> samples, IEnumerable<KeyValuePair<string, string>> metadata = null)
        {
            bool fresh = !File.Exists(path) || new FileInfo(path).Length == 0;
            if (fresh)
            {
                Write(path, samples, metadata);
                return;
            }
            using (var w = new StreamWriter(path, true, new UTF8Encoding(false)))
                foreach (PointingSample s in samples)
                    w.WriteLine(FormatRow(s));
        }

        /// <summary>One row (no newline).</summary>
        public static string FormatRow(in PointingSample s)
        {
            var sb = new StringBuilder(512);
            AimInput a = s.Input;
            sb.Append(Clean(s.Person)).Append('\t');
            sb.Append(s.Round.ToString(CultureInfo.InvariantCulture)).Append('\t');
            sb.Append(F(s.DistanceHint, 2)).Append('\t');
            sb.Append(s.Dot.ToString(CultureInfo.InvariantCulture)).Append('\t');
            sb.Append(F(s.U, 4)).Append('\t').Append(F(s.V, 4)).Append('\t');
            sb.Append(a.Time.ToString("F4", CultureInfo.InvariantCulture)).Append('\t');
            sb.Append(a.HandTracked ? '1' : '0').Append('\t').Append(a.ElbowTracked ? '1' : '0').Append('\t').Append(a.HeadTracked ? '1' : '0');
            AppendVec(sb, a.Hand, 4); AppendVec(sb, a.Wrist, 4); AppendVec(sb, a.Elbow, 4); AppendVec(sb, a.HandTip, 4);
            AppendVec(sb, a.Head, 4); AppendVec(sb, a.Neck, 4); AppendVec(sb, a.SpineShoulder, 4);
            AppendVec(sb, a.ShoulderLeft, 4); AppendVec(sb, a.ShoulderRight, 4); AppendVec(sb, a.SpineBase, 4);
            sb.Append('\t').Append(a.TapeFound ? '1' : '0');
            AppendVec(sb, a.TapeRay, 6);
            AppendVec(sb, a.TapePoint, 4);
            sb.Append('\t').Append(F(a.WandLength, 4));
            return sb.ToString();
        }

        /// <summary>Reads a samples file. Throws FileNotFoundException, or FormatException naming the line and column.</summary>
        public static List<PointingSample> Read(string path) => Read(path, out _);

        /// <summary>Reads a samples file and its '# key=value' metadata comments.</summary>
        public static List<PointingSample> Read(string path, out Dictionary<string, string> metadata)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("The samples file " + path + " does not exist.", path);
            using (var reader = new StreamReader(path, Encoding.UTF8))
                return Read(reader, path, out metadata);
        }

        /// <summary>Reads samples text (<paramref name="name"/> is used in error messages).</summary>
        public static List<PointingSample> Read(TextReader reader, string name, out Dictionary<string, string> metadata)
        {
            metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var samples = new List<PointingSample>();
            int[] index = null;
            string line;
            int lineNumber = 0;
            while ((line = reader.ReadLine()) != null)
            {
                lineNumber++;
                if (line.Length == 0 || line.Trim().Length == 0)
                    continue;
                if (line[0] == '#')
                {
                    string m = line.Substring(1).Trim();
                    int eq = m.IndexOf('=');
                    if (eq > 0)
                        metadata[m.Substring(0, eq).Trim()] = m.Substring(eq + 1).Trim();
                    continue;
                }
                string[] cells = line.Split('\t');
                if (index == null)
                {
                    index = MapHeader(cells, name, lineNumber);
                    continue;
                }
                samples.Add(ParseRow(cells, index, name, lineNumber));
            }
            if (index == null)
                throw new FormatException(name + ": no header line (it must start with \"person\\tround\").");
            return samples;
        }

        private static int[] MapHeader(string[] cells, string name, int lineNumber)
        {
            var positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < cells.Length; i++)
                positions[cells[i].Trim()] = i;
            var index = new int[Columns.Length];
            var missing = new List<string>();
            for (int c = 0; c < Columns.Length; c++)
            {
                if (positions.TryGetValue(Columns[c], out int p)) index[c] = p;
                else { index[c] = -1; missing.Add(Columns[c]); }
            }
            // The essentials; the other columns default to 0 (an older or smaller writer).
            foreach (string must in new[] { "person", "round", "dot", "u", "v", "t", "hand_x", "hand_y", "hand_z" })
                if (missing.Contains(must))
                    throw new FormatException(name + ": line " + lineNumber + ": the header has no \"" + must + "\" column (is this a samples file?).");
            return index;
        }

        private static PointingSample ParseRow(string[] cells, int[] index, string name, int lineNumber)
        {
            int k = 0;
            string Cell(int column)
            {
                int i = index[column];
                return i >= 0 && i < cells.Length ? cells[i].Trim() : null;
            }
            float Num(int column)
            {
                string s = Cell(column);
                if (string.IsNullOrEmpty(s)) return 0f;
                if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float f))
                    throw new FormatException(name + ": line " + lineNumber + ", column " + Columns[column] + ": \"" + s + "\" is not a number.");
                return f;
            }
            bool Bool(int column)
            {
                string s = Cell(column);
                return s == "1" || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);
            }
            Vec3 Vec(int column) => new Vec3(Num(column), Num(column + 1), Num(column + 2));

            var sample = new PointingSample();
            sample.Person = Cell(k++) ?? "";
            sample.Round = (int)Math.Round(Num(k++));
            sample.DistanceHint = Num(k++);
            sample.Dot = (int)Math.Round(Num(k++));
            sample.U = Num(k++);
            sample.V = Num(k++);
            var a = new AimInput();
            string t = Cell(k++);
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out a.Time))
                throw new FormatException(name + ": line " + lineNumber + ", column t: \"" + t + "\" is not a number.");
            a.HandTracked = Bool(k++);
            a.ElbowTracked = Bool(k++);
            a.HeadTracked = Bool(k++);
            a.Hand = Vec(k); k += 3;
            a.Wrist = Vec(k); k += 3;
            a.Elbow = Vec(k); k += 3;
            a.HandTip = Vec(k); k += 3;
            a.Head = Vec(k); k += 3;
            a.Neck = Vec(k); k += 3;
            a.SpineShoulder = Vec(k); k += 3;
            a.ShoulderLeft = Vec(k); k += 3;
            a.ShoulderRight = Vec(k); k += 3;
            a.SpineBase = Vec(k); k += 3;
            a.TapeFound = Bool(k++);
            a.TapeRay = Vec(k); k += 3;
            a.TapePoint = Vec(k); k += 3;
            a.WandLength = Num(k++);
            if (a.TapeFound && !AimInput.Has(a.TapeRay))
                a.TapeRay = a.TapePoint.Normalized;
            if (a.TapeFound && !AimInput.Has(a.TapeRay))
                a.TapeFound = false;
            sample.Input = a;
            return sample;
        }

        private static void AppendVec(StringBuilder sb, Vec3 v, int decimals)
        {
            sb.Append('\t').Append(F(v.X, decimals)).Append('\t').Append(F(v.Y, decimals)).Append('\t').Append(F(v.Z, decimals));
        }

        private static string F(float value, int decimals) =>
            float.IsNaN(value) || float.IsInfinity(value) ? "0" : value.ToString(decimals == 4 ? "F4" : decimals == 6 ? "F6" : "F" + decimals, CultureInfo.InvariantCulture);

        private static string Clean(string s) => string.IsNullOrEmpty(s) ? "p00" : s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
    }
}
