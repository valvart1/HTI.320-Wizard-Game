using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where things stand, in metres. The camera is at the origin looking along +z, the floor is y = 0.
/// The mesh generator (candle and flame meshes, light shafts) and the scene builder both read this,
/// so a position is only written down once.
/// </summary>
public static class ArenaLayout
{
    // ---- room
    public const float HalfWidth = 8f;          // side walls at x = +/-8
    public const float BackZ = -4f, EndZ = 20f;  // back wall and window wall
    public const float Height = 12f;
    public const float PierX = 5f;
    public static readonly float[] PierZ = { 3f, 7.5f, 12f };

    // ---- the three targets, each inside its own moonbeam
    public static readonly Vector3 TargetA = new Vector3(-2.8f, 0f, 9f);   // knight dummy
    public static readonly Vector3 TargetB = new Vector3(0f, 0f, 9f);      // bust on a plinth
    public static readonly Vector3 TargetC = new Vector3(2.8f, 0f, 9f);    // scarecrow dummy
    public static readonly Vector3 Moonwell = new Vector3(0f, 0f, 9f);
    public const float MoonwellRadius = 3.6f;

    // ---- props
    public static readonly Vector3[] Braziers = { new Vector3(-3.9f, 0f, 6f), new Vector3(3.9f, 0f, 6f) };
    public static readonly Vector3 Statue = new Vector3(0f, 0f, 18.6f);
    public static readonly Vector3 CandleRing = new Vector3(2.6f, 3.5f, 5f);
    public const float CandleRingRadius = 0.7f;
    public static readonly Vector3 Lectern = new Vector3(-1.7f, 0f, 2.5f);
    public const float LecternYaw = -25f;       // turned toward the player (its reader side faces -z, then yawed)
    public static readonly float[] SconceZ = { 9.5f, 14f };
    public const float SconceX = 7.85f, SconceY = 2.2f;
    public const float NicheX = 6.2f, NicheShelfY = 1.1f;

    // ---- the moon: light travels along (0, -sin 30, -cos 30)
    public const float MoonElevation = 30f;

    public struct Candle
    {
        public Vector3 foot;      // where the candle (or its candlestick) stands
        public float stick;       // candlestick height under the candle (0 = none)
        public float height;      // wax height
        public float radius;
        public float flame;       // flame size factor
        public int group;         // which practical it belongs to (for glow cards)

        public Vector3 WaxBase => foot + Vector3.up * stick;
        public Vector3 FlameBase => foot + Vector3.up * (stick + height + 0.012f);
    }

    /// <summary>Every candle of the scene (62). Deterministic: the same list on every call.</summary>
    public static List<Candle> Candles()
    {
        var list = new List<Candle>();
        var random = new System.Random(2024);
        float Rand(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());

        // Clusters of three on candlesticks, on the inner front corner of the pier plinths (piers 2 and 3).
        for (int side = -1; side <= 1; side += 2)
            for (int pier = 1; pier <= 2; pier++)
            {
                var corner = new Vector3(side * (PierX - 0.47f), 0.45f, PierZ[pier] - 0.47f);
                Vector3[] offsets = { Vector3.zero, new Vector3(-side * 0.02f, 0f, 0.2f), new Vector3(side * 0.2f, 0f, -0.03f) };
                for (int i = 0; i < 3; i++)
                    list.Add(new Candle
                    {
                        foot = corner + offsets[i], stick = Rand(0.24f, 0.36f), height = Rand(0.10f, 0.2f),
                        radius = 0.017f, flame = 1.15f, group = pier == 1 ? 0 : 1,
                    });
            }

        // Wall sconces: two candles each.
        for (int side = -1; side <= 1; side += 2)
            foreach (float z in SconceZ)
                for (int i = 0; i < 2; i++)
                    list.Add(new Candle
                    {
                        foot = new Vector3(side * (SconceX - 0.14f), SconceY, z + (i - 0.5f) * 0.26f),
                        height = Rand(0.14f, 0.22f), radius = 0.02f, flame = 1.5f, group = 2,
                    });

        // Niche votives: eight on each shelf of the end wall, behind the side dummies.
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 8; i++)
                list.Add(new Candle
                {
                    foot = new Vector3(side * NicheX + (i - 3.5f) * 0.17f + Rand(-0.03f, 0.03f), NicheShelfY, EndZ - 0.22f - Rand(0f, 0.16f)),
                    height = Rand(0.07f, 0.24f), radius = 0.024f, flame = 1.9f, group = 3,
                });

        // Statue votives on the three steps.
        float[] stepTop = { 0.3f, 0.6f, 0.9f };
        float[] stepHalfWidth = { 2.1f, 1.7f, 1.3f };
        float[] stepFront = { Statue.z - 1.2f, Statue.z - 0.95f, Statue.z - 0.7f };
        for (int i = 0; i < 16; i++)
        {
            int step = i % 3;
            float x = Rand(0.35f, stepHalfWidth[step] - 0.12f) * (i % 2 == 0 ? -1f : 1f);
            list.Add(new Candle
            {
                foot = new Vector3(x, stepTop[step], stepFront[step] + Rand(0.05f, 0.2f)),
                height = Rand(0.08f, 0.26f), radius = 0.024f, flame = 1.8f, group = 4,
            });
        }

        // The hanging ring: eight candles.
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            list.Add(new Candle
            {
                foot = CandleRing + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * CandleRingRadius + Vector3.up * 0.035f,
                height = Rand(0.1f, 0.16f), radius = 0.018f, flame = 1.2f, group = 5,
            });
        }

        // Two on the lectern (their feet are set by LecternPoint).
        list.Add(new Candle { foot = LecternPoint(new Vector3(-0.36f, 1.0f, 0.02f)), stick = 0.2f, height = 0.13f, radius = 0.016f, flame = 1f, group = 6 });
        list.Add(new Candle { foot = LecternPoint(new Vector3(0.36f, 1.0f, 0.0f)), stick = 0.26f, height = 0.1f, radius = 0.016f, flame = 1f, group = 6 });
        return list;
    }

    /// <summary>A point given in the lectern's own frame (x right, z away from the reader) in world space.</summary>
    public static Vector3 LecternPoint(Vector3 local)
    {
        return Lectern + Quaternion.Euler(0f, LecternYaw, 0f) * local;
    }
}
