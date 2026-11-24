using System.Collections.Generic;
using UnityEngine;
using L = QuestLevelLayout;

// The code door in the hall's doorway (QUEST-SPEC-ACTS-2-3.md 3.1-3.2, 8.3; medium and full only): two leaves of
// dark oak boards with iron straps, studs and ring pulls, cut to the pointed arch, and a bronze lock boss on the
// cover strip where they meet. Each leaf is built around its own hinge (QuestNames.LeafL / LeafR): the origin
// on the hinge line at the floor, on the leaf's back face, the leaf reaching toward the middle along +x (LeafL)
// or -x (LeafR), its front face toward the player at z = -thickness. The numerals are cards the level builder
// puts in front of the door; FX draws the digits on them.
public static partial class QuestLevelMeshes
{
    private const int DoorBoards = 5;
    private const float DoorMetresPerTile = 2.64f;              // M_QPlank: one of the texture's boards is 0.33 m wide
    // Iron: two hinge straps (with knuckles on the hinge) and a band higher up; the numerals burn between them.
    private static readonly float[] HingeStrapY = { 0.45f, 1.25f };
    private const float BandY = 2.72f, StrapHeight = 0.09f;
    private const float RingY = 0.95f;
    public const float DoorLockY = 1.12f;                        // the lock boss on LeafR's cover strip

    private static void HallDoor()
    {
        Save(DoorLeaf("QHallDoorLeafL", 1f));
        Save(DoorLeaf("QHallDoorLeafR", -1f));
        Save(DoorLock());
    }

    /// <summary>
    /// One leaf. side = +1 for LeafL (hinge on the left jamb, reaching right), -1 for LeafR. Submeshes: 0 oak
    /// (M_QPlank), 1 iron (M_Iron). LeafR also carries the cover strip over the gap in the middle.
    /// </summary>
    private static Mesh DoorLeaf(string name, float side)
    {
        var b = new QuestPaintBuilder { UvScale = DoorMetresPerTile };
        var random = new System.Random(side > 0f ? 901 : 907);
        float Rand(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        float t = L.HallDoorThickness, width = L.HallDoorLeafWidth;
        float hinge = -side * L.HallDoorHingeX;                       // the hinge's world x
        // The leaf's top at a distance d from the hinge: just under the arch.
        float Top(float d) => L.DoorArchHeight(hinge + side * d) - 0.015f;
        Vector3 P(float d, float y, float z) => new Vector3(side * d, y, z);
        Vector3 front = Vector3.back;

        // ---- oak: the boards' faces, each its own piece of the texture (grain upright), a little proud or sunk.
        const float gap = 0.009f, bottom = 0.02f;
        float boardWidth = width / DoorBoards;
        b.Submesh = 0;
        for (int j = 0; j < DoorBoards; j++)
        {
            float d0 = j * boardWidth + gap * 0.5f, d1 = (j + 1) * boardWidth - gap * 0.5f;
            float z = -t - Rand(0f, 0.004f);
            float v0 = random.Next(8) / 8f, shift = Rand(0f, 1f);
            Color32 tone = QuestMeshKit.Tone(DarkOak, Rand(0.66f, 1.12f));
            const int columns = 4;
            for (int k = 0; k < columns; k++)
            {
                float a = Mathf.Lerp(d0, d1, k / (float)columns), c = Mathf.Lerp(d0, d1, (k + 1) / (float)columns);
                float ta = Top(a), tc = Top(c);
                Vector2 Uv(float d, float y) => new Vector2(shift + y / DoorMetresPerTile, v0 + (d - d0) / DoorMetresPerTile);
                b.QuadFacing(P(a, bottom, z), P(a, ta, z), P(c, tc, z), P(c, bottom, z), front,
                             Uv(a, bottom), Uv(a, ta), Uv(c, tc), Uv(c, bottom), tone, tone, tone, tone);
                // The board's top edge, under the arch.
                Color32 edge = QuestMeshKit.InCrease(tone, 0.7f, 0.8f);
                b.QuadFacing(P(a, ta, z), P(a, ta, 0f), P(c, tc, 0f), P(c, tc, z), Vector3.up,
                             Uv(a, ta), Uv(a, ta + t), Uv(c, tc + t), Uv(c, tc), edge, edge, edge, edge);
            }
            // The boards' sides in the gaps between them: dark.
            Color32 inGap = QuestMeshKit.InCrease(tone, 0.4f, 0.35f);
            foreach ((float d, float facing) in new[] { (d0, -1f), (d1, 1f) })
                b.QuadFacing(P(d, bottom, z), P(d, Top(d), z), P(d, Top(d), -t + 0.015f), P(d, bottom, -t + 0.015f), new Vector3(side * facing, 0f, 0f),
                             new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0.01f), new Vector2(0f, 0.01f), inGap, inGap, inGap, inGap);
        }
        // What shows in the gaps between the boards: the ledge boards behind them, dark.
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.25f, 0.3f);
        for (int k = 0; k < 12; k++)
        {
            float a = width * k / 12f, c = width * (k + 1) / 12f;
            QuestMeshKit.Quad(b, P(a, bottom, -t + 0.015f), P(a, Top(a), -t + 0.015f), P(c, Top(c), -t + 0.015f), P(c, bottom, -t + 0.015f), front);
        }
        // The back (it faces the chasm while the door is shut, the reveal's wall once it is open) and the two edges.
        b.Tint = QuestMeshKit.Tone(DarkOak, 0.6f, 0.8f);
        for (int k = 0; k < 12; k++)
        {
            float a = width * k / 12f, c = width * (k + 1) / 12f;
            QuestMeshKit.Quad(b, P(a, bottom, 0f), P(a, Top(a), 0f), P(c, Top(c), 0f), P(c, bottom, 0f), Vector3.forward);
        }
        foreach ((float d, float facing) in new[] { (0f, -1f), (width, 1f) })
            QuestMeshKit.Quad(b, P(d, bottom, -t), P(d, Top(d), -t), P(d, Top(d), 0f), P(d, bottom, 0f), new Vector3(side * facing, 0f, 0f));
        QuestMeshKit.Quad(b, P(0f, bottom, -t), P(width, bottom, -t), P(width, bottom, 0f), P(0f, bottom, 0f), Vector3.down);

        // ---- the cover strip on LeafR's edge, over the gap in the middle: oak, a little proud.
        if (side < 0f)
        {
            float d0 = width - 0.045f, d1 = width + 0.035f, z0 = -t - 0.028f, z1 = -t - 0.002f;
            float top = Mathf.Min(Top(d0), Top(width)) - 0.01f;
            b.Tint = QuestMeshKit.Tone(DarkOak, 0.92f);
            b.Place(P((d0 + d1) * 0.5f, 0f, 0f));
            QuestMeshKit.GrainBox(b, new Vector3(0f, (bottom + top) * 0.5f, (z0 + z1) * 0.5f), new Vector3(d1 - d0, top - bottom, z1 - z0), DoorMetresPerTile, 0.37f);
            b.ResetPlace();
        }

        // ---- iron (M_Iron): strap hinges, the band, studs, the ring pull.
        b.Submesh = 1;
        b.Tint = new Color32(255, 255, 255, 255);
        float ironZ = -t - 0.004f - 0.006f;
        foreach (float y in HingeStrapY)
        {
            float reach = width * 0.8f;
            Strap(b, side, 0.02f, reach, y, ironZ);
            // The knuckle round the pintle on the jamb.
            b.Rod(P(0.012f, y - 0.07f, -t * 0.5f), P(0.012f, y + 0.07f, -t * 0.5f), 0.026f, 10);
            for (float d = 0.12f; d < reach - 0.05f; d += 0.19f) Stud(b, P(d, y, ironZ - 0.006f), 0.021f);
        }
        // The band near the top, where the arch leaves room for it.
        float bandFrom = 0.03f;
        while (Top(bandFrom) < BandY + StrapHeight + 0.06f && bandFrom < width) bandFrom += 0.02f;
        Strap(b, side, bandFrom, width - 0.03f, BandY, ironZ, false);
        for (float d = bandFrom + 0.08f; d < width - 0.06f; d += 0.19f) Stud(b, P(d, BandY, ironZ - 0.006f), 0.021f);
        // A row of studs down each board near the hinge and along the bottom: old nail heads.
        for (int j = 0; j < DoorBoards; j++)
        {
            float d = (j + 0.5f) * boardWidth;
            Stud(b, P(d, 0.18f, -t - 0.006f), 0.014f);
            Stud(b, P(d, Top(d) - 0.14f, -t - 0.006f), 0.014f);
        }
        // The ring pull: a rosette and a heavy ring hanging from it.
        float ringD = width - 0.3f;
        b.Place(P(ringD, RingY, -t - 0.004f), Quaternion.Euler(-90f, 0f, 0f), Vector3.one);
        b.Lathe(new[] { new Vector2(0.075f, 0f), new Vector2(0.075f, 0.008f), new Vector2(0.05f, 0.016f), new Vector2(0.02f, 0.03f), new Vector2(0.001f, 0.032f) }, 12, false, true);
        b.ResetPlace();
        b.Place(P(ringD, RingY - 0.1f, -t - 0.035f), Quaternion.Euler(-80f, 0f, 0f), Vector3.one);
        b.Torus(0.095f, 0.013f, 24, 6);
        b.ResetPlace();
        return b.ToPaintedMesh(name, (p, n) => Open(p.y, 0.5f, 0.55f) * (n.y < -0.7f ? 0.6f : 1f));
    }

    /// <summary>A flat iron strap from d0 to d1 (from the hinge) at height y, ending in a pointed tip.</summary>
    private static void Strap(ArenaMeshBuilder b, float side, float d0, float d1, float y, float z, bool tip = true)
    {
        const float thick = 0.012f;
        float length = d1 - d0;
        b.Box(new Vector3(side * (d0 + length * 0.5f), y, z), new Vector3(length, StrapHeight, thick));
        if (!tip) return;
        // The tip: a small diamond, standing on its corner.
        b.Place(new Vector3(side * (d1 + 0.02f), y, z), Quaternion.Euler(0f, 0f, 45f), Vector3.one);
        b.Box(Vector3.zero, new Vector3(0.085f, 0.085f, thick));
        b.ResetPlace();
    }

    /// <summary>A round nail head standing out of the door toward the player.</summary>
    private static void Stud(ArenaMeshBuilder b, Vector3 at, float radius)
    {
        b.Place(at, Quaternion.Euler(-90f, 0f, 0f), Vector3.one);
        b.Lathe(new[] { new Vector2(radius, 0f), new Vector2(radius * 0.9f, radius * 0.45f), new Vector2(radius * 0.5f, radius * 0.85f), new Vector2(0.001f, radius) }, 8, false, true);
        b.ResetPlace();
    }

    /// <summary>
    /// The lock boss on LeafR's cover strip (M_QBronze), built around its own middle and facing the player (-z):
    /// a round boss with a ring of rivets and a keyhole. Its own object (QuestLevelBuilder: "Lock" under LeafR),
    /// so FX can turn it when the right code is typed.
    /// </summary>
    private static Mesh DoorLock()
    {
        var b = new ArenaMeshBuilder { UvScale = 0.4f };
        b.Place(Vector3.zero, Quaternion.Euler(-90f, 0f, 0f), Vector3.one);
        b.Lathe(new[]
        {
            new Vector2(0.115f, 0f), new Vector2(0.115f, 0.01f), new Vector2(0.1f, 0.018f), new Vector2(0.085f, 0.02f),
            new Vector2(0.07f, 0.03f), new Vector2(0.035f, 0.036f), new Vector2(0.001f, 0.037f),
        }, 20, false, true);
        b.ResetPlace();
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            Stud(b, new Vector3(Mathf.Cos(a) * 0.095f, Mathf.Sin(a) * 0.095f, -0.016f), 0.011f);
        }
        // The keyhole: a dark slot and its round top, standing just out of the boss.
        b.Box(new Vector3(0f, -0.012f, -0.038f), new Vector3(0.012f, 0.03f, 0.004f));
        b.Box(new Vector3(0f, 0.006f, -0.038f), new Vector3(0.022f, 0.022f, 0.004f));
        return b.ToMesh("QHallDoorLock");
    }
}
