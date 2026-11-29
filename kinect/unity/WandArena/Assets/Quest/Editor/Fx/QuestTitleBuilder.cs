using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using WandArena;
using WandQuest;

/// <summary>
/// The title screen's effects (QuestTitleFx): everything the title shows except the castle.
///   Assets()   import settings of the title's meshes and fonts (Assets/Quest/Art/Fx/Title: TitleLetters.obj and
///              TitleSubtitle.obj, made in Blender by TitleLetters.blender.py from IM Fell English SC / Italic, OFL),
///              the stars' mesh, the materials (Assets/Quest/Materials/Fx/Title) and the title's two volume
///              profiles (Assets/Quest/Settings/Fx/Title)
///   Build(q)   the scene objects under FX/QuestFx/Title, all switched off until TitleShown, and the
///              -quest-title-demo reel (QuestTitleFxDemo)
/// Called from QuestSceneBuilder.Fx.cs, after QuestFxBuilder (so the quest's warm-up list leaves the title out:
/// the title is on screen from the first frame, and off for good once the quest starts).
/// </summary>
public static partial class QuestTitleBuilder
{
    public static string ArtFolder => QuestPaths.Folder("Art", "Fx") + "/Title";
    public static string MaterialFolder => QuestPaths.Folder("Materials", "Fx") + "/Title";
    public static string MeshFolder => QuestPaths.Folder("Meshes", "Fx") + "/Title";
    public static string SettingsFolder => QuestPaths.Folder("Settings", "Fx") + "/Title";

    public static string LettersPath => ArtFolder + "/TitleLetters.obj";
    public static string SubtitlePath => ArtFolder + "/TitleSubtitle.obj";
    public static string TitleFontPath => ArtFolder + "/IMFeENsc28P.ttf";
    public static string ItalicFontPath => ArtFolder + "/IMFeENit28P.ttf";
    public static string StarsPath => MeshFolder + "/QTitleStars.asset";
    /// <summary>The HUD's icon atlas (GAMEPLAY's QuestGestureIcons paints it; layout QuestHudAtlas: 4 x 4 cells, the gestures in the top row).</summary>
    public static string IconsPath => QuestPaths.Folder("Textures", "Gameplay") + "/T_QGestureIcons.png";
    private static readonly Rect CircleIconUv = new Rect(0.25f, 0.75f, 0.25f, 0.25f);      // cell 1: the circle gesture

    /// <summary>
    /// The cloud deck's top (world y) under the castle, from LEVEL (coord file, 22 Nov: "TOP at y = -18; no clouds
    /// above -6 near the castle"). The billows (QuestTitleBuilder.Sky.cs) rise and fall about it, and the mist lies on it.
    /// </summary>
    public const float DeckTop = -18f;

    /// <summary>
    /// The four nodes' colours, each its gesture's spell (decision 48, one gesture, one spell): top the thrust (Ignite),
    /// right the circle (Shield's silver-white), bottom the zigzag (Disintegration), left the swipe up (Levitation's blue).
    /// </summary>
    private static readonly int[] RuneHex = { 0xFF9A45, 0xE8EEF8 /* Shield, circle */, 0xB98CFF, 0x9FD0FF /* Levitation, swipe up */ };
    private const int CircleHex = 0xC9A8FF;      // design C's lines

    // The look development's view when the level has no title pose: from near the yard's ruined parapet over the
    // range (the level tour's "yard-edge" shot): x, z, yaw, pitch; the eye at the yard station's height.
    private static readonly Vector4 FallbackView = new Vector4(12.6f, 95.5f, 72f, -1f);

    // ------------------------------------------------------------------ assets

    public static void Assets()
    {
        ArenaEditorUtil.EnsureFolder(MaterialFolder);
        ArenaEditorUtil.EnsureFolder(MeshFolder);
        ArenaEditorUtil.EnsureFolder(SettingsFolder);
        ModelSettings(LettersPath);
        ModelSettings(SubtitlePath);
        FontSettings(TitleFontPath);
        FontSettings(ItalicFontPath);
        ArenaEditorUtil.SaveAsset(StarsMesh(), StarsPath);

        Texture2D noise = ArenaMaterialGen.Generated("T_Noise");
        Mesh lettersMesh = LoadMesh(LettersPath), subtitleMesh = LoadMesh(SubtitlePath);

        Material letters = Create("M_QTitleLetters", "QuestTitleLetters");
        letters.SetTexture("_NoiseTex", noise);
        letters.SetVector("_Extent", Extent(lettersMesh));
        EditorUtility.SetDirty(letters);

        // The subtitle: quieter (darker face, less glow, a fainter sweep), the same silver.
        Material subtitle = Create("M_QTitleSubtitle", "QuestTitleLetters");
        subtitle.SetTexture("_NoiseTex", noise);
        subtitle.SetVector("_Extent", Extent(subtitleMesh));
        subtitle.SetFloat("_Exposure", 0.62f);
        subtitle.SetColor("_RimColor", new Color(0.22f, 0.3f, 0.6f, 1f));
        subtitle.SetColor("_SweepColor", new Color(0.5f, 0.55f, 0.7f, 1f));
        subtitle.SetColor("_Top", ArenaEditorUtil.Hex(0xE8ECFA));
        subtitle.SetColor("_Mid", ArenaEditorUtil.Hex(0xC9D2F0));
        subtitle.SetColor("_Low", ArenaEditorUtil.Hex(0xA9B4DA));
        subtitle.SetColor("_Foot", ArenaEditorUtil.Hex(0x8E9AC6));
        EditorUtility.SetDirty(subtitle);

        Material runes = Create("M_QTitleRunes", "QuestTitleRunes");
        runes.SetTexture("_IconTex", ArenaEditorUtil.Load<Texture2D>(IconsPath));
        runes.SetTexture("_NoiseTex", noise);
        runes.SetTexture("_RuneTex", ArenaMaterialGen.Generated("T_RuneRingB"));
        runes.SetColor("_Color", ArenaEditorUtil.HexHdr(CircleHex, 1.6f));
        runes.SetColor("_TraceColor", ArenaEditorUtil.HexHdr(0xEFE6FF, 4.6f));
        for (int i = 0; i < 4; i++) runes.SetColor("_Rune" + i, ArenaEditorUtil.HexHdr(RuneHex[i], 2.4f));
        EditorUtility.SetDirty(runes);

        Create("M_QTitleStars", "QuestTitleStars");
        Material moon = Create("M_QTitleMoon", "QuestTitleMoon");
        moon.SetTexture("_NoiseTex", noise);
        moon.SetVector("_Card", new Vector4(QuestTitleFx.MoonGlowHalfDegrees, 1.8f, 0.4f, 0.022f));
        moon.SetColor("_Color", ArenaEditorUtil.HexHdr(0x8FA2DA, 0.5f));
        moon.SetColor("_RayColor", ArenaEditorUtil.HexHdr(0x9FB2E8, 0.32f));
        EditorUtility.SetDirty(moon);

        Additive("M_QTitleGlow", "T_Glow", ArenaEditorUtil.HexHdr(0x6F86E6, 0.09f), 0f, 0f);
        Additive("M_QTitleFlash", "T_Glow", Color.white, 0f, 0f);
        Additive("M_QTitleShock", "T_Ring", Color.white, 0f, 0f);
        Additive("M_QTitleSpark", "T_Spark", new Color(4.5f, 4.5f, 4.5f, 1f), 0f, 0f);
        Additive("M_QTitleMote", "T_Glow", new Color(3f, 3f, 3f, 1f), 0f, 0.3f);
        Additive("M_QTitleDust", "T_Glow", new Color(1.8f, 1.8f, 1.8f, 1f), 0f, 0.6f);
        Additive("M_QTitleGlint", "T_Star", new Color(2.6f, 2.6f, 2.6f, 1f), 0f, 0.6f);
        Additive("M_QTitleStreak", "T_Streak", new Color(1.7f, 1.8f, 2.2f, 1f), 0f, 0.5f);

        SkyAssets();
        PrologueAssets();
        Profiles();
        AssetDatabase.SaveAssets();
        Debug.Log(string.Format(CultureInfo.InvariantCulture, "[QuestTitleBuilder] title assets: letters {0} triangles, subtitle {1}, {2} stars",
                                lettersMesh.triangles.Length / 3, subtitleMesh.triangles.Length / 3, StarCount));
    }

    private static void ModelSettings(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null) throw new System.InvalidOperationException("[QuestTitleBuilder] No model importer for " + path);
        bool changed = !importer.isReadable || importer.importNormals != ModelImporterNormals.Import
                       || importer.materialImportMode != ModelImporterMaterialImportMode.None || importer.importAnimation
                       || importer.meshCompression != ModelImporterMeshCompression.Off || importer.globalScale != 1f;
        if (!changed) return;
        importer.isReadable = true;                 // the builder samples points on the letters' face (the motes)
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.None;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.importAnimation = false;
        importer.importBlendShapes = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.meshCompression = ModelImporterMeshCompression.Off;
        importer.globalScale = 1f;
        importer.SaveAndReimport();
    }

    private static void FontSettings(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as TrueTypeFontImporter;
        if (importer == null) throw new System.InvalidOperationException("[QuestTitleBuilder] No font importer for " + path);
        if (importer.fontTextureCase == FontTextureCase.Dynamic && importer.includeFontData) return;
        importer.fontTextureCase = FontTextureCase.Dynamic;
        importer.includeFontData = true;
        importer.SaveAndReimport();
    }

    public static Mesh LoadMesh(string path)
    {
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            if (o is Mesh m) return m;
        throw new System.IO.FileNotFoundException("[QuestTitleBuilder] No mesh in " + path);
    }

    private static Vector4 Extent(Mesh mesh)
    {
        Bounds b = mesh.bounds;
        return new Vector4(b.min.x, b.max.x, b.min.y, b.max.y);
    }

    public static Material Load(string name) => ArenaEditorUtil.Load<Material>(MaterialFolder + "/" + name + ".mat");

    private static Material Create(string name, string shaderFile)
    {
        var shader = ArenaEditorUtil.Load<Shader>(QuestFxAssets.ShaderFolder + "/" + shaderFile + ".shader");
        return ArenaEditorUtil.SaveAsset(new Material(shader) { name = name }, MaterialFolder + "/" + name + ".mat");
    }

    private static Material Additive(string name, string texture, Color tint, float softFade, float nearFade)
    {
        var shader = Shader.Find("Arena/FX/Additive");
        if (shader == null) throw new System.InvalidOperationException("[QuestTitleBuilder] Shader not found: Arena/FX/Additive");
        Material m = ArenaEditorUtil.SaveAsset(new Material(shader) { name = name }, MaterialFolder + "/" + name + ".mat");
        m.SetTexture("_MainTex", ArenaMaterialGen.Generated(texture));
        m.SetColor("_Color", tint);
        m.SetFloat("_SoftFade", softFade);
        m.SetFloat("_NearFade", nearFade);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ the stars' mesh

    private const int StarCount = 340;

    /// <summary>
    /// The twinkling stars (Quest/TitleStars): a quad per star whose corners all lie on the star's direction, uv the
    /// corner (-1..1), uv2 (size in degrees, phase, brightness, warmth). Over the upper half of the sky, denser
    /// overhead; most are faint, a few bright. A fixed seed: the same sky on every build.
    /// </summary>
    private static Mesh StarsMesh()
    {
        var random = new System.Random(20261122);
        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        var stars = new List<Vector4>();
        var triangles = new List<int>();
        Vector2[] corners = { new Vector2(-1f, -1f), new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(1f, -1f) };
        for (int i = 0; i < StarCount; i++)
        {
            float azimuth = (float)random.NextDouble() * Mathf.PI * 2f;
            float elevation = Mathf.Asin(Mathf.Lerp(0.04f, 1f, Mathf.Pow((float)random.NextDouble(), 0.8f)));
            var dir = new Vector3(Mathf.Cos(elevation) * Mathf.Sin(azimuth), Mathf.Sin(elevation), Mathf.Cos(elevation) * Mathf.Cos(azimuth));
            float bright = Mathf.Pow((float)random.NextDouble(), 3.2f);
            float size = Mathf.Lerp(0.09f, 0.3f, bright) * Mathf.Lerp(0.9f, 1.15f, (float)random.NextDouble());
            var star = new Vector4(size, (float)random.NextDouble(), Mathf.Lerp(0.18f, 1.25f, bright), (float)random.NextDouble());
            int first = vertices.Count;
            foreach (Vector2 corner in corners)
            {
                vertices.Add(dir);
                uvs.Add(corner);
                stars.Add(star);
            }
            triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
        }
        var mesh = new Mesh { name = "QTitleStars" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetUVs(1, stars);
        mesh.SetTriangles(triangles, 0);
        // The vertices are directions; the shader puts them _Radius away from the object (on the camera).
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 40f);
        return mesh;
    }

    // ------------------------------------------------------------------ post

    /// <summary>
    /// V_QTitleLook: the title's grade over the arena's base grade (priority 8: above LEVEL's grades, below the
    /// spell pulses at 10): more bloom so the silver edges, the moon and the runes glow, a deeper vignette, a touch of
    /// contrast. V_QTitleFlare: the burst's flash (bloom and exposure up).
    /// </summary>
    private static void Profiles()
    {
        VolumeProfile look = NewProfile("V_QTitleLook");
        Bloom bloom = Add<Bloom>(look);
        bloom.intensity.Override(1.5f);
        bloom.threshold.Override(0.8f);
        bloom.scatter.Override(0.78f);
        bloom.tint.Override(ArenaEditorUtil.Hex(0xD6E2FF));
        Vignette vignette = Add<Vignette>(look);
        vignette.intensity.Override(0.46f);
        vignette.smoothness.Override(0.52f);
        vignette.color.Override(ArenaEditorUtil.Hex(0x02040A));
        // A deeper, cooler night with more contrast: the shadows sink toward blue-black, the moonlit snow and silver stay
        // cold and bright, and what is warm (the castle's windows, the lanterns) stands out against it.
        ColorAdjustments grade = Add<ColorAdjustments>(look);
        grade.contrast.Override(30f);
        grade.postExposure.Override(0.05f);
        grade.saturation.Override(14f);
        WhiteBalance white = Add<WhiteBalance>(look);
        white.temperature.Override(-14f);
        white.tint.Override(3f);
        ShadowsMidtonesHighlights smh = Add<ShadowsMidtonesHighlights>(look);
        smh.shadows.Override(new Vector4(0.86f, 0.93f, 1.16f, -0.07f));
        smh.midtones.Override(new Vector4(0.97f, 0.99f, 1.04f, 0f));
        smh.highlights.Override(new Vector4(1.02f, 1.0f, 0.98f, 0.02f));
        SplitToning split = Add<SplitToning>(look);
        split.shadows.Override(ArenaEditorUtil.Hex(0x1E3D6E));
        split.highlights.Override(ArenaEditorUtil.Hex(0xF2C99E));
        split.balance.Override(-50f);       // (URP: t = luminance + balance) only the brightest take the warm toning
        FilmGrain grain = Add<FilmGrain>(look);
        grain.intensity.Override(0.12f);
        EditorUtility.SetDirty(look);

        VolumeProfile flare = NewProfile("V_QTitleFlare");
        Bloom flash = Add<Bloom>(flare);
        flash.intensity.Override(2.1f);
        flash.scatter.Override(0.8f);
        ColorAdjustments exposure = Add<ColorAdjustments>(flare);
        exposure.postExposure.Override(0.2f);
        EditorUtility.SetDirty(flare);
    }

    private static VolumeProfile NewProfile(string name)
    {
        string path = SettingsFolder + "/" + name + ".asset";
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
        }
        foreach (VolumeComponent old in profile.components.ToArray())
            if (old != null) Object.DestroyImmediate(old, true);
        profile.components.Clear();
        return profile;
    }

    private static T Add<T>(VolumeProfile profile) where T : VolumeComponent
    {
        T component = profile.Add<T>(false);
        component.name = typeof(T).Name;
        component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(component, profile);
        return component;
    }

    // ------------------------------------------------------------------ the scene

    public static void Build(QuestBuildContext q)
    {
        ArenaSceneBuilder.Context c = q.arena;
        QuestLevel level = q.level;
        GameObject rootObject = ArenaSceneBuilder.Child("Title", q.fxRoot);
        var fx = rootObject.AddComponent<QuestTitleFx>();
        fx.level = level;
        fx.viewCamera = c.mainCamera;
        // The first-person wand leaves the picture from the start to TitleEnded (the WandRig itself keeps running).
        fx.wandTip = c.wandTip;
        fx.wandRibbon = c.ribbon;
        GameObject content = ArenaSceneBuilder.Child("Content", rootObject.transform);
        fx.content = content;
        Transform root = content.transform;

        // ---- the pose for look development when the level has none (the yard's parapet)
        if (level.titlePose == null)
        {
            float eye = level.stations.Length > 8 && level.stations[8] != null ? level.stations[8].position.y : 7.6f;
            Transform pose = ArenaSceneBuilder.Child("FallbackPose", rootObject.transform, new Vector3(FallbackView.x, eye, FallbackView.y)).transform;
            pose.rotation = Quaternion.Euler(-FallbackView.w, FallbackView.z, 0f);
            fx.fallbackPose = pose;
        }

        Letters(fx, root);
        Circle(fx, root);
        Sky(q, fx, root);
        Particles(fx, root);
        Prompts(fx, root);

        // ---- the grade (on the title's root: QuestTitleFx sets the weights and switches them off after the title)
        fx.look = Volume(rootObject.transform, "TitleLook", "V_QTitleLook", 8f);
        fx.flare = Volume(rootObject.transform, "TitleFlare", "V_QTitleFlare", 9f);
        content.SetActive(false);

        Demo(q, fx, rootObject.transform);
        Debug.Log(string.Format(CultureInfo.InvariantCulture,
            "[QuestTitleBuilder] the title: letters + subtitle ({0} + {1} mote points), rune circle, the clouds ({2} pass over the picture, billows about y {3:0}, " +
            "{4} strides), moon glow and rays on {5}, {6} stars, prompts; laid out for {7}",
            fx.letterPoints.Length, fx.subtitlePoints.Length, fx.clouds.Length, DeckTop, QuestTitleFx.CloudSteps,
            fx.moonDisc != null ? PathOf(fx.moonDisc) : "the moon light's direction", StarCount,
            level.titlePose != null ? "level.titlePose " + PathOf(level.titlePose) : "the fallback view (no level.titlePose yet)"));
    }

    private static string PathOf(Transform t)
    {
        string path = t.name;
        for (Transform p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
        return path;
    }

    private static void Letters(QuestTitleFx fx, Transform root)
    {
        Mesh lettersMesh = LoadMesh(LettersPath), subtitleMesh = LoadMesh(SubtitlePath);
        fx.letters = ArenaSceneBuilder.MeshObject("Letters", root, lettersMesh, ArenaLayers.Props, ShadowCastingMode.Off, Load("M_QTitleLetters"));
        fx.letters.receiveShadows = false;
        fx.letters.reflectionProbeUsage = ReflectionProbeUsage.Off;
        fx.subtitle = ArenaSceneBuilder.MeshObject("Subtitle", root, subtitleMesh, ArenaLayers.Props, ShadowCastingMode.Off, Load("M_QTitleSubtitle"));
        fx.subtitle.receiveShadows = false;
        fx.subtitle.reflectionProbeUsage = ReflectionProbeUsage.Off;
        fx.lettersExtent = Extent(lettersMesh);
        fx.subtitleExtent = Extent(subtitleMesh);
        fx.letterPoints = FacePoints(lettersMesh, 1400, 11);
        fx.subtitlePoints = FacePoints(subtitleMesh, 360, 12);
        fx.lettersGlow = ArenaSceneBuilder.Card("LettersGlow", root, Vector3.zero, Quaternion.identity, Vector2.one, Load("M_QTitleGlow"), ArenaLayers.FXNoReflect);

        // The OBJ importer mirrors x (OBJ is right-handed): the mesh was written so that the text reads along +x
        // after it. Check it: the leftmost point of "The Spell of the Crystals" is the T's crossbar, in the upper
        // half (mirrored, it would be the last s's lower curve, in the lower half).
        Vector3 leftmost = Vector3.zero;
        float leftmostX = float.MaxValue;
        foreach (Vector3 v in lettersMesh.vertices) if (v.x < leftmostX) { leftmostX = v.x; leftmost = v; }
        if (leftmost.y < 0f) Debug.LogWarning("[QuestTitleBuilder] TitleLetters.obj reads mirrored (its leftmost point is not the T's crossbar): check the OBJ import's axes");
    }

    /// <summary>Points spread evenly over the letters' face (triangles facing -z), sorted by x (QuestTitleFx's motes).</summary>
    private static Vector3[] FacePoints(Mesh mesh, int count, int seed)
    {
        Vector3[] v = mesh.vertices;
        Vector3[] n = mesh.normals;
        int[] t = mesh.triangles;
        var faces = new List<int>();
        var cumulative = new List<float>();
        float total = 0f;
        for (int i = 0; i < t.Length; i += 3)
        {
            Vector3 normal = n.Length == v.Length ? (n[t[i]] + n[t[i + 1]] + n[t[i + 2]]).normalized : Vector3.back;
            if (normal.z > -0.8f) continue;
            total += Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).magnitude * 0.5f;
            faces.Add(i);
            cumulative.Add(total);
        }
        var points = new List<Vector3>();
        if (faces.Count == 0) return points.ToArray();
        var random = new System.Random(seed);
        for (int k = 0; k < count; k++)
        {
            float pick = (float)random.NextDouble() * total;
            int index = cumulative.BinarySearch(pick);
            if (index < 0) index = ~index;
            index = Mathf.Clamp(index, 0, faces.Count - 1);
            int i = faces[index];
            float a = (float)random.NextDouble(), b = (float)random.NextDouble();
            if (a + b > 1f) { a = 1f - a; b = 1f - b; }
            points.Add(v[t[i]] + (v[t[i + 1]] - v[t[i]]) * a + (v[t[i + 2]] - v[t[i]]) * b);
        }
        points.Sort((p, r) => p.x.CompareTo(r.x));
        return points.ToArray();
    }

    private static void Circle(QuestTitleFx fx, Transform root)
    {
        fx.circle = ArenaSceneBuilder.Card("RuneCircle", root, Vector3.zero, Quaternion.identity, Vector2.one, Load("M_QTitleRunes"), ArenaLayers.FXNoReflect);
        fx.circle.enabled = false;
        fx.flash = ArenaSceneBuilder.Card("Flash", root, Vector3.zero, Quaternion.identity, Vector2.one, Load("M_QTitleFlash"), ArenaLayers.FXNoReflect);
        fx.flash.enabled = false;
        fx.shockwave = ArenaSceneBuilder.Card("Shockwave", root, Vector3.zero, Quaternion.identity, Vector2.one, Load("M_QTitleShock"), ArenaLayers.FXNoReflect);
        fx.shockwave.enabled = false;
        fx.runeColors = new Color[4];
        for (int i = 0; i < 4; i++) fx.runeColors[i] = ArenaEditorUtil.Hex(RuneHex[i]);
    }

    private static void Sky(QuestBuildContext q, QuestTitleFx fx, Transform root)
    {
        QuestLevel level = q.level;
        Transform sky = ArenaSceneBuilder.Child("Sky", root).transform;
        fx.sky = sky;
        fx.stars = ArenaSceneBuilder.MeshObject("Stars", sky, ArenaEditorUtil.Load<Mesh>(StarsPath), ArenaLayers.FXNoReflect, ShadowCastingMode.Off, Load("M_QTitleStars"));
        fx.stars.receiveShadows = false;
        float half = Mathf.Tan(QuestTitleFx.MoonGlowHalfDegrees * Mathf.Deg2Rad) * QuestTitleFx.MoonGlowDistance * 2f;
        fx.moonGlow = ArenaSceneBuilder.Card("MoonGlow", root, Vector3.zero, Quaternion.identity, new Vector2(half, half), Load("M_QTitleMoon"), ArenaLayers.FXNoReflect);

        // LEVEL's moon disc: the title's (under castleExterior) if there is one, else the yard's.
        fx.moonDisc = Find(level.castleExterior != null ? level.castleExterior.transform : null, "MoonDisc") ?? Find(q.levelRoot, "MoonDisc");

        // The clouds: lower round the crag (castleExterior's "Crag"; its whole bounds also hold the far range and
        // the sky), else round a point just past the end of the dive, else under the view of the title pose.
        Transform pose = level.titlePose != null ? level.titlePose : fx.fallbackPose;
        Vector3 centre = pose != null ? pose.position + Vector3.ProjectOnPlane(pose.forward, Vector3.up).normalized * 150f : Vector3.zero;
        if (level.titleDive != null && level.titleDive.Length > 0 && level.titleDive[level.titleDive.Length - 1] != null)
            centre = level.titleDive[level.titleDive.Length - 1].position + Vector3.forward * 40f;
        Transform crag = Find(level.castleExterior != null ? level.castleExterior.transform : null, "Crag");
        Bounds cragBounds = new Bounds(centre, new Vector3(60f, 80f, 100f));
        if (crag != null && Bounds(crag, out Bounds b)) { cragBounds = b; centre = new Vector3(b.center.x, DeckTop, b.center.z); }
        Clouds(fx, root, pose, centre, Mathf.Max(cragBounds.extents.x, cragBounds.extents.z));
        Prologue(q, fx, root, pose, centre);
    }

    /// <summary>
    /// Wisps of cloud round the crag's foot, a little above the deck: big soft puffs (the arena's smoke atlas) in a
    /// flat ring, turning slowly round the crag, so the castle rises out of the clouds instead of standing on a sheet.
    /// </summary>
    private static void Wisps(QuestTitleFx fx, Transform parent, Vector3 centre, float cragRadius)
    {
        ParticleSystem wisps = ArenaSceneBuilder.Particles("Wisps", parent, Load("M_QTitleWisp"), 40, 0f, 0f, 0.85f, 1.2f,
                                                           ArenaSceneBuilder.Fade(0.25f, 0.7f), true, ArenaLayers.FXNoReflect);
        wisps.transform.position = centre;
        ParticleSystem.MainModule main = wisps.main;
        main.loop = true;
        main.prewarm = true;
        main.duration = 60f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(45f, 70f);
        main.startSize = new ParticleSystem.MinMaxCurve(24f, 56f);
        main.startRotation = 0f;            // upright: the puffs' baked normals are lit as the camera sees them
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, 0.6f), new Color(1f, 1f, 1f, 1f));
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        ParticleSystem.EmissionModule emission = wisps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0.55f;
        ParticleSystem.ShapeModule shape = wisps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = cragRadius * 1.15f;
        shape.radiusThickness = 0.6f;
        shape.scale = new Vector3(1f, 0.14f, 1f);
        ParticleSystem.VelocityOverLifetimeModule orbit = wisps.velocityOverLifetime;
        orbit.enabled = true;
        orbit.space = ParticleSystemSimulationSpace.Local;
        orbit.orbitalX = 0f;
        orbit.orbitalY = 0.012f;
        orbit.orbitalZ = 0f;
        // x, y and z in one curve mode (two constants): mixed modes make Unity skip them and warn every frame.
        orbit.y = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
        orbit.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        orbit.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        var renderer = wisps.GetComponent<ParticleSystemRenderer>();
        renderer.maxParticleSize = 3f;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        fx.wisps = wisps;
    }

    private static Transform Find(Transform parent, string name)
    {
        if (parent == null) return null;
        foreach (Transform t in parent.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    /// <summary>The world bounds of every mesh under 'root' (from the meshes, so it works on inactive objects).</summary>
    private static bool Bounds(Transform root, out Bounds bounds)
    {
        bounds = new Bounds();
        bool any = false;
        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null) continue;
            Bounds local = filter.sharedMesh.bounds;
            Matrix4x4 m = filter.transform.localToWorldMatrix;
            for (int k = 0; k < 8; k++)
            {
                var corner = new Vector3((k & 1) == 0 ? local.min.x : local.max.x, (k & 2) == 0 ? local.min.y : local.max.y, (k & 4) == 0 ? local.min.z : local.max.z);
                Vector3 p = m.MultiplyPoint3x4(corner);
                if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                else bounds.Encapsulate(p);
            }
        }
        return any;
    }

    private static void Particles(QuestTitleFx fx, Transform root)
    {
        Transform parent = ArenaSceneBuilder.Child("Particles", root).transform;

        // ---- moon dust: drifting slowly through a box in front of the title camera, always some in the air
        GameObject dustObject = ArenaSceneBuilder.Child("Dust", parent, Vector3.zero, ArenaLayers.FXNoReflect);
        var dust = dustObject.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = dust.main;
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.duration = 10f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 11f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.075f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.78f, 0.85f, 1f, 1f), new Color(1f, 0.97f, 0.92f, 1f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 320;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        ParticleSystem.EmissionModule emission = dust.emission;
        emission.rateOverTime = 26f;
        ParticleSystem.ShapeModule shape = dust.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(34f, 18f, 26f);
        ParticleSystem.VelocityOverLifetimeModule drift = dust.velocityOverLifetime;
        drift.enabled = true;
        drift.space = ParticleSystemSimulationSpace.World;
        drift.x = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
        drift.y = new ParticleSystem.MinMaxCurve(-0.12f, 0.02f);
        drift.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
        ParticleSystem.NoiseModule noise = dust.noise;
        noise.enabled = true;
        noise.strength = 0.18f;
        noise.frequency = 0.25f;
        noise.scrollSpeed = 0.1f;
        noise.quality = ParticleSystemNoiseQuality.Low;
        ParticleSystem.ColorOverLifetimeModule fade = dust.colorOverLifetime;
        fade.enabled = true;
        fade.color = Twinkle();
        Renderer(dust, Load("M_QTitleDust"));
        fx.dust = dust;

        // ---- glints in the dust: a few star-shaped sparkles that come and go
        GameObject glintObject = ArenaSceneBuilder.Child("Glints", dustObject.transform, Vector3.zero, ArenaLayers.FXNoReflect);
        var glints = glintObject.AddComponent<ParticleSystem>();
        main = glints.main;
        main.loop = true;
        main.prewarm = true;
        main.duration = 5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 0.5f);
        main.startColor = new Color(0.85f, 0.9f, 1f, 1f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 40;
        emission = glints.emission;
        emission.rateOverTime = 14f;
        shape = glints.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(30f, 16f, 22f);
        ParticleSystem.SizeOverLifetimeModule size = glints.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.35f, 1f), new Keyframe(1f, 0f)));
        fade = glints.colorOverLifetime;
        fade.enabled = true;
        fade.color = ArenaSceneBuilder.Fade(0.3f, 0.5f);
        Renderer(glints, Load("M_QTitleGlint"));

        // ---- the burst's sparks: streaks of light (Emit only)
        ParticleSystem sparks = ArenaSceneBuilder.Particles("Sparks", parent, Load("M_QTitleSpark"), 300, 0.35f, 1.6f, 1f, 0.1f,
                                                            ArenaSceneBuilder.Fade(0f, 0.55f), false, ArenaLayers.FXNoReflect);
        var sparkRenderer = sparks.GetComponent<ParticleSystemRenderer>();
        sparkRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        sparkRenderer.velocityScale = 0.05f;
        sparkRenderer.lengthScale = 1.5f;
        fx.sparks = sparks;

        // ---- the motes the letters dissolve into (Emit only): they rise, swirl and fade
        ParticleSystem motes = ArenaSceneBuilder.Particles("Motes", parent, Load("M_QTitleMote"), 900, -0.06f, 0.7f, 1f, 0.25f,
                                                           ArenaSceneBuilder.Fade(0.06f, 0.45f), false, ArenaLayers.FXNoReflect);
        noise = motes.noise;
        noise.enabled = true;
        noise.strength = 0.6f;
        noise.frequency = 0.6f;
        noise.scrollSpeed = 0.4f;
        noise.quality = ParticleSystemNoiseQuality.Low;
        fx.motes = motes;

        // ---- the dive's speed streaks: on a rig that follows the camera, local space, emitted by QuestTitleFx
        GameObject rig = ArenaSceneBuilder.Child("StreakRig", root);
        fx.streakRig = rig.transform;
        GameObject streakObject = ArenaSceneBuilder.Child("Streaks", rig.transform, Vector3.zero, ArenaLayers.FXNoReflect);
        var streaks = streakObject.AddComponent<ParticleSystem>();
        main = streaks.main;
        main.loop = true;
        main.playOnAwake = true;
        main.duration = 5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(40f, 70f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.82f, 1f, 0.6f), new Color(0.95f, 0.95f, 1f, 0.9f));
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.maxParticles = 160;
        emission = streaks.emission;
        emission.rateOverTime = 0f;
        // A ring round the view's axis, 30 m ahead, flying back toward the camera (the cone points backwards).
        streakObject.transform.localPosition = new Vector3(0f, 0f, 34f);
        streakObject.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        shape = streaks.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 4f;
        shape.radius = 9f;
        shape.radiusThickness = 0.55f;
        shape.length = 1f;
        fade = streaks.colorOverLifetime;
        fade.enabled = true;
        fade.color = ArenaSceneBuilder.Fade(0.25f, 0.6f);
        ParticleSystemRenderer streakRenderer = Renderer(streaks, Load("M_QTitleStreak"));
        streakRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        streakRenderer.velocityScale = 0.022f;
        streakRenderer.lengthScale = 2f;
        fx.streaks = streaks;
    }

    /// <summary>Fades in, flickers a little through its life (a soft twinkle), fades out.</summary>
    private static Gradient Twinkle()
    {
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.45f, 0.35f), new GradientAlphaKey(1f, 0.5f),
                    new GradientAlphaKey(0.55f, 0.7f), new GradientAlphaKey(0.9f, 0.82f), new GradientAlphaKey(0f, 1f) });
        return gradient;
    }

    private static ParticleSystemRenderer Renderer(ParticleSystem ps, Material material)
    {
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return renderer;
    }

    // ------------------------------------------------------------------ the prompts

    private static void Prompts(QuestTitleFx fx, Transform root)
    {
        Canvas canvas = ArenaSceneBuilder.OverlayCanvas("TitlePrompts", 40);
        canvas.transform.SetParent(root, false);
        var group = canvas.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;
        fx.prompts = group;
        Font font = ArenaEditorUtil.Load<Font>(TitleFontPath);
        Texture2D icons = ArenaEditorUtil.Load<Texture2D>(IconsPath);
        fx.idlePrompt = Prompt(canvas.transform, "Idle", font, icons, "Step into the circle · draw a circle with your wand", 27);
        fx.readyPrompt = Prompt(canvas.transform, "Ready", font, icons, "Draw the circle", 33);
    }

    /// <summary>One line at the foot of the screen: the circle gesture's icon and the words, centred together.</summary>
    private static CanvasGroup Prompt(Transform parent, string name, Font font, Texture2D icons, string words, int size)
    {
        RectTransform row = ArenaSceneBuilder.UiRect(name, parent, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(1100f, 48f));
        var group = row.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;
        var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.spacing = 14f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        RectTransform iconRect = ArenaSceneBuilder.UiRect("Icon", row, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(34f, 34f));
        var icon = iconRect.gameObject.AddComponent<RawImage>();
        icon.texture = icons;
        icon.uvRect = CircleIconUv;
        icon.color = ArenaEditorUtil.Hex(RuneHex[1]);     // the circle's node on the ring (decision 48: not Levitation's blue)
        icon.raycastTarget = false;
        var iconSize = iconRect.gameObject.AddComponent<LayoutElement>();
        iconSize.preferredWidth = iconSize.preferredHeight = size + 8f;
        Glow(iconRect.gameObject, new Color(0.85f, 0.9f, 1f, 0.4f));

        Text text = ArenaSceneBuilder.UiText("Words", row, font, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 48f),
                                             size, ArenaEditorUtil.Hex(0xE7ECFF), TextAnchor.MiddleCenter, words);
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        var fitter = text.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        Glow(text.gameObject, new Color(0.5f, 0.6f, 1f, 0.32f));
        return group;
    }

    /// <summary>A soft cold glow round a UI element (an outline in the mockup's text-shadow colour) under its shadow.</summary>
    private static void Glow(GameObject element, Color color)
    {
        var outline = element.AddComponent<Outline>();
        outline.effectColor = color;
        outline.effectDistance = new Vector2(1.6f, -1.6f);
        outline.useGraphicAlpha = true;
    }

    // ------------------------------------------------------------------ post and the demo

    private static Volume Volume(Transform parent, string name, string profile, float priority)
    {
        var volume = ArenaSceneBuilder.Child(name, parent).AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = priority;
        volume.weight = 0f;
        volume.sharedProfile = ArenaEditorUtil.Load<VolumeProfile>(SettingsFolder + "/" + profile + ".asset");
        volume.enabled = false;
        return volume;
    }

    private static void Demo(QuestBuildContext q, QuestTitleFx fx, Transform parent)
    {
        GameObject demoObject = ArenaSceneBuilder.Child("TitleDemo", parent);
        var demo = demoObject.AddComponent<QuestTitleFxDemo>();
        demo.level = q.level;
        demo.titleFx = fx;
        demo.cameraRig = q.arena.cameraRig;
        demo.viewCamera = q.arena.mainCamera;
        demo.gameplay = q.gameplayRoot != null ? q.gameplayRoot.gameObject : null;
        demo.hud = q.arena.hudCanvas != null ? q.arena.hudCanvas.gameObject : null;
        demo.wand = q.arena.wandRig != null ? q.arena.wandRig.gameObject : null;
        demo.music = ArenaSceneBuilder.Source("Music", demoObject.transform, 0f);
        demo.music.loop = true;
        demo.voice = ArenaSceneBuilder.Source("Voice", demoObject.transform, 0f);

        // The demo's own fade to black (the quest's fade belongs to the gameplay, which the demo switches off).
        Canvas canvas = ArenaSceneBuilder.OverlayCanvas("TitleDemoFade", 95);
        canvas.transform.SetParent(demoObject.transform, false);
        RectTransform rect = ArenaSceneBuilder.UiRect("Black", canvas.transform, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var black = rect.gameObject.AddComponent<Image>();
        black.color = new Color(0f, 0f, 0f, 0f);
        black.raycastTarget = false;
        demo.black = black;
        demo.fadeCanvas = canvas.gameObject;
        canvas.gameObject.SetActive(false);
        demo.customPose = ArenaSceneBuilder.Child("CustomPose", demoObject.transform).transform;
    }
}
