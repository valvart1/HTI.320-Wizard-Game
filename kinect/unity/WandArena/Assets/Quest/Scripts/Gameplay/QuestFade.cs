using UnityEngine;
using UnityEngine.UI;

namespace WandQuest
{
    /// <summary>
    /// The fade to black before the quest restarts (the scene reload). A full-screen black image on its own
    /// canvas above the HUD, so H (hide HUD) does not hide it. The fade-in at the start is the arena's
    /// (ArenaBootstrap); this one only goes out. Unscaled time: hit-stop never stalls it.
    /// </summary>
    public class QuestFade : MonoBehaviour
    {
        public Image image;

        /// <summary>0 = clear, 1 = black.</summary>
        public float Level { get; private set; }

        private float from, to, seconds, startedAt;
        private bool running;

        private void Awake()
        {
            Show(0f);
        }

        /// <summary>Fades to black over 'fadeSeconds'.</summary>
        public void FadeOut(float fadeSeconds) => FadeTo(1f, fadeSeconds);

        /// <summary>Fades back to clear (used if a reload could not start).</summary>
        public void FadeIn(float fadeSeconds) => FadeTo(0f, fadeSeconds);

        private void FadeTo(float level, float fadeSeconds)
        {
            from = Level;
            to = level;
            seconds = Mathf.Max(0.01f, fadeSeconds);
            startedAt = Time.unscaledTime;
            running = true;
        }

        private void Update()
        {
            if (!running) return;
            float t = Mathf.Clamp01((Time.unscaledTime - startedAt) / seconds);
            Show(Mathf.Lerp(from, to, QuestEase.Smoothstep(t)));
            if (t >= 1f) running = false;
        }

        private void Show(float level)
        {
            Level = level;
            if (image == null) return;
            image.color = new Color(0f, 0f, 0f, level);
            image.enabled = level > 0.001f;     // nothing to draw while clear
        }
    }
}
