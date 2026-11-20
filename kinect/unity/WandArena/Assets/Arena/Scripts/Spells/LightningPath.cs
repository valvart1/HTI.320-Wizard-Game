using UnityEngine;

namespace WandArena
{
    /// <summary>Jagged lightning paths by midpoint displacement, written into arrays the caller owns.</summary>
    public static class LightningPath
    {
        /// <summary>
        /// Fills points[0..count-1] with a jagged path from 'from' to 'to'. count must be a power of two plus
        /// one (9, 17, 33). roughness = sideways displacement of the first midpoint as a fraction of the length.
        /// </summary>
        public static void Generate(Vector3[] points, int count, Vector3 from, Vector3 to, float roughness)
        {
            points[0] = from;
            points[count - 1] = to;
            Vector3 axis = to - from;
            float length = axis.magnitude;
            if (length < 1e-4f)
            {
                for (int i = 1; i < count - 1; i++) points[i] = from;
                return;
            }
            axis /= length;
            // Two directions perpendicular to the path.
            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 other = Vector3.Cross(axis, side);

            float amplitude = length * roughness;
            for (int step = count - 1; step > 1; step /= 2)
            {
                int half = step / 2;
                for (int i = half; i < count - 1; i += step)
                {
                    Vector3 middle = (points[i - half] + points[i + half]) * 0.5f;
                    points[i] = middle + side * ((Random.value - 0.5f) * 2f * amplitude) +
                                other * ((Random.value - 0.5f) * 2f * amplitude);
                }
                amplitude *= 0.52f;
            }
        }

        /// <summary>
        /// A side branch: starts at a random point of 'main' and runs off sideways for 'length' metres.
        /// </summary>
        public static void Branch(Vector3[] main, int mainCount, Vector3[] branch, int count, float length)
        {
            int at = Random.Range(mainCount / 5, mainCount * 4 / 5);
            Vector3 start = main[at];
            Vector3 along = (main[Mathf.Min(at + 2, mainCount - 1)] - start).normalized;
            Vector3 direction = (along + Random.onUnitSphere * 0.9f).normalized;
            Generate(branch, count, start, start + direction * length, 0.18f);
        }
    }
}
