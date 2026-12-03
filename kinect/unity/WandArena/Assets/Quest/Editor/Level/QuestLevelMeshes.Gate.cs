using System.Collections.Generic;
using UnityEngine;
using L = QuestLevelLayout;

// Room5_GateChamber (QUEST-SPEC-ACTS-2-3.md 4.2, 8.3): a vaulted chamber at the top of the stair, x -3 .. 3,
// z 65.8 .. 76, floor y 6, walls to the spring at y 10 and a barrel vault to y 13, three transverse ribs. The
// stair comes up through an arch in its back wall; the end wall holds the gate (3.6 x 4.6 m) in a heavy stone
// frame: two leaves of oak boards under iron bands, studs and plates, a lock box on the right leaf with its
// keyhole on top (the key goes in from above, its bow toward the player), a bolt on each leaf across the seam.
// The key hangs on its chain from the last rib, at (-1.8, 9.2, 73.6). The same grey stone as the stair, warmed
// by two torches. Meshes are in world coordinates, except the parts that move: the leaves (around their hinges),
// the bolt, the key and the chain (around their own origins).
public static partial class QuestLevelMeshes
{
    private const float GateUvScale = 1.6f;
    // The key (around its middle; its shaft along +z, the bit at +z, the bow's ring at -z, the bit's teeth along +x).
    // Polish, 22 Nov: 1.35 times its first size (KeyScale; 0.92 m long), so it reads from station 7.
    public const float KeyScale = 1.35f;
    public const float KeyShaftFrom = -0.2f * KeyScale, KeyShaftTo = 0.3f * KeyScale, KeyBowCentre = -0.285f * KeyScale, KeyBowRadius = 0.085f * KeyScale;
    public const float KeyInLock = 0.17f;                       // how far the key goes into the lock box's top (its bit all in)
    /// <summary>The top of the iron ring through the key's bow (key-local z): where it hangs from its chain.</summary>
    public const float KeyBowTop = KeyBowCentre - KeyBowRadius - (0.03f + 0.032f) * KeyScale;
    // The lock box on the right leaf (world, shut): its middle, size; the keyhole is in the middle of its top.
    public static readonly Vector3 GateLockBox = new Vector3(0.5f, 7.12f, 75.80f);
    public static readonly Vector3 GateLockBoxSize = new Vector3(0.34f, 0.38f, 0.14f);
    public static Vector3 GateKeySlotAt => new Vector3(GateLockBox.x, GateLockBox.y + GateLockBoxSize.y * 0.5f - KeyInLock + KeyShaftTo, GateLockBox.z);
    // The hook in the last rib's underside the key's chain hangs from (GateKeyChain's origin).
    public static Vector3 GateHook => new Vector3(L.GateKeyHang.x, RibUnderside(L.GateKeyHang.x) - 0.04f, L.GateKeyHang.z);
    // The bolts: [0] on LeafL near the top, [1] from the lock box on LeafR; heights above the floor.
    public static readonly float[] GateBoltY = { 3.55f, GateLockBox.y - L.GateFloor + 0.02f };
    public const float GateBoltZ = -0.165f;                    // in front of the leaf (leaf-local z)
    public static readonly float[] GateBandY = { 0.32f, 1.62f, 2.55f, 3.25f, 4.3f };

    private static void GateChamber()
    {
        Save(GateFloorMesh());
        Save(GateStone());
        Save(Torches("QGateTorches", L.GateTorchesAct2, 0.15f));
        var flames = new List<QuestMeshKit.Flame>();
        TorchFlames(flames, L.GateTorchesAct2);
        Save(QuestMeshKit.FlameMesh("QGateFlames", flames));
        Save(GateLeaf("QGateLeafL", true));
        Save(GateLeaf("QGateLeafR", false));
        Save(GateBolt());
        Save(GateKey());
        Save(GateChain());
        Save(GateProps());
    }

    /// <summary>The underside of a rib (GateRibDepth below the vault) at x.</summary>
    private static float RibUnderside(float x)
    {
        float r = L.GateChamberHalfWidth - L.GateRibDepth;
        return L.GateFloor + L.GateChamberSpring + Mathf.Sqrt(Mathf.Max(0f, r * r - x * x));
    }

    /// <summary>The chamber's creases: darker toward the floor, the corners and up in the vault.</summary>
    private static float GateOcclusion(Vector3 p, Vector3 n)
    {
        float up = p.y - L.GateFloor;
        float side = L.GateChamberHalfWidth - Mathf.Abs(p.x);
        float ends = Mathf.Min(p.z - L.GateChamberZ, L.GateEndZ - p.z);
        float o = Open(up, 0.9f, 0.55f) * Mathf.Lerp(1f, 0.7f, Smooth(L.GateChamberSpring, L.GateChamberHeight, up));
        if (up < 0.05f) o *= Open(side, 0.8f, 0.5f) * Open(ends, 0.6f, 0.6f);
        return o;
    }

    // ------------------------------------------------------------------ the floor

    /// <summary>Flagstones (M_QFlag) on the dark bed, worn paler down the middle where people walked to the gate.</summary>
    private static Mesh GateFloorMesh()
    {
        var b = new QuestPaintBuilder { UvScale = 1.3f };
        float w = L.GateChamberHalfWidth, y = L.GateFloor;
        b.Tint = Backing(Flag);
        Floor(b, -w, w, L.GateChamberZ, L.GateEndZ, y - FloorJoint);
        Color Tone(Rect stone) => Color.Lerp(Flag, Color.Lerp(Flag, Pale, 0.35f), 1f - Smooth(0.4f, 1.6f, Mathf.Abs(stone.center.x)));
        QuestMeshKit.Masonry(b, FloorFrame(y - FloorJoint), -w, w, L.GateChamberZ, L.GateEndZ, 0.8f, 0.65f, 1.35f, Flag, 451, null, FloorJoint, Tone, 0.08f);
        return b.ToPaintedMesh("QGateFloor", (p, n) =>
            Open(w - Mathf.Abs(p.x), 0.9f, 0.5f) * Open(p.z - L.GateChamberZ, 0.5f, 0.65f) * Open(L.GateEndZ - p.z, 0.4f, 0.6f));
    }

    // ------------------------------------------------------------------ the stone

    /// <summary>
    /// The chamber's stone (M_QBlocks): the shell, the side walls in courses, the vault in courses of wedge
    /// stones, the back wall round the stair's arch, the end wall round the gate's frame, three ribs on
    /// pilasters, a stone bench and rubble.
    /// </summary>
    private static Mesh GateStone()
    {
        var b = new QuestPaintBuilder { UvScale = GateUvScale };
        var random = new System.Random(461);
        float w = L.GateChamberHalfWidth, y0 = L.GateFloor, spring = y0 + L.GateChamberSpring, z0 = L.GateChamberZ, z1 = L.GateEndZ;
        Color stone = AscentStone, trim = Color.Lerp(AscentStone, Pale, 0.22f);
        const int arc = 16;

        // ---- the shell behind the stones: the walls to the spring, the vault's half circle, in strips along z.
        b.Tint = Backing(stone);
        for (int side = -1; side <= 1; side += 2)
            QuestMeshKit.Quad(b, new Vector3(side * w, y0 - 0.1f, z0), new Vector3(side * w, spring, z0), new Vector3(side * w, spring, z1),
                              new Vector3(side * w, y0 - 0.1f, z1), new Vector3(-side, 0f, 0f));
        Vector3 V(float a, float z) => new Vector3(-Mathf.Cos(a) * w, spring + Mathf.Sin(a) * w, z);
        for (int k = 0; k < arc; k++)
        {
            float a0 = Mathf.PI * k / arc, a1 = Mathf.PI * (k + 1) / arc;
            Vector3 inward = -new Vector3(-Mathf.Cos((a0 + a1) * 0.5f), Mathf.Sin((a0 + a1) * 0.5f), 0f);
            QuestMeshKit.Quad(b, V(a0, z0), V(a1, z0), V(a1, z1), V(a0, z1), inward);
        }

        // ---- the side walls: a plinth course of big dark stones, then courses to the spring.
        var left = new QuestMeshKit.Frame(new Vector3(-w, y0, z0), Vector3.forward, Vector3.up);
        var right = new QuestMeshKit.Frame(new Vector3(w, y0, z1), Vector3.back, Vector3.up);
        float length = z1 - z0;
        for (int side = 0; side < 2; side++)
        {
            QuestMeshKit.Frame f = side == 0 ? left : right;
            QuestMeshKit.Masonry(b, f, 0f, length, 0f, 0.6f, 0.6f, 1.1f, 1.9f, Color.Lerp(stone, Color.black, 0.18f), 470 + side, null, 0.08f);
            QuestMeshKit.Masonry(b, f, 0f, length, 0.6f, L.GateChamberSpring, 0.57f, 0.7f, 1.5f, stone, 472 + side, null, 0.035f);
        }

        // ---- the vault: 16 courses round the half circle, stones of random length along z.
        for (int k = 0; k < arc; k++)
        {
            float a0 = Mathf.PI * k / arc, a1 = Mathf.PI * (k + 1) / arc, am = (a0 + a1) * 0.5f;
            Vector3 inward = -new Vector3(-Mathf.Cos(am), Mathf.Sin(am), 0f);
            Color tone = stone * Mathf.Lerp(0.95f, 0.78f, Mathf.Sin(am));
            tone.a = 1f;
            float z = z0 + (k % 2 == 0 ? 0f : 0.37f);
            if (z > z0) Block3D(b, V(a0, z0), V(a1, z0), V(a1, z), V(a0, z), inward, 0.03f, 0.018f, QuestMeshKit.BlockTone(tone, random, 0.12f), random);
            while (z < z1 - 0.05f)
            {
                float zn = Mathf.Min(z1, z + Mathf.Lerp(0.55f, 0.95f, (float)random.NextDouble()));
                if (z1 - zn < 0.3f) zn = z1;
                Block3D(b, V(a0, z), V(a1, z), V(a1, zn), V(a0, zn), inward, 0.03f * Mathf.Lerp(0.7f, 1.2f, (float)random.NextDouble()),
                        Mathf.Lerp(0.014f, 0.024f, (float)random.NextDouble()), QuestMeshKit.BlockTone(tone, random, 0.12f), random);
                z = zn;
            }
        }

        // ---- the two end walls, each a lunette under the vault: the back one round the stair's arch, the end one round the gate.
        float Lunette(float x) => L.GateChamberSpring + Mathf.Sqrt(Mathf.Max(0f, w * w - x * x));
        // Back wall (z 65.8, facing +z): local frame turned round, so local x = -world x (symmetric anyway).
        float mouthSpring = L.StairSpringY(L.StairTopZ) - y0;
        List<Vector2> mouthArch = QuestMeshKit.RoundArch(0f, L.StairHalfWidth, mouthSpring, 12);
        List<Vector2> mouth = QuestMeshKit.Doorway(mouthArch);
        float MouthTop(float x) => Mathf.Abs(x) >= L.StairHalfWidth ? 0f : mouthSpring + Mathf.Sqrt(L.StairHalfWidth * L.StairHalfWidth - x * x);
        b.Place(new Vector3(0f, y0, z0), Quaternion.Euler(0f, 180f, 0f), Vector3.one);
        LunetteWall(b, Lunette, MouthTop, stone, 480, s => QuestMeshKit.InDoorway(mouth, s, 0.33f));
        QuestMeshKit.Voussoirs(b, new QuestMeshKit.Frame(Vector3.zero, Vector3.right, Vector3.up), mouthArch, 0.4f, 0.075f, trim, 482, true);
        QuestMeshKit.Jambs(b, new QuestMeshKit.Frame(Vector3.zero, Vector3.right, Vector3.up), mouthArch, 0.4f, 0.6f, 0.065f, trim, 483);
        // End wall (z 76, facing -z): the gate's opening and its frame.
        float gx = L.GateHalfWidth, gh = L.GateHeight;
        float GateTop(float x) => Mathf.Abs(x) >= gx ? 0f : gh;
        b.Place(new Vector3(0f, y0, z1));
        var face = new QuestMeshKit.Frame(Vector3.zero, Vector3.right, Vector3.up);
        var frameRect = new Rect(-gx - 0.32f, -1f, 2f * gx + 0.64f, gh + 1f + 0.62f);
        LunetteWall(b, Lunette, GateTop, stone, 485, s => s.Overlaps(frameRect));
        // The frame: jambs of long and short stones, a lintel, a moulded hood over it.
        var frameRandom = new System.Random(487);
        int rows = 6;
        float course = gh / rows;
        for (int side = -1; side <= 1; side += 2)
            for (int row = 0; row < rows; row++)
            {
                float reach = row % 2 == 0 ? 0.52f : 0.36f;
                float inner = side * gx, outer = side * (gx + reach);
                QuestMeshKit.Block(b, face, new Rect(Mathf.Min(inner, outer), row * course, reach, course), 0.075f, 0.022f,
                                   QuestMeshKit.BlockTone(trim, frameRandom), frameRandom);
            }
        QuestMeshKit.Block(b, face, new Rect(-gx - 0.5f, gh, 2f * gx + 1f, 0.62f), 0.1f, 0.03f, QuestMeshKit.BlockTone(Color.Lerp(trim, Pale, 0.15f), frameRandom, 0.08f), frameRandom);
        b.Tint = QuestMeshKit.Tone(trim, 0.85f);
        QuestMeshKit.Stone(b, new Vector3(0f, gh + 0.69f, -0.13f), new Vector3(2f * gx + 1.3f, 0.14f, 0.26f), 0.03f);
        // A line of runes cut in the lintel, the sanctum's script: the way out of the temple.
        b.Tint = QuestMeshKit.Tone(Pale, 0.8f);
        QuestMeshKit.RuneRow(b, new QuestMeshKit.Frame(new Vector3(0f, 0f, -0.1f), Vector3.right, Vector3.up), -gx + 0.1f, gx - 0.1f, gh + 0.31f, 0.3f, 0.46f, 77, 0.006f);
        // The gate's reveal inside the end wall's own thickness (0 .. 0.04 m: the yard's wall carries on from z 76).
        b.ResetPlace();

        // ---- three ribs across the vault, on pilasters down the walls.
        var section = new List<Vector2>();
        var inwards = new List<Vector2>();
        section.Add(new Vector2(-w, y0));
        inwards.Add(Vector2.right);
        for (int i = 0; i <= arc; i++)
        {
            float a = Mathf.PI * i / arc;
            section.Add(new Vector2(-Mathf.Cos(a) * w, spring + Mathf.Sin(a) * w));
            inwards.Add(new Vector2(Mathf.Cos(a), -Mathf.Sin(a)));
        }
        section.Add(new Vector2(w, y0));
        inwards.Add(Vector2.left);
        foreach (float rz in L.GateRibZ)
        {
            // Each rib in stones: the tone changes every second point of the section.
            for (int i = 0; i + 1 < section.Count; i += 2)
            {
                int n = Mathf.Min(3, section.Count - i);
                b.Tint = QuestMeshKit.BlockTone(trim, random, 0.12f);
                QuestMeshKit.Rib(b, section.GetRange(i, n), inwards.GetRange(i, n), rz, L.GateRibWidth, L.GateRibDepth);
            }
            // The pilasters' bases and the impost blocks at the spring.
            b.Tint = QuestMeshKit.BlockTone(trim, random, 0.1f);
            for (int side = -1; side <= 1; side += 2)
            {
                QuestMeshKit.Stone(b, new Vector3(side * (w - 0.12f), y0 + 0.2f, rz), new Vector3(0.24f, 0.4f, L.GateRibWidth + 0.14f), 0.03f);
                QuestMeshKit.Stone(b, new Vector3(side * (w - 0.13f), spring - 0.08f, rz), new Vector3(0.26f, 0.16f, L.GateRibWidth + 0.16f), 0.025f);
            }
        }
        // The hook's boss under the last rib, where the key's chain hangs.
        b.Tint = QuestMeshKit.Tone(trim, 0.9f);
        Vector3 hook = GateHook;
        QuestMeshKit.Stone(b, hook + new Vector3(0f, 0.07f, 0f), new Vector3(0.22f, 0.12f, 0.28f), 0.03f);

        // ---- a stone bench along the left wall and some fallen stone.
        b.Tint = QuestMeshKit.BlockTone(trim, random, 0.1f);
        for (int i = 0; i < 3; i++)
        {
            float bz = 68.9f + i * 0.85f;
            QuestMeshKit.Stone(b, new Vector3(-w + 0.27f, y0 + 0.2f, bz), new Vector3(0.36f, 0.4f, 0.3f), 0.025f);
        }
        b.Tint = QuestMeshKit.BlockTone(trim, random, 0.08f);
        QuestMeshKit.Stone(b, new Vector3(-w + 0.3f, y0 + 0.45f, 69.75f), new Vector3(0.5f, 0.1f, 2.2f), 0.02f);
        QuestMeshKit.Rubble(b, new Vector3(2.45f, y0, 67.0f), 0.45f, 7, stone, 491, 0.2f);
        QuestMeshKit.Rubble(b, new Vector3(-2.5f, y0, 75.2f), 0.4f, 6, stone, 492, 0.18f);
        QuestMeshKit.Rubble(b, new Vector3(2.55f, y0, 74.6f), 0.35f, 5, stone, 493, 0.16f);
        // The gate's sill on the chamber side: the leaves' feet stand behind it.
        b.Tint = QuestMeshKit.BlockTone(trim, random, 0.08f);
        QuestMeshKit.Stone(b, new Vector3(0f, y0 + 0.035f, z1 - 0.26f), new Vector3(2f * L.GateHalfWidth + 0.5f, 0.07f, 0.26f), 0.02f);
        // The envelope (the gate's opening and the stair's mouth left free).
        b.Tint = QuestMeshKit.Tone(stone, 0.08f, 0.3f);
        Envelope(b, -w - 0.4f, w + 0.4f, y0 - 0.5f, y0 + L.GateChamberHeight + 0.5f, z0 - 0.02f, z1 + 0.03f, StairMouth,
                 x => Mathf.Abs(x) < gx - 0.02f ? new Vector2(y0 - 0.02f, y0 + gh) : (Vector2?)null);       // a little inside the leaves' edges
        return b.ToPaintedMesh("QGateStone", GateOcclusion);
    }

    /// <summary>
    /// An end wall of the chamber in the builder's local frame (the wall in the plane z = 0, seen from -z, the
    /// floor at y = 0): the backing between the floor (or the opening's top) and the lunette under the vault, then
    /// courses of stones that keep under the lunette and out of 'leaveOut' (the opening and its frame).
    /// </summary>
    private static void LunetteWall(QuestPaintBuilder b, System.Func<float, float> lunette, System.Func<float, float> openingTop, Color stone, int seed,
                                    System.Func<Rect, bool> leaveOut)
    {
        float w = L.GateChamberHalfWidth;
        b.Tint = Backing(stone);
        const int strips = 48;
        for (int i = 0; i < strips; i++)
        {
            float xa = Mathf.Lerp(-w, w, i / (float)strips), xb = Mathf.Lerp(-w, w, (i + 1) / (float)strips);
            float ba = openingTop(xa), bb = openingTop(xb);
            // Where the strip crosses the opening's side, split it so the opening's edge stays straight.
            if ((ba > 0f) != (bb > 0f))
            {
                float edge = FindEdge(openingTop, xa, xb);
                StripQuad(b, xa, edge, openingTop, lunette);
                StripQuad(b, edge, xb, openingTop, lunette);
                continue;
            }
            StripQuad(b, xa, xb, openingTop, lunette);
        }
        var f = new QuestMeshKit.Frame(Vector3.zero, Vector3.right, Vector3.up);
        float top = L.GateChamberHeight;
        bool Out(Rect s)
        {
            if (leaveOut(s)) return true;
            foreach (float x in new[] { s.xMin, s.center.x, s.xMax })
                if (s.yMax > lunette(Mathf.Clamp(x, -w, w)) - 0.04f) return true;
            return s.xMin < -w || s.xMax > w;
        }
        QuestMeshKit.Masonry(b, f, -w, w, 0f, 0.6f, 0.6f, 1.0f, 1.7f, Color.Lerp(stone, Color.black, 0.18f), seed, Out, 0.08f);
        QuestMeshKit.Masonry(b, f, -w, w, 0.6f, top, 0.57f, 0.6f, 1.4f, stone, seed + 1, Out, 0.035f);
    }

    /// <summary>The x between xa and xb where openingTop changes between 0 and above 0 (by halving).</summary>
    private static float FindEdge(System.Func<float, float> openingTop, float xa, float xb)
    {
        bool aIn = openingTop(xa) > 0f;
        for (int i = 0; i < 20; i++)
        {
            float m = (xa + xb) * 0.5f;
            if ((openingTop(m) > 0f) == aIn) xa = m; else xb = m;
        }
        return (xa + xb) * 0.5f;
    }

    private static void StripQuad(QuestPaintBuilder b, float xa, float xb, System.Func<float, float> openingTop, System.Func<float, float> lunette)
    {
        float m = (xa + xb) * 0.5f;
        float bottom = openingTop(m);
        if (xb - xa < 1e-4f) return;
        // Inside the opening the strip starts at its top, beside it a little under the floor (no slit at the floor's edge).
        float ba = bottom > 0f ? openingTop(Mathf.Lerp(xa, xb, 0.001f)) : -0.06f, bb = bottom > 0f ? openingTop(Mathf.Lerp(xa, xb, 0.999f)) : -0.06f;
        QuestMeshKit.Quad(b, new Vector3(xa, ba, 0f), new Vector3(xa, lunette(xa), 0f), new Vector3(xb, lunette(xb), 0f), new Vector3(xb, bb, 0f), Vector3.back);
    }

    // ------------------------------------------------------------------ the envelope round rooms 4-5

    /// <summary>
    /// A dark box round a room, its faces looking in (Backing tone), with an end's opening left free: whatever hairline
    /// crack the room's own stonework has shows this, not what lies beyond (after the swap on the landing the yard's sky
    /// and far ranges would show through, and the render check of the swap sees every such pixel). End faces lie in the
    /// planes z0 and z1; hole0 / hole1 give the opening's bottom and top at x (null where there is none).
    /// </summary>
    private static void Envelope(QuestPaintBuilder b, float x0, float x1, float y0, float y1, float z0, float z1,
                                 System.Func<float, Vector2?> hole0, System.Func<float, Vector2?> hole1)
    {
        QuestMeshKit.Quad(b, new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1), Vector3.right);
        QuestMeshKit.Quad(b, new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1), Vector3.left);
        QuestMeshKit.Quad(b, new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), Vector3.down);
        QuestMeshKit.Quad(b, new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x0, y0, z1), Vector3.up);
        foreach ((float z, Vector3 facing, System.Func<float, Vector2?> hole) in new[] { (z0, Vector3.forward, hole0), (z1, Vector3.back, hole1) })
        {
            const int strips = 64;
            for (int i = 0; i < strips; i++)
            {
                float xa = Mathf.Lerp(x0, x1, i / (float)strips), xb = Mathf.Lerp(x0, x1, (i + 1) / (float)strips);
                Vector2? ha = hole?.Invoke(xa + 1e-4f), hb = hole?.Invoke(xb - 1e-4f);
                if (ha.HasValue != hb.HasValue)
                {
                    // Split at the opening's side, so its edge stays straight.
                    float lo = xa, hi = xb;
                    bool aIn = ha.HasValue;
                    for (int k = 0; k < 20; k++)
                    {
                        float m = (lo + hi) * 0.5f;
                        if (hole(m).HasValue == aIn) lo = m; else hi = m;
                    }
                    EnvelopeStrip(b, xa, lo, y0, y1, z, facing, hole);
                    EnvelopeStrip(b, hi, xb, y0, y1, z, facing, hole);
                    continue;
                }
                EnvelopeStrip(b, xa, xb, y0, y1, z, facing, hole);
            }
        }
    }

    private static void EnvelopeStrip(QuestPaintBuilder b, float xa, float xb, float y0, float y1, float z, Vector3 facing, System.Func<float, Vector2?> hole)
    {
        if (xb - xa < 1e-4f) return;
        Vector2? ha = hole?.Invoke(xa + 1e-4f), hb = hole?.Invoke(xb - 1e-4f);
        if (!ha.HasValue || !hb.HasValue)
        {
            QuestMeshKit.Quad(b, new Vector3(xa, y0, z), new Vector3(xa, y1, z), new Vector3(xb, y1, z), new Vector3(xb, y0, z), facing);
            return;
        }
        QuestMeshKit.Quad(b, new Vector3(xa, y0, z), new Vector3(xa, ha.Value.x, z), new Vector3(xb, hb.Value.x, z), new Vector3(xb, y0, z), facing);
        QuestMeshKit.Quad(b, new Vector3(xa, ha.Value.y, z), new Vector3(xa, y1, z), new Vector3(xb, y1, z), new Vector3(xb, hb.Value.y, z), facing);
    }

    /// <summary>The stair's mouth into the gate chamber (the shaft's profile at z 65.8): bottom and top at x, or null.</summary>
    private static Vector2? StairMouth(float x)
    {
        if (Mathf.Abs(x) >= L.StairHalfWidth) return null;
        float spring = L.StairSpringY(L.StairTopZ);
        return new Vector2(L.StairTopY - 0.02f, spring + Mathf.Sqrt(L.StairHalfWidth * L.StairHalfWidth - x * x) + 0.02f);
    }

    // ------------------------------------------------------------------ the gate's leaves and bolts

    /// <summary>
    /// One leaf of the gate around its hinge (QuestNames.LeafL / LeafR: the origin on the hinge at the floor, at
    /// the leaf's yard face; the leaf reaches toward the middle along +x for LeafL, -x for LeafR; its front, toward
    /// the player, at z = -0.12). Six oak boards under five iron bands with studs, iron stiles at both edges, a
    /// riveted plate along the foot, hinge knuckles, a ring pull; on LeafR the lock box (keyhole on top) and the
    /// keeper for LeafL's bolt; on LeafL the bolt's guides and the keeper for the lock's bolt.
    /// Submeshes: 0 oak (M_QPlank), 1 iron (M_Iron).
    /// </summary>
    private static Mesh GateLeaf(string name, bool isLeft)
    {
        float side = isLeft ? 1f : -1f;
        var b = new QuestPaintBuilder { UvScale = DoorMetresPerTile };
        var random = new System.Random(isLeft ? 511 : 517);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        // 2 cm taller than the opening (its top behind the wall's face), the foot behind the sill.
        float t = L.GateLeafThickness, width = L.GateLeafWidth - 0.006f, h = L.GateLeafHeight + 0.02f;
        Vector3 P(float d, float y, float z) => new Vector3(side * d, y, z);
        const int boards = 6;
        float boardWidth = width / boards;
        const float gap = 0.01f, bottom = 0f;

        // ---- oak: the boards' faces on both sides (grain upright), each its own piece of the texture.
        b.Submesh = 0;
        for (int j = 0; j < boards; j++)
        {
            float d0 = j * boardWidth + gap * 0.5f, d1 = (j + 1) * boardWidth - gap * 0.5f;
            float v0 = random.Next(8) / 8f, shift = Rand(0f, 1f);
            Color32 tone = QuestMeshKit.Tone(DarkOak, Rand(0.6f, 1.05f));
            Vector2 Uv(float d, float y) => new Vector2(shift + y / DoorMetresPerTile, v0 + (d - d0) / DoorMetresPerTile);
            float z = -t - Rand(0f, 0.004f);
            b.QuadFacing(P(d0, bottom, z), P(d0, h, z), P(d1, h, z), P(d1, bottom, z), Vector3.back, Uv(d0, bottom), Uv(d0, h), Uv(d1, h), Uv(d1, bottom),
                         tone, tone, tone, tone);
            Color32 back = QuestMeshKit.Tone(DarkOak, Rand(0.45f, 0.8f));
            b.QuadFacing(P(d0, bottom, 0f), P(d0, h, 0f), P(d1, h, 0f), P(d1, bottom, 0f), Vector3.forward, Uv(d0, bottom), Uv(d0, h), Uv(d1, h), Uv(d1, bottom),
                         back, back, back, back);
            Color32 edge = QuestMeshKit.InCrease(tone, 0.7f, 0.8f);
            b.QuadFacing(P(d0, h, z), P(d0, h, 0f), P(d1, h, 0f), P(d1, h, z), Vector3.up, Uv(d0, h), Uv(d0, h + t), Uv(d1, h + t), Uv(d1, h), edge, edge, edge, edge);
        }
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.22f, 0.3f);
        QuestMeshKit.Quad(b, P(0f, bottom, -t * 0.5f), P(0f, h, -t * 0.5f), P(width, h, -t * 0.5f), P(width, bottom, -t * 0.5f), Vector3.back);
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.5f, 0.7f);
        foreach ((float d, float facing) in new[] { (0f, -1f), (width, 1f) })
            QuestMeshKit.Quad(b, P(d, bottom, -t), P(d, h, -t), P(d, h, 0f), P(d, bottom, 0f), new Vector3(side * facing, 0f, 0f));
        QuestMeshKit.Quad(b, P(0f, bottom, -t), P(width, bottom, -t), P(width, bottom, 0f), P(0f, bottom, 0f), Vector3.down);

        // ---- iron.
        b.Submesh = 1;
        b.Tint = new Color32(255, 255, 255, 255);
        float ironZ = -t - 0.008f;
        // The stiles down both edges and the bands across, with studs.
        b.Box(P(0.05f, h * 0.5f, ironZ), new Vector3(0.1f, h, 0.014f));
        b.Box(P(width - 0.05f, h * 0.5f, ironZ), new Vector3(0.1f, h, 0.014f));
        foreach (float y in GateBandY)
        {
            b.Box(P(width * 0.5f, y, ironZ - 0.002f), new Vector3(width, 0.13f, 0.016f));
            for (float d = 0.12f; d < width - 0.08f; d += 0.16f) Stud(b, P(d, y, ironZ - 0.01f), 0.02f);
            // The knuckle on the hinge, round the pintle in the jamb.
            b.Rod(P(-0.01f, y - 0.09f, -t * 0.5f), P(-0.01f, y + 0.09f, -t * 0.5f), 0.032f, 10);
        }
        // A riveted plate along the foot (it takes the kicks and the carts).
        b.Box(P(width * 0.5f, 0.17f, ironZ - 0.001f), new Vector3(width - 0.04f, 0.3f, 0.012f));
        for (float d = 0.1f; d < width - 0.06f; d += 0.2f)
            foreach (float y in new[] { 0.06f, 0.28f }) Stud(b, P(d, y, ironZ - 0.008f), 0.014f);
        // Studs down each board between the bands: old nail heads.
        for (int j = 0; j < boards; j++)
        {
            float d = (j + 0.5f) * boardWidth;
            for (int k = 0; k + 1 < GateBandY.Length; k++)
                if (random.NextDouble() < 0.7) Stud(b, P(d, (GateBandY[k] + GateBandY[k + 1]) * 0.5f, -t - 0.004f), 0.014f);
        }
        // LeafR's cover strip over the seam (no light between the leaves).
        if (!isLeft) b.Box(P(width + 0.01f, h * 0.5f, -t - 0.012f), new Vector3(0.11f, h, 0.012f));
        // The ring pull.
        float ringD = width - 0.32f, ringY = isLeft ? 1.95f : 2.1f;
        b.Place(P(ringD, ringY, ironZ), Quaternion.Euler(-90f, 0f, 0f), Vector3.one);
        b.Lathe(new[] { new Vector2(0.085f, 0f), new Vector2(0.085f, 0.01f), new Vector2(0.055f, 0.02f), new Vector2(0.022f, 0.034f), new Vector2(0.001f, 0.036f) }, 12, false, true);
        b.ResetPlace();
        b.Place(P(ringD, ringY - 0.12f, ironZ - 0.04f), Quaternion.Euler(-78f, 0f, 0f), Vector3.one);
        b.Torus(0.11f, 0.015f, 24, 6);
        b.ResetPlace();

        // The bolts: each runs in two staples on its own leaf and shoots into a keeper on the other.
        float boltY = GateBoltY[isLeft ? 0 : 1], otherY = GateBoltY[isLeft ? 1 : 0];
        foreach (float d in new[] { width - 0.27f, width - 0.1f })      // on the bolt both shot (d 1.5 .. 2.1) and drawn back (1.2 .. 1.8)
            Staple(b, P(d, boltY, GateBoltZ), 0.06f);
        Staple(b, P(width - 0.15f, otherY, GateBoltZ), 0.09f);      // the keeper for the other leaf's bolt
        if (!isLeft)
        {
            // The lock box (world GateLockBox while shut), its keyhole collar on top.
            Vector3 box = GateLockBox - new Vector3(L.GateLeafWidth, L.GateFloor, L.GateEndZ);    // LeafR's hinge is at (1.8, 6, 76)
            Vector3 s = GateLockBoxSize;
            b.Box(box, s);
            b.Box(box + new Vector3(0f, 0f, -s.z * 0.5f - 0.006f), new Vector3(s.x - 0.05f, s.y - 0.05f, 0.012f));
            foreach (float dx in new[] { -1f, 1f })
                foreach (float dy in new[] { -1f, 1f })
                    Stud(b, box + new Vector3(dx * (s.x * 0.5f - 0.04f), dy * (s.y * 0.5f - 0.04f), -s.z * 0.5f - 0.012f), 0.016f);
            b.Place(box + new Vector3(0f, s.y * 0.5f, 0f));
            b.Lathe(new[] { new Vector2(0.045f, 0f), new Vector2(0.045f, 0.025f), new Vector2(0.03f, 0.035f), new Vector2(0.018f, 0.035f), new Vector2(0.018f, 0.02f) }, 14);
            b.ResetPlace();
        }
        return b.ToPaintedMesh(name, (p, n) => Open(p.y, 0.6f, 0.55f) * (n.y < -0.7f ? 0.6f : 1f));
    }

    /// <summary>An iron staple standing out of a leaf toward the player: a bolt runs through it along x.</summary>
    private static void Staple(ArenaMeshBuilder b, Vector3 at, float width)
    {
        b.Box(at + new Vector3(0f, 0.05f, 0.03f), new Vector3(width, 0.022f, 0.07f));
        b.Box(at + new Vector3(0f, -0.05f, 0.03f), new Vector3(width, 0.022f, 0.07f));
        b.Box(at + new Vector3(0f, 0f, -0.025f), new Vector3(width, 0.12f, 0.018f));
    }

    /// <summary>A bolt (M_Iron) around its middle: a bar 0.6 m along x with a knob toward -z. QuestGateFx slides it 0.3 m when the key turns.</summary>
    private static Mesh GateBolt()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.4f };
        b.Box(Vector3.zero, new Vector3(0.6f, 0.055f, 0.034f));
        b.Rod(new Vector3(-0.05f, 0f, -0.017f), new Vector3(-0.05f, 0f, -0.1f), 0.012f, 8);
        b.Place(new Vector3(-0.05f, 0f, -0.1f));
        b.Sphere(Vector3.zero, 0.025f, 10, 6);
        b.ResetPlace();
        return b.ToMesh("QGateBolt");
    }

    // ------------------------------------------------------------------ what the guards left

    /// <summary>
    /// The chamber's few things (submeshes: 0 wood, M_QPlank; 1 iron, M_QGateIron): a rack of old spears on the right wall
    /// between the first two ribs, a barrel by the gate's right side, an iron ring with a length of chain in the left wall
    /// near the stair's mouth. World coordinates.
    /// </summary>
    private static Mesh GateProps()
    {
        var b = new QuestPaintBuilder { UvScale = 1.1f };
        var random = new System.Random(529);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        float w = L.GateChamberHalfWidth, y0 = L.GateFloor;
        Color32 Wood(float k) => QuestMeshKit.Tone(DarkOak, k);
        Color32 iron = new Color32(255, 255, 255, 255);

        // ---- the spear rack: two rails on brackets, five spears leaning in it (one fallen).
        float rz0 = L.GateRibZ[0] + 0.45f, rz1 = L.GateRibZ[1] - 0.45f, rx = w - 0.06f;
        b.Submesh = 0;
        foreach (float ry in new[] { y0 + 0.55f, y0 + 1.45f })
        {
            b.Tint = Wood(Rand(0.7f, 0.9f));
            b.Box(new Vector3(rx - 0.05f, ry, (rz0 + rz1) * 0.5f), new Vector3(0.07f, 0.09f, rz1 - rz0));
        }
        b.Submesh = 1;
        b.Tint = iron;
        foreach (float bz in new[] { rz0 + 0.08f, rz1 - 0.08f })
            foreach (float ry in new[] { y0 + 0.55f, y0 + 1.45f })
                b.Box(new Vector3(rx - 0.02f, ry, bz), new Vector3(0.1f, 0.12f, 0.03f));
        for (int i = 0; i < 5; i++)
        {
            float z = Mathf.Lerp(rz0 + 0.18f, rz1 - 0.18f, i / 4f) + Rand(-0.04f, 0.04f);
            Vector3 foot = new Vector3(rx - 0.32f - Rand(0f, 0.06f), y0 + 0.01f, z + Rand(-0.05f, 0.05f));
            Vector3 top = new Vector3(rx - 0.04f, y0 + 2.3f + Rand(-0.15f, 0.1f), z + Rand(-0.06f, 0.06f));
            if (i == 3)
            {
                // The fallen one, lying along the wall's foot.
                foot = new Vector3(rx - 0.55f, y0 + 0.03f, rz0 - 0.2f);
                top = new Vector3(rx - 0.35f, y0 + 0.03f, rz1 + 0.6f);
            }
            Vector3 dir = (top - foot).normalized;
            b.Submesh = 0;
            b.Tint = Wood(Rand(0.55f, 0.8f));
            b.Rod(foot, top, 0.019f, 6);
            b.Submesh = 1;
            b.Tint = iron;
            b.Place(top, Quaternion.FromToRotation(Vector3.up, dir), Vector3.one);
            b.Lathe(new[] { new Vector2(0.024f, -0.04f), new Vector2(0.026f, 0.02f), new Vector2(0.045f, 0.09f), new Vector2(0.03f, 0.2f), new Vector2(0.001f, 0.27f) }, 6);
            b.ResetPlace();
        }

        // ---- a barrel by the gate's right side, its hoops iron.
        Vector3 barrel = new Vector3(2.35f, y0, 75.15f);
        b.Submesh = 0;
        b.Tint = Wood(0.8f);
        b.Place(barrel, Quaternion.Euler(0f, 17f, 0f), Vector3.one);
        b.Lathe(new[]
        {
            new Vector2(0.001f, 0f), new Vector2(0.26f, 0f), new Vector2(0.3f, 0.14f), new Vector2(0.32f, 0.38f), new Vector2(0.3f, 0.62f),
            new Vector2(0.26f, 0.76f), new Vector2(0.24f, 0.76f), new Vector2(0.24f, 0.74f), new Vector2(0.001f, 0.74f),
        }, 16);
        b.Submesh = 1;
        b.Tint = iron;
        foreach ((float y, float r) in new[] { (0.1f, 0.29f), (0.64f, 0.293f) })
        {
            b.Place(barrel + Vector3.up * y, Quaternion.identity, Vector3.one);
            b.Torus(r, 0.012f, 20, 4);
        }
        b.ResetPlace();

        // ---- an iron ring in the left wall near the stair's mouth, a length of chain hanging from it.
        Vector3 plate = new Vector3(-w + 0.02f, y0 + 1.9f, L.GateChamberZ + 1.35f);
        b.Box(plate, new Vector3(0.04f, 0.16f, 0.16f));
        b.Place(plate + new Vector3(0.05f, -0.12f, 0f), Quaternion.Euler(0f, 0f, 90f), Vector3.one);
        b.Torus(0.08f, 0.013f, 16, 5);
        b.ResetPlace();
        QuestMeshKit.Chain(b, plate + new Vector3(0.05f, -0.2f, 0f), 0.7f, 0.11f);
        return b.ToPaintedMesh("QGateProps", (p, n) => Open(p.y - y0, 0.4f, 0.6f));
    }

    // ------------------------------------------------------------------ the key and its chain

    /// <summary>
    /// The gate's key (M_QBronze, M_Iron) around its middle: a shaft along z, the bit at +z with three teeth along
    /// +x, a collar, and the bow at -z: a ring with a trefoil inside, in the key's xz plane (it faces the player
    /// while the key hangs, and stands up out of the lock). About 0.92 m long (KeyScale): it reads from 7 m.
    /// </summary>
    private static Mesh GateKey()
    {
        // Built at its first size (these numbers) and scaled by KeyScale at the end.
        const float shaftFrom = -0.2f, shaftTo = 0.3f, bowCentre = -0.285f, bowRadius = 0.085f;
        var b = new ArenaMeshBuilder { UvScale = 0.3f };
        // The shaft: a slightly tapering rod.
        b.Rod(new Vector3(0f, 0f, shaftFrom), new Vector3(0f, 0f, shaftTo), 0.019f, 10);
        // Collars near the bow and at the bit's root.
        foreach (float z in new[] { shaftFrom + 0.02f, shaftFrom + 0.06f, shaftTo - 0.13f })
        {
            b.Place(new Vector3(0f, 0f, z), Quaternion.Euler(90f, 0f, 0f), Vector3.one);
            b.Cylinder(0.03f, -0.009f, 0.009f, 12, true, true);
            b.ResetPlace();
        }
        // The bit: a plate along +x near the tip, with three teeth.
        b.Box(new Vector3(0.05f, 0f, shaftTo - 0.06f), new Vector3(0.1f, 0.016f, 0.1f));
        for (int i = 0; i < 3; i++)
            b.Box(new Vector3(0.105f, 0f, shaftTo - 0.1f + i * 0.04f), new Vector3(0.03f + (i == 1 ? 0.02f : 0f), 0.016f, 0.022f));
        // The bow: a ring in the xz plane, with a trefoil of three small rings inside.
        b.Place(new Vector3(0f, 0f, bowCentre), Quaternion.identity, Vector3.one);
        b.Torus(bowRadius, 0.016f, 28, 8);
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.PI * 2f / 3f + Mathf.PI;
            b.Place(new Vector3(Mathf.Sin(a) * 0.036f, 0f, bowCentre + Mathf.Cos(a) * 0.036f), Quaternion.identity, Vector3.one);
            b.Torus(0.03f, 0.008f, 16, 6);
        }
        b.ResetPlace();
        // A small iron ring through the bow's top, where the chain held it.
        b.Submesh = 1;
        b.Place(new Vector3(0f, 0f, bowCentre - bowRadius - 0.03f), Quaternion.Euler(0f, 0f, 90f), Vector3.one);
        b.Torus(0.032f, 0.008f, 16, 6);
        b.ResetPlace();
        Mesh mesh = b.ToMesh("QGateKey");
        Vector3[] v = mesh.vertices;
        for (int i = 0; i < v.Length; i++) v[i] *= KeyScale;
        mesh.vertices = v;
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// The key's chain (M_Iron) around the hook (GateKeyChain's origin): an eye in the rib, the chain hanging
    /// straight down to just above the key's bow, and an open hook at its end. FX swings it about its origin
    /// when the key lets go.
    /// </summary>
    private static Mesh GateChain()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.4f };
        // The eye in the rib.
        b.Place(Vector3.zero, Quaternion.Euler(0f, 0f, 90f), Vector3.one);
        b.Torus(0.04f, 0.011f, 16, 6);
        b.ResetPlace();
        float bowTop = L.GateKeyHang.y - KeyBowTop;                                                // the key hangs bow up
        float length = GateHook.y - 0.04f - bowTop - 0.06f;
        Vector3 end = QuestMeshKit.Chain(b, new Vector3(0f, -0.04f, 0f), length, 0.12f);
        // An S-hook at the end.
        b.Rod(end, end + Vector3.down * 0.05f, 0.009f, 6);
        b.Place(end + Vector3.down * 0.07f, Quaternion.Euler(90f, 0f, 0f), Vector3.one);
        b.Torus(0.025f, 0.008f, 12, 5);
        b.ResetPlace();
        return b.ToMesh("QGateChain");
    }
}
