using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using L = QuestLevelLayout;

/// <summary>
/// Every procedural mesh of the temple, saved under Assets/Quest/Meshes/Level (names start with Q).
/// This file holds the three targets the wand works on (lantern, plank, crystal) and the stone tones; the
/// rooms are in QuestLevelMeshes.Hall.cs, .Chasm.cs, .Corridor.cs and .Sanctum.cs, the things that are placed
/// several times (urns, chains, banners, ...) in QuestLevelMeshes.Props.cs.
/// Stonework is built with QuestPaintBuilder: its vertex colours give every stone its own shade and darken
/// the creases (shader Quest/Surface; QuestMeshKit has the building blocks).
/// Room meshes are built in world coordinates (their objects stand at the origin); the targets and the
/// props that are placed several times are built around their own origin.
/// Submesh order of each mesh = material order the scene builder assigns (see the comment at each mesh).
/// </summary>
public static partial class QuestLevelMeshes
{
    public static readonly string Folder = QuestPaths.Folder("Meshes", "Level");

    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(Folder);
        Save(Lantern());
        Save(Plank());
        Save(Crystal());
        Props();
        Hall();
        Chasm();
        Corridor();
        Sanctum();
        Act2Meshes();
        Act3Meshes();
        AssetDatabase.SaveAssets();
        Debug.Log("[QuestLevel] Generated the meshes in " + Folder);
    }

    // Acts II and III's meshes (QuestLevelMeshes.Stairs.cs, .Gate.cs / .Yard.cs, .Cave.cs; partial methods).
    static partial void Act2Meshes();
    static partial void Act3Meshes();

    public static Mesh Load(string name)
    {
        return ArenaEditorUtil.Load<Mesh>(Folder + "/" + name + ".asset");
    }

    private static void Save(Mesh mesh)
    {
        ArenaEditorUtil.SaveAsset(mesh, Folder + "/" + mesh.name + ".asset");
    }

    // ------------------------------------------------------------------ the stone's tones
    // Vertex colours multiply the material's colour. M_QBlocks' sandstone is a strong honey by itself, so a
    // grey or blue-black stone needs a tone with much more blue than red in it.

    /// <summary>Honey sandstone: the hall.</summary>
    public static readonly Color Honey = new Color(0.67f, 0.66f, 0.64f);
    /// <summary>Pale cut stone: the inlaid path, the kerbs, plinths and the dais.</summary>
    public static readonly Color Pale = new Color(0.8f, 0.93f, 1f);
    /// <summary>Cool grey: the corridor and the cave's portal.</summary>
    public static readonly Color CoolGrey = new Color(0.31f, 0.47f, 0.95f);
    /// <summary>Blue-black: the sanctum.</summary>
    public static readonly Color Dusk = new Color(0.23f, 0.36f, 0.76f);
    /// <summary>Fired clay: urns.</summary>
    public static readonly Color Clay = new Color(0.7f, 0.42f, 0.36f);
    /// <summary>Flagstones (M_QFlag is a dark stone by itself).</summary>
    public static readonly Color Flag = new Color(0.84f, 0.86f, 0.9f);
    /// <summary>Dark oak for posts and beams (M_QPlank).</summary>
    public static readonly Color DarkOak = new Color(0.42f, 0.36f, 0.33f);
    /// <summary>What shows in the joints: the wall behind the stones.</summary>
    private static Color32 Backing(Color tone) => QuestMeshKit.Tone(tone, 0.4f, 0.45f);

    /// <summary>0 at 'distance' 0, 1 from 'reach' on: how open a point near a crease is.</summary>
    private static float Open(float distance, float reach, float darkest)
    {
        return Mathf.Lerp(darkest, 1f, Smooth(0f, reach, distance));
    }

    // ------------------------------------------------------------------ the three targets

    /// <summary>
    /// The temple lantern, 0.8 m wide and 1.3 m tall, standing on its origin: a bowl on a foot, an iron cage
    /// and a pointed roof. The flame burns in the bowl (QuestLevelLayout.LanternFlame).
    /// Submeshes: 0 iron, 1 bronze.
    /// </summary>
    private static Mesh Lantern()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.5f };
        const float cage = 0.3f, rim = 0.45f, eaves = 0.985f;

        // Iron: the base plate, eight bars from the bowl's rim to the roof, three rings.
        b.Submesh = 0;
        b.Box(new Vector3(0f, 0.02f, 0f), new Vector3(0.46f, 0.04f, 0.46f));
        for (int i = 0; i < 8; i++)
        {
            float a = (i + 0.5f) * Mathf.PI / 4f;
            var around = new Vector3(Mathf.Sin(a) * cage, 0f, Mathf.Cos(a) * cage);
            b.Rod(around + Vector3.up * rim, around + Vector3.up * eaves, 0.011f, 6, false);
        }
        foreach ((float y, float tube) in new[] { (rim + 0.01f, 0.014f), (0.72f, 0.008f), (eaves - 0.01f, 0.014f) })
        {
            b.Place(new Vector3(0f, y, 0f));
            b.Torus(cage, tube, 24, 5);
        }
        b.ResetPlace();

        // Bronze: foot and bowl (outside, rim, inside) as one lathe profile (radius, height).
        b.Submesh = 1;
        b.Lathe(new[]
        {
            new Vector2(0.19f, 0.04f), new Vector2(0.19f, 0.07f), new Vector2(0.1f, 0.12f), new Vector2(0.07f, 0.2f),
            new Vector2(0.09f, 0.27f), new Vector2(0.2f, 0.33f), new Vector2(0.28f, 0.4f), new Vector2(0.315f, rim),
            new Vector2(0.285f, rim), new Vector2(0.24f, 0.4f), new Vector2(0.001f, 0.37f),
        }, 16, true);
        // The roof: eight flat sides, so each one catches the light as a plane. First its underside.
        b.Lathe(new[]
        {
            new Vector2(0.001f, eaves), new Vector2(0.4f, eaves), new Vector2(0.4f, eaves + 0.02f),
            new Vector2(0.15f, 1.19f), new Vector2(0.04f, 1.27f), new Vector2(0.001f, 1.275f),
        }, 8, false, true);
        b.Sphere(new Vector3(0f, 1.3f, 0f), 0.035f, 8, 6);
        return b.ToMesh("QLantern");
    }

    /// <summary>
    /// The plank: three weathered oak boards, chamfered, of uneven length and a little warped, held together
    /// by two battens underneath, two iron straps with rivets and a rope lashing. 1.0 x 0.14 x 5.0 m
    /// (QuestLevelLayout.PlankSize); its origin is its centre and it is long in z, as the gameplay's plank
    /// controller expects. One material (M_QPlank): iron and rope are the wood's texture tinted by vertex colour.
    /// </summary>
    private static Mesh Plank()
    {
        const float metresPerTile = 2.64f;      // one of the texture's eight boards is then 0.33 m wide
        var b = new QuestPaintBuilder { UvScale = metresPerTile };
        Vector3 size = L.PlankSize;
        const float batten = 0.05f, gap = 0.014f;
        float top = size.y * 0.5f, under = top - (size.y - batten);
        float width = (size.x - 2f * gap) / 3f;

        // z of both ends, which board of the texture, how much it bows up in the middle, its shade
        (float z0, float z1, float v0, float bow, float shade)[] boards =
        {
            (-2.44f, 2.5f, 0f, 0.012f, 0.92f), (-2.5f, 2.41f, 0.375f, -0.007f, 1f), (-2.37f, 2.47f, 0.625f, 0.01f, 0.84f),
        };
        for (int i = 0; i < boards.Length; i++)
            Board(b, (i - 1) * (width + gap), width, under, top, boards[i].z0, boards[i].z1, boards[i].v0 - 0.03f, boards[i].bow,
                  QuestMeshKit.Tone(Color.white, boards[i].shade), metresPerTile, i * 0.37f - 0.3f);

        Color iron = new Color(0.17f, 0.16f, 0.17f), hemp = new Color(1f, 0.93f, 0.74f);
        foreach (float z in new[] { -1.55f, 1.55f })
        {
            // A batten across, underneath (its grain runs along x: the builder's own mapping does that).
            b.Tint = QuestMeshKit.Tone(Color.white, 0.6f, 0.6f);
            b.Box(new Vector3(0f, under - batten * 0.5f, z), new Vector3(size.x - 0.05f, batten, 0.13f), true);
            // The strap: over the top and down both sides, a rivet in every board.
            b.Tint = QuestMeshKit.Tone(iron);
            b.Box(new Vector3(0f, top + 0.004f, z), new Vector3(size.x + 0.016f, 0.008f, 0.075f));
            for (int side = -1; side <= 1; side += 2)
                b.Box(new Vector3(side * (size.x * 0.5f + 0.004f), (top + under - batten) * 0.5f, z), new Vector3(0.008f, size.y, 0.075f), true);
            b.Tint = QuestMeshKit.Tone(iron, 1.5f);
            for (int i = -1; i <= 1; i++)
            {
                b.Place(new Vector3(i * (width + gap), top + 0.008f, z));
                b.Lathe(new[] { new Vector2(0.017f, 0f), new Vector2(0.012f, 0.008f), new Vector2(0.001f, 0.011f) }, 6, false, true);
            }
            b.ResetPlace();
        }
        // The lashing: three turns of rope around the whole plank, near one end.
        b.Tint = QuestMeshKit.Tone(hemp);
        for (int turn = 0; turn < 3; turn++)
        {
            float z = 0.52f + turn * 0.034f, x = size.x * 0.5f + 0.012f, y0 = under - 0.012f, y1 = top + 0.012f, slip = turn * 0.004f;
            QuestMeshKit.Rope(b, new List<Vector3>
            {
                new Vector3(-x, y0, z), new Vector3(-x, y1, z + slip), new Vector3(x, y1, z + slip), new Vector3(x, y0, z), new Vector3(-x, y0, z),
            }, 0.014f);
        }
        return b.ToPaintedMesh("QPlank");
    }

    /// <summary>
    /// One board lying along z from z0 to z1 around x = centre: chamfered on top, bowed by 'bow' in the
    /// middle, both ends cut a little askew ('skew'). The texture's u follows the grain (z); v0 picks one of
    /// the boards drawn in the texture.
    /// </summary>
    private static void Board(QuestPaintBuilder b, float centre, float width, float under, float top, float z0, float z1,
                              float v0, float bow, Color32 tone, float metresPerTile, float skew)
    {
        const int steps = 6;
        const float chamfer = 0.012f;
        float h = width * 0.5f;
        // The cross-section, clockwise seen from -z: left side, left chamfer, top, right chamfer, right side, bottom.
        Vector2[] profile =
        {
            new Vector2(-h, under), new Vector2(-h, top - chamfer), new Vector2(-h + chamfer, top),
            new Vector2(h - chamfer, top), new Vector2(h, top - chamfer), new Vector2(h, under),
        };
        Vector3[] outward = { Vector3.left, new Vector3(-1f, 1f, 0f), Vector3.up, new Vector3(1f, 1f, 0f), Vector3.right, Vector3.down };
        Color32 inGap = QuestMeshKit.InCrease(tone, 0.6f, 0.5f);

        Vector3 Point(int k, int station)
        {
            float t = station / (float)steps;
            float z = Mathf.Lerp(z0, z1, t) + (station == 0 || station == steps ? profile[k].x * skew * (station == 0 ? 1f : -0.6f) : 0f);
            float lift = bow * (1f - (2f * t - 1f) * (2f * t - 1f)) + profile[k].x * (t - 0.5f) * 0.02f;     // bowed and a little twisted
            return new Vector3(centre + profile[k].x, profile[k].y + lift, z);
        }
        float across = 0f;
        for (int k = 0; k < profile.Length; k++)
        {
            int next = (k + 1) % profile.Length;
            float step = Vector2.Distance(profile[k], profile[next]);
            // The two long sides stand in the gaps between the boards, the bottom lies on the battens: darker.
            Color32 color = k == 0 || k >= 4 ? inGap : tone;
            for (int station = 0; station < steps; station++)
            {
                Vector3 p0 = Point(k, station), p1 = Point(k, station + 1), p2 = Point(next, station + 1), p3 = Point(next, station);
                Vector2 Uv(Vector3 p, float a) => new Vector2(p.z / metresPerTile, v0 + a / metresPerTile);
                b.QuadFacing(p0, p1, p2, p3, outward[k], Uv(p0, across), Uv(p1, across), Uv(p2, across + step), Uv(p3, across + step),
                             color, color, color, color);
            }
            across += step;
        }
        // The two ends: weathered end grain, darker.
        Color32 end = QuestMeshKit.InCrease(tone, 0.5f, 0.8f);
        foreach (int station in new[] { 0, steps })
        {
            Vector3 facing = station == 0 ? Vector3.back : Vector3.forward;
            Vector2 Uv(Vector3 p) => new Vector2(0.5f + p.y, v0 + (p.x - centre + h) / metresPerTile);
            foreach ((int a, int c, int d, int e) in new[] { (0, 1, 4, 5), (1, 2, 3, 4) })
            {
                Vector3 p0 = Point(a, station), p1 = Point(c, station), p2 = Point(d, station), p3 = Point(e, station);
                b.QuadFacing(p0, p1, p2, p3, facing, Uv(p0), Uv(p1), Uv(p2), Uv(p3), end, end, end, end);
            }
        }
    }

    /// <summary>
    /// The crystal: a hero shard 2.5 m tall with bevelled edges and ten smaller ones leaning out around its
    /// foot, standing on its origin. The contract with the effects' crystal shader: the origin is the foot,
    /// the tallest tip is CrystalHeight up, uv.y = height / CrystalHeight (0..1), vertex colour r = one random
    /// value per facet, flat normals.
    /// </summary>
    private static Mesh Crystal()
    {
        var b = new QuestPaintBuilder();
        var random = new System.Random(5);
        float height = L.CrystalHeight;
        var lean = new Vector3(0.03f, 1f, 0.02f);
        QuestMeshKit.Crystal(b, Vector3.zero, lean, 0.4f, height / lean.normalized.y, random, height, true);
        // angle around the hero (180 = toward the player), lean outward, radius, length, distance from the middle
        (float angle, float lean, float radius, float length, float away)[] satellites =
        {
            (20f, 0.35f, 0.2f, 1.55f, 0.3f), (75f, 0.6f, 0.13f, 0.8f, 0.42f), (130f, 0.5f, 0.17f, 1.15f, 0.36f),
            (175f, 0.8f, 0.11f, 0.62f, 0.46f), (215f, 0.3f, 0.22f, 1.75f, 0.28f), (265f, 0.65f, 0.14f, 0.9f, 0.42f),
            (310f, 0.5f, 0.16f, 1.05f, 0.38f), (345f, 0.9f, 0.1f, 0.55f, 0.48f), (100f, 1.1f, 0.08f, 0.45f, 0.5f),
            (240f, 1.2f, 0.08f, 0.4f, 0.52f),
        };
        foreach ((float angle, float outwardLean, float radius, float length, float away) in satellites)
        {
            float a = angle * Mathf.Deg2Rad;
            var around = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            QuestMeshKit.Crystal(b, around * away, around * outwardLean + Vector3.up, radius, length, random, height);
        }
        return b.ToPaintedMesh("QCrystal");
    }

    // ------------------------------------------------------------------ shared by the rooms

    /// <summary>The iron brackets of a room's wall torches as one mesh.</summary>
    private static Mesh Torches(string name, L.Torch[] torches, float reach)
    {
        var b = new ArenaMeshBuilder { UvScale = 0.5f };
        foreach (L.Torch torch in torches) QuestMeshKit.TorchBracket(b, torch.flame, torch.outOfWall, reach);
        return b.ToMesh(name);
    }

    private static void TorchFlames(List<QuestMeshKit.Flame> flames, L.Torch[] torches)
    {
        foreach (L.Torch torch in torches) QuestMeshKit.TorchFlames(flames, torch.flame, torch.igniteDelay);
    }

    /// <summary>A floor rectangle facing up.</summary>
    private static void Floor(ArenaMeshBuilder b, float x0, float x1, float z0, float z1, float y = 0f)
    {
        b.Quad(new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0));
    }
}
