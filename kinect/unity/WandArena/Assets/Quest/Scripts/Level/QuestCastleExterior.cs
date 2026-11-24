using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The castle seen from outside (QuestLevel.castleExterior) shows only while the title runs: from TitleShown to
    /// TitleEnded (QuestEvents), never in the quest, so the quest's light, shadows and render checks never see it. While
    /// it shows, the title's light and air are on: the camera's far clip for the far range, the night's ambient light and
    /// a thin moonlit haze, and the scene's one moon light turned for the castle (no cookie: Act I's pools of moonlight are
    /// a temple's). At TitleEnded (under the dive's black) everything is put back exactly as it was. This is the only
    /// script that writes those while the title runs; FX's QuestLighting owns them again from TitleEnded on.
    /// Sits on the level's root (always active); the exterior itself is built inactive.
    /// </summary>
    public class QuestCastleExterior : MonoBehaviour
    {
        [Tooltip("The level (its moon light) and the exterior (QuestLevel.castleExterior).")]
        public QuestLevel level;
        public GameObject exterior;
        [Tooltip("The quest's camera: its far clip changes while the title shows.")]
        public Camera viewCamera;

        [Header("The title's light and air (set by the level's scene builder)")]
        public float farClip = 2600f;
        public QuestAmbient ambient;
        public Color moonColor = new Color(0.66f, 0.75f, 0.92f);
        public float moonIntensity = 1.6f;
        [Tooltip("The moon light's direction while the title shows (from the light toward the scene).")]
        public Vector3 moonForward = new Vector3(-0.5f, -0.42f, 0.75f);
        [Tooltip("Dust and smoke under the open sky (MoonBeams.particleAmbient).")]
        public Color particleAmbient = new Color(0.42f, 0.47f, 0.6f);
        [Tooltip("The pipeline's shadow distance and cascades while the title shows (the castle 120-200 m off throws real moon " +
                 "shadows); put back at TitleEnded and on destroy (the pipeline asset is shared and saved). 0 = leave them.")]
        public float shadowDistance = 280f;
        public int shadowCascades = 2;

        [Header("The prologue (QuestEvents.PrologueStarted / PrologueBeat 1..5 / PrologueEnded)")]
        [Tooltip("The lit windows in groups, in the order they go out when the dragon tears the light away (beat 3).")]
        public Renderer[] windowGroups = new Renderer[0];
        [Tooltip("The windows that are dark at the title and lit only in the castle's golden light (beats 1-2; first to go out).")]
        public Renderer goldWindows;
        [Tooltip("The torches and lanterns (they go out last and come back first).")]
        public Renderer lights;
        [Tooltip("Glow cards that belong to the torches and lanterns (on and off with them).")]
        public Renderer[] lightGlows = new Renderer[0];
        [Tooltip("The golden glow round the keep and the pillar of light over the crystal (off outside beats 1-3).")]
        public Renderer keepGlow;
        public Renderer lightPillar;
        [Tooltip("The castle's light at its fullest (beat 2): the moon warmer and brighter, the night's air warmer.")]
        public Color goldMoonColor = new Color(1f, 0.85f, 0.62f);
        public float goldMoonIntensity = 3.4f;
        public QuestAmbient goldAmbient;
        [Tooltip("After the light is gone (beat 4): a cold, dim moon and dark air.")]
        public Color darkMoonColor = new Color(0.42f, 0.5f, 0.7f);
        public float darkMoonIntensity = 1.1f;
        public QuestAmbient darkAmbient;
        [Tooltip("How much brighter the windows burn at the light's fullest.")]
        public float goldWindowBoost = 2.6f;
        [Tooltip("Beat 3's drain when the Keeper's line gives no length (s).")]
        public float drainSeconds = 6f;
        [Tooltip("Seconds into beat 3 when the prologue's dragon passes through the pillar of light (TITLE FX's flight sets it): the pillar goes out then.")]
        public float dragonPassSeconds = 3.04f;

        /// <summary>The prologue's beat being shown (0 = none).</summary>
        public int PrologueBeatShown { get; private set; }

        /// <summary>True while the exterior and the title's light are on.</summary>
        public bool Shown { get; private set; }

        // What the title changed, as it was.
        private float savedFarClip;
        private AmbientMode savedAmbientMode;
        private Color savedSky, savedEquator, savedGround, savedFog;
        private float savedFogDensity;
        private bool savedFogOn;
        private FogMode savedFogMode;
        private Quaternion savedMoonRotation;
        private Texture savedCookie;
        private float savedMoonIntensity, savedBeamsIntensity;
        private Color savedMoonColor, savedBeamsColor, savedParticleAmbient;
        private LightShadows savedShadows;
        private float savedShadowDistance = -1f;
        private int savedCascades = -1;
        private bool saved;

        private void Start()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.TitleShown += OnTitleShown;
            events.TitleEnded += OnTitleEnded;
            events.PrologueStarted += OnPrologueStarted;
            events.PrologueBeat += OnPrologueBeat;
            events.PrologueEnded += OnPrologueEnded;
            events.NarratorLine += OnNarratorLine;
            // The title may have begun before this script's Start.
            if (events.InTitle) Show(true);
        }

        private void OnDestroy()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events != null)
            {
                events.TitleShown -= OnTitleShown;
                events.TitleEnded -= OnTitleEnded;
                events.PrologueStarted -= OnPrologueStarted;
                events.PrologueBeat -= OnPrologueBeat;
                events.PrologueEnded -= OnPrologueEnded;
                events.NarratorLine -= OnNarratorLine;
            }
            if (Shown) Show(false);
        }

        private void OnTitleShown() => Show(true);
        private void OnTitleEnded()
        {
            EndPrologue();
            Show(false);
        }

        /// <summary>
        /// Shows the exterior with the title's light and air (saving what they replace the first time), or hides it and
        /// puts everything back. Showing again while shown applies the title's light again (the level tour sets its own
        /// light for every view before this).
        /// </summary>
        public void Show(bool on)
        {
            if (on)
            {
                if (!saved) Save();
                Apply();
                if (exterior != null && !exterior.activeSelf) exterior.SetActive(true);
                if (!Shown) Debug.Log("[QuestLevel] the castle's exterior shows (the title)");
                Shown = true;
                return;
            }
            EndPrologue();
            if (exterior != null && exterior.activeSelf) exterior.SetActive(false);
            if (saved) Restore();
            if (Shown) Debug.Log("[QuestLevel] the castle's exterior hides (the title ended)");
            Shown = false;
        }

        // ---------------------------------------------------------------- the prologue's light on the castle

        // gold: 0 = the title's night, 1 = the castle's light at its fullest; dark: 1 = the light gone, cold.
        private float gold, dark, glow, pillar, lightsLevel = 1f, windowLevel = 1f;
        private float[] groupLevel = new float[0];
        // Each beat blends from the values it began with.
        private float startGold, startDark, startGlow, startPillar, startLights, startWindow;
        private float[] startGroup = new float[0];
        private float beatTime, beatDrain;
        private bool prologueOn;
        private float lastLineSeconds;
        private string lastLineKey = "";
        private MaterialPropertyBlock glassBlock, glowBlock;
        private Color baseEmission = Color.black, baseGlow = Color.black, baseGold = Color.black;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void OnNarratorLine(string key, string subtitle, float seconds)
        {
            lastLineKey = key ?? "";
            lastLineSeconds = seconds;
            // The drain follows the Keeper's line about the dragon when it starts with (or just after) beat 3.
            if (PrologueBeatShown == 3 && lastLineKey.Contains("prologue-3") && seconds > 1f) beatDrain = seconds * 0.9f;
        }

        private void OnPrologueStarted()
        {
            if (!Shown) return;
            BeginPrologue();
        }

        private void OnPrologueBeat(int beat)
        {
            if (!Shown) return;
            if (!prologueOn) BeginPrologue();
            BeginBeat(beat);
        }

        /// <summary>
        /// Cut short (the operator's skip) while the castle's light is still away from the title's night: it goes back at
        /// SkipPace times beat 5's pace instead of in one frame as the dive begins; TitleEnded puts everything back exactly
        /// (EndPrologue) under the black. After a whole beat 5 there is nothing left to blend: EndPrologue at once.
        /// </summary>
        private void OnPrologueEnded()
        {
            if (Shown && prologueOn && !prologueOnHold && PrologueBeatShown >= 1 && (PrologueBeatShown < 5 || beatTime < Beat5Seconds))
            {
                Debug.Log("[QuestLevel] the prologue was cut short: the castle's light goes back to the title's night quickly");
                if (PrologueBeatShown < 5) BeginBeat(5);
                beatPace = SkipPace;
                return;
            }
            EndPrologue();
        }

        /// <summary>How long beat 5's blend back to the title's night takes (Step), and how much faster after a skip.</summary>
        private const float Beat5Seconds = 2.4f, SkipPace = 3f;
        private float beatPace = 1f;

        private void BeginPrologue()
        {
            if (prologueOn) return;
            prologueOn = true;
            glassBlock ??= new MaterialPropertyBlock();
            glowBlock ??= new MaterialPropertyBlock();
            // The materials' own colours, scaled from here (property blocks only: no asset is ever changed).
            Material glassMaterial = FirstMaterial(windowGroups, 0), glowMaterial = FirstMaterial(windowGroups, 1);
            if (glassMaterial != null && glassMaterial.HasProperty(EmissionId)) baseEmission = glassMaterial.GetColor(EmissionId);
            if (glowMaterial != null && glowMaterial.HasProperty(ColorId)) baseGlow = glowMaterial.GetColor(ColorId);
            Material goldMaterial = keepGlow != null ? keepGlow.sharedMaterial : null;
            if (goldMaterial != null && goldMaterial.HasProperty(ColorId)) baseGold = goldMaterial.GetColor(ColorId);
            gold = dark = glow = pillar = 0f;
            lightsLevel = windowLevel = 1f;
            groupLevel = new float[windowGroups.Length];
            for (int i = 0; i < groupLevel.Length; i++) groupLevel[i] = 1f;
            PrologueBeatShown = 0;
            Debug.Log("[QuestLevel] the castle's prologue light begins");
        }

        private static Material FirstMaterial(Renderer[] renderers, int index)
        {
            foreach (Renderer r in renderers)
                if (r != null && r.sharedMaterials.Length > index && r.sharedMaterials[index] != null) return r.sharedMaterials[index];
            return null;
        }

        private void BeginBeat(int beat)
        {
            PrologueBeatShown = Mathf.Clamp(beat, 1, 5);
            startGold = gold; startDark = dark; startGlow = glow; startPillar = pillar; startLights = lightsLevel; startWindow = windowLevel;
            startGroup = (float[])groupLevel.Clone();
            beatTime = 0f;
            beatPace = 1f;
            beatDrain = drainSeconds;
            if (beat == 3 && lastLineKey.Contains("prologue-3") && lastLineSeconds > 1f) beatDrain = lastLineSeconds * 0.9f;
            Debug.Log("[QuestLevel] the castle's prologue light: beat " + PrologueBeatShown);
            Step(0f);
            ApplyPrologue();
        }

        private void Update()
        {
            if (!prologueOn || PrologueBeatShown == 0 || prologueOnHold) return;
            Step(Time.deltaTime * beatPace);
            ApplyPrologue();
        }

        private static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        /// <summary>Advances the current beat by dt: the light's values as a function of the time into the beat.</summary>
        private void Step(float dt)
        {
            beatTime += dt;
            float t = beatTime;
            switch (PrologueBeatShown)
            {
                case 1:     // the castle holds its light: the gold comes up
                {
                    float k = Ease(t / 2.6f);
                    gold = Mathf.Lerp(startGold, 0.75f, k); dark = Mathf.Lerp(startDark, 0f, k);
                    glow = Mathf.Lerp(startGlow, 0.65f, k); pillar = Mathf.Lerp(startPillar, 0.55f, k);
                    windowLevel = Mathf.Lerp(startWindow, 1f + 0.75f * (goldWindowBoost - 1f), k); lightsLevel = Mathf.Lerp(startLights, 1f, k);
                    for (int i = 0; i < groupLevel.Length; i++) groupLevel[i] = Mathf.Lerp(startGroup[i], 1f, k);
                    break;
                }
                case 2:     // the light at its fullest
                {
                    float k = Ease(t / 2.2f);
                    gold = Mathf.Lerp(startGold, 1f, k); dark = Mathf.Lerp(startDark, 0f, k);
                    glow = Mathf.Lerp(startGlow, 1f, k); pillar = Mathf.Lerp(startPillar, 1f, k);
                    windowLevel = Mathf.Lerp(startWindow, goldWindowBoost, k); lightsLevel = Mathf.Lerp(startLights, 1f, k);
                    for (int i = 0; i < groupLevel.Length; i++) groupLevel[i] = Mathf.Lerp(startGroup[i], 1f, k);
                    break;
                }
                case 3:     // the dragon tears the light away: the gold drains, the windows go out one group after another
                {
                    // Polish, 23 Nov: the prologue's dragon now flies down through the pillar over the crystal
                    // dragonPassSeconds into the beat (TITLE FX's flight: its own 8 s, whatever the line's length): the
                    // pillar goes out as it passes (from 0.25 s before to 0.65 s after), the glow and the gold over the
                    // drain (the line's length), then the windows group by group while it flies off.
                    float d = Mathf.Max(1f, beatDrain);
                    gold = Mathf.Lerp(startGold, 0f, Ease((t - d * 0.2f) / (d * 0.75f)));
                    dark = Mathf.Lerp(startDark, 1f, Ease((t - d * 0.3f) / (d * 0.7f)));
                    glow = Mathf.Lerp(startGlow, 0f, Ease((t - d * 0.3f) / (d * 0.4f)));
                    pillar = Mathf.Lerp(startPillar, 0f, Ease((t - (dragonPassSeconds - 0.25f)) / 0.9f));
                    windowLevel = Mathf.Lerp(startWindow, 1f, Ease((t - d * 0.3f) / (d * 0.3f)));
                    int n = Mathf.Max(1, groupLevel.Length);
                    for (int i = 0; i < groupLevel.Length; i++)
                    {
                        float at = d * (0.42f + 0.48f * i / n);
                        groupLevel[i] = Mathf.Lerp(startGroup[i], 0f, Ease((t - at) / 0.35f));
                    }
                    lightsLevel = Mathf.Lerp(startLights, 0f, Ease((t - d * 0.9f) / 0.5f));
                    break;
                }
                case 4:     // dark and cold
                {
                    float k = Ease(t / 0.8f);
                    gold = Mathf.Lerp(startGold, 0f, k); dark = Mathf.Lerp(startDark, 1f, k);
                    glow = Mathf.Lerp(startGlow, 0f, k); pillar = Mathf.Lerp(startPillar, 0f, k);
                    lightsLevel = Mathf.Lerp(startLights, 0f, k); windowLevel = Mathf.Lerp(startWindow, 1f, k);
                    for (int i = 0; i < groupLevel.Length; i++) groupLevel[i] = Mathf.Lerp(startGroup[i], 0f, k);
                    break;
                }
                default:    // 5: back to the title's night before the dive; the torches first, then the windows one by one
                {
                    float k = Ease(t / 2.4f);
                    gold = Mathf.Lerp(startGold, 0f, k); dark = Mathf.Lerp(startDark, 0f, k);
                    glow = Mathf.Lerp(startGlow, 0f, k); pillar = Mathf.Lerp(startPillar, 0f, k);
                    windowLevel = Mathf.Lerp(startWindow, 1f, k);
                    lightsLevel = Mathf.Lerp(startLights, 1f, Ease(t / 0.8f));
                    int n = Mathf.Max(1, groupLevel.Length);
                    for (int i = 0; i < groupLevel.Length; i++) groupLevel[i] = Mathf.Lerp(startGroup[i], 1f, Ease((t - 0.4f - 1.6f * i / n) / 0.4f));
                    break;
                }
            }
        }

        /// <summary>Writes the prologue's light: the moon and the air (between the title's, the gold's and the dark's), the windows, the glows.</summary>
        private void ApplyPrologue()
        {
            QuestAmbient lit = QuestAmbient.Lerp(ambient, goldAmbient, gold);
            QuestAmbient a = QuestAmbient.Lerp(lit, darkAmbient, dark);
            RenderSettings.ambientSkyColor = a.sky;
            RenderSettings.ambientEquatorColor = a.equator;
            RenderSettings.ambientGroundColor = a.ground;
            Color moonC = Color.Lerp(Color.Lerp(moonColor, goldMoonColor, gold), darkMoonColor, dark);
            float moonI = Mathf.Lerp(Mathf.Lerp(moonIntensity, goldMoonIntensity, gold), darkMoonIntensity, dark);
            Light moon = level != null ? level.moon : null;
            if (moon != null) { moon.color = moonC; moon.intensity = moonI; }
            MoonBeams beams = Beams();
            if (beams != null) { beams.moonColor = moonC; beams.moonIntensity = moonI; }
            for (int i = 0; i < windowGroups.Length; i++) SetGlass(windowGroups[i], (i < groupLevel.Length ? groupLevel[i] : 1f) * windowLevel);
            SetGlass(lights, lightsLevel);
            SetGlass(goldWindows, Mathf.Clamp01(gold * 1.6f - 0.25f) * windowLevel);
            foreach (Renderer r in lightGlows) if (r != null && r.enabled != lightsLevel > 0.3f) r.enabled = lightsLevel > 0.3f;
            SetGold(keepGlow, glow);
            SetGold(lightPillar, pillar);
        }

        private void SetGlass(Renderer r, float level)
        {
            if (r == null) return;
            bool on = level > 0.01f;
            if (r.enabled != on) r.enabled = on;
            if (!on) return;
            glassBlock.SetColor(EmissionId, baseEmission * level);
            r.SetPropertyBlock(glassBlock, 0);
            if (r.sharedMaterials.Length > 1)
            {
                glowBlock.SetColor(ColorId, baseGlow * Mathf.Min(level, 2.2f));
                r.SetPropertyBlock(glowBlock, 1);
            }
        }

        private void SetGold(Renderer r, float level)
        {
            if (r == null) return;
            bool on = level > 0.01f;
            if (r.enabled != on) r.enabled = on;
            if (!on) return;
            glowBlock.SetColor(ColorId, baseGold * level);
            r.SetPropertyBlock(glowBlock);
        }

        /// <summary>The prologue is over (or the title ends): every window, torch and glow as built, the title's light again.</summary>
        private void EndPrologue()
        {
            prologueOnHold = false;
            beatPace = 1f;
            if (!prologueOn) return;
            prologueOn = false;
            PrologueBeatShown = 0;
            foreach (Renderer r in windowGroups) ClearGlass(r);
            ClearGlass(lights);
            if (goldWindows != null) { ClearGlass(goldWindows); goldWindows.enabled = false; }
            foreach (Renderer r in lightGlows) if (r != null) r.enabled = true;
            foreach (Renderer r in new[] { keepGlow, lightPillar })
                if (r != null) { r.SetPropertyBlock(null); r.enabled = false; }
            if (Shown) Apply();
            Debug.Log("[QuestLevel] the castle's prologue light ends (the title's night again)");
        }

        private static void ClearGlass(Renderer r)
        {
            if (r == null) return;
            r.SetPropertyBlock(null, 0);
            if (r.sharedMaterials.Length > 1) r.SetPropertyBlock(null, 1);
            r.enabled = true;
        }

        /// <summary>
        /// The level tour's prologue views: the castle as it looks 'seconds' into beat 'beat' (1..5), every beat before it
        /// played through; beat 0 = no prologue.
        /// </summary>
        public void ShowPrologueForTour(int beat, float seconds)
        {
            EndPrologue();
            if (beat <= 0 || !Shown) return;
            BeginPrologue();
            for (int b = 1; b < beat; b++) { BeginBeat(b); Step(30f); }
            BeginBeat(beat);
            Step(seconds);
            ApplyPrologue();
            // Hold it there (the tour has no events): no further steps.
            prologueOnHold = true;
        }

        private bool prologueOnHold;

        /// <summary>The level tour's views other than the title's: hides the exterior; the tour sets the light and air itself.</summary>
        public void HideForTour()
        {
            EndPrologue();
            if (exterior != null && exterior.activeSelf) exterior.SetActive(false);
            saved = false;
            Shown = false;
        }

        private MoonBeams Beams()
        {
            Light moon = level != null ? level.moon : null;
            if (moon == null) return null;
            MoonBeams beams = moon.GetComponent<MoonBeams>();
            if (beams == null) beams = MoonBeams.Instance;
            return beams != null && beams.moon == moon ? beams : null;
        }

        private void Save()
        {
            saved = true;
            savedFarClip = viewCamera != null ? viewCamera.farClipPlane : 0f;
            savedAmbientMode = RenderSettings.ambientMode;
            savedSky = RenderSettings.ambientSkyColor;
            savedEquator = RenderSettings.ambientEquatorColor;
            savedGround = RenderSettings.ambientGroundColor;
            savedFog = RenderSettings.fogColor;
            savedFogDensity = RenderSettings.fogDensity;
            savedFogOn = RenderSettings.fog;
            savedFogMode = RenderSettings.fogMode;
            Light moon = level != null ? level.moon : null;
            if (moon != null)
            {
                savedMoonRotation = moon.transform.rotation;
                savedCookie = moon.cookie;
                savedMoonIntensity = moon.intensity;
                savedMoonColor = moon.color;
                savedShadows = moon.shadows;
            }
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null && shadowDistance > 0f)
            {
                savedShadowDistance = urp.shadowDistance;
                savedCascades = urp.shadowCascadeCount;
            }
            MoonBeams beams = Beams();
            if (beams != null)
            {
                savedBeamsIntensity = beams.moonIntensity;
                savedBeamsColor = beams.moonColor;
                savedParticleAmbient = beams.particleAmbient;
            }
        }

        private void Apply()
        {
            if (viewCamera != null) viewCamera.farClipPlane = farClip;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ambient.sky;
            RenderSettings.ambientEquatorColor = ambient.equator;
            RenderSettings.ambientGroundColor = ambient.ground;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = ambient.fog;
            RenderSettings.fogDensity = ambient.fogDensity;
            Light moon = level != null ? level.moon : null;
            if (moon != null)
            {
                if (moonForward.sqrMagnitude > 1e-6f) moon.transform.rotation = Quaternion.LookRotation(moonForward.normalized);
                moon.cookie = null;
                moon.intensity = moonIntensity;
                moon.color = moonColor;
                if (shadowDistance > 0f && moon.shadows == LightShadows.None) moon.shadows = LightShadows.Soft;
            }
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null && shadowDistance > 0f)
            {
                urp.shadowDistance = shadowDistance;
                urp.shadowCascadeCount = Mathf.Clamp(shadowCascades, 1, 4);
            }
            MoonBeams beams = Beams();
            if (beams != null)
            {
                // MoonBeams writes the light's intensity and colour every frame from these.
                beams.moonIntensity = moonIntensity;
                beams.moonColor = moonColor;
                beams.particleAmbient = particleAmbient;
            }
        }

        private void Restore()
        {
            saved = false;
            if (viewCamera != null && savedFarClip > 0f) viewCamera.farClipPlane = savedFarClip;
            RenderSettings.ambientMode = savedAmbientMode;
            RenderSettings.ambientSkyColor = savedSky;
            RenderSettings.ambientEquatorColor = savedEquator;
            RenderSettings.ambientGroundColor = savedGround;
            RenderSettings.fogColor = savedFog;
            RenderSettings.fogDensity = savedFogDensity;
            RenderSettings.fog = savedFogOn;
            RenderSettings.fogMode = savedFogMode;
            Light moon = level != null ? level.moon : null;
            if (moon != null)
            {
                moon.transform.rotation = savedMoonRotation;
                moon.cookie = savedCookie;
                moon.intensity = savedMoonIntensity;
                moon.color = savedMoonColor;
                moon.shadows = savedShadows;
            }
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null && savedShadowDistance >= 0f)
            {
                urp.shadowDistance = savedShadowDistance;
                urp.shadowCascadeCount = savedCascades;
                savedShadowDistance = -1f;
            }
            MoonBeams beams = Beams();
            if (beams != null)
            {
                beams.moonIntensity = savedBeamsIntensity;
                beams.moonColor = savedBeamsColor;
                beams.particleAmbient = savedParticleAmbient;
            }
        }

        /// <summary>
        /// What is wrong with the level's title fields in a built scene (empty = nothing): the exterior must exist and be
        /// inactive (only the title shows it), the title's pose and at least four dive waypoints must be set, the dive must
        /// end low, in front of the temple's gate, looking along the way station 0 looks. For the self test and the scene build.
        /// </summary>
        public static List<string> Problems(QuestLevel level)
        {
            var problems = new List<string>();
            if (level == null) { problems.Add("no QuestLevel"); return problems; }
            if (level.castleExterior == null) problems.Add("castleExterior is not set");
            else
            {
                if (level.castleExterior.activeSelf) problems.Add("castleExterior is active in the built scene (only the title shows it)");
                if (level.castleExterior.GetComponentsInChildren<Renderer>(true).Length == 0) problems.Add("castleExterior has no renderers");
            }
            if (level.titlePose == null) problems.Add("titlePose is not set");
            if (level.titleDive == null || level.titleDive.Length < 4) problems.Add("titleDive needs at least 4 waypoints");
            else
            {
                foreach (Transform t in level.titleDive) if (t == null) problems.Add("titleDive has an empty waypoint");
                Transform last = level.titleDive[level.titleDive.Length - 1];
                Transform start = level.stations != null && level.stations.Length > 0 ? level.stations[0] : null;
                if (last != null && start != null)
                {
                    if (last.position.y > start.position.y + 4f || Vector3.Distance(last.position, start.position) > 25f)
                        problems.Add("the dive does not end near the temple's gate (station 0)");
                    if (Vector3.Angle(Vector3.ProjectOnPlane(last.forward, Vector3.up), Vector3.ProjectOnPlane(start.forward, Vector3.up)) > 15f)
                        problems.Add("the dive's last waypoint does not look the way station 0 looks");
                }
            }
            // The switch sits on the exterior's parent (the level's root), which is always active.
            Transform parent = level.castleExterior != null ? level.castleExterior.transform.parent : null;
            QuestCastleExterior sw = parent != null ? parent.GetComponent<QuestCastleExterior>() : null;
            if (sw == null || sw.exterior != level.castleExterior) problems.Add("no QuestCastleExterior on the exterior's parent switches it");
            return problems;
        }
    }
}
