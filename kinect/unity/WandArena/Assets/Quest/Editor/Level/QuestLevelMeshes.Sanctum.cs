using System.Collections.Generic;
using UnityEngine;
using L = QuestLevelLayout;

// Room3_Sanctum: an eight-sided chamber of blue-black stone under a ribbed dome, the crystal's dais in the
// middle, and everything that only shines once the crystal is restored (rune ring, light channels, dome
// ribs, wall crystals). The floor is laid in rings around the dais, with the rune ring and the eight
// channels carved into it: dark before, filled with light after.
public static partial class QuestLevelMeshes
{
    /// <summary>The light channels in the floor run from the rune ring to the walls (distance from the centre).</summary>
    public const float ChannelStart = L.RuneRingRadius + 0.1f, ChannelEnd = L.SanctumApothem - 0.15f;
    /// <summary>Height of the DomeRibs object: the mesh is built around this point above the sanctum's centre.</summary>
    public const float DomeRibsHeight = 8.7f;
    /// <summary>The rune ring's inner edge, and half the width of a channel's trough in the floor.</summary>
    private const float RuneRingInner = L.RuneRingRadius * 0.74f, ChannelHalf = 0.16f;
    /// <summary>The far wall's round panel, where the sigil appears.</summary>
    private static readonly Vector2 SigilCentre = new Vector2(0f, 3.3f);
    private const float SigilRadius = 2.15f;

    private static float SanctumHalfWall => L.SanctumApothem * Mathf.Tan(Mathf.PI / 8f);     // half the length of one wall

    private static void Sanctum()
    {
        Save(SanctumFloor());
        Save(SanctumWalls());
        Save(SanctumDome());
        Save(Dais());
        Save(DaisRunes());
        Save(CrystalCradle());
        Save(WallCrystals());
        Save(RuneRing());
        Save(Channel());
        Save(DomeRibs());
        Save(SanctumCandles());
        Save(SanctumFlames());
    }

    /// <summary>
    /// Submeshes: 0 flagstones in rings (M_QFlag), 1 pale stone: the border and the rune band around the dais
    /// and the path from the corridor (M_QBlocks), 2 brass (M_QBronze).
    /// </summary>
    private static Mesh SanctumFloor()
    {
        var b = new QuestPaintBuilder { UvScale = 1.4f };
        var random = new System.Random(81);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        Vector3 centre = L.SanctumCentre;
        float corner = L.SanctumApothem / Mathf.Cos(Mathf.PI / 8f);
        const float eighth = Mathf.PI / 4f;

        // The bed that shows in the joints, the channels and the ring's grooves: an eight-sided disc, turned
        // by half a side so its flat edges lie under the walls.
        b.Tint = Backing(Flag);
        b.Place(centre + Vector3.down * FloorJoint, Quaternion.Euler(0f, 22.5f, 0f), Vector3.one);
        b.Disc(0f, corner + 0.8f, 8);
        b.ResetPlace();

        var floor = new QuestMeshKit.Frame(centre + Vector3.down * FloorJoint, Vector3.right, Vector3.forward);
        Vector2 Polar(float r, float a) => new Vector2(Mathf.Sin(a) * r, Mathf.Cos(a) * r);

        // ---- flagstones in rings, sector by sector between the channels. A channel's trough has straight
        //      sides, so the angle a stone keeps away from it grows toward the middle. The channel toward
        //      the entrance (4) lies in the pale path, which is wider.
        float Clear(int channel) => (channel % 8 == 4 ? L.PathHalfWidth + PathBorder : ChannelHalf);
        float[] rings = { L.RuneRingRadius + 0.12f, 4.6f, 5.5f, 6.4f, 7.3f, 8.2f, corner + 0.7f };
        for (int sector = 0; sector < 8; sector++)
            for (int ring = 0; ring + 1 < rings.Length; ring++)
            {
                float r0 = rings[ring], r1 = rings[ring + 1];
                float From(float r) => sector * eighth + Mathf.Asin(Clear(sector) / r);
                float To(float r) => (sector + 1) * eighth - Mathf.Asin(Clear(sector + 1) / r);
                int count = Mathf.Max(1, Mathf.RoundToInt((To(r0) - From(r0)) * (r0 + r1) * 0.5f / Rand(0.95f, 1.25f)));
                for (int i = 0; i < count; i++)
                {
                    float t0 = i / (float)count, t1 = (i + 1) / (float)count;
                    QuestMeshKit.Block(b, floor, Polar(r0, Mathf.Lerp(From(r0), To(r0), t0)), Polar(r1, Mathf.Lerp(From(r1), To(r1), t0)),
                                       Polar(r1, Mathf.Lerp(From(r1), To(r1), t1)), Polar(r0, Mathf.Lerp(From(r0), To(r0), t1)),
                                       FloorJoint * Rand(0.7f, 1.25f), Rand(0.016f, 0.03f), QuestMeshKit.BlockTone(Flag, random), random,
                                       Rand(0f, 1f) < 0.12f ? 0.08f : 0f);
                }
            }

        // ---- pale stone: a border around the dais, then the rune band (where the rune ring later glows)
        //      with a rune carved into every slab, and the path from the corridor on both sides of its channel.
        b.Submesh = 1;
        b.UvScale = 1.6f;
        float daisFoot = L.DaisRadius[0] + 0.02f;
        for (int i = 0; i < 24; i++)
            QuestMeshKit.Block(b, floor, Polar(daisFoot, i * eighth / 3f), Polar(RuneRingInner - 0.03f, i * eighth / 3f),
                               Polar(RuneRingInner - 0.03f, (i + 1) * eighth / 3f), Polar(daisFoot, (i + 1) * eighth / 3f),
                               FloorJoint, 0.018f, QuestMeshKit.BlockTone(Color.Lerp(Pale, Dusk, 0.35f), random), random);
        const int slabs = 16;
        for (int i = 0; i < slabs; i++)
        {
            float a0 = (i + 0.5f) * Mathf.PI * 2f / slabs, a1 = (i + 1.5f) * Mathf.PI * 2f / slabs, middle = (a0 + a1) * 0.5f;
            QuestMeshKit.Block(b, floor, Polar(RuneRingInner + 0.02f, a0), Polar(L.RuneRingRadius - 0.02f, a0), Polar(L.RuneRingRadius - 0.02f, a1),
                               Polar(RuneRingInner + 0.02f, a1), FloorJoint, 0.02f, QuestMeshKit.BlockTone(Color.Lerp(Pale, Dusk, 0.5f), random, 0.1f), random);
            // The carved rune: its top points outward.
            var radial = new Vector3(Mathf.Sin(middle), 0f, Mathf.Cos(middle));
            var slab = new QuestMeshKit.Frame(centre + Vector3.up * 0.003f, new Vector3(radial.z, 0f, -radial.x), radial);
            b.Tint = QuestMeshKit.Tone(Dusk, 0.3f, 0.45f);
            QuestMeshKit.Rune(b, slab, new Vector2(0f, (RuneRingInner + L.RuneRingRadius) * 0.5f), 0.56f, i * 3 + 1, 0f);
        }
        float pathEnd = centre.z - rings[0];
        for (int side = -1; side <= 1; side += 2)
            for (float z = L.CorridorEndZ; z < pathEnd - 0.01f;)
            {
                float length = Mathf.Min(Rand(0.95f, 1.5f), pathEnd - z);
                if (pathEnd - (z + length) < 0.5f) length = pathEnd - z;
                float inner = side * (ChannelHalf + 0.01f), outer = side * L.PathHalfWidth;
                QuestMeshKit.Block(b, FloorFrame(), new Rect(Mathf.Min(inner, outer), z, Mathf.Abs(outer - inner), length), FloorJoint * Rand(0.95f, 1.2f),
                                   0.02f, QuestMeshKit.BlockTone(Pale, random, 0.22f), random);
                z += length;
            }

        // ---- brass: a ring around the rune band and the path's two lines.
        b.Submesh = 2;
        b.UvScale = 0.5f;
        b.Tint = new Color32(255, 255, 255, 255);
        b.Place(centre + Vector3.up * 0.004f);
        b.Disc(0f, L.RuneRingRadius + 0.085f, 64, L.RuneRingRadius + 0.02f);
        b.ResetPlace();
        BrassLines(b, L.CorridorEndZ, pathEnd);

        return b.ToPaintedMesh("QSanctumFloor", (p, n) =>
        {
            // Darker along the walls and around the dais.
            float fromCentre = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(centre.x, centre.z));
            return Open(L.SanctumApothem - fromCentre, 1.2f, 0.5f) * Open(fromCentre - L.DaisRadius[0], 0.5f, 0.55f);
        });
    }

    /// <summary>
    /// The sanctum's stone in one mesh (M_QBlocks): eight walls in courses of blocks with a column in every
    /// corner, a band of runes and a cornice under the dome; wall 4 has the entrance, wall 0 (behind the
    /// crystal) a round panel for the sigil, the others a deep niche (two of them with a plinth for a statue).
    /// Also the dome's ribs and the ring they meet in, the two candle plinths and some rubble.
    /// </summary>
    private static Mesh SanctumWalls()
    {
        var b = new QuestPaintBuilder { UvScale = 1.6f };
        var random = new System.Random(87);
        float half = SanctumHalfWall, h = L.SanctumWallHeight;
        const float stones = 0.03f, archWidth = 0.4f, plinthCourse = 0.55f, friezeBottom = 5.56f, friezeTop = 6.08f;
        List<Vector2> entranceArch = QuestMeshKit.RoundArch(0f, L.CorridorHalfWidth, L.CorridorSpring, 13);
        List<Vector2> nicheArch = QuestMeshKit.PointedArch(-L.NicheHalfWidth, L.NicheHalfWidth, L.NicheSpring, L.NicheApex, 6);
        List<Vector2> entrance = QuestMeshKit.Doorway(entranceArch), niche = QuestMeshKit.Doorway(nicheArch);
        // In each wall's own frame the wall stands in the plane z = 0 and is seen from -z, the inside of the room.
        var wall = new QuestMeshKit.Frame(Vector3.zero, Vector3.right, Vector3.up);
        Color trim = Color.Lerp(Dusk, Pale, 0.3f);

        for (int k = 0; k < 8; k++)
        {
            Vector3 outward = L.SanctumWallDirection(k);
            b.Place(L.SanctumCentre + outward * L.SanctumApothem, Quaternion.LookRotation(outward), Vector3.one);
            bool isEntrance = k == 4, isFar = k == 0;
            List<Vector2> opening = isEntrance ? entrance : niche;

            // The wall itself (it shows in the joints), with its opening.
            b.Tint = Backing(Dusk);
            if (isFar) FarWallFace(b, half, h);         // the stair door's leaves take their part (QuestLevelMeshes.Sanctum.Act2.cs)
            else QuestMeshKit.WallWithDoorway(b, opening, -half, half, h, 0f);
            if (!isFar && !isEntrance)
            {
                // The niche: its sides, its back wall and a low step for a floor.
                QuestMeshKit.Reveal(b, niche, -stones, L.NicheDepth);
                b.Tint = QuestMeshKit.Tone(Dusk, 0.55f, 0.6f);
                QuestMeshKit.Face(b, new Vector3(-L.NicheHalfWidth, 0f, L.NicheDepth), Vector3.right, Vector3.up, 2f * L.NicheHalfWidth, L.NicheApex);
                b.Tint = QuestMeshKit.BlockTone(trim, random);
                QuestMeshKit.Stone(b, new Vector3(0f, 0.08f, L.NicheDepth * 0.5f - 0.06f), new Vector3(2f * L.NicheHalfWidth, 0.16f, L.NicheDepth + 0.14f), 0.025f);
            }

            // Blocks: a plinth course, then the wall up to the band of runes.
            System.Func<Rect, bool> leaveOut;
            if (isFar) leaveOut = stone => Vector2.Distance(new Vector2(Mathf.Clamp(SigilCentre.x, stone.xMin, stone.xMax), Mathf.Clamp(SigilCentre.y, stone.yMin, stone.yMax)),
                                                            SigilCentre) < SigilRadius + 0.3f;
            else leaveOut = stone => QuestMeshKit.InDoorway(opening, stone, archWidth - 0.05f);
            SanctumMasonry(isFar, b, wall, -half, half, 0f, plinthCourse, plinthCourse, 1.1f, 1.8f, Dusk, 200 + k, leaveOut, 0.085f);
            SanctumMasonry(isFar, b, wall, -half, half, plinthCourse, friezeBottom, 0.62f, 0.8f, 1.5f, Dusk, 210 + k, leaveOut);
            if (isFar)
            {
                // The sigil's panel: a ring of wedge stones around a smooth round field.
                const int wedges = 28;
                for (int i = 0; i < wedges; i++)
                {
                    float a0 = i * Mathf.PI * 2f / wedges, a1 = (i + 1) * Mathf.PI * 2f / wedges;
                    Vector2 At(float r, float a) => SigilCentre + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
                    SanctumWedge(true, b, wall, At(SigilRadius, a0), At(SigilRadius + 0.42f, a0), At(SigilRadius + 0.42f, a1), At(SigilRadius, a1),
                                 stones + 0.045f, 0.022f, QuestMeshKit.BlockTone(trim, random, 0.12f), random);
                }
            }
            else
            {
                QuestMeshKit.Voussoirs(b, wall, isEntrance ? entranceArch : nicheArch, archWidth, stones + 0.045f, trim, 220 + k, isEntrance);
                QuestMeshKit.Jambs(b, wall, isEntrance ? entranceArch : nicheArch, archWidth, 0.55f, stones + 0.035f, trim, 230 + k);
            }

            // The band of runes in relief, and the cornice above it in three steps.
            b.Tint = QuestMeshKit.Tone(trim, 0.85f);
            b.Box(new Vector3(0f, (friezeBottom + friezeTop) * 0.5f, -0.02f), new Vector3(2f * half, friezeTop - friezeBottom, 0.04f), true);
            b.Tint = QuestMeshKit.Tone(Pale, 0.9f);
            QuestMeshKit.RuneRow(b, new QuestMeshKit.Frame(new Vector3(0f, 0f, -0.04f), Vector3.right, Vector3.up), -half + 0.6f, half - 0.6f,
                                 L.CorniceRuneHeight, 0.3f, 0.52f, k * 11, 0.008f);
            b.Tint = QuestMeshKit.Tone(trim, 0.8f);
            b.Box(new Vector3(0f, friezeBottom - 0.04f, -0.05f), new Vector3(2f * half, 0.08f, 0.1f), true);
            b.Box(new Vector3(0f, friezeTop + 0.07f, -0.1f), new Vector3(2f * half, 0.14f, 0.2f), true);
            b.Tint = QuestMeshKit.Tone(trim, 0.95f);
            b.Box(new Vector3(0f, h - 0.09f, -0.19f), new Vector3(2f * half, 0.18f, 0.38f), true);

            // The statues' plinths, in the two far niches.
            if (System.Array.IndexOf(L.StatueWalls, k) >= 0)
                Plinth(b, new Vector3(0f, 0.16f, L.NicheDepth * 0.5f - 0.1f), 0.8f, L.StatuePlinth, trim, 300 + k);
        }

        // ---- a column in every corner: base, a shaft of drums, a capital under the band of runes, and a pier
        //      that carries the cornice around the corner.
        for (int k = 0; k < 8; k++)
        {
            Vector3 corner = L.SanctumCorner(k);
            Vector3 outward = (corner - L.SanctumCentre).normalized;
            b.Place(corner - outward * 0.36f, Quaternion.LookRotation(outward), Vector3.one);
            b.Tint = QuestMeshKit.BlockTone(trim, random);
            QuestMeshKit.Stone(b, new Vector3(0f, 0.18f, 0f), new Vector3(0.84f, 0.36f, 0.84f), 0.03f);
            b.Lathe(new[] { new Vector2(0.39f, 0.36f), new Vector2(0.39f, 0.43f), new Vector2(0.35f, 0.49f), new Vector2(0.35f, 0.54f), new Vector2(0.29f, 0.62f) }, 14);
            for (float y = 0.62f; y < 5.1f - 0.01f;)
            {
                float drum = Mathf.Min(Mathf.Lerp(0.8f, 1.15f, (float)random.NextDouble()), 5.1f - y);
                if (5.1f - (y + drum) < 0.45f) drum = 5.1f - y;
                b.Tint = QuestMeshKit.BlockTone(trim, random, 0.2f);
                b.Lathe(new[] { new Vector2(0.276f, y), new Vector2(0.29f, y + 0.016f), new Vector2(0.29f, y + drum - 0.016f), new Vector2(0.276f, y + drum) }, 14);
                y += drum;
            }
            b.Tint = QuestMeshKit.BlockTone(trim, random);
            b.Lathe(new[] { new Vector2(0.29f, 5.1f), new Vector2(0.33f, 5.16f), new Vector2(0.33f, 5.22f), new Vector2(0.4f, 5.32f), new Vector2(0.5f, friezeBottom - 0.12f) }, 14);
            QuestMeshKit.Stone(b, new Vector3(0f, friezeBottom - 0.06f, 0f), new Vector3(1.06f, 0.12f, 1.06f), 0.025f);
            b.Tint = QuestMeshKit.Tone(trim, 0.85f);
            QuestMeshKit.Stone(b, new Vector3(0f, (friezeBottom + h) * 0.5f, 0.1f), new Vector3(0.9f, h - friezeBottom, 0.9f), 0.03f);
        }
        b.ResetPlace();

        // ---- the dome's stone ribs: two bars up each groin with a gap between them (the strip of light that
        //      appears there when the crystal is restored: QDomeRibs), and the ring they meet in at the top.
        const float ribTop = 77f;
        b.Tint = QuestMeshKit.Tone(trim, 0.75f, 0.8f);
        for (int k = 0; k < 8; k++)
        {
            Vector3 across = Vector3.Cross(Vector3.up, (L.SanctumCorner(k) - L.SanctumCentre).normalized);
            for (int side = -1; side <= 1; side += 2)
            {
                var path = new List<Vector3>();
                var width = new List<float>();
                var thick = new List<float>();
                for (int i = 0; i <= 10; i++)
                {
                    path.Add(DomePoint(k, 0f, Mathf.Lerp(1f, ribTop, i / 10f) * Mathf.Deg2Rad, 0.972f) + across * (side * 0.19f));
                    width.Add(0.14f);
                    thick.Add(0.2f);
                }
                QuestMeshKit.Bar(b, path, across, width.ToArray(), thick.ToArray());
            }
            // One side of the ring, from this groin to the next.
            Vector3 start = DomePoint(k, 0f, ribTop * Mathf.Deg2Rad, 0.965f), finish = DomePoint(k + 1, 0f, ribTop * Mathf.Deg2Rad, 0.965f);
            QuestMeshKit.Bar(b, new List<Vector3> { start, finish }, Vector3.up, new[] { 0.26f, 0.26f }, new[] { 0.3f, 0.3f });
        }

        // ---- the two candle plinths and some fallen stone.
        for (int i = 0; i < L.CandleBlocks.Length; i++) Plinth(b, L.CandleBlocks[i], 0.5f, L.CandleBlockHeight, trim, 400 + i);
        QuestMeshKit.Rubble(b, new Vector3(-3.6f, 0f, 41.6f), 0.5f, 7, Dusk, 91, 0.2f);
        QuestMeshKit.Rubble(b, new Vector3(4.4f, 0f, 42.9f), 0.6f, 8, Dusk, 92, 0.24f);
        QuestMeshKit.Rubble(b, new Vector3(-5.6f, 0f, 49.3f), 0.7f, 9, Dusk, 93, 0.26f);
        QuestMeshKit.Rubble(b, new Vector3(3.2f, 0f, 52.3f), 0.5f, 6, Dusk, 94, 0.2f);
        b.Tint = QuestMeshKit.BlockTone(Dusk, random, 0.2f);
        QuestMeshKit.Stone(b, new Vector3(5.2f, 0.19f, 49.9f), Quaternion.Euler(0f, 33f, 5f), new Vector3(0.62f, 0.38f, 0.46f), 0.04f);

        return b.ToPaintedMesh("QSanctumWalls", (p, n) =>
        {
            // Upright surfaces darken toward the floor; undersides (the cornice, the capitals) are in shadow.
            if (n.y < -0.7f) return 0.55f;
            if (n.y > 0.7f || p.y > h) return 1f;
            return Open(p.y, 1.1f, 0.55f);
        });
    }

    /// <summary>A point of the dome above wall k: u along the wall (0..1), angle from the cornice (0) to the top (90 degrees).</summary>
    private static Vector3 DomePoint(int k, float u, float angle, float shrink = 1f)
    {
        Vector3 a = L.SanctumCorner(k) - L.SanctumCentre, c = L.SanctumCorner(k + 1) - L.SanctumCentre;
        float rise = L.SanctumHeight - L.SanctumWallHeight;
        return L.SanctumCentre + Vector3.Lerp(a, c, u) * (Mathf.Cos(angle) * shrink) + Vector3.up * (L.SanctumWallHeight + rise * Mathf.Sin(angle));
    }

    /// <summary>
    /// The dome: eight curved fields that meet in sharp groins (a cloister vault), of the walls' stone, darker
    /// with height. Inside the ring at the top it is almost black: the opening the moon comes through.
    /// </summary>
    private static Mesh SanctumDome()
    {
        float ringHeight = L.SanctumWallHeight + (L.SanctumHeight - L.SanctumWallHeight) * Mathf.Sin(78f * Mathf.Deg2Rad);
        var s = new QuestSurface
        {
            UvScale = 2.4f,
            Paint = p => p.y > ringHeight ? QuestMeshKit.Tone(Dusk, 0.12f, 0.2f)
                                          : QuestMeshKit.Tone(Dusk, Mathf.Lerp(0.8f, 0.5f, Smooth(L.SanctumWallHeight, L.SanctumHeight, p.y)), 0.85f),
        };
        for (int k = 0; k < 8; k++)
        {
            int wall = k;
            s.Grid(5, 10, (u, v) => DomePoint(wall, u, v * 89f * Mathf.Deg2Rad));
        }
        return s.ToMesh("QSanctumDome");
    }

    /// <summary>
    /// The dais: three round steps of pale stone built block by block, each step with a moulded nosing (worn
    /// away on some blocks); the top is 0.9 m up. Stands on its origin.
    /// </summary>
    /// <summary>
    /// A band of runes on the riser of the dais' middle step: one glyph quad every 44 cm, a hair in front of
    /// the stone (cells 4..15 of the arena's rune atlas, as on the barrier's arch). They are dark until the
    /// crystal is restored and then light up first, right under it (QuestLevel.restoredGlows).
    /// </summary>
    private static Mesh DaisRunes()
    {
        var b = new ArenaMeshBuilder();
        const int count = 28;
        const float size = 0.17f;
        float radius = L.DaisRadius[1] + 0.006f, height = L.DaisStep * 1.5f - 0.03f;
        for (int i = 0; i < count; i++)
        {
            float angle = (i + 0.5f) * Mathf.PI * 2f / count;
            var outward = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            // 'right' as seen by someone who stands outside the dais and looks at the riser.
            Vector3 right = new Vector3(-outward.z, 0f, outward.x) * (size * 0.5f), up = Vector3.up * (size * 0.5f);
            Vector3 centre = outward * radius + Vector3.up * height;
            int cell = 4 + (i * 5 + 3) % 12;
            float u0 = (cell % 4) * 0.25f, v0 = (cell / 4) * 0.25f;
            b.QuadUv(centre - right - up, centre - right + up, centre + right + up, centre + right - up,
                     new Vector2(u0, v0), new Vector2(u0, v0 + 0.25f), new Vector2(u0 + 0.25f, v0 + 0.25f), new Vector2(u0 + 0.25f, v0));
        }
        return b.ToMesh("QDaisRunes");
    }

    private static Mesh Dais()
    {
        var b = new QuestPaintBuilder { UvScale = 1.6f };
        var random = new System.Random(29);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        Vector2 Polar(float r, float a) => new Vector2(Mathf.Sin(a) * r, Mathf.Cos(a) * r);
        for (int step = 0; step < L.DaisRadius.Length; step++)
        {
            float radius = L.DaisRadius[step], y0 = step * L.DaisStep, y1 = y0 + L.DaisStep;
            float inner = step + 1 < L.DaisRadius.Length ? L.DaisRadius[step + 1] : 0.7f;
            int blocks = Mathf.RoundToInt(Mathf.PI * 2f * radius / 0.8f);
            var tread = new QuestMeshKit.Frame(new Vector3(0f, y1 - 0.012f, 0f), Vector3.right, Vector3.forward);
            for (int i = 0; i < blocks; i++)
            {
                float a0 = (i + step * 0.37f) * Mathf.PI * 2f / blocks, a1 = a0 + Mathf.PI * 2f / blocks - 0.012f / radius;
                Color32 tone = QuestMeshKit.BlockTone(Pale, random, 0.2f);
                bool worn = Rand(0f, 1f) < 0.18f;
                float nose = worn ? 0.004f : 0.035f;
                // The riser with its nosing, then the tread on top of it.
                b.Tint = tone;
                QuestMeshKit.LatheSector(b, new[]
                {
                    new Vector2(radius, y0), new Vector2(radius, y1 - 0.065f), new Vector2(radius + nose, y1 - 0.05f),
                    new Vector2(radius + nose, y1 - 0.014f), new Vector2(radius + nose * 0.5f, y1),
                }, a0, a1, 3);
                QuestMeshKit.Block(b, tread, Polar(inner - 0.03f, a0), Polar(radius + nose * 0.5f, a0), Polar(radius + nose * 0.5f, a1), Polar(inner - 0.03f, a1),
                                   0.012f, 0.014f, tone, random);
            }
        }
        // Under the cradle.
        b.Tint = QuestMeshKit.Tone(Pale, 0.5f, 0.6f);
        b.Disc(L.DaisRadius.Length * L.DaisStep - 0.012f, 0.75f, 24);
        return b.ToPaintedMesh("QDais", (p, n) =>
        {
            // The foot of every riser lies in the corner of the step below.
            if (n.y > 0.7f) return 1f;
            float aboveStep = p.y - Mathf.Floor(p.y / L.DaisStep + 0.02f) * L.DaisStep;
            return Open(aboveStep, 0.12f, 0.55f);
        });
    }

    /// <summary>
    /// The bronze cradle that holds the crystal on the dais: a moulded ring and five claws that grip the big
    /// shard. Stands on its origin (the crystal's foot). The first claw is at the back: none stands straight
    /// in front of the shard, where the player looks.
    /// </summary>
    private static Mesh CrystalCradle()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.6f };
        b.Lathe(new[]
        {
            new Vector2(0.76f, 0f), new Vector2(0.78f, 0.035f), new Vector2(0.72f, 0.09f), new Vector2(0.66f, 0.14f),
            new Vector2(0.58f, 0.14f), new Vector2(0.52f, 0.04f),
        }, 28);
        for (int claw = 0; claw < 5; claw++)
        {
            float a = claw * Mathf.PI * 2f / 5f;
            var radial = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            var side = new Vector3(radial.z, 0f, -radial.x);
            var path = new List<Vector3>();
            float[] width = { 0.1f, 0.09f, 0.075f, 0.06f, 0.045f, 0.03f }, thick = { 0.06f, 0.055f, 0.05f, 0.04f, 0.03f, 0.02f };
            for (int i = 0; i < width.Length; i++)
            {
                // Out of the ring, bulging outward, then in to the shard.
                float t = i / (float)(width.Length - 1);
                path.Add(radial * (0.67f + 0.1f * Mathf.Sin(t * Mathf.PI) - 0.33f * t * t) + Vector3.up * (0.09f + 0.82f * t));
            }
            QuestMeshKit.Bar(b, path, side, width, thick);
            // A stud where the claw leaves the ring.
            b.Sphere(radial * 0.69f + Vector3.up * 0.12f, 0.04f, 8, 5);
        }
        return b.ToMesh("QCrystalCradle");
    }

    /// <summary>
    /// A cluster of crystals growing out of a wall: +z points out of the wall into the room. The same mesh
    /// contract as the big crystal (uv.y = height 0..1 along the longest shard, colour r per facet).
    /// </summary>
    private static Mesh WallCrystals()
    {
        var b = new QuestPaintBuilder();
        var random = new System.Random(63);
        (Vector3 foot, Vector3 axis, float radius, float length)[] shards =
        {
            // A druse growing out of the wall toward the room: a few thick shards of very different lengths.
            // (Many thin ones spread evenly to the sides read as a fan of feathers.)
            (new Vector3(0.02f, -0.08f, -0.15f), new Vector3(0.1f, 0.42f, 1f), 0.25f, 1.6f),
            (new Vector3(-0.26f, -0.04f, -0.15f), new Vector3(-0.42f, 0.3f, 1f), 0.18f, 1.0f),
            (new Vector3(0.28f, -0.1f, -0.15f), new Vector3(0.5f, 0.16f, 1f), 0.2f, 1.25f),
            (new Vector3(0.08f, -0.3f, -0.15f), new Vector3(0.18f, -0.12f, 1f), 0.15f, 0.8f),
            (new Vector3(-0.1f, 0.16f, -0.15f), new Vector3(-0.15f, 0.85f, 0.75f), 0.14f, 0.72f),
            (new Vector3(-0.36f, -0.28f, -0.15f), new Vector3(-0.62f, -0.08f, 0.85f), 0.11f, 0.5f),
            (new Vector3(0.4f, 0.1f, -0.15f), new Vector3(0.55f, 0.6f, 0.8f), 0.1f, 0.42f),
        };
        foreach ((Vector3 foot, Vector3 axis, float radius, float length) in shards)
            QuestMeshKit.Crystal(b, foot, axis, radius, length, random, 1.6f);
        return b.ToPaintedMesh("QWallCrystals");
    }

    // ------------------------------------------------------------------ what shines once the crystal is restored

    /// <summary>
    /// The rune ring around the dais: a flat ring of mesh, so no large transparent quad covers the floor.
    /// The texture (the arena's T_RuneRingB) is laid out from above; the material moves it to the middle.
    /// </summary>
    private static Mesh RuneRing()
    {
        var b = new ArenaMeshBuilder { UvScale = 2f * L.RuneRingRadius };
        b.Disc(0f, L.RuneRingRadius, 72, RuneRingInner);
        return b.ToMesh("QRuneRing");
    }

    /// <summary>One light channel in the floor: a strip along z around its origin (u along it, v across).</summary>
    private static Mesh Channel()
    {
        var b = new ArenaMeshBuilder();
        float half = (ChannelEnd - ChannelStart) * 0.5f;
        const float w = 0.13f;
        b.QuadUv(new Vector3(-w, 0f, -half), new Vector3(-w, 0f, half), new Vector3(w, 0f, half), new Vector3(w, 0f, -half),
                 new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f));
        return b.ToMesh("QChannel");
    }

    /// <summary>
    /// Thin strips of light up the dome's eight groins, between the two stone bars of each rib, built around
    /// (SanctumCentre.x, DomeRibsHeight, SanctumCentre.z).
    /// </summary>
    private static Mesh DomeRibs()
    {
        var b = new ArenaMeshBuilder();
        Vector3 origin = L.SanctumCentre + Vector3.up * DomeRibsHeight;
        const int steps = 10;
        const float w = 0.07f;
        for (int k = 0; k < 8; k++)
        {
            Vector3 across = Vector3.Cross(Vector3.up, (L.SanctumCorner(k) - L.SanctumCentre).normalized) * w;
            for (int i = 0; i < steps; i++)
            {
                float t0 = i / (float)steps, t1 = (i + 1) / (float)steps;
                // A little inside the dome's surface (shrink), from just above the cornice to the ring at the top.
                Vector3 p0 = DomePoint(k, 0f, Mathf.Lerp(3f, 76f, t0) * Mathf.Deg2Rad, 0.985f) - origin;
                Vector3 p1 = DomePoint(k, 0f, Mathf.Lerp(3f, 76f, t1) * Mathf.Deg2Rad, 0.985f) - origin;
                b.QuadUv(p0 - across, p1 - across, p1 + across, p0 + across,
                         new Vector2(t0, 0f), new Vector2(t1, 0f), new Vector2(t1, 1f), new Vector2(t0, 1f));
            }
        }
        return b.ToMesh("QDomeRibs");
    }

    // ------------------------------------------------------------------ candles

    public struct CandleSpec
    {
        public Vector3 foot;
        public float height, radius;
        public Vector3 FlameBase => foot + Vector3.up * (height + 0.012f);
    }

    /// <summary>
    /// The sanctum's candles: five of different heights on each of the two plinths inside the entrance, and
    /// four short thick ones on the floor at each side of the path, at the dais' foot. The same list on every call.
    /// </summary>
    public static List<CandleSpec> SanctumCandleList()
    {
        var list = new List<CandleSpec>();
        var random = new System.Random(12);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        Vector2[] onTop = { new Vector2(-0.15f, -0.1f), new Vector2(0.06f, -0.17f), new Vector2(0.17f, 0.03f), new Vector2(-0.03f, 0.13f), new Vector2(-0.19f, 0.11f) };
        // The floor candles stand at the foot of the dais, in a group at each side of the path: degrees from
        // the direction toward the entrance, metres from the crystal, the tallest a candle may be there.
        // Not around the plinths: there the frame's edge and the HUD's status chip cut them. And short, the
        // outer ones shorter: from the victory station, 2 m closer and looking up, they must be wholly under
        // the picture's lower edge, flame and all, and not stick up into it.
        Vector3[] atDais = { new Vector3(14f, 2.68f, 0.44f), new Vector3(20f, 2.7f, 0.4f), new Vector3(26f, 2.66f, 0.36f), new Vector3(31f, 2.74f, 0.32f) };
        foreach (Vector3 block in L.CandleBlocks)
        {
            float side = Mathf.Sign(block.x);
            foreach (Vector2 spot in onTop)
                list.Add(new CandleSpec { foot = block + new Vector3(spot.x, L.CandleBlockHeight, spot.y), height = Rand(0.1f, 0.34f), radius = 0.026f });
            foreach (Vector3 spot in atDais)
            {
                float angle = side * (spot.x + Rand(-1.5f, 1.5f)) * Mathf.Deg2Rad;
                var foot = L.SanctumCentre + new Vector3(Mathf.Sin(angle), 0f, -Mathf.Cos(angle)) * spot.y;
                list.Add(new CandleSpec { foot = foot, height = spot.z * Rand(0.55f, 1f), radius = Rand(0.034f, 0.046f) });
            }
        }
        return list;
    }

    private static Mesh SanctumCandles()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.3f };
        foreach (CandleSpec c in SanctumCandleList())
        {
            b.Place(c.foot);
            float r = c.radius, h = c.height;
            b.Lathe(new[] { new Vector2(r, 0f), new Vector2(r, h - 0.006f), new Vector2(r * 0.85f, h), new Vector2(r * 0.3f, h - 0.004f), new Vector2(0.001f, h - 0.004f) }, 8, true);
            b.Cylinder(0.003f, h - 0.004f, h + 0.012f, 4, false);     // wick
        }
        b.ResetPlace();
        return b.ToMesh("QSanctumCandles");
    }

    private static Mesh SanctumFlames()
    {
        var flames = new List<QuestMeshKit.Flame>();
        foreach (CandleSpec c in SanctumCandleList())
            flames.Add(new QuestMeshKit.Flame(c.FlameBase, 0.075f * c.radius / 0.026f, 0.19f * Mathf.Sqrt(c.radius / 0.026f), L.SanctumIgniteDelay, 0f, 1f));
        return QuestMeshKit.FlameMesh("QSanctumFlames", flames);
    }
}
