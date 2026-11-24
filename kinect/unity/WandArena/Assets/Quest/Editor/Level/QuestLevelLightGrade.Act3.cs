using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WandQuest;
using L = QuestLevelLayout;

// Act III's colour grades (QUEST-SPEC-ACTS-2-3.md 8.3), zones along z on top of the base grade:
//   QuestLightYard   5  z 76 .. 108   the night: cold shadows, the braziers' warm highlights, more contrast, a deeper
//                                     vignette and a bloom that the dragon's embers and the moon get over
//   QuestLightCave   6  z 109 .. 130  the lair: darker, desaturated, warm only where fire is
//   QuestLightDawn   7  the cave, as the dawn comes (QuestLightWhen.Dawn): pale gold highlights, soft shadows, more bloom
public static partial class QuestLevelLightGrade
{
    private const string Yard = "QuestLightYard", Cave = "QuestLightCave", Dawn = "QuestLightDawn";

    public static void Act3Profiles()
    {
        ArenaEditorUtil.EnsureFolder(Folder);
        VolumeProfile p = NewProfile(Yard);
        var colour = Add<ColorAdjustments>(p);
        colour.contrast.Override(14f);
        colour.postExposure.Override(0.15f);
        var split = Add<SplitToning>(p);
        split.shadows.Override(ArenaEditorUtil.Hex(0x2A4C80));
        split.highlights.Override(ArenaEditorUtil.Hex(0xFFA866));
        split.balance.Override(-18f);
        var vignette = Add<Vignette>(p);
        vignette.intensity.Override(0.42f);
        vignette.smoothness.Override(0.5f);
        var bloom = Add<Bloom>(p);
        bloom.threshold.Override(1.1f);
        bloom.intensity.Override(0.9f);
        bloom.scatter.Override(0.62f);
        Finish(p);

        p = NewProfile(Cave);
        colour = Add<ColorAdjustments>(p);
        colour.saturation.Override(-12f);
        colour.postExposure.Override(0.1f);
        split = Add<SplitToning>(p);
        split.shadows.Override(ArenaEditorUtil.Hex(0x30394A));
        split.highlights.Override(ArenaEditorUtil.Hex(0xFFB27A));
        split.balance.Override(-20f);
        vignette = Add<Vignette>(p);
        vignette.intensity.Override(0.5f);
        vignette.smoothness.Override(0.55f);
        Finish(p);

        p = NewProfile(Dawn);
        colour = Add<ColorAdjustments>(p);
        colour.saturation.Override(6f);
        colour.postExposure.Override(0.25f);
        split = Add<SplitToning>(p);
        split.shadows.Override(ArenaEditorUtil.Hex(0x4A4060));
        split.highlights.Override(ArenaEditorUtil.Hex(0xFFE2A8));
        split.balance.Override(-4f);
        vignette = Add<Vignette>(p);
        vignette.intensity.Override(0.28f);
        bloom = Add<Bloom>(p);
        bloom.threshold.Override(1.0f);
        bloom.intensity.Override(1.15f);
        Finish(p);
    }

    static partial void Act3Zones(QuestBuildContext q, Transform parent, QuestLightGrade grade, List<QuestLightZone> zones)
    {
        zones.Add(Zone(parent, Yard, 5f, L.YardFrontZ - 2f, L.YardBackZ, QuestLightWhen.Always));
        zones.Add(Zone(parent, Cave, 6f, L.CaveFrontZ - 0.5f, 140f, QuestLightWhen.Always));
        zones.Add(Zone(parent, Dawn, 7f, L.CaveFrontZ - 0.5f, 140f, QuestLightWhen.Dawn));
        Light dawn = q.level.finalLights != null && q.level.finalLights.Length > 0 ? q.level.finalLights[0] : null;
        grade.dawnLight = dawn;
        grade.dawnLightFull = dawn != null ? Mathf.Max(0.01f, dawn.intensity) : 1f;
    }
}
