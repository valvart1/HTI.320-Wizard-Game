using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Meshes the effects make for themselves:
///  - Hull: a copy of some renderers' meshes prepared for the outline shader Quest/Ghost (made while the scene
///    is built, from whatever mesh the level gave the plank, and stored in the scene itself)
///  - Shard: a small crystal for the shards that circle the restored crystal (Assets/Quest/Meshes/Fx)
/// The wand's mesh is in QuestWandModel.
/// </summary>
public static class QuestFxMeshes
{
    public const string Shard = "QFxShard";

    public static string Folder => QuestPaths.Folder("Meshes", "Fx");

    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(Folder);
        ArenaEditorUtil.SaveAsset(BuildShard(), Folder + "/" + Shard + ".asset");
    }

    public static Mesh Load(string name)
    {
        return ArenaEditorUtil.Load<Mesh>(Folder + "/" + name + ".asset");
    }

    // ------------------------------------------------------------------ outline hull

    /// <summary>
    /// One mesh, around root's position and turned like root, of everything the renderers show, prepared for Quest/Ghost:
    ///  - vertices at the same place are merged, so the surface cannot tear open at hard edges when it is blown up
    ///  - open borders are closed with a flat cap (a box without a bottom would lose its outline from below)
    ///  - the second uv set holds each vertex's mitre: the direction and distance to move so that every face
    ///    around it shifts outward by one unit (at a box corner that is the diagonal, 1.7 long)
    /// </summary>
    public static Mesh Hull(string name, Transform root, Renderer[] visuals)
    {
        // ---- collect and merge
        var points = new List<Vector3>();
        var triangles = new List<int>();
        var merged = new Dictionary<Vector3Int, int>();
        foreach (Renderer visual in visuals)
        {
            var filter = visual != null ? visual.GetComponent<MeshFilter>() : null;
            if (filter == null || filter.sharedMesh == null) continue;
            Mesh source = filter.sharedMesh;
            // Into root's position and rotation but not its scale: the hull is in metres, whatever scale root has.
            Matrix4x4 toRoot = Matrix4x4.TRS(root.position, root.rotation, Vector3.one).inverse * visual.transform.localToWorldMatrix;
            Vector3[] vertices = source.vertices;
            var index = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = toRoot.MultiplyPoint3x4(vertices[i]);
                var key = Vector3Int.RoundToInt(p * 2000f);        // half a millimetre
                if (!merged.TryGetValue(key, out index[i]))
                {
                    index[i] = points.Count;
                    merged.Add(key, index[i]);
                    points.Add(p);
                }
            }
            for (int s = 0; s < source.subMeshCount; s++)
            {
                int[] t = source.GetTriangles(s);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    int a = index[t[i]], b = index[t[i + 1]], c = index[t[i + 2]];
                    if (a != b && b != c && c != a) triangles.AddRange(new[] { a, b, c });
                }
            }
        }
        if (triangles.Count == 0) throw new System.InvalidOperationException("[QuestFxMeshes] " + name + ": the renderers have no mesh to take a hull from");
        CloseBorders(points, triangles);

        // ---- the mitre of every vertex, from the directions of the faces around it
        var faces = new List<Vector3>[points.Count];
        for (int i = 0; i + 2 < triangles.Count; i += 3)
        {
            Vector3 normal = Vector3.Cross(points[triangles[i + 1]] - points[triangles[i]], points[triangles[i + 2]] - points[triangles[i]]);
            if (normal.sqrMagnitude < 1e-12f) continue;
            normal.Normalize();
            for (int k = 0; k < 3; k++)
            {
                int v = triangles[i + k];
                if (faces[v] == null) faces[v] = new List<Vector3>();
                // Triangles of one flat face count once.
                if (!faces[v].Exists(n => Vector3.Dot(n, normal) > 0.99f)) faces[v].Add(normal);
            }
        }
        var mitres = new List<Vector3>(points.Count);
        var normals = new List<Vector3>(points.Count);
        for (int i = 0; i < points.Count; i++)
        {
            Vector3 mitre = faces[i] != null ? Mitre(faces[i]) : Vector3.zero;
            mitres.Add(mitre);
            normals.Add(mitre.sqrMagnitude > 1e-8f ? mitre.normalized : Vector3.up);
        }

        var mesh = new Mesh { name = name };
        if (points.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(points);
        mesh.SetNormals(normals);
        mesh.SetUVs(1, mitres);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        // The shader blows the hull up: keep it from being culled at the screen's edge.
        Bounds bounds = mesh.bounds;
        bounds.Expand(0.6f);
        mesh.bounds = bounds;
        return mesh;
    }

    /// <summary>
    /// The shortest vector m with m . n = 1 for every face direction n (least squares): moving the vertex by
    /// m x width shifts each of its faces outward by exactly that width.
    /// </summary>
    private static Vector3 Mitre(List<Vector3> faces)
    {
        // Solve (sum of n n^T + a little) m = sum of n. The little keeps flat and nearly flat cases solvable.
        Matrix4x4 a = Matrix4x4.zero;
        Vector3 b = Vector3.zero;
        foreach (Vector3 n in faces)
        {
            for (int row = 0; row < 3; row++)
                for (int column = 0; column < 3; column++) a[row, column] += n[row] * n[column];
            b += n;
        }
        for (int k = 0; k < 3; k++) a[k, k] += 0.02f;
        a[3, 3] = 1f;
        Vector3 mitre = a.inverse.MultiplyVector(b);
        return Vector3.ClampMagnitude(mitre, 2.2f);       // very sharp spikes would shoot far out
    }

    /// <summary>Closes every open border (edges with a face on one side only) with a fan of triangles around its middle.</summary>
    private static void CloseBorders(List<Vector3> points, List<int> triangles)
    {
        var edges = new HashSet<(int, int)>();
        for (int i = 0; i + 2 < triangles.Count; i += 3)
            for (int k = 0; k < 3; k++) edges.Add((triangles[i + k], triangles[i + (k + 1) % 3]));
        // A border edge a -> b has no partner b -> a. Follow them from vertex to vertex.
        var next = new Dictionary<int, int>();
        foreach ((int a, int b) in edges)
            if (!edges.Contains((b, a))) next[a] = b;

        var done = new HashSet<int>();
        foreach (int start in new List<int>(next.Keys))
        {
            if (done.Contains(start)) continue;
            var loop = new List<int>();
            int at = start;
            while (next.TryGetValue(at, out int to) && done.Add(at) && loop.Count < 4096)
            {
                loop.Add(at);
                at = to;
            }
            if (at != start || loop.Count < 3) continue;        // not a simple closed border: leave it open

            Vector3 middle = Vector3.zero;
            foreach (int v in loop) middle += points[v];
            int centre = points.Count;
            points.Add(middle / loop.Count);
            // The cap's triangles run against the border's direction, so they face outward like their neighbours.
            for (int i = 0; i < loop.Count; i++) triangles.AddRange(new[] { centre, loop[(i + 1) % loop.Count], loop[i] });
        }
    }

    // ------------------------------------------------------------------ crystal shard

    /// <summary>
    /// A small six-sided crystal, 0.22 m long, pointed at both ends, standing along y. Every facet has its own
    /// random number in vertex colour r: Quest/Crystal lets the facets sparkle one by one with it.
    /// </summary>
    private static Mesh BuildShard()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.2f };
        b.Lathe(new[]
        {
            new Vector2(0.0008f, -0.09f), new Vector2(0.038f, -0.035f), new Vector2(0.045f, 0.03f), new Vector2(0.0008f, 0.13f),
        }, 6, false, true);
        Mesh mesh = b.ToMesh(Shard);
        // The builder makes four vertices per facet, in order.
        var colors = new Color[mesh.vertexCount];
        for (int i = 0; i < colors.Length; i++) colors[i] = new Color(ArenaRaster.Hash(i / 4, 3, 11), 1f, 1f, 1f);
        mesh.colors = colors;
        return mesh;
    }
}
