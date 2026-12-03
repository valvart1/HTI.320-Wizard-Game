using UnityEngine;
using UnityEngine.UI;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The Keeper's subtitles (phase 3): while he speaks (QuestEvents.NarratorLine until NarratorDone) his words show at
    /// the bottom of the screen, in IM Fell English italic (the title's font family) on a soft dark band, fading in and
    /// out; built by QuestHudBuilder.Subtitles on a canvas of their own (sorting order 45: above TITLE FX's prompts, 40,
    /// below the game's fade, 90), so they also show at the title, while the quest's HUD canvas is off. Sized for 1280 x
    /// 720 on a projector: up to two lines of 34 px (26 px for the longest line). At the title, while TITLE FX's prompt
    /// can show at the foot of the screen (before the start), they sit higher, clear of it and below the rune circle
    /// (the greeting is one line). -arena-no-hud hides them. A line said and skipped at once (-quest-no-narrator, 0 s)
    /// never shows. With the Keeper speaking, the HUD's own captions of the vision and the dawn are left out (he says
    /// them).
    /// </summary>
    public partial class QuestHud
    {
        [Header("The Keeper's subtitles (QuestHud.Narrator.cs)")]
        public Canvas subtitleCanvas;
        public CanvasGroup subtitles;
        public RectTransform subtitleRect;
        public Text subtitleText;
        [Tooltip("The band's height from the bottom of the screen (pixels at 1280 x 720), and at the title while its prompt can show.")]
        public float subtitleY = 46f;
        [Tooltip("At the title: one line between TITLE FX's prompt (up to 82 px) and the rune circle's bottom rune (from about 150 px).")]
        public float subtitleTitleY = 76f;
        public float subtitleFadeIn = 0.3f;
        public float subtitleFadeOut = 0.5f;

        private bool subtitleOn;
        private string subtitleKey = "";

        /// <summary>True when the Keeper speaks in this run (a narrator, not -quest-no-narrator): the HUD leaves the captions he says to him.</summary>
        private bool KeeperSpeaks => director != null && director.narrator != null && !director.narrator.skipAll;

        private void NarratorStart()
        {
            if (events == null) return;
            events.NarratorLine += OnNarratorLine;
            events.NarratorDone += OnNarratorDone;
            if (subtitles != null) subtitles.alpha = 0f;
            if (subtitleCanvas != null && ArenaCommandLine.NoHud) subtitleCanvas.enabled = false;
        }

        private void NarratorDestroy()
        {
            if (events == null) return;
            events.NarratorLine -= OnNarratorLine;
            events.NarratorDone -= OnNarratorDone;
        }

        private void OnNarratorLine(string key, string subtitle, float seconds)
        {
            if (seconds <= 0f || string.IsNullOrEmpty(subtitle)) return;     // said and skipped at once
            subtitleKey = key;
            subtitleOn = true;
            if (subtitleText != null) subtitleText.text = subtitle;
        }

        private void OnNarratorDone(string key, bool skipped)
        {
            if (key == subtitleKey) subtitleOn = false;
        }

        /// <summary>True at the title while its prompt can show (before the start): the subtitles sit above it.</summary>
        private bool TitlePromptMayShow => director != null && director.Phase == QuestPhase.Title && director.TitleFlow != null &&
                                           (director.TitleFlow.Current == QuestTitleFlow.State.Waiting || director.TitleFlow.Current == QuestTitleFlow.State.Ready);

        /// <summary>Every frame, before the HUD canvas' own check (the subtitles show while it is off).</summary>
        private void UpdateSubtitles()
        {
            if (subtitles == null) return;
            float dt = Time.unscaledDeltaTime;
            float goal = subtitleOn ? 1f : 0f;
            float speed = subtitleOn ? 1f / Mathf.Max(0.05f, subtitleFadeIn) : 1f / Mathf.Max(0.05f, subtitleFadeOut);
            if (!Mathf.Approximately(subtitles.alpha, goal)) subtitles.alpha = Mathf.MoveTowards(subtitles.alpha, goal, dt * speed);
            if (subtitleRect == null) return;
            float y = TitlePromptMayShow ? subtitleTitleY : subtitleY;
            Vector2 at = subtitleRect.anchoredPosition;
            if (Mathf.Abs(at.y - y) > 0.5f)
            {
                // Glide while shown; jump while hidden, so it never slides in from the other place.
                at.y = subtitles.alpha > 0.01f ? Mathf.MoveTowards(at.y, y, dt * 240f) : y;
                subtitleRect.anchoredPosition = at;
            }
        }
    }
}
