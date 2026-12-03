using UnityEditor;
using UnityEngine;

// Act III's own materials (QUEST-SPEC-ACTS-2-3.md 8.3): the night sky (the dome's stars and cloud, the moon's disc
// and its halo), the dawn's sky card in the cave's roof, old bone, and the final crystal before FX lights it.
// Only existing shaders (Arena/FX/Additive, URP Lit): no new variant for the warm-up or the D3D11 compile.
public static partial class QuestLevelMaterials
{
    static partial void Act3Materials()
    {
        Texture2D stars = SkyTexture();
        Material sky = Additive("M_QSky", stars, new Color(1f, 1f, 1f, 1f), 0f);
        sky.SetFloat("_NearFade", 0f);
        Additive("M_QMoon", MoonTexture(), ArenaEditorUtil.HexHdr(0xE4ECFF, 2.4f), 0f);
        Additive("M_QMoonHalo", ArenaMaterialGen.Generated("T_Glow"), ArenaEditorUtil.HexHdr(0x7F98D0, 0.32f), 0f);
        // The sky in the roof's opening (polish, 22 Nov). At night a faint cold blue with a few stars (M_QDawnSkyNight on
        // DawnSkyNight, always on). DawnSky holds the dawn's full colour as FX's QuestDawnFx expects ("LEVEL's sky card
        // holds the dawn's full colour (built off): from nothing up to it"): built switched off, FX switches it on at
        // the dawn and raises it from nothing; a pale gold sky with a sun-warmed side and a torn edge of cloud, kept
        // under white so it never burns to a flat blob (it was T_Glow in night blue, which FX then only scaled).
        Additive("M_QDawnSky", DawnSkyTexture(), ArenaEditorUtil.HexHdr(0xFFE8C8, 1.25f), 0f);
        Additive("M_QDawnSkyNight", NightOpeningTexture(), ArenaEditorUtil.HexHdr(0xFFFFFF, 1f), 0f);
        // Old bone: pale ivory, dry, little shine (URP Lit: the material is the colour; polish, 22 Nov: was 0xC2B79F, 0.28).
        Plain("M_QBone", 0xC8BFA8, 0f, 0.2f);
        // The final crystal, dark: the dragon fed on its light. A breath of cold light deep in it so it reads in the dark.
        Material crystal = Plain("M_QFinalCrystal", 0x1A2030, 0f, 0.93f);
        crystal.SetColor("_EmissionColor", ArenaEditorUtil.HexHdr(0x3A6A8A, 0.16f));
        crystal.EnableKeyword("_EMISSION");
        crystal.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(crystal);
        VistaMaterials();
    }

    // The open yard's materials (LEVEL / VISTA, QuestLevelMaterials.Vista.cs; a partial method).
    static partial void VistaMaterials();

    /// <summary>
    /// The night sky's texture (1024 x 512, tiled four times round and twice up the dome): a faint field of high,
    /// thin cloud (the gradient's colour shows through it) and about 1500 stars, most of them faint, a few bright,
    /// some blue-white, some warm. Saved beside the level's other generated textures.
    /// </summary>
    private static Texture2D SkyTexture()
    {
        const int w = 1024, h = 512;
        var pixels = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                // Tileable cloud: noise on a torus (x wraps; y wraps too: the texture repeats up the dome).
                float u = x / (float)w * Mathf.PI * 2f, v = y / (float)h * Mathf.PI * 2f;
                var p = new Vector3(Mathf.Cos(u) * 1.6f, Mathf.Sin(u) * 1.6f, Mathf.Cos(v) * 0.8f + Mathf.Sin(v) * 0.8f);
                float cloud = QuestSurface.Fbm(p * 1.3f + new Vector3(3f, 7f, 1f), 5, 211);
                float band = Mathf.Clamp01((cloud - 0.42f) * 2.2f);
                float level = 0.22f + band * 0.2f;
                pixels[y * w + x] = new Color(level, level, level * 1.04f, 1f);
            }
        var random = new System.Random(213);
        for (int i = 0; i < 1500; i++)
        {
            float sx = (float)random.NextDouble() * w, sy = (float)random.NextDouble() * h;
            float r = (float)random.NextDouble();
            float bright = 0.25f + 1.6f * Mathf.Pow(r, 7f);
            float radius = 0.55f + 0.7f * Mathf.Pow(r, 6f);
            double hue = random.NextDouble();
            Color tint = hue < 0.2 ? new Color(0.8f, 0.88f, 1f) : hue > 0.9 ? new Color(1f, 0.88f, 0.72f) : Color.white;
            int reach = Mathf.CeilToInt(radius * 2.5f);
            for (int dy = -reach; dy <= reach; dy++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    int px = ((int)sx + dx + w) % w, py = ((int)sy + dy + h) % h;
                    float ddx = px + 0.5f - sx, ddy = py + 0.5f - sy;
                    if (ddx > w * 0.5f) ddx -= w; if (ddx < -w * 0.5f) ddx += w;
                    if (ddy > h * 0.5f) ddy -= h; if (ddy < -h * 0.5f) ddy += h;
                    float g = Mathf.Exp(-(ddx * ddx + ddy * ddy) / (radius * radius));
                    pixels[py * w + px] += tint * (bright * g);
                }
        }
        for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color(Mathf.Min(pixels[i].r, 1f), Mathf.Min(pixels[i].g, 1f), Mathf.Min(pixels[i].b, 1f), 1f);
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "T_QSkyNight", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        texture.SetPixels(pixels);
        texture.Apply(false, false);
        return ArenaEditorUtil.SaveAsset(texture, QuestLevelTextures.Folder + "/T_QSkyNight.asset");
    }

    /// <summary>The moon's disc (256 x 256): a full moon, darker toward its limb, with its grey seas, on black with a soft edge.</summary>
    private static Texture2D MoonTexture()
    {
        const int n = 256;
        var pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v) / 0.84f;
                float disc = 1f - Mathf.Clamp01((r - 0.985f) / 0.03f);
                float limb = Mathf.Sqrt(Mathf.Max(0f, 1f - r * r * 0.82f));
                float seas = QuestSurface.Fbm(new Vector3(u * 2.4f + 5f, v * 2.4f + 1f, 0.5f), 4, 217);
                float shade = limb * Mathf.Lerp(1f, 0.62f, Mathf.Clamp01((seas - 0.47f) * 3.5f));
                float c = Mathf.Clamp01(shade * disc);
                byte b = (byte)Mathf.RoundToInt(c * 255f);
                pixels[y * n + x] = new Color32(b, b, b, (byte)Mathf.RoundToInt(disc * 255f));
            }
        var texture = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "T_QMoon", wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels32(pixels);
        texture.Apply(true, false);
        return ArenaEditorUtil.SaveAsset(texture, QuestLevelTextures.Folder + "/T_QMoon.asset");
    }

    /// <summary>
    /// The dawn's sky seen up the cave's chimney (256 x 256, alpha the round opening): pale gold, warmest on the sun's
    /// side, paler toward the other, a torn edge of lilac-grey cloud with gold rims across it; peak under 1.
    /// </summary>
    private static Texture2D DawnSkyTexture()
    {
        const int n = 256;
        var pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                float r = new Vector2(u - 0.5f, v - 0.5f).magnitude * 2f;
                float mask = 1f - Mathf.Clamp01((r - 0.78f) / 0.2f);
                float t = Mathf.Clamp01((v - 0.08f) / 0.9f);
                Color c = Color.Lerp(new Color(1f, 0.74f, 0.44f), new Color(0.82f, 0.86f, 0.96f), t * t * (3f - 2f * t)) * (0.62f + 0.3f * (1f - r * 0.6f));
                float sun = Mathf.Exp(-(Mathf.Pow(u - 0.34f, 2f) + Mathf.Pow(v - 0.22f, 2f)) / 0.03f);
                c += new Color(0.3f, 0.22f, 0.1f) * sun;
                float cloud = QuestSurface.Fbm(new Vector3(u * 3.2f, v * 5.5f, 0.7f), 5, 921);
                float body = Mathf.Clamp01((cloud - 0.5f) / 0.12f);
                float rim = Mathf.Clamp01(1f - Mathf.Abs(cloud - 0.52f) / 0.035f);
                c = Color.Lerp(c, new Color(0.5f, 0.42f, 0.46f) * (0.8f + 0.4f * (1f - t)), body * 0.75f) + new Color(0.35f, 0.24f, 0.1f) * (rim * (1f - t * 0.6f));
                pixels[y * n + x] = new Color32((byte)Mathf.Clamp(c.r * 255f, 0, 255), (byte)Mathf.Clamp(c.g * 255f, 0, 255), (byte)Mathf.Clamp(c.b * 255f, 0, 255),
                                                (byte)Mathf.RoundToInt(mask * 255f));
            }
        var texture = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "T_QDawnSky", wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels32(pixels);
        texture.Apply(true, false);
        return ArenaEditorUtil.SaveAsset(texture, QuestLevelTextures.Folder + "/T_QDawnSky.asset");
    }

    /// <summary>The night sky up the chimney (128 x 128, alpha the round opening): deep moonlit blue, a few stars.</summary>
    private static Texture2D NightOpeningTexture()
    {
        const int n = 128;
        var pixels = new Color[n * n];
        var random = new System.Random(923);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                float r = new Vector2(u - 0.5f, v - 0.5f).magnitude * 2f;
                pixels[y * n + x] = new Color(0.1f, 0.14f, 0.26f) * (0.75f + 0.35f * (1f - r));
                pixels[y * n + x].a = 1f - Mathf.Clamp01((r - 0.78f) / 0.2f);
            }
        for (int i = 0; i < 26; i++)
        {
            int sx = random.Next(n), sy = random.Next(n);
            float b = 0.35f + 0.65f * (float)random.NextDouble();
            Color p = pixels[sy * n + sx];
            pixels[sy * n + sx] = new Color(Mathf.Min(1f, p.r + 0.8f * b), Mathf.Min(1f, p.g + 0.85f * b), Mathf.Min(1f, p.b + 0.9f * b), p.a);
        }
        var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "T_QDawnSkyNight", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        texture.SetPixels(pixels);
        texture.Apply(false, false);
        return ArenaEditorUtil.SaveAsset(texture, QuestLevelTextures.Folder + "/T_QDawnSkyNight.asset");
    }
}
