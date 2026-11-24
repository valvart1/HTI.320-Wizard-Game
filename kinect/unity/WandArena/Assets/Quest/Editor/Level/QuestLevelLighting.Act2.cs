using UnityEngine;
using WandArena;
using WandQuest;
using L = QuestLevelLayout;

// Act II's light and air (QUEST-SPEC-ACTS-2-3.md 4.1, 4.2, 8.3).
//
// Torchlit and dark. The stair and the gate chamber are on their own rendering layer (QuestLevelBuilder.AscentMask),
// so only their four torches light them: no moon, no crystal lamp from the sanctum below. The stair: one torch on the
// landing's left wall (the key, seen up the first flight), one at the top on the right; between them the steps sink
// into brown-black. The gate chamber: one torch on each side wall, the key's brass and the gate's iron catch them.
// The sanctum's restored light lies painted on the threshold inside the door; where the gate opens, a cool skylight
// spill on the floor (QuestGateNight shows it with the leaves' opening: the yard's moon shines away from the gate).
// The torches stay dark until FX's QuestStairDoorFx lets them catch one after another up the flight.
public static partial class QuestLevelLighting
{
    static partial void Act2(QuestBuildContext q)
    {
        QuestLevel level = q.level;
        if (level.rooms.Length < 6 || level.rooms[4] == null || level.rooms[5] == null) return;
        Stairs(level.rooms[4].transform);
        GateChamberLight(level.rooms[5].transform);
    }

    /// <summary>
    /// Torches close to a narrow wall (0.15 m off it): a light each, a halo (the soft one where the walk passes close)
    /// and the fire's wash on the wall right behind the flame.
    /// </summary>
    private static void AscentTorches(Transform room, L.Torch[] torches, float intensity, float range, Vector2 wash, string halo)
    {
        foreach (L.Torch torch in torches)
        {
            Vector3 lamp = torch.flame + torch.outOfWall * 0.45f + Vector3.up * 0.25f;
            Fire("TorchLight", room, lamp, intensity, range);
            Halo("TorchHalo", room, torch.flame + Vector3.up * 0.22f, 1.2f, false, halo);
            // 6 cm out of the wall's plane: in front of every stone's face (they stand up to 4.4 cm proud), so the card
            // never cuts into the stones (where it did, the depth test's winner changed with the far clip).
            Vector3 onWall = torch.flame - torch.outOfWall * 0.09f + Vector3.up * 0.35f;
            warmGlows.Add(Sheet("TorchWash", room, onWall, Quaternion.LookRotation(-torch.outOfWall), wash, "M_QLightWash"));
        }
    }

    // ------------------------------------------------------------------ Room4_Stairs

    private static void Stairs(Transform room)
    {
        AscentTorches(room, L.StairTorches, 5f, 7.5f, new Vector2(1.3f, 1.9f), "M_QLightHaloSoft");
        // Warm air round the landing's torch, seen up the first flight (it fades as the walk comes close).
        warmGlows.Add(Sheet("TorchHaze", room, new Vector3(0f, L.LandingY + 1.7f, L.LandingZ + 0.6f), Quaternion.identity, new Vector2(2.3f, 2.8f), "M_QLightWarmHaze"));
        warmGlows.Add(Sheet("TorchHaze", room, new Vector3(0f, L.StairTopY + 1.8f, L.StairTopZ - 0.8f), Quaternion.identity, new Vector2(2.3f, 2.6f), "M_QLightWarmHaze"));
        // The restored crystal's light lying on the threshold inside the door (the sanctum's own lights do not reach
        // the shaft's layer): pale teal, fading up the first steps.
        Sheet("DoorSpill", room, new Vector3(0f, 0.012f, L.StairDoorZ + 0.62f), Quaternion.identity, new Vector2(2.3f, 1.3f), "M_QLightDoorSpill", true)
            .gameObject.layer = ArenaLayers.FloorDecal;
        // Dust in the torchlight on the landing.
        Dust("Dust", room, new Vector3(0f, L.LandingY + 1.6f, (L.LandingZ + L.Flight2Z) * 0.5f), Quaternion.identity, new Vector3(2.2f, 2.4f, 2.6f), 36,
             new Color(0.5f, 0.42f, 0.34f));
    }

    // ------------------------------------------------------------------ Room5_GateChamber

    private static void GateChamberLight(Transform room)
    {
        AscentTorches(room, L.GateTorchesAct2, 5.5f, 8f, new Vector2(1.5f, 2.1f), "M_QLightHalo");
        warmGlows.Add(Sheet("TorchHaze", room, new Vector3(0f, L.GateFloor + 2.6f, 72.2f), Quaternion.identity, new Vector2(5.6f, 4.6f), "M_QLightWarmHaze"));
        // Dust in the air under the key, where both torches cross.
        Dust("Dust", room, new Vector3(-0.6f, L.GateFloor + 2.4f, 72.6f), Quaternion.identity, new Vector3(4.4f, 3.2f, 4.5f), 48, new Color(0.5f, 0.42f, 0.34f));
        // Where the gate opens: the cold of the night sky on the floor inside the gate and in the opening's air.
        MeshRenderer floor = Sheet("NightSpill", room, new Vector3(0f, L.GateFloor + 0.012f, L.GateEndZ - 1.3f), Quaternion.identity, new Vector2(3.6f, 2.6f),
                                   "M_QLightNightSpill", true);
        floor.gameObject.layer = ArenaLayers.FloorDecal;
        MeshRenderer air = Sheet("NightAir", room, new Vector3(0f, L.GateFloor + 2.3f, L.GateEndZ + 0.4f), Quaternion.identity, new Vector2(3.6f, 4.6f), "M_QLightNightAir");
        var night = room.gameObject.AddComponent<QuestGateNight>();
        night.leaves = room.Find(QuestNames.GateLeaves);
        night.cards = new Renderer[] { floor, air };
    }
}
