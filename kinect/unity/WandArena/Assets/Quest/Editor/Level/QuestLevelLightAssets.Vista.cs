using UnityEngine;

// The open yard's air (a team decision of 21 Nov 2026; QUEST-SPEC-ACTS-2-3.md 5.0, 8.3): the mist standing at the far
// ridges' feet (QuestLevelMeshes.Vista.cs, VistaMist). Quest/Light/Haze, as the yard's other haze: no new shader.
public static partial class QuestLevelLightAssets
{
    static partial void VistaLightAssets()
    {
        // Moonlit cloud: a cold pale glow, soft at its ends, fading out upward, slow wisps drifting along.
        Haze("M_QVistaMist", ArenaEditorUtil.HexHdr(0x9DB2E0, 0.11f), new Vector4(0.12f, 0.25f, 1f, 0f), new Vector3(14f, 1.6f, 0.6f),
             new Vector2(0.0025f, 0.001f), 3f, 6f, 2.2f);
        // The veil before the far row: fainter and smooth, strongest low down.
        Haze("M_QVistaVeil", ArenaEditorUtil.HexHdr(0x9DB2E0, 0.11f), new Vector4(0.12f, 0.15f, 1f, 0f), new Vector3(10f, 3f, 0.25f),
             new Vector2(0.0015f, 0.0005f), 4f, 6f, 1f);
    }
}
