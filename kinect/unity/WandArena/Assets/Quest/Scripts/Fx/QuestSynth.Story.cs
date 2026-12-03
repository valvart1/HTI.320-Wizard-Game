using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The sounds of the dragon storyline's Act I (Build 1): the young dragon, its fireballs, the Shield and the
    /// ward, the rubble of the breach, and the code door. Synthesised like the others (QuestSynth.cs); no files.
    /// A reflection and a ward hit share nothing: the Shield rings high and bright, the ward thuds low.
    /// </summary>
    public static partial class QuestSynth
    {
        // ---------------------------------------------------------------- the fireball

        /// <summary>The wind-up: fire drawn in through the teeth, a hiss and a growl rising together (1.2 s).</summary>
        public static AudioClip FireballCharge()
        {
            const float seconds = 1.2f;
            float[] d = SynthClips.Samples(seconds);
            var hiss = new SynthClips.BandPass();
            double growl = 0, edge = 0;
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                low += 0.05f * (SynthClips.Noise() - low);
                float rise = k * k;
                float air = hiss.Step(SynthClips.Noise(), Mathf.Lerp(700f, 2400f, k), 0.7f) * (0.3f + rise);
                float g = (SynthClips.Sine(ref growl, Mathf.Lerp(95f, 150f, k)) * (0.6f + 0.4f * low * 4f) + SynthClips.Sine(ref edge, Mathf.Lerp(190f, 300f, k)) * 0.3f) * rise;
                d[i] = (air * 0.6f + g * 0.8f) * Mathf.Clamp01(t * 20f) * (1f - Mathf.Clamp01((k - 0.92f) / 0.08f));
            }
            SynthClips.Ticks(d, 0.3f, seconds - 0.1f, 20, 0.2f);
            return SynthClips.Clip("QuestFireballCharge", d, 0.6f);
        }

        /// <summary>The spit: a hard "fwoomp" of fire leaving the mouth (0.7 s).</summary>
        public static AudioClip FireballLaunch()
        {
            float[] d = SynthClips.Samples(0.7f);
            var rush = new SynthClips.BandPass();
            double thump = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float body = SynthClips.Sine(ref thump, 85f + 140f * Mathf.Exp(-t * 18f)) * Mathf.Exp(-t * 9f);
                float air = rush.Step(SynthClips.Noise(), Mathf.Lerp(2200f, 500f, Mathf.Sqrt(t / 0.7f)), 0.9f) * Mathf.Exp(-t * 5f) * Mathf.Clamp01(t * 60f);
                d[i] = body * 0.9f + air;
            }
            SynthClips.Ticks(d, 0.02f, 0.5f, 14, 0.25f);
            return SynthClips.Clip("QuestFireballLaunch", d, 0.85f);
        }

        /// <summary>A ball of fire in flight: a churning roar with crackles. Loops.</summary>
        public static AudioClip FireballRoar()
        {
            const float seconds = 3f, overlap = 1f;     // whole seconds: Fold needs the two lengths to add up exactly
            float[] raw = SynthClips.Samples(seconds + overlap);
            var roar = new SynthClips.BandPass();
            var churn = new SynthClips.BandPass();
            float low = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                low += 0.06f * (SynthClips.Noise() - low);
                float wobble = 0.7f + 0.3f * Mathf.Sin(t * 9.3f) * Mathf.Sin(t * 2.3f + 1f);
                raw[i] = (low * 2.4f + roar.Step(SynthClips.Noise(), 420f + 90f * Mathf.Sin(t * 3.7f), 1.1f) * 0.5f
                          + churn.Step(SynthClips.Noise(), 1300f, 0.8f) * 0.12f) * wobble;
            }
            SynthClips.Ticks(raw, 0.05f, seconds + overlap - 0.05f, 60, 0.3f);
            return SynthClips.Clip("QuestFireballRoar", Fold(raw, seconds, overlap), 0.55f, false);
        }

        /// <summary>A fireball bursting: a crackling blast of flame (1.0 s).</summary>
        public static AudioClip FireballBurst()
        {
            float[] d = SynthClips.Samples(1.0f);
            var blast = new SynthClips.BandPass();
            double thump = 0;
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                low += 0.04f * (SynthClips.Noise() - low);
                d[i] = blast.Step(SynthClips.Noise(), Mathf.Lerp(1600f, 400f, Mathf.Sqrt(t)), 1.0f) * Mathf.Exp(-t * 4.5f) * Mathf.Clamp01(t * 200f)
                       + low * 2.5f * Mathf.Exp(-t * 3.5f) + SynthClips.Sine(ref thump, 100f + 60f * Mathf.Exp(-t * 20f)) * Mathf.Exp(-t * 12f) * 0.6f;
            }
            SynthClips.Ticks(d, 0.02f, 0.9f, 40, 0.35f);
            return SynthClips.Clip("QuestFireballBurst", d, 0.85f);
        }

        /// <summary>Fire on the dragon's hide: a long hiss with a sizzle (1.1 s).</summary>
        public static AudioClip Hiss()
        {
            float[] d = SynthClips.Samples(1.1f);
            var hiss = new SynthClips.BandPass();
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[i] = hiss.Step(SynthClips.Noise(), 3800f + 600f * Mathf.Sin(t * 13f), 0.8f) * Mathf.Exp(-t * 2.6f) * Mathf.Clamp01(t * 40f);
            }
            SynthClips.Ticks(d, 0.05f, 1.0f, 50, 0.25f);
            return SynthClips.Clip("QuestHiss", d, 0.5f);
        }

        // ---------------------------------------------------------------- the Shield and the ward

        /// <summary>
        /// The Shield forms: a bright, glassy chime (three bell notes struck at once, high) over a short rising
        /// bloom of air, its own sound (1.6 s). Nothing low in it: the ward's thud is low.
        /// </summary>
        public static AudioClip ShieldChime()
        {
            const float seconds = 1.6f;
            float[] d = SynthClips.Samples(seconds);
            var air = new SynthClips.BandPass();
            double shimmer = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                float bloom = air.Step(SynthClips.Noise(), Mathf.Lerp(2500f, 7000f, Mathf.Sqrt(k)), 0.5f) * Mathf.Sin(Mathf.Clamp01(k * 2.5f) * Mathf.PI) * 0.35f;
                float ring = SynthClips.Sine(ref shimmer, 2093f + 12f * Mathf.Sin(t * 30f)) * Mathf.Exp(-t * 3f) * 0.15f;
                d[i] = bloom + ring;
            }
            Bell(d, 0f, 1318.5f, 0.55f, 3.2f, seconds);
            Bell(d, 0.01f, 1975.5f, 0.4f, 3.8f, seconds);
            Bell(d, 0.02f, 2637f, 0.3f, 4.5f, seconds);
            Bell(d, 0.09f, 3951f, 0.15f, 7f, 0.8f);
            return SynthClips.Clip("QuestShieldChime", d, 0.8f);
        }

        /// <summary>The fire struck back: a hard, bright "shing" sweeping away (0.6 s).</summary>
        public static AudioClip StrikeBack()
        {
            const float seconds = 0.6f;
            float[] d = SynthClips.Samples(seconds);
            var sweep = new SynthClips.BandPass();
            double ping = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                float whoosh = sweep.Step(SynthClips.Noise(), Mathf.Lerp(6000f, 900f, k), 0.7f) * Mathf.Sin(Mathf.Clamp01(k * 1.2f) * Mathf.PI);
                float metal = SynthClips.Sine(ref ping, Mathf.Lerp(2600f, 1800f, k)) * Mathf.Exp(-t * 9f) * 0.5f;
                d[i] = whoosh * 0.8f + metal;
            }
            return SynthClips.Clip("QuestStrikeBack", d, 0.75f);
        }

        /// <summary>A ward hit: a low, dull thud like a blow on a great drum, with a dry crackle (0.8 s).</summary>
        public static AudioClip WardThud()
        {
            float[] d = SynthClips.Samples(0.8f);
            double body = 0, second = 0;
            var crackle = new SynthClips.BandPass();
            float gate = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float pitch = 82f + 70f * Mathf.Exp(-t * 25f);
                if (i % 160 == 0) gate = (float)Rng.NextDouble();
                d[i] = (SynthClips.Sine(ref body, pitch) + SynthClips.Sine(ref second, pitch * 2.02f) * 0.5f) * Mathf.Exp(-t * 6f)
                       + SynthClips.Noise() * Mathf.Exp(-t * 90f) * 0.6f
                       + crackle.Step(SynthClips.Noise(), 1800f, 0.9f) * gate * gate * Mathf.Exp(-t * 7f) * 0.45f;
            }
            return SynthClips.Clip("QuestWardThud", d, 0.95f);
        }

        // ---------------------------------------------------------------- the young dragon

        /// <summary>
        /// The young dragon's screech (1.85 s; the designed YoungScreech1/2 play instead when their files are there): a
        /// young beast's hiss-snarl, not a cry. A low, unsteady voice (150-230 Hz, never the 400 Hz and more of a child's
        /// scream) beaten into growl pulses, mostly noise, through a long throat's formants; a hiss at the snap and
        /// as the jaw shuts. Shaped to the Roar clip at the young dragon's speed 1.15: the jaw is open 1.48 s after
        /// roarFrom, the head shaking at 6.9 Hz.
        /// </summary>
        public static AudioClip Screech()
        {
            const float seconds = 1.85f, open = 1.48f;
            float[] d = SynthClips.Samples(seconds);
            var f1 = new SynthClips.BandPass();
            var f2 = new SynthClips.BandPass();
            var f3 = new SynthClips.BandPass();
            var hissBand = new SynthClips.BandPass();
            double phase = 0, pulse = 0;
            float wander = 0f, grit = 1f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = Mathf.Clamp01(t / open);
                wander += 0.002f * (SynthClips.Noise() - wander);
                float pitch = (150f + 80f * Mathf.Sin(Mathf.Clamp01(k * 1.4f) * Mathf.PI * 0.75f)) * (1f + 3f * wander);
                float saw = (float)(phase / System.Math.PI - 1.0);
                SynthClips.Sine(ref phase, pitch);
                // Growl pulses at about 50 a second, each a little stronger or weaker (vocal fry: a beast's rasp).
                double before = pulse;
                float gate = SynthClips.Sine(ref pulse, 50f * (1f + 2f * wander));
                if (pulse < before) grit = 0.7f + 0.6f * (float)Rng.NextDouble();
                float beat = 0.35f + 0.65f * grit * Mathf.Pow(0.5f + 0.5f * gate, 2f);
                float source = (saw * 0.45f + SynthClips.Noise() * 0.8f) * beat;
                float voice = f1.Step(source, Mathf.Lerp(520f, 760f, k), 1.0f) + f2.Step(source, Mathf.Lerp(1200f, 1600f, k), 1.1f) * 0.8f
                              + f3.Step(source, 2300f, 1.3f) * 0.35f;
                float tremble = t > 0.3f && t < open ? 1f - 0.25f * (0.5f + 0.5f * Mathf.Sin(TwoPi * 6.9f * t)) : 1f;
                float shape = Mathf.Clamp01(t * 30f) * (1f - Mathf.Clamp01((t - open + 0.15f) / 0.45f));
                float hissLevel = Mathf.Exp(-t * 12f) + Mathf.Clamp01((t - open + 0.25f) / 0.25f) * (1f - Mathf.Clamp01((t - open) / 0.4f));
                float hiss = hissBand.Step(SynthClips.Noise(), 4200f, 1.2f) * hissLevel * 0.5f;
                d[i] = voice * tremble * shape + hiss;
            }
            return SynthClips.Clip("QuestScreech", d, 0.8f);
        }

        /// <summary>A roar from far above the shaft: low and muffled, with a long tail (2.4 s).</summary>
        public static AudioClip DistantRoar()
        {
            const float seconds = 2.4f;
            float[] d = SynthClips.Samples(seconds);
            var throat = new SynthClips.BandPass();
            double phase = 0;
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                float pitch = 120f + 30f * Mathf.Sin(Mathf.Clamp01(k * 1.5f) * Mathf.PI);
                float saw = (float)(phase / System.Math.PI - 1.0);
                SynthClips.Sine(ref phase, pitch);
                float source = saw * 0.6f + SynthClips.Noise() * 0.6f;
                low += 0.03f * (throat.Step(source, 520f, 1.2f) - low);     // muffled by the stone between
                d[i] = low * 4f * Mathf.Sin(Mathf.Clamp01(k * 1.25f) * Mathf.PI);
            }
            return SynthClips.Clip("QuestDistantRoar", d, 0.5f);
        }

        /// <summary>One wingbeat: a soft, heavy whoosh of leathery wings (0.45 s).</summary>
        public static AudioClip Wingbeat()
        {
            float[] d = SynthClips.Samples(0.45f);
            var air = new SynthClips.BandPass();
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / 0.45f;
                low += 0.05f * (SynthClips.Noise() - low);
                float swell = Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI);
                d[i] = (air.Step(SynthClips.Noise(), 380f, 0.8f) * 0.8f + low * 1.5f) * swell * swell;
            }
            SynthClips.Ticks(d, 0.15f, 0.3f, 4, 0.12f);
            return SynthClips.Clip("QuestWingbeat", d, 0.6f);
        }

        /// <summary>Rubble falling from the breach: stones knocking and tumbling, a gritty slide (2.0 s).</summary>
        public static AudioClip RubbleFall()
        {
            const float seconds = 2.0f;
            float[] d = SynthClips.Samples(seconds);
            var grit = new SynthClips.BandPass();
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                low += 0.03f * (SynthClips.Noise() - low);
                d[i] = (grit.Step(SynthClips.Noise(), 1100f, 0.7f) * 0.35f + low * 1.6f) * Mathf.Exp(-k * 2.2f) * Mathf.Clamp01(t * 30f);
            }
            // Stones knocking: short hollow knocks at random pitches, most of them early.
            for (int n = 0; n < 22; n++)
            {
                float at = Mathf.Pow((float)Rng.NextDouble(), 1.6f) * (seconds - 0.3f);
                float pitch = Mathf.Lerp(180f, 620f, (float)Rng.NextDouble());
                int start = (int)(at * Rate), length = (int)(0.12f * Rate);
                float level = Mathf.Lerp(0.3f, 0.9f, (float)Rng.NextDouble());
                for (int i = 0; i < length && start + i < d.Length; i++)
                {
                    float t = i / (float)Rate;
                    d[start + i] += (Mathf.Sin(TwoPi * pitch * t) + SynthClips.Noise() * 0.6f * Mathf.Exp(-t * 200f)) * Mathf.Exp(-t * 45f) * level;
                }
            }
            return SynthClips.Clip("QuestRubbleFall", d, 0.8f);
        }

        /// <summary>The young dragon lands on the rubble: a heavy thump with stones settling (0.9 s).</summary>
        public static AudioClip DragonThump()
        {
            float[] d = SynthClips.Samples(0.9f);
            double body = 0;
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                low += 0.06f * (SynthClips.Noise() - low);
                d[i] = SynthClips.Sine(ref body, 90f + 50f * Mathf.Exp(-t * 20f)) * Mathf.Exp(-t * 7f) + low * 2f * Mathf.Exp(-t * 6f) * Mathf.Clamp01(t * 80f);
            }
            SynthClips.Ticks(d, 0.04f, 0.6f, 12, 0.2f);
            return SynthClips.Clip("QuestDragonThump", d, 0.9f);
        }

        // ---------------------------------------------------------------- the code door

        /// <summary>The numerals burn into the door: a soft rush of embers and a low, warm chord (1.8 s).</summary>
        public static AudioClip NumeralsIgnite()
        {
            const float seconds = 1.8f;
            float[] d = SynthClips.Samples(seconds);
            var rush = new SynthClips.BandPass();
            double a = 0, b = 0, c = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                float swell = Mathf.Sin(Mathf.Clamp01(k * 1.1f) * Mathf.PI);
                float embers = rush.Step(SynthClips.Noise(), 1800f, 0.6f) * 0.25f * swell;
                float chord = (SynthClips.Sine(ref a, 196f) * 0.5f + SynthClips.Sine(ref b, 293.66f) * 0.35f + SynthClips.Sine(ref c, 392f) * 0.2f) * swell * 0.6f;
                d[i] = embers + chord;
            }
            SynthClips.Ticks(d, 0.1f, seconds - 0.2f, 30, 0.18f);
            return SynthClips.Clip("QuestNumeralsIgnite", d, 0.55f);
        }

        /// <summary>A key accepted: a small warm tick (the box beeps by itself; this is the door's answer).</summary>
        public static AudioClip KeyAccept()
        {
            float[] d = SynthClips.Samples(0.18f);
            double a = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[i] = SynthClips.Sine(ref a, 880f) * Mathf.Exp(-t * 30f) * 0.6f + SynthClips.Noise() * Mathf.Exp(-t * 300f) * 0.4f;
            }
            return SynthClips.Clip("QuestKeyAccept", d, 0.35f);
        }

        /// <summary>A wrong code: the lock rattles and refuses, a low double buzz (0.5 s).</summary>
        public static AudioClip KeyReject()
        {
            float[] d = SynthClips.Samples(0.5f);
            double a = 0, b = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float local = t > 0.22f ? t - 0.22f : t;
                float gate = Mathf.Clamp01(local * 100f) * Mathf.Exp(-local * 9f);
                d[i] = (SynthClips.Sine(ref a, 150f) + SynthClips.Sine(ref b, 226f) * 0.6f) * gate + SynthClips.Noise() * Mathf.Exp(-local * 150f) * 0.4f;
            }
            return SynthClips.Clip("QuestKeyReject", d, 0.6f);
        }

        /// <summary>The right code: two notes going up, bright (0.9 s).</summary>
        public static AudioClip CodeRight()
        {
            float[] d = SynthClips.Samples(0.9f);
            Bell(d, 0f, 659.25f, 0.6f, 6f, 0.9f);
            Bell(d, 0.14f, 987.77f, 0.6f, 5f, 0.76f);
            return SynthClips.Clip("QuestCodeRight", d, 0.6f);
        }

        /// <summary>The lock turns: an iron clunk and a bolt drawn back (0.6 s).</summary>
        public static AudioClip DoorLock()
        {
            float[] d = SynthClips.Samples(0.6f);
            double a = 0, b = 0;
            var scrape = new SynthClips.BandPass();
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float clunk = (SynthClips.Sine(ref a, 210f) + SynthClips.Sine(ref b, 547f) * 0.5f) * Mathf.Exp(-t * 22f);
                float bolt = t > 0.18f ? scrape.Step(SynthClips.Noise(), 2600f, 1.4f) * Mathf.Exp(-(t - 0.18f) * 12f) * Mathf.Clamp01((t - 0.18f) * 60f) * 0.5f : 0f;
                d[i] = clunk + bolt + SynthClips.Noise() * Mathf.Exp(-t * 250f) * 0.5f;
            }
            return SynthClips.Clip("QuestDoorLock", d, 0.8f);
        }

        /// <summary>The door grinds open: old hinges creaking, oak dragging on stone (2.6 s).</summary>
        public static AudioClip DoorGrind()
        {
            const float seconds = 2.6f;
            float[] d = SynthClips.Samples(seconds);
            var creak = new SynthClips.BandPass();
            var drag = new SynthClips.BandPass();
            double phase = 0;
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                low += 0.03f * (SynthClips.Noise() - low);
                // The creak: a slow stick-slip, a rough tone whose pitch wanders.
                float pitch = 210f + 70f * Mathf.Sin(t * 2.3f) + 30f * Mathf.Sin(t * 7.1f);
                float slip = 0.5f + 0.5f * Mathf.Sin(t * 23f + Mathf.Sin(t * 5f) * 2f);
                float tone = creak.Step(SynthClips.Sine(ref phase, pitch) + SynthClips.Noise() * 0.3f, pitch * 3f, 3f) * slip;
                float grind = drag.Step(SynthClips.Noise(), 700f, 1.0f) * 0.4f + low * 1.5f;
                float shape = Mathf.Clamp01(t * 6f) * (1f - Mathf.Clamp01((k - 0.85f) / 0.15f));
                d[i] = (tone * 0.7f + grind) * shape;
            }
            return SynthClips.Clip("QuestDoorGrind", d, 0.7f);
        }
    }
}
