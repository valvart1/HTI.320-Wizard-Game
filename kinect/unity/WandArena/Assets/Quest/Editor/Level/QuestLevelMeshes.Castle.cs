using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using L = QuestLevelLayout;

// The castle seen from outside, for the title screen (QuestLevelBuilder.Castle.cs; positions in QuestLevelLayout.Castle.cs).
// Seen from 120-200 m in the title and from a few metres at the dive's end, so the stone is a photo of ashlar on plain
// faces (M_QCastleStone), not stone-by-stone geometry as in the rooms; the forms carry the picture: crenellations,
// corbel bands, round towers under slate cones, the keep with its turrets, lit windows. Every mesh is in world
// coordinates (its object stands at the origin).
//   QCastleCrag       the rock the castle stands on, as overlapping noisy pillars down into the clouds (M_QCastleRock)
//   QCastleWalls      walls, towers, the keep, the halls, the yard, the gatehouse, the temple's gate; submeshes
//                     0 M_QCastleStone, 1 M_QFlag (grounds), 2 M_QPlank (doors), 3 M_Iron (lanterns, poles)
//   QCastleRoofs      the slate cones and roofs (M_QCastleRoof)
//   QCastleGlass      the torches' and lanterns' glass and their glow (M_QCastleWindow, M_QCastleWindowGlow)
//   QCastleWindows1..6  the lit windows and their glow on the walls, in groups (the prologue puts them out group by group)
//   QCastleBanners    banners and flags (M_QCastleBanner)
//   QCastleCliff      the yard's cliff with the cave's mouth, as the quest's (its functions), and the passage (M_QCastleRock)
//   QCastleMountain   the rock rising behind the yard's cliff (M_QCastleRock)
//   QCastleRange      the far range round the title's view (M_QVistaRock)
//   QCastleSky        the title's sky dome (M_QSky: stars, the night's gradient toward the title's moon in the vertex colours)
public static partial class QuestLevelMeshes
{
    /// <summary>The exterior's triangles per mesh, for the scene build's log.</summary>
    public static string CastleStats = "";
    public static int CastleTriangles;

    /// <summary>The castle's stone: the yard's cool grey (QuestLevelMeshes.Yard), a shade paler where the moon reaches it.</summary>
    private static readonly Color CastleGrey = new Color(0.5f, 0.56f, 0.74f);
    /// <summary>The current part's own shade of the stone (towers, walls and halls differ a little).</summary>
    private static Color partTone = Color.white;
    private static void PartTone(int seed)
    {
        var r = new System.Random(seed);
        float v = 0.86f + (float)r.NextDouble() * 0.24f, warm = (float)r.NextDouble() * 0.08f - 0.03f;
        partTone = new Color(v * (1f + warm), v, v * (1f - warm));
    }
    private static readonly Color RockTone = new Color(0.62f, 0.66f, 0.74f);

    /// <summary>Makes and saves every mesh of the exterior. Called by QuestLevelBuilder.Castle after QuestLevelMaterials.CastleMaterials.</summary>
    public static void CastleMeshes()
    {
        ArenaEditorUtil.EnsureFolder(Folder);
        var stats = new System.Text.StringBuilder();
        CastleTriangles = 0;
        void Add(Mesh mesh)
        {
            int tris = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) tris += (int)(mesh.GetIndexCount(i) / 3);
            CastleTriangles += tris;
            stats.Append(stats.Length > 0 ? ", " : "").Append(mesh.name).Append(' ').Append(tris);
            Save(mesh);
        }
        Add(CastleCrag());
        Add(CastleWalls());
        Add(CastleRoofs());
        Add(CastleGlass());
        for (int i = 0; i < CastleWindowGroups; i++) Add(castleWindows[i]);
        Add(castleGoldWindows);
        Add(CastleBanners());
        Add(CastleCliff());
        Add(CastleMountain());
        Add(CastleRange());
        Add(CastleSky());
        CastleStats = stats.ToString();
        AssetDatabase.SaveAssets();
    }

    // ================================================================== a mesh with shared vertices (rock, ground)

    /// <summary>
    /// Grids of points with shared vertices, their own smooth normals (central differences, round a seam where the grid
    /// wraps) and a colour each: rock and ground. A grid's point [i, j]: the quad (i, j) - (i, j+1) - (i+1, j+1) - (i+1, j)
    /// faces along cross(p[i, j+1] - p[i, j], p[i+1, j] - p[i, j]).
    /// </summary>
    private class CastleGrid
    {
        private readonly List<Vector3> v = new List<Vector3>();
        private readonly List<Vector3> n = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<Color32> c = new List<Color32>();
        private readonly List<int>[] tris = { new List<int>(), new List<int>() };
        private List<int> t => tris[0];

        public int Count => v.Count;

        /// <summary>
        /// Adds a grid as flat facets: every triangle its own three vertices and normal, so rock breaks into crisp planes
        /// under the moon. colorOf(centre, normal, i, j) colours a facet; submeshOf(normal, centre) picks its material
        /// (0 rock, 1 snow on the faces that look up).
        /// </summary>
        public void AddFaceted(Vector3[,] p, Func<int, int, Vector2> uvOf, Func<Vector3, Vector3, int, int, Color> colorOf,
                               Func<Vector3, Vector3, int> submeshOf, Func<int, int, bool> keep = null)
        {
            int cols = p.GetLength(0), rows = p.GetLength(1);
            void Tri(int ia, int ja, int ib, int jb, int ic, int jc, int i, int j)
            {
                Vector3 a = p[ia, ja], b = p[ib, jb], cc = p[ic, jc];
                Vector3 normal = Vector3.Cross(b - a, cc - a);
                if (normal.sqrMagnitude < 1e-10f) return;
                normal.Normalize();
                Vector3 centre = (a + b + cc) / 3f;
                Color32 col = colorOf(centre, normal, i, j);
                int first = v.Count;
                v.Add(a); v.Add(b); v.Add(cc);
                n.Add(normal); n.Add(normal); n.Add(normal);
                uv.Add(uvOf(ia, ja)); uv.Add(uvOf(ib, jb)); uv.Add(uvOf(ic, jc));
                c.Add(col); c.Add(col); c.Add(col);
                tris[Mathf.Clamp(submeshOf(normal, centre), 0, tris.Length - 1)].AddRange(new[] { first, first + 1, first + 2 });
            }
            for (int i = 0; i + 1 < cols; i++)
                for (int j = 0; j + 1 < rows; j++)
                {
                    if (keep != null && !keep(i, j)) continue;
                    Vector3 face = Vector3.Cross(p[i, j + 1] - p[i, j], p[i + 1, j] - p[i, j]).normalized;
                    if (Vector3.Dot(p[i, j] + p[i + 1, j + 1] - p[i, j + 1] - p[i + 1, j], face) >= 0f)
                    { Tri(i, j, i, j + 1, i + 1, j + 1, i, j); Tri(i, j, i + 1, j + 1, i + 1, j, i, j); }
                    else
                    { Tri(i, j, i, j + 1, i + 1, j, i, j); Tri(i, j + 1, i + 1, j + 1, i + 1, j, i, j); }
                }
        }

        /// <summary>
        /// Adds a grid. wrap: column cols-1 is column 0 again (the same points, for the UVs' seam) and normals see round
        /// it. keep(i, j) = false leaves the quad (i, j) out; a point no kept quad uses is left out too.
        /// </summary>
        public void Add(Vector3[,] p, bool wrap, Func<int, int, Vector2> uvOf, Func<Vector3, Vector3, int, int, Color> colorOf,
                        Func<int, int, bool> keep = null)
        {
            int cols = p.GetLength(0), rows = p.GetLength(1);
            var index = new int[cols, rows];
            for (int i = 0; i < cols; i++) for (int j = 0; j < rows; j++) index[i, j] = -1;
            int Vertex(int i, int j)
            {
                if (index[i, j] >= 0) return index[i, j];
                int ia = i - 1, ib = i + 1;
                if (wrap) { if (ia < 0) ia = cols - 2; if (ib > cols - 1) ib = 1; }
                else { ia = Mathf.Max(ia, 0); ib = Mathf.Min(ib, cols - 1); }
                int ja = Mathf.Max(j - 1, 0), jb = Mathf.Min(j + 1, rows - 1);
                Vector3 du = p[ib, j] - p[ia, j], dv = p[i, jb] - p[i, ja];
                Vector3 normal = Vector3.Cross(dv, du);
                normal = normal.sqrMagnitude > 1e-12f ? normal.normalized : Vector3.up;
                index[i, j] = v.Count;
                v.Add(p[i, j]);
                n.Add(normal);
                uv.Add(uvOf(i, j));
                c.Add(colorOf(p[i, j], normal, i, j));
                return index[i, j];
            }
            for (int i = 0; i + 1 < cols; i++)
                for (int j = 0; j + 1 < rows; j++)
                {
                    if (keep != null && !keep(i, j)) continue;
                    int a = Vertex(i, j), b = Vertex(i, j + 1), cc = Vertex(i + 1, j + 1), d = Vertex(i + 1, j);
                    // The diagonal that keeps a crest (the higher middle along the normal) as an edge.
                    Vector3 face = Vector3.Cross(p[i, j + 1] - p[i, j], p[i + 1, j] - p[i, j]).normalized;
                    if (Vector3.Dot(p[i, j] + p[i + 1, j + 1] - p[i, j + 1] - p[i + 1, j], face) >= 0f) t.AddRange(new[] { a, b, cc, a, cc, d });
                    else t.AddRange(new[] { a, b, d, b, cc, d });
                }
        }

        /// <summary>A flat fan (a cap): the centre and a ring of points, facing 'facing'.</summary>
        public void Fan(Vector3 centre, IList<Vector3> ring, Vector3 facing, Func<Vector3, Vector2> uvOf, Func<Vector3, Color> colorOf, int submesh = 0)
        {
            int ic = v.Count;
            v.Add(centre); n.Add(facing); uv.Add(uvOf(centre)); c.Add(colorOf(centre));
            int first = v.Count;
            foreach (Vector3 p in ring) { v.Add(p); n.Add(facing); uv.Add(uvOf(p)); c.Add(colorOf(p)); }
            for (int k = 0; k < ring.Count; k++)
            {
                int a = first + k, b = first + (k + 1) % ring.Count;
                if (Vector3.Dot(Vector3.Cross(v[a] - v[ic], v[b] - v[ic]), facing) >= 0f) tris[submesh].AddRange(new[] { ic, a, b });
                else tris[submesh].AddRange(new[] { ic, b, a });
            }
        }

        /// <summary>The mesh; submeshes = 2 for rock with its snow (0 rock, 1 snow), else 1.</summary>
        public Mesh ToMesh(string name, int submeshes = 1)
        {
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            var colors = new Color32[c.Count];
            for (int i = 0; i < colors.Length; i++) colors[i] = c[i];
            mesh.colors32 = colors;
            int used = Mathf.Clamp(submeshes, 1, tris.Length);
            mesh.subMeshCount = used;
            for (int i = 0; i < used; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    private static Color32 C32(Color c, float a = 1f)
    {
        return new Color32((byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                           (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255));
    }

    // ================================================================== the crag

    /// <summary>
    /// One pillar of the crag: a noisy superellipse in plan (half axes rx, rz round 'at', 'square' = its exponent) from its
    /// top down to the clouds' depths, flaring by 'flare' (its radius grows by that share every 30 m down), leaning by
    /// 'lean' (metres sideways per metre down). peak > 0: a spire, pointed over its top 'peak' metres.
    /// </summary>
    private struct CragPillar
    {
        public Vector2 at, lean;
        public float rx, rz, top, square, flare, peak;
        public int seed;
        public bool open;           // its top is bare rock (rounded over), not under one of the castle's grounds

        public CragPillar(float x, float z, float rx, float rz, float top, float square, float flare, int seed, float peak = 0f, float leanX = 0f, float leanZ = 0f,
                          bool open = true)
        {
            this.open = open || peak > 0f;
            at = new Vector2(x, z);
            this.rx = rx;
            this.rz = rz;
            this.top = top;
            this.square = square;
            this.flare = flare;
            this.seed = seed;
            this.peak = peak;
            lean = new Vector2(leanX, leanZ);
        }
    }

    // Under the upper ward, the keep, the yard and the terrace (their tops just under the grounds: the walls' feet reach
    // into them), and the buttresses and spires that break the outline, some standing out of the clouds alone.
    private static readonly CragPillar[] CragPillarList =
    {
        new CragPillar(0f, 25.5f, 21.5f, 32.5f, L.UpperWard - 0.35f, 2.6f, 0.22f, 1401, 0f, 0f, 0f, false),
        new CragPillar(0f, 66f, 13.4f, 12.6f, L.UpperWard - 1.2f, 3.2f, 0.25f, 1403, 0f, 0f, 0f, false),
        new CragPillar(1.2f, 93f, 21.6f, 19.2f, L.YardFloor - 0.4f, 3.4f, 0.24f, 1405, 0f, 0f, 0f, false),
        new CragPillar(0f, -13.5f, 9.4f, 7.6f, L.TerraceY - 0.12f, 2.4f, 0.32f, 1407, 0f, 0f, 0f, false),
        new CragPillar(-21.5f, 63f, 9f, 9.5f, 7f, 2f, 0.35f, 1413, 0f, -0.06f, 0f),
        new CragPillar(23f, 88f, 8f, 14f, 2.5f, 2f, 0.3f, 1415, 0f, 0.07f, 0f),
        new CragPillar(11f, -16f, 6f, 5f, -4f, 2f, 0.4f, 1419),
        new CragPillar(-12.5f, -15f, 5.4f, 5f, -2.5f, 2f, 0.4f, 1421),
        new CragPillar(-34f, 22f, 4.6f, 5f, -4f, 2f, 0.45f, 1423, 11f, -0.08f, 0f),
        new CragPillar(32f, 66f, 4f, 4.4f, -7f, 2f, 0.5f, 1425, 9f, 0.08f, 0f),
        new CragPillar(-29f, -17f, 3.4f, 3.8f, -10f, 2f, 0.5f, 1427, 8f),
    };

    /// <summary>The crag: every pillar's flanks and its cap. M_QCastleRock.</summary>
    private static Mesh CastleCrag()
    {
        var g = new CastleGrid();
        foreach (CragPillar k in CragPillarList) AddPillar(g, k, CragCarve, (pos, nrm, dent) => RockColour(pos, nrm, dent, k.seed));
        // Every tower of the upper ward stands on its own outcrop of rock, so its foot is never seen in the air.
        for (int i = 0; i < L.UpperTowers.Length; i++)
        {
            L.CastleTower t = L.UpperTowers[i];
            var plinth = new CragPillar(t.at.x, t.at.y, t.radius + 2f, t.radius + 2f, L.UpperWard - 0.8f, 2f, 0.3f, 1461 + i * 7, 0f, 0f, 0f, false);
            AddPillar(g, plinth, CragCarve, (pos, nrm, dent) => RockColour(pos, nrm, dent, plinth.seed));
        }
        return g.ToMesh("QCastleCrag", 2);
    }

    private static float SuperRadius(float a, float rx, float rz, float p)
    {
        float s = Mathf.Abs(Mathf.Sin(a)) / rx, c = Mathf.Abs(Mathf.Cos(a)) / rz;
        return Mathf.Pow(Mathf.Pow(s, p) + Mathf.Pow(c, p), -1f / p);
    }

    /// <summary>A face is snow when it looks up enough (ledges, tops), above the clouds.</summary>
    private static int SnowOrRock(Vector3 normal, Vector3 centre)
    {
        float lim = 0.74f - 0.1f * QuestSurface.Noise(centre * 0.21f, 1451);
        return normal.y > lim && centre.y > L.CloudDeck + 2f ? 1 : 0;
    }

    /// <summary>
    /// One pillar's flanks and cap into g, as flat facets: beds of rock with an overhanging lip at the top of each (its top
    /// a ledge that holds snow, its underside dark), deep vertical crevices, ribs, bulges and jittered facets. carve moves
    /// each point (a niche, a face kept clear); colour(point, normal, dent) colours a facet (dent < 0: in a crack).
    /// </summary>
    private static void AddPillar(CastleGrid g, CragPillar k, Func<Vector3, Vector3> carve, Func<Vector3, Vector3, float, Color> colour)
    {
        float size = Mathf.Max(k.rx, k.rz);
        int around = size > 15f ? 50 : size > 8f ? 38 : 22;
        // Levels about 1.7 m apart down to the clouds' top, then wider down to where nothing is seen.
        var ys = new List<float>();
        float near = Mathf.Min(L.CloudDeck - 4f, k.top - 6f), step = size > 8f ? 2.1f : 2.4f;
        for (float y = k.top; y > near; y -= step) ys.Add(y);
        for (float y = near; y > L.CloudDeck - 38f; y -= 5f) ys.Add(y);
        ys.Add(L.CloudDeck - 40f);
        int levels = ys.Count - 1;
        var random = new System.Random(k.seed);
        int crevices = 3 + Mathf.RoundToInt(size / 3.5f);
        var cAngle = new float[crevices];
        var cWidth = new float[crevices];
        var cDepth = new float[crevices];
        for (int c = 0; c < crevices; c++)
        {
            cAngle[c] = (float)random.NextDouble() * Mathf.PI * 2f;
            cWidth[c] = (0.35f + (float)random.NextDouble() * 0.6f) / Mathf.Max(4f, size);
            cDepth[c] = 0.6f + (float)random.NextDouble() * (0.6f + size * 0.07f);
        }
        float bedHeight = 6.5f + (k.seed % 3) * 1.1f;
        var p = new Vector3[around + 1, levels + 1];
        var dent = new float[around + 1, levels + 1];
        for (int j = 0; j <= levels; j++)
        {
            float y = ys[j];
            float d = k.top - y;
            for (int i = 0; i <= around; i++)
            {
                int ii = i % around;
                float a = ii * Mathf.PI * 2f / around;
                float r0 = SuperRadius(a, k.rx, k.rz, k.square);
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                var probe = new Vector3(Mathf.Sin(a) * size * 0.16f, y * 0.022f, Mathf.Cos(a) * size * 0.16f);
                float flute = QuestSurface.Fbm(probe + new Vector3(k.seed * 0.37f, 0f, 0f), 3, k.seed) - 0.5f;
                float bulge = QuestSurface.Fbm(new Vector3(Mathf.Sin(a) * 1.6f + k.seed * 0.13f, y * 0.045f, Mathf.Cos(a) * 1.6f), 3, k.seed + 1) - 0.5f;
                float grow = 1f + k.flare * d / 30f;
                float lobes = 5f + (k.seed % 4);
                float rib = Mathf.Max(0f, Mathf.Sin(a * lobes + k.seed * 0.7f + y * 0.012f) + 0.45f * Mathf.Sin(a * lobes * 2.3f + k.seed) - 0.15f);
                // Beds: an overhanging lip near the top of each, receding over it (a ledge) and under it (an overhang).
                float bed = y / bedHeight + QuestSurface.Noise(new Vector3(Mathf.Sin(a) * 1.8f, Mathf.Cos(a) * 1.8f, k.seed * 0.3f), k.seed + 2) * 1.3f;
                float fr = bed - Mathf.Floor(bed);
                // Not every bed stands out, and a bed's lip comes and goes round the rock.
                float strength = QuestSurface.Noise(new Vector3(Mathf.Floor(bed) * 1.7f, Mathf.Sin(a) * 1.3f, Mathf.Cos(a) * 1.3f + k.seed), k.seed + 9);
                strength = Smooth(0.35f, 0.85f, strength);
                float lip = Smooth(0.55f, 0.78f, fr) * (1f - Smooth(0.86f, 0.99f, fr)) * strength;
                // Vertical crevices, deeper now and then down their length.
                float crack = 0f;
                for (int c = 0; c < crevices; c++)
                {
                    float da = Mathf.DeltaAngle(a * Mathf.Rad2Deg, cAngle[c] * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                    crack += cDepth[c] * Mathf.Exp(-(da * da) / (cWidth[c] * cWidth[c])) * (0.55f + 0.45f * QuestSurface.Noise(new Vector3(y * 0.07f, c * 3.1f, k.seed), k.seed + 5));
                }
                float jitter = (QuestSurface.Noise(new Vector3(i * 0.93f, j * 1.37f, k.seed * 0.17f), k.seed + 7) - 0.5f) * (0.5f + size * 0.025f);
                float r = r0 * grow * (1f + rib * 0.1f * Smooth(0f, 8f, d)) + flute * (2.2f + size * 0.08f) + bulge * size * 0.3f
                          + lip * (0.9f + size * 0.035f) - crack + jitter;
                if (k.peak > 0f) r *= Mathf.Sqrt(Mathf.Clamp01((d + 0.15f) / k.peak));
                else if (k.open) r *= Mathf.Lerp(0.45f, 1f, Mathf.Sqrt(Smooth(0f, 6.5f, d)));
                else r -= 0.7f * (1f - Smooth(0f, 1.6f, d));
                r = Mathf.Max(r, 0.05f);
                var centre = new Vector3(k.at.x + k.lean.x * d, y, k.at.y + k.lean.y * d);
                p[i, j] = carve(centre + dir * r);
                dent[i, j] = flute * 1.2f + lip * 0.5f - crack * 0.45f;
            }
        }
        float circumference = Mathf.PI * (k.rx + k.rz);
        g.AddFaceted(p, (i, j) => new Vector2(i / (float)around * circumference / 9f, p[i, j].y / 9f),
                     (pos, nrm, i, j) => colour(pos, nrm, (dent[i, j] + dent[i + 1, j] + dent[i, j + 1] + dent[i + 1, j + 1]) * 0.25f),
                     SnowOrRock, (i, j) => p[i, j].y > L.CloudDeck - 36f);
        if (k.peak > 0f) return;
        // The cap: flat under a ground (just under it), domed where the rock is bare; snow on it where it shows.
        var ring = new List<Vector3>();
        for (int i = 0; i < around; i++) ring.Add(p[i, 0]);
        Vector3 cap = new Vector3(k.at.x, k.top + (k.open ? Mathf.Min(k.rx, k.rz) * 0.18f : -0.05f), k.at.y);
        g.Fan(cap, ring, Vector3.up, q => new Vector2(q.x, q.z) / 9f, q => SnowColour(q), 1);
    }

    /// <summary>Snow and frost on the rock's ledges and tops (M_QVistaRock: the vertex colour is the colour).</summary>
    private static Color SnowColour(Vector3 q)
    {
        float n = QuestSurface.Fbm(q * 0.3f, 2, 1453);
        return new Color(0.5f, 0.55f, 0.65f) * (0.72f + 0.34f * n);
    }

    /// <summary>
    /// The temple's gate stands in a niche of the crag's south face: no rock in front of the face round it (from the
    /// terrace up to a little over the gate's battlements), the rock coming back beside and above it.
    /// </summary>
    private static Vector3 CragCarve(Vector3 p)
    {
        if (p.y <= L.TerraceY + 0.05f || p.y > L.TempleGateTop + 3f) return p;
        // The rock may stand round the gate building's sides, never in front of its face.
        float hw = L.TempleGateHalfWidth + 1.4f;
        float k = Smooth(hw + 2.5f, hw, Mathf.Abs(p.x)) * Smooth(L.TempleGateTop + 3f, L.TempleGateTop + 0.8f, p.y);
        float back = L.TempleGateFrontZ + 1.2f;
        if (p.z < back) p.z = Mathf.Lerp(p.z, back, k);
        return p;
    }

    /// <summary>The crag's colour: cold grey rock, darker in its clefts and toward the clouds, paler on its ledges, streaked.</summary>
    private static Color RockColour(Vector3 p, Vector3 normal, float dent, int seed)
    {
        if (SnowOrRock(normal, p) == 1) return SnowColour(p);
        float streak = QuestSurface.Fbm(new Vector3(p.x * 0.35f, p.y * 0.04f, p.z * 0.35f), 3, seed + 7);
        float shade = 0.86f + 0.5f * Mathf.Clamp(dent, -0.9f, 0.6f) + (streak - 0.5f) * 0.5f;
        shade *= Mathf.Lerp(0.7f, 1f, Smooth(L.CloudDeck - 20f, L.CloudDeck + 14f, p.y));
        // Undersides of the lips and overhangs: in their own shadow. Faces that half look up: a dusting of frost.
        if (normal.y < -0.15f) shade *= 0.55f;
        float frost = Smooth(0.35f, 0.72f, normal.y) * 0.3f;
        float occlusion = Mathf.Clamp01(0.6f + dent * 0.9f - (normal.y < -0.15f ? 0.25f : 0f));
        Color c = Color.Lerp(RockTone * Mathf.Max(0.18f, shade), new Color(0.55f, 0.6f, 0.7f), frost);
        c.a = occlusion;
        return c;
    }

    // ================================================================== the castle's stone

    // Builders shared by the parts of the walls mesh while it is made.
    private static QuestPaintBuilder walls, roofs, glass, banners;

    private static Color32 StoneTint(float shade = 1f, float occlusion = 1f) =>
        QuestMeshKit.Tone(new Color(CastleGrey.r * partTone.r, CastleGrey.g * partTone.g, CastleGrey.b * partTone.b), shade, occlusion);

    /// <summary>Where the ground is under a point of the castle (for the grime at the walls' feet).</summary>
    private static float GroundUnder(Vector3 p)
    {
        if (p.z < L.TempleGateBackZ + 0.2f && p.y < 11f) return L.TerraceY;
        return p.z < L.KeepZ1 - 0.5f ? L.UpperWard : L.YardFloor;
    }

    /// <summary>
    /// A wall's slab with its long faces cut into bands up its height, coloured by height: grime and damp at the foot,
    /// clean higher up, streaks under the parapet. Same box as Slab (no bottom).
    /// </summary>
    private static void BandedSlab(QuestPaintBuilder b, Vector2 a, Vector2 c, float thick, float y0, float y1)
    {
        Vector2 d = c - a;
        if (d.magnitude < 0.01f) return;
        Vector2 along = d.normalized, side = new Vector2(along.y, -along.x) * (thick * 0.5f);
        float ground = GroundUnder(new Vector3((a.x + c.x) * 0.5f, y0 + 1f, (a.y + c.y) * 0.5f));
        var cuts = new List<float> { y0 };
        foreach (float h in new[] { ground - 1.5f, ground + 0.4f, ground + 2.2f, ground + 5f, ground + 9f, y1 - 2.5f, y1 - 0.6f })
            if (h > cuts[cuts.Count - 1] + 0.3f && h < y1 - 0.3f) cuts.Add(h);
        cuts.Add(y1);
        Color32 Shade(Vector3 p)
        {
            float above = p.y - ground;
            float grime = Mathf.Lerp(0.42f, 1f, Smooth(-0.5f, 7.5f, above));
            float streak = 1f - 0.18f * Smooth(y1 - 3.5f, y1 - 0.4f, p.y) * QuestSurface.Noise(new Vector3(p.x * 0.6f, 0f, p.z * 0.6f), 1471);
            Color32 t = b.Tint;
            float g = grime * streak;
            // Damp stone is a little greener and browner as well as darker.
            return new Color32((byte)(t.r * g * (above < 3f ? 0.97f : 1f)), (byte)(t.g * g), (byte)(t.b * g * (above < 3f ? 0.9f : 1f)), t.a);
        }
        // Four sides: two long faces (banded), two ends (banded too), and the top.
        Vector2[] corners = { a - side, c - side, c + side, a + side };
        for (int f = 0; f < 4; f++)
        {
            Vector2 p0 = corners[f], p1 = corners[(f + 1) % 4];
            Vector2 mid = (p0 + p1) * 0.5f - (a + c) * 0.5f;
            var facing = new Vector3(mid.x, 0f, mid.y);
            for (int k = 0; k + 1 < cuts.Count; k++)
            {
                Vector3 q0 = new Vector3(p0.x, cuts[k], p0.y), q1 = new Vector3(p0.x, cuts[k + 1], p0.y);
                Vector3 q2 = new Vector3(p1.x, cuts[k + 1], p1.y), q3 = new Vector3(p1.x, cuts[k], p1.y);
                Vector2 Uv(Vector3 q) => new Vector2((Mathf.Abs(facing.x) > Mathf.Abs(facing.z) ? q.z : q.x) / b.UvScale, q.y / b.UvScale);
                b.QuadFacing(q0, q1, q2, q3, facing, Uv(q0), Uv(q1), Uv(q2), Uv(q3), Shade(q0), Shade(q1), Shade(q2), Shade(q3));
            }
        }
        Vector3 t0 = new Vector3(corners[0].x, y1, corners[0].y), t1 = new Vector3(corners[1].x, y1, corners[1].y);
        Vector3 t2 = new Vector3(corners[2].x, y1, corners[2].y), t3 = new Vector3(corners[3].x, y1, corners[3].y);
        Color32 top = b.Tint;
        b.QuadFacing(t0, t1, t2, t3, Vector3.up, new Vector2(t0.x, t0.z) / b.UvScale, new Vector2(t1.x, t1.z) / b.UvScale,
                     new Vector2(t2.x, t2.z) / b.UvScale, new Vector2(t3.x, t3.z) / b.UvScale, top, top, top, top);
    }
    private static readonly Color32 DarkOpening = new Color32(8, 9, 12, 90);

    /// <summary>A box between two plan points (a wall's middle line), 'thick' across, from y0 to y1; no bottom.</summary>
    private static void Slab(QuestPaintBuilder b, Vector2 a, Vector2 c, float thick, float y0, float y1, float alongExtra = 0f)
    {
        Vector2 d = c - a;
        float length = d.magnitude + alongExtra * 2f;
        if (length < 0.01f) return;
        Vector2 m = (a + c) * 0.5f;
        b.Place(new Vector3(m.x, 0f, m.y), Quaternion.LookRotation(new Vector3(d.x, 0f, d.y)), Vector3.one);
        b.Box(new Vector3(0f, (y0 + y1) * 0.5f, 0f), new Vector3(thick, y1 - y0, length));
        b.ResetPlace();
    }

    /// <summary>
    /// A curtain wall from a to c (its middle line), 'thick' across, from its foot up to the wall-walk 'walk', with a
    /// corbelled parapet on its outer side ('outward' = which side, +1 = to the right of a->c seen from above) and merlons
    /// on it, and arrow slits down its outer face.
    /// </summary>
    private static bool machicolated = true;

    private static void CurtainWall(Vector2 a, Vector2 c, float thick, float foot, float walk, int outward, bool slits = true, float trimEnds = 0f)
    {
        Vector2 along = (c - a).normalized;
        a += along * trimEnds;
        c -= along * trimEnds;
        Vector2 side = new Vector2(along.y, -along.x) * outward;     // to the right of a->c when outward = +1 (seen from above: x right, z up)
        float len = (c - a).magnitude;
        walls.Submesh = 0;
        walls.Tint = StoneTint();
        BandedSlab(walls, a, c, thick, foot, walk);
        // The parapet: a breast-high wall (1 m) with merlons over it (1.2 m more), on the outer side; on some walls it stands out
        // over the face on corbels (machicolations), on others it rises flush from the face.
        bool corbelled = machicolated;
        float over = corbelled ? 0.42f : 0f, pt = 0.6f;
        Vector2 po = side * (thick * 0.5f + over - pt * 0.5f);
        walls.Tint = StoneTint(0.94f);
        Slab(walls, a + po, c + po, pt, walk - (corbelled ? 0.6f : 0.3f), walk + 1.0f);
        if (corbelled)
        {
            // The parapet's underside, in the corbels' shadow; the corbels.
            walls.Tint = StoneTint(0.42f, 0.5f);
            Vector3 u0 = new Vector3(a.x + side.x * thick * 0.5f, walk - 0.6f, a.y + side.y * thick * 0.5f);
            Vector3 u1 = new Vector3(c.x + side.x * thick * 0.5f, walk - 0.6f, c.y + side.y * thick * 0.5f);
            Vector3 off = new Vector3(side.x, 0f, side.y) * over;
            QuadDown(walls, u0, u1, u1 + off, u0 + off);
            walls.Tint = StoneTint(0.8f, 0.75f);
            int corbels = Mathf.Max(1, Mathf.FloorToInt(len / 2.0f));
            for (int k = 0; k <= corbels; k++)
            {
                Vector2 at = a + along * (len * k / corbels) + side * (thick * 0.5f + over * 0.5f);
                Slab(walls, at - along * 0.18f, at + along * 0.18f, over, walk - 1.4f, walk - 0.6f);
            }
        }
        // Merlons: 1.5 wide, 0.75 between (a man's shoulders through a crenel), not all quite the same.
        const float merlon = 1.5f, crenel = 0.75f;
        int count = Mathf.Max(1, Mathf.FloorToInt((len + crenel) / (merlon + crenel)));
        float start = (len - (count * merlon + (count - 1) * crenel)) * 0.5f;
        for (int k = 0; k < count; k++)
        {
            float s0 = start + k * (merlon + crenel);
            float worn = QuestSurface.Noise(new Vector3(a.x + s0, walk, a.y), 1491);
            Vector2 m0 = a + along * s0 + po, m1 = a + along * (s0 + merlon) + po;
            walls.Tint = StoneTint(0.88f + 0.16f * worn);
            float mt = walk + 2.2f - (worn > 0.82f ? 0.35f : 0f);
            Slab(walls, m0, m1, pt, walk + 1.0f, mt);
            SnowTop(m0, m1, pt, mt);
        }
        // Snow along the walk (its outer half, in the parapet's lee) and on the parapet between the merlons.
        SnowTop(a + side * (thick * 0.18f), c + side * (thick * 0.18f), thick * 0.55f, walk);
        SnowTop(a + po, c + po, pt * 0.98f, walk + 1.0f);
        walls.Tint = StoneTint();
        if (!slits) return;
        // Arrow slits down the outer face.
        walls.Tint = DarkOpening;
        int n = Mathf.FloorToInt(len / 5.5f);
        for (int k = 1; k < n; k++)
        {
            Vector2 at = a + along * (len * k / n) + side * (thick * 0.5f + 0.02f);
            float y = walk - 4.2f;
            Vector3 p0 = new Vector3(at.x, y, at.y), w = new Vector3(along.x, 0f, along.y) * 0.09f;
            QuestMeshKit.Quad(walls, p0 - w, p0 - w + Vector3.up * 1.3f, p0 + w + Vector3.up * 1.3f, p0 + w, new Vector3(side.x, 0f, side.y));
        }
        walls.Tint = StoneTint();
    }

    /// <summary>A thin layer of snow on a top (walls submesh 4: M_QVistaRock, white): along a->c, 'width' across, at height y.</summary>
    private static void SnowTop(Vector2 a, Vector2 c, float width, float y)
    {
        Vector2 d = c - a;
        if (d.magnitude < 0.05f) return;
        Vector2 side = new Vector2(d.y, -d.x).normalized * (width * 0.5f);
        float n = QuestSurface.Noise(new Vector3(a.x * 0.7f, y, a.y * 0.7f), 1493);
        Color32 snow = C32(new Color(0.52f, 0.56f, 0.66f) * (0.85f + 0.25f * n), 1f);
        Vector3 p0 = new Vector3(a.x - side.x, y + 0.04f, a.y - side.y), p1 = new Vector3(c.x - side.x, y + 0.04f, c.y - side.y);
        Vector3 p2 = new Vector3(c.x + side.x, y + 0.04f, c.y + side.y), p3 = new Vector3(a.x + side.x, y + 0.04f, a.y + side.y);
        int keep = walls.Submesh;
        walls.Submesh = 4;
        walls.QuadFacing(p0, p1, p2, p3, Vector3.up, new Vector2(p0.x, p0.z) * 0.1f, new Vector2(p1.x, p1.z) * 0.1f,
                         new Vector2(p2.x, p2.z) * 0.1f, new Vector2(p3.x, p3.z) * 0.1f, snow, snow, snow, snow);
        walls.Submesh = keep;
    }

    /// <summary>A quad facing down through four corners (any order around).</summary>
    private static void QuadDown(ArenaMeshBuilder b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
    {
        QuestMeshKit.Quad(b, p0, p1, p2, p3, Vector3.down);
    }

    /// <summary>
    /// A tower (QuestLevelLayout.TowerKind): round or square, a battered foot, its body up to t.top; then a slate cone or
    /// pyramid with short eaves, or a battlemented top (a corbelled parapet, merlons, snow). Arrow slits up it, a lit window
    /// high up if 'lit'.
    /// </summary>
    private static void Tower(L.CastleTower t, bool lit, float litAzimuth = 225f)
    {
        bool round = t.kind == L.TowerKind.RoundCone || t.kind == L.TowerKind.RoundBattlement;
        bool battled = t.kind == L.TowerKind.RoundBattlement || t.kind == L.TowerKind.SquareBattlement;
        float r = t.radius, top = t.top;
        walls.Submesh = 0;
        walls.Tint = StoneTint();
        walls.UvScale = 2.8f;
        float g0 = GroundUnder(new Vector3(t.at.x, top - 4f, t.at.y));
        if (round)
        {
            int seg = r > 3f ? 28 : 22;
            walls.Place(new Vector3(t.at.x, 0f, t.at.y));
            var body = new List<Vector2>
            {
                new Vector2(r + 0.6f, t.foot), new Vector2(r + 0.3f, t.foot + Mathf.Min(6f, (top - t.foot) * 0.25f)), new Vector2(r, t.foot + Mathf.Min(8f, (top - t.foot) * 0.32f)),
            };
            foreach (float h in new[] { g0 + 0.5f, g0 + 2.5f, g0 + 5.5f, g0 + 10f, top - 6f })
                if (h > body[body.Count - 1].y + 0.4f && h < top - 2.6f) body.Add(new Vector2(r, h));
            body.Add(new Vector2(r, top - (battled ? 1.2f : 0.6f)));
            walls.Lathe(body.ToArray(), seg, true);
            if (battled)
            {
                // The corbelled parapet ring and its merlons.
                walls.Tint = StoneTint(0.45f, 0.5f);
                walls.Lathe(new[] { new Vector2(r, top - 1.2f), new Vector2(r + 0.45f, top - 0.8f) }, seg, false);
                walls.Tint = StoneTint(0.95f);
                walls.Lathe(new[] { new Vector2(r + 0.45f, top - 0.8f), new Vector2(r + 0.45f, top + 1.0f) }, seg, true);
                walls.Disc(top + 1.0f, r + 0.45f, seg, r - 0.15f);
                walls.Disc(top, r - 0.15f, seg);
                walls.ResetPlace();
                int count = Mathf.Max(6, Mathf.RoundToInt(2f * Mathf.PI * (r + 0.2f) / 2.25f));
                for (int k = 0; k < count; k++)
                {
                    float a = (k + 0.5f) * Mathf.PI * 2f / count;
                    Vector2 c = t.at + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (r + 0.15f);
                    Vector2 tan = new Vector2(Mathf.Cos(a), -Mathf.Sin(a)) * 0.72f;
                    walls.Tint = StoneTint(0.9f + 0.12f * QuestSurface.Noise(new Vector3(c.x, top, c.y), 1495));
                    Slab(walls, c - tan, c + tan, 0.6f, top + 1.0f, top + 2.2f);
                    SnowTop(c - tan, c + tan, 0.6f, top + 2.2f);
                }
            }
            else walls.ResetPlace();
        }
        else
        {
            // A square tower: battered plinth, banded body.
            walls.Tint = StoneTint(0.92f);
            walls.Box(new Vector3(t.at.x, (t.foot + g0 + 1.5f) * 0.5f, t.at.y), new Vector3(2f * r + 1.6f, g0 + 1.5f - t.foot, 2f * r + 1.6f));
            walls.Tint = StoneTint();
            BandedSlab(walls, t.at + new Vector2(0f, -r), t.at + new Vector2(0f, r), 2f * r, t.foot, top);
            if (battled)
            {
                Vector2 c00 = t.at + new Vector2(-r + 0.35f, -r + 0.35f), c10 = t.at + new Vector2(r - 0.35f, -r + 0.35f);
                Vector2 c11 = t.at + new Vector2(r - 0.35f, r - 0.35f), c01 = t.at + new Vector2(-r + 0.35f, r - 0.35f);
                bool keepMach = machicolated;
                machicolated = true;
                CurtainWall(c00, c10, 0.7f, top - 0.6f, top, 1, false); CurtainWall(c10, c11, 0.7f, top - 0.6f, top, 1, false);
                CurtainWall(c11, c01, 0.7f, top - 0.6f, top, 1, false); CurtainWall(c01, c00, 0.7f, top - 0.6f, top, 1, false);
                machicolated = keepMach;
            }
        }
        // Arrow slits: three or four up the tower, staggered round it.
        walls.Tint = DarkOpening;
        for (int ring = 0; ring < 3; ring++)
        {
            float y = Mathf.Lerp(g0 + 3.5f, top - 4.5f, ring / 2f);
            for (int k = 0; k < (round ? 3 : 2); k++)
            {
                float a = ((round ? k * 120f : k * 90f) + ring * 47f + 200f) * Mathf.Deg2Rad;
                Vector3 n = round ? new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) : (k == 0 ? Vector3.left : Vector3.back);
                float reach = round ? r + 0.02f : r + 0.03f;
                Vector3 at = new Vector3(t.at.x, y, t.at.y) + n * reach + (round ? Vector3.zero : Vector3.Cross(Vector3.up, n) * ((ring - 1) * 0.9f));
                Vector3 w = Vector3.Cross(Vector3.up, n) * 0.1f;
                QuestMeshKit.Quad(walls, at - w, at - w + Vector3.up * 1.25f, at + w + Vector3.up * 1.25f, at + w, n);
            }
        }
        walls.Tint = StoneTint();
        if (lit)
        {
            float a = litAzimuth * Mathf.Deg2Rad;
            Vector3 n = round ? new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) : Vector3.left;
            Window(new Vector3(t.at.x, top - 5.4f, t.at.y) + n * (r + 0.03f), n, 0.55f, 1.15f, true);
        }
        if (t.roof > 0f)
        {
            if (round) Cone(new Vector3(t.at.x, top, t.at.y), r + 0.5f, t.roof, r > 3f ? 28 : 22);
            else Pyramid(new Vector3(t.at.x, top, t.at.y), r + 0.45f, t.roof);
        }
    }

    /// <summary>A four-sided slate roof over a square tower, its eaves a little out, and a finial.</summary>
    private static void Pyramid(Vector3 foot, float half, float height)
    {
        roofs.Submesh = 0;
        roofs.Tint = SlateTone(foot);
        var s0 = foot + new Vector3(-half, -0.1f, -half); var s1 = foot + new Vector3(half, -0.1f, -half);
        var s2 = foot + new Vector3(half, -0.1f, half); var s3 = foot + new Vector3(-half, -0.1f, half);
        var apex = foot + Vector3.up * height;
        RoofFace(s0, s1, apex, apex); RoofFace(s1, s2, apex, apex); RoofFace(s2, s3, apex, apex); RoofFace(s3, s0, apex, apex);
        walls.Submesh = 3;
        walls.Rod(apex, apex + Vector3.up * 1.2f, 0.05f, 5);
        walls.Submesh = 0;
    }

    private static float xSlate;

    /// <summary>A roof's own slate: blue-grey, grey or a darker weathered tone (by where it is), so no two roofs match.</summary>
    private static Color32 SlateTone(Vector3 at)
    {
        float n = QuestSurface.Noise(new Vector3(at.x * 0.37f + 3.1f, at.z * 0.29f, at.y * 0.11f), 1481);
        Color c = Color.Lerp(new Color(0.62f, 0.68f, 0.84f), new Color(0.56f, 0.56f, 0.6f), n);
        c *= 0.85f + 0.3f * QuestSurface.Noise(new Vector3(at.z * 0.41f, at.x * 0.23f, 7.7f), 1483);
        return QuestMeshKit.Tone(c, 1f);
    }

    /// <summary>A slate cone with a little bell-shaped flare at its eaves, its soffit and a finial (an iron rod).</summary>
    private static void Cone(Vector3 foot, float radius, float height, int seg)
    {
        roofs.Submesh = 0;
        roofs.UvScale = 1.6f;
        roofs.Tint = SlateTone(foot);
        roofs.Place(foot);
        roofs.Lathe(new[]
        {
            new Vector2(radius, -0.15f), new Vector2(radius * 0.9f, height * 0.08f), new Vector2(radius * 0.7f, height * 0.3f),
            new Vector2(radius * 0.42f, height * 0.6f), new Vector2(radius * 0.16f, height * 0.88f), new Vector2(0.02f, height),
        }, seg, true);
        roofs.ResetPlace();
        // The soffit under the eaves: dark.
        walls.Submesh = 0;
        walls.Tint = StoneTint(0.3f, 0.4f);
        walls.Place(foot + Vector3.down * 0.15f, Quaternion.Euler(180f, 0f, 0f), Vector3.one);
        walls.Disc(0f, radius, seg);
        walls.ResetPlace();
        walls.Submesh = 3;
        walls.Rod(foot + Vector3.up * (height - 0.2f), foot + Vector3.up * (height + 1.6f), 0.06f, 5);
        walls.Submesh = 0;
        walls.Tint = StoneTint();
    }

    /// <summary>
    /// A window on a face (its foot's middle at 'at', facing 'n'): lit (warm glass, M_QCastleWindow) or dark (an opening in
    /// the stone); arched: a pointed head over its rectangle.
    /// </summary>
    private static void Window(Vector3 at, Vector3 n, float width, float height, bool lit, bool arched = true)
    {
        n = new Vector3(n.x, 0f, n.z).normalized;
        Vector3 w = Vector3.Cross(Vector3.up, n).normalized * (width * 0.5f);
        float body = arched ? height - width * 0.6f : height;
        // A lit window goes into one of the window groups (the prologue puts them out group by group).
        QuestPaintBuilder lights = glass;
        if (lit) glass = windowGlass[(windowCount++ * 5 + 2) % CastleWindowGroups];
        ArenaMeshBuilder b = lit ? (ArenaMeshBuilder)glass : walls;
        if (!lit) { walls.Submesh = 0; walls.Tint = DarkOpening; }
        else glass.Submesh = 0;
        Vector3 up = Vector3.up * body;
        QuestMeshKit.Quad(b, at - w, at - w + up, at + w + up, at + w, n);
        if (lit) Spill(at + Vector3.up * (height * 0.5f) + n * 0.05f, n, width * 3.4f, height * 2.4f);
        if (arched)
        {
            Vector3 apex = at + Vector3.up * height;
            QuestMeshKit.Quad(b, at - w + up, apex, apex, at + w + up, n);
        }
        glass = lights;
        // A dark window is lit too in the prologue's golden light (QCastleWindowsGold, off outside it).
        if (!lit && goldGlass != null)
        {
            goldGlass.Submesh = 0;
            Vector3 front = n * 0.02f;
            QuestMeshKit.Quad(goldGlass, at - w + front, at - w + up + front, at + w + up + front, at + w + front, n);
            if (arched) QuestMeshKit.Quad(goldGlass, at - w + up + front, at + Vector3.up * height + front, at + Vector3.up * height + front, at + w + up + front, n);
            QuestPaintBuilder keep = glass;
            glass = goldGlass;
            Spill(at + Vector3.up * (height * 0.5f) + n * 0.05f, n, width * 3.4f, height * 2.4f);
            glass = keep;
        }
        // A pale stone frame round it (a sill and a hood).
        walls.Submesh = 0;
        walls.Tint = StoneTint(1.15f);
        Vector3 sill = at - n * 0.0f + n * 0.06f;
        QuestMeshKit.Quad(walls, sill - w * 1.25f + Vector3.down * 0.16f, sill - w * 1.25f, sill + w * 1.25f, sill + w * 1.25f + Vector3.down * 0.16f, n);
        walls.Tint = StoneTint();
    }

    /// <summary>A soft warm glow on the wall round a light (glass submesh 1: M_QCastleWindowGlow, additive), facing 'n'.</summary>
    private static void Spill(Vector3 centre, Vector3 n, float width, float height)
    {
        n = new Vector3(n.x, 0f, n.z).normalized;
        Vector3 w = Vector3.Cross(Vector3.up, n).normalized * (width * 0.5f), h = Vector3.up * (height * 0.5f);
        Color32 white = new Color32(255, 255, 255, 255);
        glass.Submesh = 1;
        glass.QuadFacing(centre - w - h, centre - w + h, centre + w + h, centre + w - h, n,
                         new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), white, white, white, white);
        glass.Submesh = 0;
    }

    /// <summary>A wall torch: a warm flame (glass) on an iron bracket and its glow on the wall.</summary>
    private static void WallTorch(Vector3 at, Vector3 n)
    {
        n = new Vector3(n.x, 0f, n.z).normalized;
        walls.Submesh = 3;
        walls.Rod(at - n * 0.05f, at + n * 0.45f + Vector3.up * 0.2f, 0.04f, 5);
        walls.Submesh = 0;
        glass.Submesh = 0;
        glass.Box(at + n * 0.48f + Vector3.up * 0.42f, new Vector3(0.22f, 0.36f, 0.22f));
        Spill(at + Vector3.up * 0.5f + n * 0.08f, n, 3.6f, 3.6f);
    }

    // ------------------------------------------------------------------ the walls mesh

    /// <summary>Every stone part of the exterior. Submeshes 0 M_QCastleStone, 1 M_QFlag, 2 M_QPlank, 3 M_Iron.</summary>
    private static Mesh CastleWalls()
    {
        xSlate = 0f;
        walls = new QuestPaintBuilder { UvScale = 2.8f };
        roofs = new QuestPaintBuilder { UvScale = 1.6f };
        glass = new QuestPaintBuilder { UvScale = 1f };
        banners = new QuestPaintBuilder { UvScale = 1f };
        windowGlass = new QuestPaintBuilder[CastleWindowGroups];
        for (int i = 0; i < windowGlass.Length; i++) windowGlass[i] = new QuestPaintBuilder { UvScale = 1f };
        windowCount = 0;
        goldGlass = new QuestPaintBuilder { UvScale = 1f };
        UpperWard();
        Keep();
        CastleHalls();
        Yard();
        TempleGate();
        castleRoofs = roofs.ToPaintedMesh("QCastleRoofs");
        castleGlass = glass.ToPaintedMesh("QCastleGlass");
        castleWindows = new Mesh[CastleWindowGroups];
        for (int i = 0; i < windowGlass.Length; i++) castleWindows[i] = windowGlass[i].ToPaintedMesh("QCastleWindows" + (i + 1));
        castleBanners = banners.ToPaintedMesh("QCastleBanners");
        Mesh mesh = walls.ToPaintedMesh("QCastleWalls", (p, n) => WallOcclusion(p, n));
        walls = roofs = glass = banners = null;
        castleGoldWindows = goldGlass.ToPaintedMesh("QCastleWindowsGold");
        windowGlass = null;
        goldGlass = null;
        return mesh;
    }

    /// <summary>The lit windows in groups (QCastleWindows1..N), each its own renderer: the prologue puts them out one group after another.</summary>
    public const int CastleWindowGroups = 6;
    private static QuestPaintBuilder[] windowGlass;
    private static int windowCount;
    private static Mesh[] castleWindows;
    private static QuestPaintBuilder goldGlass;
    private static Mesh castleGoldWindows;
    private static Mesh castleRoofs, castleGlass, castleBanners;
    private static Mesh CastleRoofs() => castleRoofs;
    private static Mesh CastleGlass() => castleGlass;
    private static Mesh CastleBanners() => castleBanners;

    /// <summary>Darker toward the walls' feet (where they meet the grounds and the rock) and in the deep parts below the grounds.</summary>
    private static float WallOcclusion(Vector3 p, Vector3 n)
    {
        float above = p.y - GroundUnder(p);
        return above < 0f ? Mathf.Lerp(0.5f, 0.75f, Smooth(-14f, 0f, above)) : Mathf.Lerp(0.62f, 1f, Smooth(0f, 6f, above));
    }

    // ------------------------------------------------------------------ the upper ward

    private static void UpperWard()
    {
        L.CastleTower[] t = L.UpperTowers;
        float foot = L.UpperWard - 16f, walk = L.UpperWalk, thick = L.UpperWallThickness;
        // From the keep's south-west corner round by the prow to its south-east corner: the west side north to south, the
        // east side south to north, so the outside is always on the right of the way (outward +1).
        var keepSW = new Vector2(-L.KeepHalfWidth + 1.2f, L.KeepZ0 + 1.5f);
        var keepSE = new Vector2(L.KeepHalfWidth - 1.2f, L.KeepZ0 + 1.5f);
        // Each stretch its own height (built and rebuilt at different times); machicolations only on the prow's.
        float[] rise = { 0.4f, -0.9f, 1.3f, 0.6f, -0.5f, 1.0f, -0.2f };
        bool[] mach = { false, false, true, true, true, false, false };
        for (int i = 0; i <= t.Length; i++)
        {
            Vector2 from = i == 0 ? keepSW : t[i - 1].at, to = i == t.Length ? keepSE : t[i].at;
            machicolated = mach[i];
            CurtainWall(from, to, thick, foot, walk + rise[i], 1, true, 0f);
        }
        machicolated = true;
        for (int i = 0; i < t.Length; i++) { PartTone(1900 + i); Tower(t[i], i == 2, 235f); }
        partTone = Color.white;
        // The night watch's lanterns on the wall-walks, toward the view.
        foreach ((int from, float f) in new[] { (0, 0.5f), (1, 0.35f), (1, 0.75f), (2, 0.5f), (3, 0.6f) })
        {
            Vector2 a = from == 0 ? keepSW : t[from - 1].at, b = t[from].at;
            if (from == 0) { a = keepSW; b = t[0].at; }
            Vector2 at = Vector2.Lerp(a, b, f);
            glass.Submesh = 0;
            glass.Box(new Vector3(at.x, walk + 1.0f, at.y), new Vector3(0.45f, 0.6f, 0.45f));
            Vector2 outward = new Vector2(b.y - a.y, -(b.x - a.x)).normalized;
            Spill(new Vector3(at.x + outward.x * 1.5f, walk + 0.4f, at.y + outward.y * 1.5f), new Vector3(outward.x, 0f, outward.y), 4.2f, 3.4f);
        }
        // The ground of the ward: a fan over the ring's inside.
        walls.Submesh = 1;
        walls.UvScale = 3.5f;
        walls.Tint = QuestMeshKit.Tone(new Color(0.78f, 0.82f, 0.9f), 0.9f);
        var ring = new List<Vector2> { keepSW };
        foreach (L.CastleTower k in t) ring.Add(k.at);
        ring.Add(keepSE);
        var centre = new Vector2(0f, 24f);
        for (int i = 0; i < ring.Count; i++)
        {
            Vector2 a = ring[i], b = ring[(i + 1) % ring.Count];
            var pa = new Vector3(a.x, L.UpperWard, a.y);
            var pb = new Vector3(b.x, L.UpperWard, b.y);
            var pc = new Vector3(centre.x, L.UpperWard, centre.y);
            QuestMeshKit.Quad(walls, pa, pb, pc, pc, Vector3.up);
        }
        walls.UvScale = 2.8f;
        walls.Submesh = 0;
        walls.Tint = StoneTint();
    }

    // ------------------------------------------------------------------ the keep

    private static void Keep()
    {
        float x0 = -L.KeepHalfWidth, x1 = L.KeepHalfWidth, z0 = L.KeepZ0, z1 = L.KeepZ1, top = L.KeepTop;
        walls.Submesh = 0;
        PartTone(1940);
        walls.Tint = StoneTint(1.06f);
        // The keep's body, banded (its south and west feet on the upper ward, its north on the yard).
        BandedSlab(walls, new Vector2(0f, z0), new Vector2(0f, z1), x1 - x0, 2f, top);
        // String courses: thin bands round it.
        walls.Tint = StoneTint(1.12f);
        foreach (float y in new[] { 21.5f, 32.5f })
            walls.Box(new Vector3(0f, y, (z0 + z1) * 0.5f), new Vector3(x1 - x0 + 0.36f, 0.32f, z1 - z0 + 0.36f));
        // A battered plinth where it rises out of the rock and the yard.
        walls.Tint = StoneTint(0.92f);
        walls.Box(new Vector3(0f, (L.YardFloor - 6f + L.YardFloor + 1.8f) * 0.5f, (z0 + z1) * 0.5f), new Vector3(x1 - x0 + 1.4f, 7.8f, z1 - z0 + 1.4f));
        // The parapet on corbels and merlons, all round.
        var c00 = new Vector2(x0 + 0.6f, z0 + 0.6f); var c10 = new Vector2(x1 - 0.6f, z0 + 0.6f);
        var c11 = new Vector2(x1 - 0.6f, z1 - 0.6f); var c01 = new Vector2(x0 + 0.6f, z1 - 0.6f);
        void Edge(Vector2 a, Vector2 b) => CurtainWall(a, b, 1.2f, top - 0.6f, top, 1, false, 1.6f);
        Edge(c00, c10); Edge(c10, c11); Edge(c11, c01); Edge(c01, c00);
        // One stair turret at the south-west corner, rising over the roof; a small bartizan at the north-east corner.
        {
            float r = L.KeepTurretRadius;
            var c = new Vector2(x0 + 0.6f, z0 + 0.6f);
            walls.Place(new Vector3(c.x, 0f, c.y));
            walls.Tint = StoneTint(0.78f, 0.7f);
            walls.Lathe(new[] { new Vector2(0.4f, L.KeepTurretFrom - 3.2f), new Vector2(r * 0.7f, L.KeepTurretFrom - 1.4f), new Vector2(r, L.KeepTurretFrom) }, 22, true);
            walls.Tint = StoneTint(1.02f);
            walls.Lathe(new[] { new Vector2(r, L.KeepTurretFrom), new Vector2(r, L.KeepTurretTop - 0.6f) }, 22, true);
            walls.ResetPlace();
            Cone(new Vector3(c.x, L.KeepTurretTop, c.y), r + 0.45f, L.KeepTurretRoof, 22);
            Window(new Vector3(c.x - r - 0.03f, L.KeepTurretTop - 4.6f, c.y), Vector3.left, 0.5f, 1.1f, true);
            CastleFlag(new Vector3(c.x, L.KeepTurretTop + L.KeepTurretRoof + 1.3f, c.y), 2.0f, 1.2f);
            var b = new Vector2(x1, z1);
            float br = 1.5f;
            walls.Place(new Vector3(b.x, 0f, b.y));
            walls.Tint = StoneTint(0.78f, 0.7f);
            walls.Lathe(new[] { new Vector2(0.3f, top - 7.5f), new Vector2(br, top - 5.2f) }, 14, true);
            walls.Tint = StoneTint();
            walls.Lathe(new[] { new Vector2(br, top - 5.2f), new Vector2(br, top + 1.2f) }, 14, true);
            walls.ResetPlace();
            Cone(new Vector3(b.x, top + 1.2f, b.y), br + 0.3f, 3.6f, 14);
        }
        // The hipped roof inside the battlements.
        float e = 1.3f, ey = top + 0.25f;
        var a0 = new Vector3(x0 + e, ey, z0 + e); var a1 = new Vector3(x1 - e, ey, z0 + e);
        var a2 = new Vector3(x1 - e, ey, z1 - e); var a3 = new Vector3(x0 + e, ey, z1 - e);
        float rz0 = z0 + (x1 - x0) * 0.42f, rz1 = z1 - (x1 - x0) * 0.42f;
        var r0 = new Vector3(0f, L.KeepRoofRidge, rz0); var r1 = new Vector3(0f, L.KeepRoofRidge, rz1);
        roofs.Submesh = 0;
        roofs.Tint = SlateTone(new Vector3(xSlate++, 0f, 0f));
        RoofFace(a0, a1, r0, r0);           // south
        RoofFace(a1, a2, r1, r0);           // east
        RoofFace(a2, a3, r1, r1);           // north
        RoofFace(a3, a0, r0, r1);           // west
        walls.Submesh = 3;
        walls.Rod(r0, r0 + Vector3.up * 2.6f, 0.07f, 5);
        walls.Rod(r1, r1 + Vector3.up * 2.6f, 0.07f, 5);
        walls.Submesh = 0;

        // Windows: few, small, irregular, as in a real keep: the hall's two tall ones high on the south face, a few on the west,
        // slits elsewhere; only some lit.
        (Vector3 at, Vector3 n, float w, float h, bool lit)[] keepWindows =
        {
            (new Vector3(-3.4f, 31.2f, z0 - 0.03f), Vector3.back, 1.1f, 2.9f, true),
            (new Vector3(2.6f, 31.2f, z0 - 0.03f), Vector3.back, 1.1f, 2.9f, false),
            (new Vector3(6.8f, 23.4f, z0 - 0.03f), Vector3.back, 0.8f, 1.6f, false),
            (new Vector3(-6.2f, 38.6f, z0 - 0.03f), Vector3.back, 0.7f, 1.4f, true),
            (new Vector3(x0 - 0.03f, 26.8f, 61.5f), Vector3.left, 0.9f, 2.0f, true),
            (new Vector3(x0 - 0.03f, 33.5f, 68.7f), Vector3.left, 0.8f, 1.7f, false),
            (new Vector3(x0 - 0.03f, 20.2f, 70.9f), Vector3.left, 0.6f, 1.2f, false),
            (new Vector3(x0 - 0.03f, 39.4f, 63.2f), Vector3.left, 0.6f, 1.2f, true),
            (new Vector3(x1 + 0.03f, 29.4f, 64.0f), Vector3.right, 0.9f, 1.9f, true),
            (new Vector3(x1 + 0.03f, 36.0f, 70.5f), Vector3.right, 0.7f, 1.4f, false),
            (new Vector3(-1.5f, 30.2f, z1 + 0.03f), Vector3.forward, 0.9f, 1.8f, true),
            (new Vector3(5.5f, 24.4f, z1 + 0.03f), Vector3.forward, 0.7f, 1.4f, false),
        };
        foreach (var kw in keepWindows) Window(kw.at, kw.n, kw.w, kw.h, kw.lit);
        // Two chimneys out of the roof.
        walls.Tint = StoneTint(0.85f);
        walls.Box(new Vector3(-4.6f, top + 6.4f, 63.5f), new Vector3(1.1f, 6.8f, 1.1f));
        walls.Box(new Vector3(5.2f, top + 5.6f, 70.2f), new Vector3(1.0f, 5.6f, 1.2f));
        partTone = Color.white;
    }

    /// <summary>A roof face (slate): eaves a-b, ridge c-d (c over b's end, d over a's), facing out and up.</summary>
    private static void RoofFace(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Vector3 mid = (a + b) * 0.5f, ridgeMid = (c + d) * 0.5f;
        Vector3 across = (b - a).normalized;
        Vector3 upSlope = (ridgeMid - mid).normalized;
        Vector3 n = Vector3.Cross(upSlope, across);
        if (n.y < 0f) n = -n;
        Vector2 Uv(Vector3 p) => new Vector2(Vector3.Dot(p - a, across), Vector3.Dot(p - a, upSlope)) / 1.6f;
        Color32 tint = roofs.Tint;
        roofs.QuadFacing(a, d, c, b, n, Uv(a), Uv(d), Uv(c), Uv(b), tint, tint, tint, tint);
    }

    /// <summary>A flag on a pole: the pole from 'top' down 2.4 m (iron), the cloth out to the east, a little waved.</summary>
    private static void CastleFlag(Vector3 top, float length, float height)
    {
        walls.Submesh = 3;
        walls.Rod(top + Vector3.down * 2.6f, top + Vector3.up * 0.2f, 0.05f, 5);
        walls.Submesh = 0;
        banners.Submesh = 0;
        Vector3 dir = new Vector3(0.94f, 0f, -0.34f);
        Vector3 side = Vector3.Cross(Vector3.up, dir);
        const int pieces = 4;
        for (int k = 0; k < pieces; k++)
        {
            float t0 = k / (float)pieces, t1 = (k + 1) / (float)pieces;
            Vector3 p0 = top + dir * (length * t0) + side * (Mathf.Sin(t0 * 5f) * 0.18f * t0);
            Vector3 p1 = top + dir * (length * t1) + side * (Mathf.Sin(t1 * 5f) * 0.18f * t1);
            float h0 = height * (1f - 0.2f * t0), h1 = height * (1f - 0.2f * t1);
            Vector2 u0 = new Vector2(t0, 0f), u1 = new Vector2(t1, 0f), u2 = new Vector2(t1, 1f), u3 = new Vector2(t0, 1f);
            Color32 w = new Color32(255, 255, 255, 255);
            banners.QuadFacing(p0 + Vector3.down * h0, p1 + Vector3.down * h1, p1, p0, side, u0, u1, u2, u3, w, w, w, w);
            banners.QuadFacing(p0 + Vector3.down * h0, p1 + Vector3.down * h1, p1, p0, -side, u0, u1, u2, u3, w, w, w, w);
        }
    }

    // ------------------------------------------------------------------ the halls in the upper ward

    private static void CastleHalls()
    {
        // The chapel over the corridor and the sanctum, along the ward's middle, with buttresses, tall windows and a rose
        // window over its south door; its belfry at the south end; a hall on each side further south.
        CastleHall(-6f, 6f, 31f, 52.5f, 25.5f, 34f, true, 1503);
        CastleHall(-12f, -5f, 14f, 28f, 20.6f, 25.6f, true, 1505);
        CastleHall(4.5f, 11.5f, 11.5f, 24f, 20.2f, 25f, true, 1507);
        // Torches by the doors in the gable ends.
        foreach (float s in new[] { -1f, 1f })
        {
            WallTorch(new Vector3(s * 1.5f, L.UpperWard + 2.7f, 31f - 0.02f), Vector3.back);
            WallTorch(new Vector3(-8.5f + s * 1.3f, L.UpperWard + 2.5f, 14f - 0.02f), Vector3.back);
        }
        // The belfry, beside the chapel's south end on its east side.
        float bx = 10.2f, bz = 34.5f, h = 2.5f, btop = 36.5f;
        walls.Submesh = 0;
        walls.Tint = StoneTint();
        walls.Box(new Vector3(bx, (L.UpperWard - 1f + btop) * 0.5f, bz), new Vector3(2f * h, btop - L.UpperWard + 1f, 2f * h));
        walls.Tint = StoneTint(1.1f);
        walls.Box(new Vector3(bx, btop - 0.15f, bz), new Vector3(2f * h + 0.4f, 0.3f, 2f * h + 0.4f));
        // Its belfry openings: dark, two a side.
        foreach (Vector3 n in new[] { Vector3.back, Vector3.left, Vector3.forward, Vector3.right })
        {
            Vector3 side = Vector3.Cross(Vector3.up, n);
            for (int k = -1; k <= 1; k += 2)
                Window(new Vector3(bx, btop - 4.2f, bz) + n * (h + 0.03f) + side * (k * 0.9f), n, 0.8f, 2.6f, false);
        }
        Window(new Vector3(bx, 26.5f, bz) + Vector3.left * (h + 0.03f), Vector3.left, 0.7f, 1.6f, true);
        // Its spire: four slate faces.
        roofs.Submesh = 0;
        roofs.Tint = SlateTone(new Vector3(xSlate++, 0f, 0f));
        float e = h + 0.45f, sy = btop, apexY = btop + 11.5f;
        var s0 = new Vector3(bx - e, sy, bz - e); var s1 = new Vector3(bx + e, sy, bz - e);
        var s2 = new Vector3(bx + e, sy, bz + e); var s3 = new Vector3(bx - e, sy, bz + e);
        var apex = new Vector3(bx, apexY, bz);
        RoofFace(s0, s1, apex, apex);
        RoofFace(s1, s2, apex, apex);
        RoofFace(s2, s3, apex, apex);
        RoofFace(s3, s0, apex, apex);
        walls.Submesh = 3;
        walls.Rod(apex, apex + Vector3.up * 1.8f, 0.06f, 5);
        walls.Submesh = 0;
    }

    /// <summary>A hall with a gable roof along z: walls to 'eaves', gables to 'ridge', buttresses and windows on its long sides.</summary>
    private static void CastleHall(float x0, float x1, float z0, float z1, float eaves, float ridge, bool windows, int seed)
    {
        float baseY = L.UpperWard - 1f;
        float xc = (x0 + x1) * 0.5f, zc = (z0 + z1) * 0.5f, hw = (x1 - x0) * 0.5f;
        walls.Submesh = 0;
        PartTone(seed);
        walls.Tint = StoneTint(1.03f);
        BandedSlab(walls, new Vector2(xc, z0), new Vector2(xc, z1), x1 - x0, baseY, eaves);
        // The gables (triangles over the short ends).
        foreach ((float z, Vector3 n) in new[] { (z0, Vector3.back), (z1, Vector3.forward) })
        {
            var g0 = new Vector3(x0, eaves, z); var g1 = new Vector3(x1, eaves, z); var g2 = new Vector3(xc, ridge, z);
            QuestMeshKit.Quad(walls, g0, g2, g2, g1, n);
        }
        // Buttresses along the long sides.
        var random = new System.Random(seed);
        int bays = Mathf.Max(2, Mathf.RoundToInt((z1 - z0) / 4.6f));
        walls.Tint = StoneTint(0.95f);
        for (int k = 0; k <= bays; k++)
        {
            float z = Mathf.Lerp(z0 + 0.4f, z1 - 0.4f, k / (float)bays);
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s < 0f ? x0 - 0.45f : x1 + 0.45f;
                walls.Box(new Vector3(x, (baseY + eaves - 2.4f) * 0.5f, z), new Vector3(0.9f, eaves - 2.4f - baseY, 0.95f));
                // A sloped cap.
                var p0 = new Vector3(x - 0.45f * s, eaves - 2.4f, z - 0.48f);
                var p1 = new Vector3(x - 0.45f * s, eaves - 2.4f, z + 0.48f);
                var p2 = new Vector3(x + 0.45f * s, eaves - 3.3f, z + 0.48f);
                var p3 = new Vector3(x + 0.45f * s, eaves - 3.3f, z - 0.48f);
                QuestMeshKit.Quad(walls, p0, p1, p2, p3, new Vector3(s, 1f, 0f));
            }
        }
        if (windows)
        {
            for (int k = 0; k < bays; k++)
            {
                float z = Mathf.Lerp(z0 + 0.4f, z1 - 0.4f, (k + 0.5f) / bays);
                float h = Mathf.Min(5.2f, eaves - L.UpperWard - 4.2f);
                Window(new Vector3(x0 - 0.03f, eaves - 2.2f - h, z), Vector3.left, 1.0f, h, random.NextDouble() < 0.32);
                Window(new Vector3(x1 + 0.03f, eaves - 2.2f - h, z), Vector3.right, 1.0f, h, random.NextDouble() < 0.28);
            }
            // The south gable: a round window (lit) over a tall one.
            float gy = eaves - 1.4f;
            RoseWindow(new Vector3(xc, gy, z0 - 0.04f), Mathf.Min(1.6f, hw * 0.38f));
            Window(new Vector3(xc, L.UpperWard + 1.6f, z0 - 0.03f), Vector3.back, 1.4f, Mathf.Min(5f, gy - L.UpperWard - 4.4f), false);
        }
        // A chimney near one gable.
        walls.Submesh = 0;
        walls.Tint = StoneTint(0.85f);
        float cz = Mathf.Lerp(z0, z1, random.NextDouble() < 0.5 ? 0.22f : 0.78f), cx = xc + (random.NextDouble() < 0.5 ? -1f : 1f) * hw * 0.45f;
        walls.Box(new Vector3(cx, ridge - 0.6f, cz), new Vector3(0.9f, (ridge - eaves) * 0.9f + 2.4f, 0.9f));
        // The roof: two slopes, a little over the walls.
        roofs.Submesh = 0;
        roofs.Tint = SlateTone(new Vector3(xSlate++, 0f, 0f));
        float o = 0.55f, drop = o * (ridge - eaves) / hw;
        var w0 = new Vector3(x0 - o, eaves - drop, z0 - 0.4f); var w1 = new Vector3(x0 - o, eaves - drop, z1 + 0.4f);
        var e0 = new Vector3(x1 + o, eaves - drop, z0 - 0.4f); var e1 = new Vector3(x1 + o, eaves - drop, z1 + 0.4f);
        var r0 = new Vector3(xc, ridge + 0.1f, z0 - 0.4f); var r1 = new Vector3(xc, ridge + 0.1f, z1 + 0.4f);
        RoofFace(w0, w1, r1, r0);
        RoofFace(e1, e0, r0, r1);
        walls.Submesh = 0;
        partTone = Color.white;
        walls.Tint = StoneTint();
    }

    /// <summary>A round lit window facing -z with a stone ring round it.</summary>
    private static void RoseWindow(Vector3 centre, float radius)
    {
        glass.Submesh = 0;
        glass.Place(centre, Quaternion.Euler(-90f, 0f, 0f), Vector3.one);
        glass.Disc(0f, radius, 16);
        glass.ResetPlace();
        walls.Submesh = 0;
        walls.Tint = StoneTint(1.15f);
        walls.Place(centre + Vector3.back * 0.02f, Quaternion.Euler(-90f, 0f, 0f), Vector3.one);
        walls.Disc(0f, radius + 0.32f, 16, radius);
        walls.ResetPlace();
        walls.Tint = StoneTint();
    }

    // ------------------------------------------------------------------ the yard (QuestLevelLayout.Act3)

    private static void Yard()
    {
        float floor = L.YardFloor, walk = L.YardFloor + L.WalkHeight, foot = L.YardFloor - 13f, t = L.CurtainThickness;
        // The front wall (z 76 .. 78) and the left one (x -17.4 .. -15), as in the quest; their parapets face outward.
        CurtainWall(new Vector2(L.YardTowers[0].at.x, 77f), new Vector2(L.YardTowers[1].at.x, 77f), 2f, foot, walk, 1, true, 0f);
        CurtainWall(new Vector2(-16.2f, L.YardTowers[2].at.y), new Vector2(-16.2f, 77f), t, foot, walk, 1, true, 0f);
        // The right wall, whole (idea 2, 23 Nov: "It should be a full wall"; the title and the prologue come before the boss
        // smashes its hole): the yard's line (x RightWallInnerX .. RightWallOuterX) from the front wall to the gatehouse's
        // right tower, at the walk's height, its parapet and merlons on the outer side over the drop.
        float rx = (L.RightWallInnerX + L.RightWallOuterX) * 0.5f, rt = L.RightWallOuterX - L.RightWallInnerX;
        CurtainWall(new Vector2(rx, 77f), new Vector2(rx, L.RightWallBackZ), rt, foot, walk, 1, true, 0f);
        for (int i = 0; i < L.YardTowers.Length; i++) { PartTone(1920 + i); Tower(L.YardTowers[i], i == 0, 230f); }
        partTone = Color.white;
        CastleGatehouse();
        // The yard's floor and the ramp up to the cave's mouth (rough rock, in the flag's colour, darker).
        walls.Submesh = 1;
        walls.UvScale = 3.2f;
        walls.Tint = QuestMeshKit.Tone(new Color(0.8f, 0.84f, 0.92f), 0.85f);
        QuestMeshKit.Quad(walls, new Vector3(L.YardLeftX, floor, L.GateWallZ), new Vector3(L.YardLeftX, floor, L.CliffZ + 0.6f),
                          new Vector3(L.YardRightX, floor, L.CliffZ + 0.6f), new Vector3(L.YardRightX, floor, L.GateWallZ), Vector3.up);
        walls.Tint = QuestMeshKit.Tone(new Color(0.62f, 0.66f, 0.74f), 0.8f, 0.8f);
        for (int k = 0; k < 6; k++)
        {
            float z0 = Mathf.Lerp(L.RampZ0, L.RampZ1 + 0.6f, k / 6f), z1 = Mathf.Lerp(L.RampZ0, L.RampZ1 + 0.6f, (k + 1) / 6f);
            float y0 = L.RampHeight(z0), y1 = L.RampHeight(z1);
            float w0 = L.RampHalfWidth + 1.2f - k * 0.1f, w1 = L.RampHalfWidth + 1.1f - k * 0.1f;
            QuestMeshKit.Quad(walls, new Vector3(L.CaveMouth.x - w0, y0, z0), new Vector3(L.CaveMouth.x - w1, y1, z1),
                              new Vector3(L.CaveMouth.x + w1, y1, z1), new Vector3(L.CaveMouth.x + w0, y0, z0), Vector3.up);
            QuestMeshKit.Quad(walls, new Vector3(L.CaveMouth.x - w0, floor, z0), new Vector3(L.CaveMouth.x - w1, floor, z1),
                              new Vector3(L.CaveMouth.x - w1, y1, z1), new Vector3(L.CaveMouth.x - w0, y0, z0), Vector3.left);
            QuestMeshKit.Quad(walls, new Vector3(L.CaveMouth.x + w0, floor, z0), new Vector3(L.CaveMouth.x + w1, floor, z1),
                              new Vector3(L.CaveMouth.x + w1, y1, z1), new Vector3(L.CaveMouth.x + w0, y0, z0), Vector3.right);
        }
        walls.UvScale = 2.8f;
        walls.Submesh = 0;
        walls.Tint = StoneTint();
    }

    /// <summary>The gatehouse at the yard's back right (QuestLevelLayout.Act3): two towers and the body between, battlemented; the passage's arches.</summary>
    private static void CastleGatehouse()
    {
        float floor = L.YardFloor, z0 = L.ArchZ, z1 = L.GatehouseBackZ, foot = floor - 10f;
        float towerTop = floor + L.TowerHeight, bodyTop = floor + L.GatehouseHeight;
        walls.Submesh = 0;
        walls.Tint = StoneTint();
        walls.Box(new Vector3((L.TowerLeftX0 + L.TowerLeftX1) * 0.5f, (foot + towerTop) * 0.5f, (z0 + z1) * 0.5f), new Vector3(L.TowerLeftX1 - L.TowerLeftX0, towerTop - foot, z1 - z0));
        walls.Box(new Vector3((L.TowerRightX0 + L.TowerRightX1) * 0.5f, (foot + towerTop) * 0.5f, (z0 + z1) * 0.5f), new Vector3(L.TowerRightX1 - L.TowerRightX0, towerTop - foot, z1 - z0));
        walls.Box(new Vector3(L.ArchX, (foot + bodyTop) * 0.5f, (z0 + L.RecessDepth + z1) * 0.5f), new Vector3(L.TowerRightX0 - L.TowerLeftX1, bodyTop - foot, z1 - z0 - L.RecessDepth));
        // Battlements on the towers and the body (merlons round the towers' tops, along the body's front and back).
        foreach ((float xa, float xb, float y) in new[] { (L.TowerLeftX0, L.TowerLeftX1, towerTop), (L.TowerRightX0, L.TowerRightX1, towerTop) })
        {
            var a = new Vector2(xa + 0.3f, z0 + 0.3f); var b = new Vector2(xb - 0.3f, z0 + 0.3f);
            var c = new Vector2(xb - 0.3f, z1 - 0.3f); var d = new Vector2(xa + 0.3f, z1 - 0.3f);
            CurtainWall(a, b, 0.6f, y - 0.6f, y, 1, false); CurtainWall(b, c, 0.6f, y - 0.6f, y, 1, false);
            CurtainWall(c, d, 0.6f, y - 0.6f, y, 1, false); CurtainWall(d, a, 0.6f, y - 0.6f, y, 1, false);
        }
        CurtainWall(new Vector2(L.TowerLeftX1, z0 + L.RecessDepth + 0.3f), new Vector2(L.TowerRightX0, z0 + L.RecessDepth + 0.3f), 0.6f, bodyTop - 0.6f, bodyTop, 1, false);
        CurtainWall(new Vector2(L.TowerRightX0, z1 - 0.3f), new Vector2(L.TowerLeftX1, z1 - 0.3f), 0.6f, bodyTop - 0.6f, bodyTop, 1, false);
        // The arches: dark openings on both sides (the yard's and the road's), the yard's in its tall recess.
        walls.Tint = DarkOpening;
        List<Vector2> arch = QuestMeshKit.RoundArch(L.ArchX, L.ArchHalfWidth, L.ArchSpring, 8);
        for (int k = 0; k + 1 < arch.Count; k++)
        {
            Vector2 p = arch[k], q = arch[k + 1];
            foreach ((float z, Vector3 n) in new[] { (z0 + L.RecessDepth - 0.02f, Vector3.back), (z1 + 0.03f, Vector3.forward) })
                QuestMeshKit.Quad(walls, new Vector3(p.x, floor, z), new Vector3(p.x, floor + p.y, z), new Vector3(q.x, floor + q.y, z), new Vector3(q.x, floor, z), n);
        }
        // The recess (darker stone) up the front.
        walls.Tint = StoneTint(0.6f, 0.7f);
        QuestMeshKit.Quad(walls, new Vector3(L.ArchX - L.RecessHalfWidth, floor + L.ArchHeight, z0 + L.RecessDepth - 0.03f), new Vector3(L.ArchX - L.RecessHalfWidth, floor + L.RecessTop, z0 + L.RecessDepth - 0.03f),
                          new Vector3(L.ArchX + L.RecessHalfWidth, floor + L.RecessTop, z0 + L.RecessDepth - 0.03f), new Vector3(L.ArchX + L.RecessHalfWidth, floor + L.ArchHeight, z0 + L.RecessDepth - 0.03f), Vector3.back);
        walls.Tint = StoneTint();
        foreach (L.Torch torch in L.GateTorches) WallTorch(torch.flame + Vector3.down * 0.45f, torch.outOfWall);
        // A lit window in the left tower, toward the yard; a dark one in the right.
        Window(new Vector3((L.TowerLeftX0 + L.TowerLeftX1) * 0.5f, floor + 9.6f, z0 - 0.03f), Vector3.back, 0.6f, 1.4f, true);
        Window(new Vector3((L.TowerRightX0 + L.TowerRightX1) * 0.5f, floor + 9.6f, z0 - 0.03f), Vector3.back, 0.6f, 1.4f, false);
    }

    // ------------------------------------------------------------------ the temple's gate and its terrace

    private static void TempleGate()
    {
        float hw = L.TempleGateHalfWidth, zf = L.TempleGateFrontZ, zb = L.TempleGateBackZ, top = L.TempleGateTop, y0 = L.TerraceY;
        walls.Submesh = 0;
        walls.UvScale = 2.4f;
        // The front with its doorway (seen from -z), the reveal, a moulded band round the arch.
        List<Vector2> door = QuestMeshKit.Doorway(QuestMeshKit.RoundArch(0f, L.TempleDoorHalfWidth, L.TempleDoorSpring, 14));
        walls.Tint = StoneTint(1.05f);
        QuestMeshKit.WallWithDoorway(walls, door, -hw, hw, top, zf);
        walls.Tint = StoneTint(0.7f, 0.7f);
        QuestMeshKit.Reveal(walls, door, zf, zf + L.TempleDoorDepth);
        walls.Tint = StoneTint(1.25f);
        QuestMeshKit.Band(walls, door, zf, 0.5f, 0.2f);
        // Its sides and top, and pilasters at the corners.
        walls.Tint = StoneTint();
        Slab(walls, new Vector2(-hw + 0.3f, zf), new Vector2(-hw + 0.3f, zb), 0.6f, y0 - 3f, top);
        Slab(walls, new Vector2(hw - 0.3f, zf), new Vector2(hw - 0.3f, zb), 0.6f, y0 - 3f, top);
        walls.Box(new Vector3(0f, top - 0.2f, (zf + zb) * 0.5f), new Vector3(2f * hw, 0.4f, zb - zf));
        foreach (float s in new[] { -1f, 1f })
        {
            walls.Tint = StoneTint(1.08f);
            walls.Box(new Vector3(s * (hw + 0.1f), (y0 - 1f + top + 0.6f) * 0.5f, zf - 0.25f), new Vector3(1.1f, top + 1.6f - y0, 0.9f));
        }
        // A string course and battlements over the front.
        walls.Tint = StoneTint(1.15f);
        walls.Box(new Vector3(0f, 6.6f, zf - 0.12f), new Vector3(2f * hw, 0.3f, 0.36f));
        CurtainWall(new Vector2(-hw, zf + 0.35f), new Vector2(hw, zf + 0.35f), 0.7f, top - 0.6f, top, 1, false);
        // The door: two oak leaves in the reveal, iron straps across them.
        walls.Submesh = 2;
        walls.UvScale = 1.2f;
        walls.Tint = QuestMeshKit.Tone(new Color(0.55f, 0.47f, 0.42f), 0.9f);
        float zd = zf + L.TempleDoorDepth - 0.05f;
        List<Vector2> head = QuestMeshKit.RoundArch(0f, L.TempleDoorHalfWidth, L.TempleDoorSpring, 14);
        for (int k = 0; k + 1 < head.Count; k++)
        {
            Vector2 p = head[k], q = head[k + 1];
            QuestMeshKit.Quad(walls, new Vector3(p.x, y0, zd), new Vector3(p.x, y0 + p.y, zd), new Vector3(q.x, y0 + q.y, zd), new Vector3(q.x, y0, zd), Vector3.back);
        }
        walls.Submesh = 3;
        walls.UvScale = 1f;
        foreach (float y in new[] { 0.7f, 2.0f, 3.2f })
            walls.Box(new Vector3(0f, y0 + y, zd - 0.03f), new Vector3(2f * L.TempleDoorHalfWidth - 0.1f, 0.12f, 0.05f));
        walls.Box(new Vector3(0f, y0 + 2.2f, zd - 0.03f), new Vector3(0.06f, 4.3f, 0.06f));
        // The lanterns either side of the door: iron frames with warm glass, on brackets.
        foreach (float s in new[] { -1f, 1f })
        {
            var at = new Vector3(s * 2.75f, y0 + 3.0f, zf - 0.55f);
            walls.Submesh = 3;
            walls.Box(at + Vector3.up * 0.29f, new Vector3(0.42f, 0.06f, 0.42f));
            walls.Box(at + Vector3.down * 0.27f, new Vector3(0.36f, 0.05f, 0.36f));
            walls.Rod(at + Vector3.up * 0.32f, new Vector3(at.x, at.y + 0.7f, zf), 0.035f, 5);
            glass.Submesh = 0;
            glass.Box(at, new Vector3(0.3f, 0.5f, 0.3f));
        }
        walls.Submesh = 0;
        walls.UvScale = 2.8f;
        walls.Tint = StoneTint();

        // The terrace: paving and a low parapet round its front, open on its west side where a stair goes down.
        walls.Submesh = 1;
        walls.UvScale = 2.6f;
        walls.Tint = QuestMeshKit.Tone(new Color(0.8f, 0.84f, 0.92f), 0.95f);
        float tw = L.TerraceHalfWidth, tf = L.TerraceFrontZ;
        QuestMeshKit.Quad(walls, new Vector3(-tw, y0 + 0.02f, tf), new Vector3(-tw, y0 + 0.02f, zf), new Vector3(tw, y0 + 0.02f, zf), new Vector3(tw, y0 + 0.02f, tf), Vector3.up);
        walls.Submesh = 0;
        walls.UvScale = 2.4f;
        walls.Tint = StoneTint(1.05f);
        Slab(walls, new Vector2(-tw + 0.25f, tf + 0.25f), new Vector2(tw - 0.25f, tf + 0.25f), 0.5f, y0 - 1.5f, y0 + 0.95f, 0.25f);
        Slab(walls, new Vector2(tw - 0.25f, tf + 0.25f), new Vector2(tw - 0.25f, zf), 0.5f, y0 - 1.5f, y0 + 0.95f);
        Slab(walls, new Vector2(-tw + 0.25f, tf + 0.25f), new Vector2(-tw + 0.25f, tf + 3.2f), 0.5f, y0 - 1.5f, y0 + 0.95f);
        // Posts on the parapet's corners, and the stair going down the crag's west side from the opening.
        walls.Tint = StoneTint(1.12f);
        foreach (Vector2 c in new[] { new Vector2(-tw + 0.25f, tf + 0.25f), new Vector2(tw - 0.25f, tf + 0.25f), new Vector2(-tw + 0.25f, tf + 3.2f) })
            walls.Box(new Vector3(c.x, y0 + 0.75f, c.y), new Vector3(0.75f, 1.5f, 0.75f));
        walls.Tint = StoneTint(0.92f, 0.85f);
        for (int k = 0; k < 16; k++)
        {
            float z = tf + 3.6f + k * 0.42f, y = y0 - 0.3f - k * 0.3f;
            walls.Box(new Vector3(-tw - 0.9f, y - 0.6f, z), new Vector3(1.8f, 1.2f, 0.44f));
        }
        walls.UvScale = 2.8f;
        walls.Tint = StoneTint();
    }

    // ================================================================== the cliff, the mountain, the range

    /// <summary>The cliff's face runs on west of the quest's (x -19): the same functions, turning back north at its far end.</summary>
    private static float ExteriorCliffZ(float x, float y)
    {
        float z = CliffFaceZ(Mathf.Max(x, -40f) + Mathf.Min(0f, x + 40f) * 0.6f, y);
        if (x < -40f) z += (-40f - x) * (-40f - x) * 0.035f + (-40f - x) * 0.3f;
        return z;
    }

    private static float ExteriorCliffTop(float x)
    {
        // West of the yard's wall the top falls toward the corner buttress (the yard never sees this part).
        return CliffTopAt(x) - 14f * Smooth(-17f, -22f, x);
    }

    private const float CliffWestX = -22f, CliffEastX = 5.2f;

    /// <summary>
    /// The yard's cliff as the quest builds it (its CliffFaceZ / CliffTopAt / the mouth), from the yard's floor (deeper
    /// west of the yard, into the clouds) up to its top, with the cave's mouth open and a short dark passage behind it.
    /// M_QCastleRock.
    /// </summary>
    private static Mesh CastleCliff()
    {
        var g = new CastleGrid();
        const int cols = 40, rows = 44;
        var p = new Vector3[cols + 1, rows + 1];
        var mouth = new bool[cols + 1, rows + 1];
        for (int i = 0; i <= cols; i++)
        {
            float x = Mathf.Lerp(CliffWestX, CliffEastX, i / (float)cols);
            float top = ExteriorCliffTop(x);
            float bottom = x < -17f ? Mathf.Lerp(L.YardFloor - 2f, L.CloudDeck - 26f, Smooth(-17f, -24f, x)) : L.YardFloor - 2f;
            for (int j = 0; j <= rows; j++)
            {
                float f = j / (float)rows;
                float y = Mathf.Lerp(bottom, top, f);
                // Rows bunch round the mouth's height, so its outline is clean.
                p[i, j] = new Vector3(x, y, ExteriorCliffZ(x, y));
                mouth[i, j] = InMouth(x, y, 0f);
            }
        }
        g.AddFaceted(p, (i, j) => new Vector2(p[i, j].x / 8f, p[i, j].y / 8f),
                     (pos, nrm, i, j) =>
                     {
                         float dent = (CliffFaceZ(pos.x, pos.y) - L.CliffZ - 0.6f - (pos.y - L.YardFloor) * 0.14f) * -0.2f;
                         return RockColour(pos, nrm, Mathf.Clamp(dent, -0.5f, 0.5f), 1611);
                     },
                     SnowOrRock, (i, j) => !(mouth[i, j] && mouth[i + 1, j] && mouth[i, j + 1] && mouth[i + 1, j + 1]));
        // The passage: the mouth's outline drawn back 7 m into the mountain, closing in, dark.
        var outline = new List<Vector2>();
        for (int k = 0; k <= 12; k++)
        {
            float up = L.MouthHeight * k / 12f;
            outline.Add(new Vector2(L.CaveMouth.x + MouthHalfWidthAt(up), L.CaveFloor + up));
        }
        for (int k = 12; k >= 0; k--)
        {
            float up = L.MouthHeight * k / 12f;
            outline.Add(new Vector2(L.CaveMouth.x - MouthHalfWidthAt(up), L.CaveFloor + up));
        }
        var tube = new Vector3[outline.Count, 5];
        for (int k = 0; k < outline.Count; k++)
            for (int d = 0; d < 5; d++)
            {
                float t = d / 4f;
                Vector2 o = outline[k];
                float shrink = 1f - 0.35f * t;
                var centre = new Vector2(L.CaveMouth.x, L.CaveFloor + L.MouthHeight * 0.35f);
                Vector2 q = centre + (o - centre) * shrink;
                tube[k, d] = new Vector3(q.x, q.y, ExteriorCliffZ(o.x, o.y) - 0.2f + t * 7f);
            }
        g.Add(tube, false, (k, d) => new Vector2(k * 0.4f, d * 0.8f),
              (pos, nrm, k, d) => new Color(0.16f, 0.15f, 0.15f, 0.3f) * (1f - 0.18f * d));
        var back = new List<Vector3>();
        for (int k = 0; k < outline.Count; k++) back.Add(tube[k, 4]);
        g.Fan(new Vector3(L.CaveMouth.x, L.CaveFloor + L.MouthHeight * 0.35f, ExteriorCliffZ(L.CaveMouth.x, L.CaveFloor) + 7f), back, Vector3.back,
              q => new Vector2(q.x, q.y) / 8f, q => new Color(0.05f, 0.04f, 0.04f, 0.2f));
        // The cliff's west end turns into the mountain's corner: a buttress of rock behind the yard's north-west tower,
        // down into the clouds, so the face never ends in the air.
        var corner = new CragPillar(-26f, 116f, 8.5f, 9.5f, 33f, 2.2f, 0.22f, 1613, 15f, -0.04f, 0f);
        AddPillar(g, corner, q => q.z < L.YardTowers[2].at.y + 4.2f && q.x > -24f ? new Vector3(q.x, q.y, L.YardTowers[2].at.y + 4.2f) : q,
                  (pos, nrm, dent) => RockColour(pos, nrm, dent, 1613));
        return g.ToMesh("QCastleCliff", 2);
    }

    /// <summary>The snowy mountain's colour (as the yard's range): snow above a ragged line on all but the steep faces, rock below.</summary>
    private static Color SnowGround(Vector3 p, Vector3 normal, float line, float whiteness = 0.78f)
    {
        float slope = Mathf.Acos(Mathf.Clamp(normal.y, -1f, 1f)) * Mathf.Rad2Deg;
        float ragged = line + (QuestSurface.Fbm(new Vector3(p.x * 0.02f, 0f, p.z * 0.02f), 3, 1631) - 0.5f) * line * 0.35f;
        float steep = Mathf.Clamp01((slope - 44f) / 14f);
        float streak = QuestSurface.Fbm(new Vector3(p.x * 0.12f, p.y * 0.05f, p.z * 0.12f), 3, 1633);
        float bare = Mathf.Clamp01((streak - 0.56f) * 4f) * (1f - Mathf.Clamp01((p.y - ragged - 30f) / 20f));
        float band = Mathf.Abs(Mathf.Sin(p.y * 0.18f + QuestSurface.Fbm(new Vector3(p.x * 0.02f, 0f, p.z * 0.02f), 2, 1635) * 6f));
        float cliff = Mathf.Clamp01((0.22f - band) * 6f) * Mathf.Clamp01((slope - 30f) / 12f);
        float snow = Mathf.Clamp01((p.y - ragged) / 6f) * (1f - steep) * (1f - bare * 0.85f) * (1f - cliff * 0.9f);
        snow = Mathf.Max(snow, Mathf.Clamp01((p.y - ragged - 40f) / 20f) * (1f - steep * 0.5f));
        Color rock = new Color(0.05f, 0.055f, 0.068f) * (0.8f + 0.4f * QuestSurface.Noise(p * 0.08f, 1637));
        Color white = new Color(0.8f, 0.85f, 0.94f) * whiteness * (0.9f + 0.1f * QuestSurface.Noise(p * 0.05f, 1639));
        return Color.Lerp(rock, white, snow);
    }

    // The mountain behind the yard: rock like the crag's, its masses rising behind the quest's cliff (kept behind its face
    // and behind the gatehouse's road), lower than the keep, so the castle stays the picture's highest thing; the far
    // range stands behind it.
    private static readonly CragPillar[] MountainMasses =
    {
        new CragPillar(-8f, 121f, 15f, 9.5f, 45f, 2.4f, 0.1f, 1801),
        new CragPillar(14f, 124f, 9f, 8f, 30f, 2.1f, 0.14f, 1803),
    };

    /// <summary>The mountain's masses are kept behind the quest's cliff (2.5 m behind its face, above its top too) and behind the gatehouse's road.</summary>
    private static Vector3 MountainCarve(Vector3 p)
    {
        if (p.x > CliffWestX - 3f && p.x < CliffEastX + 1.5f)
        {
            float x = Mathf.Clamp(p.x, CliffWestX, CliffEastX);
            float face = ExteriorCliffZ(x, Mathf.Min(p.y, ExteriorCliffTop(x))) + 2.5f;
            if (p.z < face) p.z = face;
        }
        else if (p.x >= CliffEastX + 1.5f && p.x < L.TowerRightX1 + 8f && p.z < L.GatehouseBackZ + 4f) p.z = L.GatehouseBackZ + 4f;
        return p;
    }

    /// <summary>The mountain behind the yard (M_QCastleRock).</summary>
    private static Mesh CastleMountain()
    {
        var g = new CastleGrid();
        foreach (CragPillar k in MountainMasses) AddPillar(g, k, MountainCarve, (pos, nrm, dent) => RockColour(pos, nrm, dent, k.seed));
        return g.ToMesh("QCastleMountain", 2);
    }

    /// <summary>
    /// The far range, as seen from the title's camera: how high (degrees of elevation from the camera) its crests may rise
    /// at an azimuth relative to the camera's view: low behind the castle (under the band the title's letters fill), high
    /// toward both sides of the picture and beyond them (the dive turns).
    /// </summary>
    private static float RangeEnvelope(float rel)
    {
        float a = Mathf.Abs(rel);
        float side = Smooth(23f, 39f, a);
        float high = rel < 0f ? 8f : 8.2f;
        return Mathf.Lerp(-9f, high, side) + (a > 50f ? (a - 50f) * 0.12f : 0f);
    }

    /// <summary>
    /// The far range: a height field on rings round the title's camera (its azimuths fine across the picture, coarser
    /// beyond it), 380 to 2400 m out; ridged mountains whose crests follow RangeEnvelope, with a finer ridged layer for
    /// jagged crests. Coloured snow and rock, paler and bluer with distance (on top of the fog), the crests on the moon's
    /// side picked out brighter (a rim of moonlight on the ridges). M_QVistaRock.
    /// </summary>
    private static Mesh CastleRange()
    {
        var g = new CastleGrid();
        var rels = new List<float>();
        for (float r = -100f; r < -56f; r += 1.4f) rels.Add(r);
        for (float r = -56f; r < 56f; r += 0.46f) rels.Add(r);
        for (float r = 56f; r <= 92f; r += 1.4f) rels.Add(r);
        const int rows = 36;
        float d0 = 380f, d1 = 2400f;
        Vector3 cam = L.TitlePosition;
        int cols = rels.Count - 1;
        var p = new Vector3[cols + 1, rows + 1];
        var dist = new float[cols + 1, rows + 1];
        for (int i = 0; i <= cols; i++)
        {
            float rel = rels[i];
            float az = (L.TitleYaw + rel) * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Sin(az), 0f, Mathf.Cos(az));
            float env = RangeEnvelope(rel);
            for (int j = 0; j <= rows; j++)
            {
                float d = d0 * Mathf.Pow(d1 / d0, j / (float)rows);
                Vector3 at = new Vector3(cam.x, 0f, cam.z) + dir * d;
                float crest = cam.y + d * Mathf.Tan(env * Mathf.Deg2Rad);
                float m = RidgedField(at.x * 0.12f, at.z * 0.12f);
                float body = QuestSurface.Fbm(new Vector3(at.x * 0.0016f, 0.5f, at.z * 0.0016f), 3, 1641);
                float raw = Mathf.Clamp01(0.08f + 1.15f * Mathf.Pow(m, 1.25f) * (0.5f + 0.95f * body));
                float shape = 1.25f * Mathf.Pow(raw, 1.5f);
                float h = L.CloudDeck - 30f + (crest - L.CloudDeck + 30f) * shape;
                // A finer ridged layer: jagged crests and gullies on the high ground.
                float fine = RidgedField(at.x * 0.45f + 311f, at.z * 0.45f - 173f);
                h += (fine - 0.35f) * Mathf.Max(0f, h - L.CloudDeck) * 0.1f;
                h = Mathf.Lerp(L.CloudDeck - 72f, h, Smooth(d0, d0 + 270f, d));
                p[i, j] = new Vector3(at.x, h, at.z);
                dist[i, j] = d;
            }
        }
        // How much a point stands above its neighbours: a crest.
        var crestOf = new float[cols + 1, rows + 1];
        for (int i = 0; i <= cols; i++)
            for (int j = 0; j <= rows; j++)
            {
                float sum = 0f; int n = 0;
                if (i > 0) { sum += p[i - 1, j].y; n++; }
                if (i < cols) { sum += p[i + 1, j].y; n++; }
                if (j > 0) { sum += p[i, j - 1].y; n++; }
                if (j < rows) { sum += p[i, j + 1].y; n++; }
                crestOf[i, j] = Mathf.Clamp01((p[i, j].y - sum / Mathf.Max(1, n)) / (2f + dist[i, j] * 0.008f));
            }
        Vector3 moon = L.TitleMoonDir;
        var moonFlat = new Vector3(moon.x, 0f, moon.z).normalized;
        var haze = new Color(0.36f, 0.42f, 0.56f);
        g.Add(p, false, (i, j) => new Vector2(p[i, j].x, p[i, j].z) * 0.012f,
              (pos, nrm, i, j) =>
              {
                  Color c = SnowGround(pos, nrm, 38f + dist[i, j] * 0.004f);
                  // Moonlight on the crests turned toward the moon's side.
                  float rim = crestOf[i, j] * (0.35f + 0.65f * Mathf.Max(0f, Vector3.Dot(new Vector3(nrm.x, 0f, nrm.z).normalized, moonFlat)));
                  c += new Color(0.3f, 0.34f, 0.42f) * rim * Smooth(L.CloudDeck, L.CloudDeck + 40f, pos.y);
                  // Farther = paler and bluer.
                  c = Color.Lerp(c, haze, Smooth(450f, 2300f, dist[i, j]) * 0.6f);
                  return c;
              },
              (i, j) => Mathf.Max(Mathf.Max(p[i, j].y, p[i + 1, j].y), Mathf.Max(p[i, j + 1].y, p[i + 1, j + 1].y)) > L.CloudDeck - 16f);
        return g.ToMesh("QCastleRange");
    }

    // ================================================================== the sky

    /// <summary>
    /// The title's sky dome round its own origin (QuestSkyDome keeps it on the camera), radius L.VistaSkyRadius, facing in,
    /// from 25 degrees under the horizon to the top: M_QSky's stars tiled as the yard's dome does, the title's gradient
    /// (QuestLevelLayout.TitleSkyTint) in the vertex colours divided by the texture's mean.
    /// </summary>
    private static Mesh CastleSky()
    {
        var b = new QuestPaintBuilder();
        const int around = 72;
        float r = L.VistaSkyRadius;
        Vector3 Dir(float az, float el) => new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
        Color32 Tint(float az, float el)
        {
            Color c = L.TitleSkyTint(Dir(az, el)) / L.SkyStarTextureMean;
            return C32(c);
        }
        float[] rings = { -90f, -50f, -25f, -12f, -5f, -1.5f, 0f, 2f, 5f, 9f, 14f, 20f, 28f, 38f, 50f, 64f, 78f, 90f };
        for (int j = 0; j + 1 < rings.Length; j++)
        {
            float e0 = rings[j] * Mathf.Deg2Rad, e1 = rings[j + 1] * Mathf.Deg2Rad;
            for (int i = 0; i < around; i++)
            {
                float a0 = i * Mathf.PI * 2f / around, a1 = (i + 1) * Mathf.PI * 2f / around;
                Vector2 Uv(float a, float e) => new Vector2(a / (Mathf.PI * 2f) * 4f, (e * Mathf.Rad2Deg + 10f) / 100f * 2f);
                b.QuadFacing(Dir(a0, e0) * r, Dir(a0, e1) * r, Dir(a1, e1) * r, Dir(a1, e0) * r, -(Dir(a0, e0) + Dir(a1, e1)),
                             Uv(a0, e0), Uv(a0, e1), Uv(a1, e1), Uv(a1, e0), Tint(a0, e0), Tint(a0, e1), Tint(a1, e1), Tint(a1, e0));
            }
        }
        Mesh mesh = b.ToPaintedMesh("QCastleSky");
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (2f * r + 2f));
        return mesh;
    }
}
