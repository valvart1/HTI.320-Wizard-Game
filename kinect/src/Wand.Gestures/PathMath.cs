using System;
using System.Collections.Generic;

namespace Wand.Gestures
{
    /// <summary>Geometry helpers for gesture paths (ordered lists of 3D points in meters).</summary>
    internal static class PathMath
    {
        /// <summary>Paths are smoothed with this many passes of a [1 2 1] filter before matching (removes sensor jitter).</summary>
        public const int SmoothingPasses = 2;

        /// <summary>
        /// Points closer than this to a path's first (or last) point are dropped, keeping the end point
        /// itself. A held-still wand still jitters, and that jitter would otherwise add fake path length
        /// at the ends and bunch up the resampled points there.
        /// </summary>
        public const float EndTrimRadius = 0.015f;

        public static float PathLength(IReadOnlyList<Vec3> path)
        {
            double length = 0;
            for (int i = 1; i < path.Count; i++)
                length += Vec3.Distance(path[i - 1], path[i]);
            return (float)length;
        }

        public static Vec3 Centroid(IReadOnlyList<Vec3> path)
        {
            if (path.Count == 0)
                return Vec3.Zero;
            double x = 0, y = 0, z = 0;
            foreach (Vec3 p in path) { x += p.X; y += p.Y; z += p.Z; }
            int n = path.Count;
            return new Vec3((float)(x / n), (float)(y / n), (float)(z / n));
        }

        /// <summary>Size of the axis-aligned bounding box.</summary>
        public static Vec3 Extent(IReadOnlyList<Vec3> path)
        {
            if (path.Count == 0)
                return Vec3.Zero;
            float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
            foreach (Vec3 p in path)
            {
                minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
                minZ = Math.Min(minZ, p.Z); maxZ = Math.Max(maxZ, p.Z);
            }
            return new Vec3(maxX - minX, maxY - minY, maxZ - minZ);
        }

        public static float LargestExtent(IReadOnlyList<Vec3> path)
        {
            Vec3 e = Extent(path);
            return Math.Max(e.X, Math.Max(e.Y, e.Z));
        }

        /// <summary>One or more passes of a [1 2 1]/4 moving average. The ends use a mirrored neighbour.</summary>
        public static Vec3[] Smooth(IReadOnlyList<Vec3> path, int passes)
        {
            var current = new Vec3[path.Count];
            for (int i = 0; i < path.Count; i++)
                current[i] = path[i];
            if (path.Count < 3)
                return current;

            var next = new Vec3[path.Count];
            for (int pass = 0; pass < passes; pass++)
            {
                int last = current.Length - 1;
                next[0] = (current[0] * 3f + current[1]) / 4f;
                next[last] = (current[last] * 3f + current[last - 1]) / 4f;
                for (int i = 1; i < last; i++)
                    next[i] = (current[i - 1] + current[i] * 2f + current[i + 1]) / 4f;
                var swap = current; current = next; next = swap;
            }
            return current;
        }

        /// <summary>
        /// Drops the jitter "blob" at both ends of a path: points within <paramref name="radius"/> of the
        /// first point are removed (the first point is kept), and the same for the last point.
        /// </summary>
        public static List<Vec3> TrimEnds(IReadOnlyList<Vec3> path, float radius)
        {
            var result = new List<Vec3>(path.Count);
            if (path.Count < 3)
            {
                result.AddRange(path);
                return result;
            }

            int first = 1;
            while (first < path.Count - 1 && Vec3.Distance(path[first], path[0]) < radius)
                first++;
            int last = path.Count - 2;
            while (last > first && Vec3.Distance(path[last], path[path.Count - 1]) < radius)
                last--;

            result.Add(path[0]);
            for (int i = first; i <= last; i++)
                result.Add(path[i]);
            result.Add(path[path.Count - 1]);
            return result;
        }

        /// <summary>The cleanup applied to every raw path (live segments and new templates) before it is matched.</summary>
        public static List<Vec3> Prepare(IReadOnlyList<Vec3> rawPath) =>
            TrimEnds(Smooth(rawPath, SmoothingPasses), EndTrimRadius);

        /// <summary>
        /// <paramref name="count"/> points spaced evenly along the path (by arc length), so a path drawn
        /// fast or slow gives the same points. First and last point are kept exactly.
        /// </summary>
        public static Vec3[] Resample(IReadOnlyList<Vec3> path, int count)
        {
            var result = new Vec3[count];
            if (path.Count == 0 || count == 0)
                return result;

            double total = PathLength(path);
            if (path.Count == 1 || total < 1e-9 || count == 1)
            {
                for (int i = 0; i < count; i++)
                    result[i] = path[0];
                return result;
            }

            double step = total / (count - 1);
            result[0] = path[0];
            int n = 1;
            double walked = 0; // arc length at path[i - 1]
            for (int i = 1; i < path.Count && n < count - 1; i++)
            {
                Vec3 a = path[i - 1], b = path[i];
                double segment = Vec3.Distance(a, b);
                while (n < count - 1 && walked + segment >= n * step)
                {
                    double t = segment > 1e-12 ? (n * step - walked) / segment : 0;
                    result[n++] = Vec3.Lerp(a, b, (float)t);
                }
                walked += segment;
            }
            while (n < count)
                result[n++] = path[path.Count - 1]; // rounding left a few slots: fill with the end point
            return result;
        }

        /// <summary>
        /// The part of a path between two arc lengths (meters walked from the first point), with the cut
        /// points interpolated. Used to try a path without its lead-in or follow-through.
        /// </summary>
        public static List<Vec3> SubPath(IReadOnlyList<Vec3> path, float from, float to)
        {
            var result = new List<Vec3>();
            double walked = 0; // arc length at path[i - 1]
            for (int i = 1; i < path.Count; i++)
            {
                Vec3 a = path[i - 1], b = path[i];
                double segment = Vec3.Distance(a, b);
                double next = walked + segment;
                if (result.Count == 0 && next >= from)
                    result.Add(Vec3.Lerp(a, b, segment > 1e-12 ? (float)((from - walked) / segment) : 0f));
                if (result.Count > 0)
                {
                    if (next >= to)
                    {
                        result.Add(Vec3.Lerp(a, b, segment > 1e-12 ? (float)((to - walked) / segment) : 1f));
                        return result;
                    }
                    result.Add(b);
                }
                walked = next;
            }
            if (result.Count == 0 && path.Count > 0)
                result.Add(path[path.Count - 1]);
            return result;
        }

        /// <summary>
        /// Template-matching form of a path: resampled to <paramref name="count"/> points, centroid moved
        /// to the origin and scaled so the largest bounding-box side is 1. Orientation is kept on purpose:
        /// the direction of a movement is what tells a thrust from a swipe.
        /// </summary>
        public static Vec3[] Normalize(IReadOnlyList<Vec3> path, int count)
        {
            Vec3[] points = Resample(path, count);
            Vec3 center = Centroid(points);
            for (int i = 0; i < points.Length; i++)
                points[i] = points[i] - center;
            float size = LargestExtent(points);
            if (size > 1e-6f)
            {
                for (int i = 0; i < points.Length; i++)
                    points[i] = points[i] / size;
            }
            return points;
        }

        /// <summary>
        /// Unit direction of travel at each point, measured across +-2 points so jitter matters less.
        /// Comparing directions is what tells a zigzag (sideways strokes) from a straight line along its middle:
        /// their points are close, but their directions are not.
        /// </summary>
        public static Vec3[] Directions(Vec3[] points)
        {
            const int reach = 2;
            var result = new Vec3[points.Length];
            int last = points.Length - 1;
            for (int i = 0; i < points.Length; i++)
                result[i] = (points[Math.Min(last, i + reach)] - points[Math.Max(0, i - reach)]).Normalized;
            return result;
        }

        /// <summary>
        /// Match distance between two normalized paths of equal length: per point pair the position
        /// distance plus <paramref name="directionWeight"/> times the direction difference, averaged.
        /// With <paramref name="band"/> &gt; 0 the pairing may slip up to that many points (dynamic time
        /// warping), so a corner that comes a little earlier or later still lines up. Every slip adds one
        /// more point pair to the sum, so warping is never free.
        /// Strict matching (band 0) stops early once the distance is sure to exceed <paramref name="limit"/>
        /// and then returns a value above it (the classifier only needs the closest few variants). It adds
        /// up every 4th point first, so a variant that is far off is noticed after a few points.
        /// </summary>
        public static float MatchDistance(Vec3[] a, Vec3[] aDirections, Vec3[] b, Vec3[] bDirections, float directionWeight, int band,
            float limit = float.PositiveInfinity)
        {
            int n = a.Length;
            if (band <= 0)
            {
                double sum = 0, stopAt = (double)limit * n;
                for (int first = 0; first < 4; first++)
                {
                    for (int i = first; i < n; i += 4)
                    {
                        sum += PairCost(a[i], aDirections[i], b[i], bDirections[i], directionWeight);
                        if (sum > stopAt)
                            return (float)(sum / n);
                    }
                }
                return (float)(sum / n);
            }

            // total[i, j] = cheapest sum of pair costs for a path from (0, 0) to (i, j). Two rows are enough.
            var previous = new float[n];
            var current = new float[n];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    if (Math.Abs(i - j) > band)
                    {
                        current[j] = float.PositiveInfinity;
                        continue;
                    }
                    float cost = PairCost(a[i], aDirections[i], b[j], bDirections[j], directionWeight);
                    float best;
                    if (i == 0 && j == 0) best = 0f;
                    else
                    {
                        best = float.PositiveInfinity;
                        if (i > 0 && j > 0) best = previous[j - 1];
                        if (i > 0) best = Math.Min(best, previous[j]);
                        if (j > 0) best = Math.Min(best, current[j - 1]);
                    }
                    current[j] = cost + best;
                }
                var swap = previous; previous = current; current = swap;
            }
            return previous[n - 1] / n;
        }

        /// <summary>
        /// Cost of pairing two points: their distance plus the weighted difference of their travel directions.
        /// The same as Vec3.Distance(p, q) + weight * Vec3.Distance(pDirection, qDirection), written out
        /// because it is the innermost loop of the classifier.
        /// </summary>
        private static float PairCost(Vec3 p, Vec3 pDirection, Vec3 q, Vec3 qDirection, float weight)
        {
            float dx = p.X - q.X, dy = p.Y - q.Y, dz = p.Z - q.Z;
            float ex = pDirection.X - qDirection.X, ey = pDirection.Y - qDirection.Y, ez = pDirection.Z - qDirection.Z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz) + weight * (float)Math.Sqrt(ex * ex + ey * ey + ez * ez);
        }

        /// <summary>Average distance between corresponding points (both arrays the same length).</summary>
        public static float MeanDistance(Vec3[] a, Vec3[] b)
        {
            double sum = 0;
            for (int i = 0; i < a.Length; i++)
                sum += Vec3.Distance(a[i], b[i]);
            return (float)(sum / a.Length);
        }

        /// <summary>Left/right mirror (x -> -x).</summary>
        public static Vec3[] MirrorX(IReadOnlyList<Vec3> path)
        {
            var result = new Vec3[path.Count];
            for (int i = 0; i < path.Count; i++)
                result[i] = new Vec3(-path[i].X, path[i].Y, path[i].Z);
            return result;
        }

        /// <summary>Rotation about the z axis (the axis pointing at the screen) through the origin.</summary>
        public static Vec3[] RotateZ(IReadOnlyList<Vec3> path, double degrees)
        {
            double a = degrees * Math.PI / 180.0;
            float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            var result = new Vec3[path.Count];
            for (int i = 0; i < path.Count; i++)
            {
                Vec3 p = path[i];
                result[i] = new Vec3(c * p.X - s * p.Y, s * p.X + c * p.Y, p.Z);
            }
            return result;
        }

        /// <summary>Rotates every point about the x axis, then the y axis, then the z axis (degrees, through the origin).</summary>
        public static Vec3[] Rotate(IReadOnlyList<Vec3> path, double xDegrees, double yDegrees, double zDegrees)
        {
            var result = new Vec3[path.Count];
            for (int i = 0; i < path.Count; i++)
            {
                Vec3 p = path[i];
                if (xDegrees != 0) p = Rotate(p, new Vec3(1f, 0f, 0f), xDegrees);
                if (yDegrees != 0) p = Rotate(p, Vec3.Up, yDegrees);
                if (zDegrees != 0) p = Rotate(p, Vec3.Forward, zDegrees);
                result[i] = p;
            }
            return result;
        }

        /// <summary>Rotates v about a unit axis by an angle (Rodrigues' formula).</summary>
        public static Vec3 Rotate(Vec3 v, Vec3 unitAxis, double degrees)
        {
            double a = degrees * Math.PI / 180.0;
            float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            return v * c + Vec3.Cross(unitAxis, v) * s + unitAxis * (Vec3.Dot(unitAxis, v) * (1f - c));
        }
    }
}
