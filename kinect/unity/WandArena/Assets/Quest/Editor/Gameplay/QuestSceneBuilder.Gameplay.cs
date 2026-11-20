// The gameplay part of the quest's scene builder (see QuestSceneBuilder.cs, the frame): the HUD's icon atlas
// before the scene exists, then the rules, camera mover, plank, Arduino, autopilot and HUD in the scene.
public static partial class QuestSceneBuilder
{
    static partial void GameplayAssets() { QuestGestureIcons.Run(); }
    static partial void GameplayScene(QuestBuildContext q) { QuestGameplayBuilder.Build(q); }
}
