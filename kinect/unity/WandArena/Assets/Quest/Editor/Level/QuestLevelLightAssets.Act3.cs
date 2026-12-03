using UnityEngine;

// Act III's materials of light and air (QUEST-SPEC-ACTS-2-3.md 5.5, 5.6, 8.3) and its colour grades' profiles.
public static partial class QuestLevelLightAssets
{
    static partial void Act3LightAssets()
    {
        var slow = new Vector2(0.004f, 0.002f);
        // The moonlight falling through the cave's roof onto the dark crystal: a faint cold column.
        Haze("M_QLightCaveMoon", ArenaEditorUtil.HexHdr(0xA8C0F0, 0.06f), new Vector4(1f, 0.25f, 0.2f, 0f), new Vector3(2.5f, 0.05f, 0.3f), slow, 0.9f, 2.5f);
        // The dawn pouring down the same way (a final glow: FX's QuestLighting brings it up with the dawn).
        Haze("M_QLightDawnShaft", ArenaEditorUtil.HexHdr(0xFFD49A, 0.22f), new Vector4(1f, 0.2f, 0.15f, 0f), new Vector3(2.5f, 0.05f, 0.35f), slow, 0.9f, 2.5f);
        // The ember glow inside the cave's mouth, seen from the yard: the lair's warmth.
        Haze("M_QLightLairGlow", ArenaEditorUtil.HexHdr(0xFF6A2A, 0.07f), new Vector4(0f, 0f, 0f, 1f), new Vector3(1f, 1f, 0.5f), slow, 1.2f, 2.5f);
        // Night air over the yard: cold haze far off, so the cliff and the gatehouse stand in depth.
        Haze("M_QLightNightHaze", ArenaEditorUtil.HexHdr(0x6F88C0, 0.035f), new Vector4(0.6f, 0.2f, 0.5f, 0f), new Vector3(1.2f, 0.6f, 0.5f), slow, 2f, 4f);
        QuestLevelLightGrade.Act3Profiles();
        VistaLightAssets();
    }

    // The open yard's air (LEVEL / VISTA, QuestLevelLightAssets.Vista.cs; a partial method).
    static partial void VistaLightAssets();
}
