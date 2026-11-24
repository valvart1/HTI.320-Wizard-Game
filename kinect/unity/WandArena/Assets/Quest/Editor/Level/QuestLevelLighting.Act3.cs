using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;
using L = QuestLevelLayout;

// Act III's light and air (QUEST-SPEC-ACTS-2-3.md 5.0-5.6, 8.3).
//
// The yard: the moon is the key, high behind the player's left shoulder, the one light with real shadows (the
// front wall's shadow lies over the near yard, so the braziers' warm pools glow in the dark foreground while the
// dragon, the gatehouse and the cliff stand in cold moonlight beyond). Four braziers and the gatehouse's torches are
// the warm fill; the lair's ember glow shows in the cave's mouth up the ramp; two cool fills light the right-hand wall's
// yard face, which looks away from the moon. Nine point lights (at most 9, two reaching farther than 10 m), ground
// mist, embers, a cold haze far off for depth, the sky dome with the moon's disc behind the player.
// The cave: black rock, a cold column of moonlight through the roof's opening onto the dark crystal, the embers of
// the dragon's bed, a cool fill from the mouth; DawnLight (QuestLevel.finalLights) and the dawn's shaft and sky card
// for the end. Four point lights (at most 4).
public static partial class QuestLevelLighting
{
    static partial void Act3(QuestBuildContext q)
    {
        QuestLevel level = q.level;
        if (level.rooms.Length < 8) return;
        Yard(level, level.rooms[6].transform);
        Cave(level, level.rooms[7].transform);
        VistaLight(level, level.rooms[6].transform);
    }

    // The open yard (LEVEL / VISTA, QuestLevelLighting.Vista.cs; a partial method).
    static partial void VistaLight(QuestLevel level, Transform room);

    // ------------------------------------------------------------------ Room6_Yard

    private static void Yard(QuestLevel level, Transform room)
    {
        // The moon over the yard (FX's QuestLighting applies it at RoomsSwapped(2); the tour applies it itself).
        level.moonYard = new QuestMoonState
        {
            color = ArenaEditorUtil.Hex(0xA9BEEA), intensity = 1.35f, rotation = Quaternion.Euler(L.MoonYardElevation, L.MoonYardYaw, 0f),   // 1.35: the open yard (was 1.25)
            cookie = null, shadows = LightShadows.Soft, shadowStrength = 0.82f,
        };
        level.farClipOutdoor = 80f;

        // The braziers: the warm pools.
        for (int i = 0; i < L.YardBraziers.Length; i++)
        {
            Vector3 brazier = L.YardBraziers[i];
            Fire("BrazierLight", room, brazier + new Vector3(0f, 1.5f, 0f), i < 2 ? 11f : 9f, i < 2 ? 9.5f : 8f);
            Halo("BrazierHalo", room, brazier + new Vector3(0f, 1.35f, 0f), 1.9f, false, "M_QLightHaloSoft");
            Embers("BrazierEmbers", room, brazier + new Vector3(0f, 1.15f, 0f), 14);
        }
        // The gatehouse's torches share one light in front of the recess: the portcullis and the arch catch it.
        Fire("GateTorchLight", room, new Vector3(L.ArchX, L.YardFloor + 3.6f, L.ArchZ - 1.1f), 8f, 8.5f);
        foreach (L.Torch torch in L.GateTorches) Halo("TorchHalo", room, torch.flame + Vector3.up * 0.22f, 1.3f);
        // The passage's torch (polish, 22 Nov): the crashed dragon's neck and head and the shut outer gate show in it.
        Fire("PassageTorchLight", room, L.PassageTorch.flame + L.PassageTorch.outOfWall * 0.45f + Vector3.up * 0.2f, 4.5f, 6f);
        Halo("TorchHalo", room, L.PassageTorch.flame + Vector3.up * 0.22f, 1.1f);
        // The right-hand wall (idea 2, 23 Nov: a full curtain wall again): its yard face looks away from the moon, so the
        // moonlight off the paving and the other walls lights it, two cool fills along it (its stones read on a projector,
        // not a black slab); after the boss smashes the hole they show its broken edges and the rubble at its foot. The fixes
        // of 23 Nov ("the right third becomes a black slab with lit merlons on top", its face at luma 18.6 in the k08 still):
        // further out from the face and stronger, so the whole face from the near end to the gatehouse sits at about luma 39
        // (the 960 x 540 k08 still, box 700-880 x 150-330), the courses read and it stays night stone; no tenth light.
        Steady("RightWallMoonFill", room, new Vector3(L.RightWallInnerX - 6f, L.YardFloor + 6.5f, 92.5f), 0x8CA0CC, 12.5f, 16f);
        Steady("RightWallMoonFill", room, new Vector3(L.RightWallInnerX - 5.5f, L.YardFloor + 6.5f, 100.5f), 0x8CA0CC, 10f, 14f);
        // The lair's glow in the cave's mouth.
        Steady("LairGlow", room, L.CaveMouth + new Vector3(0f, 1.2f, 1.6f), 0xFF5A20, 2.0f, 6f);
        Sheet("LairGlowHaze", room, L.CaveMouth + new Vector3(0f, 1.5f, 1.6f), Quaternion.identity, new Vector2(4.2f, 3.2f), "M_QLightLairGlow");

        // Air: low mist over the yard's floor, cold haze far off in front of the cliff and the gatehouse, dust by the fires.
        Mist("YardMist", room, new Vector3(0f, L.YardFloor + 0.35f, 95f), new Vector3(26f, 0.4f, 20f), 14, 4f, 6.5f);
        Sheet("NightHaze", room, new Vector3(-5f, L.YardFloor + 4.5f, 104.6f), Quaternion.identity, new Vector2(18f, 9f), "M_QLightNightHaze");
        Sheet("NightHaze", room, new Vector3(9f, L.YardFloor + 5f, 102.6f), Quaternion.identity, new Vector2(14f, 10f), "M_QLightNightHaze");
        Dust("BrazierDust", room, L.YardBraziers[0] + new Vector3(0f, 1.8f, 0f), Quaternion.identity, new Vector3(3f, 2f, 3f), 40, ArenaEditorUtil.Hex(0xFFC890) * 0.6f);
        Dust("BrazierDust", room, L.YardBraziers[1] + new Vector3(0f, 1.8f, 0f), Quaternion.identity, new Vector3(3f, 2f, 3f), 40, ArenaEditorUtil.Hex(0xFFC890) * 0.6f);

        // The scorched ground: a soft soot stain round the landing place, under the stones' own black.
        Sheet("Scorch", room, new Vector3(L.DragonLand.x, L.YardFloor + 0.015f, L.DragonLand.z), Quaternion.identity,
              new Vector2(L.ScorchRadius * 2.4f, L.ScorchRadius * 2.1f), "M_QLightShadowRound", true).gameObject.layer = ArenaLayers.FloorDecal;

        // The sky: the moon's disc and its halo on the dome, where its light comes from.
        Vector3 from = -(Quaternion.Euler(L.MoonYardElevation, L.MoonYardYaw, 0f) * Vector3.forward);
        Vector3 disc = L.SkyCentre + from * (L.SkyRadius - 2f);
        Quaternion facing = Quaternion.LookRotation(from);
        ArenaSceneBuilder.Card("MoonHalo", room, disc + from * 0.5f, facing, new Vector2(22f, 22f), QuestLevelMaterials.Load("M_QMoonHalo"), ArenaLayers.FXNoReflect);
        ArenaSceneBuilder.Card("MoonDisc", room, disc, facing, new Vector2(4.2f, 4.2f), QuestLevelMaterials.Load("M_QMoon"), ArenaLayers.FXNoReflect);
    }

    // ------------------------------------------------------------------ Room7_Cave

    private static void Cave(QuestLevel level, Transform room)
    {
        Vector3 crystal = L.FinalCrystal;
        float roof = L.CaveFloor + L.CaveHeight;
        // Moonlight down the chimney onto the crystal, and its column in the air. Polish, 22 Nov (the critics: "the
        // cave is a black void"): stronger and reaching the floor round the mound and the walls' feet (was 3.4, 7 m).
        Steady("CaveMoon", room, new Vector3(crystal.x, roof - 3.5f, crystal.z), 0xA6BBE6, 12f, 12f);
        Sheet("CaveMoonShaft", room, new Vector3(crystal.x, (roof + crystal.y) * 0.5f + 0.6f, crystal.z), Quaternion.identity,
              new Vector2(2.3f, L.CaveHeight + 1.4f), "M_QLightCaveMoon");
        // The dragon's bed: its coals still smoulder (QCaveEmberBed shows them); a warmer orange than before, so the
        // old bones read as bone, and a small glow over the coals instead of a big blur.
        Steady("CaveEmber", room, L.CaveEmber + Vector3.up * 0.8f, 0xFF7A30, 2.6f, 7f);
        Halo("EmberGlow", room, L.CaveEmber + Vector3.up * 0.35f, 1.3f, false, "M_QLightHaloSoft");
        Embers("CaveEmbers", room, L.CaveEmber, 18);
        // A cool fill from the mouth, so the walk in shows the walls.
        Steady("CaveMouthFill", room, new Vector3(L.CaveX, L.CaveFloor + 3.2f, L.CaveFrontZ + 1.2f), 0x6F88C0, 2.4f, 10f);   // polish: was 1.4, 9 m
        // The moonlight's bounce off the floor round the mound, up the back of the vault (polish, 22 Nov): the cave's
        // far walls and roof show their shape behind the crystal.
        Steady("CaveMoonBounce", room, new Vector3(crystal.x + 2.2f, L.CaveFloor + 1.6f, crystal.z + 1.8f), 0x7A90C4, 2.6f, 9.5f);
        Dust("CaveDust", room, new Vector3(crystal.x, L.CaveFloor + 4f, crystal.z), Quaternion.identity, new Vector3(3.2f, 7f, 3.2f), 70,
             ArenaEditorUtil.Hex(0xC8DAFF) * 0.7f, 0.01f, 0.026f);

        // The dawn (5.6): DawnLight is saved at its full intensity (FX's QuestLighting starts it at 0 and raises it
        // with FinalLight), the dawn's shaft is a final glow, the sky card DawnSky lies in the chimney (built off;
        // FX's QuestDawnFx turns it pale gold).
        // Polish, 22 Nov (the critics: "the gold light does not reveal the cave"): DawnLight stronger and wider (was 9,
        // 18 m), and a second, low warm light off the crystal's foot (the gold bouncing off the mound and the floor)
        // that floods the walls and falls toward the player; both come up together with FinalLight.
        Light dawn = ArenaSceneBuilder.PointLight(QuestNames.DawnLight, room, new Vector3(crystal.x, roof - 0.8f, crystal.z), 0xFFD9A0, 12f, 22f, 0f);
        dawn.shadows = LightShadows.None;
        Light bounce = ArenaSceneBuilder.PointLight("DawnBounce", room, new Vector3(crystal.x, L.CaveFloor + 2.2f, crystal.z - 2.4f), 0xFFC890, 8f, 15f, 0f);
        bounce.shadows = LightShadows.None;
        MeshRenderer shaft = Sheet("DawnShaft", room, new Vector3(crystal.x, (roof + crystal.y) * 0.5f + 0.6f, crystal.z), Quaternion.identity,
                                   new Vector2(4.2f, L.CaveHeight + 1.6f), "M_QLightDawnShaft");
        level.finalLights = new[] { dawn, bounce };
        level.finalGlows = new Renderer[] { shaft };
    }
}
