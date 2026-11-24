using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;

/// <summary>
/// The world's effects of the dragon storyline (Build 2, QUEST-SPEC-ACTS-2-3.md 8.4), wired under FX/QuestFx:
/// the lighting's camera (the yard's far clip), the world's sounds (QuestWorldAudio), the key's rim and the lock's
/// marker for the carry's effects, the vision (QuestVisionBake, QuestVisionFx), the stair door and its torches
/// (QuestStairDoorFx), the gate (QuestGateFx), the portcullis (QuestPortcullisFx), the final crystal and the dawn
/// (QuestDawnFx), the world reels (QuestFxWorldDemo) and a warm-up list for the yard's and the cave's materials.
/// Called from QuestFxBuilder.Build after the Act I storyline's effects, before the warm-up.
/// </summary>
public static partial class QuestFxBuilder
{
    private const string VisionMaterial = "M_QFxVision";
    private const string FinalCrystalMaterial = "M_QFxFinalCrystal";

    private static void World(QuestBuildContext q, Transform root, QuestLighting lighting, QuestTargetGlow targetGlow)
    {
        ArenaSceneBuilder.Context c = q.arena;
        QuestLevel level = q.level;
        Transform cameraTransform = c.mainCamera.transform;
        lighting.viewCamera = c.mainCamera;

        Transform world = ArenaSceneBuilder.Child("World", root).transform;
        storyFx.Add(world);
        WorldAudio(q, world);
        KeyCarry(q, root, targetGlow);
        Vision(q, world);
        StairDoor(q, world, lighting);

        var gate = ArenaSceneBuilder.Child("Gate", world).AddComponent<QuestGateFx>();
        gate.level = level;
        gate.viewCamera = cameraTransform;

        var portcullis = ArenaSceneBuilder.Child("Portcullis", world).AddComponent<QuestPortcullisFx>();
        portcullis.level = level;
        portcullis.viewCamera = cameraTransform;
        portcullis.rig = c.wandRig;
        portcullis.tip = c.wandTip;
        // Disintegration's beam from the wand (as the barrier's), then the crackle along the bars and the chain.
        portcullis.beam = ArenaSceneBuilder.Line("Beam", portcullis.transform, ArenaSceneBuilder.Mat("M_FxLightningCore"), 0.09f, ArenaLayers.FX);
        portcullis.beam.widthCurve = AnimationCurve.EaseInOut(0f, 0.2f, 1f, 1f);
        // LEVEL's chain that holds the jammed portcullis (Room6_Yard/PortcullisChains): it snaps.
        if (level.rooms.Length > 6 && level.rooms[6] != null)
            foreach (Transform t in level.rooms[6].GetComponentsInChildren<Transform>(true))
                if (t.name == "PortcullisChains") portcullis.chains = t.gameObject;

        Dawn(q, world, lighting);

        var demo = ArenaSceneBuilder.Child("WorldDemo", world).AddComponent<QuestFxWorldDemo>();
        demo.level = level;
        demo.cameraRig = c.cameraRig;
        demo.gameplay = q.gameplayRoot != null ? q.gameplayRoot.gameObject : null;
        PrewarmWorld(q, root);
    }

    // ------------------------------------------------------------------ sound

    private static void WorldAudio(QuestBuildContext q, Transform parent)
    {
        GameObject audioRoot = ArenaSceneBuilder.Child("WorldAudio", parent);
        var audio = audioRoot.AddComponent<QuestWorldAudio>();
        audio.level = q.level;
        audio.viewCamera = q.arena.mainCamera.transform;
        audio.voices = new AudioSource[5];
        for (int i = 0; i < audio.voices.Length; i++) audio.voices[i] = ArenaSceneBuilder.Source("Voice" + i, audioRoot.transform, 0.6f);
        string[] loops = System.Enum.GetNames(typeof(QuestWorldLoop));
        audio.loops = new AudioSource[loops.Length];
        for (int i = 0; i < loops.Length; i++) audio.loops[i] = ArenaSceneBuilder.Source(loops[i], audioRoot.transform, 0f);
    }

    // ------------------------------------------------------------------ the key's carry: its rim and the lock's marker

    private static void KeyCarry(QuestBuildContext q, Transform root, QuestTargetGlow targetGlow)
    {
        QuestLevel level = q.level;
        QuestLevitationFx levitation = root.GetComponentInChildren<QuestLevitationFx>(true);
        if (levitation == null) return;
        var markers = new List<QuestPlankMarker> { levitation.marker };
        var auras = new List<QuestPlankAura> { levitation.aura };
        for (int index = 0; index < level.carries.Length; index++)
        {
            QuestCarry carry = level.carries[index];
            if (!carry.IsSet || carry.target == level.plank || carry.target.visuals == null || carry.target.visuals.Length == 0) continue;
            string name = carry.target.id;
            Mesh hull = QuestFxMeshes.Hull("QFx" + name + "Hull", carry.target.transform, carry.target.visuals);
            Material ghost = QuestFxAssets.Load(QuestFxAssets.Ghost);

            var aura = ArenaSceneBuilder.Child(name + "Aura", levitation.transform).AddComponent<QuestPlankAura>();
            storyFx.Add(aura.transform);
            aura.level = level;
            aura.targetGlow = targetGlow;
            aura.carryIndex = index;
            aura.rim = HullObject("Rim", aura.transform, hull, ghost, carry.target.transform);
            aura.halo = HullObject("RimHalo", aura.transform, hull, ghost, carry.target.transform);
            aura.underGlow = ArenaSceneBuilder.Card("UnderGlow", aura.transform, carry.target.transform.position, Quaternion.identity, Vector2.one,
                                                    ArenaSceneBuilder.Mat("M_FxCard"), ArenaLayers.FX, true);
            aura.underGlow.enabled = false;
            aura.underGlowLevel = 0.12f;
            aura.carryLevel = 0.8f;
            auras.Add(aura);

            // The lock's marker: the key's outline in the lock and the chevrons; no pillars, no ground glows.
            var marker = ArenaSceneBuilder.Child(name + "Marker", levitation.transform).AddComponent<QuestPlankMarker>();
            storyFx.Add(marker.transform);
            marker.level = level;
            marker.carryIndex = index;
            marker.mask = HullObject("SlotMask", marker.transform, hull, QuestFxAssets.Load(QuestFxAssets.GhostMask), carry.slot);
            marker.outline = HullObject("SlotOutline", marker.transform, hull, ghost, carry.slot);
            marker.halo = HullObject("SlotHalo", marker.transform, hull, ghost, carry.slot);
            marker.pillars = new Renderer[0];
            marker.bridgeheads = new Renderer[0];
            marker.guide = ArenaSceneBuilder.Line("Guide", marker.transform, QuestFxAssets.Load(QuestFxAssets.Chevrons), 0.16f, ArenaLayers.FX);
            marker.guide.textureMode = LineTextureMode.Tile;
            var ends = new Gradient();
            ends.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            marker.guide.colorGradient = ends;
            marker.outlineLevel = 1.2f;
            marker.haloLevel = 0.12f;
            markers.Add(marker);
        }
        levitation.markers = markers.ToArray();
        levitation.auras = auras.ToArray();
    }

    // ------------------------------------------------------------------ the vision

    private static void Vision(QuestBuildContext q, Transform parent)
    {
        QuestLevel level = q.level;
        Transform anchor = level.Anchor(QuestNames.VisionCard);
        Texture2D picture = QuestVisionBake.Bake(level);
        Material material = VisionMat(picture);

        var vision = ArenaSceneBuilder.Child("Vision", parent).AddComponent<QuestVisionFx>();
        vision.level = level;
        // The card on the round panel: the anchor's pose, the size of what LEVEL put there (else 2.6 m).
        Vector3 at = anchor != null ? anchor.position : new Vector3(0f, 3.3f, 53.9f);
        Quaternion facing = Quaternion.LookRotation(Vector3.forward, Vector3.up);       // the far wall faces the player (-z): the card's front looks -z
        float diameter = 3.4f;      // above the crystal's tip, seen from Station3_Sanctum (the HUD's card steps aside during the vision)
        // In front of the wall: the vision floats before the panel, clear of the wall's cornices, mouldings and the dome
        // (polish, 22 Nov: 1.2 m, was 0.6, for the bigger card).
        at -= Vector3.forward * 1.2f;
        if (anchor != null)
        {
            Renderer[] rs = anchor.GetComponentsInChildren<Renderer>(true);
            if (rs.Length > 0)
            {
                Bounds b = rs[0].bounds;
                foreach (Renderer r in rs) b.Encapsulate(r.bounds);
                // Polish, 22 Nov: the vision is about 1.75 x the panel (it was 0.92 x: about 11 % of the screen's height
                // from Station3, too small to read); it bursts out of its roundel to 25-30 % of the screen's height.
                diameter = Mathf.Clamp(Mathf.Max(b.size.x, b.size.y) * 1.75f, 1.2f, 4.6f);
            }
        }
        // It must be seen over the crystal from the sanctum's station: if the crystal's tip would hide its lower
        // part, it goes up the wall until its bottom clears the sightline over the tip (and says so).
        Vector3 tip = level.crystal != null ? CrystalTip(level.crystal) : new Vector3(0f, 3.4f, 46f);
        if (level.stations.Length > 3 && level.stations[3] != null && tip.z < at.z)
        {
            Vector3 eye = level.stations[3].position;
            float clear = tip.y + 0.12f + (tip.y - eye.y) * (at.z - tip.z) / Mathf.Max(0.5f, tip.z - eye.z);
            // (polish, 22 Nov) the crystal's tip may hide the lowest fifth of the bigger card (it stands in front of it,
            // the beam rises from it into the vision); raised only beyond that, so the card stays inside the picture.
            float hidden = diameter * 0.2f;
            float bottom = at.y - diameter * 0.5f + hidden;
            if (bottom < clear)
            {
                // (polish, 22 Nov) expected since the card is 1.75 x the panel: it rises until it clears the crystal's tip.
                Debug.Log("[QuestFxBuilder] the vision card at y " + at.y.ToString("0.00") + " would be too much hidden behind the crystal from Station3_Sanctum: raised to y "
                          + (clear - hidden + diameter * 0.5f).ToString("0.00"));
                at.y = clear - hidden + diameter * 0.5f;
            }
        }
        Debug.Log("[QuestFxBuilder] the vision: a card of " + diameter.ToString("0.00") + " m at (" + at.x.ToString("0.00") + ", " + at.y.ToString("0.00") + ", " + at.z.ToString("0.00") + ")");
        vision.card = ArenaSceneBuilder.Card("VisionCard", vision.transform, at, facing, new Vector2(diameter, diameter), material, ArenaLayers.FXNoReflect);
        vision.card.enabled = false;
        vision.beam = ArenaSceneBuilder.Line("Beam", vision.transform, ArenaSceneBuilder.Mat("M_FxLightningCore"), vision.beamWidth, ArenaLayers.FX);
        vision.beam.widthCurve = AnimationCurve.EaseInOut(0f, 0.7f, 1f, 1f);
        vision.crystalTip = tip;
        foreach (QuestLengthPart part in level.lengthParts)
            if (part.part != null && part.part.name == QuestNames.VisionCard) vision.endingPart = part.part;
        if (vision.endingPart == null && anchor != null) vision.endingPart = anchor.gameObject;
    }

    /// <summary>The first crystal's tip, from its meshes.</summary>
    private static Vector3 CrystalTip(QuestTarget crystal)
    {
        if (crystal.visuals == null || crystal.visuals.Length == 0 || crystal.visuals[0] == null) return crystal.AimPoint + Vector3.up;
        Bounds b = crystal.visuals[0].bounds;
        foreach (Renderer r in crystal.visuals) if (r != null) b.Encapsulate(r.bounds);
        return new Vector3(b.center.x, b.max.y - 0.05f, b.center.z);
    }

    private static Material VisionMat(Texture2D picture)
    {
        string path = QuestFxAssets.MaterialFolder + "/" + VisionMaterial + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = ArenaEditorUtil.Load<Shader>(QuestFxAssets.ShaderFolder + "/QuestVision.shader");
        if (m == null) m = ArenaEditorUtil.SaveAsset(new Material(shader) { name = VisionMaterial }, path);
        m.shader = shader;
        m.SetTexture("_MainTex", picture);
        m.SetTexture("_NoiseTex", ArenaMaterialGen.Generated("T_Noise"));
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ the stair door and its torches

    private static void StairDoor(QuestBuildContext q, Transform parent, QuestLighting lighting)
    {
        QuestLevel level = q.level;
        var door = ArenaSceneBuilder.Child("StairDoor", parent).AddComponent<QuestStairDoorFx>();
        door.level = level;
        door.lighting = lighting;
        Transform leaves = level.Anchor(QuestNames.StairDoorLeaves);
        var lights = new List<Light>();
        var flames = new List<Renderer>();
        var glows = new List<Renderer>();
        for (int i = 4; i <= 5 && i < level.rooms.Length; i++)
        {
            if (level.rooms[i] == null) continue;
            foreach (Light l in level.rooms[i].GetComponentsInChildren<Light>(true))
                if (l.type == LightType.Point) lights.Add(l);
            foreach (Renderer r in level.rooms[i].GetComponentsInChildren<Renderer>(true))
            {
                Material m = r.sharedMaterial;
                string shader = m != null && m.shader != null ? m.shader.name : "";
                if (shader.Contains("Flame")) flames.Add(r);
                else if (r.name.Contains("Halo") || r.name.Contains("Wash") || r.name.Contains("TorchHaze")) glows.Add(r);
            }
        }
        // Up the flight: nearest to the door first (along the path: z, then height).
        lights.Sort((a, b) => (a.transform.position.z + a.transform.position.y * 0.5f).CompareTo(b.transform.position.z + b.transform.position.y * 0.5f));
        door.torchLights = lights.ToArray();
        door.flames = flames.ToArray();
        door.glows = glows.ToArray();
        Debug.Log("[QuestFxBuilder] stair door: " + lights.Count + " torch light(s), " + flames.Count + " flame mesh(es), " + glows.Count + " glow card(s) catch up the flight"
                  + (leaves == null ? "; no StairDoorLeaves" : ""));
    }

    // ------------------------------------------------------------------ the final crystal and the dawn

    private static void Dawn(QuestBuildContext q, Transform parent, QuestLighting lighting)
    {
        QuestLevel level = q.level;
        var dawn = ArenaSceneBuilder.Child("Dawn", parent).AddComponent<QuestDawnFx>();
        dawn.level = level;
        dawn.lighting = lighting;
        dawn.viewCamera = q.arena.mainCamera.transform;
        QuestTarget crystal = level.TargetFor(QuestStage.FinalCrystal);
        if (crystal != null && crystal.visuals != null && crystal.visuals.Length > 0)
        {
            Material material = FinalCrystalMat();
            Bounds b = crystal.visuals[0].bounds;
            foreach (Renderer r in crystal.visuals)
            {
                if (r == null) continue;
                b.Encapsulate(r.bounds);
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = material;
                r.sharedMaterials = mats;
            }
            dawn.baseY = b.min.y;
            dawn.height = b.size.y;
            dawn.radius = Mathf.Max(b.extents.x, b.extents.z);
        }
        dawn.pillar = ArenaSceneBuilder.Line("Pillar", dawn.transform, ArenaSceneBuilder.Mat("M_FxLightningCore"), 0.35f, ArenaLayers.FX);
        dawn.pillarHalo = ArenaSceneBuilder.Line("PillarHalo", dawn.transform, ArenaSceneBuilder.Mat("M_FxLightningHalo"), 1.6f, ArenaLayers.FX);
        dawn.dawnShaft = ArenaSceneBuilder.Line("DawnShaft", dawn.transform, ArenaSceneBuilder.Mat("M_FxLightningHalo"), 3.4f, ArenaLayers.FX);
        dawn.pillar.widthCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0.5f);
        dawn.dawnShaft.widthCurve = AnimationCurve.Linear(0f, 0.8f, 1f, 1.4f);
        Transform sky = level.Anchor(QuestNames.DawnSky);
        Vector3 skyAt = sky != null ? sky.position : (crystal != null ? crystal.transform.position + Vector3.up * 10f : Vector3.up * 20f);
        dawn.skyGlow = ArenaSceneBuilder.Card("SkyGlow", dawn.transform, skyAt + Vector3.down * 0.15f, Quaternion.Euler(90f, 0f, 0f), new Vector2(4.6f, 4.6f),
                                              ArenaSceneBuilder.Mat("M_FxCardFlat"), ArenaLayers.FXNoReflect);
        dawn.skyGlow.enabled = false;
    }

    private static Material FinalCrystalMat()
    {
        string path = QuestFxAssets.MaterialFolder + "/" + FinalCrystalMaterial + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = ArenaEditorUtil.Load<Shader>(QuestFxAssets.ShaderFolder + "/QuestCrystal.shader");
        if (m == null) m = ArenaEditorUtil.SaveAsset(new Material(shader) { name = FinalCrystalMaterial }, path);
        m.shader = shader;
        m.SetTexture("_NoiseTex", ArenaMaterialGen.Generated("T_Noise"));
        // Darker and colder than the first crystal: the dragon fed on its light. A faint ember deep inside.
        // (As LEVEL's stand-in M_QFinalCrystal: dark blue-black with a breath of cold light deep in it.)
        m.SetColor("_BaseColor", ArenaEditorUtil.Hex(0x1A2030));
        m.SetColor("_EmberColor", new Color(0.036f, 0.07f, 0.09f, 1f));
        m.SetColor("_RimColor", new Color(0.14f, 0.2f, 0.38f, 1f));
        m.SetFloat("_Peak", 7f);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ warm-up

    /// <summary>
    /// A third warm-up list for the yard's and the cave's materials and the world's effects (8.4: the yard's and
    /// the cave's materials go into the second list, warmed behind the start fade in medium and full). The
    /// storyline's second list (PrewarmStory) is capped at 60 and may not reach them: this one holds the rest,
    /// under the same condition (the corridor's breach is shown: medium and full).
    /// </summary>
    private static void PrewarmWorld(QuestBuildContext q, Transform root)
    {
        GameObject breach = null;
        foreach (QuestLengthPart part in q.level.lengthParts)
            if (part.part != null && part.stage == QuestStage.CorridorDragon && part.withStage) breach = part.part;
        var prewarm = ArenaSceneBuilder.Child("PrewarmWorld", root).AddComponent<QuestFxPrewarm>();
        storyFx.Add(prewarm.transform);     // its sample quads stay out of Act I's list (short warms exactly what it did)
        prewarm.viewCamera = q.arena.mainCamera.transform;
        prewarm.onlyIfActive = breach;
        Transform parent = ArenaSceneBuilder.Child("Samples", prewarm.transform).transform;
        prewarm.samples = parent.gameObject;
        var sources = new List<Transform>();
        for (int i = 6; i < q.level.rooms.Length; i++) if (q.level.rooms[i] != null) sources.Add(q.level.rooms[i].transform);
        for (int i = 4; i < Mathf.Min(6, q.level.rooms.Length); i++) if (q.level.rooms[i] != null) sources.Add(q.level.rooms[i].transform);
        Transform worldFx = root.Find("World");
        if (worldFx != null) sources.Add(worldFx);
        // The dragons' effects too (polish, 22 Nov: QuestDragonCheck found the breath's core, the yard's dust and the
        // plates' shards in no list: a first-use hitch on the laptop when they first show).
        Transform dragonFx = root.Find("Dragon");
        if (dragonFx != null) sources.Add(dragonFx);
        var seen = new HashSet<Material>();
        int skipped = 0;
        foreach (Transform t in sources)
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
        parent.gameObject.SetActive(false);
        q.arena.prewarm.Add(prewarm);
        // The yard's two shadow cascades in the warm-up's last frames (QuestYardPrewarm), so the landing does not stutter.
        var yard = prewarm.gameObject.AddComponent<QuestYardPrewarm>();
        yard.level = q.level;
        yard.onlyIfActive = breach;
        q.arena.prewarm.Add(yard);
        Debug.Log("[QuestFxBuilder] prewarm (medium, full; the yard, the cave, the world's effects): " + Mathf.Min(seen.Count, MaxSamples) + " material sample(s)"
                  + (skipped > 0 ? " (" + skipped + " left out)" : ""));
    }
}
