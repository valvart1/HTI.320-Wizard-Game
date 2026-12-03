using UnityEditor;

/// <summary>
/// The quest's build entry points (menu "Wizard Quest", or -executeMethod on the command line):
///   QuestBuild.Scene         quest assets + quest scene + Windows player   (after changing quest code: the usual one)
///   QuestBuild.SceneOnly     quest assets + quest scene                    (no player; quick check of the builders)
///   QuestBuild.All           everything from project setup: arena assets and scene, quest scene, player
///   QuestBuild.BuildWindows  only the player
/// The player is the same WandArena.exe as before. It holds two scenes: the quest first (the game starts there)
/// and the arena as the practice room (F2 switches). See ArenaBuild.PlayerScenes.
/// In batch mode Unity exits with code 1 if a step fails.
/// </summary>
public static class QuestBuild
{
    [MenuItem("Wizard Quest/Build Scene + Windows Player")]
    public static void Scene()
    {
        ArenaBuild.Steps(QuestSceneBuilder.Run, ArenaBuild.BuildOrThrow);
    }

    public static void SceneOnly()
    {
        ArenaBuild.Steps(QuestSceneBuilder.Run);
    }

    [MenuItem("Wizard Quest/Run All Steps (arena + quest + player)")]
    public static void All()
    {
        ArenaBuild.Steps(ArenaProjectSetup.Run, ArenaTextureGen.Run, ArenaAssetImport.Run, ArenaMeshGen.Run, ArenaMaterialGen.Run,
                         ArenaSceneBuilder.Run, QuestSceneBuilder.Run, ArenaBuild.BuildOrThrow);
    }

    public static void BuildWindows()
    {
        ArenaBuild.Steps(ArenaBuild.BuildOrThrow);
    }
}
