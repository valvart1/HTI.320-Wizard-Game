using UnityEngine;

// Act III's numbers (QUEST-SPEC-ACTS-2-3.md 5.0-5.6, 8.3): the night yard and the dragon's cave. One place for
// every position the meshes, the lights, the stations, the dragon's points and the checks use.
//
//   Room6_Yard   z 76 .. 108, floor y 6.0: outdoor, x -15 .. 16 (the right wall stands 1 m farther out than the
//                spec's 15, so the crashed dragon's right wing tip clears it); curtain walls 11 m with a wall-walk
//                on the left, in front and on the right;
//                the gatehouse at the back right (its arch, 5 x 6 m, at x 9, z 104; a tall recess in front of the
//                passage holds the raised, jammed portcullis); the cliff on the left with the cave mouth at
//                (-7, 10.5, 108) up a rubble ramp (z 100 .. 108). The right-hand curtain wall (idea 2, 23 Nov: a full
//                wall instead of the ruin of the open yard) stands at the edge of a sheer drop over the moonlit range
//                (QuestLevelLayout.Vista.cs); the boss smashes a hole through it as it arrives (z BreachZ0 .. BreachZ1,
//                QuestLevelBuilder.WallBreach.cs), and through the hole the range and the moon show for the fight.
//   Room7_Cave   z 108 .. 126, floor y 10.5: centred on x -7, half width 7, 10 m high, an opening 4 m across in
//                the roof above the final crystal at (-7, 10.5, 121).
public static partial class QuestLevelLayout
{
    // ------------------------------------------------------------------ Room6_Yard
    public const float YardFloor = 6.0f;
    public const float YardLeftX = -15f, YardRightX = 16f, YardFrontZ = 78f, YardBackZ = 108f;
    public const float GateWallZ = 76f;                       // the gate chamber's gate (Act II) stands in this plane
    public const float GateHalfWidth = 1.8f, GateHeight = 4.6f; // its opening through the front wall (3.6 x 4.6 m)
    public const float CurtainHeight = 11f;                    // to the merlons' tops
    public const float WalkHeight = 9.6f;                      // the wall-walk above the yard's floor
    public const float CurtainThickness = 2.4f;
    public const float MerlonHeight = 1.4f, MerlonWidth = 1.1f, CrenelWidth = 0.8f, ParapetThickness = 0.5f;
    // The right-hand curtain wall (idea 2, 23 Nov: "It should be a full wall"): built as the left one, on the old ruin's
    // footprint (its yard face at YardRightX, its outer face over the drop), from the front wall to the gatehouse's
    // right tower.
    public const float RightWallInnerX = YardRightX, RightWallOuterX = YardRightX + CurtainThickness, RightWallBackZ = 104f;

    // The gatehouse: the passage's arch (5 x 6 m: a round head springing at 3.5 m), the recess in front of it
    // where the portcullis hangs, the passage behind (5.5 m deep, the crashed dragon's neck and head lie in it),
    // and two towers whose fronts are flush with the recess' front plane (z 104).
    public const float ArchX = 9f, ArchZ = 104f, ArchHalfWidth = 2.5f, ArchSpring = 3.5f, ArchHeight = 6f;
    public const float RecessHalfWidth = 2.75f, RecessTop = 12.9f, RecessDepth = 0.55f;        // the recess: x 6.25 .. 11.75, y 6 .. 18.9
    public const float PortcullisZ = 104.25f;                  // the portcullis' plane, inside the recess
    public const float PortcullisWidth = 5f, PortcullisHeight = 6f, PortcullisRaisedBottom = 11.5f;   // world y of the raised bottom rail (5.5 m up)
    public const float PassageEndZ = 109.5f;                   // the shut outer gate at the passage's end
    public const float TowerLeftX0 = 3.0f, TowerLeftX1 = 6.25f, TowerRightX0 = 11.75f, TowerRightX1 = 16f;
    public const float GatehouseHeight = 14.4f, TowerHeight = 16.4f, GatehouseBackZ = 110.5f;

    // The cliff behind the left half of the yard (to y 40), the cave's mouth in it and the ramp up to the mouth.
    public const float CliffZ = 107.4f, CliffTop = 40f, CliffLeftX = -19f, CliffRightX = 3.4f;
    public static readonly Vector3 CaveMouth = new Vector3(-7f, 10.5f, 108f);
    public const float MouthHalfWidth = 2.9f, MouthHeight = 5.6f;
    public const float RampZ0 = 100f, RampZ1 = 108f, RampHalfWidth = 2.6f;

    /// <summary>The ramp's walking surface (its middle) at z: from the yard's floor at z 100 up to the cave's at 108.</summary>
    public static float RampHeight(float z)
    {
        float t = Mathf.Clamp01((z - RampZ0) / (RampZ1 - RampZ0));
        return Mathf.Lerp(YardFloor, CaveFloor, t * t * (3f - 2f * t) * 0.35f + t * 0.65f);
    }

    // The sky: Act III's first dome round the yard's middle (the moon's disc was placed on it). The open yard's dome
    // (QuestLevelMeshes.Vista.cs) follows the camera instead: L.VistaSkyRadius; these two only size the moon's cards.
    public static readonly Vector3 SkyCentre = new Vector3(0f, 2f, 94f);
    public const float SkyRadius = 55f;
    // The moon: behind the player's right shoulder as they face the dragon, 35 degrees up (azimuth 125: the open yard,
    // LEVEL / VISTA, 21 Nov; it was behind the left shoulder). Its light still falls on the dragon's front, the gatehouse
    // and the cliff, and comes over the ruined right-hand wall across the far ridges from the side; the front wall's
    // shadow lies over the near yard's left half, the cliff's and the gatehouse's fall away from the yard.
    public const float MoonYardElevation = 35f, MoonYardYaw = -55f;  // the light's direction: Euler(elevation, yaw, 0)

    // Where the dragon lands (5.0): the scorched stones lie round it.
    public static readonly Vector3 DragonLand = new Vector3(0f, YardFloor, 92.5f);
    // Where it comes from, and the hole it smashes on the way in (idea 2, 23 Nov: "make the wall break in the dragon fight
    // scene start, so the dragon breaks it", then "It should be a full wall": the right-hand curtain wall, toward the range
    // and the moon). It waits out over the drop 13 m beyond the wall, hidden behind it (its roar comes from there and the
    // view turns toward it, QuestDragon.Look.cs), and comes in low and fast with its wings folded (QuestDragon.Boss.cs plays
    // Dive up to its pass): as its snout meets the wall's outer face the wall bursts into the yard (QuestDragonFx.Boss.cs),
    // its root passes DragonBreachPass (the wall's middle line, 3.3 m up) heading DragonBreachHeading, it spreads its wings
    // 2.5 m inside, flares over the yard and comes down onto DragonLand as before: the same 2.4 s (QuestDragonFlight
    // .ArrivalPoint with a pass point), the same touchdown. Every mesh point of it clears what stands of the wall round the
    // hole (QuestGameplaySelfTest.Dragon.cs). (DragonSky was (-4, 34, 112): high over the cliff's edge, in the dark.) The
    // builder puts the pass under the DragonSky anchor (QuestDragonFlight.ArrivalPassName), turned along the heading.
    public static readonly Vector3 DragonSky = new Vector3(31f, 15f, 99f);
    public static readonly Vector3 DragonBreachPass = new Vector3((RightWallInnerX + RightWallOuterX) * 0.5f, YardFloor + 3.3f, 95.7f);
    public static readonly Vector3 DragonBreachHeading = new Vector3(-1f, 0.05f, -0.2f);

    // The hole (QuestLevelBuilder.WallBreach.cs, QuestLevelMeshes.WallBreach.cs): the right-hand wall (x RightWallInnerX ..
    // RightWallOuterX) breaks from z BreachZ0 to BreachZ1 down to BreachOutline: points (z, height above the yard's floor)
    // from the near side to the far one. A U from the battlements down to a stump 2.2 m high (8 m across over the stump, 15 m
    // at the top), its sides stepping down along the courses' joints (the plinth 0.6 m, courses of 0.58), as the stones broke
    // out of the wall course by course. The near side slopes back in long steps: the boss's right wing sweeps past it as it
    // climbs to dive C's start (8 m right of the pull-up, 5 m from the wall) and as it circles (RunDragon measures it). Seen
    // from station 8 it spans 36 .. 53 degrees to the right over the stump (to 69 at the top), where the moon's disc and the
    // great peaks stand; the stump hides the drop. What stands under the outline stays for the rest of the fight, the rubble
    // spilled into the yard and lying on the stump.
    // The far side (the fixes of 23 Nov, "the moon hidden at the portcullis"): the wall between the hole and the gatehouse's
    // right tower broke down with it to a ragged stump of about 7 m (the courses' joints at 6.40 and 6.98), from the hole's
    // far side to the tower (BreachZ1 = RightWallBackZ). From station 9 the gatehouse's right tower and that stretch of
    // wall stand where the moon and the peaks showed before the full wall: over the stump they show again (the seen moon
    // stands there in station 9's view: QuestLevelLayout.Vista's MoonGate*, QuestLevelBuilder.Vista's check). It was a U
    // up to the battlements at z 101.45, and the full wall from there to the tower.
    public const float BreachZ0 = 86.25f, BreachZ1 = RightWallBackZ;
    public static readonly Vector2[] BreachOutline =
    {
        new Vector2(86.25f, 12.00f), new Vector2(86.30f, 9.30f), new Vector2(86.45f, 9.28f), new Vector2(86.50f, 8.14f), new Vector2(88.10f, 8.10f),
        new Vector2(88.15f, 7.56f), new Vector2(88.75f, 7.52f), new Vector2(88.80f, 6.98f), new Vector2(89.05f, 6.95f), new Vector2(89.10f, 6.40f),
        new Vector2(89.40f, 6.38f), new Vector2(89.45f, 5.82f), new Vector2(89.65f, 5.80f), new Vector2(89.70f, 5.24f), new Vector2(89.95f, 5.20f),
        new Vector2(90.00f, 4.66f), new Vector2(90.15f, 4.64f), new Vector2(90.20f, 4.08f), new Vector2(90.70f, 4.05f), new Vector2(90.75f, 3.50f),
        new Vector2(91.10f, 3.48f), new Vector2(91.15f, 2.92f), new Vector2(91.40f, 2.88f), new Vector2(91.90f, 2.34f), new Vector2(92.80f, 2.22f),
        new Vector2(93.90f, 2.30f), new Vector2(95.00f, 2.16f), new Vector2(96.10f, 2.26f), new Vector2(97.20f, 2.18f), new Vector2(98.30f, 2.30f),
        new Vector2(99.40f, 2.24f), new Vector2(99.75f, 2.34f), new Vector2(99.80f, 2.92f), new Vector2(99.95f, 2.95f), new Vector2(100.00f, 3.50f),
        new Vector2(100.20f, 3.52f), new Vector2(100.25f, 4.66f), new Vector2(100.45f, 4.70f), new Vector2(100.50f, 5.82f), new Vector2(100.65f, 5.85f),
        new Vector2(100.70f, 6.98f), new Vector2(101.60f, 7.00f), new Vector2(101.65f, 6.40f), new Vector2(103.10f, 6.42f), new Vector2(103.15f, 6.98f),
        new Vector2(104.00f, 7.00f),
    };
    /// <summary>The hole's middle along the wall, where the boss strikes (the U's: it stays where it was when the far side was lowered).</summary>
    public const float BreachMiddle = 93.85f;

    /// <summary>The stump's top across the hole's bottom (metres above the yard's floor; the outline's lowest stretch lies within 0.2 m of it).</summary>
    public const float BreachStump = 2.2f;

    /// <summary>The hole's outline at z: its height above the yard's floor (the polyline, flat beyond its ends).</summary>
    public static float BreachHeight(float z)
    {
        Vector2[] o = BreachOutline;
        if (z <= o[0].x) return o[0].y;
        for (int i = 0; i + 1 < o.Length; i++)
            if (z <= o[i + 1].x) return Mathf.Lerp(o[i].y, o[i + 1].y, (z - o[i].x) / Mathf.Max(1e-4f, o[i + 1].x - o[i].x));
        return o[o.Length - 1].y;
    }

    // The circling (idea 2, 23 Nov: the full right-hand wall; QuestGameplaySelfTest.ProposeDragonCircle, then RunDragon): a
    // circle of 5 m round (8.5, 14, 90.75) over the yard's right half, its right wing sweeping through the hole in the
    // right-hand wall as it passes, the range and the moon behind it there (the view follows it up to 30 degrees right
    // and 18 up, QuestDragon.Look.cs); dive A starts at the circle's back and comes in at the player. Its back keeps the
    // 14 m wings off the gatehouse, its front-right quarter off the wall beside the hole, the climb onto it 7 m from the
    // camera; every path is clear of the walls, the hole's broken edge, the gatehouse and the cliff (RunDragon). (Before
    // the full wall: (14, 14, 92) out over the ruin and the drop, the dive from (19, 14.5, 92), where the wall now stands;
    // earlier (0, 15.7, 100) r 7 and request 3's (6, 14, 91) r 5.)
    public static readonly Vector3 DragonOrbitCentre = new Vector3(8.5f, 14f, 90.75f);
    public const float DragonOrbitRadius = 5f;
    public const int DragonOrbitPoints = 8;
    public static readonly Vector3 DragonDiveStart = new Vector3(8.5f, 14.5f, 95.75f);
    // The dive's pull-up on station 8's line of sight (polish, 22 Nov: the station now looks StationYardYaw to the right,
    // so the dive still comes head-on at the player, in the middle of the picture; it was x 0, the spec's).
    public static readonly Vector3 DragonPullUp = new Vector3(2.65f, 10.5f, 92.5f);
    public static readonly Vector3 DragonCrash = new Vector3(ArchX, YardFloor, 102.1f);

    // Props: braziers (the arena's Brazier mesh, fire 1.1 m up), the dead tree, the well, the broken cart. The right-hand
    // brazier and the well stand a little apart (idea 2, 23 Nov: the brazier 0.9 m left from (5.4, 86.0), the well 0.6 m
    // right from (11.0, 88.0)), so that from station 8 they frame the hole in the right-hand wall (BreachZ0 .. BreachZ1)
    // instead of standing in front of it.
    public static readonly Vector3[] YardBraziers =
    {
        new Vector3(-5.6f, YardFloor, 85.2f), new Vector3(4.6f, YardFloor, 86.4f), new Vector3(-0.4f, YardFloor, 103.0f), new Vector3(-10.6f, YardFloor, 99.0f),
    };
    public static readonly Vector3 DeadTree = new Vector3(-11.2f, YardFloor, 90.5f);
    public static readonly Vector3 Well = new Vector3(11.4f, YardFloor, 87.6f);
    public static readonly Vector3 Cart = new Vector3(-9.2f, YardFloor, 81.6f);
    public const float CartYaw = 28f;
    public const float ScorchRadius = 5.2f;

    // A torch on the passage's right wall near the shut outer gate (polish, 22 Nov: the crashed dragon's neck and head
    // lie in the passage, which was dark; seen from station 9 through the arch, behind the portcullis' bars).
    public static readonly Torch PassageTorch = new Torch(ArchX + ArchHalfWidth - 0.42f, YardFloor + 2.9f, 107.6f, Vector3.left, 0f);
    // Wall torches either side of the gatehouse's recess.
    public static readonly Torch[] GateTorches =
    {
        new Torch(ArchX - RecessHalfWidth - 0.75f, YardFloor + 3.2f, ArchZ - 0.42f, Vector3.back, 0f),
        new Torch(ArchX + RecessHalfWidth + 0.75f, YardFloor + 3.2f, ArchZ - 0.42f, Vector3.back, 0f),
    };

    // ------------------------------------------------------------------ Room7_Cave
    public const float CaveFloor = 10.5f;
    public const float CaveX = -7f, CaveHalfWidth = 7f, CaveHeight = 10f, CaveFrontZ = 109.6f, CaveBackZ = 126f;
    public static readonly Vector3 FinalCrystal = new Vector3(-7f, CaveFloor, 121f);
    public const float FinalCrystalHeight = 3.9f, MoundHeight = 0.55f;
    public static readonly Vector3 FinalCrystalCore = new Vector3(0f, MoundHeight + 1.55f, 0f);   // local to the crystal
    public const float RoofOpeningRadius = 2f;
    // The dragon's smouldering bed against the left wall, in view from stations 10 and 11 (polish, 22 Nov: it was at
    // the very edge of station 10's picture, an orange blur with no source): a hollow of coals ringed by scorched stones,
    // and the hoard spilled beside it.
    public static readonly Vector3 CaveEmber = new Vector3(-11.3f, CaveFloor + 0.3f, 121.3f);
    public const float CaveEmberRadius = 1.25f;
    public static readonly Vector3 CaveHoard = new Vector3(-10.6f, CaveFloor, 123.7f);

    // ------------------------------------------------------------------ stations 8-11 (5.0, 5.5, 5.6)
    public static readonly Vector3 StationYard = new Vector3(0f, YardFloor + Eye, 80.0f);
    public const float StationYardPitch = -8f;
    // Station 8 looks a little to the right of the landing place (polish, 22 Nov: the critics' "the yard still reads as a
    // closed box"): the dragon stands left of the middle (its wings still all in the picture) and the right third of the
    // picture opens past the gatehouse onto the range and the moon. Its position and the landing place are unchanged.
    public const float StationYardYaw = 12f;
    public static readonly Vector3 StationGatehouse = new Vector3(3.5f, YardFloor + Eye, 93.0f);
    public const float StationGatehousePitch = -4f, StationGatehouseYaw = 25f;
    public static readonly Vector3 StationCave = new Vector3(-7f, CaveFloor + Eye, 113.5f);
    public const float StationCavePitch = 2f;
    // Station 11, the dawn (polish, 23 Nov: "the ending shows no dawn"; it stood at eye height 3 m in front of the crystal and
    // looked 6 degrees up, so the gold sky in the roof's opening stayed above the picture): path 12 cranes up along the light
    // pillar, rising 1.4 m and tilting 47 degrees, and ends 4.1 m before the crystal looking 45 degrees up. The crystal's tip
    // stands at the bottom of the picture, the pillar climbs the middle, the opening's lit far wall and the sky through it fill
    // the upper third, and the end screen lies in the lower third on its own backing (QuestHud.LayoutVictoryForDawn).
    public static readonly Vector3 StationDawn = new Vector3(-7f, CaveFloor + Eye + 1.38f, 116.9f);
    public const float StationDawnPitch = -45f;

    // Paths 9-12: seconds, and the waypoints (position, pitch, yaw) between the stations.
    public const float Path9Seconds = 6.0f, Path10Seconds = 5.0f, Path11Seconds = 10.0f, Path12Seconds = 5.0f;
    public static readonly (Vector3 at, float pitch, float yaw)[] Path9 =
    {
        (new Vector3(0f, YardFloor + Eye, 71.5f), -7f, 0f),
        (new Vector3(0f, YardFloor + Eye, 76.8f), -7.5f, 5f),     // turning toward station 8's view (yaw 12)
    };
    public static readonly (Vector3 at, float pitch, float yaw)[] Path10 =
    {
        (new Vector3(0.9f, YardFloor + Eye, 84.0f), -7f, 14f),    // from station 8's yaw 12 on toward station 9's 25
        (new Vector3(2.2f, YardFloor + Eye, 88.6f), -5.5f, 17f),
    };
    public static readonly (Vector3 at, float pitch, float yaw)[] Path11 =
    {
        (new Vector3(2.2f, YardFloor + Eye, 95.0f), -2f, 16f),
        (new Vector3(0.4f, YardFloor + Eye, 96.6f), 0f, 6f),
        (new Vector3(-1.8f, YardFloor + Eye, 97.9f), 0f, -4f),
        (new Vector3(-4.0f, YardFloor + Eye, 98.9f), -2f, -14f),
        (new Vector3(-5.8f, YardFloor + Eye, 99.9f), -5f, -22f),
        (new Vector3(-6.8f, 0f, 101.6f), -10f, -14f),          // y: on the ramp (RampHeight + Eye)
        (new Vector3(-7.0f, 0f, 103.8f), -13f, -6f),
        (new Vector3(-7.0f, 0f, 106.2f), -8f, 0f),
        (new Vector3(-7.0f, CaveFloor + Eye, 108.8f), -2f, 0f),
        (new Vector3(-7.0f, CaveFloor + Eye, 111.2f), 1f, 0f),
    };
    // The crane (5 s, as before): forward at an even pace while it rises ever faster (height ~ progress^1.5), the tilt in
    // steps of 7-8 degrees spread by the distance, so the turn stays near 10 degrees a second on the path check (8.3).
    public static readonly (Vector3 at, float pitch, float yaw)[] Path12 =
    {
        (new Vector3(-7f, CaveFloor + Eye + 0.08f, 114.01f), -5f, 0f),
        (new Vector3(-7f, CaveFloor + Eye + 0.25f, 114.58f), -13f, 0f),
        (new Vector3(-7f, CaveFloor + Eye + 0.47f, 115.16f), -21f, 0f),
        (new Vector3(-7f, CaveFloor + Eye + 0.74f, 115.74f), -29f, 0f),
        (new Vector3(-7f, CaveFloor + Eye + 1.04f, 116.32f), -37f, 0f),
    };
}
