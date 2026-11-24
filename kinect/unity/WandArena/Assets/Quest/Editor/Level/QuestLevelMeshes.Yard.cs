using System.Collections.Generic;
using UnityEngine;
using L = QuestLevelLayout;

// Room6_Yard (QUEST-SPEC-ACTS-2-3.md 5.0-5.4, 8.3): the castle's inner yard at night, high on a mountain shoulder.
// Flagstones with the dragon's scorched stones in the middle; curtain walls 11 m high with a wall-walk and merlons
// on the left, in front and on the right, where the wall stands at the edge of a sheer drop over the moonlit range
// (QuestLevelMeshes.Vista.cs; the open yard of 21 Nov had a ruin there; idea 2 of 23 Nov made it a full wall again, which
// the boss smashes a hole through as it arrives: QuestLevelMeshes.WallBreach.cs); the gatehouse at the back right
// (towers, the arch of the gate passage, the tall recess in front of it where the raised portcullis hangs in its
// grooves, held by one heavy chain over a pulley on the recess' corner to a winch near the floor, the dark passage
// behind); the cliff on the left with the cave's mouth up a rubble ramp; braziers, a dead tree, a well and a broken
// cart; the sky dome with its stars and the moon.
// The walls, the gatehouse and the cliff are built as single-sided surfaces facing the yard: their renderers cast
// two-sided shadows, so the moon (behind the player) throws the front wall's shadow over the near yard.
public static partial class QuestLevelMeshes
{
    static partial void Act3Meshes()
    {
        Save(YardFloor());
        Save(YardWalls());
        Save(Gatehouse());
        Save(Portcullis());
        Save(PortcullisChain(true));
        Save(PortcullisChain(false));
        Save(PortcullisPulley());
        Save(PortcullisDrum());
        Save(PortcullisWinch());
        Save(YardCliff());
        Save(YardRamp());
        Save(SkyDome());
        Save(DeadTree());
        Save(YardWell());
        Save(BrokenCart());
        Save(YardRubble());
        Save(YardFlames());
        VistaMeshes();
        CaveMeshes();
    }

    /// <summary>The yard's stone: the corridor's cool grey, a shade lighter (moonlit granite).</summary>
    private static readonly Color YardGrey = new Color(0.36f, 0.5f, 0.92f);
    private const float YardStoneUvScale = 1.7f;

    /// <summary>A Matrix that lifts things built on y = 0 onto the yard's floor.</summary>
    private static Matrix4x4 OnYard => Matrix4x4.Translate(new Vector3(0f, L.YardFloor, 0f));

    // ------------------------------------------------------------------ the floor

    /// <summary>
    /// Worn flagstones over the whole yard (M_QFlag), charred black round the dragon's landing place and cracked
    /// there, darker along the walls' feet. Submeshes: 0 M_QFlag.
    /// </summary>
    private static Mesh YardFloor()
    {
        var b = new QuestPaintBuilder { UvScale = 1.3f };
        b.Submesh = 0;
        b.Tint = Backing(Flag);
        b.Matrix = OnYard;
        Floor(b, L.YardLeftX, L.YardRightX, L.GateWallZ, L.YardBackZ + 1f, -FloorJoint);
        Vector2 land = new Vector2(L.DragonLand.x, L.DragonLand.z);
        Color Tone(Rect stone)
        {
            float d = Vector2.Distance(stone.center, land);
            float burnt = 1f - Smooth(L.ScorchRadius * 0.45f, L.ScorchRadius, d + (QuestSurface.Noise(new Vector3(stone.center.x, 0f, stone.center.y) * 0.7f, 5) - 0.5f) * 2.2f);
            Color c = Color.Lerp(Flag, new Color(0.17f, 0.15f, 0.15f), burnt * 0.92f);
            return c;
        }
        QuestMeshKit.Masonry(b, FloorFrame(), L.YardLeftX, L.YardRightX, L.GateWallZ, L.YardBackZ + 1f, 0.95f, 0.75f, 1.55f, Flag, 611,
                             null, FloorJoint, Tone, 0.11f);
        b.ResetPlace();
        // The joints near the walls and the ramp lie in their shade.
        return b.ToPaintedMesh("QYardFloor", (p, n) =>
        {
            float wall = Mathf.Min(p.x - L.YardLeftX, (L.YardRightX - p.x) * 1.8f, p.z - L.YardFrontZ);
            return Mathf.Lerp(0.45f, 1f, Smooth(0f, 1.6f, wall));
        });
    }

    // ------------------------------------------------------------------ the curtain walls

    /// <summary>
    /// The curtain walls round the yard: the left one, the front one with the gate and the right one (idea 2, 23 Nov:
    /// built as the left one, from the front wall to the gatehouse's right tower), faced with big courses of cool grey
    /// stone, a plinth course at the foot, a coping where the wall-walk runs, and merlons on the outer edge against the
    /// sky; the right one's outer face runs on down as the castle's footing over the drop. Submesh 0 M_QBlocks.
    /// </summary>
    private static Mesh YardWalls()
    {
        var b = new QuestPaintBuilder { UvScale = YardStoneUvScale };
        float h = L.WalkHeight, y0 = L.YardFloor;
        float frontZ = L.YardFrontZ, backLeft = L.CliffZ + 3f, backRight = L.RightWallBackZ;
        Color tone = YardGrey;

        // Frames: each wall's yard face, seen from the yard.
        var left = new QuestMeshKit.Frame(new Vector3(L.YardLeftX, y0, frontZ), Vector3.forward, Vector3.up);
        var front = new QuestMeshKit.Frame(new Vector3(L.YardRightX, y0, frontZ), Vector3.left, Vector3.up);
        var right = new QuestMeshKit.Frame(new Vector3(L.RightWallInnerX, y0, backRight), Vector3.back, Vector3.up);

        // The backing that shows in the joints.
        b.Tint = Backing(tone);
        QuestMeshKit.Quad(b, new Vector3(L.YardLeftX, y0, frontZ), new Vector3(L.YardLeftX, y0 + h, frontZ), new Vector3(L.YardLeftX, y0 + h, backLeft),
                          new Vector3(L.YardLeftX, y0, backLeft), Vector3.right);
        QuestMeshKit.Quad(b, new Vector3(L.RightWallInnerX, y0, frontZ), new Vector3(L.RightWallInnerX, y0 + h, frontZ), new Vector3(L.RightWallInnerX, y0 + h, backRight),
                          new Vector3(L.RightWallInnerX, y0, backRight), Vector3.left);
        // The front wall's backing, round the gate's opening.
        float gx = L.GateHalfWidth, gh = L.GateHeight;
        QuestMeshKit.Quad(b, new Vector3(L.YardLeftX, y0, frontZ), new Vector3(L.YardLeftX, y0 + h, frontZ), new Vector3(-gx, y0 + h, frontZ),
                          new Vector3(-gx, y0, frontZ), Vector3.forward);
        QuestMeshKit.Quad(b, new Vector3(gx, y0, frontZ), new Vector3(gx, y0 + h, frontZ), new Vector3(L.YardRightX, y0 + h, frontZ),
                          new Vector3(L.YardRightX, y0, frontZ), Vector3.forward);
        QuestMeshKit.Quad(b, new Vector3(-gx, y0 + gh, frontZ), new Vector3(-gx, y0 + h, frontZ), new Vector3(gx, y0 + h, frontZ),
                          new Vector3(gx, y0 + gh, frontZ), Vector3.forward);

        const float plinth = 0.6f;
        bool InGate(Rect s) => s.xMax > L.YardRightX - gx - 0.05f && s.xMin < L.YardRightX + gx + 0.05f && s.yMin < gh + 0.05f;
        foreach ((QuestMeshKit.Frame f, float length, int seed, System.Func<Rect, bool> leave) in new (QuestMeshKit.Frame, float, int, System.Func<Rect, bool>)[]
        {
            (left, backLeft - frontZ, 621, null), (front, L.YardRightX - L.YardLeftX, 625, InGate), (right, backRight - frontZ, 633, null),
        })
        {
            QuestMeshKit.Masonry(b, f, 0f, length, 0f, plinth, plinth, 1.3f, 2.1f, Color.Lerp(tone, Color.black, 0.15f), seed, leave, 0.09f);
            QuestMeshKit.Masonry(b, f, 0f, length, plinth, h - 0.45f, 0.58f, 0.8f, 1.7f, tone, seed + 1, leave, 0.035f, null, 0f);
            // The coping: one course of long, proud stones at the wall-walk's edge.
            QuestMeshKit.Masonry(b, f, 0f, length, h - 0.45f, h, 0.45f, 1.4f, 2.2f, Color.Lerp(tone, Pale, 0.2f), seed + 2, null, 0.11f);
        }

        // The gate's reveal through the front wall and its lintel: Act II's gate leaves stand in the plane z 76.
        b.Tint = QuestMeshKit.Tone(tone, 0.55f, 0.7f);
        var gate = new List<Vector2> { new Vector2(-gx, 0f), new Vector2(-gx, gh), new Vector2(gx, gh), new Vector2(gx, 0f) };
        b.Matrix = OnYard;
        QuestMeshKit.Reveal(b, gate, L.GateWallZ, frontZ);
        b.Tint = QuestMeshKit.Tone(Color.Lerp(tone, Pale, 0.25f), 0.95f);
        QuestMeshKit.Stone(b, new Vector3(0f, gh + 0.3f, frontZ + 0.08f), new Vector3(2f * gx + 0.9f, 0.62f, 0.3f), 0.04f);
        for (int side = -1; side <= 1; side += 2)
            for (int row = 0; row < 6; row++)
                QuestMeshKit.Stone(b, new Vector3(side * (gx + (row % 2 == 0 ? 0.32f : 0.24f)), 0.39f + row * 0.76f, frontZ + 0.06f),
                                   new Vector3(row % 2 == 0 ? 0.64f : 0.48f, 0.74f, 0.2f), 0.035f);
        b.ResetPlace();

        // The wall-walk on top: the walk's flags, the parapet on the outer edge and the merlons.
        var random = new System.Random(631);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        float walkY = y0 + h, t = L.CurtainThickness, crown = y0 + L.CurtainHeight;
        void Battlements(Vector3 start, Vector3 along, Vector3 outward, float length)
        {
            Vector3 inward = -outward;
            // The walk itself and the inner lip.
            b.Tint = QuestMeshKit.Tone(Flag, 0.6f);
            Vector3 a0 = start, a1 = start + along * length;
            QuestMeshKit.Quad(b, a0 + Vector3.up * walkY, a1 + Vector3.up * walkY, a1 + Vector3.up * walkY + outward * t, a0 + Vector3.up * walkY + outward * t, Vector3.up);
            // The parapet's inner face and top, with the merlons rising from it.
            Vector3 p0 = a0 + outward * (t - L.ParapetThickness), p1 = a1 + outward * (t - L.ParapetThickness);
            float parapetTop = walkY + 0.75f;
            b.Tint = QuestMeshKit.Tone(tone, 0.85f);
            QuestMeshKit.Quad(b, p0 + Vector3.up * walkY, p0 + Vector3.up * parapetTop, p1 + Vector3.up * parapetTop, p1 + Vector3.up * walkY, inward);
            QuestMeshKit.Quad(b, p0 + Vector3.up * parapetTop, p0 + Vector3.up * parapetTop + outward * L.ParapetThickness,
                              p1 + Vector3.up * parapetTop + outward * L.ParapetThickness, p1 + Vector3.up * parapetTop, Vector3.up);
            float step = L.MerlonWidth + L.CrenelWidth;
            int count = Mathf.FloorToInt(length / step);
            float offset = (length - count * step + L.CrenelWidth) * 0.5f;
            for (int i = 0; i < count; i++)
            {
                float s = offset + i * step + L.MerlonWidth * 0.5f;
                if (random.NextDouble() < 0.12) continue;                      // a merlon fallen long ago
                float top = crown - Rand(0f, 0.25f) - (random.NextDouble() < 0.15 ? Rand(0.3f, 0.7f) : 0f);
                Vector3 c = a0 + along * s + outward * (t - L.ParapetThickness * 0.5f);
                b.Tint = QuestMeshKit.BlockTone(tone, random, 0.2f);
                QuestMeshKit.Stone(b, new Vector3(c.x, (parapetTop + top) * 0.5f, c.z), Quaternion.LookRotation(outward),
                                   new Vector3(L.MerlonWidth, top - parapetTop, L.ParapetThickness), 0.05f);
            }
        }
        Battlements(new Vector3(L.YardLeftX, 0f, frontZ), Vector3.forward, Vector3.left, backLeft - frontZ);
        Battlements(new Vector3(L.YardLeftX, 0f, frontZ), Vector3.right, Vector3.back, L.YardRightX - L.YardLeftX);
        Battlements(new Vector3(L.RightWallInnerX, 0f, frontZ), Vector3.forward, Vector3.right, backRight - frontZ);

        // The right wall's outer face over the drop (it runs on down as the castle's footing) and its two ends: against
        // the gatehouse's tower and at the front corner (the front wall's outside corner).
        float rx0 = L.RightWallInnerX, rx1 = L.RightWallOuterX, cornerZ = frontZ - t, rightTop = walkY + 0.75f, footing = y0 - 16f;
        b.Tint = QuestMeshKit.Tone(Color.Lerp(tone, Color.black, 0.3f), 0.8f, 0.9f);
        QuestMeshKit.Quad(b, new Vector3(rx1, footing, cornerZ), new Vector3(rx1, rightTop, cornerZ), new Vector3(rx1, rightTop, backRight),
                          new Vector3(rx1, footing, backRight), Vector3.right);
        b.Tint = QuestMeshKit.Tone(Color.Lerp(tone, Color.black, 0.35f), 0.75f, 0.8f);
        QuestMeshKit.Quad(b, new Vector3(rx0, footing, backRight), new Vector3(rx0, rightTop, backRight), new Vector3(rx1, rightTop, backRight),
                          new Vector3(rx1, footing, backRight), Vector3.forward);
        QuestMeshKit.Quad(b, new Vector3(rx0, footing, cornerZ), new Vector3(rx0, rightTop, cornerZ), new Vector3(rx1, rightTop, cornerZ),
                          new Vector3(rx1, footing, cornerZ), Vector3.back);
        // The walk over the front corner, where the front wall's walk and the right one's meet.
        b.Tint = QuestMeshKit.Tone(Flag, 0.6f);
        QuestMeshKit.Quad(b, new Vector3(rx0, walkY, cornerZ), new Vector3(rx0, walkY, frontZ), new Vector3(rx1, walkY, frontZ), new Vector3(rx1, walkY, cornerZ), Vector3.up);

        return b.ToPaintedMesh("QYardWalls", (p, n) =>
        {
            float foot = Smooth(0f, 1.2f, p.y - L.YardFloor);
            return Mathf.Lerp(0.5f, 1f, foot);
        });
    }

    // ------------------------------------------------------------------ the gatehouse

    /// <summary>
    /// The gatehouse at the back right: the front between the towers with the tall recess (where the portcullis
    /// hangs raised, in iron grooves), the passage's round arch in the recess' back, the dark vaulted passage
    /// behind it to the shut outer gate, two towers whose fronts stand flush with the recess' front (z 104) and
    /// a battlemented top. Submeshes: 0 M_QBlocks, 1 M_Iron (grooves, torch brackets), 2 M_QPlank (the outer gate).
    /// </summary>
    private static Mesh Gatehouse()
    {
        var b = new QuestPaintBuilder { UvScale = YardStoneUvScale };
        var random = new System.Random(641);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        Color tone = Color.Lerp(YardGrey, Color.black, 0.05f);
        float z = L.ArchZ, back = z + L.RecessDepth, ax = L.ArchX;
        float rx0 = ax - L.RecessHalfWidth, rx1 = ax + L.RecessHalfWidth;
        float top = L.GatehouseHeight, towerTop = L.TowerHeight;
        b.Matrix = OnYard;

        // ---- the front (z 104) from the left tower's outer edge to the right one's, round the recess.
        List<Vector2> recess = new List<Vector2> { new Vector2(rx0, 0f), new Vector2(rx0, L.RecessTop), new Vector2(rx1, L.RecessTop), new Vector2(rx1, 0f) };
        b.Submesh = 0;
        b.Tint = Backing(tone);
        QuestMeshKit.WallWithDoorway(b, recess, L.TowerLeftX0, L.TowerRightX1, towerTop, z);
        var face = new QuestMeshKit.Frame(new Vector3(0f, 0f, z), Vector3.right, Vector3.up);
        bool InRecess(Rect s) => s.xMax > rx0 - 0.02f && s.xMin < rx1 + 0.02f && s.yMin < L.RecessTop + 0.02f;
        // Towers to their full height, the middle to the gatehouse's.
        QuestMeshKit.Masonry(b, face, L.TowerLeftX0, L.TowerLeftX1, 0f, 0.7f, 0.7f, 1.0f, 1.6f, Color.Lerp(tone, Color.black, 0.15f), 642, null, 0.09f);
        QuestMeshKit.Masonry(b, face, L.TowerLeftX0, L.TowerLeftX1, 0.7f, towerTop, 0.6f, 0.7f, 1.3f, tone, 643);
        QuestMeshKit.Masonry(b, face, L.TowerRightX0, L.TowerRightX1, 0f, 0.7f, 0.7f, 1.0f, 1.6f, Color.Lerp(tone, Color.black, 0.15f), 644, null, 0.09f);
        QuestMeshKit.Masonry(b, face, L.TowerRightX0, L.TowerRightX1, 0.7f, towerTop, 0.6f, 0.7f, 1.3f, tone, 645);
        QuestMeshKit.Masonry(b, face, L.TowerLeftX1, L.TowerRightX0, 0f, top, 0.6f, 0.7f, 1.4f, Color.Lerp(tone, Pale, 0.06f), 646, InRecess);
        // The recess' frame: big pale quoins up both sides and a lintel of three stones over it, with corbels.
        Color pale = Color.Lerp(tone, Pale, 0.3f);
        for (int side = 0; side < 2; side++)
        {
            float inner = side == 0 ? rx0 : rx1, sign = side == 0 ? -1f : 1f;
            int rows = 14;
            float rh = L.RecessTop / rows;
            for (int row = 0; row < rows; row++)
            {
                float outer = inner + sign * (row % 2 == 0 ? 0.72f : 0.5f);
                QuestMeshKit.Block(b, face, new Rect(Mathf.Min(inner, outer), row * rh, Mathf.Abs(outer - inner), rh), 0.07f, 0.024f,
                                   QuestMeshKit.BlockTone(pale, random), random);
            }
        }
        b.Tint = QuestMeshKit.Tone(pale, 0.95f);
        QuestMeshKit.Stone(b, new Vector3(ax, L.RecessTop + 0.42f, z - 0.1f), new Vector3(2f * L.RecessHalfWidth + 1.5f, 0.84f, 0.26f), 0.05f);
        for (int i = 0; i < 4; i++)                     // the murder holes' corbels over the recess
            QuestMeshKit.Stone(b, new Vector3(rx0 + 0.6f + i * (2f * L.RecessHalfWidth - 1.2f) / 3f, L.RecessTop + 1.15f, z - 0.32f),
                               new Vector3(0.36f, 0.62f, 0.7f), 0.04f);
        // A string course along the front at the gatehouse's top, and the towers' arrow slits.
        b.Tint = QuestMeshKit.Tone(pale, 0.85f);
        QuestMeshKit.Stone(b, new Vector3((L.TowerLeftX0 + L.TowerRightX1) * 0.5f, top - 0.12f, z - 0.12f), new Vector3(L.TowerRightX1 - L.TowerLeftX0, 0.24f, 0.24f), 0.03f);
        foreach (float sx in new[] { (L.TowerLeftX0 + L.TowerLeftX1) * 0.5f, (L.TowerRightX0 + L.TowerRightX1) * 0.5f })
            foreach (float sy in new[] { 4.6f, 9.4f })
            {
                b.Tint = new Color32(6, 6, 8, 120);
                QuestMeshKit.Quad(b, new Vector3(sx - 0.09f, sy - 0.6f, z - 0.03f), new Vector3(sx - 0.09f, sy + 0.6f, z - 0.03f),
                                  new Vector3(sx + 0.09f, sy + 0.6f, z - 0.03f), new Vector3(sx + 0.09f, sy - 0.6f, z - 0.03f), Vector3.back);
                b.Tint = QuestMeshKit.Tone(pale, 0.9f);
                QuestMeshKit.Stone(b, new Vector3(sx, sy + 0.72f, z - 0.06f), new Vector3(0.56f, 0.2f, 0.14f), 0.025f);
                QuestMeshKit.Stone(b, new Vector3(sx, sy - 0.72f, z - 0.06f), new Vector3(0.56f, 0.2f, 0.14f), 0.025f);
            }

        // ---- the recess: its two sides, its ceiling and its back wall with the passage's arch.
        b.Tint = QuestMeshKit.Tone(tone, 0.6f, 0.7f);
        QuestMeshKit.Reveal(b, recess, z, back);
        List<Vector2> arch = QuestMeshKit.RoundArch(ax, L.ArchHalfWidth, L.ArchSpring, 9);
        List<Vector2> doorway = QuestMeshKit.Doorway(arch);
        b.Tint = Backing(tone);
        QuestMeshKit.WallWithDoorway(b, doorway, rx0, rx1, L.RecessTop, back);
        var backFace = new QuestMeshKit.Frame(new Vector3(0f, 0f, back), Vector3.right, Vector3.up);
        QuestMeshKit.Masonry(b, backFace, rx0, rx1, 0f, L.RecessTop, 0.55f, 0.6f, 1.2f, Color.Lerp(tone, Color.black, 0.2f), 647,
                             s => QuestMeshKit.InDoorway(doorway, s, 0.4f));
        QuestMeshKit.Voussoirs(b, backFace, arch, 0.5f, 0.07f, pale, 648, true);
        QuestMeshKit.Jambs(b, backFace, arch, 0.42f, 0.58f, 0.06f, pale, 649);

        // ---- the passage: its walls, its round vault and its floor's darkness, to the shut outer gate.
        float pz0 = back, pz1 = L.PassageEndZ;
        b.Tint = QuestMeshKit.Tone(tone, 0.35f, 0.6f);
        QuestMeshKit.Reveal(b, doorway, pz0, pz1);
        b.Tint = QuestMeshKit.Tone(tone, 0.2f, 0.5f);
        QuestMeshKit.Quad(b, new Vector3(ax - L.ArchHalfWidth, 0f, pz1), new Vector3(ax - L.ArchHalfWidth, L.ArchHeight, pz1),
                          new Vector3(ax + L.ArchHalfWidth, L.ArchHeight, pz1), new Vector3(ax + L.ArchHalfWidth, 0f, pz1), Vector3.back);
        // The outer gate: two leaves of heavy planks with iron bands, shut.
        b.Submesh = 2;
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.6f);
        for (int i = 0; i < 9; i++)
        {
            float x0 = ax - L.ArchHalfWidth + 0.05f + i * (2f * L.ArchHalfWidth - 0.1f) / 9f, w = (2f * L.ArchHalfWidth - 0.1f) / 9f - 0.02f;
            float cx = x0 + w * 0.5f, hgt = Mathf.Min(L.ArchSpring + Mathf.Sqrt(Mathf.Max(0f, L.ArchHalfWidth * L.ArchHalfWidth - (cx - ax) * (cx - ax))) - 0.08f, L.ArchHeight);
            QuestMeshKit.GrainBox(b, new Vector3(cx, hgt * 0.5f, pz1 - 0.1f), new Vector3(w, hgt, 0.12f), 1.2f, Rand(0f, 1f));
        }
        b.Submesh = 1;
        b.Tint = new Color32(255, 255, 255, 255);
        foreach (float by in new[] { 0.9f, 2.6f, 4.3f })
            b.Box(new Vector3(ax, by, pz1 - 0.18f), new Vector3(2f * L.ArchHalfWidth - 0.2f, 0.14f, 0.03f));

        // ---- the portcullis' grooves: iron channels up both sides of the recess, and the beam across the top. (The two
        // drums on the beam went with its two chains, 23 Nov: one chain over a pulley beside the recess holds it now.)
        foreach (float gx in new[] { ax - L.PortcullisWidth * 0.5f - 0.08f, ax + L.PortcullisWidth * 0.5f + 0.08f })
        {
            b.Box(new Vector3(gx, L.RecessTop * 0.5f + 0.1f, L.PortcullisZ - 0.12f), new Vector3(0.24f, L.RecessTop - 0.2f, 0.05f));
            b.Box(new Vector3(gx, L.RecessTop * 0.5f + 0.1f, L.PortcullisZ + 0.12f), new Vector3(0.24f, L.RecessTop - 0.2f, 0.05f));
        }
        b.Box(new Vector3(ax, L.RecessTop - 0.25f, L.PortcullisZ), new Vector3(2f * L.RecessHalfWidth - 0.05f, 0.3f, 0.34f));
        // The torches either side of the recess.
        foreach (L.Torch torch in L.GateTorches)
            QuestMeshKit.TorchBracket(b, torch.flame - Vector3.up * L.YardFloor, torch.outOfWall, 0.38f);
        QuestMeshKit.TorchBracket(b, L.PassageTorch.flame - Vector3.up * L.YardFloor, L.PassageTorch.outOfWall, 0.38f);

        // ---- the towers' sides and the battlements: the left tower's left side shows from the yard.
        b.Submesh = 0;
        float d = L.GatehouseBackZ - z;
        var leftSide = new QuestMeshKit.Frame(new Vector3(L.TowerLeftX0, 0f, L.GatehouseBackZ), Vector3.back, Vector3.up);
        b.Tint = Backing(tone);
        QuestMeshKit.Quad(b, new Vector3(L.TowerLeftX0, 0f, z), new Vector3(L.TowerLeftX0, towerTop, z), new Vector3(L.TowerLeftX0, towerTop, L.GatehouseBackZ),
                          new Vector3(L.TowerLeftX0, 0f, L.GatehouseBackZ), Vector3.left);
        QuestMeshKit.Masonry(b, leftSide, 0f, d, 0f, towerTop, 0.6f, 0.7f, 1.3f, Color.Lerp(tone, Color.black, 0.1f), 650);
        // The tops: the middle's walk and merlons, each tower's cap and merlons a step higher.
        void Crown(float x0, float x1, float y)
        {
            b.Tint = QuestMeshKit.Tone(tone, 0.7f);
            QuestMeshKit.Quad(b, new Vector3(x0, y, z), new Vector3(x0, y, L.GatehouseBackZ), new Vector3(x1, y, L.GatehouseBackZ), new Vector3(x1, y, z), Vector3.up);
            b.Tint = QuestMeshKit.Tone(pale, 0.85f);
            QuestMeshKit.Stone(b, new Vector3((x0 + x1) * 0.5f, y + 0.12f, z + 0.15f), new Vector3(x1 - x0 + 0.2f, 0.24f, 0.5f), 0.03f);
            float step = L.MerlonWidth + L.CrenelWidth;
            int count = Mathf.Max(1, Mathf.FloorToInt((x1 - x0 + L.CrenelWidth) / step));
            float offset = (x1 - x0 - count * step + L.CrenelWidth) * 0.5f;
            for (int i = 0; i < count; i++)
            {
                float cx = x0 + offset + i * step + L.MerlonWidth * 0.5f;
                b.Tint = QuestMeshKit.BlockTone(tone, random, 0.2f);
                float mh = L.MerlonHeight + Rand(-0.15f, 0.1f);
                QuestMeshKit.Stone(b, new Vector3(cx, y + 0.24f + mh * 0.5f, z + 0.28f), new Vector3(L.MerlonWidth, mh, 0.56f), 0.05f);
            }
        }
        Crown(L.TowerLeftX1, L.TowerRightX0, top);
        Crown(L.TowerLeftX0, L.TowerLeftX1, towerTop);
        Crown(L.TowerRightX0, L.TowerRightX1, towerTop);
        // The towers' faces above the middle's top, toward the middle (the step up).
        b.Tint = QuestMeshKit.Tone(tone, 0.75f);
        QuestMeshKit.Quad(b, new Vector3(L.TowerLeftX1, top, z), new Vector3(L.TowerLeftX1, towerTop, z), new Vector3(L.TowerLeftX1, towerTop, L.GatehouseBackZ),
                          new Vector3(L.TowerLeftX1, top, L.GatehouseBackZ), Vector3.right);
        QuestMeshKit.Quad(b, new Vector3(L.TowerRightX0, top, z), new Vector3(L.TowerRightX0, towerTop, z), new Vector3(L.TowerRightX0, towerTop, L.GatehouseBackZ),
                          new Vector3(L.TowerRightX0, top, L.GatehouseBackZ), Vector3.left);
        b.ResetPlace();
        return b.ToPaintedMesh("QGatehouse", (p, n) =>
        {
            float foot = Smooth(0f, 1.2f, p.y - L.YardFloor);
            float inPassage = p.z > back + 0.05f ? Mathf.Lerp(0.8f, 0.3f, Mathf.InverseLerp(back, L.PassageEndZ, p.z)) : 1f;
            return Mathf.Lerp(0.5f, 1f, foot) * inPassage;
        });
    }

    /// <summary>
    /// The portcullis: an iron grid 5 x 6 m round its own centre (QuestTarget.flatSize), facing -z: eleven
    /// uprights, seven cross bars with rivets where they meet, a heavy flat bottom rail with the holding chain's lug
    /// near its right end, and no spikes. Submesh 0 M_Iron.
    /// </summary>
    private static Mesh Portcullis()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.5f };
        float w = L.PortcullisWidth, h = L.PortcullisHeight;
        const int uprights = 11, bars = 7;
        for (int i = 0; i < uprights; i++)
        {
            float x = -w * 0.5f + 0.08f + i * (w - 0.16f) / (uprights - 1);
            b.Box(new Vector3(x, 0.05f, 0f), new Vector3(0.11f, h - 0.1f, 0.11f));
        }
        for (int j = 0; j < bars; j++)
        {
            float y = -h * 0.5f + 0.75f + j * (h - 1.05f) / (bars - 1);
            b.Box(new Vector3(0f, y, -0.075f), new Vector3(w, 0.1f, 0.05f));
            // The rivets' heads: their fronts only (a box's sides are not seen from the yard, and the triangles went to
            // the holding chain, 8.5's budget).
            for (int i = 0; i < uprights; i++)
            {
                float x = -w * 0.5f + 0.08f + i * (w - 0.16f) / (uprights - 1);
                b.Quad(new Vector3(x - 0.03f, y - 0.03f, -0.125f), new Vector3(x - 0.03f, y + 0.03f, -0.125f), new Vector3(x + 0.03f, y + 0.03f, -0.125f),
                       new Vector3(x + 0.03f, y - 0.03f, -0.125f));
            }
        }
        // The bottom rail: flat, heavy, the whole width (it comes to rest on the dragon's shoulders).
        b.Box(new Vector3(0f, -h * 0.5f + 0.13f, 0f), new Vector3(w, 0.26f, 0.2f), true);
        b.Box(new Vector3(0f, h * 0.5f - 0.08f, 0f), new Vector3(w, 0.16f, 0.16f));
        // The lug on the rail's front near its right end that the holding chain hangs from (it falls with the grate).
        Vector3 lug = ChainLugLocal;
        b.Box(new Vector3(lug.x, lug.y, (lug.z - 0.1f) * 0.5f), new Vector3(0.07f, 0.2f, -lug.z - 0.06f), true);
        return b.ToMesh("QPortcullis");
    }

    // ------------------------------------------------------------------ the chain that holds the portcullis

    // Decision 48 (23 Nov, "one gesture, one spell"): the zigzag's Disintegration breaks the one heavy chain that holds
    // the raised portcullis, and the grate falls on the pinned dragon. The chain is in plain view from Station9_Gatehouse,
    // below the HUD's hint strip: from a lug on the grate's bottom rail up over a pulley on the recess' right-hand corner,
    // then straight down the corner's pale quoins to a winch on a timber bracket on the right-hand tower's face, above the
    // gate torch. (Polish, 24 Nov: the winch stood near the floor, where the pinned dragon's right wing lies against the
    // wall, up to y 7.5; the lit chain seemed to end at the wing's wrist and the drum sat in the membrane. The torch's
    // flame, 0.34 m right of the drop, leaves no room for it between the wing and the torch, so it went above the flame;
    // QuestGameplaySelfTest.WinchClear keeps it clear of the dragon.) The level builder places the objects, the anchors and
    // the Portcullis target's aim point from the points below (QuestLevelBuilder.Act3.cs, PortcullisChain).

    /// <summary>The plane the chain and the pulley's wheel stand in: 0.22 m in front of the gatehouse's face (z 104).</summary>
    public const float ChainZ = L.ArchZ - 0.22f;
    /// <summary>One link: its outer length and width and the iron's thickness (a very heavy chain, so that it reads from 15 m on a
    /// projector at 960 x 540: about 11 px wide; pitch = length - 2 x iron).</summary>
    public const float ChainLinkLength = 0.56f, ChainLinkWidth = 0.35f, ChainIron = 0.1f;
    /// <summary>The chain's radius on the pulley's wheel (its groove), and the wheel's flanges.</summary>
    public const float ChainPulleyRadius = 0.38f, PulleyFlange = 0.46f;
    /// <summary>The winch's drum (its axis along x): the timber's radius, the wound chain's radius on it, its length.</summary>
    public const float DrumRadius = 0.2f, DrumCoilRadius = 0.29f, DrumLength = 0.8f;
    /// <summary>The wound chain lies on the drum in two turns side by side, at drum-local x -DrumFeedX and +DrumFeedX; the drop
    /// comes down to the left one, so the drum sits a little right of the drop and its left cheek is on the tower's face,
    /// not in front of the recess.</summary>
    public const float DrumFeedX = ChainLinkWidth * 0.5f;
    /// <summary>The drum's centre above the yard's floor (y 10.45): the winch's lowest part (the crank's handle, y 10.06) 0.34 m
    /// above the top of the gate torch's flame (9.2 + 0.52), the drum's underside 0.44 m above it, and the whole winch about
    /// 2.5 m above the pinned dragon's right wing (QuestGameplaySelfTest.WinchClear).</summary>
    public const float WinchHeight = 4.45f;
    /// <summary>Where the chain breaks above the yard's floor (the Portcullis target's aim point): the link joint nearest
    /// this height on the straight drop (y 11.55 as built: 1.1 m above the drum's centre, 1.65 m below where the drop
    /// leaves the pulley).</summary>
    public const float BreakHeight = 5.65f;

    /// <summary>The lug's end on the grate, in the grate's own frame (its root at the rectangle's middle; the rail's front is at z -0.1).</summary>
    public static Vector3 ChainLugLocal => new Vector3(L.PortcullisWidth * 0.5f - 0.3f, -L.PortcullisHeight * 0.5f + 0.16f, -0.27f);
    /// <summary>Where the chain starts: the lug's end on the raised grate (world).</summary>
    public static Vector3 ChainShackle => new Vector3(L.ArchX, L.PortcullisRaisedBottom + L.PortcullisHeight * 0.5f, L.PortcullisZ) + ChainLugLocal;
    /// <summary>The pulley's wheel: its centre on the recess' right-hand corner, 7.2 m up (its axle along z). The drop on its
    /// right-hand side comes down 0.34 m left of the gate torch's flame (and ends at the winch above it).</summary>
    public static Vector3 ChainPulley => new Vector3(L.ArchX + L.RecessHalfWidth + 0.03f, L.YardFloor + 7.2f, ChainZ);
    /// <summary>The winch drum's centre, WinchHeight above the floor, its back under the straight drop, which comes down to its
    /// left turn (world; the axis along x).</summary>
    public static Vector3 ChainDrum => new Vector3(ChainPulley.x + ChainPulleyRadius + DrumFeedX, L.YardFloor + WinchHeight, ChainZ - DrumCoilRadius);
    /// <summary>Where the chain breaks (and the Portcullis target's aim point): about BreakHeight above the floor on the drop, between two links.</summary>
    public static Vector3 ChainBreak => ChainLinks(out int _, out Vector3 at).Count > 0 ? at : ChainPulley;

    /// <summary>
    /// The chain's centre line from the lug to the drum: the strand up to where it meets the wheel, the arc over the wheel's
    /// top (from the left to its right-hand side) and the straight drop to the back of the drum, at the drum's height.
    /// </summary>
    private static List<Vector3> ChainPath()
    {
        Vector3 shackle = ChainShackle, pulley = ChainPulley;
        float r = ChainPulleyRadius;
        // The strand meets the wheel where it is tangent to the chain's circle (seen along the axle).
        Vector2 s = new Vector2(shackle.x - pulley.x, shackle.y - pulley.y);
        float meet = Mathf.Atan2(s.y, s.x) - Mathf.Acos(Mathf.Clamp01(r / s.magnitude));
        if (meet < 0f) meet += Mathf.PI * 2f;
        var path = new List<Vector3> { shackle };
        int steps = Mathf.Max(2, Mathf.CeilToInt(meet / (12f * Mathf.Deg2Rad)));
        for (int i = 0; i <= steps; i++)
        {
            float a = meet * (1f - i / (float)steps);
            path.Add(new Vector3(pulley.x + Mathf.Cos(a) * r, pulley.y + Mathf.Sin(a) * r, ChainZ));
        }
        path.Add(new Vector3(pulley.x + r, ChainDrum.y, ChainZ));
        return path;
    }

    /// <summary>
    /// The chain's links from the lug to the drum: each link's centre, long axis and side (the flat ones lie in the wall's
    /// plane, so their holes show from the yard; every other one turned a quarter). 'breakAt' is the first link below the
    /// break point; 'at' is the break point itself (where two links meet, about BreakHeight above the floor).
    /// </summary>
    private static List<(Vector3 centre, Vector3 along, Vector3 side)> ChainLinks(out int breakAt, out Vector3 at)
    {
        List<Vector3> path = ChainPath();
        var length = new float[path.Count];
        for (int i = 1; i < path.Count; i++) length[i] = length[i - 1] + Vector3.Distance(path[i - 1], path[i]);
        float total = length[path.Count - 1];
        int count = Mathf.Max(2, Mathf.RoundToInt(total / (ChainLinkLength - 2f * ChainIron)));
        float pitch = total / count;
        Vector3 Along(float u)
        {
            for (int i = 1; i < path.Count; i++)
                if (u <= length[i] || i == path.Count - 1)
                    return Vector3.Lerp(path[i - 1], path[i], Mathf.InverseLerp(length[i - 1], length[i], u));
            return path[path.Count - 1];
        }
        // The drop is straight: the break point's distance along the chain, counted up from the drum (the path ends at its height).
        breakAt = Mathf.Clamp(Mathf.RoundToInt((total - (L.YardFloor + BreakHeight - ChainDrum.y)) / pitch), 1, count - 1);
        at = Along(breakAt * pitch);
        var links = new List<(Vector3, Vector3, Vector3)>();
        for (int i = 0; i < count; i++)
        {
            Vector3 p0 = Along(i * pitch), p1 = Along((i + 1) * pitch);
            Vector3 along = (p1 - p0).normalized;
            Vector3 flat = Vector3.Cross(Vector3.forward, along).normalized;
            links.Add(((p0 + p1) * 0.5f, along, i % 2 == 0 ? flat : Vector3.Cross(along, flat).normalized));
        }
        return links;
    }

    /// <summary>
    /// One heavy link round 'centre': an elongated loop of iron along 'along', lying in the plane of 'along' and 'side'.
    /// Six corners round the loop and a three-sided bar (36 triangles): cheap, and seen from 12 m and more it reads round.
    /// </summary>
    private static void ChainLink(ArenaMeshBuilder b, Vector3 centre, Vector3 along, Vector3 side)
    {
        float a = (ChainLinkWidth - ChainIron) * 0.5f, h = (ChainLinkLength - ChainLinkWidth) * 0.5f, bar = ChainIron * 0.62f;
        Vector3 normal = Vector3.Cross(along, side).normalized;
        Vector3[] loop =
        {
            along * (h + a), along * h + side * a, -along * h + side * a, -along * (h + a), -along * h - side * a, along * h - side * a,
        };
        const int corners = 6, sides = 3;
        var ring = new Vector3[corners, sides];
        for (int i = 0; i < corners; i++)
        {
            Vector3 tangent = (loop[(i + 1) % corners] - loop[(i + corners - 1) % corners]).normalized;
            Vector3 outward = Vector3.Cross(tangent, normal).normalized;
            if (Vector3.Dot(outward, loop[i]) < 0f) outward = -outward;
            for (int k = 0; k < sides; k++)
            {
                float angle = (90f + k * 120f) * Mathf.Deg2Rad;
                ring[i, k] = centre + loop[i] + (outward * Mathf.Cos(angle) + normal * Mathf.Sin(angle)) * bar;
            }
        }
        for (int i = 0; i < corners; i++)
            for (int k = 0; k < sides; k++)
            {
                int i1 = (i + 1) % corners, k1 = (k + 1) % sides;
                Vector3 mid = (loop[i] + loop[i1]) * 0.5f + centre;
                QuestMeshKit.Quad(b, ring[i, k], ring[i1, k], ring[i1, k1], ring[i, k1], (ring[i, k] + ring[i1, k1]) * 0.5f - mid);
            }
    }

    /// <summary>The chain from the lug to the break point (grateSide) or from the break point to the drum (M_Iron, world coordinates).</summary>
    private static Mesh PortcullisChain(bool grateSide)
    {
        var b = new ArenaMeshBuilder { UvScale = 0.5f };
        List<(Vector3 centre, Vector3 along, Vector3 side)> links = ChainLinks(out int breakAt, out Vector3 _);
        for (int i = grateSide ? 0 : breakAt; i < (grateSide ? breakAt : links.Count); i++) ChainLink(b, links[i].centre, links[i].along, links[i].side);
        return b.ToMesh(grateSide ? "QPortcullisChainGrate" : "QPortcullisChainWinch");
    }

    /// <summary>
    /// The pulley's wheel round its own centre, its axle along z: a grooved iron rim, four spokes and the hub
    /// (it can turn about its local z). Submesh 0 M_Iron.
    /// </summary>
    private static Mesh PortcullisPulley()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.5f };
        b.Matrix = Matrix4x4.Rotate(Quaternion.Euler(90f, 0f, 0f));        // the lathe's y becomes the axle (z)
        float groove = ChainPulleyRadius - 0.04f, inner = groove - 0.08f;
        b.Lathe(new[] { new Vector2(inner, -0.07f), new Vector2(PulleyFlange, -0.07f), new Vector2(groove, 0f), new Vector2(PulleyFlange, 0.07f),
                        new Vector2(inner, 0.07f), new Vector2(inner, -0.07f) }, 12);
        b.Box(Vector3.zero, new Vector3(2f * inner + 0.02f, 0.05f, 0.06f));
        b.Box(Vector3.zero, new Vector3(0.06f, 0.05f, 2f * inner + 0.02f));
        b.Cylinder(0.08f, -0.09f, 0.09f, 8, true, true);
        return b.ToMesh("QPortcullisPulley");
    }

    /// <summary>
    /// The winch's drum round its own centre, its axis along x: the timber drum with an iron band at each end, the
    /// ratchet's wheel on its left end and the chain wound on it (the turns seen from the yard, over its top and front;
    /// they stay when the chain breaks). It can turn about its local x. Submeshes: 0 M_QPlank, 1 M_Iron.
    /// </summary>
    private static Mesh PortcullisDrum()
    {
        var b = new QuestPaintBuilder { UvScale = 0.6f };
        b.Submesh = 0;
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.7f);
        Matrix4x4 alongX = Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, -90f));    // the cylinder's y becomes x
        b.Matrix = alongX;
        b.Cylinder(DrumRadius, -DrumLength * 0.5f, DrumLength * 0.5f, 12, true, true);
        b.Submesh = 1;
        b.Tint = new Color32(200, 200, 200, 255);
        b.Cylinder(DrumRadius + 0.1f, -DrumLength * 0.5f - 0.05f, -DrumLength * 0.5f, 10, true, true);     // the ratchet's wheel
        b.Cylinder(DrumRadius + 0.02f, DrumLength * 0.5f - 0.06f, DrumLength * 0.5f, 10, false, false);  // a band
        b.ResetPlace();
        // The wound chain: two turns side by side, the drop comes down to the left one (-DrumFeedX). From the back of the
        // top over the front to the bottom (the part the yard sees).
        float pitch = ChainLinkLength - 2f * ChainIron;
        // Angle 0 = the drum's front (-z), 90 = its top, 180 = its back, where the drop comes down.
        Vector3 Round(float x, float angle) => new Vector3(x, Mathf.Sin(angle) * DrumCoilRadius, -Mathf.Cos(angle) * DrumCoilRadius);
        float step = pitch / DrumCoilRadius, from = 150f * Mathf.Deg2Rad, to = -100f * Mathf.Deg2Rad;
        int perTurn = Mathf.FloorToInt((from - to) / step);
        foreach (float x in new[] { -DrumFeedX, DrumFeedX })
            for (int i = 0; i < perTurn; i++)
            {
                Vector3 p0 = Round(x, from - i * step), p1 = Round(x, from - (i + 1) * step), centre = (p0 + p1) * 0.5f;
                Vector3 radial = new Vector3(0f, centre.y, centre.z).normalized;
                ChainLink(b, centre, (p1 - p0).normalized, i % 2 == 0 ? Vector3.right : radial);
            }
        return b.ToPaintedMesh("QPortcullisDrum");
    }

    /// <summary>The winch bracket's two timber cheeks: their centres' x either side of the drum, and their size.</summary>
    private static float WinchCheekX(int side) => ChainDrum.x + side * (DrumLength * 0.5f + 0.12f);
    private const float CheekThick = 0.14f, CheekDown = 0.3f, CheekUp = 0.24f;

    /// <summary>
    /// The iron and timber that stay when the chain breaks (world coordinates): the pulley's wall plate on the recess'
    /// corner and its axle, the wear plate behind the drop; the winch's bracket on the right-hand tower's face above the
    /// gate torch (two timber cheeks bolted to the wall on iron plates, each held by an iron stay up to the wall), its
    /// axle through both cheeks, the ratchet's pawl on the left and the crank on the right. Submeshes: 0 M_Iron, 1 M_QPlank.
    /// </summary>
    private static Mesh PortcullisWinch()
    {
        var b = new QuestPaintBuilder { UvScale = 0.6f };
        Vector3 pulley = ChainPulley, drum = ChainDrum;
        float wall = L.ArchZ - 0.07f;     // the quoins' face
        float left = WinchCheekX(-1), right = WinchCheekX(1), front = drum.z - 0.12f;
        b.Submesh = 0;
        b.Tint = new Color32(200, 200, 200, 255);
        // The pulley: a plate bolted to the corner's quoins, the axle through the wheel into it.
        b.Box(new Vector3(L.ArchX + L.RecessHalfWidth + 0.2f, pulley.y, wall - 0.03f), new Vector3(0.5f, 1.0f, 0.06f), true);
        Taper(b, new Vector3(pulley.x, pulley.y, ChainZ - 0.12f), new Vector3(pulley.x, pulley.y, wall - 0.02f), 0.045f, 0.045f, 6);
        // The wear plate behind the drop, from the pulley's plate down to the winch: black iron on the pale quoins, so the
        // lighter links and their holes stand out against it from the yard (and on a projector).
        float dropX = pulley.x + ChainPulleyRadius, plateTop = pulley.y - 0.5f, plateFoot = drum.y + DrumRadius + 0.2f;
        b.Box(new Vector3(dropX, (plateTop + plateFoot) * 0.5f, wall - 0.015f), new Vector3(0.5f, plateTop - plateFoot, 0.03f));
        // The bracket's iron: a plate on the wall behind each cheek, and a stay from the cheek's front up to the wall.
        foreach (float x in new[] { left, right })
        {
            b.Box(new Vector3(x, drum.y + (CheekUp + 0.56f - CheekDown - 0.06f) * 0.5f, wall - 0.02f), new Vector3(0.22f, CheekDown + CheekUp + 0.62f, 0.04f));
            Taper(b, new Vector3(x, drum.y + CheekUp - 0.04f, front + 0.04f), new Vector3(x, drum.y + CheekUp + 0.5f, wall - 0.03f), 0.025f, 0.025f, 6);
        }
        // The axle through both cheeks and out to the crank on the right; the crank's arm (down) and handle; the pawl on the
        // left cheek's inner face, on the ratchet's wheel.
        Taper(b, new Vector3(left - 0.1f, drum.y, drum.z), new Vector3(right + 0.13f, drum.y, drum.z), 0.04f, 0.04f, 6);
        b.Box(new Vector3(right + 0.13f, drum.y - 0.17f, drum.z), new Vector3(0.05f, 0.42f, 0.07f), true);
        Taper(b, new Vector3(right + 0.13f, drum.y - 0.36f, drum.z), new Vector3(right + 0.37f, drum.y - 0.36f, drum.z), 0.03f, 0.03f, 6);
        b.Box(new Vector3(left + CheekThick * 0.5f + 0.03f, drum.y + DrumRadius + 0.13f, drum.z + 0.05f), new Vector3(0.05f, 0.08f, 0.26f), true);
        // The cheeks (timber), from the wall out past the axle.
        b.Submesh = 1;
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.6f);
        foreach (float x in new[] { left, right })
            QuestMeshKit.GrainBox(b, new Vector3(x, drum.y + (CheekUp - CheekDown) * 0.5f, (front + wall) * 0.5f), new Vector3(CheekThick, CheekUp + CheekDown, wall - front),
                                  1f, x * 0.37f);
        return b.ToPaintedMesh("QPortcullisWinch");
    }

    // ------------------------------------------------------------------ the cliff, the cave's mouth and the ramp

    /// <summary>Half the mouth's width at a height above the cave's floor (an uneven round-topped opening).</summary>
    public static float MouthHalfWidthAt(float up)
    {
        float t = Mathf.Clamp01(up / L.MouthHeight);
        float round = Mathf.Sqrt(Mathf.Max(0f, 1f - t * t));
        return L.MouthHalfWidth * round * (1f + 0.1f * Mathf.Sin(up * 2.3f + 0.7f) + 0.05f * Mathf.Sin(up * 5.1f));
    }

    /// <summary>The cliff's face: where its surface stands at (x, y) (z), leaning back as it rises, bulging with the rock.</summary>
    private static float CliffFaceZ(float x, float y)
    {
        var p = new Vector3(x, y, 0f);
        float relief = (QuestSurface.Fbm(p * 0.2f, 4, 71) - 0.5f) * 4.6f + (QuestSurface.Fbm(p * 0.7f, 3, 73) - 0.5f) * 1.1f;
        float strata = Smooth(0.6f, 1f, Mathf.Repeat(y / 2.4f + QuestSurface.Noise(p * 0.12f, 75) * 1.6f + x * 0.05f, 1f)) * -0.3f;
        float lean = (y - L.YardFloor) * 0.14f;
        // A gully behind the back of the boss's circle (x -4 .. 3): the rock stands 2.4 m farther back there above the ramp's height.
        float gully = 2.4f * Smooth(-5f, -1.5f, x) * Smooth(L.YardFloor + 3f, L.YardFloor + 7f, y);
        float z = L.CliffZ + 0.6f + lean + relief + strata + gully;
        // Flat round the mouth, so the passage's rim meets it; pulled back beside the gatehouse.
        float dx = Mathf.Abs(x - L.CaveMouth.x), up = y - L.CaveFloor;
        float nearMouth = up > -1.5f && up < L.MouthHeight + 1.8f ? 1f - Smooth(MouthHalfWidthAt(Mathf.Clamp(up, 0f, L.MouthHeight)) + 0.4f, MouthHalfWidthAt(Mathf.Clamp(up, 0f, L.MouthHeight)) + 2.2f, dx) : 0f;
        nearMouth *= 1f - Smooth(L.MouthHeight + 0.6f, L.MouthHeight + 1.8f, up);
        z = Mathf.Lerp(z, L.CliffZ + 0.35f + (QuestSurface.Fbm(p * 0.8f, 3, 73) - 0.5f) * 0.3f, nearMouth);
        return z;
    }

    /// <summary>The cliff's top at x: high over the cave, falling in broken steps toward the gatehouse.</summary>
    private static float CliffTopAt(float x)
    {
        float fall = Mathf.Clamp01((x + 13f) / (L.CliffRightX + 13f));
        float top = Mathf.Lerp(L.CliffTop + 2f, L.YardFloor + L.TowerHeight + 2.5f, Mathf.Pow(fall, 0.8f));
        return top + (QuestSurface.Fbm(new Vector3(x * 0.16f, 3.1f, 0.7f), 3, 87) - 0.5f) * 5f + (QuestSurface.Noise(new Vector3(x * 0.9f, 1.3f, 0f), 88) - 0.5f) * 0.8f;
    }

    private static bool InMouth(float x, float y, float margin)
    {
        float up = y - L.CaveFloor;
        if (up < -0.5f || up > L.MouthHeight + margin) return false;
        return Mathf.Abs(x - L.CaveMouth.x) < MouthHalfWidthAt(Mathf.Clamp(up, 0f, L.MouthHeight)) + margin;
    }

    /// <summary>
    /// The cliff behind the yard's left half, from below the floor to y 40, with the cave's mouth cut in it, and
    /// the mouth's short rough passage back to the cave. Rock (M_QRock), cold grey, darker in its hollows and
    /// toward the top, where only the moon reaches it. Submesh 0 M_QRock.
    /// </summary>
    private static Mesh YardCliff()
    {
        var s = new QuestSurface { UvScale = 3.2f };
        Color rock = new Color(0.62f, 0.67f, 0.8f);
        s.Paint = p =>
        {
            float soot = 0.72f + 0.28f * QuestSurface.Noise(p * 0.9f, 77);
            float up = Smooth(L.YardFloor + 6f, L.CliffTop, p.y);
            float nearMouth = InMouth(p.x, p.y, 1.6f) ? 0.6f : 1f;
            float ledge = 0.85f + 0.3f * QuestSurface.Fbm(new Vector3(p.x * 0.4f, p.y * 2.2f, 0f), 2, 89);
            return QuestMeshKit.Tone(rock, Mathf.Lerp(1.05f, 0.62f, up) * soot * nearMouth * ledge, Mathf.Lerp(0.6f, 1f, Smooth(L.YardFloor, L.YardFloor + 2f, p.y)));
        };
        const int nu = 52, nv = 64;
        float x0 = L.CliffLeftX, x1 = L.CliffRightX, y0 = L.YardFloor - 0.4f;
        s.Grid(nu, nv, (u, v) =>
        {
            float x = Mathf.Lerp(x0, x1, u), y = Mathf.Lerp(y0, CliffTopAt(x), v);
            return new Vector3(x, y, CliffFaceZ(x, y));
        }, c => InMouth(c.x, c.y, -0.05f));
        // The cliff's top edge, falling back into the dark.
        s.Grid(nu, 3, (u, v) =>
        {
            float x = Mathf.Lerp(x0, x1, u), top = CliffTopAt(x);
            float z = CliffFaceZ(x, top);
            return new Vector3(x, top + v * 1.2f - v * v * 2.5f, z + v * 6f);
        });

        // The mouth's passage: the opening's outline carried back from in front of the face to inside the cave.
        const int around = 26, deep = 6;
        Vector3 Outline(float t, float zz)
        {
            // t 0..1: from the left foot up over the top and down to the right foot.
            float a = Mathf.Lerp(-Mathf.PI * 0.5f, Mathf.PI * 0.5f, t);
            float up = L.MouthHeight * Mathf.Cos(a);
            float half = MouthHalfWidthAt(up) + 0.02f;
            float x = L.CaveMouth.x + Mathf.Sign(a) * half;
            var p = new Vector3(x, L.CaveFloor + up, zz);
            float rough = (QuestSurface.Fbm(p * 1.1f, 3, 79) - 0.5f) * 0.5f;
            Vector3 inward = new Vector3(L.CaveMouth.x - x, L.CaveFloor + L.MouthHeight * 0.4f - p.y, 0f).normalized;
            return p - inward * (0.15f + rough);
        }
        s.Grid(around, deep, (u, v) => Outline(1f - u, Mathf.Lerp(L.CliffZ + 0.1f, L.CaveFrontZ + 0.6f, v)));
        return s.ToMesh("QYardCliff");
    }

    /// <summary>The ramp's height at (x, z): a slope of fallen rock from the yard up to the mouth's lip, rough, falling off at its sides.</summary>
    public static float RampSurface(float x, float z)
    {
        float centre = L.RampHeight(z);
        float half = Mathf.Lerp(L.RampHalfWidth + 1.8f, L.RampHalfWidth, Mathf.InverseLerp(L.RampZ0, L.RampZ1, z));
        float side = Mathf.Abs(x - L.CaveMouth.x) / half;
        float drop = Smooth(0.55f, 1.15f, side) * (1f - Smooth(L.RampZ1 - 0.2f, L.RampZ1 + 0.6f, z));     // flat in the mouth's passage
        var p = new Vector3(x, 0f, z);
        float rough = (QuestSurface.Fbm(p * 1.3f, 3, 81) - 0.5f) * 0.32f * Smooth(0.25f, 0.6f, side) + (QuestSurface.Fbm(p * 4f, 2, 83) - 0.5f) * 0.06f;
        float h = Mathf.Lerp(centre, L.YardFloor - 0.05f, drop) + rough;
        if (z < L.RampZ0) h = Mathf.Lerp(L.YardFloor - 0.05f, h, Smooth(L.RampZ0 - 1.4f, L.RampZ0 + 0.2f, z));
        return h;
    }

    /// <summary>The rubble ramp from the yard to the cave's mouth (M_QRock), with its broken boulders (M_QBlocks). Submeshes: 0 M_QRock, 1 M_QBlocks.</summary>
    private static Mesh YardRamp()
    {
        var b = new QuestPaintBuilder { UvScale = 1.4f };
        b.Submesh = 0;
        float x0 = L.CaveMouth.x - L.RampHalfWidth - 2.6f, x1 = L.CaveMouth.x + L.RampHalfWidth + 2.6f, z0 = L.RampZ0 - 1.6f, z1 = L.CaveFrontZ + 0.3f;
        const int nu = 26, nv = 30;
        var grid = new Vector3[nu + 1, nv + 1];
        for (int j = 0; j <= nv; j++)
            for (int i = 0; i <= nu; i++)
            {
                float x = Mathf.Lerp(x0, x1, i / (float)nu), z = Mathf.Lerp(z0, z1, j / (float)nv);
                grid[i, j] = new Vector3(x, RampSurface(x, z), z);
            }
        Color dust = Color.Lerp(YardGrey, Pale, 0.2f);
        for (int j = 0; j < nv; j++)
            for (int i = 0; i < nu; i++)
            {
                Vector3 p0 = grid[i, j], p1 = grid[i, j + 1], p2 = grid[i + 1, j + 1], p3 = grid[i + 1, j];
                Color32 Shade(Vector3 p) => QuestMeshKit.Tone(dust, 0.55f + 0.3f * QuestSurface.Noise(p * 2.2f, 85), Mathf.Lerp(0.5f, 1f, Smooth(L.YardFloor, L.YardFloor + 0.6f, p.y)));
                b.QuadFacing(p0, p1, p2, p3, Vector3.up, new Vector2(p0.x, p0.z) / 1.4f, new Vector2(p1.x, p1.z) / 1.4f, new Vector2(p2.x, p2.z) / 1.4f,
                             new Vector2(p3.x, p3.z) / 1.4f, Shade(p0), Shade(p1), Shade(p2), Shade(p3));
            }
        // Boulders and broken blocks on the ramp's sides (none on the walking line down its middle).
        b.Submesh = 1;
        b.UvScale = YardStoneUvScale;
        var random = new System.Random(687);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        for (int i = 0; i < 26; i++)
        {
            float z = Rand(L.RampZ0 - 1.2f, L.RampZ1 - 0.4f);
            float side = random.Next(2) == 0 ? -1f : 1f;
            float x = L.CaveMouth.x + side * Rand(1.25f, L.RampHalfWidth + 1.6f);
            float size = Rand(0.25f, 0.8f) * (random.NextDouble() < 0.2 ? 1.6f : 1f);
            var dimensions = new Vector3(size * Rand(0.8f, 1.4f), size * Rand(0.5f, 0.9f), size * Rand(0.8f, 1.3f));
            b.Tint = QuestMeshKit.BlockTone(Color.Lerp(YardGrey, Color.black, 0.45f), random, 0.35f);
            QuestMeshKit.Stone(b, new Vector3(x, RampSurface(x, z) + dimensions.y * 0.3f, z), Quaternion.Euler(Rand(-20f, 20f), Rand(0f, 360f), Rand(-20f, 20f)), dimensions, size * 0.12f);
        }
        return b.ToPaintedMesh("QYardRamp");
    }

    // ------------------------------------------------------------------ the sky

    /// <summary>
    /// The sky dome: since the open yard (21 Nov) a dome on the camera with the painted far ranges in its band round
    /// the horizon (QuestLevelMeshes.Vista.cs, SkyDomeVista); the stars and the night's gradient as before.
    /// </summary>
    private static Mesh SkyDome() => SkyDomeVista();

    // ------------------------------------------------------------------ props

    /// <summary>A tapered branch: rings of 'sides' corners from radius r0 at 'from' to r1 at 'to', closed at the tip.</summary>
    private static void Taper(QuestPaintBuilder b, Vector3 from, Vector3 to, float r0, float r1, int sides, float twist = 0f)
    {
        Vector3 axis = (to - from).normalized;
        Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 other = Vector3.Cross(axis, side);
        Vector3 Ring(Vector3 c, float r, int i)
        {
            float a = (i + twist) * Mathf.PI * 2f / sides;
            return c + (side * Mathf.Cos(a) + other * Mathf.Sin(a)) * r;
        }
        for (int i = 0; i < sides; i++)
            QuestMeshKit.Quad(b, Ring(from, r0, i), Ring(to, r1, i), Ring(to, r1, i + 1), Ring(from, r0, i + 1),
                              (Ring(from, r0, i) + Ring(from, r0, i + 1)) * 0.5f - from);
    }

    /// <summary>
    /// The dead tree in the yard's left corner: a gnarled trunk splitting into bare, crooked limbs that end in
    /// twigs, grey-black wood (M_QPlank, darkened). A silhouette against the wall. Submesh 0 M_QPlank.
    /// </summary>
    private static Mesh DeadTree()
    {
        var b = new QuestPaintBuilder { UvScale = 0.8f };
        var random = new System.Random(691);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.42f);
        void Branch(Vector3 from, Vector3 dir, float length, float radius, int depth)
        {
            int segments = depth >= 2 ? 4 : 3;
            Vector3 p = from;
            float r = radius;
            for (int s = 0; s < segments; s++)
            {
                dir = (dir + new Vector3(Rand(-0.35f, 0.35f), Rand(-0.08f, 0.18f), Rand(-0.35f, 0.35f))).normalized;
                Vector3 q = p + dir * (length / segments);
                float r1 = r * 0.82f;
                Taper(b, p, q, r, r1, depth >= 2 ? 7 : 5, Rand(0f, 1f));
                if (depth > 0 && s >= 1 && random.NextDouble() < 0.75)
                {
                    Vector3 offshoot = (dir + new Vector3(Rand(-1f, 1f), Rand(0f, 0.6f), Rand(-1f, 1f))).normalized;
                    Branch(q, offshoot, length * Rand(0.45f, 0.65f), r1 * 0.7f, depth - 1);
                }
                p = q;
                r = r1;
            }
            Taper(b, p, p + dir * Mathf.Min(0.4f, length * 0.15f), r, 0.005f, 4);
        }
        // The roots' flare and the trunk.
        Vector3 foot = L.DeadTree;
        for (int i = 0; i < 5; i++)
        {
            float a = i * Mathf.PI * 2f / 5f + Rand(-0.3f, 0.3f);
            var dir = new Vector3(Mathf.Sin(a), -0.35f, Mathf.Cos(a)).normalized;
            Taper(b, foot + Vector3.up * 0.55f, foot + dir * Rand(0.9f, 1.4f) + Vector3.down * 0.05f, 0.2f, 0.03f, 5);
        }
        Branch(foot, new Vector3(0.12f, 1f, 0.05f), 3.6f, 0.34f, 3);
        Branch(foot + new Vector3(0.05f, 2.4f, 0f), new Vector3(0.7f, 0.9f, -0.2f), 3.2f, 0.18f, 2);
        Branch(foot + new Vector3(0f, 2.9f, 0.05f), new Vector3(-0.6f, 0.8f, 0.4f), 2.8f, 0.15f, 2);
        return b.ToPaintedMesh("QDeadTree");
    }

    /// <summary>
    /// The well: a ring of stone (M_QBlocks) with a worn lip, two oak posts and a beam with its winch, a rope down
    /// into the dark and a bucket on the lip. Built round its own origin. Submeshes: 0 M_QBlocks, 1 M_QPlank, 2 M_Iron.
    /// </summary>
    private static Mesh YardWell()
    {
        var b = new QuestPaintBuilder { UvScale = 1.2f };
        b.Submesh = 0;
        b.Tint = QuestMeshKit.Tone(YardGrey, 0.95f);
        b.Lathe(new[]
        {
            new Vector2(1.05f, -0.05f), new Vector2(1.05f, 0.82f), new Vector2(1.12f, 0.86f), new Vector2(1.12f, 0.98f), new Vector2(0.8f, 0.98f),
            new Vector2(0.76f, 0.9f), new Vector2(0.76f, -1.5f),
        }, 20, false);
        b.Tint = new Color32(10, 10, 12, 255);
        b.Disc(-1.2f, 0.8f, 20);
        b.Submesh = 1;
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.75f);
        for (int side = -1; side <= 1; side += 2)
            QuestMeshKit.GrainBox(b, new Vector3(side * 0.92f, 1.25f, 0f), new Vector3(0.16f, 2.5f, 0.16f), 1f, side * 0.3f);
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.65f);
        QuestMeshKit.GrainBox(b, new Vector3(0f, 2.42f, 0f), new Vector3(2.2f, 0.18f, 0.2f), 1f, 0.7f);
        // A little roof of two boards over the beam.
        foreach (float side in new[] { -1f, 1f })
        {
            b.Place(new Vector3(0f, 2.72f, side * 0.38f), Quaternion.Euler(side * 34f, 0f, 0f), Vector3.one);
            QuestMeshKit.GrainBox(b, Vector3.zero, new Vector3(2.4f, 0.05f, 0.9f), 1f, 0.2f);
        }
        b.ResetPlace();
        b.Submesh = 2;
        b.Tint = new Color32(200, 200, 200, 255);
        b.Rod(new Vector3(0f, 2.3f, 0f), new Vector3(0f, 0.2f, 0f), 0.015f, 5);
        b.Rod(new Vector3(-0.9f, 2.0f, 0.12f), new Vector3(-1.25f, 2.0f, 0.12f), 0.03f, 6);
        b.Submesh = 1;
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.7f);
        b.Place(new Vector3(0.75f, 0.98f, 0.55f));
        b.Lathe(new[] { new Vector2(0.001f, 0f), new Vector2(0.16f, 0f), new Vector2(0.2f, 0.32f), new Vector2(0.17f, 0.32f), new Vector2(0.13f, 0.03f), new Vector2(0.001f, 0.03f) }, 10, false);
        b.ResetPlace();
        return b.ToPaintedMesh("QYardWell");
    }

    /// <summary>
    /// A broken cart: its bed tipped on a snapped axle, one wheel still on, the other lying flat beside it, the
    /// shafts in the dirt. Built round its own origin. Submeshes: 0 M_QPlank, 1 M_Iron.
    /// </summary>
    private static Mesh BrokenCart()
    {
        var b = new QuestPaintBuilder { UvScale = 0.9f };
        var random = new System.Random(697);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        b.Submesh = 0;
        // The bed, tipped onto its left corner: boards along it, two sides.
        b.Matrix = Matrix4x4.TRS(new Vector3(0f, 0.55f, 0f), Quaternion.Euler(4f, 0f, 16f), Vector3.one);
        for (int i = 0; i < 6; i++)
        {
            b.Tint = QuestMeshKit.Tone(DarkOak, Rand(0.6f, 0.8f));
            QuestMeshKit.GrainBox(b, new Vector3(-0.62f + i * 0.25f, 0f, 0f), new Vector3(0.23f, 0.06f, 2.6f), 1f, Rand(0f, 1f));
        }
        foreach (float side in new[] { -0.74f, 0.74f })
        {
            b.Tint = QuestMeshKit.Tone(DarkOak, 0.55f);
            QuestMeshKit.GrainBox(b, new Vector3(side, 0.24f, 0f), new Vector3(0.06f, 0.42f, 2.6f), 1f, Rand(0f, 1f));
        }
        // The wheel still on the right end of the axle.
        b.Submesh = 0;
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.6f);
        void Wheel(Matrix4x4 at)
        {
            Matrix4x4 keep = b.Matrix;
            b.Matrix = at;
            const int n = 14;
            for (int k = 0; k < n; k++)
            {
                float a0 = k * Mathf.PI * 2f / n, a1 = (k + 1) * Mathf.PI * 2f / n;
                Vector3 o0 = new Vector3(0f, Mathf.Sin(a0), Mathf.Cos(a0)) * 0.55f, o1 = new Vector3(0f, Mathf.Sin(a1), Mathf.Cos(a1)) * 0.55f;
                Taper(b, o0, o1, 0.06f, 0.06f, 4);
            }
            for (int k = 0; k < 7; k++)
            {
                float a = k * Mathf.PI * 2f / 7f;
                b.Rod(Vector3.zero, new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a)) * 0.52f, 0.025f, 4, false);
            }
            b.Sphere(Vector3.zero, 0.12f, 8, 6);
            b.Matrix = keep;
        }
        Wheel(Matrix4x4.Translate(new Vector3(0.95f, 0.55f, 0.2f)));
        Wheel(Matrix4x4.TRS(new Vector3(-1.7f, 0.07f, -0.6f), Quaternion.Euler(0f, 0f, 90f), Vector3.one));
        // The shafts, one snapped.
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.62f);
        b.Matrix = Matrix4x4.identity;
        Taper(b, new Vector3(-0.45f, 0.35f, 1.3f), new Vector3(-0.55f, 0.03f, 3.2f), 0.05f, 0.04f, 5);
        Taper(b, new Vector3(0.5f, 0.75f, 1.3f), new Vector3(0.6f, 0.45f, 2.3f), 0.05f, 0.045f, 5);
        Taper(b, new Vector3(0.75f, 0.03f, 2.6f), new Vector3(0.6f, 0.03f, 3.6f), 0.045f, 0.04f, 5);
        b.Submesh = 1;
        b.Tint = new Color32(200, 200, 200, 255);
        b.Rod(new Vector3(-0.8f, 0.4f, 0.2f), new Vector3(0.95f, 0.55f, 0.2f), 0.035f, 6);
        return b.ToPaintedMesh("QBrokenCart");
    }

    /// <summary>Rubble along the walls' feet and broken flagstones round the scorched stones (M_QBlocks).</summary>
    private static Mesh YardRubble()
    {
        var b = new QuestPaintBuilder { UvScale = YardStoneUvScale };
        var random = new System.Random(701);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        // Fallen merlons and stones at the walls' feet (the right wall's clear of the hole the boss smashes, z 90 .. 101.5,
        // where its own rubble lies: QuestLevelMeshes.WallBreach.cs).
        foreach (Vector3 at in new[]
        {
            new Vector3(L.YardLeftX + 0.6f, L.YardFloor, 96.5f), new Vector3(L.YardRightX - 0.7f, L.YardFloor, 82.5f), new Vector3(L.YardRightX - 0.6f, L.YardFloor, 87.2f),
            new Vector3(L.YardLeftX + 0.8f, L.YardFloor, 84f), new Vector3(L.TowerLeftX0 - 0.6f, L.YardFloor, L.ArchZ - 0.8f),
        })
            QuestMeshKit.Rubble(b, at, Rand(0.9f, 1.6f), 9, YardGrey, random.Next(), 0.42f);

        // The scorched ground: blackened stones thrown up round the landing place (none on its middle, where it stands).
        Color charred = new Color(0.16f, 0.15f, 0.16f);
        for (int i = 0; i < 18; i++)
        {
            float a = Rand(0f, Mathf.PI * 2f), d = Rand(3.8f, L.ScorchRadius + 1.2f);
            Vector3 at = L.DragonLand + new Vector3(Mathf.Sin(a) * d, 0f, Mathf.Cos(a) * d * 0.8f);
            if (at.z < L.DragonLand.z - 3.6f && Mathf.Abs(at.x) < 3f) continue;      // the snout's side stays clear
            float size = Rand(0.3f, 0.7f);
            var dimensions = new Vector3(size * Rand(0.9f, 1.5f), size * Rand(0.18f, 0.35f), size * Rand(0.8f, 1.3f));
            b.Tint = QuestMeshKit.BlockTone(Color.Lerp(charred, Flag, Rand(0f, 0.35f)), random, 0.2f);
            QuestMeshKit.Stone(b, at + Vector3.up * dimensions.y * 0.3f, Quaternion.Euler(Rand(-25f, 25f), Rand(0f, 360f), Rand(-25f, 25f)), dimensions, size * 0.06f);
        }
        return b.ToPaintedMesh("QYardRubble");
    }

    /// <summary>The yard's flames: the four braziers' and the gatehouse's two torches (Arena/Flame; always burning here).</summary>
    private static Mesh YardFlames()
    {
        var flames = new List<QuestMeshKit.Flame>();
        foreach (Vector3 brazier in L.YardBraziers) QuestMeshKit.BrazierFlames(flames, brazier, 0f);
        foreach (L.Torch torch in L.GateTorches) QuestMeshKit.TorchFlames(flames, torch.flame, 0f);
        QuestMeshKit.TorchFlames(flames, L.PassageTorch.flame, 0f);
        return QuestMeshKit.FlameMesh("QYardFlames", flames);
    }
}
