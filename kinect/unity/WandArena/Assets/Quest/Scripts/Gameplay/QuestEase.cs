using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The easing curves the gameplay scripts share (camera moves, the plank, the HUD). Plain functions of
    /// 0..1, so they are easy to test (QuestGameplaySelfTest) and to swap.
    /// </summary>
    public static class QuestEase
    {
        /// <summary>3t² - 2t³: starts and stops gently.</summary>
        public static float Smoothstep(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>6t⁵ - 15t⁴ + 10t³: like Smoothstep, but also the acceleration starts and ends at 0 (camera moves).</summary>
        public static float Smootherstep(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        /// <summary>Fast at first, gently into the end.</summary>
        public static float OutCubic(float t)
        {
            t = 1f - Mathf.Clamp01(t);
            return 1f - t * t * t;
        }

        /// <summary>Where value lies between from and to, as 0..1 (clamped).</summary>
        public static float Remap01(float value, float from, float to)
        {
            return Mathf.Approximately(from, to) ? (value >= to ? 1f : 0f) : Mathf.Clamp01((value - from) / (to - from));
        }
    }
}
