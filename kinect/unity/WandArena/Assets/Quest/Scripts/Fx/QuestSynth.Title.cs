using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The title's sounds (23 Nov): the rune circle's release at the start (QuestTitleFx.Burst.cs plays it at
    /// TitleStarted), and the prologue dragon's scream as it dives at the castle and its distant cry as it climbs away
    /// toward its lair (QuestTitleFx.Prologue.cs plays both from the dragon's own source), with the rush of air of its
    /// pass over the castle between them. The release and the rush are synthesised like the others (QuestSynth.cs); the
    /// scream and the cry are made in code from the fight's designed BossShriek (the same dragon's voice). The release
    /// is tuned to the title music (D minor: only D, E and A, which sit on every chord of its loop) and keeps the
    /// mystical palette: soft harmonic chimes (no inharmonic bell partials, which read as a cymbal), a breath of air, an
    /// open fifth swelling under it.
    /// </summary>
    public static partial class QuestSynth
    {
        /// <summary>Seconds into RuneRelease where the circle bursts (QuestTitleFx.Burst.cs: 0.55 s after TitleStarted).</summary>
        public const float RuneBurstAt = 0.55f;

        /// <summary>
        /// The rune circle's release (2.6 s, from TitleStarted): as the circle traces itself and flares, a breath of air
        /// is drawn in and rises, with five soft notes climbing with the trace (D5 A5 D6 E6 A6); at the burst (0.55 s) it
        /// lets go: an open fifth (D3, A3, D2 under them) swells up in 70 ms and fades as the sparks fly, a soft wide
        /// whoosh widens with the shock ring (falling from 2.2 kHz to 500 Hz), and a shimmer of chimes rises from D6 to
        /// A7 like the motes the letters dissolve into, thinning out; all in a light hall. Most of it is gone by 1.6 s,
        /// before the Keeper's first prologue line (1.8 s after TitleStarted).
        /// </summary>
        public static AudioClip RuneRelease()
        {
            const float seconds = 2.6f, b = RuneBurstAt;
            float[] d = SynthClips.Samples(seconds);
            var rng = new System.Random(4409);

            // ---- the gathering: air drawn in, rising in pitch and level, cut into the burst
            var gather = new SynthClips.BandPass();
            var gatherHigh = new SynthClips.BandPass();
            int gatherEnd = (int)((b + 0.08f) * Rate);
            for (int i = 0; i < gatherEnd; i++)
            {
                float t = i / (float)Rate, k = Mathf.Clamp01(t / b);
                float centre = Mathf.Lerp(420f, 2400f, k * k);
                float level = k * k * k * (t < b ? 1f : Mathf.Exp(-(t - b) / 0.025f));
                float n = SynthClips.Noise();
                d[i] += (gather.Step(n, centre, 0.55f) + 0.45f * gatherHigh.Step(n, centre * 1.6f, 0.7f)) * level * 0.32f;
            }
            float[] climb = { 587.33f, 880f, 1174.66f, 1318.51f, 1760f };     // D5 A5 D6 E6 A6
            for (int n = 0; n < climb.Length; n++) Chime(d, 0.03f + n * 0.09f, climb[n], 0.07f + 0.03f * n, 6f);

            // ---- the release
            float[] lows = { 73.42f, 146.83f, 220f, 293.66f, 440f };      // D2 D3 A3 D4 A4: open fifths, no third
            float[] lowLevel = { 0.2f, 0.5f, 0.34f, 0.24f, 0.08f };
            var phases = new double[lows.Length * 2];
            var whoosh = new SynthClips.BandPass();
            var whooshLow = new SynthClips.BandPass();
            var air = new SynthClips.BandPass();
            for (int i = (int)(b * Rate); i < d.Length; i++)
            {
                float t = i / (float)Rate - b;
                float swell = Mathf.SmoothStep(0f, 1f, t / 0.07f) * Mathf.Exp(-t / 0.42f);
                float sum = 0f;
                for (int v = 0; v < lows.Length; v++)
                    sum += (SynthClips.Sine(ref phases[v * 2], lows[v]) + SynthClips.Sine(ref phases[v * 2 + 1], lows[v] * 1.004f)) * 0.5f * lowLevel[v];
                // the whoosh: a soft, wide band of air widening out with the shock ring
                float wk = Mathf.Sqrt(Mathf.Clamp01(t / 0.8f));
                float n = SynthClips.Noise();
                float w = (whoosh.Step(n, Mathf.Lerp(2200f, 500f, wk), 0.9f) + 0.6f * whooshLow.Step(n, Mathf.Lerp(700f, 260f, wk), 1f))
                          * Mathf.Clamp01(t / 0.015f) * Mathf.Exp(-t / 0.26f);
                float a = air.Step(n, 5000f, 0.4f) * Mathf.Clamp01(t / 0.05f) * Mathf.Exp(-t / 0.35f);
                d[i] += sum * swell * 0.5f + w * 0.34f + a * 0.035f;
            }
            // the release's own chord, rung once (D5 A5 E6), then the shimmer: chimes rising from the burst, quick at
            // first, then thinning, the high ones softer
            Chime(d, b, 587.33f, 0.11f, 3.2f);
            Chime(d, b + 0.006f, 880f, 0.1f, 3.4f);
            Chime(d, b + 0.012f, 1318.51f, 0.08f, 3.8f);
            float[] shimmer = { 1174.66f, 1318.51f, 1760f, 2349.32f, 2637.02f, 3520f };     // D6 E6 A6 D7 E7 A7
            float at = b + 0.01f;
            for (int n = 0; n < 16; n++)
            {
                int step = Mathf.Min(shimmer.Length - 1, n * shimmer.Length / 11 + (rng.NextDouble() < 0.3 ? 1 : 0));
                float level = 0.16f * (1f - 0.09f * step) * (n < 11 ? 1f : 0.6f);
                Chime(d, at, shimmer[step], level, Mathf.Lerp(4.5f, 8f, step / 5f));
                at += (n < 11 ? 0.035f : 0.09f) * (0.7f + 0.6f * (float)rng.NextDouble());
            }
            float[] wet = Room(d, 1.3f, 0.32f, 0.45f, 0f);
            // the last chimes and the hall's tail are out by the clip's end
            int fadeFrom = (int)((seconds - 0.7f) * Rate);
            for (int i = fadeFrom; i < wet.Length; i++) wet[i] *= Mathf.Clamp01(1f - (i - fadeFrom) / (float)(wet.Length - fadeFrom));
            return SynthClips.Clip("QuestRuneRelease", wet, 0.78f);
        }

        /// <summary>
        /// A soft chime: a sine with its 2nd and 3rd harmonics (harmonic, so it rings like a harp or a tamed celesta, not
        /// a bell or a cymbal), up in 4 ms, dying away at 'decay' per second; the harmonics die faster than the tone.
        /// </summary>
        private static void Chime(float[] data, float at, float pitch, float level, float decay)
        {
            int start = (int)(at * Rate);
            int length = Mathf.Min(data.Length - start, (int)(7f / decay * Rate));
            double p1 = 0, p2 = 0, p3 = 0;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)Rate;
                float body = Mathf.Exp(-t * decay);
                data[start + i] += (SynthClips.Sine(ref p1, pitch) + 0.22f * SynthClips.Sine(ref p2, pitch * 2f) * body
                                    + 0.06f * SynthClips.Sine(ref p3, pitch * 3f) * body * body) * body * level * Mathf.Clamp01(t / 0.004f);
            }
        }

        /// <summary>
        /// The prologue scream's shape, made to fit the Keeper's pause after "came" ("Then the dragon came." ... "It tore
        /// the light ...": the nasal of "came" fades until 1.97 s, "It" begins at 2.30 s; QuestTitleFx.Prologue.cs starts
        /// the scream 30 ms after the nasal has faded): it rises over ScreamRiseSeconds (polish, 23 Nov: begun at full
        /// level over the nasal's tail, it turned "came" into "cave" or "King"), is at its full level until
        /// ScreamFullSeconds (80 ms before "It"), then the jaw closes over ScreamCloseSeconds (about 15 dB down as "It"
        /// begins, and dipped under it besides), then a short breath of a tail (ScreamTailSeconds) under his words.
        /// (24 Nov: begun 40 ms sooner and held 40 ms longer than the first fit, about 0.25 s at full level.)
        /// </summary>
        public const float ScreamRiseSeconds = 0.07f, ScreamFullSeconds = 0.22f, ScreamCloseSeconds = 0.12f, ScreamTailSeconds = 0.18f;

        /// <summary>
        /// The prologue dragon's scream as it dives at the castle (beat 3, in the pause of the Keeper's line): one short,
        /// whole call that ends by itself as he speaks again (polish, 23 Nov: the fight's 2.9 s shriek was dipped under his
        /// next words after 0.45 s and sounded turned down). Made from its shriek ('call': the designed BossShriek, else
        /// the synthesised BossRoar), evened out by a gentle compressor (about 2:1, 5 ms attack, 150 ms release) so it
        /// comes about 3 dB louder at the same peak: its first cry (the bright, rising one) from just before its attack,
        /// rising in over ScreamRiseSeconds; after ScreamFullSeconds the jaw closes over ScreamCloseSeconds: the pitch
        /// sinks about 4 semitones, it darkens (a low-pass closing from 9 kHz to 1.5 kHz) and falls 20 dB, then fades
        /// away in a breath. Null if the call cannot be read.
        /// </summary>
        public static AudioClip DragonScream(AudioClip call)
        {
            float[] src = ReadMono(call, 1f, 10f, 0f, 0f, out int n);
            if (src == null) return null;
            Compress(src, n, 0.5f, 0.005f, 0.15f);
            // where its cry begins: 15 ms before the first 10 ms within 6 dB of its loudest
            double at = Mathf.Max(0, Attack(src, n, 6f) - (int)(0.015f * Rate));
            int total = (int)((ScreamFullSeconds + ScreamCloseSeconds + ScreamTailSeconds) * Rate);
            var d = new float[total];
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < total; i++)
            {
                float t = i / (float)Rate;
                float rise = Mathf.SmoothStep(0f, 1f, t / ScreamRiseSeconds);
                float close = Mathf.SmoothStep(0f, 1f, (t - ScreamFullSeconds) / ScreamCloseSeconds);
                float after = Mathf.Max(0f, t - ScreamFullSeconds - ScreamCloseSeconds);
                float s = Read(src, n, at);
                at += Mathf.Lerp(1f, 0.8f, close) - 0.3f * after;
                float lk = 1f - Mathf.Exp(-TwoPi * Mathf.Lerp(9000f, 1500f, close) / Rate);
                lp1 += lk * (s - lp1);
                lp2 += lk * (lp1 - lp2);
                d[i] = lp2 * rise * Mathf.Pow(10f, (-20f * close - 120f * after) / 20f);
            }
            return SynthClips.Clip("QuestDragonScream", d, 0.95f);
        }

        // A sample between two (linear); 0 outside the first n.
        private static float Read(float[] d, int n, double at)
        {
            int j = (int)at;
            if (at < 0 || j + 1 >= n) return 0f;
            float f = (float)(at - j);
            return d[j] + (d[j + 1] - d[j]) * f;
        }

        // The first sample of the first 10 ms block within 'rangeDb' of the loudest block (of the first n samples).
        private static int Attack(float[] d, int n, float rangeDb)
        {
            int block = Rate / 100, blocks = n / block;
            var level = new float[blocks];
            float top = 0f;
            for (int k = 0; k < blocks; k++)
            {
                double sum = 0;
                for (int i = k * block; i < (k + 1) * block; i++) sum += d[i] * d[i];
                level[k] = (float)System.Math.Sqrt(sum / block);
                top = Mathf.Max(top, level[k]);
            }
            float floor = top * Mathf.Pow(10f, -rangeDb / 20f);
            for (int k = 0; k < blocks; k++) if (level[k] >= floor) return k * block;
            return 0;
        }

        /// <summary>
        /// The rush of air as the prologue dragon glides low over the castle (QuestTitleFx.Prologue.cs holds it by the
        /// dragon's nearness, so it swells and fades with the pass, under the Keeper's words): wind over wide wings, a soft
        /// band of air near 420 Hz over a deeper one near 170 Hz, slowly gusting, the membranes fluttering a little, a
        /// faint edge near 1.1 kHz so laptop speakers carry it; nothing that reaches into his consonants. Loops (2.5 s).
        /// </summary>
        public static AudioClip DragonPassRush()
        {
            const float seconds = 2.5f, overlap = 0.75f;
            // sized from the two lengths apart (as Fold reads it), so float rounding can never leave it a sample short
            var raw = new float[(int)(seconds * Rate) + (int)(overlap * Rate)];
            var air = new SynthClips.BandPass();
            var deep = new SynthClips.BandPass();
            var edge = new SynthClips.BandPass();
            var rng = new System.Random(5531);      // its own noise: the shared one's sequence (the clips made after it) stays as it was
            float k = 1f - Mathf.Exp(-TwoPi * 1300f / Rate), lp1 = 0f, lp2 = 0f, lp3 = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                float gust = 0.72f + 0.28f * Mathf.Sin(t * 2.7f + 0.4f) * Mathf.Sin(t * 1.1f + 1.3f);
                float flutter = 1f + 0.1f * Mathf.Sin(TwoPi * 9.5f * t) * Mathf.Sin(t * 1.7f);
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float x = air.Step(n, 420f + 60f * Mathf.Sin(t * 1.9f), 0.8f) + 0.8f * deep.Step(n, 170f, 0.9f)
                          + 0.14f * edge.Step(n, 1100f + 150f * Mathf.Sin(t * 2.3f), 0.6f);
                // three gentle low-passes at 1.3 kHz: the band's skirts (white noise through it) kept out of his words
                lp1 += k * (x - lp1);
                lp2 += k * (lp1 - lp2);
                lp3 += k * (lp2 - lp3);
                raw[i] = lp3 * gust * flutter;
            }
            return SynthClips.Clip("QuestDragonPassRush", Fold(raw, seconds, overlap), 0.6f, false);
        }

        /// <summary>
        /// The prologue dragon's distant cry as it climbs away toward its lair (beat 3, after the Keeper's last word): its
        /// shriek ('call': the designed BossShriek, else the synthesised BossRoar) far off: a little lower (0.93: it flies
        /// away), cut to a shorter call (the jaw seems to close sooner), its growl gone under the distance (two high-passes
        /// at 260 Hz: what carries is the high cry, which a laptop's speakers also play) and its top darkened (two
        /// low-passes at 2.6 kHz), then answered by the mountains: two darker echoes (0.43 s, 0.97 s later) in the
        /// valley's long, soft air. Null if the call's samples cannot be read.
        /// </summary>
        public static AudioClip DragonFarCry(AudioClip call)
        {
            float[] d = ReadMono(call, 0.93f, 1.6f, 0.55f, 1.6f, out int n);
            if (d == null) return null;
            float lp1 = 0f, lp2 = 0f, hp1 = 0f, hp2 = 0f;
            float lpK = 1f - Mathf.Exp(-TwoPi * 2600f / Rate), hpK = 1f - Mathf.Exp(-TwoPi * 260f / Rate);
            for (int i = 0; i < n; i++)
            {
                lp1 += lpK * (d[i] - lp1);
                lp2 += lpK * (lp1 - lp2);
                hp1 += hpK * (lp2 - hp1);
                float h = lp2 - hp1;
                hp2 += hpK * (h - hp2);
                d[i] = h - hp2;
            }
            // the mountains answer, darker each time
            var echoed = (float[])d.Clone();
            Echo(echoed, d, n, 0.43f, 0.34f, 1600f);
            Echo(echoed, d, n, 0.97f, 0.17f, 1100f);
            float[] wet = Room(echoed, 2.2f, 0.4f, 0.55f, 0f);
            int fadeFrom = wet.Length - (int)(0.5f * Rate);
            for (int i = Mathf.Max(0, fadeFrom); i < wet.Length; i++) wet[i] *= (wet.Length - i) / (float)(wet.Length - fadeFrom);
            return SynthClips.Clip("QuestDragonFarCry", wet, 0.8f);
        }

        /// <summary>
        /// A clip's samples as mono at our rate, played at 'pitch' (above 1 higher and shorter), at most 'seconds' of
        /// it, the last 'fade' seconds of those faded out, with 'tail' seconds of silence after it (n = the samples read).
        /// Null if the clip cannot be read (QuestAudio passes a loaded, decompressed one).
        /// </summary>
        private static float[] ReadMono(AudioClip clip, float pitch, float seconds, float fade, float tail, out int n)
        {
            n = 0;
            if (clip == null || clip.samples <= 1) return null;
            int channels = Mathf.Max(1, clip.channels);
            var raw = new float[clip.samples * channels];
            if (!clip.GetData(raw, 0)) return null;
            float step = clip.frequency / (float)Rate * pitch;
            n = Mathf.Min((int)(seconds * Rate), (int)((clip.samples - 1) / step));
            float length = n / (float)Rate;
            var d = new float[n + (int)(tail * Rate)];
            for (int i = 0; i < n; i++)
            {
                float x = i * step;
                int j = (int)x;
                float f = x - j, s = 0f;
                for (int c = 0; c < channels; c++)
                {
                    float s0 = raw[j * channels + c], s1 = raw[(j + 1) * channels + c];
                    s += s0 + (s1 - s0) * f;
                }
                s /= channels;
                if (fade > 0f) s *= Mathf.SmoothStep(1f, 0f, (i / (float)Rate - (length - fade)) / fade);
                d[i] = s;
            }
            return d;
        }

        // A gentle compressor over the first n samples: the level (a peak follower, 'attack' and 'release' seconds) above
        // a twentieth of its loudest is brought toward it by 'amount' (0.5: about 2:1).
        private static void Compress(float[] d, int n, float amount, float attack, float release)
        {
            var level = new float[n];
            float env = 0f, top = 1e-6f;
            float a = 1f - Mathf.Exp(-1f / (attack * Rate)), r = 1f - Mathf.Exp(-1f / (release * Rate));
            for (int i = 0; i < n; i++)
            {
                float x = Mathf.Abs(d[i]);
                env += (x > env ? a : r) * (x - env);
                level[i] = env;
                top = Mathf.Max(top, env);
            }
            for (int i = 0; i < n; i++) d[i] *= Mathf.Pow(Mathf.Max(level[i], top * 0.05f) / top, -amount);
        }

        /// <summary>
        /// How loud a voice is, as a plain function: per block (blocksPerSecond of them a second) of the first 'length'
        /// values of 'data' (a buffer reused for clips of any length), the block's level (RMS over the channels) in dB
        /// under the loudest block's (0 there, -200 where it is silent, all -200 for a silent clip). QuestTitleFx reads the
        /// Keeper's lines with it (100 a second): his words (within 22 dB), the pauses between them for the dragon's voice,
        /// and where the words at the pause really end and begin (40 dB).
        /// </summary>
        public static float[] BlockLevels(float[] data, int length, int channels, int frequency, int blocksPerSecond)
        {
            channels = Mathf.Max(1, channels);
            int frames = Mathf.Min(length, data.Length) / channels, block = Mathf.Max(1, frequency / Mathf.Max(1, blocksPerSecond));
            int n = (frames + block - 1) / block;
            var level = new float[n];
            float loudest = 0f;
            for (int b = 0; b < n; b++)
            {
                double sum = 0;
                int from = b * block, to = Mathf.Min(frames, from + block);
                for (int i = from * channels; i < to * channels; i++) sum += data[i] * data[i];
                level[b] = (float)System.Math.Sqrt(sum / Mathf.Max(1, (to - from) * channels));
                loudest = Mathf.Max(loudest, level[b]);
            }
            for (int b = 0; b < n; b++)
                level[b] = loudest > 0f && level[b] > 0f ? Mathf.Max(-200f, 20f * Mathf.Log10(level[b] / loudest)) : -200f;
            return level;
        }

        // Adds 'source' (its first 'length' samples) 'delay' seconds later at 'level', through a one-pole low-pass at 'hz'.
        private static void Echo(float[] into, float[] source, int length, float delay, float level, float hz)
        {
            int offset = (int)(delay * Rate);
            float k = 1f - Mathf.Exp(-TwoPi * hz / Rate), lp = 0f;
            for (int i = 0; i < length && i + offset < into.Length; i++)
            {
                lp += k * (source[i] - lp);
                into[i + offset] += lp * level;
            }
        }
    }
}
