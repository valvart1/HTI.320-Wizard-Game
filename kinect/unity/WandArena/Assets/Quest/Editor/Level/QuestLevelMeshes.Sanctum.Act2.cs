using System.Collections.Generic;
using UnityEngine;
using L = QuestLevelLayout;

// The sanctum's parts of Act II (QUEST-SPEC-ACTS-2-3.md 3.5, 8.3): the stair door in the far wall and the vision's
// round panel.
//
// The stair door: the far wall (wall 0, z 54) under its round panel splits into two stone leaves, 2.4 x 3.2 m.
// The leaves are not a copy laid over the wall: SanctumWalls (QuestLevelMeshes.Sanctum.cs) builds the far wall
// through the three hooks below, which lay every stone exactly as before (same courses, shades, texture pieces,
// in the same random order) but cut the stones that cross the door's outline at its edges and put the pieces
// inside it into the leaves' meshes (QStairLeafL, QStairLeafR). Shut, the two leaves and the wall are today's
// wall: no seam, in every length. The cut runs along stone joints that look like any other joint.
// The leaves' meshes are in world coordinates, like the wall's: each leaf's renderer is a child of its hinge,
// offset back by the hinge's position.
public static partial class QuestLevelMeshes
{
    // The two leaves' builders while SanctumWalls runs (0 = LeafL, x -1.2 .. 0; 1 = LeafR, x 0 .. 1.2).
    private static QuestPaintBuilder[] stairLeaves;
    private const float DoorCutMin = 0.07f;     // a piece narrower than this beside a cut is not cut off: it goes with its neighbour

    /// <summary>The sanctum's Act II meshes: the stair door's leaves (filled while the walls were built) and the vision's panel.</summary>
    private static void SanctumAct2()
    {
        if (stairLeaves != null)
        {
            for (int i = 0; i < 2; i++)
            {
                QuestPaintBuilder b = stairLeaves[i];
                b.ResetPlace();
                LeafBody(b, i == 0 ? -L.StairDoorHalfWidth : 0f, i == 0 ? 0f : L.StairDoorHalfWidth, i == 0);
                Save(b.ToPaintedMesh(i == 0 ? "QStairLeafL" : "QStairLeafR", SanctumWallOcclusion));
            }
            stairLeaves = null;
        }
        Save(VisionPanel());
    }

    /// <summary>The far wall's occlusion, as SanctumWalls paints it (upright faces darker toward the floor).</summary>
    private static float SanctumWallOcclusion(Vector3 p, Vector3 n)
    {
        if (n.y < -0.7f) return 0.55f;
        if (n.y > 0.7f || p.y > L.SanctumWallHeight) return 1f;
        return Open(p.y, 1.1f, 0.55f);
    }

    /// <summary>The door's outline in the far wall's frame (x along the wall, y up; the same as world x and y).</summary>
    private static Rect StairDoorRect => new Rect(-L.StairDoorHalfWidth, 0f, 2f * L.StairDoorHalfWidth, L.StairDoorHeight);

    // ------------------------------------------------------------------ the hooks SanctumWalls calls for the far wall

    /// <summary>
    /// Hook 1 (the wall behind the stones, the first thing SanctumWalls lays for the far wall): the face with the
    /// door cut out, and the door's piece of it in the two leaves. Starts the leaves' builders.
    /// </summary>
    private static void FarWallFace(QuestPaintBuilder b, float half, float h)
    {
        stairLeaves = new QuestPaintBuilder[2];
        for (int i = 0; i < 2; i++) stairLeaves[i] = new QuestPaintBuilder { UvScale = b.UvScale, Matrix = b.Matrix, Tint = b.Tint };
        float w = L.StairDoorHalfWidth, d = L.StairDoorHeight;
        QuestMeshKit.Face(b, new Vector3(-half, 0f, 0f), Vector3.right, Vector3.up, half - w, h);
        QuestMeshKit.Face(b, new Vector3(w, 0f, 0f), Vector3.right, Vector3.up, half - w, h);
        QuestMeshKit.Face(b, new Vector3(-w, d, 0f), Vector3.right, Vector3.up, 2f * w, h - d);
        QuestMeshKit.Face(stairLeaves[0], new Vector3(-w, 0f, 0f), Vector3.right, Vector3.up, w, d);
        QuestMeshKit.Face(stairLeaves[1], new Vector3(0f, 0f, 0f), Vector3.right, Vector3.up, w, d);
    }

    /// <summary>
    /// Hook 2 (the courses of blocks): QuestMeshKit.Masonry for every wall; for the far wall the same courses,
    /// the same random numbers in the same order, but each stone (or each piece of a stone the round panel
    /// trims) that crosses the door's outline is cut there, its pieces inside the door laid in the leaves.
    /// The cut pieces take their texture from a second random source, so every other stone keeps its own.
    /// </summary>
    private static void SanctumMasonry(bool far, QuestPaintBuilder b, QuestMeshKit.Frame f, float x0, float x1, float y0, float y1, float course,
                                       float shortest, float longest, Color tone, int seed, System.Func<Rect, bool> leaveOut, float proud = 0.03f)
    {
        if (!far || stairLeaves == null)
        {
            QuestMeshKit.Masonry(b, f, x0, x1, y0, y1, course, shortest, longest, tone, seed, leaveOut, proud);
            return;
        }
        var random = new System.Random(seed);
        var cutRandom = new System.Random(seed * 31 + 7);
        var dummy = new QuestPaintBuilder { UvScale = b.UvScale };
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        int rows = Mathf.Max(1, Mathf.RoundToInt((y1 - y0) / course));
        float height = (y1 - y0) / rows;
        for (int row = 0; row < rows; row++)
        {
            float x = x0;
            while (x < x1 - 1e-3f)
            {
                // Exactly QuestMeshKit.Masonry's steps (with cracked = 0, no second builder).
                float width = Rand(shortest, longest);
                if (x1 - (x + width) < shortest * 0.6f) width = x1 - x;
                var stone = new Rect(x, y0 + row * height, width, height);
                x += width;
                float chip = random.NextDouble() < 0.12 ? Rand(0.04f, 0.11f) : 0f;
                float stands = proud * Rand(0.7f, 1.25f), bevel = Rand(0.016f, 0.03f);
                Color32 own = QuestMeshKit.BlockTone(tone, random);
                if (leaveOut != null && leaveOut(stone))
                {
                    foreach (bool fromLeft in new[] { true, false })
                    {
                        Rect piece = TrimmedStone(stone, leaveOut, fromLeft);
                        if (piece.width < 0.16f) continue;      // QuestMeshKit's MinTrimmedStone
                        if (!piece.Overlaps(StairDoorRect)) QuestMeshKit.Block(b, f, piece, stands, bevel, own, random);
                        else
                        {
                            QuestMeshKit.Block(dummy, f, piece, stands, bevel, own, random);
                            LayCut(b, f, piece, stands, bevel, own, cutRandom);
                        }
                    }
                    continue;
                }
                random.NextDouble();        // Masonry's 'cracked' draw (always a whole stone here)
                if (!stone.Overlaps(StairDoorRect)) QuestMeshKit.Block(b, f, stone, stands, bevel, own, random, chip);
                else
                {
                    QuestMeshKit.Block(dummy, f, stone, stands, bevel, own, random, chip);
                    LayCut(b, f, stone, stands, bevel, own, cutRandom);
                }
            }
        }
    }

    /// <summary>
    /// Hook 3 (the round panel's wedge stones): a wedge wholly outside the door goes into the wall as before; one
    /// inside it into its leaf; the two that cross the door's sides are cut along them (each part a four-cornered
    /// stone). The same random numbers are drawn as for a plain Block.
    /// </summary>
    private static void SanctumWedge(bool far, QuestPaintBuilder b, QuestMeshKit.Frame f, Vector2 c0, Vector2 c1, Vector2 c2, Vector2 c3,
                                     float proud, float bevel, Color32 tone, System.Random random)
    {
        Rect door = StairDoorRect;
        Vector2[] corners = { c0, c1, c2, c3 };
        int inside = 0;
        foreach (Vector2 c in corners) if (door.Contains(c)) inside++;
        if (!far || stairLeaves == null || inside == 0)
        {
            QuestMeshKit.Block(b, f, c0, c1, c2, c3, proud, bevel, tone, random);
            return;
        }
        var dummy = new QuestPaintBuilder { UvScale = b.UvScale };
        QuestMeshKit.Block(dummy, f, c0, c1, c2, c3, proud, bevel, tone, random);
        var cutRandom = new System.Random(Mathf.RoundToInt((c0.x + 10f) * 1000f) + Mathf.RoundToInt(c0.y * 100f));
        if (inside == 4)
        {
            Vector2 middle = (c0 + c1 + c2 + c3) * 0.25f;
            QuestMeshKit.Block(stairLeaves[middle.x < 0f ? 0 : 1], f, c0, c1, c2, c3, proud, bevel, tone, cutRandom);
            return;
        }
        // Cut along the door's side x = +-w (the panel's ring crosses it, not its top).
        float cut = (c0.x + c1.x + c2.x + c3.x) < 0f ? -L.StairDoorHalfWidth : L.StairDoorHalfWidth;
        List<Vector2> outer = new List<Vector2>(), inner = new List<Vector2>();
        for (int i = 0; i < 4; i++)
        {
            Vector2 p = corners[i], q = corners[(i + 1) % 4];
            bool pIn = Mathf.Abs(p.x) < L.StairDoorHalfWidth, qIn = Mathf.Abs(q.x) < L.StairDoorHalfWidth;
            (pIn ? inner : outer).Add(p);
            if (pIn != qIn)
            {
                Vector2 x = Vector2.Lerp(p, q, (cut - p.x) / (q.x - p.x));
                inner.Add(x);
                outer.Add(x);
            }
        }
        if (inner.Count != 4 || outer.Count != 4)
        {
            // Not the expected crossing: the whole wedge goes where its middle is.
            Vector2 middle = (c0 + c1 + c2 + c3) * 0.25f;
            if (door.Contains(middle)) QuestMeshKit.Block(stairLeaves[middle.x < 0f ? 0 : 1], f, c0, c1, c2, c3, proud, bevel, tone, cutRandom);
            else QuestMeshKit.Block(b, f, c0, c1, c2, c3, proud, bevel, tone, cutRandom);
            return;
        }
        QuestMeshKit.Block(b, f, outer[0], outer[1], outer[2], outer[3], proud, bevel, tone, cutRandom);
        QuestMeshKit.Block(stairLeaves[cut < 0f ? 0 : 1], f, inner[0], inner[1], inner[2], inner[3], proud, bevel, tone, cutRandom);
    }

    /// <summary>
    /// A stone that crosses the door's outline, cut at the door's sides, its middle (the seam between the leaves)
    /// and its top; each piece laid in the wall or in a leaf. A sliver narrower than DoorCutMin is not cut off.
    /// </summary>
    private static void LayCut(QuestPaintBuilder wall, QuestMeshKit.Frame f, Rect stone, float stands, float bevel, Color32 tone, System.Random random)
    {
        Rect door = StairDoorRect;
        var xs = new List<float> { stone.xMin };
        foreach (float c in new[] { door.xMin, 0f, door.xMax })
            if (c - xs[xs.Count - 1] >= DoorCutMin && stone.xMax - c >= DoorCutMin) xs.Add(c);
        xs.Add(stone.xMax);
        var ys = new List<float> { stone.yMin };
        if (door.yMax - stone.yMin >= DoorCutMin && stone.yMax - door.yMax >= DoorCutMin) ys.Add(door.yMax);
        ys.Add(stone.yMax);
        for (int i = 0; i + 1 < xs.Count; i++)
            for (int j = 0; j + 1 < ys.Count; j++)
            {
                var piece = new Rect(xs[i], ys[j], xs[i + 1] - xs[i], ys[j + 1] - ys[j]);
                Vector2 middle = piece.center;
                QuestPaintBuilder target = door.Contains(middle) ? stairLeaves[middle.x < 0f ? 0 : 1] : wall;
                QuestMeshKit.Block(target, f, piece, stands, bevel, tone, random);
            }
    }

    /// <summary>QuestMeshKit's trim (private there): the widest part of the stone from one end that leaveOut still accepts.</summary>
    private static Rect TrimmedStone(Rect stone, System.Func<Rect, bool> leaveOut, bool fromLeft)
    {
        Rect Part(float width) => new Rect(fromLeft ? stone.xMin : stone.xMax - width, stone.yMin, width, stone.height);
        float fits = 0f, tooWide = stone.width;
        if (leaveOut(Part(0.01f))) return Part(0f);
        for (int i = 0; i < 7; i++)
        {
            float middle = (fits + tooWide) * 0.5f;
            if (leaveOut(Part(middle))) tooWide = middle; else fits = middle;
        }
        return Part(fits);
    }

    /// <summary>
    /// What a leaf is besides the wall's face: a slab 0.32 m thick behind it, its edges and back dressed stone
    /// (they show while it swings and when it lies open in its pocket). World coordinates, before any turn.
    /// </summary>
    private static void LeafBody(QuestPaintBuilder b, float x0, float x1, bool left)
    {
        float z0 = L.StairDoorZ, z1 = L.StairDoorZ + L.StairLeafThickness, h = L.StairDoorHeight;
        b.Tint = QuestMeshKit.Tone(Dusk, 0.62f, 0.8f);
        // The back (toward the stair).
        QuestMeshKit.Quad(b, new Vector3(x0, 0f, z1), new Vector3(x0, h, z1), new Vector3(x1, h, z1), new Vector3(x1, 0f, z1), Vector3.forward);
        // The top.
        b.Tint = QuestMeshKit.Tone(Dusk, 0.7f, 0.9f);
        QuestMeshKit.Quad(b, new Vector3(x0, h, z0), new Vector3(x0, h, z1), new Vector3(x1, h, z1), new Vector3(x1, h, z0), Vector3.up);
        // The two edges: the seam's (x = 0) and the hinge's.
        b.Tint = QuestMeshKit.Tone(Dusk, 0.55f, 0.75f);
        foreach (float x in new[] { x0, x1 })
        {
            Vector3 facing = x == x0 ? Vector3.left : Vector3.right;
            QuestMeshKit.Quad(b, new Vector3(x, 0f, z0), new Vector3(x, h, z0), new Vector3(x, h, z1), new Vector3(x, 0f, z1), facing);
        }
        // An iron pin at the hinge, top and bottom, so the turn reads as a pivot.
        float hinge = left ? x0 : x1;
        b.Tint = QuestMeshKit.Tone(new Color(0.25f, 0.24f, 0.24f), 1f, 0.8f);
        foreach (float y in new[] { 0.06f, h - 0.06f })
            b.Box(new Vector3(hinge + (left ? 0.05f : -0.05f), y, z0 + 0.05f), new Vector3(0.1f, 0.12f, 0.1f));
    }

    // ------------------------------------------------------------------ the vision's round panel

    /// <summary>
    /// The round panel (M_QBlocks) the vision forms in: a drum of the sanctum's stone standing out of the wall
    /// above the cornice, its face a ring of 24 wedge stones (pale trim) round a smooth, dark, slightly sunk
    /// field, with eight small runes on the ring. World coordinates. Only the medium and full lengths show it
    /// (it is a child of the VisionCard anchor, a length part).
    /// </summary>
    private static Mesh VisionPanel()
    {
        var b = new QuestPaintBuilder { UvScale = 1.6f };
        var random = new System.Random(503);
        Vector3 c = L.VisionCentre;
        float rField = L.VisionRadius, rOuter = L.VisionRadius + L.VisionRing, back = L.VisionBackZ;
        Color trim = Color.Lerp(Dusk, Pale, 0.3f);
        const int segments = 48;

        // The drum's side, in two courses of stones round it.
        for (int course = 0; course < 2; course++)
        {
            float za = Mathf.Lerp(c.z + 0.02f, back, course * 0.5f), zb = Mathf.Lerp(c.z + 0.02f, back, (course + 1) * 0.5f);
            int stones = 16;
            float offset = course * 0.5f;
            for (int s = 0; s < stones; s++)
            {
                b.Tint = QuestMeshKit.BlockTone(Dusk, random, 0.15f);
                int k0 = Mathf.RoundToInt((s + offset) * segments / (float)stones), k1 = Mathf.RoundToInt((s + 1 + offset) * segments / (float)stones);
                for (int k = k0; k < k1; k++)
                {
                    float a0 = k * Mathf.PI * 2f / segments, a1 = (k + 1) * Mathf.PI * 2f / segments;
                    Vector3 P(float a, float z, float r) => new Vector3(c.x + Mathf.Sin(a) * r, c.y + Mathf.Cos(a) * r, z);
                    Vector3 outward = new Vector3(Mathf.Sin((a0 + a1) * 0.5f), Mathf.Cos((a0 + a1) * 0.5f), 0f);
                    QuestMeshKit.Quad(b, P(a0, za, rOuter - 0.02f), P(a1, za, rOuter - 0.02f), P(a1, zb, rOuter - 0.02f), P(a0, zb, rOuter - 0.02f), outward);
                }
            }
        }

        // The face: the ring of wedges (standing 0.06 m proud of the face's plane at z c.z + 0.04).
        var face = new QuestMeshKit.Frame(new Vector3(0f, 0f, c.z + 0.04f), Vector3.right, Vector3.up);
        // Behind the wedges' joints.
        b.Tint = Backing(Dusk);
        for (int k = 0; k < segments; k++)
        {
            float a0 = k * Mathf.PI * 2f / segments, a1 = (k + 1) * Mathf.PI * 2f / segments;
            Vector3 P(float a, float r) => face.Point(new Vector2(c.x + Mathf.Sin(a) * r, c.y + Mathf.Cos(a) * r));
            QuestMeshKit.Quad(b, P(a0, rField), P(a0, rOuter), P(a1, rOuter), P(a1, rField), Vector3.back);
        }
        const int wedges = 24;
        for (int i = 0; i < wedges; i++)
        {
            float a0 = (i + 0.5f) * Mathf.PI * 2f / wedges, a1 = (i + 1.5f) * Mathf.PI * 2f / wedges;
            Vector2 At(float r, float a) => new Vector2(c.x + Mathf.Sin(a) * r, c.y + Mathf.Cos(a) * r);
            float proud = i == wedges - 1 ? 0.1f : 0.06f;          // the keystone at the top stands out more
            QuestMeshKit.Block(b, face, At(rField, a0), At(rOuter, a0), At(rOuter, a1), At(rField, a1), proud, 0.02f,
                               QuestMeshKit.BlockTone(trim, random, 0.12f), random);
        }
        // Eight small runes in relief on the ring.
        b.Tint = QuestMeshKit.Tone(Pale, 0.85f);
        for (int i = 0; i < 8; i++)
        {
            float a = (i + 0.5f) * Mathf.PI * 2f / 8f;
            QuestMeshKit.Rune(b, new QuestMeshKit.Frame(new Vector3(0f, 0f, c.z - 0.025f), Vector3.right, Vector3.up),
                              new Vector2(c.x + Mathf.Sin(a) * (rField + L.VisionRing * 0.5f), c.y + Mathf.Cos(a) * (rField + L.VisionRing * 0.5f)), 0.16f, 20 + i * 3, 0.006f);
        }
        // The field: sunk 0.05 m behind the ring's plane, with a thin reveal; dark, smooth stone.
        float fieldZ = c.z + 0.09f;
        b.Tint = QuestMeshKit.Tone(Dusk, 0.5f, 0.7f);
        for (int k = 0; k < segments; k++)
        {
            float a0 = k * Mathf.PI * 2f / segments, a1 = (k + 1) * Mathf.PI * 2f / segments;
            Vector3 P(float a, float z) => new Vector3(c.x + Mathf.Sin(a) * rField, c.y + Mathf.Cos(a) * rField, z);
            Vector3 inward = -new Vector3(Mathf.Sin((a0 + a1) * 0.5f), Mathf.Cos((a0 + a1) * 0.5f), 0f);
            QuestMeshKit.Quad(b, P(a0, c.z + 0.04f), P(a1, c.z + 0.04f), P(a1, fieldZ), P(a0, fieldZ), inward);
        }
        b.Tint = QuestMeshKit.Tone(Dusk, 0.42f, 0.85f);
        var centre = new Vector3(c.x, c.y, fieldZ);
        for (int k = 0; k < segments; k++)
        {
            float a0 = k * Mathf.PI * 2f / segments, a1 = (k + 1) * Mathf.PI * 2f / segments;
            Vector3 p0 = new Vector3(c.x + Mathf.Sin(a0) * rField, c.y + Mathf.Cos(a0) * rField, fieldZ);
            Vector3 p1 = new Vector3(c.x + Mathf.Sin(a1) * rField, c.y + Mathf.Cos(a1) * rField, fieldZ);
            QuestMeshKit.Quad(b, p0, p1, centre, centre, Vector3.back);
        }
        return b.ToPaintedMesh("QVisionPanel", (p, n) =>
        {
            // The field darkens toward its rim (it is sunk), the drum's underside is in shadow.
            if (n.y < -0.6f) return 0.6f;
            float r = new Vector2(p.x - c.x, p.y - c.y).magnitude;
            return r < rField ? Mathf.Lerp(1f, 0.7f, Smooth(rField * 0.6f, rField, r)) : 1f;
        });
    }
}
