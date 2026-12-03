using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Collects quads, boxes, cylinders and lathe shapes into one Mesh with several submeshes (one per material).
/// Set <see cref="Matrix"/> to place the next shapes, <see cref="Submesh"/> to choose their material slot and
/// <see cref="UvScale"/> for how many metres one texture tile covers.
/// Triangles are wound clockwise seen from outside, as Unity expects.
/// </summary>
public class ArenaMeshBuilder
{
    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Vector3> normals = new List<Vector3>();
    private readonly List<Vector2> uvs = new List<Vector2>();
    private readonly List<List<int>> triangles = new List<List<int>>();

    public Matrix4x4 Matrix = Matrix4x4.identity;
    public int Submesh;
    public float UvScale = 1f;

    public int VertexCount => vertices.Count;

    public void Place(Vector3 position, Quaternion rotation, Vector3 scale)
    {
        Matrix = Matrix4x4.TRS(position, rotation, scale);
    }

    public void Place(Vector3 position)
    {
        Matrix = Matrix4x4.Translate(position);
    }

    public void ResetPlace()
    {
        Matrix = Matrix4x4.identity;
    }

    private List<int> Triangles
    {
        get
        {
            while (triangles.Count <= Submesh) triangles.Add(new List<int>());
            return triangles[Submesh];
        }
    }

    private int Vertex(Vector3 position, Vector3 normal, Vector2 uv)
    {
        vertices.Add(Matrix.MultiplyPoint3x4(position));
        normals.Add(Matrix.MultiplyVector(normal).normalized);
        uvs.Add(uv);
        return vertices.Count - 1;
    }

    // ------------------------------------------------------------------ flat shapes

    /// <summary>
    /// A quad a-b-c-d, corners clockwise seen from the front. UVs are projected from the final (placed)
    /// positions along the face normal, so neighbouring faces of a wall share one texture scale.
    /// </summary>
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Vector3 normal = Vector3.Cross(b - a, d - a).normalized;
        int i0 = Vertex(a, normal, Vector2.zero), i1 = Vertex(b, normal, Vector2.zero);
        int i2 = Vertex(c, normal, Vector2.zero), i3 = Vertex(d, normal, Vector2.zero);
        for (int i = i0; i <= i3; i++) uvs[i] = PlanarUv(vertices[i], normals[i]);
        Triangles.AddRange(new[] { i0, i1, i2, i0, i2, i3 });
    }

    /// <summary>A quad with explicit UVs (0..1 cards, decals).</summary>
    public void QuadUv(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
    {
        Vector3 normal = Vector3.Cross(b - a, d - a).normalized;
        int i0 = Vertex(a, normal, ua), i1 = Vertex(b, normal, ub), i2 = Vertex(c, normal, uc), i3 = Vertex(d, normal, ud);
        Triangles.AddRange(new[] { i0, i1, i2, i0, i2, i3 });
    }

    private Vector2 PlanarUv(Vector3 p, Vector3 n)
    {
        float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
        Vector2 uv;
        if (ay >= ax && ay >= az) uv = new Vector2(p.x, p.z);
        else if (ax >= az) uv = new Vector2(p.z, p.y);
        else uv = new Vector2(p.x, p.y);
        return uv / UvScale;
    }

    /// <summary>An axis-aligned box (before <see cref="Matrix"/>) given by its centre and size.</summary>
    public void Box(Vector3 centre, Vector3 size, bool bottom = false)
    {
        Vector3 h = size * 0.5f;
        Vector3 p000 = centre + new Vector3(-h.x, -h.y, -h.z), p100 = centre + new Vector3(h.x, -h.y, -h.z);
        Vector3 p010 = centre + new Vector3(-h.x, h.y, -h.z), p110 = centre + new Vector3(h.x, h.y, -h.z);
        Vector3 p001 = centre + new Vector3(-h.x, -h.y, h.z), p101 = centre + new Vector3(h.x, -h.y, h.z);
        Vector3 p011 = centre + new Vector3(-h.x, h.y, h.z), p111 = centre + new Vector3(h.x, h.y, h.z);
        Quad(p000, p010, p110, p100);   // -z
        Quad(p101, p111, p011, p001);   // +z
        Quad(p001, p011, p010, p000);   // -x
        Quad(p100, p110, p111, p101);   // +x
        Quad(p010, p011, p111, p110);   // +y
        if (bottom) Quad(p001, p000, p100, p101);   // -y
    }

    /// <summary>A flat disc (or ring) facing +y at height y.</summary>
    public void Disc(float y, float outerRadius, int segments, float innerRadius = 0f)
    {
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
            var d0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0));
            var d1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
            Vector3 up = Vector3.up * y;
            int i0 = Vertex(up + d0 * innerRadius, Vector3.up, Vector2.zero);
            int i1 = Vertex(up + d0 * outerRadius, Vector3.up, Vector2.zero);
            int i2 = Vertex(up + d1 * outerRadius, Vector3.up, Vector2.zero);
            int i3 = Vertex(up + d1 * innerRadius, Vector3.up, Vector2.zero);
            for (int k = i0; k <= i3; k++) uvs[k] = PlanarUv(vertices[k], normals[k]);
            Triangles.AddRange(new[] { i0, i1, i2 });
            if (innerRadius > 0f) Triangles.AddRange(new[] { i0, i2, i3 });
        }
    }

    // ------------------------------------------------------------------ round shapes

    /// <summary>
    /// Revolves a profile around the y axis. Each profile point is (radius, height), listed bottom to top
    /// for an outside surface. smooth = one normal per profile point (round forms); otherwise every band has
    /// its own normals, which gives crisp moulding edges. facets = segments around; flat = faceted around too.
    /// </summary>
    public void Lathe(Vector2[] profile, int segments, bool smooth = false, bool flat = false)
    {
        float circumference = 0f;
        foreach (Vector2 p in profile) circumference = Mathf.Max(circumference, p.x);
        circumference *= Mathf.PI * 2f;
        float v = 0f;
        for (int band = 0; band + 1 < profile.Length; band++)
        {
            Vector2 p0 = profile[band], p1 = profile[band + 1];
            float length = Vector2.Distance(p0, p1);
            if (length < 1e-6f) continue;
            // Normal of the band in the profile plane: perpendicular to the band, pointing outward.
            Vector2 n0 = BandNormal(profile, band, smooth, true), n1 = BandNormal(profile, band, smooth, false);
            for (int s = 0; s < segments; s++)
            {
                float a0 = s * Mathf.PI * 2f / segments, a1 = (s + 1) * Mathf.PI * 2f / segments;
                float am = (a0 + a1) * 0.5f;
                Vector3 r0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0)), r1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
                Vector3 rm = new Vector3(Mathf.Sin(am), 0f, Mathf.Cos(am));
                float u0 = s / (float)segments * circumference / UvScale, u1 = (s + 1) / (float)segments * circumference / UvScale;
                int i0 = Vertex(r0 * p0.x + Vector3.up * p0.y, (flat ? rm : r0) * n0.x + Vector3.up * n0.y, new Vector2(u0, v / UvScale));
                int i1 = Vertex(r0 * p1.x + Vector3.up * p1.y, (flat ? rm : r0) * n1.x + Vector3.up * n1.y, new Vector2(u0, (v + length) / UvScale));
                int i2 = Vertex(r1 * p1.x + Vector3.up * p1.y, (flat ? rm : r1) * n1.x + Vector3.up * n1.y, new Vector2(u1, (v + length) / UvScale));
                int i3 = Vertex(r1 * p0.x + Vector3.up * p0.y, (flat ? rm : r1) * n0.x + Vector3.up * n0.y, new Vector2(u1, v / UvScale));
                // Seen from outside the angle runs to the left, so this order is clockwise.
                Triangles.AddRange(new[] { i0, i2, i1, i0, i3, i2 });
            }
            v += length;
        }
    }

    private static Vector2 BandNormal(Vector2[] profile, int band, bool smooth, bool atStart)
    {
        Vector2 Normal(int b)
        {
            Vector2 d = (profile[b + 1] - profile[b]).normalized;
            return new Vector2(d.y, -d.x);
        }
        Vector2 own = Normal(band);
        if (!smooth) return own;
        int other = atStart ? band - 1 : band + 1;
        if (other < 0 || other + 1 >= profile.Length) return own;
        if (Vector2.Distance(profile[other], profile[other + 1]) < 1e-6f) return own;
        return (own + Normal(other)).normalized;
    }

    /// <summary>A capped cylinder along +y from y0 to y1.</summary>
    public void Cylinder(float radius, float y0, float y1, int segments, bool capTop = true, bool capBottom = false)
    {
        Lathe(new[] { new Vector2(radius, y0), new Vector2(radius, y1) }, segments, true);
        if (capTop) Disc(y1, radius, segments);
        if (capBottom)
        {
            Matrix4x4 keep = Matrix;
            Matrix = keep * Matrix4x4.TRS(new Vector3(0f, y0, 0f), Quaternion.Euler(180f, 0f, 0f), Vector3.one);
            Disc(0f, radius, segments);
            Matrix = keep;
        }
    }

    /// <summary>A thin rod between two points (legs, chains, crossbars).</summary>
    public void Rod(Vector3 from, Vector3 to, float radius, int segments = 8, bool caps = true)
    {
        Matrix4x4 keep = Matrix;
        Vector3 axis = to - from;
        Matrix = keep * Matrix4x4.TRS(from, Quaternion.FromToRotation(Vector3.up, axis.normalized), Vector3.one);
        Cylinder(radius, 0f, axis.magnitude, segments, caps, caps);
        Matrix = keep;
    }

    /// <summary>A sphere (or a squashed one via <see cref="Matrix"/>) made as a lathe.</summary>
    public void Sphere(Vector3 centre, float radius, int segments = 12, int rings = 8)
    {
        var profile = new Vector2[rings + 1];
        for (int i = 0; i <= rings; i++)
        {
            float a = -Mathf.PI * 0.5f + i * Mathf.PI / rings;
            profile[i] = new Vector2(Mathf.Max(Mathf.Cos(a) * radius, 0.0005f), Mathf.Sin(a) * radius);
        }
        Matrix4x4 keep = Matrix;
        Matrix = keep * Matrix4x4.Translate(centre);
        Lathe(profile, segments, true);
        Matrix = keep;
    }

    /// <summary>A torus lying in the xz plane.</summary>
    public void Torus(float majorRadius, float tubeRadius, int segments = 32, int tubeSegments = 8)
    {
        // Counter-clockwise around the tube in the (radius, height) plane keeps the outside on the right.
        var profile = new Vector2[tubeSegments + 1];
        for (int i = 0; i <= tubeSegments; i++)
        {
            float a = i * Mathf.PI * 2f / tubeSegments;
            profile[i] = new Vector2(majorRadius + Mathf.Cos(a) * tubeRadius, Mathf.Sin(a) * tubeRadius);
        }
        Lathe(profile, segments, true);
    }

    // ------------------------------------------------------------------ output

    /// <summary>Builds the Mesh. Tangents are calculated for normal mapping.</summary>
    public Mesh ToMesh(string name, bool recalculateNormals = false)
    {
        var mesh = new Mesh { name = name };
        if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = Mathf.Max(1, triangles.Count);
        for (int i = 0; i < triangles.Count; i++) mesh.SetTriangles(triangles[i], i);
        if (recalculateNormals) mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }
}
