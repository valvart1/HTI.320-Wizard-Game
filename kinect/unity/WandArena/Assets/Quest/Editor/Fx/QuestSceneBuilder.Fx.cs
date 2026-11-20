// The effects part of the quest's scene builder (see QuestSceneBuilder.cs in Editor/Contract).
// The work is in QuestFxAssets (textures, meshes, materials) and QuestFxBuilder (scene objects, the wand's
// model, the HUD's skin, the warm-up).
public static partial class QuestSceneBuilder
{
    static partial void FxAssets() { QuestFxAssets.Run(); }
    static partial void FxScene(QuestBuildContext q) { QuestFxBuilder.Build(q); }
}
