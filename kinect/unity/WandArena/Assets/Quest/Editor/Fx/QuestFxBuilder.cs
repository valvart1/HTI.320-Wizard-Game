using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using WandArena;
using WandQuest;

/// <summary>
/// Builds the quest's effects into the open scene, under FX/QuestFx: one object per effect script, wired to
/// the level (QuestLevel), the wand (WandRig, WandTip, GestureRibbon) and the arena's effect toolbox. Nothing
/// is instantiated while playing: every renderer, light and sound source an effect needs is made here.
/// It also puts the effects' materials on the level's barrier wall and crystal meshes, gives the wand its
/// quest model (QuestWandModel) and the HUD its skin (QuestHudSkin), and last of all collects what has to be
/// warmed up behind the start fade.
/// </summary>
public static partial class QuestFxBuilder
{
    public static void Build(QuestBuildContext q)
    {
        ArenaSceneBuilder.Context c = q.arena;
        Transform root = q.fxRoot;
        QuestLevel level = q.level;
        Transform cameraTransform = c.mainCamera.transform;

        // The frame loaded the spell table before the parts' asset steps. An import in one of them lets Unity
        // unload it again (it then reads as null): load it once more, for this builder and for the scene.
        if (q.spells == null) q.spells = QuestSceneBuilder.SpellTable();
        if (q.events.spells == null) q.events.spells = q.spells;

        // ---- shared by the effects
        var lighting = ArenaSceneBuilder.Child("Lighting", root).AddComponent<QuestLighting>();
        lighting.level = level;
        var targetGlow = ArenaSceneBuilder.Child("TargetGlow", root).AddComponent<QuestTargetGlow>();
        targetGlow.level = level;
        Audio(root);

        WandFeedback(q, root, targetGlow);
        Ignite(q, root, lighting, targetGlow);
        Levitation(q, root, targetGlow);
        Barrier(q, root, targetGlow);
        Crystal(q, root, lighting, targetGlow);

        Dragons(q);
        storyFx.Clear();
        DragonFx(q, root);
        DragonBossFx(q, root);      // the boss's effects (QuestFxBuilder.Dragon.cs)
        CodeDoorFx(q, root);
        World(q, root, lighting, targetGlow);       // the world's effects of Acts II-III (QuestFxBuilder.World.cs)

        var travel = ArenaSceneBuilder.Child("Travel", root).AddComponent<QuestTravelFx>();
        travel.level = level;
        travel.viewCamera = cameraTransform;
        var ambience = ArenaSceneBuilder.Child("Ambience", root).AddComponent<QuestAmbience>();
        ambience.level = level;
        ambience.lighting = lighting;
        ambience.viewCamera = cameraTransform;

        QuestWandModel.Apply(q);
        QuestHudSkin.Apply(q);
        Prewarm(q, root);       // last: it looks at everything that is in the scene by now

        // The effects reel (player switch -quest-fx-demo): plays the events on a timer instead of the gameplay,
        // whose objects it switches off for that run. Without the switch it does nothing.
        var demo = ArenaSceneBuilder.Child("FxDemo", root).AddComponent<QuestFxDemo>();
        demo.level = level;
        demo.cameraRig = c.cameraRig;
        demo.gameplay = q.gameplayRoot.gameObject;
    }

    // ------------------------------------------------------------------ the wand's own feedback

    /// <summary>The arena's charge, glyph and fizzle effects (as ArenaSceneBuilder.Spells makes them) and the script that calls them.</summary>
    private static void WandFeedback(QuestBuildContext q, Transform root, QuestTargetGlow targetGlow)
    {
        ArenaSceneBuilder.Context c = q.arena;
        Transform parent = ArenaSceneBuilder.Child("Wand", root).transform;

        var charge = ArenaSceneBuilder.Child("Charge", parent).AddComponent<ChargeEffect>();
        charge.rig = c.wandRig;
        charge.tip = c.wandTip;
        charge.ribbon = c.ribbon;

        MeshRenderer glyphCard = ArenaSceneBuilder.Card("SpellGlyph", parent, Vector3.zero, Quaternion.identity, new Vector2(0.15f, 0.15f),
                                                        ArenaSceneBuilder.Mat("M_FxRunes"), ArenaLayers.FXNoReflect);
        var glyph = glyphCard.gameObject.AddComponent<SpellGlyphPop>();
        glyph.rig = c.wandRig;
        glyph.glyph = glyphCard;
        glyph.viewCamera = c.mainCamera.transform;
        c.prewarm.Add(glyph);

        var fizzle = ArenaSceneBuilder.Child("Fizzle", parent).AddComponent<FizzleEffect>();
        fizzle.rig = c.wandRig;
        fizzle.tip = c.wandTip;
        fizzle.ribbon = c.ribbon;
        fizzle.glyph = glyph;

        var feedback = ArenaSceneBuilder.Child("WandFeedback", parent).AddComponent<QuestWandFeedback>();
        feedback.rig = c.wandRig;
        feedback.tip = c.wandTip;
        feedback.ribbon = c.ribbon;
        feedback.charge = charge;
        feedback.fizzle = fizzle;
        feedback.glyph = glyph;
        feedback.targetGlow = targetGlow;

        var look = ArenaSceneBuilder.Child("WandLook", parent).AddComponent<QuestWandLook>();
        look.tip = c.wandTip;
        look.rig = c.wandRig;
    }

    // ------------------------------------------------------------------ sound

    private static void Audio(Transform root)
    {
        GameObject audioRoot = ArenaSceneBuilder.Child("Audio", root);
        var audio = audioRoot.AddComponent<QuestAudio>();
        audio.voices = new AudioSource[8];      // the young dragon's beats overlap: wind-up, launch, chime, strike, burst, hiss
        for (int i = 0; i < audio.voices.Length; i++) audio.voices[i] = ArenaSceneBuilder.Source("Voice" + i, audioRoot.transform, 0.6f);
        string[] loops = Enum.GetNames(typeof(QuestLoop));
        audio.loops = new AudioSource[loops.Length];
        for (int i = 0; i < loops.Length; i++) audio.loops[i] = ArenaSceneBuilder.Source(loops[i], audioRoot.transform, 0f);
    }

    // ------------------------------------------------------------------ 1 ignite

    private static void Ignite(QuestBuildContext q, Transform root, QuestLighting lighting, QuestTargetGlow targetGlow)
    {
        ArenaSceneBuilder.Context c = q.arena;
        Tint tint = q.spells.For(QuestSpell.Ignite).tint;
        Vector3 flame = q.level.lanternFlame.position;

        var ignite = ArenaSceneBuilder.Child("Ignite", root).AddComponent<QuestIgniteFx>();
        ignite.level = q.level;
        ignite.lighting = lighting;
        ignite.targetGlow = targetGlow;
        ignite.rig = c.wandRig;
        ignite.tip = c.wandTip;
        ignite.viewCamera = c.mainCamera.transform;

        // No depth fade on the ember: it sits inside the lantern, close to its bowl and cage.
        ignite.ember = ArenaSceneBuilder.Card("Ember", ignite.transform, flame, Quaternion.identity, new Vector2(0.3f, 0.3f),
                                              ArenaSceneBuilder.Mat("M_FxCardFlat"));
        ignite.emberLight = ArenaSceneBuilder.PointLight("EmberLight", ignite.transform, flame, 0xFF8A2A, ignite.emberLightIntensity, 2.5f, 0f);
        ignite.emberLight.color = tint.color;

        // The streak of fire: a trail with a glowing head, like the arena's bolt.
        GameObject streak = ArenaSceneBuilder.Child("FireStreak", ignite.transform, flame, ArenaLayers.FX);
        var trail = streak.AddComponent<TrailRenderer>();
        var tail = new Gradient();
        tail.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.96f, 0.84f), 0f), new GradientColorKey(tint.color, 0.3f), new GradientColorKey(new Color(0.83f, 0.19f, 0.1f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
        trail.sharedMaterial = ArenaSceneBuilder.Mat("M_FxTrail");
        trail.time = 0.35f;
        trail.widthMultiplier = 0.2f;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.25f, 0.6f), new Keyframe(1f, 0f));
        trail.colorGradient = tail;
        trail.minVertexDistance = 0.08f;
        trail.alignment = LineAlignment.View;
        trail.textureMode = LineTextureMode.Stretch;
        trail.numCapVertices = 2;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.emitting = false;
        ignite.streak = trail;
        ignite.streakHead = ArenaSceneBuilder.Card("FireStreakHead", ignite.transform, flame, Quaternion.identity, new Vector2(0.3f, 0.3f),
                                                   ArenaSceneBuilder.Mat("M_FxCard"));
        ignite.streakHead.enabled = false;
    }

    // ------------------------------------------------------------------ 2 levitation

    private static void Levitation(QuestBuildContext q, Transform root, QuestTargetGlow targetGlow)
    {
        ArenaSceneBuilder.Context c = q.arena;
        QuestLevel level = q.level;
        var levitation = ArenaSceneBuilder.Child("Levitation", root).AddComponent<QuestLevitationFx>();
        levitation.level = level;
        levitation.targetGlow = targetGlow;
        levitation.rig = c.wandRig;
        levitation.tip = c.wandTip;
        levitation.tether = ArenaSceneBuilder.Line("Tether", levitation.transform, ArenaSceneBuilder.Mat("M_FxRibbon"), 0.014f, ArenaLayers.FX);

        // The rune circle under the plank (QuestLevitationFx places and sizes it when the spell is cast).
        levitation.runeCircle = ArenaSceneBuilder.Card("RuneCircle", levitation.transform, level.plank.transform.position, Quaternion.identity,
                                                       new Vector2(3.6f, 3.6f), QuestFxAssets.Load(QuestFxAssets.RuneCircle), ArenaLayers.FX, true);
        levitation.runeCircle.enabled = false;

        // The plank's silhouette for the outlines, taken from the mesh the level gave it. The mesh is stored in
        // the scene: it is rebuilt from the level's plank on every build.
        Mesh hull = QuestFxMeshes.Hull("QFxPlankHull", level.plank.transform, level.plank.visuals);
        Material ghost = QuestFxAssets.Load(QuestFxAssets.Ghost);

        // ---- the rim of light on the plank itself, and the glow under it while it floats
        var aura = ArenaSceneBuilder.Child("PlankAura", levitation.transform).AddComponent<QuestPlankAura>();
        aura.level = level;
        aura.targetGlow = targetGlow;
        aura.rim = HullObject("Rim", aura.transform, hull, ghost, level.plank.transform);
        aura.halo = HullObject("RimHalo", aura.transform, hull, ghost, level.plank.transform);
        aura.underGlow = ArenaSceneBuilder.Card("UnderGlow", aura.transform, level.plank.transform.position, Quaternion.identity, Vector2.one,
                                                ArenaSceneBuilder.Mat("M_FxCard"), ArenaLayers.FX, true);
        aura.underGlow.enabled = false;
        levitation.aura = aura;

        // ---- the marker in the bridge slot (QuestPlankMarker places its parts from the slot at start)
        var marker = ArenaSceneBuilder.Child("PlankMarker", levitation.transform).AddComponent<QuestPlankMarker>();
        marker.level = level;
        marker.mask = HullObject("SlotMask", marker.transform, hull, QuestFxAssets.Load(QuestFxAssets.GhostMask), level.plankSlot);
        marker.outline = HullObject("SlotOutline", marker.transform, hull, ghost, level.plankSlot);
        marker.halo = HullObject("SlotHalo", marker.transform, hull, ghost, level.plankSlot);
        marker.pillars = new Renderer[8];       // two crossed cards at each of the four corners
        for (int i = 0; i < marker.pillars.Length; i++)
        {
            marker.pillars[i] = ArenaSceneBuilder.Card("Pillar" + i, marker.transform, level.plankSlot.position, Quaternion.identity,
                                                       new Vector2(marker.pillarWidth, marker.pillarHeight), QuestFxAssets.Load(QuestFxAssets.Pillar));
            marker.pillars[i].enabled = false;
        }
        marker.bridgeheads = new Renderer[2];
        for (int i = 0; i < marker.bridgeheads.Length; i++)
        {
            marker.bridgeheads[i] = ArenaSceneBuilder.Card("Bridgehead" + i, marker.transform, level.plankSlot.position, Quaternion.identity,
                                                           marker.bridgeheadSize, QuestFxAssets.Load(QuestFxAssets.Bridgehead), ArenaLayers.FX, true);
            marker.bridgeheads[i].enabled = false;
        }
        // The chevrons: the texture repeats along the line and scrolls toward the slot; the line fades out at both ends.
        marker.guide = ArenaSceneBuilder.Line("Guide", marker.transform, QuestFxAssets.Load(QuestFxAssets.Chevrons), 0.3f, ArenaLayers.FX);
        marker.guide.textureMode = LineTextureMode.Tile;
        var ends = new Gradient();
        ends.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
        marker.guide.colorGradient = ends;
        levitation.marker = marker;
    }

    /// <summary>One renderer of the plank's hull, switched off, at the pose of 'like'.</summary>
    private static MeshRenderer HullObject(string name, Transform parent, Mesh hull, Material material, Transform like)
    {
        MeshRenderer renderer = ArenaSceneBuilder.MeshObject(name, parent, hull, ArenaLayers.FX, ShadowCastingMode.Off, material);
        renderer.receiveShadows = false;
        renderer.transform.SetPositionAndRotation(like.position, like.rotation);
        renderer.enabled = false;
        return renderer;
    }

    // ------------------------------------------------------------------ 3 barrier

    private static void Barrier(QuestBuildContext q, Transform root, QuestTargetGlow targetGlow)
    {
        ArenaSceneBuilder.Context c = q.arena;
        Tint tint = q.spells.For(QuestSpell.Disintegration).tint;
        Renderer wall = q.level.barrier.visuals[0];
        wall.sharedMaterial = QuestFxAssets.Load(QuestFxAssets.Barrier);

        var barrier = ArenaSceneBuilder.Child("Barrier", root).AddComponent<QuestBarrierFx>();
        barrier.level = q.level;
        barrier.targetGlow = targetGlow;
        barrier.rig = c.wandRig;
        barrier.tip = c.wandTip;
        barrier.viewCamera = c.mainCamera.transform;
        // The wall's own light, on the player's side. Its short range keeps the corridor dark: the violet ends a few
        // metres from the wall. It is not a FlickerLight: those stay dark until the lantern burns.
        barrier.glowLight = ArenaSceneBuilder.PointLight("BarrierLight", barrier.transform, wall.transform.position - wall.transform.forward * barrier.lightDistance,
                                                         0xB98CFF, barrier.lightIntensity, barrier.lightRange, 0f);
        barrier.glowLight.color = tint.color;

        // The wall's hexagons cast on the floor in front of it. The pattern's far end (v = 1) is the wall's foot.
        Vector3 toPlayer = -wall.transform.forward;
        toPlayer = new Vector3(toPlayer.x, 0f, toPlayer.z).normalized;
        Vector3 foot = wall.transform.position + Vector3.down * (q.level.barrierSize.y * 0.5f);
        barrier.floorGlow = ArenaSceneBuilder.Card("FloorGlow", barrier.transform, foot + toPlayer * (QuestFxTextures.HexFloorLength * 0.5f) + Vector3.up * 0.06f,
                                                   Quaternion.LookRotation(-toPlayer, Vector3.up),
                                                   new Vector2(QuestFxTextures.HexFloorWidth, QuestFxTextures.HexFloorLength),
                                                   QuestFxAssets.Load(QuestFxAssets.HexFloor), ArenaLayers.FX, true);
        barrier.cellSize = QuestFxTextures.HexCell;

        // The glowing runes of the arch around the wall and the haze its light makes in the air: the level's own
        // renderers (materials M_QRunes and M_QLightBarrierHaze), found by material name near the wall. They pulse
        // with the wall and die with it. A level without them simply has none.
        var runes = new List<Renderer>();
        foreach (GameObject room in q.level.rooms)
            foreach (Renderer renderer in room.GetComponentsInChildren<Renderer>(true))
                if (renderer.sharedMaterial != null
                    && (renderer.sharedMaterial.name == "M_QRunes" || renderer.sharedMaterial.name == "M_QLightBarrierHaze")
                    && Vector3.Distance(renderer.bounds.center, wall.transform.position) < 6f) runes.Add(renderer);
        barrier.archRunes = runes.ToArray();
        barrier.beam = ArenaSceneBuilder.Line("Beam", barrier.transform, ArenaSceneBuilder.Mat("M_FxLightningCore"), 0.09f, ArenaLayers.FX);
        // The beam starts half a metre from the camera: thin there, full width at the wall.
        barrier.beam.widthCurve = AnimationCurve.EaseInOut(0f, 0.2f, 1f, 1f);
    }

    // ------------------------------------------------------------------ 4 crystal

    private static void Crystal(QuestBuildContext q, Transform root, QuestLighting lighting, QuestTargetGlow targetGlow)
    {
        ArenaSceneBuilder.Context c = q.arena;
        Material material = QuestFxAssets.Load(QuestFxAssets.Crystal);
        Renderer[] visuals = q.level.crystal.visuals;
        Bounds bounds = visuals[0].bounds;
        foreach (Renderer visual in visuals)
        {
            bounds.Encapsulate(visual.bounds);
            var materials = new Material[visual.sharedMaterials.Length];
            for (int i = 0; i < materials.Length; i++) materials[i] = material;
            visual.sharedMaterials = materials;
        }

        var crystal = ArenaSceneBuilder.Child("Crystal", root).AddComponent<QuestCrystalFx>();
        crystal.level = q.level;
        crystal.lighting = lighting;
        crystal.targetGlow = targetGlow;
        crystal.rig = c.wandRig;
        crystal.tip = c.wandTip;
        // The light climbs by world height, so the script needs the crystal's foot and height.
        crystal.baseY = bounds.min.y;
        crystal.height = bounds.size.y;
        crystal.radius = Mathf.Max(bounds.extents.x, bounds.extents.z);

        // Small crystals that circle the restored crystal after the victory.
        crystal.shards = new Renderer[4];
        for (int i = 0; i < crystal.shards.Length; i++)
        {
            MeshRenderer shard = ArenaSceneBuilder.MeshObject("Shard" + i, crystal.transform, QuestFxMeshes.Load(QuestFxMeshes.Shard), ArenaLayers.Props,
                                                              ShadowCastingMode.Off, material);
            shard.transform.position = q.level.crystalCore.position;
            shard.enabled = false;
            crystal.shards[i] = shard;
        }

        // The level's magic circle on the wall behind the crystal gets a thinner drawing with an empty middle, so
        // it frames the crystal instead of crossing it. (One of the level's "restored" glows: QuestLighting raises it.)
        foreach (Renderer glow in q.level.restoredGlows)
            if (glow != null && glow.name == "WallSigil") glow.sharedMaterial = QuestFxAssets.Load(QuestFxAssets.Sigil);
    }

    // ------------------------------------------------------------------ the dragon

    /// <summary>
    /// The real dragon from Dragon.fbx under both wrappers (the boss under level.dragon at scale 1, the young one
    /// under level.smallDragon at the row's scale: the scene check fits it to the corridor), beside the frame's
    /// grey box. Without the FBX the grey box stays alone (QuestDragonModel.Use picks it).
    /// </summary>
    private static void Dragons(QuestBuildContext q)
    {
        QuestStageEntry young = q.spells.Stage(QuestStage.CorridorDragon);
        QuestDragonModel boss = QuestDragonAssets.Build(q.level.dragon, false, 1f);
        QuestDragonModel small = QuestDragonAssets.Build(q.level.smallDragon, true, young != null ? young.dragon.scale : 0.35f);
        Debug.Log("[QuestFxBuilder] dragon: " + (boss != null && small != null ? "Dragon.fbx under both wrappers" : "the grey box only (no Dragon.fbx)"));
    }

    // ------------------------------------------------------------------ warm-up

    private const int MaxSamples = 60, SampleColumns = 10;

    /// <summary>
    /// What QuestFxPrewarm warms up behind the start fade: one small quad for every material of the scene (at
    /// most MaxSamples: first the rooms that are switched off or out of sight at the start, then the effects
    /// and the wand, then the rest), and every text of the HUD, whose letters it asks the fonts for.
    /// </summary>
    private static void Prewarm(QuestBuildContext q, Transform root)
    {
        var prewarm = ArenaSceneBuilder.Child("Prewarm", root).AddComponent<QuestFxPrewarm>();
        prewarm.viewCamera = q.arena.mainCamera.transform;
        Transform parent = ArenaSceneBuilder.Child("Samples", prewarm.transform).transform;
        prewarm.samples = parent.gameObject;

        var seen = new HashSet<Material>();
        int skipped = 0;
        void Collect(Renderer[] renderers)
        {
            foreach (Renderer renderer in renderers)
            {
                if (renderer.transform.IsChildOf(parent)) continue;
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || !seen.Add(material)) continue;
                    if (seen.Count > MaxSamples) { skipped++; continue; }
                    int i = seen.Count - 1;
                    var at = new Vector3((i % SampleColumns - (SampleColumns - 1) * 0.5f) * 0.07f, (i / SampleColumns - 2.5f) * 0.07f, 0f);
                    MeshRenderer sample = ArenaSceneBuilder.Card("Sample" + i, parent, at, Quaternion.identity, new Vector2(0.04f, 0.04f), material, renderer.gameObject.layer);
                    // A material that casts shadows has a shadow pass to warm up as well.
                    sample.shadowCastingMode = renderer.shadowCastingMode == ShadowCastingMode.Off ? ShadowCastingMode.Off : ShadowCastingMode.On;
                }
            }
        }
        // Act I's rooms first (room 0 is in view at the start). Rooms 4-7, the dragons, the length parts and the
        // new stages' targets are left out: the short length never shows them, and Build 1 and 2 warm them in a
        // second list behind the start fade in medium and full (QUEST-SPEC-ACTS-2-3.md 8.4).
        var later = new List<Transform>();
        for (int i = 4; i < q.level.rooms.Length; i++) if (q.level.rooms[i] != null) later.Add(q.level.rooms[i].transform);
        if (q.level.dragon != null) later.Add(q.level.dragon);
        if (q.level.smallDragon != null) later.Add(q.level.smallDragon);
        foreach (QuestLengthPart part in q.level.lengthParts) if (part.part != null) later.Add(part.part.transform);
        foreach (QuestTarget target in q.level.targets) if (target != null && target.stage > QuestStage.Crystal) later.Add(target.transform);
        foreach (Transform anchor in q.level.anchors) if (anchor != null) later.Add(anchor);
        foreach (Transform anchor in q.level.dragonAnchors) if (anchor != null) later.Add(anchor);
        later.AddRange(storyFx);        // the storyline's effects (QuestFxBuilder.Story.cs)
        Renderer[] ActOne(Renderer[] renderers)
        {
            var kept = new List<Renderer>();
            foreach (Renderer renderer in renderers)
            {
                bool skip = false;
                foreach (Transform root in later) skip |= renderer.transform.IsChildOf(root);
                if (!skip) kept.Add(renderer);
            }
            return kept.ToArray();
        }
        for (int i = 1; i < Mathf.Min(4, q.level.rooms.Length); i++) Collect(ActOne(q.level.rooms[i].GetComponentsInChildren<Renderer>(true)));
        Collect(ActOne(q.fxRoot.GetComponentsInChildren<Renderer>(true)));
        Collect(q.arena.wandRig.GetComponentsInChildren<Renderer>(true));
        foreach (GameObject sceneRoot in SceneManager.GetActiveScene().GetRootGameObjects()) Collect(ActOne(sceneRoot.GetComponentsInChildren<Renderer>(true)));
        parent.gameObject.SetActive(false);

        // The HUD's texts, and every letter in them or in the spell table that is not plain ASCII.
        var texts = new List<Text>();
        var extra = new HashSet<char>("\u00B7\u2026\u2019\u2013\u2014\u00D7\u00B0");
        void Letters(string words)
        {
            if (words == null) return;
            foreach (char letter in words)
                if (letter > '~') extra.Add(letter);
        }
        foreach (GameObject sceneRoot in SceneManager.GetActiveScene().GetRootGameObjects())
            foreach (Text text in sceneRoot.GetComponentsInChildren<Text>(true))
            {
                texts.Add(text);
                Letters(text.text);
            }
        foreach (QuestSpellEntry spell in q.spells.spells)
        {
            Letters(spell.displayName);
            Letters(spell.displayName.ToUpperInvariant());
            Letters(spell.gestureLabel);
        }
        foreach (QuestStageEntry row in q.spells.stages)
        {
            Letters(row.helpedText);
            foreach (QuestStepEntry step in row.steps)
            {
                Letters(step.objective);
                Letters(step.targetName);
            }
        }
        prewarm.texts = texts.ToArray();
        PrewarmStory(q, root, later);
        prewarm.extraGlyphs = new string(new List<char>(extra).ToArray());

        q.arena.prewarm.Add(prewarm);
        Debug.Log("[QuestFxBuilder] prewarm: " + Mathf.Min(seen.Count, MaxSamples) + " material sample(s)" + (skipped > 0 ? " (" + skipped + " more left out)" : "")
                  + ", " + texts.Count + " text(s)");
    }
}
