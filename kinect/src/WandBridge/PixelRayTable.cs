using System;
using Wand;

namespace WandBridge
{
    /// <summary>
    /// The camera ray through every depth-image pixel, for the infrared tip detector (its PixelRay): the Kinect's
    /// depth-frame-to-camera-space table (CoordinateMapper.GetDepthFrameToCameraSpaceTable) holds, for each pixel,
    /// the camera-space X and Y of the point 1 m away along that pixel's ray. The ray is (X, Y, 1) normalised,
    /// interpolated bilinearly between pixel centres for a sub-pixel position (the detector passes the centre of
    /// the tape's blob). Kinect-free, so the tests can check it.
    /// </summary>
    internal sealed class PixelRayTable
    {
        private readonly float[] _x;
        private readonly float[] _y;

        /// <param name="x">Camera-space X at 1 m for pixel (px, py) at index py * width + px.</param>
        /// <param name="y">Camera-space Y at 1 m, same layout.</param>
        public PixelRayTable(int width, int height, float[] x, float[] y)
        {
            if (width < 2 || height < 2) throw new ArgumentOutOfRangeException(nameof(width));
            if (x == null || y == null || x.Length != width * height || y.Length != width * height)
                throw new ArgumentException("the table needs width * height entries");
            Width = width;
            Height = height;
            _x = x;
            _y = y;
        }

        public int Width { get; }
        public int Height { get; }

        /// <summary>
        /// False for a table the sensor has not filled in yet (the SDK hands out zeros, or nothing, until it knows
        /// the camera's intrinsics) or one that cannot be a real camera's: every value must be finite, and the
        /// corners must lie clearly off the axis (the Kinect v2 sees about 70 x 60 degrees: about 0.7 and 0.58 at 1 m).
        /// </summary>
        public static bool IsPlausible(int width, int height, float[] x, float[] y)
        {
            if (width < 2 || height < 2 || x == null || y == null || x.Length != width * height || y.Length != width * height)
                return false;
            for (int i = 0; i < x.Length; i++)
            {
                if (float.IsNaN(x[i]) || float.IsInfinity(x[i]) || float.IsNaN(y[i]) || float.IsInfinity(y[i]))
                    return false;
            }
            int[] corners = { 0, width - 1, (height - 1) * width, height * width - 1 };
            foreach (int c in corners)
            {
                if (Math.Abs(x[c]) < 0.2f || Math.Abs(y[c]) < 0.2f || Math.Abs(x[c]) > 3f || Math.Abs(y[c]) > 3f)
                    return false;
            }
            // Left and right corners on opposite sides of the axis, and top and bottom ones too.
            return Math.Sign(x[0]) != Math.Sign(x[width - 1]) && Math.Sign(y[0]) != Math.Sign(y[(height - 1) * width]);
        }

        /// <summary>The unit ray (Kinect camera space) through depth-image position (px, py); clamped to the image.</summary>
        public Vec3 Ray(float px, float py)
        {
            if (float.IsNaN(px) || float.IsNaN(py))
                return Vec3.Zero;
            float fx = Clamp(px, 0f, Width - 1);
            float fy = Clamp(py, 0f, Height - 1);
            int x0 = Math.Min((int)fx, Width - 2);
            int y0 = Math.Min((int)fy, Height - 2);
            float ax = fx - x0;
            float ay = fy - y0;
            int i00 = y0 * Width + x0, i10 = i00 + 1, i01 = i00 + Width, i11 = i01 + 1;
            float rx = Lerp(Lerp(_x[i00], _x[i10], ax), Lerp(_x[i01], _x[i11], ax), ay);
            float ry = Lerp(Lerp(_y[i00], _y[i10], ax), Lerp(_y[i01], _y[i11], ax), ay);
            return new Vec3(rx, ry, 1f).Normalized;
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;

        private static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
    }
}
