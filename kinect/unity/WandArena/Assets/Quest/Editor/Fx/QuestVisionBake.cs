using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WandQuest;

/// <summary>
/// The vision's picture (QUEST-SPEC-ACTS-2-3.md 3.5, 8.4): an editor step after LEVEL has built the yard and the
/// cave. It renders, once, 1024 x 1024 into T_QuestVision.png:
///  - rgb: the cave high in the cliff, seen from the yard at night (the yard's moon), the great dark crystal's
///    light deep inside the cave's mouth
///  - a:   the dragon's silhouette, wings spread (its Hover pose), centred: QuestVisionFx moves it across the picture
/// No second camera at run time: the card shows this texture with the swirl shader (Quest/Vision).
/// Without a graphics device (-nographics, the usual batch check) it keeps the picture already there, or paints a
/// simple stand-in if there is none; it writes the file only when the new picture differs, so a rebuild of the
/// same scene leaves git alone. Run alone (with graphics): -executeMethod QuestVisionBake.Run (the open quest scene).
/// </summary>
public static class QuestVisionBake
{
    public const int Size = 1024;
    public static string TexturePath => QuestPaths.Folder("Textures", "Fx") + "/T_QuestVision.png";

    // Where the picture is taken from: in the yard, looking up at the cave's mouth (8.3: (-7, 10.5, 108)).
    // Far enough back to show the cliff round it, about level with the cave's floor so the crystal's light shows inside.
    private static readonly Vector3 EyeFallback = new Vector3(-3.6f, 12.4f, 86.5f);
    private static readonly Vector3 LookAtFallback = new Vector3(-7f, 13.0f, 108f);
    private const int MaskLayer = 31;
    private static Material silhouetteMaterial;      // the copy's white material, destroyed after the render

    public static void Run()
    {
        QuestLevel level = Object.FindFirstObjectByType<QuestLevel>(FindObjectsInactive.Include);
        if (level == null) { Debug.LogWarning("[QuestVisionBake] no QuestLevel in the open scene"); return; }
        Bake(level);
    }

    /// <summary>Bakes (or keeps) the picture and returns it, imported.</summary>
    public static Texture2D Bake(QuestLevel level)
    {
        ArenaEditorUtil.EnsureFolder(QuestPaths.Folder("Textures", "Fx"));
        string path = TexturePath;
        bool graphics = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
        Texture2D picture = null;
        if (graphics)
        {
            // URP's material validation in the editor (BaseShaderGUI.SetMaterialKeywords, met by the render) turns
            // _EMISSION off on a material whose GI flags are None (the arena's M_Coals, LEVEL's M_QFinalCrystal), and the
            // build then saved them so: the player's coals and final crystal lost their glow. The keywords are put back
            // after the render (integration fix, b2w:integrate).
            Dictionary<Material, string[]> keywords = SceneKeywords();
            try { picture = Render(level); }
            catch (System.Exception e) { Debug.LogWarning("[QuestVisionBake] the render failed (" + e.Message + "): keeping or painting the picture"); }
            finally { RestoreKeywords(keywords); }
        }
        if (picture == null)
        {
            if (File.Exists(path))
            {
                Debug.Log("[QuestVisionBake] no graphics device: kept " + path);
                return Import(path);
            }
            picture = Paint();
            Debug.Log("[QuestVisionBake] no graphics device and no picture yet: painted a stand-in into " + path);
        }
        else Debug.Log("[QuestVisionBake] rendered the cave and the dragon's silhouette into " + path);
        WriteIfChanged(picture, path);
        Object.DestroyImmediate(picture);
        return Import(path);
    }

    /// <summary>The keywords of every material asset on a renderer in the open scene.</summary>
    private static Dictionary<Material, string[]> SceneKeywords()
    {
        var keywords = new Dictionary<Material, string[]>();
        foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            foreach (Material m in r.sharedMaterials)
                if (m != null && !keywords.ContainsKey(m) && EditorUtility.IsPersistent(m)) keywords[m] = m.shaderKeywords;
        return keywords;
    }

    /// <summary>Puts back the keywords the render changed.</summary>
    private static void RestoreKeywords(Dictionary<Material, string[]> keywords)
    {
        var changed = new List<string>();
        foreach (KeyValuePair<Material, string[]> pair in keywords)
        {
            if (pair.Key == null || pair.Key.shaderKeywords.SequenceEqual(pair.Value)) continue;
            pair.Key.shaderKeywords = pair.Value;
            EditorUtility.SetDirty(pair.Key);
            changed.Add(pair.Key.name);
        }
        if (changed.Count > 0)
            Debug.Log("[QuestVisionBake] put back the keywords that URP's validation changed during the render: " + string.Join(", ", changed));
    }

    private static Texture2D Import(string path)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null)
        {
            bool dirty = importer.sRGBTexture != true || importer.alphaIsTransparency || importer.wrapMode != TextureWrapMode.Clamp
                         || importer.maxTextureSize != Size || importer.alphaSource != TextureImporterAlphaSource.FromInput || importer.mipmapEnabled != true;
            if (dirty)
            {
                importer.sRGBTexture = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = true;
                importer.maxTextureSize = Size;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static void WriteIfChanged(Texture2D picture, string path)
    {
        if (File.Exists(path))
        {
            var old = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (old.LoadImage(File.ReadAllBytes(path)) && old.width == picture.width && old.height == picture.height)
            {
                Color32[] a = old.GetPixels32(), b = picture.GetPixels32();
                long sum = 0;
                for (int i = 0; i < a.Length; i += 7)
                    sum += Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b) + Mathf.Abs(a[i].a - b[i].a);
                float mean = sum / (float)(a.Length / 7 + 1) / 4f;
                Object.DestroyImmediate(old);
                if (mean < 1.5f)
                {
                    Debug.Log("[QuestVisionBake] the picture is unchanged (mean difference " + mean.ToString("0.00") + "): file left alone");
                    return;
                }
            }
            else Object.DestroyImmediate(old);
        }
        File.WriteAllBytes(path, picture.EncodeToPNG());
    }

    // ------------------------------------------------------------------ the render

    private static Texture2D Render(QuestLevel level)
    {
        // What is on now, to put back afterwards.
        var roomStates = new bool[level.rooms.Length];
        for (int i = 0; i < level.rooms.Length; i++) roomStates[i] = level.rooms[i] != null && level.rooms[i].activeSelf;
        AmbientMode ambientMode = RenderSettings.ambientMode;
        Color sky = RenderSettings.ambientSkyColor, equator = RenderSettings.ambientEquatorColor, groundColor = RenderSettings.ambientGroundColor;
        Color fogColor = RenderSettings.fogColor;
        float fogDensity = RenderSettings.fogDensity;
        bool fog = RenderSettings.fog;
        Light moon = level.moon;
        Quaternion moonRotation = moon != null ? moon.transform.rotation : Quaternion.identity;
        Texture moonCookie = moon != null ? moon.cookie : null;
        float moonIntensity = moon != null ? moon.intensity : 0f;
        Color moonColor = moon != null ? moon.color : Color.white;
        LightShadows moonShadows = moon != null ? moon.shadows : LightShadows.None;

        var cameraObject = new GameObject("QuestVisionBakeCamera") { hideFlags = HideFlags.HideAndDontSave };
        GameObject bakeLight = null;
        RenderTexture rt = null;
        GameObject copy = null;
        try
        {
            // Only the yard and the cave; the night's light.
            for (int i = 0; i < level.rooms.Length; i++)
                if (level.rooms[i] != null) level.rooms[i].SetActive(i == 6 || i == 7);
            if (level.actLights != null && level.actLights.Length >= 3)
            {
                QuestAmbient a = level.actLights[2].dark;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = a.sky * 2.4f;
                RenderSettings.ambientEquatorColor = a.equator * 2.4f;
                RenderSettings.ambientGroundColor = a.ground * 2.4f;
                RenderSettings.fogColor = a.fog;
                RenderSettings.fogDensity = Mathf.Min(a.fogDensity, 0.01f);
            }
            if (moon != null && level.moonYard.IsSet)
            {
                moon.transform.rotation = level.moonYard.rotation;
                moon.cookie = null;
                moon.intensity = level.moonYard.intensity * 1.3f;
                moon.color = level.moonYard.color;
                moon.shadows = LightShadows.None;
            }

            // The great dark crystal's light deep in the cave (what the dragon's shape crosses), and the cave's own lamps a little up.
            QuestTarget crystal = level.TargetFor(QuestStage.FinalCrystal);
            if (crystal != null)
            {
                bakeLight = new GameObject("QuestVisionBakeLight") { hideFlags = HideFlags.HideAndDontSave };
                bakeLight.transform.position = crystal.AimPoint + new Vector3(0f, 1f, -2.5f);
                Light l = bakeLight.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(0.55f, 1f, 0.9f);
                l.intensity = 16f;
                l.range = 24f;
                l.shadows = LightShadows.None;
                // And the mouth glowing with it, so the cave reads from the yard.
                var mouth = new GameObject("Mouth");
                mouth.transform.SetParent(bakeLight.transform, false);
                mouth.transform.position = new Vector3(crystal.AimPoint.x, crystal.AimPoint.y + 1.5f, crystal.AimPoint.z - 10f);
                Light ml = mouth.AddComponent<Light>();
                ml.type = LightType.Point;
                ml.color = new Color(0.5f, 0.95f, 0.88f);
                ml.intensity = 4f;
                ml.range = 11f;
                ml.shadows = LightShadows.None;
            }

            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            var data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            camera.fieldOfView = 34f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 120f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.01f, 0.015f, 0.03f, 1f);
            camera.cullingMask = ~((1 << MaskLayer) | (1 << 5));      // not the UI, not the silhouette's layer
            Vector3 eye = EyeFallback, look = LookAtFallback;
            if (crystal != null) look = new Vector3(crystal.AimPoint.x, crystal.AimPoint.y + 1.2f, crystal.AimPoint.z - 13f);
            cameraObject.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));
            rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            camera.targetTexture = rt;
            camera.Render();
            Texture2D scene = Read(rt);

            // The silhouette: a copy of the dragon in its Hover pose, alone, white on black.
            camera.backgroundColor = Color.black;
            camera.cullingMask = 1 << MaskLayer;
            camera.fieldOfView = 30f;
            copy = DragonCopy(level);
            Texture2D mask = null;
            if (copy != null)
            {
                Bounds b = Bounds(copy);
                float distance = Mathf.Max(b.extents.x, b.extents.z) / Mathf.Tan(15f * Mathf.Deg2Rad) * 1.05f;
                Vector3 from = b.center + new Vector3(0f, -0.35f, -1f).normalized * distance;
                cameraObject.transform.SetPositionAndRotation(from, Quaternion.LookRotation(b.center - from, Vector3.up));
                camera.Render();
                mask = Read(rt);
            }

            // Together: rgb = the cave, a = the silhouette.
            var picture = new Texture2D(Size, Size, TextureFormat.RGBA32, true);
            Color32[] px = scene.GetPixels32();
            Color32[] m = mask != null ? mask.GetPixels32() : null;
            for (int i = 0; i < px.Length; i++) px[i].a = m != null ? (byte)Mathf.Max(m[i].r, Mathf.Max(m[i].g, m[i].b)) : (byte)0;
            picture.SetPixels32(px);
            picture.Apply();
            Object.DestroyImmediate(scene);
            if (mask != null) Object.DestroyImmediate(mask);
            if (m == null) PaintSilhouette(picture);
            return picture;
        }
        finally
        {
            if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
            if (copy != null) Object.DestroyImmediate(copy);
            if (silhouetteMaterial != null) Object.DestroyImmediate(silhouetteMaterial);
            if (bakeLight != null) Object.DestroyImmediate(bakeLight);
            Object.DestroyImmediate(cameraObject);
            for (int i = 0; i < level.rooms.Length; i++) if (level.rooms[i] != null) level.rooms[i].SetActive(roomStates[i]);
            RenderSettings.ambientMode = ambientMode;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = groundColor;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.fog = fog;
            if (moon != null)
            {
                moon.transform.rotation = moonRotation;
                moon.cookie = moonCookie;
                moon.intensity = moonIntensity;
                moon.color = moonColor;
                moon.shadows = moonShadows;
            }
        }
    }

    private static Texture2D Read(RenderTexture rt)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = rt;
        var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
        t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
        t.Apply();
        RenderTexture.active = previous;
        return t;
    }

    /// <summary>A copy of the boss model (the real one, else the grey box), far away, posed in Hover, white and unlit, on the mask layer.</summary>
    private static GameObject DragonCopy(QuestLevel level)
    {
        if (level.dragon == null) return null;
        QuestDragonModel model = QuestDragonModel.Pick(level.dragon, false) ?? QuestDragonModel.Pick(level.dragon, true);
        if (model == null) return null;
        GameObject copy = Object.Instantiate(model.gameObject);
        copy.hideFlags = HideFlags.HideAndDontSave;
        copy.SetActive(true);
        copy.transform.SetPositionAndRotation(new Vector3(0f, -400f, 0f), Quaternion.Euler(0f, 180f, 0f));
        copy.transform.localScale = Vector3.one;
        Animator animator = copy.GetComponentInChildren<Animator>(true);
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
                if (clip != null && clip.name.EndsWith("Hover"))
                {
                    clip.SampleAnimation(animator.gameObject, clip.length * 0.3f);
                    break;
                }
        }
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        var white = new Material(unlit) { hideFlags = HideFlags.HideAndDontSave };
        silhouetteMaterial = white;
        white.SetColor("_BaseColor", Color.white);
        white.SetFloat("_Cull", 0f);        // the wings' membranes are one-sided
        foreach (Transform t in copy.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = MaskLayer;
        foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true))
        {
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = white;
            r.sharedMaterials = mats;
            r.enabled = true;
            if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;
        }
        return copy;
    }

    private static Bounds Bounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
        Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.one);
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // ------------------------------------------------------------------ the stand-in (no graphics device)

    /// <summary>A painted stand-in: a night sky, a dark cliff with the cave's mouth glowing teal-gold, a crystal inside; the silhouette in alpha.</summary>
    private static Texture2D Paint()
    {
        var t = new Texture2D(Size, Size, TextureFormat.RGBA32, true);
        var px = new Color[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size, v = y / (float)Size;
                Color c = Color.Lerp(new Color(0.02f, 0.03f, 0.06f), new Color(0.06f, 0.09f, 0.16f), v);
                // The cliff: a dark mass with a ragged top edge.
                float edge = 0.78f + 0.06f * Mathf.PerlinNoise(u * 6f, 1.3f) + 0.03f * Mathf.PerlinNoise(u * 21f, 4.1f) - 0.25f * Mathf.Abs(u - 0.5f);
                if (v < edge) c = Color.Lerp(new Color(0.03f, 0.03f, 0.035f), new Color(0.07f, 0.07f, 0.08f), Mathf.PerlinNoise(u * 9f, v * 9f));
                // The cave's mouth: an arch with light inside.
                float dx = (u - 0.5f) / 0.17f, dy = (v - 0.38f) / 0.2f;
                float arch = dy < 0f ? Mathf.Abs(dx) : Mathf.Sqrt(dx * dx + dy * dy);
                if (arch < 1f && v > 0.2f)
                {
                    float glow = Mathf.Pow(1f - arch, 0.6f);
                    c = Color.Lerp(new Color(0.08f, 0.2f, 0.2f), new Color(0.75f, 0.95f, 0.85f), glow * 0.7f);
                    // The crystal: a tall dark shard in the light.
                    float cx = Mathf.Abs(u - 0.5f) / 0.045f, cy = (v - 0.22f) / 0.26f;
                    if (cy > 0f && cy < 1f && cx < 1f - cy * 0.85f) c = Color.Lerp(new Color(0.05f, 0.09f, 0.1f), new Color(0.3f, 0.6f, 0.55f), 0.3f + 0.5f * (1f - cx));
                }
                px[y * Size + x] = c;
            }
        t.SetPixels(px);
        PaintSilhouette(t);
        return t;
    }

    /// <summary>The dragon's shape into alpha: a body, a neck and head, a tail and two wide scalloped wings.</summary>
    private static void PaintSilhouette(Texture2D t)
    {
        Color32[] px = t.GetPixels32();
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size - 0.5f, v = y / (float)Size - 0.5f;
                bool body = (u * u) / 0.012f + (v * v) / 0.004f < 1f;
                bool neck = u < -0.05f && u > -0.28f && Mathf.Abs(v - (u + 0.05f) * -0.35f) < 0.025f;
                bool head = ((u + 0.3f) * (u + 0.3f)) / 0.0025f + ((v - 0.08f) * (v - 0.08f)) / 0.0012f < 1f;
                bool tail = u > 0.08f && u < 0.45f && Mathf.Abs(v + 0.02f + Mathf.Sin(u * 9f) * 0.03f) < 0.012f * (1f - (u - 0.08f) / 0.4f) + 0.003f;
                float span = Mathf.Abs(u);
                float wingTop = 0.05f + span * 0.9f;
                float scallop = 0.02f * Mathf.Abs(Mathf.Sin(span * 40f));
                bool wing = span < 0.42f && v > 0f && v < wingTop * (1f - span / 0.46f) + 0.05f && v > span * 0.4f - 0.02f + scallop;
                bool shape = body || neck || head || tail || wing;
                px[y * Size + x].a = shape ? (byte)255 : (byte)0;
            }
        t.SetPixels32(px);
        t.Apply();
    }
}
