using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>The quest's one-shot sounds (see QuestSynth for what each one is).</summary>
    public enum QuestSfx
    {
        IgniteCatch, FireSwell, WoodKnock, Zap, Shatter, Boom, CrystalRise, CrystalSpread, VictoryChord, Wrong, Step,
    }

    /// <summary>Sounds that last as long as something lasts (hold them every frame).</summary>
    public enum QuestLoop { Fire, PitWind, BarrierHum, CrystalTone }

    /// <summary>
    /// Plays the quest's own sounds, the same way ArenaAudio plays the arena's (which stay available:
    /// ArenaAudio.Play(Sfx.Thud, ...)). The clips are synthesised once, behind the start fade, and kept for the
    /// next restart; a small pool of AudioSources plays the one-shots, placed in the world so they pan a little.
    /// Effects call the static methods and do not care whether sound exists: -arena-mute switches it all off.
    ///   QuestAudio.Play(QuestSfx.Shatter, position);
    ///   QuestAudio.Hold(QuestLoop.BarrierHum, 0.4f);     // every frame while it should sound; fades by itself
    /// When the quest restarts, everything fades out with the picture.
    /// </summary>
    public class QuestAudio : MonoBehaviour
    {
        private static QuestAudio instance;
        // Synthesising takes a moment, and a restart reloads the scene: keep the clips for the whole run.
        private static AudioClip[] clips, loopClips;

        public AudioSource[] voices;        // one-shot pool, built by QuestFxBuilder
        public AudioSource[] loops;         // indexed by QuestLoop

        private float[] loopTarget, loopLevel;
        private int nextVoice;
        private float fadeFrom, fadeSeconds, fadeAge = -1f;

        private void Awake()
        {
            if (ArenaCommandLine.Mute)
            {
                enabled = false;
                return;
            }
            instance = this;
            if (clips == null || clips[0] == null) Synthesise();     // null again if Unity unloaded them

            loopTarget = new float[loops.Length];
            loopLevel = new float[loops.Length];
            for (int i = 0; i < loops.Length; i++)
            {
                loops[i].clip = loopClips[i];
                loops[i].loop = true;
                loops[i].volume = 0f;
            }
        }

        private void Start()
        {
            if (QuestEvents.Instance != null) QuestEvents.Instance.Restarting += OnRestarting;
        }

        private void OnDestroy()
        {
            if (QuestEvents.Instance != null) QuestEvents.Instance.Restarting -= OnRestarting;
            if (instance == this) instance = null;
        }

        private static void Synthesise()
        {
            clips = new AudioClip[System.Enum.GetValues(typeof(QuestSfx)).Length];
            clips[(int)QuestSfx.IgniteCatch] = QuestSynth.IgniteCatch();
            clips[(int)QuestSfx.FireSwell] = QuestSynth.FireSwell();
            clips[(int)QuestSfx.WoodKnock] = QuestSynth.WoodKnock();
            clips[(int)QuestSfx.Zap] = QuestSynth.Zap();
            clips[(int)QuestSfx.Shatter] = QuestSynth.Shatter();
            clips[(int)QuestSfx.Boom] = QuestSynth.Boom();
            clips[(int)QuestSfx.CrystalRise] = QuestSynth.CrystalRise();
            clips[(int)QuestSfx.CrystalSpread] = QuestSynth.CrystalSpread();
            clips[(int)QuestSfx.VictoryChord] = QuestSynth.VictoryChord();
            clips[(int)QuestSfx.Wrong] = QuestSynth.Wrong();
            clips[(int)QuestSfx.Step] = QuestSynth.Step();

            loopClips = new AudioClip[System.Enum.GetValues(typeof(QuestLoop)).Length];
            loopClips[(int)QuestLoop.Fire] = QuestSynth.FireLoop();
            loopClips[(int)QuestLoop.PitWind] = QuestSynth.PitWind();
            loopClips[(int)QuestLoop.BarrierHum] = QuestSynth.BarrierHum();
            loopClips[(int)QuestLoop.CrystalTone] = QuestSynth.CrystalTone();
        }

        /// <summary>Plays a one-shot at a world position. pitch 1 = as synthesised; delay in seconds.</summary>
        public static void Play(QuestSfx sound, Vector3 position, float volume = 1f, float pitch = 1f, float delay = 0f)
        {
            if (instance == null) return;
            // Round-robin over the pool: the oldest voice is the one most likely finished.
            AudioSource voice = instance.voices[instance.nextVoice];
            instance.nextVoice = (instance.nextVoice + 1) % instance.voices.Length;
            voice.Stop();
            voice.transform.position = position;
            voice.clip = clips[(int)sound];
            voice.volume = volume;
            voice.pitch = pitch * Random.Range(0.97f, 1.03f);      // never twice exactly the same
            if (delay > 0f) voice.PlayDelayed(delay); else voice.Play();
        }

        /// <summary>Keeps a loop audible at 'volume' while called every frame; it fades out when you stop.</summary>
        public static void Hold(QuestLoop loop, float volume, float pitch = 1f)
        {
            if (instance == null) return;
            instance.loopTarget[(int)loop] = volume;
            instance.loops[(int)loop].pitch = pitch;
        }

        // The quest starts over: every sound (the arena's too) fades out with the picture. The scene then
        // reloads and ArenaAudio sets the volume again.
        private void OnRestarting()
        {
            fadeFrom = AudioListener.volume;
            fadeSeconds = 0.8f;
            fadeAge = 0f;
        }

        private void LateUpdate()
        {
            for (int i = 0; i < loops.Length; i++)
            {
                loopLevel[i] = Mathf.MoveTowards(loopLevel[i], loopTarget[i], Time.unscaledDeltaTime * 1.5f);
                loopTarget[i] = 0f;      // must be asked for again next frame
                AudioSource loop = loops[i];
                loop.volume = loopLevel[i];
                if (loopLevel[i] > 0.001f && !loop.isPlaying) loop.Play();
                else if (loopLevel[i] <= 0.001f && loop.isPlaying) loop.Stop();
            }

            if (fadeAge >= 0f)
            {
                fadeAge += Time.unscaledDeltaTime;
                AudioListener.volume = fadeFrom * Mathf.Clamp01(1f - fadeAge / fadeSeconds);
            }
        }
    }
}
