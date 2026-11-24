using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;

/// <summary>
/// The dragon storyline's effects in Act I (Build 1), wired into the scene under FX/QuestFx: the young dragon's
/// (QuestDragonFx: the fireball's body under the Fireball target's Body, the mouth's glow, the Shield's disc, the
/// ward's crackle, the breach's rubble) and the code door's (QuestCodeDoorFx: the numerals' material, the leaves).
/// The real dragon models are built by QuestDragonAssets.Build (QuestFxBuilder.Dragons).
/// </summary>
public static partial class QuestFxBuilder
{
    /// <summary>The storyline's effect objects: the warm-up leaves them out of the short length's list.</summary>
    private static readonly List<Transform> storyFx = new List<Transform>();

    private static void DragonFx(QuestBuildContext q, Transform root)
    {
        ArenaSceneBuilder.Context c = q.arena;
        QuestLevel level = q.level;
        var fx = ArenaSceneBuilder.Child("Dragon", root).AddComponent<QuestDragonFx>();
        storyFx.Add(fx.transform);
        fx.level = level;
        fx.viewCamera = c.mainCamera.transform;
        fx.rig = c.wandRig;
        fx.tip = c.wandTip;
        fx.youngBody = BodyRenderers(level.smallDragon);
        fx.bossBody = BodyRenderers(level.dragon);
        fx.bossEmission = QuestDragonAssets.Emission;
        fx.youngEmission = QuestDragonAssets.Emission * QuestDragonAssets.YoungEmission;

        // ---- the fireball's body, under the moving target's Body (GAMEPLAY moves and switches the root)
        QuestTarget fireball = level.TargetFor(QuestStage.CorridorDragon, 0);
        Transform body = fireball != null ? fireball.transform.Find(QuestNames.Body) : null;
        if (body == null)
        {
            Debug.LogWarning("[QuestFxBuilder] the Fireball target has no Body: its body is built under FX instead (it will not move)");
            body = ArenaSceneBuilder.Child("FireballBody", fx.transform).transform;
        }
        MeshRenderer core = ArenaSceneBuilder.MeshObject("FireballCore", body, ArenaSceneBuilder.MeshAsset("Quad"), ArenaLayers.FX, ShadowCastingMode.Off,
                                                         QuestFxAssets.Load(QuestFxAssets.Fireball));
        core.receiveShadows = false;
        core.transform.localPosition = Vector3.zero;
        core.transform.localScale = Vector3.one * 0.56f;       // the ball's size: the quad turns to the camera in the shader
        fx.fireballCore = core;
        MeshRenderer halo = ArenaSceneBuilder.Card("FireballHalo", body, body.position, Quaternion.identity, new Vector2(0.95f, 0.95f), ArenaSceneBuilder.Mat("M_FxCard"));
        halo.transform.localPosition = Vector3.zero;
        fx.fireballHalo = halo;
        GameObject trailObject = ArenaSceneBuilder.Child("FireballTrail", body, Vector3.zero, ArenaLayers.FX);
        var trail = trailObject.AddComponent<TrailRenderer>();
        trail.sharedMaterial = ArenaSceneBuilder.Mat("M_FxTrail");
        trail.time = 0.42f;
        trail.widthMultiplier = 0.24f;      // thin: the ball comes almost straight at the camera
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.3f, 0.65f), new Keyframe(1f, 0f));
        trail.minVertexDistance = 0.05f;
        trail.alignment = LineAlignment.View;
        trail.textureMode = LineTextureMode.Stretch;
        trail.numCapVertices = 3;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.emitting = false;
        fx.fireballTrail = trail;

        // ---- the stage's one FX light (the mouth, then the fireball) and the wind-up's glow
        fx.fireLight = ArenaSceneBuilder.PointLight("FireLight", fx.transform, Vector3.zero, 0xFF7A2A, 0f, fx.fireLightRange, 0f);
        fx.fireLight.enabled = false;
        fx.mouthGlow = ArenaSceneBuilder.Card("MouthGlow", fx.transform, Vector3.zero, Quaternion.identity, Vector2.one, ArenaSceneBuilder.Mat("M_FxCardFlat"));

        // ---- the Shield and the ward
        fx.shieldDisc = ArenaSceneBuilder.Card("ShieldDisc", fx.transform, Vector3.zero, Quaternion.identity, Vector2.one,
                                               QuestFxAssets.Load(QuestFxAssets.ShieldDisc), ArenaLayers.FXNoReflect);
        fx.shieldRing = ArenaSceneBuilder.Card("ShieldRing", fx.transform, Vector3.zero, Quaternion.identity, Vector2.one,
                                               QuestFxAssets.Load(QuestFxAssets.ShieldRing), ArenaLayers.FXNoReflect);
        fx.strikeStreak = ArenaSceneBuilder.Line("StrikeStreak", fx.transform, ArenaSceneBuilder.Mat("M_FxLightningCore"), 0.08f, ArenaLayers.FX);
        fx.strikeStreak.positionCount = 2;
        fx.wardCrackle = ArenaSceneBuilder.Card("WardCrackle", fx.transform, Vector3.zero, Quaternion.identity, Vector2.one,
                                                QuestFxAssets.Load(QuestFxAssets.WardCrackle), ArenaLayers.FXNoReflect);

        // ---- the breach's rubble: a few stones that fall through it when the dragon drops (they stay where they land)
        Transform stones = ArenaSceneBuilder.Child("Rubble", fx.transform).transform;
        Mesh rock = QuestStoryMeshes.Load(QuestStoryMeshes.Rubble);
        Material stone = QuestFxAssets.Load(QuestFxAssets.Rubble);
        var list = new List<Transform>();
        float[] sizes = { 0.34f, 0.22f, 0.28f, 0.18f, 0.3f, 0.2f, 0.25f, 0.16f };
        for (int i = 0; i < sizes.Length; i++)
        {
            MeshRenderer r = ArenaSceneBuilder.MeshObject("Stone" + i, stones, rock, ArenaLayers.Props, ShadowCastingMode.Off, stone);
            r.transform.localScale = new Vector3(sizes[i], sizes[i] * 0.75f, sizes[i] * 0.9f);
            list.Add(r.transform);
        }
        fx.rubble = list.ToArray();

        fx.placeholderEyes = new Renderer[2];
        for (int i = 0; i < 2; i++)
            fx.placeholderEyes[i] = ArenaSceneBuilder.Card(i == 0 ? "PlaceholderEyeL" : "PlaceholderEyeR", fx.transform, Vector3.zero, Quaternion.identity, Vector2.one,
                                                           ArenaSceneBuilder.Mat("M_FxCardFlat"));
        foreach (Renderer eye in fx.placeholderEyes) eye.enabled = false;

        // Hidden at first (the script hides them too, at Awake).
        foreach (Renderer r in new Renderer[] { core, halo, fx.mouthGlow, fx.shieldDisc, fx.shieldRing, fx.wardCrackle }) r.enabled = false;
        fx.strikeStreak.enabled = false;
    }

    /// <summary>The body renderers of the real model under a wrapper (not the wings, not the plates): their emission follows the state.</summary>
    private static Renderer[] BodyRenderers(Transform wrapper)
    {
        var list = new List<Renderer>();
        QuestDragonModel real = null;
        foreach (QuestDragonModel model in QuestDragonModel.ModelsUnder(wrapper)) if (!model.placeholder) real = model;
        if (real == null) return list.ToArray();
        foreach (Renderer r in real.GetComponentsInChildren<Renderer>(true))
        {
            if (QuestDragonAssets.IsWing(r) || System.Array.IndexOf(real.plates, r) >= 0) continue;
            list.Add(r);
        }
        return list.ToArray();
    }

    private static void CodeDoorFx(QuestBuildContext q, Transform root)
    {
        QuestLevel level = q.level;
        var door = ArenaSceneBuilder.Child("CodeDoor", root).AddComponent<QuestCodeDoorFx>();
        storyFx.Add(door.transform);
        door.level = level;
        Transform numerals = level.Anchor(QuestNames.CodeNumerals);
        var cards = new List<Renderer>();
        Material material = QuestFxAssets.Load(QuestFxAssets.Numeral);
        for (int i = 1; i <= QuestNames.CodeNumeralCount; i++)
        {
            Transform card = numerals != null ? numerals.Find(QuestNames.CodeNumeral + i) : null;
            Renderer r = card != null ? card.GetComponent<Renderer>() : null;
            if (r == null)
            {
                Debug.LogWarning("[QuestFxBuilder] no " + QuestNames.CodeNumeral + i + " under " + QuestNames.CodeNumerals + ": the code door shows fewer numerals");
                continue;
            }
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            cards.Add(r);
        }
        door.numerals = cards.ToArray();
        Transform leaves = level.Anchor(QuestNames.HallDoorLeaves);
        door.leafL = leaves != null ? leaves.Find(QuestNames.LeafL) : null;
        door.leafR = leaves != null ? leaves.Find(QuestNames.LeafR) : null;
        if (door.leafL == null || door.leafR == null) Debug.LogWarning("[QuestFxBuilder] the hall door has no LeafL / LeafR under " + QuestNames.HallDoorLeaves);
    }

    /// <summary>
    /// The second warm-up list (8.4): the storyline's materials (the dragons, rooms 4-7, the length parts, the new
    /// targets and effects), warmed behind the start fade only when the run plays the young dragon (medium and full:
    /// its breach, a length part, is shown by then). Short warms only the first list, as before.
    /// </summary>
    private static void PrewarmStory(QuestBuildContext q, Transform root, List<Transform> later)
    {
        GameObject breach = null;
        foreach (QuestLengthPart part in q.level.lengthParts)
            if (part.part != null && part.stage == QuestStage.CorridorDragon && part.withStage) breach = part.part;
        var prewarm = ArenaSceneBuilder.Child("PrewarmStory", root).AddComponent<QuestFxPrewarm>();
        prewarm.viewCamera = q.arena.mainCamera.transform;
        prewarm.onlyIfActive = breach;
        Transform parent = ArenaSceneBuilder.Child("Samples", prewarm.transform).transform;
        prewarm.samples = parent.gameObject;
        var seen = new HashSet<Material>();
        int skipped = 0;
        foreach (Transform t in later)
        {
            if (t == null) continue;
            foreach (Renderer renderer in t.GetComponentsInChildren<Renderer>(true))
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || !seen.Add(material)) continue;
                    if (seen.Count > MaxSamples) { skipped++; continue; }
                    int i = seen.Count - 1;
                    var at = new Vector3((i % SampleColumns - (SampleColumns - 1) * 0.5f) * 0.07f, (i / SampleColumns - 2.5f) * 0.07f, 0f);
                    MeshRenderer sample = ArenaSceneBuilder.Card("Sample" + i, parent, at, Quaternion.identity, new Vector2(0.04f, 0.04f), material, renderer.gameObject.layer);
                    sample.shadowCastingMode = renderer.shadowCastingMode == ShadowCastingMode.Off ? ShadowCastingMode.Off : ShadowCastingMode.On;
                }
        }
        parent.gameObject.SetActive(false);
        q.arena.prewarm.Add(prewarm);
        Debug.Log("[QuestFxBuilder] prewarm (medium, full): " + Mathf.Min(seen.Count, MaxSamples) + " more material sample(s)" + (skipped > 0 ? " (" + skipped + " left out)" : "")
                  + (breach == null ? "; no breach part: never warmed" : ""));
    }
}
