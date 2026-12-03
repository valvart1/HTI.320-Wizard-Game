using System.Collections.Generic;
using UnityEngine;
using L = QuestLevelLayout;

// What the rooms share: the floors' flagstones and the inlaid path, plinths, urns, and the props that are
// their own meshes because they are placed several times or sway (banner, chain).
public static partial class QuestLevelMeshes
{
    private static void Props()
    {
        Save(Banner());
        Save(ChainWithCenser());
    }

    // ------------------------------------------------------------------ floors

    /// <summary>The flagstones' faces lie at y = 0 (the game's floor); the joints between them are this deep.</summary>
    private const float FloorJoint = 0.02f;
    /// <summary>Between the pale path and the flagstones runs a narrow joint with the brass line in it.</summary>
    private const float PathBorder = 0.09f;

    /// <summary>The floor as a frame for stonework: x to the right, the frame's "up" is +z, stones stand up out of the joints.</summary>
    private static QuestMeshKit.Frame FloorFrame(float y = -FloorJoint)
    {
        return new QuestMeshKit.Frame(new Vector3(0f, y, 0f), Vector3.right, Vector3.forward);
    }

    /// <summary>
    /// Worn flagstones over x0..x1, z0..z1 in courses across the way, some of them cracked, on the dark bed
    /// that shows in the joints. With 'path' the strip down the middle is left free for InlaidPath.
    /// Goes into the builder's current submesh (M_QFlag).
    /// </summary>
    private static void Flagstones(QuestPaintBuilder b, float x0, float x1, float z0, float z1, int seed, bool path = true)
    {
        b.Tint = Backing(Flag);
        Floor(b, x0, x1, z0, z1, -FloorJoint);
        float strip = L.PathHalfWidth + PathBorder;
        if (!path || x0 > -strip || x1 < strip)
        {
            QuestMeshKit.Masonry(b, FloorFrame(), x0, x1, z0, z1, 0.85f, 0.7f, 1.4f, Flag, seed, null, FloorJoint, null, 0.07f);
            return;
        }
        QuestMeshKit.Masonry(b, FloorFrame(), x0, -strip, z0, z1, 0.85f, 0.7f, 1.4f, Flag, seed, null, FloorJoint, null, 0.07f);
        QuestMeshKit.Masonry(b, FloorFrame(), strip, x1, z0, z1, 0.85f, 0.7f, 1.4f, Flag, seed + 1, null, FloorJoint, null, 0.07f);
    }

    /// <summary>
    /// The pale path that leads through the temple, from z0 to z1 around x = 0: big slabs (submesh
    /// 'stoneSubmesh', M_QBlocks), a brass line along each side and a brass rune inlaid every few metres
    /// (submesh 'brassSubmesh', M_QBronze).
    /// </summary>
    private static void InlaidPath(QuestPaintBuilder b, float z0, float z1, int seed, int stoneSubmesh = 1, int brassSubmesh = 2)
    {
        var random = new System.Random(seed);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        float uvScale = b.UvScale;
        b.Submesh = stoneSubmesh;
        b.UvScale = 1.6f;
        for (float z = z0; z < z1 - 0.01f;)
        {
            float length = Mathf.Min(Rand(0.95f, 1.5f), z1 - z);
            if (z1 - (z + length) < 0.5f) length = z1 - z;
            QuestMeshKit.Block(b, FloorFrame(), new Rect(-L.PathHalfWidth, z, 2f * L.PathHalfWidth, length), FloorJoint * Rand(0.95f, 1.2f), 0.02f,
                               QuestMeshKit.BlockTone(Pale, random, 0.22f), random, Rand(0f, 1f) < 0.25f ? 0.08f : 0f);
            z += length;
        }
        b.Submesh = brassSubmesh;
        b.UvScale = 0.5f;
        BrassLines(b, z0, z1);
        QuestMeshKit.Frame top = FloorFrame(0.004f);
        int rune = seed;
        for (float z = z0 + 1.3f; z < z1 - 0.6f; z += 2.4f) QuestMeshKit.Rune(b, top, new Vector2(0f, z), 0.36f, rune++, 0.004f);
        b.Submesh = 0;
        b.UvScale = uvScale;
    }

    /// <summary>The brass line along each side of the path from z0 to z1, by itself (into the builder's current submesh).</summary>
    private static void BrassLines(QuestPaintBuilder b, float z0, float z1)
    {
        b.Tint = new Color32(255, 255, 255, 255);
        QuestMeshKit.Frame top = FloorFrame(0.004f);
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * (L.PathHalfWidth + PathBorder * 0.5f);
            QuestMeshKit.Quad(b, top.Point(x - 0.025f, z0), top.Point(x - 0.025f, z1), top.Point(x + 0.025f, z1), top.Point(x + 0.025f, z0), Vector3.up);
        }
    }

    // ------------------------------------------------------------------ plinths and urns

    /// <summary>
    /// A carved stone plinth standing on 'foot', 'width' square and 'height' tall: a stepped base, a die with
    /// a carved rune on each side, a moulded cap. Wears the given tone (each tier its own shade of it).
    /// </summary>
    private static void Plinth(QuestPaintBuilder b, Vector3 foot, float width, float height, Color tone, int seed, bool runes = true)
    {
        var random = new System.Random(seed);
        Matrix4x4 keep = b.Matrix;
        b.Matrix = keep * Matrix4x4.Translate(foot);
        float baseHeight = Mathf.Min(0.14f, height * 0.18f), cap = Mathf.Min(0.1f, height * 0.14f), neck = cap * 0.6f;
        b.Tint = QuestMeshKit.BlockTone(tone, random);
        QuestMeshKit.Stone(b, new Vector3(0f, baseHeight * 0.5f, 0f), new Vector3(width + 0.18f, baseHeight, width + 0.18f), 0.025f);
        b.Tint = QuestMeshKit.BlockTone(tone, random);
        QuestMeshKit.Stone(b, new Vector3(0f, baseHeight + 0.035f, 0f), new Vector3(width + 0.07f, 0.07f, width + 0.07f), 0.02f);
        float dieBottom = baseHeight + 0.07f, dieTop = height - cap - neck;
        b.Tint = QuestMeshKit.BlockTone(tone, random);
        QuestMeshKit.Stone(b, new Vector3(0f, (dieBottom + dieTop) * 0.5f, 0f), new Vector3(width - 0.06f, dieTop - dieBottom, width - 0.06f), 0.03f);
        b.Tint = QuestMeshKit.BlockTone(tone, random);
        QuestMeshKit.Stone(b, new Vector3(0f, dieTop + neck * 0.5f, 0f), new Vector3(width + 0.03f, neck, width + 0.03f), 0.018f);
        QuestMeshKit.Stone(b, new Vector3(0f, height - cap * 0.5f, 0f), new Vector3(width + 0.14f, cap, width + 0.14f), 0.025f);
        // A rune cut into each side of the die (dark: the carving lies in shadow).
        b.Tint = QuestMeshKit.Tone(tone, 0.3f, 0.5f);
        float half = (width - 0.06f) * 0.5f + 0.003f, size = Mathf.Min(width * 0.42f, (dieTop - dieBottom) * 0.6f);
        for (int side = 0; runes && side < 4; side++)
        {
            Quaternion turn = Quaternion.Euler(0f, side * 90f, 0f);
            var face = new QuestMeshKit.Frame(turn * new Vector3(0f, (dieBottom + dieTop) * 0.5f, -half), turn * Vector3.right, Vector3.up);
            QuestMeshKit.Rune(b, face, Vector2.zero, size, seed + side * 3, 0f);
        }
        b.Matrix = keep;
    }

    /// <summary>A clay urn standing on 'foot' (smooth, turned on a wheel).</summary>
    private static void Urn(QuestPaintBuilder b, Vector3 foot, float height, float shade = 1f)
    {
        Matrix4x4 keep = b.Matrix;
        b.Matrix = keep * Matrix4x4.TRS(foot, Quaternion.identity, Vector3.one * height);
        b.Tint = QuestMeshKit.Tone(Clay, shade);
        b.Lathe(new[]
        {
            new Vector2(0.14f, 0f), new Vector2(0.16f, 0.03f), new Vector2(0.12f, 0.08f), new Vector2(0.2f, 0.3f), new Vector2(0.26f, 0.55f),
            new Vector2(0.22f, 0.78f), new Vector2(0.12f, 0.9f), new Vector2(0.13f, 0.95f), new Vector2(0.17f, 1f),
        }, 14, true);
        // The inside of the mouth: dark.
        b.Tint = QuestMeshKit.Tone(Clay, 0.25f, 0.4f);
        b.Lathe(new[] { new Vector2(0.17f, 1f), new Vector2(0.13f, 1f), new Vector2(0.1f, 0.9f), new Vector2(0.001f, 0.86f) }, 14, true);
        b.Matrix = keep;
    }

    /// <summary>A drum of a fallen pillar lying on the floor: 'at' is its middle, 'yaw' the way its axis points.</summary>
    private static void FallenDrum(QuestPaintBuilder b, Vector3 at, float yaw, float radius, float length, Color32 tone, float roll = 0f)
    {
        Matrix4x4 keep = b.Matrix;
        b.Matrix = keep * Matrix4x4.TRS(at, Quaternion.Euler(roll, yaw, 90f), Vector3.one);
        b.Tint = tone;
        b.Lathe(new[]
        {
            new Vector2(radius - 0.015f, -length * 0.5f), new Vector2(radius, -length * 0.5f + 0.018f),
            new Vector2(radius, length * 0.5f - 0.018f), new Vector2(radius - 0.015f, length * 0.5f),
        }, 16);
        b.Tint = QuestMeshKit.InCrease(tone, 0.8f, 0.8f);
        b.Disc(length * 0.5f, radius - 0.015f, 16);
        b.Matrix = b.Matrix * Matrix4x4.Rotate(Quaternion.Euler(180f, 0f, 0f));
        b.Disc(length * 0.5f, radius - 0.015f, 16);
        b.Matrix = keep;
    }

    // ------------------------------------------------------------------ props with their own mesh

    /// <summary>
    /// A banner hanging from a bronze rod: the origin is the middle of the rod, the cloth hangs down in heavy
    /// folds and ends in two tails; a bronze rune is sewn on. It faces -z. Submeshes: 0 cloth, 1 bronze.
    /// </summary>
    private static Mesh Banner()
    {
        var b = new QuestPaintBuilder { UvScale = 0.9f };
        const float half = 0.42f, length = 3.1f;
        const int columns = 8, rows = 6;
        Vector3 Cloth(int column, int row)
        {
            float x = Mathf.Lerp(-half, half, column / (float)columns), t = row / (float)rows;
            float bottom = -length + (half - Mathf.Abs(x)) * 0.75f;                 // the notch between the two tails
            float fold = Mathf.Sin(x * 11f) * 0.035f * (0.3f + 0.7f * t);            // deeper folds toward the bottom
            return new Vector3(x * (1f - 0.04f * t), Mathf.Lerp(-0.03f, bottom, t), -0.03f - fold);
        }
        b.Submesh = 0;
        for (int column = 0; column < columns; column++)
            for (int row = 0; row < rows; row++)
                QuestMeshKit.Quad(b, Cloth(column, row), Cloth(column, row + 1), Cloth(column + 1, row + 1), Cloth(column + 1, row), Vector3.back);
        b.Submesh = 1;
        b.UvScale = 0.5f;
        b.Rod(new Vector3(-half - 0.1f, 0f, -0.03f), new Vector3(half + 0.1f, 0f, -0.03f), 0.022f, 8);
        foreach (float x in new[] { -half - 0.1f, half + 0.1f }) b.Sphere(new Vector3(x, 0f, -0.03f), 0.04f, 8, 6);
        var front = new QuestMeshKit.Frame(new Vector3(0f, -1.15f, -0.075f), Vector3.right, Vector3.up);
        QuestMeshKit.Rune(b, front, Vector2.zero, 0.62f, 4, 0f);
        QuestMeshKit.Rune(b, front, new Vector2(0f, -0.72f), 0.3f, 5, 0f);
        return b.ToPaintedMesh("QBanner");
    }

    /// <summary>Length of the chain mesh; its censer hangs below.</summary>
    public const float ChainLength = 5.6f;

    /// <summary>
    /// An iron chain hanging down from its origin with a bronze censer at its end (a bowl under a pierced
    /// lid). Four of them hang from the sanctum's dome. Submeshes: 0 iron, 1 bronze.
    /// </summary>
    private static Mesh ChainWithCenser()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.5f };
        Vector3 end = QuestMeshKit.Chain(b, Vector3.zero, ChainLength);
        // Three short chains spread from the end to the censer's rim.
        Vector3 bowl = end + Vector3.down * 0.34f;
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.PI * 2f / 3f;
            b.Rod(end, bowl + new Vector3(Mathf.Sin(a) * 0.16f, 0.1f, Mathf.Cos(a) * 0.16f), 0.007f, 4, false);
        }
        b.Submesh = 1;
        b.Place(bowl);
        b.Lathe(new[]
        {
            new Vector2(0.001f, -0.2f), new Vector2(0.05f, -0.19f), new Vector2(0.06f, -0.13f), new Vector2(0.15f, -0.04f), new Vector2(0.18f, 0.06f),
            new Vector2(0.17f, 0.1f), new Vector2(0.15f, 0.1f), new Vector2(0.12f, 0.02f), new Vector2(0.001f, -0.02f),
        }, 14, true);
        b.Lathe(new[] { new Vector2(0.13f, 0.11f), new Vector2(0.1f, 0.2f), new Vector2(0.04f, 0.27f), new Vector2(0.001f, 0.31f) }, 8, false, true);
        b.ResetPlace();
        return b.ToMesh("QChain");
    }
}
