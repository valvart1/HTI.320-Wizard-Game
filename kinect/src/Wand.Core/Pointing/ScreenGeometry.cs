using System;
using System.Globalization;

namespace Wand.Core.Pointing
{
    /// <summary>
    /// The TV as a rectangle in Kinect camera space (m). Viewport (u, v): (0, 0) is the bottom-left corner and (1, 1) the
    /// top-right one as the player sees the TV (as in Unity). <see cref="Right"/> runs along u, <see cref="Up"/> along v,
    /// and <see cref="Normal"/> (Right x Up) points out of the screen toward the player.
    /// </summary>
    public sealed class ScreenGeometry
    {
        /// <summary>The screen's centre (u, v = 0.5) in camera space (m).</summary>
        public Vec3 Center;

        /// <summary>Unit vector along u (the player's right on the TV).</summary>
        public Vec3 Right = new Vec3(1f, 0f, 0f);

        /// <summary>Unit vector along v (up on the TV).</summary>
        public Vec3 Up = new Vec3(0f, 1f, 0f);

        /// <summary>The picture's size (m).</summary>
        public float Width = 1.44f, Height = 0.81f;

        /// <summary>Unit normal toward the player: Right x Up.</summary>
        public Vec3 Normal => Vec3.Cross(Right, Up).Normalized;

        /// <summary>The point at viewport (u, v) (any values, not clamped).</summary>
        public Vec3 PointAt(float u, float v) => Center + Right * ((u - 0.5f) * Width) + Up * ((v - 0.5f) * Height);

        /// <summary>
        /// Where the ray from <paramref name="origin"/> along <paramref name="direction"/> meets the screen's plane, in
        /// viewport units (not clamped). False when the ray is parallel to the plane, meets it behind the origin, or the
        /// input is not finite.
        /// </summary>
        public bool TryIntersect(Vec3 origin, Vec3 direction, out float u, out float v)
        {
            u = 0f;
            v = 0f;
            if (!origin.IsFinite || !direction.IsFinite || !(Width > 0f) || !(Height > 0f))
                return false;
            Vec3 n = Normal;
            float denominator = Vec3.Dot(direction, n);
            if (Math.Abs(denominator) < 1e-6f * Math.Max(direction.Length, 1e-6f))
                return false;
            float s = Vec3.Dot(Center - origin, n) / denominator;
            if (!(s > 0f))
                return false;
            Vec3 hit = origin + direction * s - Center;
            u = Vec3.Dot(hit, Right) / Width + 0.5f;
            v = Vec3.Dot(hit, Up) / Height + 0.5f;
            return !float.IsNaN(u) && !float.IsInfinity(u) && !float.IsNaN(v) && !float.IsInfinity(v);
        }

        /// <summary>Signed distance of <paramref name="p"/> from the screen's plane (positive on the player's side).</summary>
        public float DistanceTo(Vec3 p) => Vec3.Dot(p - Center, Normal);

        /// <summary>A copy.</summary>
        public ScreenGeometry Clone() =>
            new ScreenGeometry { Center = Center, Right = Right, Up = Up, Width = Width, Height = Height };

        /// <summary>Width and height (m) of a screen with this diagonal (inches) and aspect (width / height).</summary>
        public static void SizeFromDiagonal(float diagonalInches, float aspect, out float width, out float height)
        {
            if (!(diagonalInches > 0f)) diagonalInches = 65f;
            if (!(aspect > 0f)) aspect = 16f / 9f;
            double diagonal = diagonalInches * 0.0254;
            double h = diagonal / Math.Sqrt(aspect * aspect + 1.0);
            width = (float)(h * aspect);
            height = (float)h;
        }

        /// <summary>
        /// The usual set-up: the TV upright, square to the Kinect, its edge 7 cm from the camera, centred on it (the Kinect
        /// just below the TV's bottom edge, or just above its top edge). The fit starts from here.
        /// </summary>
        public static ScreenGeometry Prior(bool kinectBelowTv, float diagonalInches = 65f, float aspect = 16f / 9f)
        {
            SizeFromDiagonal(diagonalInches, aspect, out float w, out float h);
            float y = h / 2f + 0.07f;
            return new ScreenGeometry
            {
                Center = new Vec3(0f, kinectBelowTv ? y : -y, -0.03f),
                Right = new Vec3(1f, 0f, 0f),
                Up = new Vec3(0f, 1f, 0f),
                Width = w,
                Height = h,
            };
        }

        /// <summary>One line: size, centre, and the tilt/turn of the normal (degrees).</summary>
        public override string ToString()
        {
            Vec3 n = Normal;
            double pitch = Math.Atan2(n.Y, n.Z) * 180.0 / Math.PI;
            double yaw = Math.Atan2(n.X, n.Z) * 180.0 / Math.PI;
            double roll = Math.Atan2(Right.Y, Right.X) * 180.0 / Math.PI;
            return string.Format(CultureInfo.InvariantCulture,
                "{0:F2} x {1:F2} m, centre ({2:F2}, {3:F2}, {4:F2}) m, normal pitch {5:F1} yaw {6:F1} roll {7:F1} deg",
                Width, Height, Center.X, Center.Y, Center.Z, pitch, yaw, roll);
        }
    }
}
