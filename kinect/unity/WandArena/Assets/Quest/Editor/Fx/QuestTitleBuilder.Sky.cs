using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;

// The title's clouds, the wisps round the crag and the moon's rays (QuestTitleBuilder's sky part):
//   SkyAssets()   the cloud field (T_QTitleCloudField: billows of many sizes as heights, and the mist's veils), the
//                 clouds' material (Quest/TitleClouds: a volume walked through per pixel, see the shader) and the mesh
//                 that covers the picture for it, the puff atlas of the wisps, the wisps' and the rays' materials
//                 (the rays' mesh is made in the scene step: it needs the title pose)
//   Clouds(...)   the clouds' pass, the wisps and the rays
// (23 Nov: the three flat layers read as a sea - a plane with a hard horizon, a pattern that scrolled like waves, a
// sheen under the moon, the crag and the mountains standing in it with a waterline. A lumpy lit surface, tried on
// 22 Nov, read as snow. Now: dark billows with real volume, moonlit on their moon side, in mist.)
public static partial class QuestTitleBuilder
{
    public const string PuffTex = "T_QTitlePuff";
    public const string FieldTex = "T_QTitleCloudField";
    public const string CloudMaterial = "M_QTitleClouds";
    public static string TextureFolder => QuestPaths.Folder("Textures", "Fx") + "/Title";
    public static string RaysPath => MeshFolder + "/QTitleRays.asset";
    public static string CloudScreenPath => MeshFolder + "/QTitleCloudScreen.asset";

    // The clouds' heights (world y). The billows' tops lie between the floor and the ceiling, about DeckTop on the
    // mean away from the castle; round the castle they are lower and flatter (LEVEL's rule: no cloud above
    // CloudNearLimit near the castle).
    private const float CloudFloor = -46f, CloudLarge = 38f, CloudSmall = 18f;
    private const float CloudNearMean = -21f, CloudNearLower = 5f, CloudNearShare = 0.55f;
    private const float CloudNearLimit = -6f;
    private const int CloudFieldSize = 1024;

    private static void SkyAssets()
    {
        ArenaEditorUtil.EnsureFolder(TextureFolder);
        SaveTexture(Puffs(512), PuffTex, TextureWrapMode.Clamp, false);
        ArenaRaster field = CloudField(CloudFieldSize, out float largeMean, out float smallMean);
        SaveTexture(field, FieldTex, TextureWrapMode.Repeat, false);
        ArenaEditorUtil.SaveAsset(CloudScreenMesh(), CloudScreenPath);

        Material clouds = Create(CloudMaterial, "QuestTitleClouds");
        clouds.SetTexture("_FieldTex", LoadTexture(FieldTex));
        // Dark, moonlit: deep blue in the clefts, a muted blue-violet where the moon reaches, silver only at the rims.
        clouds.SetColor("_Lit", ArenaEditorUtil.Hex(0x47568A));
        clouds.SetColor("_Shadow", ArenaEditorUtil.Hex(0x171F3A));
        clouds.SetColor("_Deep", ArenaEditorUtil.Hex(0x070A17));
        // The mist and the far haze: the scene's fog colour, darker (the sky's dome is dark down to the horizon).
        clouds.SetColor("_MistColor", new Color(0.74f, 0.76f, 0.83f, 1f));
        clouds.SetColor("_Edge", ArenaEditorUtil.HexHdr(0xD6E0FF, 0.9f));
        float ceiling = CloudFloor + CloudLarge + CloudSmall;
        clouds.SetVector("_Levels", new Vector4(CloudFloor, CloudLarge, CloudSmall, ceiling));
        // Large billows: a tile of 1500 m (its domes 250, 115 and 48 m across); small ones: a tile of 400 m (57, 19 and 7 m).
        clouds.SetVector("_Scale", new Vector4(1f / 1500f, 1f / 400f, 2.5f, 0.25f));
        clouds.SetVector("_Wind", new Vector4(1.1f, 0.45f, 0.6f, 1.15f));
        clouds.SetVector("_NearShape", new Vector4(CloudNearMean, CloudNearLower, CloudNearShare, 0f));
        clouds.SetVector("_Mist", new Vector4(DeckTop, 10f, 0.0015f, 0.6f));
        clouds.SetVector("_Haze", new Vector4(80f, 0.0005f, 60000f, 0.3f));
        clouds.SetVector("_Far", new Vector4(2600f, 0.0009f, 0.0011f, 0.6f));
        clouds.SetVector("_Light", new Vector4(5f, 45f, 0.2f, 0.4f));
        clouds.SetVector("_Shade", new Vector4(0.06f, 0.7f, -0.1f, 0.15f));
        clouds.SetVector("_Shade2", new Vector4(1.6f, 2f, 0.3f, 0.4f));
        clouds.SetFloat("_Steps", QuestTitleFx.CloudSteps);
        EditorUtility.SetDirty(clouds);
        float mean = CloudFloor + CloudLarge * largeMean + CloudSmall * smallMean * (0.35f + 0.65f * largeMean);
        float nearTop = CloudNearMean - CloudNearLower + (ceiling - CloudNearMean) * CloudNearShare;
        string report = string.Format(CultureInfo.InvariantCulture,
            "[QuestTitleBuilder] the clouds: billows between y {0:0} and {1:0}, {2:0.0} on the mean (the deck's top {3:0}); round the castle at most {4:0.0} (LEVEL's limit {5:0})",
            CloudFloor, ceiling, mean, DeckTop, nearTop, CloudNearLimit);
        if (nearTop > CloudNearLimit) Debug.LogError(report + ": TOO HIGH near the castle");
        else Debug.Log(report);

        Material wisp = Create("M_QTitleWisp", "QuestTitleWisp");
        wisp.SetTexture("_MainTex", LoadTexture(PuffTex));
        wisp.SetFloat("_Opacity", 0f);
        EditorUtility.SetDirty(wisp);

        Material rays = Create("M_QTitleRays", "QuestTitleRays");
        rays.SetTexture("_NoiseTex", ArenaMaterialGen.Generated("T_Noise"));
        EditorUtility.SetDirty(rays);
    }

    private static Texture2D LoadTexture(string name) => ArenaEditorUtil.Load<Texture2D>(TextureFolder + "/" + name + ".png");

    private static void SaveTexture(ArenaRaster raster, string name, TextureWrapMode wrap, bool srgb)
    {
        string path = TextureFolder + "/" + name + ".png";
        raster.Save(path);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = srgb;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = false;
        importer.wrapMode = wrap;
        importer.mipmapEnabled = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.filterMode = FilterMode.Trilinear;
        importer.anisoLevel = 1;            // the puffs face the camera; the cloud field's mips are chosen by the shader
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
    }

    // ------------------------------------------------------------------ textures

    /// <summary>
    /// Four cloud puffs in a 2 x 2 atlas for the wisps: each a cluster of soft spheres, its edge broken by noise.
    /// rg = the puff's surface normal x and y as seen from the front (z toward the viewer), b = thickness, a = alpha.
    /// </summary>
    private static ArenaRaster Puffs(int size)
    {
        var raster = new ArenaRaster(size, size);
        int cell = size / 2;
        var random = new System.Random(4242);
        for (int k = 0; k < 4; k++)
        {
            int ox = (k % 2) * cell, oy = (k / 2) * cell;
            // spheres along a flattened, slightly bent band (wisps are wider than tall)
            int count = 6 + k;
            var spheres = new List<Vector3>();
            for (int s = 0; s < count; s++)
            {
                float t = count == 1 ? 0.5f : s / (float)(count - 1);
                float cx = Mathf.Lerp(0.2f, 0.8f, t) + ((float)random.NextDouble() - 0.5f) * 0.08f;
                float cy = 0.42f + Mathf.Sin(t * Mathf.PI) * 0.1f + ((float)random.NextDouble() - 0.5f) * 0.12f;
                float r = Mathf.Lerp(0.12f, 0.22f, (float)random.NextDouble()) * (0.75f + 0.5f * Mathf.Sin(t * Mathf.PI));
                spheres.Add(new Vector3(cx, cy, r));
            }
            var height = new float[cell * cell];
            for (int y = 0; y < cell; y++)
                for (int x = 0; x < cell; x++)
                {
                    float u = (x + 0.5f) / cell, v = (y + 0.5f) / cell;
                    float hgt = 0f;
                    foreach (Vector3 s in spheres)
                    {
                        float dx = (u - s.x) / s.z, dy = (v - s.y) / s.z;
                        float d2 = dx * dx + dy * dy;
                        if (d2 < 1f) hgt = Mathf.Max(hgt, Mathf.Sqrt(1f - d2) * s.z);
                    }
                    float noise = ArenaRaster.Fbm(u + k * 0.37f, v, 6, 4, 90 + k);
                    height[y * cell + x] = hgt * (0.75f + 0.5f * noise);
                }
            for (int y = 0; y < cell; y++)
                for (int x = 0; x < cell; x++)
                {
                    float hgt = height[y * cell + x];
                    float hx = height[y * cell + Mathf.Min(x + 1, cell - 1)] - height[y * cell + Mathf.Max(x - 1, 0)];
                    float hy = height[Mathf.Min(y + 1, cell - 1) * cell + x] - height[Mathf.Max(y - 1, 0) * cell + x];
                    Vector3 n = new Vector3(-hx * cell * 0.5f, -hy * cell * 0.5f, 1f).normalized;
                    int i = (oy + y) * size + ox + x;
                    float u = (x + 0.5f) / cell, v = (y + 0.5f) / cell;
                    float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    raster.R[i] = n.x * 0.5f + 0.5f;
                    raster.G[i] = n.y * 0.5f + 0.5f;
                    raster.B[i] = Mathf.Clamp01(hgt * 4f);
                    float wispy = ArenaRaster.Fbm(u * 1.7f + k, v * 1.7f, 8, 4, 95 + k);
                    raster.A[i] = Mathf.Clamp01(Mathf.SmoothStep(0f, 1f, hgt * 4.5f) * (0.55f + 0.6f * wispy)) * Mathf.Clamp01(edge * 10f);
                }
        }
        return raster;
    }

    /// <summary>
    /// The cloud field, tiling: r = the large billows' height, g = the small billows' height (both 0..1), b = the
    /// mist's veils, a = 1. A billow is a rounded dome; a field of them is the highest of many domes of one size on a
    /// jittered grid (Domes), and a height is three such fields of falling size, the smaller riding on the larger, so
    /// the tops are rounded heaps with dark clefts between them (not ridges, not ripples). A broad, slow rise and fall
    /// lifts some banks of cloud and opens hollows between them.
    /// </summary>
    private static ArenaRaster CloudField(int size, out float largeMean, out float smallMean)
    {
        var raster = new ArenaRaster(size, size);
        const int cells = 6, cells2 = 7;
        Parallel.For(0, size, y =>
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                // a slow warp, so the domes are not circles
                float wu = (ArenaRaster.Fbm(u, v, 4, 3, 301) - 0.5f) * 0.05f, wv = (ArenaRaster.Fbm(u, v, 4, 3, 302) - 0.5f) * 0.05f;
                float big = Domes(u + wu, v + wv, cells, 11, 0.75f, 1.2f, 0.55f);
                float mid = Domes(u + wu * 0.6f, v + wv * 0.6f, cells * 2 + 1, 23, 0.7f, 1.15f, 0.4f);
                float fine = Domes(u + wu * 0.3f, v + wv * 0.3f, cells * 5 + 1, 37, 0.7f, 1.1f, 0.3f);
                float broad = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((ArenaRaster.Fbm(u, v, 3, 3, 51) - 0.3f) / 0.4f));
                float large = big * 0.5f + mid * 0.32f * (0.35f + 0.65f * big) + fine * 0.18f * (0.3f + 0.7f * big);
                large *= 0.35f + 0.65f * broad;

                float s1 = Domes(u + wu, v + wv, cells2, 71, 0.7f, 1.2f, 0.45f);
                float s2 = Domes(u + wu * 0.5f, v + wv * 0.5f, cells2 * 3, 83, 0.7f, 1.15f, 0.35f);
                float s3 = Domes(u, v, cells2 * 8, 89, 0.7f, 1.1f, 0.3f);
                float s4 = ArenaRaster.Fbm(u, v, cells2 * 12, 3, 97);
                float small = s1 * 0.5f + s2 * 0.3f * (0.4f + 0.6f * s1) + s3 * 0.14f * (0.5f + 0.5f * s2) + s4 * 0.06f;

                // veils: fractal noise bent by itself
                float bend = ArenaRaster.Fbm(u, v, 4, 4, 121);
                float veil = ArenaRaster.Fbm(u + (bend - 0.5f) * 0.35f, v + (bend - 0.5f) * 0.2f, 5, 5, 131);

                int i = y * size + x;
                raster.R[i] = large;
                raster.G[i] = small;
                raster.B[i] = veil;
                raster.A[i] = 1f;
            }
        });
        Stretch(raster.R);
        Stretch(raster.G);
        Stretch(raster.B);
        for (int i = 0; i < raster.B.Length; i++) raster.B[i] = Mathf.Clamp01((raster.B[i] - 0.25f) / 0.6f);
        largeMean = Mean(raster.R);
        smallMean = Mean(raster.G);
        return raster;
    }

    /// <summary>
    /// A tiling field of rounded domes, one per cell of a jittered grid of 'cells' x 'cells': 0 between them, up to 1
    /// at a crown. Each dome has its own radius (radiusFrom..radiusTo cells) and height (heightFrom..1).
    /// </summary>
    private static float Domes(float u, float v, int cells, int seed, float radiusFrom, float radiusTo, float heightFrom)
    {
        float x = u * cells, y = v * cells;
        int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
        float best = 0f;
        for (int j = -2; j <= 2; j++)
            for (int i = -2; i <= 2; i++)
            {
                int gx = cx + i, gy = cy + j;
                int mx = ((gx % cells) + cells) % cells, my = ((gy % cells) + cells) % cells;
                float px = gx + ArenaRaster.Hash(mx, my, seed), py = gy + ArenaRaster.Hash(mx, my, seed + 91);
                float r = Mathf.Lerp(radiusFrom, radiusTo, ArenaRaster.Hash(mx, my, seed + 5));
                float height = Mathf.Lerp(heightFrom, 1f, ArenaRaster.Hash(mx, my, seed + 7));
                float d2 = ((px - x) * (px - x) + (py - y) * (py - y)) / (r * r);
                best = Mathf.Max(best, height * (1f - d2));
            }
        return Mathf.Clamp01(best);
    }

    /// <summary>Stretches the values to the full 0..1 range.</summary>
    private static void Stretch(float[] values)
    {
        float low = float.MaxValue, high = float.MinValue;
        foreach (float value in values) { low = Mathf.Min(low, value); high = Mathf.Max(high, value); }
        float range = Mathf.Max(high - low, 1e-6f);
        for (int i = 0; i < values.Length; i++) values[i] = (values[i] - low) / range;
    }

    private static float Mean(float[] values)
    {
        double sum = 0.0;
        foreach (float value in values) sum += value;
        return (float)(sum / Mathf.Max(values.Length, 1));
    }

    // ------------------------------------------------------------------ meshes

    /// <summary>
    /// The mesh of the clouds' pass: a quad whose corners are the screen's corners (Quest/TitleClouds writes them out
    /// as they are), with bounds so large that it is never culled.
    /// </summary>
    private static Mesh CloudScreenMesh()
    {
        var mesh = new Mesh { name = "QTitleCloudScreen" };
        mesh.SetVertices(new List<Vector3> { new Vector3(-1f, -1f, 0f), new Vector3(-1f, 1f, 0f), new Vector3(1f, 1f, 0f), new Vector3(1f, -1f, 0f) });
        mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 20000f);
        return mesh;
    }

    /// <summary>
    /// The moon's rays: long soft beams parallel to the direction of the moon's disc, standing on the cloud tops round
    /// the castle, so that in the picture they fan out from the moon. A quad each: every corner holds the beam's foot
    /// (position), uv = (across -1..1, along 0..1), uv2 = (length, width, strength, seed); Quest/TitleRays turns it.
    /// </summary>
    private static Mesh RaysMesh(Transform pose, Vector3 crag)
    {
        var random = new System.Random(8080);
        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        var beams = new List<Vector4>();
        var triangles = new List<int>();
        Vector3 forward = Vector3.ProjectOnPlane(pose.forward, Vector3.up).normalized;
        const int count = 11;
        for (int k = 0; k < count; k++)
        {
            float t = k / (float)(count - 1);
            // feet spread over the view, more of them right of the castle (under the moon), none right in front
            float azimuth = Mathf.Lerp(-34f, 46f, Mathf.Pow(t, 0.85f)) + ((float)random.NextDouble() - 0.5f) * 6f;
            float distance = Mathf.Lerp(230f, 720f, (float)random.NextDouble());
            Vector3 foot = pose.position + Quaternion.Euler(0f, azimuth, 0f) * forward * distance;
            foot.y = DeckTop - 2f;
            var beam = new Vector4(Mathf.Lerp(420f, 820f, (float)random.NextDouble()), Mathf.Lerp(16f, 46f, (float)random.NextDouble()),
                                   Mathf.Lerp(0.45f, 1f, (float)random.NextDouble()), (float)random.NextDouble());
            int first = vertices.Count;
            foreach (Vector2 corner in new[] { new Vector2(-1f, 0f), new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) })
            {
                vertices.Add(foot);
                uvs.Add(corner);
                beams.Add(beam);
            }
            triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
        }
        var mesh = new Mesh { name = "QTitleRays" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetUVs(1, beams);
        mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(crag, Vector3.one * 4000f);
        return mesh;
    }

    // ------------------------------------------------------------------ the scene

    private static void Clouds(QuestTitleFx fx, Transform root, Transform pose, Vector3 crag, float cragRadius)
    {
        Transform deck = ArenaSceneBuilder.Child("Clouds", root).transform;
        // Round the castle the billows are lower and flatter: from a little outside the crag, back to their full
        // height a few hundred metres out.
        Material material = Load(CloudMaterial);
        float from = cragRadius + 6f, to = from + 130f;
        material.SetVector("_Near", new Vector4(crag.x, crag.z, from, to));
        material.SetVector("_Glow", new Vector4(0f, 0f, 0f, cragRadius + 110f));
        EditorUtility.SetDirty(material);
        MeshRenderer screen = ArenaSceneBuilder.MeshObject("Deck", deck, ArenaEditorUtil.Load<Mesh>(CloudScreenPath), ArenaLayers.FXNoReflect,
                                                           ShadowCastingMode.Off, material);
        screen.receiveShadows = false;
        screen.reflectionProbeUsage = ReflectionProbeUsage.Off;
        fx.clouds = new[] { screen };
        Debug.Log(string.Format(CultureInfo.InvariantCulture,
            "[QuestTitleBuilder] the clouds round the crag at ({0:0.0}, {1:0.0}), radius {2:0.0} m: lower within {3:0} m, full height from {4:0} m",
            crag.x, crag.z, cragRadius, from, to));
        Wisps(fx, deck, new Vector3(crag.x, DeckTop - 2f, crag.z), cragRadius);

        if (pose != null)
        {
            Mesh rays = RaysMesh(pose, crag);
            fx.rays = ArenaSceneBuilder.MeshObject("Rays", root, ArenaEditorUtil.SaveAsset(rays, RaysPath), ArenaLayers.FXNoReflect,
                                                   ShadowCastingMode.Off, Load("M_QTitleRays"));
            fx.rays.receiveShadows = false;
        }
    }
}
