using KinectWand;
using UnityEngine;
using UnityEngine.UI;

namespace WandArena
{
    /// <summary>
    /// Keyboard shortcuts for whoever runs the demo:
    ///   F1       show / hide KinectWand's own debug view (raw wand, trail, status panel)
    ///   H        show / hide the HUD
    ///   [ and ]  darken / brighten the picture by a quarter stop (for dim projectors)
    ///   Esc      hold for 1.5 s to quit. A hint with a filling bar shows meanwhile, and a short press only
    ///            shows the hint, so a stray key press cannot end a demo.
    /// Keys 1-4 and 0 (fake spells) are handled by WandInput itself.
    /// </summary>
    public class ArenaHotkeys : MonoBehaviour
    {
        private const float HintLingerSeconds = 1.5f;   // after letting go, so a short press can still be read

        public WandDebugView debugView;
        public Canvas hud;

        [Header("Quit by holding Esc (the hint is built by ArenaSceneBuilder.Hud.cs)")]
        [Tooltip("Seconds Esc must be held down to quit.")]
        public float quitHoldSeconds = 1.5f;
        [Tooltip("The hint's own canvas, so it also shows while H hides the HUD.")]
        public Canvas quitHint;
        public Text quitText;
        [Tooltip("Scaled from 0 to 1 in x while Esc is held (its pivot is on the left).")]
        public RectTransform quitProgress;

        private float escHeld;     // seconds Esc has been held down; 0 = not held
        private float hintUntil;   // Time.unscaledTime until which the hint stays on screen
        private bool quitting;

#if ENABLE_LEGACY_INPUT_MANAGER
        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1) && debugView != null) debugView.enabled = !debugView.enabled;
            if (Input.GetKeyDown(KeyCode.H) && hud != null) hud.enabled = !hud.enabled;
            if (PostPulse.Instance != null)
            {
                if (Input.GetKeyDown(KeyCode.LeftBracket)) PostPulse.Instance.SetExposure(PostPulse.Instance.Exposure - 0.25f);
                if (Input.GetKeyDown(KeyCode.RightBracket)) PostPulse.Instance.SetExposure(PostPulse.Instance.Exposure + 0.25f);
            }
            UpdateQuit(Input.GetKey(KeyCode.Escape));
        }
#endif

        /// <summary>Call once per frame with whether Esc is down: quits after quitHoldSeconds, shows the hint meanwhile.</summary>
        private void UpdateQuit(bool escDown)
        {
            escHeld = escDown ? escHeld + Time.unscaledDeltaTime : 0f;
            if (escDown) hintUntil = Time.unscaledTime + HintLingerSeconds;

            if (escHeld >= quitHoldSeconds && !quitting)
            {
                quitting = true;
                Debug.Log("[WandArena] Quit (Esc held)");
                Application.Quit();   // ignored in the editor
            }

            bool show = Time.unscaledTime < hintUntil;
            if (quitHint != null && quitHint.enabled != show) quitHint.enabled = show;
            if (!show) return;
            if (quitText != null) quitText.text = escDown ? "Keep holding Esc to quit" : "Hold Esc to quit";
            if (quitProgress != null) quitProgress.localScale = new Vector3(Mathf.Clamp01(escHeld / quitHoldSeconds), 1f, 1f);
        }
    }
}
