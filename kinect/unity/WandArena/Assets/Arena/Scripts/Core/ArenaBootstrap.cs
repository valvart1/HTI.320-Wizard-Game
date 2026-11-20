using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace WandArena
{
    /// <summary>Effects that need a warm-up frame implement this (see ArenaBootstrap).</summary>
    public interface IPrewarm
    {
        /// <summary>Show everything the effect can draw, somewhere in view (the screen is still black).</summary>
        void PrewarmBegin();

        /// <summary>Hide it again and return to the resting state.</summary>
        void PrewarmEnd();
    }

    /// <summary>
    /// Starts the show. Order: apply the command line (frame cap, quality level), keep the screen black
    /// while every effect draws once (so shaders and buffers are ready before the first cast: no hitch
    /// later), then fade in, light the candles as a wave and log "[WandArena] Ready".
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class ArenaBootstrap : MonoBehaviour
    {
        [Header("Scene references")]
        public ArenaDiagnostics diagnostics;
        public RoomReactions room;
        public Image fadeImage;                    // full-screen black image on its own canvas
        public MonoBehaviour[] prewarm;            // components implementing IPrewarm

        [Header("Ambient light (also saved in the scene; set again here as a safety)")]
        public Color ambientSky = new Color(0.067f, 0.110f, 0.200f);
        public Color ambientEquator = new Color(0.043f, 0.071f, 0.125f);
        public Color ambientGround = new Color(0.055f, 0.043f, 0.035f);

        [Header("Timing")]
        public float fadeSeconds = 1.2f;

        private void Awake()
        {
            QualitySettings.vSyncCount = 0;
            // 60 fps is plenty and keeps the laptop cool; measurements run uncapped.
            Application.targetFrameRate = ArenaCommandLine.FpsLog ? -1 : 60;
            Application.runInBackground = true;
            QualityLadder.Initialize();

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ambientSky;
            RenderSettings.ambientEquatorColor = ambientEquator;
            RenderSettings.ambientGroundColor = ambientGround;

            if (fadeImage != null) fadeImage.color = Color.black;
        }

        private IEnumerator Start()
        {
            yield return null;   // let every Start run first

            // Prewarm behind the black screen.
            foreach (MonoBehaviour component in prewarm)
                if (component is IPrewarm effect) effect.PrewarmBegin();
            for (int i = 0; i < 4; i++) yield return null;
            foreach (MonoBehaviour component in prewarm)
                if (component is IPrewarm effect) effect.PrewarmEnd();
            for (int i = 0; i < 2; i++) yield return null;

            // Fade in while the flames light up from near to far.
            if (room != null) room.IgniteAll();
            float t = 0f;
            while (t < fadeSeconds)
            {
                t += Time.unscaledDeltaTime;
                if (fadeImage != null)
                {
                    float k = Mathf.Clamp01(t / fadeSeconds);
                    fadeImage.color = new Color(0f, 0f, 0f, 1f - k * k * (3f - 2f * k));
                }
                yield return null;
            }
            if (fadeImage != null) fadeImage.gameObject.SetActive(false);
            if (diagnostics != null) diagnostics.MarkReady();
        }
    }
}
