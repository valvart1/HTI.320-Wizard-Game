using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using L = QuestLevelLayout;

// The hole the boss smashes through the yard's right-hand curtain wall as it arrives (idea 2, 23 Nov: "make the wall
// break in the dragon fight scene start, so the dragon breaks it", then "It should be a full wall"; QuestLevelBuilder
// .WallBreach.cs places it, QuestDragonFx.Boss.cs breaks it). The walls' own mesh (QYardWalls, QuestLevelMeshes.Yard.cs)
// is cut along the hole's outline (QuestLevelLayout.BreachOutline: a U from the battlements down to a stump 2.2 m high,
// its far side broken down to about 7 m as far as the gatehouse's right tower; z BreachZ0 .. BreachZ1, across the wall's
// whole thickness) into the walls that stay (QYardWallsBreached) and the part
// that falls (QYardBreachIntact): drawn together they are QYardWalls exactly, so nothing changes until the boss strikes.
// Then the part goes and the broken edge shows (QYardBreachBroken: the wall's rubble core along the cut, broken stones
// standing in it), the rubble spilled into the yard and lying on the stump grows out of the dust (QYardBreachHeap), and
// the big blocks thrown out of the wall (QYardBreachBlock) come to rest in the yard.
// The broken edge keeps behind the outline (its stones set back into the wall, at most 0.12 m into the hole), so the
// boss's arrival and every later flight through the hole clear what still stands (QuestGameplaySelfTest.Dragon.cs
// measures it with the walls).
public static partial class QuestLevelMeshes
{
    public const string WallsBreached = "QYardWallsBreached", BreachIntact = "QYardBreachIntact", BreachBroken = "QYardBreachBroken",
                        BreachHeap = "QYardBreachHeap", BreachBlock = "QYardBreachBlock";

    /// <summary>The block the thrown stones are made of (metres, round its own middle: a course stone of the wall); each stone scales it.</summary>
    public static readonly Vector3 BreachBlockSize = new Vector3(1.1f, 0.58f, 0.8f);

    /// <summary>The hole's middle along the wall (z): where the boss strikes (QuestLevelLayout.BreachMiddle).</summary>
    public static float BreachMiddleZ => L.BreachMiddle;

    /// <summary>The outline's points in the world (z, y).</summary>
    public static Vector2[] BreachOutlineWorld()
    {
        Vector2[] o = L.BreachOutline;
        var w = new Vector2[o.Length];
        for (int i = 0; i < o.Length; i++) w[i] = new Vector2(o[i].x, L.YardFloor + o[i].y);
        return w;
    }

    /// <summary>The outline's height (world y) at z.</summary>
    public static float BreachCutY(float z) => L.YardFloor + L.BreachHeight(z);

    /// <summary>
    /// The hole's meshes, made from QYardWalls (QuestLevelMeshes.Run saved it before the scene is built): the walls with
    /// the hole cut out, the part that falls, the broken edge, the rubble and the thrown stones' block. False without QYardWalls.
    /// </summary>
    public static bool WallBreachMeshes()
    {
        Mesh walls = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "/QYardWalls.asset");
        if (walls == null) return false;
        CutBreach(walls, out Mesh rest, out Mesh part, out int cut);
        Mesh edge = BreachEdge(), heap = BreachHeapMesh(), block = BreachBlockMesh();
        // Save destroys the copies it writes over: count first.
        int restTriangles = rest.triangles.Length / 3, partTriangles = part.triangles.Length / 3, wallTriangles = walls.triangles.Length / 3;
        int edgeTriangles = edge.triangles.Length / 3, heapTriangles = heap.triangles.Length / 3, blockTriangles = block.triangles.Length / 3;
        Save(rest);
        Save(part);
        Save(edge);
        Save(heap);
        Save(block);
        AssetDatabase.SaveAssets();
        Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                "[QuestLevel] The right-hand wall's hole (idea 2): z {0:0.00} .. {1:0.00}, down to y {2:0.00}; QYardWalls ({6} triangles) cut into {3} + {4} " +
                                "({5} cut along the outline); the broken edge {7}, the rubble {8}, a thrown block {9}",
                                L.BreachZ0, L.BreachZ1, L.YardFloor + MinOutline(), restTriangles, partTriangles, cut, wallTriangles, edgeTriangles, heapTriangles, blockTriangles));
        return true;
    }

    private static float MinOutline()
    {
        float m = float.PositiveInfinity;
        foreach (Vector2 p in L.BreachOutline) m = Mathf.Min(m, p.y);
        return m;
    }

    // ------------------------------------------------------------------ the cut

    private struct CutVertex
    {
        public Vector3 position, normal;
        public Vector4 tangent;
        public Vector2 uv;
        public Color color;

        public static CutVertex Lerp(CutVertex a, CutVertex b, float t) => new CutVertex
        {
            position = Vector3.Lerp(a.position, b.position, t),
            normal = Vector3.Lerp(a.normal, b.normal, t).normalized,
            tangent = new Vector4(Mathf.Lerp(a.tangent.x, b.tangent.x, t), Mathf.Lerp(a.tangent.y, b.tangent.y, t), Mathf.Lerp(a.tangent.z, b.tangent.z, t), a.tangent.w),
            uv = Vector2.Lerp(a.uv, b.uv, t),
            color = Color.Lerp(a.color, b.color, t),
        };
    }

    /// <summary>One side of the cut: the source's triangles that stay whole (their vertices shared as before) and the cut polygons.</summary>
    private sealed class CutSide
    {
        private readonly Vector3[] v, n;
        private readonly Vector4[] t;
        private readonly Vector2[] uv;
        private readonly Color32[] c;
        private readonly List<Vector3> positions = new List<Vector3>(), normals = new List<Vector3>();
        private readonly List<Vector4> tangents = new List<Vector4>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<Color32> colors = new List<Color32>();
        private readonly List<int>[] triangles;
        private readonly Dictionary<int, int> kept = new Dictionary<int, int>();

        public CutSide(Mesh mesh)
        {
            v = mesh.vertices; n = mesh.normals; t = mesh.tangents; uv = mesh.uv; c = mesh.colors32;
            triangles = new List<int>[mesh.subMeshCount];
            for (int i = 0; i < triangles.Length; i++) triangles[i] = new List<int>();
        }

        public CutVertex At(int i) => new CutVertex
        {
            position = v[i], normal = n.Length > i ? n[i] : Vector3.up, tangent = t.Length > i ? t[i] : new Vector4(1f, 0f, 0f, 1f),
            uv = uv.Length > i ? uv[i] : Vector2.zero, color = c.Length > i ? (Color)c[i] : Color.white,
        };

        private int Keep(int i)
        {
            if (kept.TryGetValue(i, out int k)) return k;
            k = Add(At(i));
            kept[i] = k;
            return k;
        }

        private int Add(CutVertex x)
        {
            positions.Add(x.position);
            normals.Add(x.normal);
            tangents.Add(x.tangent);
            uvs.Add(x.uv);
            colors.Add(x.color);
            return positions.Count - 1;
        }

        public void Whole(int submesh, int a, int b, int d)
        {
            triangles[submesh].Add(Keep(a));
            triangles[submesh].Add(Keep(b));
            triangles[submesh].Add(Keep(d));
        }

        /// <summary>A convex polygon in the source's winding, as a fan; slivers without area are left out.</summary>
        public void Polygon(int submesh, List<CutVertex> poly)
        {
            if (poly.Count < 3) return;
            Vector3 area = Vector3.zero;
            for (int i = 1; i + 1 < poly.Count; i++) area += Vector3.Cross(poly[i].position - poly[0].position, poly[i + 1].position - poly[0].position);
            if (area.sqrMagnitude < 1e-12f) return;
            int first = Add(poly[0]);
            int previous = Add(poly[1]);
            for (int i = 2; i < poly.Count; i++)
            {
                int next = Add(poly[i]);
                triangles[submesh].Add(first);
                triangles[submesh].Add(previous);
                triangles[submesh].Add(next);
                previous = next;
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (positions.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.subMeshCount = triangles.Length;
            for (int i = 0; i < triangles.Length; i++) mesh.SetTriangles(triangles[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>Splits a convex polygon by the plane distance(p) = 0 into the part where it is at most 0 and the part where it is at least 0.</summary>
    private static void Split(List<CutVertex> poly, System.Func<Vector3, float> distance, out List<CutVertex> under, out List<CutVertex> over)
    {
        under = new List<CutVertex>(poly.Count + 2);
        over = new List<CutVertex>(poly.Count + 2);
        for (int i = 0; i < poly.Count; i++)
        {
            CutVertex a = poly[i], b = poly[(i + 1) % poly.Count];
            float da = distance(a.position), db = distance(b.position);
            if (da <= 0f) under.Add(a);
            if (da >= 0f) over.Add(a);
            if ((da < 0f && db > 0f) || (da > 0f && db < 0f))
            {
                CutVertex x = CutVertex.Lerp(a, b, da / (da - db));
                under.Add(x);
                over.Add(x);
            }
        }
    }

    /// <summary>
    /// QYardWalls cut along the hole: every triangle of the right-hand wall in the hole's span is split by the planes of
    /// the outline (its two ends' vertical planes across the wall, then each segment's slanting plane across the wall's
    /// thickness), the vertices on the cut interpolated, so the two meshes meet exactly.
    /// </summary>
    private static void CutBreach(Mesh walls, out Mesh rest, out Mesh part, out int cut)
    {
        var stay = new CutSide(walls);
        var fall = new CutSide(walls);
        Vector2[] outline = BreachOutlineWorld();
        // The far end a hair past BreachZ1: the hole runs to the wall's end against the gatehouse's tower (RightWallBackZ),
        // and the end faces there (the wall's, the parapet's, the merlons') lie in that plane: they are cut with the rest.
        float zNear = L.BreachZ0, zFar = L.BreachZ1 + 0.002f, lowest = L.YardFloor + MinOutline();
        float xInner = L.RightWallInnerX - 0.3f, xOuter = L.RightWallOuterX + 0.3f;
        Vector3[] v = walls.vertices;
        cut = 0;
        for (int s = 0; s < walls.subMeshCount; s++)
        {
            int[] tri = walls.GetTriangles(s);
            for (int i = 0; i + 2 < tri.Length; i += 3)
            {
                int a = tri[i], b = tri[i + 1], d = tri[i + 2];
                Vector3 min = Vector3.Min(v[a], Vector3.Min(v[b], v[d])), max = Vector3.Max(v[a], Vector3.Max(v[b], v[d]));
                bool inSpan = max.x >= xInner && min.x <= xOuter && max.z > zNear && min.z < zFar && max.y > lowest;
                if (!inSpan) { stay.Whole(s, a, b, d); continue; }
                // A triangle within the span wholly over the outline falls whole, one wholly under it stays whole (most of
                // the wall's stones): only those across the outline are cut.
                if (min.z >= zNear && max.z <= zFar)
                {
                    OutlineRange(outline, min.z, max.z, out float low, out float high);
                    if (min.y >= high) { fall.Whole(s, a, b, d); continue; }
                    if (max.y <= low) { stay.Whole(s, a, b, d); continue; }
                }
                cut++;
                var poly = new List<CutVertex> { stay.At(a), stay.At(b), stay.At(d) };
                Split(poly, p => p.z - zNear, out List<CutVertex> before, out List<CutVertex> after);
                stay.Polygon(s, before);
                Split(after, p => p.z - zFar, out List<CutVertex> span, out List<CutVertex> beyond);
                stay.Polygon(s, beyond);
                // Slab by slab along the outline; the slabs in a row that lie wholly under it (or wholly over it) go as one
                // piece, cut out of the span at the row's two ends, so a long face is not cut into slivers.
                List<CutVertex> left = span;
                int runSide = 0;
                float runFrom = 0f, runTo = 0f;
                void Flush()
                {
                    if (runSide == 0) return;
                    Split(span, p => p.z - runFrom, out _, out List<CutVertex> from);
                    Split(from, p => p.z - runTo, out List<CutVertex> piece, out _);
                    (runSide < 0 ? stay : fall).Polygon(s, piece);
                    runSide = 0;
                }
                for (int k = 0; k + 1 < outline.Length && left.Count >= 3; k++)
                {
                    Vector2 p0 = outline[k], p1 = outline[k + 1];
                    Split(left, p => p.z - p1.x, out List<CutVertex> slab, out List<CutVertex> next);
                    left = next;
                    if (slab.Count < 3) continue;
                    float slope = (p1.y - p0.y) / Mathf.Max(1e-4f, p1.x - p0.x);
                    float Over(Vector3 p) => p.y - (p0.y + (p.z - p0.x) * slope);
                    bool under = true, over = true;
                    foreach (CutVertex c in slab)
                    {
                        float h = Over(c.position);
                        if (h > 1e-5f) under = false;
                        if (h < -1e-5f) over = false;
                    }
                    int side = under ? -1 : over ? 1 : 0;
                    if (side != 0 && side == runSide) { runTo = p1.x; continue; }
                    Flush();
                    if (side != 0) { runSide = side; runFrom = p0.x; runTo = p1.x; continue; }
                    Split(slab, Over, out List<CutVertex> below, out List<CutVertex> above);
                    stay.Polygon(s, below);
                    fall.Polygon(s, above);
                }
                Flush();
            }
        }
        rest = stay.ToMesh(WallsBreached);
        part = fall.ToMesh(BreachIntact);
    }

    /// <summary>The outline's lowest and highest point (world y) between z0 and z1.</summary>
    private static void OutlineRange(Vector2[] outline, float z0, float z1, out float low, out float high)
    {
        float At(float z)
        {
            for (int k = 0; k + 1 < outline.Length; k++)
                if (z <= outline[k + 1].x) return Mathf.Lerp(outline[k].y, outline[k + 1].y, Mathf.InverseLerp(outline[k].x, outline[k + 1].x, z));
            return outline[outline.Length - 1].y;
        }
        low = Mathf.Min(At(z0), At(z1));
        high = Mathf.Max(At(z0), At(z1));
        foreach (Vector2 p in outline)
            if (p.x > z0 && p.x < z1) { low = Mathf.Min(low, p.y); high = Mathf.Max(high, p.y); }
    }

    // ------------------------------------------------------------------ what stands after

    /// <summary>A stone's half size along the world axes, turned by 'turn'.</summary>
    private static Vector3 HalfExtent(Quaternion turn, Vector3 size)
    {
        Vector3 ax = turn * Vector3.right * size.x * 0.5f, ay = turn * Vector3.up * size.y * 0.5f, az = turn * Vector3.forward * size.z * 0.5f;
        return new Vector3(Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x), Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                           Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
    }

    /// <summary>The point at arc length 'want' along the outline (world z, y) and its segment's normal into the hole (z, y).</summary>
    private static Vector2 AlongOutline(Vector2[] w, float want, out Vector2 intoHole)
    {
        float run = 0f;
        for (int i = 0; i + 1 < w.Length; i++)
        {
            float seg = Vector2.Distance(w[i], w[i + 1]);
            if (run + seg >= want || i + 2 == w.Length)
            {
                Vector2 d = (w[i + 1] - w[i]) / Mathf.Max(1e-4f, seg);
                intoHole = new Vector2(-d.y, d.x);         // the outline runs from the near side to the far one: its left is up / into the hole
                return Vector2.Lerp(w[i], w[i + 1], Mathf.Clamp01((want - run) / Mathf.Max(1e-4f, seg)));
            }
            run += seg;
        }
        intoHole = Vector2.up;
        return w[w.Length - 1];
    }

    /// <summary>
    /// The broken edge that stays (M_QBlocks): along the outline, the wall's rubble core across its whole thickness (a
    /// little sunk in the middle, facing into the hole; the renderer throws two-sided shadows), and broken stones standing
    /// in the cut every 0.85 m (one or two across the wall, the bigger by the faces), each set back into what stands so
    /// that it stands at most 0.12 m into the hole (0.25 m up among the battlements, which nothing flies through), and
    /// a few stones hanging half loose from the hole's sides. Submesh 0 M_QBlocks.
    /// </summary>
    private static Mesh BreachEdge()
    {
        var b = new QuestPaintBuilder { UvScale = YardStoneUvScale };
        var random = new System.Random(947);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        Vector2[] w = BreachOutlineWorld();
        float inner = L.RightWallInnerX - 0.06f, outer = L.RightWallOuterX + 0.04f, top = L.YardFloor + L.WalkHeight;
        Color32 core = QuestMeshKit.Tone(Color.Lerp(YardGrey, Color.black, 0.35f), 0.75f, 0.8f);
        Color32 coreDeep = QuestMeshKit.Tone(Color.Lerp(YardGrey, Color.black, 0.45f), 0.7f, 0.7f);

        // ---- the core along the cut: each outline segment carried across the wall (two strips, the middle sunk), up to
        // the wall-walk; the parapet's broken ends over it where the outline crosses the walk.
        var sag = new float[w.Length];
        for (int i = 0; i < w.Length; i++) sag[i] = i == 0 || i == w.Length - 1 ? 0f : Rand(0.04f, 0.12f);
        for (int i = 0; i + 1 < w.Length; i++)
        {
            Vector2 p = w[i], q = w[i + 1];
            p.y = Mathf.Min(p.y, top);
            q.y = Mathf.Min(q.y, top);
            if (Vector2.Distance(p, q) < 1e-3f) continue;
            var facing = new Vector3(0f, q.x - p.x, -(q.y - p.y));          // into the hole (up, and toward its middle)
            float xm = (inner + outer) * 0.5f;
            Vector2 d = (q - p).normalized, n = new Vector2(-d.y, d.x);   // the sag goes back into the wall, away from the hole
            Vector3 Sunk(Vector2 at, float k) => new Vector3(xm, at.y - n.y * k, at.x - n.x * k);
            b.Tint = i % 3 == 1 ? coreDeep : core;
            QuestMeshKit.Quad(b, new Vector3(inner, p.y, p.x), new Vector3(inner, q.y, q.x), Sunk(q, sag[i + 1]), Sunk(p, sag[i]), facing);
            QuestMeshKit.Quad(b, Sunk(p, sag[i]), Sunk(q, sag[i + 1]), new Vector3(outer, q.y, q.x), new Vector3(outer, p.y, p.x), facing);
        }

        float parapet0 = L.RightWallOuterX - L.ParapetThickness, parapetTop = top + 0.75f;
        b.Tint = core;
        for (int i = 0; i + 1 < w.Length; i++)
        {
            Vector2 p = w[i], q = w[i + 1];
            if ((p.y - top) * (q.y - top) > 0f) continue;
            float z = Mathf.Lerp(p.x, q.x, Mathf.InverseLerp(p.y, q.y, top));
            Vector3 facing = q.y < p.y ? Vector3.forward : Vector3.back;       // the near end faces along +z into the hole
            QuestMeshKit.Quad(b, new Vector3(parapet0, top, z), new Vector3(parapet0, parapetTop, z), new Vector3(outer, parapetTop, z), new Vector3(outer, top, z), facing);
        }

        // ---- broken stones standing in the cut, every 0.85 m along it.
        float length = 0f;
        for (int i = 0; i + 1 < w.Length; i++) length += Vector2.Distance(w[i], w[i + 1]);
        int count = Mathf.CeilToInt(length / 0.85f);
        for (int j = 0; j <= count; j++)
        {
            Vector2 at = AlongOutline(w, j * length / count, out Vector2 into);
            if (at.y > top - 0.1f) continue;                                  // over the wall-walk: nothing to break
            float height = at.y - L.YardFloor;
            float over = height > 8.5f ? 0.25f : 0.12f;
            int across = random.NextDouble() < 0.35 ? 2 : 1;
            for (int k = 0; k < across; k++)
            {
                float size = k == 0 ? Rand(0.45f, 0.7f) : Rand(0.35f, 0.55f);
                var dims = new Vector3(size * Rand(1f, 1.5f), size * Rand(0.55f, 0.85f), size * Rand(0.8f, 1.3f));
                Quaternion turn = Quaternion.Euler(Rand(-20f, 20f), Rand(-25f, 25f), Rand(-20f, 20f));
                Vector3 half = HalfExtent(turn, dims);
                float x = k == 0 ? (random.NextDouble() < 0.5 ? inner + Rand(0.25f, 0.55f) : outer - Rand(0.25f, 0.55f)) : Rand(inner + 0.7f, outer - 0.7f);
                x = Mathf.Clamp(x, inner + half.x, outer - half.x);
                // Set back along the cut's normal: its farthest point into the hole at most 'over' past the outline.
                float reach = Mathf.Abs(into.x) * half.z + Mathf.Abs(into.y) * half.y;
                float back = reach - over + Rand(0f, 0.12f);
                var c = new Vector2(at.x, at.y) - into * back;
                b.Tint = QuestMeshKit.BlockTone(Color.Lerp(YardGrey, Color.black, Rand(0f, 0.15f)), random, 0.28f);
                QuestMeshKit.Stone(b, new Vector3(x, c.y, c.x), turn, dims, size * 0.1f);
            }
        }
        return b.ToPaintedMesh(BreachBroken);
    }

    /// <summary>The rubble's origin: on the yard's floor at the wall's yard face, in the hole's middle (the builder places it there).</summary>
    public static Vector3 BreachHeapOrigin => new Vector3(L.RightWallInnerX, L.YardFloor, BreachMiddleZ);

    /// <summary>
    /// The wall's rubble, round its own origin (BreachHeapOrigin; FX grows it out of the floor as the thrown blocks land):
    /// a slope of broken stone against the stump's yard face, from its top down onto the paving 3.5 m into the yard, big
    /// blocks of the wall tumbled over it, and broken stone lying on the stump in the hole (lower toward the drop, so
    /// the hole still reads). The rubble keeps 0.5 m under the hole's bottom where the boss flies through (the stump's
    /// top less 0.5 m), and its far end off the crashed dragon's right wing (the yard's back right). Submesh 0 M_QBlocks.
    /// </summary>
    private static Mesh BreachHeapMesh()
    {
        var b = new QuestPaintBuilder { UvScale = YardStoneUvScale };
        var random = new System.Random(953);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        float zNear = 91.9f - BreachMiddleZ, zFar = 99.75f - BreachMiddleZ;    // the hole's bottom (local z)
        float thick = L.RightWallOuterX - L.RightWallInnerX, stump = L.BreachStump;
        // Local x: out of the wall (+) and into the yard (-) from the yard face; z along the wall from the hole's middle.
        // The slope against the stump: rows of broken stone, higher near the face (few and big: they read from the station).
        for (int row = 0; row < 3; row++)
        {
            float x = -0.45f - row * 1.15f, y = Mathf.Max(0f, (stump - 0.75f) * (1f - row / 2.6f));
            for (float z = zNear + 0.8f; z < zFar - 0.5f; z += Rand(1.7f, 2.3f))
                QuestMeshKit.Rubble(b, new Vector3(x + Rand(-0.25f, 0.25f), y * Rand(0.8f, 1f), z), Rand(0.8f, 1.1f), 3, YardGrey, random.Next(), 0.66f);
        }
        // On the stump, in the hole: broken stone, kept low.
        for (float z = zNear + 0.7f; z < zFar - 0.4f; z += Rand(1.8f, 2.4f))
            QuestMeshKit.Rubble(b, new Vector3(thick * Rand(0.25f, 0.6f), stump - 0.66f, z), Rand(0.6f, 0.9f), 2, YardGrey, random.Next(), 0.45f);
        // Big blocks of the wall on the slope and the paving.
        for (int i = 0; i < 8; i++)
        {
            float size = Rand(0.6f, 1f);
            var dims = new Vector3(size * Rand(1.3f, 1.8f), size * Rand(0.6f, 0.8f), size * Rand(0.9f, 1.25f));
            Quaternion turn = Quaternion.Euler(Rand(-24f, 24f), Rand(-50f, 50f), Rand(-26f, 26f));
            Vector3 e = HalfExtent(turn, dims);
            float x = -Rand(0.6f, 4.2f);
            float z = Mathf.Clamp(Rand(-0.95f, 0.8f) * (zFar - zNear) * 0.5f, zNear + e.z, zFar - 0.6f - e.z);
            float ground = Mathf.Max(0f, (stump - 0.75f) * (1f + x / 3.2f));     // the slope's height there
            b.Tint = QuestMeshKit.BlockTone(Color.Lerp(YardGrey, Color.black, Rand(0f, 0.12f)), random, 0.25f);
            QuestMeshKit.Stone(b, new Vector3(x, ground + e.y * 0.8f, z), turn, dims, size * 0.08f);
        }
        return b.ToPaintedMesh(BreachHeap, (p, n) => Mathf.Lerp(0.55f, 1f, Smooth(0f, 0.8f, p.y)));
    }

    /// <summary>One cut stone of the wall (BreachBlockSize round its middle, chamfered), for the thrown blocks. Submesh 0 M_QBlocks.</summary>
    private static Mesh BreachBlockMesh()
    {
        var b = new QuestPaintBuilder { UvScale = YardStoneUvScale };
        b.Tint = QuestMeshKit.Tone(YardGrey, 0.92f);
        QuestMeshKit.Stone(b, Vector3.zero, BreachBlockSize, 0.07f);
        return b.ToPaintedMesh(BreachBlock);
    }
}
