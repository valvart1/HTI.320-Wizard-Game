using System.Collections.Generic;
using UnityEngine;
using L = QuestLevelLayout;

// Room4_Stairs (QUEST-SPEC-ACTS-2-3.md 4.1, 8.3): a closed shaft 2.4 m wide behind the sanctum's far wall, straight
// along +z: a threshold under a level vault behind the stair door, flight 1 (17 risers to the landing at y 3.0),
// the landing, flight 2 (17 risers to the gate chamber's floor at y 6.0). Grey-brown stone in horizontal courses,
// a barrel vault 3.0 m above the pitch line (level over the threshold and the landing), worn step blocks with
// nosings, two wall torches. Its only openings are the stair door (behind) and the gate chamber (ahead).
// Also Act II's partial method for the meshes: the stair, the gate chamber (QuestLevelMeshes.Gate.cs) and the
// sanctum's door leaves and vision panel (QuestLevelMeshes.Sanctum.Act2.cs).
public static partial class QuestLevelMeshes
{
    /// <summary>The stone of the ascent: a cool grey that the torches warm (on M_QBlocks' sandstone).</summary>
    public static readonly Color AscentStone = new Color(0.47f, 0.53f, 0.78f);
    private const float StairUvScale = 1.6f;

    static partial void Act2Meshes()
    {
        Save(StairStone());
        Save(StairSteps());
        Save(Torches("QStairTorches", L.StairTorches, 0.15f));
        var flames = new List<QuestMeshKit.Flame>();
        TorchFlames(flames, L.StairTorches);
        Save(QuestMeshKit.FlameMesh("QStairFlames", flames));
        GateChamber();
        SanctumAct2();
    }

    /// <summary>The shaft's creases: darker toward the steps and up in the vault.</summary>
    private static float StairOcclusion(Vector3 p, Vector3 n)
    {
        float above = p.y - L.StairPitchY(p.z);
        return Open(above, 0.7f, 0.55f) * Mathf.Lerp(1f, 0.72f, Smooth(L.StairSpringY(p.z) - L.StairPitchY(p.z) - 0.3f, 3.2f, above));
    }

    // z values where the vault's spring line bends (level over the threshold, raking, level over the landing, raking).
    private static float[] StairVaultBends()
    {
        float rakeStart = L.Flight1Z + (L.StairVaultLowestSpring - (L.StairVaultAbovePitch - L.StairHalfWidth)) * (L.LandingZ - L.Flight1Z) / L.LandingY;
        return new[] { L.StairDoorZ, rakeStart, L.LandingZ, L.Flight2Z, L.StairTopZ };
    }

    /// <summary>
    /// The shaft's stone (M_QBlocks): the shell behind the stones (shows in the joints), the two walls in courses,
    /// the vault in courses of wedge stones, the lintel's back over the door, two transverse arches (at the
    /// landing's ends), and the arch of the stair's mouth into the gate chamber.
    /// </summary>
    private static Mesh StairStone()
    {
        var b = new QuestPaintBuilder { UvScale = StairUvScale };
        var random = new System.Random(401);
        float w = L.StairHalfWidth, z0 = L.StairDoorZ, z1 = L.StairTopZ;
        Color stone = AscentStone;

        // ---- the shell: walls from below the steps up to the spring line, the vault's half circles, in strips along z.
        b.Tint = Backing(stone);
        var cuts = new List<float>();
        for (float z = z0; z < z1 - 0.01f; z += 0.25f) cuts.Add(z);
        cuts.Add(z1);
        foreach (float bend in StairVaultBends()) if (!cuts.Contains(bend)) cuts.Add(bend);
        if (!cuts.Contains(L.StairPocketEndZ)) cuts.Add(L.StairPocketEndZ);
        cuts.Sort();
        const int arc = 12;
        for (int i = 0; i + 1 < cuts.Count; i++)
        {
            float za = cuts[i], zb = cuts[i + 1];
            float fa = L.StairPitchY(za) - 0.4f, fb = L.StairPitchY(zb) - 0.4f;
            float sa = L.StairSpringY(za), sb = L.StairSpringY(zb);
            // Beside the door the walls have the leaves' pockets below the spring line (built after the loop).
            bool pocket = zb <= L.StairPocketEndZ + 1e-3f;
            for (int side = -1; side <= 1 && !pocket; side += 2)
                QuestMeshKit.Quad(b, new Vector3(side * w, fa, za), new Vector3(side * w, sa, za), new Vector3(side * w, sb, zb), new Vector3(side * w, fb, zb),
                                  new Vector3(-side, 0f, 0f));
            for (int k = 0; k < arc; k++)
            {
                float a0 = Mathf.PI * k / arc, a1 = Mathf.PI * (k + 1) / arc;
                Vector3 P(float a, float z, float s) => new Vector3(-Mathf.Cos(a) * w, s + Mathf.Sin(a) * w, z);
                Vector3 inward = -new Vector3(-Mathf.Cos((a0 + a1) * 0.5f), Mathf.Sin((a0 + a1) * 0.5f), 0f);
                QuestMeshKit.Quad(b, P(a0, za, sa), P(a1, za, sa), P(a1, zb, sb), P(a0, zb, sb), inward);
            }
        }

        // ---- the leaves' pockets: where the open leaves lie, flush with the walls (x 1.2 .. 1.56, z 54 .. 55.3, to the spring).
        b.Tint = QuestMeshKit.Tone(stone, 0.42f, 0.5f);
        float pz0 = z0, pz1 = L.StairPocketEndZ, py = L.StairVaultLowestSpring, pw = w + L.StairPocketDepth;
        for (int side = -1; side <= 1; side += 2)
        {
            float xi = side * w, xo = side * pw;
            QuestMeshKit.Quad(b, new Vector3(xo, 0f, pz0), new Vector3(xo, py, pz0), new Vector3(xo, py, pz1), new Vector3(xo, 0f, pz1), new Vector3(-side, 0f, 0f));
            QuestMeshKit.Quad(b, new Vector3(xi, py, pz0), new Vector3(xo, py, pz0), new Vector3(xo, py, pz1), new Vector3(xi, py, pz1), Vector3.down);
            QuestMeshKit.Quad(b, new Vector3(xi, 0f, pz1), new Vector3(xi, py, pz1), new Vector3(xo, py, pz1), new Vector3(xo, 0f, pz1), Vector3.back);
            QuestMeshKit.Quad(b, new Vector3(xi, 0f, pz0 + 0.002f), new Vector3(xi, py, pz0 + 0.002f), new Vector3(xo, py, pz0 + 0.002f), new Vector3(xo, 0f, pz0 + 0.002f), Vector3.forward);
            QuestMeshKit.Quad(b, new Vector3(xi, 0f, pz0), new Vector3(xo, 0f, pz0), new Vector3(xo, 0f, pz1), new Vector3(xi, 0f, pz1), Vector3.up);
        }

        // ---- the walls: horizontal courses; stones wholly under the steps or over the spring line are left out.
        var left = new QuestMeshKit.Frame(new Vector3(-w, 0f, z0), Vector3.forward, Vector3.up);     // frame x = z - z0
        var right = new QuestMeshKit.Frame(new Vector3(w, 0f, z1), Vector3.back, Vector3.up);       // frame x = z1 - z
        float length = z1 - z0, top = L.StairSpringY(z1) + 0.4f;
        for (int side = 0; side < 2; side++)
        {
            bool isLeft = side == 0;
            float Z(float x) => isLeft ? z0 + x : z1 - x;
            // The pocket beside the door, in this wall's frame.
            Rect pocketRect = isLeft ? new Rect(0f, -0.4f, pz1 - z0, py + 0.4f) : new Rect(z1 - pz1, -0.4f, pz1 - z0, py + 0.4f);
            bool Hidden(Rect s)
            {
                float lowA = L.StairPitchY(Z(s.xMin)), lowB = L.StairPitchY(Z(s.xMax));
                float highA = L.StairSpringY(Z(s.xMin)), highB = L.StairSpringY(Z(s.xMax));
                return s.yMax < Mathf.Min(lowA, lowB) - 0.05f || s.yMin > Mathf.Max(highA, highB) + 0.05f || s.Overlaps(pocketRect);
            }
            QuestMeshKit.Masonry(b, isLeft ? left : right, 0f, length, -0.3f, top, 0.5f, 0.7f, 1.35f, stone, 410 + side, Hidden, 0.035f);
        }

        // ---- the vault: courses of stones along z (12 round the half circle), each stone a block on the curved shell.
        for (int k = 0; k < arc; k++)
        {
            float a0 = Mathf.PI * k / arc, a1 = Mathf.PI * (k + 1) / arc;
            float am = (a0 + a1) * 0.5f;
            Vector3 inward = -new Vector3(-Mathf.Cos(am), Mathf.Sin(am), 0f);
            Color tone = stone * Mathf.Lerp(0.95f, 0.8f, Mathf.Sin(am));
            tone.a = 1f;
            float z = z0 + (k % 2 == 0 ? 0f : 0.31f);
            if (z > z0) StairVaultStone(b, a0, a1, z0, z, inward, tone, random);
            while (z < z1 - 0.05f)
            {
                float zn = Mathf.Min(z1, z + Mathf.Lerp(0.5f, 0.85f, (float)random.NextDouble()));
                if (z1 - zn < 0.3f) zn = z1;
                // A stone must not bend with the vault: split it where the spring line bends.
                float from = z;
                foreach (float bend in StairVaultBends())
                    if (bend > from + 0.05f && bend < zn - 0.05f) { StairVaultStone(b, a0, a1, from, bend, inward, tone, random); from = bend; }
                StairVaultStone(b, a0, a1, from, zn, inward, tone, random);
                z = zn;
            }
        }

        // ---- the lintel's back over the door (the vestibule's end wall, seen from the stair) and the door's reveal head.
        b.Tint = Backing(stone);
        float spring0 = L.StairSpringY(z0);
        var lunette = new List<Vector2> { new Vector2(-w, L.StairDoorHeight), new Vector2(-w, spring0) };
        for (int i = 1; i < arc; i++) lunette.Add(new Vector2(-Mathf.Cos(Mathf.PI * i / arc) * w, spring0 + Mathf.Sin(Mathf.PI * i / arc) * w));
        lunette.Add(new Vector2(w, spring0));
        lunette.Add(new Vector2(w, L.StairDoorHeight));
        var hub = new Vector3(0f, L.StairDoorHeight, z0 + 0.002f);
        for (int i = 0; i + 1 < lunette.Count; i++)
            QuestMeshKit.Quad(b, hub, new Vector3(lunette[i].x, lunette[i].y, z0 + 0.002f), new Vector3(lunette[i + 1].x, lunette[i + 1].y, z0 + 0.002f), hub, Vector3.forward);
        b.Tint = QuestMeshKit.Tone(Color.Lerp(stone, Pale, 0.25f), 0.9f);
        // The lintel: one long stone over the door on the inside, under the vault's level part.
        QuestMeshKit.Stone(b, new Vector3(0f, L.StairDoorHeight + 0.14f, z0 + 0.12f), new Vector3(2f * w + 0.02f, 0.28f, 0.24f), 0.03f);

        // ---- two transverse arches, where the flights meet the landing, and the mouth's arch at the top.
        foreach (float z in new[] { L.LandingZ + 0.18f, L.Flight2Z - 0.18f, L.StairTopZ - 0.2f })
        {
            float s = L.StairSpringY(z);
            const int stones = 9;
            for (int i = 0; i < stones; i++)
            {
                float a0 = Mathf.PI * i / stones, a1 = Mathf.PI * (i + 1) / stones;
                Vector3 inA = new Vector3(-Mathf.Cos(a0), Mathf.Sin(a0), 0f), inB = new Vector3(-Mathf.Cos(a1), Mathf.Sin(a1), 0f);
                Vector3 c = new Vector3(0f, s, z);
                Color32 tone = QuestMeshKit.BlockTone(Color.Lerp(stone, Pale, 0.2f), random, 0.12f);
                ArchWedge(b, c + inA * (w - 0.16f), c + inB * (w - 0.16f), c + inB * (w + 0.02f), c + inA * (w + 0.02f), 0.36f, tone);
            }
            // The pilasters the arch stands on.
            b.Tint = QuestMeshKit.BlockTone(Color.Lerp(stone, Pale, 0.15f), random, 0.1f);
            for (int side = -1; side <= 1; side += 2)
            {
                float floor = L.StairStepY(z) - 0.2f;
                QuestMeshKit.Stone(b, new Vector3(side * (w - 0.07f), (floor + s) * 0.5f, z), new Vector3(0.18f, s - floor, 0.4f), 0.025f);
            }
        }
        // ---- the envelope: a dark box round the shaft (the stair door and the mouth left free; QuestLevelMeshes.Gate.cs).
        b.Tint = QuestMeshKit.Tone(stone, 0.08f, 0.3f);
        // (It starts 1 cm behind the sanctum's far wall, so nothing of it can show on the wall's face.)
        Envelope(b, -pw - 0.2f, pw + 0.2f, -0.7f, L.StairSpringY(z1) + w + 0.5f, z0 + 0.01f, z1 + 0.02f,
                 x => Mathf.Abs(x) < w ? new Vector2(-0.02f, L.StairDoorHeight + 0.02f) : (Vector2?)null, StairMouth);
        return b.ToPaintedMesh("QStairStone", StairOcclusion);
    }

    /// <summary>One stone of the stair's vault between the angles a0..a1 and z za..zb, standing out of the shell toward the middle.</summary>
    private static void StairVaultStone(QuestPaintBuilder b, float a0, float a1, float za, float zb, Vector3 inward, Color tone, System.Random random)
    {
        float w = L.StairHalfWidth;
        float sa = L.StairSpringY(za), sb = L.StairSpringY(zb);
        Vector3 P(float a, float z, float s) => new Vector3(-Mathf.Cos(a) * w, s + Mathf.Sin(a) * w, z);
        Block3D(b, P(a0, za, sa), P(a1, za, sa), P(a1, zb, sb), P(a0, zb, sb), inward, 0.03f * Mathf.Lerp(0.7f, 1.2f, (float)random.NextDouble()),
                Mathf.Lerp(0.014f, 0.024f, (float)random.NextDouble()), QuestMeshKit.BlockTone(tone, random, 0.12f), random);
    }

    /// <summary>
    /// A hand-cut stone on a curved or sloping surface: the four corners (in order around it) are put into a
    /// frame through the first, its face standing out toward 'inward'.
    /// </summary>
    private static void Block3D(QuestPaintBuilder b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 inward, float proud, float bevel,
                                Color32 tone, System.Random random)
    {
        Vector3 right = (p3 - p0).normalized;
        Vector3 up = Vector3.ProjectOnPlane(p1 - p0, right).normalized;
        if (Vector3.Dot(Vector3.Cross(up, right), inward) < 0f) right = -right;
        var f = new QuestMeshKit.Frame(p0, right, up);
        Vector2 C(Vector3 p) => new Vector2(Vector3.Dot(p - p0, right), Vector3.Dot(p - p0, up));
        QuestMeshKit.Block(b, f, C(p0), C(p1), C(p2), C(p3), proud, bevel, tone, random);
    }

    /// <summary>A wedge of an arch: the four corners on its face (in the plane of the arch), 'depth' thick along z.</summary>
    private static void ArchWedge(QuestPaintBuilder b, Vector3 a, Vector3 c, Vector3 d, Vector3 e, float depth, Color32 tone)
    {
        b.Tint = tone;
        Vector3 h = Vector3.forward * depth * 0.5f;
        Vector3[] front = { a - h, c - h, d - h, e - h }, back = { a + h, c + h, d + h, e + h };
        Vector3 middle = (a + c + d + e) * 0.25f;
        QuestMeshKit.Quad(b, front[0], front[1], front[2], front[3], Vector3.back);
        QuestMeshKit.Quad(b, back[0], back[1], back[2], back[3], Vector3.forward);
        for (int i = 0; i < 4; i++)
        {
            int j = (i + 1) % 4;
            Vector3 mid = (front[i] + front[j]) * 0.5f;
            Vector3 outward = mid - middle;
            outward.z = 0f;
            QuestMeshKit.Quad(b, front[i], front[j], back[j], back[i], outward);
        }
    }

    /// <summary>
    /// The steps (M_QBlocks): 17 per flight, each one or two worn blocks across the shaft with a rounded nosing,
    /// the landing's and the threshold's flags, and a narrow kerb along each wall. The step under the eye is
    /// QuestLevelLayout.StairStepY.
    /// </summary>
    private static Mesh StairSteps()
    {
        var b = new QuestPaintBuilder { UvScale = StairUvScale };
        var random = new System.Random(421);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        float w = L.StairHalfWidth;
        Color tread = Color.Lerp(AscentStone, Pale, 0.35f);

        void Flight(float zStart, float yStart)
        {
            for (int i = 0; i < L.StairRisers; i++)
            {
                float z = zStart + i * L.StairRun, y = yStart + (i + 1) * L.StairRise;
                float split = Rand(-0.5f, 0.5f);
                bool one = random.NextDouble() < 0.4;
                float worn = Rand(0.85f, 1.05f);
                b.Tint = QuestMeshKit.Tone(tread, worn);
                // The block: its top is the tread, its front the riser, a nosing 2 cm over the riser below.
                float depth = L.StairRun + 0.06f, height = L.StairRise + 0.08f;
                var centreZ = z - 0.02f + depth * 0.5f;
                if (one) QuestMeshKit.Stone(b, new Vector3(0f, y - height * 0.5f, centreZ), new Vector3(2f * w, height, depth), 0.025f);
                else
                {
                    QuestMeshKit.Stone(b, new Vector3((-w + split) * 0.5f, y - height * 0.5f, centreZ), new Vector3(split + w - 0.006f, height, depth), 0.025f);
                    b.Tint = QuestMeshKit.Tone(tread, worn * Rand(0.9f, 1.05f));
                    QuestMeshKit.Stone(b, new Vector3((w + split) * 0.5f, y - height * 0.5f, centreZ), new Vector3(w - split - 0.006f, height, depth), 0.025f);
                }
            }
        }
        Flight(L.Flight1Z, 0f);
        Flight(L.Flight2Z, L.LandingY);
        // Under each flight, a dark sloping bed below the blocks' feet: the joints between a step's two blocks are open
        // gaps, and without it they would show what lies below the stair (the yard's far ranges, once rooms 6-7 are on).
        b.Tint = Backing(tread);
        foreach (float z0 in new[] { L.Flight1Z, L.Flight2Z })
        {
            float za = z0 - 0.05f, zb = z0 + L.StairRisers * L.StairRun + 0.05f;
            float ya = L.StairPitchY(z0) - 0.32f, yb = L.StairPitchY(z0 + L.StairRisers * L.StairRun) - 0.32f;
            QuestMeshKit.Quad(b, new Vector3(-w, ya, za), new Vector3(-w, yb, zb), new Vector3(w, yb, zb), new Vector3(w, ya, za), Vector3.up);
        }

        // The threshold under the door and the landing: big flags.
        void Flags(float za, float zb, float y, int seed)
        {
            b.Tint = Backing(tread);
            Floor(b, -w, w, za, zb, y - FloorJoint);
            QuestMeshKit.Masonry(b, new QuestMeshKit.Frame(new Vector3(0f, y - FloorJoint, 0f), Vector3.right, Vector3.forward), -w, w, za, zb,
                                 0.8f, 0.9f, 1.3f, tread, seed, null, FloorJoint, null, 0.06f);
        }
        Flags(L.StairDoorZ - 0.05f, L.Flight1Z, 0f, 431);
        Flags(L.Flight1Z + L.StairRisers * L.StairRun - 0.02f, L.Flight2Z, L.LandingY, 433);

        // A kerb along each wall, following the steps (it hides the steps' ends against the wall).
        b.Tint = QuestMeshKit.Tone(Color.Lerp(AscentStone, Color.black, 0.2f));
        for (int side = -1; side <= 1; side += 2)
        {
            for (float z = L.Flight1Z; z < L.StairTopZ - 0.01f; z += L.StairRun)
            {
                float y = L.StairStepY(z + 0.01f);
                QuestMeshKit.Stone(b, new Vector3(side * (w - 0.05f), y - 0.02f, z + L.StairRun * 0.5f), new Vector3(0.1f, 0.1f, L.StairRun + 0.01f), 0.02f);
            }
        }
        return b.ToPaintedMesh("QStairSteps", (p, n) => Open(L.StairHalfWidth - Mathf.Abs(p.x), 0.5f, 0.6f));
    }
}
