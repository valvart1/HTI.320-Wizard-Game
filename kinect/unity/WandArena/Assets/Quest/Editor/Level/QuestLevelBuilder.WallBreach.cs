using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using L = QuestLevelLayout;
using M = QuestLevelMeshes;

// The hole the boss smashes through the yard's right-hand curtain wall as it arrives (idea 2, 23 Nov: "make the wall
// break in the dragon fight scene start, so the dragon breaks it", then "It should be a full wall"; its meshes:
// QuestLevelMeshes.WallBreach.cs; the arrival through it: QuestLevelLayout.DragonBreachPass). Room6_Yard's Walls draw
// the walls with the hole cut out; under Room6_Yard:
//   WallBreach                      a container at the origin (the meshes are in world coordinates)
//     WallBreachMiddle              the hole's middle on the wall's middle line, halfway up the part that falls, facing
//                                   into the yard (its right runs along the wall, toward the front)
//     WallBreachCut/Point           the outline on the wall's yard face (where a block that falls back onto the wall lies)
//     WallBreachIntact              the part of the wall that falls: on until the boss strikes (Architecture, as the walls)
//     WallBreachBroken              the broken edge that stays: built switched off (Architecture)
//     WallBreachHeap                the rubble in the yard and on the stump: switched off, its origin on the floor (FX grows it)
//     WallBreachDebris/Stone0..15   the blocks thrown out of the wall, inactive, each where it lies in the falling part
// QuestDragonFx.Boss.cs finds them by these names and breaks the wall when the arriving boss reaches it; the tour shows
// the broken wall in its views after the arrival (QuestLevelTour). The flight paths' clearance (QuestGameplaySelfTest
// .Dragon.cs) leaves out WallBreachIntact (the boss smashes it on its arrival, before every other path) and measures the
// broken edge with the walls.
public static partial class QuestLevelBuilder
{
    // Fewer, bigger blocks read better on a projector than many pebbles: ten wall stones, six half ones.
    private const int BreachStoneCount = 16, BreachBigStones = 10;

    /// <summary>Makes the hole's meshes; the walls' mesh to draw: QYardWalls with the hole cut out (QYardWalls without them).</summary>
    private static string WallsWithBreach() => M.WallBreachMeshes() ? M.WallsBreached : "QYardWalls";

    private static void WallBreach(Transform yard)
    {
        if (UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>(M.Folder + "/" + M.BreachIntact + ".asset") == null) return;
        Transform root = ArenaSceneBuilder.Child("WallBreach", yard).transform;
        root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        float middle = M.BreachMiddleZ, x0 = L.RightWallInnerX, x1 = L.RightWallOuterX;
        float bottom = L.YardFloor + L.BreachStump, top = L.YardFloor + L.CurtainHeight;
        Transform mark = ArenaSceneBuilder.Child("WallBreachMiddle", root).transform;
        mark.SetPositionAndRotation(new Vector3((x0 + x1) * 0.5f, (bottom + top) * 0.5f, middle), Quaternion.LookRotation(Vector3.left));

        // The outline on the wall's yard face.
        Transform cut = ArenaSceneBuilder.Child("WallBreachCut", root).transform;
        foreach (Vector2 p in M.BreachOutlineWorld()) ArenaSceneBuilder.Child("Point", cut).transform.position = new Vector3(x0, Mathf.Min(p.y, top), p.x);

        Solid("WallBreachIntact", root, M.BreachIntact, ArenaLayers.Architecture, Own("M_QBlocks"));
        Solid("WallBreachBroken", root, M.BreachBroken, ArenaLayers.Architecture, Own("M_QBlocks")).enabled = false;
        MeshRenderer heap = Part("WallBreachHeap", root, M.BreachHeap, ArenaLayers.Props, true, Own("M_QBlocks"));
        heap.transform.position = M.BreachHeapOrigin;
        heap.enabled = false;

        // The thrown blocks: each starts inside the falling part (between the wall's faces, over the outline and under the
        // wall-walk), the big ones where the boss strikes (the hole's lower half), the half ones higher up.
        Transform debris = ArenaSceneBuilder.Child("WallBreachDebris", root).transform;
        Mesh block = M.Load(M.BreachBlock);
        var random = new System.Random(967);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        for (int i = 0; i < BreachStoneCount; i++)
        {
            bool big = i < BreachBigStones;
            float scale = big ? Rand(1.05f, 1.45f) : Rand(0.6f, 0.85f);
            float y = big ? Mathf.Lerp(bottom + 0.6f, L.YardFloor + 6.5f, (i + Rand(0.1f, 0.9f)) / BreachBigStones)
                          : Rand(L.YardFloor + 6.5f, L.YardFloor + L.WalkHeight - 0.4f);
            // Its span along the wall at that height: where the outline lies under it, less the block's half length.
            float zLow = L.BreachZ1, zHigh = L.BreachZ0;
            for (float z = L.BreachZ0; z <= L.BreachZ1; z += 0.05f)
                if (M.BreachCutY(z) < y - 0.3f * scale) { zLow = Mathf.Min(zLow, z); zHigh = Mathf.Max(zHigh, z); }
            float half = 0.5f * M.BreachBlockSize.x * scale;
            float z0 = zLow + half, z1 = Mathf.Max(z0, zHigh - half);
            var at = new Vector3(Rand(x0 + 0.5f, x1 - 0.5f), y, Mathf.Lerp(z0, z1, (i % 5 + Rand(0.1f, 0.9f)) / 5f));
            MeshRenderer r = ArenaSceneBuilder.MeshObject("Stone" + i, debris, block, ArenaLayers.Props, ShadowCastingMode.On, Own("M_QBlocks"));
            r.transform.SetPositionAndRotation(at, Quaternion.Euler(Rand(-8f, 8f), 90f + Rand(-12f, 12f), Rand(-8f, 8f)));
            r.transform.localScale = Vector3.one * scale;
            r.gameObject.SetActive(false);
        }
    }
}
