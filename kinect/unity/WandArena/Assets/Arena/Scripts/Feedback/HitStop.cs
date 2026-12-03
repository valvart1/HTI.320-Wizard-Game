using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// Freezes the action for a few hundredths of a second on a heavy impact (Time.timeScale almost 0),
    /// which makes the hit read as heavy. The wand, HUD, camera shake and fps log use unscaled time and
    /// keep running. Time always comes back: on a timer that ignores the time scale, and when disabled.
    /// </summary>
    public class HitStop : MonoBehaviour
    {
        private const float FrozenScale = 0.05f;
        private static HitStop instance;
        private float until;
        private bool frozen;

        private void Awake()
        {
            instance = this;
        }

        public static void Freeze(float seconds)
        {
            if (instance == null || !instance.isActiveAndEnabled) return;
            instance.until = Mathf.Max(instance.until, Time.unscaledTime + seconds);
            instance.frozen = true;
            Time.timeScale = FrozenScale;
        }

        private void Update()
        {
            if (frozen && Time.unscaledTime >= until) Restore();
        }

        private void OnDisable()
        {
            Restore();
        }

        private void Restore()
        {
            if (!frozen) return;
            frozen = false;
            Time.timeScale = 1f;
        }
    }
}
