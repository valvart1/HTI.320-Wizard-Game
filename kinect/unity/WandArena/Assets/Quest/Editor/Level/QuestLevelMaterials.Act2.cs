using UnityEditor;
using UnityEngine;

// Act II's own material (QUEST-SPEC-ACTS-2-3.md 4.2, 8.3): the gate's wrought iron. The arena's M_Iron is fully
// metallic and smooth, and with nothing bright to mirror in the gate chamber it renders black: the bands, studs,
// bolts and the key's chain would not read as iron. This one is half metallic, dark grey, so the torches show it.
// URP Lit, as M_Iron: no new shader variant.
public static partial class QuestLevelMaterials
{
    static partial void Act2Materials()
    {
        Plain("M_QGateIron", 0x5A585E, 0.5f, 0.45f);
        // The gate's key: bright old brass that catches the torches (polish, 22 Nov: it read as a dark speck), with a
        // faint warm glow of its own so it shows against the dim vault before the hint comes.
        Material brass = Plain("M_QKeyBrass", 0xD0A456, 0.85f, 0.74f);
        brass.SetColor("_EmissionColor", ArenaEditorUtil.HexHdr(0x8A5E1C, 0.55f));
        brass.EnableKeyword("_EMISSION");
        brass.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(brass);
    }
}
