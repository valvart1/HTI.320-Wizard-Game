using UnityEngine;

// Act II's numbers (QUEST-SPEC-ACTS-2-3.md 3.5, 4.1, 4.2, 8.3): the sanctum's stair door and the vision's round
// panel, Room4_Stairs (a closed shaft, two flights and a landing), Room5_GateChamber (the key on its chain, the
// iron gate and its lock), station 7 and path 8.
//
//   Room4_Stairs        z 54 .. 65.8   x -1.2 .. 1.2; flight 1 z 54.6-59.0 (y 0 to 3.0), the landing to 61.4,
//                                      flight 2 to 65.8 (y 3.0 to 6.0); 17 risers of 0.176 m and treads of 0.26 m
//   Room5_GateChamber   z 65.8 .. 76   floor y 6.0, half width 3.0, vault 7.0 m; the gate at z 76 (3.6 x 4.6 m)
public static partial class QuestLevelLayout
{
    // ------------------------------------------------------------------ the sanctum's far wall (Room3_Sanctum)
    // The stair door: the far wall under its round panel splits into two stone leaves (each 1.2 x 3.2 m); the
    // leaves carry the wall's own stones, cut out of the wall's mesh, so shut they are the wall. Each leaf's hinge
    // is the outer corner of its front face (x -+1.2 at z 54, on the floor); open (88 degrees, FX) a leaf lies in a
    // pocket in the shaft's side wall (x 1.2 .. 1.56, z 54 .. 55.3), flush with the wall.
    public const float StairDoorHalfWidth = 1.2f, StairDoorHeight = 3.2f, StairDoorZ = 54f;
    public const float StairLeafThickness = 0.32f;
    public const float StairPocketDepth = 0.36f, StairPocketEndZ = 55.3f;
    // The vision's round panel (VisionCard): a stone roundel set up in front of the frieze and the cornice, above
    // the crystal as seen from Station3_Sanctum (FX's request: its centre about y 6.6-6.9; the HUD's card steps
    // aside during the vision). Upright (the dome leans in over it), its face at z 53.05; its drum reaches back
    // into the wall. Built under the VisionCard anchor, so short (which hides the anchor) shows today's wall.
    public static readonly Vector3 VisionCentre = new Vector3(0f, 7.0f, 53.05f);
    public const float VisionRadius = 1.2f, VisionRing = 0.3f, VisionBackZ = 54.0f;
    // FX's card stands 0.6 m in front of the anchor: the anchor 0.5 m behind the face puts it 0.1 m in front of it.
    public static readonly Vector3 VisionAnchor = VisionCentre + new Vector3(0f, 0f, 0.5f);

    // ------------------------------------------------------------------ Room4_Stairs
    public const float StairHalfWidth = 1.2f;
    public const int StairRisers = 17;
    public const float StairRise = 3.0f / StairRisers, StairRun = 4.4f / StairRisers;
    public const float Flight1Z = 54.6f, LandingZ = 59.0f, Flight2Z = 61.4f, StairTopZ = 65.8f;
    public const float LandingY = 3.0f, StairTopY = 6.0f;
    // The barrel vault: 3.0 m above the pitch line, but never lower than over the door's lintel at the foot.
    public const float StairVaultAbovePitch = 3.0f, StairVaultLowestSpring = 3.25f;
    public static readonly Vector3 StairsLanding = new Vector3(0f, 4.62f, 60.2f);
    // The eye on the flights: this far above the pitch line, so it is 1.52-1.72 m above the step under it.
    public const float StairEyeAbovePitch = 1.72f;
    // The torches: one on the landing's left wall, one on the right wall at the top (2 point lights).
    public static readonly Torch[] StairTorches =
    {
        new Torch(-1.05f, 4.95f, 60.2f, Vector3.right, 0.15f),
        new Torch(1.05f, 7.95f, 65.0f, Vector3.left, 0.55f),
    };

    // ------------------------------------------------------------------ Room5_GateChamber
    public const float GateChamberZ = 65.8f, GateChamberHalfWidth = 3f, GateChamberSpring = 4f, GateFloor = 6f;
    public const float GateChamberHeight = 7f;
    public const float GateEndZ = 76f;                          // the gate's plane (the yard's front wall begins here)
    // The gate: two iron leaves (1.8 x 4.6 m), each hinged at its outer jamb at the floor, its plate on the
    // chamber's side of the plane (z 75.88 .. 76), so it swings into the yard's reveal (z 76 .. 78).
    public const float GateLeafThickness = 0.12f, GateLeafWidth = 1.8f, GateLeafHeight = 4.6f;
    // Three transverse ribs under the vault.
    public static readonly float[] GateRibZ = { 68.4f, 71.0f, 73.6f };
    public const float GateRibWidth = 0.42f, GateRibDepth = 0.16f;
    // The key's middle, hanging. Polish, 22 Nov (the critics: "small, unlit and dark, high on the left; a first-time
    // player looks at the gate"): lower and nearer the line of sight (was (-1.8, 9.2, 73.6): 3.2 m up), 2.55 m up.
    public static readonly Vector3 GateKeyHang = new Vector3(-1.5f, 8.55f, 73.6f);
    public const float GateKeyLength = 0.62f;
    // The vault over the key (x -1.8): the hook there; the chain from it to the key's bow.
    public static float GateVaultY(float x) => GateFloor + GateChamberSpring + Mathf.Sqrt(Mathf.Max(0f, GateChamberHalfWidth * GateChamberHalfWidth - x * x));
    // The lock on the right leaf (its keyhole plate 0.1 m in front of the leaf); GateKeySlot is the key's pose in it.
    public static readonly Vector3 GateLock = new Vector3(0.5f, 7.3f, 75.9f);
    public const float GateLockDepth = 0.12f;
    public static readonly Vector3 GateKeyPlaneAt = new Vector3(0f, GateFloor, 74.5f);
    public static readonly Vector2 GateKeyPlaneMin = new Vector2(-2.6f, 0.5f), GateKeyPlaneMax = new Vector2(2.6f, 4.0f);
    public static readonly Torch[] GateTorchesAct2 =
    {
        new Torch(-2.85f, 8.55f, 70.2f, Vector3.right, 0.75f),
        new Torch(2.85f, 8.55f, 72.4f, Vector3.left, 0.9f),
    };
    // GateShades (full only, not in this build): their points about 8.5 m ahead of the station, by the gate.
    public static readonly Vector3 ShadeStart1At = new Vector3(-1.1f, GateFloor, 75.1f), ShadeStart2At = new Vector3(1.1f, GateFloor, 75.1f);
    public static readonly Vector3 StationGate = new Vector3(0f, 7.62f, 66.6f);
    public const float StationGatePitch = -6f;

    // ------------------------------------------------------------------ path 8: Station3_Sanctum to Station7_Gate
    public const float Path8Seconds = 15f;

    /// <summary>Height of the pitch line (the steps' nosings) at z: 0 before the stair, 6.0 at the top.</summary>
    public static float StairPitchY(float z)
    {
        if (z <= Flight1Z) return 0f;
        if (z <= LandingZ) return (z - Flight1Z) * LandingY / (LandingZ - Flight1Z);
        if (z <= Flight2Z) return LandingY;
        if (z <= StairTopZ) return LandingY + (z - Flight2Z) * (StairTopY - LandingY) / (StairTopZ - Flight2Z);
        return StairTopY;
    }

    /// <summary>Height of the tread under z (the step a person standing there stands on).</summary>
    public static float StairStepY(float z)
    {
        if (z < Flight1Z) return 0f;
        if (z < LandingZ) return Mathf.Min(LandingY, (Mathf.Floor((z - Flight1Z) / StairRun) + 1f) * StairRise);
        if (z < Flight2Z) return LandingY;
        if (z < StairTopZ) return Mathf.Min(StairTopY, LandingY + (Mathf.Floor((z - Flight2Z) / StairRun) + 1f) * StairRise);
        return StairTopY;
    }

    /// <summary>The shaft's vault springs this high at z (its crown is the half width above).</summary>
    public static float StairSpringY(float z) => Mathf.Max(StairVaultLowestSpring, StairPitchY(z) + StairVaultAbovePitch - StairHalfWidth);

    private static float Flight1Eye(float z) => StairEyeAbovePitch + (z - Flight1Z) * LandingY / (LandingZ - Flight1Z);
    private static float Flight2Eye(float z) => LandingY + StairEyeAbovePitch + (z - Flight2Z) * (StairTopY - LandingY) / (StairTopZ - Flight2Z);

    /// <summary>
    /// Path 8's waypoints (position, pitch down +, yaw right +) before and after StairsLanding (the waypoint
    /// where the rooms swap): left round the dais with the crystal on the right, through the far wall, up both
    /// flights looking about 20 degrees up. Spaced evenly (the mover's curve keeps its speed so), turning at most
    /// 4 degrees between neighbours; checked in QuestLevelBuilder.Act2Checks.
    /// </summary>
    public static readonly (Vector3 at, float pitch, float yaw)[] Path8Before =
    {
        (new Vector3(-1.9f, Eye, 41.0f), -3f, 3f),
        (new Vector3(-3.55f, Eye, 43.3f), -2f, 7f),
        (new Vector3(-3.95f, Eye, 46.2f), -2f, 10f),
        (new Vector3(-3.35f, Eye, 49.0f), -3f, 10f),
        (new Vector3(-1.95f, Eye, 51.25f), -4f, 7f),     // polish, 22 Nov: 0.25-0.35 m farther from the round panel's
        (new Vector3(-0.65f, Eye, 52.95f), -6f, 3f),     // ring stones by the door (the view grazed them; was -2.2 / -1.0)
        (new Vector3(0f, 1.65f, 54.4f), -9f, 0f),
        (new Vector3(0f, Flight1Eye(55.5f), 55.5f), -13f, 0f),
        (new Vector3(0f, Flight1Eye(57.0f), 57.0f), -17f, 0f),
        (new Vector3(0f, Flight1Eye(58.5f), 58.5f), -19f, 0f),
        (new Vector3(0f, 4.70f, 59.35f), -19f, 0f),
    };
    public const float StairsLandingPitch = -18f;
    public static readonly (Vector3 at, float pitch, float yaw)[] Path8After =
    {
        (new Vector3(0f, 4.64f, 61.2f), -18f, 0f),
        (new Vector3(0f, Flight2Eye(62.4f), 62.4f), -19f, 0f),
        (new Vector3(0f, Flight2Eye(63.8f), 63.8f), -18f, 0f),
        (new Vector3(0f, Flight2Eye(65.35f), 65.35f), -14f, 0f),
        (new Vector3(0f, 7.63f, 65.95f), -10f, 0f),
    };
}
