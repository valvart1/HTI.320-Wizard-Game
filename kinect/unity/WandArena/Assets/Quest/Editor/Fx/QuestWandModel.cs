using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;

/// <summary>
/// The quest's wand: tapered dark wood with a spiral groove, brass bands engraved with runes, a brass pommel,
/// and a quartz point held by a three-pronged brass claw. It replaces the mesh of the arena's WandModel in the
/// quest scene and keeps what WandRig and WandTip rely on: 0.45 m long, the tip at the origin, the handle
/// toward -z, and the submeshes in the order wood, quartz, brass.
///   Assets()  makes the mesh (Assets/Quest/Meshes/Fx/QFxWand) and the two materials
///   Apply(q)  puts them on the scene's wand and gives its tip the star-shaped flare
/// </summary>
public static class QuestWandModel
{
    public const string MeshName = "QFxWand";
    public const string Wood = "M_QFxWandWood", Brass = "M_QFxWandBrass", TipFlare = "M_QFxTipFlare";

    private const float Length = 0.45f;
    private const float GroovePitch = 0.06f;        // metres along the wand for one turn of the groove
    private const int Wooden = 0, Quartz = 1, Metal = 2;
    private const float KeyLight = 1.1f, RimLight = 2.0f;     // the arena's are 0.8 and 1.6

    public static void Assets()
    {
        ArenaEditorUtil.EnsureFolder(QuestFxMeshes.Folder);
        ArenaEditorUtil.SaveAsset(BuildMesh(), QuestFxMeshes.Folder + "/" + MeshName + ".asset");

        Material wood = Lit(Wood, QuestFxTextures.WandWood, 0f, 0.5f);
        // Not a full metal: a mirror shows only its surroundings, and those are dark here. This keeps some of the
        // brass's own colour under any light and gives the wand's lights a broad highlight.
        Material brass = Lit(Brass, QuestFxTextures.WandBrass, 0.65f, 0.6f);
        EditorUtility.SetDirty(wood);
        EditorUtility.SetDirty(brass);
    }

    public static void Apply(QuestBuildContext q)
    {
        Transform model = q.arena.wandRig.wandModel;
        model.GetComponent<MeshFilter>().sharedMesh = QuestFxMeshes.Load(MeshName);
        // Slot 1 stays the arena's quartz: WandTip animates that material's emission.
        model.GetComponent<MeshRenderer>().sharedMaterials = new[]
        {
            QuestFxAssets.Load(Wood), ArenaSceneBuilder.Mat("M_Quartz"), QuestFxAssets.Load(Brass),
        };

        // The tip's glow: a small star with a short streak instead of a round blob.
        WandTip tip = q.arena.wandTip;
        tip.halo.sharedMaterial = QuestFxAssets.Load(TipFlare);
        tip.haloSize = 0.16f;
        tip.streakSize = new Vector2(0.17f, 0.012f);

        // The arena hangs two small lights beside the camera that reach only the wand. The temple is far darker
        // than the arena where the player stands, so here they carry the wand alone: a little stronger.
        foreach (Light light in q.arena.mainCamera.GetComponentsInChildren<Light>(true))
        {
            if (light.name == "WandKeyLight") light.intensity = KeyLight;
            else if (light.name == "WandRimLight") light.intensity = RimLight;
        }
    }

    private static Material Lit(string name, string texture, float metallic, float smoothness)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        material = ArenaEditorUtil.SaveAsset(material, QuestFxAssets.MaterialFolder + "/" + name + ".mat");
        material.SetTexture("_BaseMap", QuestFxTextures.Load(texture));
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        return material;
    }

    // ------------------------------------------------------------------ the mesh

    /// <summary>
    /// Built standing along y, the pommel at y = -0.45 and the tip at y = 0, then laid down so the tip points
    /// along +z. Every part is a surface over two parameters (around, along); see Surface.
    /// </summary>
    private static Mesh BuildMesh()
    {
        var parts = new Parts();
        const float turn = Mathf.PI * 2f;

        // ---- the wood: one surface from the pommel to the claw, thick at the grip, thin at the tip. A groove with
        //      two starts winds around it (a barley twist), deep on the grip and fading out toward the tip.
        //      The grid of the surface is twisted along with the groove: the groove's edges then lie exactly on
        //      the grid's columns (3 of every 7), and a few columns are enough to cut it cleanly.
        Vector2[] wood =
        {
            new Vector2(0.0100f, -0.440f), new Vector2(0.0138f, -0.425f), new Vector2(0.0152f, -0.385f), new Vector2(0.0140f, -0.335f),
            new Vector2(0.0118f, -0.300f), new Vector2(0.0106f, -0.240f), new Vector2(0.0090f, -0.150f), new Vector2(0.0072f, -0.045f),
        };
        float Height(float along) => Mathf.Lerp(wood[0].y, wood[wood.Length - 1].y, along);
        parts.Surface(Wooden, 14, 56, (around, along) =>
        {
            float y = Height(along);
            float depth = Mathf.Lerp(0.0024f, 0.0007f, Mathf.InverseLerp(-0.40f, -0.06f, y)) * QuestFxTextures.Ramp(-0.44f, -0.425f, y);
            float phase = Mathf.Repeat(around * 2f, 1f) / QuestFxTextures.GrooveWidth;       // 0..1 across the groove
            float groove = phase < 1f ? 0.5f - 0.5f * Mathf.Cos(phase * turn) : 0f;
            return Ring(Radius(wood, y) - depth * groove, y, around - (y + Length) / (2f * GroovePitch));
        }, (around, along) => new Vector2(around * 2f - (Height(along) + Length) / GroovePitch, (Height(along) + Length) / GroovePitch));

        // ---- brass: the pommel with a small finial, the wide rune band above the grip with a rim on each side,
        //      a thin ring half-way, and the collar of the claw
        parts.Surface(Metal, 14, 8, (around, along) =>
        {
            float a = Mathf.Lerp(-0.5f, 0.5f, along) * Mathf.PI;
            return Ring(Mathf.Max(Mathf.Cos(a) * 0.0168f, 0.0004f), -0.447f + Mathf.Sin(a) * 0.0135f, around);
        }, PlainBrass);
        parts.Surface(Metal, 10, 4, (around, along) =>
        {
            float a = Mathf.Lerp(-0.5f, 0.5f, along) * Mathf.PI;
            return Ring(Mathf.Max(Mathf.Cos(a) * 0.0058f, 0.0004f), -0.4625f + Mathf.Sin(a) * 0.005f, around);
        }, PlainBrass);
        Band(parts, -0.300f, 0.0165f, 0.0128f, true);
        Rim(parts, -0.3095f, 0.0136f, 0.0026f);
        Rim(parts, -0.2905f, 0.0136f, 0.0026f);
        Rim(parts, -0.432f, 0.0152f, 0.0026f);
        Band(parts, -0.170f, 0.0070f, 0.0101f, true);
        Rim(parts, -0.1745f, 0.0106f, 0.0016f);
        Rim(parts, -0.1655f, 0.0106f, 0.0016f);
        Band(parts, -0.041f, 0.0090f, 0.0080f, false);
        Rim(parts, -0.0365f, 0.0084f, 0.0016f);

        // ---- the claw: three prongs that leave the collar, swell around the quartz and close in below its point
        for (int k = 0; k < 3; k++)
        {
            float angle = (k + 0.5f) * turn / 3f;
            var outward = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            var sideways = new Vector3(outward.z, 0f, -outward.x);
            Vector3 p0 = outward * 0.0074f + Vector3.up * -0.040f, p1 = outward * 0.0150f + Vector3.up * -0.024f, p2 = outward * 0.0062f + Vector3.up * -0.0075f;
            parts.Surface(Metal, 5, 7, (around, along) =>
            {
                Vector3 centre = Bezier(p0, p1, p2, along);
                Vector3 tangent = (Bezier(p0, p1, p2, along + 0.01f) - Bezier(p0, p1, p2, along - 0.01f)).normalized;
                Vector3 across = Vector3.Cross(sideways, tangent);
                float thickness = Mathf.Lerp(0.0019f, 0.0009f, along);
                float a = around * turn;
                return centre + (across * Mathf.Cos(a) + sideways * Mathf.Sin(a)) * thickness;
            }, PlainBrass, along => Bezier(p0, p1, p2, along));
        }

        // ---- the quartz: a six-sided point with flat facets
        parts.Facets(Quartz, new[]
        {
            new Vector2(0.0050f, -0.038f), new Vector2(0.0092f, -0.025f), new Vector2(0.0080f, -0.011f), new Vector2(0.0004f, 0f),
        }, 6);

        return parts.ToMesh(MeshName, Quaternion.Euler(90f, 0f, 0f));
    }

    private static Vector3 Ring(float radius, float y, float around)
    {
        float a = around * Mathf.PI * 2f;
        return new Vector3(Mathf.Sin(a) * radius, y, Mathf.Cos(a) * radius);
    }

    private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t)
    {
        return (1f - t) * (1f - t) * a + 2f * (1f - t) * t * b + t * t * c;
    }

    /// <summary>The radius of a profile (radius, height) at height y, straight lines between its points.</summary>
    private static float Radius(Vector2[] profile, float y)
    {
        for (int i = 0; i + 1 < profile.Length; i++)
            if (y <= profile[i + 1].y) return Mathf.Lerp(profile[i].x, profile[i + 1].x, Mathf.InverseLerp(profile[i].y, profile[i + 1].y, y));
        return profile[profile.Length - 1].x;
    }

    // The lower half of the brass texture is plain metal.
    private static Vector2 PlainBrass(float around, float along)
    {
        return new Vector2(around * 2f, 0.08f + 0.34f * along);
    }

    /// <summary>A brass sleeve around the wand, 'height' long and centred at y. With runes its uvs take the texture's rune band once around.</summary>
    private static void Band(Parts parts, float y, float height, float radius, bool runes)
    {
        parts.Surface(Metal, 16, 1, (around, along) => Ring(radius, y + (along - 0.5f) * height, around),
                      (around, along) => runes ? new Vector2(around, 0.53f + 0.44f * along) : PlainBrass(around, along));
    }

    /// <summary>A rounded brass ring (half a torus) around the wand at height y.</summary>
    private static void Rim(Parts parts, float y, float radius, float thickness)
    {
        parts.Surface(Metal, 12, 3, (around, along) =>
        {
            float a = Mathf.Lerp(-0.5f, 0.5f, along) * Mathf.PI;
            return Ring(radius - thickness + Mathf.Cos(a) * thickness, y + Mathf.Sin(a) * thickness, around);
        }, PlainBrass);
    }

    /// <summary>Collects the vertices of the wand's three submeshes.</summary>
    private sealed class Parts
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int>[] triangles = { new List<int>(), new List<int>(), new List<int>() };

        /// <summary>
        /// A smooth surface position(around, along), both 0..1, as a grid of columns x rows quads. 'around' closes
        /// on itself. Normals come from the surface's slope, so grooves and bulges shade correctly. The surface
        /// must wrap around the y axis, or around the line 'middle' gives (a point for each 'along'): that tells
        /// inside from outside.
        /// </summary>
        public void Surface(int submesh, int columns, int rows, Func<float, float, Vector3> position, Func<float, float, Vector2> uv,
                            Func<float, Vector3> middle = null)
        {
            const float e = 0.002f;
            int first = vertices.Count;
            for (int row = 0; row <= rows; row++)
                for (int column = 0; column <= columns; column++)
                {
                    float around = column / (float)columns, along = row / (float)rows;
                    Vector3 p = position(around, along);
                    Vector3 normal = Unit(Vector3.Cross(position(around + e, along) - position(around - e, along),
                                                        position(around, Mathf.Min(along + e, 1f)) - position(around, Mathf.Max(along - e, 0f))));
                    // Outward = away from the middle line (matters where the slope alone is ambiguous).
                    Vector3 centre = middle != null ? middle(along) : new Vector3(0f, p.y, 0f);
                    if (Vector3.Dot(normal, p - centre) < 0f) normal = -normal;
                    vertices.Add(p);
                    normals.Add(normal);
                    uvs.Add(uv(around, along));
                }
            // Which way round the triangles go is decided once, from a quad in the middle of the surface.
            int stride = columns + 1;
            int probe = first + (rows / 2) * stride + columns / 4;
            Vector3 facing = Vector3.Cross(vertices[probe + stride] - vertices[probe], vertices[probe + 1] - vertices[probe]);
            bool flip = Vector3.Dot(facing, normals[probe]) < 0f;
            for (int row = 0; row < rows; row++)
                for (int column = 0; column < columns; column++)
                {
                    int i0 = first + row * stride + column, i1 = i0 + stride, i2 = i1 + 1, i3 = i0 + 1;
                    if (flip) triangles[submesh].AddRange(new[] { i0, i2, i1, i0, i3, i2 });
                    else triangles[submesh].AddRange(new[] { i0, i1, i2, i0, i2, i3 });
                }
        }

        /// <summary>A profile (radius, height; bottom to top) turned around y with 'sides' flat faces: a cut gem.</summary>
        public void Facets(int submesh, Vector2[] profile, int sides)
        {
            for (int band = 0; band + 1 < profile.Length; band++)
                for (int side = 0; side < sides; side++)
                {
                    float a0 = side / (float)sides, a1 = (side + 1) / (float)sides;
                    Vector3 p0 = Ring(profile[band].x, profile[band].y, a0), p1 = Ring(profile[band + 1].x, profile[band + 1].y, a0);
                    Vector3 p2 = Ring(profile[band + 1].x, profile[band + 1].y, a1), p3 = Ring(profile[band].x, profile[band].y, a1);
                    Vector3 normal = Unit(Vector3.Cross(p1 - p0, p3 - p0));
                    bool flip = Vector3.Dot(normal, (p0 + p2) * 0.5f - new Vector3(0f, (p0.y + p2.y) * 0.5f, 0f)) < 0f;
                    if (flip) normal = -normal;
                    int i0 = vertices.Count;
                    foreach (Vector3 p in new[] { p0, p1, p2, p3 })
                    {
                        vertices.Add(p);
                        normals.Add(normal);
                        uvs.Add(Vector2.zero);
                    }
                    if (flip) triangles[submesh].AddRange(new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
                    else triangles[submesh].AddRange(new[] { i0, i0 + 1, i0 + 2, i0, i0 + 2, i0 + 3 });
                }
        }

        /// <summary>
        /// v with length 1. Not Vector3.normalized: that returns zero for anything shorter than 0.00001, and the
        /// wand is so thin that the cross products above are shorter than that (a zero normal renders black).
        /// </summary>
        private static Vector3 Unit(Vector3 v)
        {
            float length = v.magnitude;
            return length > 1e-18f ? v / length : Vector3.up;
        }

        public Mesh ToMesh(string name, Quaternion rotation)
        {
            for (int i = 0; i < vertices.Count; i++)
            {
                vertices[i] = rotation * vertices[i];
                normals[i] = rotation * normals[i];
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = triangles.Length;
            for (int i = 0; i < triangles.Length; i++) mesh.SetTriangles(triangles[i], i);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            int count = 0;
            foreach (List<int> list in triangles) count += list.Count / 3;
            Debug.Log("[QuestWandModel] " + name + ": " + vertices.Count + " vertices, " + count + " triangles");
            return mesh;
        }
    }
}
