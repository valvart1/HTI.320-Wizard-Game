using UnityEngine;

namespace WandArena
{
    /// <summary>One-shot sounds (see SynthClips for what each one is).</summary>
    public enum Sfx
    {
        Charge, BoltCast, BoltFly, BoltImpact, ShieldForm, Ting, LightningTicks, LightningCrack, Thunder, Sizzle,
        LevitateRise, LevitateDrop, Thud, Fizzle,
    }

    /// <summary>Sounds that last as long as something lasts (hold them every frame).</summary>
    public enum SfxLoop { ShieldHum, LevitatePad }

    /// <summary>
    /// Plays the arena's sounds. All clips are synthesised in Awake (behind the start fade); a small pool of
    /// AudioSources plays the one-shots, placed in the world so they pan a little. Effects call the static
    /// methods and do not care whether sound exists: -arena-mute (used by automated runs) switches it all off.
    ///   ArenaAudio.Play(Sfx.BoltImpact, position);
    ///   ArenaAudio.Hold(SfxLoop.ShieldHum, 0.5f);      // every frame while the shield is up; fades by itself
    /// </summary>
    public class ArenaAudio : MonoBehaviour
    {
        private static ArenaAudio instance;

        public AudioSource[] voices;        // one-shot pool, built by ArenaSceneBuilder
        public AudioSource[] loops;         // indexed by SfxLoop
        public AudioSource ambience;
        [Range(0f, 1f)] public float masterVolume = 0.8f;

        private AudioClip[] clips;
        private float[] loopTarget, loopLevel;
        private int nextVoice;

        private void Awake()
        {
            if (ArenaCommandLine.Mute)
            {
                AudioListener.volume = 0f;
                enabled = false;
                return;
            }
            instance = this;
            AudioListener.volume = ArenaCommandLine.Volume >= 0f ? ArenaCommandLine.Volume : masterVolume;

            clips = new AudioClip[System.Enum.GetValues(typeof(Sfx)).Length];
            clips[(int)Sfx.Charge] = SynthClips.Charge();
            clips[(int)Sfx.BoltCast] = SynthClips.BoltCast();
            clips[(int)Sfx.BoltFly] = SynthClips.BoltFly();
            clips[(int)Sfx.BoltImpact] = SynthClips.BoltImpact();
            clips[(int)Sfx.ShieldForm] = SynthClips.ShieldForm();
            clips[(int)Sfx.Ting] = SynthClips.Ting();
            clips[(int)Sfx.LightningTicks] = SynthClips.LightningTicks();
            clips[(int)Sfx.LightningCrack] = SynthClips.LightningCrack();
            clips[(int)Sfx.Thunder] = SynthClips.Thunder();
            clips[(int)Sfx.Sizzle] = SynthClips.Sizzle();
            clips[(int)Sfx.LevitateRise] = SynthClips.LevitateRise();
            clips[(int)Sfx.LevitateDrop] = SynthClips.LevitateDrop();
            clips[(int)Sfx.Thud] = SynthClips.Thud();
            clips[(int)Sfx.Fizzle] = SynthClips.Fizzle();

            loops[(int)SfxLoop.ShieldHum].clip = SynthClips.ShieldHum();
            loops[(int)SfxLoop.LevitatePad].clip = SynthClips.LevitatePad();
            loopTarget = new float[loops.Length];
            loopLevel = new float[loops.Length];
            foreach (AudioSource loop in loops)
            {
                loop.loop = true;
                loop.volume = 0f;
            }

            ambience.clip = SynthClips.Ambience();
            ambience.loop = true;
            ambience.volume = 0.5f;
            ambience.Play();
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        /// <summary>Plays a one-shot at a world position. pitch 1 = as synthesised; delay in seconds.</summary>
        public static void Play(Sfx sound, Vector3 position, float volume = 1f, float pitch = 1f, float delay = 0f)
        {
            if (instance == null) return;
            // Round-robin over the pool: the oldest voice is the one most likely finished.
            AudioSource voice = instance.voices[instance.nextVoice];
            instance.nextVoice = (instance.nextVoice + 1) % instance.voices.Length;
            voice.Stop();
            voice.transform.position = position;
            voice.clip = instance.clips[(int)sound];
            voice.volume = volume;
            voice.pitch = pitch * Random.Range(0.96f, 1.04f);     // never twice exactly the same
            if (delay > 0f) voice.PlayDelayed(delay); else voice.Play();
        }

        /// <summary>Keeps a loop audible at 'volume' while called every frame; it fades out when you stop.</summary>
        public static void Hold(SfxLoop loop, float volume, float pitch = 1f)
        {
            if (instance == null) return;
            instance.loopTarget[(int)loop] = volume;
            instance.loops[(int)loop].pitch = pitch;
        }

        private void LateUpdate()
        {
            float held = 0f;
            for (int i = 0; i < loops.Length; i++)
            {
                loopLevel[i] = Mathf.MoveTowards(loopLevel[i], loopTarget[i], Time.unscaledDeltaTime * 2.5f);
                loopTarget[i] = 0f;      // must be asked for again next frame
                AudioSource loop = loops[i];
                loop.volume = loopLevel[i];
                if (loopLevel[i] > 0.001f && !loop.isPlaying) loop.Play();
                else if (loopLevel[i] <= 0.001f && loop.isPlaying) loop.Stop();
                held = Mathf.Max(held, loopLevel[i]);
            }
            // The room's own sound steps back while a sustained spell hums.
            ambience.volume = Mathf.Lerp(0.5f, 0.2f, Mathf.Clamp01(held * 2f));
        }
    }
}
