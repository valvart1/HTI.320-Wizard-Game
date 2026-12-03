using System;
using System.Globalization;
using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The quest's music, after the title (the title's own loop and the prologue are QuestTitleAudio's). It only
    /// listens to QuestEvents (QuestMusic.Map.cs says which event plays what) and plays the cues of
    /// Assets/Quest/Audio/Music/ (rendered by Tools/sound/music/cues.py, wired by QuestMusicBuilder):
    ///  - a BED is a loop that lasts as long as a state lasts (Act I, the young dragon, the crystals, the climb, the
    ///    gate key, the fight, the finale, the cave, the end screen). A new bed starts on the current bed's next bar
    ///    line (or its next beat, or at once), scheduled on the audio clock (AudioSettings.dspTime, PlayScheduled), and
    ///    the old one fades out from that same moment. A loop's clip is exactly its bars long, so loop = true is
    ///    seamless
    ///  - LAYERS (the fight) are synced stems of one bed: all start together and keep playing; each has its own level,
    ///    and a phase changes the levels on the next bar line
    ///  - a ONE-SHOT (a flourish, a hit, the crystal's bloom, the lament, the dawn) is scheduled on the audio clock: at
    ///    once for what must meet the picture, on the next beat for a flourish (it then picks the flourish of the chord
    ///    that beat has)
    /// Level: <see cref="volume"/> (about 5 dB under the effects); the music ducks under the Keeper (NarratorSpeaking,
    /// <see cref="narratorDuck"/>) and a little under the dragons' wind-ups and attacks (<see cref="windUpDuck"/>; the
    /// fight's drums and the young dragon's loop step back further). M (QuestKeys, QuestTitleAudio.MusicMuted) mutes it,
    /// -arena-mute loads and plays nothing, -quest-no-music (this component's own switch, for comparisons) too; at
    /// Restarting it fades out with the picture. It logs "[Music] ..." (never "[Quest]": the run logs stay the same),
    /// each line with the run's time (t=, Time.realtimeSinceStartup) so a recording can be lined up with it.
    /// </summary>
    public partial class QuestMusic : MonoBehaviour
    {
        /// <summary>Beds that can sound at once (one coming in, one or two fading out) and stems per bed.</summary>
        public const int Slots = 3, MaxStems = 8, ShotVoices = 6;
        /// <summary>How far ahead a start is scheduled on the audio clock (a streamed clip needs time to buffer).</summary>
        public const double Lead = 0.25, ShotLead = 0.05;

        [Header("Scene references")]
        public QuestEvents events;
        [Tooltip("The cues (QuestMusicBuilder fills them from Assets/Quest/Audio/Music/QuestMusicCues.txt).")]
        public QuestMusicCue[] cues = new QuestMusicCue[0];
        [Tooltip("Slots x MaxStems 2D sources for the beds (slot s, stem i at s * MaxStems + i).")]
        public AudioSource[] bedSources = new AudioSource[0];
        [Tooltip("2D sources for the one-shots (round robin).")]
        public AudioSource[] shotSources = new AudioSource[0];

        [Header("Levels (linear)")]
        [Tooltip("The music's level: about 5 dB under the game's effects (cues.py renders the beds at -28 .. -14 LUFS).")]
        [Range(0f, 1f)] public float volume = 0.5f;
        [Tooltip("Under the Keeper's voice (0.5: about -6 dB; the vision and his pads are written to sit under him and keep their level).")]
        [Range(0f, 1f)] public float narratorDuck = 0.5f;
        [Tooltip("During a dragon's wind-up and attack (0.8: about -2 dB); the fight's drums and the young dragon's loop step back further.")]
        [Range(0f, 1f)] public float windUpDuck = 0.8f;
        [Tooltip("The extra step back of the percussive layers (and the young dragon's loop) during a wind-up (0.6: -4.4 dB more).")]
        [Range(0f, 1f)] public float windUpDrums = 0.6f;
        public float duckDownSeconds = 0.3f, duckUpSeconds = 0.9f;

        /// <summary>True while in-game music sounds (for the presenter overlay).</summary>
        public static bool Playing { get; private set; }
        /// <summary>The bed that plays ("" when none).</summary>
        public static string Cue { get; private set; } = "";

        private class Bed
        {
            public QuestMusicCue cue;
            public int slot;
            public double start;        // the audio clock's time of its first sample
            public double fadeFrom;     // its level moves toward 'target' from this time on
            public float level, target = 1f, rate = 1f;
            public float[] stem, stemTarget, stemNext;
            public double stemAt = double.MaxValue;    // stemNext takes over at this time (a bar line)
            public bool fading;
        }

        private readonly Bed[] beds = new Bed[Slots];
        private Bed current;
        private int nextShot;
        private readonly double[] shotEnd = new double[ShotVoices];
        private readonly float[] shotGain = new float[ShotVoices];
        private readonly bool[] shotUnderVoice = new bool[ShotVoices];     // written to sit under the Keeper: not ducked again
        private float narrLevel = 1f, windLevel = 1f, windDrums = 1f, muteLevel = 1f, restartLevel = 1f;
        private bool restarting, off;

        // ---------------------------------------------------------------- set-up

        private void Awake()
        {
            Playing = false;
            Cue = "";
            off = ArenaCommandLine.Mute || HasArg("-quest-no-music") || HasArg("-quest-title-demo") || HasArg("-quest-fx-demo");
            if (off)
            {
                if (!ArenaCommandLine.Mute) Log("off (" + (HasArg("-quest-no-music") ? "-quest-no-music" : "a demo run") + ")");
                enabled = false;
                return;
            }
            foreach (AudioSource s in bedSources) Prepare(s);
            foreach (AudioSource s in shotSources) Prepare(s);
        }

        private static void Prepare(AudioSource s)
        {
            if (s == null) return;
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.bypassReverbZones = true;      // the arena's reverb zone is for the room's sounds, not the score
            s.reverbZoneMix = 0f;
            s.dopplerLevel = 0f;
            s.volume = 0f;
        }

        private static bool HasArg(string name)
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>The cue of that name (null if there is none).</summary>
        public QuestMusicCue Find(string name)
        {
            if (cues == null) return null;
            foreach (QuestMusicCue cue in cues)
                if (cue != null && cue.name == name) return cue;
            return null;
        }

        private static double Dsp => AudioSettings.dspTime;

        private static void Log(string what)
        {
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Music] t={0:0.00} {1}", Time.realtimeSinceStartup, what));
        }

        // ---------------------------------------------------------------- the clock

        /// <summary>When a change asked for now takes effect: at once, on the playing bed's next beat, or its next bar.</summary>
        public enum When { Now, Beat, Bar }

        /// <summary>The audio clock's time for 'when', at least 'lead' ahead (the next grid line of the bed that plays).</summary>
        private double TimeFor(When when, double lead)
        {
            double earliest = Dsp + lead;
            Bed b = current;
            if (when == When.Now || b == null || b.fading || b.cue.bpm <= 0f) return earliest;
            double grid = when == When.Beat ? b.cue.BeatSeconds : b.cue.BarSeconds;
            if (earliest <= b.start) return b.start;
            double n = Math.Ceiling((earliest - b.start) / grid - 1e-9);
            return b.start + n * grid;
        }

        /// <summary>The playing bed's chord at an audio-clock time ("" without a bed or chords).</summary>
        private string ChordAt(double t)
        {
            Bed b = current;
            if (b == null || b.fading) return "";
            return b.cue.ChordAt(t - b.start);
        }

        // ---------------------------------------------------------------- beds

        /// <summary>
        /// Starts the bed 'name' (from its first bar) at 'when', fading in over 'fadeIn' s (0: at full level on its first
        /// beat); the bed that played fades out over 'fadeOut' s from the same moment. Layers start at 'levels' (one per
        /// stem; null: all at 1). Nothing happens if that bed already plays (its levels change on the next bar instead).
        /// </summary>
        private void StartBed(string name, When when, float fadeIn, float fadeOut, float[] levels = null, double at = -1.0)
        {
            QuestMusicCue cue = Find(name);
            if (cue == null || cue.stems.Length == 0) { Log("no cue " + name); return; }
            if (current != null && !current.fading && current.cue == cue)
            {
                if (levels != null) SetLayers(levels, When.Bar);
                return;
            }
            double t = at >= 0.0 ? Math.Max(at, Dsp + Lead) : TimeFor(when, Lead);
            int slot = FreeSlot();
            var bed = new Bed
            {
                cue = cue, slot = slot, start = t, fadeFrom = t,
                level = fadeIn > 0.01f ? 0f : 1f, target = 1f, rate = fadeIn > 0.01f ? 1f / fadeIn : 1f,
                stem = new float[cue.stems.Length], stemTarget = new float[cue.stems.Length], stemNext = new float[cue.stems.Length],
            };
            for (int i = 0; i < cue.stems.Length; i++)
                bed.stem[i] = bed.stemTarget[i] = levels != null && i < levels.Length ? levels[i] : 1f;
            for (int i = 0; i < cue.stems.Length && i < MaxStems; i++)
            {
                AudioSource s = Source(slot, i);
                if (s == null || cue.stems[i] == null) continue;
                s.Stop();
                s.clip = cue.stems[i];
                s.loop = cue.IsLoop;
                s.volume = 0f;
                s.PlayScheduled(t);
            }
            string grid = current != null && !current.fading && current.cue.bpm > 0f
                ? string.Format(CultureInfo.InvariantCulture, ", on bar {0:0.000} of {1}", (t - current.start) / current.cue.BarSeconds, current.cue.name) : "";
            if (current != null) Fade(current, t, fadeOut);
            beds[slot] = bed;
            current = bed;
            Cue = cue.name;
            Log(string.Format(CultureInfo.InvariantCulture, "bed {0} in {1:0.00} s at dsp {2:0.000} ({3}{4}, fade in {5:0.0} s{6})", cue.name, t - Dsp, t, when,
                              grid, fadeIn, levels != null ? ", layers " + Levels(cue, levels) : ""));
        }

        /// <summary>The bed that plays fades out over 'seconds' from 'when'; silence follows.</summary>
        private void StopBed(When when, float seconds)
        {
            if (current == null) return;
            double t = TimeFor(when, when == When.Now ? ShotLead : Lead);
            Log(string.Format(CultureInfo.InvariantCulture, "bed {0} out in {1:0.00} s at dsp {2:0.000} over {3:0.0} s", current.cue.name, t - Dsp, t, seconds));
            Fade(current, t, seconds);
            current = null;
            Cue = "";
        }

        private void Fade(Bed bed, double from, float seconds)
        {
            bed.fading = true;
            bed.fadeFrom = from;
            bed.target = 0f;
            bed.rate = 1f / Mathf.Max(0.05f, seconds);
        }

        /// <summary>New layer levels for the playing bed, from its next bar line (or beat, or at once).</summary>
        private void SetLayers(float[] levels, When when)
        {
            Bed b = current;
            if (b == null || levels == null) return;
            for (int i = 0; i < b.stemNext.Length; i++) b.stemNext[i] = i < levels.Length ? levels[i] : 0f;
            b.stemAt = TimeFor(when, 0.08);
            Log(string.Format(CultureInfo.InvariantCulture, "layers {0} in {1:0.00} s at dsp {2:0.000}, on bar {3:0.000} of {4}", Levels(b.cue, levels), b.stemAt - Dsp,
                              b.stemAt, (b.stemAt - b.start) / b.cue.BarSeconds, b.cue.name));
        }

        private static string Levels(QuestMusicCue cue, float[] levels)
        {
            var parts = new string[Mathf.Min(levels.Length, cue.stemNames.Length)];
            for (int i = 0; i < parts.Length; i++) parts[i] = cue.stemNames[i] + " " + levels[i].ToString("0.0", CultureInfo.InvariantCulture);
            return string.Join(", ", parts);
        }

        private int FreeSlot()
        {
            for (int s = 0; s < Slots; s++) if (beds[s] == null) return s;
            // all busy: the quietest fading bed gives its slot up at once
            int best = -1;
            for (int s = 0; s < Slots; s++)
                if (beds[s] != current && (best < 0 || beds[s].level < beds[best].level)) best = s;
            if (best < 0) best = 0;
            Release(best);
            return best;
        }

        private void Release(int slot)
        {
            for (int i = 0; i < MaxStems; i++)
            {
                AudioSource s = Source(slot, i);
                if (s != null) { s.Stop(); s.clip = null; }
            }
            beds[slot] = null;
        }

        private AudioSource Source(int slot, int stem)
        {
            int i = slot * MaxStems + stem;
            return i < bedSources.Length ? bedSources[i] : null;
        }

        // ---------------------------------------------------------------- one-shots

        /// <summary>Plays the one-shot 'name' at 'when' (+ delay seconds); returns the audio clock's time it ends (0 if none).</summary>
        private double PlayShot(string name, When when, float gain = 1f, double delay = 0.0)
        {
            QuestMusicCue cue = Find(name);
            if (cue == null || cue.stems.Length == 0 || cue.stems[0] == null || shotSources.Length == 0) { Log("no cue " + name); return 0.0; }
            double t = TimeFor(when, ShotLead) + delay;
            // the voice that ends first
            int v = nextShot;
            for (int i = 0; i < shotSources.Length; i++) if (shotEnd[i] < shotEnd[v]) v = i;
            nextShot = (v + 1) % shotSources.Length;
            AudioSource s = shotSources[v];
            s.Stop();
            s.clip = cue.stems[0];
            s.loop = false;
            shotGain[v] = gain * cue.gain;
            shotUnderVoice[v] = UnderVoice(name);
            s.volume = 0f;
            s.PlayScheduled(t);
            shotEnd[v] = t + cue.stems[0].length;
            lastShotEnd = Math.Max(lastShotEnd, shotEnd[v]);
            string grid = when != When.Now && current != null && !current.fading && current.cue.bpm > 0f
                ? string.Format(CultureInfo.InvariantCulture, ", on beat {0:0.000} of {1}", (t - current.start) / current.cue.BeatSeconds, current.cue.name) : "";
            Log(string.Format(CultureInfo.InvariantCulture, "shot {0} in {1:0.00} s at dsp {2:0.000} ({3}{4}{5})", name, t - Dsp, t, when, grid,
                              Math.Abs(gain - 1f) > 0.01f ? ", x" + gain.ToString("0.00", CultureInfo.InvariantCulture) : ""));
            return shotEnd[v];
        }

        /// <summary>The one-shots written to play under the Keeper's voice (the vision, his pads): the narrator's duck leaves them.</summary>
        public static bool UnderVoice(string cue) => cue == "Vision" || cue == "KeeperYard" || cue == "KeeperPad";

        /// <summary>True while a one-shot sounds.</summary>
        private bool ShotPlaying
        {
            get
            {
                double now = Dsp;
                for (int i = 0; i < shotSources.Length; i++) if (shotEnd[i] > now) return true;
                return false;
            }
        }

        // ---------------------------------------------------------------- every frame

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            double now = Dsp;
            MapUpdate(now);

            bool narr = narrating || (events != null && events.NarratorSpeaking);
            narrLevel = Ramp(narrLevel, narr ? narratorDuck : 1f, dt);
            windLevel = Ramp(windLevel, windUp ? windUpDuck : 1f, dt);
            windDrums = Ramp(windDrums, windUp && phase != "RAGE" ? windUpDrums : 1f, dt);      // RAGE's attacks come too often to step back for each
            muteLevel = Mathf.MoveTowards(muteLevel, QuestTitleAudio.MusicMuted ? 0f : 1f, dt / 0.5f);
            if (restarting) restartLevel = Mathf.MoveTowards(restartLevel, 0f, dt / 0.8f);
            float global = volume * narrLevel * windLevel * muteLevel * restartLevel;

            bool audible = false;
            for (int slot = 0; slot < Slots; slot++)
            {
                Bed b = beds[slot];
                if (b == null) continue;
                if (now >= b.fadeFrom) b.level = Mathf.MoveTowards(b.level, b.target, b.rate * dt);
                // a layer comes in quickly from just before the bar line (a frame and the mix buffer later it is up by the
                // downbeat); one that leaves fades out more slowly
                if (now >= b.stemAt - 0.12)
                {
                    Array.Copy(b.stemNext, b.stemTarget, b.stemTarget.Length);
                    b.stemAt = double.MaxValue;
                }
                for (int i = 0; i < b.stem.Length; i++)
                {
                    float up = 1f / 0.25f, down = 1f / 1.4f;
                    b.stem[i] = Mathf.MoveTowards(b.stem[i], b.stemTarget[i], (b.stemTarget[i] > b.stem[i] ? up : down) * dt);
                }
                if (b.fading && b.level <= 0.0005f && now >= b.fadeFrom)
                {
                    Release(slot);
                    continue;
                }
                for (int i = 0; i < b.stem.Length && i < MaxStems; i++)
                {
                    AudioSource s = Source(slot, i);
                    if (s == null) continue;
                    float drums = DrumStem(b.cue, i) ? windDrums : 1f;
                    float v = global * b.cue.gain * b.level * b.stem[i] * drums;
                    s.volume = v;
                    s.priority = v > 0.0005f ? 16 : 250;    // a silent layer is the first voice to go virtual
                    if (v > 0.002f && now >= b.start) audible = true;
                }
            }
            float shots = volume * muteLevel * restartLevel;     // a hit right after a wind-up is not ducked
            for (int i = 0; i < shotSources.Length; i++)
            {
                if (shotSources[i] == null) continue;
                float v = shots * shotGain[i] * (shotUnderVoice[i] ? 1f : narrLevel);
                shotSources[i].volume = v;
                if (shotEnd[i] > now && v > 0.002f) audible = true;
            }
            Playing = audible && muteLevel > 0.01f;
            if (restarting && restartLevel <= 0f)
            {
                for (int slot = 0; slot < Slots; slot++) if (beds[slot] != null) Release(slot);
                foreach (AudioSource s in shotSources) if (s != null) s.Stop();
                current = null;
                Playing = false;
                enabled = false;
            }
        }

        private float Ramp(float level, float goal, float dt)
        {
            float seconds = goal < level ? duckDownSeconds : duckUpSeconds;
            return Mathf.MoveTowards(level, goal, dt / Mathf.Max(0.05f, seconds));
        }

        /// <summary>The layers that step back further during a wind-up: the fight's drums, the young dragon's whole loop.</summary>
        private static bool DrumStem(QuestMusicCue cue, int i)
        {
            if (cue.kind == QuestMusicKind.Layers)
            {
                string n = i < cue.stemNames.Length ? cue.stemNames[i] : "";
                return n == "Drums" || n == "Dive" || n == "Rage";
            }
            return cue.name == "YoungDragon";
        }

        private void OnDestroy()
        {
            Playing = false;
            Cue = "";
            Unsubscribe();
        }
    }
}
