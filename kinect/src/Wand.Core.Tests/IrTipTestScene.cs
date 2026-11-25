using System;
using System.Collections.Generic;
using System.Linq;
using Wand.Core.IrTip;

namespace Wand.Core.Tests
{
    /// <summary>
    /// A synthetic Kinect infrared frame for the IR tip tests: a 512 x 424 image and a pinhole camera with the
    /// Kinect's focal length (366 px) and the principal point at (256, 212). Kinect camera space: +X to the image's
    /// right (the player's right), +Y up (the image's y goes down), +Z away from the sensor.
    /// </summary>
    internal sealed class IrTipTestScene
    {
        public const int Width = 512, Height = 424;
        public const float Focal = 366f, CenterX = 256f, CenterY = 212f;

        public readonly ushort[] Image = new ushort[Width * Height];

        /// <summary>The camera ray through a depth-image position (what the bridge gets from the CoordinateMapper).</summary>
        public static readonly PixelRay Ray = RayThrough;

        public static Vec3 RayThrough(float x, float y) =>
            new Vec3((x - CenterX) / Focal, -(y - CenterY) / Focal, 1f).Normalized;

        /// <summary>Camera space point -> depth-image pixel position.</summary>
        public static (float X, float Y) Project(Vec3 p) =>
            (CenterX + Focal * p.X / p.Z, CenterY - Focal * p.Y / p.Z);

        /// <summary>Depth-image position at depth z -> camera space point (the inverse of Project).</summary>
        public static Vec3 BackProject(float x, float y, float z) =>
            new Vec3((x - CenterX) * z / Focal, -(y - CenterY) * z / Focal, z);

        /// <summary>The joints of a player whose wand hand is at <paramref name="hand"/> (camera space), without a head.</summary>
        public static IrJoints Joints(Vec3 hand)
        {
            var (x, y) = Project(hand);
            return new IrJoints { HandX = x, HandY = y, HandCamera = hand };
        }

        /// <summary>Like <see cref="Joints(Vec3)"/>, with the Head joint at the image position (headX, headY).</summary>
        public static IrJoints Joints(Vec3 hand, float headX, float headY)
        {
            IrJoints joints = Joints(hand);
            joints.HasHead = true;
            joints.HeadX = headX;
            joints.HeadY = headY;
            return joints;
        }

        /// <summary>Pixels per meter in the image at depth z.</summary>
        public static float PixelsPerMeter(float z) => Focal / z;

        public IrTipTestScene Clear()
        {
            Array.Clear(Image, 0, Image.Length);
            return this;
        }

        public IrTipTestScene Pixel(int x, int y, ushort value = 65535)
        {
            if (x >= 0 && x < Width && y >= 0 && y < Height)
                Image[y * Width + x] = value;
            return this;
        }

        /// <summary>A saturated disc of pixels whose centres are within <paramref name="radius"/> of (cx, cy); returns its pixel count.</summary>
        public int Disc(float cx, float cy, float radius, ushort value = 65535)
        {
            int count = 0;
            for (int y = (int)Math.Floor(cy - radius); y <= (int)Math.Ceiling(cy + radius); y++)
                for (int x = (int)Math.Floor(cx - radius); x <= (int)Math.Ceiling(cx + radius); x++)
                {
                    float dx = x - cx, dy = y - cy;
                    if (dx * dx + dy * dy <= radius * radius && x >= 0 && x < Width && y >= 0 && y < Height)
                    {
                        Image[y * Width + x] = value;
                        count++;
                    }
                }
            return count;
        }

        /// <summary>A filled rectangle of saturated pixels.</summary>
        public IrTipTestScene Rect(int x0, int y0, int x1, int y1, ushort value = 65535)
        {
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    Pixel(x, y, value);
            return this;
        }

        /// <summary>The image position <paramref name="meters"/> from (x, y) along the image direction (dx, dy), at depth z.</summary>
        public static (float X, float Y) Offset(float x, float y, float dx, float dy, float meters, float z)
        {
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            float pixels = meters * PixelsPerMeter(z);
            return (x + dx / length * pixels, y + dy / length * pixels);
        }

        /// <summary>
        /// A piece of a round wand covered in retroreflective tape: the solid cylinder of <paramref name="radius"/> (m)
        /// around the segment <paramref name="from"/>..<paramref name="to"/> (camera space, flat ends), seen by the pinhole
        /// camera. The tape saturates a pixel it covers only in part, so a pixel is set when the cylinder covers any of
        /// 4 x 4 points spread over it. Returns how many pixels were set (some may have been set already).
        /// </summary>
        public int Rod(Vec3 from, Vec3 to, float radius, ushort value = 65535)
        {
            var (ax, ay) = Project(from);
            var (bx, by) = Project(to);
            float pad = radius * Focal / Math.Min(from.Z, to.Z) + 2f;
            int x0 = Math.Max(0, (int)Math.Floor(Math.Min(ax, bx) - pad)), x1 = Math.Min(Width - 1, (int)Math.Ceiling(Math.Max(ax, bx) + pad));
            int y0 = Math.Max(0, (int)Math.Floor(Math.Min(ay, by) - pad)), y1 = Math.Min(Height - 1, (int)Math.Ceiling(Math.Max(ay, by) + pad));
            int count = 0;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    bool covered = false;
                    for (int k = 0; k < 16 && !covered; k++)
                        covered = RayHitsRod(RayThrough(x - 0.375f + 0.25f * (k % 4), y - 0.375f + 0.25f * (k / 4)), from, to, radius);
                    if (covered)
                    {
                        Image[y * Width + x] = value;
                        count++;
                    }
                }
            return count;
        }

        /// <summary>Does the ray from the camera along the unit vector <paramref name="u"/> meet the solid cylinder a..b of radius r?</summary>
        private static bool RayHitsRod(Vec3 u, Vec3 a, Vec3 b, float r)
        {
            double wx = b.X - a.X, wy = b.Y - a.Y, wz = b.Z - a.Z;
            double length = Math.Sqrt(wx * wx + wy * wy + wz * wz);
            wx /= length; wy /= length; wz /= length;
            double uw = u.X * wx + u.Y * wy + u.Z * wz, aw = a.X * wx + a.Y * wy + a.Z * wz;
            double sMin = 0.0, sMax = double.MaxValue;

            // Between the end planes: 0 <= (s u - a) . w <= length.
            if (Math.Abs(uw) < 1e-12)
            {
                if (aw > 0.0 || -aw > length)
                    return false;
            }
            else
            {
                double s1 = aw / uw, s2 = (aw + length) / uw;
                sMin = Math.Max(sMin, Math.Min(s1, s2));
                sMax = Math.Min(sMax, Math.Max(s1, s2));
            }

            // Inside the infinite cylinder: |s u' - a'|^2 <= r^2, with u' and a' the parts square to the axis.
            double upx = u.X - uw * wx, upy = u.Y - uw * wy, upz = u.Z - uw * wz;
            double apx = a.X - aw * wx, apy = a.Y - aw * wy, apz = a.Z - aw * wz;
            double qa = upx * upx + upy * upy + upz * upz, qb = upx * apx + upy * apy + upz * apz;
            double qc = apx * apx + apy * apy + apz * apz - (double)r * r;
            if (qa < 1e-15)
            {
                if (qc > 0.0)
                    return false;
            }
            else
            {
                double disc = qb * qb - qa * qc;
                if (disc < 0.0)
                    return false;
                double root = Math.Sqrt(disc);
                sMin = Math.Max(sMin, (qb - root) / qa);
                sMax = Math.Min(sMax, (qb + root) / qa);
            }
            return sMin <= sMax;
        }

        /// <summary>The saturated pixels 8-connected to (x, y) (none if (x, y) is not saturated).</summary>
        public List<(int X, int Y)> SpotAt(int x, int y, ushort level = 30000)
        {
            var spot = new List<(int X, int Y)>();
            var seen = new HashSet<int>();
            var queue = new Queue<(int X, int Y)>();
            if (x < 0 || x >= Width || y < 0 || y >= Height || Image[y * Width + x] < level)
                return spot;
            queue.Enqueue((x, y));
            seen.Add(y * Width + x);
            while (queue.Count > 0)
            {
                var p = queue.Dequeue();
                spot.Add(p);
                for (int ny = p.Y - 1; ny <= p.Y + 1; ny++)
                    for (int nx = p.X - 1; nx <= p.X + 1; nx++)
                        if (nx >= 0 && nx < Width && ny >= 0 && ny < Height && Image[ny * Width + nx] >= level && seen.Add(ny * Width + nx))
                            queue.Enqueue((nx, ny));
            }
            return spot;
        }

        /// <summary>The saturated spot of the saturated pixel nearest to (x, y), looked for within 2 px (none if there is none).</summary>
        public List<(int X, int Y)> SpotAt(float x, float y, ushort level = 30000)
        {
            int bestX = -1, bestY = -1;
            float best = float.MaxValue;
            for (int py = (int)Math.Round(y) - 2; py <= (int)Math.Round(y) + 2; py++)
                for (int px = (int)Math.Round(x) - 2; px <= (int)Math.Round(x) + 2; px++)
                {
                    if (px < 0 || px >= Width || py < 0 || py >= Height || Image[py * Width + px] < level)
                        continue;
                    float d = (px - x) * (px - x) + (py - y) * (py - y);
                    if (d < best)
                    {
                        best = d;
                        bestX = px;
                        bestY = py;
                    }
                }
            return bestX < 0 ? new List<(int X, int Y)>() : SpotAt(bestX, bestY, level);
        }

        /// <summary>
        /// The far end of a spot, worked out the slow, obvious way (for checking the detector): the mean of its pixels at
        /// most <paramref name="band"/> pixels nearer to the hand than its farthest pixel.
        /// </summary>
        public static (float X, float Y) FarEnd(IReadOnlyList<(int X, int Y)> spot, float handX, float handY, float band = 1.5f)
        {
            double Far((int X, int Y) p) => Math.Sqrt((p.X - handX) * (double)(p.X - handX) + (p.Y - handY) * (double)(p.Y - handY));
            double farthest = spot.Max(Far);
            var end = spot.Where(p => Far(p) >= farthest - band - 1e-9).ToList();
            return ((float)end.Average(p => p.X), (float)end.Average(p => p.Y));
        }

        /// <summary>The mean of a spot's pixels (the tip pixel before the far end).</summary>
        public static (float X, float Y) Centre(IReadOnlyList<(int X, int Y)> spot) =>
            ((float)spot.Average(p => p.X), (float)spot.Average(p => p.Y));

        /// <summary>Image distance between two positions, pixels.</summary>
        public static float PixelDistance((float X, float Y) a, (float X, float Y) b) =>
            (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }
}
