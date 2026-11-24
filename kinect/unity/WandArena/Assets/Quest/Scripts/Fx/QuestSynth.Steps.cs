using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The footsteps. Two sources, chosen by <see cref="UseRecordedSteps"/>:
    ///  - synthesised (the default): <see cref="SynthStep"/>, a step on stone as a real one is built: a short bright heel
    ///    strike, the toe 50-80 ms later, a scuff and a little grit, only a hint of low weight, in a stone hall's echo;
    ///    on the plank a sharp tock and the plank's low ringing. Band profile, decay and (wood) resonances lie within
    ///    those of real recorded steps (the old step was a dry 90-140 Hz thump: "a sack hitting the floor").
    ///    Six variants on stone, three on wood, never the same one twice running.
    ///    The design and its measurements: scratchpad steps-tools/synth_step.py (the same arithmetic).
    ///  - recorded (CC0; CREDITS.md "Footsteps"): WAV files in Assets/Quest/Audio/Steps/Resources/QuestSteps/,
    ///    StepStone1-6 (odd = left foot, even = right) and StepWood1-3. A missing file falls back to the synthesised ones.
    /// QuestTravelFx gives the left foot pitch 0.95 and the right 1.05: with the recordings a pitch below 1 takes a
    /// left-foot file. The pitch is kept only as a slight variation (the steps carry their own).
    /// </summary>
    public static partial class QuestSynth
    {
        /// <summary>False: the synthesised steps; true: the recordings (if their files are there).</summary>
        public static bool UseRecordedSteps = false;

        /// <summary>Resources.Load path prefix of the recorded footsteps (Assets/Quest/Audio/Steps/Resources/QuestSteps/).</summary>
        public const string StepsFolder = "QuestSteps/";

        /// <summary>Every recorded footstep file (without .wav). QuestAudioImport (Editor/Fx) gives them their import settings.</summary>
        public static readonly string[] StepNames =
        {
            "StepStone1", "StepStone2", "StepStone3", "StepStone4", "StepStone5", "StepStone6",
            "StepWood1", "StepWood2", "StepWood3",
        };

        private static AudioClip[] stoneSteps, woodSteps, synthStone, synthWood;
        private static int lastStone = -1, lastWood = -1;

        /// <summary>One synthesised step on stone (the fallback clip QuestAudio keeps for QuestSfx.Step).</summary>
        public static AudioClip Step() => SynthStep(1001, false);

        /// <summary>One synthesised step on the plank bridge (the fallback for QuestSfx.StepWood).</summary>
        public static AudioClip WoodStep() => SynthStep(2001, true);

        /// <summary>
        /// Puts a footstep into 'clip' (on wood for the bridge): a recording if <see cref="UseRecordedSteps"/> and the
        /// files are there, else one of the synthesised variants; narrows the pitch to a slight variation.
        /// </summary>
        public static void FootstepClip(bool onWood, ref AudioClip clip, ref float pitch)
        {
            AudioClip[] pool = null;
            bool recorded = false;
            if (UseRecordedSteps)
            {
                LoadRecordedSteps();
                pool = onWood ? woodSteps : stoneSteps;
                recorded = pool.Length > 0;
            }
            if (!recorded)
            {
                LoadSynthSteps();
                pool = onWood ? synthWood : synthStone;
            }
            int pick;
            if (recorded && !onWood && pool.Length == 6)
            {
                int side = pitch < 1f ? 0 : 1;                    // left foot: StepStone1, 3, 5; right: 2, 4, 6
                do pick = side + 2 * Random.Range(0, 3); while (pick == lastStone);
                lastStone = pick;
            }
            else if (onWood)
            {
                do pick = Random.Range(0, pool.Length); while (pool.Length > 1 && pick == lastWood);
                lastWood = pick;
            }
            else
            {
                do pick = Random.Range(0, pool.Length); while (pool.Length > 1 && pick == lastStone);
                lastStone = pick;
            }
            clip = pool[pick];
            pitch = 1f + (pitch - 1f) * 0.3f;
        }

        private static void LoadRecordedSteps()
        {
            if (stoneSteps != null && (stoneSteps.Length == 0 || stoneSteps[0] != null)) return;     // null again if Unity unloaded them
            var stone = new System.Collections.Generic.List<AudioClip>();
            var wood = new System.Collections.Generic.List<AudioClip>();
            foreach (string name in StepNames)
            {
                AudioClip clip = Resources.Load<AudioClip>(StepsFolder + name);
                if (clip == null) continue;
                (name.StartsWith("StepWood") ? wood : stone).Add(clip);
            }
            stoneSteps = stone.ToArray();
            woodSteps = wood.ToArray();
        }

        private static void LoadSynthSteps()
        {
            if (synthStone != null && synthStone[0] != null) return;
            synthStone = new AudioClip[6];
            for (int i = 0; i < synthStone.Length; i++) synthStone[i] = SynthStep(1001 + i, false);
            synthWood = new AudioClip[3];
            for (int i = 0; i < synthWood.Length; i++) synthWood[i] = SynthStep(2001 + i, true);
        }

        /// <summary>
        /// A footstep. Stone: heel strike (band-passed noise round 1.5-1.9 kHz, 11 ms), a tiny click, the body (560-760 Hz
        /// and 260 Hz, 20-30 ms), a hint of weight (a 165 -> 110 Hz sine, 16 ms), the toe 52-82 ms later, a scuff
        /// (2.6-3.4 kHz) and 3-6 grains of grit, in a stone hall (a small reverb, RT60 0.75 s: the old step was dry, and a
        /// real step indoors rings: 20 dB down after 70-170 ms, 40 dB after 260-310 ms). Wood (the plank over the chasm):
        /// a sharp tock (1.2-1.6 kHz, 4 ms), a short body and the plank's three low modes (108-128 Hz and about 1.5 and
        /// 1.9 times that, 26-42 ms), as measured in recorded steps on planks; less toe and scuff, no grit, the cave's
        /// lighter echo. Peak 0.5. 'seed' picks the variant. The design and its measurements: steps-tools/synth_step.py.
        /// </summary>
        public static AudioClip SynthStep(int seed, bool wood)
        {
            var rnd = new System.Random(seed);
            float U(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            float[] d = SynthClips.Samples(0.26f);
            float toe = U(0.052f, 0.082f);
            float heelF = wood ? U(1200f, 1600f) : U(1450f, 1900f);
            Biquad heel = Biquad.Band(heelF, 0.9f), click = Biquad.High(4200f, 0.7f);
            Biquad body = Biquad.Band(wood ? U(330f, 430f) : U(560f, 760f), 1.1f), low = Biquad.Band(wood ? 190f : 260f, 1f);
            Biquad toeBand = Biquad.Band(heelF * U(1.08f, 1.25f), 1f), toeBody = Biquad.Band(wood ? 520f : 950f, 1.1f);
            Biquad scuff = Biquad.Band(U(2600f, 3400f), 0.7f), grit = Biquad.Band(4300f, 1.4f);
            var grains = new float[rnd.Next(3, 7)];
            for (int g = 0; g < grains.Length; g++) grains[g] = U(0f, 0.11f);
            float toeAmp = U(0.45f, 0.65f);
            float f1 = U(108f, 128f);
            float[] modeF = { f1, f1 * U(1.42f, 1.55f), f1 * U(1.8f, 1.95f) }, modeA = { 0.13f, 0.09f, 0.06f }, modeT = { 0.042f, 0.034f, 0.026f };
            var modePhase = new double[3];
            double weight = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float w = (float)(rnd.NextDouble() * 2.0 - 1.0);
                float s = heel.Step(w) * Mathf.Exp(-t / (wood ? 0.004f : 0.011f))
                        + click.Step(w) * (wood ? 0.08f : 0.16f) * Mathf.Exp(-t / 0.0025f)
                        + body.Step(w) * (wood ? 0.35f : 0.85f) * Mathf.Exp(-t / (wood ? 0.012f : 0.028f))
                        + low.Step(w) * (wood ? 0.15f : 0.45f) * Mathf.Exp(-t / 0.022f);
                weight += TwoPi * (110f + 55f * Mathf.Exp(-t / 0.01f)) / Rate;
                s += (float)System.Math.Sin(weight) * 0.12f * Mathf.Exp(-t / 0.016f);
                if (wood)
                {
                    for (int m = 0; m < 3; m++)
                    {
                        modePhase[m] += TwoPi * modeF[m] / Rate;
                        s += (float)System.Math.Sin(modePhase[m]) * modeA[m] * 4f * Mathf.Exp(-t / modeT[m]) * Mathf.Min(1f, t / 0.002f);
                    }
                }
                if (t >= toe)
                {
                    float u = t - toe;
                    s += (toeBand.Step(w) * toeAmp * Mathf.Exp(-u / 0.009f) + toeBody.Step(w) * 0.22f * Mathf.Exp(-u / 0.02f)) * (wood ? 0.5f : 1f);
                }
                if (t > 0.02f && t < 0.13f)
                {
                    float k = Mathf.Sin(Mathf.PI * (t - 0.02f) / 0.11f);
                    s += scuff.Step(w) * (wood ? 0.05f : 0.11f) * k * k;
                }
                float gs = 0f;
                foreach (float gt in grains) gs += Mathf.Exp(-Mathf.Abs(t - gt) / 0.0008f);
                s += grit.Step(w) * (wood ? 0f : 0.24f) * gs;
                d[i] = s;
            }
            d = wood ? Room(d, 0.45f, 0.22f) : Room(d, 0.75f, 0.5f);
            return SynthClips.Clip((wood ? "QuestStepWood" : "QuestStep") + seed, d, 0.5f);
        }

        /// <summary>
        /// A small Schroeder reverb: four parallel damped combs (29.7-43.7 ms, -60 dB after 'rt60' s) and two series
        /// allpasses (5 and 1.7 ms). Returns dry + wet * reverb, 'tail' seconds longer than the input.
        /// </summary>
        private static float[] Room(float[] dry, float rt60, float wet, float damp = 0.35f, float tail = 0.5f)
        {
            int n = dry.Length + (int)(tail * Rate);
            var x = new float[n];
            System.Array.Copy(dry, x, dry.Length);
            var o = new float[n];
            foreach (float ms in new[] { 29.7f, 37.1f, 41.1f, 43.7f })
            {
                int len = (int)(ms * Rate / 1000f);
                float g = Mathf.Pow(10f, -3f * (ms / 1000f) / rt60);
                var buf = new float[len];
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float y = buf[i % len];
                    lp = y * (1f - damp) + lp * damp;
                    buf[i % len] = x[i] + lp * g;
                    o[i] += y * 0.25f;
                }
            }
            foreach (float ms in new[] { 5f, 1.7f })
            {
                int len = (int)(ms * Rate / 1000f);
                var buf = new float[len];
                for (int i = 0; i < n; i++)
                {
                    float b = buf[i % len];
                    float y = -0.7f * o[i] + b;
                    buf[i % len] = o[i] + 0.7f * y;
                    o[i] = y;
                }
            }
            for (int i = 0; i < n; i++) o[i] = x[i] + wet * o[i];
            return o;
        }

        /// <summary>An RBJ biquad (band-pass with 0 dB peak, or high-pass). A struct: keep it in a local and call Step.</summary>
        private struct Biquad
        {
            private float b0, b1, b2, a1, a2, x1, x2, y1, y2;

            public static Biquad Band(float f, float q) => Make(f, q, true);
            public static Biquad High(float f, float q) => Make(f, q, false);

            private static Biquad Make(float f, float q, bool band)
            {
                float w = TwoPi * f / Rate, a = Mathf.Sin(w) / (2f * q), c = Mathf.Cos(w), a0 = 1f + a;
                var b = new Biquad();
                if (band) { b.b0 = a / a0; b.b1 = 0f; b.b2 = -a / a0; }
                else { b.b0 = (1f + c) / 2f / a0; b.b1 = -(1f + c) / a0; b.b2 = (1f + c) / 2f / a0; }
                b.a1 = -2f * c / a0;
                b.a2 = (1f - a) / a0;
                return b;
            }

            public float Step(float x)
            {
                float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }
    }
}
