using System.Collections.Generic;
using UnityEngine;
using L = QuestLevelLayout;

// Room2_Corridor's breach (QUEST-SPEC-ACTS-2-3.md 3.4, 6.6, 8.3; medium and full only): the vault between the
// ribs at z 34.3 and 36.6 has fallen in across its whole width, and the two ribs there are broken off near the
// crown. Above it a dark chamber, 6 m wide, the young dragon's lair; under it the heap of what fell, 1 m high,
// on which the young dragon lands. The corridor's own mesh (QCorridorStone) leaves the fallen part to the patch
// (QCorridorVaultPatch), which the short length shows instead, so the vault there is today's.
//
// Nothing here may show in short: whatever the breach adds lies above the vault's inner surface (radius 2.2 m)
// or inside the patch's own ribs, so the patch hides it. The level tour checks that pixel for pixel.
public static partial class QuestLevelMeshes
{
    private static void Breach()
    {
        Save(BreachEdges());
        Save(BreachChamber());
        Save(RubbleMound());
        Save(RubbleStones());
        Save(FireballCore());
    }

    // The vault's half circle (centre on the springing line) and where things are on it.
    private static Vector2 VaultCentre => new Vector2(0f, L.CorridorSpring);
    private static Vector2 OnVault(float angle, float radius) => VaultCentre + new Vector2(-Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
    private const int VaultCourses = 12;                        // as CorridorStone: one course of blocks per twelfth of the half circle
    private static float CourseAngle(int point) => Mathf.PI * point / VaultCourses;

    /// <summary>
    /// The broken edge of the vault, all in the corridor's cool grey (M_QBlocks): the vault's thickness where it
    /// broke (a face per course on either side of the hole, and the steps where the hole reaches past the
    /// ribs), the four broken ends of the two ribs with a stub that crumbles off each, and chunks of masonry
    /// that hang over the edge.
    /// </summary>
    private static Mesh BreachEdges()
    {
        var b = new QuestPaintBuilder { UvScale = CorridorStoneUvScale };
        var random = new System.Random(311);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        float r0 = L.CorridorHalfWidth, r1 = L.CorridorHalfWidth + L.VaultThickness;
        // Faces that meet the vault's inner surface start 5 mm behind it, and the ribs' ends lie 3 mm inside the
        // rib, so in short nothing of this shares a pixel's depth with the patch in front of it.
        const float behind = 0.005f, inside = 0.003f;
        Color32 broken = QuestMeshKit.Tone(Color.Lerp(CoolGrey, Color.black, 0.35f), 1f, 0.75f);

        // ---- the vault's thickness along the hole's two edges, course by course. The inner corners meet the
        //      cut in the shell exactly; the outer ones are ragged.
        for (int k = 0; k < VaultCourses; k++)
        {
            (float near, float far) = BreachRange(k);
            float a0 = CourseAngle(k), a1 = CourseAngle(k + 1);
            foreach ((float z, float into) in new[] { (near, 1f), (far, -1f) })
            {
                Vector2 p0 = OnVault(a0, r0 + behind), p1 = OnVault(a1, r0 + behind), q0 = OnVault(a0, r1 + Rand(-0.04f, 0.06f)), q1 = OnVault(a1, r1 + Rand(-0.04f, 0.06f));
                float j0 = into * Rand(0.02f, 0.14f), j1 = into * Rand(0.02f, 0.14f);
                b.Tint = QuestMeshKit.BlockTone(Color.Lerp(CoolGrey, Color.black, 0.3f), random, 0.3f);
                QuestMeshKit.Quad(b, new Vector3(p0.x, p0.y, z), new Vector3(p1.x, p1.y, z), new Vector3(q1.x, q1.y, z + j1), new Vector3(q0.x, q0.y, z + j0),
                                  new Vector3(0f, 0f, into));
            }
        }
        // ---- the steps where the hole reaches past the ribs (between courses 3 and 4, and 7 and 8): the face of
        //      the course that still stands, toward the broken crown.
        foreach ((int point, float toward) in new[] { (L.BreachCrownFirst, 1f), (L.BreachCrownLast + 1, -1f) })
        {
            float a = CourseAngle(point);
            Vector2 p = OnVault(a, r0 + behind), q = OnVault(a, r1);
            var tangent = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * toward;         // along the arc, toward the crown
            var facing = new Vector3(tangent.x, tangent.y, 0f);
            b.Tint = broken;
            QuestMeshKit.Quad(b, new Vector3(p.x, p.y, L.BreachCrownNearZ), new Vector3(p.x, p.y, L.BreachNearZ),
                              new Vector3(q.x, q.y, L.BreachNearZ), new Vector3(q.x, q.y, L.BreachCrownNearZ), facing);
            QuestMeshKit.Quad(b, new Vector3(p.x, p.y, L.BreachFarZ), new Vector3(p.x, p.y, L.BreachCrownFarZ),
                              new Vector3(q.x, q.y, L.BreachCrownFarZ), new Vector3(q.x, q.y, L.BreachFarZ), facing);
        }

        // ---- the ribs' broken ends: the rib's cross-section where it broke, and a stub of its last stone that
        //      crumbles away toward the crown. Both stay inside the rib's own band (radius 2.07-2.2 m, 0.42 m
        //      long): in short the patch's rib there hides them.
        foreach (float ribZ in new[] { L.BreachNearZ, L.BreachFarZ })
            foreach ((int point, float toward) in new[] { (L.BreachCrownFirst, 1f), (L.BreachCrownLast + 1, -1f) })
            {
                float a = CourseAngle(point);
                Vector2 outer = OnVault(a, r0 - inside), inner = OnVault(a, r0 - BreachRibDepth + inside);
                var tangent = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * toward;
                float h = BreachRibWidth * 0.5f - inside;
                b.Tint = QuestMeshKit.Tone(CoolGrey, 0.62f, 0.7f);
                QuestMeshKit.Quad(b, new Vector3(outer.x, outer.y, ribZ - h), new Vector3(outer.x, outer.y, ribZ + h),
                                  new Vector3(inner.x, inner.y, ribZ + h), new Vector3(inner.x, inner.y, ribZ - h), new Vector3(tangent.x, tangent.y, 0f));
                // The stub: a broken lump of the next rib stone, thinner and shorter than the rib.
                float reach = Rand(0.14f, 0.24f), depth = BreachRibDepth * Rand(0.45f, 0.7f);
                Vector2 middle = OnVault(a, r0 - depth * 0.5f - 0.004f) + tangent * (reach * 0.5f);
                b.Tint = QuestMeshKit.BlockTone(CoolGrey, random, 0.2f);
                float roll = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;
                QuestMeshKit.Stone(b, new Vector3(middle.x, middle.y, ribZ + Rand(-0.03f, 0.03f)), Quaternion.Euler(0f, 0f, roll + Rand(-4f, 4f)),
                                   new Vector3(reach, depth, BreachRibWidth * Rand(0.6f, 0.8f)), 0.02f);
            }

        // ---- chunks of the vault that hang over the edge, seen from below against the dark. Each lies wholly
        //      above the vault's inner surface (the patch covers it in short).
        for (int k = 0; k < VaultCourses; k++)
        {
            (float near, float far) = BreachRange(k);
            foreach ((float z, float into) in new[] { (near, 1f), (far, -1f) })
            {
                int chunks = random.NextDouble() < 0.6 ? 2 : 1;
                for (int c = 0; c < chunks; c++)
                {
                    float a = Mathf.Lerp(CourseAngle(k), CourseAngle(k + 1), Rand(0.2f, 0.8f));
                    var size = new Vector3(Rand(0.18f, 0.34f), Rand(0.12f, 0.22f), Rand(0.16f, 0.3f));
                    // Its local y points away from the vault's axis (radial), then a little askew.
                    Quaternion turn = Quaternion.Euler(0f, 0f, 90f - a * Mathf.Rad2Deg) * Quaternion.Euler(Rand(-12f, 12f), Rand(-15f, 15f), Rand(-8f, 8f));
                    float zc = z + into * Rand(0.0f, 0.12f);
                    float radius = r0 + 0.02f + size.y * 0.5f;
                    // Push it out until no corner dips below the inner surface.
                    for (int tries = 0; tries < 20 && LowestRadius(OnVault(a, radius), zc, size, turn) < r0 + 0.008f; tries++) radius += 0.02f;
                    Vector2 at = OnVault(a, radius);
                    b.Tint = QuestMeshKit.BlockTone(CoolGrey, random, 0.35f);
                    QuestMeshKit.Stone(b, new Vector3(at.x, at.y, zc), turn, size, 0.03f);
                }
            }
        }
        return b.ToPaintedMesh("QCorridorBreach", (p, n) => Mathf.Lerp(0.85f, 0.45f, Smooth(L.CorridorSpring, L.CorridorSpring + r1, p.y)));
    }

    /// <summary>The smallest distance from the vault's axis of any corner of a box (centre, size, turn) at z: none may come inside the vault.</summary>
    private static float LowestRadius(Vector2 centre, float z, Vector3 size, Quaternion turn)
    {
        float lowest = float.MaxValue;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f);
            Vector3 p = new Vector3(centre.x, centre.y, z) + turn * Vector3.Scale(corner, size);
            lowest = Mathf.Min(lowest, (new Vector2(p.x, p.y) - VaultCentre).magnitude);
        }
        return lowest;
    }

    /// <summary>
    /// The dark chamber above the breach (M_QRock): rough rock on four sides and overhead, 6 m wide, from the
    /// springing line to 13.4 m. The end walls stop above the vault's back, so they never show inside the
    /// corridor. Lit only by what the corridor's torches and the young dragon's fire throw up through the
    /// hole, and painted darker the higher it goes, so it sinks into black.
    /// </summary>
    private static Mesh BreachChamber()
    {
        var s = new QuestSurface { UvScale = 2.7f };
        float w = L.ChamberHalfWidth, z0 = L.ChamberNearZ, z1 = L.ChamberFarZ, y0 = L.ChamberBottom, y1 = L.ChamberTop;
        float clear = L.CorridorHalfWidth + L.VaultThickness;     // the end walls keep above the vault's back
        Color rock = new Color(0.62f, 0.66f, 0.78f);
        s.Paint = p =>
        {
            float up = Smooth(L.CorridorSpring + 0.4f, y1 - 1.5f, p.y);
            float soot = 0.75f + 0.25f * QuestSurface.Noise(p * 1.7f, 7);
            return QuestMeshKit.Tone(rock, Mathf.Lerp(0.55f, 0.1f, up) * soot, Mathf.Lerp(0.8f, 0.4f, up));
        };
        // Rock relief: bulges in and out of each wall from fractal noise, and beds of rock about 0.9 m thick
        // whose lower edges stand out a little, so the torchlight from below catches a ledge every bed.
        Vector3 Rough(Vector3 p, Vector3 inward)
        {
            float bed = Mathf.Repeat(p.y / 0.9f + QuestSurface.Noise(p * 0.4f, 43) * 0.6f, 1f);
            float ledge = Smooth(0.75f, 1f, bed) * 0.16f;
            return p + inward * ((QuestSurface.Fbm(p * 0.9f, 3, 41) - 0.5f) * 0.7f + ledge);
        }
        // Side walls (facing the middle): u along z on the left wall, against it on the right.
        s.Grid(11, 24, (u, v) => Rough(new Vector3(-w, Mathf.Lerp(y0, y1, v), Mathf.Lerp(z0, z1, u)), Vector3.right));
        s.Grid(11, 24, (u, v) => Rough(new Vector3(w, Mathf.Lerp(y0, y1, v), Mathf.Lerp(z1, z0, u)), Vector3.left));
        // End walls: the far one faces the player (-z); each starts above the vault's back.
        float Foot(float x) => Mathf.Abs(x) >= clear ? y0 : Mathf.Max(y0, L.CorridorSpring + Mathf.Sqrt(clear * clear - x * x));
        s.Grid(14, 24, (u, v) =>
        {
            float x = Mathf.Lerp(-w, w, u);
            return Rough(new Vector3(x, Mathf.Lerp(Foot(x), y1, v), z1), Vector3.back);
        });
        s.Grid(14, 24, (u, v) =>
        {
            float x = Mathf.Lerp(w, -w, u);
            return Rough(new Vector3(x, Mathf.Lerp(Foot(x), y1, v), z0), Vector3.forward);
        });
        // The roof, facing down.
        s.Grid(14, 11, (u, v) => Rough(new Vector3(Mathf.Lerp(-w, w, u), y1, Mathf.Lerp(z1, z0, v)), Vector3.down));
        return s.ToMesh("QBreachChamber");
    }

    // ------------------------------------------------------------------ the heap of rubble under the breach

    /// <summary>
    /// The heap's height above the floor at (x, z): a mound of rubble 1 m high with a flat top where the young
    /// dragon stands (QuestLevelLayout.SmallDragonLand), rough on its slopes, sinking under the floor at its edge.
    /// </summary>
    public static float HeapHeight(float x, float z)
    {
        Vector3 c = L.HeapCentre;
        float dx = (x - c.x) / L.HeapRadiusX, dz = (z - c.z) / L.HeapRadiusZ;
        float rn = Mathf.Sqrt(dx * dx + dz * dz);
        float t = Mathf.Clamp01((rn - 0.22f) / 0.8f);
        float height = L.HeapTop * (1f - t * t * (3f - 2f * t));
        float rough = (QuestSurface.Fbm(new Vector3(x, 0f, z) * 2.6f, 3, 23) - 0.5f) * 0.22f * Smooth(0.25f, 0.6f, rn) * (1f - Smooth(0.85f, 1.05f, rn));
        height += rough;
        // The top is level around the landing point, within a centimetre.
        float fromTop = new Vector2(x - L.SmallDragonLand.x, z - L.SmallDragonLand.z).magnitude;
        float level = 1f - Smooth(L.HeapPlateau * 0.7f, L.HeapPlateau, fromTop);
        height = Mathf.Lerp(height, L.HeapTop, level);
        return rn > 1.02f ? -0.04f : height;
    }

    /// <summary>
    /// The mound of broken stone, grit and dust the heap is made of: the vault's own stone crushed (M_QBlocks in
    /// the corridor's cool grey, a little darker and dustier), as one smooth surface laid out from above.
    /// </summary>
    private static Mesh RubbleMound()
    {
        var s = new QuestSurface { UvScale = 0.9f };
        Vector3 c = L.HeapCentre;
        float x0 = c.x - L.HeapRadiusX - 0.1f, x1 = c.x + L.HeapRadiusX + 0.1f, z0 = c.z - L.HeapRadiusZ - 0.1f, z1 = c.z + L.HeapRadiusZ + 0.1f;
        Color dust = Color.Lerp(CoolGrey, Pale, 0.25f);
        s.Paint = p => QuestMeshKit.Tone(dust, Mathf.Lerp(0.6f, 0.85f, Mathf.Clamp01(p.y / L.HeapTop)) * (0.8f + 0.35f * QuestSurface.Noise(p * 3f, 5)),
                                         Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(p.y / 0.35f)));
        s.GridFromAbove(34, 30, (u, v) =>
        {
            float x = Mathf.Lerp(x0, x1, u), z = Mathf.Lerp(z0, z1, v);
            return new Vector3(x, HeapHeight(x, z), z);
        });
        return s.ToMesh("QRubbleMound");
    }

    /// <summary>
    /// What lies on the mound (M_QBlocks): blocks of the fallen vault, half sunk in, tilted with the slope;
    /// broken pieces and grit; two wedges of the broken ribs. None on the flat top, where the young dragon stands,
    /// and none on the left, where the walk to the sanctum passes the heap.
    /// </summary>
    private static Mesh RubbleStones()
    {
        var b = new QuestPaintBuilder { UvScale = CorridorStoneUvScale };
        var random = new System.Random(377);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        Vector3 c = L.HeapCentre;
        Vector3 Surface(float x, float z) => new Vector3(x, HeapHeight(x, z), z);
        Vector3 Normal(float x, float z)
        {
            const float e = 0.12f;
            Vector3 dx = Surface(x + e, z) - Surface(x - e, z), dz = Surface(x, z + e) - Surface(x, z - e);
            return Vector3.Cross(dz, dx).normalized;
        }
        bool Clear(float x, float z, float margin)
        {
            float fromTop = new Vector2(x - L.SmallDragonLand.x, z - L.SmallDragonLand.z).magnitude;
            return fromTop > L.HeapPlateau + margin && x > -1.15f;      // off the dragon's top and off the walk's side
        }

        // Blocks of the vault: 0.5-0.9 m long, a third sunk into the mound.
        int placed = 0;
        for (int tries = 0; tries < 200 && placed < 13; tries++)
        {
            float angle = Rand(0f, Mathf.PI * 2f), rn = Rand(0.4f, 0.95f);
            float x = c.x + Mathf.Cos(angle) * rn * L.HeapRadiusX, z = c.z + Mathf.Sin(angle) * rn * L.HeapRadiusZ;
            var size = new Vector3(Rand(0.5f, 0.9f), Rand(0.22f, 0.34f), Rand(0.32f, 0.46f));
            if (!Clear(x, z, size.x * 0.55f)) continue;
            Quaternion turn = Quaternion.FromToRotation(Vector3.up, Normal(x, z)) * Quaternion.Euler(Rand(-10f, 10f), Rand(0f, 360f), Rand(-14f, 14f));
            b.Tint = QuestMeshKit.BlockTone(CoolGrey, random, 0.3f);
            QuestMeshKit.Stone(b, Surface(x, z) + Normal(x, z) * (size.y * 0.18f), turn, size, 0.035f);
            placed++;
        }
        // Two wedges of the broken ribs, leaning on the heap's right and far side.
        foreach ((float x, float z, float yaw, float lean) in new[] { (1.25f, 35.0f, 70f, 24f), (0.55f, 36.75f, -15f, -30f) })
        {
            b.Tint = QuestMeshKit.Tone(CoolGrey, 0.8f);
            QuestMeshKit.Stone(b, Surface(x, z) + Vector3.up * 0.12f, Quaternion.Euler(lean, yaw, 8f), new Vector3(0.42f, 0.26f, 0.95f), 0.03f);
        }
        // Broken pieces and grit all over the slopes, and a few that rolled off onto the floor.
        for (int i = 0; i < 70; i++)
        {
            float angle = Rand(0f, Mathf.PI * 2f), rn = i < 55 ? Mathf.Sqrt(Rand(0.1f, 1f)) : Rand(1.0f, 1.35f);
            float x = c.x + Mathf.Cos(angle) * rn * L.HeapRadiusX, z = c.z + Mathf.Sin(angle) * rn * L.HeapRadiusZ;
            float size = Mathf.Lerp(0.05f, 0.26f, Rand(0f, 1f) * Rand(0f, 1f));
            bool onTop = !Clear(x, z, 0f);
            if (onTop) size = Mathf.Min(size, 0.07f);                       // only grit where its feet go
            if (x < -1.15f && x > -2.0f) size = Mathf.Min(size, 0.1f);      // and only small stones beside the walk
            var dimensions = new Vector3(size * Rand(0.7f, 1.3f), size * Rand(0.45f, 0.8f), size * Rand(0.7f, 1.2f));
            float ground = Mathf.Max(0f, HeapHeight(x, z));
            if (onTop) ground = L.HeapTop - dimensions.y * 0.3f;             // flush with the top
            b.Tint = QuestMeshKit.BlockTone(CoolGrey, random, 0.35f);
            QuestMeshKit.Stone(b, new Vector3(x, ground + dimensions.y * 0.32f, z), Quaternion.Euler(Rand(-18f, 18f), Rand(0f, 360f), Rand(-18f, 18f)),
                               dimensions, size * 0.14f);
        }
        return b.ToPaintedMesh("QRubbleStones", (p, n) => n.y < -0.6f ? 0.5f : Open(p.y, 0.35f, 0.55f));
    }

    /// <summary>The fireball target's core (QuestTarget.visuals): a small ball; FX builds the real fire under its Body.</summary>
    private static Mesh FireballCore()
    {
        var b = new ArenaMeshBuilder();
        b.Sphere(Vector3.zero, 0.16f, 12, 8);
        return b.ToMesh("QFireballCore");
    }
}
