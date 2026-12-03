using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;

/// <summary>
/// The big dragon's effect objects (Build 2, QUEST-SPEC-ACTS-2-3.md 5.0-5.4, 8.4, 8.5), built into the same
/// QuestDragonFx as the young dragon's (FX/QuestFx/Dragon, QuestFxBuilder.Story.cs), so the warm-up's second list
/// takes them with it: the breath's own particle system (at most 150 particles, each at most 0.15 of the screen)
/// with its two ribbons of flowing flame (the body and the hot core) and its shimmer, dust at the yard's scale, the plates' cracks, the obsidian shards they break
/// into, and the stones that fall from the gatehouse in the crash. FireLight, MouthGlow, the Shield's disc, the
/// ward's crackle and the eye glows are the young dragon's objects, shared (one dragon at a time).
/// </summary>
public static partial class QuestFxBuilder
{
    private static void DragonBossFx(QuestBuildContext q, Transform root)
    {
        Transform dragon = root.Find("Dragon");
        QuestDragonFx fx = dragon != null ? dragon.GetComponent<QuestDragonFx>() : null;
        if (fx == null)
        {
            Debug.LogWarning("[QuestFxBuilder] no FX/QuestFx/Dragon: the boss's effects are not built");
            return;
        }
        fx.targetGlow = root.GetComponentInChildren<QuestTargetGlow>(true);

        // ---- the breath: flames that grow as they fly and fade toward the front (faint where it holds)
        ParticleSystem breath = ArenaSceneBuilder.Particles("Breath", fx.transform, ArenaSceneBuilder.Mat("M_FxFire"), 150, -0.12f, 0f, 0.3f, 1f,
                                                            ArenaSceneBuilder.Fade(0.03f, 0.75f), true);      // full most of the way, faint at the front
        var breathRenderer = breath.GetComponent<ParticleSystemRenderer>();
        breathRenderer.maxParticleSize = 0.15f;         // 8.5: no flame larger than 0.15 of the screen
        breathRenderer.minParticleSize = 0f;
        // Plain billboards: a stretched one would grow past the 0.15 cap near the camera (the streaks of the jet are
        // the arena's sparks, which QuestDragonFx sends down the stream).
        breathRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        ParticleSystem.RotationOverLifetimeModule spin = breath.rotationOverLifetime;
        spin.enabled = true;
        spin.z = new ParticleSystem.MinMaxCurve(-2.5f, 2.5f);
        // Small at the jaws, grown at the front; dim at birth (the ribbons are the hot root), so the far end of the
        // stream, where perspective piles the flames up, does not burn out into one blob over the dragon's chest.
        ParticleSystem.SizeOverLifetimeModule grow = breath.sizeOverLifetime;
        grow.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.6f, 0.8f), new Keyframe(1f, 1f)));
        var heat = new Gradient();
        heat.SetKeys(new[] { new GradientColorKey(new Color(0.15f, 0.15f, 0.15f), 0f), new GradientColorKey(new Color(0.6f, 0.6f, 0.6f), 0.3f), new GradientColorKey(Color.white, 0.6f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.05f), new GradientAlphaKey(1f, 0.82f), new GradientAlphaKey(0f, 1f) });
        ParticleSystem.ColorOverLifetimeModule tint = breath.colorOverLifetime;
        tint.color = heat;
        // Turbulence: the flames roll and curl instead of flying in straight lines.
        ParticleSystem.NoiseModule noise = breath.noise;
        noise.enabled = true;
        noise.strength = 1.4f;
        noise.frequency = 0.8f;
        noise.scrollSpeed = 1.6f;
        noise.damping = false;
        noise.octaveCount = 1;
        noise.quality = ParticleSystemNoiseQuality.Medium;
        fx.breath = breath;

        // The stream's body and core: ribbons of flowing flame from the jaws to the front (QuestDragonFx bends them, sets
        // their reach and colours; the materials scroll the flames outward, QuestDragonAssets.Breath).
        LineRenderer body = ArenaSceneBuilder.Line("BreathFlame", fx.transform, QuestFxAssets.Load(QuestDragonAssets.BreathFlame), 1.7f, ArenaLayers.FX);
        body.positionCount = QuestDragonFx.BreathPoints;
        body.widthCurve = new AnimationCurve(new Keyframe(0f, 0.16f), new Keyframe(0.25f, 0.42f), new Keyframe(0.65f, 0.8f), new Keyframe(1f, 1f));
        body.numCornerVertices = 0;
        fx.breathFlame = body;
        LineRenderer core = ArenaSceneBuilder.Line("BreathCore", fx.transform, QuestFxAssets.Load(QuestDragonAssets.BreathCore), 0.62f, ArenaLayers.FX);
        core.positionCount = QuestDragonFx.BreathPoints;
        core.widthCurve = new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.35f, 0.9f), new Keyframe(0.7f, 1f), new Keyframe(1f, 0.7f));
        core.numCornerVertices = 0;
        fx.breathCore = core;

        fx.breathFront = ArenaSceneBuilder.Card("BreathShimmer", fx.transform, Vector3.zero, Quaternion.identity, Vector2.one, ArenaSceneBuilder.Mat("M_FxCard"));
        fx.breathFront.enabled = false;

        // ---- dust at the yard's scale (the arena's dust puffs, bigger and slower)
        ParticleSystem dust = ArenaSceneBuilder.Particles("BigDust", fx.transform, QuestFxAssets.Load(QuestDragonAssets.YardDust), 110, -0.02f, 1.3f, 0.5f, 1f,
                                                          ArenaSceneBuilder.Fade(0.12f, 0.35f), true);
        fx.bigDust = dust;

        // ---- the plates: the cracks, and the shards they break into
        fx.plateCracks = ArenaSceneBuilder.Line("PlateCracks", fx.transform, ArenaSceneBuilder.Mat("M_FxLightningCore"), 0.045f, ArenaLayers.FX);
        fx.plateCracks.numCornerVertices = 0;
        Transform shardRoot = ArenaSceneBuilder.Child("PlateShards", fx.transform).transform;
        Mesh shardMesh = QuestFxMeshes.Load(QuestDragonAssets.ShardMesh);
        Material shardMaterial = QuestFxAssets.Load(QuestDragonAssets.ShardMaterial);
        var shards = new List<Transform>();
        for (int i = 0; i < 18; i++)        // three for each of up to six plates
        {
            MeshRenderer r = ArenaSceneBuilder.MeshObject("Shard" + i, shardRoot, shardMesh, ArenaLayers.Props, ShadowCastingMode.Off, shardMaterial);
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.gameObject.SetActive(false);
            shards.Add(r.transform);
        }
        fx.shards = shards.ToArray();

        // ---- stones that break from the gatehouse in the crash
        Transform stoneRoot = ArenaSceneBuilder.Child("CrashStones", fx.transform).transform;
        Mesh rock = QuestStoryMeshes.Load(QuestStoryMeshes.Rubble);
        Material stone = QuestFxAssets.Load(QuestFxAssets.Rubble);
        var stones = new List<Transform>();
        float[] sizes = { 0.75f, 0.5f, 0.62f, 0.4f, 0.7f, 0.46f, 0.58f, 0.38f, 0.5f, 0.66f };      // they read at 12 m
        for (int i = 0; i < sizes.Length; i++)
        {
            MeshRenderer r = ArenaSceneBuilder.MeshObject("CrashStone" + i, stoneRoot, rock, ArenaLayers.Props, ShadowCastingMode.Off, stone);
            r.transform.localScale = new Vector3(sizes[i], sizes[i] * 0.75f, sizes[i] * 0.9f);
            r.gameObject.SetActive(false);
            stones.Add(r.transform);
        }
        fx.crashStones = stones.ToArray();

        foreach (Renderer r in new Renderer[] { body, core, fx.plateCracks }) r.enabled = false;
        Debug.Log("[QuestFxBuilder] the boss's effects: breath (150 particles, max size 0.15), dust, cracks, " + shards.Count + " shards, " + stones.Count + " stones");
    }
}
