using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds smooth, curved surfaces (cave rock, vaults, the dome) as grids of shared vertices, so Unity can
/// average the normals. ArenaMeshBuilder gives every quad its own flat normal, which is right for cut stone
/// but wrong for rock. Also holds the 3D noise that shapes the rock. Each vertex can be given a colour
/// (Paint): the rock's shader darkens the rock with it, in creases and down in the pit.
/// </summary>
public class QuestSurface
{
    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Vector2> uvs = new List<Vector2>();
    private readonly List<int> triangles = new List<int>();
    private readonly List<Color32> colors = new List<Color32>();

    /// <summary>Metres one texture tile covers (used by the Grid overload that maps the texture by itself).</summary>
    public float UvScale = 2.7f;

    /// <summary>
    /// The vertex colour of a point of the surface, for the shader Quest/Surface: rgb tints the rock, a is
    /// ambient occlusion (see QuestMeshKit.Tone). Null = white: no tint, fully open.
    /// </summary>
    public Func<Vector3, Color32> Paint;

    /// <summary>
    /// Adds a grid of nu x nv cells. point(u, v) gives the position for u, v in 0..1. Seen from the front, u
    /// runs to the right and v up (the front looks along cross(v direction, u direction)). skip(centre) may
    /// leave cells out (doorways). The texture follows the surface: u and v measured in metres along it.
    /// </summary>
    public void Grid(int nu, int nv, Func<float, float, Vector3> point, Func<Vector3, bool> skip = null)
    {
        int first = vertices.Count;
        var grid = new Vector3[nu + 1, nv + 1];
        for (int j = 0; j <= nv; j++)
            for (int i = 0; i <= nu; i++)
                grid[i, j] = point(i / (float)nu, j / (float)nv);

        // Texture coordinates from distances along the middle row and the middle column, so the texture is
        // not stretched where the surface bulges.
        var along = new float[nu + 1];
        var up = new float[nv + 1];
        for (int i = 1; i <= nu; i++) along[i] = along[i - 1] + Vector3.Distance(grid[i, nv / 2], grid[i - 1, nv / 2]);
        for (int j = 1; j <= nv; j++) up[j] = up[j - 1] + Vector3.Distance(grid[nu / 2, j], grid[nu / 2, j - 1]);

        for (int j = 0; j <= nv; j++)
            for (int i = 0; i <= nu; i++)
            {
                vertices.Add(grid[i, j]);
                uvs.Add(new Vector2(along[i], up[j]) / UvScale);
                colors.Add(Paint != null ? Paint(grid[i, j]) : new Color32(255, 255, 255, 255));
            }
        int row = nu + 1;
        for (int j = 0; j < nv; j++)
            for (int i = 0; i < nu; i++)
            {
                if (skip != null && skip((grid[i, j] + grid[i + 1, j] + grid[i, j + 1] + grid[i + 1, j + 1]) * 0.25f)) continue;
                int a = first + j * row + i, b = a + row, c = b + 1, d = a + 1;
                triangles.AddRange(new[] { a, b, c, a, c, d });
            }
    }

    /// <summary>A flat-topped grid whose texture is laid out from above (floors): uv = (x, z) / UvScale.</summary>
    public void GridFromAbove(int nu, int nv, Func<float, float, Vector3> point)
    {
        int first = vertices.Count;
        Grid(nu, nv, point);
        for (int i = first; i < vertices.Count; i++) uvs[i] = new Vector2(vertices[i].x, vertices[i].z) / UvScale;
    }

    public Mesh ToMesh(string name)
    {
        var mesh = new Mesh { name = name };
        if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    // ------------------------------------------------------------------ noise

    private static float Hash(int x, int y, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177 + seed * 362437);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0x1000000;
        }
    }

    /// <summary>Smooth value noise 0..1 of a point in space (features about one unit across).</summary>
    public static float Noise(Vector3 p, int seed = 0)
    {
        int x0 = Mathf.FloorToInt(p.x), y0 = Mathf.FloorToInt(p.y), z0 = Mathf.FloorToInt(p.z);
        float fx = p.x - x0, fy = p.y - y0, fz = p.z - z0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        fz = fz * fz * (3f - 2f * fz);
        float Layer(int z)
        {
            float a = Hash(x0, y0, z, seed), b = Hash(x0 + 1, y0, z, seed);
            float c = Hash(x0, y0 + 1, z, seed), d = Hash(x0 + 1, y0 + 1, z, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }
        return Mathf.Lerp(Layer(z0), Layer(z0 + 1), fz);
    }

    /// <summary>Fractal noise 0..1: 'octaves' layers of Noise, each twice as fine and half as strong.</summary>
    public static float Fbm(Vector3 p, int octaves, int seed = 0)
    {
        float sum = 0f, amplitude = 0.5f, total = 0f;
        for (int o = 0; o < octaves; o++)
        {
            sum += Noise(p, seed + o * 17) * amplitude;
            total += amplitude;
            amplitude *= 0.5f;
            p *= 2f;
        }
        return sum / total;
    }

    // ------------------------------------------------------------------ a room's outline

    /// <summary>A point of a closed outline in the floor plane, with the direction that points out of the room.</summary>
    public struct LoopPoint
    {
        public Vector3 position;
        public Vector3 outward;
    }

    /// <summary>
    /// A rectangle with rounded corners in the xz plane, walked clockwise seen from above (so a wall built on
    /// it faces the inside): s = 0 is the left end of the far side (+z), then along the far side to the
    /// right, down the right side, back along the near side and up the left side to s = 1.
    /// </summary>
    public static LoopPoint RoundedRectangle(Vector3 centre, float halfX, float halfZ, float radius, float s)
    {
        float straightX = 2f * (halfX - radius), straightZ = 2f * (halfZ - radius), arc = Mathf.PI * radius * 0.5f;
        float d = Mathf.Repeat(s, 1f) * (2f * straightX + 2f * straightZ + 4f * arc);

        // Corner centres: far right, near right, near left, far left; each arc starts at 'startAngle'
        // (0 = pointing +z, 90 = pointing +x).
        Vector3[] corners =
        {
            centre + new Vector3(halfX - radius, 0f, halfZ - radius), centre + new Vector3(halfX - radius, 0f, -(halfZ - radius)),
            centre + new Vector3(-(halfX - radius), 0f, -(halfZ - radius)), centre + new Vector3(-(halfX - radius), 0f, halfZ - radius),
        };
        Vector3[] straightStart =
        {
            centre + new Vector3(-(halfX - radius), 0f, halfZ), centre + new Vector3(halfX, 0f, halfZ - radius),
            centre + new Vector3(halfX - radius, 0f, -halfZ), centre + new Vector3(-halfX, 0f, -(halfZ - radius)),
        };
        Vector3[] straightDirection = { Vector3.right, Vector3.back, Vector3.left, Vector3.forward };
        Vector3[] straightOutward = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        float[] straightLength = { straightX, straightZ, straightX, straightZ };

        for (int side = 0; side < 4; side++)
        {
            if (d <= straightLength[side])
                return new LoopPoint { position = straightStart[side] + straightDirection[side] * d, outward = straightOutward[side] };
            d -= straightLength[side];
            if (d <= arc)
            {
                float angle = (side * 90f + d / arc * 90f) * Mathf.Deg2Rad;
                var outward = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                return new LoopPoint { position = corners[side] + outward * radius, outward = outward };
            }
            d -= arc;
        }
        return new LoopPoint { position = straightStart[0], outward = straightOutward[0] };
    }
}
