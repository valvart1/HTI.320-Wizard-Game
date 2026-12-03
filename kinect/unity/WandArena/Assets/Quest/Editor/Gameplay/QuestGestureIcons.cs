using UnityEditor;
using UnityEngine;
using WandQuest;

/// <summary>
/// Paints the HUD's icon atlas, Assets/Quest/Textures/Gameplay/T_QGestureIcons.png (layout: QuestHudAtlas).
/// The gesture icons show the movement, not a rune: thrust = a dot in a ring with short arrows coming out
/// toward the viewer, circle = a round arrow, zigzag = a Z stroke going down with an arrow head, swipe up = an
/// arrow up, the sideways swipe (swipe_side, ready for the Shield's switch) = an arrow sweeping to the side over a
/// short arc. Plus the pointer ring, the progress pips, the keypad, the box on its stand (the code door's card), a
/// plain arrow and a computer keyboard (the code door without a keypad). White line art, the shape in alpha, so the UI tints it.
/// Painted on the CPU with the arena's ArenaRaster (works in batch mode with -nographics).
/// </summary>
public static class QuestGestureIcons
{
    public static readonly string Path = QuestPaths.Folder("Textures", "Gameplay") + "/T_QGestureIcons.png";

    private const float Stroke = 9f;    // line width in pixels (the icons show at 64 px: about 4.5 px there)
    private const float Halo = 3f;

    [MenuItem("Wizard Quest/Generate HUD Icons")]
    public static void Run()
    {
        var atlas = new ArenaRaster(QuestHudAtlas.Width, QuestHudAtlas.Height);
        atlas.Fill(new Color(1f, 1f, 1f, 0f));
        Thrust(atlas, QuestHudAtlas.Origin(0));
        Circle(atlas, QuestHudAtlas.Origin(1));
        Zigzag(atlas, QuestHudAtlas.Origin(2));
        SwipeUp(atlas, QuestHudAtlas.Origin(3));
        SwipeSide(atlas, QuestHudAtlas.Origin(QuestHudAtlas.SwipeSide));
        Keypad(atlas, QuestHudAtlas.Origin(QuestHudAtlas.Keypad));
        Box(atlas, QuestHudAtlas.Origin(QuestHudAtlas.Box));
        PlainArrow(atlas, QuestHudAtlas.Origin(QuestHudAtlas.Arrow));
        Keyboard(atlas, QuestHudAtlas.Origin(QuestHudAtlas.Keyboard));
        PointerRing(atlas, QuestHudAtlas.Origin(QuestHudAtlas.PointerRing));
        Pips(atlas);
        Glow(atlas, QuestHudAtlas.Origin(QuestHudAtlas.Glow));
        atlas.SetRgb(Color.white);
        atlas.Save(Path);

        AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(Path);
        if (importer == null) throw new System.InvalidOperationException("[QuestGestureIcons] No importer for " + Path);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = true;           // drawn at half size: mips keep the lines smooth
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.filterMode = FilterMode.Trilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        Debug.Log("[QuestGestureIcons] Painted " + Path);
    }

    /// <summary>The generated atlas (after Run).</summary>
    public static Texture2D Load() => ArenaEditorUtil.Load<Texture2D>(Path);

    // ---------------------------------------------------------------- the icons (cell coordinates 0..128, y up)

    private static Vector2 P(Vector2Int origin, float x, float y) => new Vector2(origin.x + x, origin.y + y);

    private static void Arrowhead(ArenaRaster r, Vector2 tip, Vector2 direction, float length = 24f, float spread = 32f)
    {
        Vector2 back = -direction.normalized * length;
        r.Line(tip, tip + Rotate(back, spread), Stroke, Halo);
        r.Line(tip, tip + Rotate(back, -spread), Stroke, Halo);
    }

    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        float a = degrees * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    /// <summary>Thrust: the wand's tip seen head-on (a dot in a ring) with four short arrows coming out at you.</summary>
    private static void Thrust(ArenaRaster r, Vector2Int o)
    {
        Vector2 c = P(o, 64f, 64f);
        r.Circle(c, 25f, Stroke, Halo);
        r.Dot(c, 9f, Halo);
        for (int k = 0; k < 4; k++)
        {
            Vector2 d = Rotate(new Vector2(1f, 1f).normalized, 90f * k);
            Vector2 from = c + d * 38f, to = c + d * 56f;
            r.Line(from, to, Stroke * 0.8f, Halo);
            Arrowhead(r, to, d, 13f, 38f);
        }
    }

    /// <summary>Circle: a round arrow, three quarters and a bit of a turn.</summary>
    private static void Circle(ArenaRaster r, Vector2Int o)
    {
        Vector2 c = P(o, 64f, 64f);
        const float radius = 40f, start = 110f, end = 410f;   // counter-clockwise from +x
        r.Circle(c, radius, Stroke, Halo, 1f, start, end);
        float a = end * Mathf.Deg2Rad;
        Vector2 tip = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
        Vector2 tangent = new Vector2(-Mathf.Sin(a), Mathf.Cos(a));
        Arrowhead(r, tip + tangent * 4f, tangent, 24f, 36f);
    }

    /// <summary>Zigzag: a Z-shaped stroke going down, an arrow head at its end.</summary>
    private static void Zigzag(ArenaRaster r, Vector2Int o)
    {
        Vector2[] points = { P(o, 22f, 104f), P(o, 102f, 104f), P(o, 26f, 30f), P(o, 100f, 30f) };
        r.Polyline(points, Stroke, Halo);
        Arrowhead(r, points[3] + new Vector2(4f, 0f), Vector2.right, 22f, 36f);
    }

    /// <summary>Swipe up: an arrow pointing up.</summary>
    private static void SwipeUp(ArenaRaster r, Vector2Int o)
    {
        Vector2 tip = P(o, 64f, 112f);
        r.Line(P(o, 64f, 16f), tip - new Vector2(0f, 3f), Stroke, Halo);
        Arrowhead(r, tip, Vector2.up, 30f, 36f);
    }

    /// <summary>Swipe sideways: a flat arc sweeping from left to right with an arrow head (the tracer runs along it).</summary>
    private static void SwipeSide(ArenaRaster r, Vector2Int o)
    {
        var points = new Vector2[9];
        for (int i = 0; i < points.Length; i++)
        {
            float u = i / (float)(points.Length - 1);
            points[i] = P(o, Mathf.Lerp(16f, 108f, u), 58f + 14f * Mathf.Sin(u * Mathf.PI));
        }
        r.Polyline(points, Stroke, Halo);
        Arrowhead(r, points[points.Length - 1] + new Vector2(3f, -1f), points[points.Length - 1] - points[points.Length - 2], 26f, 36f);
        // two short speed strokes under the arc
        r.Line(P(o, 30f, 38f), P(o, 56f, 38f), Stroke * 0.6f, Halo);
        r.Line(P(o, 46f, 24f), P(o, 72f, 24f), Stroke * 0.6f, Halo);
    }

    /// <summary>The keypad: a rounded slab with a 3 x 4 grid of keys.</summary>
    private static void Keypad(ArenaRaster r, Vector2Int o)
    {
        r.Polyline(new[] { P(o, 28f, 12f), P(o, 100f, 12f), P(o, 100f, 116f), P(o, 28f, 116f) }, Stroke * 0.8f, Halo, 1f, true);
        for (int row = 0; row < 4; row++)
            for (int col = 0; col < 3; col++)
            {
                Vector2 c = P(o, 44f + col * 20f, 96f - row * 24f);
                r.Polyline(new[] { c + new Vector2(-6f, -7f), c + new Vector2(6f, -7f), c + new Vector2(6f, 7f), c + new Vector2(-6f, 7f) }, 4f, 1.5f, 1f, true);
            }
    }

    /// <summary>The box on its stand: a case with its keypad and two lights on top of a post with a foot.</summary>
    private static void Box(ArenaRaster r, Vector2Int o)
    {
        r.Polyline(new[] { P(o, 18f, 64f), P(o, 110f, 64f), P(o, 110f, 112f), P(o, 18f, 112f) }, Stroke * 0.8f, Halo, 1f, true);
        for (int row = 0; row < 2; row++)
            for (int col = 0; col < 3; col++)
                r.Dot(P(o, 34f + col * 14f, 98f - row * 16f), 4f, 1.5f);
        r.Dot(P(o, 86f, 98f), 7f, 2f);
        r.Dot(P(o, 86f, 78f), 5f, 2f);
        r.Line(P(o, 64f, 62f), P(o, 64f, 20f), Stroke * 0.8f, Halo);
        r.Line(P(o, 40f, 16f), P(o, 88f, 16f), Stroke * 0.8f, Halo);
    }

    /// <summary>A computer keyboard seen from above: a wide slab, three rows of keys and a space bar.</summary>
    private static void Keyboard(ArenaRaster r, Vector2Int o)
    {
        r.Polyline(new[] { P(o, 8f, 30f), P(o, 120f, 30f), P(o, 120f, 98f), P(o, 8f, 98f) }, Stroke * 0.8f, Halo, 1f, true);
        for (int row = 0; row < 3; row++)
        {
            int keys = row == 2 ? 6 : 7;
            float x0 = row == 1 ? 25f : row == 2 ? 30f : 20f;
            for (int k = 0; k < keys; k++)
            {
                Vector2 c = P(o, x0 + k * 14.5f, 84f - row * 15f);
                r.Polyline(new[] { c + new Vector2(-4.5f, -4.5f), c + new Vector2(4.5f, -4.5f), c + new Vector2(4.5f, 4.5f), c + new Vector2(-4.5f, 4.5f) }, 3.5f, 1.2f, 1f, true);
            }
        }
        r.Polyline(new[] { P(o, 40f, 37f), P(o, 88f, 37f), P(o, 88f, 45f), P(o, 40f, 45f) }, 3.5f, 1.2f, 1f, true);
    }

    /// <summary>A plain arrow pointing right (the HUD turns it: toward the box, down for "lower your wand").</summary>
    private static void PlainArrow(ArenaRaster r, Vector2Int o)
    {
        Vector2 tip = P(o, 110f, 64f);
        r.Line(P(o, 18f, 64f), tip - new Vector2(3f, 0f), Stroke, Halo);
        Arrowhead(r, tip, Vector2.right, 30f, 36f);
    }

    /// <summary>The pointer: a thin ring with a soft glow and a small dot in the middle.</summary>
    private static void PointerRing(ArenaRaster r, Vector2Int o)
    {
        Vector2 c = P(o, 64f, 64f);
        r.Circle(c, 46f, 6f, 10f);
        r.Dot(c, 5f, 4f);
    }

    /// <summary>A filled diamond (done) and an outlined one (to do).</summary>
    private static void Pips(ArenaRaster r)
    {
        Vector2Int done = QuestHudAtlas.Origin(QuestHudAtlas.PipDone), open = QuestHudAtlas.Origin(QuestHudAtlas.PipOpen);
        Vector2 c = P(done, 64f, 64f);
        for (float s = 0f; s <= 40f; s += 4f)
            r.Polyline(Diamond(c, s), 6f, 0f, 1f, true);
        r.Polyline(Diamond(P(open, 64f, 64f), 38f), 10f, 2f, 1f, true);
    }

    private static Vector2[] Diamond(Vector2 c, float size)
    {
        return new[] { c + new Vector2(0f, size), c + new Vector2(size, 0f), c + new Vector2(0f, -size), c + new Vector2(-size, 0f) };
    }

    /// <summary>A soft round glow (for backgrounds that should not have edges).</summary>
    private static void Glow(ArenaRaster r, Vector2Int o)
    {
        for (int y = 0; y < QuestHudAtlas.CellPixels; y++)
            for (int x = 0; x < QuestHudAtlas.CellPixels; x++)
            {
                float dx = (x + 0.5f - 64f) / 60f, dy = (y + 0.5f - 64f) / 60f;
                float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                int i = (o.y + y) * r.Width + o.x + x;
                r.A[i] = d * d;
            }
    }
}
