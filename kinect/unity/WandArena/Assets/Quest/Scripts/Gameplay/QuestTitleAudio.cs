using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The title screen's music (QuestDirector.Title.cs), 2D: Assets/Quest/Audio/Title/Resources/QuestTitle/
    /// TitleThemeLoop.wav (61 s, a seamless loop, streamed): from TitleShown, faded in over musicFadeInSeconds, looping, at
    /// musicVolume (about 6 dB under the effects, which play near full scale). It ducks to duckedVolume while the Keeper
    /// speaks (QuestEvents.NarratorSpeaking: his greeting k01 and the prologue's k02-k06, QuestNarrator), plays on
    /// through the prologue and fades out over the dive (from the dive's start, QuestTitleFlow.DiveStartedAt, to
    /// TitleEnded), then stops. (Phase 3: the Keeper's greeting replaced the first narrator's TitleOpening.wav, which is
    /// no longer played.)
    /// -arena-mute: nothing is loaded or played. M (QuestKeys) mutes or unmutes the music: MusicMuted is static, so it
    /// holds over restarts until M is pressed again; the presenter overlay (F1) shows it. The import settings are
    /// QuestAudioImport's (streamed). When the quest restarts the music stops with the picture (QuestAudio fades the
    /// listener).
    /// </summary>
    public class QuestTitleAudio : MonoBehaviour
    {
        /// <summary>The clips' folder under a Resources folder (Assets/Quest/Audio/Title/Resources/QuestTitle/).</summary>
        public const string Folder = "QuestTitle/";
        public const string MusicName = "TitleThemeLoop";

        [Header("Scene references")]
        public QuestEvents events;
        [Tooltip("The title's flow: the music fades out from the dive's start (TitleFlow.DiveStartedAt).")]
        public QuestDirector director;
        [Tooltip("2D source; made at run time when empty.")]
        public AudioSource music;

        [Header("Levels (linear volume)")]
        [Tooltip("The music, about 6 dB under the effects (0.5).")]
        [Range(0f, 1f)] public float musicVolume = 0.5f;
        [Tooltip("The music while the Keeper speaks (0.16: about 10 dB further down). Measured 24 Nov: at 0.32 the loop " +
                 "under the fading nasal of \"came\" (prologue beat 3) made a speech recogniser hear \"cave\" in about half " +
                 "of the loop's positions, with or without the dragon's scream; 6 dB deeper reads \"came\".")]
        [Range(0f, 1f)] public float duckedVolume = 0.16f;

        [Header("Timing (seconds)")]
        public float musicFadeInSeconds = 2f;
        [Tooltip("How fast the music dips under the Keeper and comes back.")]
        public float duckSeconds = 0.5f;

        /// <summary>M: the music is muted (static: kept over restarts; the presenter overlay shows it).</summary>
        public static bool MusicMuted { get; private set; }

        /// <summary>True while the title music plays (for the presenter overlay).</summary>
        public static bool MusicPlaying { get; private set; }

        /// <summary>M: the music off or on again, logged "[Title] music ...".</summary>
        public static void ToggleMusic()
        {
            MusicMuted = !MusicMuted;
            Debug.Log("[Title] music " + (MusicMuted ? "muted (M)" : "on again (M)"));
        }

        private AudioClip loopClip;
        private float shownAt = -1f;
        private float level;          // the music's level before the fade-in and the dive's fade-out (ducking moves it)
        private bool shown;

        private void Awake()
        {
            MusicPlaying = false;
            if (ArenaCommandLine.Mute)
            {
                enabled = false;
                return;
            }
            if (music == null) music = MakeSource("TitleMusic", 1);
        }

        private AudioSource MakeSource(string name, int priority)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;        // 2D: the title is not in the world
            source.priority = priority;      // never stolen by the effects' voices
            source.dopplerLevel = 0f;
            return source;
        }

        private void Start()
        {
            if (events == null) events = QuestEvents.Instance;
            if (events == null) return;
            events.TitleShown += OnTitleShown;
            events.TitleEnded += OnTitleEnded;
            events.Restarting += OnRestarting;
        }

        private void OnDestroy()
        {
            MusicPlaying = false;
            if (events == null) return;
            events.TitleShown -= OnTitleShown;
            events.TitleEnded -= OnTitleEnded;
            events.Restarting -= OnRestarting;
        }

        private void OnTitleShown()
        {
            if (shown) return;
            shown = true;
            loopClip = Resources.Load<AudioClip>(Folder + MusicName);
            if (loopClip == null) Debug.LogWarning("[Title] no title music (Resources/" + Folder + MusicName + ")");
            shownAt = Time.unscaledTime;
            level = musicVolume;
            if (loopClip == null || music == null) return;
            music.clip = loopClip;
            music.loop = true;
            music.volume = 0f;
            music.Play();
            MusicPlaying = true;
        }

        private void OnTitleEnded()
        {
            if (music != null) music.Stop();
            MusicPlaying = false;
        }

        private void OnRestarting()
        {
            MusicPlaying = false;
        }

        private void Update()
        {
            if (!MusicPlaying || music == null) return;
            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
            float goal = MusicMuted ? 0f : events != null && events.NarratorSpeaking ? duckedVolume : musicVolume;
            level = Mathf.MoveTowards(level, goal, dt * Mathf.Max(0.05f, musicVolume) / Mathf.Max(0.05f, duckSeconds));
            float fadeIn = musicFadeInSeconds > 0f ? Mathf.Clamp01((now - shownAt) / musicFadeInSeconds) : 1f;
            QuestTitleFlow flow = director != null ? director.TitleFlow : null;
            bool diving = flow != null && (flow.Current == QuestTitleFlow.State.Diving || flow.Current == QuestTitleFlow.State.Ended);
            float fadeOut = diving ? 1f - Mathf.Clamp01((now - flow.DiveStartedAt) / QuestEvents.TitleDiveSeconds) : 1f;
            music.volume = level * QuestEase.Smoothstep(fadeIn) * fadeOut;
        }
    }
}
