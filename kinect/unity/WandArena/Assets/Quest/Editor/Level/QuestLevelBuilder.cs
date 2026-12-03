using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using WandArena;
using WandQuest;
using L = QuestLevelLayout;

/// <summary>
/// Puts the temple into the quest's scene (called by QuestSceneBuilder through QuestSceneBuilder.Level.cs)
/// and fills every field of QuestLevel, the directory the gameplay and the effects read.
///
/// This file: the order of the build, the camera stations, the three states of ambient light and fog, and the
/// scripts that serve the whole level. QuestLevelBuilder.Rooms.cs builds the four rooms (stone, props, flames),
/// QuestLevelBuilder.Story.cs the dragon storyline's parts of Act I by length (the code door, the breach and
/// its patch, the young dragon's points and its fireball target, the view rule's check),
/// QuestLevelBuilder.Parts.cs holds the small helpers they share. Every light, halo, moonbeam, dust cloud and
/// fog bank is made by QuestLevelLighting, after the rooms.
/// Positions come from QuestLevelLayout, meshes from QuestLevelMeshes, materials from QuestLevelMaterials.
/// </summary>
public static partial class QuestLevelBuilder
{
    // What the rooms collect for the level-wide scripts.
    private static readonly List<Renderer> WarmGlows = new List<Renderer>();     // halos and washes: RoomReactions dims them with the flames
    private static readonly List<Transform> Billboards = new List<Transform>();  // cards that must keep facing the camera
    private static GameObject hallRoom;                                           // the render check at the corridor's station switches it

    public static void Build(QuestBuildContext q)
    {
        WarmGlows.Clear();
        Billboards.Clear();
        QuestLevel level = q.level;

        // There is no sky: what is not lit is black.
        q.arena.mainCamera.backgroundColor = ArenaEditorUtil.Hex(0x030407);
        // The quest's own renderer: the arena's plus ambient occlusion (see QuestLevelRenderer).
        q.arena.mainCamera.GetUniversalAdditionalCameraData().SetRenderer(QuestLevelRenderer.Slot);
        MoonBeams beams = QuestLevelLighting.Moon(q);

        Transform hall = ArenaSceneBuilder.Child(QuestNames.RoomHall, q.levelRoot).transform;
        Transform chasm = ArenaSceneBuilder.Child(QuestNames.RoomChasm, q.levelRoot).transform;
        Transform corridor = ArenaSceneBuilder.Child(QuestNames.RoomCorridor, q.levelRoot).transform;
        Transform sanctum = ArenaSceneBuilder.Child(QuestNames.RoomSanctum, q.levelRoot).transform;
        level.rooms = new[] { hall.gameObject, chasm.gameObject, corridor.gameObject, sanctum.gameObject };
        hallRoom = hall.gameObject;
        Hall(level, hall);
        Chasm(level, chasm);
        Corridor(level, corridor);
        Sanctum(level, sanctum);
        // The dragon storyline's parts of Act I, by length: the code door, the breach and its patch, the young
        // dragon's points and the fireball (QuestLevelBuilder.Story.cs).
        StoryParts(hall, corridor);
        // Acts II and III's rooms (QuestLevelBuilder.Act2.cs, .Act3.cs: partial methods, nothing happens while one is missing).
        Act2Rooms(q);
        Act3Rooms(q);
        // Light and air, once the rooms stand. This also sets level.restoredLights and adds to restoredGlows.
        QuestLevelLighting.Build(q, WarmGlows, Billboards);

        Stations(q);
        Act2Stations(q);
        Act3Stations(q);
        Ambient(level);
        Act2Ambient(level);
        Act3Ambient(level);
        Targets(level);
        StoryLists(level);
        Act2Lists(level);
        Act3Lists(level);

        // The flames and warm lights stay dark until the effects call RoomReactions.IgniteAll (the Ignite spell).
        // Not handed to the arena's bootstrap (q.arena.room stays empty), which would light them at the start.
        var reactions = ArenaSceneBuilder.Child("RoomReactions", q.arena.systems).AddComponent<RoomReactions>();
        reactions.moonBeams = beams;
        reactions.warmGlows = WarmGlows.ToArray();
        reactions.idleSway = new Transform[0];

        var billboards = q.levelRoot.gameObject.AddComponent<QuestBillboards>();
        billboards.viewCamera = q.arena.mainCamera.transform;
        billboards.cards = Billboards.ToArray();

        Tour(q);
        LogBudget(level, q.levelRoot);
        ViewRule(q);
        Act2Checks(q);
        Act3Checks(q);
        // The castle seen from outside for the title screen, built inactive (QuestLevelBuilder.Castle.cs).
        Castle(q);
    }

    // Acts II and III (QUEST-SPEC-ACTS-2-3.md 8.3), each in its own files (QuestLevelBuilder.Act2.cs, .Act3.cs).
    // Partial methods: a call to one that has no body yet is left out by the compiler.
    static partial void Act2Rooms(QuestBuildContext q);
    static partial void Act3Rooms(QuestBuildContext q);
    static partial void Act2Stations(QuestBuildContext q);
    static partial void Act3Stations(QuestBuildContext q);
    static partial void Act2Ambient(QuestLevel level);
    static partial void Act3Ambient(QuestLevel level);
    static partial void Act2Lists(QuestLevel level);
    static partial void Act3Lists(QuestLevel level);
    static partial void Act2Shots(List<QuestTourShot> shots, QuestLevelTour tour);
    static partial void Act3Shots(List<QuestTourShot> shots, QuestLevelTour tour);
    static partial void Act2Checks(QuestBuildContext q);
    static partial void Act3Checks(QuestBuildContext q);

    /// <summary>
    /// Room 'index' of the level (4-7: Acts II and III), made, with every room before it that is still missing,
    /// as an empty child of the level, so QuestLevel.rooms keeps the order of QuestNames.Rooms.
    /// </summary>
    private static Transform RoomAt(QuestBuildContext q, int index)
    {
        var rooms = new List<GameObject>(q.level.rooms);
        while (rooms.Count <= index) rooms.Add(ArenaSceneBuilder.Child(QuestNames.Rooms[rooms.Count], q.levelRoot));
        q.level.rooms = rooms.ToArray();
        return rooms[index].transform;
    }

    // The light budget of a room and of the level (see QuestLevelLighting): Forward+ pays for a point light
    // wherever it reaches on screen, so the far-reaching ones are counted separately.
    // (Raised from 8 and 24 in the polish round: measured at 170-200 fps with 24 lights, and the three new
    // ones are short-range: the pit's rim glow, the cave's back light, the corridor's two near torches.)
    private const int MaxLightsPerRoom = 9, MaxLightsInLevel = 28, MaxFarLightsPerRoom = 3;
    private const float FarLightRange = 10f;

    /// <summary>
    /// What the temple costs: renderers and triangles of the whole level, and per room the point lights that
    /// are switched on (with how many reach farther than 10 m). The effects' own lights (the barrier's, the
    /// wand's) are not under the level and not counted. A room over its budget is reported as a warning.
    /// </summary>
    private static void LogBudget(QuestLevel level, Transform levelRoot)
    {
        int renderers = 0;
        long triangles = 0;
        foreach (MeshRenderer renderer in levelRoot.GetComponentsInChildren<MeshRenderer>(true))
        {
            renderers++;
            var filter = renderer.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            for (int i = 0; mesh != null && i < mesh.subMeshCount; i++) triangles += mesh.GetIndexCount(i) / 3;
        }

        int total = 0;
        bool over = false;
        var perRoom = new System.Text.StringBuilder();
        foreach (GameObject room in level.rooms)
        {
            int lights = 0, far = 0, dust = 0;
            foreach (Light light in room.GetComponentsInChildren<Light>(true))
            {
                if (light.type != LightType.Point || !light.enabled) continue;
                lights++;
                if (light.range > FarLightRange) far++;
            }
            foreach (ParticleSystem system in room.GetComponentsInChildren<ParticleSystem>(true)) dust += system.main.maxParticles;
            total += lights;
            over |= lights > MaxLightsPerRoom || far > MaxFarLightsPerRoom;
            perRoom.Append(perRoom.Length > 0 ? ", " : "").Append(room.name).Append(' ').Append(lights).Append(" (").Append(far)
                   .Append(" far, ").Append(dust).Append(" particles)");
        }
        // The cap holds for each group of rooms that can be on at once (QUEST-SPEC-ACTS-2-3.md 8.3, 8.5; QuestLevelBuilder.Act2.cs).
        over |= LightGroups(level, total, out string groups);
        string report = "[QuestLevel] Built the temple: " + renderers + " mesh renderers, " + triangles + " triangles (every overlay and restored glow counted). " +
                        "Enabled point lights per room: " + perRoom + "; " + groups + " (budget " + MaxLightsPerRoom + " per room, " +
                        MaxFarLightsPerRoom + " of them over " + FarLightRange + " m, " + MaxLightsInLevel + " in each group of rooms that are on together).";
        if (over) Debug.LogWarning(report + " OVER THE LIGHT BUDGET.");
        else Debug.Log(report);

        // The parts that only some lengths show (counted above as well): what each adds where it shows.
        var parts = new System.Text.StringBuilder();
        foreach (QuestLengthPart p in level.lengthParts)
        {
            if (p.part == null) continue;
            int partRenderers = 0, partLights = 0;
            long partTriangles = 0;
            foreach (MeshRenderer renderer in p.part.GetComponentsInChildren<MeshRenderer>(true))
            {
                partRenderers++;
                var filter = renderer.GetComponent<MeshFilter>();
                Mesh mesh = filter != null ? filter.sharedMesh : null;
                for (int i = 0; mesh != null && i < mesh.subMeshCount; i++) partTriangles += mesh.GetIndexCount(i) / 3;
            }
            foreach (Light light in p.part.GetComponentsInChildren<Light>(true)) if (light.enabled) partLights++;
            parts.Append(parts.Length > 0 ? "; " : "").Append(p.part.name).Append(p.withStage ? " (with " : " (without ").Append(p.stage).Append(") ")
                 .Append(partRenderers).Append(" renderers, ").Append(partTriangles).Append(" triangles, ").Append(partLights).Append(" lights");
        }
        Debug.Log("[QuestLevel] Parts by length (8.3): " + parts + ". Short shows none of the 'with' parts; its lights stay Act I's.");
    }

    // ------------------------------------------------------------------ camera stations and the ways between

    private static void Stations(QuestBuildContext q)
    {
        Transform parent = ArenaSceneBuilder.Child(QuestNames.Stations, q.levelRoot).transform;
        string[] names =
        {
            QuestNames.StationEntrance, QuestNames.StationChasm, QuestNames.StationBarrier, QuestNames.StationSanctum, QuestNames.StationVictory,
            QuestNames.StationHallDoor, QuestNames.StationCorridor,
        };
        var stations = new Transform[names.Length];
        for (int i = 0; i < names.Length; i++) stations[i] = QuestGreybox.Station(names[i], parent, L.StationPosition[i], L.StationPitch[i]);
        q.level.stations = stations;

        // Over the bridge the eye is a plank's thickness higher, and the player looks down: the walk across
        // is the one moment the depth of the pit is in the picture.
        float onPlank = L.Eye + L.PlankSize.y;
        Transform onto = QuestGreybox.Station("Path1_OntoBridge", parent, new Vector3(0f, onPlank, L.GapNearZ), 14f);
        Transform middle = QuestGreybox.Station("Path1_MidBridge", parent, new Vector3(0f, onPlank, (L.GapNearZ + L.GapFarZ) * 0.5f), 16f);
        Transform off = QuestGreybox.Station("Path1_OffBridge", parent, new Vector3(0f, onPlank, L.GapFarZ), 5f);
        // The walk to the code door, past the lantern on its right (path 4).
        Transform pastLantern = QuestGreybox.Station("Path4_PastTheLantern", parent, L.Path4PastTheLantern.at, L.Path4PastTheLantern.pitch);
        pastLantern.rotation = Quaternion.Euler(L.Path4PastTheLantern.pitch, L.Path4PastTheLantern.yaw, 0f);
        // The walk round the young dragon's heap to the sanctum (path 7).
        var round = new Transform[L.Path7.Length];
        for (int i = 0; i < round.Length; i++)
        {
            round[i] = QuestGreybox.Station("Path7_RoundTheHeap" + (i + 1), parent, L.Path7[i].at, L.Path7[i].pitch);
            round[i].rotation = Quaternion.Euler(L.Path7[i].pitch, L.Path7[i].yaw, 0f);
        }
        // Act I's paths lead from station n to n + 1; the last is the victory's push-in, which is silent. Then the
        // storyline's in Act I (medium and full): 4 to the code door, 5 through it to the chasm, 6 past the broken
        // barrier into the corridor, 7 from the young dragon's corridor to the sanctum. (Stations 7-11 and paths
        // 8-12 are grey boxes from QuestGreybox until LEVEL builds Acts II and III.)
        q.level.paths = new[]
        {
            new QuestPath { seconds = L.PathSeconds[0], from = 0, to = 1 },
            new QuestPath { seconds = L.PathSeconds[1], from = 1, to = 2, waypoints = new[] { onto, middle, off } },
            new QuestPath { seconds = L.PathSeconds[2], from = 2, to = 3 },
            new QuestPath { seconds = L.PathSeconds[3], from = 3, to = 4, footsteps = QuestFootsteps.None },
            new QuestPath { seconds = L.StoryPathSeconds[0], from = 0, to = 5, waypoints = new[] { pastLantern } },
            new QuestPath { seconds = L.StoryPathSeconds[1], from = 5, to = 1 },
            new QuestPath { seconds = L.StoryPathSeconds[2], from = 2, to = 6 },
            new QuestPath { seconds = L.StoryPathSeconds[3], from = 6, to = 3, waypoints = round },
        };
    }

    /// <summary>
    /// Act I's four targets in the level's list, and how each shows the aim highlight on its overlay
    /// (QuestTargetGlow): how tight the rim is (higher = a thinner outline, so the target keeps its own shading
    /// inside it; the lantern is all thin bars and slanted faces and needs the tightest) and how strong. The
    /// overlay's rim lights whole faces seen at a flat angle: the plank's top would turn pale, so its highlight is
    /// drawn as an outline by QuestPlankAura and the overlay only adds a breath; the faceted crystal's is soft too,
    /// at full strength the dull crystal would look already restored. The barrier is flat: a cast's point is where
    /// the pointer's ray meets the wall.
    /// </summary>
    private static void Targets(QuestLevel level)
    {
        Rim(level.lantern, 5f, 0.6f);
        Rim(level.plank, 2.5f, 0.1f);
        Rim(level.barrier, 2.5f, 1f);
        Rim(level.crystal, 3.5f, 0.2f);
        level.barrier.flatSize = level.barrierSize;
        level.targets = new[] { level.lantern, level.plank, level.barrier, level.crystal, hallDoor, fireball };
    }

    private static void Rim(QuestTarget target, float power, float strength)
    {
        target.rimPower = power;
        target.rimStrength = strength;
    }

    // ------------------------------------------------------------------ ambient light and fog

    /// <summary>
    /// The three lighting states the effects blend between (QuestLevel.ApplyLighting):
    /// sky, equator, ground, fog colour, fog density (exponential squared).
    ///  - dark: almost nothing; what is not in the moonbeam is a silhouette.
    ///  - lit: little ambient light, cool (the moon's), and less from the sides than from above, so what the
    ///    fire does not reach stays in shadow and that shadow is blue against the orange. The fog is a dim cool
    ///    blue-grey, not black: a wall 20 m away is half sunk in haze and the next room shows as a cold shape
    ///    behind the warm one.
    ///  - restored: a touch of teal in the air. The crystal's lamp does the lighting, not the ambient light.
    /// </summary>
    private static void Ambient(QuestLevel level)
    {
        level.ambientDark = QuestGreybox.Ambient(0x070A12, 0x05070C, 0x040404, 0x04060A, 0.050f);
        level.ambientLit = QuestGreybox.Ambient(0x1A2236, 0x10131C, 0x0D0B09, 0x141B28, 0.040f);
        level.ambientRestored = QuestGreybox.Ambient(0x172830, 0x0E1719, 0x0C0C0B, 0x0E2A30, 0.026f);
    }

    // ------------------------------------------------------------------ the developer's tour

    /// <summary>The views of QuestLevelTour (player switch -quest-level-tour): every station in every lighting state.</summary>
    private static void Tour(QuestBuildContext q)
    {
        var tour = q.levelRoot.gameObject.AddComponent<QuestLevelTour>();
        tour.cameraRig = q.arena.cameraRig;
        tour.level = q.level;
        tour.gameObjects = new[] { q.gameplayRoot.gameObject, q.fxRoot.gameObject };

        QuestTourShot At(string name, int station) =>
            new QuestTourShot { name = name, position = L.StationPosition[station], pitch = L.StationPitch[station] };
        QuestTourShot Between(string name, float y, float z, float pitch) =>
            new QuestTourShot { name = name, position = new Vector3(0f, y, z), pitch = pitch };

        QuestTourShot dark = At("hall-dark", 0);
        dark.lit = false;
        dark.lastRoom = 2;
        QuestTourShot hall = At("hall-lit", 0);
        hall.lastRoom = 2;
        QuestTourShot bridge = Between("chasm-bridge", L.Eye + L.PlankSize.y, 18.2f, 14f);
        bridge.plankPlaced = true;
        QuestTourShot lookDown = Between("chasm-lookdown", L.Eye + L.PlankSize.y, (L.GapNearZ + L.GapFarZ) * 0.5f, 16f);
        lookDown.plankPlaced = true;
        // From the chasm station, turned to the right and down: into the bay of the pit beside the promontory.
        var bay = new QuestTourShot { name = "chasm-bay", position = L.StationPosition[1], pitch = 28f, yaw = 32f };
        QuestTourShot farLedge = Between("chasm-far-ledge", L.Eye, 22.6f, 2f);
        farLedge.plankPlaced = true;
        QuestTourShot past = Between("corridor-open", L.Eye, 33.2f, 0f);
        past.plankPlaced = past.barrierGone = true;
        QuestTourShot dim = At("sanctum-dim", 3);
        dim.plankPlaced = dim.barrierGone = true;
        QuestTourShot restored = At("sanctum-restored", 3);
        restored.plankPlaced = restored.barrierGone = restored.restored = true;
        QuestTourShot victory = At("victory", 4);
        victory.plankPlaced = victory.barrierGone = victory.restored = true;

        QuestTourShot entering = Between("sanctum-entrance", L.Eye, 37f, -2f);
        entering.plankPlaced = entering.barrierGone = true;

        var shots = new List<QuestTourShot>
        {
            dark, hall, Between("hall-walk", L.Eye, 6.5f, 5f), Between("hall-doorway", L.Eye, 10.8f, 7f), At("chasm", 1), bay, bridge, lookDown,
            farLedge, Between("corridor-foreground", L.Eye, 24.4f, 0f), At("barrier", 2), past, entering, dim, restored, victory,
        };
        shots.AddRange(StoryShots(At, Between));
        Act2Shots(shots, tour);
        Act3Shots(shots, tour);
        tour.shots = shots.ToArray();

        // What the storyline's views need (QuestLevelTour.ApplyStory and the render checks).
        tour.table = q.spells;
        tour.doorLeaves = DoorLeaves.ToArray();
        tour.codeCards = CodeCards.ToArray();
        tour.codeShownMaterials = new Material[CodeCards.Count];
        for (int i = 0; i < CodeCards.Count; i++) tour.codeShownMaterials[i] = Own("M_QCodeTour" + (i + 1));
        tour.viewCamera = q.arena.mainCamera;
        tour.occlusion = QuestLevelRenderer.Occlusion();
    }

    /// <summary>
    /// The tour's views of the storyline's parts of Act I (QUEST-SPEC-ACTS-2-3.md 8.3), after Act I's sixteen, so
    /// those keep their numbers: the code door shut with its numerals and open; the corridor from its new
    /// station in short (with the render check that nothing of the breach shows through the patch) and in medium
    /// (with the check that the hall, switched off there, cannot be seen); the young dragon on its heap in Idle,
    /// at Land's touchdown and at TakeOff's push-off; the walk round the heap and the view up the shaft.
    /// </summary>
    private static List<QuestTourShot> StoryShots(System.Func<string, int, QuestTourShot> at, System.Func<string, float, float, float, QuestTourShot> between)
    {
        QuestTourShot Story(QuestTourShot shot, QuestLength length = QuestLength.Medium)
        {
            shot.length = length;
            shot.plankPlaced = shot.barrierGone = shot.position.z > L.ChasmStartZ;
            return shot;
        }
        QuestTourShot door = Story(at("hall-door-code", 5));
        door.codeShown = true;
        door.lastRoom = 2;
        QuestTourShot open = Story(at("hall-door-open", 5));
        open.doorOpen = 1f;
        open.lastRoom = 2;

        // Short: the breach (everything above the vault) is switched on with the heap and its dust off.
        GameObject[] breachOnly = { dragonShaft, shaftBelow };
        QuestTourShot shortStation = Story(at("corridor-station-short", 6), QuestLength.Short);
        shortStation.renderCheck = breachOnly;
        QuestTourShot shortOpen = Story(between("corridor-open-short", L.Eye, 33.2f, 0f), QuestLength.Short);
        shortOpen.renderCheck = breachOnly;
        QuestTourShot shortBarrier = Story(at("barrier-short", 2), QuestLength.Short);
        shortBarrier.plankPlaced = true;
        shortBarrier.renderCheck = breachOnly;

        QuestTourShot shaft = Story(at("corridor-shaft", 6));
        shaft.renderCheck = new[] { hallRoom };             // medium switches the hall off at this station
        QuestTourShot dragon = Story(at("corridor-dragon", 6));
        dragon.dragonClip = "Idle";
        dragon.dragonTime = 0.3f;
        dragon.fireball = true;
        QuestStageEntry row = System.Array.Find(QuestStageRows.Stages(), r => r.stage == QuestStage.CorridorDragon);
        QuestTourShot land = Story(at("corridor-dragon-land", 6));
        land.dragonClip = "Land";
        land.dragonTime = row.dragon.landTouchdownAt / ClipLength("Land");
        QuestTourShot takeOff = Story(at("corridor-dragon-takeoff", 6));
        takeOff.dragonClip = "TakeOff";
        takeOff.dragonTime = row.dragon.takeOffAirborneAt / ClipLength("TakeOff");

        // The check's control: the heap and its dust switched off in plain view must change the picture.
        QuestTourShot control = Story(at("render-check-control", 6));
        control.renderCheck = new[] { shaftBelow };
        control.expectSeen = true;
        // The chasm's station with the door's leaves wide open behind it: they stay out of the picture.
        QuestTourShot chasmOpen = Story(at("chasm-door-open", 1));
        chasmOpen.doorOpen = 1f;
        chasmOpen.plankPlaced = chasmOpen.barrierGone = false;
        chasmOpen.lastRoom = 2;

        QuestTourShot walk = Story(new QuestTourShot { name = "corridor-heap-walk", position = L.Path7[1].at, pitch = L.Path7[1].pitch, yaw = L.Path7[1].yaw });
        QuestTourShot up = Story(new QuestTourShot { name = "corridor-shaft-up", position = new Vector3(-0.7f, L.Eye, 33.0f), pitch = -38f, yaw = 6f });
        return new List<QuestTourShot> { door, open, chasmOpen, shortStation, shortOpen, shortBarrier, shaft, control, dragon, land, takeOff, walk, up };
    }

    /// <summary>A contract clip's length (QuestStageRows.ClipNames / ClipLengths).</summary>
    private static float ClipLength(string clip)
    {
        int i = System.Array.IndexOf(QuestStageRows.ClipNames, clip);
        return i >= 0 ? QuestStageRows.ClipLengths[i] : 1f;
    }
}
