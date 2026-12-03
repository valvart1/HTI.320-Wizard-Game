using System.Collections.Generic;
using UnityEngine;
using L = QuestLevelLayout;

// Room1_Chasm: the cave with the pit. Rough rock (smooth, noise-shaped surfaces from QuestSurface) around a
// little cut stone: the corridor's portal, the bridgeheads, a kerb along both edges and a paved path.
// What makes the pit read as a pit from the station: the near ledge is a promontory, so right of it the
// player looks straight down; the far wall falls away in strata whose ledges catch the light; a pale kerb
// marks both edges; a rock stack with a brazier rises out of the dark; needles of broken rock stand in the
// pit at different depths; and the old bridge's boards and one of its ropes still hang over the pit.
// What gives the cave itself a shape: the rock is bedded (layers with a groove between them, which catch
// raking light) and the remains of a wall of cut stone stand on both sides of the portal.
public static partial class QuestLevelMeshes
{
    private static void Chasm()
    {
        Save(ChasmRock());
        Save(ChasmStone());
        Save(ChasmPosts());
        Save(HangingBoard());
        Save(GlowCrystals());
        Save(Torches("QChasmTorches", L.ChasmTorches, 0.3f));
        Save(ChasmFlames());
    }

    // ------------------------------------------------------------------ the shape of the cave

    private static readonly Vector3 CaveCentre = new Vector3(0f, 0f, (L.ChasmStartZ + L.ChasmEndZ) * 0.5f);
    private const float CaveCorner = 2.2f;      // the cave's corners are rounded
    private const float LedgeMargin = 1.6f;     // the ledges reach this far behind the walls, so no gap shows

    private static float Smooth(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    // The cave is cut through bedded rock: layers about this thick, each standing a little more or less proud
    // than its neighbours, with a groove where two meet.
    private const float BedHeight = 1.15f, BedGroove = 0.2f, BedStep = 0.22f;

    /// <summary>
    /// 1 in the groove between two beds of the rock at this point, 0 on a bed's face; 'bed' counts the beds
    /// from the floor up. The beds rise and fall along the wall, so their lines are never level.
    /// </summary>
    private static float BedGrooveAt(Vector3 p, out float bed)
    {
        bed = p.y / BedHeight + (QuestSurface.Noise(new Vector3(p.x * 0.16f, 5.5f, p.z * 0.16f)) - 0.5f) * 1.8f;
        float inBed = bed - Mathf.Floor(bed);
        return 1f - Smooth(0f, 0.17f, Mathf.Min(inBed, 1f - inBed));
    }

    /// <summary>How far the rock stands out (+) or back (-) at a point of the wall, metres.</summary>
    private static float RockRelief(Vector3 p)
    {
        float broad = (QuestSurface.Fbm(p * 0.27f, 3, 11) - 0.42f) * 1.6f;
        float fine = (QuestSurface.Fbm(p * 0.9f, 2, 23) - 0.5f) * 0.4f;
        float groove = BedGrooveAt(p, out float bed);
        float bedding = (QuestSurface.Noise(new Vector3(Mathf.Floor(bed) * 7.3f, 1.1f, 2.2f)) - 0.5f) * BedStep - groove * BedGroove;
        // Flat where cut stone is set into the rock: the hall's doorway and the corridor's portal.
        float nearPortal = RectDistance(p.x, p.y, L.PortalHalfWidth, L.PortalHeight) + Mathf.Max(0f, L.ChasmEndZ - 2f - p.z);
        float nearDoor = RectDistance(p.x, p.y, L.DoorHalfWidth + 0.3f, L.DoorApex + 0.3f) + Mathf.Max(0f, p.z - L.ChasmStartZ - 2f);
        float relief = (broad + fine + bedding) * Smooth(0f, 1.8f, Mathf.Min(nearPortal, nearDoor));
        // The ruined wall beside the portal stands free: no bulge of rock may bury it.
        float atRuin = Smooth(L.ChasmEndZ - 3f, L.ChasmEndZ - 1.6f, p.z) * (1f - Smooth(L.RuinHeight + 0.4f, L.RuinHeight + 1.6f, p.y))
                     * (1f - Smooth(L.RuinReach, L.RuinReach + 1f, Mathf.Abs(p.x)));
        return Mathf.Lerp(relief, Mathf.Min(relief, -0.12f), atRuin);
    }

    /// <summary>Distance from (x, y) to the rectangle |x| &lt;= halfWidth, 0 &lt;= y &lt;= height (0 inside).</summary>
    private static float RectDistance(float x, float y, float halfWidth, float height)
    {
        float dx = Mathf.Max(Mathf.Abs(x) - halfWidth, 0f), dy = Mathf.Max(y - height, 0f);
        return Mathf.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>A point of the cave wall: 'base' on the cave's outline, 'height' above (or, in the pit, below) the floor.</summary>
    private static Vector3 CaveWall(QuestSurface.LoopPoint at, float height)
    {
        Vector3 nominal = at.position + Vector3.up * height;
        // Above head height the walls lean in toward the roof.
        float lean = height > 4f ? (height - 4f) * (height - 4f) * 0.035f : 0f;
        return nominal + at.outward * (RockRelief(nominal) - lean);
    }

    private static QuestSurface.LoopPoint CaveOutline(float s)
    {
        return QuestSurface.RoundedRectangle(CaveCentre, L.ChasmHalfWidth, (L.ChasmEndZ - L.ChasmStartZ) * 0.5f, CaveCorner, s);
    }

    /// <summary>A point on one of the cave's straight side walls (side = -1 left, +1 right) at depth z.</summary>
    private static Vector3 CaveSide(int side, float height, float z)
    {
        return CaveWall(new QuestSurface.LoopPoint { position = new Vector3(side * L.ChasmHalfWidth, 0f, z), outward = Vector3.right * side }, height);
    }

    /// <summary>
    /// The pit's two edges. The far one runs straight across at GapFarZ. The near one is a promontory: it
    /// keeps GapNearZ where the plank and the bridgehead lie and swings back toward the doorway on both
    /// sides, far back on the right. Both are ragged, but only ever toward the pit: the kerb stones lie on
    /// the straight line and must not hang in the air.
    /// </summary>
    private static float GapEdge(bool far, float x)
    {
        float ragged = Mathf.Abs(QuestSurface.Noise(new Vector3(x * 0.8f, far ? 3.5f : 0.5f, 7.7f)) - 0.5f) * 0.7f * Smooth(1.3f, 2.6f, Mathf.Abs(x));
        if (far) return L.GapFarZ - ragged;
        float z = L.GapNearZ;
        z = Mathf.Lerp(z, L.BayRightZ, Smooth(L.PromontoryRightX, L.PromontoryRightX + 0.45f, x));
        z = Mathf.Lerp(z, L.BayLeftZ, Smooth(L.PromontoryLeftX, L.PromontoryLeftX - 0.8f, x));
        return z + ragged;
    }

    // The pit's walls are layered rock: at each of these depths the wall steps toward the middle of the pit
    // by so much, which leaves a small ledge that catches the light from above.
    private static readonly float[] StrataDepth = { 1.2f, 2.5f, 3.9f, 5.6f, 7.5f, 9.8f };
    private static readonly float[] StrataStep = { 0.22f, 0.3f, 0.2f, 0.34f, 0.22f, 0.3f };

    /// <summary>The depths of the pit grids' rows: two close rows at every stratum make its ledge crisp.</summary>
    private static float[] PitRows()
    {
        var rows = new List<float> { 0f, 0.3f, 0.75f };
        for (int k = 0; k < StrataDepth.Length; k++)
        {
            rows.Add(StrataDepth[k] - 0.07f);
            rows.Add(StrataDepth[k] + 0.07f);
            float next = k + 1 < StrataDepth.Length ? StrataDepth[k + 1] : L.PitDepth - 1.5f;
            rows.Add((StrataDepth[k] + next) * 0.5f);
        }
        rows.Add(L.PitDepth);
        return rows.ToArray();
    }

    /// <summary>
    /// A point of the pit's near or far wall at 'layer' metres below the edge. The strata undulate along the
    /// wall, so the point's real depth differs a little from 'layer' (rows of a grid follow the strata).
    /// </summary>
    private static Vector3 PitWall(bool far, float x, float layer)
    {
        float seed = far ? 9f : 4f;
        float depth = Mathf.Max(0f, layer + (QuestSurface.Noise(new Vector3(x * 0.21f, seed, 1.7f)) - 0.5f) * 0.8f * Smooth(0.2f, 1.2f, layer));
        float relief = (QuestSurface.Fbm(new Vector3(x * 0.33f, depth * 0.33f, seed), 3, 31) - 0.5f) * 1.1f * Smooth(0f, 1.4f, depth);
        float ledges = 0f;
        for (int k = 0; k < StrataDepth.Length; k++) ledges += StrataStep[k] * Smooth(StrataDepth[k] - 0.07f, StrataDepth[k] + 0.07f, layer);
        // The near wall, which the player never faces, steps half as far: the two walls must not meet.
        float into = relief * 0.5f + ledges * (far ? 1f : 0.5f) + depth * 0.02f;
        return new Vector3(x, -depth, GapEdge(far, x) + (far ? -into : into));
    }

    /// <summary>
    /// The rock's vertex colour. Above the floor: darker in the crease along the floor and up toward the roof.
    /// In the pit: darker and darker with depth, so the braziers above cannot light it like a wall and only
    /// the cold glow from below shows.
    /// </summary>
    private static Color32 RockShade(Vector3 p)
    {
        if (p.y >= -0.02f)
        {
            float open = Mathf.Lerp(0.55f, 1f, Smooth(0f, 1.1f, p.y)) * Mathf.Lerp(1f, 0.3f, Smooth(4.5f, 9.5f, p.y));
            // The grooves between the beds are in shade whatever the light: the layers show on every wall,
            // not only where a light rakes along it. (Not on the floor, which is flat.)
            if (p.y > 0.3f) open *= 1f - 0.5f * BedGrooveAt(p, out float _);
            return QuestMeshKit.Tone(Color.white, Mathf.Lerp(0.8f, 1f, open), open);
        }
        float depth = -p.y;
        float light = Mathf.Lerp(0.85f, 0.2f, Smooth(0.2f, 9f, depth));
        return QuestMeshKit.Tone(new Color(0.96f, 1f, 1.04f), light, Mathf.Lerp(0.9f, 0.3f, Smooth(0f, 8f, depth)));
    }

    /// <summary>The ledges' vertex colour: darker along the cave's walls, where floor and wall meet.</summary>
    private static Color32 LedgeShade(Vector3 p)
    {
        float toWall = Mathf.Min(L.ChasmHalfWidth - 0.4f - Mathf.Abs(p.x), Mathf.Min(p.z - L.ChasmStartZ - 0.3f, L.ChasmEndZ - 0.3f - p.z));
        float open = Open(Mathf.Max(0f, toWall), 1.3f, 0.5f);
        return QuestMeshKit.Tone(Color.white, Mathf.Lerp(0.82f, 1f, open), open);
    }

    // ------------------------------------------------------------------ rock

    /// <summary>
    /// All the cave's rock in one mesh: walls all around, the two ledges, a roof, the pit's walls down to
    /// where the fog swallows them (there is no bottom: below is only the black background), the rock stack
    /// under the right brazier, boulders and stalagmites.
    /// </summary>
    private static Mesh ChasmRock()
    {
        var s = new QuestSurface { UvScale = 3.2f, Paint = RockShade };
        float reach = L.ChasmHalfWidth + LedgeMargin;

        // Walls: once around the outline, from the floor to the roof, with the two doorways left open.
        // The round starts and ends in the back wall (u + 0.5), where the seam is never seen.
        // (A row every 25 cm: the grooves between the beds are only 40 cm wide.)
        s.Grid(76, 40, (u, v) => CaveWall(CaveOutline(u + 0.5f), v * L.ChasmHeight), centre =>
            (centre.z > L.ChasmEndZ - 1.5f && Mathf.Abs(centre.x) < L.PortalHalfWidth - 0.3f && centre.y < L.PortalHeight - 0.3f) ||
            (centre.z < L.ChasmStartZ + 1.5f && Mathf.Abs(centre.x) < L.DoorHalfWidth && centre.y < L.DoorApex));

        // The two ledges, flat at y = 0, each ending in its edge. Many columns: the near edge turns sharply.
        s.Paint = LedgeShade;
        s.GridFromAbove(72, 8, (u, v) =>
        {
            float x = Mathf.Lerp(-reach, reach, u);
            return new Vector3(x, 0f, Mathf.Lerp(L.ChasmStartZ, GapEdge(false, x), v));
        });
        s.GridFromAbove(36, 6, (u, v) =>
        {
            float x = Mathf.Lerp(-reach, reach, u);
            return new Vector3(x, 0f, Mathf.Lerp(GapEdge(true, x), L.ChasmEndZ + LedgeMargin, v));
        });

        s.Paint = RockShade;
        // The roof: never in the picture (the camera looks slightly down in here), it only closes the room.
        s.GridFromAbove(4, 4, (u, v) => new Vector3(Mathf.Lerp(-reach, reach, u), L.ChasmHeight - 0.4f, Mathf.Lerp(L.ChasmEndZ + 1f, L.ChasmStartZ - 1f, v)));

        // The pit. The far wall is the one the player looks at; the near wall follows the promontory.
        float[] rows = PitRows();
        int last = rows.Length - 1;
        s.Grid(72, last, (u, v) => PitWall(true, Mathf.Lerp(-reach, reach, u), rows[last - Mathf.RoundToInt(v * last)]));
        s.Grid(72, last, (u, v) => PitWall(false, Mathf.Lerp(reach, -reach, u), rows[last - Mathf.RoundToInt(v * last)]));
        // The two ends continue the cave's side walls downward, from the doorway's side to past the far edge.
        s.Grid(14, 14, (u, v) => CaveSide(-1, -(1f - v) * L.PitDepth, Mathf.Lerp(L.ChasmStartZ - 0.4f, L.GapFarZ + 1f, u)));
        s.Grid(14, 14, (u, v) => CaveSide(1, -(1f - v) * L.PitDepth, Mathf.Lerp(L.GapFarZ + 1f, L.ChasmStartZ - 0.4f, u)));

        RockStack(s, L.Braziers[1], L.RockStackRadius);
        for (int i = 0; i < L.RockSpires.Length; i++) RockSpire(s, L.RockSpires[i], L.RockSpires[i].w, 40 + i);
        for (int i = 0; i < L.Stalactites.Length; i++) Stalactite(s, L.Stalactites[i], 20 + i);

        // Boulders and stalagmites, mostly on the far ledge, where the walk across the bridge looks.
        Boulder(s, new Vector3(-5.3f, 0.25f, 24.4f), 0.95f, 0.7f, 1);
        Boulder(s, new Vector3(-4.3f, 0.1f, 25.1f), 0.5f, 0.75f, 2);
        Boulder(s, new Vector3(5.5f, 0.3f, 23.9f), 1.1f, 0.65f, 3);
        Boulder(s, new Vector3(4.2f, 0.12f, 24.9f), 0.55f, 0.8f, 4);
        Boulder(s, new Vector3(-6.3f, 0.2f, 14.6f), 0.8f, 0.7f, 5);
        Boulder(s, new Vector3(-4.9f, 0.08f, 14.1f), 0.4f, 0.7f, 6);
        Stalagmite(s, new Vector3(-6.0f, 0f, 22.7f), 0.5f, 2.3f, 7);
        Stalagmite(s, new Vector3(-5.2f, 0f, 23.3f), 0.3f, 1.1f, 8);
        Stalagmite(s, new Vector3(6.2f, 0f, 22.5f), 0.42f, 1.7f, 9);
        Stalagmite(s, new Vector3(3.6f, 0f, 25.3f), 0.28f, 1.0f, 10);
        return s.ToMesh("QChasmRock");
    }

    /// <summary>
    /// A free-standing pinnacle of rock that rises out of the pit to floor level and carries the right
    /// brazier: a hard cap about 'radius' wide with a ragged outline, an eroded neck under it, then a shaft
    /// that thickens in steps (the pit's strata) and wanders off the vertical. Its shaft going down into the
    /// dark is one of the things that tell the eye how deep the pit is.
    /// </summary>
    private static void RockStack(QuestSurface s, Vector3 top, float radius)
    {
        const int sides = 32, rows = 20;
        System.Func<Vector3, Color32> keep = s.Paint;
        s.Paint = StackShade;
        s.Grid(sides, rows, (u, v) =>
        {
            // The angle runs backwards so the outside is the front; the rows are closer near the top.
            float angle = -u * Mathf.PI * 2f, depth = L.PitDepth * (1f - v) * (1f - v);
            return StackPoint(top, new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)), depth, radius);
        });
        // The top is a piece of floor: as open and bright as the ledge beside it.
        s.Paint = p => QuestMeshKit.Tone(Color.white, 1f, 1f);
        s.GridFromAbove(sides, 2, (u, v) =>
        {
            float angle = u * Mathf.PI * 2f;
            var direction = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            return new Vector3(top.x, 0f, top.z) + direction * (StackReach(direction, 0f, radius) * v);
        });
        s.Paint = keep;
    }

    /// <summary>A point on the rock stack's side, 'depth' below its top, in a (horizontal) direction from its axis.</summary>
    private static Vector3 StackPoint(Vector3 top, Vector3 direction, float depth, float radius)
    {
        // The axis wanders as it goes down: a pillar of rock is never plumb.
        float settle = Smooth(0.3f, 2.5f, depth);
        var axis = new Vector3(top.x + (0.22f * Mathf.Sin(depth * 0.55f + 0.6f) + 0.03f * depth) * settle, -depth,
                               top.z + 0.18f * Mathf.Sin(depth * 0.4f + 2.1f) * settle);
        return axis + direction * StackReach(direction, depth, radius);
    }

    /// <summary>How far the rock stack reaches from its axis in a (horizontal) direction, 'depth' below its top.</summary>
    private static float StackReach(Vector3 direction, float depth, float radius)
    {
        // The cap's outline has corners (broken rock, not a turned column); the shaft below is lumpier.
        float rim = 0.94f + 0.5f * QuestSurface.Fbm(direction * 2.3f + new Vector3(3f, 0f, 11f), 3, 43);
        float lumpy = 0.68f + 0.64f * QuestSurface.Fbm(direction * 1.6f + new Vector3(17f, depth * 0.55f, 5f), 2, 41);
        // Under the hard cap the softer rock has crumbled away: a neck, then thicker again with depth.
        float neck = Mathf.Lerp(1f, 0.7f, Smooth(0.1f, 0.5f, depth)) * (1f + 0.085f * Mathf.Max(0f, depth - 0.5f));
        float ledges = 0f;
        for (int k = 0; k < StrataDepth.Length; k++) ledges += StrataStep[k] * 0.6f * Smooth(StrataDepth[k] - 0.1f, StrataDepth[k] + 0.1f, depth);
        // The cap's lip is worn round: the top is a little smaller than the rock just under it.
        float lip = 1f - 0.11f * (1f - Smooth(0f, 0.12f, depth));
        return radius * neck * lip * Mathf.Lerp(rim, lumpy, Smooth(0.15f, 1.1f, depth)) + ledges;
    }

    /// <summary>
    /// The rock stack's vertex colour: in shadow under its cap, and dark within a few metres. The brazier
    /// stands right on it and would otherwise light the whole shaft like a lamp post.
    /// </summary>
    private static Color32 StackShade(Vector3 p)
    {
        float depth = -p.y;
        float underCap = 1f - 0.5f * Smooth(0.06f, 0.35f, depth) * (1f - Smooth(0.6f, 1.6f, depth));
        float light = Mathf.Lerp(0.92f, 0.14f, Smooth(0.2f, 6f, depth)) * underCap;
        return QuestMeshKit.Tone(new Color(0.96f, 1f, 1.04f), light, Mathf.Lerp(0.95f, 0.3f, Smooth(0f, 6f, depth)) * underCap);
    }

    /// <summary>
    /// Needles of rock that stand in the pit: the tallest ends at 'tip' (below or just above floor level),
    /// 'radius' is its thickness a metre and a half under the tip, and one or two shorter ones lean at its
    /// foot. Seen from the station they stand between the lit rim and the dark.
    /// </summary>
    private static void RockSpire(QuestSurface s, Vector3 tip, float radius, int seed)
    {
        Needle(s, tip, radius, L.PitDepth + tip.y, seed);
        var random = new System.Random(seed * 31 + 5);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        int companions = 1 + random.Next(2);
        for (int i = 0; i < companions; i++)
        {
            float angle = Rand(0f, Mathf.PI * 2f), away = radius * Rand(1.5f, 2.2f);
            Vector3 lower = tip + new Vector3(Mathf.Sin(angle) * away, -Rand(0.8f, 2.1f), Mathf.Cos(angle) * away);
            Needle(s, lower, radius * Rand(0.5f, 0.8f), L.PitDepth + lower.y, seed * 7 + i + 1);
        }
    }

    /// <summary>
    /// One needle of broken rock from 'tip' down 'length' metres: five to seven flat faces of different
    /// widths with hard edges between them, a top that is broken off at a slant instead of ending in a point,
    /// and a shaft that leans and bends. A cone with a round section reads as a traffic cone, not as rock.
    /// Every face is its own strip of the surface, so the normals are not averaged across an edge.
    /// </summary>
    private static void Needle(QuestSurface s, Vector3 tip, float radius, float length, int seed)
    {
        var random = new System.Random(seed * 7919 + 13);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        int sides = 5 + random.Next(3);
        const int rows = 9;
        var angle = new float[sides];
        var wide = new float[sides];
        for (int k = 0; k < sides; k++)
        {
            angle[k] = (k + Rand(-0.3f, 0.3f)) * Mathf.PI * 2f / sides;
            wide[k] = Rand(0.65f, 1.35f);
        }
        var lean = new Vector3(Rand(-0.09f, 0.09f), 0f, Rand(-0.09f, 0.09f));
        float bend = Rand(0.03f, 0.08f), phase = Rand(0f, 6.28f);
        Vector3 slant = new Vector3(Rand(-1f, 1f), 0f, Rand(-1f, 1f)).normalized * Rand(0.5f, 1.1f);
        float full = Mathf.Min(1.5f, length * 0.6f);        // this far under the tip the needle is 'radius' thick

        // Corner k of the cross-section in row 'row' (0 = the foot, rows = the broken top).
        Vector3 Corner(int k, int row)
        {
            k = (k % sides + sides) % sides;
            float depth = length * Mathf.Pow(1f - row / (float)rows, 1.6f);
            float shape = 0.3f + 0.7f * Mathf.Pow(Smooth(0f, full, depth), 0.75f);
            float lumpy = 0.8f + 0.4f * QuestSurface.Noise(new Vector3(k * 3.7f + seed, depth * 1.3f, seed * 0.37f));
            float reach = radius * shape * (1f + 0.08f * Mathf.Max(0f, depth - full)) * wide[k] * lumpy;
            var direction = new Vector3(Mathf.Sin(angle[k]), 0f, Mathf.Cos(angle[k]));
            Vector3 axis = tip + lean * depth + new Vector3(Mathf.Sin(depth * 0.9f + phase), 0f, Mathf.Cos(depth * 0.7f + phase)) * (bend * Mathf.Min(depth, 3f));
            float broken = row == rows ? Vector3.Dot(direction, slant) * reach : 0f;
            return axis + direction * reach + Vector3.up * (broken - depth);
        }

        for (int k = 0; k < sides; k++)
        {
            int face = k;
            // u runs against the angle, so the outside is the front (see QuestSurface.Grid).
            s.Grid(1, rows, (u, v) => Corner(u < 0.5f ? face + 1 : face, Mathf.RoundToInt(v * rows)));
        }
        Vector3 middle = Vector3.zero;
        for (int k = 0; k < sides; k++) middle += Corner(k, rows) / sides;
        s.GridFromAbove(sides, 1, (u, v) => v < 0.5f ? middle : Corner(Mathf.RoundToInt(u * sides), rows));
    }

    /// <summary>
    /// A broken block of rock: a lumpy sphere, flattened by 'squash', with pieces cut off by a few random
    /// planes. The cuts leave flat faces with edges between them; without them it is a pebble.
    /// </summary>
    private static void Boulder(QuestSurface s, Vector3 centre, float radius, float squash, int seed)
    {
        var random = new System.Random(seed * 131 + 7);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        var cuts = new Vector4[7];      // xyz = the cut's normal, w = how far from the middle it passes
        for (int i = 0; i < cuts.Length; i++)
        {
            Vector3 normal = new Vector3(Rand(-1f, 1f), Rand(-0.5f, 1f), Rand(-1f, 1f)).normalized;
            cuts[i] = new Vector4(normal.x, normal.y, normal.z, radius * Rand(0.6f, 0.9f));
        }
        s.Grid(16, 9, (u, v) =>
        {
            // The angle runs backwards so the outside is the front (see QuestSurface.Grid).
            float around = -u * Mathf.PI * 2f, up = (v - 0.5f) * Mathf.PI;
            var direction = new Vector3(Mathf.Cos(up) * Mathf.Sin(around), Mathf.Sin(up), Mathf.Cos(up) * Mathf.Cos(around));
            float r = radius * (0.8f + 0.4f * QuestSurface.Fbm(direction * 1.4f + Vector3.one * seed * 3.1f, 2, seed));
            foreach (Vector4 cut in cuts)
            {
                float facing = direction.x * cut.x + direction.y * cut.y + direction.z * cut.z;
                if (facing > 0.05f) r = Mathf.Min(r, cut.w / facing);
            }
            return centre + new Vector3(direction.x * r, direction.y * r * squash, direction.z * r);
        });
    }

    /// <summary>A stalagmite on a ledge: the same broken needle as in the pit, standing on 'foot'.</summary>
    private static void Stalagmite(QuestSurface s, Vector3 foot, float radius, float height, int seed)
    {
        Needle(s, foot + Vector3.up * height, radius, height + 0.1f, seed);
    }

    /// <summary>Dripstone hanging from the roof (x, z, radius at the root, length): thick and lumpy above, a long thin point below.</summary>
    private static void Stalactite(QuestSurface s, Vector4 spec, int seed)
    {
        var root = new Vector3(spec.x, L.ChasmHeight - 0.3f, spec.y);
        s.Grid(9, 8, (u, v) =>
        {
            // It hangs, so the rows run downward and the angle forward: the outside stays the front.
            float around = u * Mathf.PI * 2f;
            var direction = new Vector3(Mathf.Sin(around), 0f, Mathf.Cos(around));
            float lumpy = 0.75f + 0.5f * QuestSurface.Noise(direction * 1.5f + new Vector3(0f, v * 4f, seed * 2.3f));
            float r = spec.z * Mathf.Pow(1f - v, 1.25f) * lumpy + 0.012f;
            return root + direction * r + Vector3.down * (spec.w * v);
        });
    }

    /// <summary>
    /// Small wild crystals (emissive) in the pit: a few just under the far edge, more and bigger ones the
    /// deeper it goes, and some on the rock stack: points of light going down into the dark.
    /// </summary>
    private static Mesh GlowCrystals()
    {
        var b = new QuestPaintBuilder { UvScale = 0.5f };
        var random = new System.Random(77);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());

        void Cluster(Vector3 at, Vector3 outOfRock, float size)
        {
            int shards = size > 1.4f ? 5 : 4;
            for (int i = 0; i < shards; i++)
            {
                Vector3 axis = outOfRock + new Vector3(Rand(-0.7f, 0.7f), Rand(-0.2f, 0.9f), Rand(-0.7f, 0.7f));
                QuestMeshKit.Crystal(b, at - outOfRock * 0.1f + new Vector3(Rand(-0.1f, 0.1f), Rand(-0.1f, 0.1f), 0f) * size,
                                     axis, Rand(0.035f, 0.06f) * size, Rand(0.2f, 0.42f) * size, random, 1f);
            }
        }

        // On the pit's far wall (it faces -z): x, layer below the edge, size. None in the top 2.5 m: close to
        // the rim they read as flat green flecks, and the rim should be the darkest part of the pit.
        foreach ((float x, float layer, float size) in new[]
                 {
                     (-5.2f, 3.4f, 1.2f), (-3.1f, 3.9f, 0.9f), (-1.6f, 3.1f, 1f), (1.7f, 3.7f, 1f), (4.7f, 3.2f, 1.1f),
                     (-0.3f, 2.9f, 1.3f), (2.6f, 3.3f, 1.5f), (-4.1f, 4.3f, 1.6f), (4.1f, 2.9f, 1.4f), (6.0f, 3.6f, 1.6f),
                     (3.3f, 4.6f, 1.9f), (5.3f, 5.0f, 2f), (1.2f, 4.9f, 1.8f), (6.6f, 6.2f, 2.3f), (2.9f, 6.5f, 2.4f),
                     (4.6f, 7.9f, 2.7f), (-1.9f, 6.2f, 2.2f), (0.8f, 8.3f, 2.8f), (-5.6f, 7.4f, 2.6f),
                 })
            Cluster(PitWall(true, x, layer), Vector3.back, size);
        // On the rock stack, on the sides the station sees (toward the doorway and toward the middle).
        Vector3 stack = L.Braziers[1];
        foreach ((float angle, float depth, float size) in new[] { (200f, 3.4f, 1f), (255f, 2.9f, 1.3f), (170f, 4.2f, 1.7f), (230f, 6f, 2.2f) })
        {
            float a = angle * Mathf.Deg2Rad;
            var outward = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            Cluster(StackPoint(stack, outward, depth, L.RockStackRadius), outward, size);
        }
        return b.ToPaintedMesh("QGlowCrystals");
    }

    // ------------------------------------------------------------------ cut stone

    /// <summary>
    /// The corridor's portal in the far wall, the two bridgeheads (a sill and two brackets for the posts on
    /// each side of the gap), the kerb along both edges and the paving stones that lead to the bridge.
    /// </summary>
    private static Mesh ChasmStone()
    {
        var b = new QuestPaintBuilder { UvScale = 1.6f };
        var random = new System.Random(4);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());

        // ---- the portal: a block of masonry standing a little proud of the rock, with the corridor's round arch.
        float front = L.ChasmEndZ - L.PortalProud, half = L.PortalHalfWidth, top = L.PortalHeight;
        const float stones = 0.03f, archWidth = 0.5f;
        List<Vector2> opening = QuestMeshKit.RoundArch(0f, L.CorridorHalfWidth, L.CorridorSpring, 13);
        List<Vector2> doorway = QuestMeshKit.Doorway(opening);
        b.Tint = Backing(CoolGrey);
        QuestMeshKit.WallWithDoorway(b, doorway, -half, half, top, front);
        QuestMeshKit.Reveal(b, doorway, front - stones, L.CorridorStartZ);
        QuestMeshKit.Face(b, new Vector3(-half, 0f, L.ChasmEndZ + 0.5f), Vector3.back, Vector3.up, 0.5f + L.PortalProud, top);     // left cheek, faces -x
        QuestMeshKit.Face(b, new Vector3(half, 0f, front), Vector3.forward, Vector3.up, 0.5f + L.PortalProud, top);                // right cheek, faces +x
        QuestMeshKit.Face(b, new Vector3(-half, top, front), Vector3.right, Vector3.forward, 2f * half, 0.5f + L.PortalProud);     // top, faces up
        var face = new QuestMeshKit.Frame(new Vector3(0f, 0f, front), Vector3.right, Vector3.up);
        QuestMeshKit.Masonry(b, face, -half, half, 0f, top, 0.6f, 0.7f, 1.3f, CoolGrey, 61,
                             stone => QuestMeshKit.InDoorway(doorway, stone, archWidth - 0.05f), stones);
        QuestMeshKit.Voussoirs(b, face, opening, archWidth, stones + 0.04f, CoolGrey, 62, true);
        QuestMeshKit.Jambs(b, face, opening, archWidth, 0.6f, stones + 0.03f, CoolGrey, 63);
        // The cornice: three steps.
        b.Tint = QuestMeshKit.Tone(CoolGrey, 0.95f);
        b.Box(new Vector3(0f, top + 0.06f, front + 0.2f), new Vector3(2f * half + 0.16f, 0.12f, 0.62f), true);
        b.Box(new Vector3(0f, top + 0.19f, front + 0.2f), new Vector3(2f * half + 0.34f, 0.14f, 0.8f), true);
        b.Tint = QuestMeshKit.Tone(CoolGrey, 0.8f);
        b.Box(new Vector3(0f, top + 0.3f, front + 0.2f), new Vector3(2f * half + 0.2f, 0.08f, 0.66f), true);

        // ---- bridgeheads. The sill's top is 2 cm above the rock; the plank's end rests on it.
        foreach (bool far in new[] { false, true })
        {
            float edge = far ? L.GapFarZ : L.GapNearZ, into = far ? 1f : -1f;      // 'into' points from the edge onto the ledge
            b.Tint = QuestMeshKit.Tone(Pale, 0.9f);
            QuestMeshKit.Stone(b, new Vector3(0f, -0.21f, edge + into * 0.2f), new Vector3(2.3f, 0.46f, 0.5f), 0.03f);
            b.Tint = QuestMeshKit.Tone(Pale, 0.75f);
            for (int side = -1; side <= 1; side += 2)
                QuestMeshKit.Stone(b, new Vector3(side * L.SlotPostX, -0.13f, edge - into * (L.SlotPostPastEdge - 0.08f)),
                                   new Vector3(0.44f, 0.3f, 2f * L.SlotPostPastEdge + 0.1f), 0.03f);
        }

        // ---- the kerb: pale stones along both edges, overhanging the pit. Missing where the old bridge tore
        //      away (and, on the near side, where the plank lies); here and there one has slipped or is gone.
        //      The far kerb is 'ruined': stones of every length and thickness, gaps where one fell into the
        //      pit, and here and there a second stone on top, what is left of a low parapet. A row of equal
        //      bricks reads as new.
        void Kerb(float x0, float x1, float edge, float into, bool ruined)
        {
            float x = x0;
            while (x < x1 - 0.4f)
            {
                float length = Mathf.Min(ruined ? Rand(0.45f, 1.7f) : Rand(0.7f, 1.25f), x1 - x);
                float middle = x + length * 0.5f;
                x += length;
                if (ruined && Rand(0f, 1f) < 0.3f) x += Rand(0.15f, 0.55f);        // a gap
                if (Rand(0f, 1f) < 0.2f) continue;                                 // gone
                bool slipped = Rand(0f, 1f) < (ruined ? 0.3f : 0.2f);
                float thick = L.KerbThickness * (ruined ? Rand(0.9f, 1.5f) : 1f);   // the bottom stays where it is
                var size = new Vector3(length - 0.03f, thick, L.KerbDepth * Rand(0.9f, 1.1f) * (ruined ? Rand(0.85f, 1.3f) : 1f));
                var at = new Vector3(middle, L.KerbTop - L.KerbThickness + thick * 0.5f - (slipped ? 0.07f : 0f),
                                     edge + into * (size.z * 0.5f - L.KerbOverhang) - into * (slipped ? 0.1f : 0f));
                b.Tint = QuestMeshKit.BlockTone(Pale, random, ruined ? 0.3f : 0.22f);
                QuestMeshKit.Stone(b, at, Quaternion.Euler(slipped ? into * -9f : Rand(-1f, 1f), Rand(-2f, 2f) * (ruined ? 2.5f : 1f), Rand(-1.5f, 1.5f)), size, 0.035f);
                if (!ruined || slipped || length < 0.8f || Rand(0f, 1f) > 0.3f) continue;
                var upper = new Vector3(length * Rand(0.5f, 0.8f), Rand(0.18f, 0.26f), size.z * Rand(0.75f, 0.95f));
                b.Tint = QuestMeshKit.BlockTone(Pale, random, 0.3f);
                QuestMeshKit.Stone(b, at + new Vector3(Rand(-0.1f, 0.1f), (thick + upper.y) * 0.5f, into * Rand(0f, 0.05f)),
                                   Quaternion.Euler(Rand(-2f, 2f), Rand(-7f, 7f), Rand(-2f, 2f)), upper, 0.03f);
            }
        }
        Kerb(L.PromontoryLeftX + 0.1f, -2.7f, L.GapNearZ, -1f, false);
        Kerb(-L.ChasmHalfWidth - 1f, -1.4f, L.GapFarZ, 1f, true);
        Kerb(1.4f, L.ChasmHalfWidth + 1f, L.GapFarZ, 1f, true);
        // One kerb stone was torn out with the bridge and lies beside the near bridgehead; three of the far
        // kerb's lie where they fell, on the far ledge.
        b.Tint = QuestMeshKit.BlockTone(Pale, random, 0.25f);
        QuestMeshKit.Stone(b, new Vector3(1.0f, 0.1f, 16.75f), Quaternion.Euler(4f, 28f, -3f), new Vector3(0.5f, 0.22f, 0.42f), 0.035f);
        foreach ((Vector3 at, Vector3 turn, float length) in new[]
                 {
                     (new Vector3(-3.6f, 0.12f, 22.45f), new Vector3(3f, 34f, -4f), 0.85f), (new Vector3(2.5f, 0.1f, 22.3f), new Vector3(-5f, -52f, 2f), 0.6f),
                     (new Vector3(4.9f, 0.16f, 22.7f), new Vector3(18f, 12f, 6f), 1.05f),
                 })
        {
            b.Tint = QuestMeshKit.BlockTone(Pale, random, 0.3f);
            QuestMeshKit.Stone(b, at, Quaternion.Euler(turn), new Vector3(length, 0.26f, 0.42f), 0.035f);
        }

        // ---- what is left of the wall that once closed the cave on both sides of the portal: courses of big
        //      cut stones, each a solid block, highest at the portal and broken down in steps away from it,
        //      with the fallen stones at its foot. It gives the cave's far side an outline and the portal a
        //      reason to stand there.
        void Ruin(float nearX, float farX, float tallest, int seed)
        {
            const float course = 0.5f;
            float direction = Mathf.Sign(farX - nearX), span = Mathf.Abs(farX - nearX);
            for (int row = 0; row * course < tallest; row++)
            {
                float along = row % 2 == 0 ? 0f : -0.4f;        // every other course starts with a short stone
                while (along < span)
                {
                    float length = Rand(0.75f, 1.3f);
                    float begin = Mathf.Max(along, 0f), end = Mathf.Min(along + length, span), centre = (begin + end) * 0.5f;
                    along += length;
                    float standing = tallest * (1f - Mathf.Pow(centre / span, 0.8f)) + (QuestSurface.Noise(new Vector3(centre * 0.9f, row * 0.5f, seed)) - 0.35f) * 0.9f;
                    if (end - begin < 0.3f || (row + 1) * course > standing + 0.25f) continue;
                    var size = new Vector3(end - begin - 0.02f, course - 0.02f, L.RuinDepth * Rand(0.85f, 1.1f));
                    b.Tint = QuestMeshKit.BlockTone(CoolGrey, random, 0.2f);
                    QuestMeshKit.Stone(b, new Vector3(nearX + direction * centre, (row + 0.5f) * course, front + size.z * 0.5f + Rand(-0.03f, 0.03f)),
                                       Quaternion.Euler(Rand(-1f, 1f), Rand(-1.5f, 1.5f), Rand(-1f, 1f)), size, 0.035f);
                }
            }
            QuestMeshKit.Rubble(b, new Vector3(farX - direction * 0.3f, 0f, front - 0.45f), 0.85f, 9, CoolGrey, seed, 0.36f);
        }
        Ruin(-half - 0.01f, -L.RuinReach, L.RuinHeight, 71);
        Ruin(half + 0.01f, L.RuinReach - 0.3f, L.RuinHeight - 0.5f, 72);

        // ---- paving stones: two rows of uneven slabs from the hall's doorway to the near sill, and from the
        //      far sill to the portal, a hair proud of the rock.
        var ground = new QuestMeshKit.Frame(new Vector3(0f, -0.012f, 0f), Vector3.right, Vector3.forward);
        void Path(float z0, float z1)
        {
            for (int row = -1; row <= 1; row += 2)
            {
                float z = z0 + Rand(0f, 0.2f);
                while (z < z1 - 0.5f)
                {
                    float length = Mathf.Min(Rand(0.7f, 1.15f), z1 - z), width = Rand(0.72f, 0.86f);
                    float x = row * (width * 0.5f + 0.02f) + Rand(-0.03f, 0.03f), skew = Rand(-0.03f, 0.03f);
                    QuestMeshKit.Block(b, ground, new Vector2(x - width * 0.5f, z + skew), new Vector2(x - width * 0.5f, z + length - 0.03f + skew),
                                       new Vector2(x + width * 0.5f, z + length - 0.03f - skew), new Vector2(x + width * 0.5f, z - skew),
                                       Rand(0.03f, 0.045f), 0.02f, QuestMeshKit.BlockTone(Pale, random, 0.3f), random, Rand(0f, 1f) < 0.3f ? 0.09f : 0f);
                    z += length;
                }
            }
        }
        Path(L.ChasmStartZ + 0.05f, L.GapNearZ - 0.5f);
        Path(L.GapFarZ + 0.5f, front);
        return b.ToPaintedMesh("QChasmStone");
    }

    // ------------------------------------------------------------------ wood, rope and iron

    /// <summary>
    /// The four posts that mark where the bridge goes, each with an iron band, a ring and what is left of
    /// the bridge's ropes, and the remains of the old bridge: one rope that still hangs from the far right
    /// post across the bay to the rock stack, with the stumps of boards on it, broken board ends on the
    /// sills, a splintered board and a coil of rope.
    /// Submeshes: 0 wood (M_QPlank: dark oak posts, pale stumps, hemp rope, by vertex colour), 1 iron.
    /// </summary>
    private static Mesh ChasmPosts()
    {
        var b = new QuestPaintBuilder { UvScale = 0.8f };
        var random = new System.Random(9);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        Color32 hemp = QuestMeshKit.Tone(new Color(1f, 0.93f, 0.74f));
        const float h = L.SlotPostHeight;

        foreach (bool far in new[] { false, true })
            for (int side = -1; side <= 1; side += 2)
            {
                var foot = new Vector3(side * L.SlotPostX, 0.02f, far ? L.GapFarZ - L.SlotPostPastEdge : L.GapNearZ + L.SlotPostPastEdge);
                float toGap = far ? -1f : 1f;
                b.Place(foot, Quaternion.Euler(Rand(-3f, 3f), Rand(0f, 90f), Rand(-3f, 3f)), Vector3.one);
                b.Submesh = 0;
                b.Tint = QuestMeshKit.Tone(DarkOak, Rand(0.85f, 1.1f));
                b.Lathe(new[] { new Vector2(0.1f, 0f), new Vector2(0.09f, h - 0.06f), new Vector2(0.07f, h), new Vector2(0.001f, h + 0.01f) }, 10, true);
                b.Submesh = 1;
                b.Lathe(new[] { new Vector2(0.097f, h - 0.2f), new Vector2(0.104f, h - 0.19f), new Vector2(0.104f, h - 0.13f), new Vector2(0.095f, h - 0.12f) }, 10);
                b.ResetPlace();
                // An iron ring on a staple, on the side toward the gap, and the rope that was tied to it:
                // two turns around the post and an end that hangs over the edge, frayed.
                Vector3 staple = foot + new Vector3(0f, h - 0.3f, toGap * 0.1f);
                b.Place(staple + new Vector3(0f, -0.05f, toGap * 0.035f), Quaternion.Euler(0f, 0f, 90f), Vector3.one);
                b.Torus(0.05f, 0.009f, 10, 4);
                b.ResetPlace();
                b.Rod(staple, staple + new Vector3(0f, 0f, toGap * 0.04f), 0.012f, 5);
                b.Submesh = 0;
                b.Tint = hemp;
                for (int turn = 0; turn < 2; turn++)
                {
                    b.Place(foot + Vector3.up * (h - 0.36f - turn * 0.034f));
                    b.Torus(0.105f, 0.016f, 10, 4);
                }
                b.ResetPlace();
                float length = far ? Rand(1.3f, 2.1f) : Rand(0.35f, 0.7f);
                Vector3 knot = staple + new Vector3(0f, -0.1f, toGap * 0.04f), over = knot + new Vector3(side * 0.05f, -0.22f, toGap * 0.32f);
                var rope = new List<Vector3> { knot, knot + new Vector3(side * 0.02f, -0.08f, toGap * 0.2f), over };
                for (int i = 1; i <= 3; i++) rope.Add(over + new Vector3(Rand(-0.04f, 0.04f), -length * i / 3f, toGap * Rand(0f, 0.05f)));
                QuestMeshKit.Rope(b, rope, 0.016f);
            }

        // Stumps: each is two splinters of different length that sag over the gap. There is none on the near
        // left, where the plank lies. (x of the stump's middle, the edge it hangs over, toward the gap +1 or -1)
        b.Submesh = 0;
        float halfPlank = L.PlankSize.x * 0.5f;
        foreach ((float x, float edge, float toGap) in new[] { (halfPlank + 0.13f, L.GapNearZ, 1f), (-halfPlank - 0.13f, L.GapFarZ, -1f), (halfPlank + 0.13f, L.GapFarZ, -1f) })
            for (int splinter = 0; splinter < 2; splinter++)
            {
                float length = splinter == 0 ? 0.95f : 0.62f, over = length - 0.38f;       // 'over' metres hang past the edge
                var middle = new Vector3(x + (splinter - 0.5f) * 0.105f, 0.045f, edge + toGap * (over - length * 0.5f));
                b.Tint = QuestMeshKit.Tone(Color.white, 0.8f + splinter * 0.15f);
                b.Place(middle, Quaternion.Euler(toGap * (5f + splinter * 4f), 0f, 0f), Vector3.one);
                QuestMeshKit.GrainBox(b, Vector3.zero, new Vector3(0.1f, 0.05f, length), 2.64f, 0.125f + splinter * 0.25f);
            }
        // One hand rope of the old bridge is still tied to the far right post. Its other end caught on the rock
        // stack under the right brazier when the bridge fell, so it hangs across the right bay with what is left
        // of four boards tied to it: seen from the station it crosses the abyss, and a glance says that a bridge
        // was here and fell. (Past the bridgehead it is below floor level, out of the plank's way.)
        b.ResetPlace();
        b.Tint = hemp;
        Vector3 stack = L.Braziers[1];
        var onPost = new Vector3(L.SlotPostX, h - 0.3f, L.GapFarZ - L.SlotPostPastEdge - 0.13f);
        var onStack = stack + new Vector3(-0.42f, -0.42f, 0.2f);
        // (Not much sag: lower, most of it would hang out of sight behind the near ledge.)
        List<Vector3> span = QuestMeshKit.Hang(onPost, onStack, 0.5f, 18);
        QuestMeshKit.Rope(b, span, 0.024f, 6);
        // The loop that holds it: around the stack's neck, where the rock is thinnest under its cap.
        b.Place(new Vector3(stack.x, -0.42f, stack.z), Quaternion.Euler(7f, 0f, -5f), Vector3.one);
        b.Torus(0.46f, 0.024f, 18, 5);
        b.ResetPlace();
        foreach ((int knot, float drop, float length, float turn) in new[] { (4, 0.16f, 0.6f, 25f), (8, 0.24f, 0.95f, -40f), (11, 0.2f, 0.75f, 70f), (14, 0.14f, 0.5f, 10f) })
        {
            Vector3 tied = span[knot];
            b.Tint = hemp;
            QuestMeshKit.Rope(b, new List<Vector3> { tied, tied + Vector3.down * drop }, 0.014f);
            // The board hangs on end (its grain along y): built lying along z, then turned.
            b.Tint = QuestMeshKit.Tone(Color.white, 0.75f);
            b.Place(tied + Vector3.down * (drop + length * 0.5f), Quaternion.Euler(90f + Rand(-8f, 8f), turn, Rand(-10f, 10f)), Vector3.one);
            QuestMeshKit.GrainBox(b, Vector3.zero, new Vector3(0.24f, 0.045f, length), 2.64f, 0.125f + 0.25f * (knot % 4));
            b.ResetPlace();
        }

        // A splintered board that was thrown clear, and a coil of rope beside it.
        b.Tint = QuestMeshKit.Tone(Color.white, 0.85f);
        b.Place(new Vector3(0.98f, 0.03f, 15.2f), Quaternion.Euler(1.5f, 38f, 2f), Vector3.one);
        QuestMeshKit.GrainBox(b, Vector3.zero, new Vector3(0.24f, 0.045f, 1.3f), 2.64f, 0.5f);
        b.Place(new Vector3(1.12f, 0.03f, 15.72f), Quaternion.Euler(-2f, 52f, 6f), Vector3.one);
        QuestMeshKit.GrainBox(b, Vector3.zero, new Vector3(0.11f, 0.04f, 0.7f), 2.64f, 0.75f);
        b.Tint = hemp;
        for (int turn = 0; turn < 3; turn++)
        {
            b.Place(new Vector3(-1.75f, 0.02f + turn * 0.03f, 13.9f), Quaternion.Euler(Rand(-4f, 4f), 0f, Rand(-4f, 4f)), Vector3.one);
            b.Torus(0.2f - turn * 0.022f, 0.017f, 14, 4);
        }
        b.ResetPlace();
        QuestMeshKit.Rope(b, new List<Vector3> { new Vector3(-1.56f, 0.018f, 13.95f), new Vector3(-1.3f, 0.016f, 14.2f), new Vector3(-1.18f, 0.016f, 14.6f) }, 0.016f);
        return b.ToPaintedMesh("QChasmPosts");
    }

    /// <summary>
    /// One broken board of the old bridge, hanging by two short ropes: the origin is where the ropes are
    /// tied (QuestLevelLayout.HangingBoards), the board hangs down from it. Three of them sway under the far
    /// bridgehead (QuestSway). One material: M_QPlank.
    /// </summary>
    private static Mesh HangingBoard()
    {
        var b = new QuestPaintBuilder { UvScale = 0.8f };
        const float width = 0.26f, length = 1.25f, drop = 0.16f;
        b.Tint = QuestMeshKit.Tone(new Color(1f, 0.93f, 0.74f));
        for (int side = -1; side <= 1; side += 2)
            QuestMeshKit.Rope(b, new List<Vector3> { new Vector3(side * 0.03f, 0f, 0f), new Vector3(side * 0.09f, -drop, 0f), new Vector3(side * 0.09f, -drop - 0.12f, 0.02f) }, 0.014f);
        // The board hangs on end (its grain along y): built lying along z, then turned.
        b.Tint = QuestMeshKit.Tone(Color.white, 0.82f);
        b.Place(new Vector3(0f, -drop - length * 0.5f, 0f), Quaternion.Euler(90f, 0f, 0f), Vector3.one);
        QuestMeshKit.GrainBox(b, Vector3.zero, new Vector3(width, 0.045f, length), 2.64f, 0.25f);
        // The broken lower end: two splinters of different length.
        b.Tint = QuestMeshKit.Tone(Color.white, 0.7f);
        QuestMeshKit.GrainBox(b, new Vector3(-0.07f, 0f, length * 0.5f + 0.14f), new Vector3(0.1f, 0.04f, 0.28f), 2.64f, 0.25f);
        QuestMeshKit.GrainBox(b, new Vector3(0.08f, 0f, length * 0.5f + 0.07f), new Vector3(0.07f, 0.035f, 0.14f), 2.64f, 0.25f);
        b.ResetPlace();
        return b.ToPaintedMesh("QHangingBoard");
    }

    private static Mesh ChasmFlames()
    {
        var flames = new List<QuestMeshKit.Flame>();
        foreach (Vector3 brazier in L.Braziers) QuestMeshKit.BrazierFlames(flames, brazier, L.ChasmIgniteDelay);
        TorchFlames(flames, L.ChasmTorches);
        return QuestMeshKit.FlameMesh("QChasmFlames", flames);
    }
}
