using UnityEditor;
using UnityEngine;
using L = QuestLevelLayout;

// The open yard's materials (a team decision of 21 Nov 2026; QUEST-SPEC-ACTS-2-3.md 5.0, 8.3): the far ridges and
// the cloud sea wear the level's own shader with no photo (the meshes' vertex colours are their colour, the yard's
// moon lights them); the sky's band round the horizon holds the painted far ranges. The sky is drawn before every
// solid thing (queue 1000, it writes no depth), the moon's disc and halo right after it, so whatever stands in the
// view hides them at any distance. Only existing shaders (Quest/Surface, Arena/FX/Additive): no new variant.
public static partial class QuestLevelMaterials
{
    public const int SkyQueue = 1000;

    static partial void VistaMaterials()
    {
        // The ridges: the cave rock's normal map laid on from above (12.5 m a tile), so crags and gullies catch the moon.
        Material rock = VistaSurface("M_QVistaRock", 0.16f, 0.15f, 0f);
        rock.SetTexture("_BumpMap", QuestLevelTextures.Normal("rock_face_03"));
        rock.SetFloat("_BumpScale", 1.6f);
        rock.SetFloat("_DetailScale", 4f);
        rock.SetFloat("_DetailStrength", 0.5f);
        EditorUtility.SetDirty(rock);
        VistaSurface("M_QVistaCloud", 0.04f, 0.08f, 0.45f);
        Material band = Additive("M_QVistaSky", VistaBandTexture(), Color.white, 0f);
        band.renderQueue = SkyQueue;
        EditorUtility.SetDirty(band);
        foreach ((string name, int queue) in new[] { ("M_QSky", SkyQueue), ("M_QMoonHalo", SkyQueue + 1), ("M_QMoon", SkyQueue + 2) })
        {
            Material m = Load(name);
            if (m == null) continue;
            m.renderQueue = queue;
            if (name == "M_QSky") m.SetFloat("_SoftFade", 0f);
            EditorUtility.SetDirty(m);
        }
    }

    /// <summary>Quest/Surface without a photo: white base, flat normal, a slow macro variation; the vertex colour is the colour.</summary>
    private static Material VistaSurface(string name, float smoothness, float macroContrast, float vertexOcclusion)
    {
        Material m = Create(name, "Quest/Surface");
        m.SetTexture("_NoiseTex", ArenaMaterialGen.Generated("T_Noise"));
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Brightness", 1f);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_BumpScale", 0f);
        m.SetFloat("_MacroScale", 38f);
        m.SetFloat("_MacroContrast", macroContrast);
        m.SetColor("_MacroTint", new Color(0.88f, 0.94f, 1f));
        m.SetFloat("_VertexOcclusion", vertexOcclusion);
        m.SetFloat("_DetailScale", 0f);
        m.SetFloat("_DetailStrength", 0f);
        m.SetFloat("_Cavity", 0f);
        m.SetFloat("_EnvironmentReflections", 0f);
        m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ the sky's band: the painted far ranges

    private static float Wrap180(float a) => Mathf.Repeat(a + 180f, 360f) - 180f;

    /// <summary>A row of peaks round the whole horizon (periodic in azimuth), 0..1, ridged and sharpened.</summary>
    private static float BandPeaks(float az, float features, int seed, float sharp)
    {
        float rad = az * Mathf.Deg2Rad, k = features / (2f * Mathf.PI);
        var p = new Vector3(Mathf.Cos(rad) * k, Mathf.Sin(rad) * k, seed * 0.173f);
        float ridged = 1f - Mathf.Abs(2f * QuestSurface.Fbm(p, 5, seed) - 1f);
        return Mathf.Pow(ridged, sharp);
    }

    /// <summary>
    /// The band round the horizon (4096 x 640, L.VistaBandLow .. VistaBandHigh degrees, one panorama round from +z
    /// toward +x): the moonlit sky and a few faint stars above; the great range (GreatRange, polish of 22 Nov: the
    /// farthest and tallest peaks, rendered from a height field, up to ~29 degrees on the open side); two painted
    /// ranges in front of it, the farthest palest, their moon-side flanks and snowfields catching the light, their
    /// feet dissolving in a glowing mist; below the horizon the cloud sea's far reaches, its billows finer toward the
    /// horizon, brighter toward the seen moon. The open side (east of the yard, azimuth 20 .. 140) has the high,
    /// jagged ranges; elsewhere they are low.
    /// </summary>
    private static Texture2D VistaBandTexture()
    {
        const int w = 4096, h = 640;
        float lowEl = L.VistaBandLow, highEl = L.VistaBandHigh;
        Vector3 moon = L.MoonFrom;
        float moonAz = Mathf.Atan2(moon.x, moon.z) * Mathf.Rad2Deg;           // the key light: the flanks it lights
        Vector3 seenMoon = L.MoonSkyDir;
        float seenAz = Mathf.Atan2(seenMoon.x, seenMoon.z) * Mathf.Rad2Deg;   // the disc in the sky: the cloud's sheen
        var giant = new Color[w * h];
        var giantCover = new float[w * h];
        GreatRange(w, h, lowEl, highEl, giant, giantCover);
        Vector3 Dir(float az, float el)
        {
            float a = az * Mathf.Deg2Rad, e = el * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
        }

        // Per column: the two ranges' crests (degrees) and how much each flank faces the moon.
        var crest1 = new float[w];
        var crest2 = new float[w];
        var open = new float[w];
        for (int i = 0; i < w; i++)
        {
            float az = (i + 0.5f) / w * 360f;
            float o = Mathf.Clamp01((az - 12f) / 18f) * Mathf.Clamp01((150f - az) / 22f);
            open[i] = o * o * (3f - 2f * o);
            // Distant ranges are broad: peaks several times wider than they are high, with a fine serration on top.
            // On the open side the farthest range stands high behind the real ridges (a third, palest layer).
            crest1[i] = 1.1f + (0.9f + 6.5f * open[i]) * BandPeaks(az, 30f, 851, 1.25f) + (0.45f + 0.8f * open[i]) * BandPeaks(az, 95f, 853, 1.4f) + 0.12f * BandPeaks(az, 300f, 854, 1f);
            crest2[i] = 0.3f + (0.6f + 3.4f * open[i]) * BandPeaks(az + 7f, 22f, 855, 1.5f) + 0.35f * BandPeaks(az, 80f, 857, 1.3f) + 0.1f * BandPeaks(az, 260f, 858, 1f);
        }
        float Lit(float[] crest, int i, float az)
        {
            float slope = (crest[(i + 1) % w] - crest[(i - 1 + w) % w]) / (2f * 360f / w);      // degrees up per degree round
            float side = Mathf.Sign(Wrap180(moonAz - az));                                     // +1: the moon is to the right
            return Mathf.Clamp01(0.45f - side * slope * 0.9f);
        }

        // A few faint stars above the ranges (the dome's own stars take over higher up).
        var stars = new Color[w * h];
        var random = new System.Random(859);
        for (int s = 0; s < 3400; s++)
        {
            float sx = (float)random.NextDouble() * w, sy = (float)random.NextDouble() * h;
            float el = Mathf.Lerp(lowEl, highEl, sy / h);
            float fade = Mathf.Clamp01((el - 3f) / 9f);
            if (fade <= 0f) continue;
            float rr = (float)random.NextDouble();
            float bright = (0.18f + 1.1f * Mathf.Pow(rr, 7f)) * fade;
            float radius = 0.5f + 0.6f * Mathf.Pow(rr, 6f);
            int reach = Mathf.CeilToInt(radius * 2.5f);
            for (int dy = -reach; dy <= reach; dy++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    int px = ((int)sx + dx + w) % w, py = (int)sy + dy;
                    if (py < 0 || py >= h) continue;
                    float ddx = px + 0.5f - sx, ddy = py + 0.5f - sy;
                    if (ddx > w * 0.5f) ddx -= w; if (ddx < -w * 0.5f) ddx += w;
                    float g = Mathf.Exp(-(ddx * ddx + ddy * ddy) / (radius * radius));
                    stars[py * w + px] += new Color(0.9f, 0.94f, 1f) * (bright * g);
                }
        }

        var pixels = new Color32[w * h];
        var cloudLow = new Color(0.07f, 0.09f, 0.135f);
        for (int i = 0; i < w; i++)
        {
            float az = (i + 0.5f) / w * 360f;
            float rad = az * Mathf.Deg2Rad;
            Color horizonSky = L.VistaSkyTint(Dir(az, 0.5f));
            float lit1 = Lit(crest1, i, az), lit2 = Lit(crest2, i, az);
            float towardMoon = Mathf.Pow(Mathf.Max(0f, Mathf.Cos((az - seenAz) * Mathf.Deg2Rad)), 2f);
            for (int j = 0; j < h; j++)
            {
                float el = Mathf.Lerp(lowEl, highEl, (j + 0.5f) / h);
                Color c;
                if (el >= 0f)
                {
                    c = L.VistaSkyTint(Dir(az, el)) + stars[j * w + i];
                    // Long thin wisps of high cloud, faintly moonlit (brighter toward the moon), low over the range.
                    float wispBand = Mathf.Clamp01((el - 3f) / 4f) * Mathf.Clamp01((22f - el) / 8f);
                    if (wispBand > 0f)
                    {
                        var q = new Vector3(Mathf.Cos(rad) * 60f, Mathf.Sin(rad) * 60f, el * 0.55f);
                        float wisp = Mathf.Clamp01((QuestSurface.Fbm(q * 0.35f + new Vector3(0f, 0f, QuestSurface.Fbm(q * 0.12f, 2, 867) * 3f), 4, 869) - 0.56f) * 4f);
                        c = Color.Lerp(c, c * 1.25f + new Color(0.03f, 0.036f, 0.048f) * (0.4f + 0.6f * towardMoon), wisp * wispBand * 0.8f);
                    }
                    // The great range behind everything (GreatRange).
                    float cover = giantCover[j * w + i];
                    if (cover > 0f) c = Color.Lerp(c, giant[j * w + i], cover);
                    // The farthest painted range: hazy, only a little darker than the sky, its snow faintly lit.
                    if (el < crest1[i])
                    {
                        float depth = crest1[i] - el;
                        float streak = QuestSurface.Fbm(new Vector3(Mathf.Cos(rad) * 140f, Mathf.Sin(rad) * 140f, el * 0.9f), 3, 861);
                        float snow = Mathf.Clamp01(1f - depth / (1.4f + 1.6f * streak)) * Mathf.Clamp01(0.4f + streak);
                        Color rock = horizonSky * 0.80f;
                        Color white = horizonSky * Mathf.Lerp(0.98f, 1.32f, lit1) + new Color(0.02f, 0.025f, 0.03f) * lit1;
                        c = Color.Lerp(rock, white, snow * (0.35f + 0.65f * lit1));
                    }
                    // The nearer painted range: darker rock, brighter snow on the moon's side.
                    if (el < crest2[i])
                    {
                        float depth = crest2[i] - el;
                        float streak = QuestSurface.Fbm(new Vector3(Mathf.Cos(rad) * 210f, Mathf.Sin(rad) * 210f, el * 1.3f), 3, 863);
                        float snow = Mathf.Clamp01(1f - depth / (0.9f + 1.8f * streak)) * Mathf.Clamp01(0.25f + streak * 1.2f);
                        Color rock = horizonSky * 0.6f;
                        Color white = horizonSky * Mathf.Lerp(0.9f, 1.55f, lit2) + new Color(0.03f, 0.035f, 0.045f) * lit2;
                        c = Color.Lerp(rock, white, snow * (0.3f + 0.7f * lit2));
                    }
                    // The ranges' feet dissolve in a glowing mist over the cloud.
                    float mist = Mathf.Exp(-Mathf.Pow((el - 0.15f) / 0.75f, 2f));
                    c = Color.Lerp(c, horizonSky * 1.12f + new Color(0.01f, 0.012f, 0.016f) * towardMoon, mist * 0.75f);
                }
                else
                {
                    // The cloud sea's far reaches: billows finer toward the horizon (perspective), pale on top.
                    float distance = 1f / Mathf.Tan(Mathf.Max(-el, 0.12f) * Mathf.Deg2Rad);
                    float scale = Mathf.Min(distance, 60f);
                    var p = new Vector3(Mathf.Cos(rad) * (6f + scale * 1.6f), Mathf.Sin(rad) * (6f + scale * 1.6f), scale * 0.9f);
                    float billow = QuestSurface.Fbm(p * 0.35f, 4, 865);
                    float contrast = 1f / (1f + scale * 0.05f);
                    float down = Mathf.Clamp01(-el / 10f);
                    c = Color.Lerp(horizonSky * 1.08f, cloudLow, Mathf.Pow(down, 0.7f));
                    c *= 1f + (billow - 0.5f) * 0.9f * contrast;
                    c += new Color(0.045f, 0.052f, 0.066f) * towardMoon * (1f - down * 0.6f);
                    float mist = Mathf.Exp(-Mathf.Pow((el + 0.1f) / 0.6f, 2f));
                    c = Color.Lerp(c, horizonSky * 1.12f, mist * 0.6f);
                }
                pixels[j * w + i] = new Color32((byte)Mathf.Clamp(c.r * 255f, 0, 255), (byte)Mathf.Clamp(c.g * 255f, 0, 255), (byte)Mathf.Clamp(c.b * 255f, 0, 255), 255);
            }
        }
        var texture = new Texture2D(w, h, TextureFormat.RGB24, false)
        {
            name = "T_QVistaBand", wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, anisoLevel = 2,
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, false);
        return ArenaEditorUtil.SaveAsset(texture, QuestLevelTextures.Folder + "/T_QVistaBand.asset");
    }

    // ------------------------------------------------------------------ the great range (polish, 22 Nov 2026)
    // The critics: from station 8 "the vista is a sliver of two peaks at the right edge", the dragon "circles against
    // empty starry sky". Behind the real ridges (QuestLevelMeshes.Vista.cs) and the two painted ranges stand the
    // greatest peaks, far off and enormous, rendered into the band from a height field (kilometres round the eye):
    // column by column, front to back, each column's horizon rising as nearer ground hides what lies behind it (as a
    // landscape renderer does), every sample lit by the key light (the flanks the real ridges have lit too), snow above
    // a ragged line except on the steepest faces, veiled by distance and by the glow over the cloud sea, a cold rim on
    // the edges next to the seen moon. Two great peaks stand either side of the moon's disc with a saddle under it.

    /// <summary>A great peak of the far range: azimuth (degrees), distance (km), summit (km above the eye), base radius (km), faces.</summary>
    private struct FarPeak
    {
        public float az, distance, top, radius;
        public float[] faceSin, faceCos, faceWidth;
        public FarPeak(float az, float distance, float elevation, float steep, int faces, float turn)
        {
            this.az = az;
            this.distance = distance;
            top = distance * Mathf.Tan(elevation * Mathf.Deg2Rad);
            radius = top / steep;
            faceSin = new float[faces];
            faceCos = new float[faces];
            faceWidth = new float[faces];
            // Face normals spread round; one arête (between two faces) points back at the eye.
            float first = az + 180f + 180f / faces + turn;
            for (int f = 0; f < faces; f++)
            {
                float angle = (first + f * 360f / faces + (QuestSurface.Noise(new Vector3(az, f * 1.7f, 3f), 881) - 0.5f) * 34f) * Mathf.Deg2Rad;
                faceSin[f] = Mathf.Sin(angle);
                faceCos[f] = Mathf.Cos(angle);
                faceWidth[f] = radius * (0.8f + 0.45f * QuestSurface.Noise(new Vector3(az * 0.3f, f * 2.3f, 4f), 883));
            }
        }

        public float Height(float x, float z)
        {
            float a = az * Mathf.Deg2Rad;
            float dx = x - Mathf.Sin(a) * distance, dz = z - Mathf.Cos(a) * distance;
            if (dx * dx + dz * dz > radius * radius * 2.6f) return -9f;
            float worst = 0f;
            for (int f = 0; f < faceSin.Length; f++) worst = Mathf.Max(worst, (dx * faceSin[f] + dz * faceCos[f]) / faceWidth[f]);
            return worst >= 1f ? -9f : top * Mathf.Pow(1f - worst, 1.15f);
        }
    }

    // The seen moon stands at azimuth 50, 20 degrees up (L.MoonSkyAz): a peak either side, a saddle about 14 under it.
    private static FarPeak[] farPeaks;
    private static FarPeak[] FarPeaks => farPeaks ?? (farPeaks = new[]
    {
        new FarPeak(36f, 16f, 27f, 1.25f, 3, 8f),      // left of the moon: right of the gatehouse from station 8
        new FarPeak(67f, 18f, 29f, 1.2f, 4, -12f),     // right of the moon, the tallest: station 9's
        new FarPeak(86f, 22f, 22f, 1.3f, 3, 15f),
        new FarPeak(104f, 21f, 19.5f, 1.25f, 3, -5f),
        new FarPeak(123f, 24f, 15f, 1.2f, 4, 20f),
        new FarPeak(22f, 21f, 20f, 1.3f, 3, -15f),     // behind the gatehouse's right tower
    });

    private static float Step01(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    private static float SoftMax(float a, float b, float k)
    {
        float t = Mathf.Clamp01(0.5f + 0.5f * (a - b) / k);
        return Mathf.Lerp(b, a, t) + k * t * (1f - t);
    }

    /// <summary>Ridged multifractal noise over a warped plane (km), 0..1: sharp crests, smooth valleys.</summary>
    private static float FarRidged(float x, float z)
    {
        float wx = QuestSurface.Fbm(new Vector3(x * 0.09f, 0.3f, z * 0.09f), 2, 885) - 0.5f;
        float wz = QuestSurface.Fbm(new Vector3(x * 0.09f, 5.7f, z * 0.09f), 2, 887) - 0.5f;
        var q = new Vector3(x + wx * 4f, 0f, z + wz * 4f);
        float sum = 0f, norm = 0f, weight = 1f, freq = 0.16f, amp = 1f;
        for (int o = 0; o < 6; o++)
        {
            float n = QuestSurface.Noise(q * freq + new Vector3(o * 17.3f, o * 3.1f, o * 7.9f), 889 + o);
            float ridge = 1f - Mathf.Abs(2f * n - 1f);
            ridge *= ridge * weight;
            weight = Mathf.Clamp01(ridge * 1.8f);
            sum += ridge * amp;
            norm += amp;
            amp *= 0.5f;
            freq *= 2.1f;
        }
        return sum / norm;
    }

    /// <summary>The far range's ground (km above the eye) at (x, z) km from the eye: a long ridged body on the open side and the great peaks.</summary>
    private static float FarHeight(float x, float z)
    {
        float d = Mathf.Sqrt(x * x + z * z);
        float az = Mathf.Atan2(x, z) * Mathf.Rad2Deg;
        float m = FarRidged(x, z);
        float window = Step01(6f, 24f, az) * Step01(146f, 126f, az);
        float shell = Step01(9f, 14f, d) * Step01(38f, 27f, d);
        float h = (0.5f + 3.8f * m) * shell * window - 1.2f;
        foreach (FarPeak k in FarPeaks)
        {
            float p = k.Height(x, z);
            if (p > -1f) h = SoftMax(h, p * (0.9f + 0.28f * (m - 0.3f)), 0.6f);
        }
        float high = Mathf.Clamp01(h / 3f);
        float crag = 1f - Mathf.Abs(2f * QuestSurface.Fbm(new Vector3(x * 1.1f, 0.5f, z * 1.1f), 3, 895) - 1f);
        float fine = 1f - Mathf.Abs(2f * QuestSurface.Fbm(new Vector3(x * 3.4f, 1.5f, z * 3.4f), 2, 903) - 1f);
        return h + ((crag - 0.6f) * 0.8f + (fine - 0.6f) * 0.28f + (m - 0.3f) * 0.8f) * high;
    }

    /// <summary>The far ground's colour at a sample: snow or rock lit by the key light and the sky, veiled by distance and the low glow.</summary>
    private static Color FarShade(float x, float z, float d, float height, float elevation, Vector3 key)
    {
        float eps = Mathf.Max(0.04f, d * 0.003f);
        float gx = (FarHeight(x + eps, z) - FarHeight(x - eps, z)) / (2f * eps);
        float gz = (FarHeight(x, z + eps) - FarHeight(x, z - eps)) / (2f * eps);
        Vector3 n = new Vector3(-gx, 1f, -gz).normalized;
        float slope = Mathf.Acos(Mathf.Clamp(n.y, -1f, 1f)) * Mathf.Rad2Deg;
        float line = 2.1f + (QuestSurface.Fbm(new Vector3(x * 0.25f, 1.1f, z * 0.25f), 3, 897) - 0.5f) * 1.8f;
        float steep = Mathf.Clamp01((slope - 50f) / 12f);
        float streak = QuestSurface.Fbm(new Vector3(x * 1.6f, height * 0.9f, z * 1.6f), 3, 899);
        float bare = Mathf.Clamp01((streak - 0.58f) * 4f);
        float snow = Mathf.Clamp01((height - line) / 0.7f) * (1f - steep) * (1f - bare * 0.75f);
        snow = Mathf.Max(snow, Mathf.Clamp01((height - line - 3.5f) / 1.2f) * (1f - steep * 0.6f));
        Color rock = new Color(0.07f, 0.075f, 0.09f) * (0.8f + 0.4f * QuestSurface.Noise(new Vector3(x * 3f, height * 3f, z * 3f), 901));
        Color white = new Color(0.86f, 0.9f, 0.98f);
        Color albedo = Color.Lerp(rock, white, snow);
        float lambert = Mathf.Max(0f, Vector3.Dot(n, key));
        Color light = new Color(0.66f, 0.75f, 0.95f) * (lambert * 1.0f) + new Color(0.17f, 0.21f, 0.32f) * (0.5f + 0.5f * n.y);
        Color c = albedo * light;
        float e = elevation * Mathf.Deg2Rad, a = Mathf.Atan2(x, z);
        Color sky = L.VistaSkyTint(new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e)));
        float haze = 1f - Mathf.Exp(-d / 24f);
        haze = 1f - (1f - haze) * (1f - 0.75f * Mathf.Exp(-Mathf.Max(0f, elevation) / 2.8f));
        return Color.Lerp(c, sky * 1.08f, haze);
    }

    /// <summary>
    /// Renders the great range into 'color' / 'cover' (row j = elevation lowEl + (j + 0.5) / h of the band), over the
    /// open side's azimuths only; elsewhere the band keeps its low painted ranges.
    /// </summary>
    private static void GreatRange(int w, int h, float lowEl, float highEl, Color[] color, float[] cover)
    {
        Vector3 key = L.MoonFrom, seen = L.MoonSkyDir;
        var moonish = new Color(0.55f, 0.62f, 0.78f);
        const float azFrom = 8f, azTo = 144f, near = 6f, far = 48f;
        const int steps = 520;
        float perRow = (highEl - lowEl) / h;
        int Row(float el) => Mathf.FloorToInt((el - lowEl) / perRow - 0.5f);
        for (int i = 0; i < w; i++)
        {
            float az = (i + 0.5f) / w * 360f;
            if (az < azFrom || az > azTo) continue;
            float a = az * Mathf.Deg2Rad, sx = Mathf.Sin(a), sz = Mathf.Cos(a);
            float horizon = 0f;
            Color last = Color.clear;
            int filled = Row(0f);
            for (int k = 0; k <= steps; k++)
            {
                float d = near * Mathf.Pow(far / near, k / (float)steps);
                float x = sx * d, z = sz * d;
                float height = FarHeight(x, z);
                float el = Mathf.Atan2(height, d) * Mathf.Rad2Deg;
                if (el <= horizon) continue;
                horizon = el;
                int top = Mathf.Min(Row(el), h - 1);
                if (top <= filled) continue;
                last = FarShade(x, z, d, height, el, key);
                for (int j = Mathf.Max(filled + 1, 0); j <= top; j++)
                {
                    color[j * w + i] = last;
                    cover[j * w + i] = 1f;
                }
                filled = top;
            }
            if (filled < 0 || filled >= h - 1) continue;
            // The silhouette: a soft top pixel, and a cold rim where it stands next to the seen moon.
            float topEl = horizon;
            float frac = Mathf.Clamp01((topEl - (lowEl + (filled + 1) * perRow)) / perRow);
            color[(filled + 1) * w + i] = last;
            cover[(filled + 1) * w + i] = frac;
            float e = topEl * Mathf.Deg2Rad;
            var dir = new Vector3(sx * Mathf.Cos(e), Mathf.Sin(e), sz * Mathf.Cos(e));
            float rim = 0.5f * Mathf.Pow(Mathf.Max(0f, Vector3.Dot(dir, seen)), 40f);
            for (int r = 0; r < 3 && filled - r >= 0; r++)
                color[(filled - r) * w + i] += moonish * (rim * (1f - r / 3f));
            color[(filled + 1) * w + i] += moonish * rim;
        }
    }
}
