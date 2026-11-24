using UnityEngine;
using UnityEngine.Rendering;

namespace WandQuest
{
    /// <summary>
    /// The prologue's pictures (phase 3: the Keeper tells the backstory at the title pose, after the circle's burst and
    /// before the dive). GAMEPLAY raises PrologueStarted, PrologueBeat(1..5), PrologueEnded; LEVEL changes the castle's
    /// light per beat; the subtitles are GAMEPLAY's HUD. Here:
    ///   1  "a light that never faded": warm golden motes rise from the castle into the night, a soft golden glow
    ///      lies round the keep
    ///   2  the light at its fullest: more motes, the glow brighter
    ///   3  the dragon: a dark shape (the real model, its own copy) comes in from the right, crosses the moon's disc,
    ///      glides down onto the castle, tears through the pillar of light over the crystal, sweeps on past the keep's
    ///      west side (clear of its stair turret) and climbs away over the mountain toward its lair, shrinking into the
    ///      night; the golden motes are torn away after it, the glow goes
    ///      out, the moon's rays dim, the picture turns cold. The camera (GAMEPLAY's QuestCameraMover) follows it part
    ///      of the way (TitleFollow)
    ///   4  ashes: embers drifting and ash falling in front of the camera, the coldest, darkest grade
    ///   5  a calm night again: the embers die out, the grade returns; the dive follows (QuestTitleFx.Burst.cs)
    /// The camera moves through the beats (QuestCameraMover.TitleShots), so what drifts in front of it (the moon dust,
    /// the embers, the ash) goes with it and the golden glow over the keep keeps facing it.
    /// The dragon's flight (polish, 23 Nov: it read stiff): its speed is smooth (the path timed by its length through
    /// monotone knots), its curve a centripetal Catmull-Rom (no swing or cusp between unevenly spaced points), its bank
    /// follows the turn per second, smoothed, its pitch the path; it flies on the model's Fly clip and glides on Glide
    /// when the model has them (Animator.HasState), else on Hover leaned forward, holding the wings-spread moment for
    /// the glide. Its rim is toned down close to the camera. The builder lays the path out clear of the castle's towers
    /// (QuestTitleBuilder.Prologue.cs checks it).
    /// PrologueEnded lets what is left of it die out quickly (after a skip in beats 1-4), TitleEnded puts it all away.
    /// Without a prologue (-quest-no-prologue, or skipped during the burst) none of it shows.
    /// The dragon's voice (23 Nov): it screams as it dives at the castle (QuestSynth.DragonScream: one whole call made
    /// from the fight's BossShriek to fit his pause, ending by itself as he speaks again) and cries once more, far off,
    /// as it climbs away toward its lair (QuestSynth.DragonFarCry), from its own source that follows it (panned with its
    /// flight, quieter and darker far off, a gentle Doppler). Both are timed by the Keeper's beat-3 line, read from his
    /// clip: the scream in its pause ("Then the dragon came." ... "It tore the light ..."), once "came" has really faded
    /// (its nasal sounds on 0.2 s past the 22 dB words), the cry after his last word;
    /// under his words the voice dips about 15 dB, smoothly and ahead of each word (his clip read ahead), so he stays
    /// clear. As it glides low over the castle a rush of air (QuestSynth.DragonPassRush) swells and fades with its
    /// nearness, under his words. A skip (Enter) in the prologue never lets the voice swell: it only fades with the dive.
    /// </summary>
    public partial class QuestTitleFx
    {
        [Header("The prologue")]
        [Tooltip("The dragon's copy for the prologue (switched off outside beat 3).")]
        public Transform dragon;
        public Animator dragonAnimator;
        public Renderer[] dragonRenderers = new Renderer[0];
        [Tooltip("Its flight (world points): off to the right, across the moon, down over the keep, away toward the lair.")]
        public Vector3[] dragonPath = new Vector3[0];
        [Tooltip("When it reaches each point, as a share of dragonSeconds (as many as the points, from 0 to 1).")]
        public float[] dragonTimes = new float[0];
        public float dragonSeconds = 8f;
        [Tooltip("Degrees the model leans forward on Hover (it flaps nearly upright); the Fly and Glide clips fly level.")]
        public float dragonLean = 28f;
        [Tooltip("The glide (shares of the flight): from x on, for about glideSeconds; Glide if the model has it, else Hover's wings-spread moment held.")]
        public Vector2 dragonGlide = new Vector2(0.17f, 0.3f);
        public float glideSeconds = 0.9f;
        [Tooltip("The wing beat's speed (the Animator's) in level flight; faster as it climbs, slower as it sinks.")]
        public float dragonFlap = 1.1f;
        [Tooltip("Degrees of bank per degree a second of turn (at most 35).")]
        public float dragonBankPerTurn = 0.35f;
        [Tooltip("From this share of the flight on it shrinks into the night (gone at the end).")]
        public float dragonShrinkFrom = 0.86f;
        [Tooltip("The silhouette's cold rim close by: this share of it within dragonRimMetres.x of the camera, all of it from dragonRimMetres.y on " +
                 "(near, a wing turned edge-on would light up white as a whole; by the moon, about 190 m off, it is the thin cold edge).")]
        [Range(0f, 1f)] public float dragonRimNear = 0.04f;
        public Vector2 dragonRimMetres = new Vector2(105f, 185f);
        public ParticleSystem goldMotes;
        public MeshRenderer goldGlow;
        public Color goldGlowColor = new Color(1.6f, 0.95f, 0.4f, 1f);
        public ParticleSystem embers;
        public ParticleSystem ash;
        [Tooltip("The cold grade of beats 3 and 4 (V_QTitleCold).")]
        public Volume cold;
        [Tooltip("Where the dragon carries the light (the cave's mouth, LairGlow).")]
        public Vector3 lair;

        [Header("The prologue dragon's voice")]
        [Tooltip("Its own source, put on the dragon every frame (made at run time when empty; none with -arena-mute).")]
        public AudioSource dragonVoice;
        [Tooltip("Its scream as it dives at the castle (QuestSynth.DragonScream), in the pause of the Keeper's line.")]
        [Range(0f, 1f)] public float screamVolume = 1f;
        [Tooltip("Its distant cry as it climbs away toward the lair (QuestSynth.DragonFarCry), after the Keeper's last word.")]
        [Range(0f, 1f)] public float cryVolume = 1f;
        [Tooltip("Under the Keeper's words the voice dips to this share (0.18: about 15 dB), so his line stays clear.")]
        [Range(0f, 1f)] public float voiceUnderKeeper = 0.18f;
        [Tooltip("The rush of air as it glides low over the castle (QuestSynth.DragonPassRush), at its closest; it stays under the Keeper's words.")]
        [Range(0f, 1f)] public float rushVolume = 0.35f;
        [Tooltip("The rush swells as the dragon comes from x metres of the camera to y (it passes about 70 m off) and fades as it leaves.")]
        public Vector2 rushMetres = new Vector2(135f, 75f);
        [Tooltip("Within this many metres of the camera the voice is at full level; farther it falls (distance^-0.75) and darkens.")]
        public float voiceNearMetres = 150f;
        [Tooltip("The quietest the distance makes it (a dragon's call carries; the far cry is made distant already).")]
        [Range(0f, 1f)] public float voiceFarFloor = 0.55f;
        [Tooltip("Seconds into beat 3 for the scream and the cry when the Keeper's line cannot be read (no narrator, or no pause in it): " +
                 "where his line puts them (the scream 30 ms after \"came\" has faded, the cry after his last word).")]
        public Vector2 voiceFallbackAt = new Vector2(2.0f, 6.7f);

        private bool prologueSeen, inPrologue;
        private int beat;
        private float beatAt, prologueEndAt = -1f, dragonAt = -1f;
        private float glowLevel, glowTarget, coldWeight, coldTarget, raysDim = 1f, raysShown = 1f;
        private Vector3 dragonLastForward = Vector3.forward, dragonLastAt;
        private Material goldGlowMat, silhouetteMat;
        private Color rimColor;
        private float dragonNearest = float.PositiveInfinity;
        private bool dragonNearestLogged;
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private ParticleSystem.Particle[] moteBuffer;
        // The flight: the path's length along its curve (arcTable, PathSamples + 1 entries) and at each point (knotLength).
        private const int PathSamples = 240;
        private float[] arcTable, knotLength, knotSlope;
        private bool hasFly, hasGlide, glideOn;
        private float dragonBank, dragonBankVelocity, dragonClimb, glideHeldAt = -1f;
        private string flightClip = "Hover";
        private QuestCameraMover cameraMover;
        private static readonly int FlyHash = Animator.StringToHash("Fly"), GlideHash = Animator.StringToHash("Glide");

        /// <summary>Set by QuestTitleFxDemo in its 'noprologue' mode: the dive follows the burst (look development only).</summary>
        [System.NonSerialized] public bool demoNoPrologue;

        /// <summary>Whether a prologue follows the burst (the gameplay's flow has none with -quest-no-prologue).</summary>
        private bool PrologueExpected => !QuestCommandLine.NoPrologue && !demoNoPrologue;

        /// <summary>
        /// When the dive begins: after the prologue if there was one, at TitleStarted if none is expected; +infinity while
        /// the prologue plays. A skip during the burst (before PrologueStarted) starts the dive at a moment not seen here:
        /// then +infinity too, and the sky and the grade stay until TitleEnded switches them off under the black.
        /// </summary>
        private float DiveAt => prologueSeen ? (prologueEndAt >= 0f ? prologueEndAt : float.PositiveInfinity)
                                             : (Started && !PrologueExpected ? startedAt : float.PositiveInfinity);

        private void AwakePrologue()
        {
            goldGlowMat = Instance(goldGlow);
            // The dragon's own copy of the silhouette (its rim changes with its distance; the asset stays as built).
            Material shared = dragonRenderers.Length > 0 && dragonRenderers[0] != null ? dragonRenderers[0].sharedMaterial : null;
            if (shared != null)
            {
                silhouetteMat = new Material(shared) { name = shared.name + " (prologue)" };
                rimColor = silhouetteMat.HasProperty(RimColorId) ? silhouetteMat.GetColor(RimColorId) : Color.black;
                foreach (Renderer r in dragonRenderers)
                {
                    if (r == null) continue;
                    Material[] materials = r.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++) materials[i] = silhouetteMat;
                    r.sharedMaterials = materials;
                }
            }
            if (dragon != null) dragon.gameObject.SetActive(false);
            cameraMover = FindFirstObjectByType<QuestCameraMover>();
            if (goldGlow != null) goldGlow.enabled = false;
            if (cold != null) { cold.weight = 0f; cold.enabled = false; }
            AwakeDragonVoice();
        }

        private void SubscribePrologue(bool on)
        {
            if (events == null) return;
            if (on)
            {
                events.PrologueStarted += OnPrologueStarted;
                events.PrologueBeat += OnPrologueBeat;
                events.PrologueEnded += OnPrologueEnded;
            }
            else
            {
                events.PrologueStarted -= OnPrologueStarted;
                events.PrologueBeat -= OnPrologueBeat;
                events.PrologueEnded -= OnPrologueEnded;
            }
        }

        private void ResetPrologue()
        {
            prologueSeen = inPrologue = false;
            beat = 0;
            prologueEndAt = dragonAt = tearAt = -1f;
            glowLevel = glowTarget = coldWeight = coldTarget = 0f;
            raysDim = raysShown = 1f;
            if (dragon != null) dragon.gameObject.SetActive(false);
            Stop(goldMotes);
            Stop(embers);
            Stop(ash);
            ResetDragonVoice();
        }

        private static void Stop(ParticleSystem ps)
        {
            if (ps == null) return;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private static void Rate(ParticleSystem ps, float perSecond)
        {
            if (ps == null) return;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = perSecond;
            if (perSecond > 0f && !ps.isPlaying) ps.Play(true);
        }

        private void OnPrologueStarted()
        {
            if (!showing) return;
            prologueSeen = inPrologue = true;
            beat = 0;
            beatAt = Time.time;
            if (cold != null) cold.enabled = true;
            Debug.Log("[QuestFx] title prologue: its pictures");
        }

        private void OnPrologueBeat(int b)
        {
            if (!showing || !inPrologue) return;
            beat = b;
            beatAt = Time.time;
            switch (b)
            {
                case 1:
                    Rate(goldMotes, 20f);
                    glowTarget = 0.55f;
                    break;
                case 2:
                    Rate(goldMotes, 38f);
                    glowTarget = 1f;
                    break;
                case 3:
                    Rate(goldMotes, 0f);
                    glowTarget = 0f;
                    coldTarget = 0.55f;
                    raysDim = 0.35f;
                    dragonAt = Time.time;
                    tearAt = -1f;
                    if (dragon != null)
                    {
                        dragon.gameObject.SetActive(true);
                        dragonNearest = float.PositiveInfinity;
                        dragonNearestLogged = false;
                        StartFlight();
                        PlaceDragon(0f, 0f);
                        if (cameraMover != null) cameraMover.TitleFollow(dragon);     // the camera follows it part of the way
                    }
                    BeginDragonVoice();
                    break;
                case 4:
                    Rate(embers, 32f);
                    Rate(ash, 55f);
                    coldTarget = 1f;
                    break;
                default:
                    Rate(embers, 0f);
                    Rate(ash, 4f);
                    coldTarget = 0f;
                    raysDim = 1f;
                    break;
            }
        }

        private void OnPrologueEnded()
        {
            if (!inPrologue) return;
            inPrologue = false;
            prologueEndAt = Time.time;
            // After beat 5 all of it has already gone. A skip in beats 1-4 must not cut it in one frame as the dive
            // begins: the golden motes, the last embers and flakes drift on and die out while the camera dives away,
            // the dragon finishes its flight, the keep's glow and the cold grade ramp down quickly (UpdatePrologue).
            // TitleEnded switches whatever is left off under the black.
            if (goldMotes != null) goldMotes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (embers != null) embers.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (ash != null) ash.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            glowTarget = 0f;
            coldTarget = 0f;
            raysDim = 1f;
            if (cameraMover != null) cameraMover.TitleFollow(null);
        }

        /// <summary>Every frame while the title shows.</summary>
        private void UpdatePrologue(float dt)
        {
            if (!prologueSeen) return;
            // After PrologueEnded (a skip: the dive is under way) the glow and the cold grade go in about 0.6 s.
            glowLevel = Mathf.MoveTowards(glowLevel, glowTarget, dt / (glowTarget > glowLevel ? 2.5f : inPrologue ? 1.2f : 0.6f));
            if (goldGlow != null)
            {
                goldGlow.enabled = glowLevel > 0.001f;
                if (goldGlowMat != null) goldGlowMat.SetColor(ColorId, goldGlowColor * (glowLevel * (0.9f + 0.1f * Mathf.Sin(Time.time * 1.3f))));
            }
            coldWeight = Mathf.MoveTowards(coldWeight, coldTarget, dt / (coldTarget > coldWeight ? 2f : inPrologue ? 3f : 0.6f));
            raysShown = Mathf.MoveTowards(raysShown, raysDim, dt / 1.5f);
            if (cold != null)
            {
                cold.weight = coldWeight;
                if (!inPrologue && coldWeight <= 0f && cold.enabled) cold.enabled = false;
            }

            if (dragon != null && dragon.gameObject.activeSelf && dragonAt >= 0f)
            {
                float s = (Time.time - dragonAt) / Mathf.Max(dragonSeconds, 0.1f);
                if (s >= 1f) dragon.gameObject.SetActive(false);
                else PlaceDragon(s, dt);
            }
            if (beat >= 3) TearMotes(dt);
            if (silhouetteMat != null) silhouetteMat.SetVector(MoonDirId, new Vector4(moonDir.x, moonDir.y, moonDir.z, 0f));
            FollowCamera();
            UpdateDragonVoice();
        }

        /// <summary>
        /// The camera moves through the beats: what drifts in front of it (the moon dust, the embers, the ash: their
        /// emitters, the particles stay in the world) goes with it, and the golden glow over the keep keeps facing it.
        /// </summary>
        private void FollowCamera()
        {
            if (viewCamera == null || !inPrologue) return;
            Transform cam = viewCamera.transform;
            Vector3 eye = cam.position, forward = cam.forward;
            Quaternion turn = cam.rotation;
            if (embers != null) embers.transform.SetPositionAndRotation(eye + forward * 15f, turn);
            if (ash != null) ash.transform.SetPositionAndRotation(eye + forward * 15f, turn);
            if (dust != null) dust.transform.SetPositionAndRotation(eye + forward * 16f, turn);
            if (goldGlow != null && goldGlow.enabled)
            {
                Vector3 at = goldGlow.transform.position;
                if ((at - eye).sqrMagnitude > 1f) goldGlow.transform.rotation = Quaternion.LookRotation(at - eye);
            }
        }

        // ------------------------------------------------------------------ the dragon's flight

        /// <summary>A point of the flight's curve (PathPoint through dragonPath), u from 0 to 1 over the segments.</summary>
        private Vector3 PathPoint(float u) => PathPoint(dragonPath, u);

        /// <summary>
        /// A point of a flight's curve through 'path', u from 0 to 1 over its segments, as a plain function (the
        /// builder's clearance check samples the same curve). A centripetal Catmull-Rom (Barry-Goldman, alpha 0.5):
        /// unlike the uniform one it makes no cusp, loop or wide swing where the points are unevenly spaced (40 m
        /// between two, 400 m between the next). The ends get mirrored points.
        /// </summary>
        public static Vector3 PathPoint(Vector3[] path, float u)
        {
            int n = path != null ? path.Length : 0;
            if (n == 0) return Vector3.zero;
            if (n == 1) return path[0];
            float x = Mathf.Clamp01(u) * (n - 1);
            int i = Mathf.Min((int)x, n - 2);
            float f = x - i;
            Vector3 p1 = path[i], p2 = path[i + 1];
            Vector3 p0 = i > 0 ? path[i - 1] : 2f * p1 - p2;
            Vector3 p3 = i + 2 < n ? path[i + 2] : 2f * p2 - p1;
            float t1 = Knot(p0, p1), t2 = t1 + Knot(p1, p2), t3 = t2 + Knot(p2, p3);
            float t = Mathf.Lerp(t1, t2, f);
            Vector3 a1 = Vector3.LerpUnclamped(p0, p1, t / t1);
            Vector3 a2 = Vector3.LerpUnclamped(p1, p2, (t - t1) / (t2 - t1));
            Vector3 a3 = Vector3.LerpUnclamped(p2, p3, (t - t2) / (t3 - t2));
            Vector3 b1 = Vector3.LerpUnclamped(a1, a2, t / t2);
            Vector3 b2 = Vector3.LerpUnclamped(a2, a3, (t - t1) / (t3 - t1));
            return Vector3.LerpUnclamped(b1, b2, (t - t1) / (t2 - t1));
        }

        private static float Knot(Vector3 a, Vector3 b) => Mathf.Max(Mathf.Sqrt(Vector3.Distance(a, b)), 1e-3f);

        /// <summary>
        /// Beat 3: the flight begins. The path's length is measured along its curve (a table, and at each point), the
        /// timing's slopes made (monotone, so it never stops or turns back between the points), and the clip chosen:
        /// Fly (level, no lean) when the model has it, else Hover leaned forward.
        /// </summary>
        private void StartFlight()
        {
            int n = dragonPath.Length;
            arcTable = new float[PathSamples + 1];
            Vector3 last = PathPoint(0f);
            for (int i = 1; i <= PathSamples; i++)
            {
                Vector3 p = PathPoint(i / (float)PathSamples);
                arcTable[i] = arcTable[i - 1] + Vector3.Distance(last, p);
                last = p;
            }
            if (n >= 2 && dragonTimes != null && dragonTimes.Length == n)
            {
                knotLength = new float[n];
                for (int i = 0; i < n; i++) knotLength[i] = arcTable[Mathf.RoundToInt(i / (float)(n - 1) * PathSamples)];
                knotSlope = MonotoneSlopes(dragonTimes, knotLength);
            }
            else knotLength = knotSlope = null;

            hasFly = dragonAnimator != null && dragonAnimator.HasState(0, FlyHash);
            hasGlide = dragonAnimator != null && dragonAnimator.HasState(0, GlideHash);
            flightClip = hasFly ? "Fly" : "Hover";
            glideOn = false;
            glideHeldAt = -1f;
            dragonBank = dragonBankVelocity = dragonClimb = 0f;
            dragonLastAt = PathPoint(0f);
            dragonLastForward = (PathPoint(0.01f) - dragonLastAt).normalized;
            dragon.localScale = Vector3.one;
            if (dragonAnimator != null) { dragonAnimator.speed = dragonFlap; dragonAnimator.Play(flightClip, 0, 0f); }
            Debug.Log("[QuestFx] title prologue: the dragon flies on " + flightClip + (hasGlide ? " and glides on Glide" : " (its glide: the wings held spread)"));
        }

        /// <summary>
        /// The slopes of a monotone cubic through (times, values), as a plain function (Fritsch-Carlson): the length
        /// flown never goes back and the speed is continuous at every point.
        /// </summary>
        public static float[] MonotoneSlopes(float[] t, float[] v)
        {
            int n = t.Length;
            var m = new float[n];
            if (n < 2) return m;
            var d = new float[n - 1];
            for (int i = 0; i < n - 1; i++) d[i] = (v[i + 1] - v[i]) / Mathf.Max(t[i + 1] - t[i], 1e-5f);
            m[0] = d[0];
            m[n - 1] = d[n - 2];
            for (int i = 1; i < n - 1; i++) m[i] = d[i - 1] * d[i] <= 0f ? 0f : (d[i - 1] + d[i]) * 0.5f;
            for (int i = 0; i < n - 1; i++)
            {
                if (Mathf.Abs(d[i]) < 1e-6f) { m[i] = m[i + 1] = 0f; continue; }
                float a = m[i] / d[i], b = m[i + 1] / d[i], h = a * a + b * b;
                if (h > 9f)
                {
                    float k = 3f / Mathf.Sqrt(h);
                    m[i] = k * a * d[i];
                    m[i + 1] = k * b * d[i];
                }
            }
            return m;
        }

        /// <summary>The value of the monotone cubic through (t, v) with slopes m at 'x', as a plain function.</summary>
        public static float MonotoneAt(float[] t, float[] v, float[] m, float x)
        {
            int n = t.Length;
            if (x <= t[0]) return v[0];
            if (x >= t[n - 1]) return v[n - 1];
            int i = 0;
            while (i < n - 2 && x > t[i + 1]) i++;
            float h = Mathf.Max(t[i + 1] - t[i], 1e-5f), u = (x - t[i]) / h, u2 = u * u, u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * v[i] + (u3 - 2f * u2 + u) * h * m[i] + (-2f * u3 + 3f * u2) * v[i + 1] + (u3 - u2) * h * m[i + 1];
        }

        /// <summary>The curve's parameter at a share of the flight's time: the length flown by then (dragonTimes' points), found along the curve.</summary>
        private float PathAt(float s)
        {
            if (arcTable == null || knotLength == null) return Mathf.Clamp01(s);
            float length = MonotoneAt(dragonTimes, knotLength, knotSlope, Mathf.Clamp01(s));
            int lo = 0, hi = PathSamples;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (arcTable[mid] < length) lo = mid; else hi = mid;
            }
            float span = Mathf.Max(arcTable[hi] - arcTable[lo], 1e-4f);
            return (lo + Mathf.Clamp01((length - arcTable[lo]) / span)) / PathSamples;
        }

        private void PlaceDragon(float s, float dt)
        {
            float u = PathAt(s);
            Vector3 at = PathPoint(u);
            Vector3 ahead = PathPoint(Mathf.Min(u + 0.004f, 1f)) - PathPoint(Mathf.Max(u - 0.004f, 0f));
            if (ahead.sqrMagnitude < 1e-4f) ahead = dragonLastForward;
            Vector3 forward = ahead.normalized;
            Vector3 flat = Vector3.ProjectOnPlane(forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(dragonLastForward, Vector3.up);
            float velocityY = dt > 0f ? (at.y - dragonLastAt.y) / dt : 0f;
            if (dt > 0f)
            {
                // Bank into the turn by the heading's change per second (not per frame: the same at any frame rate), smoothed.
                float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(dragonLastForward, Vector3.up), flat, Vector3.up) / dt;
                float bankTarget = Mathf.Clamp(-turn * dragonBankPerTurn, -35f, 35f);
                dragonBank = Mathf.SmoothDamp(dragonBank, bankTarget, ref dragonBankVelocity, 0.25f, Mathf.Infinity, dt);
                // Pitch with the path, at most 15 degrees either way, smoothed a little.
                float climb = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg, -15f, 15f);
                dragonClimb = Mathf.Lerp(dragonClimb, climb, 1f - Mathf.Exp(-dt / 0.2f));
            }
            dragonLastForward = forward;
            dragonLastAt = at;
            Wings(s, dt, velocityY);
            float lean = glideOn ? 0f : hasFly ? 0f : dragonLean;
            Quaternion look = Quaternion.LookRotation(flat.normalized, Vector3.up);
            dragon.SetPositionAndRotation(at, look * Quaternion.Euler(lean - dragonClimb, 0f, dragonBank));
            // Far off over the mountain at the end, it shrinks into the night rather than vanishing.
            float shrink = 1f - QuestEase.Smoothstep((s - dragonShrinkFrom) / Mathf.Max(1e-3f, 1f - dragonShrinkFrom));
            dragon.localScale = Vector3.one * Mathf.Max(0.001f, shrink);
            // Close by (the swoop over the castle, about 70 m off) the rim is only a trace: a whole wing turned
            // edge-on would otherwise light up white; far off by the moon it is the thin cold edge it was made for.
            if (silhouetteMat != null && viewCamera != null)
            {
                float metres = Vector3.Distance(at, viewCamera.transform.position);
                float k = Mathf.Lerp(dragonRimNear, 1f, Mathf.InverseLerp(dragonRimMetres.x, dragonRimMetres.y, metres));
                silhouetteMat.SetColor(RimColorId, rimColor * k);
                if (metres < dragonNearest) dragonNearest = metres;
                // Once, after the closest pass: how near it came and how much of the rim was left there.
                else if (!dragonNearestLogged && dragonNearest < float.PositiveInfinity && metres > dragonNearest + 5f)
                {
                    dragonNearestLogged = true;
                    float kNear = Mathf.Lerp(dragonRimNear, 1f, Mathf.InverseLerp(dragonRimMetres.x, dragonRimMetres.y, dragonNearest));
                    Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "[QuestFx] title prologue: the dragon passed {0:0} m from the camera at its closest (its rim {1:0}% there)", dragonNearest, kNear * 100f));
                }
            }
        }

        /// <summary>
        /// The wings: beats a little faster as it climbs, slower as it sinks; the glide on Glide (cross-faded) when the
        /// model has it, else the flight clip's wings-spread moment held (its time nearly stopped) once the beat comes
        /// round to it after the glide's start.
        /// </summary>
        private void Wings(float s, float dt, float velocityY)
        {
            if (dragonAnimator == null) return;
            float flap = dragonFlap * Mathf.Clamp(1f + 0.03f * velocityY, 0.85f, 1.35f);
            float since = (s - dragonGlide.x) * dragonSeconds;
            if (hasGlide)
            {
                bool glide = since >= 0f && since < glideSeconds;
                if (glide != glideOn)
                {
                    glideOn = glide;
                    dragonAnimator.CrossFadeInFixedTime(glide ? "Glide" : flightClip, glide ? 0.4f : 0.3f, 0);
                }
                dragonAnimator.speed = Mathf.MoveTowards(dragonAnimator.speed, glide ? 1f : flap, dt * 3f);
                return;
            }
            const float spreadFrom = 0.28f, spreadTo = 0.42f;      // Hover's wings level, near the downstroke's middle
            if (since >= 0f && glideHeldAt < 0f)
            {
                float phase = Mathf.Repeat(dragonAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime, 1f);
                if (phase >= spreadFrom && phase <= spreadTo) glideHeldAt = s;
            }
            bool held = glideHeldAt >= 0f && (s - glideHeldAt) * dragonSeconds < glideSeconds;
            dragonAnimator.speed = Mathf.MoveTowards(dragonAnimator.speed, held ? 0.05f : flap, dt * (held ? 9f : 4f));
        }

        // ------------------------------------------------------------------ the light torn away

        /// <summary>
        /// The golden motes are torn away after the dragon once it comes down onto the castle (polish, 23 Nov: pulled
        /// toward it while it was still far off by the moon, they flew off the wrong way and lagged behind it), streaming
        /// close behind it as it climbs away; once it is gone, toward the lair; and they die out.
        /// </summary>
        private void TearMotes(float dt)
        {
            if (goldMotes == null || goldMotes.particleCount == 0) return;
            if (moteBuffer == null || moteBuffer.Length < goldMotes.main.maxParticles) moteBuffer = new ParticleSystem.Particle[goldMotes.main.maxParticles];
            bool flying = dragon != null && dragon.gameObject.activeSelf;
            // the tear begins when the dragon passes within reach of the castle's light (or when it is gone)
            if (tearAt < 0f && (!flying || Vector3.Distance(dragon.position, goldMotes.transform.position) < TearReach)) tearAt = Time.time;
            if (tearAt < 0f) return;
            int count = goldMotes.GetParticles(moteBuffer);
            Vector3 target = flying ? dragon.position : lair;
            float since = Time.time - tearAt;
            float pull = Mathf.Lerp(20f, 70f, Mathf.Clamp01(since / 1.5f));
            float drag = 1f - Mathf.Min(1f, 1.4f * dt);
            for (int i = 0; i < count; i++)
            {
                Vector3 to = target - moteBuffer[i].position;
                float d = to.magnitude;
                Vector3 v = moteBuffer[i].velocity + to / Mathf.Max(d, 1f) * pull * dt;
                moteBuffer[i].velocity = Vector3.ClampMagnitude(v * drag, 85f);
                // close to the dragon, or long after, they go out
                if (d < 10f || since > 5f) moteBuffer[i].remainingLifetime = Mathf.Min(moteBuffer[i].remainingLifetime, 0.6f);
            }
            goldMotes.SetParticles(moteBuffer, count);
        }

        /// <summary>The dragon this close to the motes' source (over the castle) tears the light away (m).</summary>
        private const float TearReach = 75f;
        private float tearAt = -1f;

        // ------------------------------------------------------------------ the dragon's voice

        private QuestNarrator narrator;
        private AudioLowPassFilter voiceFilter;
        private AudioSource dragonRush;
        private AudioClip screamClip, cryClip, voiceNext;
        private bool voiceTimed, screamed, cried;
        private float voiceBeatAt, lineAt, screamAt, cryAt;
        private float voiceLevel, voiceDuck = 1f, voiceFade = 1f, voicePitch = 1f, voiceLastMetres = -1f;
        private float rushPeak, rushPeakMetres;
        // His line's clock (KeeperNextWord): the game's, from when its clip was first seen playing, as TimeDragonVoice
        // times the calls by it (the voice's own position moves in audio-buffer steps and may lag it by one: a call
        // timed for his pause then began dipped under the word before it).
        private AudioClip keeperLine;
        private float keeperLineAt;
        // The Keeper's clips read once (by name): per 10 ms, his level in dB under the clip's loudest moment, and from it
        // whether he is speaking (within 22 dB of it). The prologue's five are read behind the start fade
        // (AwakeDragonVoice), into one buffer (polish, 23 Nov: read as each line began, each took a new 1.3 MB buffer and
        // a scan on the main thread: a hitch on the laptop).
        private static readonly System.Collections.Generic.Dictionary<string, bool[]> keeperWords =
            new System.Collections.Generic.Dictionary<string, bool[]>();
        private static readonly System.Collections.Generic.Dictionary<string, float[]> keeperLevels =
            new System.Collections.Generic.Dictionary<string, float[]>();
        private static float[] keeperSamples;
        private const int WordBlocksPerSecond = 100;
        private const float WordsDb = 22f;
        // A word's real edges at his pause (LinePauses): 40 dB under his loudest moment. The 22 dB words end where the
        // nasal of "came" begins to fade, and it sounds on for 0.2 s more (polish, 23 Nov: the scream, begun there,
        // turned "came" into "cave" or "King").
        private const float WordEdgeDb = 40f;
        // The scream begins this long after the word before his pause has faded (40 dB down), and rises over
        // QuestSynth.ScreamRiseSeconds: a breath the ear hears as the end of his word. (Measured, 23 Nov: begun anywhere
        // from 1.98 s to 2.12 s into his beat-3 line, it no longer changes how "came" reads; where a speech recogniser
        // still heard "cave", the title music under the fading nasal did it, with no dragon at all: QuestTitleAudio's
        // duckedVolume is 6 dB deeper since 24 Nov.)
        private const float ScreamGapSeconds = 0.03f;
        // The dip under his words comes this far ahead of his next word, reaching its depth as he speaks it; it lifts
        // again (in VoiceDuckLift) only in a pause of at least VoiceDuckHold, so the short gaps between his words keep it
        // down (no pumping).
        private const float VoiceDuckAhead = 0.2f, VoiceDuckHold = 0.35f, VoiceDuckLift = 0.25f;
        // After a skip (PrologueEnded while the voice or the rush sounds) they fade over this many seconds, with the dive's start.
        private const float VoiceSkipFade = 0.4f;

        /// <summary>The voice's source: its own, panned (never fully to one side), no distance roll-off (ours), no reverb zone (the open sky).</summary>
        private void AwakeDragonVoice()
        {
            narrator = FindFirstObjectByType<QuestNarrator>();
            if (WandArena.ArenaCommandLine.Mute)
            {
                if (dragonVoice != null) dragonVoice.enabled = false;
                dragonVoice = null;
                return;
            }
            if (dragonVoice == null)
            {
                var go = new GameObject("PrologueDragonVoice");
                go.transform.SetParent(transform, false);
                dragonVoice = go.AddComponent<AudioSource>();
            }
            dragonVoice.playOnAwake = false;
            dragonVoice.loop = false;
            dragonVoice.spatialBlend = 0.55f;
            dragonVoice.rolloffMode = AudioRolloffMode.Custom;
            dragonVoice.SetCustomCurve(AudioSourceCurveType.CustomRolloff, AnimationCurve.Constant(0f, 1f, 1f));
            dragonVoice.maxDistance = 2000f;
            dragonVoice.dopplerLevel = 0f;      // ours is gentler, and does not leap when the source is first put on the dragon
            dragonVoice.priority = 2;
            dragonVoice.bypassReverbZones = true;
            dragonVoice.volume = 0f;
            voiceFilter = dragonVoice.GetComponent<AudioLowPassFilter>();
            if (voiceFilter == null) voiceFilter = dragonVoice.gameObject.AddComponent<AudioLowPassFilter>();
            voiceFilter.cutoffFrequency = 16000f;

            // the rush of its pass: a looping source of its own beside the voice (its low-pass is the voice's alone)
            var rushObject = new GameObject("PrologueDragonRush");
            rushObject.transform.SetParent(dragonVoice.transform, false);
            dragonRush = rushObject.AddComponent<AudioSource>();
            dragonRush.playOnAwake = false;
            dragonRush.loop = true;
            dragonRush.spatialBlend = dragonVoice.spatialBlend;
            dragonRush.rolloffMode = AudioRolloffMode.Custom;
            dragonRush.SetCustomCurve(AudioSourceCurveType.CustomRolloff, AnimationCurve.Constant(0f, 1f, 1f));
            dragonRush.maxDistance = dragonVoice.maxDistance;
            dragonRush.dopplerLevel = 0f;
            dragonRush.priority = 3;
            dragonRush.bypassReverbZones = true;
            dragonRush.volume = 0f;

            // the prologue's lines read now, behind the start fade, not as each begins
            if (QuestCommandLine.NoPrologue) return;
            var lines = new AudioClip[QuestKeeperLines.Prologue.Length];
            int most = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                lines[i] = Resources.Load<AudioClip>(QuestNarrator.Folder + QuestKeeperLines.Prologue[i]);
                if (lines[i] != null) most = Mathf.Max(most, lines[i].samples * Mathf.Max(1, lines[i].channels));
            }
            if (keeperSamples == null || keeperSamples.Length < most) keeperSamples = new float[most];
            foreach (AudioClip line in lines) KeeperWords(line);
        }

        private void ResetDragonVoice()
        {
            voiceTimed = screamed = cried = false;
            voiceNext = null;
            voiceDuck = voiceFade = voicePitch = 1f;
            voiceLastMetres = -1f;
            rushPeak = 0f;
            keeperLine = null;
            if (dragonVoice != null) dragonVoice.Stop();
            if (dragonRush != null) { dragonRush.Stop(); dragonRush.volume = 0f; }
        }

        /// <summary>Beat 3: the dragon comes. Its scream and cry wait for the Keeper's line (QuestDirector says it just after the beat).</summary>
        private void BeginDragonVoice()
        {
            ResetDragonVoice();
            voiceBeatAt = Time.unscaledTime;
            if (dragonVoice == null) return;
            screamClip = QuestAudio.ClipOf(QuestSfx.DragonScream);
            if (screamClip == null) screamClip = QuestSynth.DesignedClip("BossShriek");
            cryClip = QuestAudio.ClipOf(QuestSfx.DragonFarCry);
            if (dragonRush != null) dragonRush.clip = QuestAudio.ClipOf(QuestSfx.DragonPassRush);
        }

        /// <summary>Every frame of the prologue: when to scream and cry, and the voice's place, level, darkness and pitch.</summary>
        private void UpdateDragonVoice()
        {
            if (dragonVoice == null) return;
            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
            if (inPrologue && beat == 3) TimeDragonVoice(now);

            // Under the Keeper's words it dips: smoothly, from VoiceDuckAhead before his next word (his clip is read
            // ahead) to voiceUnderKeeper as he speaks it; it lifts again only in a pause of his (VoiceDuckHold). A call
            // that begins in his pause begins at the level it has there. After a skip (PrologueEnded) it never lifts
            // again (his line stops with the skip: it swelled about 12 dB there) and fades with the dive's start.
            float ahead = KeeperNextWord(VoiceDuckHold);
            float dip = voiceUnderKeeper + (1f - voiceUnderKeeper) * QuestEase.Smoothstep(ahead / VoiceDuckAhead);
            if (voiceNext != null) voiceDuck = dip;
            else if (dip < voiceDuck || !inPrologue) voiceDuck = Mathf.Min(voiceDuck, dip);
            else if (ahead >= VoiceDuckHold) voiceDuck = Mathf.MoveTowards(voiceDuck, 1f, dt / VoiceDuckLift);
            if (!inPrologue) voiceFade = Mathf.MoveTowards(voiceFade, 0f, dt / VoiceSkipFade);
            bool flying = dragon != null && dragon.gameObject.activeSelf;
            if (!flying && voiceNext == null && !dragonVoice.isPlaying && (dragonRush == null || !dragonRush.isPlaying)) return;

            // where it is (the voice follows the dragon while it flies), how near, how fast it closes in
            if (flying) dragonVoice.transform.position = dragon.position;
            float metres = viewCamera != null ? Vector3.Distance(dragonVoice.transform.position, viewCamera.transform.position) : voiceNearMetres;
            float far = Mathf.Clamp(Mathf.Pow(voiceNearMetres / Mathf.Max(metres, 1f), 0.75f), voiceFarFloor, 1f);
            if (voiceFilter != null) voiceFilter.cutoffFrequency = Mathf.Lerp(16000f, 3000f, Mathf.InverseLerp(voiceNearMetres, 550f, metres));
            // a gentle Doppler from its speed toward the camera (at most 5 %), followed all through its flight
            if (voiceLastMetres >= 0f && dt > 0f)
            {
                float closing = (voiceLastMetres - metres) / dt;
                float target = Mathf.Clamp(1f + 0.4f * closing / 343f, 0.95f, 1.05f);
                voicePitch = Mathf.Lerp(voicePitch, target, 1f - Mathf.Exp(-dt / 0.15f));
            }
            voiceLastMetres = metres;
            dragonVoice.pitch = voicePitch;
            dragonVoice.volume = voiceLevel * far * voiceDuck * voiceFade;
            if (voiceNext != null)
            {
                dragonVoice.clip = voiceNext;
                voiceNext = null;
                dragonVoice.Play();
                Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "[QuestFx] title prologue: the dragon's {0}, {1:0} m from the camera, at {2:0.00} (distance {3:0.00}, under the Keeper {4:0.00})",
                    dragonVoice.clip.name, metres, dragonVoice.volume, far, voiceDuck));
            }
            else if (voiceFade <= 0f) dragonVoice.Stop();
            UpdateDragonRush(flying, metres);
        }

        /// <summary>
        /// The rush of air of its pass: swells as the dragon comes within rushMetres.x of the camera, full at rushMetres.y,
        /// fades as it leaves; its pitch follows the Doppler twice over (a whoosh that falls as it passes). Not dipped
        /// under the Keeper: it is made and set to sit under his words. Logged once, when it has passed.
        /// </summary>
        private void UpdateDragonRush(bool flying, float metres)
        {
            if (dragonRush == null || dragonRush.clip == null) return;
            float level = flying ? rushVolume * voiceFade * QuestEase.Smoothstep(Mathf.InverseLerp(rushMetres.x, rushMetres.y, metres)) : 0f;
            dragonRush.pitch = Mathf.Clamp(1f + 2f * (voicePitch - 1f), 0.9f, 1.1f);
            dragonRush.volume = level;
            if (level > rushPeak) { rushPeak = level; rushPeakMetres = metres; }
            if (level > 0.001f && !dragonRush.isPlaying) dragonRush.Play();
            else if (level <= 0.001f && dragonRush.isPlaying)
            {
                dragonRush.Stop();
                Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "[QuestFx] title prologue: the dragon's rush over the castle ({0}), at most {1:0.00} at {2:0} m from the camera",
                    dragonRush.clip.name, rushPeak, rushPeakMetres));
            }
        }

        /// <summary>
        /// The scream and the cry, on the Keeper's beat-3 line: once he speaks it, its pause and its last word are read
        /// from his clip (or, without a line to read, the fallback times from the beat).
        /// </summary>
        private void TimeDragonVoice(float now)
        {
            if (!voiceTimed)
            {
                AudioSource v = narrator != null ? narrator.voice : null;
                bool hasLine = narrator != null && narrator.Saying(QuestKeeperLines.PrologueLine(3)) && v != null && v.clip != null && v.isPlaying;
                if (!hasLine && now - voiceBeatAt < 0.3f) return;
                voiceTimed = true;
                bool[] spoken = hasLine ? KeeperWords(v.clip) : null;
                float wordEnd = 0f, nextWord = 0f, lastWord = 0f;
                bool paused = spoken != null && LinePauses(spoken, KeeperLevels(v.clip), out wordEnd, out nextWord, out lastWord);
                if (paused)
                {
                    lineAt = now - v.time;
                    keeperLine = v.clip;        // the dip reads his words on the same clock
                    keeperLineAt = lineAt;
                    // the scream rises after a short gap once his word has faded, and ends by itself as he speaks again;
                    // never so late that its full part would run into his next word (a breath held in a pause)
                    screamAt = Mathf.Min(wordEnd + ScreamGapSeconds,
                        nextWord - (QuestSynth.ScreamFullSeconds + QuestSynth.ScreamCloseSeconds) * 0.5f);
                    cryAt = lastWord + 0.1f;
                }
                else
                {
                    lineAt = hasLine ? now - v.time : voiceBeatAt;
                    screamAt = voiceFallbackAt.x;
                    cryAt = voiceFallbackAt.y;
                }
                Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "[QuestFx] title prologue: the dragon screams {0:0.00} s and cries {1:0.00} s into the Keeper's line ({2})",
                    screamAt, cryAt, paused
                        ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "his pause: his word fades out at {0:0.00} s, the next begins at {1:0.00} s; his last word", wordEnd, nextWord)
                        : "no line to read: the fallback times"));
            }
            float into = now - lineAt;
            if (!screamed && into >= screamAt)
            {
                screamed = true;
                StartVoice(screamClip, screamVolume);
            }
            else if (screamed && !cried && into >= cryAt)
            {
                cried = true;
                StartVoice(cryClip, cryVolume);
            }
        }

        private void StartVoice(AudioClip clip, float level)
        {
            if (clip == null) return;
            voiceNext = clip;
            voiceLevel = level;
            voiceFade = 1f;
            dragonVoice.Stop();
        }

        /// <summary>
        /// Seconds until the Keeper's next word, from his clip when it can be read: 0 while he speaks one (and always
        /// while he speaks a clip that cannot be read), +infinity when none comes within 'scan' seconds or he is silent.
        /// </summary>
        private float KeeperNextWord(float scan)
        {
            if (narrator == null || !narrator.Speaking) return float.PositiveInfinity;
            AudioSource v = narrator.voice;
            if (v == null || v.clip == null) return 0f;
            if (!v.isPlaying) return float.PositiveInfinity;        // the line's tail after its clip: nothing is said
            bool[] spoken = KeeperWords(v.clip);
            if (spoken == null) return 0f;
            float now = Time.unscaledTime;
            if (v.clip != keeperLine || Mathf.Abs(now - keeperLineAt - v.time) > 0.25f)
            {
                keeperLine = v.clip;            // a new line (or the same one again): its clock starts from here
                keeperLineAt = now - v.time;
            }
            float at = now - keeperLineAt;
            int from = Mathf.Max(0, (int)(at * WordBlocksPerSecond));
            int to = Mathf.Min(spoken.Length - 1, (int)((at + scan) * WordBlocksPerSecond));
            for (int i = from; i <= to; i++) if (spoken[i]) return Mathf.Max(0f, i / (float)WordBlocksPerSecond - at);
            return float.PositiveInfinity;
        }

        /// <summary>
        /// Where a Keeper's clip has words, per 10 ms (cached by its name, with its levels: KeeperLevels); null if its
        /// samples cannot be read (streamed, not loaded).
        /// </summary>
        private static bool[] KeeperWords(AudioClip clip)
        {
            if (clip == null) return null;
            if (keeperWords.TryGetValue(clip.name, out bool[] known)) return known;
            bool[] spoken = null;
            float[] levels = null;
            if (clip.loadType == AudioClipLoadType.DecompressOnLoad && clip.samples > 0 &&
                (clip.loadState == AudioDataLoadState.Loaded || clip.LoadAudioData() && clip.loadState == AudioDataLoadState.Loaded))
            {
                int channels = Mathf.Max(1, clip.channels), count = clip.samples * channels;
                if (keeperSamples == null || keeperSamples.Length < count) keeperSamples = new float[count];
                if (clip.GetData(new System.Span<float>(keeperSamples, 0, count), 0))
                {
                    levels = QuestSynth.BlockLevels(keeperSamples, count, channels, clip.frequency, WordBlocksPerSecond);
                    spoken = new bool[levels.Length];
                    for (int i = 0; i < levels.Length; i++) spoken[i] = levels[i] >= -WordsDb;
                }
            }
            keeperWords[clip.name] = spoken;
            keeperLevels[clip.name] = levels;
            return spoken;
        }

        /// <summary>A Keeper's clip's level per 10 ms in dB under its loudest moment (read with KeeperWords); null if it cannot be read.</summary>
        private static float[] KeeperLevels(AudioClip clip) =>
            KeeperWords(clip) != null && keeperLevels.TryGetValue(clip.name, out float[] levels) ? levels : null;

        /// <summary>
        /// The first pause in a line (a quiet stretch of at least 0.25 s in its words, from 0.8 s after its first word,
        /// before its last word), read finer at its edges, and the end of its last word, in seconds; false without such a
        /// pause. Its edges (WordEdgeDb: the first and the last 30 ms under it): where the word before it has really
        /// faded ('wordEnd', the nasal of "came" included) and where the next really begins ('nextWord', a soft "It"
        /// rises 0.08 s before the 22 dB words see it); the 22 dB edges where none is found.
        /// </summary>
        private static bool LinePauses(bool[] spoken, float[] levels, out float wordEnd, out float nextWord, out float lastWord)
        {
            wordEnd = nextWord = lastWord = 0f;
            int first = System.Array.IndexOf(spoken, true), last = System.Array.LastIndexOf(spoken, true);
            if (first < 0) return false;
            lastWord = (last + 1) / (float)WordBlocksPerSecond;
            int run = 0;
            for (int i = first + (int)(0.8f * WordBlocksPerSecond); i < last; i++)
            {
                run = spoken[i] ? 0 : run + 1;
                if (run < WordBlocksPerSecond / 4) continue;
                int from = i - run + 1, next = i + 1;
                while (next < last && !spoken[next]) next++;
                int end = from, start = next;
                if (levels != null && levels.Length == spoken.Length)
                {
                    while (end + 2 < next && !(Under(levels, end) && Under(levels, end + 1) && Under(levels, end + 2))) end++;
                    if (end + 2 >= next) end = from;
                    while (start - 3 >= end && !(Under(levels, start - 1) && Under(levels, start - 2) && Under(levels, start - 3))) start--;
                    if (start - 3 < end) start = next;
                }
                wordEnd = end / (float)WordBlocksPerSecond;
                nextWord = start / (float)WordBlocksPerSecond;
                return true;
            }
            return false;
        }

        private static bool Under(float[] levels, int block) => levels[block] < -WordEdgeDb;
    }
}
