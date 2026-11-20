using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// A tiny CPU painter for the generated textures: four float channels, soft strokes, blur and value noise.
/// Works without a graphics device, so the texture generator runs in batch mode with -nographics.
/// Coordinates are pixels with (0,0) at the bottom-left, like Unity texture coordinates.
/// </summary>
public class ArenaRaster
{
    public readonly int Width, Height;
    public readonly float[] R, G, B, A;

    public ArenaRaster(int width, int height)
    {
        Width = width;
        Height = height;
        R = new float[width * height];
        G = new float[width * height];
        B = new float[width * height];
        A = new float[width * height];
    }

    public void Fill(Color c)
    {
        for (int i = 0; i < R.Length; i++) { R[i] = c.r; G[i] = c.g; B[i] = c.b; A[i] = c.a; }
    }

    /// <summary>Sets every pixel from a function of its centre in 0..1 texture coordinates.</summary>
    public void Shade(Func<float, float, Color> f)
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                Color c = f((x + 0.5f) / Width, (y + 0.5f) / Height);
                int i = y * Width + x;
                R[i] = c.r; G[i] = c.g; B[i] = c.b; A[i] = c.a;
            }
    }

    // ------------------------------------------------------------------ strokes
    // Strokes only touch the alpha channel and keep the brighter value ("max" blending), which is what
    // glowing line art wants: overlapping strokes do not get brighter than one stroke.

    /// <summary>A line with round caps. width = full width in pixels, glow = extra soft halo in pixels.</summary>
    public void Line(Vector2 a, Vector2 b, float width, float glow = 0f, float strength = 1f)
    {
        float reach = width * 0.5f + Mathf.Max(glow, 1.5f);
        int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - reach));
        int x1 = Mathf.Min(Width - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + reach));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - reach));
        int y1 = Mathf.Min(Height - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + reach));
        Vector2 ab = b - a;
        float lengthSquared = Mathf.Max(ab.sqrMagnitude, 1e-6f);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lengthSquared);
                float d = Vector2.Distance(p, a + ab * t);
                Stamp(x, y, StrokeValue(d, width, glow) * strength);
            }
    }

    public void Polyline(Vector2[] points, float width, float glow = 0f, float strength = 1f, bool closed = false)
    {
        for (int i = 0; i + 1 < points.Length; i++) Line(points[i], points[i + 1], width, glow, strength);
        if (closed && points.Length > 2) Line(points[points.Length - 1], points[0], width, glow, strength);
    }

    /// <summary>A circle outline (or an arc from angle a0 to a1 in degrees, counter-clockwise from +x).</summary>
    public void Circle(Vector2 centre, float radius, float width, float glow = 0f, float strength = 1f,
                       float a0 = 0f, float a1 = 360f)
    {
        int steps = Mathf.Max(8, Mathf.CeilToInt(radius * Mathf.Abs(a1 - a0) * Mathf.Deg2Rad / 3f));
        Vector2 previous = Vector2.zero;
        for (int i = 0; i <= steps; i++)
        {
            float angle = Mathf.Lerp(a0, a1, i / (float)steps) * Mathf.Deg2Rad;
            var p = centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            if (i > 0) Line(previous, p, width, glow, strength);
            previous = p;
        }
    }

    public void Dot(Vector2 centre, float radius, float glow = 0f, float strength = 1f)
    {
        Line(centre, centre + new Vector2(0.01f, 0f), radius * 2f, glow, strength);
    }

    private static float StrokeValue(float distance, float width, float glow)
    {
        float core = Mathf.Clamp01(width * 0.5f + 0.75f - distance);          // 1.5 px anti-aliased edge
        if (glow <= 0f) return core;
        float halo = Mathf.Clamp01(1f - (distance - width * 0.5f) / glow);
        return Mathf.Max(core, halo * halo * 0.45f);
    }

    private void Stamp(int x, int y, float value)
    {
        int i = y * Width + x;
        if (value > A[i]) A[i] = value;
    }

    // ------------------------------------------------------------------ filters

    /// <summary>Approximate gaussian blur (three box passes) of all channels. Edges clamp.</summary>
    public void Blur(float radius)
    {
        int r = Mathf.Max(1, Mathf.RoundToInt(radius));
        foreach (float[] channel in new[] { R, G, B, A })
            for (int pass = 0; pass < 3; pass++)
            {
                BoxBlur(channel, r, true);
                BoxBlur(channel, r, false);
            }
    }

    private void BoxBlur(float[] channel, int r, bool horizontal)
    {
        int length = horizontal ? Width : Height;
        int lines = horizontal ? Height : Width;
        var line = new float[length];
        for (int l = 0; l < lines; l++)
        {
            for (int i = 0; i < length; i++) line[i] = channel[horizontal ? l * Width + i : i * Width + l];
            float sum = 0f;
            for (int i = -r; i <= r; i++) sum += line[Mathf.Clamp(i, 0, length - 1)];
            for (int i = 0; i < length; i++)
            {
                channel[horizontal ? l * Width + i : i * Width + l] = sum / (2 * r + 1);
                sum += line[Mathf.Clamp(i + r + 1, 0, length - 1)] - line[Mathf.Clamp(i - r, 0, length - 1)];
            }
        }
    }

    /// <summary>Replaces alpha by a function of (u, v, current alpha).</summary>
    public void MapAlpha(Func<float, float, float, float> f)
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int i = y * Width + x;
                A[i] = f((x + 0.5f) / Width, (y + 0.5f) / Height, A[i]);
            }
    }

    /// <summary>Copies rgb = colour, keeps alpha: for white line art whose shape lives in the alpha channel.</summary>
    public void SetRgb(Color c)
    {
        for (int i = 0; i < R.Length; i++) { R[i] = c.r; G[i] = c.g; B[i] = c.b; }
    }

    /// <summary>Copies a rectangle of another raster into this one at (dstX, dstY).</summary>
    public void Blit(ArenaRaster source, int dstX, int dstY)
    {
        for (int y = 0; y < source.Height; y++)
            for (int x = 0; x < source.Width; x++)
            {
                int s = y * source.Width + x;
                int d = (y + dstY) * Width + x + dstX;
                R[d] = source.R[s]; G[d] = source.G[s]; B[d] = source.B[s]; A[d] = source.A[s];
            }
    }

    // ------------------------------------------------------------------ output

    public Texture2D ToTexture(bool linear, bool hdr = false)
    {
        var texture = new Texture2D(Width, Height, hdr ? TextureFormat.RGBAFloat : TextureFormat.RGBA32, false, linear);
        var pixels = new Color[Width * Height];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color(R[i], G[i], B[i], A[i]);
        texture.SetPixels(pixels);
        texture.Apply(false);
        return texture;
    }

    /// <summary>Writes the raster as a PNG (or an EXR for HDR data) into the project.</summary>
    public void Save(string assetPath, bool exr = false)
    {
        Texture2D texture = ToTexture(true, exr);
        byte[] bytes = exr ? texture.EncodeToEXR(Texture2D.EXRFlags.OutputAsFloat) : texture.EncodeToPNG();
        UnityEngine.Object.DestroyImmediate(texture);
        string folder = Path.GetDirectoryName(assetPath).Replace('\\', '/');
        ArenaEditorUtil.EnsureFolder(folder);
        File.WriteAllBytes(assetPath, bytes);
    }

    // ------------------------------------------------------------------ noise

    public static float Hash(int x, int y, int seed = 0)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 362437);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0x1000000;
        }
    }

    /// <summary>Smooth value noise that repeats every 'period' cells (so textures made from it tile).</summary>
    public static float ValueNoise(float x, float y, int period, int seed = 0)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        int xa = Mod(x0, period), xb = Mod(x0 + 1, period), ya = Mod(y0, period), yb = Mod(y0 + 1, period);
        float a = Hash(xa, ya, seed), b = Hash(xb, ya, seed), c = Hash(xa, yb, seed), d = Hash(xb, yb, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    /// <summary>Fractal noise 0..1 over u,v in 0..1, tiling. cells = features across the texture.</summary>
    public static float Fbm(float u, float v, int cells, int octaves, int seed = 0)
    {
        float sum = 0f, amplitude = 0.5f, total = 0f;
        int period = cells;
        for (int o = 0; o < octaves; o++)
        {
            sum += ValueNoise(u * period, v * period, period, seed + o * 17) * amplitude;
            total += amplitude;
            amplitude *= 0.5f;
            period *= 2;
        }
        return sum / total;
    }

    /// <summary>Tiling cell noise: distance to the nearest feature point, 0 at the point, about 1 at cell borders.</summary>
    public static float Cells(float u, float v, int cells, int seed = 0)
    {
        float x = u * cells, y = v * cells;
        int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
        float best = 10f;
        for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                int gx = cx + i, gy = cy + j;
                float px = gx + Hash(Mod(gx, cells), Mod(gy, cells), seed);
                float py = gy + Hash(Mod(gx, cells), Mod(gy, cells), seed + 91);
                best = Mathf.Min(best, (px - x) * (px - x) + (py - y) * (py - y));
            }
        return Mathf.Sqrt(best);
    }

    private static int Mod(int a, int n) { int m = a % n; return m < 0 ? m + n : m; }
}
