using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The world's sounds of the dragon storyline (Build 2, QUEST-SPEC-ACTS-2-3.md 8.4), played by QuestWorldAudio:
    /// the stair door, the torches catching, the key's chain, the lock, the gate, the portcullis' chains and slam,
    /// the yard's high mountain wind, the cave's drone, the vision, the final crystal cracking open and the dawn's chord.
    /// Procedural like the rest (no files); nothing below 80 Hz carries a sound alone.
    /// </summary>
    public static partial class QuestSynth
    {
        // ---------------------------------------------------------------- the sanctum: vision and stair door

        /// <summary>The beam strikes the round panel: a bright glassy "zing" with a soft bloom under it.</summary>
        public static AudioClip BeamStrike()
        {
            const float seconds = 1.6f;
            float[] d = SynthClips.Samples(seconds);
            var air = new SynthClips.BandPass();
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float bloom = air.Step(SynthClips.Noise(), 1800f + 1400f * Mathf.Exp(-t * 3f), 0.5f) * Mathf.Exp(-t * 2.2f) * Mathf.Clamp01(t * 30f);
                d[i] = bloom * 0.5f;
            }
            Bell(d, 0f, 1318f, 0.35f, 3.5f, 1.5f);
            Bell(d, 0.01f, 1975f, 0.22f, 4.5f, 1.2f);
            Bell(d, 0.02f, 659f, 0.25f, 2.5f, 1.5f);
            return SynthClips.Clip("QuestBeamStrike", d, 0.6f);
        }

        /// <summary>The vision: an airy shimmer of high partials that beat slowly against each other. Loops.</summary>
        public static AudioClip VisionHum()
        {
            const float seconds = 4f, overlap = 1f;
            float[] raw = SynthClips.Samples(seconds + overlap);
            var air = new SynthClips.BandPass();
            double a = 0, b = 0, c = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                float tone = SynthClips.Sine(ref a, 440f) * 0.5f + SynthClips.Sine(ref b, 441.5f) * 0.5f + SynthClips.Sine(ref c, 660.8f) * 0.3f;
                float breath = air.Step(SynthClips.Noise(), 2600f + 600f * Mathf.Sin(t * 1.3f), 0.4f) * 0.35f;
                raw[i] = tone * (0.75f + 0.25f * Mathf.Sin(t * 1.9f)) + breath;
            }
            return SynthClips.Clip("QuestVisionHum", Fold(raw, seconds, overlap), 0.4f, false);
        }

        /// <summary>The stair door: two heavy stone leaves grinding apart, a low rumble with stuttering scrapes.</summary>
        public static AudioClip StairDoor()
        {
            const float seconds = 2.8f;
            float[] d = SynthClips.Samples(seconds);
            var scrape = new SynthClips.BandPass();
            var body = new SynthClips.BandPass();
            double rumble = 0;
            float low = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                low += 0.02f * (SynthClips.Noise() - low);
                float stutter = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * 17f + Mathf.Sin(t * 4.3f) * 3f));
                float grind = scrape.Step(SynthClips.Noise(), 520f + 160f * Mathf.Sin(t * 3.1f), 0.9f) * stutter;
                float thick = body.Step(SynthClips.Noise(), 180f, 1.2f) * 1.4f + SynthClips.Sine(ref rumble, 92f + 8f * Mathf.Sin(t * 2f)) * 0.35f;
                float shape = Mathf.Clamp01(t * 5f) * (1f - Mathf.Clamp01((k - 0.82f) / 0.18f));
                d[i] = (grind * 0.8f + thick + low * 2.2f) * shape;
            }
            // The leaves come to rest: a dull knock at the end.
            for (int i = (int)(2.55f * Rate), j = 0; i < d.Length; i++, j++)
                d[i] += Mathf.Sin(TwoPi * 110f * j / Rate) * Mathf.Exp(-j / (Rate * 0.06f)) * 0.6f;
            SynthClips.Ticks(d, 0.2f, 2.6f, 26, 0.25f);
            return SynthClips.Clip("QuestStairDoor", d, 0.75f);
        }

        /// <summary>
        /// A torch catches: a short "whoomp" as its pitch-soaked head takes the flame, then a quick burst of crackle over
        /// the flame's deep body (the fire's building blocks, QuestSynth.cs). No rush of air.
        /// </summary>
        public static AudioClip TorchCatch()
        {
            const float seconds = 1.0f;
            float[] d = SynthClips.Samples(seconds);
            var rng = new System.Random(5407);
            FireCrackles(d, 0.02f, 0.95f, 4f, 18f, 0.6f, 1f, rng, false, t => 0.2f + 2f * Mathf.Exp(-t / 0.25f));
            FireSnap(d, (int)(0.04f * Rate), 0.9f, 0.8f, rng, false);
            TameCrackle(d, 2f);
            for (int i = 0; i < d.Length; i++) d[i] *= 0.55f;
            Whoomp(d, 0.75f, 95f, 0.055f);
            var roar = new FlameRoar();
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[i] += roar.Step() * Mathf.Clamp01(t / 0.04f) * (0.5f + 0.5f * Mathf.Exp(-t / 0.25f)) * 0.12f * (1f - Mathf.Clamp01((t - 0.8f) / 0.2f));
                d[i] = 0.9f * (float)System.Math.Tanh(d[i] / 0.9f);
            }
            return SynthClips.Clip("QuestTorchCatch", d, 0.65f);
        }

        // ---------------------------------------------------------------- the gate chamber

        /// <summary>The key's chain lets go: a bright metal clink and the chain's links rattling against each other.</summary>
        public static AudioClip KeyClink()
        {
            const float seconds = 1.1f;
            float[] d = SynthClips.Samples(seconds);
            Bell(d, 0f, 2350f, 0.5f, 9f, 0.6f);
            Bell(d, 0.005f, 3420f, 0.3f, 12f, 0.5f);
            // The links: a run of small chinks that slows down.
            float at = 0.07f;
            for (int n = 0; n < 9; n++)
            {
                Bell(d, at, 2800f + 900f * Mathf.Sin(n * 2.3f), 0.18f * Mathf.Exp(-n * 0.18f), 22f, 0.15f);
                at += 0.035f + n * 0.012f;
            }
            return SynthClips.Clip("QuestKeyClink", d, 0.55f);
        }

        /// <summary>The key turns in the lock: two heavy clicks of the wards and the bolt sliding back with a clunk.</summary>
        public static AudioClip KeyTurn()
        {
            const float seconds = 1.2f;
            float[] d = SynthClips.Samples(seconds);
            var slide = new SynthClips.BandPass();
            foreach (float click in new[] { 0.05f, 0.32f })
                for (int i = (int)(click * Rate), j = 0; j < Rate / 20 && i < d.Length; i++, j++)
                    d[i] += (SynthClips.Noise() * 0.6f + Mathf.Sin(TwoPi * 1500f * j / Rate)) * Mathf.Exp(-j / (Rate * 0.006f)) * 0.8f;
            for (int i = (int)(0.5f * Rate), j = 0; i < d.Length; i++, j++)
            {
                float t = j / (float)Rate;
                float s = slide.Step(SynthClips.Noise(), 900f, 0.7f) * Mathf.Clamp01(t * 20f) * (1f - Mathf.Clamp01((t - 0.3f) / 0.05f)) * 0.5f;
                float clunk = t > 0.33f ? Mathf.Sin(TwoPi * 140f * (t - 0.33f)) * Mathf.Exp(-(t - 0.33f) * 25f) * 0.9f : 0f;
                d[i] += s + clunk;
            }
            return SynthClips.Clip("QuestKeyTurn", d, 0.7f);
        }

        /// <summary>The gate swings open: a long iron hinge creak over a low drag, with a soft clang at the end.</summary>
        public static AudioClip GateCreak()
        {
            const float seconds = 2.8f;
            float[] d = SynthClips.Samples(seconds);
            var creak = new SynthClips.BandPass();
            var drag = new SynthClips.BandPass();
            double phase = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                // Stick-slip: a rough tone that rises as the hinge turns.
                float pitch = 330f + 260f * k + 50f * Mathf.Sin(t * 5.3f);
                float slip = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * 31f + Mathf.Sin(t * 3.7f) * 4f), 3f);
                float tone = creak.Step(SynthClips.Sine(ref phase, pitch) + SynthClips.Noise() * 0.25f, pitch * 2f, 2.2f) * slip;
                float low = drag.Step(SynthClips.Noise(), 240f, 1.1f) * 0.5f;
                float shape = Mathf.Clamp01(t * 4f) * (1f - Mathf.Clamp01((k - 0.85f) / 0.15f));
                d[i] = (tone * 0.9f + low) * shape;
            }
            Bell(d, 2.45f, 420f, 0.35f, 6f, 0.35f);
            Bell(d, 2.47f, 655f, 0.2f, 8f, 0.3f);
            return SynthClips.Clip("QuestGateCreak", d, 0.6f);
        }

        /// <summary>
        /// The open yard high on the mountain: a cold wind off the peaks that comes in irregular gusts. A gust schedule
        /// (a lull, then a gust of random strength, each held 3-8 s) is smoothed twice, so the wind's strength and its
        /// brightness swell and fall over seconds; a slow random flutter (about 2 Hz, +-20 %) keeps it from ever standing
        /// still. Only broad bands (no narrow resonance: the SWD, 21 Nov, "it sounds like a fan" was two narrow whistling
        /// bands over flat noise): the rush of air (240-800 Hz), its brighter edge (0.8-2.6 kHz) that opens up in the gusts
        /// and a thin hiss on top; little low rumble (no walls round it to boom). 20 s, looped. Loops.
        /// </summary>
        public static AudioClip YardWind()
        {
            const float seconds = 20f, overlap = 3f;
            float[] raw = SynthClips.Samples(seconds + overlap);
            var schedule = new System.Random(4093);     // the same gusts every run
            var rush = new SynthClips.BandPass();
            var air = new SynthClips.BandPass();
            var hiss = new SynthClips.BandPass();
            float low = 0f, target = 0.3f, swell = 0.3f, gust = 0.3f, nextGust = 0f, turbA = 0f, turbB = 0f;
            bool strong = false;
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                if (t >= nextGust)
                {
                    nextGust = t + 3f + 5f * (float)schedule.NextDouble();
                    strong = !strong;
                    target = strong ? 0.55f + 0.45f * (float)schedule.NextDouble() : 0.08f + 0.22f * (float)schedule.NextDouble();
                }
                // Two smoothing stages: the gust rises in about a second and dies away more slowly.
                float tau = target > swell ? 0.8f : 1.5f;
                swell += (target - swell) / (tau * Rate);
                gust += (swell - gust) / (tau * 0.6f * Rate);
                // Flutter: noise low-passed twice at about 2 Hz, scaled to a standard deviation of about 1.
                turbA += 0.0003f * (SynthClips.Noise() - turbA);
                turbB += 0.0003f * (turbA - turbB);
                float g = Mathf.Clamp01(gust * (1f + 0.2f * turbB * 187f));
                low += 0.004f * (SynthClips.Noise() - low);
                float r = rush.Step(SynthClips.Noise(), 240f + 560f * g, 1.3f);
                float a = air.Step(SynthClips.Noise(), 800f + 1800f * g, 1.2f) * g * 0.55f;
                float h = hiss.Step(SynthClips.Noise(), 5000f + 1500f * g, 1.3f) * (0.04f + 0.22f * g * g);
                raw[i] = (r * 0.7f + low) * (0.15f + 0.85f * g) + a + h;
            }
            return SynthClips.Clip("QuestYardWind", Fold(raw, seconds, overlap), 0.45f, false);
        }

        // ---------------------------------------------------------------- the portcullis

        /// <summary>The jammed portcullis tears free: iron grinding in its grooves with hard jerks, rising.</summary>
        public static AudioClip PortcullisRise()
        {
            const float seconds = 1.3f;
            float[] d = SynthClips.Samples(seconds);
            var grind = new SynthClips.BandPass();
            var ring = new SynthClips.BandPass();
            double phase = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                float jerk = 0.4f + 0.6f * Mathf.Pow(Mathf.Abs(Mathf.Sin(t * 13f)), 0.5f);
                float g = grind.Step(SynthClips.Noise(), 650f + 500f * k, 0.6f) * jerk;
                float metal = ring.Step(SynthClips.Sine(ref phase, 180f + 120f * k) + SynthClips.Noise() * 0.4f, 900f, 1.5f) * 0.5f;
                d[i] = (g + metal) * Mathf.Clamp01(t * 12f);
            }
            SynthClips.Ticks(d, 0.05f, 1.25f, 30, 0.3f);
            return SynthClips.Clip("QuestPortcullisRise", d, 0.7f);
        }

        /// <summary>The chains snap: two sharp metallic cracks and the freed links whipping and rattling.</summary>
        public static AudioClip ChainSnap()
        {
            const float seconds = 1.2f;
            float[] d = SynthClips.Samples(seconds);
            foreach (float crack in new[] { 0f, 0.07f })
            {
                for (int i = (int)(crack * Rate), j = 0; j < Rate / 8 && i < d.Length; i++, j++)
                    d[i] += SynthClips.Noise() * Mathf.Exp(-j / (Rate * 0.01f)) * 1.1f;
                Bell(d, crack, 1650f, 0.5f, 10f, 0.5f);
                Bell(d, crack + 0.002f, 2530f, 0.3f, 14f, 0.4f);
            }
            float at = 0.12f;
            for (int n = 0; n < 14; n++)
            {
                Bell(d, at, 1900f + 1100f * Mathf.Sin(n * 1.7f), 0.2f * Mathf.Exp(-n * 0.12f), 25f, 0.12f);
                at += 0.03f + n * 0.006f;
            }
            return SynthClips.Clip("QuestChainSnap", d, 0.7f);
        }

        /// <summary>The portcullis slams down: a massive iron clang over a deep thud, and grit raining after.</summary>
        public static AudioClip PortcullisSlam()
        {
            const float seconds = 2.6f;
            float[] d = SynthClips.Samples(seconds);
            var grit = new SynthClips.BandPass();
            double thud = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float body = SynthClips.Sine(ref thud, 85f + 90f * Mathf.Exp(-t * 20f)) * Mathf.Exp(-t * 5f) * 1.3f;
                float crash = SynthClips.Noise() * Mathf.Exp(-t * 14f) * 0.9f;
                float rain = grit.Step(SynthClips.Noise(), 2400f, 0.8f) * Mathf.Exp(-t * 1.6f) * Mathf.Clamp01((t - 0.1f) * 8f) * 0.35f;
                d[i] = body + crash + rain;
            }
            Bell(d, 0f, 210f, 0.7f, 2.4f, 2.4f);
            Bell(d, 0f, 337f, 0.45f, 3.2f, 2f);
            Bell(d, 0.004f, 571f, 0.3f, 4.5f, 1.6f);
            SynthClips.Ticks(d, 0.15f, 2.4f, 50, 0.22f);
            return SynthClips.Clip("QuestPortcullisSlam", d, 0.9f);
        }

        // ---------------------------------------------------------------- the cave and the dawn

        /// <summary>
        /// The cave (Act III): a large still hollow. Its resonances hum low and steady over a distant rumble, a drop of
        /// water falls now and then, near enough to hear the plink, and the cave answers with an echo and a long tail.
        /// No air moving to speak of. (CaveBed.) 18 s. Loops.
        /// </summary>
        public static AudioClip CaveDrone()
        {
            var cave = new CaveVoice
            {
                modes = new[] { 104f, 151f, 212f, 268f }, modeLevel = 0.7f, rumbleHz = 140f, rumbleLevel = 0.8f,
                dripLow = 520f, dripHigh = 900f, drips = 7, dripLevel = 3f,
                echoSeconds = 0.23f, reverbSeconds = 3.8f, wet = 0.55f, dark = 0.3f, air = 0.04f,
            };
            return SynthClips.Clip("QuestCaveDrone", CaveBed(18f, 7103, cave), 0.28f, false);
        }

        // ---------------------------------------------------------------- building blocks: caves

        /// <summary>How a cave sounds (CaveBed): its hollow, its rumble, its drops of water and its echo.</summary>
        private struct CaveVoice
        {
            public float[] modes;               // the hollow's resonances, Hz (not harmonic: a room's): steady bands of noise
            public float modeLevel;             // their level (RMS) against the rumble
            public float rumbleHz;              // the distant rumble: noise low-passed here, with little under 60 Hz
            public float rumbleLevel;
            public float dripLow, dripHigh;     // the drops' pitch range, Hz
            public int drips;                   // drops in the loop
            public float dripLevel;             // a drop's peak against the bed's RMS
            public float echoSeconds;           // the first echo's delay; three more follow at irregular multiples
            public float reverbSeconds;         // how long the cave's tail rings (to -60 dB)
            public float wet;                   // 0..1: how far away the drops are (1: only their echo is heard)
            public float dark;                  // 0..1: how muffled the drops are (far down)
            public float air;                   // a faint steady breath of air (a fixed broad band; it never sweeps)
        }

        /// <summary>
        /// A cave's bed, 'seconds' long and looping: the steady hollow and rumble (folded at the loop point), and drops of
        /// water at irregular times with the cave's echo, computed round the loop so their tails wrap seamlessly.
        /// Nothing in it sweeps or gusts: that is what wind does. Returns the samples, not yet scaled.
        /// </summary>
        private static float[] CaveBed(float seconds, int seed, CaveVoice v)
        {
            const float overlap = 2f;
            var rng = new System.Random(seed);
            int count = (int)((seconds + overlap) * Rate);
            float[] rumble = new float[count], hollow = new float[count], air = new float[count];
            var modes = new SynthClips.BandPass[v.modes.Length];
            var breath = new SynthClips.BandPass();
            float a = 1f - Mathf.Exp(-TwoPi * v.rumbleHz / Rate), low = 0f, lower = 0f, floor = 0f;
            for (int i = 0; i < count; i++)
            {
                low += a * (SynthClips.Noise() - low);
                lower += a * (low - lower);
                floor += 0.0085f * (lower - floor);         // about 60 Hz
                rumble[i] = lower - floor;
                float sum = 0f;
                for (int m = 0; m < modes.Length; m++) sum += modes[m].Step(SynthClips.Noise(), v.modes[m], 0.09f) / (1f + 0.3f * m);
                hollow[i] = sum;
                air[i] = breath.Step(SynthClips.Noise(), 650f, 1.4f);
            }
            float rr = BedRms(rumble), rh = BedRms(hollow), ra = BedRms(air);
            float[] raw = new float[count];
            for (int i = 0; i < count; i++)
                raw[i] = rumble[i] / rr * v.rumbleLevel + hollow[i] / rh * v.modeLevel + air[i] / ra * v.air;
            float[] d = Fold(raw, seconds, overlap);
            float bed = BedRms(d);

            // The drops: spread over the loop with a little jitter, so they come irregularly but never in a bunch.
            float[] dry = new float[d.Length];
            float slot = seconds / v.drips;
            for (int n = 0; n < v.drips; n++)
            {
                float at = (n + 0.15f + 0.7f * (float)rng.NextDouble()) * slot;
                float pitch = Mathf.Lerp(v.dripLow, v.dripHigh, (float)rng.NextDouble());
                // Most drops glide up (the trapped bubble closing), some down, over 10-50 ms.
                float glide = rng.NextDouble() < 0.7 ? Mathf.Lerp(0.3f, 0.7f, (float)rng.NextDouble()) : -Mathf.Lerp(0.15f, 0.3f, (float)rng.NextDouble());
                float glideSeconds = Mathf.Lerp(0.01f, 0.05f, (float)rng.NextDouble());
                WaterDrip(dry, (int)(at * Rate), Mathf.Lerp(0.5f, 1f, (float)rng.NextDouble()), pitch, glide, glideSeconds);
                if (rng.NextDouble() < 0.3)         // now and then a second, smaller drop just after
                    WaterDrip(dry, (int)((at + Mathf.Lerp(0.25f, 0.6f, (float)rng.NextDouble())) * Rate), 0.35f, pitch * 1.12f, glide, glideSeconds);
            }
            float[] wet = CaveEcho(dry, v.echoSeconds, v.reverbSeconds);
            // Muffle the drops (one pole, 6 kHz when near, 1.4 kHz far down) and mix in their echo.
            float cut = 1f - Mathf.Exp(-TwoPi * Mathf.Lerp(6000f, 1400f, v.dark) / Rate), dull = 0f, peak = 1e-6f;
            for (int i = 0; i < dry.Length; i++)
            {
                dull += cut * (dry[i] * (1f - v.wet) + wet[i] * v.wet * 2.5f - dull);
                dry[i] = dull;
                peak = Mathf.Max(peak, Mathf.Abs(dull));
            }
            for (int i = 0; i < d.Length; i++) d[i] += dry[i] / peak * v.dripLevel * bed;
            // A soft ceiling at four times the RMS: Clip scales to the peak, and this way the bed's loudness does not
            // hang on its one loudest noise peak (a rumble's peaks are random; this changes almost nothing else).
            float ceiling = 4f * BedRms(d);
            for (int i = 0; i < d.Length; i++) d[i] = ceiling * (float)System.Math.Tanh(d[i] / ceiling);
            return d;
        }

        /// <summary>
        /// A drop of water falling into a pool: a low, round "plip", one sine whose pitch glides by 'glide' (+0.5: half
        /// an octave-ish up, as the trapped bubble closes; negative: down) over 'glideSeconds', with a soft 2 ms start and
        /// no click, so it is nothing like the fire's snaps (broadband, unpitched). Wraps round the end (a loop).
        /// </summary>
        private static void WaterDrip(float[] data, int start, float level, float pitch, float glide, float glideSeconds)
        {
            int length = (int)(0.2f * Rate);
            double phase = 0;
            for (int j = 0; j < length; j++)
            {
                float t = j / (float)Rate;
                float f = pitch * (1f + glide * (1f - Mathf.Exp(-t * 3f / glideSeconds)));
                float v = SynthClips.Sine(ref phase, f) * Mathf.Clamp01(t / 0.002f) * Mathf.Exp(-t / 0.04f);
                data[(start + j) % data.Length] += v * level;
            }
        }

        /// <summary>
        /// The cave's answer to 'dry' (a loop): four early echoes at irregular multiples of 'echo' seconds, then a dense
        /// tail (four damped combs and two all-passes) that dies away in 'tail' seconds. Run twice round the loop and
        /// the second time kept, so the echo of what sounds near the loop's end is heard at its start.
        /// </summary>
        private static float[] CaveEcho(float[] dry, float echo, float tail)
        {
            int n = dry.Length;
            float[] wet = new float[n];
            int[] taps = { (int)(echo * Rate), (int)(echo * 1.63f * Rate), (int)(echo * 2.41f * Rate), (int)(echo * 3.37f * Rate) };
            float[] tapGain = { 0.45f, 0.3f, 0.2f, 0.12f };
            float[] combSeconds = { 0.0497f, 0.0631f, 0.0719f, 0.0853f };
            var combs = new float[4][];
            var combAt = new int[4];
            var combGain = new float[4];
            var combLow = new float[4];
            for (int c = 0; c < 4; c++)
            {
                combs[c] = new float[(int)(combSeconds[c] * 1.6f * Rate)];
                combGain[c] = Mathf.Pow(10f, -3f * combSeconds[c] * 1.6f / tail);
            }
            float[] pass1 = new float[(int)(0.0127f * Rate)], pass2 = new float[(int)(0.0041f * Rate)];
            int at1 = 0, at2 = 0;
            for (int i = 0; i < 2 * n; i++)
            {
                float early = 0f;
                for (int k = 0; k < taps.Length; k++) early += dry[((i - taps[k]) % n + n) % n] * tapGain[k];
                float input = dry[i % n] * 0.3f + early * 0.5f, late = 0f;
                for (int c = 0; c < 4; c++)
                {
                    float[] line = combs[c];
                    float out_ = line[combAt[c]];
                    combLow[c] += 0.25f * (out_ - combLow[c]);          // the rock swallows the highs first
                    line[combAt[c]] = input + combLow[c] * combGain[c];
                    combAt[c] = (combAt[c] + 1) % line.Length;
                    late += out_;
                }
                float b1 = pass1[at1], y1 = -0.6f * late + b1;
                pass1[at1] = late + 0.6f * y1;
                at1 = (at1 + 1) % pass1.Length;
                float b2 = pass2[at2], y2 = -0.6f * y1 + b2;
                pass2[at2] = y1 + 0.6f * y2;
                at2 = (at2 + 1) % pass2.Length;
                if (i >= n) wet[i - n] = early * 0.7f + y2 * 0.6f;
            }
            return wet;
        }

        private static float BedRms(float[] data)
        {
            double sum = 0;
            foreach (float x in data) sum += x * x;
            return Mathf.Max((float)System.Math.Sqrt(sum / Mathf.Max(1, data.Length)), 1e-9f);
        }

        /// <summary>The dark crystal cracks open from inside: glassy cracks, then light rushing upward.</summary>
        public static AudioClip CrystalCrack()
        {
            const float seconds = 3.2f;
            float[] d = SynthClips.Samples(seconds);
            var rush = new SynthClips.BandPass();
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                float up = rush.Step(SynthClips.Noise(), Mathf.Lerp(400f, 4200f, k * k), 0.5f) * Mathf.Sin(Mathf.Clamp01(k * 1.1f) * Mathf.PI) * Mathf.Clamp01((t - 0.3f) * 3f);
                d[i] = up * 0.6f;
            }
            // The cracks: sharp glassy ticks with a bell each, quicker and quicker.
            float at = 0.02f;
            for (int n = 0; n < 10; n++)
            {
                Bell(d, at, 2100f + 700f * Mathf.Sin(n * 2.9f), 0.35f, 18f, 0.25f);
                for (int i = (int)(at * Rate), j = 0; j < Rate / 60 && i < d.Length; i++, j++) d[i] += SynthClips.Noise() * Mathf.Exp(-j / 30f) * 0.6f;
                at += Mathf.Max(0.03f, 0.18f - n * 0.017f);
            }
            return SynthClips.Clip("QuestCrystalCrack", d, 0.7f);
        }

        /// <summary>The dawn: one held major chord that swells in and stays, with a soft high shimmer (begun on the final cast).</summary>
        public static AudioClip DawnChord()
        {
            const float seconds = 11f;
            float[] d = SynthClips.Samples(seconds);
            // D major spread wide: D3, A3, D4, F#4, A4, D5; each voice gently detuned and swelling at its own pace.
            float[] pitches = { 146.8f, 220f, 293.7f, 370f, 440f, 587.3f };
            float[] levels = { 0.5f, 0.45f, 0.4f, 0.32f, 0.28f, 0.18f };
            var phases = new double[pitches.Length * 2];
            var air = new SynthClips.BandPass();
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / seconds;
                float sum = 0f;
                for (int v = 0; v < pitches.Length; v++)
                {
                    float swell = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - v * 0.35f) / 3.5f));
                    sum += (SynthClips.Sine(ref phases[v * 2], pitches[v]) + SynthClips.Sine(ref phases[v * 2 + 1], pitches[v] * 1.003f)) * 0.5f * levels[v] * swell;
                }
                float shimmer = air.Step(SynthClips.Noise(), 5200f, 0.3f) * 0.08f * Mathf.Clamp01((t - 3f) / 3f);
                d[i] = (sum + shimmer) * (1f - Mathf.Clamp01((k - 0.8f) / 0.2f));
            }
            return SynthClips.Clip("QuestDawnChord", d, 0.55f);
        }
    }
}
