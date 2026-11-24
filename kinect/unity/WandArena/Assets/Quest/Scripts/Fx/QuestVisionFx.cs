using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The vision in the sanctum (QUEST-SPEC-ACTS-2-3.md 3.5, medium and full): while the first crystal's light
    /// still climbs, a beam from its tip strikes the round panel in the far wall and a vision forms there: the
    /// dragon's cave high in the cliff, the great dark crystal's light inside, and the dragon's shape crossing it.
    /// The picture is baked once in the editor (QuestVisionBake: T_QuestVision, no second camera at run time) and
    /// shown on a card with the swirl shader Quest/Vision.
    ///  - SpellSucceeded on the crystal, when the ending plays (the VisionCard part is shown: the run has the
    ///    ascent): at the row's endingVisionAt (4 s) the beam strikes the panel (a bright zing, a ring of light);
    ///    the vision swirls in and clears over the next seconds; the dragon's shape crosses the cave's light, a
    ///    distant roar answers
    ///  - ActEnded(1, true) (7 s): the crystal's burst pours into the beam: the beam swells, light streams along it,
    ///    the vision brightens (QuestCrystalFx keeps its flash out of it: no flash over the vision)
    ///  - ActStarted(2) (9 s; earlier on a skip): the vision fades and the beam dies; the far wall opens
    ///    (QuestStairDoorFx).
    /// In short nothing of this plays (the card is hidden and the victory follows the crystal).
    /// </summary>
    public class QuestVisionFx : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        [Tooltip("The vision's card (Quest/Vision), on the round panel.")]
        public Renderer card;
        [Tooltip("The beam from the crystal's tip to the panel (world space).")]
        public LineRenderer beam;
        [Tooltip("The first crystal's tip (set by the scene builder from its meshes).")]
        public Vector3 crystalTip = new Vector3(0f, 3.4f, 46f);
        [Tooltip("The part that shows the ending is played (the VisionCard length part); empty: always.")]
        public GameObject endingPart;

        [Header("Timing and look")]
        [Tooltip("Seconds from the strike until the vision has cleared (the burst at 7 s finishes it).")]
        public float formSeconds = 2.2f;            // polish, 22 Nov: 3.4; the clear picture now holds about 1 s longer
        public float fadeSeconds = 2.4f;            // it lingers into the first steps of the walk (was 1.6)
        [Tooltip("When the dragon's shape crosses, seconds after the strike, and how long it takes.")]
        public float silhouetteAt = 1.2f, silhouetteSeconds = 3.8f;
        public float roarAt = 2.2f;
        public float beamWidth = 0.09f;

        private enum Phase { Idle, Waiting, Showing, Fading, Done }

        private Phase phase;
        private float castAt, visionAt = 4f, walkAt = 9f, strikeAt, fadeAt, burstAt = -1f, streamCarry;
        private bool roared;
        /// <summary>The first crystal's teal (its own colour since decision 48; Restoration is retired): the beam and the vision's light.</summary>
        private static readonly Tint CrystalTeal = new Tint(0x7F, 0xFF, 0xE0, 4f);
        private Tint tint = CrystalTeal;
        private MaterialPropertyBlock block;
        private readonly Vector3[] points = new Vector3[2];

        private static readonly int FormId = Shader.PropertyToID("_Form");
        private static readonly int BrightId = Shader.PropertyToID("_Bright");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int SilId = Shader.PropertyToID("_Sil");

        private Vector3 Panel => card != null ? card.transform.position : crystalTip + Vector3.forward * 8f;

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            if (card != null) card.enabled = false;
            if (beam != null) beam.enabled = false;
        }

        private void Start()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.SpellSucceeded += OnSpellSucceeded;
            events.ActEnded += OnActEnded;
            events.ActStarted += OnActStarted;
        }

        private void OnDestroy()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.SpellSucceeded -= OnSpellSucceeded;
            events.ActEnded -= OnActEnded;
            events.ActStarted -= OnActStarted;
        }

        private void OnSpellSucceeded(QuestCast cast)
        {
            if (cast.target == null || cast.target != level.crystal || phase != Phase.Idle) return;
            if (endingPart != null && !endingPart.activeInHierarchy) return;     // short: the victory follows
            QuestStageEntry row = QuestEvents.Instance.spells != null ? QuestEvents.Instance.spells.Stage(QuestStage.Crystal) : null;
            if (row != null && row.endingVisionAt > 0f) visionAt = row.endingVisionAt;
            if (row != null && row.endingWalkAt > 0f) walkAt = row.endingWalkAt;
            castAt = Time.time;
            phase = Phase.Waiting;
        }

        private void OnActEnded(int act, bool questGoesOn)
        {
            if (act != 1 || !questGoesOn || (phase != Phase.Waiting && phase != Phase.Showing)) return;
            if (phase == Phase.Waiting) Strike();
            burstAt = Time.time;
            // The burst pours into the beam: light streams from the crystal to the panel, the panel blooms.
            FxLibrary fx = FxLibrary.Instance;
            fx.Glow(Panel, tint.Scaled(0.5f), 1.5f, 4.5f, 0.9f);
            fx.Sparks(crystalTip, (Panel - crystalTip).normalized, 12f, 30, tint.color, 6f, 12f, 0.03f, 0.9f);
        }

        private void OnActStarted(int act)
        {
            if (act != 2) return;
            if (phase == Phase.Waiting || phase == Phase.Showing) BeginFade();
        }

        private void Strike()
        {
            phase = Phase.Showing;
            strikeAt = Time.time;
            roared = false;
            FxLibrary fx = FxLibrary.Instance;
            Vector3 panel = Panel;
            QuestWorldAudio.Play(QuestWorldSfx.BeamStrike, panel, 0.8f);
            fx.Glow(panel, tint.Scaled(0.7f), 0.4f, 3.2f, 0.5f);
            fx.Star(panel, tint.Scaled(0.6f), 0.5f, 2.8f, 0.4f, 90f);
            fx.Sparks(panel, -card.transform.forward, 60f, 20, tint.color, 1.5f, 4f, 0.025f, 0.8f);
            fx.Glow(crystalTip, tint.Scaled(0.5f), 0.3f, 1.4f, 0.4f);
            if (card != null) card.enabled = true;
            if (beam != null) beam.enabled = true;
        }

        private void BeginFade()
        {
            if (phase == Phase.Waiting) { phase = Phase.Done; return; }
            phase = Phase.Fading;
            fadeAt = Time.time;
        }

        private void Update()
        {
            if (phase == Phase.Idle || phase == Phase.Done) return;
            float now = Time.time;
            if (phase == Phase.Waiting)
            {
                if (now - castAt >= visionAt) Strike();
                else return;
            }
            // The walk's moment came and the act did not start (an old director): fade anyway.
            if (phase == Phase.Showing && now - castAt >= walkAt + 0.5f) BeginFade();

            float since = now - strikeAt;
            float burst = burstAt >= 0f ? Mathf.Exp(-(now - burstAt) * 1.2f) : 0f;
            float poured = burstAt >= 0f ? Mathf.Clamp01((now - burstAt) / 0.6f) : 0f;
            float form = Mathf.Max(1f - Mathf.Pow(1f - Mathf.Clamp01((since - 0.2f) / formSeconds), 2.2f), poured);
            float fade = phase == Phase.Fading ? 1f - Mathf.Clamp01((now - fadeAt) / fadeSeconds) : Mathf.Clamp01(since / 0.5f);
            // (polish, 22 Nov) less bright than before (1.3 + 1.6 burst): the bloom of the sanctum washed the picture out.
            float bright = (1.1f + 0.9f * burst + 0.2f * poured) * (0.95f + 0.05f * Mathf.Sin(now * 3.1f));

            // The dragon's shape crosses the cave's light from right to left, in front of the dark crystal (the bake's
            // crystal stands at uv (0.6, 0.44)): its body passes over the crystal halfway across, rising a little.
            float s = Mathf.Clamp01((since - silhouetteAt) / silhouetteSeconds);
            float sx = Mathf.Lerp(0.62f, -0.42f, s);
            float sy = -0.05f + 0.035f * Mathf.Sin(s * Mathf.PI) + 0.01f * Mathf.Sin(now * 9f);
            float shown = s > 0f && s < 1f ? 0.95f : 0f;
            if (!roared && since >= roarAt)
            {
                roared = true;
                QuestAudio.Play(QuestSfx.DistantRoar, Panel + Vector3.up * 2f, 0.6f, 0.8f);
            }

            if (card != null)
            {
                block.SetFloat(FormId, form);
                block.SetFloat(BrightId, bright);
                block.SetFloat(FadeId, fade);
                block.SetVector(SilId, new Vector4(sx, sy, 0.42f, shown));
                card.SetPropertyBlock(block);
                if (fade <= 0.001f && phase == Phase.Fading) card.enabled = false;
            }
            if (fade > 0.01f) QuestWorldAudio.Hold(QuestWorldLoop.VisionHum, 0.22f * fade * (0.8f + 0.4f * burst));
            UpdateBeam(since, burst, fade, now);

            if (phase == Phase.Fading && fade <= 0.001f)
            {
                phase = Phase.Done;
                if (beam != null) beam.enabled = false;
            }
        }

        private void UpdateBeam(float since, float burst, float fade, float now)
        {
            if (beam == null) return;
            // It shoots from the tip to the panel in a quarter of a second, then holds, swelling with the burst.
            float reach = Mathf.Clamp01(since / 0.25f);
            Vector3 panel = Panel;
            points[0] = crystalTip;
            points[1] = Vector3.Lerp(crystalTip, panel, reach);
            beam.positionCount = 2;
            beam.SetPositions(points);
            float beamFade = phase == Phase.Fading ? Mathf.Clamp01(1f - (now - fadeAt) / (fadeSeconds * 0.5f)) : 1f;
            float pulse = 0.85f + 0.15f * Mathf.Sin(now * 13f) * Mathf.Sin(now * 5.3f);
            beam.widthMultiplier = beamWidth * (1f + 2.5f * burst) * pulse * beamFade;
            Color c = tint.color * (1.2f + 2.5f * burst);
            c.a = 1f;
            beam.startColor = c;
            beam.endColor = Color.Lerp(c, Color.white, 0.3f);
            if (beamFade <= 0.001f) beam.enabled = false;

            // Light streams along the beam while the burst pours into it.
            if (burst > 0.05f && reach >= 1f)
            {
                FxLibrary fx = FxLibrary.Instance;
                streamCarry += Time.deltaTime * 60f * burst;
                int n = (int)streamCarry;
                streamCarry -= n;
                Vector3 dir = (panel - crystalTip).normalized;
                for (int i = 0; i < n; i++)
                    fx.Motes(Vector3.Lerp(crystalTip, panel, Random.value * 0.8f), 0.05f, dir, 4f, 1, Color.Lerp(tint.color, Color.white, 0.4f), 7f, 0.04f, 0.5f);
            }
        }
    }
}
