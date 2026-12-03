using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;
using L = QuestLevelLayout;

// Act III (QUEST-SPEC-ACTS-2-3.md 5.0-5.6, 8.3): Room6_Yard and Room7_Cave for real, replacing the frame's grey
// boxes (QuestGreybox.Fill adds only what the level lacks): the rooms, the dragon's targets and points, the
// portcullis, the final crystal, DawnSky and DawnLight, stations 8-11, paths 9-12, the act's ambient light and fog,
// the tour's views and the checks (the view rule with the final numbers, the rooms' budget).
public static partial class QuestLevelBuilder
{
    private static QuestTarget breathTarget, chestTarget, headTarget, portcullisTarget, finalCrystalTarget, shade3, shade4;
    private static readonly List<Transform> Act3AnchorList = new List<Transform>();
    private static readonly List<Transform> Act3DragonAnchorList = new List<Transform>();
    private static GameObject yardRoom, caveRoom, dawnSky, portcullisChains;

    // Station 9 stands 1.5 m farther back along its view than the spec's starting value and looks up 11 degrees
    // (not 4): from there the raised portcullis' aim point is inside the view rule's band and the crashed dragon
    // under the arch is in the picture's lower half (see Act3Checks).
    private static readonly Vector3 Station9 = L.StationGatehouse - Quaternion.Euler(0f, L.StationGatehouseYaw, 0f) * Vector3.forward * 1.5f;
    private const float Station9Pitch = -11f;
    // The dive's pull-up 1.5 m lower than the spec's (0, 10.5, 92.5): the diving head stays inside the band.
    private static readonly Vector3 PullUp = L.DragonPullUp + Vector3.down * 1.5f;
    // The portcullis' aim point (decision 48, 23 Nov): on the chain that holds it, where the chain breaks
    // (QuestLevelMeshes.ChainBreak), 1.8 m round it: the chain's straight drop between the pulley and the winch on its
    // bracket (polish, 24 Nov: the winch moved up above the gate torch, the drop is 2.75 m, the circle covers all of it).
    private const float ChainAimRadius = 1.8f;
    // The HUD's hint strip ends 0.726 of the screen's height up (QuestHudBuilder: 14 + 118 + 1 + 64 of 720): the holding
    // chain must show below it from Station9_Gatehouse, with a margin.
    private const float BelowHintStrip = 0.70f;

    // ------------------------------------------------------------------ the rooms

    static partial void Act3Rooms(QuestBuildContext q)
    {
        Act3AnchorList.Clear();
        Act3DragonAnchorList.Clear();
        Transform yard = RoomAt(q, 6), cave = RoomAt(q, 7);
        yardRoom = yard.gameObject;
        caveRoom = cave.gameObject;
        BuildYard(q, yard);
        BuildCave(q, cave);
        VistaRooms(q, yard);
    }

    // The view past the right-hand wall onto the moonlit range (LEVEL / VISTA, QuestLevelBuilder.Vista.cs; partial methods).
    static partial void VistaRooms(QuestBuildContext q, Transform yard);
    static partial void VistaShots(List<QuestTourShot> shots, QuestLevelTour tour);
    static partial void VistaChecks(QuestBuildContext q);

    private static MeshRenderer Solid(string name, Transform room, string mesh, int layer, params Material[] materials)
    {
        MeshRenderer r = Part(name, room, mesh, layer, true, materials);
        r.shadowCastingMode = ShadowCastingMode.TwoSided;       // single-sided walls must still throw the moon's shadow
        return r;
    }

    private static void BuildYard(QuestBuildContext q, Transform yard)
    {
        Part("Floor", yard, "QYardFloor", ArenaLayers.Floor, false, Own("M_QFlag"));
        // The walls with the hole the boss smashes on its arrival cut out of the right-hand wall, and the hole's parts (QuestLevelBuilder.WallBreach.cs).
        Solid("Walls", yard, WallsWithBreach(), ArenaLayers.Architecture, Own("M_QBlocks"));
        WallBreach(yard);
        Solid("Gatehouse", yard, "QGatehouse", ArenaLayers.Architecture, Own("M_QBlocks"), Arena("M_Iron"), Own("M_QPlank"));
        Solid("Cliff", yard, "QYardCliff", ArenaLayers.Architecture, Own("M_QRock"));
        Part("Ramp", yard, "QYardRamp", ArenaLayers.Floor, true, Own("M_QRock"), Own("M_QBlocks"));
        Part("Rubble", yard, "QYardRubble", ArenaLayers.Props, true, Own("M_QBlocks"));
        MeshRenderer sky = Part("SkyDome", yard, "QSkyDome", ArenaLayers.FXNoReflect, false, Own("M_QSky"));
        sky.receiveShadows = false;

        // Props: the braziers (the arena's), the dead tree, the well, the broken cart.
        foreach (Vector3 brazier in L.YardBraziers)
        {
            MeshRenderer r = ArenaSceneBuilder.MeshObject("Brazier", yard, ArenaSceneBuilder.MeshAsset("Brazier"), ArenaLayers.Props, ShadowCastingMode.On,
                                                          Arena("M_Iron"), Arena("M_Coals"));
            r.transform.position = brazier;
            Blob(yard, brazier, 1.6f);
            Blob(yard, brazier, 0.9f, 0.016f);
        }
        foreach (Transform t in yard.GetComponentsInChildren<Transform>(true))
            if (t.name == "Blob") t.position = new Vector3(t.position.x, L.YardFloor + (t.position.y < 0.014f ? 0.012f : 0.016f), t.position.z);
        Part("DeadTree", yard, "QDeadTree", ArenaLayers.Props, true, Own("M_QPlank"));
        MeshRenderer well = Part("Well", yard, "QYardWell", ArenaLayers.Props, true, Own("M_QBlocks"), Own("M_QPlank"), Arena("M_Iron"));
        well.transform.position = L.Well;
        MeshRenderer cart = Part("Cart", yard, "QBrokenCart", ArenaLayers.Props, true, Own("M_QPlank"), Arena("M_Iron"));
        cart.transform.SetPositionAndRotation(new Vector3(L.Cart.x, L.YardFloor, L.Cart.z), Quaternion.Euler(0f, L.CartYaw, 0f));
        Flames(yard, "QYardFlames");

        // The portcullis (DragonPortcullis): raised in the recess, its root at the rectangle's middle, and held there by
        // one heavy chain (decision 48: the zigzag's Disintegration breaks the chain and the grate falls on the pinned
        // dragon). The target's root, id and flat size stay the grate's (QuestPortcullisFx moves the grate; the logs say
        // "Portcullis"); its aim point and its aim rim are on the chain (PortcullisChain).
        float rest = 2.2f;
        QuestStageEntry row = q.spells != null ? q.spells.Stage(QuestStage.DragonPortcullis) : null;
        if (row != null && row.portcullisRestHeight > 0f) rest = row.portcullisRestHeight;
        var raised = new Vector3(L.ArchX, L.PortcullisRaisedBottom + L.PortcullisHeight * 0.5f, L.PortcullisZ);
        portcullisTarget = Target(QuestNames.Portcullis, yard, QuestStage.DragonPortcullis, raised, Quaternion.identity,
                                  QuestLevelMeshes.ChainBreak - raised, ChainAimRadius, "QPortcullis", Arena("M_Iron"));
        portcullisTarget.flatSize = new Vector2(L.PortcullisWidth, L.PortcullisHeight);
        PortcullisChain(yard);
        Act3AnchorList.Add(ArenaSceneBuilder.Child(QuestNames.PortcullisDown, yard,
                                                   new Vector3(L.ArchX, L.YardFloor + rest + L.PortcullisHeight * 0.5f, L.PortcullisZ)).transform);

        // The dragon's points (8.3), each turned the way it faces there.
        Transform Point(string name, Vector3 at, float yaw)
        {
            Transform t = ArenaSceneBuilder.Child(name, yard, at).transform;
            t.rotation = Quaternion.Euler(0f, yaw, 0f);
            Act3DragonAnchorList.Add(t);
            return t;
        }
        Transform skyPoint = Point(QuestNames.DragonSky, L.DragonSky, 180f);
        // The arrival's pass point (QuestDragonFlight.ArrivalPassName): through the hole in the right-hand wall, turned along its heading.
        Transform pass = ArenaSceneBuilder.Child(QuestDragonFlight.ArrivalPassName, skyPoint).transform;
        pass.SetPositionAndRotation(L.DragonBreachPass, Quaternion.LookRotation(L.DragonBreachHeading.normalized));
        Point(QuestNames.DragonLand, L.DragonLand, 180f);
        for (int i = 0; i < L.DragonOrbitPoints; i++)
        {
            float a = i * Mathf.PI * 2f / L.DragonOrbitPoints;
            Point(QuestNames.DragonOrbit + (i + 1), L.DragonOrbitCentre + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * L.DragonOrbitRadius, a * Mathf.Rad2Deg + 90f);
        }
        Point(QuestNames.DragonDiveStart, L.DragonDiveStart, 180f);
        Point(QuestNames.DragonPullUp, PullUp, 180f);
        Point(QuestNames.DragonCrash, L.DragonCrash, 0f);

        // The dragon's moving targets (GAMEPLAY moves their roots onto its sockets; FX builds bodies under Body), at
        // the sockets' places in the landing pose and at the pull-up, so the checks and the tour have a fair start.
        breathTarget = MovingCore(QuestNames.DragonBreath, yard, QuestStage.DragonFire, L.DragonLand + new Vector3(0f, 3.2f, -5.2f), 1f);
        breathTarget.noAim = true;
        chestTarget = MovingCore(QuestNames.DragonChest, yard, QuestStage.DragonArmour, L.DragonLand + new Vector3(0f, 2.06f, -1.45f), 1.6f);
        Vector3 toEye = (L.StationYard - PullUp).normalized;
        headTarget = MovingCore(QuestNames.DragonHead, yard, QuestStage.DragonDive, PullUp + toEye * 4.2f, 4.0f);
    }

    /// <summary>
    /// The chain that holds the raised portcullis, with the pulley and the winch it runs over (QuestLevelMeshes.Yard.cs,
    /// "the chain that holds the portcullis"). PortcullisChains (the name QuestFxBuilder.World and the tour look for)
    /// holds the chain's two halves, ChainGrate (from the grate's lug over the pulley down to the break point) and
    /// ChainWinch (from there down to the drum), their copies with the energy overlay (the Portcullis target's overlays:
    /// the aim rim is drawn on the chain) and four empty anchors for FX's break: ChainShackle, ChainPulley (its local z
    /// is the wheel's axle), ChainBreak (the aim point) and ChainDrum (its local x is the drum's axis). PortcullisWinch
    /// is the iron and timber that stay when the chain breaks, with the wheel (PulleyWheel, turns about its local z)
    /// and the drum with the wound chain (WinchDrum, turns about its local x).
    /// </summary>
    private static void PortcullisChain(Transform yard)
    {
        Transform chains = ArenaSceneBuilder.Child("PortcullisChains", yard, Vector3.zero, ArenaLayers.Props).transform;
        portcullisChains = chains.gameObject;
        var overlays = new List<Renderer>();
        foreach ((string name, string mesh) in new[] { ("ChainGrate", "QPortcullisChainGrate"), ("ChainWinch", "QPortcullisChainWinch") })
        {
            // The castle's lighter chain iron (the gate chamber's chain): it catches the torch and the moon, where the
            // grate's near-black M_Iron would vanish against the stone on a projector.
            Part(name, chains, mesh, ArenaLayers.Props, true, Own("M_QGateIron"));
            MeshRenderer overlay = Part(name + "Overlay", chains, mesh, ArenaLayers.FX, false, Arena("M_EnergyOverlay"));
            overlay.receiveShadows = false;
            overlay.enabled = false;
            overlays.Add(overlay);
        }
        // The aim rim on the links: wide (a low power) and full strength, or it barely shows on bars 10 cm thick.
        portcullisTarget.overlays = overlays.ToArray();
        Rim(portcullisTarget, 1.6f, 1f);
        ArenaSceneBuilder.Child("ChainShackle", chains, QuestLevelMeshes.ChainShackle);
        ArenaSceneBuilder.Child("ChainPulley", chains, QuestLevelMeshes.ChainPulley);
        ArenaSceneBuilder.Child("ChainBreak", chains, QuestLevelMeshes.ChainBreak);
        ArenaSceneBuilder.Child("ChainDrum", chains, QuestLevelMeshes.ChainDrum);

        Transform winch = Solid("PortcullisWinch", yard, "QPortcullisWinch", ArenaLayers.Props, Arena("M_Iron"), Own("M_QPlank")).transform;
        Part("PulleyWheel", winch, "QPortcullisPulley", ArenaLayers.Props, true, Arena("M_Iron")).transform.position = QuestLevelMeshes.ChainPulley;
        Part("WinchDrum", winch, "QPortcullisDrum", ArenaLayers.Props, true, Own("M_QPlank"), Arena("M_Iron")).transform.position = QuestLevelMeshes.ChainDrum;
    }

    /// <summary>A moving target of the dragon (8.3): root, AimPoint, a small glowing core as its visuals, an empty Body.</summary>
    private static QuestTarget MovingCore(string id, Transform room, QuestStage stage, Vector3 at, float aimRadius)
    {
        GameObject root = ArenaSceneBuilder.Child(id, room, at, ArenaLayers.Props);
        MeshRenderer core = ArenaSceneBuilder.MeshObject("Core", root.transform, QuestLevelMeshes.Load("QFireballCore"), ArenaLayers.FX,
                                                         ShadowCastingMode.Off, Own("M_QFireballCore"));
        core.receiveShadows = false;
        core.enabled = false;           // a marker for the contract; FX shows the real thing on the dragon
        ArenaSceneBuilder.Child(QuestNames.Body, root.transform);
        var t = root.AddComponent<QuestTarget>();
        t.stage = stage;
        t.step = 0;
        t.id = id;
        t.aimPoint = ArenaSceneBuilder.Child(QuestNames.AimPoint, root.transform).transform;
        t.aimRadius = aimRadius;
        t.visuals = new Renderer[] { core };
        t.overlays = new Renderer[0];
        return t;
    }

    private static void BuildCave(QuestBuildContext q, Transform cave)
    {
        // The rock throws the moon's shadow (the yard's moon has no cookie): only the roof's opening lets it in.
        Solid("Rock", cave, "QCaveRock", ArenaLayers.Architecture, Own("M_QRock"));
        Part("Mound", cave, "QCaveMound", ArenaLayers.Floor, false, Own("M_QRock"));
        Part("Bones", cave, "QCaveBones", ArenaLayers.Props, false, Own("M_QBone"));
        Part("Weapons", cave, "QCaveWeapons", ArenaLayers.Props, false, Arena("M_Iron"), Own("M_QPlank"));
        // The dragon's bed with its live coals, and its hoard (polish, 22 Nov: a visible source for the ember light).
        Part("EmberBed", cave, "QCaveEmberBed", ArenaLayers.Props, false, Own("M_QRock"), Arena("M_Coals"));
        Part("Hoard", cave, "QCaveHoard", ArenaLayers.Props, false, Own("M_QBronze"));
        foreach (Vector3 at in new[] { L.FinalCrystal })
        {
            Blob(cave, at, 3.4f);
        }
        foreach (Transform t in cave.GetComponentsInChildren<Transform>(true))
            if (t.name == "Blob") t.position = new Vector3(t.position.x, L.CaveFloor + L.MoundHeight * 0.4f, t.position.z);

        // The final crystal (FinalCrystal): its visual and overlay round the target's root on the mound.
        finalCrystalTarget = Target(QuestNames.FinalCrystal, cave, QuestStage.FinalCrystal, L.FinalCrystal, Quaternion.identity,
                                    new Vector3(0f, L.MoundHeight + 1.35f, 0f), 2.0f, "QFinalCrystal", Own("M_QFinalCrystal"));
        Rim(finalCrystalTarget, 3.5f, 0.2f);
        Act3AnchorList.Add(ArenaSceneBuilder.Child(QuestNames.FinalCrystalCore, finalCrystalTarget.transform, L.FinalCrystalCore).transform);
        // The sky cards in the chimney over the roof's opening: the night's (always on) and the dawn's (DawnSky: its
        // material holds the dawn's full colour, built off; FX's QuestDawnFx switches it on and raises it at the dawn).
        Vector3 skyAt = new Vector3(L.FinalCrystal.x, L.CaveFloor + L.CaveHeight + 1.9f, L.FinalCrystal.z);
        ArenaSceneBuilder.Card("DawnSkyNight", cave, skyAt + Vector3.up * 0.05f, Quaternion.Euler(90f, 0f, 0f), new Vector2(4.6f, 4.6f),
                               Own("M_QDawnSkyNight"), ArenaLayers.FXNoReflect);
        MeshRenderer sky = ArenaSceneBuilder.Card(QuestNames.DawnSky, cave, skyAt, Quaternion.Euler(90f, 0f, 0f), new Vector2(4.6f, 4.6f),
                                                  Own("M_QDawnSky"), ArenaLayers.FXNoReflect);
        sky.enabled = false;
        dawnSky = sky.gameObject;
        Act3AnchorList.Add(sky.transform);
        // A lid of rock round the chimney's top (polish, 23 Nov: the dawn's camera now cranes up and looks into the opening,
        // and the night sky showed in blue slivers either side of it, where the vault's jagged cut and the chimney's foot do
        // not meet): four rock cards facing down, 0.3 m above the chimney, round a square hole a little larger than the sky
        // cards, so those gaps show rock. The vault and the cliff hide them from everywhere else; they cast no shadow.
        const float lidHole = 2.4f, lidReach = 6.5f;
        float lidBand = lidReach - lidHole, lidMid = (lidReach + lidHole) * 0.5f;
        Vector3 lidAt = new Vector3(L.FinalCrystal.x, L.CaveFloor + L.CaveHeight + 2.5f, L.FinalCrystal.z);
        Quaternion facingDown = Quaternion.Euler(-90f, 0f, 0f);
        foreach ((string name, Vector3 offset, Vector2 size) in new[]
                 {
                     ("ChimneyLidFar", new Vector3(0f, 0f, lidMid), new Vector2(2f * lidReach, lidBand)),
                     ("ChimneyLidNear", new Vector3(0f, 0f, -lidMid), new Vector2(2f * lidReach, lidBand)),
                     ("ChimneyLidLeft", new Vector3(-lidMid, 0f, 0f), new Vector2(lidBand, 2f * lidHole)),
                     ("ChimneyLidRight", new Vector3(lidMid, 0f, 0f), new Vector2(lidBand, 2f * lidHole)),
                 })
            ArenaSceneBuilder.Card(name, cave, lidAt + offset, facingDown, size, Own("M_QRock"), ArenaLayers.Architecture);

        // The cave's Shades (CaveShades, full only, not in this build: full plays as medium): their points either side
        // of the crystal, about 8.7 m ahead of Station10_Cave, and their targets BUILT SWITCHED OFF (as the fireball),
        // so nothing of them shows in medium; GAMEPLAY switches a Shade on when its stage plays.
        QuestEnemyEntry shade = QuestStageRows.Enemies()[0];
        QuestTarget Shade(string id, string start, Vector3 at, int step)
        {
            Transform point = ArenaSceneBuilder.Child(start, cave, at).transform;
            point.rotation = Quaternion.Euler(0f, 180f, 0f);
            Act3AnchorList.Add(point);
            QuestTarget t = MovingCore(id, cave, QuestStage.CaveShades, at, shade.aimRadius);
            t.step = step;
            t.enemy = QuestEnemyKind.Shade;
            t.aimPoint.localPosition = new Vector3(0f, 1.2f, 0f);
            t.rimPower = shade.rimPower;
            t.rimStrength = shade.rimStrength;
            t.gameObject.SetActive(false);
            return t;
        }
        shade3 = Shade(QuestNames.Shade3, QuestNames.ShadeStart3, new Vector3(L.CaveX - 3.4f, L.CaveFloor, 121.8f), 0);
        shade4 = Shade(QuestNames.Shade4, QuestNames.ShadeStart4, new Vector3(L.CaveX + 3.4f, L.CaveFloor, 121.8f), 1);
    }

    // ------------------------------------------------------------------ stations 8-11 and paths 9-12

    static partial void Act3Stations(QuestBuildContext q)
    {
        QuestLevel level = q.level;
        Transform parent = level.stations.Length > 0 && level.stations[0] != null ? level.stations[0].parent : ArenaSceneBuilder.Child(QuestNames.Stations, q.levelRoot).transform;
        var stations = new List<Transform>(level.stations);
        // Station 7 is LEVEL / ACT II's; until it exists, the frame's pose stands in for it so the indices hold.
        if (stations.Count == 7)
        {
            Transform gate = QuestGreybox.Station(QuestNames.StationGate, parent, QuestGreybox.StationGate, -6f);
            stations.Add(gate);
        }
        if (stations.Count != 8) { Debug.LogWarning("[QuestLevel] Act III: stations has " + stations.Count + " entries, expected 8 before station 8"); return; }
        Transform Station(string name, Vector3 at, float pitch, float yaw)
        {
            Transform t = QuestGreybox.Station(name, parent, at, pitch);
            t.rotation = Quaternion.Euler(pitch, yaw, 0f);
            return t;
        }
        stations.Add(Station(QuestNames.StationYard, L.StationYard, L.StationYardPitch, L.StationYardYaw));
        stations.Add(Station(QuestNames.StationGatehouse, Station9, Station9Pitch, L.StationGatehouseYaw));
        stations.Add(Station(QuestNames.StationCave, L.StationCave, L.StationCavePitch, 0f));
        stations.Add(Station(QuestNames.StationDawn, L.StationDawn, L.StationDawnPitch, 0f));
        level.stations = stations.ToArray();

        Transform[] Waypoints(string prefix, (Vector3 at, float pitch, float yaw)[] list)
        {
            var w = new Transform[list.Length];
            for (int i = 0; i < list.Length; i++)
            {
                Vector3 at = list[i].at;
                if (at.y <= 0f) at.y = L.RampHeight(at.z) + L.Eye;      // on the ramp
                w[i] = Station(prefix + (i + 1), at, list[i].pitch, list[i].yaw);
            }
            return w;
        }
        var paths = new List<QuestPath>(level.paths);
        paths.Add(new QuestPath { from = 7, to = 8, seconds = L.Path9Seconds, waypoints = Waypoints("Path9_ThroughTheGate", L.Path9) });
        paths.Add(new QuestPath { from = 8, to = 9, seconds = L.Path10Seconds, waypoints = Waypoints("Path10_ToTheGatehouse", Path10Poses()) });
        paths.Add(new QuestPath { from = 9, to = 10, seconds = L.Path11Seconds, waypoints = Waypoints("Path11_ToTheCave", L.Path11) });
        paths.Add(new QuestPath { from = 10, to = 11, seconds = L.Path12Seconds, footsteps = QuestFootsteps.None, waypoints = Waypoints("Path12_PushIn", L.Path12) });
        level.paths = paths.ToArray();
    }

    /// <summary>Path 10's waypoints, bent toward station 9's final pose (it stands farther back and looks up more than the spec's).</summary>
    private static (Vector3 at, float pitch, float yaw)[] Path10Poses()
    {
        var list = new (Vector3 at, float pitch, float yaw)[L.Path10.Length];
        for (int i = 0; i < list.Length; i++)
        {
            float t = (i + 1f) / (list.Length + 1f);
            Vector3 straight = Vector3.Lerp(L.StationYard, Station9, t);
            list[i] = (Vector3.Lerp(L.Path10[i].at, straight, 0.5f), Mathf.Lerp(L.StationYardPitch, Station9Pitch, t), L.Path10[i].yaw);
        }
        return list;
    }

    // ------------------------------------------------------------------ ambient light and fog (actLights[2])

    static partial void Act3Ambient(QuestLevel level)
    {
        if (level.actLights.Length < 3)
        {
            var acts = new QuestActLight[3];
            for (int i = 0; i < level.actLights.Length; i++) acts[i] = level.actLights[i];
            acts[0] = new QuestActLight { dark = level.ambientDark, lit = level.ambientLit, restored = level.ambientRestored };
            if (level.actLights.Length < 2)
            {
                // The frame's Act II values until LEVEL / ACT II sets its own (QuestLevelBuilder.Act2.cs).
                acts[1] = new QuestActLight
                {
                    dark = QuestGreybox.Ambient(0x0C0A0A, 0x0A0807, 0x050404, 0x0A0908, 0.040f), lit = QuestGreybox.Ambient(0x1E1712, 0x17110C, 0x0C0907, 0x14100C, 0.035f),
                    restored = QuestGreybox.Ambient(0x1E1712, 0x17110C, 0x0C0907, 0x14100C, 0.035f),
                };
            }
            level.actLights = acts;
        }
        // dark = the night yard (moon-blue, fog thin enough that the cliff 28 m off shows); lit = the dark cave (FX
        // raises it as the camera walks in); restored = the dawn.
        // The open yard (LEVEL / VISTA): a little more sky light, the cloud sea's glow from below, and the fog at the
        // budget's 0.012 in the colour of the moonlit haze low over the range, so the far ridges fade into it.
        level.actLights[2] = new QuestActLight
        {
            dark = QuestGreybox.Ambient(0x2A3B58, 0x1B2638, 0x0E1219, 0x1E2A40, 0.012f),
            // The cave (polish, 22 Nov: "a black void"): a cold moonlit dark in which the rock's shape still shows (was
            // #10131A / #0B0C10 / #070707, fog #0B0C10 0.03); the dawn warmer and brighter (was #6A5C4A / #463A2E / #1E1913).
            lit = QuestGreybox.Ambient(0x2A3448, 0x1C2433, 0x10141B, 0x151B27, 0.018f),
            restored = QuestGreybox.Ambient(0x9A8262, 0x6A5640, 0x30261C, 0x5E503D, 0.008f),
        };
    }

    // ------------------------------------------------------------------ the level's lists

    static partial void Act3Lists(QuestLevel level)
    {
        var targets = new List<QuestTarget>(level.targets) { breathTarget, chestTarget, headTarget, portcullisTarget, finalCrystalTarget, shade3, shade4 };
        level.targets = targets.ToArray();
        var anchors = new List<Transform>(level.anchors);
        anchors.AddRange(Act3AnchorList);
        if (level.finalLights != null && level.finalLights.Length > 0 && level.finalLights[0] != null) anchors.Add(level.finalLights[0].transform);
        level.anchors = anchors.ToArray();
        var dragon = new List<Transform>(level.dragonAnchors);
        dragon.AddRange(Act3DragonAnchorList);
        level.dragonAnchors = dragon.ToArray();
        level.farClipIndoor = 45f;
        level.farClipOutdoor = 80f;
    }

    // ------------------------------------------------------------------ the tour's views (8.3)

    static partial void Act3Shots(List<QuestTourShot> shots, QuestLevelTour tour)
    {
        QuestTourShot Shot(string name, Vector3 at, float pitch, float yaw, int first = 6, int last = 7)
        {
            return new QuestTourShot
            {
                name = name, position = at, pitch = pitch, yaw = yaw, length = QuestLength.Medium, plankPlaced = true, barrierGone = true,
                firstRoom = first, lastRoom = last, act = 3,
            };
        }
        QuestTourShot yard = Shot("yard", L.StationYard, L.StationYardPitch, L.StationYardYaw, 4, 7);
        yard.renderCheck = new[] { RoomOrNull(tour.level, 4), RoomOrNull(tour.level, 5) };     // they switch off on arrival
        QuestTourShot landed = Shot("yard-dragon", L.StationYard, L.StationYardPitch, L.StationYardYaw);
        landed.bossClip = "Roar";
        landed.bossTime = 0.45f;
        landed.bossAt = QuestNames.DragonLand;
        QuestTourShot breath = Shot("yard-breath", L.StationYard, L.StationYardPitch, L.StationYardYaw);
        breath.bossClip = "FireBreath";
        breath.bossTime = 1.6f / ClipLength("FireBreath");
        breath.bossAt = QuestNames.DragonLand;
        QuestTourShot dive = Shot("yard-dive", L.StationYard, L.StationYardPitch, L.StationYardYaw);
        dive.bossClip = "Dive";
        dive.bossTime = 0.3f;
        dive.bossAt = QuestNames.DragonPullUp;
        dive.bossOffset = new Vector3(0f, 1.4f, 5.5f);      // a moment before the pull-up, still coming in
        QuestTourShot crash = Shot("yard-crash", Vector3.Lerp(L.StationYard, Station9, 0.55f), Mathf.Lerp(L.StationYardPitch, Station9Pitch, 0.55f), 16f);
        crash.bossClip = "Crash";
        crash.bossTime = 0.62f;
        crash.bossAt = QuestNames.DragonCrash;
        QuestTourShot gatehouse = Shot("gatehouse", Station9, Station9Pitch, L.StationGatehouseYaw);
        gatehouse.bossClip = "Death";
        gatehouse.bossTime = 0.2f;
        gatehouse.bossAt = QuestNames.DragonCrash;
        gatehouse.portcullisDown = true;
        QuestTourShot raisedView = Shot("gatehouse-raised", Station9, Station9Pitch, L.StationGatehouseYaw);
        raisedView.bossClip = "Crash";
        raisedView.bossTime = 1f;
        raisedView.bossAt = QuestNames.DragonCrash;
        QuestTourShot ramp = Shot("yard-ramp", new Vector3(-6.4f, L.YardFloor + L.Eye, 98.2f), -8f, -12f);
        QuestTourShot cave = Shot("cave", L.StationCave, L.StationCavePitch, 0f);
        QuestTourShot dawn = Shot("dawn", L.StationDawn, L.StationDawnPitch, 0f);
        dawn.dawn = true;
        QuestTourShot dawnUp = Shot("dawn-opening", new Vector3(L.CaveX + 0.6f, L.CaveFloor + 1.2f, 114.2f), -38f, 0f);
        dawnUp.dawn = true;
        QuestTourShot caveSide = Shot("cave-side", new Vector3(L.CaveX + 5.6f, L.CaveFloor + 2.2f, 118.5f), 4f, -112f);
        int act3From = shots.Count;
        shots.AddRange(new[] { yard, landed, breath, dive, crash, raisedView, gatehouse, ramp, cave, caveSide, dawn, dawnUp });
        VistaShots(shots, tour);
        // Every view of the act but station 8's before the fight comes after the boss's arrival: the hole it smashed in
        // the right-hand wall shows (QuestLevelBuilder.WallBreach.cs).
        for (int i = act3From; i < shots.Count; i++)
            if (shots[i] != yard) shots[i].wallBroken = true;
        tour.portcullisChains = portcullisChains;
        Light[] finals = tour.level != null ? tour.level.finalLights : new Light[0];
        tour.finalLightFull = new float[finals.Length];
        for (int i = 0; i < finals.Length; i++) tour.finalLightFull[i] = finals[i] != null ? finals[i].intensity : 0f;
    }

    private static GameObject RoomOrNull(QuestLevel level, int index) => level != null && index < level.rooms.Length ? level.rooms[index] : null;

    /// <summary>
    /// The camera's clearance on a path into or inside the cave (polish, 23 Nov: path 12 now cranes up toward the roof's
    /// opening): the curve the camera follows (QuestCameraMover.Evaluate through the poses), sampled 60 times, against
    /// the cave's rock (the triangles of its mesh: the mouth's and the roof's openings leave vertices without triangles)
    /// and the final crystal's visual's bounds. Under 1 m from the rock or 1.5 m from the crystal is flagged.
    /// </summary>
    private static string CaveClearance(QuestLevel level, List<Transform> poses)
    {
        GameObject cave = RoomOrNull(level, 7);
        if (cave == null) return "";
        var rock = new List<Vector3>();     // three corners per triangle, world space
        foreach (MeshFilter f in cave.GetComponentsInChildren<MeshFilter>(true))
        {
            Mesh m = f.sharedMesh;
            if (m == null || m.name != "QCaveRock") continue;
            Vector3[] v = m.vertices;
            int[] t = m.triangles;
            for (int i = 0; i < t.Length; i++) rock.Add(f.transform.TransformPoint(v[t[i]]));
        }
        var crystal = new List<Bounds>();
        if (finalCrystalTarget != null && finalCrystalTarget.visuals != null)
            foreach (Renderer r in finalCrystalTarget.visuals) if (r != null) crystal.Add(r.bounds);
        if (rock.Count == 0) return "";
        var points = new List<Vector3>();
        var turns = new List<Quaternion>();
        foreach (Transform t in poses)
        {
            if (t == null) continue;
            points.Add(t.position);
            turns.Add(t.rotation);
        }
        float nearestRock = float.PositiveInfinity, nearestCrystal = float.PositiveInfinity;
        Vector3 nearestAt = Vector3.zero;
        for (int i = 0; i <= 60; i++)
        {
            QuestCameraMover.Evaluate(points, turns, i / 60f, out Vector3 at, out Quaternion _);
            for (int k = 0; k + 2 < rock.Count; k += 3)
            {
                float d = Vector3.Distance(at, ClosestOnTriangle(at, rock[k], rock[k + 1], rock[k + 2]));
                if (d >= nearestRock) continue;
                nearestRock = d;
                nearestAt = at;
            }
            foreach (Bounds b in crystal) nearestCrystal = Mathf.Min(nearestCrystal, Mathf.Sqrt(b.SqrDistance(at)));
        }
        bool close = nearestRock < 1f || nearestCrystal < 1.5f;
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, ", clear of the cave's rock (its floor too) {0:0.0} m (the camera at ({1:0.0}, {2:0.0}, {3:0.0})) and of the crystal {4:0.0} m{5}",
                             nearestRock, nearestAt.x, nearestAt.y, nearestAt.z, nearestCrystal, close ? " (TOO CLOSE)" : "");
    }

    /// <summary>The point of triangle abc nearest to p (by its regions: a corner, an edge or the face).</summary>
    private static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f) return a;
        Vector3 bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3) return b;
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
        Vector3 cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6) return c;
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
        float va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
        float denom = 1f / (va + vb + vc);
        return a + ab * (vb * denom) + ac * (vc * denom);
    }

    // ------------------------------------------------------------------ checks: the view rule (8.3) and the budget (8.5)

    static partial void Act3Checks(QuestBuildContext q)
    {
        QuestLevel level = q.level;
        if (level.stations.Length < 12) return;
        float fov = q.arena.mainCamera.fieldOfView;
        float ViewportY(Transform s, Vector3 p)
        {
            Vector3 v = Quaternion.Inverse(s.rotation) * (p - s.position);
            return 0.5f + 0.5f * v.y / (v.z * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad));
        }
        float ViewportX(Transform s, Vector3 p)
        {
            Vector3 v = Quaternion.Inverse(s.rotation) * (p - s.position);
            float aspect = 16f / 9f;
            return 0.5f + 0.5f * v.x / (v.z * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * aspect);
        }
        var lines = new List<string>();
        bool broken = false;
        void Check(string what, int station, Vector3 p)
        {
            Transform s = level.stations[station];
            float y = ViewportY(s, p), x = ViewportX(s, p);
            bool ok = y > 1f / 3f && y < 0.62f && x > 0.05f && x < 0.95f;
            broken |= !ok;
            lines.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} from {1}: viewport ({2:0.000}, {3:0.000}){4}", what,
                                    QuestNames.StationNames[station], x, y, ok ? "" : " (OUTSIDE 0.333-0.620)"));
        }
        Check("DragonChest (Idle at DragonLand)", 8, chestTarget.AimPoint);
        Check("DragonBreath (the mouth at DragonLand)", 8, breathTarget.AimPoint);
        Check("Portcullis' aim point (on its chain)", 9, portcullisTarget.AimPoint);
        // The holding chain (decision 48) in plain view from station 9: the grate's lug, the pulley's top, the drop's top
        // and its foot at the drum all below the HUD's hint strip and inside the picture's width.
        {
            Transform gatehouse = level.stations[9];
            Vector3 pulley = QuestLevelMeshes.ChainPulley;
            float dropX = pulley.x + QuestLevelMeshes.ChainPulleyRadius;
            var chainPoints = new (string name, Vector3 point)[]
            {
                ("lug", QuestLevelMeshes.ChainShackle), ("pulley's top", pulley + Vector3.up * QuestLevelMeshes.PulleyFlange),
                ("drop's top", new Vector3(dropX, pulley.y, QuestLevelMeshes.ChainZ)),
                ("drum", QuestLevelMeshes.ChainDrum + Vector3.up * QuestLevelMeshes.DrumCoilRadius),
            };
            var chainParts = new List<string>();
            bool chainInView = true;
            foreach ((string name, Vector3 point) in chainPoints)
            {
                float vy = ViewportY(gatehouse, point), vx = ViewportX(gatehouse, point);
                chainInView &= vy < BelowHintStrip && vy > 0.05f && vx > 0.05f && vx < 0.95f;
                chainParts.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} ({1:0.000}, {2:0.000})", name, vx, vy));
            }
            broken |= !chainInView;
            lines.Add("the portcullis' holding chain from " + QuestNames.StationNames[9] + ": " + string.Join(", ", chainParts) +
                      (chainInView ? ", all under the hint strip (" + BelowHintStrip.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")"
                                   : " (UNDER THE HUD OR OUT OF THE PICTURE)"));
            // The winch on its bracket above the gate torch (polish, 24 Nov): its lowest part (the bracket's mesh below the
            // wear plate, the drum) clear above the right-hand torch's flame, the break point on the drop between the
            // winch and the pulley. (Its clearance of the pinned dragon is QuestGameplaySelfTest.WinchClear's.)
            {
                Vector3 drum = QuestLevelMeshes.ChainDrum, cut = QuestLevelMeshes.ChainBreak;
                float low = drum.y - QuestLevelMeshes.DrumCoilRadius;
                Transform winch = yardRoom != null ? yardRoom.transform.Find("PortcullisWinch") : null;
                MeshFilter frame = winch != null ? winch.GetComponent<MeshFilter>() : null;
                if (frame != null && frame.sharedMesh != null)
                    foreach (Vector3 v in frame.sharedMesh.vertices)
                    {
                        Vector3 w = winch.TransformPoint(v);
                        if (w.y < drum.y && Mathf.Abs(w.x - drum.x) < 1.5f) low = Mathf.Min(low, w.y);
                    }
                L.Torch torch = L.GateTorches[0];
                foreach (L.Torch t in L.GateTorches) if (Mathf.Abs(t.flame.x - drum.x) < Mathf.Abs(torch.flame.x - drum.x)) torch = t;
                float aboveFlame = low - (torch.flame.y + 0.52f);
                bool winchOk = aboveFlame >= 0.25f && cut.y > drum.y + QuestLevelMeshes.DrumCoilRadius + 0.3f &&
                               cut.y < QuestLevelMeshes.ChainPulley.y - 0.3f && Mathf.Abs(cut.x - (QuestLevelMeshes.ChainPulley.x + QuestLevelMeshes.ChainPulleyRadius)) < 0.01f;
                broken |= !winchOk;
                lines.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "the chain's winch at y {0:0.00} (its lowest part {1:0.00}, {2:0.00} m above the gate torch's flame), the break at y {3:0.00} on the drop to the pulley at {4:0.00}{5}",
                    drum.y, low, aboveFlame, cut.y, QuestLevelMeshes.ChainPulley.y, winchOk ? "" : " (THE WINCH IN THE FLAME OR THE BREAK OFF THE DROP)"));
            }
        }
        Check("FinalCrystal's aim point", 10, finalCrystalTarget.AimPoint);

        // The dive's last 2.0 s (3.0 s dive), estimated with GAMEPLAY's curve (QuestDragonFlight.DiveControls) and
        // the head 4.2 m ahead of the root along the flight: from the back of the circle to the pull-up.
        Transform yardStation = level.stations[8];
        Vector3 c = L.DragonOrbitCentre;
        float a = Mathf.Atan2(L.DragonDiveStart.x - c.x, L.DragonDiveStart.z - c.z);
        Vector3 start = c + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * L.DragonOrbitRadius;
        Vector3 away = PullUp - yardStation.position;
        away.y = 0f;
        away.Normalize();
        Vector3 across = PullUp - start;
        across.y = 0f;
        Vector3 b1 = start + across * 0.2f + Vector3.down * Mathf.Max(0f, start.y - PullUp.y) * 0.6f, b2 = PullUp + away * 7f + Vector3.up * 0.8f;
        Vector3 Bez(float u) => (1 - u) * (1 - u) * (1 - u) * start + 3 * (1 - u) * (1 - u) * u * b1 + 3 * (1 - u) * u * u * b2 + u * u * u * PullUp;
        float worstLow = 1f, worstHigh = 0f;
        int outside = 0;
        for (int i = 0; i <= 20; i++)
        {
            float t = 1f / 3f + (2f / 3f) * i / 20f;
            float u = t * t * (3f - 2f * t);
            Vector3 p = Bez(u), ahead = Bez(Mathf.Min(1f, u + 0.02f)) - p;
            if (i == 20) ahead = PullUp - Bez(0.98f);
            Vector3 head = p + ahead.normalized * 4.2f;
            float y = ViewportY(yardStation, head);
            worstLow = Mathf.Min(worstLow, y);
            worstHigh = Mathf.Max(worstHigh, y);
            if (y <= 1f / 3f || y >= 0.62f) outside++;
        }
        lines.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                "DragonHead in the dive's last 2.0 s (estimate) from Station8_Yard: viewport y {0:0.000} .. {1:0.000}, {2} of 21 samples outside", worstLow, worstHigh, outside));
        // The 7 m rule's rough check: the pull-up's root and the head from the yard's station (QuestDragonCheck bakes the mesh).
        lines.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "DragonPullUp {0} m and its head about {1:0.0} m from Station8_Yard; DragonCrash {2:0.0} m from Station9",
                                Vector3.Distance(PullUp, yardStation.position).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                                Vector3.Distance(headTarget.transform.position, yardStation.position), Vector3.Distance(L.DragonCrash, level.stations[9].position)));
        string report = "[QuestLevel] View rule, Act III (8.3): " + string.Join("; ", lines) + ".";
        if (broken) Debug.LogWarning(report + " THE VIEW RULE IS BROKEN.");
        else Debug.Log(report);

        // Paths 9-12: yaw and pitch between neighbouring poses (at most 10 degrees) and per second (at most 15).
        var pathLines = new List<string>();
        foreach (QuestPath p in level.paths)
        {
            if (p.from < 7 || p.to < 8) continue;
            var poses = new List<Transform> { level.stations[p.from] };
            poses.AddRange(p.waypoints);
            poses.Add(level.stations[p.to]);
            float length = 0f;
            for (int i = 1; i < poses.Count; i++) length += Vector3.Distance(poses[i - 1].position, poses[i].position);
            float worstStep = 0f, worstRate = 0f;
            for (int i = 1; i < poses.Count; i++)
            {
                Vector3 e0 = poses[i - 1].rotation.eulerAngles, e1 = poses[i].rotation.eulerAngles;
                float step = Mathf.Max(Mathf.Abs(Mathf.DeltaAngle(e0.x, e1.x)), Mathf.Abs(Mathf.DeltaAngle(e0.y, e1.y)));
                float seconds = p.seconds * Vector3.Distance(poses[i - 1].position, poses[i].position) / Mathf.Max(length, 0.01f);
                worstStep = Mathf.Max(worstStep, step);
                worstRate = Mathf.Max(worstRate, step / Mathf.Max(seconds, 0.01f));
            }
            pathLines.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "path {0}->{1}: {2:0.0} m in {3} s, largest turn {4:0.0} deg between poses, {5:0.0} deg/s{6}{7}",
                                        p.from, p.to, length, p.seconds, worstStep, worstRate, worstStep > 10.01f || worstRate > 15f ? " (OVER)" : "",
                                        p.to >= 10 ? CaveClearance(level, poses) : ""));
        }
        Debug.Log("[QuestLevel] Paths, Act III (8.3): " + string.Join("; ", pathLines) + ".");

        // Rooms 4-7 together (8.5: at most 130 renderers and 140 000 triangles, the dragon apart) and the yard's and
        // the cave's point lights (8 and 4).
        int renderers = 0;
        long triangles = 0;
        var perRoom = new System.Text.StringBuilder();
        for (int i = 4; i < level.rooms.Length && i < 8; i++)
        {
            int r = 0, lights = 0;
            long t = 0;
            foreach (MeshRenderer mr in level.rooms[i].GetComponentsInChildren<MeshRenderer>(true))
            {
                r++;
                MeshFilter f = mr.GetComponent<MeshFilter>();
                Mesh m = f != null ? f.sharedMesh : null;
                for (int k = 0; m != null && k < m.subMeshCount; k++) t += m.GetIndexCount(k) / 3;
            }
            foreach (Light l in level.rooms[i].GetComponentsInChildren<Light>(true)) if (l.type == LightType.Point) lights++;
            renderers += r;
            triangles += t;
            perRoom.Append(perRoom.Length > 0 ? ", " : "").Append(level.rooms[i].name).Append(' ').Append(r).Append(" renderers / ").Append(t).Append(" triangles / ")
                   .Append(lights).Append(" point lights");
        }
        bool over = renderers > 130 || triangles > 140000;
        string budget = "[QuestLevel] Rooms 4-7 (8.5, the dragon apart): " + renderers + " renderers, " + triangles + " triangles (budget 130 and 140000); " + perRoom + ".";
        if (over) Debug.LogWarning(budget + " OVER THE BUDGET.");
        else Debug.Log(budget);
        VistaChecks(q);
    }
}
