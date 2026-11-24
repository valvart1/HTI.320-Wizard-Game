using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The start (TitleStarted), on the clock from that event:
    ///   0.00 - 0.40  the circle traces itself bright from the top, clockwise (if nobody stood ready it draws in at once)
    ///   0.38 - 0.70  it flares: a flash at its middle, the title's flare volume (bloom up)
    ///   0.55         it bursts: sparks in the four spells' colours fly out from the ring, a shock ring widens
    ///   0.30 - 1.30  the title dissolves from the left into silver motes (the subtitle a little before it)
    ///   0.60 - 3.20  the dive (GAMEPLAY moves the camera): speed streaks and wind-borne motes, as fast as the camera
    ///   2.20 - 3.10  the sky's dressing and the grade fade out, under the dive's fade to black (after a skip during the
    ///                burst they stay until TitleEnded, see DiveAt in QuestTitleFx.Prologue.cs)
    /// The sound (23 Nov): QuestSfx.RuneRelease (QuestSynth.Title.cs) from TitleStarted, on the same clock: air drawn in
    /// and notes climbing with the trace, the release at the burst (0.55, QuestSynth.RuneBurstAt): a low swell, a soft
    /// whoosh with the shock ring and chimes rising like the motes; tuned to the title music, gone before the Keeper's
    /// first prologue line.
    /// </summary>
    public partial class QuestTitleFx
    {
        [Header("The start")]
        [Tooltip("Sparks per spell colour at the burst, and white ones from the whole ring.")]
        public int sparksPerRune = 42;
        public int whiteSparks = 36;
        [Tooltip("At most this many motes from the title as it dissolves (and a quarter of it from the subtitle).")]
        public int maxMotes = 520;
        [Tooltip("Particle colours are 8-bit: the brightness is in the materials (M_QTitleMote, M_QTitleSpark).")]
        public Color moteColor = new Color(0.78f, 0.84f, 1f, 1f);
        public Color sparkWhite = new Color(0.9f, 0.86f, 1f, 1f);
        [Tooltip("The release's sound (QuestSfx.RuneRelease), played from the circle as the start begins.")]
        [Range(0f, 1f)] public float releaseVolume = 0.9f;

        private float startedAt = -1f;
        private bool burstDone;
        private int letterCursor, subtitleCursor;
        private Vector3 lastEye;
        private bool hasLastEye;
        private float diveSpeed;            // the camera's speed, smoothed (m/s)
        private float windCarry;            // fractional wind motes left over between frames
        private float revealAtStart;        // how far the circle had drawn itself in at TitleStarted

        private bool Started => startedAt >= 0f;

        /// <summary>How far the title has dissolved (0..1).</summary>
        private float Dissolved => Started ? Smooth01((Time.time - startedAt - 0.3f) / 1.0f) : 0f;

        /// <summary>The prompts leave as the trace begins.</summary>
        private float PromptsOut => Started ? Smooth01((Time.time - startedAt) / 0.25f) : 0f;

        private static readonly int TraceId = Shader.PropertyToID("_Trace");
        private static readonly int FlareId = Shader.PropertyToID("_Flare");
        private static readonly int BurstId = Shader.PropertyToID("_Burst");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");

        private void ResetBurst()
        {
            startedAt = -1f;
            burstDone = false;
            letterCursor = subtitleCursor = 0;
            hasLastEye = false;
            diveSpeed = 0f;
            windCarry = 0f;
            if (lettersMat != null) { lettersMat.SetFloat(DissolveId, 0f); lettersMat.SetFloat(FormId, 0f); }
            if (subtitleMat != null) { subtitleMat.SetFloat(DissolveId, 0f); subtitleMat.SetFloat(FormId, 0f); }
            if (circleMat != null)
            {
                circleMat.SetFloat(TraceId, 0f);
                circleMat.SetFloat(FlareId, 0f);
                circleMat.SetFloat(BurstId, 0f);
                circleMat.SetFloat(AlphaId, 0f);
                circleMat.SetFloat(RevealId, 0f);
            }
            if (letters != null) letters.enabled = true;
            if (subtitle != null) subtitle.enabled = true;
            if (flash != null) flash.enabled = false;
            if (shockwave != null) shockwave.enabled = false;
            if (sparks != null) sparks.Clear();
            if (motes != null) motes.Clear();
            if (streaks != null) streaks.Clear();
        }

        private void OnStarted()
        {
            if (!showing || Started) return;
            startedAt = Time.time;
            // Nobody stood ready (the operator's Enter), or the circle was still drawing itself in: the trace draws
            // the rest of it as it runs (Burst).
            revealAtStart = EaseOut(reveal);
            reveal = 1f;
            if (circleMat != null) circleMat.SetFloat(AlphaId, 1f);
            if (circle != null) circle.enabled = true;
            // its sound runs on the burst's clock: the release at QuestSynth.RuneBurstAt, as the circle bursts (Burst)
            Vector3 from = circle != null ? circle.transform.position : viewCamera != null ? viewCamera.transform.position : transform.position;
            QuestAudio.Play(QuestSfx.RuneRelease, from, releaseVolume);
        }

        private void Burst(float t, float dt)
        {
            // ---- the circle: trace, flare, burst
            float trace = Mathf.Clamp01(t / 0.4f);
            trace = trace * trace * (3f - 2f * trace) * 0.35f + trace * 0.65f;      // a quick start, no stop at the end
            float flareAmount = Bump(t, 0.36f, 0.5f, 0.78f);
            float burst = Mathf.Clamp01((t - 0.55f) / 0.5f);
            if (circleMat != null)
            {
                circleMat.SetFloat(TraceId, t < 0.4f ? trace : 1f);
                circleMat.SetFloat(RevealId, Mathf.Max(revealAtStart, (t < 0.4f ? trace : 1f) / 1.08f + 0.01f));
                circleMat.SetFloat(FlareId, flareAmount * 1.6f);
                circleMat.SetFloat(BurstId, burst);
                circleMat.SetFloat(AlphaId, 1f - Smooth01((t - 0.62f) / 0.45f));
            }
            if (circle != null) circle.enabled = t < 1.1f;
            if (!burstDone && t >= 0.55f)
            {
                burstDone = true;
                EmitSparks();
            }
            if (flash != null)
            {
                float f = Bump(t, 0.34f, 0.5f, 0.9f);
                flash.enabled = f > 0f;
                if (flashMat != null) flashMat.SetColor(ColorId, new Color(1.6f, 1.35f, 2.6f, 1f) * (f * 0.55f));
            }
            if (shockwave != null && circle != null)
            {
                float s = Mathf.Clamp01((t - 0.55f) / 0.7f);
                shockwave.enabled = t >= 0.55f && s < 1f;
                float ring = circle.transform.localScale.x * 94f / 120f;
                shockwave.transform.localScale = Vector3.one * ring * Mathf.Lerp(1.05f, 2.4f, EaseOut(s));
                if (shockMat != null) shockMat.SetColor(ColorId, new Color(1.2f, 1.0f, 2.2f, 1f) * ((1f - s) * (1f - s) * 0.8f));
            }
            if (flare != null) flare.weight = Bump(t, 0.32f, 0.5f, 1.1f);

            // ---- the letters dissolve into motes
            float dissolve = Dissolved;
            float subDissolve = Smooth01((t - 0.2f) / 0.75f);
            if (lettersMat != null) lettersMat.SetFloat(DissolveId, dissolve);
            if (subtitleMat != null) subtitleMat.SetFloat(DissolveId, subDissolve);
            if (letters != null) letters.enabled = dissolve < 1f;
            if (subtitle != null) subtitle.enabled = subDissolve < 1f;
            if (glowMat != null) glowMat.SetFloat(FadeId, 1f - dissolve);
            EmitMotes(letters, letterPoints, lettersExtent, dissolve, ref letterCursor, maxMotes, 1f);
            EmitMotes(subtitle, subtitlePoints, subtitleExtent, subDissolve, ref subtitleCursor, maxMotes / 4, 0.6f);

            // ---- the dive: streaks and wind as fast as the camera goes
            Dive(dt);
        }

        // ------------------------------------------------------------------ particles

        private void EmitSparks()
        {
            if (sparks == null || circle == null) return;
            Transform c = circle.transform;
            float ring = c.localScale.x * 47f / 120f;       // the outer ring's radius (m)
            Vector3 toCamera = -c.forward;
            var p = new ParticleSystem.EmitParams();
            for (int k = 0; k < 4; k++)
            {
                Color color = k < runeColors.Length ? runeColors[k] : Color.white;
                for (int i = 0; i < sparksPerRune; i++)
                {
                    // Round its node (0 = top, clockwise), most of them close to it.
                    float a = (k * 0.25f + (Random.value - 0.5f) * 0.25f * (0.4f + Random.value * 0.6f)) * Mathf.PI * 2f;
                    var radial = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
                    Vector3 dirWorld = c.TransformDirection(radial);
                    p.position = c.position + dirWorld * ring * Random.Range(0.86f, 1.02f);
                    p.velocity = dirWorld * Random.Range(2.5f, 8.5f) + toCamera * Random.Range(-0.5f, 2.5f) + Random.insideUnitSphere * 0.9f;
                    p.startColor = color * Random.Range(0.75f, 1f);
                    p.startSize = Random.Range(0.05f, 0.13f);
                    p.startLifetime = Random.Range(0.7f, 1.6f);
                    sparks.Emit(p, 1);
                }
            }
            for (int i = 0; i < whiteSparks; i++)
            {
                float a = Random.value * Mathf.PI * 2f;
                Vector3 dirWorld = c.TransformDirection(new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f));
                p.position = c.position + dirWorld * ring * Random.Range(0.75f, 1.0f);
                p.velocity = dirWorld * Random.Range(1.5f, 5.5f) + toCamera * Random.Range(0f, 2f) + Random.insideUnitSphere * 0.6f;
                p.startColor = sparkWhite * Random.Range(0.6f, 1f);
                p.startSize = Random.Range(0.04f, 0.09f);
                p.startLifetime = Random.Range(0.5f, 1.1f);
                sparks.Emit(p, 1);
            }
        }

        /// <summary>
        /// Motes from the points the dissolve front has passed since the last frame (the points are sorted by x;
        /// the shader's front is at x * 0.82 + noise * 0.3, with the noise about 0.5 on average).
        /// </summary>
        private void EmitMotes(MeshRenderer source, Vector3[] points, Vector4 extent, float dissolve, ref int cursor, int budget, float scale)
        {
            if (motes == null || source == null || points == null || points.Length == 0) return;
            float front = Mathf.Lerp(-0.12f, 1.2f, dissolve);
            float span = Mathf.Max(extent.y - extent.x, 1e-3f);
            int step = Mathf.Max(1, points.Length / Mathf.Max(budget, 1));
            Transform tr = source.transform;
            Vector3 toCamera = -tr.forward;
            var p = new ParticleSystem.EmitParams();
            while (cursor < points.Length)
            {
                Vector3 local = points[cursor];
                float x = (local.x - extent.x) / span;
                if (x * 0.82f + 0.15f > front) break;
                if (cursor % step == 0)
                {
                    p.position = tr.TransformPoint(local);
                    // Up and away, a little toward the camera, then the wind takes them.
                    p.velocity = tr.up * Random.Range(0.3f, 1.4f) + tr.right * Random.Range(-0.3f, 0.9f) + toCamera * Random.Range(-0.2f, 1.2f)
                                 + Random.insideUnitSphere * 0.35f;
                    p.startColor = moteColor * Random.Range(0.55f, 1f);
                    p.startSize = Random.Range(0.05f, 0.14f) * scale * tr.lossyScale.x * 0.5f;
                    p.startLifetime = Random.Range(1.2f, 2.6f);
                    motes.Emit(p, 1);
                }
                cursor++;
            }
        }

        /// <summary>A few motes where the letters are forming (the forming front: lerp(-0.15, 1.17, form) - v).</summary>
        private void Sparkle(MeshRenderer source, Vector3[] points, Vector4 extent, float form, ref int cursor, int budget, float scale)
        {
            if (motes == null || source == null || points == null || points.Length == 0) return;
            float front = Mathf.Lerp(-0.15f, 1.17f, form);
            float span = Mathf.Max(extent.y - extent.x, 1e-3f);
            int step = Mathf.Max(1, points.Length / Mathf.Max(budget, 1));
            Transform tr = source.transform;
            var p = new ParticleSystem.EmitParams();
            while (cursor < points.Length)
            {
                Vector3 local = points[cursor];
                if ((local.x - extent.x) / span * 0.82f + 0.15f > front) break;
                if (cursor % step == 0)
                {
                    p.position = tr.TransformPoint(local);
                    p.velocity = tr.up * Random.Range(0.1f, 0.6f) + Random.insideUnitSphere * 0.25f;
                    p.startColor = moteColor * Random.Range(0.6f, 1f);
                    p.startSize = Random.Range(0.04f, 0.1f) * scale * tr.lossyScale.x * 0.5f;
                    p.startLifetime = Random.Range(0.6f, 1.3f);
                    motes.Emit(p, 1);
                }
                cursor++;
            }
        }

        /// <summary>The camera's speed decides the streaks and the motes the wind carries past it.</summary>
        private void Dive(float dt)
        {
            if (viewCamera == null || dt <= 0f) return;
            Vector3 eye = viewCamera.transform.position;
            if (hasLastEye)
            {
                float speed = (eye - lastEye).magnitude / dt;
                diveSpeed = Mathf.Lerp(diveSpeed, Mathf.Min(speed, 400f), 1f - Mathf.Exp(-dt * 8f));
            }
            lastEye = eye;
            hasLastEye = true;
            float rush = Mathf.Clamp01((diveSpeed - 2f) / 60f);

            if (streaks != null)
            {
                ParticleSystem.EmissionModule emission = streaks.emission;
                emission.rateOverTime = rush * 220f;
                ParticleSystem.MainModule main = streaks.main;
                main.startSpeed = new ParticleSystem.MinMaxCurve(Mathf.Lerp(30f, 70f, rush), Mathf.Lerp(50f, 110f, rush));
            }
            if (dust != null && rush > 0f)
            {
                // Motes ahead of the camera, nearly still in the world: the camera's own speed carries them past.
                Transform cam = viewCamera.transform;
                windCarry += rush * 90f * dt;
                var p = new ParticleSystem.EmitParams();
                while (windCarry >= 1f)
                {
                    windCarry -= 1f;
                    Vector2 side = Random.insideUnitCircle.normalized * Random.Range(1.2f, 7f);
                    p.position = eye + cam.forward * Random.Range(6f, 30f) + cam.right * side.x + cam.up * side.y;
                    p.velocity = Random.insideUnitSphere * 0.4f;
                    p.startSize = Random.Range(0.03f, 0.08f);
                    p.startLifetime = Random.Range(0.8f, 1.6f);
                    p.startColor = new Color(0.75f, 0.8f, 1f, 1f) * Random.Range(0.6f, 1f);
                    dust.Emit(p, 1);
                }
            }
        }
    }
}
