using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The sounds of the dragon fight (Build 2, QUEST-SPEC-ACTS-2-3.md 5.0-5.4 and 8.4): the big dragon's roar
    /// (layered noise and a low growl with a pitch envelope), its wing gusts, the breath (its ignition and a roaring
    /// loop), the fire turned back into its mouth and the choking cough, the plates' violet flare and their
    /// shattering, the flare in its eyes, the crash into the gatehouse, the pinned dragon's heave and its last breath,
    /// and the rush of air in the dive. Synthesised like the others (QuestSynth.cs); no files. Nothing below 80 Hz
    /// carries a sound alone (the laptop's speakers): every low layer has its harmonics above it.
    /// Both dragons' voices, wings and fire also exist as DESIGNED sounds, made from real recordings (animal calls,
    /// fire, steam, wing flaps; CREDITS.md): WAV files in Assets/Quest/Audio/Dragon/Resources/QuestDragon/. Where a
    /// file is there it plays instead of the synthesised clip, under the same QuestSfx/QuestLoop id (Designed, below,
    /// called by QuestAudio.Play); a missing file falls back to the synthesis here, so nothing breaks.
    /// The young dragon's screeches (YoungScreech1/2, 22 Nov) are made from the big dragon's own recordings (bison
    /// bellows, grizzly roars, the alligator's hiss) pitched a few steps UP where the big dragon's go down: a smaller
    /// throat of the same kin, a hiss-snarl with growl pulses. Their old birdcall and elk-whistle layers (clean pitch
    /// lines round 0.6 and 2 kHz) made them sound like a child screaming.
    /// </summary>
    public static partial class QuestSynth
    {
        /// <summary>Fills the dragon fight's one-shots and loops (QuestAudio.Synthesise calls it once).</summary>
        public static void SynthesiseDragon(AudioClip[] clips, AudioClip[] loops)
        {
            LoadDesigned();
            loops[(int)QuestLoop.BreathRoar] = DesignedClip("BreathRoarLoop") ?? BreathRoar();
            loops[(int)QuestLoop.DiveRush] = DesignedClip("DiveRushLoop") ?? DiveRush();
            loops[(int)QuestLoop.FireballRoar] = DesignedClip("FireballRoarLoop") ?? loops[(int)QuestLoop.FireballRoar];
            clips[(int)QuestSfx.BossRoar] = BossRoar();
            clips[(int)QuestSfx.WingGust] = WingGust();
            clips[(int)QuestSfx.BreathIgnite] = BreathIgnite();
            clips[(int)QuestSfx.FireTurnedBack] = FireTurnedBack();
            clips[(int)QuestSfx.Cough] = Cough();
            clips[(int)QuestSfx.PlatesFlare] = PlatesFlare();
            clips[(int)QuestSfx.PlatesShatter] = PlatesShatter();
            clips[(int)QuestSfx.EyeFlare] = EyeFlare();
            clips[(int)QuestSfx.Crash] = Crash();
            clips[(int)QuestSfx.Heave] = Heave();
            clips[(int)QuestSfx.LastBreath] = LastBreath();
        }

        // ---------------------------------------------------------------- the designed sounds (recordings)

        /// <summary>Where the designed sounds are: Resources.Load path prefix (Assets/Quest/Audio/Dragon/Resources/QuestDragon/).</summary>
        public const string DesignedFolder = "QuestDragon/";

        /// <summary>
        /// Every designed sound by file name (without .wav). Loops end in "Loop". QuestAudioImport (Editor/Fx) gives them
        /// their import settings and checks them. To swap a sound, replace its WAV (mono 44.1 kHz, about -16 LUFS).
        /// </summary>
        public static readonly string[] DesignedNames =
        {
            "BossRoar1", "BossRoar2", "BossRoarRage", "BossSnarl", "BossShriek", "BossLand", "BossInhale",
            "BossWing1", "BossWing2", "BossWing3", "BossWing4", "BreathIgnite", "FireTurnedBack", "Cough", "EyeFlare",
            "BossCrash", "Heave", "LastBreath", "BreathRoarLoop", "DiveRushLoop",
            "YoungScreech1", "YoungScreech2", "YoungWing1", "YoungWing2", "YoungWing3", "YoungFireball", "FireballRoarLoop",
        };

        private static System.Collections.Generic.Dictionary<string, AudioClip> designed;
        private static readonly string[] Roars = { "BossRoar1", "BossRoar2" };
        private static readonly string[] BossWings = { "BossWing1", "BossWing2", "BossWing3", "BossWing4" };
        private static readonly string[] YoungWings = { "YoungWing1", "YoungWing2", "YoungWing3" };
        private static readonly string[] YoungScreeches = { "YoungScreech1", "YoungScreech2" };
        private static readonly System.Collections.Generic.Dictionary<string[], int> lastPick = new System.Collections.Generic.Dictionary<string[], int>();
        private static float lastBeatAt = -10f;
        private static int beatsInRow, glideBeats;

        /// <summary>Loads the designed sounds once (a missing file stays null: its synthesised clip plays).</summary>
        public static void LoadDesigned()
        {
            if (designed != null && (designed.Count == 0 || AnyLoaded())) return;
            designed = new System.Collections.Generic.Dictionary<string, AudioClip>();
            foreach (string name in DesignedNames)
            {
                AudioClip clip = Resources.Load<AudioClip>(DesignedFolder + name);
                if (clip != null) designed[name] = clip;
            }
        }

        // Unity may unload them with a scene (the clips array of QuestAudio has the same check).
        private static bool AnyLoaded()
        {
            foreach (AudioClip clip in designed.Values) if (clip != null) return true;
            return false;
        }

        /// <summary>A designed sound by name, or null if its file is missing.</summary>
        public static AudioClip DesignedClip(string name)
        {
            LoadDesigned();
            return designed.TryGetValue(name, out AudioClip clip) ? clip : null;
        }

        /// <summary>
        /// QuestAudio.Play asks here before it plays a one-shot: for the dragons' ids this puts in the designed clip
        /// (and its pitch: the designed sounds are made at their pitch, so the synth's pitch tweaks become small) and
        /// may change the volume and delay. False: play nothing this time (the circling wings glide through a beat).
        /// Ids without a designed sound, or whose file is missing, keep the synthesised clip as it was.
        /// The cases tell the calls apart by the pitch the callers give (QuestDragonFx.cs, QuestDragonFx.Boss.cs):
        ///  - BossRoar: 1.18 is the rage after the plates (BossRoarRage); else a roar, never the same one twice running.
        ///  - Screech below 0.8 is the big dragon: 0.5 its snarl in the armour phase, else its shriek (the dive's bank,
        ///    the rage); at 1 it is the young dragon.
        ///  - WingGust/Wingbeat at 0.93 or more are the hovering beats (every 1.2 s, the Hover clip), which become
        ///    irregular: a stroke or a glide; below that a single big stroke (touchdown, take-off, the pull-up).
        ///  - Crash at 1.3 or more is a layer of the landing (BossLand); FireballCharge below 0.85 is the big dragon's
        ///    inhale before its breath (BossInhale); the young dragon's charge keeps its synthesised sound.
        /// The voices are cut to the animation they play with (22 Nov; Dragon.clips.json): a roar, the rage, the shriek
        /// and the young dragon's screech start at the Roar clip's roarFrom (the lunge), hold while the jaw is open (to
        /// roarTo) and fall as it closes; the snarl fits the armour phase's snap; LastBreath follows the Death clip from
        /// its first frame (a choked cry as the portcullis lands, two groans with the heaves, the last breath out).
        /// With -quest-record each voice is logged ("[Quest] dragon voice ..."), so a recording shows when it started.
        /// </summary>
        public static bool Designed(QuestSfx sound, ref AudioClip clip, ref float volume, ref float pitch, ref float delay)
        {
            // the footsteps: a variant, synthesised or recorded (QuestSynth.Steps.cs)
            if (sound == QuestSfx.Step || sound == QuestSfx.StepWood)
            {
                FootstepClip(sound == QuestSfx.StepWood, ref clip, ref pitch);
                return true;
            }
            LoadDesigned();
            bool play = designed.Count == 0 || Pick(sound, ref clip, ref volume, ref pitch, ref delay);
            if (play && LogVoices) LogVoice(sound, clip, pitch, delay);
            return play;
        }

        // The designed clip for 'sound' (Designed's rules); false: play nothing this time.
        private static bool Pick(QuestSfx sound, ref AudioClip clip, ref float volume, ref float pitch, ref float delay)
        {
            switch (sound)
            {
                case QuestSfx.BossRoar:
                    if (pitch >= 1.12f) return Use("BossRoarRage", ref clip, ref pitch, 1f);
                    return UseAny(Roars, ref clip, ref pitch, 1f + (pitch - 1f) * 0.5f);
                case QuestSfx.Screech:
                    if (pitch < 0.8f) return Use(pitch <= 0.52f ? "BossSnarl" : "BossShriek", ref clip, ref pitch, 1f + (pitch - 0.55f) * 0.4f);
                    return UseAny(YoungScreeches, ref clip, ref pitch, pitch);
                case QuestSfx.WingGust:
                    return Wings(BossWings, ref clip, ref volume, ref pitch, ref delay);
                case QuestSfx.Wingbeat:
                    return Wings(YoungWings, ref clip, ref volume, ref pitch, ref delay);
                case QuestSfx.Crash:
                    if (pitch < 1.3f) return Use("BossCrash", ref clip, ref pitch, 1f);
                    if (DesignedClip("BossLand") != null) volume = Mathf.Clamp01(volume * 2.2f);     // the landing's layer at 0.45: the file has its own level
                    return Use("BossLand", ref clip, ref pitch, 1f);
                case QuestSfx.FireballCharge:
                    return pitch < 0.85f ? Use("BossInhale", ref clip, ref pitch, 1f) : true;
                case QuestSfx.BreathIgnite: return Use("BreathIgnite", ref clip, ref pitch, 1f);
                case QuestSfx.FireTurnedBack: return Use("FireTurnedBack", ref clip, ref pitch, 1f);
                case QuestSfx.Cough: return Use("Cough", ref clip, ref pitch, pitch < 0.88f ? 0.94f : 1f);
                case QuestSfx.EyeFlare: return Use("EyeFlare", ref clip, ref pitch, 1f);
                case QuestSfx.Heave: return Use("Heave", ref clip, ref pitch, 1f);
                case QuestSfx.LastBreath: return Use("LastBreath", ref clip, ref pitch, 1f);
                case QuestSfx.FireballLaunch: return Use("YoungFireball", ref clip, ref pitch, pitch);
            }
            return true;
        }

        /// <summary>
        /// Seconds into the heave's sound where its growl breaks and falls (the designed Heave.wav: it swells to 1.6 s,
        /// holds, falls from 2.2 s; the synthesised Heave from 1.65 s): QuestDragonFx.Boss.cs lines this up with the
        /// Downed clip's sag.
        /// </summary>
        public static float HeaveFallsAt => DesignedClip("Heave") != null ? 2.2f : 1.65f;

        /// <summary>The dragons' voices are logged when the run records itself (-quest-record): a video's events then show each one.</summary>
        public static readonly bool LogVoices = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-quest-record") >= 0;

        private static void LogVoice(QuestSfx sound, AudioClip clip, float pitch, float delay)
        {
            if (sound != QuestSfx.BossRoar && sound != QuestSfx.Screech && sound != QuestSfx.LastBreath && sound != QuestSfx.Heave &&
                sound != QuestSfx.Cough && sound != QuestSfx.EyeFlare && sound != QuestSfx.DistantRoar) return;
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[Quest] dragon voice {0} ({1}, pitch {2:0.00}, in {3:0.00} s)",
                                    clip != null ? clip.name : sound.ToString(), sound, pitch, delay));
        }

        private static bool Use(string name, ref AudioClip clip, ref float pitch, float newPitch)
        {
            if (designed.TryGetValue(name, out AudioClip d) && d != null)
            {
                clip = d;
                pitch = newPitch;
            }
            return true;
        }

        // One of 'names' at random, never the one picked last time.
        private static bool UseAny(string[] names, ref AudioClip clip, ref float pitch, float newPitch)
        {
            int i = Random.Range(0, names.Length);
            if (lastPick.TryGetValue(names, out int last) && i == last) i = (i + 1) % names.Length;
            lastPick[names] = i;
            return Use(names[i], ref clip, ref pitch, newPitch);
        }

        /// <summary>
        /// The wings. A single big stroke (pitch below 0.93) always sounds. The hovering beats come from the Hover clip
        /// every 1.2 s, as regular as a fan: here each is a different flap, a little early or late, harder or softer,
        /// and after two to four strokes the wings are held out in a glide for a beat or two (nothing plays). The
        /// young dragon's wings (Wingbeat) follow the same rules with their own, lighter flaps.
        /// </summary>
        private static bool Wings(string[] names, ref AudioClip clip, ref float volume, ref float pitch, ref float delay)
        {
            float now = Time.unscaledTime;
            bool hover = pitch >= 0.93f;
            bool flying = now - lastBeatAt < 1.8f;
            lastBeatAt = now;
            if (hover)
            {
                if (!flying) { beatsInRow = 0; glideBeats = 0; }
                if (glideBeats > 0) { glideBeats--; return false; }
                if (beatsInRow >= 2 && Random.value < 0.2f + 0.2f * (beatsInRow - 2))
                {
                    beatsInRow = 0;
                    glideBeats = Random.value < 0.5f ? 1 : 0;       // this beat and maybe the next
                    return false;
                }
                beatsInRow++;
                // Harder or softer, and up to 4 dB above the caller's volume: far up over the yard the beats are
                // quiet (0.45 and more), and under them is only the yard's steady wind.
                volume = Mathf.Min(1f, volume * Random.Range(1.1f, 1.6f));
                delay += Random.Range(0f, 0.15f);
            }
            UseAny(names, ref clip, ref pitch, hover ? Random.Range(0.93f, 1.06f) : Random.Range(0.92f, 0.97f));
            return true;
        }

        // ---------------------------------------------------------------- the roar and the wings

        /// <summary>
        /// The big dragon's roar (3.2 s): a growling saw voice whose pitch climbs and falls, through two moving
        /// throat formants, a rasp of noise beaten at 30 Hz, and a low body with its octave above it.
        /// </summary>
        public static AudioClip BossRoar()
        {
            const float seconds = 3.2f;
            float[] d = SynthClips.Samples(seconds);
            var f1 = new SynthClips.BandPass();
            var f2 = new SynthClips.BandPass();
            var rasp = new SynthClips.BandPass();
            double voice = 0, body = 0, octave = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                float arc = Mathf.Sin(Mathf.Clamp01(k * 1.15f) * Mathf.PI);
                float pitch = 78f + 62f * arc + 6f * Mathf.Sin(t * 23f) + 3f * Mathf.Sin(t * 57f);
                float saw = (float)(voice / System.Math.PI - 1.0);
                SynthClips.Sine(ref voice, pitch);
                float source = saw * 0.8f + SynthClips.Noise() * 0.45f;
                float throat = f1.Step(source, Mathf.Lerp(380f, 720f, arc), 0.9f) + f2.Step(source, Mathf.Lerp(1050f, 1700f, arc), 1.3f) * 0.55f;
                float beat = 0.55f + 0.45f * Mathf.Sin(t * TwoPi * 30f);
                float grit = rasp.Step(SynthClips.Noise(), 1400f + 500f * arc, 0.8f) * beat * 0.5f;
                float low = (SynthClips.Sine(ref body, pitch * 0.5f + 20f) * 0.6f + SynthClips.Sine(ref octave, pitch + 40f) * 0.5f) * arc;
                float shape = Mathf.Clamp01(t * 5f) * (1f - Mathf.Clamp01((k - 0.7f) / 0.3f));
                d[i] = (throat * 1.2f + grit + low * 0.7f) * shape;
            }
            return SynthClips.Clip("QuestBossRoar", d, 0.95f);
        }

        /// <summary>One beat of the big wings (0.9 s): a heavy whump of air with a low thump in it.</summary>
        public static AudioClip WingGust()
        {
            const float seconds = 0.9f;
            float[] d = SynthClips.Samples(seconds);
            var air = new SynthClips.BandPass();
            double thump = 0, harm = 0;
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                low += 0.035f * (SynthClips.Noise() - low);
                float swell = Mathf.Sin(Mathf.Clamp01(k * 1.3f) * Mathf.PI);
                float boom = (SynthClips.Sine(ref thump, 92f - 20f * k) + SynthClips.Sine(ref harm, 184f - 40f * k) * 0.5f) * Mathf.Exp(-t * 7f) * Mathf.Clamp01(t * 30f);
                d[i] = (air.Step(SynthClips.Noise(), 260f + 120f * swell, 0.9f) * 0.9f + low * 2.2f) * swell * swell + boom * 0.6f;
            }
            SynthClips.Ticks(d, 0.2f, 0.6f, 5, 0.1f);
            return SynthClips.Clip("QuestWingGust", d, 0.8f);
        }

        // ---------------------------------------------------------------- the breath

        /// <summary>The breath bursts from the jaws (1.1 s): a deep "whoom" of fire sweeping down, with a thump.</summary>
        public static AudioClip BreathIgnite()
        {
            const float seconds = 1.1f;
            float[] d = SynthClips.Samples(seconds);
            var rush = new SynthClips.BandPass();
            double thump = 0, harm = 0;
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                low += 0.05f * (SynthClips.Noise() - low);
                float body = (SynthClips.Sine(ref thump, 70f + 120f * Mathf.Exp(-t * 10f)) + SynthClips.Sine(ref harm, 150f + 200f * Mathf.Exp(-t * 10f)) * 0.5f) * Mathf.Exp(-t * 5f);
                float air = rush.Step(SynthClips.Noise(), Mathf.Lerp(3200f, 600f, Mathf.Sqrt(k)), 0.85f) * Mathf.Exp(-t * 2.5f) * Mathf.Clamp01(t * 50f);
                d[i] = body * 0.8f + air * 1.1f + low * 1.6f * Mathf.Exp(-t * 3f);
            }
            SynthClips.Ticks(d, 0.05f, 1.0f, 30, 0.22f);
            return SynthClips.Clip("QuestBreathIgnite", d, 0.9f);
        }

        /// <summary>The stream of fire: a roaring jet with a churning middle and a hiss on top. Loops.</summary>
        public static AudioClip BreathRoar()
        {
            const float seconds = 3f, overlap = 1f;     // whole seconds: Fold needs the two lengths to add up exactly
            float[] raw = SynthClips.Samples(seconds + overlap);
            var roar = new SynthClips.BandPass();
            var churn = new SynthClips.BandPass();
            var hiss = new SynthClips.BandPass();
            float low = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                low += 0.07f * (SynthClips.Noise() - low);
                float flutter = 0.75f + 0.25f * Mathf.Sin(t * 13.1f) * Mathf.Sin(t * 3.3f + 0.4f);
                raw[i] = (low * 2.6f + roar.Step(SynthClips.Noise(), 360f + 80f * Mathf.Sin(t * 2.9f), 1.1f) * 0.7f
                          + churn.Step(SynthClips.Noise(), 900f, 0.9f) * 0.3f + hiss.Step(SynthClips.Noise(), 2600f, 0.7f) * 0.12f) * flutter;
            }
            SynthClips.Ticks(raw, 0.05f, seconds + overlap - 0.05f, 90, 0.3f);
            return SynthClips.Clip("QuestBreathRoar", Fold(raw, seconds, overlap), 0.6f, false);
        }

        /// <summary>
        /// The fire turned back (1.4 s): the roar sucked back in, rising like a reversed rush of air, and swallowed
        /// with a muffled boom inside the dragon. Nothing in it is gold or low like the ward's thud.
        /// </summary>
        public static AudioClip FireTurnedBack()
        {
            const float seconds = 1.4f;
            float[] d = SynthClips.Samples(seconds);
            var rush = new SynthClips.BandPass();
            double boom = 0, harm = 0, ring = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                float inward = Mathf.Clamp01(t / 0.8f);
                float air = rush.Step(SynthClips.Noise(), Mathf.Lerp(500f, 3000f, inward * inward), 0.75f) * inward * inward * (t < 0.82f ? 1f : Mathf.Exp(-(t - 0.82f) * 30f));
                float hit = t > 0.8f ? (SynthClips.Sine(ref boom, 95f) + SynthClips.Sine(ref harm, 190f) * 0.6f) * Mathf.Exp(-(t - 0.8f) * 6f) : 0f;
                float shine = SynthClips.Sine(ref ring, 1320f) * 0.12f * inward * (t < 0.82f ? 1f : Mathf.Exp(-(t - 0.82f) * 12f));
                d[i] = air * 1.2f + hit * 0.9f + shine;
            }
            SynthClips.Ticks(d, 0.8f, 1.3f, 16, 0.2f);
            return SynthClips.Clip("QuestFireTurnedBack", d, 0.9f);
        }

        /// <summary>The dragon chokes on its own fire (1.1 s): two rough barks of smoke through a growling throat.</summary>
        public static AudioClip Cough()
        {
            const float seconds = 1.1f;
            float[] d = SynthClips.Samples(seconds);
            var throat = new SynthClips.BandPass();
            var rasp = new SynthClips.BandPass();
            double voice = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float bark = Mathf.Exp(-t * 9f) * Mathf.Clamp01(t * 60f) + 0.75f * Mathf.Exp(-Mathf.Max(0f, t - 0.38f) * 8f) * (t > 0.38f ? Mathf.Clamp01((t - 0.38f) * 60f) : 0f);
                float saw = (float)(voice / System.Math.PI - 1.0);
                SynthClips.Sine(ref voice, 110f + 25f * Mathf.Sin(t * 17f));
                float source = saw * 0.5f + SynthClips.Noise() * 0.8f;
                d[i] = (throat.Step(source, 420f, 1.0f) * 1.3f + rasp.Step(SynthClips.Noise(), 1700f, 0.8f) * 0.35f) * bark;
            }
            SynthClips.Ticks(d, 0.05f, 1.0f, 18, 0.15f);
            return SynthClips.Clip("QuestCough", d, 0.8f);
        }

        // ---------------------------------------------------------------- the plates

        /// <summary>The plates flare violet (1.2 s): a glassy chord swelling with a tremolo and a shimmer on top.</summary>
        public static AudioClip PlatesFlare()
        {
            const float seconds = 1.2f;
            float[] d = SynthClips.Samples(seconds);
            float[] partials = { 466f, 698f, 932f, 1397f, 1864f };
            var phases = new double[partials.Length];
            var shimmer = new SynthClips.BandPass();
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                float swell = Mathf.Sin(Mathf.Clamp01(k * 1.4f) * Mathf.PI * 0.5f) * (1f - Mathf.Clamp01((k - 0.6f) / 0.4f));
                float sum = 0f;
                for (int p = 0; p < partials.Length; p++) sum += SynthClips.Sine(ref phases[p], partials[p] * (1f + 0.004f * p * Mathf.Sin(t * 5f))) / (1f + p * 0.6f);
                float trem = 0.7f + 0.3f * Mathf.Sin(t * TwoPi * 7f);
                d[i] = (sum * trem + shimmer.Step(SynthClips.Noise(), 5200f, 0.5f) * 0.25f) * swell;
            }
            return SynthClips.Clip("QuestPlatesFlare", d, 0.6f);
        }

        /// <summary>
        /// The plates shatter (1.8 s): a crack, a crash of obsidian breaking into many glassy pieces, tinkling
        /// shards that fall, and a dull thud under it.
        /// </summary>
        public static AudioClip PlatesShatter()
        {
            const float seconds = 1.8f;
            float[] d = SynthClips.Samples(seconds);
            var glass = new SynthClips.BandPass();
            var crack = new SynthClips.BandPass();
            double thud = 0, harm = 0;
            float[] tinkles = { 2349f, 2793f, 3136f, 3729f, 4186f };
            var tph = new double[tinkles.Length];
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float snap = crack.Step(SynthClips.Noise(), 2600f, 0.6f) * Mathf.Exp(-t * 28f) * 1.6f;
                float crash = glass.Step(SynthClips.Noise(), 4200f + 1200f * Mathf.Sin(t * 31f), 0.5f) * Mathf.Exp(-t * 3.2f) * Mathf.Clamp01(t * 80f);
                float low = (SynthClips.Sine(ref thud, 100f) + SynthClips.Sine(ref harm, 200f) * 0.5f) * Mathf.Exp(-t * 9f);
                float ring = 0f;
                for (int p = 0; p < tinkles.Length; p++) ring += SynthClips.Sine(ref tph[p], tinkles[p]) * Mathf.Exp(-Mathf.Abs(t - 0.1f - p * 0.17f) * 14f);
                d[i] = snap + crash * 0.8f + low * 0.7f + ring * 0.12f;
            }
            SynthClips.Ticks(d, 0.05f, 1.6f, 70, 0.3f);
            return SynthClips.Clip("QuestPlatesShatter", d, 0.9f);
        }

        // ---------------------------------------------------------------- the dive and the crash

        /// <summary>The flare in its eyes (1.0 s): a searing hiss of light and a pained shriek.</summary>
        public static AudioClip EyeFlare()
        {
            const float seconds = 1.0f;
            float[] d = SynthClips.Samples(seconds);
            var sizzle = new SynthClips.BandPass();
            var f1 = new SynthClips.BandPass();
            var f2 = new SynthClips.BandPass();
            double phase = 0, flash = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                float burn = sizzle.Step(SynthClips.Noise(), 4500f, 0.6f) * Mathf.Exp(-t * 5f) * Mathf.Clamp01(t * 90f);
                float pitch = 340f + 260f * Mathf.Sin(Mathf.Clamp01(k * 1.6f) * Mathf.PI * 0.7f) + 25f * Mathf.Sin(t * 47f);
                float saw = (float)(phase / System.Math.PI - 1.0);
                SynthClips.Sine(ref phase, pitch);
                float source = saw * 0.7f + SynthClips.Noise() * 0.4f;
                float shriek = (f1.Step(source, 1300f, 1.4f) + f2.Step(source, 2900f, 2f) * 0.6f) * Mathf.Clamp01((t - 0.08f) * 10f) * (1f - Mathf.Clamp01((k - 0.5f) / 0.5f));
                float pop = SynthClips.Sine(ref flash, 880f) * Mathf.Exp(-t * 30f);
                d[i] = burn * 0.9f + shriek * 0.8f + pop * 0.4f;
            }
            return SynthClips.Clip("QuestEyeFlare", d, 0.85f);
        }

        /// <summary>
        /// The crash into the gatehouse (2.6 s): a huge impact (a falling low boom with its harmonics), stone
        /// cracking, and a cascade of rubble that runs on and thins out.
        /// </summary>
        public static AudioClip Crash()
        {
            const float seconds = 2.6f;
            float[] d = SynthClips.Samples(seconds);
            var blast = new SynthClips.BandPass();
            var rubble = new SynthClips.BandPass();
            double b1 = 0, b2 = 0, b3 = 0;
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                low += 0.04f * (SynthClips.Noise() - low);
                float pitch = 62f + 40f * Mathf.Exp(-t * 6f);
                float boom = (SynthClips.Sine(ref b1, pitch) * 0.6f + SynthClips.Sine(ref b2, pitch * 2f) * 0.7f + SynthClips.Sine(ref b3, pitch * 3f) * 0.35f) * Mathf.Exp(-t * 2.4f);
                float hit = blast.Step(SynthClips.Noise(), 700f, 1.1f) * Mathf.Exp(-t * 7f) * Mathf.Clamp01(t * 200f);
                float fall = rubble.Step(SynthClips.Noise(), 900f + 300f * Mathf.Sin(t * 9f), 0.9f) * Mathf.Clamp01((t - 0.15f) * 4f) * (1f - k) * 0.45f;
                d[i] = boom * 1.1f + hit * 1.3f + fall + low * 1.8f * Mathf.Exp(-t * 1.5f);
            }
            SynthClips.Ticks(d, 0.02f, 0.4f, 40, 0.5f);
            SynthClips.Ticks(d, 0.3f, 2.4f, 90, 0.3f);
            return SynthClips.Clip("QuestCrash", d, 1f);
        }

        /// <summary>A rush of air that rises with the dive (pitch it up as it comes). Loops.</summary>
        public static AudioClip DiveRush()
        {
            const float seconds = 3f, overlap = 1f;
            float[] raw = SynthClips.Samples(seconds + overlap);
            var wind = new SynthClips.BandPass();
            var whistle = new SynthClips.BandPass();
            float low = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                low += 0.03f * (SynthClips.Noise() - low);
                float gust = 0.7f + 0.3f * Mathf.Sin(t * 4.1f) * Mathf.Sin(t * 1.3f + 0.8f);
                raw[i] = (wind.Step(SynthClips.Noise(), 650f + 150f * Mathf.Sin(t * 1.7f), 0.55f) + whistle.Step(SynthClips.Noise(), 1900f, 0.35f) * 0.18f + low * 2f) * gust;
            }
            return SynthClips.Clip("QuestDiveRush", Fold(raw, seconds, overlap), 0.55f, false);
        }

        // ---------------------------------------------------------------- the pinned dragon and its death

        /// <summary>The pinned dragon strains to rise (1.8 s): a low growl rising and tightening, breath through the teeth.</summary>
        public static AudioClip Heave()
        {
            const float seconds = 1.8f;
            float[] d = SynthClips.Samples(seconds);
            var throat = new SynthClips.BandPass();
            var breath = new SynthClips.BandPass();
            double voice = 0, octave = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                float rise = k * k;
                float pitch = 88f + 50f * rise + 4f * Mathf.Sin(t * 29f);
                float saw = (float)(voice / System.Math.PI - 1.0);
                SynthClips.Sine(ref voice, pitch);
                float growl = throat.Step(saw * 0.7f + SynthClips.Noise() * 0.4f, 480f + 200f * rise, 1.0f) + SynthClips.Sine(ref octave, pitch * 2f) * 0.2f;
                float air = breath.Step(SynthClips.Noise(), 1500f, 0.8f) * 0.25f;
                d[i] = (growl * 1.2f + air) * (0.25f + rise) * Mathf.Clamp01(t * 6f) * (1f - Mathf.Clamp01((k - 0.92f) / 0.08f));
            }
            return SynthClips.Clip("QuestHeave", d, 0.75f);
        }

        /// <summary>
        /// Its death (3.8 s, played from the Death clip's first frame like the designed LastBreath): a choked bark as the
        /// portcullis lands, two weaker groans with its last heaves (0.6 and 1.1 s), quiet as the head drops, then
        /// from 2.35 s the long rattling exhale that sinks and thins, the embers ticking out.
        /// </summary>
        public static AudioClip LastBreath()
        {
            const float seconds = 3.8f, outFrom = 2.35f, outFor = 1.4f;
            float[] d = SynthClips.Samples(seconds);
            var breath = new SynthClips.BandPass();
            var throat = new SynthClips.BandPass();
            var bark = new SynthClips.BandPass();
            double voice = 0, low = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                // the blow and the two heaves: rough barks through a growling throat, each weaker
                float hit = Mathf.Exp(-t * 6f) * Mathf.Clamp01(t * 60f)
                            + 0.45f * Pulse(t, 0.6f, 7f) + 0.25f * Pulse(t, 1.1f, 7f);
                float saw = (float)(low / System.Math.PI - 1.0);
                SynthClips.Sine(ref low, 100f + 20f * Mathf.Sin(t * 17f) - 15f * t);
                float cry = bark.Step(saw * 0.5f + SynthClips.Noise() * 0.7f, 450f, 1.0f) * hit;
                // the last breath out
                float k = Mathf.Clamp01((t - outFrom) / outFor);
                float fade = t < outFrom ? 0f : (1f - k) * (1f - k) * Mathf.Clamp01((t - outFrom) * 6f);
                float rattle = 0.6f + 0.4f * Mathf.Sin(t * TwoPi * Mathf.Lerp(19f, 9f, k));
                float saw2 = (float)(voice / System.Math.PI - 1.0);
                SynthClips.Sine(ref voice, Mathf.Lerp(105f, 82f, k));
                float growl = throat.Step(saw2 * 0.5f + SynthClips.Noise() * 0.5f, Mathf.Lerp(520f, 300f, k), 1.0f) * rattle;
                float air = breath.Step(SynthClips.Noise(), Mathf.Lerp(900f, 380f, k), 0.9f);
                d[i] = cry * 1.1f + (growl * 0.9f + air * 0.8f) * fade;
            }
            SynthClips.Ticks(d, outFrom, seconds - 0.1f, 18, 0.12f);
            return SynthClips.Clip("QuestLastBreath", d, 0.7f);
        }

        // A bark's envelope: up at 'at' in 15 ms, then dying away at 'decay'.
        private static float Pulse(float t, float at, float decay)
        {
            return t < at ? 0f : Mathf.Clamp01((t - at) * 66f) * Mathf.Exp(-(t - at) * decay);
        }
    }
}
