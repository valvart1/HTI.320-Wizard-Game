using System.Collections.Generic;
using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The Keeper's ten lines (Assets/Quest/Audio/Keeper/KeeperLines.txt: key | where | subtitle; the clips are
    /// Resources/QuestKeeper/&lt;key&gt;.wav). Only these ten exist. The self test checks this table against the file.
    /// </summary>
    public static class QuestKeeperLines
    {
        public const string Greeting = "k01-title-greeting";
        public const string Vision = "k07-vision";
        public const string Yard = "k08-yard";
        public const string FinalCrystal = "k09-final-crystal";
        public const string Dawn = "k10-dawn";

        /// <summary>The prologue's five lines, beat 1 to 5.</summary>
        public static readonly string[] Prologue = { "k02-prologue-1", "k03-prologue-2", "k04-prologue-3", "k05-prologue-4", "k06-prologue-5" };

        /// <summary>Every line: (key, subtitle), in the file's order.</summary>
        public static readonly KeyValuePair<string, string>[] All =
        {
            new KeyValuePair<string, string>(Greeting, "A wizard, at last. Step into the circle, and let us begin."),
            new KeyValuePair<string, string>("k02-prologue-1", "Long ago, this castle held a light that never faded. I was its keeper."),
            new KeyValuePair<string, string>("k03-prologue-2", "For sixty winters I tended it, and the valley lived in its warmth."),
            new KeyValuePair<string, string>("k04-prologue-3", "Then the dragon came. It tore the light from the crystal and carried it to its mountain lair."),
            new KeyValuePair<string, string>("k05-prologue-4", "I tried to stop it. I failed."),
            new KeyValuePair<string, string>("k06-prologue-5", "Now only you can bring the light home, young wizard."),
            new KeyValuePair<string, string>(Vision, "There. The thief I could not stop. It waits above, on my mountain."),
            new KeyValuePair<string, string>(Yard, "This is where I fell. Raise your shield, wizard, and do not falter."),
            new KeyValuePair<string, string>(FinalCrystal, "The heart of my light. Bring it home."),
            new KeyValuePair<string, string>(Dawn, "The light is free. Now, at last, I can rest. Thank you, wizard."),
        };

        /// <summary>A line's subtitle ("" for a key that is not one of the ten).</summary>
        public static string Subtitle(string key)
        {
            foreach (KeyValuePair<string, string> line in All)
                if (line.Key == key) return line.Value;
            return "";
        }

        /// <summary>The line of a prologue beat (1..5), or "" outside them.</summary>
        public static string PrologueLine(int beat) => beat >= 1 && beat <= Prologue.Length ? Prologue[beat - 1] : "";

        /// <summary>A line's length without its clip (a missing file): about 2.6 words a second, at least 2 s.</summary>
        public static float EstimateSeconds(string subtitle)
        {
            int words = string.IsNullOrEmpty(subtitle) ? 0 : subtitle.Split(' ').Length;
            return Mathf.Max(2f, words / 2.6f + 0.8f);
        }
    }

    /// <summary>
    /// The Keeper, the old ghostly Keeper of the Light who narrates (phase 3; QUEST-README.md, "The Keeper"). One line at
    /// a time: Say(key) plays Resources/QuestKeeper/&lt;key&gt; (2D, clear and dry: no reverb zone; Dry) and raises
    /// QuestEvents.NarratorLine(key, subtitle, seconds); when the clip has played, NarratorDone(key, false). The game
    /// waits for him at its holds (QuestDirector: the title's prologue, the sanctum's vision, the yard before the
    /// dragon, the cave before the final crystal, the dawn before the victory): nothing is rushed. The operator's Enter
    /// skips the line he is speaking (QuestDirector.Skip -&gt; Skip: NarratorDone(key, true), logged "[Narrator] done
    /// &lt;key&gt; (skipped)").
    /// -arena-mute: no sound, but the events come with the clip's length, so the flow is the same. -quest-no-narrator
    /// (tests): every line is said and skipped at once (NarratorLine with 0 s, then NarratorDone(key, true)).
    /// Unscaled time; a restart stops him.
    /// </summary>
    public class QuestNarrator : MonoBehaviour
    {
        /// <summary>The clips' folder under a Resources folder (Assets/Quest/Audio/Keeper/Resources/QuestKeeper/).</summary>
        public const string Folder = "QuestKeeper/";

        [Header("Scene references")]
        public QuestEvents events;
        [Tooltip("2D source for the voice; made at run time when empty (none with -arena-mute).")]
        public AudioSource voice;

        [Header("Voice")]
        [Range(0f, 1f)] public float volume = 1f;
        [Tooltip("The line counts as over this long after its clip ends (the last word's tail).")]
        public float tailSeconds = 0.15f;

        [Header("Tests")]
        [Tooltip("Every line is said and skipped at once (-quest-no-narrator sets it).")]
        public bool skipAll;

        /// <summary>The line he is speaking ("" when silent).</summary>
        public string Current { get; private set; } = "";

        /// <summary>True while a line plays.</summary>
        public bool Speaking => Current.Length > 0;

        /// <summary>Seconds until the current line ends (0 when silent).</summary>
        public float SecondsLeft => Speaking ? Mathf.Max(0f, startedAt + seconds - lastNow) : 0f;

        /// <summary>True while he speaks this line.</summary>
        public bool Saying(string key) => Speaking && Current == key;

        private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        private float startedAt, seconds, lastNow;
        private bool mute;

        private void Awake()
        {
            if (QuestCommandLine.NoNarrator) skipAll = true;
            mute = ArenaCommandLine.Mute;
            if (voice == null && !mute)
            {
                var go = new GameObject("KeeperVoice");
                go.transform.SetParent(transform, false);
                voice = go.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = 0f;      // 2D: he speaks to the room, not from a place
                voice.priority = 0;           // never stolen by the effects' voices
                voice.dopplerLevel = 0f;
            }
            Dry(voice);
        }

        /// <summary>
        /// The Keeper's voice is completely dry, wherever the camera is: no reverb zone (the arena's stone corridor
        /// reaches the sanctum; the project has no other audio effect). Also for a voice set in the scene. It still
        /// goes through the listener: QuestRecorderTap, a filter on the listener, records the mix for -quest-record.
        /// </summary>
        public static void Dry(AudioSource source)
        {
            if (source == null) return;
            source.bypassReverbZones = true;
            source.reverbZoneMix = 0f;
            source.bypassListenerEffects = false;     // true would hide him from the recorder's tap (no voice in videos)
        }

        private void Start()
        {
            if (events == null) events = QuestEvents.Instance;
            if (events != null) events.Restarting += OnRestarting;
            if (skipAll) Debug.Log("[Narrator] -quest-no-narrator: every line is skipped at once");
        }

        private void OnDestroy()
        {
            if (events != null) events.Restarting -= OnRestarting;
        }

        private void OnRestarting()
        {
            if (voice != null) voice.Stop();
            Current = "";
        }

        /// <summary>The length of a line: its clip's, or an estimate from its words when the file is missing.</summary>
        public float LineSeconds(string key)
        {
            AudioClip clip = Clip(key);
            return clip != null ? clip.length : QuestKeeperLines.EstimateSeconds(QuestKeeperLines.Subtitle(key));
        }

        private AudioClip Clip(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (!clips.TryGetValue(key, out AudioClip clip))
            {
                clip = Resources.Load<AudioClip>(Folder + key);
                if (clip == null) Debug.LogWarning("[Narrator] no clip for " + key + " (Resources/" + Folder + key + "): the line runs on its words' time");
                clips[key] = clip;
            }
            return clip;
        }

        /// <summary>
        /// The Keeper says a line (a line still playing ends first, as skipped). Returns false for an unknown key.
        /// With skipAll the line is said and skipped at once.
        /// </summary>
        public bool Say(string key) => Say(key, Time.unscaledTime);

        /// <summary>Say on a given clock (the self test's; Update ticks with Time.unscaledTime).</summary>
        public bool Say(string key, float now)
        {
            string subtitle = QuestKeeperLines.Subtitle(key);
            if (subtitle.Length == 0)
            {
                Debug.LogWarning("[Narrator] " + key + " is not one of the Keeper's lines");
                return false;
            }
            if (Speaking) Finish(true);
            lastNow = now;
            if (skipAll)
            {
                if (events != null)
                {
                    events.RaiseNarratorLine(key, subtitle, 0f);
                    events.RaiseNarratorDone(key, true);
                }
                return true;
            }
            AudioClip clip = Clip(key);
            seconds = (clip != null ? clip.length : QuestKeeperLines.EstimateSeconds(subtitle)) + tailSeconds;
            startedAt = now;
            Current = key;
            if (voice != null && clip != null && !mute)
            {
                voice.Stop();
                voice.clip = clip;
                voice.volume = volume;
                voice.Play();
            }
            if (events != null) events.RaiseNarratorLine(key, subtitle, seconds);
            return true;
        }

        /// <summary>The operator's Enter: the current line ends now, as skipped. False when he is silent.</summary>
        public bool Skip()
        {
            if (!Speaking) return false;
            Finish(true);
            return true;
        }

        /// <summary>Skips the line only if it is this one.</summary>
        public bool Skip(string key) => Saying(key) && Skip();

        private void Finish(bool skipped)
        {
            string key = Current;
            Current = "";
            if (voice != null && skipped) voice.Stop();
            if (events != null) events.RaiseNarratorDone(key, skipped);
        }

        /// <summary>One frame on a given clock: the line ends when its time is up (Update calls it).</summary>
        public void Tick(float now)
        {
            lastNow = now;
            if (Speaking && now - startedAt >= seconds) Finish(false);
        }

        private void Update()
        {
            Tick(Time.unscaledTime);
        }
    }
}
