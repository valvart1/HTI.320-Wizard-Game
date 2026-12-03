using UnityEngine;
using UnityEngine.Rendering;

namespace WandQuest
{
    /// <summary>
    /// What the title screen shows, apart from the castle (LEVEL's castleExterior) and the camera (GAMEPLAY's):
    ///  - the title "The Spell of the Crystals" in carved moon-silver letters (Quest/TitleLetters) and the quiet subtitle
    ///  - the rune circle (Quest/TitleRunes) with the four spells' runes, when a player stands ready
    ///  - the prompts at the foot of the screen (idle: "Step into the circle · draw a circle with your wand";
    ///    ready: "Draw the circle")
    ///  - the sky's dressing: twinkling stars, the moon's glow and rays, the clouds under the castle (billows with
    ///    volume in mist, Quest/TitleClouds: they take the scene's light of each prologue beat and the castle's own
    ///    golden glow), moon dust
    ///  - the start (QuestTitleFx.Burst.cs): the circle traces itself bright, flares and bursts into sparks in the
    ///    spells' colours, the letters dissolve into motes, speed streaks and wind-borne motes during the dive
    ///  - the title's own grade: a quest-side Volume (bloom, vignette) at weight 1 only while InTitle
    ///  - the first-person wand (the arena's): out of the picture from TitleStarted to TitleEnded (HideWand)
    /// It only listens (TitleShown, TitlePlayerReady, TitleStarted, TitleEnded). Hidden in the built scene and
    /// until TitleShown, so -quest-no-title shows nothing of it; on TitleEnded everything is switched off and costs
    /// nothing. The letters and the circle are placed in the world from level.titlePose, at fixed points of that
    /// camera's view (viewport positions below), so they sit right wherever LEVEL puts the pose. Nothing is
    /// instantiated while playing: QuestTitleBuilder (Editor/Fx) makes every renderer, particle system and volume.
    /// </summary>
    [DefaultExecutionOrder(40)]
    public partial class QuestTitleFx : MonoBehaviour
    {
        public QuestLevel level;
        public Camera viewCamera;
        [Tooltip("A pose to use when the level has no title pose (look development with -quest-title-demo): the yard's parapet.")]
        public Transform fallbackPose;
        [Tooltip("Everything the title shows: active only during the title.")]
        public GameObject content;

        [Header("Placement in the title camera's view (viewport: 0,0 bottom left; sizes at 16:9)")]
        public float titleDistance = 14f;
        public Vector2 titleViewport = new Vector2(0.5f, 0.795f);
        [Tooltip("The title's width as a part of the screen's width (0.82: the one line of \"The Spell of the Crystals\"; its capitals are about 80 % as tall as the old 12-letter title's at 0.56).")]
        public float titleWidth = 0.82f;
        public Vector2 subtitleViewport = new Vector2(0.5f, 0.672f);
        public float subtitleWidth = 0.25f;
        public float circleDistance = 12f;
        [Tooltip("Above the Keeper's subtitle line at the title, below the subtitle 'The Light of the Castle'.")]
        public Vector2 circleViewport = new Vector2(0.5f, 0.43f);
        [Tooltip("The outer ring's diameter as a part of the screen's height.")]
        public float circleHeight = 0.40f;

        [Header("The letters")]
        public MeshRenderer letters;
        public MeshRenderer subtitle;
        [Tooltip("A soft cold glow behind the title.")]
        public MeshRenderer lettersGlow;
        [Tooltip("Points on the title's face (object space), sorted by x: where the motes start as the letters dissolve.")]
        public Vector3[] letterPoints = new Vector3[0];
        public Vector3[] subtitlePoints = new Vector3[0];
        [Tooltip("The title mesh's box (object space): x min, x max, y min, y max.")]
        public Vector4 lettersExtent = new Vector4(-6.6f, 6.6f, -0.42f, 0.42f);
        public Vector4 subtitleExtent = new Vector4(-1.8f, 1.8f, -0.22f, 0.22f);

        [Header("The rune circle")]
        public MeshRenderer circle;
        public MeshRenderer flash;
        public MeshRenderer shockwave;
        [Tooltip("The four runes' colours (the sparks), each its gesture's spell: Ignite (top, thrust), Shield (right, circle), Disintegration (bottom, zigzag), Levitation (left, swipe up).")]
        public Color[] runeColors = new Color[4];

        [Header("The sky")]
        [Tooltip("Kept on the camera (the stars' mesh is a sky dome).")]
        public Transform sky;
        public MeshRenderer stars;
        public MeshRenderer moonGlow;
        [Tooltip("LEVEL's moon disc (found by name at build time); null = the moon light's direction.")]
        public Transform moonDisc;
        [Tooltip("The clouds under the castle: one pass over the whole picture (Quest/TitleClouds).")]
        public MeshRenderer[] clouds = new MeshRenderer[0];
        [Tooltip("How much of the castle's golden glow (the prologue's beats 1-2) lies on the clouds round it.")]
        public float cloudGlow = 0.05f;
        [Tooltip("Soft lit puffs round the crag's foot (world space, built where the crag is).")]
        public ParticleSystem wisps;
        [Tooltip("The moon's rays: beams in the haze along the moon's direction (Quest/TitleRays).")]
        public MeshRenderer rays;

        [Header("Particles")]
        public ParticleSystem dust;
        public ParticleSystem sparks;
        public ParticleSystem motes;
        public ParticleSystem streaks;
        [Tooltip("Follows the camera: the streaks' emitter (local space).")]
        public Transform streakRig;

        [Header("The prompts (a screen-space canvas, sorting order 40)")]
        public CanvasGroup prompts;
        public CanvasGroup idlePrompt;
        public CanvasGroup readyPrompt;

        [Header("Post")]
        public Volume look;
        public Volume flare;

        [Header("The first-person wand (out of the picture from the start to TitleEnded)")]
        [Tooltip("The arena's wand tip: the wand's mesh, the tip's glow, streak and light, the tip's own sparkles.")]
        public WandArena.WandTip wandTip;
        [Tooltip("The arena's gesture ribbon (its line).")]
        public WandArena.GestureRibbon wandRibbon;

        // ---- state
        private QuestEvents events;
        private bool showing;
        private bool ready;
        private float shownAt;
        private float readyAmount;          // the circle's and the ready prompt's presence, 0..1
        private float reveal;               // the circle drawing itself in, 0..1
        private Material lettersMat, subtitleMat, circleMat, starsMat, moonMat, glowMat, flashMat, shockMat;
        private Material[] cloudMats = new Material[0];
        private float[] cloudFade = new float[0];
        private ParticleSystemRenderer wispRenderer;
        private Material wispMat, raysMat;
        private bool wispsOff;           // the wisps are switched off by their material (opacity 0): never drawn
        private Vector3 lightDir = new Vector3(0.228f, 0.47f, -0.853f);
        private Vector3 moonDir = new Vector3(0.4f, 0.5f, 0.75f).normalized;
        private Color moonColor = new Color(0.9f, 0.95f, 1.2f);
        // The title's own moon light (colour x intensity, linear), as it is before the prologue changes it: the clouds
        // take the scene's light relative to this.
        private Color cloudBaseLight = Color.black;

        /// <summary>The strides of the clouds' walk through the cloud (Quest/TitleClouds _Steps), and on a slow machine.</summary>
        public const int CloudSteps = 16, CloudStepsLean = 11;

        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int MoonDirId = Shader.PropertyToID("_MoonDir");
        private static readonly int MoonColorId = Shader.PropertyToID("_MoonColor");
        private static readonly int RevealId = Shader.PropertyToID("_Reveal");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SweepId = Shader.PropertyToID("_Sweep");
        private static readonly int FormId = Shader.PropertyToID("_Form");
        private static readonly int LightDirId = Shader.PropertyToID("_LightDir");
        private static readonly int LightColorId = Shader.PropertyToID("_LightColor");
        private static readonly int LightRelId = Shader.PropertyToID("_LightRel");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int StepsId = Shader.PropertyToID("_Steps");
        private int formCursor, subFormCursor;
        private bool wandHidden;
        private Renderer[] wandRenderers = new Renderer[0];
        private Behaviour[] wandBehaviours = new Behaviour[0];
        private bool[] wandRenderersOn = new bool[0], wandBehavioursOn = new bool[0];

        /// <summary>True between TitleShown and TitleEnded (as this script saw them).</summary>
        public bool Showing => showing;

        /// <summary>The pose the title is laid out for: the demo's override, the level's title pose, or the fallback.</summary>
        public Transform Pose => overridePose != null ? overridePose : level != null && level.titlePose != null ? level.titlePose : fallbackPose;

        /// <summary>Set by QuestTitleFxDemo for -quest-title-demo-pose (look development only).</summary>
        [System.NonSerialized] public Transform overridePose;

        private void Awake()
        {
            if (content != null) content.SetActive(false);
            if (look != null) { look.weight = 0f; look.enabled = false; }
            if (flare != null) { flare.weight = 0f; flare.enabled = false; }
            lettersMat = Instance(letters);
            subtitleMat = Instance(subtitle);
            circleMat = Instance(circle);
            starsMat = Instance(stars);
            moonMat = Instance(moonGlow);
            glowMat = Instance(lettersGlow);
            flashMat = Instance(flash);
            shockMat = Instance(shockwave);
            if (wisps != null) wispRenderer = wisps.GetComponent<ParticleSystemRenderer>();
            wispMat = Instance(wispRenderer);
            // The cloud pass draws the mist round the crag itself; the builder leaves the wisps at opacity 0. Then they
            // are not simulated or drawn at all (40 large soft particles would only cost fill rate on the laptop).
            wispsOff = wispMat != null && wispMat.HasProperty("_Opacity") && wispMat.GetFloat("_Opacity") <= 0f;
            if (wispsOff && wisps != null) { wisps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); if (wispRenderer != null) wispRenderer.enabled = false; }
            raysMat = Instance(rays);
            AwakePrologue();
            cloudMats = new Material[clouds.Length];
            cloudFade = new float[clouds.Length];
            for (int i = 0; i < clouds.Length; i++)
            {
                cloudMats[i] = Instance(clouds[i]);
                cloudFade[i] = cloudMats[i] != null && cloudMats[i].HasProperty(FadeId) ? cloudMats[i].GetFloat(FadeId) : 1f;
            }
        }

        private static Material Instance(Renderer renderer)
        {
            return renderer != null && renderer.sharedMaterial != null ? renderer.material : null;
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
        }

        private void Start()
        {
            events = QuestEvents.Instance;
            if (events == null) return;
            events.TitleShown += OnShown;
            events.TitlePlayerReady += OnReady;
            events.TitleStarted += OnStarted;
            events.TitleStarted += OnStartedHideWand;
            events.TitleEnded += OnEnded;
            SubscribePrologue(true);
            // TitleShown may have come before this Start (QuestDirector raises it in its own Start).
            if (events.InTitle) OnShown();
            if (events.TitlePlayerIsReady) OnReady(true);
        }

        private void OnDestroy()
        {
            if (events != null)
            {
                events.TitleShown -= OnShown;
                events.TitlePlayerReady -= OnReady;
                events.TitleStarted -= OnStarted;
                events.TitleStarted -= OnStartedHideWand;
                events.TitleEnded -= OnEnded;
                SubscribePrologue(false);
            }
            HideWand(false);
            foreach (Material m in new[] { lettersMat, subtitleMat, circleMat, starsMat, moonMat, glowMat, flashMat, shockMat, wispMat, raysMat, goldGlowMat }) if (m != null) Destroy(m);
            foreach (Material m in cloudMats) if (m != null) Destroy(m);
        }

        // ------------------------------------------------------------------ the events

        private void OnShown()
        {
            if (showing) return;
            showing = true;
            ready = false;
            readyAmount = 0f;
            reveal = 0f;
            shownAt = Time.time;
            cloudBaseLight = Color.black;
            ResetBurst();
            ResetPrologue();
            Place();
            if (content != null) content.SetActive(true);
            if (look != null) { look.enabled = true; look.weight = 1f; }
            if (flare != null) { flare.enabled = true; flare.weight = 0f; }
            // The first light sweep crosses the letters just after they have formed.
            SweepIn(3.0f);
            formCursor = subFormCursor = 0;
            Apply(0f);
            Debug.Log("[QuestFx] title shown" + (level != null && level.titlePose != null ? "" : " (no title pose: the fallback view)"));
        }

        private void OnReady(bool isReady)
        {
            // The title answers the player who steps in: a light sweep runs over it at once.
            if (isReady && !ready && showing && !Started) SweepIn(0.15f);
            ready = isReady;
        }

        /// <summary>Times the letters' light sweep so that the band starts across them 'seconds' from now (and then every period).</summary>
        private void SweepIn(float seconds)
        {
            if (lettersMat == null) return;
            Vector4 sweep = lettersMat.GetVector(SweepId);
            float period = Mathf.Max(sweep.y, 0.1f);
            sweep.w = period - Mathf.Repeat(Time.timeSinceLevelLoad + seconds, period);
            lettersMat.SetVector(SweepId, sweep);
            if (subtitleMat != null) subtitleMat.SetVector(SweepId, sweep);
        }

        private void OnEnded()
        {
            HideWand(false);
            if (!showing) return;
            showing = false;
            if (content != null) content.SetActive(false);
            if (look != null) { look.weight = 0f; look.enabled = false; }
            if (flare != null) { flare.weight = 0f; flare.enabled = false; }
            if (cold != null) { cold.weight = 0f; cold.enabled = false; }
            Debug.Log("[QuestFx] title ended: its effects are off");
        }

        private void OnStartedHideWand()
        {
            if (showing) HideWand(true);
        }

        /// <summary>
        /// From the start (the circle drawn, or the operator's Enter) to TitleEnded the first-person wand is out of the
        /// picture: its mesh, the tip's glow, streak and light, the tip's own sparkles and motes (WandTip off; QuestWandLook
        /// sheds no stars from a tip that is off) and the gesture ribbon. While the title waits it stays, for drawing the
        /// circle. The WandRig keeps running (WandRig.Instance, the camera's spring guard). Showing it again puts back
        /// exactly what was on before.
        /// </summary>
        private void HideWand(bool hide)
        {
            if (hide == wandHidden) return;
            wandHidden = hide;
            if (hide)
            {
                WandArena.WandTip tip = wandTip != null ? wandTip : WandArena.WandTip.Instance;
                wandRenderers = new Renderer[]
                {
                    tip != null ? tip.wandRenderer : null, tip != null ? tip.halo : null, tip != null ? tip.streak : null,
                    wandRibbon != null ? wandRibbon.line : null,
                };
                wandBehaviours = new Behaviour[] { tip, tip != null ? tip.tipLight : null };
                wandRenderersOn = new bool[wandRenderers.Length];
                wandBehavioursOn = new bool[wandBehaviours.Length];
                for (int i = 0; i < wandRenderers.Length; i++)
                    if (wandRenderers[i] != null) { wandRenderersOn[i] = wandRenderers[i].enabled; wandRenderers[i].enabled = false; }
                for (int i = 0; i < wandBehaviours.Length; i++)
                    if (wandBehaviours[i] != null) { wandBehavioursOn[i] = wandBehaviours[i].enabled; wandBehaviours[i].enabled = false; }
                Debug.Log("[Title] the first-person wand is hidden until the title ends");
                return;
            }
            for (int i = 0; i < wandRenderers.Length; i++) if (wandRenderers[i] != null) wandRenderers[i].enabled = wandRenderersOn[i];
            for (int i = 0; i < wandBehaviours.Length; i++) if (wandBehaviours[i] != null) wandBehaviours[i].enabled = wandBehavioursOn[i];
        }

        // ------------------------------------------------------------------ placement

        /// <summary>A point of the title camera's view: viewport (0..1, y up) at a distance along the view.</summary>
        private Vector3 ViewPoint(Transform pose, Vector2 viewport, float distance)
        {
            float tanV = Mathf.Tan(Fov() * 0.5f * Mathf.Deg2Rad), tanH = tanV * 16f / 9f;
            var local = new Vector3((viewport.x * 2f - 1f) * tanH * distance, (viewport.y * 2f - 1f) * tanV * distance, distance);
            return pose.position + pose.rotation * local;
        }

        private float Fov() => viewCamera != null ? viewCamera.fieldOfView : 58f;

        /// <summary>Puts the letters, the circle and the dust at their places for the title pose.</summary>
        private void Place()
        {
            Transform pose = Pose;
            if (pose == null && viewCamera != null) pose = viewCamera.transform;
            if (pose == null) return;
            float tanV = Mathf.Tan(Fov() * 0.5f * Mathf.Deg2Rad), tanH = tanV * 16f / 9f;
            Vector3 up = pose.up;

            if (letters != null)
            {
                Vector3 at = ViewPoint(pose, titleViewport, titleDistance);
                float width = titleWidth * 2f * tanH * titleDistance;
                float scale = width / Mathf.Max(lettersExtent.y - lettersExtent.x, 0.01f);
                letters.transform.SetPositionAndRotation(at, Quaternion.LookRotation(at - pose.position, up));
                letters.transform.localScale = Vector3.one * scale;
                if (lettersGlow != null)
                {
                    lettersGlow.transform.SetPositionAndRotation(at + (at - pose.position).normalized * 0.6f, letters.transform.rotation);
                    // About the old glow's size on screen (it was width x 1.5 by width x 0.42 at the old title's 0.56):
                    // the one-line title is wider but lower, so the glow is a little wider and not taller.
                    lettersGlow.transform.localScale = new Vector3(width * 1.3f, width * 0.24f, 1f);
                }
            }
            if (subtitle != null)
            {
                Vector3 at = ViewPoint(pose, subtitleViewport, titleDistance);
                float width = subtitleWidth * 2f * tanH * titleDistance;
                float scale = width / Mathf.Max(subtitleExtent.y - subtitleExtent.x, 0.01f);
                subtitle.transform.SetPositionAndRotation(at, Quaternion.LookRotation(at - pose.position, up));
                subtitle.transform.localScale = Vector3.one * scale;
            }
            if (circle != null)
            {
                Vector3 at = ViewPoint(pose, circleViewport, circleDistance);
                float ring = circleHeight * 2f * tanV * circleDistance;      // the outer ring's diameter (m)
                float quad = ring * 120f / 94f;                              // the shader's quad is 120 units, the ring 94 across
                circle.transform.SetPositionAndRotation(at, Quaternion.LookRotation(at - pose.position, up));
                circle.transform.localScale = new Vector3(quad, quad, 1f);
                if (flash != null)
                {
                    flash.transform.SetPositionAndRotation(at - (at - pose.position).normalized * 0.3f, circle.transform.rotation);
                    flash.transform.localScale = Vector3.one * ring * 0.9f;
                }
                if (shockwave != null)
                {
                    shockwave.transform.SetPositionAndRotation(at, circle.transform.rotation);
                    shockwave.transform.localScale = Vector3.one * ring;
                }
            }
            if (dust != null)
            {
                // The dust drifts through a box in front of the title camera, from near the letters to the castle.
                dust.transform.SetPositionAndRotation(pose.position + pose.forward * 16f, pose.rotation);
            }
        }

        // ------------------------------------------------------------------ every frame

        private void Update()
        {
            if (!showing) return;
            float now = Time.time;
            float dt = Time.deltaTime;
            readyAmount = Mathf.MoveTowards(readyAmount, ready ? 1f : 0f, dt / (ready ? 0.7f : 0.5f));
            if (ready || Started) reveal = Mathf.MoveTowards(reveal, 1f, dt / 1.1f);
            else if (readyAmount <= 0f) reveal = 0f;
            Apply(now - shownAt);
            if (Started) Burst(now - startedAt, dt);
            UpdatePrologue(dt);
        }

        /// <summary>Everything that depends only on the time since TitleShown and on the ready state.</summary>
        private void Apply(float sinceShown)
        {
            // The letters form from the left as the start fade lifts (a bright ragged front), the subtitle after them.
            float form = Smooth01((sinceShown - 0.5f) / 2.1f);
            float subForm = Smooth01((sinceShown - 1.9f) / 1.5f);
            float intro = Smooth01((sinceShown - 0.3f) / 0.8f);
            float skyIn = Smooth01(sinceShown / 1.5f);
            float diveAt = DiveAt;          // the dive's last second (after the prologue, if there is one)
            float gone = float.IsInfinity(diveAt) ? 0f : Smooth01((Time.time - diveAt - 2.2f) / 0.9f);

            if (lettersMat != null) { lettersMat.SetFloat(FadeId, intro); lettersMat.SetFloat(FormId, form); }
            if (subtitleMat != null) { subtitleMat.SetFloat(FadeId, 1f); subtitleMat.SetFloat(FormId, subForm); }
            if (glowMat != null) glowMat.SetFloat(FadeId, form * (1f - Dissolved));
            if (form < 1f) Sparkle(letters, letterPoints, lettersExtent, form, ref formCursor, 260, 0.8f);
            if (subForm < 1f) Sparkle(subtitle, subtitlePoints, subtitleExtent, subForm, ref subFormCursor, 70, 0.5f);
            if (starsMat != null) starsMat.SetFloat(FadeId, skyIn * (1f - gone));
            if (moonMat != null) moonMat.SetFloat(FadeId, skyIn * (1f - gone));
            for (int i = 0; i < cloudMats.Length; i++) if (cloudMats[i] != null) cloudMats[i].SetFloat(FadeId, cloudFade[i] * skyIn);
            if (wispMat != null) wispMat.SetFloat(FadeId, skyIn);
            if (raysMat != null) raysMat.SetFloat(FadeId, skyIn * (1f - gone) * raysShown);

            if (circleMat != null && !Started)
            {
                circleMat.SetFloat(RevealId, EaseOut(reveal));
                circleMat.SetFloat(AlphaId, Smooth01(readyAmount));
            }
            if (circle != null) circle.enabled = readyAmount > 0f || Started;

            if (prompts != null)
            {
                float breathe = 0.62f + 0.38f * (0.5f + 0.5f * Mathf.Sin(sinceShown * Mathf.PI * 2f / 3.2f));
                prompts.alpha = Smooth01((sinceShown - 2.2f) / 1.2f) * (1f - PromptsOut);
                if (idlePrompt != null) idlePrompt.alpha = (1f - Smooth01(readyAmount)) * breathe;
                if (readyPrompt != null) readyPrompt.alpha = Smooth01(readyAmount) * Mathf.Lerp(breathe, 1f, 0.35f);
            }
            if (look != null) look.weight = 1f - gone;

            // On a slow machine (the arena's quality ladder at half atmosphere): the wisps and the rays go, and the
            // clouds are walked in fewer strides.
            bool lean = WandArena.QualityLadder.HalfAtmosphere;
            if (wispRenderer != null) wispRenderer.enabled = !lean && !wispsOff;
            if (rays != null) rays.enabled = !lean;
            foreach (Material m in cloudMats) if (m != null) m.SetFloat(StepsId, lean ? CloudStepsLean : CloudSteps);
        }

        private void LateUpdate()
        {
            if (!showing) return;
            Follow(viewCamera);
        }

        private void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!showing || camera == null || camera != viewCamera) return;
            Follow(camera);
        }

        /// <summary>The sky's things stay on the camera; the moon's direction and colour go to the materials.</summary>
        private void Follow(Camera camera)
        {
            if (camera == null) return;
            Vector3 eye = camera.transform.position;
            if (moonDisc != null) moonDir = (moonDisc.position - eye).normalized;
            else if (level != null && level.moon != null) moonDir = -level.moon.transform.forward;
            if (level != null && level.moon != null && level.moon.enabled)
            {
                moonColor = level.moon.color * Mathf.Clamp(level.moon.intensity, 0.6f, 1.6f);
                lightDir = -level.moon.transform.forward;
            }

            if (sky != null) sky.position = eye;
            if (moonGlow != null)
            {
                moonGlow.transform.SetPositionAndRotation(eye + moonDir * MoonGlowDistance, Quaternion.LookRotation(moonDir));
            }
            if (streakRig != null) streakRig.SetPositionAndRotation(eye, camera.transform.rotation);

            var dir = new Vector4(moonDir.x, moonDir.y, moonDir.z, 0f);
            if (lettersMat != null) { lettersMat.SetVector(MoonDirId, dir); lettersMat.SetColor(MoonColorId, moonColor); }
            if (subtitleMat != null) { subtitleMat.SetVector(MoonDirId, dir); subtitleMat.SetColor(MoonColorId, moonColor); }
            if (starsMat != null) starsMat.SetVector(MoonDirId, dir);
            var toLight = new Vector4(lightDir.x, lightDir.y, lightDir.z, 0f);
            Color lightColor = level != null && level.moon != null ? level.moon.color * Mathf.Clamp(level.moon.intensity / 2.3f, 0.5f, 1.6f) : moonColor;
            // The clouds: lit from the moon's disc, in the scene's light of this moment relative to the title's own (the
            // prologue's golden and dark beats), with the castle's golden glow on the billows round it.
            Vector4 relative = Vector4.one;
            if (level != null && level.moon != null && level.moon.enabled)
            {
                Color now = level.moon.color.linear * level.moon.intensity;
                if (!prologueSeen || cloudBaseLight.maxColorComponent <= 0f) cloudBaseLight = now;
                relative = new Vector4(Relative(now.r, cloudBaseLight.r), Relative(now.g, cloudBaseLight.g), Relative(now.b, cloudBaseLight.b), 0f);
            }
            Color gold = goldGlowColor * (glowLevel * cloudGlow);
            foreach (Material m in cloudMats)
            {
                if (m == null) continue;
                m.SetVector(MoonDirId, dir);
                m.SetVector(LightRelId, relative);
                Vector4 glow = m.GetVector(GlowId);
                m.SetVector(GlowId, new Vector4(gold.r, gold.g, gold.b, glow.w));
            }
            if (wispMat != null) { wispMat.SetVector(MoonDirId, dir); wispMat.SetVector(LightDirId, toLight); wispMat.SetColor(LightColorId, lightColor); }
            if (raysMat != null) raysMat.SetVector(MoonDirId, dir);
        }

        /// <summary>A light's channel now as a share of what it was (0..3; 1 when it was nothing).</summary>
        private static float Relative(float now, float before) => before > 1e-4f ? Mathf.Clamp(now / before, 0f, 3f) : 1f;

        /// <summary>How far from the camera the moon's glow card stands (m); its size follows (MoonGlowHalfDegrees).</summary>
        public const float MoonGlowDistance = 15f;
        public const float MoonGlowHalfDegrees = 26f;

        // ------------------------------------------------------------------ helpers

        private static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private static float EaseOut(float x)
        {
            x = Mathf.Clamp01(x);
            return 1f - (1f - x) * (1f - x) * (1f - x);
        }

        /// <summary>0 before 'from', up to 1 at 'peak', back to 0 at 'to' (smooth).</summary>
        private static float Bump(float t, float from, float peak, float to)
        {
            if (t <= from || t >= to) return 0f;
            return t < peak ? Smooth01((t - from) / Mathf.Max(peak - from, 1e-4f)) : 1f - Smooth01((t - peak) / Mathf.Max(to - peak, 1e-4f));
        }
    }
}
