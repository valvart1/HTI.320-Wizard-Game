using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Rendering.Universal.ShaderGUI;
using UnityEngine;
using UnityEngine.Rendering;
using WandQuest;

/// <summary>
/// The dragon's game assets (QUEST-SPEC-ACTS-2-3.md 6.5, kinect/art/dragon/DESIGN.md 7.3 and 8.3), made before the
/// scene is built and overwritten in place on every build (their GUIDs stay):
///  - four URP/Lit materials in Assets/Quest/Materials/Fx: the boss's body (opaque, base, normal, the mask as
///    metallic/smoothness and occlusion, the emission map times an HDR white of 3, which the game's bloom picks up)
///    and wing (alpha clip 0.5, both faces, no emission), and the young dragon's two (the base colour times rust
///    #FFB899, the emission times 1.6: its glow lines are a third as wide). The emissive GI flag is set so URP keeps
///    _EMISSION when the material is saved. The plates keep the body's material: QuestDragonFx pulses each plate's
///    glow with its own property block, so the model stays at two materials (the 6.4 budget);
///  - AC_Dragon in Assets/Quest/Animation/Fx: one state per clip of QuestStageRows.ClipNames (the contract's twelve,
///    Downed, and the polish extras Fly, Glide, GetHitB and FireBreathB), no transitions (QuestDragon cross-fades by
///    name). Downed plays the FBX's Downed, or, without it, Crash held on its last frame; an extra the FBX lacks is
///    left empty with a warning (the game asks for an extra only when ClipNames lists it).
/// Then <see cref="Build"/> puts the real model under a dragon wrapper (QuestFxBuilder calls it at scene time).
/// </summary>
public static class QuestDragonAssets
{
    public const string Body = "M_QFxDragonBody";
    public const string Wing = "M_QFxDragonWing";
    public const string YoungBody = "M_QFxDragonBodyYoung";
    public const string YoungWing = "M_QFxDragonWingYoung";
    public const string ModelName = "DragonModel";
    public const float Emission = 3f;           // the brief's HDR white for the body's emission map
    public const float YoungEmission = 1.6f;    // the young dragon's emission, times the boss's
    public const int YoungTint = 0xFFB899;      // the young dragon's rust
    public const string ShardMesh = "QFxPlateShard";        // a broken piece of a ward plate (QuestDragonFx throws them)
    public const string ShardMaterial = "M_QFxPlateShard";  // obsidian with the plates' violet light leaking out
    public const string YardDust = "M_QFxYardDust";          // the yard's dust (the arena's alpha puffs, mostly self-lit: pale under the moon)
    public const string BreathTexture = "T_QFxBreath";       // tongues of flame streaming along u (it tiles along u), soft across v
    public const string BreathFlame = "M_QFxBreath";         // the breath's body: a ribbon of that texture flowing from the jaws
    public const string BreathCore = "M_QFxBreathCore";      // its hot core: the same flames, narrower, faster and whiter

    public static string ControllerFolder => QuestPaths.Folder("Animation", "Fx");
    public static string ControllerPath => ControllerFolder + "/AC_Dragon.controller";
    private const string ArtFolder = "Assets/Quest/Art/Dragon/";

    /// <summary>The asset step (QuestFxAssets.Run): import settings, materials, controller. Nothing without Dragon.fbx.</summary>
    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(QuestFxAssets.MaterialFolder);
        Breath();           // the boss's fire serves the grey box too
        if (!File.Exists(QuestDragonCheck.FbxPath))
        {
            Debug.Log("[QuestDragonAssets] no " + QuestDragonCheck.FbxPath + ": the grey-box dragon stands in");
            return;
        }
        Debug.Log("[QuestDragonImport] " + QuestDragonImport.Ensure());
        ArenaEditorUtil.EnsureFolder(QuestFxAssets.MaterialFolder);
        BodyMaterial(Body, Color.white, Emission);
        WingMaterial(Wing, Color.white);
        BodyMaterial(YoungBody, ArenaEditorUtil.Hex(YoungTint), Emission * YoungEmission);
        WingMaterial(YoungWing, ArenaEditorUtil.Hex(YoungTint));
        Controller();
        Shards();
        Dust();
        AssetDatabase.SaveAssets();
    }

    /// <summary>
    /// The dust the boss raises in the yard: the arena's alpha-blended smoke puffs, but lit only a little by the night
    /// ambient (_Lit 0.3), so at night they read as pale moonlit dust, not as soot.
    /// </summary>
    private static void Dust()
    {
        Shader alpha = Shader.Find("Arena/FX/Alpha");
        if (alpha == null) throw new System.InvalidOperationException("[QuestDragonAssets] Shader not found: Arena/FX/Alpha");
        Material m = ArenaEditorUtil.SaveAsset(new Material(alpha) { name = YardDust }, QuestFxAssets.MaterialFolder + "/" + YardDust + ".mat");
        if (m.shader != alpha) m.shader = alpha;
        m.SetTexture("_MainTex", ArenaMaterialGen.Generated("T_SmokeAtlas"));
        m.SetColor("_Color", new Color(0.66f, 0.68f, 0.78f, 0.42f));
        m.SetFloat("_Lit", 0.3f);
        m.SetFloat("_SoftFade", 1.0f);
        m.SetFloat("_NearFade", 0.8f);
        EditorUtility.SetDirty(m);
    }

    // ------------------------------------------------------------------ the breath (Build 2)

    /// <summary>
    /// The breath's flames as ribbons (QuestDragonFx draws them from the jaws to the stream's front, facing the camera):
    /// a texture of flame tongues that tiles along u, with a hot wobbling core line and ragged edges, and two materials
    /// on the arena's additive shader that scroll it outward from the mouth: the body (wide, eroded where the ribbon's
    /// alpha falls toward the front: it thins into a shimmer) and the core (narrow, faster, whiter).
    /// </summary>
    private static void Breath()
    {
        string path = QuestFxTextures.Path(BreathTexture);
        PaintBreath().Save(path);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        QuestFxTextures.Configure(path, false, TextureWrapMode.Repeat, true);     // linear: the flame colours as painted
        Texture2D texture = QuestFxTextures.Load(BreathTexture);
        Shader additive = Shader.Find("Arena/FX/Additive");
        if (additive == null) throw new System.InvalidOperationException("[QuestDragonAssets] Shader not found: Arena/FX/Additive");
        Material Flame(string name, Color tint, float tiles, float scroll, float erode)
        {
            Material m = ArenaEditorUtil.SaveAsset(new Material(additive) { name = name }, QuestFxAssets.MaterialFolder + "/" + name + ".mat");
            if (m.shader != additive) m.shader = additive;
            m.SetTexture("_MainTex", texture);
            m.SetTextureScale("_MainTex", new Vector2(tiles, 1f));
            m.SetColor("_Color", tint);
            m.SetFloat("_SoftFade", 0.35f);
            m.SetFloat("_NearFade", 0.5f);
            m.SetFloat("_Erode", erode);
            m.SetFloat("_NoiseScale", 4f);
            m.SetVector("_Scroll", new Vector4(scroll, 0f, 0f, 0f));
            EditorUtility.SetDirty(m);
            return m;
        }
        Flame(BreathFlame, new Color(2.2f, 2.2f, 2.2f, 1f), 2.2f, -3.4f, 0.75f);
        Flame(BreathCore, new Color(3.2f, 3.2f, 3.2f, 1f), 3.1f, -5.6f, 0.35f);
    }

    private static ArenaRaster PaintBreath()
    {
        const int width = 512, height = 128;
        var raster = new ArenaRaster(width, height);
        raster.Shade((u, v) =>
        {
            float across = Mathf.Pow(Mathf.Sin(Mathf.PI * v), 0.75f);                     // 0 at the two edges
            float warp = Fbm2(u, v, 2, 2, 3, 5) - 0.5f;                                      // a slow wobble of the whole stream
            float vv = v + warp * 0.28f;
            float tongues = Ramp(0.36f, 0.82f, Fbm2(u + warp * 0.12f, vv, 3, 9, 4, 9));      // long tongues: few features along, many across
            float billow = Fbm2(u, v, 6, 3, 3, 21);                                          // chunks of flame rolling along
            float core = Mathf.Exp(-Mathf.Pow((vv - 0.5f) / 0.15f, 2f));                     // the hot line in the middle
            float edge = Ramp(0f, 0.4f, across - (1f - billow) * 0.32f);                     // ragged sides
            float a = across * (0.12f + 0.88f * tongues) * (0.5f + 0.5f * billow) + 0.4f * core * across;
            a = Mathf.Clamp01(a * edge * 1.25f);
            float heat = Mathf.Clamp01(0.55f * core + 0.6f * tongues * billow);
            Color c = Color.Lerp(new Color(1f, 0.6f, 0.3f), new Color(1f, 0.97f, 0.88f), heat);
            return new Color(c.r, c.g, c.b, a);
        });
        return raster;
    }

    private static float Ramp(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    /// <summary>Fractal value noise over u, v in 0..1 that tiles every 1 along u: cu features along u, cv across v.</summary>
    private static float Fbm2(float u, float v, int cu, int cv, int octaves, int seed)
    {
        float sum = 0f, amplitude = 0.5f, total = 0f;
        int pu = cu, pv = Mathf.Max(1, cv);
        for (int o = 0; o < octaves; o++)
        {
            sum += Noise2(u * pu, v * pv, pu, pv, seed + o * 31) * amplitude;
            total += amplitude;
            amplitude *= 0.5f;
            pu *= 2;
            pv *= 2;
        }
        return sum / total;
    }

    private static float Noise2(float x, float y, int px, int py, int seed)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        int xa = Wrap(x0, px), xb = Wrap(x0 + 1, px), ya = Wrap(y0, py), yb = Wrap(y0 + 1, py);
        return Mathf.Lerp(Mathf.Lerp(ArenaRaster.Hash(xa, ya, seed), ArenaRaster.Hash(xb, ya, seed), fx),
                          Mathf.Lerp(ArenaRaster.Hash(xa, yb, seed), ArenaRaster.Hash(xb, yb, seed), fx), fy);
    }

    private static int Wrap(int a, int m)
    {
        int r = a % m;
        return r < 0 ? r + m : r;
    }

    // ------------------------------------------------------------------ the plates' shards (Build 2)

    /// <summary>The shards the plates break into: a jagged flat piece of obsidian (about 1 m: the effect scales it) and its material.</summary>
    private static void Shards()
    {
        ArenaEditorUtil.EnsureFolder(QuestFxMeshes.Folder);
        ArenaEditorUtil.SaveAsset(ShardPiece(), QuestFxMeshes.Folder + "/" + ShardMesh + ".asset");
        Material m = Lit(ShardMaterial);
        m.SetFloat("_Surface", 0f);
        m.SetFloat("_AlphaClip", 0f);
        m.SetFloat("_Cull", (float)CullMode.Back);
        m.SetTexture("_BaseMap", null);
        m.SetColor("_BaseColor", ArenaEditorUtil.Hex(0x2A2440));       // DESIGN.md 7.1: the plates' obsidian
        m.SetTexture("_BumpMap", null);
        m.SetTexture("_MetallicGlossMap", null);
        m.SetFloat("_Metallic", 0.1f);
        m.SetFloat("_Smoothness", 0.8f);
        m.SetTexture("_OcclusionMap", null);
        m.SetTexture("_EmissionMap", null);
        m.SetColor("_EmissionColor", ArenaEditorUtil.Hex(0xB48CFF) * 0.9f);     // the violet glow, leaking out
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        Keywords(m);
    }

    private static Mesh ShardPiece()
    {
        // A flat, jagged five-sided piece, bevelled by its slanted sides: front and back faces and the rim, flat-shaded.
        Vector2[] outline = { new Vector2(-0.5f, -0.3f), new Vector2(0.1f, -0.5f), new Vector2(0.5f, -0.1f), new Vector2(0.3f, 0.45f), new Vector2(-0.35f, 0.4f) };
        const float front = 0.06f, back = -0.06f, inset = 0.88f;
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var triangles = new List<int>();
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            int start = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            normals.Add(n); normals.Add(n); normals.Add(n);
            // Unity's front faces wind clockwise seen from outside.
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
        }
        int count = outline.Length;
        for (int i = 1; i + 1 < count; i++)
        {
            Face(new Vector3(outline[0].x * inset, outline[0].y * inset, front), new Vector3(outline[i + 1].x * inset, outline[i + 1].y * inset, front), new Vector3(outline[i].x * inset, outline[i].y * inset, front));
            Face(new Vector3(outline[0].x, outline[0].y, back), new Vector3(outline[i].x, outline[i].y, back), new Vector3(outline[i + 1].x, outline[i + 1].y, back));
        }
        for (int i = 0; i < count; i++)
        {
            Vector2 p = outline[i], q = outline[(i + 1) % count];
            var a = new Vector3(p.x * inset, p.y * inset, front);
            var b = new Vector3(q.x * inset, q.y * inset, front);
            var c = new Vector3(q.x, q.y, back);
            var d = new Vector3(p.x, p.y, back);
            Face(a, b, c);
            Face(a, c, d);
        }
        // Every face wound so that it faces outward (a front face's Cross(b - a, c - a) points at its viewer; the
        // piece is convex round its middle), its flat normal outward too.
        for (int t = 0; t < triangles.Count; t += 3)
        {
            Vector3 a = vertices[triangles[t]], b = vertices[triangles[t + 1]], c = vertices[triangles[t + 2]];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f) < 0f)
            {
                int swap = triangles[t + 1];
                triangles[t + 1] = triangles[t + 2];
                triangles[t + 2] = swap;
            }
            Vector3 outward = Vector3.Cross(vertices[triangles[t + 1]] - vertices[triangles[t]], vertices[triangles[t + 2]] - vertices[triangles[t]]).normalized;
            normals[triangles[t]] = normals[triangles[t + 1]] = normals[triangles[t + 2]] = outward;
        }
        var mesh = new Mesh { name = ShardMesh };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(ArtFolder + name + ".png");

    private static Material Lit(string name)
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) throw new System.InvalidOperationException("[QuestDragonAssets] Shader not found: Universal Render Pipeline/Lit");
        Material m = ArenaEditorUtil.SaveAsset(new Material(lit) { name = name }, QuestFxAssets.MaterialFolder + "/" + name + ".mat");
        if (m.shader != lit) m.shader = lit;
        return m;
    }

    private static void BodyMaterial(string name, Color tint, float emission)
    {
        Material m = Lit(name);
        m.SetFloat("_Surface", 0f);
        m.SetFloat("_AlphaClip", 0f);
        m.SetFloat("_Cull", (float)CullMode.Back);
        m.SetTexture("_BaseMap", Tex("Dragon_Body_BaseColor"));
        m.SetColor("_BaseColor", tint);
        m.SetTexture("_BumpMap", Tex("Dragon_Body_Normal"));
        m.SetFloat("_BumpScale", 1f);
        m.SetTexture("_MetallicGlossMap", Tex("Dragon_Body_Mask"));     // r metallic, a smoothness
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", 1f);                                 // times the mask's alpha
        m.SetFloat("_SmoothnessTextureChannel", 0f);
        m.SetTexture("_OcclusionMap", Tex("Dragon_Body_Mask"));        // g occlusion
        m.SetFloat("_OcclusionStrength", 1f);
        m.SetTexture("_EmissionMap", Tex("Dragon_Body_Emission"));
        m.SetColor("_EmissionColor", new Color(emission, emission, emission, 1f));
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        Keywords(m);
    }

    private static void WingMaterial(string name, Color tint)
    {
        Material m = Lit(name);
        m.SetFloat("_Surface", 0f);
        m.SetFloat("_AlphaClip", 1f);
        m.SetFloat("_Cutoff", 0.5f);
        m.SetFloat("_Cull", (float)CullMode.Off);                      // both faces of the membrane
        m.SetTexture("_BaseMap", Tex("Dragon_Wing_BaseColor"));
        m.SetColor("_BaseColor", tint);
        m.SetTexture("_BumpMap", Tex("Dragon_Wing_Normal"));
        m.SetFloat("_BumpScale", 1f);
        m.SetTexture("_MetallicGlossMap", null);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", 0.35f);
        m.SetTexture("_EmissionMap", null);
        m.SetColor("_EmissionColor", Color.black);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        Keywords(m);
    }

    private static void Keywords(Material m)
    {
        BaseShaderGUI.SetMaterialKeywords(m, LitGUI.SetMaterialKeywords);
        EditorUtility.SetDirty(m);
    }

    // ------------------------------------------------------------------ the controller

    /// <summary>The dragon's clips in the FBX by name (the import names them from Dragon.clips.json).</summary>
    public static Dictionary<string, AnimationClip> FbxClips()
    {
        var clips = new Dictionary<string, AnimationClip>();
        foreach (Object asset in AssetDatabase.LoadAllAssetRepresentationsAtPath(QuestDragonCheck.FbxPath))
            if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__", System.StringComparison.Ordinal))
                clips[QuestDragonImport.Plain(clip.name)] = clip;
        return clips;
    }

    private static void Controller()
    {
        ArenaEditorUtil.EnsureFolder(ControllerFolder);
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        // Rebuilt in place on every build: the same asset (and GUID), its states made again.
        while (controller.layers.Length > 1) controller.RemoveLayer(controller.layers.Length - 1);
        if (controller.layers.Length == 0) controller.AddLayer("Base Layer");
        foreach (AnimatorControllerParameter p in controller.parameters) controller.RemoveParameter(p);
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        foreach (ChildAnimatorState s in machine.states) machine.RemoveState(s.state);
        foreach (AnimatorStateTransition t in machine.anyStateTransitions) machine.RemoveAnyStateTransition(t);

        Dictionary<string, AnimationClip> clips = FbxClips();
        var missing = new List<string>();
        AnimatorState idle = null;
        for (int i = 0; i < QuestStageRows.ClipNames.Length; i++)
        {
            string name = QuestStageRows.ClipNames[i];
            AnimatorState state = machine.AddState(name, new Vector3(300f + (i % 4) * 220f, 60f * (i / 4), 0f));
            state.writeDefaultValues = true;
            if (clips.TryGetValue(name, out AnimationClip clip)) state.motion = clip;
            else if (name == "Downed" && clips.TryGetValue("Crash", out AnimationClip crash))
            {
                // No Downed in the FBX: Crash held on its last frame (the prone pose), never Stunned (6.2).
                state.motion = crash;
                state.speed = 0f;
                state.cycleOffset = 1f;
                Debug.Log("[QuestDragonAssets] no Downed clip: its state holds Crash's last frame");
            }
            else missing.Add(name);
            if (name == "Idle") idle = state;
        }
        if (idle != null) machine.defaultState = idle;
        EditorUtility.SetDirty(controller);
        if (missing.Count > 0) Debug.LogWarning("[QuestDragonAssets] AC_Dragon: no clip for " + string.Join(", ", missing));
    }

    // ------------------------------------------------------------------ the model in the scene

    /// <summary>
    /// The real dragon under a wrapper (QuestLevel.dragon or smallDragon): Dragon.fbx with the game's materials and
    /// AC_Dragon, a QuestDragonModel (placeholder false) with its parts found, the Animator always animating and no
    /// root motion. The young one is rust-tinted, its plates switched off, and starts at the row's scale (the scene
    /// check fits it: 0.35, or 0.31). The grey box under the wrapper is switched off (QuestDragon's Use picks
    /// again at run time). Returns null if there is no FBX.
    /// </summary>
    public static QuestDragonModel Build(Transform wrapper, bool young, float youngScale)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(QuestDragonCheck.FbxPath);
        var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
        if (fbx == null || controller == null || wrapper == null) return null;

        GameObject model = Object.Instantiate(fbx, wrapper, false);
        model.name = ModelName;
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one * (young ? youngScale : 1f);
        SetLayer(model, wrapper.gameObject.layer);

        Animator animator = model.GetComponent<Animator>();
        if (animator == null) animator = model.AddComponent<Animator>();
        if (animator.avatar == null)
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(QuestDragonCheck.FbxPath))
                if (asset is Avatar avatar) animator.avatar = avatar;
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;     // an off-screen dragon keeps its timing (6.5)
        animator.updateMode = AnimatorUpdateMode.Normal;

        Material body = QuestFxAssets.Load(young ? YoungBody : Body), wing = QuestFxAssets.Load(young ? YoungWing : Wing);
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            bool membrane = IsWing(r);
            var materials = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < materials.Length; i++) materials[i] = membrane ? wing : body;
            r.sharedMaterials = materials;
            // Indoors nothing casts shadows; in the yard the moon does (Build 2), so only the boss casts.
            r.shadowCastingMode = young ? ShadowCastingMode.Off : ShadowCastingMode.On;
            r.receiveShadows = true;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (r is SkinnedMeshRenderer skinned)
            {
                skinned.skinnedMotionVectors = false;
                skinned.updateWhenOffscreen = false;
                // The spread wings and the flight reach well past the rest pose's box: never culled while in view.
                Bounds b = skinned.localBounds;
                b.extents = b.extents * 1.6f + Vector3.one * 0.5f;
                skinned.localBounds = b;
            }
        }

        var parts = model.AddComponent<QuestDragonModel>();
        parts.placeholder = false;
        parts.animator = animator;
        List<string> missing = parts.FindParts();
        if (missing.Count > 0) Debug.LogWarning("[QuestDragonAssets] " + wrapper.name + "/" + ModelName + " lacks " + string.Join(", ", missing));
        if (young)
            foreach (Renderer plate in parts.plates)
                if (plate != null) plate.gameObject.SetActive(false);     // no armour on the young one: its furnace heart shows
        QuestDragonModel.Use(wrapper, false);
        return parts;
    }

    /// <summary>The wing membranes' renderer (the other material); everything else is the body.</summary>
    public static bool IsWing(Renderer r)
    {
        string name = r.name.ToLowerInvariant();
        Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : null;
        string meshName = mesh != null ? mesh.name.ToLowerInvariant() : "";
        return (name.Contains("wing") || meshName.Contains("wing") || name.Contains("membrane") || meshName.Contains("membrane"))
               && !name.StartsWith(QuestNames.ArmourPlatePrefix.ToLowerInvariant(), System.StringComparison.Ordinal);
    }

    private static void SetLayer(GameObject root, int layer)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
    }
}
