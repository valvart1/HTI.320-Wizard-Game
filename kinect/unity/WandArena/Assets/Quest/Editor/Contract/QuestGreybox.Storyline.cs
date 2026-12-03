using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;

/// <summary>
/// The grey boxes of the dragon storyline (QUEST-SPEC-ACTS-2-3.md 8.3), at the spec's starting values: whatever
/// the level part does not provide yet. Nothing here shows in the short length: rooms 4-7 are built switched off
/// (the director shows Act I's rooms only), the new stages' targets and Act I's length parts are switched off, the
/// anchors are empty transforms, and the dragons' wrappers are off until QuestDragon (Build 1) activates one.
/// </summary>
public static partial class QuestGreybox
{
    // ---- the spec's numbers (8.3), the grey boxes' layout: LEVEL's QuestLevelLayout takes over from these
    public static readonly Vector3 StationHallDoor = new Vector3(0f, Eye, 7.2f);
    public static readonly Vector3 StationCorridor = new Vector3(0f, Eye, 27.0f);
    public static readonly Vector3 StationGate = new Vector3(0f, 7.62f, 66.6f);
    public static readonly Vector3 StationYard = new Vector3(0f, 7.62f, 80.0f);
    public static readonly Vector3 StationGatehouse = new Vector3(3.5f, 7.62f, 93.0f);
    public static readonly Vector3 StationCave = new Vector3(-7f, 12.12f, 113.5f);
    public static readonly Vector3 StationDawn = new Vector3(-7f, 12.12f, 116.5f);
    public static readonly Vector3 SmallDragonLandAt = new Vector3(0f, 1.0f, 35.5f);
    public static readonly Vector3 DragonLandAt = new Vector3(0f, 6.0f, 92.5f);
    public static readonly Vector3 DragonPullUpAt = new Vector3(0f, 10.5f, 92.5f);
    public static readonly Vector3 DragonCrashAt = new Vector3(9f, 6.0f, 102.1f);
    public const float YardFloor = 6.0f, CaveFloor = 10.5f;

    /// <summary>
    /// Fills what the level part left out for the stages of the dragon storyline, so the scene meets the contract
    /// (QuestLevel.Problems against the stage table). Called by QuestSceneBuilder after LevelScene, and after the
    /// grey-box level. Each part is added only if the level lacks it, so LEVEL can take them over one by one.
    /// </summary>
    public static void Fill(QuestBuildContext q)
    {
        QuestLevel l = q.level;
        Transform level = q.levelRoot;
        var targets = new List<QuestTarget>(l.targets);
        foreach (QuestTarget t in new[] { l.lantern, l.plank, l.barrier, l.crystal })
            if (t != null && !targets.Contains(t)) targets.Add(t);
        var anchors = new List<Transform>(l.anchors);
        var dragonAnchors = new List<Transform>(l.dragonAnchors);
        var parts = new List<QuestLengthPart>(l.lengthParts);
        // The grey boxes' own materials (Settings/Greybox): no arena material is touched by the scene build.
        Material stone = GreyMaterial("M_QGreyStone", 0x6E6A66), iron = GreyMaterial("M_QGreyIron", 0x2E2B28), wood = GreyMaterial("M_QGreyWood", 0x5A4636);
        bool Has(string name) => l.Anchor(name) != null || anchors.Exists(a => a != null && a.name == name) || dragonAnchors.Exists(a => a != null && a.name == name);
        bool HasTarget(string id) => targets.Exists(t => t != null && t.id == id);
        Transform Anchor(List<Transform> list, string name, Transform parent, Vector3 position, float yaw = 0f)
        {
            Transform t = ArenaSceneBuilder.Child(name, parent, position).transform;
            t.rotation = Quaternion.Euler(0f, yaw, 0f);
            list.Add(t);
            return t;
        }

        // ---- the rooms: 4 the stair shaft, 5 the gate chamber, 6 the yard, 7 the cave (built switched off)
        var rooms = new List<GameObject>(l.rooms);
        while (rooms.Count < QuestNames.Rooms.Length)
        {
            GameObject room = ArenaSceneBuilder.Child(QuestNames.Rooms[rooms.Count], level);
            rooms.Add(room);
        }
        l.rooms = rooms.ToArray();
        Transform hall = l.rooms[0].transform, corridor = l.rooms[2].transform, sanctum = l.rooms[3].transform;
        Transform stairs = l.rooms[4].transform, gate = l.rooms[5].transform, yard = l.rooms[6].transform, cave = l.rooms[7].transform;
        bool newStairs = stairs.childCount == 0, newGate = gate.childCount == 0, newYard = yard.childCount == 0, newCave = cave.childCount == 0;
        if (newStairs) Stairs(stairs, stone);
        if (newGate) GateChamber(gate, stone, iron);
        if (newYard) Yard(yard, stone, iron);
        if (newCave) Cave(cave, stone);
        for (int i = 4; i < l.rooms.Length; i++) l.rooms[i].SetActive(false);

        // ---- Act I's parts by length: the hall's door with its numerals (CodeDoor), the corridor's breach and
        //      its patch (CorridorDragon), the vision card in the sanctum's far wall (GateKey: the ascent)
        if (!HasTarget(QuestNames.HallDoor)) targets.Add(HallDoor(hall, anchors, wood));
        if (FindDeep(level, QuestNames.DragonShaft) == null)
        {
            // Empty stand-ins: the real vault is whole today, and LEVEL cuts the breach (and builds the patch).
            ArenaSceneBuilder.Child(QuestNames.DragonShaft, corridor, new Vector3(0f, 2.4f, 35.45f));
            if (FindDeep(level, QuestNames.VaultPatch) == null) ArenaSceneBuilder.Child(QuestNames.VaultPatch, corridor, new Vector3(0f, 2.4f, 35.45f));
        }
        if (!Has(QuestNames.VisionCard)) Anchor(anchors, QuestNames.VisionCard, sanctum, new Vector3(0f, 4.4f, 53.9f), 180f);
        if (!Has(QuestNames.StairDoorLeaves))
        {
            // The far wall's two leaves (2.4 x 3.2 m): empty pivots here, so the sanctum's wall looks as today in
            // every length; LEVEL builds the leaves' stone under them.
            Transform door = ArenaSceneBuilder.Child(QuestNames.StairDoor, sanctum, new Vector3(0f, 0f, 54f)).transform;
            Transform leaves = Anchor(anchors, QuestNames.StairDoorLeaves, door, Vector3.zero);
            ArenaSceneBuilder.Child(QuestNames.LeafL, leaves, new Vector3(-1.2f, 0f, 0f));
            ArenaSceneBuilder.Child(QuestNames.LeafR, leaves, new Vector3(1.2f, 0f, 0f));
        }
        // The length parts' entries, by name (also for objects the level part built but did not list).
        foreach (var (name, stage, withStage) in QuestLevel.RequiredLengthParts)
        {
            if (parts.Exists(p => p.part != null && p.part.name == name)) continue;
            QuestTarget asTarget = targets.Find(t => t != null && t.id == name);
            Transform found = asTarget != null ? asTarget.transform : anchors.Find(a => a != null && a.name == name) ?? FindDeep(level, name);
            if (found != null) parts.Add(new QuestLengthPart { part = found.gameObject, stage = stage, withStage = withStage });
        }

        // ---- CorridorDragon: the fireball (noAim; QuestDragon moves its root), the young dragon's points, the ward
        if (!HasTarget(QuestNames.Fireball))
        {
            QuestTarget fireball = MovingTarget(QuestNames.Fireball, corridor, QuestStage.CorridorDragon, 0, new Vector3(0f, 1.55f, 34.1f),
                                                Vector3.zero, Vector3.one * 0.35f, Vector3.zero, ArenaSceneBuilder.Mat("M_FxCardFlat"), 0.6f);
            fireball.noAim = true;
            fireball.gameObject.SetActive(false);
            targets.Add(fireball);
        }
        if (!Has(QuestNames.SmallDragonLand))
        {
            Anchor(dragonAnchors, QuestNames.SmallDragonDrop, corridor, SmallDragonLandAt + Vector3.up * 8f, 180f);
            Anchor(dragonAnchors, QuestNames.SmallDragonLand, corridor, SmallDragonLandAt, 180f);
            Anchor(dragonAnchors, QuestNames.SmallDragonFlee, corridor, SmallDragonLandAt + Vector3.up * 11f, 180f);
        }
        if (!Has(QuestNames.StairsLanding)) Anchor(anchors, QuestNames.StairsLanding, stairs, new Vector3(0f, 4.62f, 60.2f));

        // ---- GateShades and GateKey (Act II, the gate chamber)
        if (!HasTarget(QuestNames.Shade1))
        {
            Transform s1 = Anchor(anchors, QuestNames.ShadeStart1, gate, new Vector3(-1.0f, YardFloor, 75.1f), 180f);
            Transform s2 = Anchor(anchors, QuestNames.ShadeStart2, gate, new Vector3(1.0f, YardFloor, 75.1f), 180f);
            targets.Add(Shade(QuestNames.Shade1, gate, QuestStage.GateShades, 0, s1.position));
            targets.Add(Shade(QuestNames.Shade2, gate, QuestStage.GateShades, 1, s2.position));
        }
        QuestTarget key = targets.Find(t => t != null && t.id == QuestNames.GateKey);
        if (key == null)
        {
            key = MovingTarget(QuestNames.GateKey, gate, QuestStage.GateKey, 0, new Vector3(-1.8f, 9.2f, 73.6f), Vector3.zero,
                               new Vector3(0.12f, 0.6f, 0.05f), Vector3.zero, iron, 0.8f);
            targets.Add(key);
            Anchor(anchors, QuestNames.GateKeySlot, gate, new Vector3(0.5f, 7.3f, 75.9f));
            Anchor(anchors, QuestNames.GateKeyPlane, gate, new Vector3(0f, YardFloor, 74.5f));
            Anchor(anchors, QuestNames.GateKeyChain, gate, new Vector3(-1.8f, 11.5f, 73.6f));
        }
        if (!Has(QuestNames.GateLeaves))
        {
            // The gate (3.6 x 4.6 m): two iron leaves, each pivoted at its hinge on the outer jamb.
            Transform leaves = Anchor(anchors, QuestNames.GateLeaves, gate, new Vector3(0f, YardFloor, 76f));
            Leaf(QuestNames.LeafL, leaves, -1.8f, new Vector3(1.8f, 4.6f, 0.15f), iron);
            Leaf(QuestNames.LeafR, leaves, 1.8f, new Vector3(1.8f, 4.6f, 0.15f), iron);
        }

        // ---- Act III: the dragon's targets follow its sockets (QuestDragon moves their roots), the portcullis, the cave
        if (!Has(QuestNames.DragonLand))
        {
            Anchor(dragonAnchors, QuestNames.DragonSky, yard, new Vector3(0f, 30f, 100f), 180f);
            Anchor(dragonAnchors, QuestNames.DragonLand, yard, DragonLandAt, 180f);
            var orbitCentre = new Vector3(0f, 19f, 98f);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 2f / 8f;
                Anchor(dragonAnchors, QuestNames.DragonOrbit + (i + 1), yard, orbitCentre + new Vector3(Mathf.Sin(a) * 9f, 0f, Mathf.Cos(a) * 9f), i * 45f + 90f);
            }
            Anchor(dragonAnchors, QuestNames.DragonDiveStart, yard, new Vector3(0f, 20f, 107f), 180f);
            Anchor(dragonAnchors, QuestNames.DragonPullUp, yard, DragonPullUpAt, 180f);
            Anchor(dragonAnchors, QuestNames.DragonCrash, yard, DragonCrashAt, 0f);
        }
        if (!HasTarget(QuestNames.DragonBreath))
        {
            // At the grey-box dragon's sockets in its landing pose (it faces the player): the mouth, the chest, the head.
            QuestTarget breath = MovingTarget(QuestNames.DragonBreath, yard, QuestStage.DragonFire, 0, DragonLandAt + new Vector3(0f, 1.75f, -4.6f),
                                              Vector3.zero, Vector3.one * 0.3f, Vector3.zero, ArenaSceneBuilder.Mat("M_FxCardFlat"), 1f);
            breath.noAim = true;
            targets.Add(breath);
            targets.Add(MovingTarget(QuestNames.DragonChest, yard, QuestStage.DragonArmour, 0, DragonLandAt + new Vector3(0f, 0.9f, -1.9f),
                                     Vector3.zero, Vector3.one * 0.3f, Vector3.zero, ArenaSceneBuilder.Mat("M_FxCardFlat"), 1.6f));
            targets.Add(MovingTarget(QuestNames.DragonHead, yard, QuestStage.DragonDive, 0, DragonPullUpAt + new Vector3(0f, 2.25f, -4.0f),
                                     Vector3.zero, Vector3.one * 0.3f, Vector3.zero, ArenaSceneBuilder.Mat("M_FxCardFlat"), 4.0f));
        }
        // ---- phase 3, the long fight: the armour's fire slashes (a noAim target of their own) and the rage's attacks
        // (a noAim target for the breath and the slash, the head for its dives). QuestDragon moves their roots with the
        // sockets and, step by step, sets which of a stage's targets level.TargetFor gives (QuestDragon.Fight.cs).
        bool HasTargetFor(QuestStage stage, int step) => targets.Exists(t => t != null && t.stage == stage && t.step == step);
        if (!HasTargetFor(QuestStage.DragonArmour, 1))
        {
            QuestTarget claw = MovingTarget(QuestNames.DragonBreath, yard, QuestStage.DragonArmour, 1, DragonLandAt + new Vector3(0f, 1.75f, -4.6f),
                                            Vector3.zero, Vector3.one * 0.3f, Vector3.zero, ArenaSceneBuilder.Mat("M_FxCardFlat"), 1f);
            claw.noAim = true;
            targets.Add(claw);
        }
        if (!HasTargetFor(QuestStage.DragonRage, 0))
        {
            QuestTarget fire = MovingTarget(QuestNames.DragonBreath, yard, QuestStage.DragonRage, 0, DragonLandAt + new Vector3(0f, 1.75f, -4.6f),
                                            Vector3.zero, Vector3.one * 0.3f, Vector3.zero, ArenaSceneBuilder.Mat("M_FxCardFlat"), 1f);
            fire.noAim = true;
            targets.Add(fire);
            targets.Add(MovingTarget(QuestNames.DragonHead, yard, QuestStage.DragonRage, 1, DragonPullUpAt + new Vector3(0f, 2.25f, -4.0f),
                                     Vector3.zero, Vector3.one * 0.3f, Vector3.zero, ArenaSceneBuilder.Mat("M_FxCardFlat"), 4.0f));
        }
        if (!HasTarget(QuestNames.Portcullis))
        {
            // Raised and jammed in the gatehouse arch (its bottom rail at y 11.5), flat 5 x 6 m, facing the player (-z).
            // Its root is the rectangle's centre (QuestTarget.flatSize), so the aim's plane is centred on it.
            QuestStageEntry row = q.spells != null ? q.spells.Stage(QuestStage.DragonPortcullis) : null;
            float rest = row != null && row.portcullisRestHeight > 0f ? row.portcullisRestHeight : 2.2f;
            QuestTarget portcullis = MovingTarget(QuestNames.Portcullis, yard, QuestStage.DragonPortcullis, 0, new Vector3(9f, 11.5f + 3f, 104f),
                                                  Vector3.zero, new Vector3(5f, 6f, 0.2f), Vector3.zero, iron, 2.6f);
            portcullis.flatSize = new Vector2(5f, 6f);
            targets.Add(portcullis);
            Anchor(anchors, QuestNames.PortcullisDown, yard, new Vector3(9f, YardFloor + rest + 3f, 104f));
        }
        if (!HasTarget(QuestNames.Shade3))
        {
            // About 8.7 m ahead of Station10_Cave, either side of the final crystal (as the gate's 8.5 m).
            Transform s3 = Anchor(anchors, QuestNames.ShadeStart3, cave, new Vector3(-10.5f, CaveFloor, 121.5f), 180f);
            Transform s4 = Anchor(anchors, QuestNames.ShadeStart4, cave, new Vector3(-3.5f, CaveFloor, 121.5f), 180f);
            targets.Add(Shade(QuestNames.Shade3, cave, QuestStage.CaveShades, 0, s3.position));
            targets.Add(Shade(QuestNames.Shade4, cave, QuestStage.CaveShades, 1, s4.position));
        }
        if (!HasTarget(QuestNames.FinalCrystal))
        {
            QuestTarget crystal = MovingTarget(QuestNames.FinalCrystal, cave, QuestStage.FinalCrystal, 0, new Vector3(-7f, CaveFloor, 121f),
                                               new Vector3(0f, 1.6f, 0f), new Vector3(1.4f, 3.2f, 1.4f), new Vector3(0f, 1.6f, 0f), ArenaSceneBuilder.Mat("M_Quartz"), 2.0f);
            crystal.rimPower = 3.5f;
            crystal.rimStrength = 0.2f;
            targets.Add(crystal);
            Anchor(anchors, QuestNames.FinalCrystalCore, crystal.transform, new Vector3(0f, 1.6f, 0f));
            MeshRenderer sky = ArenaSceneBuilder.Card(QuestNames.DawnSky, cave, new Vector3(-7f, CaveFloor + 10f, 121f), Quaternion.Euler(90f, 0f, 0f),
                                                      new Vector2(4f, 4f), ArenaSceneBuilder.Mat("M_FxCardFlat"), ArenaLayers.FX);
            sky.enabled = false;
            anchors.Add(sky.transform);
            Light dawn = ArenaSceneBuilder.PointLight(QuestNames.DawnLight, cave, new Vector3(-7f, CaveFloor + 8f, 121f), 0xFFD9A0, 0f, 18f, 0f);
            anchors.Add(dawn.transform);
            l.finalLights = new[] { dawn };
            MeshRenderer glow = ArenaSceneBuilder.Card("FinalRunes", cave, new Vector3(-7f, CaveFloor + 0.02f, 121f), Quaternion.identity,
                                                       new Vector2(6f, 6f), ArenaSceneBuilder.Mat("M_FxMoonwellRunes"), ArenaLayers.FloorDecal, true);
            l.finalGlows = new Renderer[] { glow };
        }

        // ---- stations 5-11 and paths 4-12 (Act I's 0-4 and 0-3 are the level's)
        Transform stationRoot = level.Find(QuestNames.Stations);
        if (stationRoot == null) stationRoot = ArenaSceneBuilder.Child(QuestNames.Stations, level).transform;
        var stations = new List<Transform>(l.stations);
        void AddStation(int index, Vector3 position, float pitch, float yaw = 0f)
        {
            if (stations.Count != index) return;
            Transform t = Station(QuestNames.StationNames[index], stationRoot, position, pitch);
            t.rotation = Quaternion.Euler(pitch, yaw, 0f);
            stations.Add(t);
        }
        AddStation(5, StationHallDoor, 0f);
        AddStation(6, StationCorridor, -3f);
        AddStation(7, StationGate, -6f);
        AddStation(8, StationYard, -8f);
        AddStation(9, StationGatehouse, -4f, 25f);
        AddStation(10, StationCave, 2f);
        AddStation(11, StationDawn, -6f);
        l.stations = stations.ToArray();

        var paths = new List<QuestPath>(l.paths);
        void AddPath(int from, int to, float seconds, QuestFootsteps footsteps = QuestFootsteps.Stone, int swapAt = -1, params Transform[] waypoints)
        {
            if (l.PathIndex(from, to) >= 0 || paths.Exists(p => p != null && p.from == from && p.to == to)) return;
            paths.Add(new QuestPath { from = from, to = to, seconds = seconds, footsteps = footsteps, swapAt = swapAt, waypoints = waypoints });
        }
        Transform W(string name, Vector3 position, float pitch, float yaw = 0f)
        {
            Transform t = Station(name, stationRoot, position, pitch);
            t.rotation = Quaternion.Euler(pitch, yaw, 0f);
            return t;
        }
        AddPath(0, 5, 3.0f);
        AddPath(5, 1, 3.5f);
        AddPath(2, 6, 2.5f);
        AddPath(6, 3, 5.5f);
        if (l.PathIndex(3, 7) < 0)
        {
            // Left round the dais, through the opened far wall, up both flights; the rooms swap on the landing.
            Transform landing = l.Anchor(QuestNames.StairsLanding) ?? anchors.Find(a => a != null && a.name == QuestNames.StairsLanding);
            AddPath(3, 7, 15.0f, QuestFootsteps.Stairs, 4,
                    W("Path8_RoundTheDais", new Vector3(-3.2f, Eye, 44.5f), 0f, -10f),
                    W("Path8_FarWall", new Vector3(-0.8f, Eye, 51.5f), 0f, 10f),
                    W("Path8_Doorway", new Vector3(0f, Eye, 54.2f), -10f),
                    W("Path8_Flight1", new Vector3(0f, 1.5f + Eye, 56.8f), -20f),
                    landing,
                    W("Path8_Flight2", new Vector3(0f, 4.5f + Eye, 63.6f), -20f),
                    W("Path8_Top", new Vector3(0f, 6.0f + Eye, 65.9f), -6f));
        }
        AddPath(7, 8, 6.0f);
        AddPath(8, 9, 5.0f);
        AddPath(9, 10, 10.0f, QuestFootsteps.Stone, -1,
                W("Path11_Yard", new Vector3(0f, 7.62f, 98f), 0f, -60f),
                W("Path11_Ramp", new Vector3(-6f, 8.25f + Eye, 104f), -10f, -20f),
                W("Path11_CaveMouth", new Vector3(-7f, CaveFloor + Eye, 108.5f), 0f));
        AddPath(10, 11, 5.0f, QuestFootsteps.None);
        l.paths = paths.ToArray();

        // ---- the carries: the plank's (today's values) and the key's (4.2)
        var carries = new List<QuestCarry>(l.carries);
        bool HasCarry(QuestTarget t) => carries.Exists(c => c.target == t);
        if (l.plank != null && !HasCarry(l.plank))
        {
            carries.Insert(0, new QuestCarry
            {
                target = l.plank, slot = l.plankSlot, plane = l.plankPlane, planeMin = l.plankPlaneMin, planeMax = l.plankPlaneMax,
                hover = l.plankHover, snapHeight = QuestStageRows.PlankSnapHeight, widenFrom = QuestStageRows.PlankWidenFrom, widenTo = QuestStageRows.PlankWidenTo,
                pullFrom = QuestStageRows.PlankPullFrom, pullTo = QuestStageRows.PlankPullTo, autoPlaceSeconds = QuestStageRows.PlankAutoPlace, size = l.plankSize,
            });
        }
        if (key != null && !HasCarry(key))
        {
            carries.Add(new QuestCarry
            {
                target = key, slot = anchors.Find(a => a != null && a.name == QuestNames.GateKeySlot) ?? l.Anchor(QuestNames.GateKeySlot),
                plane = anchors.Find(a => a != null && a.name == QuestNames.GateKeyPlane) ?? l.Anchor(QuestNames.GateKeyPlane),
                planeMin = new Vector2(-2.6f, 0.5f), planeMax = new Vector2(2.6f, 4.0f),
                hover = QuestStageRows.KeyHover, snapHeight = QuestStageRows.KeySnapHeight, widenFrom = QuestStageRows.KeyWidenFrom, widenTo = QuestStageRows.KeyWidenTo,
                pullFrom = QuestStageRows.KeyPullFrom, pullTo = QuestStageRows.KeyPullTo, autoPlaceSeconds = QuestStageRows.KeyAutoPlace,
                size = new Vector3(0.12f, 0.05f, 0.6f),
            });
        }
        l.carries = carries.ToArray();

        // ---- the acts' lighting: Act I mirrors the level's three states; II torchlit and dark; III the night yard
        if (l.actLights.Length < 3)
        {
            l.actLights = new[]
            {
                new QuestActLight { dark = l.ambientDark, lit = l.ambientLit, restored = l.ambientRestored },
                new QuestActLight
                {
                    dark = Ambient(0x0C0A0A, 0x0A0807, 0x050404, 0x0A0908, 0.040f), lit = Ambient(0x1E1712, 0x17110C, 0x0C0907, 0x14100C, 0.035f),
                    restored = Ambient(0x1E1712, 0x17110C, 0x0C0907, 0x14100C, 0.035f),
                },
                new QuestActLight
                {
                    dark = Ambient(0x101A2C, 0x0A1018, 0x06070A, 0x0E1624, 0.012f), lit = Ambient(0x142036, 0x0C1420, 0x07080C, 0x101A2A, 0.012f),
                    restored = Ambient(0x6A5A48, 0x4A3E32, 0x1C1814, 0x4A4038, 0.008f),
                },
            };
        }
        else
        {
            l.actLights[0] = new QuestActLight { dark = l.ambientDark, lit = l.ambientLit, restored = l.ambientRestored };
        }

        // ---- the dragons: the wrappers QuestDragon moves (scale 1), and the grey-box model under each. It stays
        //      when FX adds the real one beside it (QuestDragonModel.Use picks; -quest-dragon placeholder shows it).
        if (l.dragon == null || l.smallDragon == null)
        {
            Transform dragons = level.Find(QuestNames.Dragons);
            if (dragons == null) dragons = ArenaSceneBuilder.Child(QuestNames.Dragons, level).transform;
            if (l.dragon == null)
            {
                l.dragon = ArenaSceneBuilder.Child(QuestNames.Dragon, dragons, DragonLandAt).transform;
                l.dragon.rotation = Quaternion.Euler(0f, 180f, 0f);
                l.dragon.gameObject.SetActive(false);
            }
            if (l.smallDragon == null)
            {
                l.smallDragon = ArenaSceneBuilder.Child(QuestNames.SmallDragon, dragons, SmallDragonLandAt).transform;
                l.smallDragon.rotation = Quaternion.Euler(0f, 180f, 0f);
                l.smallDragon.gameObject.SetActive(false);
            }
        }
        if (QuestDragonModel.Pick(l.dragon, true) == null || !QuestDragonModel.Pick(l.dragon, true).placeholder) DragonModel(l.dragon);
        if (QuestDragonModel.Pick(l.smallDragon, true) == null || !QuestDragonModel.Pick(l.smallDragon, true).placeholder)
        {
            // The young dragon's size is its model's own scale (the scene build's fit, QuestDragonCheck, may lower it).
            QuestStageEntry young = q.spells != null ? q.spells.Stage(QuestStage.CorridorDragon) : null;
            DragonModel(l.smallDragon).transform.localScale = Vector3.one * (young != null ? young.dragon.scale : 0.35f);
        }

        // ---- the moon: the level's directional light; its Act I state as built, the yard's (8.3) where LEVEL has none
        if (l.moon == null) l.moon = q.arena.moon != null ? q.arena.moon : RenderSettings.sun;
        if (l.moon != null && !l.moonActI.IsSet)
        {
            MoonBeams beams = l.moon.GetComponent<MoonBeams>();
            l.moonActI = new QuestMoonState
            {
                color = beams != null ? beams.moonColor : l.moon.color, intensity = beams != null ? beams.moonIntensity : l.moon.intensity,
                rotation = l.moon.transform.rotation, cookie = l.moon.cookie, shadows = l.moon.shadows, shadowStrength = l.moon.shadowStrength,
            };
        }
        if (!l.moonYard.IsSet)
        {
            // Cold and high over the yard's left wall, no cookie, real shadows: LEVEL's QuestLevelLighting takes over.
            l.moonYard = new QuestMoonState
            {
                color = ArenaEditorUtil.Hex(0x9DB4E6), intensity = 0.9f, rotation = Quaternion.Euler(38f, 150f, 0f),
                cookie = null, shadows = LightShadows.Soft, shadowStrength = 0.8f,
            };
        }

        l.targets = targets.ToArray();
        l.anchors = anchors.ToArray();
        l.dragonAnchors = dragonAnchors.ToArray();
        l.lengthParts = parts.ToArray();
        // In the saved scene every part has its short-length state (no door, the vault whole, no vision card);
        // the director shows the parts of its run at start.
        l.ShowLengthParts(q.spells != null ? q.spells.StagesOf(QuestLength.Short) : new QuestStage[0]);
    }

    // ------------------------------------------------------------------ targets

    /// <summary>
    /// The hall's door (CodeDoor; a length part: medium and full): the HallDoor target in today's doorway at z 12,
    /// its two leaves under HallDoorLeaves (each pivoted at its hinge, 1.5 x 4.2 m), and the four digit cards
    /// CodeNumeral1 .. 4 under CodeNumerals (0.45 m tall, at 1.6-2.1 m, facing the player). FX draws the digits.
    /// </summary>
    private static QuestTarget HallDoor(Transform hall, List<Transform> anchors, Material wood)
    {
        GameObject root = ArenaSceneBuilder.Child(QuestNames.HallDoor, hall, new Vector3(0f, 0f, 12f), ArenaLayers.Props);
        Transform leaves = ArenaSceneBuilder.Child(QuestNames.HallDoorLeaves, root.transform).transform;
        anchors.Add(leaves);
        MeshRenderer left = Leaf(QuestNames.LeafL, leaves, -1.5f, new Vector3(1.5f, 4.2f, 0.15f), wood);
        MeshRenderer right = Leaf(QuestNames.LeafR, leaves, 1.5f, new Vector3(1.5f, 4.2f, 0.15f), wood);
        Transform numerals = ArenaSceneBuilder.Child(QuestNames.CodeNumerals, root.transform, new Vector3(0f, 1.85f, -0.1f)).transform;
        anchors.Add(numerals);
        for (int i = 0; i < QuestNames.CodeNumeralCount; i++)
        {
            MeshRenderer card = ArenaSceneBuilder.Card(QuestNames.CodeNumeral + (i + 1), numerals, Vector3.zero, Quaternion.identity,
                                                       new Vector2(0.3f, 0.45f), ArenaSceneBuilder.Mat("M_FxCardFlat"), ArenaLayers.Props);
            card.transform.localPosition = new Vector3(-0.6f + 0.4f * i, 0f, 0f);
            card.transform.localRotation = Quaternion.identity;
        }
        var target = root.AddComponent<QuestTarget>();
        target.stage = QuestStage.CodeDoor;
        target.step = 0;
        target.id = QuestNames.HallDoor;
        target.aimPoint = ArenaSceneBuilder.Child(QuestNames.AimPoint, root.transform, new Vector3(0f, 2.0f, 0f)).transform;
        target.aimRadius = 1.5f;
        target.visuals = new Renderer[] { left, right };
        target.overlays = new Renderer[0];
        return target;
    }

    /// <summary>A door or gate leaf: its pivot on the hinge at local x 'hinge' (the floor), its block reaching to the middle.</summary>
    private static MeshRenderer Leaf(string name, Transform leaves, float hinge, Vector3 size, Material material)
    {
        Transform pivot = ArenaSceneBuilder.Child(name, leaves, new Vector3(hinge, 0f, 0f)).transform;
        MeshRenderer block = Block("Leaf", pivot, Vector3.zero, size, material, ArenaLayers.Props);
        block.transform.localPosition = new Vector3(-Mathf.Sign(hinge) * size.x * 0.5f, size.y * 0.5f, 0f);
        block.transform.localRotation = Quaternion.identity;
        return block;
    }

    /// <summary>The first object of that name anywhere under root (editor code: the grey box looks for what the level built).</summary>
    private static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    /// <summary>
    /// A target of the new stages: its root at 'position' (moving targets: GAMEPLAY moves this root), an AimPoint
    /// child, one block as its visuals (a small core for the moving ones), no overlays, and an empty child Body
    /// where FX builds its real body.
    /// </summary>
    private static QuestTarget MovingTarget(string id, Transform parent, QuestStage stage, int step, Vector3 position, Vector3 aim,
                                            Vector3 blockSize, Vector3 blockCentre, Material material, float aimRadius)
    {
        GameObject root = ArenaSceneBuilder.Child(id, parent, position, ArenaLayers.Props);
        MeshRenderer visual = Block("Core", root.transform, Vector3.zero, blockSize, material, ArenaLayers.Props);
        visual.transform.localPosition = blockCentre;
        visual.shadowCastingMode = ShadowCastingMode.Off;
        ArenaSceneBuilder.Child(QuestNames.Body, root.transform);
        var target = root.AddComponent<QuestTarget>();
        target.stage = stage;
        target.step = step;
        target.id = id;
        target.aimPoint = ArenaSceneBuilder.Child(QuestNames.AimPoint, root.transform, aim).transform;
        target.aimRadius = aimRadius;
        target.visuals = new Renderer[] { visual };
        target.overlays = new Renderer[0];
        return target;
    }

    /// <summary>A Shade's target (full only): a moving target 1.6 m tall at its start; QuestEnemy moves its root.</summary>
    private static QuestTarget Shade(string id, Transform parent, QuestStage stage, int step, Vector3 start)
    {
        QuestEntryRim(out float power, out float strength);
        QuestTarget t = MovingTarget(id, parent, stage, step, start, new Vector3(0f, 1.2f, 0f), new Vector3(0.25f, 0.25f, 0.25f),
                                     new Vector3(0f, 1.2f, 0f), ArenaSceneBuilder.Mat("M_FxCardFlat"), QuestStageRows.Enemies()[0].aimRadius);
        t.enemy = QuestEnemyKind.Shade;
        t.rimPower = power;
        t.rimStrength = strength;
        return t;
    }

    private static void QuestEntryRim(out float power, out float strength)
    {
        QuestEnemyEntry shade = QuestStageRows.Enemies()[0];
        power = shade.rimPower;
        strength = shade.rimStrength;
    }

    // ------------------------------------------------------------------ the rooms' grey boxes

    /// <summary>Room4_Stairs: a closed shaft 2.4 m wide, two flights of 3.0 m (17 risers of 0.176 m) and a landing; two torches.</summary>
    private static void Stairs(Transform room, Material stone)
    {
        float angle = Mathf.Atan2(3.0f, 4.4f) * Mathf.Rad2Deg, length = Mathf.Sqrt(3.0f * 3.0f + 4.4f * 4.4f);
        MeshRenderer flight1 = Block("Flight1", room, new Vector3(0f, 1.5f - 0.15f, 56.8f), new Vector3(2.4f, 0.3f, length), stone, ArenaLayers.Floor);
        flight1.transform.rotation = Quaternion.Euler(-angle, 0f, 0f);
        Block("Landing", room, new Vector3(0f, 3.0f - 0.15f, 60.2f), new Vector3(2.4f, 0.3f, 2.4f), stone, ArenaLayers.Floor);
        MeshRenderer flight2 = Block("Flight2", room, new Vector3(0f, 4.5f - 0.15f, 63.6f), new Vector3(2.4f, 0.3f, length), stone, ArenaLayers.Floor);
        flight2.transform.rotation = Quaternion.Euler(-angle, 0f, 0f);
        Block("WallL", room, new Vector3(-1.35f, 4.5f, 59.9f), new Vector3(0.3f, 9f, 11.8f), stone, ArenaLayers.Architecture);
        Block("WallR", room, new Vector3(1.35f, 4.5f, 59.9f), new Vector3(0.3f, 9f, 11.8f), stone, ArenaLayers.Architecture);
        Block("Vault", room, new Vector3(0f, 9.15f, 59.9f), new Vector3(3f, 0.3f, 11.8f), stone, ArenaLayers.Architecture);
        ArenaSceneBuilder.PointLight("TorchLanding", room, new Vector3(-1f, 5.2f, 60.2f), 0xFF9A45, 5f, 7f);
        ArenaSceneBuilder.PointLight("TorchTop", room, new Vector3(1f, 8.2f, 65.4f), 0xFF9A45, 5f, 7f);
    }

    /// <summary>Room5_GateChamber: floor at y 6, half width 3, vault 7 m; the gate (two iron leaves) at z 76; two torches.</summary>
    private static void GateChamber(Transform room, Material stone, Material iron)
    {
        Block("Floor", room, new Vector3(0f, YardFloor - 0.25f, 70.9f), new Vector3(6f, 0.5f, 10.2f), stone, ArenaLayers.Floor);
        Block("WallL", room, new Vector3(-3.15f, YardFloor + 3.5f, 70.9f), new Vector3(0.3f, 7f, 10.2f), stone, ArenaLayers.Architecture);
        Block("WallR", room, new Vector3(3.15f, YardFloor + 3.5f, 70.9f), new Vector3(0.3f, 7f, 10.2f), stone, ArenaLayers.Architecture);
        Block("Vault", room, new Vector3(0f, YardFloor + 7.15f, 70.9f), new Vector3(6.6f, 0.3f, 10.2f), stone, ArenaLayers.Architecture);
        Block("GateWallL", room, new Vector3(-2.4f, YardFloor + 3.5f, 76.1f), new Vector3(1.2f, 7f, 0.3f), stone, ArenaLayers.Architecture);
        Block("GateWallR", room, new Vector3(2.4f, YardFloor + 3.5f, 76.1f), new Vector3(1.2f, 7f, 0.3f), stone, ArenaLayers.Architecture);
        ArenaSceneBuilder.PointLight("TorchL", room, new Vector3(-2.6f, YardFloor + 2.6f, 70f), 0xFF9A45, 6f, 8f);
        ArenaSceneBuilder.PointLight("TorchR", room, new Vector3(2.6f, YardFloor + 2.6f, 74f), 0xFF9A45, 6f, 8f);
    }

    /// <summary>Room6_Yard: outdoor, x -15..15, z 76-108 at y 6; curtain walls 11 m; the gatehouse (arch at x 9, z 104); the cliff and the ramp to the cave.</summary>
    private static void Yard(Transform room, Material stone, Material iron)
    {
        Block("Floor", room, new Vector3(0f, YardFloor - 0.25f, 92f), new Vector3(30f, 0.5f, 32f), stone, ArenaLayers.Floor);
        Block("WallL", room, new Vector3(-15.5f, YardFloor + 5.5f, 92f), new Vector3(1f, 11f, 32f), stone, ArenaLayers.Architecture);
        Block("WallR", room, new Vector3(15.5f, YardFloor + 5.5f, 92f), new Vector3(1f, 11f, 32f), stone, ArenaLayers.Architecture);
        Block("WallFront", room, new Vector3(-8.5f, YardFloor + 5.5f, 76.3f), new Vector3(13f, 11f, 0.6f), stone, ArenaLayers.Architecture);
        Block("WallFrontR", room, new Vector3(8.5f, YardFloor + 5.5f, 76.3f), new Vector3(13f, 11f, 0.6f), stone, ArenaLayers.Architecture);
        Block("GatehouseTowerL", room, new Vector3(5f, YardFloor + 7.5f, 106f), new Vector3(3f, 15f, 4f), stone, ArenaLayers.Architecture);
        Block("GatehouseTowerR", room, new Vector3(13f, YardFloor + 7.5f, 106f), new Vector3(3f, 15f, 4f), stone, ArenaLayers.Architecture);
        Block("GatehouseLintel", room, new Vector3(9f, YardFloor + 10.5f, 106f), new Vector3(5f, 9f, 4f), stone, ArenaLayers.Architecture);
        Block("GatePassage", room, new Vector3(9f, YardFloor + 3f, 110.5f), new Vector3(5f, 6f, 1f), stone, ArenaLayers.Architecture);
        MeshRenderer ramp = Block("Ramp", room, new Vector3(-7f, YardFloor + 2.25f - 0.25f, 104f), new Vector3(5f, 0.5f, Mathf.Sqrt(64f + 4.5f * 4.5f)), stone, ArenaLayers.Floor);
        ramp.transform.rotation = Quaternion.Euler(-Mathf.Atan2(4.5f, 8f) * Mathf.Rad2Deg, 0f, 0f);
        Block("CliffL", room, new Vector3(-12.25f, 23f, 108.5f), new Vector3(5.5f, 34f, 1f), stone, ArenaLayers.Architecture);
        Block("CliffR", room, new Vector3(-1.75f, 23f, 108.5f), new Vector3(5.5f, 34f, 1f), stone, ArenaLayers.Architecture);
        Block("CliffOver", room, new Vector3(-7f, 26f, 108.5f), new Vector3(5f, 28f, 1f), stone, ArenaLayers.Architecture);
        ArenaSceneBuilder.PointLight("BrazierL", room, new Vector3(-6f, YardFloor + 1.6f, 86f), 0xFF8A3A, 8f, 12f);
        ArenaSceneBuilder.PointLight("BrazierR", room, new Vector3(6f, YardFloor + 1.6f, 90f), 0xFF8A3A, 8f, 12f);
    }

    /// <summary>Room7_Cave: centred on x -7, half width 7, 10 m high, floor at y 10.5; an opening 4 m across in the roof above the crystal.</summary>
    private static void Cave(Transform room, Material stone)
    {
        Block("Floor", room, new Vector3(-7f, CaveFloor - 0.25f, 117f), new Vector3(14f, 0.5f, 18f), stone, ArenaLayers.Floor);
        Block("WallL", room, new Vector3(-14.5f, CaveFloor + 5f, 117f), new Vector3(1f, 10f, 18f), stone, ArenaLayers.Architecture);
        Block("WallR", room, new Vector3(0.5f, CaveFloor + 5f, 117f), new Vector3(1f, 10f, 18f), stone, ArenaLayers.Architecture);
        Block("WallBack", room, new Vector3(-7f, CaveFloor + 5f, 126.5f), new Vector3(16f, 10f, 1f), stone, ArenaLayers.Architecture);
        Block("RoofFront", room, new Vector3(-7f, CaveFloor + 10.25f, 113.5f), new Vector3(14f, 0.5f, 11f), stone, ArenaLayers.Architecture);
        Block("RoofBack", room, new Vector3(-7f, CaveFloor + 10.25f, 124.5f), new Vector3(14f, 0.5f, 3f), stone, ArenaLayers.Architecture);
        Block("RoofL", room, new Vector3(-11.5f, CaveFloor + 10.25f, 121f), new Vector3(5f, 0.5f, 4f), stone, ArenaLayers.Architecture);
        Block("RoofR", room, new Vector3(-2.5f, CaveFloor + 10.25f, 121f), new Vector3(5f, 0.5f, 4f), stone, ArenaLayers.Architecture);
        Block("Mound", room, new Vector3(-7f, CaveFloor + 0.15f, 121f), new Vector3(3f, 0.3f, 3f), stone, ArenaLayers.Props);
        ArenaSceneBuilder.PointLight("CaveEmber", room, new Vector3(-9f, CaveFloor + 1.5f, 116f), 0xFF6A2A, 4f, 8f);
        ArenaSceneBuilder.PointLight("CaveCold", room, new Vector3(-5f, CaveFloor + 4f, 120f), 0x8FA8C8, 3f, 9f, 0f);
    }
}
