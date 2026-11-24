// Scratch-copy-only import test of the dragon FBX (not part of the game). Run in batch mode with
//   -executeMethod DragonImportTest.Run     (import settings + materials + checks + renders)
//   -executeMethod DragonImportTest.RenderOnly
// Output: <project>/../shots/ (PNG renders, labels.tsv, report.txt).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Rendering.Universal.ShaderGUI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class DragonImportTest
{
    const string Dir = "Assets/Quest/Art/Dragon";
    const string FbxPath = Dir + "/Dragon.fbx";
    const string MatDir = "Assets/DragonTest/Materials";
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    static readonly StringBuilder report = new StringBuilder();
    static readonly StringBuilder labels = new StringBuilder();
    static readonly List<string> importMsgs = new List<string>();
    static string outDir;

    [Serializable] class ClipSpec { public string name; public int firstFrame; public int lastFrame; public float length; public bool loop; public bool contract; }
    [Serializable] class ClipFile { public string model; public int fps; public ClipSpec[] clips; }

    static readonly string[] ExpectedBones = BuildBoneList();
    static string[] BuildBoneList()
    {
        var b = new List<string> { "Root", "Hips", "Spine1", "Spine2", "Chest", "Ribs", "Throat", "Crest",
            "Neck1", "Neck2", "Neck3", "Neck4", "Neck5", "Head", "Jaw" };
        for (int i = 1; i <= 8; i++) b.Add("Tail" + i);
        foreach (var s in new[] { "_L", "_R" })
        {
            foreach (var n in new[] { "Thigh", "Shin", "Foot", "Toes" }) b.Add(n + s);
            foreach (var n in new[] { "WingShoulder", "WingArm", "WingForearm", "WingHand", "WingThumb" }) b.Add(n + s);
            foreach (var f in new[] { "1", "2", "3" }) foreach (var k in new[] { "a", "b", "c" }) b.Add("WingF" + f + k + s);
        }
        return b.ToArray();
    }

    static void L(string fmt, params object[] a)
    {
        string s = a.Length == 0 ? fmt : string.Format(IC, fmt, a);
        report.AppendLine(s);
        Debug.Log("[DragonTest] " + s);
    }

    static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
    static string V(Vector3 v) => string.Format(IC, "({0:0.000}, {1:0.000}, {2:0.000})", v.x, v.y, v.z);

    static void OnLog(string msg, string stack, LogType type)
    {
        if (type == LogType.Log || msg.StartsWith("[DragonTest]")) return;
        importMsgs.Add(type + ": " + msg.Split('\n')[0]);
    }

    public static void Run() { Main(true); }
    public static void RenderOnly() { Main(false); }

    static string Arg(string name, string def)
    {
        var a = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : def;
    }
    static bool Flag(string name) => Environment.GetCommandLineArgs().Contains(name);

    static void Main(bool doImport)
    {
        outDir = Path.GetFullPath(Arg("-dragonOut", Path.Combine(Application.dataPath, "../../shots")));
        Directory.CreateDirectory(outDir);
        try
        {
            L("Unity {0}, graphics {1} ({2}); args: compression={3} refs={4} renders={5}", Application.unityVersion, SystemInfo.graphicsDeviceType, SystemInfo.graphicsDeviceName,
              Arg("-dragonCompression", "(as found)"), Arg("-dragonRefs", "none"), !Flag("-dragonNoRenders"));
            if (doImport) Import();
            Test();
        }
        catch (Exception e)
        {
            L("EXCEPTION " + e);
            throw;
        }
        finally
        {
            File.WriteAllText(Path.Combine(outDir, "report.txt"), report.ToString());
            File.WriteAllText(Path.Combine(outDir, "labels.tsv"), labels.ToString());
        }
    }

    // ------------------------------------------------------------------ import

    static void Import()
    {
        Application.logMessageReceived += OnLog;
        try
        {
            SetTex("Dragon_Body_BaseColor", TextureImporterType.Default, true, false);
            SetTex("Dragon_Body_Normal", TextureImporterType.NormalMap, false, false);
            SetTex("Dragon_Body_Mask", TextureImporterType.Default, false, false);
            SetTex("Dragon_Body_Emission", TextureImporterType.Default, true, false);
            SetTex("Dragon_Wing_BaseColor", TextureImporterType.Default, true, true);
            SetTex("Dragon_Wing_Normal", TextureImporterType.NormalMap, false, false);

            var mi = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
            L("importer as found: animationType={0} optimizeGameObjects={1} clipAnimations={2} globalScale={3} useFileScale={4} fileScale={5} bakeAxisConversion={6} motionNode='{7}' compression={8} optimizeBones={9}",
              mi.animationType, mi.optimizeGameObjects, mi.clipAnimations.Length, mi.globalScale, mi.useFileScale, mi.fileScale,
              mi.bakeAxisConversion, mi.motionNodeName, mi.animationCompression, mi.optimizeBones);
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.optimizeGameObjects = false;
            mi.importAnimation = true;
            mi.bakeAxisConversion = false;
            mi.globalScale = 1f;
            mi.useFileScale = true;
            string comp = Arg("-dragonCompression", null);
            if (comp != null) mi.animationCompression = (ModelImporterAnimationCompression)Enum.Parse(typeof(ModelImporterAnimationCompression), comp);
            string err = Arg("-dragonError", null);
            if (err != null)
            {
                float e = float.Parse(err, IC);
                mi.animationRotationError = e; mi.animationPositionError = e; mi.animationScaleError = e;
            }
            L("animation compression for this run: {0} (rotation error {1}, position error {2}, scale error {3})", mi.animationCompression, mi.animationRotationError, mi.animationPositionError, mi.animationScaleError);
            mi.SaveAndReimport();

            mi = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
            var takes = mi.importedTakeInfos;
            L("takes in the FBX: {0}", takes.Length);
            foreach (var t in takes)
                L("  take '{0}' (default clip '{1}') {2:0.000}-{3:0.000} s, {4} fps, bake {5:0.000}-{6:0.000}",
                  t.name, t.defaultClipName, t.startTime, t.stopTime, t.sampleRate, t.bakeStartTime, t.bakeStopTime);

            var spec = JsonUtility.FromJson<ClipFile>(File.ReadAllText(Dir + "/Dragon.clips.json"));
            var defaults = mi.defaultClipAnimations;
            var list = new List<ModelImporterClipAnimation>();
            foreach (var c in spec.clips)
            {
                var d = defaults.FirstOrDefault(x => x.takeName == c.name);
                if (d == null) { L("MISSING TAKE for clip {0}", c.name); continue; }
                var take = takes.First(x => x.name == c.name);
                float takeFrames = (take.stopTime - take.startTime) * take.sampleRate;
                if (Mathf.Abs(takeFrames - (c.lastFrame - c.firstFrame)) > 0.01f || Mathf.Abs(take.startTime) > 1e-4f)
                    L("  NOTE take {0}: {1:0.00} frames from {2:0.000} s, clip file says {3}-{4}", c.name, takeFrames, take.startTime, c.firstFrame, c.lastFrame);
                d.name = c.name;
                d.takeName = c.name;
                d.firstFrame = c.firstFrame;
                d.lastFrame = c.lastFrame;
                d.loopTime = c.loop;
                d.loopPose = false;
                d.wrapMode = c.loop ? WrapMode.Loop : WrapMode.ClampForever;
                list.Add(d);
            }
            mi.clipAnimations = list.ToArray();

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            var rootBone = prefab.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Root");
            if (rootBone != null)
            {
                mi.motionNodeName = AnimationUtility.CalculateTransformPath(rootBone, prefab.transform);
                L("motion node set to '{0}'", mi.motionNodeName);
            }
            else L("NO transform named Root in the imported model");
            mi.SaveAndReimport();

            mi = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
            var so = new SerializedObject(mi);
            var it = so.GetIterator();
            while (it.Next(true))
            {
                if (it.propertyType != SerializedPropertyType.String) continue;
                if (it.name.IndexOf("Warning", StringComparison.OrdinalIgnoreCase) < 0 && it.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase) < 0) continue;
                L("importer field {0}: '{1}'", it.propertyPath, it.stringValue.Replace("\n", " / "));
            }
        }
        finally { Application.logMessageReceived -= OnLog; }
        L("messages logged during import: {0}", importMsgs.Count);
        foreach (var m in importMsgs.Distinct()) L("  " + m);
    }

    static void SetTex(string name, TextureImporterType type, bool srgb, bool alphaIsTransparency)
    {
        var ti = (TextureImporter)AssetImporter.GetAtPath(Dir + "/" + name + ".png");
        L("texture {0} as found: type={1} sRGB={2} max={3} compression={4}", name, ti.textureType, ti.sRGBTexture, ti.maxTextureSize, ti.textureCompression);
        ti.textureType = type;
        ti.sRGBTexture = srgb;
        ti.alphaIsTransparency = alphaIsTransparency;
        ti.mipmapEnabled = true;
        ti.maxTextureSize = 2048;
        ti.SaveAndReimport();
    }

    // --------------------------------------------------------------- materials

    static Material bodyMat, wingMat, whelpBodyMat, whelpWingMat, unlitBlue, unlitGreen, unlitRed;

    static void MakeMaterials()
    {
        if (!AssetDatabase.IsValidFolder("Assets/DragonTest")) AssetDatabase.CreateFolder("Assets", "DragonTest");
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/DragonTest", "Materials");
        bodyMat = Body("Dragon_Body", Color.white, 3f);
        whelpBodyMat = Body("Dragon_Body_Whelp", Hex("FFB899"), 3f * 1.6f);
        wingMat = Wing("Dragon_Wing", Color.white);
        whelpWingMat = Wing("Dragon_Wing_Whelp", Hex("FFB899"));
        unlitBlue = Unlit("Gizmo_Z", new Color(0.2f, 0.5f, 4f));
        unlitGreen = Unlit("Gizmo_Y", new Color(0.3f, 3f, 0.3f));
        unlitRed = Unlit("Gizmo_X", new Color(3f, 0.3f, 0.2f));
        AssetDatabase.SaveAssets();
    }

    static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/" + name + ".png");

    static Material Body(string name, Color tint, float emission)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        m.SetTexture("_BaseMap", Tex("Dragon_Body_BaseColor"));
        m.SetColor("_BaseColor", tint);
        m.SetTexture("_BumpMap", Tex("Dragon_Body_Normal"));
        m.SetFloat("_BumpScale", 1f);
        m.SetTexture("_MetallicGlossMap", Tex("Dragon_Body_Mask"));
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", 1f);
        m.SetFloat("_SmoothnessTextureChannel", 0f);
        m.SetTexture("_OcclusionMap", Tex("Dragon_Body_Mask"));
        m.SetFloat("_OcclusionStrength", 1f);
        m.SetTexture("_EmissionMap", Tex("Dragon_Body_Emission"));
        m.SetColor("_EmissionColor", new Color(emission, emission, emission, 1f));
        // URP 17's validator keeps _EMISSION only when the GI flags include an emissive flag (None strips it on save).
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.SetFloat("_Cull", (float)CullMode.Back);
        BaseShaderGUI.SetMaterialKeywords(m, LitGUI.SetMaterialKeywords);
        m = SaveMat(m);
        var back = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + name + ".mat");
        L("material {0} saved: keywords [{1}], GI flags {2}, emission {3}", name, string.Join(" ", back.shaderKeywords), back.globalIlluminationFlags, back.GetColor("_EmissionColor"));
        return back;
    }

    static Material Wing(string name, Color tint)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        m.SetTexture("_BaseMap", Tex("Dragon_Wing_BaseColor"));
        m.SetColor("_BaseColor", tint);
        m.SetTexture("_BumpMap", Tex("Dragon_Wing_Normal"));
        m.SetFloat("_BumpScale", 1f);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", 0.35f);
        m.SetFloat("_AlphaClip", 1f);
        m.SetFloat("_Cutoff", 0.5f);
        m.SetFloat("_Cull", (float)CullMode.Off);
        m.SetColor("_EmissionColor", Color.black);
        BaseShaderGUI.SetMaterialKeywords(m, LitGUI.SetMaterialKeywords);
        m = SaveMat(m);
        var back = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + name + ".mat");
        L("material {0} saved: keywords [{1}], queue {2}, cull {3}", name, string.Join(" ", back.shaderKeywords), back.renderQueue, back.GetFloat("_Cull"));
        return back;
    }

    static Material Unlit(string name, Color c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
        m.SetColor("_BaseColor", c);
        return SaveMat(m);
    }

    static Material SaveMat(Material m)
    {
        string p = MatDir + "/" + m.name + ".mat";
        AssetDatabase.DeleteAsset(p);
        AssetDatabase.CreateAsset(m, p);
        return m;
    }

    static void AssignMaterials(GameObject go, Material body, Material wing)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                mats[i] = mats[i] != null && mats[i].name.StartsWith("Dragon_Wing") ? wing : body;
            r.sharedMaterials = mats;
        }
    }

    // -------------------------------------------------------------------- test

    static Camera cam;
    static GameObject boss, whelp;
    static Light moon, torch, torch2;
    static Transform[] bossBones;
    static readonly Dictionary<SkinnedMeshRenderer, Mesh> bakeCache = new Dictionary<SkinnedMeshRenderer, Mesh>();
    static readonly List<Vector3> tmp = new List<Vector3>();
    static Vector3 whelpPos = new Vector3(-8.5f, 1f, 3f);
    static Quaternion whelpRot = Quaternion.Euler(0f, 40f, 0f);

    static void Test()
    {
        EditorSettings.asyncShaderCompilation = false;
        ShaderUtil.allowAsyncCompilation = false;
        MakeMaterials();

        // --- what the importer made
        var all = AssetDatabase.LoadAllAssetsAtPath(FbxPath);
        L("sub-assets: {0}", string.Join(", ", all.Where(o => o != null).GroupBy(o => o.GetType().Name).Select(g => g.Key + " x" + g.Count())));
        foreach (var m in all.OfType<Material>())
        {
            var texs = m.GetTexturePropertyNames().Where(p => m.GetTexture(p) != null).Select(p => p + "=" + m.GetTexture(p).name);
            L("imported material '{0}': shader '{1}' supported={2} textures [{3}] keywords [{4}] baseColor {5} emissionColor {6}", m.name, m.shader.name, m.shader.isSupported,
              string.Join(", ", texs), string.Join(" ", m.shaderKeywords), m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString() : "-",
              m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor").ToString() : "-");
        }
        foreach (var a in all.OfType<Avatar>()) L("avatar '{0}': valid={1} human={2}", a.name, a.isValid, a.isHuman);
        var spec = JsonUtility.FromJson<ClipFile>(File.ReadAllText(Dir + "/Dragon.clips.json"));
        var clips = all.OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToDictionary(c => c.name);

        // --- scene
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        BuildScene();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        boss = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        boss.name = "DragonBoss";
        whelp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        whelp.name = "DragonWhelp";
        PlaceWhelp();
        foreach (var r in boss.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { r.updateWhenOffscreen = true; r.forceMatrixRecalculationPerRender = true; }
        foreach (var r in whelp.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { r.updateWhenOffscreen = true; r.forceMatrixRecalculationPerRender = true; }
        foreach (var t in whelp.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("ArmourPlate")) t.gameObject.SetActive(false);

        DumpHierarchy(boss.transform);
        var restPose = CapturePose(boss);
        CheckMeshes(boss);
        CheckSockets(boss);
        CheckClips(clips, spec);

        if (clips.TryGetValue("Idle", out var idle0))
        {
            var def = BonePose();
            Sample(idle0, 0f);
            L("FBX default pose of the prefab vs Idle frame 0: {0}", PoseDiff(def, BonePose()));
            RestorePose(boss, restPose);
        }
        BindPoseDims(boss);

        bool renders = !Flag("-dragonNoRenders");
        // --- renders with the imported materials first (pink check), then ours
        RestorePose(boss, restPose);
        if (renders) Shot("00_imported_materials_rest", P34(1f), new Vector3(0, 2.6f, 0.5f), 45f, "as imported (the FBX's own materials), FBX default pose");
        AssignMaterials(boss, bodyMat, wingMat);
        AssignMaterials(whelp, whelpBodyMat, whelpWingMat);

        RestorePose(boss, restPose);
        if (renders) Shot("01_default_pose_34", P34(1f), new Vector3(0, 2.6f, 0.5f), 45f, "FBX default pose (prefab as imported), test materials");

        NumericPass(clips, spec, restPose);
        CompareWithBlender(clips, Arg("-dragonRefs", null));
        if (renders) Renders(clips, spec, restPose);
    }

    static void BindPoseDims(GameObject go)
    {
        var pts = new List<Vector3>();
        foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var M = smr.transform.localToWorldMatrix;
            foreach (var v in smr.sharedMesh.vertices) pts.Add(M.MultiplyPoint3x4(v));
            L("skinned mesh {0}: transform local pos {1} euler {2} scale {3}; mesh bounds size {4}", smr.name, V(smr.transform.localPosition), V(smr.transform.localEulerAngles), V(smr.transform.localScale), V(smr.sharedMesh.bounds.size));
        }
        var b = Bounds(pts);
        L("bind pose (Blender rest) of body + wings: length (z) {0:0.00} m, span (x) {1:0.00} m, height {2:0.00} m, min y {3:0.000}, front z {4:0.00}, back z {5:0.00}, centre x {6:0.000}",
          b.size.z, b.size.x, b.size.y, b.min.y, b.max.z, b.min.z, b.center.x);
    }

    // Unity's skinned vertices against Blender's evaluated vertices of the same FBX (blender_refs.py), matched in the bind pose.
    static void CompareWithBlender(Dictionary<string, AnimationClip> clips, string refDir)
    {
        if (string.IsNullOrEmpty(refDir) || !Directory.Exists(refDir)) { L("Blender comparison skipped (no -dragonRefs)"); return; }
        L("--- Unity skinning vs Blender (same FBX re-imported in Blender, evaluated mesh, world space) ---");
        Vector3[] ReadV(string tag, string mesh)
        {
            var p = Path.Combine(refDir, tag + "__" + mesh + ".f32");
            if (!File.Exists(p)) return null;
            var bytes = File.ReadAllBytes(p);
            var f = new float[bytes.Length / 4];
            Buffer.BlockCopy(bytes, 0, f, 0, bytes.Length);
            var v = new Vector3[f.Length / 3];
            for (int i = 0; i < v.Length; i++) v[i] = new Vector3(f[3 * i], f[3 * i + 1], f[3 * i + 2]);
            return v;
        }
        var smrs = boss.GetComponentsInChildren<SkinnedMeshRenderer>();
        var plates = boss.GetComponentsInChildren<MeshFilter>();
        var cand = new Dictionary<string, int[][]>();
        int[][] Match(Vector3[] u, Vector3[] b, out float worst)
        {
            var res = new int[u.Length][];
            worst = 0f;
            for (int i = 0; i < u.Length; i++)
            {
                float best = float.MaxValue;
                for (int j = 0; j < b.Length; j++) { float d = (u[i] - b[j]).sqrMagnitude; if (d < best) best = d; }
                float lim = Mathf.Sqrt(best) + 1e-4f; lim *= lim;
                var l = new List<int>();
                for (int j = 0; j < b.Length; j++) if ((u[i] - b[j]).sqrMagnitude <= lim) l.Add(j);
                res[i] = l.ToArray();
                worst = Math.Max(worst, Mathf.Sqrt(best));
            }
            return res;
        }
        foreach (var smr in smrs)
        {
            var b = ReadV("rest", smr.name);
            if (b == null) { L("no Blender rest data for {0}", smr.name); continue; }
            var M = smr.transform.localToWorldMatrix;
            var u = smr.sharedMesh.vertices.Select(v => M.MultiplyPoint3x4(v)).ToArray();
            cand[smr.name] = Match(u, b, out float w);
            L("bind pose match {0}: {1} Unity verts to {2} Blender verts, worst distance {3:0.000000} m, verts with several candidates {4}", smr.name, u.Length, b.Length, w, cand[smr.name].Count(c => c.Length > 1));
        }
        var index = File.ReadAllLines(Path.Combine(refDir, "index.tsv")).Where(s => s.Contains("\t")).Select(s => s.Split('\t')).ToList();
        var world = new List<Vector3>();
        var parts = new List<(string name, int start, int count)>();
        // plates are rigid: match them at the first reference frame of Idle
        var first = index.First(x => x[0] == "Idle");
        Sample(clips["Idle"], int.Parse(first[1]) / 30f);
        GatherVerts(boss, world, parts);
        foreach (var mf in plates)
        {
            var b = ReadV("Idle_" + int.Parse(first[1]).ToString("000"), mf.name);
            var p = parts.First(x => x.name == mf.name);
            cand[mf.name] = Match(world.GetRange(p.start, p.count).ToArray(), b, out float w);
            L("posed match {0} (Idle {1}): worst distance {2:0.000000} m", mf.name, first[1], w);
        }
        var bwBody = smrs.ToDictionary(s => s.name, s => (s.sharedMesh.boneWeights, s.bones));
        foreach (var grp in index.GroupBy(x => x[0]))
        {
            if (!clips.TryGetValue(grp.Key, out var clip)) continue;
            float clipWorst = 0f; string where = ""; var all = new List<float>();
            foreach (var row in grp)
            {
                int k = int.Parse(row[1]);
                Sample(clip, Mathf.Min(k / 30f, clip.length));
                GatherVerts(boss, world, parts);
                foreach (var p in parts)
                {
                    if (!cand.TryGetValue(p.name, out var cm)) continue;
                    var b = ReadV(grp.Key + "_" + k.ToString("000"), p.name);
                    if (b == null) continue;
                    for (int i = 0; i < p.count; i++)
                    {
                        float d = float.MaxValue;
                        foreach (var j in cm[i]) d = Math.Min(d, (world[p.start + i] - b[j]).magnitude);
                        all.Add(d);
                        if (d > clipWorst)
                        {
                            clipWorst = d;
                            string bone = bwBody.TryGetValue(p.name, out var bw) ? bw.bones[bw.boneWeights[i].boneIndex0].name : "rigid";
                            where = string.Format(IC, "{0} vertex {1} (bone {2}) frame {3} at {4}", p.name, i, bone, k, V(world[p.start + i]));
                        }
                    }
                }
            }
            all.Sort();
            float p99 = all.Count > 0 ? all[(int)(all.Count * 0.99f)] : 0f;
            float p50 = all.Count > 0 ? all[all.Count / 2] : 0f;
            L("clip {0}: Unity vs Blender over frames [{1}]: median {2:0.0000} m, 99th percentile {3:0.0000} m, worst {4:0.0000} m ({5})",
              grp.Key, string.Join(",", grp.Select(x => x[1])), p50, p99, clipWorst, where);
        }
        RestorePose(boss, CapturePose(boss));
    }

    static Vector3 P34(float k) => new Vector3(9.5f * k, 4.5f * k, 11f * k);

    static void BuildScene()
    {
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Hex("1A2236");
        RenderSettings.ambientEquatorColor = Hex("10131C");
        RenderSettings.ambientGroundColor = Hex("08090D");
        RenderSettings.skybox = null;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.012f;
        RenderSettings.fogColor = Hex("0A0F1A");
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;

        moon = new GameObject("Moon").AddComponent<Light>();
        moon.type = LightType.Directional;
        moon.color = Hex("9DB8FF");
        moon.intensity = 1.5f;
        moon.shadows = LightShadows.Soft;
        moon.shadowStrength = 1f;
        moon.transform.rotation = Quaternion.Euler(60f, 195f, 0f);   // from behind and above the player (player on +Z)

        var stone = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Ground" };
        stone.SetColor("_BaseColor", Hex("3A3632"));
        stone.SetFloat("_Smoothness", 0.18f);
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.localScale = new Vector3(8f, 1f, 8f);
        ground.GetComponent<Renderer>().sharedMaterial = stone;

        var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = "WhelpLedge";
        block.transform.position = new Vector3(whelpPos.x, 0.5f, whelpPos.z);
        block.transform.rotation = whelpRot;
        block.transform.localScale = new Vector3(3.2f, 1f, 3.8f);
        block.GetComponent<Renderer>().sharedMaterial = stone;

        torch = MakeTorch("Torch", new Vector3(5.8f, 0f, -3.2f), 10f, 16f);
        torch2 = MakeTorch("TorchWhelp", new Vector3(-10.8f, 0f, 3.4f), 4f, 8f);

        var vol = new GameObject("Post").AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Quest/Settings/Level/QuestLightBase.asset");
        L("post profile: {0} ({1})", vol.sharedProfile != null ? vol.sharedProfile.name : "MISSING",
          vol.sharedProfile != null ? string.Join(", ", vol.sharedProfile.components.Select(c => c.GetType().Name)) : "");

        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp != null)
        {
            L("URP asset {0}: HDR={1} MSAA={2} shadowDistance={3} cascades={4}; shadow distance set to 45 m for the yard (spec 6.x), scratch copy only",
              urp.name, urp.supportsHDR, urp.msaaSampleCount, urp.shadowDistance, urp.shadowCascadeCount);
            urp.shadowDistance = 45f;
        }

        var camGo = new GameObject("TestCamera");
        cam = camGo.AddComponent<Camera>();
        var acd = camGo.AddComponent<UniversalAdditionalCameraData>();
        acd.renderPostProcessing = true;
        acd.SetRenderer(1);
        cam.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.EveryFrame);
        acd.renderShadows = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Hex("05070C");
        cam.allowHDR = true;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 250f;
    }

    static Light MakeTorch(string name, Vector3 basePos, float intensity, float range)
    {
        var root = new GameObject(name).transform;
        root.position = basePos;
        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.transform.SetParent(root, false);
        pole.transform.localPosition = new Vector3(0, 1.1f, 0);
        pole.transform.localScale = new Vector3(0.14f, 1.1f, 0.14f);
        var iron = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        iron.SetColor("_BaseColor", Hex("2A2522"));
        pole.GetComponent<Renderer>().sharedMaterial = iron;
        var flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        flame.transform.SetParent(root, false);
        flame.transform.localPosition = new Vector3(0, 2.35f, 0);
        flame.transform.localScale = new Vector3(0.32f, 0.45f, 0.32f);
        var fm = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        fm.SetColor("_BaseColor", Hex("FF9A45") * 4f);
        flame.GetComponent<Renderer>().sharedMaterial = fm;
        flame.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        var l = new GameObject("Light").AddComponent<Light>();
        l.transform.SetParent(root, false);
        l.transform.localPosition = new Vector3(0, 2.6f, 0);
        l.type = LightType.Point;
        l.color = Hex("FF9A45");
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        return l;
    }

    static void PlaceWhelp()
    {
        whelp.transform.SetPositionAndRotation(whelpPos, whelpRot);
        whelp.transform.localScale = Vector3.one * 0.35f;
    }

    static void Sample(AnimationClip clip, float t, float lift = 0f)
    {
        clip.SampleAnimation(boss, t);
        boss.transform.SetPositionAndRotation(new Vector3(0, lift, 0), Quaternion.identity);
        boss.transform.localScale = Vector3.one;
    }

    // ------------------------------------------------------------------ checks

    static void DumpHierarchy(Transform root)
    {
        L("--- hierarchy of the imported model (local position / euler / scale) ---");
        int count = 0;
        void Walk(Transform t, int depth)
        {
            count++;
            var comps = t.GetComponents<Component>().Where(c => !(c is Transform)).Select(c => c.GetType().Name);
            if (depth <= 2 || t.GetComponent<Renderer>() != null || t.childCount == 0)
                L("{0}{1}  pos {2} rot {3} scale {4} [{5}]", new string(' ', depth * 2), t.name, V(t.localPosition), V(t.localEulerAngles), V(t.localScale), string.Join(",", comps));
            foreach (Transform c in t) Walk(c, depth + 1);
        }
        Walk(root, 0);
        L("transforms in the model: {0}", count);
        var byName = root.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).Where(g => g.Count() > 1);
        foreach (var g in byName) L("NAME USED TWICE: '{0}' x{1} (paths: {2})", g.Key, g.Count(), string.Join(" ; ", g.Select(t => AnimationUtility.CalculateTransformPath(t, root))));
    }

    static Transform FindBone(GameObject go, string name)
    {
        // a bone is the transform with that name that has no renderer and is not a socket leaf under a bone of the same name
        var cands = go.GetComponentsInChildren<Transform>(true).Where(t => t.name == name).ToList();
        if (cands.Count == 1) return cands[0];
        return cands.FirstOrDefault(t => t.parent == null || t.parent.name != name) ?? cands.FirstOrDefault();
    }

    static Transform FindSocket(GameObject go, string name, string parentBone)
    {
        return go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name && t.parent != null && t.parent.name == parentBone && t.childCount == 0 && t.GetComponent<Renderer>() == null);
    }

    static void CheckMeshes(GameObject go)
    {
        L("--- meshes ---");
        int tris = 0, verts = 0;
        var boneUnion = new HashSet<Transform>();
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            Mesh m = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
            if (m == null) { L("renderer {0}: NO MESH", r.name); continue; }
            int t = 0;
            for (int i = 0; i < m.subMeshCount; i++) t += (int)m.GetIndexCount(i) / 3;
            tris += t; verts += m.vertexCount;
            string extra = "";
            if (r is SkinnedMeshRenderer smr)
            {
                foreach (var b in smr.bones) boneUnion.Add(b);
                var bpv = m.GetBonesPerVertex();
                int maxInf = 0, zero = 0;
                for (int i = 0; i < bpv.Length; i++) { maxInf = Math.Max(maxInf, bpv[i]); if (bpv[i] == 0) zero++; }
                var bw = m.boneWeights;
                float worstSum = 0f;
                var used = new int[smr.bones.Length];
                foreach (var w in bw)
                {
                    worstSum = Math.Max(worstSum, Math.Abs(w.weight0 + w.weight1 + w.weight2 + w.weight3 - 1f));
                    if (w.weight0 > 0) used[w.boneIndex0]++;
                    if (w.weight1 > 0) used[w.boneIndex1]++;
                    if (w.weight2 > 0) used[w.boneIndex2]++;
                    if (w.weight3 > 0) used[w.boneIndex3]++;
                }
                var unused = smr.bones.Where((b, i) => used[i] == 0).Select(b => b != null ? b.name : "null");
                extra = string.Format(IC, " skinned: bones {0}, bindposes {1}, rootBone {2}, max influences {3}, verts without weights {4}, worst |sum-1| {5:0.0000}, quality {6}, bones with no weight here: [{7}], lossyScale {8}",
                    smr.bones.Length, m.bindposes.Length, smr.rootBone != null ? smr.rootBone.name : "none", maxInf, zero, worstSum, smr.quality, string.Join(" ", unused), V(smr.transform.lossyScale));
            }
            L("renderer {0} ({1}): {2} tris, {3} verts, {4} submeshes, materials [{5}], parent {6}{7}", r.name, r.GetType().Name, t, m.vertexCount, m.subMeshCount,
              string.Join(", ", r.sharedMaterials.Select(x => x != null ? x.name : "null")), r.transform.parent != null ? r.transform.parent.name : "-", extra);
        }
        L("TOTAL triangles {0}, vertices {1}", tris, verts);
        L("bones referenced by the skinned meshes: {0}", boneUnion.Count);
        var names = boneUnion.Select(b => b.name).ToHashSet();
        var missingInSkin = ExpectedBones.Where(b => !names.Contains(b)).ToList();
        var extraInSkin = names.Where(n => !ExpectedBones.Contains(n)).ToList();
        L("  expected bones not in any skin: [{0}]; skin bones not in the expected list: [{1}]", string.Join(" ", missingInSkin), string.Join(" ", extraInSkin));
        var present = ExpectedBones.Where(b => FindBone(go, b) != null).Count();
        L("expected 59 bones present as transforms: {0}/59; missing: [{1}]", present, string.Join(" ", ExpectedBones.Where(b => FindBone(go, b) == null)));
        bossBones = ExpectedBones.Select(b => FindBone(go, b)).Where(t => t != null).ToArray();
    }

    static void CheckSockets(GameObject go)
    {
        L("--- sockets (rest pose, world space of an unrotated model at the origin) ---");
        var head = FindBone(go, "Head");
        var mouth = FindSocket(go, "Mouth", "Head");
        var headAxis = new Vector3(0f, -Mathf.Sin(20f * Mathf.Deg2Rad), Mathf.Cos(20f * Mathf.Deg2Rad));
        var expect = new (string name, string bone, Vector3 dir)[]
        {
            ("Mouth", "Head", headAxis), ("Head", "Head", headAxis),
            ("Chest", "Chest", new Vector3(0f, Mathf.Sin(-50f * Mathf.Deg2Rad), Mathf.Cos(-50f * Mathf.Deg2Rad))),
            ("TailTip", "Tail8", Vector3.zero), ("EyeL", "Head", Vector3.zero), ("EyeR", "Head", Vector3.zero),
        };
        foreach (var e in expect)
        {
            var s = FindSocket(go, e.name, e.bone);
            if (s == null) { L("SOCKET {0} under {1}: MISSING", e.name, e.bone); continue; }
            string cmp = "";
            if (e.dir != Vector3.zero) cmp = string.Format(IC, ", +Z vs expected {0}: {1:0.0} deg", V(e.dir), Vector3.Angle(s.forward, e.dir));
            if (e.name == "TailTip")
            {
                var t8 = FindBone(go, "Tail8");
                var d = (s.position - t8.position).normalized;
                cmp = string.Format(IC, ", +Z vs Tail8->TailTip {0}: {1:0.0} deg", V(d), Vector3.Angle(s.forward, d));
            }
            if (e.name.StartsWith("Eye")) cmp = string.Format(IC, ", +Z vs 'out of the eye' (from head centre line): x sign {0}", Mathf.Sign(s.forward.x) == Mathf.Sign(s.position.x) ? "ok" : "WRONG");
            L("socket {0} under {1}: pos {2}, +Z {3}, +Y {4} (up {5:0.00}){6}", e.name, e.bone, V(s.position), V(s.forward), V(s.up), s.up.y, cmp);
        }
        if (head != null && mouth != null)
            L("Head bone {0} -> Mouth {1}: direction {2}, Mouth.forward off it by {3:0.0} deg", V(head.position), V(mouth.position), V((mouth.position - head.position).normalized), Vector3.Angle(mouth.forward, mouth.position - head.position));
        foreach (var n in new[] { "Hips", "Head", "Tail8", "Thigh_L", "Thigh_R", "Foot_L", "Foot_R", "WingHand_L", "WingHand_R" })
        {
            var b = FindBone(go, n);
            if (b != null) L("bone {0} at {1}", n, V(b.position));
        }
    }

    static void CheckClips(Dictionary<string, AnimationClip> clips, ClipFile spec)
    {
        L("--- clips ---");
        L("clips in the FBX after import: {0} [{1}]", clips.Count, string.Join(", ", clips.Keys));
        foreach (var c in spec.clips)
        {
            if (!clips.TryGetValue(c.name, out var clip)) { L("CLIP {0}: MISSING", c.name); continue; }
            var s = AnimationUtility.GetAnimationClipSettings(clip);
            var bindings = AnimationUtility.GetCurveBindings(clip);
            int missing = bindings.Count(b => b.type == typeof(Transform) && boss.transform.Find(b.path) == null && b.path != "");
            var missPaths = bindings.Where(b => b.type == typeof(Transform) && b.path != "" && boss.transform.Find(b.path) == null).Select(b => b.path).Distinct().Take(5);
            int pos = bindings.Count(b => b.propertyName.StartsWith("m_LocalPosition"));
            int rot = bindings.Count(b => b.propertyName.StartsWith("m_LocalRotation") || b.propertyName.StartsWith("localEuler"));
            int scl = bindings.Count(b => b.propertyName.StartsWith("m_LocalScale"));
            var animatedPaths = bindings.Where(b => b.type == typeof(Transform)).Select(b => b.path.Split('/').Last()).Distinct().ToHashSet();
            bool crestPos = bindings.Any(b => b.path.EndsWith("/Crest") && b.propertyName.StartsWith("m_LocalPosition"));
            bool ribsPos = bindings.Any(b => b.path.EndsWith("/Ribs") && b.propertyName.StartsWith("m_LocalPosition"));
            bool ribsScale = bindings.Any(b => b.path.EndsWith("/Ribs") && b.propertyName.StartsWith("m_LocalScale"));
            var other = bindings.Where(b => b.type != typeof(Transform)).Select(b => b.type.Name + "." + b.propertyName).Distinct().Take(8);
            bool lenOk = Mathf.Abs(clip.length - c.length) < 0.5f / 30f;
            L("clip {0}: length {1:0.000} s (file {2:0.000}{3}), {4} fps, loopTime {5} (file {6}), isLooping {7}, wrap {8}, legacy {9}, hasGenericRootTransform {10}, hasMotionCurves {11}, hasRootCurves {12}, averageSpeed {13}, averageAngularSpeed {14:0.000}, curves pos/rot/scale {15}/{16}/{17}, animated transforms {18}, missing paths {19} [{20}], Crest pos {21}, Ribs pos {22}, Ribs scale {23}, non-transform curves [{24}], events {25}",
                c.name, clip.length, c.length, lenOk ? "" : " MISMATCH", clip.frameRate, s.loopTime, c.loop, clip.isLooping, clip.wrapMode, clip.legacy,
                clip.hasGenericRootTransform, clip.hasMotionCurves, clip.hasRootCurves, V(clip.averageSpeed), clip.averageAngularSpeed, pos, rot, scl, animatedPaths.Count,
                missing, string.Join(" ", missPaths), crestPos, ribsPos, ribsScale, string.Join(" ", other), clip.events.Length);
        }
        var extra = clips.Keys.Where(k => spec.clips.All(c => c.name != k));
        if (extra.Any()) L("clips not in the clip file: {0}", string.Join(", ", extra));
        long mem = clips.Values.Sum(c => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(c));
        L("memory of the 13 clips (editor estimate): {0:0.00} MB", mem / 1048576.0);

        // transforms animated by the clips that are not bones (sockets, plates): are their curves constant?
        var boneSet = new HashSet<Transform>(bossBones);
        var nonBoneNames = new SortedSet<string>();
        float worstRange = 0f; string worstWhat = "";
        foreach (var clip in clips.Values)
        {
            foreach (var b in AnimationUtility.GetCurveBindings(clip))
            {
                if (b.type != typeof(Transform)) continue;
                var t = boss.transform.Find(b.path);
                if (t == null || boneSet.Contains(t)) continue;
                nonBoneNames.Add(t.name + (t.parent != null ? "@" + t.parent.name : ""));
                var curve = AnimationUtility.GetEditorCurve(clip, b);
                if (curve == null || curve.length == 0) continue;
                float lo = curve.keys.Min(k => k.value), hi = curve.keys.Max(k => k.value);
                if (hi - lo > worstRange) { worstRange = hi - lo; worstWhat = clip.name + " " + b.path.Split('/').Last() + " " + b.propertyName; }
            }
        }
        L("non-bone transforms animated by the clips: {0} [{1}]; largest key range of their curves {2:0.000000} ({3})",
          nonBoneNames.Count, string.Join(" ", nonBoneNames), worstRange, worstWhat);
    }

    struct PoseRec { public Vector3 p; public Quaternion q; public Vector3 s; }
    static Dictionary<Transform, PoseRec> CapturePose(GameObject go)
    {
        var d = new Dictionary<Transform, PoseRec>();
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) d[t] = new PoseRec { p = t.localPosition, q = t.localRotation, s = t.localScale };
        return d;
    }
    static void RestorePose(GameObject go, Dictionary<Transform, PoseRec> pose)
    {
        foreach (var kv in pose) { kv.Key.localPosition = kv.Value.p; kv.Key.localRotation = kv.Value.q; kv.Key.localScale = kv.Value.s; }
    }
    static Dictionary<Transform, PoseRec> BonePose()
    {
        return bossBones.ToDictionary(t => t, t => new PoseRec { p = t.localPosition, q = t.localRotation, s = t.localScale });
    }
    static string PoseDiff(Dictionary<Transform, PoseRec> a, Dictionary<Transform, PoseRec> b)
    {
        float ang = 0, pos = 0, scl = 0; string wa = "", wp = "";
        foreach (var t in a.Keys)
        {
            float da = Quaternion.Angle(a[t].q, b[t].q);
            float dp = (a[t].p - b[t].p).magnitude;
            float ds = (a[t].s - b[t].s).magnitude;
            if (da > ang) { ang = da; wa = t.name; }
            if (dp > pos) { pos = dp; wp = t.name; }
            scl = Math.Max(scl, ds);
        }
        return string.Format(IC, "max rotation {0:0.00} deg ({1}), max offset {2:0.000} m ({3}), max scale {4:0.000}", ang, wa, pos, wp, scl);
    }

    static void GatherVerts(GameObject go, List<Vector3> world, List<(string name, int start, int count)> parts)
    {
        world.Clear(); parts?.Clear();
        foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!bakeCache.TryGetValue(smr, out var m)) { m = new Mesh(); bakeCache[smr] = m; }
            smr.BakeMesh(m, true);
            m.GetVertices(tmp);
            var M = smr.transform.localToWorldMatrix;
            parts?.Add((smr.name, world.Count, tmp.Count));
            foreach (var v in tmp) world.Add(M.MultiplyPoint3x4(v));
        }
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            mf.sharedMesh.GetVertices(tmp);
            var M = mf.transform.localToWorldMatrix;
            parts?.Add((mf.name, world.Count, tmp.Count));
            foreach (var v in tmp) world.Add(M.MultiplyPoint3x4(v));
        }
    }

    static string OwnerOf(List<(string name, int start, int count)> parts, int i)
    {
        foreach (var p in parts) if (i >= p.start && i < p.start + p.count) return p.name;
        return "?";
    }

    static void NumericPass(Dictionary<string, AnimationClip> clips, ClipFile spec, Dictionary<Transform, PoseRec> restPose)
    {
        L("--- rest pose and per-clip measurements (baked skinning, every frame; heights relative to Root's ground plane) ---");
        RestorePose(boss, restPose);
        var world = new List<Vector3>();
        var parts = new List<(string name, int start, int count)>();
        GatherVerts(boss, world, parts);
        var rest = world.ToArray();
        var rb = Bounds(world);
        L("rest pose bounds: min {0} max {1}; length (z) {2:0.00} m, span (x) {3:0.00} m, height {4:0.00} m; front-most z {5:0.00} at {6}",
          V(rb.min), V(rb.max), rb.size.z, rb.size.x, rb.size.y, rb.max.z, OwnerOf(parts, IndexOfMax(world, v => v.z)));

        // edges for a skinning sanity check, rest lengths from the bind pose (edges under 2 cm are left out)
        var edges = new List<(int a, int b, float len)>();
        var edgeBones = new Dictionary<int, string>();
        foreach (var p in parts)
        {
            var smr = boss.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(s => s.name == p.name);
            if (smr == null) continue;
            var M = smr.transform.localToWorldMatrix;
            var bind = smr.sharedMesh.vertices.Select(v => M.MultiplyPoint3x4(v)).ToArray();
            var bw = smr.sharedMesh.boneWeights;
            for (int i = 0; i < bw.Length; i++) edgeBones[p.start + i] = smr.bones[bw[i].boneIndex0].name;
            var tri = smr.sharedMesh.triangles;
            var seen = new HashSet<long>();
            for (int i = 0; i < tri.Length; i += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = tri[i + k], b = tri[i + (k + 1) % 3];
                    long key = Math.Min(a, b) * 1000000L + Math.Max(a, b);
                    if (!seen.Add(key)) continue;
                    float len = (bind[a] - bind[b]).magnitude;
                    if (len > 0.02f) edges.Add((p.start + a, p.start + b, len));
                }
        }
        L("edges checked for stretch: {0} (bind-pose length over 2 cm)", edges.Count);

        var poses = new Dictionary<string, (Dictionary<Transform, PoseRec> first, Dictionary<Transform, PoseRec> last)>();
        var rootT = FindBone(boss, "Root");
        var rootRest = rootT != null ? (rootT.localPosition, rootT.localRotation) : (Vector3.zero, Quaternion.identity);
        foreach (var c in spec.clips)
        {
            if (!clips.TryGetValue(c.name, out var clip)) continue;
            int frames = Mathf.RoundToInt(clip.length * 30f);
            float minY = float.MaxValue, maxY = float.MinValue, maxW = 0, maxStretch = 0, bandMax = float.MinValue, rootMove = 0;
            string minWhat = "", stretchWhat = ""; int minF = 0, stretchF = 0, nan = 0, bandF = 0, under2cm = 0;
            float minYAfter05 = float.MaxValue;
            for (int f = 0; f <= frames; f++)
            {
                float t = Mathf.Min(f / 30f, clip.length);
                Sample(clip, t);
                if (rootT != null) rootMove = Math.Max(rootMove, Math.Max((rootT.localPosition - rootRest.Item1).magnitude, Quaternion.Angle(rootT.localRotation, rootRest.Item2) * 0.01f));
                GatherVerts(boss, world, parts);
                for (int i = 0; i < world.Count; i++)
                {
                    var v = world[i];
                    if (float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z)) { nan++; continue; }
                    if (v.y < minY) { minY = v.y; minWhat = OwnerOf(parts, i); minF = f; }
                    if (v.y > maxY) maxY = v.y;
                    if (t >= 0.5f && v.y < minYAfter05) minYAfter05 = v.y;
                    if (v.z >= 1.4f && v.z <= 2.4f && v.y > bandMax) { bandMax = v.y; bandF = f; }
                }
                var b = Bounds(world);
                maxW = Math.Max(maxW, b.size.x);
                if (world.Min(v => v.y) < -0.02f) under2cm++;
                foreach (var e in edges)
                {
                    float now = (world[e.a] - world[e.b]).magnitude;
                    float r = now / e.len;
                    if (r > maxStretch)
                    {
                        maxStretch = r; stretchF = f;
                        stretchWhat = string.Format(IC, "{0} {1}-{2}, {3:0.000} -> {4:0.000} m", OwnerOf(parts, e.a),
                            edgeBones.TryGetValue(e.a, out var ba) ? ba : "?", edgeBones.TryGetValue(e.b, out var bb) ? bb : "?", e.len, now);
                    }
                }
                if (f == 0) poses[c.name] = (BonePose(), null);
            }
            poses[c.name] = (poses[c.name].first, BonePose());
            string band = (c.name == "Death" || c.name == "Downed" || c.name == "Crash")
                ? string.Format(IC, ", highest point between z 1.4 and 2.4: {0:0.000} m (frame {1})", bandMax, bandF) : "";
            string crash = c.name == "Crash" ? string.Format(IC, ", lowest from 0.5 s: {0:0.000}", minYAfter05) : "";
            L("clip {0}: lowest {1:0.000} m ({2}, frame {3}), frames more than 2 cm under: {4}/{5}{6}, highest {7:0.00} m, widest {8:0.00} m (x {9:0.00} m at 0.35), max edge stretch x{10:0.00} ({11}, frame {12}), NaN verts {13}, Root moved {14:0.0000}{15}",
              c.name, minY, minWhat, minF, under2cm, frames + 1, crash, maxY, maxW, maxW * 0.35f, maxStretch, stretchWhat, stretchF, nan, rootMove, band);
        }

        L("--- loops and chain poses (bone local transforms, after Unity's keyframe reduction) ---");
        void Cmp(string label, string a, bool aLast, string b, bool bLast)
        {
            if (!poses.ContainsKey(a) || !poses.ContainsKey(b)) { L("{0}: clip missing", label); return; }
            var pa = aLast ? poses[a].last : poses[a].first;
            var pb = bLast ? poses[b].last : poses[b].first;
            L("{0}: {1}", label, PoseDiff(pa, pb));
        }
        foreach (var c in spec.clips.Where(c => c.loop)) Cmp("loop " + c.name + " first vs last", c.name, false, c.name, true);
        foreach (var n in new[] { "TakeOff", "FireBreath", "FireballShot", "Roar", "GetHit" }) Cmp("I0: Idle 0 vs " + n + " 0", "Idle", false, n, false);
        foreach (var n in new[] { "Land", "FireBreath", "FireballShot", "Roar", "GetHit" }) Cmp("I0: Idle 0 vs " + n + " end", "Idle", false, n, true);
        Cmp("H0: Hover 0 vs TakeOff end", "Hover", false, "TakeOff", true);
        Cmp("H0: Hover 0 vs Land 0", "Hover", false, "Land", false);
        Cmp("D0: Dive 0 vs Crash 0", "Dive", false, "Crash", false);
        Cmp("X0: Downed 0 vs Crash end", "Downed", false, "Crash", true);
        Cmp("X0: Downed 0 vs Death 0", "Downed", false, "Death", false);
        RestorePose(boss, restPose);
    }

    static int IndexOfMax(List<Vector3> l, Func<Vector3, float> f)
    {
        int best = 0; float bv = float.MinValue;
        for (int i = 0; i < l.Count; i++) { float v = f(l[i]); if (v > bv) { bv = v; best = i; } }
        return best;
    }

    static Bounds Bounds(List<Vector3> pts)
    {
        var b = new Bounds(pts[0], Vector3.zero);
        foreach (var p in pts) if (!float.IsNaN(p.x)) b.Encapsulate(p);
        return b;
    }

    // ----------------------------------------------------------------- renders

    static Texture2D RenderTex(Vector3 pos, Vector3 target, float fov, int w, int h)
    {
        cam.transform.position = pos;
        cam.transform.rotation = Quaternion.LookRotation(target - pos, Vector3.up);
        cam.fieldOfView = fov;
        var desc = new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 };
        var rt = RenderTexture.GetTemporary(desc);
        cam.targetTexture = rt;
        cam.aspect = (float)w / h;
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        cam.targetTexture = null;
        RenderTexture.ReleaseTemporary(rt);
        return tex;
    }

    static float Mean(Texture2D t)
    {
        var px = t.GetPixels32();
        double s = 0;
        for (int i = 0; i < px.Length; i += 7) s += px[i].r + px[i].g + px[i].b;
        return (float)(s / (px.Length / 7.0) / 3.0);
    }

    static void Shot(string file, Vector3 pos, Vector3 target, float fov, string label, int w = 1280, int h = 720)
    {
        var t = RenderTex(pos, target, fov, w, h);
        File.WriteAllBytes(Path.Combine(outDir, file + ".png"), t.EncodeToPNG());
        labels.AppendLine(file + ".png\t1\t1\t" + label);
        L("shot {0}: mean {1:0.0}/255", file, Mean(t));
        UnityEngine.Object.DestroyImmediate(t);
    }

    static void SaveSheet(string file, List<Texture2D> tiles, int cols, int rows, List<string> tileLabels)
    {
        int tw = tiles[0].width, th = tiles[0].height;
        var sheet = new Texture2D(tw * cols, th * rows, TextureFormat.RGB24, false);
        var fill = new Color32[tw * cols * th * rows];
        sheet.SetPixels32(fill);
        for (int i = 0; i < tiles.Count; i++)
        {
            int cx = i % cols, cy = rows - 1 - i / cols;
            sheet.SetPixels32(cx * tw, cy * th, tw, th, tiles[i].GetPixels32());
        }
        sheet.Apply();
        File.WriteAllBytes(Path.Combine(outDir, file + ".png"), sheet.EncodeToPNG());
        labels.AppendLine(file + ".png\t" + cols + "\t" + rows + "\t" + string.Join("|", tileLabels));
        L("sheet {0}: {1} tiles, mean {2:0.0}/255", file, tiles.Count, Mean(sheet));
        foreach (var t in tiles) UnityEngine.Object.DestroyImmediate(t);
        UnityEngine.Object.DestroyImmediate(sheet);
    }

    static GameObject MakeGizmo(Transform parent, Vector3 localPos, Vector3 localScale, Material m)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        g.transform.localScale = localScale;
        g.GetComponent<Renderer>().sharedMaterial = m;
        g.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        return g;
    }

    static void Renders(Dictionary<string, AnimationClip> clips, ClipFile spec, Dictionary<Transform, PoseRec> restPose)
    {
        L("--- renders ---");
        var world = new List<Vector3>();
        AnimationClip C(string n) => clips.TryGetValue(n, out var c) ? c : null;
        var idle = C("Idle");
        var playerEye = new Vector3(0f, 1.6f, 10f);
        var playerLook = new Vector3(0f, 3f, 0f);

        if (idle != null)
        {
            Sample(idle, 0f);
            C("Idle").SampleAnimation(whelp, 0f); PlaceWhelp();
            Shot("02_idle_player_10m", playerEye, playerLook, 58f, "Idle 0 s, player's camera 10 m (1.6 m eye, 58 deg)");
            Shot("03_idle_player_14m", new Vector3(0, 1.6f, 14f), playerLook, 58f, "Idle 0 s, player's camera 14 m");
            Shot("04_idle_34", P34(1f), new Vector3(0, 2.8f, 0.5f), 45f, "Idle 0 s, three-quarter, night");
            Shot("05_idle_side", new Vector3(16f, 3.2f, 0.3f), new Vector3(0, 2.8f, 0.3f), 42f, "Idle 0 s, side (dragon's right)");
            Shot("06_idle_back34", new Vector3(-10f, 8f, -12f), new Vector3(0, 2.5f, 0f), 45f, "Idle 0 s, from behind and above");
            var headB = FindBone(boss, "Head");
            var mouth = FindSocket(boss, "Mouth", "Head");
            var hp = headB.position; var mp = mouth != null ? mouth.position : hp + Vector3.forward;
            var mid = (hp + mp) * 0.5f;
            Shot("07_head_close", mid + new Vector3(2.0f, 0.5f, 2.6f), mid, 38f, "Idle 0 s, head close-up (3 m)");
            Shot("08_head_player_tele", playerEye, mid, 12f, "Idle 0 s, the face from the player's eye at 10 m, long lens");

            // sockets with axis gizmos (blue +Z, green +Y, red +X)
            var gizmos = new List<GameObject>();
            foreach (var (n, b) in new[] { ("Mouth", "Head"), ("Head", "Head"), ("Chest", "Chest"), ("TailTip", "Tail8"), ("EyeL", "Head"), ("EyeR", "Head") })
            {
                var s = FindSocket(boss, n, b);
                if (s == null) continue;
                float k = n.StartsWith("Eye") ? 0.4f : 1f;
                gizmos.Add(MakeGizmo(s, new Vector3(0, 0, 0.35f * k), new Vector3(0.04f, 0.04f, 0.7f * k), unlitBlue));
                gizmos.Add(MakeGizmo(s, new Vector3(0, 0.2f * k, 0), new Vector3(0.03f, 0.4f * k, 0.03f), unlitGreen));
                gizmos.Add(MakeGizmo(s, new Vector3(0.12f * k, 0, 0), new Vector3(0.24f * k, 0.025f, 0.025f), unlitRed));
            }
            Shot("09_sockets_34", new Vector3(5.5f, 4.2f, 7.5f), new Vector3(0, 2.8f, 1.8f), 45f, "sockets in Idle 0 s: blue +Z, green +Y, red +X (Mouth, Head, Chest, EyeL/R, TailTip)");
            Shot("09b_sockets_tail", new Vector3(-5f, 3f, -9f), new Vector3(0, 1.2f, -4.5f), 40f, "TailTip socket: blue +Z should point away along the tail");
            foreach (var g in gizmos) UnityEngine.Object.DestroyImmediate(g);
        }

        // whelp
        if (idle != null)
        {
            var wf = whelp.transform;
            var wHead = FindBone(whelp, "Head").position;
            var front = wf.position + wf.forward * 5.5f + Vector3.up * 0.6f;
            Shot("10_whelp_front", new Vector3(front.x, 1.6f, front.z), wf.position + Vector3.up * 1.1f + wf.forward * 0.6f, 50f, "whelp (0.35, rust tint, plates off, emission x1.6) Idle 0 s on a 1 m ledge, 5.5 m");
            var fb = C("FireballShot");
            if (fb != null) { fb.SampleAnimation(whelp, 0.55f); PlaceWhelp(); Shot("11_whelp_fireball", new Vector3(front.x, 1.6f, front.z), wf.position + Vector3.up * 1.1f + wf.forward * 0.6f, 50f, "whelp FireballShot 0.55 s (launch)"); }
            idle.SampleAnimation(whelp, 0f); PlaceWhelp();
            Shot("12_wide_both", new Vector3(-2f, 4f, 24f), new Vector3(-3.5f, 2.6f, 0f), 45f, "boss and whelp, wide");
        }

        // prone with a rail at the portcullis line
        var downed = C("Downed");
        if (downed != null)
        {
            Sample(downed, 0f);
            var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rail.transform.position = new Vector3(0, 2.26f, 1.9f);
            rail.transform.localScale = new Vector3(10f, 0.12f, 0.12f);
            var iron = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            iron.SetColor("_BaseColor", Hex("6A6460"));
            rail.GetComponent<Renderer>().sharedMaterial = iron;
            Shot("13_prone_rail_side", new Vector3(14f, 2.2f, 1.9f), new Vector3(0, 1.6f, 0.8f), 40f, "Downed 0 s (X0) side; mock rail bottom at 2.20 m, 1.9 m in front of Root");
            Shot("13b_prone_rail_34", new Vector3(8f, 6f, 10f), new Vector3(0, 1.2f, 1f), 45f, "Downed 0 s (X0) with the mock rail, three-quarter");
            UnityEngine.Object.DestroyImmediate(rail);
        }

        // player views of key moments
        void PV(string file, string clip, float t, float lift, Vector3 eye, Vector3 look, string label)
        {
            var c = C(clip); if (c == null) return;
            Sample(c, t, lift);
            Shot(file, eye, look, 58f, label);
        }
        PV("14_stunned_player_10m", "Stunned", 1.5f, 0f, playerEye, playerLook, "Stunned 1.5 s, player's camera 10 m");
        PV("15_roar_player_10m", "Roar", 1.3f, 0f, playerEye, playerLook, "Roar 1.3 s, player's camera 10 m");
        PV("16_fire_player_10m", "FireBreath", 1.6f, 0f, playerEye, playerLook, "FireBreath 1.6 s, player's camera 10 m");
        PV("17_hover_player_12m", "Hover", 0.47f, 3f, new Vector3(0, 1.6f, 12f), new Vector3(0, 4.5f, 0), "Hover 0.47 s lifted 3 m, player's camera 12 m");
        PV("18_death_end_34", "Death", 3.6f, 0f, P34(1f), new Vector3(0, 1.2f, 0.5f), "Death 3.6 s (end), three-quarter");

        // player-view overview of every clip at a key time
        var keys = new (string clip, float t, float lift)[]
        {
            ("Idle", 0f, 0f), ("Hover", 0.47f, 1f), ("TakeOff", 0.85f, 0f), ("Land", 1.0f, 0f), ("FireBreath", 1.6f, 0f), ("FireballShot", 0.55f, 0f),
            ("Roar", 1.3f, 0f), ("GetHit", 0.13f, 0f), ("Stunned", 1.5f, 0f), ("Dive", 0.5f, 3f), ("Crash", 1.9f, 0f), ("Death", 3.6f, 0f), ("Downed", 1.5f, 0f),
        };
        var tiles = new List<Texture2D>(); var labs = new List<string>();
        foreach (var k in keys)
        {
            var c = C(k.clip); if (c == null) continue;
            Sample(c, k.t, k.lift);
            tiles.Add(RenderTex(playerEye, playerLook, 58f, 480, 270));
            labs.Add(string.Format(IC, "{0} {1:0.00}s{2}", k.clip, k.t, k.lift > 0 ? " +" + k.lift + "m" : ""));
        }
        SaveSheet("20_player_overview", tiles, 4, 4, labs);

        // per-clip sheets: four samples, auto-framed three-quarter front view
        var dir = new Vector3(0.62f, 0.26f, 0.74f).normalized;
        int idx = 0;
        foreach (var cs in spec.clips)
        {
            var c = C(cs.name); if (c == null) continue;
            float lift = cs.name == "Dive" ? 4f : 0f;
            var times = new[] { 0f, c.length / 3f, 2f * c.length / 3f, c.length };
            Bounds? ub = null;
            foreach (var t in times)
            {
                Sample(c, t, lift);
                GatherVerts(boss, world, null);
                var b = Bounds(world);
                if (ub == null) ub = b; else { var u = ub.Value; u.Encapsulate(b); ub = u; }
            }
            var center = ub.Value.center;
            float r = ub.Value.extents.magnitude * 0.88f;
            float fov = 34f;
            float dist = r / Mathf.Sin(fov * 0.5f * Mathf.Deg2Rad);
            var pos = center + dir * dist;
            tiles = new List<Texture2D>(); labs = new List<string>();
            foreach (var t in times)
            {
                Sample(c, t, lift);
                tiles.Add(RenderTex(pos, center, fov, 960, 540));
                labs.Add(string.Format(IC, "{0}  t = {1:0.00} s / {2:0.00}{3}", cs.name, t, c.length, lift > 0 ? "  (lifted " + lift + " m)" : ""));
            }
            idx++;
            SaveSheet(string.Format(IC, "3{0:00}_sheet_{1}", idx, cs.name), tiles, 2, 2, labs);
        }
        RestorePose(boss, restPose);
    }
}
