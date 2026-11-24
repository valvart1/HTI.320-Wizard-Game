using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The quest's own sounds, synthesised from sines and filtered noise with the arena's building blocks
    /// (SynthClips: Samples, Noise, Sine, Ticks, BandPass, Clip). No audio files. Each method returns a mono
    /// AudioClip; QuestAudio plays them. The arena's sounds stay available next to these (ArenaAudio.Play).
    /// Nothing below 80 Hz carries a sound alone: the laptop's speakers cannot play it.
    /// </summary>
    public static partial class QuestSynth
    {
        private const int Rate = SynthClips.Rate;
        private const float TwoPi = Mathf.PI * 2f;
        private static readonly System.Random Rng = new System.Random(1213);

        // ---------------------------------------------------------------- ignite and fire
        // Fire = crackle over a flame's body, both measured against a real fireplace recording (a CC0 reference,
        // measured only). The crackle: soft snaps of 1.5-8 ms at 0.5-4 kHz with no resonance (a pitched ping reads as
        // dripping water), 5-10 a second at an irregular density, sometimes in quick clusters, now and then a pop.
        // The body: a deep, warm rumble, nearly all below 500 Hz, drifting slowly by a couple of dB. Its spectrum never
        // moves: a sweeping band is what made the old fire read as wind.
        // (FireSnap, FireCrackles, TameCrackle, Whoomp and FlameRoar: the building blocks at the end.)

        /// <summary>
        /// The lantern catches: a short "whoomp" as the flame takes the wick (a puff of low noise and a dull thump,
        /// gone in a fifth of a second), then a burst of crackle that thins out, over the flame's deep body.
        /// </summary>
        public static AudioClip IgniteCatch()
        {
            const float seconds = 1.2f;
            float[] d = SynthClips.Samples(seconds);
            var rng = new System.Random(5101);
            // The burst of crackle: dense at once, thinning out over the second, two pops in it.
            FireCrackles(d, 0.02f, 1.15f, 5f, 22f, 0.7f, 1f, rng, false, t => 0.25f + 2.2f * Mathf.Exp(-t / 0.35f));
            FireSnap(d, (int)(0.05f * Rate), 1f, 0.85f, rng, false);
            FireSnap(d, (int)(0.31f * Rate), 0.75f, 0.8f, rng, false);
            TameCrackle(d, 2f);
            for (int i = 0; i < d.Length; i++) d[i] *= 0.55f;
            Whoomp(d, 0.8f, 85f, 0.07f);
            var roar = new FlameRoar();
            for (int i = 0; i < d.Length; i++)
            {
                // The flame's body: up in 50 ms, settling over the clip (FireSwell carries it on).
                float t = i / (float)Rate;
                d[i] += roar.Step() * Mathf.Clamp01(t / 0.05f) * (0.6f + 0.4f * Mathf.Exp(-t / 0.3f)) * 0.12f;
                d[i] = 0.9f * (float)System.Math.Tanh(d[i] / 0.9f);    // where the whoomp, the thump and a pop meet
            }
            return SynthClips.Clip("QuestIgniteCatch", d, 0.61f);
        }

        /// <summary>
        /// The fire takes hold (0.1 s after IgniteCatch): the flame's deep body comes up over half a second, the
        /// crackles build up to a lively spell with a few pops and settle to the steady burn the fire loop carries on.
        /// </summary>
        public static AudioClip FireSwell()
        {
            const float seconds = 2.8f;
            float[] d = SynthClips.Samples(seconds);
            // Crackle density: builds to a lively peak at about 0.9 s, then settles.
            FireCrackles(d, 0.05f, 2.7f, 4f, 16f, 0.8f, 1f, new System.Random(5203), false,
                         t => Mathf.SmoothStep(0.2f, 1.4f, t / 0.9f) - 0.55f * Mathf.SmoothStep(0f, 1f, (t - 1.2f) / 1.2f));
            TameCrackle(d, 3f);
            var roar = new FlameRoar();
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                // Up in half a second, held, down to 70 % by two seconds, out over the last half second.
                float swell = Mathf.SmoothStep(0f, 1f, t / 0.5f) * (1f - 0.3f * Mathf.SmoothStep(0f, 1f, (t - 1.1f) / 1f));
                d[i] = (float)System.Math.Tanh(d[i] + roar.Step() * swell * FlameBody) * (1f - Mathf.Clamp01((k - 0.82f) / 0.18f));
            }
            return SynthClips.Clip("QuestFireSwell", d, 0.53f);
        }

        /// <summary>
        /// A fire burning nearby (the lantern, the torches): crackles at an irregular density (5-10 heard a second),
        /// some in quick clusters, now and then a pop, a faint dust of tiny ticks, over the flame's deep body.
        /// 64 s long, so nothing in it comes round again within a minute (the bed burns through the whole of Act I; a
        /// 12 s loop came round seven times); the crackles wrap round the loop point, the body is folded. Loops.
        /// </summary>
        public static AudioClip FireLoop()
        {
            const float seconds = 64f, overlap = 1f;
            float[] d = SynthClips.Samples(seconds);
            FireCrackles(d, 0f, seconds, 2f, 10f, 0.3f, 1f, new System.Random(5309), true);
            TameCrackle(d, 3f);
            float[] raw = SynthClips.Samples(seconds + overlap);
            var roar = new FlameRoar();
            for (int i = 0; i < raw.Length; i++) raw[i] = roar.Step();
            float[] body = Fold(raw, seconds, overlap);
            // A soft ceiling where a crackle meets a peak of the body: Clip scales to the peak, so the level does not hang on that.
            for (int i = 0; i < d.Length; i++) d[i] = (float)System.Math.Tanh(d[i] + body[i] * FlameBody);
            return SynthClips.Clip("QuestFireLoop", d, 0.535f, false);
        }

        // The flame's body (FlameRoar, unit RMS) against the crackle bus (peak 1 after TameCrackle): set so that the
        // whole fire's 1-8 kHz against its 63-500 Hz sits near the measured fireplace's (ours -13.6 dB; the reference
        // fireplace -17, a crackle-heavy reference -9).
        private const float FlameBody = 0.2f;

        // ---------------------------------------------------------------- chasm

        /// <summary>
        /// The chasm's cave, near the gap (QuestLoop.PitWind keeps its old name): a deep, still hollow over a distant
        /// rumble, with drops of water falling far down in the pit, muffled and mostly heard by their echo. No wind.
        /// (CaveBed, QuestSynth.World.cs.) 16 s. Loops.
        /// </summary>
        public static AudioClip PitWind()
        {
            var pit = new CaveVoice
            {
                modes = new[] { 88f, 127f, 181f, 236f }, modeLevel = 0.55f, rumbleHz = 120f, rumbleLevel = 0.5f,
                dripLow = 380f, dripHigh = 650f, drips = 6, dripLevel = 2.2f,
                echoSeconds = 0.19f, reverbSeconds = 3.2f, wet = 0.75f, dark = 0.6f, air = 0.06f,
            };
            return SynthClips.Clip("QuestPitWind", CaveBed(16f, 6007, pit), 0.38f, false);
        }

        /// <summary>The plank lands on stone: a hollow wooden knock.</summary>
        public static AudioClip WoodKnock()
        {
            float[] d = SynthClips.Samples(0.4f);
            double a = 0, b = 0, c = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[i] = SynthClips.Sine(ref a, 142f) * Mathf.Exp(-t * 18f) + SynthClips.Sine(ref b, 318f) * 0.6f * Mathf.Exp(-t * 26f)
                       + SynthClips.Sine(ref c, 577f) * 0.3f * Mathf.Exp(-t * 40f) + SynthClips.Noise() * Mathf.Exp(-t * 220f) * 0.5f;
            }
            return SynthClips.Clip("QuestWoodKnock", d, 0.8f);
        }

        // ---------------------------------------------------------------- barrier

        /// <summary>The barrier's hum: detuned tones that beat against each other, with a slow throb. Loops seamlessly.</summary>
        public static AudioClip BarrierHum()
        {
            // 2 s loop: every frequency completes a whole number of cycles in it.
            float[] d = SynthClips.Samples(2f);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float throb = 0.82f + 0.18f * Mathf.Sin(TwoPi * 1.5f * t);
                d[i] = (Mathf.Sin(TwoPi * 82.5f * t) * 0.5f + Mathf.Sin(TwoPi * 83f * t) * 0.5f + Mathf.Sin(TwoPi * 165.5f * t) * 0.4f
                        + Mathf.Sin(TwoPi * 247.5f * t) * 0.22f + Mathf.Sin(TwoPi * 331f * t) * 0.1f) * throb;
            }
            return SynthClips.Clip("QuestBarrierHum", d, 0.5f, false);
        }

        /// <summary>The spell bites into the barrier: a bright, crackling discharge.</summary>
        public static AudioClip Zap()
        {
            float[] d = SynthClips.Samples(0.55f);
            var crackle = new SynthClips.BandPass();
            double phase = 0;
            float gate = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / 0.55f;
                if (i % 90 == 0) gate = (float)Rng.NextDouble();
                float spark = crackle.Step(SynthClips.Noise(), 4200f, 0.9f) * gate * gate * Mathf.Exp(-t * 7f);
                float chirp = SynthClips.Sine(ref phase, Mathf.Lerp(1800f, 300f, Mathf.Sqrt(k))) * Mathf.Exp(-t * 16f) * 0.5f;
                d[i] = spark + chirp;
            }
            return SynthClips.Clip("QuestZap", d, 0.7f);
        }

        /// <summary>A wall of glass breaking: a crash of noise and some forty splinters ringing at their own pitches.</summary>
        public static AudioClip Shatter()
        {
            float[] d = SynthClips.Samples(1.8f);
            var crash = new SynthClips.BandPass();
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[i] = crash.Step(SynthClips.Noise(), Mathf.Lerp(5000f, 1500f, t / 1.8f), 1.1f) * Mathf.Exp(-t * 5f) * 0.8f;
            }
            for (int n = 0; n < 40; n++)
            {
                // Most splinters ring early, a few late ones trail off.
                float at = Mathf.Pow((float)Rng.NextDouble(), 1.8f) * 1.2f;
                Bell(d, at, Mathf.Lerp(1400f, 5200f, (float)Rng.NextDouble()), Mathf.Lerp(0.1f, 0.35f, (float)Rng.NextDouble()),
                     Mathf.Lerp(14f, 30f, (float)Rng.NextDouble()), 0.25f);
            }
            return SynthClips.Clip("QuestShatter", d, 0.85f);
        }

        /// <summary>The low boom under the shatter.</summary>
        public static AudioClip Boom()
        {
            float[] d = SynthClips.Samples(2f);
            double phase = 0, octave = 0;
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                low += 0.02f * (SynthClips.Noise() - low);
                float pitch = 40f + 60f * Mathf.Exp(-t * 9f);
                d[i] = (SynthClips.Sine(ref phase, pitch) + SynthClips.Sine(ref octave, pitch * 2f) * 0.45f) * Mathf.Exp(-t * 2.6f)
                       + low * 3f * Mathf.Exp(-t * 2f) * Mathf.Clamp01(t * 30f);
            }
            return SynthClips.Clip("QuestBoom", d, 0.95f);
        }

        // ---------------------------------------------------------------- crystal

        /// <summary>Restoration: a chord that climbs an octave in five seconds, trembling faster and faster, with rising air.</summary>
        public static AudioClip CrystalRise()
        {
            const float seconds = 5.2f;
            float[] d = SynthClips.Samples(seconds);
            float[] partials = { 1f, 1.5f, 2f, 3f };
            float[] levels = { 0.5f, 0.3f, 0.25f, 0.12f };
            var phases = new double[partials.Length];
            var air = new SynthClips.BandPass();
            double tremolo = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float k = i / (float)d.Length;
                float pitch = 220f * Mathf.Pow(2f, k);
                float sum = 0f;
                for (int p = 0; p < partials.Length; p++) sum += SynthClips.Sine(ref phases[p], pitch * partials[p]) * levels[p];
                float wobble = 1f - 0.25f * (0.5f + 0.5f * SynthClips.Sine(ref tremolo, Mathf.Lerp(3f, 9f, k)));
                float shimmer = air.Step(SynthClips.Noise(), Mathf.Lerp(3000f, 6500f, k), 0.6f) * 0.2f * k;
                d[i] = (sum * wobble + shimmer) * Mathf.Pow(k, 1.5f) * (1f - Mathf.Clamp01((k - 0.96f) / 0.04f));
            }
            return SynthClips.Clip("QuestCrystalRise", d, 0.6f);
        }

        /// <summary>The light spreads through the sanctum: a run of bell notes going up.</summary>
        public static AudioClip CrystalSpread()
        {
            float[] d = SynthClips.Samples(1.9f);
            float[] scale = { 1f, 1.125f, 1.25f, 1.5f, 1.6875f, 2f, 2.25f, 2.5f };     // a major pentatonic run
            for (int n = 0; n < scale.Length; n++) Bell(d, 0.02f + n * 0.12f, 587.33f * scale[n], 0.5f, 5f, 0.9f);
            return SynthClips.Clip("QuestCrystalSpread", d, 0.6f);
        }

        /// <summary>Victory: a D major chord struck like bells over a swelling bass, with a scatter of high notes.</summary>
        public static AudioClip VictoryChord()
        {
            const float seconds = 5f;
            float[] d = SynthClips.Samples(seconds);
            float[] chord = { 146.83f, 220f, 293.66f, 369.99f, 440f, 587.33f, 880f };
            var phases = new double[chord.Length];
            // Each note's level and how much of it is left after one sample: the higher the note, the softer and shorter.
            var levels = new float[chord.Length];
            var fades = new float[chord.Length];
            for (int p = 0; p < chord.Length; p++)
            {
                levels[p] = 1f / (1f + p * 0.35f);
                fades[p] = Mathf.Exp(-(0.6f + p * 0.12f) / Rate);
            }
            double bass = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float sum = 0f;
                for (int p = 0; p < chord.Length; p++)
                {
                    sum += SynthClips.Sine(ref phases[p], chord[p]) * levels[p];
                    levels[p] *= fades[p];
                }
                float swell = SynthClips.Sine(ref bass, 110f) * Mathf.Sin(Mathf.Clamp01(t / 3f) * Mathf.PI) * 0.35f;
                d[i] = (sum * Mathf.Clamp01(t * 120f) + swell) * (1f - Mathf.Clamp01((t - seconds + 0.6f) / 0.6f));
            }
            float[] high = { 1174.66f, 1479.98f, 1760f, 2349.32f };
            for (int n = 0; n < 12; n++)
                Bell(d, 0.1f + (float)Rng.NextDouble() * 2.4f, high[Rng.Next(high.Length)], 0.12f, 6f, 0.7f);
            return SynthClips.Clip("QuestVictoryChord", d, 0.75f);
        }

        /// <summary>The restored crystal at rest: a soft, slowly breathing chord. Loops seamlessly.</summary>
        public static AudioClip CrystalTone()
        {
            // 4 s loop: every frequency is a multiple of 0.25 Hz. The two lowest tones beat once every two seconds.
            float[] d = SynthClips.Samples(4f);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float breath = 0.75f + 0.25f * Mathf.Sin(TwoPi * 0.25f * t);
                d[i] = (Mathf.Sin(TwoPi * 293.5f * t) * 0.4f + Mathf.Sin(TwoPi * 294f * t) * 0.4f + Mathf.Sin(TwoPi * 440f * t) * 0.3f
                        + Mathf.Sin(TwoPi * 587.25f * t) * 0.2f + Mathf.Sin(TwoPi * 880.5f * t) * 0.06f) * breath;
            }
            return SynthClips.Clip("QuestCrystalTone", d, 0.35f, false);
        }

        // ---------------------------------------------------------------- hints and steps

        /// <summary>"Not that spell": two soft notes going down.</summary>
        public static AudioClip Wrong()
        {
            float[] d = SynthClips.Samples(0.42f);
            double a = 0, b = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                bool second = t > 0.16f;
                float local = second ? t - 0.16f : t;
                float pitch = second ? 349.23f : 440f;
                d[i] = (SynthClips.Sine(ref a, pitch) + SynthClips.Sine(ref b, pitch * 2f) * 0.2f) * Mathf.Clamp01(local * 90f) * Mathf.Exp(-local * 11f);
            }
            return SynthClips.Clip("QuestWrong", d, 0.4f);
        }

        // (the footsteps: QuestSynth.Steps.cs)

        // ---------------------------------------------------------------- building blocks

        /// <summary>Adds one bell note to 'data': the tone with an inharmonic overtone, decaying. Times in seconds.</summary>
        private static void Bell(float[] data, float at, float pitch, float level, float decay, float seconds)
        {
            int start = (int)(at * Rate), length = (int)(seconds * Rate);
            for (int i = 0; i < length && start + i < data.Length; i++)
            {
                float t = i / (float)Rate;
                data[start + i] += (Mathf.Sin(TwoPi * pitch * t) + 0.5f * Mathf.Sin(TwoPi * pitch * 2.76f * t)) * Mathf.Exp(-t * decay)
                                   * level * Mathf.Clamp01(t * 400f);
            }
        }

        /// <summary>Makes 'seconds' of loop from 'seconds + overlap' of sound: the tail is faded over the head, so the loop point is inaudible.</summary>
        private static float[] Fold(float[] raw, float seconds, float overlap)
        {
            float[] d = SynthClips.Samples(seconds);
            int n = (int)(overlap * Rate);
            for (int i = 0; i < d.Length; i++)
            {
                d[i] = raw[i];
                if (i < n)
                {
                    float k = i / (float)n;
                    d[i] = raw[i] * k + raw[d.Length + i] * (1f - k);
                }
            }
            return d;
        }

        // ---------------------------------------------------------------- building blocks: fire

        // One snap is put together here before it is added (40 ms: the longest pop with its knock).
        private static readonly float[] SnapScratch = new float[Rate / 25];

        /// <summary>
        /// Adds one crackle of burning wood at sample 'start', peak 'level': a snap (a pocket of sap or gas bursting),
        /// noise in a short envelope with a soft 1-2 ms onset and no resonance at all, so it never rings at a pitch
        /// (pitched pings read as dripping water). Its energy sits at 0.5-4 kHz like a fireplace's crackle: a two-pole
        /// low-pass between 2.2 and 5.4 kHz (soft above 6 kHz, never harsh) and a high-pass between 250 and 600 Hz,
        /// each snap a little different. size 0..1: small snaps last 1.5 ms; big pops up to 8 ms, rougher (the burst
        /// breaks up into grains) and darker, with a dull knock of the log under them. wrap: what runs past the end goes
        /// on at the start (a loop).
        /// </summary>
        private static void FireSnap(float[] data, int start, float level, float size, System.Random rng, bool wrap)
        {
            float span = Mathf.Lerp(0.0015f, 0.008f, size) * Mathf.Lerp(0.7f, 1.3f, (float)rng.NextDouble()) * Rate;  // samples
            float attack = Mathf.Lerp(0.001f, 0.002f, (float)rng.NextDouble()) * Rate;
            float lowCut = 1f - Mathf.Exp(-TwoPi * Mathf.Lerp(4500f, 2200f, size) * Mathf.Lerp(0.8f, 1.2f, (float)rng.NextDouble()) / Rate);
            float highCut = 1f - Mathf.Exp(-TwoPi * Mathf.Lerp(600f, 250f, size) / Rate);
            float knockHz = 120f + 100f * (float)rng.NextDouble(), knock = size > 0.7f ? 0.45f * (size - 0.7f) / 0.3f : 0f;
            int length = Mathf.Min(SnapScratch.Length, (int)(attack + span * 3f + (knock > 0f ? 0.02f * Rate : 0f)));
            float low = 0f, lower = 0f, floor = 0f, grain = 1f, peak = 1e-6f;
            for (int j = 0; j < length; j++)
            {
                if (j % 13 == 0) grain = 1f - size * 0.6f * (float)rng.NextDouble();      // the big ones break up
                float rise = Mathf.Min(1f, j / attack);
                float env = rise * rise * (3f - 2f * rise) * Mathf.Exp(-Mathf.Max(0f, j - attack) / span) * grain;
                low += lowCut * ((float)(rng.NextDouble() * 2.0 - 1.0) * env - low);     // its own noise: the same every run
                lower += lowCut * (low - lower);
                floor += highCut * (lower - floor);
                SnapScratch[j] = lower - floor;
                peak = Mathf.Max(peak, Mathf.Abs(SnapScratch[j]));
            }
            for (int j = 0; j < length; j++)
            {
                int at = start + j;
                if (at >= data.Length)
                {
                    if (!wrap) break;
                    at -= data.Length;
                }
                float t = j / (float)Rate;
                float thud = knock > 0f ? Mathf.Sin(TwoPi * knockHz * t) * Mathf.Exp(-t / 0.005f) * Mathf.Min(1f, j / 40f) * knock : 0f;
                data[at] += (SnapScratch[j] / peak + thud) * level;
            }
        }

        /// <summary>
        /// Scatters crackles over t0..t1 (seconds) as a real fire does: the density wanders between calm spells
        /// ('calm' crackles a second) and lively ones ('lively'), each 0.25-1.4 s; a quarter of the crackles come as a
        /// quick cluster of 2-4 snaps within 30-80 ms; most are small; now and then ('pops' a second) a bigger pop throws
        /// a spark or three after it; a faint dust of tiny ticks fills in between. density(t) scales all of it (null: 1).
        /// Big pops peak at about 'level'. No event is a standout: the pops are only a little above the rest.
        /// </summary>
        private static void FireCrackles(float[] data, float t0, float t1, float calm, float lively, float pops, float level,
                                         System.Random rng, bool wrap, System.Func<float, float> density = null)
        {
            System.Func<float, float> scale = t => density != null ? Mathf.Max(0.02f, density(t)) : 1f;
            System.Func<float> u = () => (float)rng.NextDouble();
            // The crackles: calm and lively spells.
            bool busy = false;
            float spellEnd = t0;
            for (float t = t0; ;)
            {
                if (t >= spellEnd)
                {
                    busy = u() < (busy ? 0.35f : 0.6f);
                    spellEnd = t + Mathf.Lerp(0.25f, 1.4f, u());
                }
                t += -Mathf.Log(1f - 0.999f * u()) / ((busy ? lively : calm) * scale(t));
                if (t >= t1) break;
                float size = Mathf.Pow(u(), 1.5f) * 0.6f, gain = level * (0.2f + 0.6f * size) * Mathf.Lerp(0.6f, 1f, u());
                int at = (int)(t * Rate);
                FireSnap(data, at, gain, size, rng, wrap);
                if (u() < 0.25f)         // a cluster: the wood splits in a quick run of snaps
                {
                    int snaps = 1 + rng.Next(3);
                    float spread = Mathf.Lerp(0.03f, 0.08f, u()) / snaps;
                    for (int n = 1; n <= snaps; n++)
                        FireSnap(data, at + (int)((n - 0.3f + 0.6f * u()) * spread * Rate), gain * Mathf.Lerp(0.4f, 1f, u()),
                                 size * Mathf.Lerp(0.5f, 1f, u()), rng, wrap);
                }
            }
            // The pops, each with a few sparks after it.
            for (float t = t0; ;)
            {
                t += -Mathf.Log(1f - 0.999f * u()) / (pops * scale(t));
                if (t >= t1) break;
                int at = (int)(t * Rate);
                FireSnap(data, at, level * Mathf.Lerp(0.6f, 1f, u()), Mathf.Lerp(0.75f, 1f, u()), rng, wrap);
                for (int n = 1 + rng.Next(3); n > 0; n--)
                    FireSnap(data, at + (int)(Mathf.Lerp(0.02f, 0.3f, Mathf.Pow(u(), 1.5f)) * Rate), level * Mathf.Lerp(0.08f, 0.3f, u()),
                             0.3f * u(), rng, wrap);
            }
            // The dust: tiny ticks, about four a second.
            for (float t = t0; ;)
            {
                t += -Mathf.Log(1f - 0.999f * u()) / (4f * scale(t));
                if (t >= t1) break;
                FireSnap(data, (int)(t * Rate), level * Mathf.Lerp(0.03f, 0.08f, u()), 0f, rng, wrap);
            }
        }

        /// <summary>
        /// Tames the biggest peaks of a crackle bus, so that a pop is not all the clip's headroom and the steady
        /// crackling can be heard at a fire's level: scaled to peak 1 and shaped by tanh, a pop ends up about 'drive'
        /// times nearer the small crackles (2: 6 dB). Then a gentle one-pole roll-off above about 6 kHz takes off the
        /// edge the shaping adds (a fireplace's crackle fades above 6 kHz). Peak about 1 afterwards.
        /// </summary>
        private static void TameCrackle(float[] data, float drive)
        {
            float peak = 1e-6f;
            foreach (float x in data) peak = Mathf.Max(peak, Mathf.Abs(x));
            float norm = 1f / (float)System.Math.Tanh(drive), soft = 1f - Mathf.Exp(-TwoPi * 6000f / Rate), low = 0f;
            // (the roll-off starts from where the end leaves it, so a loop's crackles run on smoothly round the loop point)
            for (int i = Mathf.Max(0, data.Length - 64); i < data.Length; i++) low += soft * ((float)System.Math.Tanh(data[i] / peak * drive) * norm - low);
            for (int i = 0; i < data.Length; i++)
            {
                low += soft * ((float)System.Math.Tanh(data[i] / peak * drive) * norm - low);
                data[i] = low;
            }
        }

        /// <summary>
        /// Adds a flame's "whoomp" at the start of 'data': a puff of noise low-passed to about 500 Hz (little under
        /// 90 Hz) that dies away in 'decay' seconds, peak 'level', over a dull thump falling from 'pitch' + 70 Hz to
        /// 'pitch' with its octave. Short, and no rising rush of air.
        /// </summary>
        private static void Whoomp(float[] data, float level, float pitch, float decay)
        {
            int length = Mathf.Min(data.Length, (int)(decay * 6f * Rate));
            float[] puff = new float[length];
            float a = 0f, b = 0f, floor = 0f, peak = 1e-6f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)Rate;
                a += 0.07f * (SynthClips.Noise() - a);
                b += 0.07f * (a - b);
                floor += 0.013f * (b - floor);
                puff[i] = (b - floor) * Mathf.Clamp01(t / 0.006f) * Mathf.Exp(-t / decay);
                peak = Mathf.Max(peak, Mathf.Abs(puff[i]));
            }
            double thump = 0, octave = 0;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)Rate, p = pitch + 70f * Mathf.Exp(-t * 30f);
                float body = (SynthClips.Sine(ref thump, p) + SynthClips.Sine(ref octave, p * 2f) * 0.5f) * Mathf.Exp(-t / (decay * 1.3f));
                data[i] += (puff[i] / peak + body * 0.7f) * level;
            }
        }

        /// <summary>
        /// A flame's body, a sample at a time, built to a real fireplace's body measured between its crackles: a soft,
        /// deep, warm rumble of low-passed noise, nearly all of it below 500 Hz (one pole at 90 Hz and one at 150 Hz,
        /// two poles of high-pass at 55 Hz: its octaves within about 3 dB of the fireplace's from 63 Hz to 2 kHz), with
        /// no band-pass, no resonance, no pitch and no hiss. Its level drifts
        /// slowly and gently (noise smoothed to about 1 Hz: about 2 dB) with only a slight faster flutter (about
        /// 0.7 dB at 3-10 Hz), and its spectrum never moves, so nothing sweeps the way wind does. About unit RMS.
        /// </summary>
        private struct FlameRoar
        {
            private float lowA, lowB, floorA, floorB, driftA, driftB, flutterA, flutterB, flutterSlow;

            public float Step()
            {
                float n = SynthClips.Noise();
                lowA += 0.01274f * (n - lowA);                // 90 Hz
                lowB += 0.02114f * (lowA - lowB);             // 150 Hz
                floorA += 0.0078f * (lowB - floorA);          // 55 Hz
                float x = lowB - floorA;
                floorB += 0.0078f * (x - floorB);
                x -= floorB;
                driftA += 0.0001425f * (SynthClips.Noise() - driftA);    // the slow drift: noise smoothed twice at 1 Hz
                driftB += 0.0001425f * (driftA - driftB);
                flutterA += 0.001424f * (SynthClips.Noise() - flutterA);  // the slight flutter: 3-10 Hz
                flutterB += 0.001424f * (flutterA - flutterB);
                flutterSlow += 0.000427f * (flutterB - flutterSlow);
                float db = driftB * 301f * DriftDb + (flutterB - flutterSlow) * 117f * FlutterDb;
                return x * 49.8f * Mathf.Exp(db * 0.1151f);
            }

            private const float DriftDb = 1.8f, FlutterDb = 0.7f;
        }
    }
}
