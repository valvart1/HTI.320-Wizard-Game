using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Light layers stay on in every player build (QUEST-SPEC-ACTS-2-3.md 8.3; LEVEL owns the setting, 11.2).
/// QuestLevelRenderer sets m_SupportsLightLayers in Assets/Arena/Settings/ArenaURP.asset to 1 in the quest's scene
/// build, after ArenaProjectSetup has written 0. A build that runs ArenaProjectSetup but not the quest's scene
/// build (ArenaBuild.All) would otherwise ship Quest.unity with light layers off, and leave the 0 in git. So
/// before any player build this sets it to 1 again (the arena looks the same: all its lights and surfaces are on
/// the default layer). It runs before URP gathers the build's shader features (ShaderBuildPreprocessor, order 0),
/// so the _LIGHT_LAYERS variants are kept. No arena code is changed (QUEST-SPEC.md 6.7).
/// </summary>
public class QuestLightLayersBuild : IPreprocessBuildWithReport
{
    public int callbackOrder => -1000;

    public void OnPreprocessBuild(BuildReport report)
    {
        Ensure("player build");
    }

    /// <summary>Sets m_SupportsLightLayers to 1 if it is not; true if it had to.</summary>
    public static bool Ensure(string why)
    {
        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(ArenaProjectSetup.UrpAssetPath);
        if (pipeline == null) return false;
        var o = new SerializedObject(pipeline);
        SerializedProperty layers = o.FindProperty("m_SupportsLightLayers");
        if (layers == null || layers.boolValue) return false;
        layers.boolValue = true;
        o.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(pipeline);
        AssetDatabase.SaveAssets();
        Debug.Log("[QuestLevelRenderer] light layers were off in " + ArenaProjectSetup.UrpAssetPath + " (ArenaProjectSetup writes 0): on again for the " + why);
        return true;
    }
}
