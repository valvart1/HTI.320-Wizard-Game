using System.Collections.Generic;

// The effects part of the quest's scene builder (see QuestSceneBuilder.cs in Editor/Contract).
// The work is in QuestFxAssets (textures, meshes, materials) and QuestFxBuilder (scene objects, the wand's
// model, the HUD's skin, the warm-up); the dragon's contract check in QuestDragonCheck.
public static partial class QuestSceneBuilder
{
    static partial void FxAssets() { QuestFxAssets.Run(); QuestTitleBuilder.Assets(); }
    static partial void FxScene(QuestBuildContext q) { QuestFxBuilder.Build(q); QuestTitleBuilder.Build(q); QuestAttuneFxBuilder.Build(q); QuestMusicBuilder.Build(q); }    // the title screen: QuestTitleBuilder; the attunement's visuals: QuestAttuneFxBuilder; the music: QuestMusicBuilder
    static partial void FxSceneCheck(QuestBuildContext q, List<string> problems) { QuestDragonCheck.Scene(q, problems); }
    static partial void FxDragonCheck(List<string> problems, List<string> notes) { QuestDragonCheck.SelfTest(problems, notes); QuestMusicBuilder.SelfTest(problems, notes); }    // + the music's checks
}
