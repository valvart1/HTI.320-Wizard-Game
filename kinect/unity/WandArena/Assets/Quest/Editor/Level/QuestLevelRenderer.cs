using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The quest's own URP renderer, Assets/Quest/Settings/Level/QuestRenderer.asset: the arena's renderer
/// (Forward+, depth copied after the opaque things) plus one renderer feature, screen-space ambient occlusion.
///
/// Why. Only the moon casts shadows in the temple, so under fire light nothing darkened where a prop met the
/// floor or a pillar its plinth, and everything looked pasted on. Ambient occlusion darkens exactly those
/// places (creases, the foot of things, the joints between stones) from the depth picture alone, for every
/// mesh at once and without a shadow map.
///
/// What it costs. It runs at half resolution with 8 samples and is laid over the picture after the opaque
/// things ("after opaque"), so no shader has to know about it and no depth pre-pass is needed: it reads the
/// depth copy the soft particles already use. Measured on the MX150 at 1280x720: see QUEST-README.md.
///
/// The renderer is slot 1 of the pipeline asset's renderer list and only the quest's camera uses it
/// (QuestLevelBuilder sets the camera's renderer); the arena keeps slot 0 and looks as it did.
/// To switch it off: set Intensity to 0 here, or give the camera renderer 0 again.
/// </summary>
public static partial class QuestLevelRenderer
{
    public static readonly string Path = QuestPaths.Folder("Settings", "Level") + "/QuestRenderer.asset";
    public const int Slot = 1;

    // Strong enough to ground a jar on the floor, not so strong that every mortar joint turns black.
    private const float Intensity = 1.35f, Radius = 0.42f, Falloff = 30f;

    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(QuestPaths.Folder("Settings", "Level"));
        var arena = ArenaEditorUtil.Load<UniversalRendererData>(ArenaProjectSetup.RendererPath);
        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Path);
        if (renderer == null)
        {
            // A copy of the arena's renderer: the same shaders, post-processing data and settings.
            renderer = UnityEngine.Object.Instantiate(arena);
            renderer.name = "QuestRenderer";
            AssetDatabase.CreateAsset(renderer, Path);
        }

        ScreenSpaceAmbientOcclusion occlusion = null;
        foreach (ScriptableRendererFeature feature in renderer.rendererFeatures)
            if (feature is ScreenSpaceAmbientOcclusion found) occlusion = found;
        if (occlusion == null) occlusion = AddFeature<ScreenSpaceAmbientOcclusion>(renderer, "AmbientOcclusion");

        // The feature's settings are not public: set them by their serialized names (URP 17,
        // ScreenSpaceAmbientOcclusionSettings).
        var o = new SerializedObject(occlusion);
        ArenaEditorUtil.SetProperty(o, "m_Settings.AOMethod", 0);              // blue noise
        ArenaEditorUtil.SetProperty(o, "m_Settings.Downsample", 1);            // half resolution
        ArenaEditorUtil.SetProperty(o, "m_Settings.AfterOpaque", 1);
        ArenaEditorUtil.SetProperty(o, "m_Settings.Source", 0);                // normals rebuilt from depth: no normals pre-pass
        ArenaEditorUtil.SetProperty(o, "m_Settings.NormalSamples", 1);         // medium
        ArenaEditorUtil.SetProperty(o, "m_Settings.Intensity", Intensity);
        ArenaEditorUtil.SetProperty(o, "m_Settings.DirectLightingStrength", 0.6f);
        ArenaEditorUtil.SetProperty(o, "m_Settings.Radius", Radius);
        ArenaEditorUtil.SetProperty(o, "m_Settings.Samples", 1);               // medium: 8 samples
        ArenaEditorUtil.SetProperty(o, "m_Settings.BlurQuality", 0);           // bilateral: keeps the edges of things
        ArenaEditorUtil.SetProperty(o, "m_Settings.Falloff", Falloff);         // none beyond 30 m: the fog has the picture there
        o.ApplyModifiedPropertiesWithoutUndo();
        occlusion.SetActive(Intensity > 0f);
        EditorUtility.SetDirty(occlusion);
        EditorUtility.SetDirty(renderer);

        // Slot 1 of the pipeline's renderer list (slot 0 stays the arena's and the default).
        var pipeline = ArenaEditorUtil.Load<UniversalRenderPipelineAsset>(ArenaProjectSetup.UrpAssetPath);
        var p = new SerializedObject(pipeline);
        SerializedProperty list = p.FindProperty("m_RendererDataList");
        if (list == null || !list.isArray) throw new InvalidOperationException("[QuestLevelRenderer] The pipeline asset has no renderer list.");
        if (list.arraySize <= Slot) list.arraySize = Slot + 1;
        list.GetArrayElementAtIndex(Slot).objectReferenceValue = renderer;
        // Light layers (URP rendering layers for lights, QUEST-SPEC-ACTS-2-3.md 8.3): the stair shaft and the gate
        // chamber are lit only by their own lights. ArenaProjectSetup writes 0 and nobody edits the asset by hand,
        // so the quest's build sets it to 1 here, after it (QuestBuild.All runs ArenaProjectSetup first). The arena
        // looks the same: its lights and surfaces all stay on the default layer. The self test fails if it is 0.
        SerializedProperty layers = p.FindProperty("m_SupportsLightLayers");
        if (layers == null) throw new InvalidOperationException("[QuestLevelRenderer] The pipeline asset has no m_SupportsLightLayers.");
        layers.boolValue = true;
        p.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(pipeline);
        AssetDatabase.SaveAssets();
        Debug.Log("[QuestLevelRenderer] " + Path + " is renderer " + Slot + " of " + ArenaProjectSetup.UrpAssetPath +
                  " (ambient occlusion " + Intensity.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "; light layers on).");
    }

    /// <summary>The quest renderer's ambient occlusion (the level tour switches it off for its render checks); null before Run.</summary>
    public static ScriptableRendererFeature Occlusion()
    {
        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Path);
        if (renderer == null) return null;
        foreach (ScriptableRendererFeature feature in renderer.rendererFeatures)
            if (feature is ScreenSpaceAmbientOcclusion) return feature;
        return null;
    }

    /// <summary>
    /// Adds a renderer feature the way the Inspector's "Add Renderer Feature" does: the feature is saved
    /// inside the renderer's asset, and the renderer keeps its file id next to the reference.
    /// </summary>
    private static T AddFeature<T>(UniversalRendererData renderer, string name) where T : ScriptableRendererFeature
    {
        T feature = ScriptableObject.CreateInstance<T>();
        feature.name = name;
        AssetDatabase.AddObjectToAsset(feature, renderer);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long fileId);

        var r = new SerializedObject(renderer);
        SerializedProperty features = r.FindProperty("m_RendererFeatures"), ids = r.FindProperty("m_RendererFeatureMap");
        features.arraySize++;
        features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
        ids.arraySize++;
        ids.GetArrayElementAtIndex(ids.arraySize - 1).longValue = fileId;
        r.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(renderer);
        AssetDatabase.SaveAssets();
        return feature;
    }
}
