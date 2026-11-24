using UnityEngine;

// Act II's materials of light and air (QUEST-SPEC-ACTS-2-3.md 4.1, 4.2, 8.3) and its colour grades' profiles.
public static partial class QuestLevelLightAssets
{
    static partial void Act2LightAssets()
    {
        var slow = new Vector2(0.004f, 0.002f);
        // The restored crystal's light through the open stair door, lying on the threshold: pale teal, soft-edged.
        Haze("M_QLightDoorSpill", ArenaEditorUtil.HexHdr(0x9FE6DA, 0.16f), new Vector4(0.45f, 0.1f, 0.75f, 0f), new Vector3(1.4f, 0.8f, 0.3f), slow, 0.4f, 0.8f);
        // The night sky's cold on the gate chamber's floor where the gate opens, and in the opening's air.
        Haze("M_QLightNightSpill", ArenaEditorUtil.HexHdr(0x8FA8E0, 0.13f), new Vector4(0.5f, 0.15f, 0.7f, 0f), new Vector3(1.2f, 0.9f, 0.3f), slow, 0.4f, 1f);
        Haze("M_QLightNightAir", ArenaEditorUtil.HexHdr(0x6F88C0, 0.05f), new Vector4(0.25f, 0.1f, 0.3f, 0f), new Vector3(1f, 1.2f, 0.5f), slow, 1.2f, 2.5f);
        QuestLevelLightGrade.Act2Profiles();
    }
}
