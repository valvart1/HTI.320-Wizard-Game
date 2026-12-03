using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WandQuest;

/// <summary>
/// The quest's colour grades: volume profiles in Assets/Quest/Settings/Level and, in the scene, one global
/// volume per profile under Level/Grade with the script that fades them (QuestLightGrade.cs).
///
/// They sit on top of the arena's base grade (ArenaPost, priority 0: ACES, bloom, grain) and below its spell
/// pulses (priority 10), and each only overrides what it changes:
///   QuestLightBase      1  always       more contrast, warm highlights over cool shadows, a darker vignette,
///                                       a bloom threshold only flames, runes and the crystal get over
///   QuestLightChasm     2  z 13.5 .. 22.3  teal shadows: the abyss is cold, the ledges are warm
///   QuestLightCorridor  3  z 24 .. 36   darker, less saturated and with a heavy vignette while the barrier
///                                       stands, so the violet wall is the only colour in the picture
///   QuestLightRestored  4  the crystal  teal shadows, warm highlights, a softer vignette, more bloom
/// No renderer feature and nothing under Assets/Arena is changed.
/// </summary>
public static partial class QuestLevelLightGrade
{
    public static readonly string Folder = QuestPaths.Folder("Settings", "Level");

    private const string Base = "QuestLightBase", Chasm = "QuestLightChasm", Corridor = "QuestLightCorridor", Restored = "QuestLightRestored";

    // ------------------------------------------------------------------ assets

    public static void Profiles()
    {
        ArenaEditorUtil.EnsureFolder(Folder);

        VolumeProfile p = NewProfile(Base);
        var colour = Add<ColorAdjustments>(p);
        colour.contrast.Override(20f);
        var split = Add<SplitToning>(p);
        split.shadows.Override(ArenaEditorUtil.Hex(0x27466E));
        split.highlights.Override(ArenaEditorUtil.Hex(0xFFB070));
        split.balance.Override(-10f);
        var vignette = Add<Vignette>(p);
        vignette.intensity.Override(0.38f);
        vignette.smoothness.Override(0.45f);
        vignette.color.Override(ArenaEditorUtil.Hex(0x03050A));
        var bloom = Add<Bloom>(p);
        bloom.threshold.Override(1.15f);
        bloom.intensity.Override(0.85f);
        bloom.scatter.Override(0.68f);
        Finish(p);

        p = NewProfile(Chasm);
        split = Add<SplitToning>(p);
        split.shadows.Override(ArenaEditorUtil.Hex(0x145A62));
        split.highlights.Override(ArenaEditorUtil.Hex(0xFFA85C));
        split.balance.Override(-20f);
        Finish(p);

        p = NewProfile(Corridor);
        colour = Add<ColorAdjustments>(p);
        colour.postExposure.Override(-0.2f);     // the base grade has +0.3
        colour.saturation.Override(-14f);        // the base grade has +8
        split = Add<SplitToning>(p);
        // Neutral shadows: a blue tint here, under the barrier's violet, turned the side walls violet as well.
        split.shadows.Override(ArenaEditorUtil.Hex(0x464646));
        split.highlights.Override(ArenaEditorUtil.Hex(0xFFC090));
        split.balance.Override(-25f);
        // A heavy vignette: the walls beside the player sink away and the eye stays on the barrier.
        vignette = Add<Vignette>(p);
        vignette.intensity.Override(0.56f);
        vignette.smoothness.Override(0.55f);
        // A tighter bloom: the base grade's wide scatter spread the big violet wall over the whole frame as a
        // veil, so the side walls turned violet however short the barrier's own light was.
        bloom = Add<Bloom>(p);
        bloom.scatter.Override(0.4f);
        bloom.intensity.Override(0.6f);
        Finish(p);

        p = NewProfile(Restored);
        split = Add<SplitToning>(p);
        split.shadows.Override(ArenaEditorUtil.Hex(0x0F4A52));
        split.highlights.Override(ArenaEditorUtil.Hex(0xFFE0B0));
        split.balance.Override(-5f);
        vignette = Add<Vignette>(p);
        vignette.intensity.Override(0.32f);
        bloom = Add<Bloom>(p);
        bloom.threshold.Override(1.05f);
        bloom.intensity.Override(1f);
        Finish(p);
    }

    private static VolumeProfile Load(string name) => ArenaEditorUtil.Load<VolumeProfile>(Folder + "/" + name + ".asset");

    private static VolumeProfile NewProfile(string name)
    {
        string path = Folder + "/" + name + ".asset";
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
        }
        // Start from an empty profile: remove the components of an earlier run.
        foreach (VolumeComponent old in profile.components.ToArray())
            if (old != null) Object.DestroyImmediate(old, true);
        profile.components.Clear();
        return profile;
    }

    /// <summary>Adds an override with nothing overridden yet: set values with Override(), which also ticks them.</summary>
    private static T Add<T>(VolumeProfile profile) where T : VolumeComponent
    {
        T component = profile.Add<T>(false);
        component.name = typeof(T).Name;
        component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(component, profile);   // components live inside the profile asset
        return component;
    }

    private static void Finish(VolumeProfile profile)
    {
        EditorUtility.SetDirty(profile);
    }

    // ------------------------------------------------------------------ scene

    /// <summary>Level/Grade: the volumes and the script that sets their weights.</summary>
    public static void Scene(QuestBuildContext q, Light crystalLamp)
    {
        Transform parent = ArenaSceneBuilder.Child("Grade", q.levelRoot).transform;
        var grade = parent.gameObject.AddComponent<QuestLightGrade>();
        grade.viewCamera = q.arena.mainCamera.transform;
        grade.level = q.level;
        grade.crystalLamp = crystalLamp;
        grade.crystalLampFull = crystalLamp.intensity;      // saved at full strength; the effects start it at 0
        var zones = new System.Collections.Generic.List<QuestLightZone>
        {
            // (To z 200: the yard and the cave lie beyond z 100.)
            Zone(parent, Base, 1f, -100f, 200f, QuestLightWhen.Always),
            // The barrier is looked at from the cave's far ledge (QuestLevelLayout.BarrierStationZ): there the
            // corridor's grade is fully on and the cave's teal has faded out.
            Zone(parent, Chasm, 2f, 13.5f, 22.3f, QuestLightWhen.Always),
            Zone(parent, Corridor, 3f, 24f, 36f, QuestLightWhen.BarrierStands),
            Zone(parent, Restored, 4f, -100f, 100f, QuestLightWhen.Restored),
        };
        Act2Zones(q, parent, grade, zones);
        Act3Zones(q, parent, grade, zones);
        grade.zones = zones.ToArray();
    }

    // Acts II and III's grades (QuestLevelLightGrade.Act2.cs, .Act3.cs; partial methods).
    static partial void Act2Zones(QuestBuildContext q, Transform parent, QuestLightGrade grade, System.Collections.Generic.List<QuestLightZone> zones);
    static partial void Act3Zones(QuestBuildContext q, Transform parent, QuestLightGrade grade, System.Collections.Generic.List<QuestLightZone> zones);

    private static QuestLightZone Zone(Transform parent, string profile, float priority, float fromZ, float toZ, QuestLightWhen when)
    {
        var volume = ArenaSceneBuilder.Child(profile, parent).AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = Load(profile);
        volume.priority = priority;
        volume.weight = when == QuestLightWhen.Always && fromZ < -50f ? 1f : 0f;     // the script takes over when the game runs
        return new QuestLightZone { name = profile, volume = volume, fromZ = fromZ, toZ = toZ, fade = 2f, when = when };
    }
}
