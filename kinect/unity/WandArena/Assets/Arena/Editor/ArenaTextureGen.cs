using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Step 2 of the build: paints every generated texture on the CPU and saves it under
/// Assets/Arena/Textures/Generated. Menu "Wand Arena/2 Generate Textures" or -executeMethod ArenaTextureGen.Run.
///
/// The stained-glass window is the key texture: T_WindowGlass is the glowing card on the end wall, the same
/// layout blurred is the moon light's cookie (T_MoonCookie), and its alpha channel is the mask the light
/// shafts, dust and smoke use. That is why the pools on the floor, the shafts and the windows always line up.
/// </summary>
public static class ArenaTextureGen
{
    public const string Folder = ArenaEditorUtil.Root + "/Textures/Generated";

    // The wall rectangle the window texture covers (metres): x -4.5..4.5, y 1.5..10.5.
    public const float WallX0 = -4.5f, WallY0 = 1.5f, WallSize = 9f;
    // Window geometry (metres), also used by the mesh and scene builders.
    public const float RoseY = 8.0f, RoseRadius = 1.4f;
    public const float LancetX = 2.8f, LancetHalfWidth = 0.6f, LancetSill = 2.0f, LancetTop = 9.6f;

    [MenuItem("Wand Arena/2 Generate Textures")]
    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(Folder);
        var paths = new List<string>();

        WindowGlass(paths);
        Sprites(paths);
        Noise(paths);
        SmokeAtlas(paths);
        RuneAtlas(paths);
        RuneRings(paths);
        Scorches(paths);
        LensDirt(paths);
        Environment(paths);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        ConfigureImporters();
        Debug.Log("[ArenaTextureGen] Generated " + paths.Count + " textures in " + Folder);
    }

    // ------------------------------------------------------------------ import settings

    private static void ConfigureImporters()
    {
        // name, sRGB, wrap, mips, compressed
        Configure("T_WindowGlass", true, TextureWrapMode.Clamp, true, true);
        Configure("T_MoonCookie", true, TextureWrapMode.Clamp, true, false);
        Configure("T_Glow", true, TextureWrapMode.Clamp, true, false);
        Configure("T_Star", true, TextureWrapMode.Clamp, true, false);
        Configure("T_Streak", true, TextureWrapMode.Clamp, true, false);
        Configure("T_Ring", true, TextureWrapMode.Clamp, true, false);
        Configure("T_Spark", true, TextureWrapMode.Clamp, true, false);
        Configure("T_Ribbon", true, TextureWrapMode.Clamp, false, false);
        Configure("T_Shard", true, TextureWrapMode.Clamp, true, false);
        Configure("T_Noise", false, TextureWrapMode.Repeat, true, false);
        Configure("T_SmokeAtlas", true, TextureWrapMode.Clamp, true, true);
        Configure("T_RuneAtlas", true, TextureWrapMode.Clamp, true, false);
        Configure("T_RuneRingA", true, TextureWrapMode.Clamp, true, false);
        Configure("T_RuneRingB", true, TextureWrapMode.Clamp, true, false);
        Configure("T_Scorch", true, TextureWrapMode.Clamp, true, true);
        Configure("T_Lichtenberg", true, TextureWrapMode.Clamp, true, true);
        Configure("T_LensDirt", true, TextureWrapMode.Clamp, false, true);

        // The environment: a lat-long HDR picture imported as a cubemap with mips (rough materials read
        // the small mips). No specular convolution: the picture is already nothing but soft lobes.
        string env = Folder + "/EnvCube.exr";
        var importer = (TextureImporter)AssetImporter.GetAtPath(env);
        importer.textureShape = TextureImporterShape.TextureCube;
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
        settings.cubemapConvolution = TextureImporterCubemapConvolution.None;
        settings.seamlessCubemap = true;
        importer.SetTextureSettings(settings);
        importer.sRGBTexture = false;
        importer.mipmapEnabled = true;
        importer.maxTextureSize = 128;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
    }

    private static void Configure(string name, bool srgb, TextureWrapMode wrap, bool mips, bool compressed)
    {
        string path = Folder + "/" + name + ".png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer == null) throw new InvalidOperationException("[ArenaTextureGen] No importer for " + path);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = srgb;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = false;
        importer.wrapMode = wrap;
        importer.mipmapEnabled = mips;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.filterMode = FilterMode.Trilinear;
        importer.maxTextureSize = 2048;
        importer.textureCompression = compressed ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
    }

    private static void Save(ArenaRaster raster, string name, List<string> paths, bool exr = false)
    {
        string path = Folder + "/" + name + (exr ? ".exr" : ".png");
        raster.Save(path, exr);
        paths.Add(path);
    }

    // ------------------------------------------------------------------ stained glass

    private static readonly Color Lead = Srgb(0x0A0C12);
    private static readonly Color[] PaneTints =
    {
        Srgb(0xBFD4FF), Srgb(0x9DB8FF), Srgb(0xC8DAFF), Srgb(0x8FA6E8), Srgb(0xBFD4FF), Srgb(0x9DB8FF),
    };
    private static readonly Color Violet = Srgb(0xB49CFF);
    private static readonly Color Gold = Srgb(0xFFE3A6);

    /// <summary>
    /// The window design at a point of the end wall (metres). Returns the glass colour with alpha 1 on glass
    /// and lead, alpha 0 on stone. Mirror-symmetric in x.
    /// </summary>
    public static Color WindowAt(float x, float y)
    {
        x = Mathf.Abs(x);
        Color c = RoseAt(x, y);
        if (c.a > 0f) return c;
        return LancetAt(x - LancetX, y);
    }

    private static Color Pane(int idA, int idB, float edge, float x, float y)
    {
        // edge = distance to the nearest lead line in metres; glass is a bit darker next to the lead.
        float h = ArenaRaster.Hash(idA, idB, 7);
        Color tint = PaneTints[(int)(h * PaneTints.Length) % PaneTints.Length];
        float accent = ArenaRaster.Hash(idA, idB, 23);
        if (accent < 0.08f) tint = Gold;
        else if (accent < 0.17f) tint = Violet;
        float brightness = Mathf.Lerp(0.72f, 1.08f, ArenaRaster.Hash(idA, idB, 41));
        brightness *= Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(edge / 0.035f));
        // Hand-blown glass is uneven.
        brightness *= 0.88f + 0.24f * ArenaRaster.Fbm(x * 0.21f + 3.1f, y * 0.21f + 1.7f, 16, 3, 5);
        return new Color(tint.r * brightness, tint.g * brightness, tint.b * brightness, 1f);
    }

    private static Color LeadOr(Color pane, float edge, float leadHalfWidth)
    {
        if (edge >= leadHalfWidth) return pane;
        return new Color(Lead.r, Lead.g, Lead.b, 1f);
    }

    private static Color LancetAt(float lx, float y)
    {
        const float half = LancetHalfWidth;
        float spring = LancetTop - 2f * half * 0.8660254f;       // equilateral pointed arch
        float inside;
        if (y <= spring)
            inside = Mathf.Min(half - Mathf.Abs(lx), y - LancetSill);
        else
        {
            float d1 = Mathf.Sqrt((lx + half) * (lx + half) + (y - spring) * (y - spring));
            float d2 = Mathf.Sqrt((lx - half) * (lx - half) + (y - spring) * (y - spring));
            inside = 2f * half - Mathf.Max(d1, d2);
        }
        if (inside < 0f) return Color.clear;

        const float border = 0.10f, lead = 0.011f;
        if (inside < lead) return new Color(Lead.r, Lead.g, Lead.b, 1f);
        if (inside < border)
        {
            // Border band: short panes following the outline.
            float along = y <= spring ? y : spring + Mathf.Atan2(y - spring, Mathf.Abs(lx)) * 1.2f;
            float cell = along / 0.24f;
            float edge = Mathf.Min(Mathf.Min(inside - lead, border - inside), Mathf.Abs(cell - Mathf.Round(cell)) * 0.24f);
            int side = lx < 0f ? 0 : 1;
            Color pane = Pane(Mathf.FloorToInt(cell) * 2 + side + 1000, 3, edge, lx, y);
            // The border is deeper blue with gold accents.
            pane = Color.Lerp(pane, new Color(0.35f, 0.5f, 1f, 1f) * (pane.r + pane.g) * 0.5f, 0.45f);
            pane.a = 1f;
            return LeadOr(pane, edge, lead);
        }

        // Saddle bars: horizontal iron bars across the light.
        float bar = Mathf.Abs(Mathf.Repeat(y - LancetSill, 1.45f) - 0.72f);
        if (bar < 0.016f) return new Color(Lead.r, Lead.g, Lead.b, 1f);

        // Diamond lattice.
        const float sx = 0.2f, sy = 0.3f;
        float u = lx / sx + y / sy, v = lx / sx - y / sy;
        float du = Mathf.Abs(u - Mathf.Round(u)), dv = Mathf.Abs(v - Mathf.Round(v));
        float edgeLattice = Mathf.Min(du, dv) * 0.166f;   // cell units -> metres across the lead
        edgeLattice = Mathf.Min(edgeLattice, inside - border);
        return LeadOr(Pane(Mathf.FloorToInt(u), Mathf.FloorToInt(v), edgeLattice, lx, y), edgeLattice, lead * 0.8f);
    }

    private static Color RoseAt(float x, float y)
    {
        float dx = x, dy = y - RoseY;
        float r = Mathf.Sqrt(dx * dx + dy * dy);
        if (r > RoseRadius) return Color.clear;
        const float lead = 0.013f;
        float theta = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;            // -180..180
        if (theta < 0f) theta += 360f;

        // Outer ring of 24 small panes.
        const float ringInner = 1.22f;
        if (r > ringInner)
        {
            float cell = theta / 15f;
            float edge = Mathf.Min(Mathf.Min(r - ringInner, RoseRadius - r),
                                   Mathf.Abs(cell - Mathf.Round(cell)) * 15f * Mathf.Deg2Rad * r);
            Color pane = Pane(Mathf.FloorToInt(cell) + 300, 9, edge, x, y);
            pane = Color.Lerp(pane, new Color(0.3f, 0.45f, 1f, 1f) * pane.g, 0.4f);
            pane.a = 1f;
            return LeadOr(pane, edge, lead);
        }

        // Oculus: a six-petal flower around a gold centre.
        const float oculus = 0.34f;
        if (r < oculus)
        {
            if (r < 0.1f) return LeadOr(new Color(Gold.r, Gold.g, Gold.b, 1f), 0.1f - r, lead);
            float cell = theta / 60f;
            float edge = Mathf.Min(Mathf.Min(r - 0.1f, oculus - r), Mathf.Abs(cell - Mathf.Round(cell)) * 60f * Mathf.Deg2Rad * r);
            return LeadOr(Pane(Mathf.FloorToInt(cell) + 200, 5, edge, x, y), edge, lead);
        }

        // Twelve petals: a wedge up to r = 0.95 closed by a round cap; stone between the caps.
        const float capR = 0.95f;
        float capRadius = capR * Mathf.Sin(15f * Mathf.Deg2Rad) - 0.012f;
        int sector = Mathf.FloorToInt(theta / 30f);
        float phi = (theta - (sector + 0.5f) * 30f) * Mathf.Deg2Rad;  // angle from the petal's axis
        float px = r * Mathf.Cos(phi), py = r * Mathf.Sin(phi);       // petal-local: x along the axis
        float wedge = (15f * Mathf.Deg2Rad - Mathf.Abs(phi)) * r;      // metres to the spoke
        float capDistance = capRadius - Mathf.Sqrt((px - capR) * (px - capR) + py * py);
        float insidePetal = r <= capR ? Mathf.Min(wedge, r - oculus) : capDistance;
        if (r <= capR) insidePetal = Mathf.Max(insidePetal, Mathf.Min(capDistance, wedge));
        if (insidePetal >= 0f)
        {
            // Each petal has an inner and an outer pane.
            const float split = 0.66f;
            float edge = Mathf.Min(insidePetal, Mathf.Abs(r - split));
            return LeadOr(Pane(sector + 100, r < split ? 1 : 2, edge, x, y), edge, lead);
        }

        // Small round "eyes" between the caps.
        float eyeAngle = Mathf.Round(theta / 30f) * 30f * Mathf.Deg2Rad;
        float ex = Mathf.Cos(eyeAngle) * 1.12f, ey = Mathf.Sin(eyeAngle) * 1.12f;
        float eye = 0.055f - Mathf.Sqrt((dx - ex) * (dx - ex) + (dy - ey) * (dy - ey));
        if (eye >= 0f) return LeadOr(Pane(Mathf.RoundToInt(theta / 30f) + 400, 4, eye, x, y), eye, lead);
        return Color.clear;
    }

    private static void WindowGlass(List<string> paths)
    {
        const int size = 1024;
        var glass = new ArenaRaster(size, size);
        // 2x2 supersampling: the lead lines are only a few pixels wide.
        glass.Shade((u, v) =>
        {
            Color sum = Color.clear;
            for (int j = 0; j < 2; j++)
                for (int i = 0; i < 2; i++)
                {
                    float x = WallX0 + (u + (i - 0.5f) * 0.5f / size) * WallSize;
                    float y = WallY0 + (v + (j - 0.5f) * 0.5f / size) * WallSize;
                    Color c = WindowAt(x, y);
                    sum += new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
                }
            if (sum.a <= 0f) return new Color(Lead.r, Lead.g, Lead.b, 0f);
            return new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a * 0.25f);
        });
        Save(glass, "T_WindowGlass", paths);

        // The light cookie: same layout, half resolution, blurred, pulled halfway toward the moon colour.
        const int cookieSize = 512;
        var cookie = new ArenaRaster(cookieSize, cookieSize);
        Color moon = Srgb(0x9DB8FF);
        cookie.Shade((u, v) =>
        {
            Color c = WindowAt(WallX0 + u * WallSize, WallY0 + v * WallSize);
            if (c.a <= 0f) return Color.black;
            // Normalise so a clear pane lets the full light through.
            return new Color(Mathf.Lerp(c.r, moon.r, 0.5f) / moon.r, Mathf.Lerp(c.g, moon.g, 0.5f) / moon.g,
                             Mathf.Lerp(c.b, moon.b, 0.5f) / moon.b, 1f);
        });
        cookie.Blur(3f);
        // A black border, so Clamp addressing gives darkness outside the windows.
        for (int y = 0; y < cookieSize; y++)
            for (int x = 0; x < cookieSize; x++)
                if (x < 4 || y < 4 || x >= cookieSize - 4 || y >= cookieSize - 4)
                {
                    int i = y * cookieSize + x;
                    cookie.R[i] = cookie.G[i] = cookie.B[i] = 0f;
                }
        for (int i = 0; i < cookie.A.Length; i++) cookie.A[i] = 1f;
        Save(cookie, "T_MoonCookie", paths);
    }

    // ------------------------------------------------------------------ effect sprites
    // White shapes; the shape lives in the alpha channel (the additive shader multiplies rgb by alpha).

    private static void Sprites(List<string> paths)
    {
        var glow = new ArenaRaster(128, 128);
        glow.Shade((u, v) =>
        {
            float r = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f;
            float a = Mathf.Exp(-r * r * 4.5f) - Mathf.Exp(-4.5f);
            return new Color(1f, 1f, 1f, Mathf.Clamp01(a / (1f - Mathf.Exp(-4.5f))));
        });
        Save(glow, "T_Glow", paths);

        var star = new ArenaRaster(256, 256);
        star.Shade((u, v) =>
        {
            float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
            float r = Mathf.Sqrt(x * x + y * y);
            float core = Mathf.Exp(-r * r * 40f);
            float halo = Mathf.Exp(-r * r * 7f) * 0.35f;
            float rayX = Mathf.Exp(-Mathf.Abs(y) * 55f) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(x)), 2.2f);
            float rayY = Mathf.Exp(-Mathf.Abs(x) * 55f) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(y)), 2.2f);
            float window = Mathf.Clamp01((1f - r) * 6f);
            return new Color(1f, 1f, 1f, Mathf.Clamp01(core + halo + (rayX + rayY) * 0.9f) * window);
        });
        Save(star, "T_Star", paths);

        var streak = new ArenaRaster(256, 32);
        streak.Shade((u, v) =>
        {
            float x = Mathf.Abs(u - 0.5f) * 2f, y = Mathf.Abs(v - 0.5f) * 2f;
            float a = Mathf.Exp(-y * y * 9f) * Mathf.Pow(Mathf.Clamp01(1f - x), 2.5f) * Mathf.Clamp01((1f - y) * 4f);
            return new Color(1f, 1f, 1f, a);
        });
        Save(streak, "T_Streak", paths);

        var ring = new ArenaRaster(256, 256);
        ring.Shade((u, v) =>
        {
            float r = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f));
            float d = r - 0.42f;
            float a = Mathf.Exp(-d * d / (0.012f * 0.012f)) + 0.35f * Mathf.Exp(-d * d / (0.045f * 0.045f)) * (d < 0f ? 1f : 0.4f);
            return new Color(1f, 1f, 1f, Mathf.Clamp01(a));
        });
        Save(ring, "T_Ring", paths);

        // A spark: bright head on the right, tail fading to the left (stretched billboards point along +u).
        var spark = new ArenaRaster(64, 16);
        spark.Shade((u, v) =>
        {
            float y = Mathf.Abs(v - 0.5f) * 2f;
            float width = Mathf.Lerp(0.25f, 1f, u);
            float a = Mathf.Clamp01(1f - y / width) * Mathf.Pow(u, 1.5f) * Mathf.Clamp01((1f - u) * 8f);
            return new Color(1f, 1f, 1f, a);
        });
        Save(spark, "T_Spark", paths);

        // Across a line or trail: bright core, soft edges. u runs along the line, v across it.
        var ribbon = new ArenaRaster(8, 32);
        ribbon.Shade((u, v) =>
        {
            float y = Mathf.Abs(v - 0.5f) * 2f;
            float a = Mathf.Exp(-y * y * 18f) + 0.3f * Mathf.Pow(Mathf.Clamp01(1f - y), 2f);
            return new Color(1f, 1f, 1f, Mathf.Clamp01(a));
        });
        Save(ribbon, "T_Ribbon", paths);

        // A hexagon outline with a faint fill: shield shards.
        var shard = new ArenaRaster(64, 64);
        var corners = new Vector2[6];
        for (int i = 0; i < 6; i++)
        {
            float angle = (i * 60f + 30f) * Mathf.Deg2Rad;
            corners[i] = new Vector2(32f + Mathf.Cos(angle) * 24f, 32f + Mathf.Sin(angle) * 24f);
        }
        shard.Polyline(corners, 2.5f, 5f, 1f, true);
        shard.MapAlpha((u, v, a) =>
        {
            float r = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f));
            return Mathf.Max(a, r < 0.36f ? 0.12f : 0f);
        });
        shard.SetRgb(Color.white);
        Save(shard, "T_Shard", paths);
    }

    private static void Noise(List<string> paths)
    {
        var noise = new ArenaRaster(256, 256);
        noise.Shade((u, v) => new Color(
            ArenaRaster.Fbm(u, v, 4, 5, 1),
            ArenaRaster.Fbm(u, v, 12, 4, 2),
            Mathf.Clamp01(ArenaRaster.Cells(u, v, 8, 3)),
            1f));
        // Stretch the fbm to the full 0..1 range (the shaders threshold it).
        Normalize(noise.R);
        Normalize(noise.G);
        Save(noise, "T_Noise", paths);
    }

    private static void Normalize(float[] channel)
    {
        float min = float.MaxValue, max = float.MinValue;
        foreach (float value in channel) { min = Mathf.Min(min, value); max = Mathf.Max(max, value); }
        for (int i = 0; i < channel.Length; i++) channel[i] = (channel[i] - min) / Mathf.Max(max - min, 1e-5f);
    }

    /// <summary>Four smoke puffs in a 2x2 atlas: noise-broken soft blobs, a little brighter on top.</summary>
    private static void SmokeAtlas(List<string> paths)
    {
        const int cell = 256;
        var atlas = new ArenaRaster(cell * 2, cell * 2);
        for (int n = 0; n < 4; n++)
        {
            var puff = new ArenaRaster(cell, cell);
            int seed = 50 + n * 13;
            puff.Shade((u, v) =>
            {
                float wx = (ArenaRaster.Fbm(u, v, 3, 3, seed) - 0.5f) * 0.28f;
                float wy = (ArenaRaster.Fbm(u, v, 3, 3, seed + 5) - 0.5f) * 0.28f;
                float x = (u - 0.5f + wx) * 2f, y = (v - 0.5f + wy) * 2f;
                float r = Mathf.Sqrt(x * x + y * y);
                float body = Mathf.Clamp01(1f - r * 1.15f);
                float detail = ArenaRaster.Fbm(u, v, 5, 4, seed + 9);
                float a = Mathf.Clamp01(body * 1.6f * (0.35f + detail) - 0.12f);
                a = a * a * (3f - 2f * a);
                float shade = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(0.5f + y * 0.5f + (detail - 0.5f) * 0.6f));
                return new Color(shade, shade, shade, a);
            });
            atlas.Blit(puff, (n % 2) * cell, (n / 2) * cell);
        }
        Save(atlas, "T_SmokeAtlas", paths);
    }

    // ------------------------------------------------------------------ runes

    /// <summary>
    /// 4x4 atlas of glyphs. Cells 0..3 (bottom row, left to right) are the four spells drawn as their
    /// gestures: a spear point (thrust), a ring (circle), a zigzag and an upward chevron (swipe up).
    /// Cells 4..15 are decorative runes.
    /// </summary>
    private static void RuneAtlas(List<string> paths)
    {
        const int cell = 256;
        var atlas = new ArenaRaster(cell * 4, cell * 4);
        for (int n = 0; n < 16; n++)
        {
            var glyph = new ArenaRaster(cell, cell);
            DrawGlyph(glyph, n, new Vector2(cell * 0.5f, cell * 0.5f), cell * 0.34f, 9f, 16f);
            atlas.Blit(glyph, (n % 4) * cell, (n / 4) * cell);
        }
        atlas.SetRgb(Color.white);
        Save(atlas, "T_RuneAtlas", paths);
    }

    /// <summary>Draws glyph n centred at c; s = half size in pixels.</summary>
    private static void DrawGlyph(ArenaRaster raster, int n, Vector2 c, float s, float width, float glow)
    {
        Vector2 P(float x, float y) => c + new Vector2(x, y) * s;
        switch (n)
        {
            case 0:   // bolt / thrust: a spear point driving forward (up), with speed lines
                raster.Polyline(new[] { P(0f, -1f), P(0f, 0.9f) }, width, glow);
                raster.Polyline(new[] { P(-0.5f, 0.3f), P(0f, 1f), P(0.5f, 0.3f) }, width, glow);
                raster.Line(P(-0.45f, -0.75f), P(-0.45f, -0.25f), width * 0.7f, glow, 0.8f);
                raster.Line(P(0.45f, -0.75f), P(0.45f, -0.25f), width * 0.7f, glow, 0.8f);
                return;
            case 1:   // shield / circle: a ring with a small gap and a centre dot
                raster.Circle(c, s * 0.82f, width, glow, 1f, 110f, 430f);
                raster.Dot(c, width * 0.9f, glow);
                return;
            case 2:   // lightning / zigzag going down
                raster.Polyline(new[] { P(0.45f, 1f), P(-0.45f, 0.45f), P(0.4f, 0f), P(-0.45f, -0.45f), P(0.25f, -1f) }, width, glow);
                return;
            case 3:   // levitate / swipe up: two chevrons rising over a base line
                raster.Polyline(new[] { P(-0.7f, 0.15f), P(0f, 0.95f), P(0.7f, 0.15f) }, width, glow);
                raster.Polyline(new[] { P(-0.5f, -0.4f), P(0f, 0.2f), P(0.5f, -0.4f) }, width * 0.8f, glow, 0.85f);
                raster.Line(P(-0.6f, -0.95f), P(0.6f, -0.95f), width * 0.7f, glow, 0.8f);
                return;
        }

        // Decorative runes: a stave plus a few strokes between points of a small lattice, chosen by hash.
        var nodes = new[]
        {
            P(-0.55f, 1f), P(0f, 1f), P(0.55f, 1f),
            P(-0.55f, 0.35f), P(0f, 0.35f), P(0.55f, 0.35f),
            P(-0.55f, -0.35f), P(0f, -0.35f), P(0.55f, -0.35f),
            P(-0.55f, -1f), P(0f, -1f), P(0.55f, -1f),
        };
        int staveColumn = (int)(ArenaRaster.Hash(n, 1, 77) * 3f) % 3;
        raster.Line(nodes[staveColumn], nodes[9 + staveColumn], width, glow);
        int strokes = 2 + (int)(ArenaRaster.Hash(n, 2, 77) * 3f);
        for (int k = 0; k < strokes; k++)
        {
            int a = (int)(ArenaRaster.Hash(n, 10 + k, 77) * 12f) % 12;
            int row = a / 3;
            int b = Mathf.Clamp(row + (ArenaRaster.Hash(n, 20 + k, 77) < 0.5f ? 1 : -1), 0, 3) * 3 +
                    (int)(ArenaRaster.Hash(n, 30 + k, 77) * 3f) % 3;
            if (a == b) continue;
            raster.Line(nodes[a], nodes[b], width, glow);
        }
        if (ArenaRaster.Hash(n, 3, 77) < 0.4f) raster.Dot(P(0.55f - staveColumn * 0.55f, 0f), width * 0.8f, glow);
    }

    /// <summary>
    /// T_RuneRingA: a full magic circle (double ring, runes between, a hexagram inside), used under spell
    /// targets. T_RuneRingB: only a band of runes between two thin circles, used for the Moonwell ring and
    /// the shield's floor band.
    /// </summary>
    private static void RuneRings(List<string> paths)
    {
        const int size = 1024;
        var c = new Vector2(size * 0.5f, size * 0.5f);

        var a = new ArenaRaster(size, size);
        a.Circle(c, size * 0.47f, 5f, 12f);
        a.Circle(c, size * 0.385f, 3.5f, 10f);
        a.Circle(c, size * 0.22f, 3f, 9f, 0.9f);
        RuneBand(a, c, size * 0.4275f, 20, size * 0.03f, 4f, 7f, 3);
        var hexagram = new Vector2[3];
        for (int t = 0; t < 2; t++)
        {
            for (int i = 0; i < 3; i++)
            {
                float angle = (90f + t * 180f + i * 120f) * Mathf.Deg2Rad;
                hexagram[i] = c + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * size * 0.385f;
            }
            a.Polyline(hexagram, 3.5f, 9f, 0.9f, true);
        }
        for (int i = 0; i < 6; i++)
        {
            float angle = (30f + i * 60f) * Mathf.Deg2Rad;
            a.Circle(c + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * size * 0.3f, size * 0.022f, 3f, 7f, 0.9f);
        }
        a.SetRgb(Color.white);
        Save(a, "T_RuneRingA", paths);

        var b = new ArenaRaster(size, size);
        b.Circle(c, size * 0.485f, 3.5f, 9f);
        b.Circle(c, size * 0.40f, 3.5f, 9f);
        RuneBand(b, c, size * 0.4425f, 28, size * 0.027f, 3.5f, 6f, 11);
        b.SetRgb(Color.white);
        Save(b, "T_RuneRingB", paths);
    }

    /// <summary>Glyphs around a circle, each rotated to stand on the circle.</summary>
    private static void RuneBand(ArenaRaster raster, Vector2 centre, float radius, int count, float glyphSize,
                                 float width, float glow, int seed)
    {
        for (int i = 0; i < count; i++)
        {
            float angle = i * 360f / count;
            int glyph = 4 + (int)(ArenaRaster.Hash(i, seed, 5) * 12f) % 12;
            // Draw into a small scratch raster, then stamp it rotated.
            int scratchSize = Mathf.CeilToInt(glyphSize * 2f + glow * 2f + 4f);
            var scratch = new ArenaRaster(scratchSize, scratchSize);
            DrawGlyph(scratch, glyph, new Vector2(scratchSize * 0.5f, scratchSize * 0.5f), glyphSize, width, glow);
            StampRotated(raster, scratch, centre + new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad)) * radius,
                         angle - 90f);
        }
    }

    private static void StampRotated(ArenaRaster target, ArenaRaster source, Vector2 centre, float degrees)
    {
        float cos = Mathf.Cos(degrees * Mathf.Deg2Rad), sin = Mathf.Sin(degrees * Mathf.Deg2Rad);
        float half = source.Width * 0.5f;
        int reach = Mathf.CeilToInt(half * 1.5f);
        for (int y = -reach; y <= reach; y++)
            for (int x = -reach; x <= reach; x++)
            {
                int tx = Mathf.RoundToInt(centre.x) + x, ty = Mathf.RoundToInt(centre.y) + y;
                if (tx < 0 || ty < 0 || tx >= target.Width || ty >= target.Height) continue;
                // Rotate the target offset back into the source.
                float sx = cos * x + sin * y + half, sy = -sin * x + cos * y + half;
                int ix = Mathf.FloorToInt(sx), iy = Mathf.FloorToInt(sy);
                if (ix < 0 || iy < 0 || ix >= source.Width - 1 || iy >= source.Height - 1) continue;
                float fx = sx - ix, fy = sy - iy;
                float value = Mathf.Lerp(Mathf.Lerp(source.A[iy * source.Width + ix], source.A[iy * source.Width + ix + 1], fx),
                                         Mathf.Lerp(source.A[(iy + 1) * source.Width + ix], source.A[(iy + 1) * source.Width + ix + 1], fx), fy);
                int ti = ty * target.Width + tx;
                if (value > target.A[ti]) target.A[ti] = value;
            }
    }

    // ------------------------------------------------------------------ scorch marks
    // rgb = glowing cracks (white; the shader tints and cools them), alpha = soot.

    private static void Scorches(List<string> paths)
    {
        const int size = 512;
        var centre = new Vector2(size * 0.5f, size * 0.5f);

        // Bolt impact: jagged cracks radiating from the centre.
        var cracks = new ArenaRaster(size, size);
        var random = new System.Random(4711);
        for (int i = 0; i < 11; i++)
        {
            float angle = (i * 360f / 11f + (float)random.NextDouble() * 22f) * Mathf.Deg2Rad;
            float length = size * Mathf.Lerp(0.2f, 0.42f, (float)random.NextDouble());
            Crack(cracks, random, centre, angle, length, 4.5f, 2);
        }
        cracks.Dot(centre, size * 0.035f, size * 0.06f);
        FinishScorch(cracks, 0.42f, 21);
        Save(cracks, "T_Scorch", paths);

        // Lightning strike: a Lichtenberg figure, thin branches forking again and again.
        var fern = new ArenaRaster(size, size);
        random = new System.Random(1337);
        for (int i = 0; i < 7; i++)
        {
            float angle = (i * 360f / 7f + (float)random.NextDouble() * 30f) * Mathf.Deg2Rad;
            Crack(fern, random, centre, angle, size * 0.44f, 3.8f, 4);
        }
        fern.Dot(centre, size * 0.025f, size * 0.05f);
        FinishScorch(fern, 0.36f, 33);
        Save(fern, "T_Lichtenberg", paths);
    }

    private static void Crack(ArenaRaster raster, System.Random random, Vector2 from, float angle, float length,
                              float width, int forks)
    {
        const float step = 9f;
        Vector2 p = from;
        float travelled = 0f;
        while (travelled < length)
        {
            angle += ((float)random.NextDouble() - 0.5f) * 0.9f;
            Vector2 q = p + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * step;
            float k = 1f - travelled / length;                     // thinner and dimmer toward the end
            raster.Line(p, q, Mathf.Max(1.2f, width * k), 3f + 5f * k, 0.35f + 0.65f * k);
            if (forks > 0 && random.NextDouble() < 0.11)
                Crack(raster, random, q, angle + (random.NextDouble() < 0.5 ? 0.7f : -0.7f), (length - travelled) * 0.6f,
                      width * k * 0.75f, forks - 1);
            p = q;
            travelled += step;
        }
    }

    /// <summary>Moves the stroke art into rgb and paints a soot blob with a noisy edge into alpha.</summary>
    private static void FinishScorch(ArenaRaster raster, float sootRadius, int seed)
    {
        int size = raster.Width;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                float line = raster.A[i];
                float r = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f));
                float n = ArenaRaster.Fbm(u, v, 6, 4, seed);
                float soot = Mathf.Clamp01((sootRadius - r + (n - 0.5f) * 0.22f) / 0.16f);
                soot = Mathf.Clamp01(soot * soot * 0.85f + line * 0.6f);
                // Fade to nothing at the border, whatever the noise says.
                soot *= Mathf.Clamp01((0.5f - r) * 12f);
                raster.R[i] = raster.G[i] = raster.B[i] = line * Mathf.Clamp01((0.5f - r) * 12f);
                raster.A[i] = soot;
            }
    }

    // ------------------------------------------------------------------ lens dirt and environment

    private static void LensDirt(List<string> paths)
    {
        const int w = 512, h = 288;
        var dirt = new ArenaRaster(w, h);
        var random = new System.Random(99);
        var spots = new List<Vector4>();
        for (int i = 0; i < 70; i++)
            spots.Add(new Vector4((float)random.NextDouble(), (float)random.NextDouble(),
                                  Mathf.Lerp(0.012f, 0.07f, Mathf.Pow((float)random.NextDouble(), 2f)),
                                  Mathf.Lerp(0.15f, 0.7f, (float)random.NextDouble())));
        dirt.Shade((u, v) =>
        {
            float value = 0f;
            float aspect = (float)w / h;
            foreach (Vector4 s in spots)
            {
                float dx = (u - s.x) * aspect, dy = v - s.y;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / s.z;
                if (d >= 1f) continue;
                // A disc with a slightly brighter rim, like dust on a lens out of focus.
                value += s.w * Mathf.Clamp01((1f - d) * 6f) * (0.55f + 0.45f * d * d);
            }
            float smudge = ArenaRaster.Fbm(u, v * 0.5625f, 5, 4, 71);
            value = value * 0.55f + Mathf.Clamp01(smudge - 0.45f) * 0.5f;
            // More dirt toward the corners.
            float corner = Mathf.Clamp01(((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2.2f);
            value *= 0.35f + corner;
            value = Mathf.Clamp01(value);
            return new Color(value * 0.92f, value * 0.96f, value, 1f);
        });
        dirt.Blur(1.5f);
        Save(dirt, "T_LensDirt", paths);
    }

    /// <summary>
    /// The reflection environment as a 256x128 lat-long HDR picture: near-black, a cold lobe where the
    /// windows are (+z, 20 degrees up) and two warm lobes where the braziers and candles are (to the sides).
    /// </summary>
    private static void Environment(List<string> paths)
    {
        const int w = 256, h = 128;
        var env = new ArenaRaster(w, h);
        Color baseColor = Srgb(0x05070B).linear;
        Color cold = Srgb(0x9DB8FF).linear * 3f;
        Color warm = Srgb(0xFF9A3D).linear * 0.8f;
        Vector3 coldDir = Direction(0f, 20f);
        Vector3 warmA = Direction(75f, 5f), warmB = Direction(-75f, 5f);
        env.Shade((u, v) =>
        {
            // Unity's lat-long layout: u = 0.5 looks along +z, v = 1 is straight up.
            float azimuth = (u - 0.5f) * 360f, elevation = (v - 0.5f) * 180f;
            Vector3 d = Direction(azimuth, elevation);
            Color c = baseColor;
            c += cold * Lobe(d, coldDir, 14f);
            c += warm * (Lobe(d, warmA, 25f) + Lobe(d, warmB, 25f));
            // A faint cool sheen from below the horizon upward keeps metals from going dead black.
            c += Srgb(0x111C33).linear * 0.6f * Mathf.Clamp01(0.5f + d.y);
            c.a = 1f;
            return c;
        });
        Save(env, "EnvCube", paths, true);
    }

    private static Vector3 Direction(float azimuthDegrees, float elevationDegrees)
    {
        float a = azimuthDegrees * Mathf.Deg2Rad, e = elevationDegrees * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
    }

    private static float Lobe(Vector3 d, Vector3 axis, float radiusDegrees)
    {
        float angle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d, axis), -1f, 1f)) * Mathf.Rad2Deg;
        float x = angle / radiusDegrees;
        return Mathf.Exp(-x * x);
    }

    private static Color Srgb(int rgb)
    {
        return ArenaEditorUtil.Hex(rgb);
    }
}
