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
    public static class QuestSynth
    {
        private const int Rate = SynthClips.Rate;
        private const float TwoPi = Mathf.PI * 2f;
        private static readonly System.Random Rng = new System.Random(1213);

        // ---------------------------------------------------------------- ignite

        /// <summary>The lantern catches: a soft "fwoomp" of air rushing into the flame, then the first crackles.</summary>
        public static AudioClip IgniteCatch()
        {
            float[] d = SynthClips.Samples(1.3f);
            var air = new SynthClips.BandPass();
            double phase = 0, octave = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / 1.3f;
                float pitch = 46f + 70f * Mathf.Exp(-t * 14f);
                float thump = (SynthClips.Sine(ref phase, pitch) + SynthClips.Sine(ref octave, pitch * 2f) * 0.5f) * Mathf.Exp(-t * 6f);
                float rush = air.Step(SynthClips.Noise(), Mathf.Lerp(300f, 1500f, Mathf.Sqrt(k)), 0.8f) * Mathf.Exp(-t * 3.2f) * Mathf.Clamp01(t * 40f);
                d[i] = thump + rush * 0.9f;
            }
            SynthClips.Ticks(d, 0.15f, 1.2f, 18, 0.22f);
            return SynthClips.Clip("QuestIgniteCatch", d, 0.9f);
        }

        /// <summary>The fire takes hold: a roar that swells and settles into crackling.</summary>
        public static AudioClip FireSwell()
        {
            float[] d = SynthClips.Samples(2.8f);
            var roar = new SynthClips.BandPass();
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float k = i / (float)d.Length;
                low += 0.04f * (SynthClips.Noise() - low);
                // Up to the full roar after a third of the clip, then down to a quarter, and out at the end.
                float swell = Mathf.Max(Mathf.Sin(Mathf.Clamp01(k * 1.6f) * Mathf.PI), 0.25f * Mathf.Clamp01(k * 4f));
                d[i] = (low * 2.2f + roar.Step(SynthClips.Noise(), 700f, 1.1f) * 0.35f) * swell * (1f - Mathf.Clamp01((k - 0.8f) / 0.2f));
            }
            SynthClips.Ticks(d, 0.1f, 2.6f, 60, 0.3f);
            return SynthClips.Clip("QuestFireSwell", d, 0.6f);
        }

        /// <summary>A fire burning nearby: a soft roar with crackles. Loops.</summary>
        public static AudioClip FireLoop()
        {
            const float seconds = 5f, overlap = 1f;
            float[] raw = SynthClips.Samples(seconds + overlap);
            var roar = new SynthClips.BandPass();
            float low = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                low += 0.03f * (SynthClips.Noise() - low);
                float flutter = 0.7f + 0.3f * Mathf.Sin(t * 5.1f) * Mathf.Sin(t * 1.7f + 0.6f);
                raw[i] = (low * 2f + roar.Step(SynthClips.Noise(), 520f, 1.2f) * 0.2f) * flutter;
            }
            SynthClips.Ticks(raw, 0.2f, seconds, 55, 0.35f);
            return SynthClips.Clip("QuestFireLoop", Fold(raw, seconds, overlap), 0.45f, false);
        }

        // ---------------------------------------------------------------- chasm

        /// <summary>Wind moaning up from the pit: narrow noise whose pitch wanders. Loops.</summary>
        public static AudioClip PitWind()
        {
            const float seconds = 6f, overlap = 1.5f;
            float[] raw = SynthClips.Samples(seconds + overlap);
            var moan = new SynthClips.BandPass();
            var air = new SynthClips.BandPass();
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                float centre = 260f + 110f * Mathf.Sin(t * 0.7f) + 60f * Mathf.Sin(t * 1.9f + 1f);
                float gust = 0.6f + 0.4f * Mathf.Sin(t * 0.45f + 2f);
                raw[i] = (moan.Step(SynthClips.Noise(), centre, 0.3f) + air.Step(SynthClips.Noise(), 900f, 1.3f) * 0.12f) * gust;
            }
            return SynthClips.Clip("QuestPitWind", Fold(raw, seconds, overlap), 0.4f, false);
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

        /// <summary>One soft footstep on stone.</summary>
        public static AudioClip Step()
        {
            float[] d = SynthClips.Samples(0.2f);
            double phase = 0;
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                low += 0.08f * (SynthClips.Noise() - low);
                d[i] = low * 2f * Mathf.Exp(-t * 38f) + SynthClips.Sine(ref phase, 90f + 50f * Mathf.Exp(-t * 60f)) * Mathf.Exp(-t * 30f) * 0.6f
                       + SynthClips.Noise() * Mathf.Exp(-t * 400f) * 0.15f;
            }
            return SynthClips.Clip("QuestStep", d, 0.5f);
        }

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
    }
}
