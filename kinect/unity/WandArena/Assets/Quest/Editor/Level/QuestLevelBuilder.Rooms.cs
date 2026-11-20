using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;
using L = QuestLevelLayout;

// The four rooms: stone, props, flames and the three things the wand works on. Each room object holds
// everything that belongs to it: the gameplay switches whole rooms off while they are still far ahead
// (QuestLevel.ShowRoomsUpTo). Lights, halos, moonbeams and dust are added afterwards by QuestLevelLighting.
// A room's architecture is a handful of big meshes, one per material (QuestLevelMeshes): few draw calls.
// Only what stands in one of the moon's three pools casts shadows.
public static partial class QuestLevelBuilder
{
    // ------------------------------------------------------------------ Room0_Hall: the lantern

    private static void Hall(QuestLevel level, Transform room)
    {
        Swaying.Clear();
        Part("Floor", room, "QHallFloor", ArenaLayers.Floor, false, Own("M_QFlag"), Own("M_QBlocks"), Own("M_QBronze"));
        Part("Stone", room, "QHallStone", ArenaLayers.Architecture, false, Own("M_QBlocks"));
        Part("Beams", room, "QHallWood", ArenaLayers.Architecture, false, Own("M_QPlank"));
        Part("Torches", room, "QHallTorches", ArenaLayers.Props, false, Arena("M_Iron"));
        Flames(room, "QHallFlames");

        // The lantern on its plinth, left of the middle so the wand (lower right) does not cover it.
        var pedestalFoot = new Vector3(L.Lantern.x, 0f, L.Lantern.z);
        Part("Pedestal", room, "QPedestal", ArenaLayers.Props, true, Own("M_QBlocks"), Own("M_QBronze")).transform.position = pedestalFoot;
        level.lantern = Target(QuestNames.Lantern, room, QuestStage.Lantern, L.Lantern, Quaternion.identity, L.LanternAim, 0.75f,
                               "QLantern", Arena("M_Iron"), Own("M_QBronze"));
        level.lanternFlame = ArenaSceneBuilder.Child(QuestNames.LanternFlame, level.lantern.transform, L.LanternFlame).transform;

        // A banner on the end wall each side of the doorway.
        for (int side = -1; side <= 1; side += 2)
        {
            MeshRenderer banner = Part("Banner", room, "QBanner", ArenaLayers.Props, false, Arena("M_ClothDark"), Own("M_QBronze"));
            banner.transform.position = new Vector3(side * L.BannerX, L.BannerTop, L.HallEndZ - 0.13f);
            Sway(banner.transform, 1.1f, 7.5f + side);
        }

        // Dressing: a statue in the right aisle, a crate with a vase, two jars by the left pillar.
        ArenaSceneBuilder.Model("gothic_statue", room, L.HallStatue, 205f, 2.9f, Arena("M_Statue"), ArenaLayers.Architecture, ShadowCastingMode.Off);
        GameObject crate = ArenaSceneBuilder.Model("wooden_crate_01", room, new Vector3(2.7f, 0f, 5.3f), 20f, 0.55f, Arena("M_Crate"), ArenaLayers.Props, ShadowCastingMode.Off);
        ArenaSceneBuilder.Model("antique_ceramic_vase_01", crate.transform, new Vector3(-0.05f, 0.55f, 0f), 0f, 0.42f, Arena("M_Vase"), ArenaLayers.Props, ShadowCastingMode.Off);
        ArenaSceneBuilder.Model("antique_ceramic_vase_01", room, new Vector3(-2.6f, 0f, 6.3f), 40f, 0.52f, Arena("M_Vase"), ArenaLayers.Props, ShadowCastingMode.Off);
        ArenaSceneBuilder.Model("antique_ceramic_vase_01", room, new Vector3(-2.2f, 0f, 6.75f), 150f, 0.36f, Arena("M_Vase"), ArenaLayers.Props, ShadowCastingMode.Off);

        // The floor's creases are baked into its vertex colours; only the loose things need a blob.
        Blob(room, new Vector3(2.7f, 0f, 5.3f), 1.1f);
        Blob(room, L.HallStatue, 1.7f);
    }

    // ------------------------------------------------------------------ Room1_Chasm: the plank

    private static void Chasm(QuestLevel level, Transform room)
    {
        Part("Rock", room, "QChasmRock", ArenaLayers.Architecture, false, Own("M_QRock"));
        Part("Stone", room, "QChasmStone", ArenaLayers.Architecture, false, Own("M_QBlocks"));
        Part("GlowCrystals", room, "QGlowCrystals", ArenaLayers.Props, false, Own("M_QGlowCrystal"));
        Part("Posts", room, "QChasmPosts", ArenaLayers.Props, true, Own("M_QPlank"), Arena("M_Iron"));
        Part("Torches", room, "QChasmTorches", ArenaLayers.Props, false, Arena("M_Iron"));
        Flames(room, "QChasmFlames");

        // What is left of the old bridge hangs from the far bridgehead and moves a little in the draught.
        for (int i = 0; i < L.HangingBoards.Length; i++)
        {
            MeshRenderer board = Part("HangingBoard", room, "QHangingBoard", ArenaLayers.Props, false, Own("M_QPlank"));
            board.transform.SetPositionAndRotation(L.HangingBoards[i], Quaternion.Euler(-4f + i * 5f, -14f + i * 16f, 6f - i * 7f));
            board.transform.localScale = new Vector3(1f, 1f - i * 0.16f, 1f);
            Sway(board.transform, 3.2f - i * 0.6f, 5.2f + i * 1.3f);
        }

        // The plank beside the gap, lying across the way to the bridgehead.
        level.plankSize = L.PlankSize;
        level.plank = Target(QuestNames.Plank, room, QuestStage.Chasm, L.PlankStart, Quaternion.Euler(0f, L.PlankYaw, 0f), Vector3.zero, 1.2f,
                             "QPlank", Own("M_QPlank"));
        level.plankSlot = ArenaSceneBuilder.Child(QuestNames.PlankSlot, room, L.PlankSlot).transform;
        // The plank is steered in a vertical plane through its start and the slot: +x runs from the start
        // toward the slot, +y is up, so the plank is always under the wand's pointer on screen.
        Vector3 along = L.PlankSlot - L.PlankStart;
        along.y = 0f;
        level.plankPlane = ArenaSceneBuilder.Child(QuestNames.PlankPlane, room, new Vector3(L.PlankSlot.x, 0f, L.PlankSlot.z)).transform;
        level.plankPlane.rotation = Quaternion.LookRotation(Vector3.Cross(along.normalized, Vector3.up), Vector3.up);
        level.plankHover = L.PlankHover;
        level.plankPlaneMin = new Vector2(-along.magnitude - 0.8f, 0.35f);
        level.plankPlaneMax = new Vector2(1f, 2.4f);

        // Two braziers: one on the promontory, one on the rock stack that rises out of the pit.
        foreach (Vector3 brazier in L.Braziers)
        {
            MeshRenderer r = ArenaSceneBuilder.MeshObject("Brazier", room, ArenaSceneBuilder.MeshAsset("Brazier"), ArenaLayers.Props,
                                                          ShadowCastingMode.On, Arena("M_Iron"), Arena("M_Coals"));
            r.transform.position = brazier;
            // The bowl hides the ground under it from its own fire: a wide soft blob and a darker one inside it.
            Blob(room, brazier, 1.5f);
            Blob(room, brazier, 0.85f, 0.016f);
        }
    }

    // ------------------------------------------------------------------ Room2_Corridor: the barrier

    private static void Corridor(QuestLevel level, Transform room)
    {
        Part("Floor", room, "QCorridorFloor", ArenaLayers.Floor, false, Own("M_QFlag"), Own("M_QBlocks"), Own("M_QBronze"));
        Part("Stone", room, "QCorridorStone", ArenaLayers.Architecture, false, Own("M_QBlocks"));
        Part("BarrierRunes", room, "QBarrierRunes", ArenaLayers.FX, false, Own("M_QRunes")).receiveShadows = false;
        Part("Torches", room, "QCorridorTorches", ArenaLayers.Props, false, Arena("M_Iron"));
        Flames(room, "QCorridorFlames");

        // The barrier: a wall of magic across the whole corridor, inside the big arch. The effects part
        // replaces the wall's material with its own shader and owns its light, so there is none here.
        level.barrierSize = L.BarrierSize;
        GameObject barrier = ArenaSceneBuilder.Child(QuestNames.Barrier, room, new Vector3(0f, L.BarrierSize.y * 0.5f, L.BarrierZ), ArenaLayers.FX);
        MeshRenderer wall = ArenaSceneBuilder.Card("Wall", barrier.transform, barrier.transform.position, Quaternion.identity, L.BarrierSize,
                                                   Own("M_QBarrierPlaceholder"), ArenaLayers.FX);
        level.barrier = barrier.AddComponent<QuestTarget>();
        level.barrier.stage = QuestStage.Barrier;
        level.barrier.id = QuestNames.Barrier;
        level.barrier.aimPoint = ArenaSceneBuilder.Child(QuestNames.AimPoint, barrier.transform).transform;
        level.barrier.aimRadius = 2.2f;
        level.barrier.visuals = new Renderer[] { wall };
    }

    // ------------------------------------------------------------------ Room3_Sanctum: the crystal

    private static void Sanctum(QuestLevel level, Transform room)
    {
        Vector3 centre = L.SanctumCentre;
        Part("Floor", room, "QSanctumFloor", ArenaLayers.Floor, false, Own("M_QFlag"), Own("M_QBlocks"), Own("M_QBronze"));
        Part("Walls", room, "QSanctumWalls", ArenaLayers.Architecture, false, Own("M_QBlocks"));
        Part("Dome", room, "QSanctumDome", ArenaLayers.Architecture, false, Own("M_QBlocks"));
        Part("Dais", room, "QDais", ArenaLayers.Architecture, true, Own("M_QBlocks")).transform.position = centre;

        // The crystal in its bronze cradle on the dais, in the skylight's pool. The effects part gives it its own shader.
        Part("CrystalCradle", room, "QCrystalCradle", ArenaLayers.Props, true, Own("M_QBronze")).transform.position = L.Crystal;
        level.crystal = Target(QuestNames.Crystal, room, QuestStage.Crystal, L.Crystal, Quaternion.identity, L.CrystalCore, 1.3f,
                               "QCrystal", Own("M_QCrystal"));
        level.crystalCore = ArenaSceneBuilder.Child(QuestNames.CrystalCore, level.crystal.transform, L.CrystalCore).transform;

        // Candles: on two carved plinths inside the entrance and on the floor at the foot of the dais.
        Part("Candles", room, "QSanctumCandles", ArenaLayers.Props, false, Arena("M_Wax")).receiveShadows = false;
        Flames(room, "QSanctumFlames");

        // A statue in each of the two far niches, turned toward the crystal.
        foreach (int k in L.StatueWalls)
        {
            Vector3 outward = L.SanctumWallDirection(k);
            Vector3 foot = centre + outward * (L.SanctumApothem + L.NicheDepth * 0.5f - 0.1f) + Vector3.up * (0.16f + L.StatuePlinth);
            ArenaSceneBuilder.Model("gothic_statue", room, foot, 180f + k * 45f, L.StatueHeight, Arena("M_Statue"), ArenaLayers.Architecture, ShadowCastingMode.Off);
        }
        // Chains with a censer hang from the dome; the outer pair is a little shorter.
        foreach (Vector4 chain in L.Chains)
        {
            MeshRenderer links = Part("Chain", room, "QChain", ArenaLayers.Props, false, Arena("M_Iron"), Own("M_QBronze"));
            links.transform.position = new Vector3(chain.x, chain.y, chain.z);
            links.transform.localScale = new Vector3(1f, chain.w / QuestLevelMeshes.ChainLength, 1f);
            Sway(links.transform, 0.9f, 8f + chain.w);
        }

        // ---- what only shines once the crystal is restored: glows with their full colour; the effects part
        //      switches them off at the start and raises them as a wave outward from the crystal (each
        //      object stands where its light appears). The lamps and the air's glows are QuestLevelLighting's.
        var glows = new List<Renderer>();
        MeshRenderer ring = Glow("RuneRing", room, "QRuneRing", "M_QRuneRing", ArenaLayers.FloorDecal);
        ring.transform.position = centre + Vector3.up * 0.014f;
        glows.Add(ring);
        // Runes on the dais' middle riser: the first thing the restored crystal lights.
        MeshRenderer daisRunes = Glow("DaisRunes", room, "QDaisRunes", "M_QDaisRunes", ArenaLayers.FX);
        daisRunes.transform.position = centre;
        glows.Add(daisRunes);
        for (int k = 0; k < 8; k++)
        {
            // Just above the trough that is cut into the floor for it: the light fills the carving.
            Vector3 outward = L.SanctumWallDirection(k);
            MeshRenderer channel = Glow("LightChannel", room, "QChannel", "M_QChannel", ArenaLayers.FloorDecal);
            channel.transform.SetPositionAndRotation(centre + outward * ((QuestLevelMeshes.ChannelStart + QuestLevelMeshes.ChannelEnd) * 0.5f) + Vector3.up * 0.008f,
                                                     Quaternion.LookRotation(outward));
            glows.Add(channel);
        }
        MeshRenderer ribs = Glow("DomeRibs", room, "QDomeRibs", "M_QChannel", ArenaLayers.FX);
        ribs.transform.position = centre + Vector3.up * QuestLevelMeshes.DomeRibsHeight;
        glows.Add(ribs);
        // A magic circle in the round panel of the far wall, behind the crystal.
        glows.Add(ArenaSceneBuilder.Card("WallSigil", room, new Vector3(0f, 3.3f, centre.z + L.SanctumApothem - 0.03f), Quaternion.identity,
                                         new Vector2(4.4f, 4.4f), Own("M_QSigil")));

        // Crystals grow out of the back of the four diagonal walls' niches.
        foreach (int k in L.WallCrystalWalls)
        {
            Vector3 outward = L.SanctumWallDirection(k);
            Vector3 onWall = centre + outward * L.SanctumApothem + Vector3.up * L.WallCrystalHeight;
            MeshRenderer crystals = Part("WallCrystals", room, "QWallCrystals", ArenaLayers.Props, false, Own("M_QCrystal"));
            crystals.transform.SetPositionAndRotation(onWall + outward * (L.NicheDepth - 0.1f), Quaternion.LookRotation(-outward));
            MeshRenderer glow = ArenaSceneBuilder.Card("WallCrystalGlow", room, onWall - outward * 0.45f + Vector3.up * 0.1f, Quaternion.LookRotation(outward),
                                                       new Vector2(2.6f, 2.6f), Own("M_QCrystalGlow"));
            Billboards.Add(glow.transform);
            glows.Add(glow);
        }
        level.restoredGlows = glows.ToArray();

        // The last room: hand everything that hangs to the one script that moves it.
        var sway = room.parent.gameObject.AddComponent<QuestSway>();
        sway.things = new Transform[Swaying.Count];
        sway.degrees = new float[Swaying.Count];
        sway.seconds = new float[Swaying.Count];
        for (int i = 0; i < Swaying.Count; i++)
        {
            sway.things[i] = Swaying[i].thing;
            sway.degrees[i] = Swaying[i].degrees;
            sway.seconds[i] = Swaying[i].seconds;
        }
    }

    /// <summary>A glowing part of the sanctum from one of the level's meshes (additive: no shadows either way).</summary>
    private static MeshRenderer Glow(string name, Transform room, string mesh, string material, int layer)
    {
        MeshRenderer glow = Part(name, room, mesh, layer, false, Own(material));
        glow.receiveShadows = false;
        return glow;
    }
}
