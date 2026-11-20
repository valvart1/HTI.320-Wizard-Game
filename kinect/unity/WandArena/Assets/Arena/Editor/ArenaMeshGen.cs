using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Step 3 of the build: every procedural mesh, saved under Assets/Arena/Meshes.
/// Menu "Wand Arena/3 Generate Meshes" or -executeMethod ArenaMeshGen.Run.
/// Submesh order of each mesh = material order the scene builder assigns (see the comments at each mesh).
/// </summary>
public static class ArenaMeshGen
{
    public const string Folder = ArenaEditorUtil.Root + "/Meshes";

    /// <summary>Depth slices of the light-shaft mesh, and the span of the nave they cover (z, metres).</summary>
    public const int ShaftSlices = 24;
    public const float ShaftNearZ = 4f, ShaftFarZ = 19.5f;

    [MenuItem("Wand Arena/3 Generate Meshes")]
    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(Folder);
        Save(Quad());
        Save(FloorQuad());
        Save(Floor());
        Save(Walls());
        Save(Piers());
        Save(Arcade());
        Save(EndWall());
        Save(WindowCard());
        Save(Moonwell());
        Save(BrassRing());
        Save(Steps());
        Save(DummyKnight());
        Save(DummyScarecrow());
        Save(Plinth());
        Save(Brazier());
        Save(CandleWax());
        Save(Flames());
        Save(CandleRing());
        Save(Sconces());
        Save(Lectern());
        Save(Wand());
        Save(Dome());
        Save(LightShafts(ShaftSlices));
        Save(LightShafts(ShaftSlices / 2));     // for the quality ladder
        Save(Debris());
        for (int i = 0; i < 4; i++) Save(GlyphQuad(i));
        AssetDatabase.SaveAssets();
        Debug.Log("[ArenaMeshGen] Generated the meshes in " + Folder);
    }

    public static Mesh Load(string name)
    {
        return ArenaEditorUtil.Load<Mesh>(Folder + "/" + name + ".asset");
    }

    private static void Save(Mesh mesh)
    {
        ArenaEditorUtil.SaveAsset(mesh, Folder + "/" + mesh.name + ".asset");
    }

    // ------------------------------------------------------------------ cards

    /// <summary>Unit quad in the xy plane, centred, facing -z, uv 0..1 (glow cards, glyphs).</summary>
    private static Mesh Quad()
    {
        var b = new ArenaMeshBuilder();
        b.QuadUv(new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                 new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f));
        return b.ToMesh("Quad");
    }

    /// <summary>Unit quad lying on the floor (xz plane), facing up, uv 0..1 (rings, scorches, blob shadows).</summary>
    private static Mesh FloorQuad()
    {
        var b = new ArenaMeshBuilder();
        b.QuadUv(new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f),
                 new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f));
        return b.ToMesh("FloorQuad");
    }

    /// <summary>A unit quad lying flat (like FloorQuad) whose uvs select one cell of the 4x4 rune atlas.</summary>
    private static Mesh GlyphQuad(int cell)
    {
        var b = new ArenaMeshBuilder();
        float u = (cell % 4) * 0.25f, v = (cell / 4) * 0.25f;
        b.QuadUv(new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f),
                 new Vector2(u, v), new Vector2(u, v + 0.25f), new Vector2(u + 0.25f, v + 0.25f), new Vector2(u + 0.25f, v));
        return b.ToMesh("GlyphQuad" + cell);
    }

    // ------------------------------------------------------------------ architecture

    private static Mesh Floor()
    {
        var b = new ArenaMeshBuilder { UvScale = 3.45f };
        float w = ArenaLayout.HalfWidth;
        for (float z = ArenaLayout.BackZ; z < ArenaLayout.EndZ; z += 4f)
            for (float x = -w; x < w; x += 4f)
                b.Quad(new Vector3(x, 0f, z), new Vector3(x, 0f, z + 4f), new Vector3(x + 4f, 0f, z + 4f), new Vector3(x + 4f, 0f, z));
        return b.ToMesh("Floor");
    }

    /// <summary>Side walls, back wall and ceiling (all facing inward).</summary>
    private static Mesh Walls()
    {
        var b = new ArenaMeshBuilder { UvScale = 3f };
        float w = ArenaLayout.HalfWidth, z0 = ArenaLayout.BackZ, z1 = ArenaLayout.EndZ, h = ArenaLayout.Height;
        b.Quad(new Vector3(-w, 0f, z0), new Vector3(-w, h, z0), new Vector3(-w, h, z1), new Vector3(-w, 0f, z1));   // left, faces +x
        b.Quad(new Vector3(w, 0f, z1), new Vector3(w, h, z1), new Vector3(w, h, z0), new Vector3(w, 0f, z0));       // right, faces -x
        b.Quad(new Vector3(w, 0f, z0), new Vector3(w, h, z0), new Vector3(-w, h, z0), new Vector3(-w, 0f, z0));     // back, faces +z
        b.Quad(new Vector3(-w, h, z0), new Vector3(w, h, z0), new Vector3(w, h, z1), new Vector3(-w, h, z1));       // ceiling, faces -y
        return b.ToMesh("Walls");
    }

    /// <summary>The six clustered piers: plinth, base moulding, core with four colonnettes, capital.</summary>
    private static Mesh Piers()
    {
        var b = new ArenaMeshBuilder { UvScale = 2.2f };
        foreach (float z in ArenaLayout.PierZ)
            for (int side = -1; side <= 1; side += 2)
            {
                b.Place(new Vector3(side * ArenaLayout.PierX, 0f, z));
                b.Box(new Vector3(0f, 0.225f, 0f), new Vector3(1.2f, 0.45f, 1.2f));
                // Base moulding, shaft and capital as one lathe profile (radius, height).
                b.Lathe(new[]
                {
                    new Vector2(0.52f, 0.45f), new Vector2(0.52f, 0.53f), new Vector2(0.47f, 0.60f), new Vector2(0.47f, 0.66f),
                    new Vector2(0.33f, 0.74f), new Vector2(0.31f, 5.92f), new Vector2(0.36f, 5.98f), new Vector2(0.36f, 6.04f),
                    new Vector2(0.44f, 6.12f), new Vector2(0.62f, 6.34f),
                }, 18);
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                    Matrix4x4 keep = b.Matrix;
                    b.Matrix = keep * Matrix4x4.Translate(new Vector3(Mathf.Sin(a) * 0.33f, 0f, Mathf.Cos(a) * 0.33f));
                    b.Lathe(new[] { new Vector2(0.15f, 0.66f), new Vector2(0.12f, 0.72f), new Vector2(0.12f, 5.94f), new Vector2(0.16f, 6.02f), new Vector2(0.16f, 6.1f) }, 10);
                    b.Matrix = keep;
                }
                b.Box(new Vector3(0f, 6.42f, 0f), new Vector3(1.34f, 0.16f, 1.34f), true);
            }
        return b.ToMesh("Piers");
    }

    /// <summary>
    /// The arcade walls above the piers (pointed arches along the nave) and the transverse arch at the last
    /// pier pair. Mostly above the frame; it closes the room for the reflection and the upper corners.
    /// </summary>
    private static Mesh Arcade()
    {
        var b = new ArenaMeshBuilder { UvScale = 2.2f };
        const float spring = 6.5f, top = ArenaLayout.Height, thickness = 0.8f;
        float[] zs = { ArenaLayout.BackZ, ArenaLayout.PierZ[0], ArenaLayout.PierZ[1], ArenaLayout.PierZ[2] };
        for (int side = -1; side <= 1; side += 2)
        {
            float face = side * (ArenaLayout.PierX - thickness * 0.5f);     // the face toward the nave
            float back = side * (ArenaLayout.PierX + thickness * 0.5f);
            for (int bay = 0; bay + 1 < zs.Length; bay++)
            {
                float za = zs[bay] + 0.5f, zb = zs[bay + 1] - 0.5f;
                List<Vector2> arch = PointedArch(za, zb, spring, 9.2f, 12);
                for (int i = 0; i + 1 < arch.Count; i++)
                {
                    Vector2 p = arch[i], q = arch[i + 1];
                    // Wall above the arch (nave face), then the underside of the arch.
                    if (side < 0)
                    {
                        b.Quad(new Vector3(face, p.y, p.x), new Vector3(face, top, p.x), new Vector3(face, top, q.x), new Vector3(face, q.y, q.x));
                        b.Quad(new Vector3(back, p.y, p.x), new Vector3(face, p.y, p.x), new Vector3(face, q.y, q.x), new Vector3(back, q.y, q.x));
                    }
                    else
                    {
                        b.Quad(new Vector3(face, q.y, q.x), new Vector3(face, top, q.x), new Vector3(face, top, p.x), new Vector3(face, p.y, p.x));
                        b.Quad(new Vector3(back, q.y, q.x), new Vector3(face, q.y, q.x), new Vector3(face, p.y, p.x), new Vector3(back, p.y, p.x));
                    }
                }
                // Solid wall over each pier.
                float zc = zs[bay + 1];
                if (side < 0) b.Quad(new Vector3(face, spring, zc - 0.5f), new Vector3(face, top, zc - 0.5f), new Vector3(face, top, zc + 0.5f), new Vector3(face, spring, zc + 0.5f));
                else b.Quad(new Vector3(face, spring, zc + 0.5f), new Vector3(face, top, zc + 0.5f), new Vector3(face, top, zc - 0.5f), new Vector3(face, spring, zc - 0.5f));
            }
        }

        // Transverse arch across the nave at the last pier pair: faces the player.
        float z = ArenaLayout.PierZ[2];
        float x0 = -(ArenaLayout.PierX - 0.45f), x1 = ArenaLayout.PierX - 0.45f;
        List<Vector2> across = PointedArch(x0, x1, spring, 11f, 16);
        for (int i = 0; i + 1 < across.Count; i++)
        {
            Vector2 p = across[i], q = across[i + 1];
            b.Quad(new Vector3(p.x, p.y, z - 0.4f), new Vector3(p.x, top, z - 0.4f), new Vector3(q.x, top, z - 0.4f), new Vector3(q.x, q.y, z - 0.4f));
            b.Quad(new Vector3(p.x, p.y, z + 0.4f), new Vector3(p.x, p.y, z - 0.4f), new Vector3(q.x, q.y, z - 0.4f), new Vector3(q.x, q.y, z + 0.4f));
        }
        return b.ToMesh("Arcade");
    }

    /// <summary>Points (position along the span, height) of a pointed arch from a to b.</summary>
    private static List<Vector2> PointedArch(float a, float b, float spring, float apex, int stepsPerSide)
    {
        float width = b - a, rise = apex - spring;
        float radius = width / 4f + rise * rise / width;      // both arcs have their centres on the spring line
        float angle = Mathf.Atan2(rise, radius - width * 0.5f);
        var points = new List<Vector2>();
        for (int i = 0; i <= stepsPerSide; i++)
        {
            float t = angle * i / stepsPerSide;
            points.Add(new Vector2(a + radius - Mathf.Cos(t) * radius, spring + Mathf.Sin(t) * radius));
        }
        for (int i = stepsPerSide - 1; i >= 0; i--)
        {
            float t = angle * i / stepsPerSide;
            points.Add(new Vector2(b - radius + Mathf.Cos(t) * radius, spring + Mathf.Sin(t) * radius));
        }
        return points;
    }

    /// <summary>
    /// The end wall with stone relief: mouldings around the rose and the lancets, and the two candle niches
    /// (shelf and frame). The glass itself is the WindowCard mesh just in front of it.
    /// </summary>
    private static Mesh EndWall()
    {
        var b = new ArenaMeshBuilder { UvScale = 2.2f };
        float w = ArenaLayout.HalfWidth, z = ArenaLayout.EndZ, h = ArenaLayout.Height;
        b.Quad(new Vector3(-w, 0f, z), new Vector3(-w, h, z), new Vector3(w, h, z), new Vector3(w, 0f, z));

        // Rose moulding: two rings standing on the wall.
        foreach (float radius in new[] { ArenaTextureGen.RoseRadius + 0.1f, ArenaTextureGen.RoseRadius + 0.36f })
        {
            b.Place(new Vector3(0f, ArenaTextureGen.RoseY, z - 0.03f), Quaternion.Euler(90f, 0f, 0f), Vector3.one);
            b.Torus(radius, radius < 1.6f ? 0.09f : 0.06f, 48, 6);
        }
        b.ResetPlace();

        // Lancet mouldings: a stone band following each outline.
        for (int side = -1; side <= 1; side += 2)
        {
            float cx = side * ArenaTextureGen.LancetX, half = ArenaTextureGen.LancetHalfWidth + 0.06f;
            float springY = ArenaTextureGen.LancetTop - 2f * ArenaTextureGen.LancetHalfWidth * 0.8660254f;
            var outline = new List<Vector2> { new Vector2(cx - half, ArenaTextureGen.LancetSill - 0.06f) };
            List<Vector2> arch = PointedArch(cx - half, cx + half, springY, ArenaTextureGen.LancetTop + 0.1f, 8);
            outline.AddRange(arch);
            outline.Add(new Vector2(cx + half, ArenaTextureGen.LancetSill - 0.06f));
            Band(b, outline, z, 0.16f, 0.14f);
            // Sill.
            b.Box(new Vector3(cx, ArenaTextureGen.LancetSill - 0.14f, z - 0.12f), new Vector3(1.7f, 0.16f, 0.24f), true);
        }

        // Candle niches: a shelf and a frame of posts with a lintel.
        for (int side = -1; side <= 1; side += 2)
        {
            float cx = side * ArenaLayout.NicheX;
            b.Box(new Vector3(cx, ArenaLayout.NicheShelfY - 0.06f, z - 0.25f), new Vector3(1.8f, 0.12f, 0.5f), true);
            b.Box(new Vector3(cx - 0.86f, 1.9f, z - 0.12f), new Vector3(0.16f, 3.8f, 0.24f));
            b.Box(new Vector3(cx + 0.86f, 1.9f, z - 0.12f), new Vector3(0.16f, 3.8f, 0.24f));
            List<Vector2> arch = PointedArch(cx - 0.94f, cx + 0.94f, 3.6f, 4.9f, 6);
            Band(b, arch, z, 0.2f, 0.2f);
        }

        // A string course along the wall under the windows.
        b.Box(new Vector3(0f, 1.55f, z - 0.07f), new Vector3(w * 2f, 0.14f, 0.14f), true);
        return b.ToMesh("EndWall");
    }

    /// <summary>A stone band of the given width following an outline on the wall (z = wallZ), standing out by depth.</summary>
    private static void Band(ArenaMeshBuilder b, List<Vector2> outline, float wallZ, float width, float depth)
    {
        for (int i = 0; i + 1 < outline.Count; i++)
        {
            Vector2 p = outline[i], q = outline[i + 1];
            Vector2 d = (q - p).normalized;
            var outward = new Vector2(-d.y, d.x);          // left of the walking direction = outside for our outlines
            Vector2 po = p + outward * width, qo = q + outward * width;
            float zf = wallZ - depth;
            // Front face, inner reveal and outer reveal (seen from -z).
            b.Quad(new Vector3(p.x, p.y, zf), new Vector3(po.x, po.y, zf), new Vector3(qo.x, qo.y, zf), new Vector3(q.x, q.y, zf));
            b.Quad(new Vector3(p.x, p.y, wallZ), new Vector3(p.x, p.y, zf), new Vector3(q.x, q.y, zf), new Vector3(q.x, q.y, wallZ));
            b.Quad(new Vector3(po.x, po.y, zf), new Vector3(po.x, po.y, wallZ), new Vector3(qo.x, qo.y, wallZ), new Vector3(qo.x, qo.y, zf));
        }
    }

    /// <summary>The glass card: covers exactly the wall rectangle of T_WindowGlass, a hair in front of the wall.</summary>
    private static Mesh WindowCard()
    {
        var b = new ArenaMeshBuilder();
        float x0 = ArenaTextureGen.WallX0, y0 = ArenaTextureGen.WallY0, s = ArenaTextureGen.WallSize, z = ArenaLayout.EndZ - 0.02f;
        b.QuadUv(new Vector3(x0, y0, z), new Vector3(x0, y0 + s, z), new Vector3(x0 + s, y0 + s, z), new Vector3(x0 + s, y0, z),
                 new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f));
        return b.ToMesh("WindowCard");
    }

    private static Mesh Moonwell()
    {
        var b = new ArenaMeshBuilder { UvScale = 2.6f };
        b.Disc(0f, ArenaLayout.MoonwellRadius, 72);
        return b.ToMesh("Moonwell");
    }

    private static Mesh BrassRing()
    {
        var b = new ArenaMeshBuilder { UvScale = 1f };
        b.Disc(0f, 3.15f, 96, 2.9f);
        return b.ToMesh("BrassRing");
    }

    private static Mesh Steps()
    {
        var b = new ArenaMeshBuilder { UvScale = 2.6f };
        b.Box(new Vector3(0f, 0.15f, 0f), new Vector3(4.4f, 0.3f, 2.6f));
        b.Box(new Vector3(0f, 0.45f, 0.15f), new Vector3(3.6f, 0.3f, 2.1f));
        b.Box(new Vector3(0f, 0.75f, 0.3f), new Vector3(2.8f, 0.3f, 1.6f));
        return b.ToMesh("Steps");
    }

    // ------------------------------------------------------------------ targets

    /// <summary>Knight dummy. Submeshes: 0 wood, 1 linen, 2 iron, 3 brass. Faces -z (the player).</summary>
    private static Mesh DummyKnight()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.8f };
        DummyBase(b);
        // Linen sack torso.
        b.Submesh = 1;
        b.UvScale = 0.5f;
        b.Lathe(new[]
        {
            new Vector2(0.02f, 0.84f), new Vector2(0.16f, 0.87f), new Vector2(0.24f, 0.98f), new Vector2(0.265f, 1.15f),
            new Vector2(0.25f, 1.32f), new Vector2(0.19f, 1.44f), new Vector2(0.09f, 1.5f), new Vector2(0.07f, 1.54f),
        }, 16, true);
        // Rope around the waist and the neck.
        b.Submesh = 0;
        b.Place(new Vector3(0f, 1.02f, 0f));
        b.Torus(0.25f, 0.014f, 16, 5);
        b.Place(new Vector3(0f, 1.47f, 0f));
        b.Torus(0.14f, 0.012f, 12, 5);
        b.ResetPlace();
        // Bucket helm with a brass brow band and a nasal bar.
        b.Submesh = 2;
        b.UvScale = 0.6f;
        b.Lathe(new[]
        {
            new Vector2(0.15f, 1.5f), new Vector2(0.165f, 1.52f), new Vector2(0.16f, 1.78f), new Vector2(0.145f, 1.84f),
            new Vector2(0.08f, 1.875f), new Vector2(0.001f, 1.88f),
        }, 14, true);
        b.Submesh = 3;
        b.Place(new Vector3(0f, 1.745f, 0f));
        b.Torus(0.163f, 0.012f, 14, 5);
        b.ResetPlace();
        b.Box(new Vector3(0f, 1.66f, -0.168f), new Vector3(0.028f, 0.24f, 0.014f), true);
        // Round shield on the dummy's right arm (the viewer's left), iron with a brass boss and rim.
        b.Submesh = 2;
        b.Place(new Vector3(-0.44f, 1.3f, -0.07f), Quaternion.Euler(-90f, 0f, 0f) * Quaternion.Euler(0f, 0f, 8f), Vector3.one);
        b.Lathe(new[] { new Vector2(0.27f, 0f), new Vector2(0.27f, 0.02f), new Vector2(0.2f, 0.045f), new Vector2(0.09f, 0.062f) }, 18, true);
        b.Submesh = 3;
        b.Lathe(new[] { new Vector2(0.09f, 0.062f), new Vector2(0.07f, 0.09f), new Vector2(0.03f, 0.105f), new Vector2(0.001f, 0.108f) }, 12, true);
        b.Place(new Vector3(-0.44f, 1.3f, -0.07f), Quaternion.Euler(-90f, 0f, 0f) * Quaternion.Euler(0f, 0f, 8f), Vector3.one);
        b.Matrix *= Matrix4x4.Translate(new Vector3(0f, 0.02f, 0f));
        b.Torus(0.265f, 0.014f, 18, 5);
        b.ResetPlace();
        return b.ToMesh("DummyKnight");
    }

    /// <summary>Scarecrow dummy. Submeshes: 0 wood, 1 linen, 2 dark cloth, 3 brass. Faces -z.</summary>
    private static Mesh DummyScarecrow()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.8f };
        DummyBase(b);
        b.Submesh = 1;
        b.UvScale = 0.5f;
        b.Lathe(new[]
        {
            new Vector2(0.02f, 0.86f), new Vector2(0.13f, 0.9f), new Vector2(0.2f, 1.02f), new Vector2(0.215f, 1.18f),
            new Vector2(0.2f, 1.34f), new Vector2(0.14f, 1.45f), new Vector2(0.06f, 1.5f),
        }, 14, true);
        b.Sphere(new Vector3(0f, 1.62f, 0f), 0.135f, 12, 8);
        b.Submesh = 0;
        b.Place(new Vector3(0f, 1.5f, 0f));
        b.Torus(0.085f, 0.012f, 12, 5);
        b.ResetPlace();
        // Pointed hat: brim and a cone that bends at the tip.
        b.Submesh = 2;
        b.Place(new Vector3(0f, 1.7f, 0f), Quaternion.Euler(-6f, 0f, 5f), Vector3.one);
        // Profile: underside of the brim (the camera looks at it from below), brim top, crown.
        b.Lathe(new[] { new Vector2(0.001f, -0.006f), new Vector2(0.31f, -0.006f), new Vector2(0.31f, 0f), new Vector2(0.3f, 0.012f),
                        new Vector2(0.15f, 0.03f), new Vector2(0.12f, 0.2f), new Vector2(0.075f, 0.36f) }, 14, true);
        b.Matrix *= Matrix4x4.TRS(new Vector3(0f, 0.36f, 0f), Quaternion.Euler(0f, 0f, -24f), Vector3.one);
        b.Lathe(new[] { new Vector2(0.075f, 0f), new Vector2(0.035f, 0.14f), new Vector2(0.001f, 0.25f) }, 10, true);
        b.ResetPlace();
        // Ragged cloth strips hanging from the crossbar (two-sided).
        var random = new System.Random(7);
        for (int i = 0; i < 8; i++)
        {
            float x = Mathf.Lerp(-0.47f, 0.47f, i / 7f);
            if (Mathf.Abs(x) < 0.2f) continue;
            float length = Mathf.Lerp(0.22f, 0.5f, (float)random.NextDouble());
            float width = Mathf.Lerp(0.05f, 0.09f, (float)random.NextDouble());
            float sway = Mathf.Lerp(-0.05f, 0.05f, (float)random.NextDouble());
            var a = new Vector3(x - width * 0.5f, 1.37f, -0.036f);
            var c = new Vector3(x + width * 0.5f, 1.37f, -0.036f);
            var d = new Vector3(x + width * 0.3f + sway, 1.37f - length, -0.05f);
            var e = new Vector3(x - width * 0.4f + sway, 1.37f - length * 0.85f, -0.05f);
            b.Quad(e, a, c, d);
            b.Quad(d, c, a, e);
        }
        // Brass buckler on the chest.
        b.Submesh = 3;
        b.Place(new Vector3(0f, 1.2f, -0.2f), Quaternion.Euler(-90f, 0f, 0f), Vector3.one);
        b.Lathe(new[] { new Vector2(0.17f, 0f), new Vector2(0.17f, 0.015f), new Vector2(0.15f, 0.028f), new Vector2(0.07f, 0.04f),
                        new Vector2(0.05f, 0.07f), new Vector2(0.001f, 0.08f) }, 16, true);
        b.ResetPlace();
        return b.ToMesh("DummyScarecrow");
    }

    /// <summary>Wooden foot, post and crossbar shared by both dummies (submesh 0 = wood).</summary>
    private static void DummyBase(ArenaMeshBuilder b)
    {
        b.Submesh = 0;
        b.Box(new Vector3(0f, 0.04f, 0f), new Vector3(0.9f, 0.08f, 0.14f));
        b.Box(new Vector3(0f, 0.045f, 0f), new Vector3(0.14f, 0.09f, 0.9f));
        b.Cylinder(0.05f, 0.08f, 1.0f, 10, false);
        b.Rod(new Vector3(-0.3f, 0.09f, 0f), new Vector3(0f, 0.5f, 0f), 0.025f, 6, false);
        b.Rod(new Vector3(0.3f, 0.09f, 0f), new Vector3(0f, 0.5f, 0f), 0.025f, 6, false);
        b.Rod(new Vector3(-0.5f, 1.37f, 0f), new Vector3(0.5f, 1.37f, 0f), 0.036f, 8);
    }

    /// <summary>Fluted marble plinth for the bust, 1.0 m tall (one material).</summary>
    private static Mesh Plinth()
    {
        var b = new ArenaMeshBuilder { UvScale = 1.2f };
        b.Box(new Vector3(0f, 0.07f, 0f), new Vector3(0.56f, 0.14f, 0.56f));
        b.Lathe(new[] { new Vector2(0.24f, 0.14f), new Vector2(0.24f, 0.18f), new Vector2(0.2f, 0.22f) }, 20);
        // Flutes: the shaft as a 40-sided lathe whose every second edge is pulled in.
        const int sides = 40;
        for (int s = 0; s < sides; s++)
        {
            float a0 = s * Mathf.PI * 2f / sides, a1 = (s + 1) * Mathf.PI * 2f / sides;
            float r0 = s % 2 == 0 ? 0.185f : 0.165f, r1 = s % 2 == 0 ? 0.165f : 0.185f;
            var p0 = new Vector3(Mathf.Sin(a0) * r0, 0f, Mathf.Cos(a0) * r0);
            var p1 = new Vector3(Mathf.Sin(a1) * r1, 0f, Mathf.Cos(a1) * r1);
            b.Quad(p1 + Vector3.up * 0.22f, p1 + Vector3.up * 0.84f, p0 + Vector3.up * 0.84f, p0 + Vector3.up * 0.22f);
        }
        b.Lathe(new[] { new Vector2(0.2f, 0.84f), new Vector2(0.24f, 0.88f), new Vector2(0.24f, 0.9f) }, 20);
        b.Box(new Vector3(0f, 0.95f, 0f), new Vector3(0.52f, 0.1f, 0.52f), true);
        return b.ToMesh("Plinth");
    }

    // ------------------------------------------------------------------ practicals

    /// <summary>Brazier. Submeshes: 0 iron, 1 glowing coals. The fire sits at y = 1.15.</summary>
    private static Mesh Brazier()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.5f };
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.PI * 2f / 3f + 0.4f;
            var foot = new Vector3(Mathf.Sin(a) * 0.4f, 0f, Mathf.Cos(a) * 0.4f);
            var top = new Vector3(Mathf.Sin(a) * 0.2f, 0.98f, Mathf.Cos(a) * 0.2f);
            b.Rod(foot, top, 0.022f, 6);
            // Feet curl outward a little.
            b.Rod(foot, foot + new Vector3(Mathf.Sin(a) * 0.08f, 0.03f, Mathf.Cos(a) * 0.08f), 0.024f, 6);
        }
        b.Place(new Vector3(0f, 0.5f, 0f));
        b.Torus(0.3f, 0.014f, 20, 5);
        b.ResetPlace();
        // Bowl: outside, rim, inside.
        b.Lathe(new[]
        {
            new Vector2(0.06f, 0.9f), new Vector2(0.2f, 0.93f), new Vector2(0.32f, 1.02f), new Vector2(0.37f, 1.1f),
            new Vector2(0.385f, 1.12f), new Vector2(0.36f, 1.12f), new Vector2(0.31f, 1.05f), new Vector2(0.001f, 1.0f),
        }, 20, true);
        // Coals: a mound of lumps.
        b.Submesh = 1;
        var random = new System.Random(11);
        b.Lathe(new[] { new Vector2(0.33f, 1.07f), new Vector2(0.2f, 1.1f), new Vector2(0.001f, 1.12f) }, 12, true);
        for (int i = 0; i < 14; i++)
        {
            float a = (float)random.NextDouble() * Mathf.PI * 2f, r = Mathf.Sqrt((float)random.NextDouble()) * 0.26f;
            float size = Mathf.Lerp(0.035f, 0.07f, (float)random.NextDouble());
            b.Place(new Vector3(Mathf.Sin(a) * r, 1.1f + (0.26f - r) * 0.12f, Mathf.Cos(a) * r),
                    Quaternion.Euler((float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f, 0f), new Vector3(1f, 0.8f, 1.2f));
            b.Sphere(Vector3.zero, size, 6, 4);
        }
        b.ResetPlace();
        return b.ToMesh("Brazier");
    }

    /// <summary>All 62 wax candles in one mesh (world positions from ArenaLayout).</summary>
    private static Mesh CandleWax()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.3f };
        foreach (ArenaLayout.Candle c in ArenaLayout.Candles())
        {
            b.Place(c.WaxBase);
            float r = c.radius, h = c.height;
            b.Lathe(new[] { new Vector2(r, 0f), new Vector2(r, h - 0.006f), new Vector2(r * 0.85f, h), new Vector2(r * 0.3f, h - 0.004f), new Vector2(0.001f, h - 0.004f) }, 8, true);
            b.Cylinder(0.0025f, h - 0.004f, h + 0.012f, 4, false);   // wick
        }
        b.ResetPlace();
        return b.ToMesh("CandleWax");
    }

    /// <summary>
    /// Every flame as one quad whose four vertices sit at the flame's base (Arena/Flame spreads them).
    /// uv0 = corner, uv1 = (width, height), colour = (phase, ignite delay, turbulence, brightness).
    /// </summary>
    private static Mesh Flames()
    {
        var positions = new List<Vector3>();
        var corners = new List<Vector2>();
        var sizes = new List<Vector2>();
        var colors = new List<Color>();
        var indices = new List<int>();
        var random = new System.Random(5);

        void Add(Vector3 at, float width, float height, float turbulence, float brightness)
        {
            int first = positions.Count;
            float phase = (float)random.NextDouble();
            float delay = Mathf.Clamp01((at.z - 2f) / 18f);       // the ignite wave runs from near to far
            for (int i = 0; i < 4; i++)
            {
                positions.Add(at);
                sizes.Add(new Vector2(width, height));
                colors.Add(new Color(phase, delay, turbulence, brightness));
            }
            corners.Add(new Vector2(0f, 0f)); corners.Add(new Vector2(0f, 1f)); corners.Add(new Vector2(1f, 1f)); corners.Add(new Vector2(1f, 0f));
            indices.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
        }

        foreach (ArenaLayout.Candle c in ArenaLayout.Candles())
            Add(c.FlameBase, 0.04f * c.flame, 0.1f * c.flame, 0f, 1f);
        foreach (Vector3 brazier in ArenaLayout.Braziers)
        {
            Add(brazier + new Vector3(0f, 1.1f, 0f), 0.52f, 0.72f, 1f, 0.9f);
            Add(brazier + new Vector3(0.1f, 1.1f, 0.06f), 0.38f, 0.55f, 1f, 0.8f);
            Add(brazier + new Vector3(-0.11f, 1.1f, -0.05f), 0.36f, 0.5f, 1f, 0.8f);
            Add(brazier + new Vector3(0.02f, 1.1f, -0.1f), 0.3f, 0.42f, 1f, 0.7f);
        }

        var mesh = new Mesh { name = "Flames" };
        mesh.SetVertices(positions);
        mesh.SetUVs(0, corners);
        mesh.SetUVs(1, sizes);
        mesh.SetColors(colors);
        mesh.SetTriangles(indices, 0);
        // The quads are collapsed to points in the mesh; give the renderer real bounds to cull with.
        mesh.RecalculateBounds();
        Bounds bounds = mesh.bounds;
        bounds.Expand(2f);
        mesh.bounds = bounds;
        return mesh;
    }

    /// <summary>The hanging candle ring (iron): ring, cups, three chains to a hub and one chain up into the dark.</summary>
    private static Mesh CandleRing()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.5f };
        float r = ArenaLayout.CandleRingRadius;
        b.Torus(r, 0.022f, 36, 6);
        b.Place(new Vector3(0f, -0.03f, 0f));
        b.Torus(r, 0.012f, 36, 5);
        b.ResetPlace();
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            b.Place(new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r));
            b.Lathe(new[] { new Vector2(0.012f, -0.02f), new Vector2(0.04f, 0.02f), new Vector2(0.042f, 0.035f), new Vector2(0.001f, 0.03f) }, 8, true);
        }
        b.ResetPlace();
        var hub = new Vector3(0f, 1.1f, 0f);
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.PI * 2f / 3f + 0.3f;
            b.Rod(new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r), hub, 0.008f, 5, false);
        }
        b.Rod(hub, hub + Vector3.up * 8f, 0.01f, 5, false);
        b.Sphere(hub, 0.04f, 8, 6);
        return b.ToMesh("CandleRing");
    }

    /// <summary>The four wall sconces (iron brackets) in world positions.</summary>
    private static Mesh Sconces()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.5f };
        for (int side = -1; side <= 1; side += 2)
            foreach (float z in ArenaLayout.SconceZ)
            {
                float wall = side * ArenaLayout.HalfWidth;
                float x = side * (ArenaLayout.SconceX - 0.14f);
                b.Box(new Vector3(wall - side * 0.02f, ArenaLayout.SconceY + 0.05f, z), new Vector3(0.04f, 0.5f, 0.12f));
                b.Rod(new Vector3(wall, ArenaLayout.SconceY + 0.12f, z), new Vector3(x, ArenaLayout.SconceY - 0.02f, z), 0.014f, 6);
                b.Box(new Vector3(x, ArenaLayout.SconceY - 0.012f, z), new Vector3(0.1f, 0.016f, 0.42f), true);
            }
        return b.ToMesh("Sconces");
    }

    /// <summary>
    /// The lectern with the open grimoire, in its own frame (reader at -z).
    /// Submeshes: 0 wood, 1 parchment pages.
    /// </summary>
    private static Mesh Lectern()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.7f };
        b.Box(new Vector3(0f, 0.04f, 0.05f), new Vector3(0.56f, 0.08f, 0.5f));
        b.Box(new Vector3(0f, 0.12f, 0.05f), new Vector3(0.4f, 0.08f, 0.36f));
        b.Box(new Vector3(0f, 0.56f, 0.08f), new Vector3(0.12f, 0.84f, 0.12f));
        // Side wings for the candlesticks.
        b.Box(new Vector3(-0.36f, 0.985f, 0.02f), new Vector3(0.14f, 0.03f, 0.14f), true);
        b.Box(new Vector3(0.36f, 0.985f, 0.0f), new Vector3(0.14f, 0.03f, 0.14f), true);
        b.Box(new Vector3(0f, 0.975f, 0.02f), new Vector3(0.66f, 0.03f, 0.05f), true);
        // Desk, tilted 30 degrees toward the reader, with a ledge that holds the book.
        b.Place(new Vector3(0f, 1.08f, 0.04f), Quaternion.Euler(-30f, 0f, 0f), Vector3.one);
        b.Box(Vector3.zero, new Vector3(0.66f, 0.035f, 0.48f), true);
        b.Box(new Vector3(0f, 0.035f, -0.235f), new Vector3(0.66f, 0.04f, 0.02f));
        // Book cover.
        b.Box(new Vector3(0f, 0.03f, 0f), new Vector3(0.54f, 0.02f, 0.39f));
        // Pages: two slabs, each sloping gently up toward the spine.
        b.Submesh = 1;
        b.UvScale = 0.4f;
        Matrix4x4 desk = b.Matrix;
        b.Matrix = desk * Matrix4x4.TRS(new Vector3(-0.128f, 0.052f, 0f), Quaternion.Euler(0f, 0f, 4f), Vector3.one);
        b.Box(Vector3.zero, new Vector3(0.25f, 0.024f, 0.36f));
        b.Matrix = desk * Matrix4x4.TRS(new Vector3(0.128f, 0.052f, 0f), Quaternion.Euler(0f, 0f, -4f), Vector3.one);
        b.Box(Vector3.zero, new Vector3(0.25f, 0.024f, 0.36f));
        b.ResetPlace();
        return b.ToMesh("Lectern");
    }

    // ------------------------------------------------------------------ wand

    /// <summary>
    /// The wand, 0.45 m, tip at the origin and the handle toward -z (so LookRotation(direction) aims it).
    /// Submeshes: 0 wood, 1 quartz tip, 2 brass.
    /// </summary>
    private static Mesh Wand()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.12f };
        // The lathe axis is +y; rotate so +y becomes +z, and build from the pommel (y = -0.45) to the tip (y = 0).
        b.Place(Vector3.zero, Quaternion.Euler(90f, 0f, 0f), Vector3.one);
        b.Submesh = 2;
        b.Sphere(new Vector3(0f, -0.452f, 0f), 0.017f, 10, 6);
        b.Submesh = 0;
        b.Lathe(new[]
        {
            new Vector2(0.008f, -0.445f), new Vector2(0.0135f, -0.43f), new Vector2(0.0145f, -0.38f), new Vector2(0.0125f, -0.335f),
            new Vector2(0.0105f, -0.32f), new Vector2(0.0095f, -0.24f), new Vector2(0.0078f, -0.12f), new Vector2(0.0062f, -0.03f),
        }, 10, true);
        b.Submesh = 2;
        foreach (float y in new[] { -0.335f, -0.318f, -0.301f })
            b.Lathe(new[] { new Vector2(0.0118f, y - 0.004f), new Vector2(0.0148f, y - 0.002f), new Vector2(0.0148f, y + 0.002f), new Vector2(0.0118f, y + 0.004f) }, 10);
        b.Lathe(new[] { new Vector2(0.006f, -0.036f), new Vector2(0.0092f, -0.033f), new Vector2(0.0092f, -0.027f), new Vector2(0.006f, -0.024f) }, 8);
        // Faceted quartz point.
        b.Submesh = 1;
        b.Lathe(new[] { new Vector2(0.0055f, -0.03f), new Vector2(0.0105f, -0.017f), new Vector2(0.0085f, -0.007f), new Vector2(0.0005f, 0f) }, 6, false, true);
        b.ResetPlace();
        return b.ToMesh("Wand");
    }

    // ------------------------------------------------------------------ effects

    /// <summary>Unit hemisphere (radius 1) for the shield dome; ShieldSpell scales it.</summary>
    private static Mesh Dome()
    {
        var b = new ArenaMeshBuilder();
        const int rings = 14;
        var profile = new Vector2[rings + 1];
        for (int i = 0; i <= rings; i++)
        {
            float a = i * Mathf.PI * 0.5f / rings;
            profile[i] = new Vector2(Mathf.Max(Mathf.Cos(a), 0.0005f), Mathf.Sin(a));
        }
        b.Lathe(profile, 48, true);
        return b.ToMesh("Dome");
    }

    /// <summary>
    /// Light shaft slices: at each depth one quad per window, sized to the beam's cross-section there
    /// (the window's outline moved down along the light direction) plus padding, clipped at the floor.
    /// </summary>
    private static Mesh LightShafts(int slices)
    {
        var b = new ArenaMeshBuilder();
        const float z0 = ShaftNearZ, z1 = ShaftFarZ, padding = 0.45f;
        float slope = Mathf.Tan(ArenaLayout.MoonElevation * Mathf.Deg2Rad);
        for (int i = 0; i < slices; i++)
        {
            float z = Mathf.Lerp(z0, z1, i / (float)(slices - 1));
            float drop = (ArenaLayout.EndZ - z) * slope;
            // x centre, half width, bottom, top of each window on the wall.
            float[,] windows =
            {
                { 0f, ArenaTextureGen.RoseRadius, ArenaTextureGen.RoseY - ArenaTextureGen.RoseRadius, ArenaTextureGen.RoseY + ArenaTextureGen.RoseRadius },
                { -ArenaTextureGen.LancetX, ArenaTextureGen.LancetHalfWidth, ArenaTextureGen.LancetSill, ArenaTextureGen.LancetTop },
                { ArenaTextureGen.LancetX, ArenaTextureGen.LancetHalfWidth, ArenaTextureGen.LancetSill, ArenaTextureGen.LancetTop },
            };
            for (int w = 0; w < 3; w++)
            {
                float xa = windows[w, 0] - windows[w, 1] - padding, xb = windows[w, 0] + windows[w, 1] + padding;
                float ya = Mathf.Max(0f, windows[w, 2] - drop - padding), yb = windows[w, 3] - drop + padding;
                if (yb <= 0.05f) continue;
                b.QuadUv(new Vector3(xa, ya, z), new Vector3(xa, yb, z), new Vector3(xb, yb, z), new Vector3(xb, ya, z),
                         new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f));
            }
        }
        return b.ToMesh("LightShafts" + slices);
    }

    /// <summary>A small irregular chunk for debris particles (splinters, marble chips).</summary>
    private static Mesh Debris()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.2f };
        b.Place(Vector3.zero, Quaternion.Euler(20f, 30f, 10f), new Vector3(1f, 0.45f, 0.65f));
        b.Lathe(new[] { new Vector2(0.001f, -0.5f), new Vector2(0.4f, -0.15f), new Vector2(0.32f, 0.25f), new Vector2(0.001f, 0.5f) }, 5, false, true);
        b.ResetPlace();
        return b.ToMesh("Debris");
    }
}
