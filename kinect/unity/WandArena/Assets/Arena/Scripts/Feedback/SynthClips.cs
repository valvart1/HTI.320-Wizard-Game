using System;
using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// Every sound of the arena, synthesised at start-up from sine sweeps and filtered noise (no audio
    /// files in the project). Each method returns a mono AudioClip; ArenaAudio plays them.
    /// The building blocks are at the bottom: Sweep (a sine whose pitch glides), a band-pass filter for
    /// noise, exponential decays and a normaliser that also removes clicks at the ends. They are public so
    /// that other scenes (the Wizard Quest's QuestSynth) can make their own sounds the same way.
    /// </summary>
    public static class SynthClips
    {
        public const int Rate = 44100;
        private const float TwoPi = Mathf.PI * 2f;
        private static readonly System.Random Rng = new System.Random(4711);

        // ---------------------------------------------------------------- wand

        /// <summary>A rising, airy inhale with a hum that pitches up (a gesture is being drawn).</summary>
        public static AudioClip Charge()
        {
            float[] d = Samples(1.0f);
            var filter = new BandPass();
            double phase = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / 1.0f;
                float air = filter.Step(Noise(), Mathf.Lerp(400f, 2600f, k * k), 0.5f) * 0.6f;
                float hum = Sine(ref phase, Mathf.Lerp(180f, 520f, k)) * 0.25f;
                d[i] = (air + hum) * Mathf.SmoothStep(0f, 1f, k * 1.5f) * (1f - Mathf.Clamp01((k - 0.85f) / 0.15f));
            }
            return Clip("Charge", d, 0.5f);
        }

        // ---------------------------------------------------------------- bolt

        /// <summary>"Thwip": a short falling chirp with a puff of noise.</summary>
        public static AudioClip BoltCast()
        {
            float[] d = Samples(0.3f);
            var filter = new BandPass();
            double phase = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Exp(-t * 16f);
                d[i] = filter.Step(Noise(), Mathf.Lerp(3200f, 500f, t / 0.3f), 0.7f) * env + Sine(ref phase, Mathf.Lerp(900f, 220f, t / 0.3f)) * env * 0.5f;
            }
            return Clip("BoltCast", d, 0.8f);
        }

        /// <summary>The fire ball passing: a whoosh that swells and falls.</summary>
        public static AudioClip BoltFly()
        {
            float[] d = Samples(0.55f);
            var filter = new BandPass();
            for (int i = 0; i < d.Length; i++)
            {
                float k = i / (float)d.Length;
                float bell = Mathf.Sin(k * Mathf.PI);
                d[i] = filter.Step(Noise(), Mathf.Lerp(1400f, 350f, k), 0.35f) * bell * bell;
            }
            return Clip("BoltFly", d, 0.55f);
        }

        /// <summary>Impact: a low thump, a crack on top, debris ticking away.</summary>
        public static AudioClip BoltImpact()
        {
            float[] d = Samples(1.0f);
            double phase = 0;
            var high = new BandPass();
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float thump = Sine(ref phase, 38f + 80f * Mathf.Exp(-t * 18f)) * Mathf.Exp(-t * 7f);
                float crack = high.Step(Noise(), 2600f, 0.9f) * Mathf.Exp(-t * 45f) * 0.8f;
                d[i] = thump + crack;
            }
            Ticks(d, 0.12f, 0.8f, 14, 0.25f);
            return Clip("BoltImpact", d, 0.95f);
        }

        // ---------------------------------------------------------------- shield

        /// <summary>A crystalline "shing" over a bass swell.</summary>
        public static AudioClip ShieldForm()
        {
            float[] d = Samples(1.6f);
            float[] partials = { 1f, 1.5f, 2.01f, 2.76f, 3.4f };
            var phases = new double[partials.Length];
            double bass = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float sum = 0f;
                for (int p = 0; p < partials.Length; p++)
                    sum += Sine(ref phases[p], 880f * partials[p]) * Mathf.Exp(-t * (2.2f + p * 0.9f)) / (1f + p);
                float swell = Sine(ref bass, Mathf.Lerp(55f, 82f, t / 1.6f)) * Mathf.Sin(Mathf.Clamp01(t / 1.6f) * Mathf.PI) * 0.7f;
                d[i] = sum * Mathf.Clamp01(t * 200f) * 0.6f + swell;
            }
            return Clip("ShieldForm", d, 0.7f);
        }

        /// <summary>The dome's hum: three slightly detuned tones that beat against each other. Loops seamlessly.</summary>
        public static AudioClip ShieldHum()
        {
            // 2 s loop: every frequency completes a whole number of cycles in it.
            float[] d = Samples(2f);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[i] = Mathf.Sin(TwoPi * 110f * t) * 0.5f + Mathf.Sin(TwoPi * 110.5f * t) * 0.5f + Mathf.Sin(TwoPi * 165.5f * t) * 0.3f
                       + Mathf.Sin(TwoPi * 331f * t) * 0.08f;
            }
            return Clip("ShieldHum", d, 0.5f, false);
        }

        /// <summary>A glass "ting" (something touches the shield).</summary>
        public static AudioClip Ting()
        {
            float[] d = Samples(0.6f);
            double a = 0, b = 0, c = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[i] = (Sine(ref a, 1760f) + Sine(ref b, 2637f) * 0.5f + Sine(ref c, 3560f) * 0.3f) * Mathf.Exp(-t * 9f);
            }
            return Clip("Ting", d, 0.5f);
        }

        // ---------------------------------------------------------------- lightning

        /// <summary>Static building up: ticks that come faster and faster.</summary>
        public static AudioClip LightningTicks()
        {
            float[] d = Samples(0.2f);
            for (int n = 0; n < 16; n++)
            {
                float k = n / 15f;
                int at = (int)(Mathf.Sqrt(k) * (d.Length - 200));
                for (int i = 0; i < 90 && at + i < d.Length; i++) d[at + i] += Noise() * Mathf.Exp(-i / 18f) * (0.3f + 0.7f * k);
            }
            return Clip("LightningTicks", d, 0.5f);
        }

        /// <summary>The strike: a hard crack, crackle, and a boom underneath.</summary>
        public static AudioClip LightningCrack()
        {
            float[] d = Samples(1.2f);
            double phase = 0;
            var crackle = new BandPass();
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float snap = Noise() * Mathf.Exp(-t * 70f);
                float tear = crackle.Step(Noise(), 1800f, 1.2f) * Mathf.Exp(-t * 6f) * (Rng.NextDouble() < 0.35 ? 1f : 0.25f) * 0.6f;
                float boom = Sine(ref phase, 32f + 40f * Mathf.Exp(-t * 6f)) * Mathf.Exp(-t * 3.5f);
                d[i] = snap + tear + boom;
            }
            return Clip("LightningCrack", d, 1f);
        }

        /// <summary>Rolling thunder: low rumble that swells a few times while dying away.</summary>
        public static AudioClip Thunder()
        {
            float[] d = Samples(3.2f);
            float low = 0f, lower = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                low += 0.02f * (Noise() - low);          // about 140 Hz
                lower += 0.012f * (low - lower);
                float roll = 0.55f + 0.45f * Mathf.Sin(t * 5.3f) * Mathf.Sin(t * 1.9f + 1f);
                d[i] = lower * roll * Mathf.Exp(-t * 1.1f) * Mathf.Clamp01(t * 12f);
            }
            return Clip("Thunder", d, 0.9f);
        }

        /// <summary>Sizzling after the strike.</summary>
        public static AudioClip Sizzle()
        {
            float[] d = Samples(0.9f);
            var filter = new BandPass();
            float gate = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                if (i % 220 == 0) gate = (float)Rng.NextDouble();
                d[i] = filter.Step(Noise(), 5200f, 1.1f) * gate * gate * Mathf.Exp(-t * 3.5f);
            }
            return Clip("Sizzle", d, 0.3f);
        }

        // ---------------------------------------------------------------- levitate

        /// <summary>The lift: a tone that climbs with a breath of air.</summary>
        public static AudioClip LevitateRise()
        {
            float[] d = Samples(1.3f);
            var filter = new BandPass();
            double a = 0, b = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / 1.3f;
                float pitch = Mathf.Lerp(170f, 520f, Mathf.SmoothStep(0f, 1f, k)) * (1f + 0.012f * Mathf.Sin(t * 38f));
                float tone = Sine(ref a, pitch) * 0.5f + Sine(ref b, pitch * 1.5f) * 0.2f;
                float air = filter.Step(Noise(), Mathf.Lerp(500f, 2400f, k), 0.5f) * 0.35f;
                d[i] = (tone + air) * Mathf.Sin(k * Mathf.PI);
            }
            return Clip("LevitateRise", d, 0.55f);
        }

        /// <summary>A soft chord that trembles; ArenaAudio bends its pitch with the height. Loops seamlessly.</summary>
        public static AudioClip LevitatePad()
        {
            float[] d = Samples(2f);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float tremolo = 0.8f + 0.2f * Mathf.Sin(TwoPi * 3f * t);
                d[i] = (Mathf.Sin(TwoPi * 220f * t) * 0.5f + Mathf.Sin(TwoPi * 330f * t) * 0.35f + Mathf.Sin(TwoPi * 441f * t) * 0.2f) * tremolo;
            }
            return Clip("LevitatePad", d, 0.4f, false);
        }

        /// <summary>The fall: a whistle sliding down.</summary>
        public static AudioClip LevitateDrop()
        {
            float[] d = Samples(0.5f);
            double phase = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float k = i / (float)d.Length;
                d[i] = Sine(ref phase, Mathf.Lerp(900f, 180f, k * k)) * Mathf.Sin(k * Mathf.PI) * (0.6f + 0.4f * k);
            }
            return Clip("LevitateDrop", d, 0.35f);
        }

        /// <summary>Something heavy landing.</summary>
        public static AudioClip Thud()
        {
            float[] d = Samples(0.6f);
            double phase = 0;
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                low += 0.05f * (Noise() - low);
                d[i] = Sine(ref phase, 34f + 50f * Mathf.Exp(-t * 20f)) * Mathf.Exp(-t * 9f) + low * Mathf.Exp(-t * 14f) * 1.5f;
            }
            Ticks(d, 0.08f, 0.5f, 8, 0.15f);
            return Clip("Thud", d, 0.9f);
        }

        // ---------------------------------------------------------------- fizzle and room

        /// <summary>A failed cast: a tone sliding down into a wet fizz, a few ember ticks.</summary>
        public static AudioClip Fizzle()
        {
            float[] d = Samples(0.8f);
            var filter = new BandPass();
            double phase = 0;
            float gate = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / 0.8f;
                if (i % 160 == 0) gate = (float)Rng.NextDouble();
                float glide = Sine(ref phase, Mathf.Lerp(620f, 110f, Mathf.Sqrt(k))) * Mathf.Exp(-t * 6f) * 0.6f;
                float fizz = filter.Step(Noise(), 3800f, 1f) * gate * Mathf.Exp(-t * 5f) * 0.7f;
                d[i] = glide + fizz;
            }
            Ticks(d, 0.25f, 0.75f, 7, 0.2f);
            return Clip("Fizzle", d, 0.5f);
        }

        /// <summary>The nave at rest: a low draught with the odd crackle from the braziers. Loops (cross-faded ends).</summary>
        public static AudioClip Ambience()
        {
            const float seconds = 6f, overlap = 1f;
            float[] raw = Samples(seconds + overlap);
            float low = 0f, lower = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                low += 0.015f * (Noise() - low);
                lower += 0.01f * (low - lower);
                raw[i] = lower * (0.7f + 0.3f * Mathf.Sin(t * 0.9f));
            }
            Ticks(raw, 0.3f, seconds, 22, 0.06f);
            // Fold the tail over the head so the loop point is inaudible.
            float[] d = Samples(seconds);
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
            return Clip("Ambience", d, 0.25f, false);
        }

        // ---------------------------------------------------------------- building blocks

        public static float[] Samples(float seconds) => new float[(int)(seconds * Rate)];

        public static float Noise() => (float)(Rng.NextDouble() * 2.0 - 1.0);

        /// <summary>A sine oscillator whose frequency may change every sample (the phase is carried along).</summary>
        public static float Sine(ref double phase, float frequency)
        {
            phase += TwoPi * frequency / Rate;
            if (phase > TwoPi) phase -= TwoPi;
            return (float)Math.Sin(phase);
        }

        /// <summary>Adds 'count' short clicks at random times between t0 and t1 (debris, embers, crackle).</summary>
        public static void Ticks(float[] data, float t0, float t1, int count, float level)
        {
            for (int n = 0; n < count; n++)
            {
                int at = (int)(Mathf.Lerp(t0, t1, (float)Rng.NextDouble()) * Rate);
                float size = level * (0.4f + 0.6f * (float)Rng.NextDouble());
                for (int i = 0; i < 60 && at + i < data.Length; i++) data[at + i] += Noise() * Mathf.Exp(-i / 9f) * size;
            }
        }

        /// <summary>State-variable band-pass filter: turns white noise into "air" around a centre frequency.</summary>
        public struct BandPass
        {
            private float low, band;

            /// <param name="damping">1 = wide and soft, 0.3 = narrow and whistling.</param>
            public float Step(float input, float centreHz, float damping)
            {
                float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Min(centreHz, Rate / 6.5f) / Rate);
                low += f * band;
                float high = input - low - damping * band;
                band += f * high;
                return band;
            }
        }

        /// <summary>Scales to 'peak', fades the first 2 ms and the last 12 ms (unless it loops) and makes the clip.</summary>
        public static AudioClip Clip(string name, float[] data, float peak, bool fadeEnds = true)
        {
            float max = 1e-6f;
            foreach (float sample in data) max = Mathf.Max(max, Mathf.Abs(sample));
            float gain = peak / max;
            int fadeIn = Rate / 500, fadeOut = Rate * 12 / 1000;
            for (int i = 0; i < data.Length; i++)
            {
                float g = gain;
                if (fadeEnds)
                {
                    if (i < fadeIn) g *= i / (float)fadeIn;
                    if (i >= data.Length - fadeOut) g *= (data.Length - 1 - i) / (float)fadeOut;
                }
                data[i] *= g;
            }
            AudioClip clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
