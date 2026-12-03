using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using WandArena;
using WandQuest;
using A = QuestLevelLightAssets;
using L = QuestLevelLayout;

/// <summary>
/// Light and air of the temple: every light, halo, moonbeam, dust cloud and fog bank of the four rooms, the
/// moon itself and the colour grades. QuestLevelBuilder builds the rooms (stone, props, flames) and then calls
/// Build here; the materials come from QuestLevelLightAssets, the small parts from QuestLevelLighting.Parts.cs.
///
/// How a room is lit (the same recipe in each):
///   key   one strong source the eye goes to: the lantern, the braziers, the barrier (the effects' light),
///         the crystal
///   fill  weak and of the other temperature: cold moon against warm fire, warm candles against the teal crystal
///   rim   a small light or a sheet of haze BEHIND the thing that matters, so its outline stands off the dark
///   air   haze sheets and dust where light passes, so beams and depth can be seen
/// Fire and moon are never mixed into grey: every place has one of them as its key.
///
/// Budget (QuestLevelBuilder.LogBudget prints it): at most 9 point lights in a room and 28 in the level, at
/// most 3 per room that reach farther than 10 m, no shadows except the moon's. Dust at most 200 motes, embers
/// 60 and mist 16 puffs per room; nothing is prewarmed, because a room is switched on while the player is
/// still far away and has filled with dust long before the camera arrives.
/// </summary>
public static partial class QuestLevelLighting
{
    // The lists of QuestLevelBuilder: glows RoomReactions dims with the flames, cards QuestBillboards turns to the camera.
    private static List<Renderer> warmGlows;
    private static List<Transform> billboards;

    public static void Build(QuestBuildContext q, List<Renderer> warm, List<Transform> turning)
    {
        warmGlows = warm;
        billboards = turning;
        QuestLevel level = q.level;
        RemoveLegacy(level);

        Hall(level.rooms[0].transform);
        Chasm(level.rooms[1].transform);
        Corridor(level.rooms[2].transform);
        Sanctum(level, level.rooms[3].transform);
        Story(level.rooms[2].transform);
        Act2(q);
        Act3(q);
        QuestLevelLightGrade.Scene(q, level.restoredLights[0]);
    }

    // Acts II and III's light and air (QuestLevelLighting.Act2.cs, .Act3.cs; partial methods).
    static partial void Act2(QuestBuildContext q);
    static partial void Act3(QuestBuildContext q);

    // ------------------------------------------------------------------ the moon

    /// <summary>
    /// One directional light, the only one that casts shadows. Its cookie lets it through in three places
    /// only (see QuestLevelLightAssets). MoonBeams also sets the shader globals the arena's effect shaders read.
    /// </summary>
    public static MoonBeams Moon(QuestBuildContext q)
    {
        // URP centres a directional cookie on the light, so the light stands over the middle of the cookie's rectangle.
        const float height = 12f;
        float v = (A.CookieV0 + A.CookieV1) * 0.5f;
        float sin = Mathf.Sin(A.MoonElevation * Mathf.Deg2Rad), cos = Mathf.Cos(A.MoonElevation * Mathf.Deg2Rad);
        var position = new Vector3((A.CookieX0 + A.CookieX1) * 0.5f, height, (v - height * cos) / sin);

        GameObject moonObject = ArenaSceneBuilder.Child("Moon", q.arena.lights, position);
        moonObject.transform.rotation = Quaternion.Euler(A.MoonElevation, 0f, 0f);
        var moon = moonObject.AddComponent<Light>();
        moon.type = LightType.Directional;
        moon.color = ArenaEditorUtil.Hex(A.Moon);
        moon.intensity = A.MoonIntensity;
        moon.shadows = LightShadows.Soft;
        moon.shadowStrength = 0.9f;
        moon.cookie = A.Cookie;
        UniversalAdditionalLightData data = moon.GetUniversalAdditionalLightData();
        data.lightCookieSize = new Vector2(A.CookieX1 - A.CookieX0, A.CookieV1 - A.CookieV0);
        data.lightCookieOffset = Vector2.zero;
        RenderSettings.sun = moon;

        var beams = moonObject.AddComponent<MoonBeams>();
        beams.moon = moon;
        beams.assets = q.arena.assets;
        beams.moonIntensity = A.MoonIntensity;                      // MoonBeams sets the light's intensity every frame
        beams.moonColor = moon.color;
        beams.windowRect = new Vector4(1000f, 1000f, 1f, 1f);       // no stained glass here: nothing is "inside a beam"
        beams.particleAmbient = new Color(0.25f, 0.23f, 0.21f);
        q.arena.moon = moon;
        q.arena.moonBeams = beams;
        return beams;
    }

    // ------------------------------------------------------------------ Room0_Hall: the lantern

    /// <summary>
    /// Dark: blue-black, one moonbeam on the lantern and the ember in it. Lit: the lantern is the key and the
    /// wall torches are weak, so the aisles and the ceiling stay in shadow; the cold beam stays as the complement.
    /// </summary>
    private static void Hall(Transform room)
    {
        Vector3 fire = L.Lantern + new Vector3(0f, 0.75f, 0f);
        Fire("LanternLight", room, fire, 14f, 11.5f);
        Halo("LanternHalo", room, fire, 2.4f, true);
        Billboard(Sheet("LanternEmber", room, L.Lantern + L.LanternFlame + Vector3.up * 0.06f, Quaternion.identity, new Vector2(0.5f, 0.5f), "M_QLightEmberGlint"));

        // The two torches nearest the lantern have a light each; the far ones share one in the nave.
        TorchLights(room, L.HallTorches, 1.1f, 5f, Vector2.zero, 2);
        // The fill, from the entrance behind the player: moon blue, so the faces the fire does not reach are
        // cool and the lit hall is not one orange hue. It comes up with the fire (a FlickerLight that hardly
        // flickers: RoomReactions keeps those dark until Ignite), so the dark hall stays as dark as it was.
        ArenaSceneBuilder.PointLight("EntranceFill", room, new Vector3(0.8f, 3.7f, -1.4f), A.Moon, 3f, 12f, 0.02f, 0f);

        // The lantern's shadows. Only the moon casts real ones, so the shadow each pillar would throw away
        // from the lantern is painted: a dark wedge on the floor behind it and a band up the wall.
        Vector3 lamp = L.Lantern + L.LanternFlame;
        for (int row = 1; row < L.PillarZ.Length; row++)        // the first pair stands behind the player
            for (int side = -1; side <= 1; side += 2)
            {
                // (The broken pillar's shadow is as much shorter as the pillar is.)
                bool broken = row == L.BrokenPillarRow && side == L.BrokenPillarSide;
                PillarShadow(room, lamp, new Vector3(side * L.PillarX, 0f, L.PillarZ[row]), side * (L.HallHalfWidth - 0.05f), broken ? 4.2f : 5.6f);
            }
        GroundShadow(room, new Vector3(L.Lantern.x, 0f, L.Lantern.z), 2.1f);     // under the lantern's own plinth

        // Moon: the pool on the lantern comes from the cookie; this is the little light the beam scatters
        // into the hall, so the nearest pillars and the floor can just be made out in the dark.
        Steady("MoonBounce", room, new Vector3(L.Lantern.x, 3.3f, L.Lantern.z - 1.1f), A.Moon, 1.5f, 8f);
        Shaft(room, A.PoolLantern, 2.3f, 5f, "M_QLightShaft");
        BeamDust(room, A.PoolLantern, 2.2f, 4.4f, 1.4f, 90, 1f);

        // The way on: cold air in the doorway to the cave.
        Sheet("DoorHaze", room, new Vector3(0f, 2.2f, L.HallEndZ + 0.3f), Quaternion.identity, new Vector2(3.8f, 4.8f), "M_QLightCoolHaze");
    }

    // ------------------------------------------------------------------ Room1_Chasm: the plank

    private const float PitLightY = -9f;
    private static readonly float[] PitFogY = { -4f, -7f, -10f };
    private static readonly string[] PitFogMaterial = { "M_QLightPitFogHigh", "M_QLightPitFogMid", "M_QLightPitFogLow" };

    /// <summary>
    /// Warm ledges against a cold abyss. The braziers are the key on the near ledge; the pit's lights hang so
    /// deep that the top two metres of the pit's walls stay black and the teal grows with the depth. From the
    /// station the player looks straight down into the bay on the right, so that is where the depth must read.
    /// </summary>
    private static void Chasm(Transform room)
    {
        foreach (Vector3 brazier in L.Braziers)
        {
            // A short reach: the ledge the braziers stand on is lit, the pit's far wall 5 m away hardly at all.
            Fire("BrazierLight", room, brazier + new Vector3(0f, 1.45f, 0f), 14f, 6.5f);
            Halo("BrazierHalo", room, brazier + new Vector3(0f, 1.35f, 0f), 1.7f, false, "M_QLightHaloSoft");
            Embers("BrazierEmbers", room, brazier + new Vector3(0f, 1.15f, 0f), 28);
        }
        TorchLights(room, L.ChasmTorches, 3.4f, 6.5f, new Vector2(1.7f, 2.6f), 2);
        // Rim: a low warm light on the far ledge, so its lip stands out above the black of the pit. It stands
        // right of the middle: the ledge's right half, its boulders and the ruined wall there are warm, the
        // left half is the cold back light's.
        Fire("FarLedgeGlow", room, new Vector3(1.9f, 1f, L.GapFarZ + 2f), 5f, 6.5f);

        // The pit: the gap under the bridge and the two bays that reach back beside the promontory.
        float pitNear = Mathf.Min(L.BayLeftZ, L.BayRightZ), pitMiddle = (pitNear + L.GapFarZ) * 0.5f;
        float gapMiddle = (L.GapNearZ + L.GapFarZ) * 0.5f;
        float bayX = (L.PromontoryRightX + L.ChasmHalfWidth) * 0.5f, bayZ = (L.BayRightZ + L.GapNearZ) * 0.5f;
        Steady("PitLight", room, new Vector3(0f, PitLightY, gapMiddle), A.PitTeal, 60f, 10.5f);
        Steady("PitLightBay", room, new Vector3(bayX, PitLightY - 0.5f, bayZ + 0.4f), A.PitTeal, 36f, 10f);
        // The one pit light that hangs high: close under the far wall's rim, it grazes the strata from below,
        // so the strip of far wall the station sees over the near edge is layered rock and not a dark band.
        Steady("PitRimGlow", room, new Vector3(1.4f, -3.2f, L.GapFarZ - 1.2f), A.PitTeal, 15f, 6.5f);
        // Back light: cold light over the far ledge's left half, raking along the left wall and down the
        // ruined wall beside the portal. The beds of the rock, the dripstone, the stalagmites and the ruin get
        // an outline, and the cave's far side is cold where the braziers' side is warm.
        Steady("CaveBackLight", room, new Vector3(-4.9f, 4.6f, L.GapFarZ + 1.5f), A.Moon, 11f, 10f);
        // Three fog banks lying in the pit, from deep teal under the rim to the glow far below, and a few big
        // slow puffs of mist between them so the banks do not read as flat sheets. (Where a bank runs into the
        // rock of the promontory it is inside the stone and not drawn.)
        var pitSize = new Vector2(2f * L.ChasmHalfWidth, L.GapFarZ - pitNear);
        for (int i = 0; i < PitFogY.Length; i++)
            Sheet("PitFog", room, new Vector3(0f, PitFogY[i], pitMiddle), Quaternion.identity, pitSize, PitFogMaterial[i], true);
        Mist("PitMist", room, new Vector3(1f, -6f, pitMiddle), new Vector3(11f, 2.5f, pitSize.y - 1.5f), 14);
        // Smaller puffs that well up to the rim in the gap itself: their tops show above the near edge.
        Mist("RimMist", room, new Vector3(0.6f, -1.5f, gapMiddle + 0.2f), new Vector3(12.5f, 1.1f, L.GapFarZ - L.GapNearZ - 1f), 10, 1.7f, 2.8f, "M_QLightRimMist");
        // The glow that rises along the far wall. From the bridgehead only its top shows above the near edge.
        Sheet("PitGlow", room, new Vector3(0f, -2.9f, L.GapFarZ - 0.7f), Quaternion.identity, new Vector2(2f * L.ChasmHalfWidth, 6.2f), "M_QLightPitGlow");

        // Moon: through the crack onto the plank and the near edge of the gap.
        Shaft(room, A.PoolPlank, 3.6f, 3.8f, "M_QLightShaftHigh");
        BeamDust(room, A.PoolPlank, 4.4f, 3.2f, 1f, 40, 0.6f);
        // Grit trickles off the edges and falls into the dark: off the bay's edge at the player's feet, where
        // the eye follows it down, and off the far ledge.
        Trickle("EdgeDust", room, new Vector3(L.PromontoryRightX + 0.25f, -0.03f, 15.9f), 1.8f, 16, 90f);       // along the path's right side
        Trickle("EdgeDust", room, new Vector3(-2.7f, -0.03f, L.GapFarZ - L.KerbOverhang - 0.06f), 1.2f, 10);
        Trickle("EdgeDust", room, new Vector3(2.9f, -0.03f, L.GapFarZ - L.KerbOverhang - 0.06f), 1.4f, 10);
    }

    // ------------------------------------------------------------------ Room2_Corridor: the barrier

    /// <summary>
    /// The barrier is the key and its light belongs to the effects: a small violet pool at its foot. Warm
    /// against it: a torch on each wall on the player's side, weak and short, so warm stone frames the cold
    /// wall of magic and the vault above stays black. A cold kicker from behind the camera catches the edges of
    /// the ribs; beyond the barrier the torchlight the broken barrier reveals.
    /// </summary>
    private static void Corridor(Transform room)
    {
        TorchLights(room, L.CorridorTorches, 6.5f, 7.5f, new Vector2(1.5f, 2.4f), 2);
        // (They reach back to the portal: the barrier is looked at from in front of it, 7.8 m away, and the
        // walls nearest the camera should still be warm stone and not a black frame.)
        TorchLights(room, L.CorridorNearTorches, 3f, 5.5f, new Vector2(1.2f, 1.9f), 2);
        // The barrier's light in the air in front of it. The effects part finds this card by its material and
        // lets it flicker and die with the wall.
        Sheet("BarrierHaze", room, new Vector3(0f, 2.1f, L.BarrierZ - 1.3f), Quaternion.identity, new Vector2(4.6f, 4.4f), "M_QLightBarrierHaze");
        warmGlows.Add(Sheet("TorchHaze", room, new Vector3(0f, 2.2f, L.BarrierZ + 2.3f), Quaternion.identity, new Vector2(4.2f, 4.4f), "M_QLightWarmHaze"));
        Steady("Kicker", room, new Vector3(0f, 3.2f, L.CorridorStartZ - 0.1f), A.Moon, 0.6f, 9f);
        // The sanctum's skylight as a cool glint at the end of the tunnel.
        Sheet("SanctumGlint", room, new Vector3(0f, 2.3f, L.CorridorEndZ + 0.4f), Quaternion.identity, new Vector2(3.6f, 4.4f), "M_QLightCoolHaze");
        Dust("Dust", room, new Vector3(0f, 2.1f, L.BarrierZ), Quaternion.identity, new Vector3(3.6f, 3.2f, 10f), 40, new Color(0.45f, 0.38f, 0.34f));
    }

    // ------------------------------------------------------------------ Room3_Sanctum: the crystal

    // Above the crystal's tip and a little toward the player: the dais below is not burnt out, the walls
    // get a weak light and the dome almost none.
    private static readonly Vector3 CrystalLamp = new Vector3(0f, 4.4f, 45.4f);

    /// <summary>
    /// Dim: one strong beam with dust on the dark crystal, a cold light on the wall behind it so its outline
    /// shows, candles as the warm accents, the dome lost in darkness. Restored: the crystal's lamp is the key
    /// and falls off before it reaches the dome; the wall crystals light the walls around them; god rays and
    /// light dancing on the floor. The candles stay warm.
    /// </summary>
    private static void Sanctum(QuestLevel level, Transform room)
    {
        Vector3 centre = L.SanctumCentre;
        // Candle groups: a halo on each, a light on the first two (the ones beside the entrance).
        for (int i = 0; i < L.CandleBlocks.Length; i++)
        {
            Vector3 flames = L.CandleBlocks[i] + Vector3.up * (L.CandleBlockHeight + 0.3f);
            // The light hangs above and in front of the candles (toward the player and the middle): right among
            // them it burnt the wax out to yellow and left the plinth's faces black.
            Vector3 lamp = flames + new Vector3(-Mathf.Sign(flames.x) * 0.45f, 0.35f, -0.5f);
            if (i < 2) ArenaSceneBuilder.PointLight("CandleLight", room, lamp, A.Fire, 2.2f, 4.5f, 0.12f, 0.015f);
            Halo("CandleHalo", room, flames, 0.9f);
        }
        // The censers that hang from the dome glow from within: the warm accents of the far half of the room,
        // which stay in the picture when the candles have left it (the victory view). No lights: halos only.
        foreach (Vector4 chain in L.Chains)
        {
            float hang = (QuestLevelMeshes.ChainLength + 0.34f) * chain.w / QuestLevelMeshes.ChainLength;
            Halo("CenserGlow", room, new Vector3(chain.x, chain.y - hang + 0.1f, chain.z), 0.7f);
        }
        // Far enough from the wall to give a soft pool on it and not a hot spot.
        Steady("BackLight", room, new Vector3(0f, 3.6f, centre.z + L.SanctumApothem - 3.4f), A.Moon, 10f, 9f);
        // A little cold light on the back of the two far niches, behind their crystals: before the restoration
        // the dark shards stand off it as crystals, and not as a black fan on a black wall.
        foreach (int k in L.StatueWalls)
        {
            Vector3 outward = L.SanctumWallDirection(k);
            Vector3 nicheBack = centre + outward * (L.SanctumApothem + L.NicheDepth - 0.03f) + Vector3.up * (L.WallCrystalHeight + 0.2f);
            Sheet("NicheGlow", room, nicheBack, Quaternion.LookRotation(outward), new Vector2(2.6f, 2.4f), "M_QLightNicheHaze");
        }
        Billboard(Sheet("CrystalBackHaze", room, L.Crystal + new Vector3(0f, 1.5f, 1.7f), Quaternion.identity, new Vector2(5.5f, 6.5f), "M_QLightBackHaze"));
        Shaft(room, A.PoolCrystal, 3.4f, 5.6f, "M_QLightShaftStrong");
        BeamDust(room, A.PoolCrystal, 3.4f, 5f, 2.2f, 130, 1f);

        // ---- what only shines once the crystal is restored. The lights are saved at full strength and the
        //      glows with their full colour; the effects part (QuestLighting.cs) switches them off at the
        //      start and raises them as a wave outward from the crystal. Index 0 must be the crystal's lamp.
        var lights = new List<Light> { Steady("CrystalLight", room, CrystalLamp, A.CrystalTeal, 14f, 12f) };
        foreach (int k in L.WallCrystalWalls)
        {
            Vector3 outward = L.SanctumWallDirection(k);
            Vector3 onWall = centre + outward * L.SanctumApothem + Vector3.up * L.WallCrystalHeight;
            lights.Add(Steady("WallCrystalLight", room, onWall - outward * 1.4f + Vector3.up * 0.2f, A.CrystalTeal, 7.5f, 6.5f));
        }
        level.restoredLights = lights.ToArray();

        // The room builder's glows (rune ring, channels, wall crystals) stay; the air's are added.
        var glows = new List<Renderer>();
        foreach (Renderer glow in level.restoredGlows)
            if (glow != null) glows.Add(glow);
        Vector3 core = L.Crystal + L.CrystalCore;
        glows.Add(Billboard(Sheet("GodRays", room, core, Quaternion.identity, new Vector2(11f, 11f), "M_QLightRays")));
        MeshRenderer caustics = Sheet("FloorCaustics", room, new Vector3(centre.x, 0.02f, centre.z), Quaternion.identity,
                                      new Vector2(2f * L.SanctumApothem, 2f * L.SanctumApothem), "M_QLightCaustics", true);
        caustics.gameObject.layer = ArenaLayers.FloorDecal;
        glows.Add(caustics);
        level.restoredGlows = glows.ToArray();
    }
}
