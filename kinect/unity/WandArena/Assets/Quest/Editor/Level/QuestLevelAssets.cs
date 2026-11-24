using UnityEditor;
using UnityEngine;

/// <summary>
/// Makes everything the temple is built from, before the scene exists: textures first (the materials need
/// them), then materials, then meshes. Menu "Wizard Quest/Level/Generate Assets" or as the first step of
/// QuestSceneBuilder.Run. Every asset is overwritten in place, so running it again is safe.
/// </summary>
public static partial class QuestLevelAssets
{
    [MenuItem("Wizard Quest/Level/Generate Assets")]
    public static void Run()
    {
        QuestLevelTextures.Run();
        QuestLevelMaterials.Run();
        QuestLevelMeshes.Run();
        AssetDatabase.SaveAssets();
        Debug.Log("[QuestLevel] Textures, materials and meshes are ready.");
    }
}
