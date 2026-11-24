using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Building blocks the temple's mesh generators share, on top of the arena's ArenaMeshBuilder: walls with
/// arched openings, mouldings, ribs, wooden boards, torch brackets and the flame mesh, and further down the
/// hand-cut stonework (blocks with bevelled joints, arch stones, loose stones), runes, ropes and crystals.
/// Walls are described in a local frame in which the wall stands in the plane z = 0 and is seen from -z
/// (x to the right, y up); set the builder's Matrix to put it anywhere.
///
/// Vertex colours (QuestPaintBuilder, at the end of this file) are read by the shader Quest/Surface:
/// rgb tints the stone, a is ambient occlusion (255 = open, small = in a crease).
/// </summary>
public static partial class QuestMeshKit
{
    // ------------------------------------------------------------------ quads

    /// <summary>A quad through four corners (in order around it) whose front looks toward 'facing'.</summary>
    public static void Quad(ArenaMeshBuilder b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 facing)
    {
        // ArenaMeshBuilder's front is cross(p1 - p0, p3 - p0): turn the corners around if that looks away.
        if (Vector3.Dot(Vector3.Cross(p1 - p0, p3 - p0), facing) >= 0f) b.Quad(p0, p1, p2, p3);
        else b.Quad(p0, p3, p2, p1);
    }

    /// <summary>A rectangle from its bottom-left corner as seen from the front. The front looks along cross(up, right).</summary>
    public static void Face(ArenaMeshBuilder b, Vector3 origin, Vector3 right, Vector3 up, float width, float height)
    {
        b.Quad(origin, origin + up * height, origin + up * height + right * width, origin + right * width);
    }

    // ------------------------------------------------------------------ arches

    /// <summary>Points (x, y) of a pointed arch from x = a to x = b, springing at 'spring', as in the arena's nave.</summary>
    public static List<Vector2> PointedArch(float a, float b, float spring, float apex, int stepsPerSide)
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

    /// <summary>Points (x, y) of a half circle of the given radius around x = centre, springing at 'spring', left to right.</summary>
    public static List<Vector2> RoundArch(float centre, float radius, float spring, int steps)
    {
        var points = new List<Vector2>();
        for (int i = 0; i <= steps; i++)
        {
            float t = Mathf.PI * i / steps;
            points.Add(new Vector2(centre - Mathf.Cos(t) * radius, spring + Mathf.Sin(t) * radius));
        }
        return points;
    }

    /// <summary>An arch with its two jambs down to the floor: the outline of a doorway, left foot to right foot.</summary>
    public static List<Vector2> Doorway(List<Vector2> arch)
    {
        var outline = new List<Vector2> { new Vector2(arch[0].x, 0f) };
        outline.AddRange(arch);
        outline.Add(new Vector2(arch[arch.Count - 1].x, 0f));
        return outline;
    }

    /// <summary>
    /// The face of a wall (plane z, seen from -z) from x0 to x1 and up to 'top', with a doorway cut out.
    /// </summary>
    public static void WallWithDoorway(ArenaMeshBuilder b, List<Vector2> doorway, float x0, float x1, float top, float z)
    {
        float left = doorway[0].x, right = doorway[doorway.Count - 1].x;
        if (left > x0) Face(b, new Vector3(x0, 0f, z), Vector3.right, Vector3.up, left - x0, top);
        if (x1 > right) Face(b, new Vector3(right, 0f, z), Vector3.right, Vector3.up, x1 - right, top);
        for (int i = 0; i + 1 < doorway.Count; i++)
        {
            Vector2 p = doorway[i], q = doorway[i + 1];
            if (q.x - p.x < 1e-4f) continue;        // the jambs are vertical: nothing above them
            b.Quad(new Vector3(p.x, p.y, z), new Vector3(p.x, top, z), new Vector3(q.x, top, z), new Vector3(q.x, q.y, z));
        }
    }

    /// <summary>The inside of a doorway (its reveal) between the planes z0 and z1.</summary>
    public static void Reveal(ArenaMeshBuilder b, List<Vector2> doorway, float z0, float z1)
    {
        Vector2 middle = Middle(doorway);
        for (int i = 0; i + 1 < doorway.Count; i++)
        {
            Vector2 p = doorway[i], q = doorway[i + 1];
            Vector2 inward = middle - (p + q) * 0.5f;
            Quad(b, new Vector3(p.x, p.y, z0), new Vector3(q.x, q.y, z0), new Vector3(q.x, q.y, z1), new Vector3(p.x, p.y, z1),
                 new Vector3(inward.x, inward.y, 0f));
        }
    }

    /// <summary>
    /// A stone band of the given width around a doorway, standing out of the wall plane z toward -z by 'depth'
    /// (a moulding or, with a large depth, a whole portal frame).
    /// </summary>
    public static void Band(ArenaMeshBuilder b, List<Vector2> doorway, float z, float width, float depth)
    {
        Vector2 middle = Middle(doorway);
        // The outer outline: every point pushed away from the opening.
        var outer = new List<Vector2>();
        for (int i = 0; i < doorway.Count; i++)
        {
            Vector2 before = doorway[Mathf.Max(i - 1, 0)], after = doorway[Mathf.Min(i + 1, doorway.Count - 1)];
            Vector2 along = (after - before).normalized;
            var normal = new Vector2(-along.y, along.x);
            if (Vector2.Dot(normal, doorway[i] - middle) < 0f) normal = -normal;
            // The feet stay on the floor: push them sideways only.
            if (i == 0 || i == doorway.Count - 1) normal = new Vector2(Mathf.Sign(doorway[i].x - middle.x), 0f);
            outer.Add(doorway[i] + normal * width);
        }
        float front = z - depth;
        for (int i = 0; i + 1 < doorway.Count; i++)
        {
            Vector2 p = doorway[i], q = doorway[i + 1], po = outer[i], qo = outer[i + 1];
            Vector2 outward = (po + qo) * 0.5f - (p + q) * 0.5f;
            Quad(b, new Vector3(p.x, p.y, front), new Vector3(po.x, po.y, front), new Vector3(qo.x, qo.y, front), new Vector3(q.x, q.y, front), Vector3.back);
            Quad(b, new Vector3(p.x, p.y, z), new Vector3(p.x, p.y, front), new Vector3(q.x, q.y, front), new Vector3(q.x, q.y, z),
                 new Vector3(-outward.x, -outward.y, 0f));
            Quad(b, new Vector3(po.x, po.y, z), new Vector3(po.x, po.y, front), new Vector3(qo.x, qo.y, front), new Vector3(qo.x, qo.y, z),
                 new Vector3(outward.x, outward.y, 0f));
        }
    }

    private static Vector2 Middle(List<Vector2> outline)
    {
        float top = 0f;
        foreach (Vector2 p in outline) top = Mathf.Max(top, p.y);
        return new Vector2((outline[0].x + outline[outline.Count - 1].x) * 0.5f, top * 0.45f);
    }

    /// <summary>
    /// A rib: a band of stone that follows a cross-section (points in the xy plane, e.g. up a wall, over the
    /// vault and down again), 'width' long in z around zCentre and standing 'depth' out of the surface toward
    /// the inside. 'inward' gives the direction to the inside at each point.
    /// </summary>
    public static void Rib(ArenaMeshBuilder b, List<Vector2> section, List<Vector2> inward, float zCentre, float width, float depth)
    {
        float z0 = zCentre - width * 0.5f, z1 = zCentre + width * 0.5f;
        for (int i = 0; i + 1 < section.Count; i++)
        {
            Vector2 p = section[i], q = section[i + 1];
            Vector2 pi = p + inward[i] * depth, qi = q + inward[i + 1] * depth;
            Vector2 n = (inward[i] + inward[i + 1]) * 0.5f;
            Quad(b, new Vector3(pi.x, pi.y, z0), new Vector3(qi.x, qi.y, z0), new Vector3(qi.x, qi.y, z1), new Vector3(pi.x, pi.y, z1), new Vector3(n.x, n.y, 0f));
            Quad(b, new Vector3(p.x, p.y, z0), new Vector3(q.x, q.y, z0), new Vector3(qi.x, qi.y, z0), new Vector3(pi.x, pi.y, z0), Vector3.back);
            Quad(b, new Vector3(p.x, p.y, z1), new Vector3(q.x, q.y, z1), new Vector3(qi.x, qi.y, z1), new Vector3(pi.x, pi.y, z1), Vector3.forward);
        }
    }

    // ------------------------------------------------------------------ wood

    /// <summary>
    /// A box of wood whose grain runs along z: the texture's u follows z, so the boards drawn in the texture
    /// lie along the box. metresPerTile = how much wood one texture tile covers; v0 shifts to another board.
    /// </summary>
    public static void GrainBox(ArenaMeshBuilder b, Vector3 centre, Vector3 size, float metresPerTile, float v0)
    {
        Vector3 h = size * 0.5f;
        float m = metresPerTile;
        Vector2 Uv(float along, float across) => new Vector2(along / m, v0 + across / m);

        void Side(Vector3 origin, Vector3 right, Vector3 up, float width, float height, bool grainAlongRight)
        {
            Vector3 a = origin, bb = origin + up * height, c = origin + up * height + right * width, d = origin + right * width;
            if (grainAlongRight) b.QuadUv(a, bb, c, d, Uv(0f, 0f), Uv(0f, height), Uv(width, height), Uv(width, 0f));
            else b.QuadUv(a, bb, c, d, Uv(0f, 0f), Uv(height, 0f), Uv(height, width), Uv(0f, width));
        }

        Vector3 c0 = centre;
        // top and bottom: across = x, along = z
        Side(c0 + new Vector3(-h.x, h.y, -h.z), Vector3.right, Vector3.forward, size.x, size.z, false);
        Side(c0 + new Vector3(h.x, -h.y, -h.z), Vector3.left, Vector3.forward, size.x, size.z, false);
        // the two long sides: across = y, along = z
        Side(c0 + new Vector3(-h.x, -h.y, h.z), Vector3.back, Vector3.up, size.z, size.y, true);
        Side(c0 + new Vector3(h.x, -h.y, -h.z), Vector3.forward, Vector3.up, size.z, size.y, true);
        // the two ends (end grain: any piece of the texture will do)
        Side(c0 + new Vector3(-h.x, -h.y, -h.z), Vector3.right, Vector3.up, size.x, size.y, true);
        Side(c0 + new Vector3(h.x, -h.y, h.z), Vector3.left, Vector3.up, size.x, size.y, true);
    }

    // ------------------------------------------------------------------ crystals

    /// <summary>
    /// One crystal: an uneven six-sided prism with a pointed end of two rings of facets, standing on 'foot'
    /// and growing along 'axis'. Every facet is flat and has its own normal. The mesh contract the effects'
    /// crystal shader relies on: uv.y = the vertex's own height / heightScale (0 at the cluster's foot, 1 at
    /// the tallest tip) and vertex colour r = one random value per facet. With 'bevelled' the six long edges
    /// are cut off as narrow facets, which catch the light as bright lines.
    /// </summary>
    public static void Crystal(QuestPaintBuilder b, Vector3 foot, Vector3 axis, float radius, float length, System.Random random,
                               float heightScale, bool bevelled = false)
    {
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        Quaternion turn = Quaternion.FromToRotation(Vector3.up, axis.normalized) * Quaternion.Euler(0f, Rand(0f, 60f), 0f);

        // The outline: six corners at uneven angles and distances; bevelled, each corner becomes two points.
        var angles = new List<float>();
        var reach = new List<float>();
        for (int i = 0; i < 6; i++)
        {
            float a = (i + Rand(-0.22f, 0.22f)) * Mathf.PI / 3f, r = Rand(0.84f, 1.12f);
            if (!bevelled) { angles.Add(a); reach.Add(r); continue; }
            angles.Add(a - 0.09f); reach.Add(r * 0.985f);
            angles.Add(a + 0.09f); reach.Add(r * 0.985f);
        }
        int n = angles.Count;

        // Rings from the foot to the tip: (height along the axis, width as a share of the radius).
        float tip = Mathf.Min(length * 0.32f, radius * 2.3f);
        (float h, float w)[] rings = { (0f, 0.78f), (length * 0.14f, 1f), (length - tip, 0.93f), (length - tip * 0.42f, 0.5f) };
        Vector3 Ring(int ring, int i)
        {
            float r = radius * rings[ring].w * reach[i % n];
            return foot + turn * new Vector3(Mathf.Cos(angles[i % n]) * r, rings[ring].h, Mathf.Sin(angles[i % n]) * r);
        }
        Vector3 apex = foot + turn * new Vector3(Rand(-0.14f, 0.14f) * radius, length, Rand(-0.14f, 0.14f) * radius);
        Vector3 core = foot + turn * new Vector3(0f, length * 0.5f, 0f);

        void Facet(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
        {
            byte shade = (byte)random.Next(256);
            var color = new Color32(shade, shade, shade, 255);
            Vector2 Uv(Vector3 p) => new Vector2(u, p.y / heightScale);
            Vector3 outward = (p0 + p1 + p2 + p3) * 0.25f - core;
            // Never away from the axis' own direction at the tip: the top facets look up and out.
            b.QuadFacing(p0, p1, p2, p3, outward + axis.normalized * 0.01f, Uv(p0), Uv(p1), Uv(p2), Uv(p3), color, color, color, color);
        }
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            for (int ring = 0; ring + 1 < rings.Length; ring++)
                Facet(Ring(ring, i), Ring(ring + 1, i), Ring(ring + 1, i + 1), Ring(ring, i + 1), u);
            Facet(Ring(rings.Length - 1, i), Ring(rings.Length - 1, i + 1), apex, apex, u);
        }
    }

    // ------------------------------------------------------------------ torches and flames

    /// <summary>An iron wall torch: a plate on the wall, an arm and a cup. The flame starts at 'flame'.</summary>
    public static void TorchBracket(ArenaMeshBuilder b, Vector3 flame, Vector3 outOfWall, float reach)
    {
        Vector3 wall = flame - outOfWall * reach - Vector3.up * 0.28f;
        Matrix4x4 keep = b.Matrix;
        // Plate: a flat box on the wall, turned so its thin side points out of the wall.
        b.Matrix = keep * Matrix4x4.TRS(wall, Quaternion.LookRotation(outOfWall), Vector3.one);
        b.Box(new Vector3(0f, 0.05f, 0.012f), new Vector3(0.12f, 0.46f, 0.024f));
        b.Matrix = keep;
        b.Rod(wall + Vector3.up * 0.12f, flame - Vector3.up * 0.2f, 0.016f, 6);
        b.Rod(wall - Vector3.up * 0.1f, flame - Vector3.up * 0.26f, 0.012f, 6);
        // The cup that holds the pitch.
        b.Matrix = keep * Matrix4x4.Translate(flame);
        b.Lathe(new[]
        {
            new Vector2(0.02f, -0.3f), new Vector2(0.035f, -0.2f), new Vector2(0.075f, -0.06f), new Vector2(0.085f, 0f),
            new Vector2(0.07f, 0f), new Vector2(0.001f, -0.03f),
        }, 10, true);
        b.Matrix = keep;
    }

    /// <summary>One flame of the flame mesh (Arena/Flame's vertex format).</summary>
    public struct Flame
    {
        public Vector3 at;          // where the flame starts (its base)
        public float width, height; // metres
        public float igniteDelay;   // 0..1: when the ignite wave lights it
        public float turbulence;    // 0 = candle, 1 = open fire
        public float brightness;

        public Flame(Vector3 at, float width, float height, float igniteDelay, float turbulence, float brightness)
        {
            this.at = at; this.width = width; this.height = height;
            this.igniteDelay = igniteDelay; this.turbulence = turbulence; this.brightness = brightness;
        }
    }

    /// <summary>The flames of a wall torch: a tall one and a smaller one beside it.</summary>
    public static void TorchFlames(List<Flame> flames, Vector3 at, float igniteDelay)
    {
        flames.Add(new Flame(at, 0.24f, 0.52f, igniteDelay, 0.8f, 0.9f));
        flames.Add(new Flame(at + new Vector3(0.03f, 0f, 0.02f), 0.17f, 0.36f, igniteDelay, 0.8f, 0.75f));
    }

    /// <summary>The four flames of a brazier (the arena's Brazier mesh: the fire sits 1.1 m up).</summary>
    public static void BrazierFlames(List<Flame> flames, Vector3 brazier, float igniteDelay)
    {
        flames.Add(new Flame(brazier + new Vector3(0f, 1.1f, 0f), 0.52f, 0.72f, igniteDelay, 1f, 0.9f));
        flames.Add(new Flame(brazier + new Vector3(0.1f, 1.1f, 0.06f), 0.38f, 0.55f, igniteDelay, 1f, 0.8f));
        flames.Add(new Flame(brazier + new Vector3(-0.11f, 1.1f, -0.05f), 0.36f, 0.5f, igniteDelay, 1f, 0.8f));
        flames.Add(new Flame(brazier + new Vector3(0.02f, 1.1f, -0.1f), 0.3f, 0.42f, igniteDelay, 1f, 0.7f));
    }

    /// <summary>
    /// Every flame of a room as one mesh in the arena's flame format (see ArenaMeshGen.Flames and the shader
    /// Arena/Flame): each flame is a quad whose four vertices sit at its base, uv0 = corner,
    /// uv1 = (width, height), colour = (phase, ignite delay, turbulence, brightness).
    /// </summary>
    public static Mesh FlameMesh(string name, List<Flame> flames)
    {
        var positions = new List<Vector3>();
        var corners = new List<Vector2>();
        var sizes = new List<Vector2>();
        var colors = new List<Color>();
        var indices = new List<int>();
        var random = new System.Random(name.Length * 31 + flames.Count);
        foreach (Flame flame in flames)
        {
            int first = positions.Count;
            float phase = (float)random.NextDouble();
            for (int i = 0; i < 4; i++)
            {
                positions.Add(flame.at);
                sizes.Add(new Vector2(flame.width, flame.height));
                colors.Add(new Color(phase, flame.igniteDelay, flame.turbulence, flame.brightness));
            }
            corners.Add(new Vector2(0f, 0f)); corners.Add(new Vector2(0f, 1f)); corners.Add(new Vector2(1f, 1f)); corners.Add(new Vector2(1f, 0f));
            indices.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
        }
        var mesh = new Mesh { name = name };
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

    // ------------------------------------------------------------------ stonework: tones

    private static byte Byte(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value * 255f), 0, 255);

    /// <summary>A vertex colour: 'tone' times 'brightness' tints the stone, 'occlusion' goes into alpha (1 = open).</summary>
    public static Color32 Tone(Color tone, float brightness = 1f, float occlusion = 1f)
    {
        return new Color32(Byte(tone.r * brightness), Byte(tone.g * brightness), Byte(tone.b * brightness), Byte(occlusion));
    }

    /// <summary>One stone's own shade of its wall's tone: no two blocks are quite alike, and now and then one is darker.</summary>
    public static Color32 BlockTone(Color tone, System.Random random, float spread = 0.17f)
    {
        float brightness = 1f - spread * (float)random.NextDouble();
        if (random.NextDouble() < 0.07) brightness *= 0.8f;
        float warm = 1f + ((float)random.NextDouble() - 0.5f) * 0.07f;
        return new Color32(Byte(tone.r * brightness * warm), Byte(tone.g * brightness), Byte(tone.b * brightness / warm), 255);
    }

    /// <summary>The same colour in a crease: darker, and with its occlusion lowered.</summary>
    public static Color32 InCrease(Color32 tone, float brightness = 0.55f, float occlusion = 0.4f)
    {
        return new Color32((byte)(tone.r * brightness), (byte)(tone.g * brightness), (byte)(tone.b * brightness), (byte)(tone.a * occlusion));
    }

    // ------------------------------------------------------------------ stonework: blocks in a wall or a floor

    /// <summary>
    /// A flat working plane for stonework: a point (x, y) of the frame is origin + right * x + up * y, and
    /// the stones stand 'proud' of the plane toward the viewer, along cross(up, right).
    /// A wall seen from -z: right = +x, up = +y. A floor seen from above: right = +x, up = +z.
    /// </summary>
    public struct Frame
    {
        public Vector3 origin, right, up;

        public Frame(Vector3 origin, Vector3 right, Vector3 up)
        {
            this.origin = origin; this.right = right; this.up = up;
        }

        public Vector3 Normal => Vector3.Cross(up, right);
        public Vector3 Point(Vector2 p, float proud = 0f) => origin + right * p.x + up * p.y + Normal * proud;
        public Vector3 Point(float x, float y, float proud = 0f) => origin + right * x + up * y + Normal * proud;
    }

    /// <summary>
    /// One hand-cut stone with four corners (frame coordinates, any order around it): a flat face 'proud' of
    /// the frame's plane and four bevels down to the plane, where the joint is (dark: see InCrease). Each
    /// stone shows its own random piece of the texture, so the texture never repeats visibly over a wall.
    /// chip > 0 knocks one corner off.
    /// </summary>
    public static void Block(QuestPaintBuilder b, Frame f, Vector2 c0, Vector2 c1, Vector2 c2, Vector2 c3,
                             float proud, float bevel, Color32 tone, System.Random random, float chip = 0f)
    {
        var back = new List<Vector2> { c0, c1, c2, c3 };
        // Clockwise seen from the front (x to the right, y up) is a negative area: turn the corners if not.
        float area = 0f;
        for (int i = 0; i < 4; i++) area += back[i].x * back[(i + 1) % 4].y - back[(i + 1) % 4].x * back[i].y;
        if (area > 0f) back.Reverse();

        var front = new List<Vector2>();
        float shortest = float.MaxValue;
        for (int i = 0; i < 4; i++)
        {
            Vector2 here = back[i], before = back[(i + 3) % 4], after = back[(i + 1) % 4];
            shortest = Mathf.Min(shortest, (after - here).magnitude);
            front.Add(here + ((before - here).normalized + (after - here).normalized) * bevel);
        }
        chip = Mathf.Min(chip, shortest * 0.3f);
        if (chip > 0.01f)
        {
            int k = random.Next(4);
            Vector2 here = front[k], before = front[(k + 3) % 4], after = front[(k + 1) % 4];
            front[k] = here + (before - here).normalized * chip;
            front.Insert(k + 1, here + (after - here).normalized * chip);
            back.Insert(k + 1, back[k]);
        }

        var shift = new Vector2((float)random.NextDouble(), (float)random.NextDouble());
        float scale = (random.Next(2) == 0 ? 1f : -1f) / b.UvScale;      // half of the stones show the texture turned around
        Vector2 Uv(Vector2 p) => p * scale + shift;
        Color32 joint = InCrease(tone);

        int n = front.Count;
        if (n == 4)
            b.QuadShaded(f.Point(front[0], proud), f.Point(front[1], proud), f.Point(front[2], proud), f.Point(front[3], proud),
                         Uv(front[0]), Uv(front[1]), Uv(front[2]), Uv(front[3]), tone, tone, tone, tone);
        else
        {
            // A face with a corner knocked off: a fan of triangles around its middle (the fourth corner repeats the third).
            Vector2 middle = Vector2.zero;
            foreach (Vector2 p in front) middle += p / n;
            for (int i = 0; i < n; i++)
            {
                Vector2 p = front[i], q = front[(i + 1) % n];
                b.QuadShaded(f.Point(middle, proud), f.Point(p, proud), f.Point(q, proud), f.Point(q, proud),
                             Uv(middle), Uv(p), Uv(q), Uv(q), tone, tone, tone, tone);
            }
        }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            if ((back[i] - back[j]).sqrMagnitude < 1e-8f)       // the bevel of the knocked-off corner is a triangle
                b.QuadShaded(f.Point(back[i]), f.Point(front[j], proud), f.Point(front[i], proud), f.Point(front[i], proud),
                             Uv(back[i]), Uv(front[j]), Uv(front[i]), Uv(front[i]), joint, tone, tone, tone);
            else
                b.QuadShaded(f.Point(back[i]), f.Point(back[j]), f.Point(front[j], proud), f.Point(front[i], proud),
                             Uv(back[i]), Uv(back[j]), Uv(front[j]), Uv(front[i]), joint, joint, tone, tone);
        }
    }

    /// <summary>A rectangular stone: see the four-corner Block.</summary>
    public static void Block(QuestPaintBuilder b, Frame f, Rect r, float proud, float bevel, Color32 tone, System.Random random, float chip = 0f)
    {
        Block(b, f, new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMin),
              proud, bevel, tone, random, chip);
    }

    /// <summary>
    /// Courses of stones that fill the rectangle x0..x1, y0..y1 of a frame: every course about 'course' high,
    /// its stones between 'shortest' and 'longest' long, so the joints never line up. leaveOut(stone) = true
    /// leaves a stone out (openings); toneAt(stone) gives single stones another tone (patterns); 'cracked'
    /// is the share of stones that are broken in two.
    /// </summary>
    public static void Masonry(QuestPaintBuilder b, Frame f, float x0, float x1, float y0, float y1, float course, float shortest, float longest,
                               Color tone, int seed, Func<Rect, bool> leaveOut = null, float proud = 0.03f, Func<Rect, Color> toneAt = null,
                               float cracked = 0f)
    {
        Masonry(b, f, x0, x1, y0, y1, course, shortest, longest, tone, seed, leaveOut, proud, toneAt, cracked, null, null, null);
    }

    /// <summary>
    /// The same courses, but every stone for which sendElsewhere(stone) is true is laid in 'elsewhere' instead
    /// of 'b' (and its rectangle added to 'sent'). The stones, their shades and their random pieces of texture
    /// are exactly those of the plain call: together the two builders hold the plain call's wall. So a wall can
    /// be split into what is always there and a part that only some lengths show (the corridor's vault patch).
    /// 'elsewhere' must have b's UvScale.
    /// </summary>
    public static void Masonry(QuestPaintBuilder b, Frame f, float x0, float x1, float y0, float y1, float course, float shortest, float longest,
                               Color tone, int seed, Func<Rect, bool> leaveOut, float proud, Func<Rect, Color> toneAt,
                               float cracked, QuestPaintBuilder elsewhere, Func<Rect, bool> sendElsewhere, List<Rect> sent)
    {
        QuestPaintBuilder main = b;
        var random = new System.Random(seed);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        int rows = Mathf.Max(1, Mathf.RoundToInt((y1 - y0) / course));
        float height = (y1 - y0) / rows;
        for (int row = 0; row < rows; row++)
        {
            float x = x0;
            while (x < x1 - 1e-3f)
            {
                float width = Rand(shortest, longest);
                if (x1 - (x + width) < shortest * 0.6f) width = x1 - x;        // the last stone takes what is left
                var stone = new Rect(x, y0 + row * height, width, height);
                x += width;
                bool away = elsewhere != null && sendElsewhere != null && sendElsewhere(stone);
                b = away ? elsewhere : main;
                if (away) sent?.Add(stone);
                float chip = random.NextDouble() < 0.12 ? Rand(0.04f, 0.11f) : 0f;
                float stands = proud * Rand(0.7f, 1.25f), bevel = Rand(0.016f, 0.03f);
                Color32 own = BlockTone(toneAt != null ? toneAt(stone) : tone, random);
                if (leaveOut != null && leaveOut(stone))
                {
                    // The stone reaches into an opening: what is left of it on either side is still laid,
                    // cut to fit, so the wall closes up to the opening's own stones instead of showing bare.
                    foreach (bool fromLeft in new[] { true, false })
                    {
                        Rect piece = Trimmed(stone, leaveOut, fromLeft);
                        if (piece.width >= MinTrimmedStone) Block(b, f, piece, stands, bevel, own, random);
                    }
                    continue;
                }
                if (random.NextDouble() >= cracked)
                {
                    Block(b, f, stone, stands, bevel, own, random, chip);
                    continue;
                }
                // A cracked stone (flagstones): two pieces along a slanting crack, one of them sunk a little.
                float low = stone.xMin + width * Rand(0.3f, 0.7f), high = stone.xMin + width * Rand(0.3f, 0.7f);
                const float crack = 0.011f;
                Block(b, f, new Vector2(stone.xMin, stone.yMin), new Vector2(stone.xMin, stone.yMax), new Vector2(high - crack, stone.yMax),
                      new Vector2(low - crack, stone.yMin), stands, bevel, own, random);
                Block(b, f, new Vector2(low + crack, stone.yMin), new Vector2(high + crack, stone.yMax), new Vector2(stone.xMax, stone.yMax),
                      new Vector2(stone.xMax, stone.yMin), stands * 0.72f, bevel, InCrease(own, 0.9f, 1f), random);
            }
        }
    }

    private const float MinTrimmedStone = 0.16f;    // a narrower sliver beside an opening is left out

    /// <summary>
    /// The widest part of 'stone', measured from its left (or right) end, that leaveOut still accepts:
    /// found by halving, to about a centimetre. Zero wide if that end itself lies in the opening.
    /// </summary>
    private static Rect Trimmed(Rect stone, Func<Rect, bool> leaveOut, bool fromLeft)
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
    /// The stones of an arch: one wedge per step of 'arch' (points on the opening's edge, left to right),
    /// reaching 'width' into the wall face. With 'keystone' the middle stone is bigger and stands out more.
    /// </summary>
    public static void Voussoirs(QuestPaintBuilder b, Frame f, List<Vector2> arch, float width, float proud, Color tone, int seed, bool keystone)
    {
        var random = new System.Random(seed);
        // The wedges fan out from the middle of the spring line.
        var centre = new Vector2((arch[0].x + arch[arch.Count - 1].x) * 0.5f, arch[0].y);
        Vector2 Outer(int i, float reach) => arch[i] + (arch[i] - centre).normalized * reach;
        int steps = arch.Count - 1;
        for (int i = 0; i < steps; i++)
        {
            bool key = keystone && steps % 2 == 1 && i == steps / 2;
            float reach = key ? width * 1.35f : width * Mathf.Lerp(0.94f, 1.06f, (float)random.NextDouble());
            Block(b, f, arch[i], Outer(i, reach), Outer(i + 1, reach), arch[i + 1], key ? proud * 1.7f : proud, 0.022f,
                  BlockTone(key ? Color.Lerp(tone, Color.white, 0.25f) : tone, random, 0.12f), random);
        }
    }

    /// <summary>The stones of a doorway's two jambs, from the floor to where the arch springs: long and short in turn.</summary>
    public static void Jambs(QuestPaintBuilder b, Frame f, List<Vector2> arch, float width, float course, float proud, Color tone, int seed)
    {
        var random = new System.Random(seed);
        float spring = arch[0].y;
        int rows = Mathf.Max(1, Mathf.RoundToInt(spring / course));
        float height = spring / rows;
        for (int side = 0; side < 2; side++)
        {
            float inner = side == 0 ? arch[0].x : arch[arch.Count - 1].x, sign = side == 0 ? -1f : 1f;
            for (int row = 0; row < rows; row++)
            {
                float outer = inner + sign * (row % 2 == 0 ? width + 0.14f : width);
                Block(b, f, new Rect(Mathf.Min(inner, outer), row * height, Mathf.Abs(outer - inner), height), proud, 0.022f,
                      BlockTone(tone, random), random);
            }
        }
    }

    /// <summary>
    /// True if a stone reaches into a doorway (outline from Doorway: left foot, arch, right foot) widened by
    /// 'margin' on all sides. Masonry leaves those stones out; the arch stones and jambs cover the edge.
    /// </summary>
    public static bool InDoorway(List<Vector2> doorway, Rect stone, float margin)
    {
        float left = doorway[0].x, right = doorway[doorway.Count - 1].x;
        for (int i = 0; i <= 2; i++)
            for (int j = 0; j <= 2; j++)
            {
                var p = new Vector2(Mathf.Lerp(stone.xMin, stone.xMax, i * 0.5f), Mathf.Lerp(stone.yMin, stone.yMax, j * 0.5f));
                if (p.x < left - margin || p.x > right + margin) continue;
                // The opening's height above this point (above the nearest jamb if the point is beside it).
                float x = Mathf.Clamp(p.x, left, right), top = 0f;
                for (int k = 0; k + 1 < doorway.Count; k++)
                {
                    Vector2 a = doorway[k], c = doorway[k + 1];
                    if (c.x - a.x < 1e-4f)
                    {
                        if (Mathf.Abs(x - a.x) < 1e-3f) top = Mathf.Max(top, Mathf.Max(a.y, c.y));
                    }
                    else if (x >= a.x && x <= c.x) top = Mathf.Max(top, Mathf.Lerp(a.y, c.y, (x - a.x) / (c.x - a.x)));
                }
                if (p.y < top + margin) return true;
            }
        return false;
    }

    // ------------------------------------------------------------------ stonework: loose stones

    /// <summary>
    /// A cut stone as a solid: a box around 'centre' whose twelve edges are chamfered by 'chamfer', so they
    /// catch the light. All six sides are made; it is placed and turned with the builder's Matrix and wears
    /// the builder's Tint (the chamfers a little lighter, as worn edges are).
    /// </summary>
    public static void Stone(QuestPaintBuilder b, Vector3 centre, Vector3 size, float chamfer)
    {
        Vector3 h = size * 0.5f;
        float c = Mathf.Min(chamfer, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.6f);
        // The point of the side perpendicular to 'axis' that is nearest the corner with the signs s.
        Vector3 P(int axis, Vector3 s)
        {
            var v = new Vector3(s.x * (h.x - c), s.y * (h.y - c), s.z * (h.z - c));
            v[axis] = s[axis] * h[axis];
            return centre + v;
        }
        Vector3 Signs(int a, float sa, int b2, float sb, int c3, float sc)
        {
            Vector3 s = Vector3.zero;
            s[a] = sa; s[b2] = sb; s[c3] = sc;
            return s;
        }

        Color32 face = b.Tint;
        for (int axis = 0; axis < 3; axis++)
        {
            int u = (axis + 1) % 3, v = (axis + 2) % 3;
            for (int sign = -1; sign <= 1; sign += 2)
                Quad(b, P(axis, Signs(axis, sign, u, -1, v, -1)), P(axis, Signs(axis, sign, u, 1, v, -1)),
                     P(axis, Signs(axis, sign, u, 1, v, 1)), P(axis, Signs(axis, sign, u, -1, v, 1)), Signs(axis, sign, u, 0, v, 0));
        }
        b.Tint = new Color32((byte)Mathf.Min(255, face.r * 1.12f), (byte)Mathf.Min(255, face.g * 1.12f), (byte)Mathf.Min(255, face.b * 1.12f), face.a);
        for (int along = 0; along < 3; along++)         // the four chamfers that run along this axis
        {
            int u = (along + 1) % 3, v = (along + 2) % 3;
            for (int su = -1; su <= 1; su += 2)
                for (int sv = -1; sv <= 1; sv += 2)
                    Quad(b, P(u, Signs(along, -1, u, su, v, sv)), P(u, Signs(along, 1, u, su, v, sv)),
                         P(v, Signs(along, 1, u, su, v, sv)), P(v, Signs(along, -1, u, su, v, sv)), Signs(along, 0, u, su, v, sv));
        }
        for (int corner = 0; corner < 8; corner++)      // and the little triangle on every corner
        {
            var s = new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
            Quad(b, P(0, s), P(1, s), P(2, s), P(2, s), s);
        }
        b.Tint = face;
    }

    /// <summary>The same stone, turned and put somewhere (the builder's own Matrix is kept).</summary>
    public static void Stone(QuestPaintBuilder b, Vector3 position, Quaternion rotation, Vector3 size, float chamfer)
    {
        Matrix4x4 keep = b.Matrix;
        b.Matrix = keep * Matrix4x4.TRS(position, rotation, Vector3.one);
        Stone(b, Vector3.zero, size, chamfer);
        b.Matrix = keep;
    }

    /// <summary>A heap of broken stone on the floor around 'centre': 'count' chunks, the biggest about 'biggest' across.</summary>
    public static void Rubble(QuestPaintBuilder b, Vector3 centre, float radius, int count, Color tone, int seed, float biggest = 0.26f)
    {
        var random = new System.Random(seed);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        for (int i = 0; i < count; i++)
        {
            float size = biggest * Mathf.Lerp(0.3f, 1f, Rand(0f, 1f) * Rand(0f, 1f));
            float angle = Rand(0f, Mathf.PI * 2f), away = radius * Mathf.Sqrt(Rand(0f, 1f));
            var dimensions = new Vector3(size * Rand(0.7f, 1.3f), size * Rand(0.45f, 0.8f), size * Rand(0.7f, 1.2f));
            b.Tint = BlockTone(tone, random, 0.3f);
            Stone(b, centre + new Vector3(Mathf.Sin(angle) * away, dimensions.y * 0.42f, Mathf.Cos(angle) * away),
                  Quaternion.Euler(Rand(-14f, 14f), Rand(0f, 360f), Rand(-14f, 14f)), dimensions, size * 0.14f);
        }
    }

    /// <summary>
    /// A band of a lathe shape: the profile (radius, height; bottom to top for an outside surface) turned
    /// from angle a0 to a1 only, in 'steps' flat pieces. For round things built stone by stone.
    /// </summary>
    public static void LatheSector(QuestPaintBuilder b, Vector2[] profile, float a0, float a1, int steps)
    {
        float v = 0f;
        for (int band = 0; band + 1 < profile.Length; band++)
        {
            Vector2 p0 = profile[band], p1 = profile[band + 1];
            float length = Vector2.Distance(p0, p1);
            if (length < 1e-6f) continue;
            for (int s = 0; s < steps; s++)
            {
                float b0 = Mathf.Lerp(a0, a1, s / (float)steps), b1 = Mathf.Lerp(a0, a1, (s + 1) / (float)steps);
                var r0 = new Vector3(Mathf.Sin(b0), 0f, Mathf.Cos(b0));
                var r1 = new Vector3(Mathf.Sin(b1), 0f, Mathf.Cos(b1));
                float u0 = b0 * Mathf.Max(p0.x, p1.x) / b.UvScale, u1 = b1 * Mathf.Max(p0.x, p1.x) / b.UvScale;
                // Seen from outside the angle runs to the left: this order is clockwise (as ArenaMeshBuilder.Lathe).
                b.QuadUv(r0 * p0.x + Vector3.up * p0.y, r1 * p0.x + Vector3.up * p0.y, r1 * p1.x + Vector3.up * p1.y, r0 * p1.x + Vector3.up * p1.y,
                         new Vector2(u0, v / b.UvScale), new Vector2(u1, v / b.UvScale),
                         new Vector2(u1, (v + length) / b.UvScale), new Vector2(u0, (v + length) / b.UvScale));
            }
            v += length;
        }
    }

    // ------------------------------------------------------------------ runes

    // Each rune is a few straight strokes in a box 0.6 wide and 1 high around its middle.
    private static readonly float[][] RuneStrokes =
    {
        new[] { 0f, -0.5f, 0f, 0.5f, 0f, 0.5f, 0.3f, 0.2f, 0.3f, 0.2f, 0f, -0.05f },
        new[] { -0.3f, -0.5f, 0.3f, 0.5f, -0.3f, 0.5f, 0.3f, -0.5f },
        new[] { -0.3f, -0.5f, -0.3f, 0.5f, -0.3f, 0.5f, 0.3f, 0.15f, 0.3f, 0.15f, 0.3f, -0.5f },
        new[] { 0f, -0.5f, 0f, 0.5f, 0f, 0.1f, 0.3f, 0.5f, 0f, 0.1f, -0.3f, 0.5f },
        new[] { 0f, -0.5f, 0f, 0.5f, 0f, 0.5f, -0.3f, 0.15f, 0f, 0.5f, 0.3f, 0.15f },
        new[] { 0f, 0.5f, 0.3f, 0f, 0.3f, 0f, 0f, -0.5f, 0f, -0.5f, -0.3f, 0f, -0.3f, 0f, 0f, 0.5f },
        new[] { -0.25f, 0.5f, 0.25f, 0.17f, 0.25f, 0.17f, -0.25f, -0.17f, -0.25f, -0.17f, 0.25f, -0.5f },
        new[] { -0.3f, -0.5f, -0.3f, 0.5f, 0.3f, -0.5f, 0.3f, 0.5f, -0.3f, 0.25f, 0.3f, -0.25f },
    };

    /// <summary>
    /// One rune 'size' high around 'centre' of a frame, as flat strokes standing 'proud' of its plane, in the
    /// builder's Tint: pale on stone for a relief, dark for a carving, or put into a bronze submesh for an inlay.
    /// </summary>
    public static void Rune(QuestPaintBuilder b, Frame f, Vector2 centre, float size, int which, float proud)
    {
        float[] strokes = RuneStrokes[((which % RuneStrokes.Length) + RuneStrokes.Length) % RuneStrokes.Length];
        float half = size * 0.055f;
        for (int i = 0; i + 3 < strokes.Length; i += 4)
        {
            Vector2 from = centre + new Vector2(strokes[i], strokes[i + 1]) * size, to = centre + new Vector2(strokes[i + 2], strokes[i + 3]) * size;
            Vector2 along = (to - from).normalized * half, across = new Vector2(-along.y, along.x);
            Quad(b, f.Point(from - along - across, proud), f.Point(from - along + across, proud),
                 f.Point(to + along + across, proud), f.Point(to + along - across, proud), f.Normal);
        }
    }

    /// <summary>A row of runes from x0 to x1 at height y of a frame, about 'spacing' apart.</summary>
    public static void RuneRow(QuestPaintBuilder b, Frame f, float x0, float x1, float y, float size, float spacing, int seed, float proud)
    {
        int count = Mathf.Max(1, Mathf.FloorToInt((x1 - x0) / spacing));
        float step = (x1 - x0) / count;
        for (int i = 0; i < count; i++) Rune(b, f, new Vector2(x0 + (i + 0.5f) * step, y), size, seed + i * 5 + i / 3, proud);
    }

    // ------------------------------------------------------------------ ropes, chains and bars

    /// <summary>Points of a rope that hangs between two points and sags by 'sag' in the middle.</summary>
    public static List<Vector3> Hang(Vector3 from, Vector3 to, float sag, int steps)
    {
        var points = new List<Vector3>();
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            points.Add(Vector3.Lerp(from, to, t) + Vector3.down * (sag * 4f * t * (1f - t)));
        }
        return points;
    }

    /// <summary>A rope (or any thin round thing) along a line of points.</summary>
    public static void Rope(ArenaMeshBuilder b, List<Vector3> path, float radius, int sides = 5)
    {
        for (int i = 0; i + 1 < path.Count; i++) b.Rod(path[i], path[i + 1], radius, sides, false);
    }

    /// <summary>
    /// A bar with a rectangular cross-section along a line of points (a claw, a strap): at point i it is
    /// width[i] wide along 'side' and thick[i] thick the other way.
    /// </summary>
    public static void Bar(ArenaMeshBuilder b, List<Vector3> path, Vector3 side, float[] width, float[] thick)
    {
        var corners = new Vector3[path.Count, 4];
        for (int i = 0; i < path.Count; i++)
        {
            Vector3 along = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 across = Vector3.Cross(along, side).normalized;
            Vector3 w = side.normalized * (width[i] * 0.5f), t = across * (thick[i] * 0.5f);
            corners[i, 0] = path[i] - w - t; corners[i, 1] = path[i] + w - t; corners[i, 2] = path[i] + w + t; corners[i, 3] = path[i] - w + t;
        }
        for (int i = 0; i + 1 < path.Count; i++)
            for (int k = 0; k < 4; k++)
            {
                int next = (k + 1) % 4;
                Vector3 outward = (corners[i, k] + corners[i, next]) * 0.5f - path[i];
                Quad(b, corners[i, k], corners[i + 1, k], corners[i + 1, next], corners[i, next], outward);
            }
        int last = path.Count - 1;
        Quad(b, corners[0, 0], corners[0, 1], corners[0, 2], corners[0, 3], path[0] - path[1]);
        Quad(b, corners[last, 0], corners[last, 1], corners[last, 2], corners[last, 3], path[last] - path[last - 1]);
    }

    /// <summary>
    /// A chain hanging straight down from 'top': oval links, every other one turned by a quarter.
    /// Returns where it ends.
    /// </summary>
    public static Vector3 Chain(ArenaMeshBuilder b, Vector3 top, float length, float link = 0.15f)
    {
        Matrix4x4 keep = b.Matrix;
        int links = Mathf.Max(1, Mathf.RoundToInt(length / (link * 0.72f)));
        float step = length / links;
        for (int i = 0; i < links; i++)
        {
            // A torus lies flat (in xz): stand it up, stretch it along the chain, turn every other one.
            b.Matrix = keep * Matrix4x4.TRS(top + Vector3.down * ((i + 0.5f) * step), Quaternion.Euler(0f, i % 2 * 90f, 90f), new Vector3(link / 0.112f, 1f, 1f));
            b.Torus(0.045f, 0.011f, 6, 3);
        }
        b.Matrix = keep;
        return top + Vector3.down * length;
    }
}

/// <summary>
/// ArenaMeshBuilder with a colour per vertex, for the shader Quest/Surface: rgb tints the surface (a stone's
/// own shade), a is ambient occlusion (255 = open). Everything built with the arena builder's own shapes
/// (Box, Lathe, Quad, ...) gets the current Tint; QuadShaded gives each corner its own colour.
/// </summary>
public class QuestPaintBuilder : ArenaMeshBuilder
{
    private readonly List<Color32> colors = new List<Color32>();
    private Color32 tint = new Color32(255, 255, 255, 255);

    /// <summary>The colour of every shape added from now on.</summary>
    public Color32 Tint
    {
        get => tint;
        set { Sync(); tint = value; }
    }

    // The arena builder does not know about colours: whatever it has added since the last look gets the Tint.
    private void Sync()
    {
        while (colors.Count < VertexCount) colors.Add(tint);
    }

    /// <summary>A quad (corners clockwise seen from the front) with its own UVs and a colour per corner.</summary>
    public void QuadShaded(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud,
                           Color32 ca, Color32 cb, Color32 cc, Color32 cd)
    {
        Sync();
        QuadUv(a, b, c, d, ua, ub, uc, ud);
        colors.Add(ca); colors.Add(cb); colors.Add(cc); colors.Add(cd);
    }

    /// <summary>The same through four corners in either order: the front looks toward 'facing'.</summary>
    public void QuadFacing(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 facing, Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3,
                           Color32 c0, Color32 c1, Color32 c2, Color32 c3)
    {
        if (Vector3.Dot(Vector3.Cross(p1 - p0, p3 - p0), facing) >= 0f) QuadShaded(p0, p1, p2, p3, u0, u1, u2, u3, c0, c1, c2, c3);
        else QuadShaded(p0, p3, p2, p1, u0, u3, u2, u1, c0, c3, c2, c1);
    }

    /// <summary>
    /// Builds the mesh with its colours. occlusion(position, normal) = 0..1 is multiplied into every vertex's
    /// alpha: the room's own rule for where its creases are (wall meets floor, under a ledge, ...).
    /// </summary>
    public Mesh ToPaintedMesh(string name, Func<Vector3, Vector3, float> occlusion = null)
    {
        Sync();
        Mesh mesh = ToMesh(name);
        if (occlusion != null)
        {
            Vector3[] positions = mesh.vertices, normals = mesh.normals;
            for (int i = 0; i < colors.Count; i++)
            {
                Color32 c = colors[i];
                c.a = (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * Mathf.Clamp01(occlusion(positions[i], normals[i]))), 0, 255);
                colors[i] = c;
            }
        }
        mesh.SetColors(colors);
        return mesh;
    }
}
