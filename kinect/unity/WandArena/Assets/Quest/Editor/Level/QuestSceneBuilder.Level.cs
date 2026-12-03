/// <summary>
/// The level's part of the quest's scene builder (see Assets/Quest/Editor/Contract/QuestSceneBuilder.cs):
/// the temple. The work is done by QuestLevelAssets (textures, materials, meshes of the stone and the props),
/// QuestLevelLightAssets (the moon's cookie, the materials of light and air, the colour grades),
/// QuestLevelRenderer (the quest's URP renderer: the arena's plus ambient occlusion) and
/// QuestLevelBuilder (the scene; it calls QuestLevelLighting for every light).
/// </summary>
public static partial class QuestSceneBuilder
{
    static partial void LevelAssets()
    {
        QuestLevelAssets.Run();
        QuestLevelLightAssets.Run();
        QuestLevelRenderer.Run();
    }

    static partial void LevelScene(QuestBuildContext q)
    {
        QuestLevelBuilder.Build(q);
    }
}
