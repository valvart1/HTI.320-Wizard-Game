using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>The quest's one-shot sounds (see QuestSynth for what each one is).</summary>
    public enum QuestSfx
    {
        IgniteCatch, FireSwell, WoodKnock, Zap, Shatter, Boom, CrystalRise, CrystalSpread, VictoryChord, Wrong, Step,
        // the dragon storyline, Act I (QuestSynth.Story.cs)
        FireballCharge, FireballLaunch, FireballBurst, Hiss, ShieldChime, StrikeBack, WardThud,
        Screech, DistantRoar, Wingbeat, RubbleFall, DragonThump,
        NumeralsIgnite, KeyAccept, KeyReject, CodeRight, DoorLock, DoorGrind,
        // the dragon fight, Act III (QuestSynth.Dragon.cs)
        BossRoar, WingGust, BreathIgnite, FireTurnedBack, Cough, PlatesFlare, PlatesShatter, EyeFlare, Crash, Heave, LastBreath,
        // a footstep on the plank bridge (QuestTravelFx; recorded, QuestSynth.Steps.cs)
        StepWood,
        // the title (QuestSynth.Title.cs): the rune circle's release at the start (QuestTitleFx.Burst.cs); the prologue
        // dragon's distant cry and its scream (QuestTitleFx.Prologue.cs plays them from the dragon's own source: ClipOf),
        // and the rush of its pass over the castle (a loop QuestTitleFx.Prologue.cs holds by its nearness: ClipOf)
        RuneRelease, DragonFarCry, DragonScream, DragonPassRush,
    }

    /// <summary>Sounds that last as long as something lasts (hold them every frame).</summary>
    public enum QuestLoop { Fire, PitWind, BarrierHum, CrystalTone, FireballRoar,
        BreathRoar, DiveRush,       // the dragon fight (QuestSynth.Dragon.cs)
    }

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
            clips[(int)QuestSfx.FireballCharge] = QuestSynth.FireballCharge();
            clips[(int)QuestSfx.FireballLaunch] = QuestSynth.FireballLaunch();
            clips[(int)QuestSfx.FireballBurst] = QuestSynth.FireballBurst();
            clips[(int)QuestSfx.Hiss] = QuestSynth.Hiss();
            clips[(int)QuestSfx.ShieldChime] = QuestSynth.ShieldChime();
            clips[(int)QuestSfx.StrikeBack] = QuestSynth.StrikeBack();
            clips[(int)QuestSfx.WardThud] = QuestSynth.WardThud();
            clips[(int)QuestSfx.Screech] = QuestSynth.Screech();
            clips[(int)QuestSfx.DistantRoar] = QuestSynth.DistantRoar();
            clips[(int)QuestSfx.Wingbeat] = QuestSynth.Wingbeat();
            clips[(int)QuestSfx.RubbleFall] = QuestSynth.RubbleFall();
            clips[(int)QuestSfx.DragonThump] = QuestSynth.DragonThump();
            clips[(int)QuestSfx.NumeralsIgnite] = QuestSynth.NumeralsIgnite();
            clips[(int)QuestSfx.KeyAccept] = QuestSynth.KeyAccept();
            clips[(int)QuestSfx.KeyReject] = QuestSynth.KeyReject();
            clips[(int)QuestSfx.CodeRight] = QuestSynth.CodeRight();
            clips[(int)QuestSfx.DoorLock] = QuestSynth.DoorLock();
            clips[(int)QuestSfx.DoorGrind] = QuestSynth.DoorGrind();
            clips[(int)QuestSfx.StepWood] = QuestSynth.WoodStep();      // the footsteps pick a variant (QuestSynth.Steps.cs)

            loopClips = new AudioClip[System.Enum.GetValues(typeof(QuestLoop)).Length];
            loopClips[(int)QuestLoop.Fire] = QuestSynth.FireLoop();
            loopClips[(int)QuestLoop.PitWind] = QuestSynth.PitWind();
            loopClips[(int)QuestLoop.BarrierHum] = QuestSynth.BarrierHum();
            loopClips[(int)QuestLoop.CrystalTone] = QuestSynth.CrystalTone();
            loopClips[(int)QuestLoop.FireballRoar] = QuestSynth.FireballRoar();
            QuestSynth.SynthesiseDragon(clips, loopClips);      // the dragon fight's (QuestSynth.Dragon.cs)
            // the title's (QuestSynth.Title.cs); the prologue dragon's scream and far cry are made from the fight's shriek
            // (the designed BossShriek, decompressed on load by QuestAudioImport so its samples can be read; else the roar)
            clips[(int)QuestSfx.RuneRelease] = QuestSynth.RuneRelease();
            AudioClip shriek = QuestSynth.DesignedClip("BossShriek");
            if (shriek != null && shriek.loadState != AudioDataLoadState.Loaded) shriek.LoadAudioData();
            if (shriek == null || shriek.loadState != AudioDataLoadState.Loaded) shriek = clips[(int)QuestSfx.BossRoar];
            clips[(int)QuestSfx.DragonScream] = QuestSynth.DragonScream(shriek);
            clips[(int)QuestSfx.DragonFarCry] = QuestSynth.DragonFarCry(shriek);
            clips[(int)QuestSfx.DragonPassRush] = QuestSynth.DragonPassRush();
        }

        /// <summary>
        /// The synthesised clip of a one-shot (null with -arena-mute or before the quest's audio woke), for an effect that
        /// plays it from a source of its own (the prologue dragon's voice follows the dragon).
        /// </summary>
        public static AudioClip ClipOf(QuestSfx sound) => instance != null && clips != null ? clips[(int)sound] : null;

        /// <summary>Sounds tuned to the music: played at their own pitch (the others vary by 3 % so no two sound alike).</summary>
        private static bool Tuned(QuestSfx sound) => sound == QuestSfx.RuneRelease;

        /// <summary>Plays a one-shot at a world position. pitch 1 = as synthesised; delay in seconds.</summary>
        public static void Play(QuestSfx sound, Vector3 position, float volume = 1f, float pitch = 1f, float delay = 0f)
        {
            if (instance == null) return;
            AudioClip clip = clips[(int)sound];
            // The dragons' designed (recorded) sounds where they exist; false = a wingbeat the circling dragon glides through.
            if (!QuestSynth.Designed(sound, ref clip, ref volume, ref pitch, ref delay)) return;
            // Round-robin over the pool: the oldest voice is the one most likely finished.
            AudioSource voice = instance.voices[instance.nextVoice];
            instance.nextVoice = (instance.nextVoice + 1) % instance.voices.Length;
            voice.Stop();
            voice.transform.position = position;
            voice.clip = clip;
            voice.volume = volume;
            voice.pitch = pitch * (Tuned(sound) ? 1f : Random.Range(0.97f, 1.03f));      // never twice exactly the same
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
