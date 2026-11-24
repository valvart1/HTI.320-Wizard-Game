using System.Collections.Generic;
using UnityEngine;
using L = QuestLevelLayout;

// Room2_Corridor: a barrel-vaulted corridor of cool grey stone. The barrier stands in the big arch in its
// middle; between the ribs the walls have shallow niches with a relief or an urn; the path is a mosaic.
public static partial class QuestLevelMeshes
{
    public const float BarrierArchWidth = 0.7f, BarrierArchDepth = 0.26f;   // along the corridor, and out of the wall
    // The barrier arch's stones: BarrierRunes puts one rune in the middle of each.
    private const int BarrierWallStones = 5, BarrierArcStones = 15;
    // The niches: in the middle of the four bays between the ribs, on both walls, three wall courses high.
    private static readonly float[] CorridorNicheZ = { 28.55f, 30.85f, 33.15f, 35.45f };
    private const float CorridorCourse = 0.6f, CorridorNicheHalf = 0.55f;
    private const float BreachRibWidth = 0.42f, BreachRibDepth = 0.13f;     // every rib of the vault

    private static void Corridor()
    {
        Save(CorridorFloor());
        // The vault between the ribs at z 34.3 and 36.6 is laid in a second mesh, the patch that only the short
        // length shows (VaultPatch); the medium and full lengths show the breach there (QuestLevelMeshes.Breach.cs).
        // Together the two meshes are exactly today's corridor.
        var patch = new QuestPaintBuilder { UvScale = CorridorStoneUvScale };
        Save(CorridorStone(patch));
        Save(patch.ToPaintedMesh("QCorridorVaultPatch", CorridorOcclusion));
        Save(BarrierRunes());
        var torches = new List<L.Torch>(L.CorridorTorches);
        torches.AddRange(L.CorridorNearTorches);
        Save(Torches("QCorridorTorches", torches.ToArray(), 0.3f));
        var flames = new List<QuestMeshKit.Flame>();
        TorchFlames(flames, torches.ToArray());
        Save(QuestMeshKit.FlameMesh("QCorridorFlames", flames));
        Breach();
    }

    /// <summary>
    /// The corridor's cross-section from the left wall's foot over the vault to the right wall's foot:
    /// 'steps' points on each wall and 'arcSteps' around the half circle. Fills 'inward' with the direction
    /// into the corridor at each point. With steps = 0 it is the vault only, spring to spring.
    /// </summary>
    private static List<Vector2> CorridorSection(int steps, int arcSteps, List<Vector2> inward)
    {
        var points = new List<Vector2>();
        float w = L.CorridorHalfWidth, spring = L.CorridorSpring;
        for (int i = 0; i < steps; i++) { points.Add(new Vector2(-w, spring * i / steps)); inward?.Add(Vector2.right); }
        for (int i = 0; i <= arcSteps; i++)
        {
            float a = Mathf.PI * i / arcSteps;
            var direction = new Vector2(-Mathf.Cos(a), Mathf.Sin(a));
            points.Add(new Vector2(0f, spring) + direction * w);
            inward?.Add(-direction);
        }
        for (int i = steps - 1; i >= 0; i--) { points.Add(new Vector2(w, spring * i / steps)); inward?.Add(Vector2.left); }
        return points;
    }

    /// <summary>Submeshes: 0 flagstones (M_QFlag), 1 the mosaic path (M_QBlocks), 2 its brass lines (M_QBronze).</summary>
    private static Mesh CorridorFloor()
    {
        var b = new QuestPaintBuilder { UvScale = 1.4f };
        float w = L.CorridorHalfWidth, z0 = L.CorridorStartZ, z1 = L.CorridorEndZ;
        Flagstones(b, -w, w, z0, z1, 91);

        // The mosaic: small stones in three tones, laid in chevrons that point the way.
        const float tessera = 0.2f;
        b.Submesh = 1;
        b.UvScale = 0.8f;
        Color dark = Color.Lerp(CoolGrey, Color.black, 0.55f), warm = Color.Lerp(Honey, Pale, 0.3f);
        QuestMeshKit.Masonry(b, FloorFrame(), -L.PathHalfWidth, L.PathHalfWidth, z0, z1, tessera, tessera, tessera, Pale, 93, null, FloorJoint, stone =>
        {
            int column = Mathf.Abs(Mathf.RoundToInt(stone.center.x / tessera)), row = Mathf.RoundToInt((stone.center.y - z0) / tessera);
            if (column == 2) return Pale;                       // the two border rows
            int step = ((row - column) % 4 + 4) % 4;
            return step == 0 ? dark : step == 2 ? warm : Pale;
        });
        b.Submesh = 2;
        b.UvScale = 0.5f;
        BrassLines(b, z0, z1);
        return b.ToPaintedMesh("QCorridorFloor", (p, n) => Open(w - Mathf.Abs(p.x), 0.8f, 0.5f));
    }

    /// <summary>
    /// The corridor's stone in one mesh (M_QBlocks): walls and vault in courses of blocks, the ribs that carry
    /// the vault with a pilaster under each, the barrier's arch built of rune stones with a keystone, niches
    /// with a relief or an urn, and a few fallen stones.
    /// </summary>
    private const float CorridorStoneUvScale = 1.6f;

    /// <summary>
    /// Where the breach is in vault course k (0..11, spring to spring): from 'near' to 'far' along z. A stone of
    /// that course whose middle lies there belongs to the patch. Where the ribs are broken off near the crown
    /// the hole reaches past them.
    /// </summary>
    private static (float near, float far) BreachRange(int course)
    {
        bool crown = course >= L.BreachCrownFirst && course <= L.BreachCrownLast;
        return crown ? (L.BreachCrownNearZ, L.BreachCrownFarZ) : (L.BreachNearZ, L.BreachFarZ);
    }

    private static bool IsBreachRib(float z) => Mathf.Abs(z - L.BreachNearZ) < 0.01f || Mathf.Abs(z - L.BreachFarZ) < 0.01f;

    /// <summary>The corridor stone's creases: upright surfaces darken toward the floor; everything darkens a little up in the vault.</summary>
    private static float CorridorOcclusion(Vector3 p, Vector3 n)
    {
        if (n.y < -0.9f && p.y < 1f) return 0.55f;
        return Open(p.y, 0.9f, 0.55f) * Mathf.Lerp(1f, 0.7f, Smooth(L.CorridorSpring, L.CorridorSpring + L.CorridorHalfWidth, p.y));
    }

    private static Mesh CorridorStone(QuestPaintBuilder patch)
    {
        var b = new QuestPaintBuilder { UvScale = CorridorStoneUvScale };
        var random = new System.Random(53);
        float w = L.CorridorHalfWidth, spring = L.CorridorSpring, z0 = L.CorridorStartZ, z1 = L.CorridorEndZ, length = z1 - z0;

        // ---- the shell behind the stones (it shows in the joints): every piece of the cross-section, end to end.
        var shellInward = new List<Vector2>();
        List<Vector2> shell = CorridorSection(1, 12, shellInward);
        b.Tint = Backing(CoolGrey);
        patch.Tint = b.Tint;
        for (int i = 0; i + 1 < shell.Count; i++)
        {
            Vector2 p = shell[i], q = shell[i + 1], inside = (shellInward[i] + shellInward[i + 1]) * 0.5f;
            var facing = new Vector3(inside.x, inside.y, 0f);
            void Piece(QuestPaintBuilder to, float from, float until) =>
                QuestMeshKit.Quad(to, new Vector3(p.x, p.y, from), new Vector3(q.x, q.y, from), new Vector3(q.x, q.y, until), new Vector3(p.x, p.y, until), facing);
            // The two wall pieces run the whole length; each piece of the vault leaves its stretch of the breach to the patch.
            bool vault = i >= 1 && i <= shell.Count - 3;
            if (!vault) { Piece(b, z0, z1); continue; }
            (float near, float far) = BreachRange(i - 1);
            Piece(b, z0, near);
            Piece(patch, near, far);
            Piece(b, far, z1);
        }

        // ---- the walls: a plinth course, then three courses that stop at every niche.
        var left = new QuestMeshKit.Frame(new Vector3(-w, 0f, z0), Vector3.forward, Vector3.up);       // x of the frame = distance along the corridor
        var right = new QuestMeshKit.Frame(new Vector3(w, 0f, z1), Vector3.back, Vector3.up);
        float nicheTop = CorridorCourse * 4f;
        for (int side = 0; side < 2; side++)
        {
            QuestMeshKit.Frame wall = side == 0 ? left : right;
            QuestMeshKit.Masonry(b, wall, 0f, length, 0f, CorridorCourse, CorridorCourse, 1.1f, 1.8f, CoolGrey, 100 + side, null, 0.085f);
            // The niches' places along this wall, in the frame's own direction.
            var edges = new List<float> { 0f };
            foreach (float z in CorridorNicheZ)
            {
                float along = side == 0 ? z - z0 : z1 - z;
                edges.Add(along - CorridorNicheHalf);
                edges.Add(along + CorridorNicheHalf);
            }
            edges.Add(length);
            edges.Sort();
            for (int i = 0; i + 1 < edges.Count; i += 2)
                QuestMeshKit.Masonry(b, wall, edges[i], edges[i + 1], CorridorCourse, nicheTop, CorridorCourse, 0.6f, 1.2f, CoolGrey, 110 + side * 10 + i);
        }

        // ---- the vault: one course of blocks along every piece of the half circle.
        var arcInward = new List<Vector2>();
        List<Vector2> arc = CorridorSection(0, 12, arcInward);
        for (int i = 0; i + 1 < arc.Count; i++)
        {
            Vector2 p = arc[i], q = arc[i + 1];
            Vector2 up = (q - p).normalized;
            var course = new QuestMeshKit.Frame(new Vector3(p.x, p.y, z0), Vector3.forward, new Vector3(up.x, up.y, 0f));
            (float near, float far) = BreachRange(i);
            QuestMeshKit.Masonry(b, course, 0f, length, 0f, (q - p).magnitude, 1f, 0.7f, 1.4f, CoolGrey, 130 + i, null, 0.03f, null, 0f,
                                 patch, stone => stone.center.x + z0 >= near && stone.center.x + z0 <= far, null);
        }

        // ---- ribs with a pilaster under each.
        foreach (float z in L.CorridorRibZ)
        {
            b.Tint = QuestMeshKit.BlockTone(CoolGrey, random);
            if (IsBreachRib(z))
            {
                // The two ribs at the breach are broken off near the crown: that part of them is the patch's.
                patch.Tint = b.Tint;
                int first = L.BreachCrownFirst, last = L.BreachCrownLast + 1;      // arc points bounding the broken courses
                QuestMeshKit.Rib(b, arc.GetRange(0, first + 1), arcInward.GetRange(0, first + 1), z, BreachRibWidth, BreachRibDepth);
                QuestMeshKit.Rib(patch, arc.GetRange(first, last - first + 1), arcInward.GetRange(first, last - first + 1), z, BreachRibWidth, BreachRibDepth);
                QuestMeshKit.Rib(b, arc.GetRange(last, arc.Count - last), arcInward.GetRange(last, arc.Count - last), z, BreachRibWidth, BreachRibDepth);
            }
            else QuestMeshKit.Rib(b, arc, arcInward, z, BreachRibWidth, BreachRibDepth);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (w - 0.065f);
                b.Tint = QuestMeshKit.BlockTone(CoolGrey, random);
                QuestMeshKit.Stone(b, new Vector3(x, spring * 0.5f, z), new Vector3(0.13f, spring, 0.42f), 0.02f);
                b.Tint = QuestMeshKit.BlockTone(CoolGrey, random);
                QuestMeshKit.Stone(b, new Vector3(side * (w - 0.1f), 0.17f, z), new Vector3(0.2f, 0.34f, 0.56f), 0.025f);
                QuestMeshKit.Stone(b, new Vector3(side * (w - 0.1f), spring - 0.08f, z), new Vector3(0.2f, 0.16f, 0.56f), 0.025f);
            }
        }

        // ---- the barrier's arch: one stone per piece of the cross-section, its face exactly in the plane the
        //      rune quads lie on (QBarrierRunes), a bigger keystone at the crown, two foot blocks.
        var inward = new List<Vector2>();
        List<Vector2> section = CorridorSection(BarrierWallStones, BarrierArcStones, inward);
        float faceZ = L.BarrierZ - BarrierArchWidth * 0.5f, backZ = L.BarrierZ + BarrierArchWidth * 0.5f;
        const float bevelDepth = 0.02f;
        var face = new QuestMeshKit.Frame(new Vector3(0f, 0f, faceZ + bevelDepth), Vector3.right, Vector3.up);
        int keystone = (section.Count - 1) / 2;
        for (int i = 0; i + 1 < section.Count; i++)
        {
            bool key = i == keystone;
            float depth = key ? BarrierArchDepth + 0.12f : BarrierArchDepth;
            Vector2 p = section[i], q = section[i + 1], pi = p + inward[i] * depth, qi = q + inward[i + 1] * depth;
            Color32 tone = QuestMeshKit.BlockTone(key ? Color.Lerp(CoolGrey, Pale, 0.35f) : CoolGrey, random, 0.14f);
            QuestMeshKit.Block(b, face, p, pi, qi, q, bevelDepth, 0.02f, tone, random);
            // The stone's underside (toward the opening) and its back.
            b.Tint = QuestMeshKit.InCrease(tone, 0.85f, 0.8f);
            Vector2 n = (inward[i] + inward[i + 1]) * 0.5f;
            QuestMeshKit.Quad(b, new Vector3(pi.x, pi.y, faceZ + bevelDepth), new Vector3(qi.x, qi.y, faceZ + bevelDepth),
                              new Vector3(qi.x, qi.y, backZ), new Vector3(pi.x, pi.y, backZ), new Vector3(n.x, n.y, 0f));
            QuestMeshKit.Quad(b, new Vector3(p.x, p.y, backZ), new Vector3(q.x, q.y, backZ), new Vector3(qi.x, qi.y, backZ), new Vector3(pi.x, pi.y, backZ), Vector3.forward);
            if (!key) continue;
            // The keystone's two cheeks, where it hangs below its neighbours.
            foreach ((Vector2 outer, Vector2 inner) in new[] { (p + inward[i] * BarrierArchDepth, pi), (q + inward[i + 1] * BarrierArchDepth, qi) })
                QuestMeshKit.Quad(b, new Vector3(outer.x, outer.y, faceZ + bevelDepth), new Vector3(inner.x, inner.y, faceZ + bevelDepth),
                                  new Vector3(inner.x, inner.y, backZ), new Vector3(outer.x, outer.y, backZ), new Vector3(outer.x, 0f, 0f));
        }
        b.Tint = QuestMeshKit.Tone(CoolGrey, 0.9f);
        for (int side = -1; side <= 1; side += 2)
            QuestMeshKit.Stone(b, new Vector3(side * (w - 0.19f), 0.3f, L.BarrierZ + 0.02f), new Vector3(0.38f, 0.6f, BarrierArchWidth + 0.16f), 0.03f);

        // ---- the niches: a frame of four stones around a dark panel, with a rune in relief or an urn on the sill.
        for (int side = 0; side < 2; side++)
            for (int i = 0; i < CorridorNicheZ.Length; i++)
            {
                float z = CorridorNicheZ[i], sign = side == 0 ? -1f : 1f, x = sign * w;
                float inFront = -sign;                                              // from the wall into the corridor
                b.Tint = QuestMeshKit.BlockTone(CoolGrey, random, 0.1f);
                foreach (float edge in new[] { -1f, 1f })
                    QuestMeshKit.Stone(b, new Vector3(x + inFront * 0.035f, (CorridorCourse + nicheTop) * 0.5f, z + edge * (CorridorNicheHalf - 0.05f)),
                                       new Vector3(0.07f, nicheTop - CorridorCourse, 0.1f), 0.015f);
                QuestMeshKit.Stone(b, new Vector3(x + inFront * 0.045f, nicheTop - 0.06f, z), new Vector3(0.09f, 0.12f, 2f * CorridorNicheHalf), 0.02f);
                bool urn = (i + side) % 2 == 1;
                float sill = urn ? 0.24f : 0.1f;
                QuestMeshKit.Stone(b, new Vector3(x + inFront * sill * 0.5f, CorridorCourse + 0.05f, z), new Vector3(sill, 0.1f, 2f * CorridorNicheHalf + 0.08f), 0.02f);
                if (urn)
                {
                    Urn(b, new Vector3(x + inFront * 0.13f, CorridorCourse + 0.1f, z), 0.62f, 0.8f + 0.1f * i);
                    continue;
                }
                var panel = new QuestMeshKit.Frame(new Vector3(x, 0f, z), side == 0 ? Vector3.forward : Vector3.back, Vector3.up);
                b.Tint = QuestMeshKit.Tone(Color.Lerp(CoolGrey, Pale, 0.4f), 0.95f);
                // Only runes that cannot be read as a letter at this size (Algiz and Ingwaz): a metre-high N
                // beside the barrier looked like a hint for the N key.
                int rune = (i / 2 + side) % 2 == 0 ? 3 : 5;
                QuestMeshKit.Rune(b, panel, new Vector2(0f, (CorridorCourse + nicheTop) * 0.5f + 0.02f), 0.95f, rune, 0.012f);
            }

        // ---- a few stones that came down from the vault.
        b.Tint = QuestMeshKit.BlockTone(CoolGrey, random, 0.25f);
        QuestMeshKit.Stone(b, new Vector3(-1.75f, 0.17f, 29.0f), Quaternion.Euler(0f, 27f, 4f), new Vector3(0.55f, 0.34f, 0.4f), 0.04f);
        b.Tint = QuestMeshKit.BlockTone(CoolGrey, random, 0.25f);
        QuestMeshKit.Stone(b, new Vector3(1.7f, 0.14f, 30.7f), Quaternion.Euler(6f, -40f, 0f), new Vector3(0.46f, 0.28f, 0.36f), 0.04f);
        QuestMeshKit.Rubble(b, new Vector3(-1.6f, 0f, 29.5f), 0.45f, 7, CoolGrey, 71, 0.2f);
        QuestMeshKit.Rubble(b, new Vector3(1.75f, 0f, 35.5f), 0.4f, 6, CoolGrey, 72, 0.18f);

        return b.ToPaintedMesh("QCorridorStone", CorridorOcclusion);
    }

    /// <summary>
    /// Glowing runes on the front of the barrier's arch stones: one small quad in the middle of each stone,
    /// showing one of the decorative glyphs (cells 4..15) of the arena's rune atlas.
    /// </summary>
    private static Mesh BarrierRunes()
    {
        var b = new ArenaMeshBuilder();
        var inward = new List<Vector2>();
        List<Vector2> section = CorridorSection(BarrierWallStones, BarrierArcStones, inward);
        float z = L.BarrierZ - BarrierArchWidth * 0.5f - 0.006f;       // a hair in front of the arch's face
        const float size = 0.19f;
        int rune = 0;
        for (int i = 0; i + 1 < section.Count; i++)
        {
            Vector2 middle = (section[i] + section[i + 1]) * 0.5f, toInside = ((inward[i] + inward[i + 1]) * 0.5f).normalized;
            if (middle.y < 0.8f) continue;                             // none on the foot blocks
            Vector2 centre = middle + toInside * (BarrierArchDepth * 0.5f);
            // Each rune stands with its top toward the outside of the arch.
            Vector2 up = -toInside * (size * 0.5f), right = new Vector2(up.y, -up.x);
            int cell = 4 + (rune * 5 + 3) % 12;
            rune++;
            float u0 = (cell % 4) * 0.25f, v0 = (cell / 4) * 0.25f;
            Vector3 P(Vector2 p) => new Vector3(p.x, p.y, z);
            b.QuadUv(P(centre - right - up), P(centre - right + up), P(centre + right + up), P(centre + right - up),
                     new Vector2(u0, v0), new Vector2(u0, v0 + 0.25f), new Vector2(u0 + 0.25f, v0 + 0.25f), new Vector2(u0 + 0.25f, v0));
        }
        return b.ToMesh("QBarrierRunes");
    }
}
