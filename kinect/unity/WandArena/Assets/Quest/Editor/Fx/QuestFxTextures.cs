using UnityEditor;
using UnityEngine;

/// <summary>
/// The effects' own textures, painted with the arena's CPU painter (ArenaRaster) and saved as PNG under
/// Assets/Quest/Textures/Fx. The glowing ones are white pictures whose shape lives in the alpha channel, so a
/// material's colour tints them (as the arena's effect textures do). The wand's two are ordinary colour maps.
/// </summary>
public static class QuestFxTextures
{
    public const string RuneCircle = "T_QFxRuneCircle";   // the circle that draws itself under the plank
    public const string Sigil = "T_QFxSigil";             // a ring of runes with an empty middle, for the sanctum's wall
    public const string HexFloor = "T_QFxHexFloor";       // the barrier's light on the floor in front of it
    public const string Chevron = "T_QFxChevron";         // one arrow head, tiled along the plank's guide line
    public const string Beam = "T_QFxBeam";               // a pillar of light, bright at its foot
    public const string Flare = "T_QFxFlare";             // the wand tip: a small star with a short streak
    public const string WandWood = "T_QFxWandWood";       // dark wood with the spiral groove painted in
    public const string WandBrass = "T_QFxWandBrass";     // brass; its upper half is a band of engraved runes

    /// <summary>The floor in front of the barrier that T_QFxHexFloor covers: width x length in metres.</summary>
    public const float HexFloorWidth = 5.6f, HexFloorLength = 3.2f;
    /// <summary>Size of one hexagon, the same as the barrier's (Quest/Barrier, _CellSize).</summary>
    public const float HexCell = 0.55f;
    /// <summary>
    /// The wand's spiral groove: the part of the way from one groove to the next that is groove (the mesh in
    /// QuestWandModel cuts the same one; 3/7 puts its edges on that mesh's grid).
    /// </summary>
    public const float GrooveWidth = 3f / 7f;

    public static string Folder => QuestPaths.Folder("Textures", "Fx");

    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(Folder);
        Save(PaintRuneCircle(), RuneCircle);
        Save(PaintSigil(), Sigil);
        Save(PaintHexFloor(), HexFloor);
        Save(PaintChevron(), Chevron);
        Save(PaintBeam(), Beam);
        Save(PaintFlare(), Flare);
        Save(PaintWandWood(), WandWood);
        Save(PaintWandBrass(), WandBrass);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Configure(Path(RuneCircle), true, TextureWrapMode.Clamp, true);
        Configure(Path(Sigil), true, TextureWrapMode.Clamp, true);
        Configure(Path(HexFloor), true, TextureWrapMode.Clamp, true);
        Configure(Path(Chevron), true, TextureWrapMode.Repeat, true);
        Configure(Path(Beam), true, TextureWrapMode.Clamp, true);
        Configure(Path(Flare), true, TextureWrapMode.Clamp, true);
        Configure(Path(WandWood), true, TextureWrapMode.Repeat, true);
        Configure(Path(WandBrass), true, TextureWrapMode.Repeat, true);
    }

    public static string Path(string name) => Folder + "/" + name + ".png";

    public static Texture2D Load(string name)
    {
        return ArenaEditorUtil.Load<Texture2D>(Path(name));
    }

    private static void Save(ArenaRaster raster, string name)
    {
        raster.Save(Path(name));
    }

    /// <summary>Import settings of a generated PNG: no compression (line art and gradients band otherwise).</summary>
    public static void Configure(string path, bool srgb, TextureWrapMode wrap, bool mips)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer == null) throw new System.InvalidOperationException("[QuestFxTextures] No importer for " + path);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = srgb;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = false;
        importer.wrapMode = wrap;
        importer.mipmapEnabled = mips;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.filterMode = FilterMode.Trilinear;
        importer.anisoLevel = 4;
        importer.maxTextureSize = 1024;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
    }

    // ------------------------------------------------------------------ runes

    // Rune shapes as strokes in a unit box (x to the right, y up): each inner array is one polyline x0, y0, x1, y1, ...
    private static readonly float[][][] Runes =
    {
        new[] { new[] { 0.3f, 0f, 0.3f, 1f }, new[] { 0.3f, 0.55f, 0.75f, 0.85f }, new[] { 0.3f, 0.3f, 0.7f, 0.58f } },
        new[] { new[] { 0.25f, 0f, 0.25f, 1f, 0.75f, 0.6f, 0.75f, 0f } },
        new[] { new[] { 0.3f, 0f, 0.3f, 1f }, new[] { 0.3f, 0.75f, 0.7f, 0.5f, 0.3f, 0.25f } },
        new[] { new[] { 0.3f, 0f, 0.3f, 1f, 0.72f, 0.72f }, new[] { 0.3f, 0.68f, 0.72f, 0.4f } },
        new[] { new[] { 0.3f, 0f, 0.3f, 1f, 0.7f, 0.75f, 0.3f, 0.5f, 0.72f, 0f } },
        new[] { new[] { 0.7f, 0.9f, 0.3f, 0.5f, 0.7f, 0.1f } },
        new[] { new[] { 0.2f, 0f, 0.8f, 1f }, new[] { 0.2f, 1f, 0.8f, 0f } },
        new[] { new[] { 0.3f, 0f, 0.3f, 1f, 0.7f, 0.75f, 0.3f, 0.5f } },
        new[] { new[] { 0.25f, 0f, 0.25f, 1f }, new[] { 0.75f, 0f, 0.75f, 1f }, new[] { 0.25f, 0.65f, 0.75f, 0.35f } },
        new[] { new[] { 0.5f, 0f, 0.5f, 1f }, new[] { 0.25f, 0.65f, 0.75f, 0.35f } },
        new[] { new[] { 0.55f, 0.95f, 0.25f, 0.7f, 0.5f, 0.5f }, new[] { 0.45f, 0.05f, 0.75f, 0.3f, 0.5f, 0.5f } },
        new[] { new[] { 0.5f, 0f, 0.5f, 1f, 0.75f, 0.78f }, new[] { 0.5f, 0f, 0.25f, 0.22f } },
        new[] { new[] { 0.5f, 0f, 0.5f, 1f }, new[] { 0.5f, 0.55f, 0.2f, 0.95f }, new[] { 0.5f, 0.55f, 0.8f, 0.95f } },
        new[] { new[] { 0.7f, 1f, 0.3f, 0.68f, 0.7f, 0.36f, 0.3f, 0f } },
        new[] { new[] { 0.5f, 0f, 0.5f, 1f }, new[] { 0.2f, 0.68f, 0.5f, 1f, 0.8f, 0.68f } },
        new[] { new[] { 0.3f, 0f, 0.3f, 1f, 0.7f, 0.76f, 0.3f, 0.5f, 0.7f, 0.25f, 0.3f, 0f } },
        new[] { new[] { 0.25f, 0f, 0.25f, 1f, 0.75f, 0.55f }, new[] { 0.75f, 0f, 0.75f, 1f, 0.25f, 0.55f } },
        new[] { new[] { 0.35f, 0f, 0.35f, 1f, 0.72f, 0.68f } },
        new[] { new[] { 0.2f, 0f, 0.2f, 1f, 0.8f, 0f, 0.8f, 1f, 0.2f, 0f } },
    };

    /// <summary>
    /// Draws rune 'index' (any number: it wraps) into the raster's alpha: its box is centred at 'centre',
    /// 'size' pixels tall and turned by 'degrees' (0 = upright, counter-clockwise).
    /// </summary>
    public static void Rune(ArenaRaster raster, int index, Vector2 centre, float size, float degrees, float width, float glow = 0f, float strength = 1f)
    {
        float angle = degrees * Mathf.Deg2Rad, cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
        foreach (float[] stroke in Runes[((index % Runes.Length) + Runes.Length) % Runes.Length])
        {
            Vector2 previous = Vector2.zero;
            for (int i = 0; i + 1 < stroke.Length; i += 2)
            {
                float x = (stroke[i] - 0.5f) * size * 0.72f, y = (stroke[i + 1] - 0.5f) * size;
                Vector2 p = centre + new Vector2(x * cos - y * sin, x * sin + y * cos);
                if (i > 0) raster.Line(previous, p, width, glow, strength);
                previous = p;
            }
        }
    }

    /// <summary>A band of runes around a circle, each standing on the circle with its head outward.</summary>
    private static void RuneBand(ArenaRaster raster, Vector2 centre, float radius, int count, float size, float width, float glow, int seed)
    {
        for (int i = 0; i < count; i++)
        {
            float degrees = i * 360f / count;
            float a = degrees * Mathf.Deg2Rad;
            Vector2 at = centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
            Rune(raster, i * 7 + seed, at, size, degrees - 90f, width, glow);
        }
    }

    /// <summary>
    /// 0 below edge0, 1 above edge1, smooth in between (the shader language's smoothstep; the edges may also be
    /// given the other way round for a falling ramp). Not Mathf.SmoothStep, which blends two values.
    /// </summary>
    public static float Ramp(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    private static Vector2 OnCircle(Vector2 centre, float radius, float degrees)
    {
        float a = degrees * Mathf.Deg2Rad;
        return centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
    }

    // ------------------------------------------------------------------ line art

    /// <summary>
    /// The levitation circle: thin double rings, a band of runes, an eight-pointed star of two squares and a small
    /// inner ring. Fine lines with only a little halo: bloom adds the glow, and the lines stay crisp close to the camera.
    /// </summary>
    private static ArenaRaster PaintRuneCircle()
    {
        const int size = 1024;
        var r = new ArenaRaster(size, size);
        var c = new Vector2(size * 0.5f, size * 0.5f);
        float unit = size;          // radii below are parts of the texture's width
        r.Circle(c, 0.475f * unit, 3.2f, 5f);
        r.Circle(c, 0.452f * unit, 1.6f, 3f);
        RuneBand(r, c, 0.412f * unit, 28, 0.05f * unit, 2.2f, 3f, 0);
        r.Circle(c, 0.372f * unit, 1.6f, 3f);
        r.Circle(c, 0.356f * unit, 2.6f, 5f);
        // Two squares, one turned by 45 degrees; a small ring where each corner touches the inner ring.
        for (int square = 0; square < 2; square++)
        {
            var corners = new Vector2[4];
            for (int k = 0; k < 4; k++) corners[k] = OnCircle(c, 0.356f * unit, square * 45f + k * 90f);
            r.Polyline(corners, 2f, 4f, 1f, true);
            for (int k = 0; k < 4; k++) r.Circle(corners[k], 0.018f * unit, 1.8f, 3f);
        }
        r.Circle(c, 0.178f * unit, 2f, 4f);
        r.Circle(c, 0.162f * unit, 1.2f, 2f, 0.7f);
        for (int k = 0; k < 16; k++)
            r.Line(OnCircle(c, 0.118f * unit, k * 22.5f), OnCircle(c, (k % 2 == 0 ? 0.156f : 0.136f) * unit, k * 22.5f), 1.6f, 2f);
        r.Circle(c, 0.112f * unit, 1.4f, 3f);
        r.SetRgb(Color.white);
        return r;
    }

    /// <summary>
    /// The sanctum's wall sigil: a wide ring of runes whose middle stays empty, because the crystal stands in
    /// front of it. Thin lines, so it reads as a halo behind the crystal and not as a second subject.
    /// </summary>
    private static ArenaRaster PaintSigil()
    {
        const int size = 1024;
        var r = new ArenaRaster(size, size);
        var c = new Vector2(size * 0.5f, size * 0.5f);
        float unit = size;
        r.Circle(c, 0.480f * unit, 2.6f, 5f);
        r.Circle(c, 0.462f * unit, 1.3f, 2f);
        RuneBand(r, c, 0.428f * unit, 36, 0.042f * unit, 1.9f, 2.5f, 5);
        r.Circle(c, 0.394f * unit, 1.3f, 2f);
        r.Circle(c, 0.382f * unit, 2.2f, 4f);
        for (int k = 0; k < 12; k++)
        {
            Vector2 at = OnCircle(c, 0.352f * unit, k * 30f);
            if (k % 3 == 0) r.Circle(at, 0.012f * unit, 1.6f, 3f);
            else r.Dot(at, 2.2f, 3f);
        }
        r.Circle(c, 0.322f * unit, 1f, 2f, 0.45f);
        r.SetRgb(Color.white);
        return r;
    }

    private static ArenaRaster PaintChevron()
    {
        var r = new ArenaRaster(128, 64);
        r.Polyline(new[] { new Vector2(50f, 10f), new Vector2(78f, 32f), new Vector2(50f, 54f) }, 5f, 7f);
        r.Polyline(new[] { new Vector2(18f, 16f), new Vector2(38f, 32f), new Vector2(18f, 48f) }, 3.5f, 5f, 0.55f);
        r.SetRgb(Color.white);
        return r;
    }

    private static ArenaRaster PaintBeam()
    {
        var r = new ArenaRaster(32, 256);
        r.Shade((u, v) =>
        {
            float x = Mathf.Abs(u - 0.5f);
            float across = (Mathf.Exp(-x * x / 0.006f) * 0.85f + Mathf.Exp(-x / 0.16f) * 0.3f) * Ramp(0.5f, 0.3f, x);
            float along = Ramp(0f, 0.03f, v) * Mathf.Pow(1f - v, 1.7f);
            return new Color(1f, 1f, 1f, Mathf.Clamp01(across * along));
        });
        return r;
    }

    private static ArenaRaster PaintFlare()
    {
        var r = new ArenaRaster(256, 256);
        r.Shade((u, v) =>
        {
            float x = u - 0.5f, y = v - 0.5f, d = Mathf.Sqrt(x * x + y * y);
            float core = Mathf.Exp(-d * d / 0.0011f);
            float halo = Mathf.Exp(-d / 0.07f) * 0.22f;
            float streak = Mathf.Exp(-Mathf.Abs(y) / 0.009f) * Mathf.Exp(-Mathf.Abs(x) / 0.17f) * 0.75f;
            float spike = Mathf.Exp(-Mathf.Abs(x) / 0.008f) * Mathf.Exp(-Mathf.Abs(y) / 0.10f) * 0.55f;
            float diagonal = Mathf.Exp(-Mathf.Abs(Mathf.Abs(x) - Mathf.Abs(y)) / 0.007f) * Mathf.Exp(-d / 0.05f) * 0.3f;
            float edge = Ramp(0.5f, 0.38f, Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)));
            return new Color(1f, 1f, 1f, Mathf.Clamp01(core + halo + streak + spike + diagonal) * edge);
        });
        return r;
    }

    // ------------------------------------------------------------------ the barrier's light on the floor

    /// <summary>Distance to the border of the hexagon cell that (x, y) lies in: 0 on the border, 0.5 in its middle (cells one unit wide).</summary>
    private static float HexEdge(float x, float y)
    {
        const float h = 1.7320508f;
        float ax = x - Mathf.Floor(x) - 0.5f, ay = y - h * Mathf.Floor(y / h) - h * 0.5f;
        float bx = x - 0.5f - Mathf.Floor(x - 0.5f) - 0.5f, by = y - h * 0.5f - h * Mathf.Floor((y - h * 0.5f) / h) - h * 0.5f;
        if (bx * bx + by * by < ax * ax + ay * ay) { ax = bx; ay = by; }
        ax = Mathf.Abs(ax);
        ay = Mathf.Abs(ay);
        return 0.5f - Mathf.Max(ax * 0.5f + ay * 0.8660254f, ax);
    }

    /// <summary>
    /// A pool of light with the barrier's hexagons in it, as if the wall's pattern were cast on the floor. v = 1 is
    /// the wall's foot (the card ends there); the light is gone at v = 0, HexFloorLength metres in front of it.
    /// </summary>
    private static ArenaRaster PaintHexFloor()
    {
        var r = new ArenaRaster(512, 512);
        r.Shade((u, v) =>
        {
            float x = (u - 0.5f) * HexFloorWidth, y = v * HexFloorLength;
            float lines = Ramp(0.07f, 0.02f, HexEdge(x / HexCell, y / HexCell));
            float sides = Ramp(0f, 0.3f, Mathf.Min(u, 1f - u));
            float fade = Mathf.Pow(v, 1.7f) * sides;
            return new Color(1f, 1f, 1f, Mathf.Clamp01(fade * fade * 0.35f + lines * fade * 0.85f));
        });
        return r;
    }

    // ------------------------------------------------------------------ the wand's colour maps

    private static Color Srgb(int hex) => ArenaEditorUtil.Hex(hex);

    /// <summary>
    /// Dark walnut. u runs twice around the wand (the groove has two starts), v once per turn of the groove, so
    /// the groove is the diagonal band where frac(u + v) is below GrooveWidth: darker inside, a worn lighter lip
    /// on both edges.
    /// </summary>
    private static ArenaRaster PaintWandWood()
    {
        var r = new ArenaRaster(256, 256);
        // Walnut rather than ebony: the temple is dark, and a nearly black wand would only be a silhouette in it.
        Color dark = Srgb(0x3A2416), mid = Srgb(0x6E4A30), pale = Srgb(0xA07448);
        r.Shade((u, v) =>
        {
            // Grain: streaks along the wand that wander a little (the sine keeps them tiling in v).
            float wander = Mathf.Sin(v * Mathf.PI * 2f);
            float grain = ArenaRaster.ValueNoise(u * 40f + wander * 1.2f, 0.5f, 40, 3) * 0.6f
                        + ArenaRaster.ValueNoise(u * 120f + wander * 2.5f, 7.5f, 120, 9) * 0.4f;
            Color c = Color.Lerp(dark, mid, Ramp(0.2f, 0.8f, grain));
            float phase = Mathf.Repeat(u + v, 1f) / GrooveWidth;       // 0..1 across the groove, above 1 outside it
            float inGroove = Ramp(0f, 0.18f, phase) * Ramp(1f, 0.82f, phase);
            float lip = Mathf.Max(Mathf.Exp(-phase * phase / 0.004f), Mathf.Exp(-(phase - 1f) * (phase - 1f) / 0.004f));
            c = Color.Lerp(c, pale, lip * 0.5f);
            c *= 1f - 0.55f * inGroove;
            c.a = 1f;
            return c;
        });
        return r;
    }

    /// <summary>
    /// Brass with a little tarnish. The upper half (v above 0.5) is the band of engraved runes for the wand's
    /// wide rings, the lower half plain metal for everything else.
    /// </summary>
    private static ArenaRaster PaintWandBrass()
    {
        const int width = 256, height = 128;
        var runes = new ArenaRaster(width, height);
        for (int i = 0; i < 6; i++) Rune(runes, i * 5 + 2, new Vector2((i + 0.5f) * width / 6f, height * 0.75f), 40f, 0f, 4.5f);
        runes.Line(new Vector2(0f, height * 0.54f), new Vector2(width, height * 0.54f), 2.5f);
        runes.Line(new Vector2(0f, height * 0.96f), new Vector2(width, height * 0.96f), 2.5f);

        var r = new ArenaRaster(width, height);
        Color brass = Srgb(0xC0902F), tarnish = Srgb(0x6B5223), cut = Srgb(0x2A1D0C);
        r.Shade((u, v) =>
        {
            float cloud = ArenaRaster.Fbm(u, v * 0.5f, 8, 3, 21);
            Color c = Color.Lerp(brass, tarnish, Ramp(0.45f, 0.8f, cloud) * 0.6f);
            c.a = 1f;
            return c;
        });
        for (int i = 0; i < r.A.Length; i++)
        {
            float engraved = runes.A[i];
            r.R[i] = Mathf.Lerp(r.R[i], cut.r, engraved);
            r.G[i] = Mathf.Lerp(r.G[i], cut.g, engraved);
            r.B[i] = Mathf.Lerp(r.B[i], cut.b, engraved);
        }
        return r;
    }
}
