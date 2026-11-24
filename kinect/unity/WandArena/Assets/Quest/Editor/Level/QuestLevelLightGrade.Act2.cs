using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WandQuest;
using L = QuestLevelLayout;

// Act II's colour grades (QUEST-SPEC-ACTS-2-3.md 8.3), zones along z on top of the base grade:
//   QuestLightStair  4.6  z 55 .. 64.8   torchlight in a stone throat: brown-black shadows, warm highlights, a deep vignette
//   QuestLightGate   4.7  z 66.5 .. 76   the same fire, a little cooler in the shadows (the iron, the night behind the gate)
// Both override every parameter the restored grade (priority 4, which follows the sanctum's crystal lamp and covers
// z -100 .. 100) sets, so the sanctum's teal never tints the climb, before or after the rooms swap on the landing.
public static partial class QuestLevelLightGrade
{
    private const string Stair = "QuestLightStair", GateChamber = "QuestLightGate";

    public static void Act2Profiles()
    {
        ArenaEditorUtil.EnsureFolder(Folder);
        VolumeProfile p = NewProfile(Stair);
        var colour = Add<ColorAdjustments>(p);
        colour.contrast.Override(10f);
        colour.saturation.Override(-10f);
        colour.postExposure.Override(0.05f);
        var split = Add<SplitToning>(p);
        split.shadows.Override(ArenaEditorUtil.Hex(0x3C2C22));
        split.highlights.Override(ArenaEditorUtil.Hex(0xFFAE6A));
        split.balance.Override(-14f);
        var vignette = Add<Vignette>(p);
        vignette.intensity.Override(0.46f);
        vignette.smoothness.Override(0.5f);
        var bloom = Add<Bloom>(p);
        bloom.threshold.Override(1.0f);
        bloom.intensity.Override(0.75f);
        bloom.scatter.Override(0.5f);
        Finish(p);

        p = NewProfile(GateChamber);
        colour = Add<ColorAdjustments>(p);
        colour.contrast.Override(12f);
        colour.saturation.Override(-12f);
        colour.postExposure.Override(0.08f);
        split = Add<SplitToning>(p);
        split.shadows.Override(ArenaEditorUtil.Hex(0x30303A));
        split.highlights.Override(ArenaEditorUtil.Hex(0xFFB274));
        split.balance.Override(-16f);
        vignette = Add<Vignette>(p);
        vignette.intensity.Override(0.4f);
        vignette.smoothness.Override(0.5f);
        bloom = Add<Bloom>(p);
        bloom.threshold.Override(1.0f);
        bloom.intensity.Override(0.8f);
        bloom.scatter.Override(0.55f);
        Finish(p);
    }

    static partial void Act2Zones(QuestBuildContext q, Transform parent, QuestLightGrade grade, List<QuestLightZone> zones)
    {
        zones.Add(Zone(parent, Stair, 4.6f, L.Flight1Z + 0.4f, L.StairTopZ - 1f, QuestLightWhen.Always));
        zones.Add(Zone(parent, GateChamber, 4.7f, L.StationGate.z - 0.1f, L.GateEndZ, QuestLightWhen.Always));
    }
}
