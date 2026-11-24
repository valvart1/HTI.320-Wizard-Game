using System.Collections.Generic;
using UnityEngine;

// The open yard (a team decision of 21 Nov 2026, QUEST-SPEC-ACTS-2-3.md 5.0 and 8.3's Room6_Yard): the castle
// stands high on a mountain shoulder. The right-hand curtain wall stands at the edge of a sheer drop (a full wall since
// idea 2 of 23 Nov; the boss smashes a hole through it as it arrives, QuestLevelBuilder.WallBreach.cs), and over it,
// then through the hole, the view opens onto a moonlit range: two rows of snow-lit peaks inside the far clip, a sea of
// cloud in the valley, the farthest ranges painted into the sky's band round the horizon.
//
//   the ridges    a 1 m height field over the sector VistaAz0 .. VistaAz1 degrees (0 = +z, 90 = +x) round
//                 VistaCentre, radius VistaR0 .. reach: a near row (41 m out, 47 toward station 9's side) and a far
//                 row (56, 66) with great peaks, clamped so that no vertex lies past the far clip from any pose in
//                 the yard (VistaPoses, station 8 turned after the flying boss included).
//   the clouds    a soft sea of cloud at about y 4.6 in the same sector, from below the drop out to the far row.
//   the sky       a dome of 20 m that follows the camera (QuestSkyDome) and is drawn before everything else, so
//                 every ridge stands in front of it whatever its distance; its band round the horizon holds the
//                 painted far ranges and the cloud sea's far edge.
public static partial class QuestLevelLayout
{
    // ------------------------------------------------------------------ the ridges and the clouds
    public static readonly Vector3 VistaCentre = new Vector3(8f, 0f, 94f);
    public const float VistaAz0 = 18f, VistaAz1 = 112f;                // the sector (degrees from +z toward +x)
    public const float VistaR0 = 30f, VistaR1 = 84f;
    public const int VistaAzCells = 150;                                // azimuth columns (each column's radii: QuestLevelMeshes.VistaRadii)
    public const float VistaRowNear = 41f, VistaRowFar = 56f;           // the two rows' middle radius (inside the far clip of
                                                                        // station 8's view turned 30 deg right after the boss)
    public const float VistaValley = -4f;                              // the valley's floor (under the clouds)
    public const float CloudSea = 4.6f;                                 // the cloud sea's mean height
    public const float VistaFarClip = 77.5f;                            // no ridge vertex beyond this view depth (far clip 80)

    // ------------------------------------------------------------------ the sky
    public const float VistaSkyRadius = 20f;
    public const float VistaBandLow = -16f, VistaBandHigh = 36f;        // the painted band round the horizon (degrees; 24 until the
                                                                        // polish of 22 Nov: the great range behind the rows reaches ~30)
    public const float VistaBandFade0 = 27f, VistaBandFade1 = 35f;      // the band hands over to the starry dome here (was 11 .. 22)
    public const float SkyStarTextureMean = 0.28f;                      // T_QSkyNight's mean level (its cloud and stars)

    /// <summary>Where the yard's moon shines from (a unit vector toward it).</summary>
    public static Vector3 MoonFrom => -(Quaternion.Euler(MoonYardElevation, MoonYardYaw, 0f) * Vector3.forward);

    // The moon the player SEES (polish, 22 Nov; the critics: "no moon is visible anywhere in the fight"): its disc and
    // halo stand in the sky front right, over the range right of the great peak beside the gatehouse, where the boss
    // circles (station 8's view from yaw 12 has it toward its right edge, the circling and the dive pass in front of it).
    // It is a picture with no light of its own: the key light (MoonFrom) stays behind the player's right shoulder so the
    // dragon's front, the gatehouse and the portcullis stay lit. The sky's glow and the cloud sea's sheen follow the seen
    // moon; the ridges' and the ranges' moonlit flanks follow the key light.
    // Since the full right-hand wall (idea 2, 23 Nov; it was azimuth 50, 20 up, where the new merlons hid all but a cap of
    // the disc before the fight) it stands in a narrow window of station 8's view, which the fight keeps while the boss is
    // on the ground: over the wall's merlons (the whole disc, with the Keeper's k08 line; the wall stands lower in the
    // view the farther left), below the HUD's stage card (top middle; YOUR WARD, top right, reaches lower than the wall
    // allows there), and right of the great peak beside the gatehouse (the painted band's far peak at azimuth 36,
    // QuestLevelMaterials.Vista.cs: the disc is drawn over the band, so it must not overlap a peak). Recorded at
    // 960 x 540: the disc's bottom about 3 px over the merlons, its top 1-4 px below the card's bottom edge in the fight,
    // its edge about 4 px from the peak's flank. The cost: the attack cue's hint under the card ("Fire! Draw a circle",
    // x 0.18 .. 0.82, from each wind-up to the attack's end) now lies over the disc (it showed right of it at azimuth 50).
    // After the arrival the disc stands in the top of the hole the boss smashed, until the walk to station 9 (MoonGate*).
    public const float MoonSkyAz = 44f, MoonSkyElevation = 21.7f;
    // The rules QuestLevelBuilder.Vista.cs checks the seen moon by, from station 8: before the fight the whole disc and this
    // much sky round it (degrees) stand over the right-hand wall's merlons; in the fight (the same view, the HUD on) the
    // disc's top stays below the HUD's panels along the top of the frame (viewport y: the stage card's bottom edge is at
    // about 0.814 at 960 x 540, YOUR WARD's at 0.843).
    public const float MoonWallClearance = 0.25f, MoonHudTop = 0.81f;
    public const float MoonDiscFill = 0.84f;                            // the bright disc's share of its card (QuestLevelMaterials.Act3's T_QMoon)

    // The seen moon from station 9, at the portcullis, the boss's death and "It is over" (the fixes of 23 Nov: "the climax
    // loses the yard's moon"). No one place in the sky serves both stations: from station 9 the gatehouse's right tower
    // hides everything left of azimuth 46.7 (MoonSkyAz included), and right of about 45 station 8's view has no room
    // between the wall's merlons and the HUD. So the disc and its halo are cheated, as a film moves its moon between two
    // set-ups: QuestSkyMoon (on the sky's dome) slides them from MoonSkyAz/MoonSkyElevation to these as the camera walks
    // from station 8 to station 9 (path 10, 5 s, the view turning 13 degrees and walking 12 m: the slide does not show),
    // and keeps them there past station 9. Azimuth 50, 20 up is where the polish of 22 Nov had the moon for the whole yard:
    // in station 9's view right of the tower, left of the great peak's flank, over the stump the boss left of the wall
    // between the hole and the tower (QuestLevelLayout.Act3's BreachOutline), and under the step's hint ("Bring it down
    // before it rises", under the stage card: its bottom at viewport y MoonHintBottom from x MoonHintLeft to MoonHintRight).
    public const float MoonGateAz = 50f, MoonGateElevation = 20f;
    public const float MoonHintBottom = 0.72f, MoonHintLeft = 0.18f, MoonHintRight = 0.82f;

    /// <summary>The seen moon's direction from station 9 on (a unit vector; MoonGateAz, MoonGateElevation).</summary>
    public static Vector3 MoonGateDir => SkyDir(MoonGateAz, MoonGateElevation);

    /// <summary>A direction in the sky: azimuth (degrees from +z toward +x) and elevation (a unit vector).</summary>
    public static Vector3 SkyDir(float azimuth, float elevation)
    {
        float a = azimuth * Mathf.Deg2Rad, e = elevation * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
    }

    /// <summary>Station 9's camera (QuestLevelBuilder.Act3 places it 1.5 m back along its view from StationGatehouse).</summary>
    public static Vector3 Station9Camera => StationGatehouse - Quaternion.Euler(0f, StationGatehouseYaw, 0f) * Vector3.forward * 1.5f;

    /// <summary>Toward the moon's disc in the sky (a unit vector).</summary>
    public static Vector3 MoonSkyDir => SkyDir(MoonSkyAz, MoonSkyElevation);

    /// <summary>
    /// The night sky's colour toward 'dir' (above the horizon): deep blue-black overhead, a pale moonlit haze low
    /// over the cloud sea, the whole sky brighter on the moon's side (front right, round the seen moon's disc).
    /// The sky band's picture and the starry dome's vertex colours both use it, so they meet without a seam.
    /// </summary>
    public static Color VistaSkyTint(Vector3 dir)
    {
        float el = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f));
        float low = Mathf.Exp(-Mathf.Max(0f, el) * 4.2f);
        var zenith = new Color(0.016f, 0.026f, 0.058f);
        var horizon = new Color(0.150f, 0.192f, 0.285f);
        Color c = Color.Lerp(zenith, horizon, low);
        float toMoon = Vector3.Dot(dir.normalized, MoonSkyDir);
        var moonish = new Color(0.55f, 0.62f, 0.78f);
        c += moonish * (0.20f * Mathf.Pow(Mathf.Max(0f, (toMoon + 0.35f) / 1.35f), 2.6f) + 0.45f * Mathf.Pow(Mathf.Max(0f, toMoon), 14f));
        return c;
    }

    /// <summary>
    /// The poses the yard is seen from (stations 8 and 9, paths 9-11 and the tour's yard views), with their
    /// forward directions: the ridges are clamped inside the far clip from every one, and VistaChecks checks it.
    /// Station 9 as QuestLevelBuilder.Act3 places it (1.5 m back along its view, pitch -11).
    /// </summary>
    public static List<(Vector3 at, Quaternion look)> VistaPoses()
    {
        var poses = new List<(Vector3, Quaternion)>();
        Vector3 station9 = StationGatehouse - Quaternion.Euler(0f, StationGatehouseYaw, 0f) * Vector3.forward * 1.5f;
        poses.Add((StationYard, Quaternion.Euler(StationYardPitch, StationYardYaw, 0f)));
        poses.Add((station9, Quaternion.Euler(-11f, StationGatehouseYaw, 0f)));
        foreach (var w in Path9) poses.Add((w.at, Quaternion.Euler(w.pitch, w.yaw, 0f)));
        foreach (var w in Path10) poses.Add((w.at, Quaternion.Euler(w.pitch, w.yaw, 0f)));
        for (int i = 0; i < 5; i++) poses.Add((Path11[i].at, Quaternion.Euler(Path11[i].pitch, Path11[i].yaw, 0f)));
        // Between station 8 and 9 (the tour's yard-crash view) and a little round station 9 (the camera's sway).
        poses.Add((Vector3.Lerp(StationYard, station9, 0.55f), Quaternion.Euler(Mathf.Lerp(StationYardPitch, -11f, 0.55f), 16f, 0f)));
        poses.Add((station9, Quaternion.Euler(-11f, StationGatehouseYaw + 8f, 0f)));
        // Station 8 while the view follows the flying boss (GAMEPLAY's QuestDragon.Look.cs: up to 30 deg right of the
        // station's view, 18 deg up; the station looks StationYardYaw to the right since the polish of 22 Nov).
        foreach (float yaw in new[] { 8f, 15f, 22f, 30f, 36f, 42f })
            foreach (float up in new[] { 0f, 9f, 18f })
                poses.Add((StationYard, Quaternion.Euler(StationYardPitch - up, yaw, 0f)));
        return poses;
    }
}
