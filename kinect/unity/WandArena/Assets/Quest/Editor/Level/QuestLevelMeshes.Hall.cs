using System.Collections.Generic;
using UnityEngine;
using L = QuestLevelLayout;

// Room0_Hall: the pillared entrance hall with the lantern on its plinth. Honey sandstone in big hand-cut
// blocks, worn flagstones with the pale path inlaid, and what time has done to it: a broken pillar, its
// drums on the floor, fallen blocks, rubble, urns.
public static partial class QuestLevelMeshes
{
    private static void Hall()
    {
        Save(HallFloor());
        Save(HallStone());
        Save(HallWood());
        Save(Pedestal());
        Save(Torches("QHallTorches", L.HallTorches, 0.26f));
        Save(HallFlames());
        HallDoor();
    }

    /// <summary>Submeshes: 0 flagstones (M_QFlag), 1 the pale path down the middle (M_QBlocks), 2 its brass inlay (M_QBronze).</summary>
    private static Mesh HallFloor()
    {
        var b = new QuestPaintBuilder { UvScale = 1.4f };
        Flagstones(b, -L.HallHalfWidth, L.HallHalfWidth, L.HallBackZ, L.HallEndZ, 71);
        Flagstones(b, -L.DoorHalfWidth, L.DoorHalfWidth, L.HallEndZ, L.ChasmStartZ, 73);      // the doorway's threshold
        InlaidPath(b, L.HallBackZ, L.ChasmStartZ, 75);
        return b.ToPaintedMesh("QHallFloor", (p, n) =>
        {
            // Darker along the walls and around whatever stands on the floor.
            float open = Open(L.HallHalfWidth - Mathf.Abs(p.x), 1f, 0.5f);
            foreach (float z in L.PillarZ)
                for (int side = -1; side <= 1; side += 2)
                    open *= Open(Mathf.Max(0f, Vector2.Distance(new Vector2(p.x, p.z), new Vector2(side * L.PillarX, z)) - 0.5f), 0.7f, 0.45f);
            open *= Open(Mathf.Max(0f, Vector2.Distance(new Vector2(p.x, p.z), new Vector2(L.Lantern.x, L.Lantern.z)) - 0.45f), 0.6f, 0.5f);
            return open;
        });
    }

    /// <summary>
    /// The hall's stone in one mesh (M_QBlocks): the walls in courses of big blocks, six pillars built of
    /// drums (one broken) with the beams they carry, the end wall with its pointed doorway of arch stones in
    /// a carved frame, plinths, fallen blocks and drums, rubble and urns.
    /// </summary>
    private static Mesh HallStone()
    {
        var b = new QuestPaintBuilder { UvScale = 1.6f };
        var random = new System.Random(31);
        float w = L.HallHalfWidth, z0 = L.HallBackZ, z1 = L.HallEndZ, h = L.HallHeight;

        // ---- walls: the wall itself (it shows in the joints) and the blocks in front of it. The back wall
        //      and the ceiling are never looked at: they only close the room.
        b.Tint = Backing(Honey);
        QuestMeshKit.Face(b, new Vector3(-w, 0f, z0), Vector3.forward, Vector3.up, z1 - z0, h);     // left, faces +x
        QuestMeshKit.Face(b, new Vector3(w, 0f, z1), Vector3.back, Vector3.up, z1 - z0, h);         // right, faces -x
        QuestMeshKit.Face(b, new Vector3(w, 0f, z0), Vector3.left, Vector3.up, 2f * w, h);          // back, faces +z
        QuestMeshKit.Face(b, new Vector3(-w, h, z1), Vector3.right, Vector3.back, 2f * w, z1 - z0); // ceiling, faces down
        var left = new QuestMeshKit.Frame(new Vector3(-w, 0f, z0), Vector3.forward, Vector3.up);
        var right = new QuestMeshKit.Frame(new Vector3(w, 0f, z1), Vector3.back, Vector3.up);
        const float plinthCourse = 0.5f;
        foreach ((QuestMeshKit.Frame side, int seed) in new[] { (left, 41), (right, 43) })
        {
            QuestMeshKit.Masonry(b, side, 0f, z1 - z0, 0f, plinthCourse, plinthCourse, 1.2f, 1.9f, Honey, seed, null, 0.085f);      // a plinth course
            QuestMeshKit.Masonry(b, side, 0f, z1 - z0, plinthCourse, h, 0.62f, 0.8f, 1.5f, Honey, seed + 1);
        }

        // ---- the end wall with its doorway.
        List<Vector2> arch = QuestMeshKit.PointedArch(-L.DoorHalfWidth, L.DoorHalfWidth, L.DoorSpring, L.DoorApex, 7);
        List<Vector2> doorway = QuestMeshKit.Doorway(arch);
        const float archWidth = 0.42f, stones = 0.03f;
        b.Tint = Backing(Honey);
        QuestMeshKit.WallWithDoorway(b, doorway, -w, w, h, z1);
        QuestMeshKit.Reveal(b, doorway, z1 - stones, L.ChasmStartZ);
        var end = new QuestMeshKit.Frame(new Vector3(0f, 0f, z1), Vector3.right, Vector3.up);
        QuestMeshKit.Masonry(b, end, -w, w, 0f, plinthCourse, plinthCourse, 1.2f, 1.9f, Honey, 45,
                             stone => QuestMeshKit.InDoorway(doorway, stone, archWidth - 0.05f), 0.085f);
        QuestMeshKit.Masonry(b, end, -w, w, plinthCourse, h, 0.62f, 0.8f, 1.5f, Honey, 46,
                             stone => QuestMeshKit.InDoorway(doorway, stone, archWidth - 0.05f));
        QuestMeshKit.Voussoirs(b, end, arch, archWidth, stones + 0.045f, Color.Lerp(Honey, Pale, 0.35f), 47, false);
        QuestMeshKit.Jambs(b, end, arch, archWidth, 0.52f, stones + 0.035f, Color.Lerp(Honey, Pale, 0.35f), 48);
        // The carved lintel above the doorway: a block across on two corbels, with a row of runes in relief.
        const float lintelHalf = 2.1f, lintelY = 4.95f;
        b.Tint = QuestMeshKit.Tone(Honey, 0.92f);
        for (int side = -1; side <= 1; side += 2)
            QuestMeshKit.Stone(b, new Vector3(side * (lintelHalf - 0.14f), lintelY - 0.33f, z1 - 0.08f), new Vector3(0.28f, 0.22f, 0.16f), 0.03f);
        QuestMeshKit.Stone(b, new Vector3(0f, lintelY, z1 - 0.1f), new Vector3(2f * lintelHalf, 0.44f, 0.2f), 0.035f);
        QuestMeshKit.Stone(b, new Vector3(0f, lintelY + 0.27f, z1 - 0.13f), new Vector3(2f * lintelHalf + 0.2f, 0.1f, 0.26f), 0.025f);
        b.Tint = QuestMeshKit.Tone(Pale, 0.95f);
        QuestMeshKit.RuneRow(b, new QuestMeshKit.Frame(new Vector3(0f, 0f, z1 - 0.2f), Vector3.right, Vector3.up),
                             -lintelHalf + 0.15f, lintelHalf - 0.15f, lintelY, 0.26f, 0.42f, 3, 0.006f);
        // Half pillars where the rows meet the end wall, and a string course at the capitals' height.
        b.Tint = QuestMeshKit.Tone(Honey, 0.9f);
        for (int side = -1; side <= 1; side += 2)
            QuestMeshKit.Stone(b, new Vector3(side * L.PillarX, L.PillarTop * 0.5f, z1 - 0.16f), new Vector3(0.8f, L.PillarTop, 0.32f), 0.035f);
        QuestMeshKit.Stone(b, new Vector3(0f, L.PillarTop + 0.02f, z1 - 0.1f), new Vector3(2f * w, 0.18f, 0.2f), 0.03f);
        // A blind round window above the door: two stone rings standing on the wall.
        b.Tint = QuestMeshKit.Tone(Pale, 0.8f);
        foreach ((float radius, float tube) in new[] { (0.62f, 0.07f), (0.84f, 0.05f) })
        {
            b.Place(new Vector3(0f, 6.1f, z1 - 0.05f), Quaternion.Euler(90f, 0f, 0f), Vector3.one);
            b.Torus(radius, tube, 40, 6);
        }
        b.ResetPlace();

        // ---- pillars and the beam along each row, up to the ceiling.
        for (int row = 0; row < L.PillarZ.Length; row++)
            for (int side = -1; side <= 1; side += 2)
                Pillar(b, new Vector3(side * L.PillarX, 0f, L.PillarZ[row]), random,
                       row == L.BrokenPillarRow && side == L.BrokenPillarSide ? L.BrokenPillarHeight : 0f);
        for (int side = -1; side <= 1; side += 2)
        {
            var beam = new QuestMeshKit.Frame(new Vector3(side * (L.PillarX - 0.45f), L.PillarTop, side > 0 ? z1 : z0),
                                              side > 0 ? Vector3.back : Vector3.forward, Vector3.up);       // the side toward the nave
            b.Tint = Backing(Honey);
            b.Box(new Vector3(side * L.PillarX, (L.PillarTop + h) * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.9f, h - L.PillarTop, z1 - z0), true);
            QuestMeshKit.Masonry(b, beam, 0f, z1 - z0, 0f, h - L.PillarTop, 0.6f, 1.4f, 2.2f, Honey, 51 + side);
        }

        // ---- what stands and lies around.
        Plinth(b, new Vector3(L.HallStatue.x, 0f, L.HallStatue.z), 0.95f, L.HallStatue.y, Honey, 5);
        // Fallen blocks in the left foreground, the dark frame of the first view.
        (Vector3 at, Vector3 size, Vector3 turn)[] blocks =
        {
            (new Vector3(-2.75f, 0.22f, 2.5f), new Vector3(0.78f, 0.44f, 0.56f), new Vector3(0f, 24f, 0f)),
            (new Vector3(-2.15f, 0.15f, 3.0f), new Vector3(0.5f, 0.3f, 0.42f), new Vector3(0f, -17f, 0f)),
            (new Vector3(-2.72f, 0.57f, 2.52f), new Vector3(0.44f, 0.27f, 0.38f), new Vector3(8f, -30f, 5f)),
            (new Vector3(-3.6f, 0.2f, 1.6f), new Vector3(0.62f, 0.4f, 0.5f), new Vector3(-6f, 52f, 0f)),
            (new Vector3(2.5f, 0.16f, 10.4f), new Vector3(0.55f, 0.32f, 0.45f), new Vector3(0f, 40f, 0f)),
        };
        foreach ((Vector3 at, Vector3 size, Vector3 turn) in blocks)
        {
            b.Tint = QuestMeshKit.BlockTone(Honey, random, 0.25f);
            QuestMeshKit.Stone(b, at, Quaternion.Euler(turn), size, 0.045f);
        }
        QuestMeshKit.Rubble(b, new Vector3(-2.5f, 0f, 3.1f), 0.9f, 9, Honey, 61);
        // The broken pillar's drums where they fell, toward the nave, and its rubble.
        Vector3 broken = new Vector3(L.BrokenPillarSide * L.PillarX, 0f, L.PillarZ[L.BrokenPillarRow]);
        FallenDrum(b, broken + new Vector3(-1.05f, 0.33f, 0.95f), 62f, 0.33f, 0.92f, QuestMeshKit.BlockTone(Honey, random));
        FallenDrum(b, broken + new Vector3(-1.5f, 0.33f, -0.75f), -24f, 0.33f, 0.8f, QuestMeshKit.BlockTone(Honey, random));
        FallenDrum(b, broken + new Vector3(-0.45f, 0.42f, -1.3f), 10f, 0.33f, 0.55f, QuestMeshKit.BlockTone(Honey, random), 24f);
        QuestMeshKit.Rubble(b, broken + new Vector3(-0.9f, 0f, 0.1f), 1.1f, 14, Honey, 62, 0.3f);
        // Rubble at some pillar bases and along the walls.
        QuestMeshKit.Rubble(b, new Vector3(-L.PillarX + 0.5f, 0f, L.PillarZ[1] + 0.6f), 0.5f, 6, Honey, 63, 0.18f);
        QuestMeshKit.Rubble(b, new Vector3(-L.PillarX - 0.3f, 0f, L.PillarZ[2] - 0.7f), 0.6f, 7, Honey, 64, 0.2f);
        QuestMeshKit.Rubble(b, new Vector3(4.4f, 0f, 9.7f), 0.5f, 6, Honey, 65, 0.22f);
        // Urns: a group by the far left pillar, two by the statue.
        Urn(b, new Vector3(-2.75f, 0f, 9.5f), 0.74f);
        Urn(b, new Vector3(-3.25f, 0f, 9.95f), 0.52f, 0.85f);
        Urn(b, new Vector3(-2.45f, 0f, 10.15f), 0.4f, 1.1f);
        Urn(b, new Vector3(3.5f, 0f, 7.6f), 0.62f, 0.9f);
        Urn(b, new Vector3(3.95f, 0f, 5.45f), 0.46f);

        return b.ToPaintedMesh("QHallStone", (p, n) =>
        {
            // Upright surfaces darken toward the floor and toward the ceiling; undersides are in shadow.
            if (n.y < -0.7f) return 0.55f;
            if (n.y > 0.7f) return 1f;
            return Open(p.y, 1.1f, 0.55f) * Open(h - p.y, 1.8f, 0.45f);
        });
    }

    /// <summary>
    /// One pillar standing on 'foot': a plinth, a base moulding, a shaft built of drums (each its own shade,
    /// a groove between them), a capital and an abacus. brokenAt > 0: the shaft ends there, in a stump
    /// with a few lumps on it.
    /// </summary>
    private static void Pillar(QuestPaintBuilder b, Vector3 foot, System.Random random, float brokenAt = 0f)
    {
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        const float shaftBottom = 0.66f, shaftTop = 4.5f;
        b.Place(foot);
        b.Tint = QuestMeshKit.BlockTone(Honey, random);
        QuestMeshKit.Stone(b, new Vector3(0f, 0.2f, 0f), new Vector3(1.0f, 0.4f, 1.0f), 0.035f);
        b.Tint = QuestMeshKit.BlockTone(Honey, random);
        b.Lathe(new[]
        {
            new Vector2(0.46f, 0.4f), new Vector2(0.46f, 0.47f), new Vector2(0.42f, 0.53f), new Vector2(0.42f, 0.58f), new Vector2(0.34f, shaftBottom),
        }, 18);
        float top = brokenAt > 0f ? brokenAt : shaftTop;
        for (float y = shaftBottom; y < top - 0.01f;)
        {
            float drum = Mathf.Min(Rand(0.7f, 1f), top - y);
            if (top - (y + drum) < 0.4f) drum = top - y;
            float r0 = Mathf.Lerp(0.34f, 0.32f, (y - shaftBottom) / (shaftTop - shaftBottom));
            float r1 = Mathf.Lerp(0.34f, 0.32f, (y + drum - shaftBottom) / (shaftTop - shaftBottom));
            b.Tint = QuestMeshKit.BlockTone(Honey, random, 0.2f);
            b.Lathe(new[] { new Vector2(r0 - 0.014f, y), new Vector2(r0, y + 0.016f), new Vector2(r1, y + drum - 0.016f), new Vector2(r1 - 0.014f, y + drum) }, 18);
            y += drum;
        }
        if (brokenAt > 0f)
        {
            // The break: the stump's top and what is left of the next drum.
            b.Tint = QuestMeshKit.Tone(Honey, 0.8f, 0.8f);
            b.Disc(brokenAt, 0.31f, 18);
            b.ResetPlace();
            b.Tint = QuestMeshKit.BlockTone(Honey, random, 0.25f);
            QuestMeshKit.Stone(b, foot + new Vector3(-0.08f, brokenAt + 0.13f, 0.06f), Quaternion.Euler(14f, 30f, -9f), new Vector3(0.36f, 0.3f, 0.3f), 0.05f);
            QuestMeshKit.Stone(b, foot + new Vector3(0.14f, brokenAt + 0.07f, -0.1f), Quaternion.Euler(-10f, 65f, 12f), new Vector3(0.22f, 0.16f, 0.2f), 0.04f);
            return;
        }
        b.Tint = QuestMeshKit.BlockTone(Honey, random);
        b.Lathe(new[]
        {
            new Vector2(0.32f, shaftTop), new Vector2(0.37f, 4.56f), new Vector2(0.37f, 4.62f), new Vector2(0.45f, 4.72f), new Vector2(0.6f, 5f),
        }, 18);
        QuestMeshKit.Stone(b, new Vector3(0f, L.PillarTop - 0.08f, 0f), new Vector3(1.3f, 0.16f, 1.3f), 0.03f);
        b.ResetPlace();
    }

    /// <summary>
    /// Oak beams across the nave under the ceiling, one above every pair of pillars and one between
    /// (M_QPlank, darkened by vertex colour).
    /// </summary>
    private static Mesh HallWood()
    {
        var b = new QuestPaintBuilder();
        var random = new System.Random(13);
        float span = 2f * (L.PillarX - 0.4f);
        var beams = new List<float>(L.PillarZ);
        for (int i = 0; i + 1 < L.PillarZ.Length; i++) beams.Add((L.PillarZ[i] + L.PillarZ[i + 1]) * 0.5f);
        beams.Add(L.PillarZ[L.PillarZ.Length - 1] + 2.1f);
        foreach (float z in beams)
        {
            b.Tint = QuestMeshKit.Tone(DarkOak, Mathf.Lerp(0.8f, 1.1f, (float)random.NextDouble()));
            // Built along z (the grain's direction), then turned across the hall.
            b.Place(new Vector3(0f, L.HallHeight - 0.3f, z), Quaternion.Euler(0f, 90f, (float)random.NextDouble() * 2f - 1f), Vector3.one);
            QuestMeshKit.GrainBox(b, Vector3.zero, new Vector3(0.34f, 0.42f, span), 2.64f, (float)random.NextDouble());
        }
        b.ResetPlace();
        return b.ToPaintedMesh("QHallWood");
    }

    /// <summary>
    /// The lantern's plinth, standing on its origin; its top is PedestalHeight up. Carved stone with a
    /// band of runes around it between two bronze rims. Submeshes: 0 stone (M_QBlocks), 1 bronze (M_QBronze).
    /// </summary>
    private static Mesh Pedestal()
    {
        var b = new QuestPaintBuilder { UvScale = 1.6f };
        float w = L.PedestalWidth, h = L.PedestalHeight;
        Plinth(b, Vector3.zero, w, h, Pale, 17, false);
        // The band sits around the die's upper part: a course of warmer stone whose runes stand out of it. (A
        // band of bronze faced the camera upright, mirrored only the dark hall and read as a black stripe.)
        float half = (w - 0.06f) * 0.5f, bandY = h * 0.56f;
        const float band = 0.15f;
        b.Tint = QuestMeshKit.Tone(new Color(0.85f, 0.62f, 0.4f), 0.75f);
        b.Box(new Vector3(0f, bandY, 0f), new Vector3(2f * half + 0.03f, band, 2f * half + 0.03f), true);
        b.Tint = QuestMeshKit.Tone(new Color(1f, 0.82f, 0.55f), 1.15f);
        for (int side = 0; side < 4; side++)
        {
            Quaternion turn = Quaternion.Euler(0f, side * 90f, 0f);
            var face = new QuestMeshKit.Frame(turn * new Vector3(0f, bandY, -half - 0.015f), turn * Vector3.right, Vector3.up);
            QuestMeshKit.RuneRow(b, face, -half + 0.04f, half - 0.04f, 0f, band * 0.72f, 0.13f, 2 + side * 7, 0.007f);
        }
        // The bronze rims: their top faces catch the light like the brass line in the floor.
        b.Submesh = 1;
        b.UvScale = 0.5f;
        b.Tint = new Color32(255, 255, 255, 255);
        b.Box(new Vector3(0f, bandY + band * 0.5f + 0.012f, 0f), new Vector3(2f * half + 0.05f, 0.024f, 2f * half + 0.05f), true);
        b.Box(new Vector3(0f, bandY - band * 0.5f - 0.012f, 0f), new Vector3(2f * half + 0.05f, 0.024f, 2f * half + 0.05f), true);
        return b.ToPaintedMesh("QPedestal", (p, n) => n.y < -0.7f ? 0.5f : Open(p.y, 0.25f, 0.6f));
    }

    /// <summary>The lantern's fire (lit first: delay 0) and the four torches.</summary>
    private static Mesh HallFlames()
    {
        var flames = new List<QuestMeshKit.Flame>();
        Vector3 fire = L.Lantern + L.LanternFlame;
        flames.Add(new QuestMeshKit.Flame(fire, 0.45f, 0.7f, 0f, 1f, 1f));
        flames.Add(new QuestMeshKit.Flame(fire + new Vector3(0.07f, 0f, 0.04f), 0.3f, 0.5f, 0f, 1f, 0.85f));
        flames.Add(new QuestMeshKit.Flame(fire + new Vector3(-0.08f, 0f, -0.03f), 0.28f, 0.44f, 0f, 1f, 0.8f));
        TorchFlames(flames, L.HallTorches);
        return QuestMeshKit.FlameMesh("QHallFlames", flames);
    }
}
