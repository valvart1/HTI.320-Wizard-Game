using UnityEngine;

// The castle seen from outside, for the title screen (QuestLevel.castleExterior, titlePose, titleDive): one place for
// every number the exterior's meshes, its objects and its checks use. The exterior sits on the quest's own layout, so
// the dive lands where the quest really is:
//
//   the temple (Act I)   y 0, z -3 .. 54, inside the crag; its gate (where the dive ends) stands out of the crag's south
//                        face, its front at z -10.6, a terrace in front of it at y 0 (x -7.5 .. 7.5, z -19.5 .. -10.6)
//   the upper ward       ground y 14 over the temple, curtain walls with round towers, the chapel and two halls
//   the keep             over the stair and the gate chamber: x -10.5 .. 10.5, z 56 .. 76, its north face the yard's front
//   the yard             the quest's Room6_Yard: y 6, z 76 .. 108, its walls, the ruin, the gatehouse (QuestLevelLayout.Act3)
//   the mountain         behind the yard: the quest's cliff with the cave's mouth, then a snowy shoulder rising behind
//   the crag             from the castle's grounds down to y -75, into the cloud deck (TITLE FX's clouds, top CloudDeck)
//   the far range        a ring of snowy peaks 300 .. 2000 m out, low behind the castle and high at both sides of the
//                        title's picture, so the sky above the castle stays free for the title's letters
public static partial class QuestLevelLayout
{
    // ------------------------------------------------------------------ the clouds and the crag
    public const float CloudDeck = -18f;              // the top of the sea of cloud the crag rises out of (TITLE FX)
    public const float CragBottom = -75f;             // the rock goes on down to here, well inside the clouds

    // ------------------------------------------------------------------ the temple's gate and its terrace
    public const float TerraceY = 0f;
    public const float TerraceFrontZ = -19.5f, TerraceHalfWidth = 7.5f;
    public const float TempleGateFrontZ = -10.6f, TempleGateBackZ = -3.2f;  // the gate building stands out of the crag
    public const float TempleGateHalfWidth = 5.4f, TempleGateTop = 9.6f;
    public const float TempleDoorHalfWidth = 1.6f, TempleDoorSpring = 3.1f;   // a round head: the apex 4.7 m up
    public const float TempleDoorDepth = 0.9f;                                 // the doorway's reveal; the leaves stand in it

    // ------------------------------------------------------------------ the upper ward over the temple
    public const float UpperWard = 14f;               // its ground
    public const float UpperWalk = 23f;               // the wall-walk (each stretch a little higher or lower)
    public const float UpperWallThickness = 3f;

    /// <summary>How a tower ends: a round one under a slate cone or battlemented, a square one under a pyramid or battlemented.</summary>
    public enum TowerKind { RoundCone, RoundBattlement, SquarePyramid, SquareBattlement }

    /// <summary>A tower: plan position, radius (half the side of a square one), its foot, the top of its wall (world y), the height of its roof (0 = battlements).</summary>
    public struct CastleTower
    {
        public Vector2 at;
        public float radius, top, roof, foot;
        public TowerKind kind;

        public CastleTower(float x, float z, float radius, float foot, float top, float roof, TowerKind kind = TowerKind.RoundCone)
        {
            at = new Vector2(x, z);
            this.radius = radius;
            this.foot = foot;
            this.top = top;
            this.roof = roof;
            this.kind = kind;
        }
    }

    // The upper ward's ring, from the keep's south-west corner round by the prow to its south-east corner (towers at
    // the corners: the walls run from tower to tower). No two alike: built over centuries, as real castles were.
    public static readonly CastleTower[] UpperTowers =
    {
        new CastleTower(-16.2f, 46.6f, 3.3f, 2f, 27.2f, 0f, TowerKind.SquareBattlement),
        new CastleTower(-17.3f, 24.6f, 3.0f, 2f, 26.4f, 7.2f, TowerKind.RoundCone),
        new CastleTower(-10.8f, -1.3f, 4.7f, 4f, 33.6f, 9.4f, TowerKind.RoundCone),
        new CastleTower(9.6f, -2.6f, 3.5f, 4f, 27.4f, 0f, TowerKind.RoundBattlement),
        new CastleTower(16.6f, 20.8f, 3.1f, 2f, 29.2f, 6.2f, TowerKind.SquarePyramid),
        new CastleTower(15.4f, 48.6f, 2.9f, 2f, 25.6f, 8.6f, TowerKind.RoundCone),
    };

    // ------------------------------------------------------------------ the keep
    public const float KeepHalfWidth = 10.5f, KeepZ0 = 56f, KeepZ1 = 76f;
    public const float KeepTop = 44f;                 // the wall-walk behind its battlements
    // One stair turret at the keep's south-west corner rises over its roof; a small bartizan hangs at its north-east corner.
    public const float KeepTurretRadius = 2.5f, KeepTurretFrom = 30f, KeepTurretTop = 51.5f, KeepTurretRoof = 7.2f;
    public const float KeepRoofRidge = 53f;           // its hipped roof's ridge

    // ------------------------------------------------------------------ the yard seen from outside (QuestLevelLayout.Act3)
    public static readonly CastleTower[] YardTowers =
    {
        new CastleTower(-17.8f, 77f, 3.9f, -4f, 23.4f, 7.4f, TowerKind.RoundCone),          // the front-left corner
        new CastleTower(19.6f, 76.8f, 3.3f, -4f, 20.2f, 0f, TowerKind.RoundBattlement),     // the front-right (the right wall's corner still stands)
        new CastleTower(-18.4f, 104.2f, 2.9f, -2f, 21f, 5.4f, TowerKind.SquarePyramid),     // where the left wall meets the cliff
    };

    // ------------------------------------------------------------------ the title's view and the dive

    // The camera's pose for the title: high in the night sky south-west of the castle, looking north-east
    // over it: the castle on its crag in the lower middle of the picture, the mountain behind it, the far range low
    // behind and high at both sides, the moon at the upper right, the sky above the castle free for the letters.
    public static readonly Vector3 TitlePosition = new Vector3(-87.5f, 61.5f, -40f);
    public const float TitlePitch = 8.5f, TitleYaw = 46f;          // degrees down, degrees right of +z

    // The dive (QuestEvents.TitleDiveSeconds): from the title's pose down round the crag's prow to the temple's gate,
    // ending 5 m in front of its door, looking along +z as station 0 does, so the cut to the hall under the black is not seen.
    public static readonly (Vector3 at, float pitch, float yaw)[] TitleDive =
    {
        (new Vector3(-72f, 49f, -42f), 13f, 45f),
        (new Vector3(-52f, 33f, -40f), 16f, 40f),
        (new Vector3(-30f, 19f, -34f), 14f, 30f),
        (new Vector3(-11f, 8f, -28f), 8f, 14f),
        (new Vector3(0f, 2.6f, -16.9f), 2f, 0f),
    };

    // The title's sky (the exterior's own dome; the quest's yard keeps its own): the moon's disc beside the letters,
    // at the upper right of the title's picture, over the high side of the range.
    public const float TitleMoonAz = 80f, TitleMoonElevation = 14f;        // degrees from +z toward +x, degrees up
    public const float TitleMoonSize = 3.4f;                              // its disc, degrees across

    /// <summary>Toward the title's moon (a unit vector).</summary>
    public static Vector3 TitleMoonDir
    {
        get
        {
            float a = TitleMoonAz * Mathf.Deg2Rad, e = TitleMoonElevation * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
        }
    }

    // The title's key light (the scene's one moon light, QuestLevel.moon, turned while the title shows): from the south,
    // a little from the camera's right, so the castle's south faces are bright and its west faces in shadow; a picture's
    // light, as the yard's (its disc stands where the player sees it, its light where it models the forms best).
    public const float TitleLightAz = 178f, TitleLightElevation = 28f;
    public const int TitleLightColor = 0xA9BEEA;
    public const float TitleLightIntensity = 3.3f;

    /// <summary>The direction the title's light shines in (from the light toward the scene).</summary>
    public static Vector3 TitleLightForward
    {
        get
        {
            float a = TitleLightAz * Mathf.Deg2Rad, e = TitleLightElevation * Mathf.Deg2Rad;
            return -new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
        }
    }

    // The title's far clip: the far range reaches 2000 m from the castle.
    public const float TitleFarClip = 2600f;

    /// <summary>
    /// The title's night sky toward 'dir': deep blue-black overhead, a pale moonlit haze low over the cloud deck, brighter
    /// round the title's moon (as QuestLevelLayout.VistaSkyTint does for the yard's moon); dimmer below the horizon.
    /// </summary>
    public static Color TitleSkyTint(Vector3 dir)
    {
        float el = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f));
        float low = Mathf.Exp(-Mathf.Max(0f, el) * 3.6f);
        var zenith = new Color(0.014f, 0.022f, 0.052f);
        var horizon = new Color(0.135f, 0.17f, 0.26f);
        Color c = Color.Lerp(zenith, horizon, low);
        float toMoon = Vector3.Dot(dir.normalized, TitleMoonDir);
        var moonish = new Color(0.55f, 0.62f, 0.78f);
        c += moonish * (0.17f * Mathf.Pow(Mathf.Max(0f, (toMoon + 0.3f) / 1.3f), 3f) + 0.42f * Mathf.Pow(Mathf.Max(0f, toMoon), 18f));
        // Under the horizon the haze holds (the fog's colour, QuestLevelBuilder.Castle): the far range's feet, deep in the
        // clouds, fade into it rather than into a dark sky.
        return c;
    }
}
