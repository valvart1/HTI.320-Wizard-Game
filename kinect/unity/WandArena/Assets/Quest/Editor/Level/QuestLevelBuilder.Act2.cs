using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WandArena;
using WandQuest;
using L = QuestLevelLayout;

// Act II (QUEST-SPEC-ACTS-2-3.md 3.5, 4.1, 4.2, 8.3): the sanctum's stair door and the vision's round panel,
// Room4_Stairs and Room5_GateChamber for real, replacing the frame's grey boxes (QuestGreybox.Fill adds only what
// the level lacks): the rooms on their own rendering layer, the key, its chain, the lock and the gate, station 7
// and path 8 (the climb, the rooms swap on the landing), the act's ambient light and fog, the tour's views (with
// the render checks of the swap) and the checks (the view rule, the climb's eye and clearance, the light groups).
public static partial class QuestLevelBuilder
{
    /// <summary>The rendering layer of rooms 4-5 (8.3 point 4): only their own lights light them.</summary>
    public const string AscentLayerName = "Ascent";
    /// <summary>Its mask, set by Act2Rooms (QuestLevelLighting.Act2 gives the rooms' lights the same).</summary>
    public static uint AscentMask { get; private set; } = 1u << 1;

    private static QuestTarget gateKeyTarget, shade1, shade2;
    private static readonly List<Transform> Act2AnchorList = new List<Transform>();
    private static GameObject visionCard;
    private static Transform stairsLanding, gateKeySlot, gateKeyPlane;

    // ------------------------------------------------------------------ the rooms

    static partial void Act2Rooms(QuestBuildContext q)
    {
        Act2AnchorList.Clear();
        AscentMask = AscentRenderingLayer();
        SanctumParts(q.level.rooms[3].transform);
        Transform stairs = RoomAt(q, 4), gate = RoomAt(q, 5);
        BuildStairs(stairs);
        BuildGateChamber(gate);
    }

    /// <summary>
    /// The rendering layer named Ascent (ProjectSettings/TagManager.asset, m_RenderingLayers): made if it is not
    /// there (in the first free slot after Default). URP lights only what shares a defined layer with them, so the
    /// name must exist for the rooms' lights to work in the player as well. Returns its mask.
    /// </summary>
    private static uint AscentRenderingLayer()
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        SerializedObject tags = assets != null && assets.Length > 0 ? new SerializedObject(assets[0]) : null;
        SerializedProperty layers = tags?.FindProperty("m_RenderingLayers");
        if (layers == null || !layers.isArray)
        {
            Debug.LogWarning("[QuestLevel] no rendering layer list in ProjectSettings/TagManager.asset: rooms 4-5 use layer 1 unnamed (their lights would light nothing)");
            return 1u << 1;
        }
        int index = -1;
        for (int i = 0; i < layers.arraySize; i++)
            if (layers.GetArrayElementAtIndex(i).stringValue == AscentLayerName) index = i;
        if (index < 0)
        {
            for (int i = 1; i < layers.arraySize && index < 0; i++)
                if (string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue)) index = i;
            if (index < 0)
            {
                index = Mathf.Max(1, layers.arraySize);
                layers.arraySize = index + 1;
            }
            layers.GetArrayElementAtIndex(index).stringValue = AscentLayerName;
            tags.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log("[QuestLevel] rendering layer " + index + " is now named " + AscentLayerName + " (ProjectSettings/TagManager.asset): rooms 4-5 and their lights (8.3)");
        }
        return 1u << index;
    }

    /// <summary>
    /// Room3_Sanctum's Act II parts: StairDoor (at the far wall) holding StairDoorLeaves with LeafL and LeafR on
    /// their hinges (the leaves' meshes are the wall's own stones, QuestLevelMeshes.Sanctum.Act2.cs), and the
    /// VisionCard anchor with the round panel under it (a length part: medium and full).
    /// </summary>
    private static void SanctumParts(Transform sanctum)
    {
        Transform door = ArenaSceneBuilder.Child(QuestNames.StairDoor, sanctum, new Vector3(0f, 0f, L.StairDoorZ)).transform;
        Transform leaves = ArenaSceneBuilder.Child(QuestNames.StairDoorLeaves, door).transform;
        Act2AnchorList.Add(leaves);
        foreach ((string name, float hingeX, string mesh) in new[] { (QuestNames.LeafL, -L.StairDoorHalfWidth, "QStairLeafL"), (QuestNames.LeafR, L.StairDoorHalfWidth, "QStairLeafR") })
        {
            Transform pivot = ArenaSceneBuilder.Child(name, leaves, new Vector3(hingeX, 0f, 0f)).transform;
            MeshRenderer stone = Part("Stone", pivot, mesh, ArenaLayers.Architecture, false, Own("M_QBlocks"));
            stone.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);     // the mesh is in world coordinates
        }
        visionCard = ArenaSceneBuilder.Child(QuestNames.VisionCard, sanctum, L.VisionAnchor);
        visionCard.transform.rotation = Quaternion.Euler(0f, 180f, 0f);                   // facing the player (-z)
        MeshRenderer panel = Part("Panel", visionCard.transform, "QVisionPanel", ArenaLayers.Architecture, false, Own("M_QBlocks"));
        panel.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Act2AnchorList.Add(visionCard.transform);
    }

    /// <summary>Room4_Stairs: the shaft's stone, the steps, two torches; StairsLanding (path 8's waypoint where the rooms swap).</summary>
    private static void BuildStairs(Transform room)
    {
        Part("Stone", room, "QStairStone", ArenaLayers.Architecture, false, Own("M_QBlocks"));
        Part("Steps", room, "QStairSteps", ArenaLayers.Floor, false, Own("M_QBlocks"));
        Part("Torches", room, "QStairTorches", ArenaLayers.Props, false, Arena("M_Iron"));
        Flames(room, "QStairFlames");
        stairsLanding = ArenaSceneBuilder.Child(QuestNames.StairsLanding, room, L.StairsLanding).transform;
        stairsLanding.rotation = Quaternion.Euler(L.StairsLandingPitch, 0f, 0f);
        Act2AnchorList.Add(stairsLanding);
    }

    /// <summary>
    /// Room5_GateChamber: floor, stone, torches; the gate (GateLeaves: LeafL, LeafR on their hinges, each with its
    /// bolt under a mount turned round, so QuestGateFx's slide 'outward' draws it back across the seam); the key
    /// (GateKey) hanging bow up, its chain (GateKeyChain: origin at the hook), the lock (GateKeySlot: the key's
    /// pose in the lock box, +z down: it goes in from above), the carry's plane (GateKeyPlane); the Shades' points
    /// and targets (full only, not in this build: built switched off).
    /// </summary>
    private static void BuildGateChamber(Transform room)
    {
        Part("Floor", room, "QGateFloor", ArenaLayers.Floor, false, Own("M_QFlag"));
        Part("Stone", room, "QGateStone", ArenaLayers.Architecture, false, Own("M_QBlocks"));
        Part("Torches", room, "QGateTorches", ArenaLayers.Props, false, Arena("M_Iron"));
        Flames(room, "QGateFlames");
        Part("Props", room, "QGateProps", ArenaLayers.Props, false, Own("M_QPlank"), Own("M_QGateIron"));

        Transform leaves = ArenaSceneBuilder.Child(QuestNames.GateLeaves, room, new Vector3(0f, L.GateFloor, L.GateEndZ)).transform;
        Act2AnchorList.Add(leaves);
        foreach ((string name, float side, string mesh) in new[] { (QuestNames.LeafL, 1f, "QGateLeafL"), (QuestNames.LeafR, -1f, "QGateLeafR") })
        {
            Transform pivot = ArenaSceneBuilder.Child(name, leaves, new Vector3(-side * L.GateLeafWidth, 0f, 0f)).transform;
            Part("Leaf", pivot, mesh, ArenaLayers.Props, false, Own("M_QPlank"), Own("M_QGateIron"));
            // The bolt at the seam: its mount faces the other way, so +x of the mount points back onto this leaf.
            float boltY = QuestLevelMeshes.GateBoltY[side > 0f ? 0 : 1];
            Transform mount = ArenaSceneBuilder.Child("BoltMount", pivot, new Vector3(side * L.GateLeafWidth, boltY, QuestLevelMeshes.GateBoltZ)).transform;
            mount.localRotation = Quaternion.Euler(0f, 180f, 0f);
            MeshRenderer bolt = Part("Bolt", mount, "QGateBolt", ArenaLayers.Props, false, Own("M_QGateIron"));
            bolt.transform.localPosition = new Vector3(side > 0f ? 0.001f : -0.001f, 0f, 0f);
        }

        Transform chain = ArenaSceneBuilder.Child(QuestNames.GateKeyChain, room, QuestLevelMeshes.GateHook).transform;
        Part("Chain", chain, "QGateChain", ArenaLayers.Props, false, Own("M_QGateIron"));
        Act2AnchorList.Add(chain);
        Quaternion hanging = Quaternion.Euler(90f, 0f, 0f);         // the key's +z (its bit) down, its bow up and facing the player
        gateKeyTarget = Target(QuestNames.GateKey, room, QuestStage.GateKey, L.GateKeyHang, hanging, Vector3.zero, 0.8f, "QGateKey",
                               Own("M_QKeyBrass"), Own("M_QGateIron"));
        Rim(gateKeyTarget, 4f, 0.7f);
        // The key turns a little on its chain, as in a draught, from the stage's start (polish, 22 Nov: the eye finds
        // what moves; guidance only, it is never moved toward anything): its visual and overlay hang from a pivot at
        // the bow's top, turned by a QuestSway of its own (Act I's one is made before these rooms).
        Transform keyRoot = gateKeyTarget.transform;
        Transform twist = ArenaSceneBuilder.Child("Twist", keyRoot, new Vector3(0f, 0f, QuestLevelMeshes.KeyBowTop)).transform;
        foreach (Renderer r in gateKeyTarget.visuals) r.transform.SetParent(twist, true);
        foreach (Renderer r in gateKeyTarget.overlays) r.transform.SetParent(twist, true);
        var keySway = room.gameObject.AddComponent<QuestSway>();
        keySway.things = new[] { twist };
        keySway.degrees = new[] { 7f };
        keySway.seconds = new[] { 5.5f };
        gateKeySlot = ArenaSceneBuilder.Child(QuestNames.GateKeySlot, room, QuestLevelMeshes.GateKeySlotAt).transform;
        gateKeySlot.rotation = hanging;
        gateKeyPlane = ArenaSceneBuilder.Child(QuestNames.GateKeyPlane, room, L.GateKeyPlaneAt).transform;
        Act2AnchorList.Add(gateKeySlot);
        Act2AnchorList.Add(gateKeyPlane);

        // GateShades (full only): the Shades' points by the gate and their targets, switched off (as the cave's).
        QuestEnemyEntry entry = QuestStageRows.Enemies()[0];
        QuestTarget Shade(string id, string start, Vector3 at, int step)
        {
            Transform point = ArenaSceneBuilder.Child(start, room, at).transform;
            point.rotation = Quaternion.Euler(0f, 180f, 0f);
            Act2AnchorList.Add(point);
            QuestTarget t = MovingCore(id, room, QuestStage.GateShades, at, entry.aimRadius);
            t.step = step;
            t.enemy = QuestEnemyKind.Shade;
            t.aimPoint.localPosition = new Vector3(0f, 1.2f, 0f);
            t.rimPower = entry.rimPower;
            t.rimStrength = entry.rimStrength;
            t.gameObject.SetActive(false);
            return t;
        }
        shade1 = Shade(QuestNames.Shade1, QuestNames.ShadeStart1, L.ShadeStart1At, 0);
        shade2 = Shade(QuestNames.Shade2, QuestNames.ShadeStart2, L.ShadeStart2At, 1);
    }

    /// <summary>Every renderer and light of rooms 4-5 on the Ascent layer only (after QuestLevelLighting has added the rooms' lights).</summary>
    private static void AscentLayer(QuestLevel level)
    {
        int renderers = 0, lights = 0;
        for (int i = 4; i <= 5 && i < level.rooms.Length; i++)
        {
            if (level.rooms[i] == null) continue;
            foreach (Renderer r in level.rooms[i].GetComponentsInChildren<Renderer>(true))
            {
                r.renderingLayerMask = AscentMask;
                renderers++;
            }
            foreach (Light l in level.rooms[i].GetComponentsInChildren<Light>(true))
            {
                UniversalAdditionalLightData data = l.GetUniversalAdditionalLightData();
                data.renderingLayers = AscentMask;
                l.renderingLayerMask = (int)AscentMask;
                lights++;
            }
        }
        uint defined = RenderingLayerMask.GetDefinedRenderingLayersCombinedMaskValue();
        string line = "[QuestLevel] Rendering layer " + AscentLayerName + " (mask " + AscentMask + ", defined layers mask " + defined + "): " + renderers +
                      " renderers and " + lights + " lights of rooms 4-5; every other light and surface keeps the default layer (8.3 point 4).";
        if ((defined & AscentMask) == 0) Debug.LogWarning(line + " THE LAYER IS NOT DEFINED: the rooms' lights would light nothing.");
        else Debug.Log(line);
    }

    // ------------------------------------------------------------------ station 7 and path 8

    static partial void Act2Stations(QuestBuildContext q)
    {
        QuestLevel level = q.level;
        if (level.stations.Length != 7 || stairsLanding == null)
        {
            Debug.LogWarning("[QuestLevel] Act II: stations has " + level.stations.Length + " entries, expected 7 before station 7");
            return;
        }
        Transform parent = level.stations[0].parent;
        Transform Station(string name, Vector3 at, float pitch, float yaw)
        {
            Transform t = QuestGreybox.Station(name, parent, at, pitch);
            t.rotation = Quaternion.Euler(pitch, yaw, 0f);
            return t;
        }
        var stations = new List<Transform>(level.stations) { Station(QuestNames.StationGate, L.StationGate, L.StationGatePitch, 0f) };
        level.stations = stations.ToArray();

        // Path 8 (the climb): left round the dais, through the far wall, up both flights; the rooms swap at the landing.
        var waypoints = new List<Transform>();
        for (int i = 0; i < L.Path8Before.Length; i++)
            waypoints.Add(Station("Path8_Climb" + (i + 1), L.Path8Before[i].at, L.Path8Before[i].pitch, L.Path8Before[i].yaw));
        int swapAt = waypoints.Count;
        waypoints.Add(stairsLanding);
        for (int i = 0; i < L.Path8After.Length; i++)
            waypoints.Add(Station("Path8_Climb" + (swapAt + i + 2), L.Path8After[i].at, L.Path8After[i].pitch, L.Path8After[i].yaw));
        var paths = new List<QuestPath>(level.paths)
        {
            new QuestPath { from = 3, to = 7, seconds = L.Path8Seconds, footsteps = QuestFootsteps.Stairs, swapAt = swapAt, waypoints = waypoints.ToArray() },
        };
        level.paths = paths.ToArray();

        // What the player carries takes the rooms' rendering layer while the camera is inside them (QuestAscentLayer).
        var carried = q.levelRoot.gameObject.AddComponent<QuestAscentLayer>();
        carried.cameraRig = q.arena.cameraRig;
        carried.carried = q.arena.wandRig != null ? new[] { q.arena.cameraRig, q.arena.wandRig.transform } : new[] { q.arena.cameraRig };
        carried.ascentMask = AscentMask;
        carried.fromZ = L.StairDoorZ + 0.05f;
        carried.toZ = L.GateEndZ + 0.1f;
        carried.halfWidth = L.GateChamberHalfWidth + 0.2f;
    }

    // ------------------------------------------------------------------ ambient light and fog (actLights[1])

    /// <summary>
    /// Act II: torchlit and dark. dark = before the stair's torches catch (nearly black, a brown-grey fog); lit = the
    /// torches burn (warm, low; the shadows brown-black, never blue: no moon reaches the shaft). The rooms' own light
    /// layer keeps every other light off them, so this and their four torches are all the light they get.
    /// </summary>
    static partial void Act2Ambient(QuestLevel level)
    {
        var acts = new QuestActLight[Mathf.Max(3, level.actLights.Length)];
        for (int i = 0; i < level.actLights.Length; i++) acts[i] = level.actLights[i];
        acts[0] = new QuestActLight { dark = level.ambientDark, lit = level.ambientLit, restored = level.ambientRestored };
        QuestAmbient lit = QuestGreybox.Ambient(0x241C16, 0x19120D, 0x0C0907, 0x17110C, 0.034f);
        acts[1] = new QuestActLight { dark = QuestGreybox.Ambient(0x0C0B0B, 0x090807, 0x050404, 0x0A0908, 0.042f), lit = lit, restored = lit };
        level.actLights = acts;
    }

    // ------------------------------------------------------------------ the level's lists

    static partial void Act2Lists(QuestLevel level)
    {
        var targets = new List<QuestTarget>(level.targets) { gateKeyTarget, shade1, shade2 };
        level.targets = targets.ToArray();
        var anchors = new List<Transform>(level.anchors);
        anchors.AddRange(Act2AnchorList);
        level.anchors = anchors.ToArray();
        var parts = new List<QuestLengthPart>(level.lengthParts)
        {
            new QuestLengthPart { part = visionCard, stage = QuestStage.GateKey, withStage = true },
        };
        level.lengthParts = parts.ToArray();
        var carries = new List<QuestCarry>(level.carries)
        {
            new QuestCarry
            {
                target = gateKeyTarget, slot = gateKeySlot, plane = gateKeyPlane, planeMin = L.GateKeyPlaneMin, planeMax = L.GateKeyPlaneMax,
                hover = QuestStageRows.KeyHover, snapHeight = QuestStageRows.KeySnapHeight, widenFrom = QuestStageRows.KeyWidenFrom,
                widenTo = QuestStageRows.KeyWidenTo, pullFrom = QuestStageRows.KeyPullFrom, pullTo = QuestStageRows.KeyPullTo,
                autoPlaceSeconds = QuestStageRows.KeyAutoPlace, size = new Vector3(0.24f, 0.05f, 0.72f) * QuestLevelMeshes.KeyScale,
            },
        };
        level.carries = carries.ToArray();
        AscentLayer(level);
    }

    // ------------------------------------------------------------------ the tour's views (8.3)

    static partial void Act2Shots(List<QuestTourShot> shots, QuestLevelTour tour)
    {
        QuestLevel level = tour.level;
        QuestTourShot Shot(string name, Vector3 at, float pitch, float yaw, int first, int last, int act, QuestLength length = QuestLength.Medium)
        {
            return new QuestTourShot
            {
                name = name, position = at, pitch = pitch, yaw = yaw, length = length, plankPlaced = true, barrierGone = true,
                firstRoom = first, lastRoom = last, act = act,
            };
        }
        // The swap's render check (8.3 point 5): rooms 1-3 off and 6-7 on (room 0 is off already from Station6_Corridor),
        // and in the second picture the moon set for the yard and the outdoor far clip, as at RoomsSwapped(2).
        GameObject[] swap = { RoomOrNull(level, 1), RoomOrNull(level, 2), RoomOrNull(level, 3), RoomOrNull(level, 6), RoomOrNull(level, 7) };
        QuestTourShot Climb(string name, Vector3 at, float pitch, float yaw = 0f)
        {
            QuestTourShot s = Shot(name, at, pitch, yaw, 1, 5, 2);
            s.restored = true;
            s.stairDoorOpen = 1f;
            s.renderCheck = swap;
            s.swapCheck = true;
            return s;
        }

        // The far wall in short: the leaves shut are the wall (no seam), dim and restored.
        Vector3 wallView = new Vector3(0f, L.Eye, 50.4f);
        QuestTourShot wallShort = Shot("sanctum-wall-short", wallView, -4f, 0f, -1, 3, 1, QuestLength.Short);
        QuestTourShot wallRestored = Shot("sanctum-wall-restored-short", wallView, -4f, 0f, -1, 3, 1, QuestLength.Short);
        wallRestored.restored = true;
        // The ending: the round panel above the crystal (FX's vision forms in it), the wall opening.
        QuestTourShot vision = Shot("sanctum-vision", L.StationPosition[3], L.StationPitch[3], 0f, 1, 5, 1);
        vision.restored = true;
        QuestTourShot open = Shot("sanctum-stair-open", new Vector3(-3.6f, L.Eye, 47.6f), -3f, 22f, 1, 5, 2);
        open.restored = true;
        open.stairDoorOpen = 1f;
        QuestTourShot openFront = Shot("sanctum-stair-open-front", wallView, -4f, 0f, 1, 5, 2);
        openFront.restored = true;
        openFront.stairDoorOpen = 1f;
        // The climb, with the render checks: two poses on each flight and the landing.
        QuestTourShot flight1a = Climb("stairs-flight1-a", L.Path8Before[7].at, L.Path8Before[7].pitch);
        QuestTourShot flight1b = Climb("stairs-flight1-b", L.Path8Before[9].at, L.Path8Before[9].pitch);
        QuestTourShot landing = Climb("stairs-landing", L.StairsLanding, L.StairsLandingPitch);
        QuestTourShot flight2a = Climb("stairs-flight2-a", L.Path8After[1].at, L.Path8After[1].pitch);
        QuestTourShot flight2b = Climb("stairs-flight2-b", L.Path8After[3].at, L.Path8After[3].pitch);
        QuestTourShot back = Shot("stairs-look-back", L.StairsLanding + new Vector3(0f, 0f, 0.6f), 24f, 180f, 1, 5, 2);
        back.restored = true;
        back.stairDoorOpen = 1f;
        // The gate chamber after the swap (rooms 4-7, the yard's moon, Act II's air).
        QuestTourShot gate = Shot("gate", L.StationGate, L.StationGatePitch, 0f, 4, 7, 2);
        gate.yardMoon = true;
        QuestTourShot key = Shot("gate-key", new Vector3(-0.9f, 8.3f, 70.8f), -16f, -16f, 4, 7, 2);
        key.yardMoon = true;
        QuestTourShot lockView = Shot("gate-lock", new Vector3(0.25f, 7.65f, 74.0f), 14f, 8f, 4, 7, 2);
        lockView.yardMoon = true;
        lockView.keyInLock = true;
        QuestTourShot gateOpen = Shot("gate-open", L.StationGate, L.StationGatePitch, 0f, 4, 7, 2);
        gateOpen.yardMoon = true;
        gateOpen.keyInLock = true;
        gateOpen.gateOpen = 1f;
        shots.AddRange(new[] { wallShort, wallRestored, vision, open, openFront, flight1a, flight1b, landing, flight2a, flight2b, back, gate, key, lockView, gateOpen });
    }

    // ------------------------------------------------------------------ checks (8.3, 4.1, 4.2, 8.5)

    static partial void Act2Checks(QuestBuildContext q)
    {
        QuestLevel level = q.level;
        if (level.stations.Length < 8 || gateKeyTarget == null) return;
        CultureInfo c = CultureInfo.InvariantCulture;
        float fov = q.arena.mainCamera.fieldOfView;
        Vector2 Viewport(Transform s, Vector3 p)
        {
            Vector3 v = Quaternion.Inverse(s.rotation) * (p - s.position);
            float t = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            return new Vector2(0.5f + 0.5f * v.x / (v.z * t * 16f / 9f), 0.5f + 0.5f * v.y / (v.z * t));
        }

        // ---- the view rule (8.3): the key and the lock from Station7_Gate; the round panel from Station3_Sanctum.
        var lines = new List<string>();
        bool broken = false;
        void Rule(string what, int station, Vector3 p)
        {
            Vector2 v = Viewport(level.stations[station], p);
            bool ok = v.y > 1f / 3f && v.y < 0.62f && v.x > 0.05f && v.x < 0.95f;
            broken |= !ok;
            lines.Add(string.Format(c, "{0} from {1}: viewport ({2:0.000}, {3:0.000}){4}", what, QuestNames.StationNames[station], v.x, v.y, ok ? "" : " (OUTSIDE 0.333-0.620)"));
        }
        Rule("GateKey's aim point", 7, gateKeyTarget.AimPoint);
        Rule("the lock (GateKeySlot)", 7, gateKeySlot.position);
        Transform sanctum = level.stations[3];
        Vector3 vc = L.VisionCentre;
        float rOut = L.VisionRadius + L.VisionRing;
        lines.Add(string.Format(c, "the round panel from {0}: centre y {1:0.000}, field {2:0.000} .. {3:0.000}, ring top {4:0.000} (the HUD's card steps aside during the vision)",
                                QuestNames.StationNames[3], Viewport(sanctum, vc).y, Viewport(sanctum, vc + Vector3.down * L.VisionRadius).y,
                                Viewport(sanctum, vc + Vector3.up * L.VisionRadius).y, Viewport(sanctum, vc + Vector3.up * rOut).y));
        string report = "[QuestLevel] View rule, Act II (8.3): " + string.Join("; ", lines) + ".";
        if (broken) Debug.LogWarning(report + " THE VIEW RULE IS BROKEN.");
        else Debug.Log(report);

        // ---- the climb (4.1): the eye over the step under it, the room round the eye, the turns.
        int climb = level.PathIndex(3, 7);
        if (climb >= 0) ClimbCheck(level, level.paths[climb]);

        // ---- the light groups (8.3, 8.5: at most 28 point lights per group) and rooms 4-5.
        int Lights(int from, int to)
        {
            int n = 0;
            for (int i = from; i <= to && i < level.rooms.Length; i++)
                if (level.rooms[i] != null)
                    foreach (Light l in level.rooms[i].GetComponentsInChildren<Light>(true))
                        if (l.type == LightType.Point && l.enabled) n++;
            return n;
        }
        int actOne = Lights(0, 3), ascent = Lights(1, 5), yard = Lights(4, 7);
        string groups = string.Format(c, "[QuestLevel] Point lights by group (8.3, 8.5; cap 28 each): Act I (rooms 0-3) {0}; the ascent (rooms 1-5: room 0 is off from Station6_Corridor) {1}; " +
                                         "the yard and the cave (rooms 4-7, on together until Station8_Yard) {2}; rooms 4-5 {3} + {4} (at most 2 + 2).",
                                      actOne, ascent, yard, Lights(4, 4), Lights(5, 5));
        if (actOne > 28 || ascent > 28 || yard > 28 || Lights(4, 4) > 2 || Lights(5, 5) > 2) Debug.LogWarning(groups + " OVER THE BUDGET.");
        else Debug.Log(groups);
        int renderers = 0;
        long triangles = 0;
        for (int i = 4; i <= 5 && i < level.rooms.Length; i++)
            foreach (MeshRenderer mr in level.rooms[i].GetComponentsInChildren<MeshRenderer>(true))
            {
                renderers++;
                MeshFilter f = mr.GetComponent<MeshFilter>();
                Mesh m = f != null ? f.sharedMesh : null;
                for (int k = 0; m != null && k < m.subMeshCount; k++) triangles += m.GetIndexCount(k) / 3;
            }
        Debug.Log(string.Format(c, "[QuestLevel] Rooms 4-5 (8.5, counted with rooms 6-7 against 130 renderers and 140000 triangles): {0} renderers, {1} triangles.", renderers, triangles));
    }

    /// <summary>
    /// LogBudget's light groups (8.3, 8.5): the cap of 28 point lights holds for each group of rooms that can be on at
    /// once: Act I (rooms 0-3), the ascent (rooms 1-5: room 0 is off from Station6_Corridor), the yard and the cave
    /// (rooms 4-7, on together until Station8_Yard). True if a group is over the cap. With Act I's four rooms only,
    /// the whole level is the one group.
    /// </summary>
    private static bool LightGroups(QuestLevel level, int total, out string text)
    {
        if (level.rooms.Length <= 4)
        {
            text = total + " in the level";
            return total > MaxLightsInLevel;
        }
        int Lights(int from, int to)
        {
            int n = 0;
            for (int i = from; i <= to && i < level.rooms.Length; i++)
                if (level.rooms[i] != null)
                    foreach (Light l in level.rooms[i].GetComponentsInChildren<Light>(true))
                        if (l.type == LightType.Point && l.enabled) n++;
            return n;
        }
        int actOne = Lights(0, 3), ascent = Lights(1, 5), yard = Lights(4, 7);
        text = "by group: Act I (rooms 0-3) " + actOne + ", the ascent (rooms 1-5) " + ascent + ", the yard and the cave (rooms 4-7) " + yard + "; " + total + " in the level";
        return actOne > MaxLightsInLevel || ascent > MaxLightsInLevel || yard > MaxLightsInLevel;
    }

    /// <summary>
    /// Path 8 on the mover's own curve (QuestCameraMover.Evaluate, sampled finely): on the flights the eye 1.5-1.75 m
    /// above the step under it; in the shaft 0.4 m clear of its walls and its vault, and of the door's lintel; round
    /// the dais 0.4 m clear of the dais and the candles; yaw and pitch between neighbouring poses at most 10 degrees,
    /// and at most 15 degrees a second at the mover's own pace. Logged, a warning if anything is off.
    /// </summary>
    private static void ClimbCheck(QuestLevel level, QuestPath p)
    {
        if (!MoverAvailable())
        {
            Debug.Log("[QuestLevel] Path 8, the climb: not checked (QuestCameraMover, GAMEPLAY's, is not in this compile)");
            return;
        }
        CultureInfo c = CultureInfo.InvariantCulture;
        var points = new List<Vector3> { level.stations[p.from].position };
        var turns = new List<Quaternion> { level.stations[p.from].rotation };
        foreach (Transform w in p.waypoints)
        {
            points.Add(w.position);
            turns.Add(w.rotation);
        }
        points.Add(level.stations[p.to].position);
        turns.Add(level.stations[p.to].rotation);
        float length = 0f;
        for (int i = 1; i < points.Count; i++) length += Vector3.Distance(points[i - 1], points[i]);

        float lowEye = 9f, highEye = 0f, side = 0f, head = 9f, lintel = 9f, dais = 9f, candle = 9f, rate = 0f;
        Vector3 rateAt = Vector3.zero;
        List<QuestLevelMeshes.CandleSpec> candles = QuestLevelMeshes.SanctumCandleList();
        const int samples = 1500;
        Quaternion lastTurn = turns[0];
        for (int i = 0; i <= samples; i++)
        {
            MoverEvaluate(points, turns, i / (float)samples, out Vector3 at, out Quaternion turn);
            if (at.z >= L.Flight1Z && at.z <= L.StairTopZ)
            {
                float above = at.y - L.StairStepY(at.z);
                lowEye = Mathf.Min(lowEye, above);
                highEye = Mathf.Max(highEye, above);
            }
            if (at.z >= L.StairDoorZ && at.z <= L.StairTopZ)
            {
                side = Mathf.Max(side, Mathf.Abs(at.x));
                float crown = L.StairSpringY(at.z) + L.StairHalfWidth;
                head = Mathf.Min(head, crown - at.y);
            }
            if (Mathf.Abs(at.z - L.StairDoorZ) < 0.3f) lintel = Mathf.Min(lintel, L.StairDoorHeight - at.y);
            if (at.z < L.StairDoorZ)
            {
                float fromCentre = new Vector2(at.x - L.SanctumCentre.x, at.z - L.SanctumCentre.z).magnitude;
                dais = Mathf.Min(dais, fromCentre - L.DaisRadius[0]);
                foreach (QuestLevelMeshes.CandleSpec s in candles)
                    candle = Mathf.Min(candle, new Vector2(at.x - s.foot.x, at.z - s.foot.z).magnitude);
            }
        }
        // The turn per second as the mover walks it (its pace: QuestCameraMover.Progress, a gentle start and stop round a
        // steady middle), over tenths of a second (Quaternion.Angle rounds tiny angles to 0).
        const float dt = 0.1f;
        for (float t = dt; t <= p.seconds + 1e-3f; t += dt)
        {
            MoverEvaluate(points, turns, MoverProgress(t, p.seconds, 8f, 2f), out Vector3 at, out Quaternion turn);
            float here = Quaternion.Angle(lastTurn, turn) / dt;
            if (here > rate) { rate = here; rateAt = at; }
            lastTurn = turn;
        }
        float worstStep = 0f;
        for (int i = 1; i < turns.Count; i++)
        {
            Vector3 e0 = turns[i - 1].eulerAngles, e1 = turns[i].eulerAngles;
            worstStep = Mathf.Max(worstStep, Mathf.Max(Mathf.Abs(Mathf.DeltaAngle(e0.x, e1.x)), Mathf.Abs(Mathf.DeltaAngle(e0.y, e1.y))));
        }
        float clearSide = L.StairHalfWidth - side;
        bool ok = lowEye >= 1.5f && highEye <= 1.75f && clearSide >= 0.4f && head >= 0.4f && lintel >= 0.4f && dais >= 0.4f && candle >= 0.4f &&
                  worstStep <= 10.01f && rate <= 15f;
        string line = string.Format(c, "[QuestLevel] Path 8, the climb (4.1, 8.3): {0:0.0} m in {1} s, swap at waypoint {2} ({3}); the eye {4:0.000} .. {5:0.000} m above the step " +
                                       "under it (1.5 .. 1.75); clear of the shaft's walls {6:0.00} m, of its vault {7:0.00} m, of the door's lintel {8:0.00} m, of the dais " +
                                       "{9:0.00} m, of the nearest candle {10:0.00} m (0.4); largest turn {11:0.0} deg between poses (10), {12:0.0} deg/s at the mover's pace (15) at ({13:0.0}, {14:0.00}, {15:0.0})",
                                    length, p.seconds, p.swapAt, p.waypoints[p.swapAt].name, lowEye, highEye, clearSide, head, lintel, dais, candle, worstStep, rate,
                                    rateAt.x, rateAt.y, rateAt.z);
        if (ok) Debug.Log(line + ".");
        else Debug.LogWarning(line + ". THE CLIMB BREAKS A RULE.");
    }
}
