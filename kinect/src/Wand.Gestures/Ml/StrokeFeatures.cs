using System;
using System.Collections.Generic;
using System.Linq;

namespace Wand.Gestures.Ml
{
    /// <summary>
    /// The numbers the trained stroke classifier looks at (<see cref="Names"/>), computed from one movement.
    /// <para>
    /// THIS CLASS AND kinect/ml/model/features.py MUST COMPUTE THE SAME NUMBERS: the model is trained in
    /// Python on the Python features and used here on these. Change both together, retrain, and run
    /// MlStrokeClassifierTests (it compares both on every stroke of the dataset). Everything is computed in
    /// double precision, like numpy, so the two agree to about 1e-12.
    /// </para>
    /// <para>
    /// The features: where the stroke starts and ends and how far it went (meters, game space, NOT
    /// normalised: a raise and a swipe up both go up, but the raise ends at chest height); the bounding box,
    /// the highest and lowest point, path length and how closed the path is; how often it turns back in x,
    /// y and z and how much it winds around; how much of it goes up, down, toward the screen, back and
    /// sideways (a return stroke is a spell played backwards); how far it went toward the screen in front of
    /// the chest and up above the shoulders; duration and speed; and the shape itself, resampled to
    /// <see cref="ShapePoints"/> points, centred and scaled to size 1 (like the template recognizer's paths).
    /// </para>
    /// </summary>
    public static class StrokeFeatures
    {
        // The same constants as features.py.
        public const int ShapePoints = 16;      // the shape is described by this many evenly spaced points
        private const int TurnPoints = 32;      // winding and turning are measured on this many points
        private const double ReversalStep = 0.04; // a turn back counts once the tip moved back this far (meters)
        private const double ChestY = -0.45;    // the wand in front of the chest is at least this high
        private const double ShoulderY = 0.0;   // the shoulders (game space origin)
        private const int SpeedSpan = 3;        // peak speed: over this many samples (0.1 s at 30 Hz)
        private const int SmoothingPasses = 2;  // PathMath.SmoothingPasses
        private const double EndTrimRadius = 0.015; // PathMath.EndTrimRadius

        private static readonly string[] DescriptorNames =
        {
            "start_x", "start_y", "start_z",
            "end_x", "end_y", "end_z",
            "move_x", "move_y", "move_z",
            "size_x", "size_y", "size_z",
            "min_y", "max_y", "max_z",
            "length", "closedness",
            "reversals_x", "reversals_y", "reversals_z",
            "winding_xy", "turning",
            "up", "down", "forward", "back", "sideways",
            "forward_at_chest", "up_above_shoulders",
            "duration", "mean_speed", "peak_speed",
        };

        /// <summary>The feature names, in the order of <see cref="Compute"/>'s result (as in the model file).</summary>
        public static readonly IReadOnlyList<string> Names = DescriptorNames
            .Concat(Enumerable.Range(0, ShapePoints).SelectMany(i => new[] { "shape" + i + "_x", "shape" + i + "_y", "shape" + i + "_z" }))
            .ToArray();

        /// <summary>
        /// The features of one movement (tip positions in game space and their times, e.g. a
        /// <see cref="GestureSegment"/>), or null if the wand did not really move (less than 1 mm).
        /// </summary>
        public static double[] Compute(IReadOnlyList<Vec3> points, IReadOnlyList<double> times)
        {
            if (points == null || times == null || points.Count < 2 || points.Count != times.Count)
                return null;
            var raw = new P[points.Count];
            for (int i = 0; i < raw.Length; i++)
                raw[i] = new P(points[i].X, points[i].Y, points[i].Z);

            P[] p = TrimEnds(Smooth(raw, SmoothingPasses), EndTrimRadius); // PathMath.Prepare
            P lo = p[0], hi = p[0];
            foreach (P q in p)
            {
                lo = new P(Math.Min(lo.X, q.X), Math.Min(lo.Y, q.Y), Math.Min(lo.Z, q.Z));
                hi = new P(Math.Max(hi.X, q.X), Math.Max(hi.Y, q.Y), Math.Max(hi.Z, q.Z));
            }
            P size = hi - lo;
            if (Math.Max(size.X, Math.Max(size.Y, size.Z)) < 1e-3)
                return null; // the classifier's "degenerate path" rule

            double length = PathLength(p);
            P start = p[0], end = p[p.Length - 1], move = end - start;
            double per = Math.Max(length, 1e-6);
            double up = 0, down = 0, forward = 0, back = 0, sideways = 0;
            for (int i = 1; i < p.Length; i++)
            {
                P step = p[i] - p[i - 1];
                up += Math.Max(step.Y, 0);
                down += Math.Max(-step.Y, 0);
                forward += Math.Max(step.Z, 0);
                back += Math.Max(-step.Z, 0);
                sideways += Math.Abs(step.X);
            }
            WindingAndTurning(Resample(p, TurnPoints), out double winding, out double turning);
            double duration = times[times.Count - 1] - times[0];

            var f = new List<double>(Names.Count)
            {
                start.X, start.Y, start.Z,
                end.X, end.Y, end.Z,
                move.X, move.Y, move.Z,
                size.X, size.Y, size.Z,
                lo.Y, hi.Y, hi.Z,
                length, move.Length / per,
                Reversals(p, q => q.X), Reversals(p, q => q.Y), Reversals(p, q => q.Z),
                winding, turning,
                up / per, down / per, forward / per, back / per, sideways / per,
                TravelInZone(p, q => q.Z, ChestY), TravelInZone(p, q => q.Y, ShoulderY),
                duration, length / Math.Max(duration, 1e-3), PeakSpeed(raw, times),
            };
            foreach (P q in NormalizedShape(p, ShapePoints))
            {
                f.Add(q.X);
                f.Add(q.Y);
                f.Add(q.Z);
            }
            return f.ToArray();
        }

        // ------------------------------------------------------------------ path helpers (as PathMath, in double)

        /// <summary>A point in double precision.</summary>
        private readonly struct P
        {
            public readonly double X, Y, Z;
            public P(double x, double y, double z) { X = x; Y = y; Z = z; }
            public static P operator +(P a, P b) => new P(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
            public static P operator -(P a, P b) => new P(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static P operator *(P a, double s) => new P(a.X * s, a.Y * s, a.Z * s);
            public static P operator /(P a, double s) => new P(a.X / s, a.Y / s, a.Z / s);
            public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        }

        private static double Distance(P a, P b) => (b - a).Length;

        /// <summary>[1 2 1]/4 moving average; the ends use a mirrored neighbour (PathMath.Smooth).</summary>
        private static P[] Smooth(P[] path, int passes)
        {
            P[] current = (P[])path.Clone();
            if (current.Length < 3)
                return current;
            for (int pass = 0; pass < passes; pass++)
            {
                var next = new P[current.Length];
                int last = current.Length - 1;
                next[0] = (current[0] * 3 + current[1]) / 4;
                next[last] = (current[last] * 3 + current[last - 1]) / 4;
                for (int i = 1; i < last; i++)
                    next[i] = (current[i - 1] + current[i] * 2 + current[i + 1]) / 4;
                current = next;
            }
            return current;
        }

        /// <summary>Drops the points within the radius of the first point (keeping it), and of the last one (PathMath.TrimEnds).</summary>
        private static P[] TrimEnds(P[] path, double radius)
        {
            int n = path.Length;
            if (n < 3)
                return (P[])path.Clone();
            int first = 1;
            while (first < n - 1 && Distance(path[first], path[0]) < radius)
                first++;
            int last = n - 2;
            while (last > first && Distance(path[last], path[n - 1]) < radius)
                last--;
            var result = new List<P> { path[0] };
            for (int i = first; i <= last; i++)
                result.Add(path[i]);
            result.Add(path[n - 1]);
            return result.ToArray();
        }

        private static double PathLength(P[] path)
        {
            double length = 0;
            for (int i = 1; i < path.Length; i++)
                length += Distance(path[i - 1], path[i]);
            return length;
        }

        /// <summary>Points evenly spaced along the path by arc length; first and last kept (PathMath.Resample).</summary>
        private static P[] Resample(P[] path, int count)
        {
            var result = new P[count];
            double total = PathLength(path);
            if (path.Length == 1 || total < 1e-9)
            {
                for (int i = 0; i < count; i++)
                    result[i] = path[0];
                return result;
            }
            double step = total / (count - 1);
            result[0] = path[0];
            int n = 1;
            double walked = 0;
            for (int i = 1; i < path.Length && n < count - 1; i++)
            {
                P a = path[i - 1], b = path[i];
                double segment = Distance(a, b);
                while (n < count - 1 && walked + segment >= n * step)
                {
                    double t = segment > 1e-12 ? (n * step - walked) / segment : 0;
                    result[n++] = a + (b - a) * t;
                }
                walked += segment;
            }
            while (n < count)
                result[n++] = path[path.Length - 1];
            return result;
        }

        /// <summary>How often a coordinate turns back by at least ReversalStep (a zigzag: several times in x).</summary>
        private static double Reversals(P[] path, Func<P, double> coordinate)
        {
            int count = 0, direction = 0;
            double anchor = coordinate(path[0]);
            for (int i = 1; i < path.Length; i++)
            {
                double v = coordinate(path[i]);
                if (direction >= 0 && v < anchor - ReversalStep)
                {
                    if (direction > 0)
                        count++;
                    direction = -1;
                    anchor = v;
                }
                else if (direction <= 0 && v > anchor + ReversalStep)
                {
                    if (direction < 0)
                        count++;
                    direction = 1;
                    anchor = v;
                }
                else if ((direction > 0 && v > anchor) || (direction < 0 && v < anchor))
                {
                    anchor = v;
                }
            }
            return count;
        }

        /// <summary>Meters moved forward along a coordinate by the steps that lie above <paramref name="minY"/> (both ends).</summary>
        private static double TravelInZone(P[] path, Func<P, double> coordinate, double minY)
        {
            double total = 0;
            for (int i = 1; i < path.Length; i++)
            {
                if (path[i - 1].Y > minY && path[i].Y > minY)
                    total += Math.Max(0, coordinate(path[i]) - coordinate(path[i - 1]));
            }
            return total;
        }

        private static double WrapAngle(double a)
        {
            while (a > Math.PI) a -= 2 * Math.PI;
            while (a < -Math.PI) a += 2 * Math.PI;
            return a;
        }

        /// <summary>
        /// Winding: signed turns around in the front (x-y) plane (a circle: about +-1, a zigzag: about 0).
        /// Turning: total change of the 3D travel direction, in half turns (a straight line: 0).
        /// </summary>
        private static void WindingAndTurning(P[] path, out double winding, out double turning)
        {
            winding = 0;
            double previous = double.NaN;
            var units = new List<P>();
            for (int i = 1; i < path.Length; i++)
            {
                P step = path[i] - path[i - 1];
                if (step.X * step.X + step.Y * step.Y >= 1e-12)
                {
                    double angle = Math.Atan2(step.Y, step.X);
                    if (!double.IsNaN(previous))
                        winding += WrapAngle(angle - previous);
                    previous = angle;
                }
                double length = step.Length;
                if (length > 1e-9)
                    units.Add(step / length);
            }
            turning = 0;
            for (int i = 1; i < units.Count; i++)
            {
                // The angle between two directions; atan2 stays accurate for small angles (acos does not).
                P u = units[i - 1], v = units[i];
                var cross = new P(u.Y * v.Z - u.Z * v.Y, u.Z * v.X - u.X * v.Z, u.X * v.Y - u.Y * v.X);
                turning += Math.Atan2(cross.Length, u.X * v.X + u.Y * v.Y + u.Z * v.Z);
            }
            winding /= 2 * Math.PI;
            turning /= Math.PI;
        }

        /// <summary>Fastest movement over SpeedSpan samples of the smoothed (not trimmed) path, m/s.</summary>
        private static double PeakSpeed(P[] raw, IReadOnlyList<double> times)
        {
            P[] s = Smooth(raw, SmoothingPasses);
            double best = 0;
            for (int i = 0; i + SpeedSpan < s.Length; i++)
            {
                double dt = times[i + SpeedSpan] - times[i];
                if (dt > 1e-6)
                    best = Math.Max(best, Distance(s[i], s[i + SpeedSpan]) / dt);
            }
            return best;
        }

        /// <summary>Resampled, centred on its centroid and scaled so the largest bounding-box side is 1 (PathMath.Normalize).</summary>
        private static P[] NormalizedShape(P[] path, int count)
        {
            P[] r = Resample(path, count);
            double cx = 0, cy = 0, cz = 0;
            foreach (P q in r) { cx += q.X; cy += q.Y; cz += q.Z; }
            var centre = new P(cx / count, cy / count, cz / count);
            for (int i = 0; i < count; i++)
                r[i] = r[i] - centre;
            double minX = r.Min(q => q.X), minY = r.Min(q => q.Y), minZ = r.Min(q => q.Z);
            double size = Math.Max(r.Max(q => q.X) - minX, Math.Max(r.Max(q => q.Y) - minY, r.Max(q => q.Z) - minZ));
            if (size > 1e-6)
            {
                for (int i = 0; i < count; i++)
                    r[i] = r[i] / size;
            }
            return r;
        }
    }
}
