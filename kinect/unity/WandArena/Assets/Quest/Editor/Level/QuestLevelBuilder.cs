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
/// QuestLevelBuilder.Parts.cs holds the small helpers they share. Every light, halo, moonbeam, dust cloud and
/// fog bank is made by QuestLevelLighting, after the rooms.
/// Positions come from QuestLevelLayout, meshes from QuestLevelMeshes, materials from QuestLevelMaterials.
/// </summary>
public static partial class QuestLevelBuilder
{
    // What the rooms collect for the level-wide scripts.
    private static readonly List<Renderer> WarmGlows = new List<Renderer>();     // halos and washes: RoomReactions dims them with the flames
    private static readonly List<Transform> Billboards = new List<Transform>();  // cards that must keep facing the camera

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
        Hall(level, hall);
        Chasm(level, chasm);
        Corridor(level, corridor);
        Sanctum(level, sanctum);
        // Light and air, once the rooms stand. This also sets level.restoredLights and adds to restoredGlows.
        QuestLevelLighting.Build(q, WarmGlows, Billboards);

        Stations(q);
        Ambient(level);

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
        over |= total > MaxLightsInLevel;
        string report = "[QuestLevel] Built the temple: " + renderers + " mesh renderers, " + triangles + " triangles (every overlay and restored glow counted). " +
                        "Enabled point lights per room: " + perRoom + "; " + total + " in the level (budget " + MaxLightsPerRoom + " per room, " +
                        MaxFarLightsPerRoom + " of them over " + FarLightRange + " m, " + MaxLightsInLevel + " in the level).";
        if (over) Debug.LogWarning(report + " OVER THE LIGHT BUDGET.");
        else Debug.Log(report);
    }

    // ------------------------------------------------------------------ camera stations and the ways between

    private static void Stations(QuestBuildContext q)
    {
        Transform parent = ArenaSceneBuilder.Child(QuestNames.Stations, q.levelRoot).transform;
        string[] names =
        {
            QuestNames.StationEntrance, QuestNames.StationChasm, QuestNames.StationBarrier, QuestNames.StationSanctum, QuestNames.StationVictory,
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
        q.level.paths = new[]
        {
            new QuestPath { seconds = L.PathSeconds[0] },
            new QuestPath { seconds = L.PathSeconds[1], waypoints = new[] { onto, middle, off } },
            new QuestPath { seconds = L.PathSeconds[2] },
            new QuestPath { seconds = L.PathSeconds[3] },
        };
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

        tour.shots = new[]
        {
            dark, hall, Between("hall-walk", L.Eye, 6.5f, 5f), Between("hall-doorway", L.Eye, 10.8f, 7f), At("chasm", 1), bay, bridge, lookDown,
            farLedge, Between("corridor-foreground", L.Eye, 24.4f, 0f), At("barrier", 2), past, entering, dim, restored, victory,
        };
    }
}
