using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;

/// <summary>
/// A grey-box stand-in for the temple: floors, four blocks for the targets, the camera stations and one light
/// per room, at the positions of QUEST-SPEC.md. QuestSceneBuilder uses it when the project has no level part
/// (QuestSceneBuilder.Level.cs), so the gameplay and the effects can be built and tried before the real level
/// exists. It is also the shortest complete example of what a level has to provide: every QuestLevel field is
/// filled here.
///
/// The dragon storyline (QUEST-SPEC-ACTS-2-3.md 8.3): Fill adds, after any level part, grey boxes for whatever
/// the level does not provide yet: rooms 4-7 at their heights, stations 5-11, paths 4-12, every new target and
/// anchor, Act I's length parts, the carries, the acts' lighting, the cave's restored state, and the grey-box
/// dragon under QuestLevel.dragon and smallDragon (QuestGreybox.Dragon.cs). So Problems() passes against the
/// stage table and the parallel builders of Build 1 and 2 find every name of the contract in the scene; LEVEL
/// and FX replace the grey boxes with the real things in their own folders.
/// </summary>
public static partial class QuestGreybox
{
    private const float Eye = 1.62f;

    public static void Build(QuestBuildContext q)
    {
        Transform level = q.levelRoot;
        QuestLevel l = q.level;
        Material stone = ArenaSceneBuilder.Mat("M_Stone"), wood = ArenaSceneBuilder.Mat("M_Wood");

        // ---- rooms: a floor each; the chasm's floor has the 4 m gap from z = 17.5 to 21.5
        Transform hall = ArenaSceneBuilder.Child(QuestNames.RoomHall, level).transform;
        Transform chasm = ArenaSceneBuilder.Child(QuestNames.RoomChasm, level).transform;
        Transform corridor = ArenaSceneBuilder.Child(QuestNames.RoomCorridor, level).transform;
        Transform sanctum = ArenaSceneBuilder.Child(QuestNames.RoomSanctum, level).transform;
        l.rooms = new[] { hall.gameObject, chasm.gameObject, corridor.gameObject, sanctum.gameObject };
        Block("Floor", hall, new Vector3(0f, -0.25f, 4.5f), new Vector3(10f, 0.5f, 15f), stone, ArenaLayers.Floor);
        Block("FloorNear", chasm, new Vector3(0f, -0.25f, 14.75f), new Vector3(14f, 0.5f, 5.5f), stone, ArenaLayers.Floor);
        Block("FloorFar", chasm, new Vector3(0f, -0.25f, 23.75f), new Vector3(14f, 0.5f, 4.5f), stone, ArenaLayers.Floor);
        Block("Floor", corridor, new Vector3(0f, -0.25f, 32f), new Vector3(4.4f, 0.5f, 12f), stone, ArenaLayers.Floor);
        Block("Floor", sanctum, new Vector3(0f, -0.25f, 46f), new Vector3(16f, 0.5f, 16f), stone, ArenaLayers.Floor);

        // ---- light: a faint moon (MoonBeams also sets the shader globals the arena's effect shaders read),
        //      RoomReactions (flames and FlickerLights stay dark until IgniteAll), one warm light per room
        GameObject moonObject = ArenaSceneBuilder.Child("Moon", q.arena.lights);
        moonObject.transform.rotation = Quaternion.Euler(60f, 160f, 0f);
        var moon = moonObject.AddComponent<Light>();
        moon.type = LightType.Directional;
        moon.shadows = LightShadows.Soft;
        var beams = moonObject.AddComponent<MoonBeams>();
        beams.moon = moon;
        beams.assets = q.arena.assets;
        beams.moonIntensity = 0.5f;
        beams.windowRect = new Vector4(1000f, 1000f, 1f, 1f);     // no stained glass here: nothing is "inside a beam"
        beams.particleAmbient = new Color(0.25f, 0.23f, 0.21f);
        RenderSettings.sun = moon;
        var room = ArenaSceneBuilder.Child("RoomReactions", q.arena.systems).AddComponent<RoomReactions>();
        room.moonBeams = beams;
        room.warmGlows = new Renderer[0];
        ArenaSceneBuilder.PointLight("LanternLight", hall, new Vector3(-0.9f, 1.9f, 4.5f), 0xFF9A45, 14f, 11f);
        ArenaSceneBuilder.PointLight("ChasmTorch", chasm, new Vector3(3f, 2.5f, 14f), 0xFF9A45, 9f, 10f);
        ArenaSceneBuilder.PointLight("CorridorTorch", corridor, new Vector3(-1.8f, 2.5f, 28f), 0xFF9A45, 6f, 8f);

        // ---- 1 the lantern on its pedestal, left of the middle
        Block("Pedestal", hall, new Vector3(-0.9f, 0.45f, 4.5f), new Vector3(0.7f, 0.9f, 0.7f), stone, ArenaLayers.Props);
        l.lantern = Target(QuestNames.Lantern, hall, QuestStage.Lantern, new Vector3(-0.9f, 0.9f, 4.5f), Quaternion.identity,
                           new Vector3(0f, 0.65f, 0f), new Vector3(0.8f, 1.3f, 0.8f), ArenaSceneBuilder.Mat("M_Iron"), 0.75f);
        l.lanternFlame = ArenaSceneBuilder.Child(QuestNames.LanternFlame, l.lantern.transform, new Vector3(0f, 0.45f, 0f)).transform;

        // ---- 2 the plank beside the gap, its slot across it, and the plane it moves in
        l.plankSize = new Vector3(1f, 0.14f, 5f);
        var plankStart = new Vector3(-2f, 0.07f, 16.6f);
        var slot = new Vector3(0f, 0.07f, 19.5f);
        l.plank = Target(QuestNames.Plank, chasm, QuestStage.Chasm, plankStart, Quaternion.Euler(0f, 62f, 0f),
                         Vector3.zero, l.plankSize, wood, 1.2f);
        l.plankSlot = ArenaSceneBuilder.Child(QuestNames.PlankSlot, chasm, slot).transform;
        // A vertical plane through the start and the slot: +x runs from the start toward the slot, +y is up.
        Vector3 along = slot - plankStart;
        along.y = 0f;
        l.plankPlane = ArenaSceneBuilder.Child(QuestNames.PlankPlane, chasm, new Vector3(slot.x, 0f, slot.z)).transform;
        l.plankPlane.rotation = Quaternion.LookRotation(Vector3.Cross(along.normalized, Vector3.up), Vector3.up);
        l.plankHover = 1f;
        l.plankPlaneMin = new Vector2(-along.magnitude - 0.8f, 0.35f);
        l.plankPlaneMax = new Vector2(1f, 2.4f);

        // ---- 3 the barrier across the corridor (the effects part replaces its material)
        l.barrierSize = new Vector2(4.4f, 4.6f);
        GameObject barrier = ArenaSceneBuilder.Child(QuestNames.Barrier, corridor, new Vector3(0f, l.barrierSize.y * 0.5f, 32f));
        MeshRenderer wall = ArenaSceneBuilder.Card("Wall", barrier.transform, barrier.transform.position, Quaternion.identity,
                                                   l.barrierSize, ArenaSceneBuilder.Mat("M_FxCardFlat"), ArenaLayers.FX);
        l.barrier = barrier.AddComponent<QuestTarget>();
        l.barrier.stage = QuestStage.Barrier;
        l.barrier.id = QuestNames.Barrier;
        l.barrier.aimPoint = ArenaSceneBuilder.Child(QuestNames.AimPoint, barrier.transform).transform;
        l.barrier.aimRadius = 2.2f;
        l.barrier.flatSize = l.barrierSize;
        l.barrier.visuals = new Renderer[] { wall };

        // ---- 4 the crystal on its dais, a light and a rune ring that only shine once it is restored
        Block("Dais", sanctum, new Vector3(0f, 0.45f, 46f), new Vector3(3f, 0.9f, 3f), ArenaSceneBuilder.Mat("M_Marble"), ArenaLayers.Props);
        l.crystal = Target(QuestNames.Crystal, sanctum, QuestStage.Crystal, new Vector3(0f, 0.9f, 46f), Quaternion.identity,
                           new Vector3(0f, 1.25f, 0f), new Vector3(0.9f, 2.5f, 0.9f), ArenaSceneBuilder.Mat("M_Quartz"), 1.3f);
        l.crystalCore = ArenaSceneBuilder.Child(QuestNames.CrystalCore, l.crystal.transform, new Vector3(0f, 1.25f, 0f)).transform;
        Light glow = ArenaSceneBuilder.PointLight("CrystalLight", sanctum, new Vector3(0f, 2.6f, 45.2f), 0x9FFFE8, 30f, 16f, 0f);
        l.restoredLights = new[] { glow };
        MeshRenderer runes = ArenaSceneBuilder.Card("DaisRunes", sanctum, new Vector3(0f, 0.02f, 46f), Quaternion.identity,
                                                    new Vector2(9f, 9f), ArenaSceneBuilder.Mat("M_FxMoonwellRunes"), ArenaLayers.FloorDecal, true);
        l.restoredGlows = new Renderer[] { runes };

        // ---- camera stations (poses of the CameraRig) and the ways between them
        Transform stations = ArenaSceneBuilder.Child(QuestNames.Stations, level).transform;
        l.stations = new[]
        {
            Station(QuestNames.StationEntrance, stations, new Vector3(0f, Eye, 0f), 3f),
            Station(QuestNames.StationChasm, stations, new Vector3(0f, Eye, 12.8f), 8f),
            Station(QuestNames.StationBarrier, stations, new Vector3(0f, Eye, 26.5f), 1f),
            Station(QuestNames.StationSanctum, stations, new Vector3(0f, Eye, 39.5f), -4f),
            Station(QuestNames.StationVictory, stations, new Vector3(0f, Eye, 41.5f), -6f),
        };
        // Over the bridge the eye is a plank's thickness higher.
        Transform onto = Station("Path1_OntoBridge", stations, new Vector3(0f, Eye + 0.14f, 17.5f), 6f);
        Transform off = Station("Path1_OffBridge", stations, new Vector3(0f, Eye + 0.14f, 21.5f), 3f);
        l.paths = new[]
        {
            new QuestPath { seconds = 5.5f, from = 0, to = 1 },
            new QuestPath { seconds = 6.5f, from = 1, to = 2, waypoints = new[] { onto, off } },
            new QuestPath { seconds = 5.5f, from = 2, to = 3 },
            new QuestPath { seconds = 6f, from = 3, to = 4, footsteps = QuestFootsteps.None },
        };
        l.lantern.rimPower = 5f; l.lantern.rimStrength = 0.6f;
        l.plank.rimPower = 2.5f; l.plank.rimStrength = 0.1f;
        l.crystal.rimPower = 3.5f; l.crystal.rimStrength = 0.2f;
        l.targets = new[] { l.lantern, l.plank, l.barrier, l.crystal };

        // ---- ambient light and fog of the three lighting states
        l.ambientDark = Ambient(0x070A12, 0x05070C, 0x040404, 0x04060A, 0.050f);
        l.ambientLit = Ambient(0x1A1D2A, 0x16130F, 0x0E0B09, 0x0C0D12, 0.028f);
        l.ambientRestored = Ambient(0x2A4048, 0x1C2A2C, 0x10100E, 0x12202A, 0.020f);
    }

    public static QuestAmbient Ambient(int sky, int equator, int ground, int fog, float fogDensity)
    {
        return new QuestAmbient
        {
            sky = ArenaEditorUtil.Hex(sky), equator = ArenaEditorUtil.Hex(equator), ground = ArenaEditorUtil.Hex(ground),
            fog = ArenaEditorUtil.Hex(fog), fogDensity = fogDensity,
        };
    }

    /// <summary>A pose for the CameraRig: position at eye height, looking along +z, pitched down by 'pitch' degrees.</summary>
    public static Transform Station(string name, Transform parent, Vector3 position, float pitch)
    {
        Transform t = ArenaSceneBuilder.Child(name, parent, position).transform;
        t.rotation = Quaternion.Euler(pitch, 0f, 0f);
        return t;
    }

    internal static MeshRenderer Block(string name, Transform parent, Vector3 centre, Vector3 size, Material material, int layer)
    {
        MeshRenderer r = ArenaSceneBuilder.MeshObject(name, parent, Resources.GetBuiltinResource<Mesh>("Cube.fbx"), layer, ShadowCastingMode.On, material);
        r.transform.position = centre;
        r.transform.localScale = size;
        return r;
    }

    /// <summary>
    /// A target made of one block: the QuestTarget object at 'position' (its origin is the bottom middle), the
    /// visual block, an overlay copy for highlights (Arena/EnergyOverlay, disabled) and the aim point.
    /// </summary>
    private static QuestTarget Target(string id, Transform parent, QuestStage stage, Vector3 position, Quaternion rotation,
                                      Vector3 blockCentre, Vector3 blockSize, Material material, float aimRadius)
    {
        GameObject root = ArenaSceneBuilder.Child(id, parent, position, ArenaLayers.Props);
        root.transform.rotation = rotation;
        MeshRenderer visual = Block("Visual", root.transform, Vector3.zero, blockSize, material, ArenaLayers.Props);
        visual.transform.localPosition = blockCentre;
        visual.transform.localRotation = Quaternion.identity;
        MeshRenderer overlay = Block("Overlay", root.transform, Vector3.zero, blockSize, ArenaSceneBuilder.Mat("M_EnergyOverlay"), ArenaLayers.FX);
        overlay.transform.localPosition = blockCentre;
        overlay.transform.localRotation = Quaternion.identity;
        overlay.shadowCastingMode = ShadowCastingMode.Off;
        overlay.receiveShadows = false;
        overlay.enabled = false;

        var target = root.AddComponent<QuestTarget>();
        target.stage = stage;
        target.id = id;
        target.aimPoint = ArenaSceneBuilder.Child(QuestNames.AimPoint, root.transform, blockCentre).transform;
        target.aimRadius = aimRadius;
        target.visuals = new Renderer[] { visual };
        target.overlays = new Renderer[] { overlay };
        return target;
    }
}
