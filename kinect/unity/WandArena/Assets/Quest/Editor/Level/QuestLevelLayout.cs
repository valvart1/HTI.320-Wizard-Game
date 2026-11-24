using UnityEngine;

/// <summary>
/// Where things stand in the temple, in metres (QUEST-SPEC.md section 2). The way runs along +z, every floor
/// is y = 0, the player's eye is 1.62 m up. The mesh generators and the level's scene builder both read this,
/// so a position is only written down once. (The moon, its three pools of light and every lamp are
/// QuestLevelLighting's and QuestLevelLightAssets'.)
///
///   Room0_Hall      z -3 .. 12     pillared entrance hall, the lantern
///   Room1_Chasm     z 12.6 .. 26   cave with the gap (17.5 .. 21.5), the plank. The near ledge is a
///                                  promontory: right of it the pit comes back almost to the doorway
///   Room2_Corridor  z 26 .. 38     vaulted corridor, the barrier at z = 32
///   Room3_Sanctum   z 38 .. 54     octagon around (0, 46), the crystal on its dais
/// The dragon storyline adds to Act I by length (QUEST-SPEC-ACTS-2-3.md 8.3; the end of this file): the code
/// door in the hall's doorway, the breach in the corridor's vault at z 34.3-36.6 with the dark chamber above
/// it and the heap of rubble under it, and stations 5 and 6. Short has none of them.
/// </summary>
public static partial class QuestLevelLayout
{
    public const float Eye = 1.62f;

    // ------------------------------------------------------------------ Room0_Hall
    public const float HallHalfWidth = 5f, HallBackZ = -3f, HallEndZ = 12f, HallHeight = 7f;
    public const float EndWallThickness = 0.6f;                 // the doorway's reveal: z 12 .. 12.6
    public const float DoorHalfWidth = 1.5f, DoorSpring = 2.1f, DoorApex = 4.2f;
    public const float PillarX = 3.4f;
    public static readonly float[] PillarZ = { -0.2f, 4.2f, 8.6f };
    public const float PillarTop = 5.16f;                       // top of the abacus: the beams rest here
    public const float PathHalfWidth = 0.5f;                    // the pale marble strip that leads through the temple

    public static readonly Vector3 Lantern = new Vector3(-0.9f, 0.9f, 4.5f);    // the Lantern object: on top of the pedestal
    public const float PedestalWidth = 0.7f, PedestalHeight = 0.9f;
    public static readonly Vector3 LanternAim = new Vector3(0f, 0.65f, 0f);     // local to the lantern
    public static readonly Vector3 LanternFlame = new Vector3(0f, 0.45f, 0f);

    // A statue on a plinth in the right aisle (the warm light finds it when the lantern is lit).
    public static readonly Vector3 HallStatue = new Vector3(4.3f, 0.5f, 6.5f);
    // The far right pillar is broken off at this height (above its torch); its drums lie on the floor.
    public const int BrokenPillarRow = 2, BrokenPillarSide = 1;
    public const float BrokenPillarHeight = 3.45f;
    public const float BannerX = 2.55f, BannerTop = 4.75f;       // a banner hangs on the end wall each side of the doorway

    /// <summary>A wall torch: where its flame starts and which way the bracket sticks out of the wall.</summary>
    public struct Torch
    {
        public Vector3 flame;
        public Vector3 outOfWall;
        public float igniteDelay;       // 0..1: when the ignite wave reaches it (Arena/Flame)

        public Torch(float x, float y, float z, Vector3 outOfWall, float igniteDelay)
        {
            flame = new Vector3(x, y, z);
            this.outOfWall = outOfWall;
            this.igniteDelay = igniteDelay;
        }
    }

    // On the nave side of the pillars; the delays grow with the distance from the lantern.
    public static readonly Torch[] HallTorches =
    {
        new Torch(-2.82f, 2.5f, 4.2f, Vector3.right, 0.15f),
        new Torch(2.82f, 2.5f, 4.2f, Vector3.left, 0.25f),
        new Torch(-2.82f, 2.5f, 8.6f, Vector3.right, 0.35f),
        new Torch(2.82f, 2.5f, 8.6f, Vector3.left, 0.45f),
    };

    // ------------------------------------------------------------------ Room1_Chasm
    public const float ChasmStartZ = HallEndZ + EndWallThickness, ChasmEndZ = 26f;
    public const float ChasmHalfWidth = 7f, ChasmHeight = 10f;
    public const float GapNearZ = 17.5f, GapFarZ = 21.5f, PitDepth = 14f;
    // The near ledge keeps its edge at GapNearZ only between these two x: the plank and the bridgehead lie
    // there. Right of it the pit swings back to BayRightZ (the station looks straight down into it), left
    // of it a little, to BayLeftZ.
    // (The right side is as narrow as the path's slabs and the bridgehead allow: every decimetre here is
    // abyss in the picture.)
    public const float PromontoryLeftX = -5.5f, PromontoryRightX = 1.15f, BayLeftZ = 16f, BayRightZ = 13.5f;
    // The kerb of pale cut stone along both edges: its top stands this much above the rock.
    public const float KerbThickness = 0.25f, KerbTop = 0.05f, KerbDepth = 0.42f, KerbOverhang = 0.17f;

    public static readonly Vector3 PlankStart = new Vector3(-2f, 0.07f, 16.6f);
    public const float PlankYaw = 62f;
    public static readonly Vector3 PlankSize = new Vector3(1f, 0.14f, 5f);      // width, thickness, length
    public static readonly Vector3 PlankSlot = new Vector3(0f, 0.07f, 19.5f);
    public const float PlankHover = 1f;
    // Four short posts mark the bridge's place. They stand on stone brackets just past the two edges: the
    // near left one would otherwise stand where the plank lies.
    public const float SlotPostX = 0.86f, SlotPostHeight = 0.8f, SlotPostPastEdge = 0.4f;

    // The left brazier stands on the promontory, the right one on a rock stack that rises out of the pit.
    // (The left one stands just behind the kerb.)
    // The right one is far enough in that its flame is whole in the picture from the station.
    public static readonly Vector3[] Braziers = { new Vector3(-3.7f, 0f, 16.85f), new Vector3(3.1f, 0f, 16.9f) };
    public const float RockStackRadius = 0.55f;                 // just wider than the brazier's three feet
    // Needles of rock that stand in the pit (tip, radius 1.5 m below the tip). Most end below floor level,
    // two rise above it: from the station only the top metre and a half of the pit's far wall can be seen
    // over the near edge, so what tells the eye "deep" there are these tips at different depths, lit warm
    // from above and teal from below, and how they slide against the far wall on the walk across.
    public static readonly Vector4[] RockSpires =
    {
        new Vector4(4.3f, -1.4f, 19.4f, 0.34f), new Vector4(-2.7f, -0.55f, 19.7f, 0.3f),
        new Vector4(2.2f, -0.2f, 20.3f, 0.3f), new Vector4(-4.7f, 0.55f, 19.9f, 0.36f), new Vector4(5.3f, 0.3f, 20.9f, 0.4f),
    };
    // Dripstone that hangs from the cave's roof near the side walls (x, z, radius at the root, length): it
    // frames the top corners of the view, where the HUD's card leaves the picture free.
    public static readonly Vector4[] Stalactites =
    {
        new Vector4(-6.1f, 20.4f, 0.6f, 7.0f), new Vector4(-5.3f, 22.3f, 0.45f, 5.2f), new Vector4(-6.4f, 23.6f, 0.5f, 4.3f),
        new Vector4(6.3f, 20.0f, 0.55f, 6.8f), new Vector4(5.2f, 23.2f, 0.42f, 4.8f), new Vector4(6.4f, 22.0f, 0.5f, 5.6f),
    };
    // Three broken boards of the old bridge still hang from the far bridgehead (where their ropes are tied).
    public static readonly Vector3[] HangingBoards =
    {
        new Vector3(-0.62f, -0.04f, GapFarZ - 0.09f), new Vector3(0.2f, -0.04f, GapFarZ - 0.11f), new Vector3(0.82f, -0.04f, GapFarZ - 0.07f),
    };
    public const float ChasmIgniteDelay = 0.6f;

    // The corridor's portal in the cave's far wall, with a torch on each side.
    public const float PortalHalfWidth = 3.0f, PortalHeight = 5.4f, PortalProud = 0.3f;
    // What is left of the wall of cut stone beside the portal: it reaches to |x| = RuinReach on the left (less
    // on the right) and stands RuinHeight tall at the portal. The cave's rock keeps clear of it.
    public const float RuinReach = 5.5f, RuinHeight = 2.6f, RuinDepth = 0.55f;
    public static readonly Torch[] ChasmTorches =
    {
        new Torch(-2.62f, 2.6f, ChasmEndZ - PortalProud - 0.32f, Vector3.back, ChasmIgniteDelay),
        new Torch(2.62f, 2.6f, ChasmEndZ - PortalProud - 0.32f, Vector3.back, ChasmIgniteDelay),
    };

    // ------------------------------------------------------------------ Room2_Corridor
    public const float CorridorStartZ = 26f, CorridorEndZ = 38f;
    public const float CorridorHalfWidth = 2.2f, CorridorSpring = 2.4f;         // the vault: a half circle on 2.4 m walls
    public const float CorridorHeight = CorridorSpring + CorridorHalfWidth;     // 4.6 m at the crown
    public const float BarrierZ = 32f;
    public static readonly Vector2 BarrierSize = new Vector2(2f * CorridorHalfWidth, CorridorHeight);
    public static readonly float[] CorridorRibZ = { 27.4f, 29.7f, 34.3f, 36.6f };
    public const float CorridorIgniteDelay = 0.8f;
    // Beyond the barrier: their light is what shows through the magic and what the broken barrier reveals.
    public static readonly Torch[] CorridorTorches =
    {
        new Torch(-1.9f, 2.45f, 34.3f, Vector3.right, CorridorIgniteDelay),
        new Torch(1.9f, 2.45f, 34.3f, Vector3.left, CorridorIgniteDelay),
    };
    // On the player's side, on the second pair of ribs: warm stone left and right frames the cold barrier.
    public static readonly Torch[] CorridorNearTorches =
    {
        new Torch(-1.9f, 2.45f, 29.7f, Vector3.right, CorridorIgniteDelay),
        new Torch(1.9f, 2.45f, 29.7f, Vector3.left, CorridorIgniteDelay),
    };

    // ------------------------------------------------------------------ Room3_Sanctum
    public static readonly Vector3 SanctumCentre = new Vector3(0f, 0f, 46f);
    public const float SanctumApothem = 8f;                     // centre to the middle of a wall
    public const float SanctumWallHeight = 6.4f, SanctumHeight = 11f;
    public static readonly float[] DaisRadius = { 2.4f, 1.95f, 1.5f };
    public const float DaisStep = 0.3f;                         // three steps: the top is 0.9 m up

    public static readonly Vector3 Crystal = new Vector3(0f, 0.9f, 46f);        // the Crystal object: on top of the dais
    public const float CrystalHeight = 2.5f;
    public static readonly Vector3 CrystalCore = new Vector3(0f, 1.25f, 0f);    // local to the crystal
    public const float RuneRingRadius = 3.6f;                   // the rune ring on the floor around the dais
    public const float WallCrystalHeight = 4.05f;                // above the heads of the statues in the far niches
    public const float NicheHalfWidth = 1.5f, NicheSpring = 3.3f, NicheApex = 5.1f, NicheDepth = 0.7f;
    public const float CorniceRuneHeight = 5.82f;               // the middle of the rune band under the cornice
    public static readonly int[] StatueWalls = { 1, 7 };        // the two niches the player looks at
    public const float StatuePlinth = 0.45f, StatueHeight = 2.55f;
    // Chains with a censer hang from the dome between the crystal and the far walls (top point, length).
    public static readonly Vector4[] Chains =
    {
        new Vector4(-2.3f, 9.6f, 50.4f, 5.6f), new Vector4(2.3f, 9.6f, 50.4f, 6.1f),
        new Vector4(-5.0f, 9.2f, 47.6f, 5.0f), new Vector4(5.0f, 9.2f, 47.6f, 5.4f),
    };
    public const float SanctumIgniteDelay = 0.9f;
    // Two candle groups on stone blocks, inside the entrance, at the edges of the view from the sanctum station.
    // (Just outside the rune ring, and far enough in that the frame does not cut them from the station.)
    public static readonly Vector3[] CandleBlocks = { new Vector3(-2.5f, 0f, 42.85f), new Vector3(2.5f, 0f, 42.85f) };
    public const float CandleBlockHeight = 0.85f;

    /// <summary>Unit vector from the sanctum's centre toward the middle of wall k (0 = the far wall, then clockwise seen from above).</summary>
    public static Vector3 SanctumWallDirection(int k)
    {
        float a = k * Mathf.PI / 4f;
        return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
    }

    /// <summary>Corner k of the octagon (between wall k - 1 and wall k) at floor level.</summary>
    public static Vector3 SanctumCorner(int k)
    {
        float a = (k - 0.5f) * Mathf.PI / 4f;
        float radius = SanctumApothem / Mathf.Cos(Mathf.PI / 8f);
        return SanctumCentre + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * radius;
    }

    /// <summary>The four diagonal walls carry the wall crystals: 1 and 7 are the far ones the player sees.</summary>
    public static readonly int[] WallCrystalWalls = { 1, 7, 3, 5 };

    // ------------------------------------------------------------------ camera stations (position, pitch down in degrees)
    // 0-4 are Act I's (short uses them all); 5 and 6 are the dragon storyline's in Act I (medium and full):
    // 5 before the code door, 6 in the corridor where the young dragon comes.
    public static readonly Vector3[] StationPosition =
    {
        new Vector3(0f, Eye, 0f), new Vector3(0f, Eye, 12.8f), new Vector3(0f, Eye, BarrierStationZ),
        new Vector3(0f, Eye, 39.5f), new Vector3(0f, Eye, 41.5f),
        new Vector3(0f, Eye, HallDoorStationZ), new Vector3(0f, Eye, CorridorStationZ),
    };
    // The barrier is looked at from the cave's far ledge, in front of the portal, 7.8 m away and looking up a
    // little: from inside the corridor (z 26.5) the arch's crown and its ring of runes were hidden behind the
    // HUD's card. From here the whole arch stands below the card.
    public const float BarrierStationZ = 24.2f;
    // At the chasm the player looks well down: the pit, not the cave's roof, is the picture.
    public static readonly float[] StationPitch = { 3f, 11f, -5f, -4f, -6f, 0f, -3f };
    // Act I's four paths (0-3), then the storyline's 4 (0 to 5), 5 (5 to 1), 6 (2 to 6) and 7 (6 to 3).
    public static readonly float[] PathSeconds = { 5.5f, 6.5f, 6.2f, 6f };
    public static readonly float[] StoryPathSeconds = { 3.0f, 3.5f, 2.5f, 5.5f };
    // Path 4 (station 0 to the code door) bends a little right of the lantern on its pedestal (polish, 22 Nov: the
    // straight walk passed 0.9 m from the burning lantern, a white flash at the top left of the picture).
    public static readonly (Vector3 at, float pitch, float yaw) Path4PastTheLantern = (new Vector3(0.55f, Eye, 3.9f), 1.5f, -3.5f);

    // ================================================================== the dragon storyline's parts of Act I
    // (QUEST-SPEC-ACTS-2-3.md 3.1-3.4, 8.3). They exist only in the lengths that play their stage
    // (QuestLevel.lengthParts): short keeps today's open doorway and whole vault.

    // ------------------------------------------------------------------ the code door (Room0_Hall, medium and full)
    // Two leaves of dark oak and iron in today's doorway (3.0 m wide, the pointed arch's apex 4.2 m), set back
    // in the reveal behind the arch stones. Each leaf turns on its hinge at the outer jamb, on its back face.
    public const float HallDoorHingeZ = 12.18f;                 // the leaves' back face and hinge line
    public const float HallDoorThickness = 0.1f;                // so the front face stands at z 12.08
    public const float HallDoorHingeX = 1.49f;                  // 1 cm in from each jamb
    public const float HallDoorLeafWidth = 1.48f;               // 2 cm between the leaves in the middle
    // The code burns into the door at the eye's height (3.1): four numerals 0.45 m tall at 1.6-2.1 m,
    // two on each leaf, clear of the iron straps and of the cover strip in the middle.
    public const float CodeNumeralY = 1.85f, CodeNumeralWidth = 0.3f, CodeNumeralHeight = 0.45f;
    public static readonly float[] CodeNumeralX = { -0.66f, -0.22f, 0.22f, 0.66f };
    public const float CodeNumeralZ = 12.065f;                  // 1.5 cm in front of the leaves
    public const float HallDoorStationZ = 7.2f;                 // Station5_HallDoor: 4.8 m before the door

    /// <summary>The doorway's pointed arch: its height above the floor at x (|x| up to DoorHalfWidth).</summary>
    public static float DoorArchHeight(float x)
    {
        float width = 2f * DoorHalfWidth, rise = DoorApex - DoorSpring;
        float radius = width / 4f + rise * rise / width;        // as QuestMeshKit.PointedArch
        // Each half is an arc whose centre lies on the spring line on the far side of the middle, so a point at
        // |x| is |x| + (radius - DoorHalfWidth) from it.
        float d = Mathf.Abs(x) + radius - DoorHalfWidth;
        return DoorSpring + Mathf.Sqrt(Mathf.Max(0f, radius * radius - d * d));
    }

    // ------------------------------------------------------------------ the breach (Room2_Corridor, medium and full)
    // The vault between the ribs at z 34.3 and 36.6 is gone across its whole width (spring to spring); where
    // the ribs are broken off near the crown (vault courses 4-7 of 12, |x| < 1.1) the hole reaches a little past
    // them, so the young dragon (3.2 m nose to tail) passes. In short a patch (today's stones) closes it.
    public const float BreachNearZ = 34.3f, BreachFarZ = 36.6f;             // CorridorRibZ[2] and [3]
    public const float BreachCrownNearZ = 33.75f, BreachCrownFarZ = 37.15f;
    public const int BreachCrownFirst = 4, BreachCrownLast = 7;             // vault courses with the ribs broken off
    public const float VaultThickness = 0.42f;                              // the broken edge shows it
    // The dark chamber above (the young dragon's lair): 6 m wide, from the springing line up to 13.4 m.
    public const float ChamberHalfWidth = 3f, ChamberNearZ = 33.0f, ChamberFarZ = 37.9f, ChamberBottom = 2.3f, ChamberTop = 13.4f;
    // The heap of rubble under the breach: 1 m high, a flat top where the young dragon stands.
    public static readonly Vector3 HeapCentre = new Vector3(0.1f, 0f, 35.45f);
    public const float HeapTop = 1.0f, HeapRadiusX = 1.7f, HeapRadiusZ = 1.55f, HeapPlateau = 0.55f;
    // The young dragon's points (QuestLevel.dragonAnchors): it drops from the chamber, lands on the heap
    // facing the player and flees back up to the chamber's top.
    public static readonly Vector3 SmallDragonDrop = new Vector3(0f, 9.0f, 35.5f);
    public static readonly Vector3 SmallDragonLand = new Vector3(0f, HeapTop, 35.5f);
    public static readonly Vector3 SmallDragonFlee = new Vector3(0f, 12.4f, 35.5f);
    // The fireball target's rest: the young dragon's mouth on the heap, 2.2 m up and 5.6 m before the ward.
    public static readonly Vector3 FireballRest = new Vector3(0f, 2.2f, 34.1f);
    public const float CorridorStationZ = 27.0f;                // Station6_Corridor: 8.5 m before the heap

    /// <summary>
    /// Path 7 (Station6_Corridor to Station3_Sanctum): round the heap on its left, past the young dragon's
    /// empty perch, and on into the sanctum. Position, pitch down, yaw right (degrees).
    /// </summary>
    public static readonly (Vector3 at, float pitch, float yaw)[] Path7 =
    {
        (new Vector3(-0.75f, Eye, 30.9f), -2f, -4f),
        (new Vector3(-1.45f, Eye, 34.5f), -7f, 1f),
        (new Vector3(-1.25f, Eye, 36.9f), -3f, 8f),
    };
}
