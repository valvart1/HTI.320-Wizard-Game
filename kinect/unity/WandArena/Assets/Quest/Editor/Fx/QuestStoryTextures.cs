using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The textures of the dragon storyline's effects (Build 1), painted with the arena's ArenaRaster and saved as PNG
/// under Assets/Quest/Textures/Fx next to QuestFxTextures' (white line art with the shape in the alpha channel,
/// unless said otherwise):
///  - T_QFxShieldDisc: the Shield's disc, silver-white runes in concentric rings with the middle open (no
///    hexagons: those mark Disintegration's targets);
///  - T_QFxWardCrackle: the ward hit, gold cracks of light from an empty middle out to the edges (the card covers
///    the screen at the ward; its middle third stays clear);
///  - T_QFxNumerals: the digits 1-9 in a 3 x 3 grid for the code on the hall's door: r = the stroke's hot core,
///    g = its halo, b = the charred groove (Quest/Numeral reads the three).
/// </summary>
public static class QuestStoryTextures
{
    public const string ShieldDisc = "T_QFxShieldDisc";
    public const string WardCrackle = "T_QFxWardCrackle";
    public const string Numerals = "T_QFxNumerals";
    /// <summary>The numeral atlas: 3 x 3 cells of this many pixels (2:3, the door's cards).</summary>
    public const int CellWidth = 192, CellHeight = 288;

    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(QuestFxTextures.Folder);
        PaintShieldDisc().Save(QuestFxTextures.Path(ShieldDisc));
        PaintWardCrackle().Save(QuestFxTextures.Path(WardCrackle));
        PaintNumerals().Save(QuestFxTextures.Path(Numerals));
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        QuestFxTextures.Configure(QuestFxTextures.Path(ShieldDisc), true, TextureWrapMode.Clamp, true);
        QuestFxTextures.Configure(QuestFxTextures.Path(WardCrackle), true, TextureWrapMode.Clamp, true);
        QuestFxTextures.Configure(QuestFxTextures.Path(Numerals), false, TextureWrapMode.Clamp, true);
    }

    private static Vector2 OnCircle(Vector2 centre, float radius, float degrees)
    {
        float a = degrees * Mathf.Deg2Rad;
        return centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
    }

    // ------------------------------------------------------------------ the Shield's disc

    /// <summary>
    /// Concentric rings: a double outer ring, a band of 24 runes, a ring with fine ticks, a band of 16 smaller runes
    /// and an inner ring; nothing inside a quarter of the width, so the fire behind it stays visible.
    /// </summary>
    private static ArenaRaster PaintShieldDisc()
    {
        const int size = 1024;
        var r = new ArenaRaster(size, size);
        var c = new Vector2(size * 0.5f, size * 0.5f);
        r.Circle(c, 0.482f * size, 5f, 9f);
        r.Circle(c, 0.458f * size, 2.2f, 4f);
        for (int i = 0; i < 24; i++)
        {
            float degrees = i * 15f;
            QuestFxTextures.Rune(r, i * 5 + 3, OnCircle(c, 0.414f * size, degrees), 0.056f * size, degrees - 90f, 3.4f, 5f);
        }
        r.Circle(c, 0.37f * size, 3.4f, 6f);
        for (int k = 0; k < 72; k++)
            r.Line(OnCircle(c, 0.343f * size, k * 5f), OnCircle(c, (k % 3 == 0 ? 0.362f : 0.354f) * size, k * 5f), 2f, 2f);
        r.Circle(c, 0.334f * size, 2.2f, 4f);
        for (int i = 0; i < 16; i++)
        {
            float degrees = i * 22.5f + 11.25f;
            QuestFxTextures.Rune(r, i * 3 + 11, OnCircle(c, 0.298f * size, degrees), 0.04f * size, degrees + 90f, 2.6f, 4f);
        }
        r.Circle(c, 0.262f * size, 4f, 8f);
        // Four short spokes between the two inner rings hold it together.
        for (int k = 0; k < 4; k++)
            r.Line(OnCircle(c, 0.268f * size, 45f + k * 90f), OnCircle(c, 0.33f * size, 45f + k * 90f), 2.4f, 3f);
        r.SetRgb(Color.white);
        return r;
    }

    // ------------------------------------------------------------------ the ward hit

    /// <summary>
    /// Cracks of light running from the rim of an empty middle (an ellipse over the middle third of the card)
    /// to the card's edges, with forks; a broken ring where the fire struck. 2:1, stretched over the screen.
    /// </summary>
    private static ArenaRaster PaintWardCrackle()
    {
        const int width = 1024, height = 512;
        var r = new ArenaRaster(width, height);
        var c = new Vector2(width * 0.5f, height * 0.5f);
        // The clear middle (polish, 22 Nov: the cracks crossed the middle and the first ward hit's caption): an
        // ellipse of +-0.36 of the card each way (the card is 1.1 x the screen: +-0.40 of the screen), so the cracks
        // live only in the frame round the picture and the caption under the middle stays readable.
        var hole = new Vector2(width * 0.36f, height * 0.36f);
        var rng = new System.Random(4471);
        float Rand() => (float)rng.NextDouble();

        // The broken ring of the impact around the hole.
        for (int k = 0; k < 64; k++)
        {
            if (Rand() < 0.25f) continue;
            float a0 = k * 360f / 64f, a1 = a0 + 360f / 64f * (0.5f + Rand() * 0.5f);
            float s0 = 1.03f + Rand() * 0.05f, s1 = 1.03f + Rand() * 0.05f;
            r.Line(Ellipse(c, hole * s0, a0), Ellipse(c, hole * s1, a1), 1.6f, 3f, 0.7f);
        }
        // Bolts outward from the ring: thin cracks, not lightning.
        const int bolts = 22;
        for (int b = 0; b < bolts; b++)
        {
            float angle = (b + Rand() * 0.6f) * 360f / bolts;
            Vector2 start = Ellipse(c, hole * 1.05f, angle);
            Vector2 dir = (start - c).normalized;
            Bolt(r, rng, start, dir, 1.7f, 3f, 1f, 0, width, height);
        }
        // Whatever wandered back inward is cut away: nothing inside the ellipse, a soft edge just outside it.
        r.MapAlpha((u, v, a) =>
        {
            float x = (u - 0.5f) / 0.36f, y = (v - 0.5f) / 0.36f;
            float e = Mathf.Sqrt(x * x + y * y);
            return a * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((e - 1f) / 0.12f));
        });
        r.SetRgb(Color.white);
        return r;
    }

    private static Vector2 Ellipse(Vector2 centre, Vector2 radii, float degrees)
    {
        float a = degrees * Mathf.Deg2Rad;
        return centre + new Vector2(Mathf.Cos(a) * radii.x, Mathf.Sin(a) * radii.y);
    }

    // A jagged crack walking outward until it leaves the picture; it may fork once or twice.
    private static void Bolt(ArenaRaster r, System.Random rng, Vector2 p, Vector2 dir, float width, float glow, float strength, int depth, int w, int h)
    {
        float Rand() => (float)rng.NextDouble();
        int steps = 0;
        while (p.x > -20 && p.x < w + 20 && p.y > -20 && p.y < h + 20 && steps++ < 60)
        {
            float turn = (Rand() - 0.5f) * 0.8f;
            Vector2 d = new Vector2(dir.x * Mathf.Cos(turn) - dir.y * Mathf.Sin(turn), dir.x * Mathf.Sin(turn) + dir.y * Mathf.Cos(turn));
            Vector2 next = p + d * (14f + Rand() * 18f);
            r.Line(p, next, width, glow, strength);
            p = next;
            if (depth < 2 && Rand() < 0.08f)
            {
                float fork = (Rand() < 0.5f ? -1f : 1f) * (0.4f + Rand() * 0.4f);
                var fd = new Vector2(dir.x * Mathf.Cos(fork) - dir.y * Mathf.Sin(fork), dir.x * Mathf.Sin(fork) + dir.y * Mathf.Cos(fork));
                Bolt(r, rng, p, fd, width * 0.6f, glow * 0.7f, strength * 0.8f, depth + 1, w, h);
            }
            width = Mathf.Max(1.4f, width * 0.985f);
        }
    }

    // ------------------------------------------------------------------ the numerals

    // The digits 1-9 as strokes in a unit box (x right, y up): polylines and arcs (centre x, y, radii, from, to degrees).
    private static List<Vector2[]> Digit(int digit)
    {
        var strokes = new List<Vector2[]>();
        void Poly(params float[] xy)
        {
            var points = new Vector2[xy.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]);
            strokes.Add(points);
        }
        void Arc(float cx, float cy, float rx, float ry, float a0, float a1)
        {
            int steps = Mathf.Max(6, Mathf.CeilToInt(Mathf.Abs(a1 - a0) / 8f));
            var points = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(a0, a1, i / (float)steps) * Mathf.Deg2Rad;
                points[i] = new Vector2(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry);
            }
            strokes.Add(points);
        }
        switch (digit)
        {
            case 1: Poly(0.52f, 0.08f, 0.52f, 0.92f, 0.3f, 0.74f); Poly(0.34f, 0.08f, 0.7f, 0.08f); break;
            case 2: Arc(0.5f, 0.69f, 0.26f, 0.21f, 165f, -25f); Poly(0.736f, 0.6f, 0.24f, 0.08f, 0.78f, 0.08f); break;
            case 3: Arc(0.49f, 0.715f, 0.24f, 0.195f, 150f, -90f); Arc(0.49f, 0.305f, 0.27f, 0.215f, 90f, -150f); break;
            case 4: Poly(0.63f, 0.08f, 0.63f, 0.92f, 0.2f, 0.34f, 0.82f, 0.34f); break;
            case 5: Poly(0.74f, 0.92f, 0.33f, 0.92f, 0.29f, 0.56f); Arc(0.5f, 0.33f, 0.27f, 0.25f, 128f, -150f); break;
            case 6: Arc(0.54f, 0.52f, 0.28f, 0.4f, 72f, 205f); Arc(0.5f, 0.3f, 0.25f, 0.22f, 0f, 360f); break;
            case 7: Poly(0.22f, 0.92f, 0.78f, 0.92f, 0.42f, 0.08f); break;
            case 8: Arc(0.5f, 0.72f, 0.21f, 0.185f, 0f, 360f); Arc(0.5f, 0.3f, 0.265f, 0.22f, 0f, 360f); break;
            default: Arc(0.5f, 0.69f, 0.25f, 0.22f, 0f, 360f); Arc(0.46f, 0.52f, 0.29f, 0.42f, 30f, -112f); break;
        }
        return strokes;
    }

    /// <summary>
    /// The 3 x 3 atlas of the digits 1-9 (cell i = digit i + 1, left to right, then top to bottom as in a texture:
    /// row 0 at v = 1). r: the stroke's core; g: its halo; b: the charred groove, wider and ragged.
    /// </summary>
    private static ArenaRaster PaintNumerals()
    {
        int w = CellWidth * 3, h = CellHeight * 3;
        var atlas = new ArenaRaster(w, h);
        for (int digit = 1; digit <= 9; digit++)
        {
            int cell = digit - 1, col = cell % 3, row = cell / 3;
            var core = new ArenaRaster(CellWidth, CellHeight);
            var groove = new ArenaRaster(CellWidth, CellHeight);
            // The glyph fills the middle 76 % of the cell's height.
            float scale = CellHeight * 0.76f, left = (CellWidth - scale * 0.72f) * 0.5f, bottom = CellHeight * 0.12f;
            Vector2 ToPixels(Vector2 p) => new Vector2(left + p.x * scale * 0.72f, bottom + p.y * scale);
            foreach (Vector2[] stroke in Digit(digit))
            {
                var points = new Vector2[stroke.Length];
                for (int i = 0; i < points.Length; i++) points[i] = ToPixels(stroke[i]);
                core.Polyline(points, CellHeight * 0.055f, 0f);
                groove.Polyline(points, CellHeight * 0.11f, CellHeight * 0.03f);
            }
            var halo = new ArenaRaster(CellWidth, CellHeight);
            System.Array.Copy(core.A, halo.A, core.A.Length);
            halo.Blur(CellHeight * 0.035f);
            // Copy into the atlas: texture rows go up, the first row of digits is at the top.
            int x0 = col * CellWidth, y0 = (2 - row) * CellHeight;
            for (int y = 0; y < CellHeight; y++)
                for (int x = 0; x < CellWidth; x++)
                {
                    int s = y * CellWidth + x, d = (y + y0) * w + x + x0;
                    float rough = 0.75f + 0.5f * ArenaRaster.Fbm((x + x0) / (float)w, (y + y0) / (float)h, 24, 3, 7);
                    atlas.R[d] = core.A[s];
                    atlas.G[d] = Mathf.Clamp01(halo.A[s] * 2.2f);
                    atlas.B[d] = Mathf.Clamp01(groove.A[s] * rough);
                    atlas.A[d] = Mathf.Max(core.A[s], groove.A[s]);
                }
        }
        return atlas;
    }
}
