using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The final crystal and the dawn (QUEST-SPEC-ACTS-2-3.md 5.5-5.6). Not a copy of the first crystal's effect.
    /// Decision 48 (one gesture, one spell): the thrust's Ignite wakes it (it was Restoration); the crystal's light
    /// stays its own teal.
    ///  - SpellSucceeded on the final crystal (a helped cast looks the same): the hand-off, Ignite's fire leaving the
    ///    wand (an orange star and flare at the tip, the lantern's whoosh) and striking where it aimed; the dawn's
    ///    chord begins; the huge dark crystal shudders and cracks open from inside (glints of light breaking out of its faces one after
    ///    another, shards and a glassy crackle), then its light floods it from the foot in a rush and rises
    ///    straight up out of its tip through the opening in the cave's roof into the sky, a pillar of light that
    ///    reaches the sky within riseSeconds (3 s)
    ///  - ActEnded(3, false) (the effect's 3 s are over): the dawn. The crystal blazes; the sky in the roof's
    ///    opening (DawnSky) turns pale gold over skySeconds (4 s); the cave's restored lamps and glows
    ///    (finalLights, among them DawnLight) come up and the light pours down the opening onto the crystal and
    ///    toward the player; Act III's ambient light goes to its restored (dawn) state (QuestLighting).
    /// The crystal's look is Quest/Crystal (its own material, darker and larger than the first crystal's); this
    /// script drives it through a property block.
    /// </summary>
    public class QuestDawnFx : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        public QuestLighting lighting;
        public Transform viewCamera;
        [Tooltip("The light rising out of the crystal's tip through the roof (world space).")]
        public LineRenderer pillar;
        [Tooltip("A soft wide glow round the pillar.")]
        public LineRenderer pillarHalo;
        [Tooltip("The dawn's light pouring down the opening (a long camera-facing card; built by the scene builder).")]
        public LineRenderer dawnShaft;
        [Tooltip("A pale gold glow over the opening's sky card.")]
        public Renderer skyGlow;

        [Header("The crystal's size (set by the scene builder from its meshes)")]
        public float baseY = 10.5f;
        public float height = 3.2f;
        public float radius = 0.7f;

        [Header("Timing and look")]
        public float crackSeconds = 1.0f;
        public float riseSeconds = 3f;
        public float skySeconds = 4f;
        [Tooltip("How far above the crystal's tip the pillar reaches (through the roof, into the sky).")]
        public float pillarHeight = 16f;
        public Color dawnGold = new Color(1f, 0.86f, 0.6f);
        public float brightness = 0.18f;

        private enum Phase { Dark, Cracking, Rising, Dawn }

        private Phase phase;
        private QuestTarget crystal;
        private Transform core, sky;
        private Renderer skyCard;
        private int skyColorId;
        private Vector4 skyNight;
        /// <summary>The crystal's own teal (no spell's colour since decision 48: Restoration is retired).</summary>
        private static readonly Tint CrystalTeal = new Tint(0x7F, 0xFF, 0xE0, 4f);
        private Tint tint = CrystalTeal;
        private Tint fire = new Tint(0xFF, 0x8A, 0x2A, 5f);      // the cast's colour (Ignite's) for the hand-off
        private MaterialPropertyBlock block;
        private float castAt, dawnAt = -1f, glintCarry, moteCarry, streamCarry;
        private Vector3 struckAt;           // where Ignite's fire strikes the crystal's face (the hand-off)
        private readonly Vector3[] line = new Vector3[2];

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int PowerId = Shader.PropertyToID("_Power");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int WakeId = Shader.PropertyToID("_Wake");
        private static readonly int BaseYId = Shader.PropertyToID("_BaseY");
        private static readonly int HeightId = Shader.PropertyToID("_Height");
        private static readonly int CoreId = Shader.PropertyToID("_Core");

        private Vector3 Core => core != null ? core.position : crystal != null ? crystal.AimPoint : Vector3.zero;
        private Vector3 Tip => new Vector3(Core.x, baseY + height, Core.z);
        private Vector3 SkyPoint => sky != null ? sky.position : Tip + Vector3.up * 6f;

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            crystal = level.TargetFor(QuestStage.FinalCrystal);
            core = level.Anchor(QuestNames.FinalCrystalCore);
            sky = level.Anchor(QuestNames.DawnSky);
            skyCard = sky != null ? sky.GetComponent<Renderer>() : null;
            if (skyCard != null && skyCard.sharedMaterial != null)
            {
                Material m = skyCard.sharedMaterial;
                skyColorId = m.HasProperty(ColorId) ? ColorId : m.HasProperty(BaseColorId) ? BaseColorId : 0;
                if (skyColorId != 0) skyNight = m.GetVector(skyColorId);
            }
            foreach (LineRenderer l in new[] { pillar, pillarHalo, dawnShaft }) if (l != null) l.enabled = false;
            if (skyGlow != null) skyGlow.enabled = false;
        }

        private void Start()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events != null)
            {
                events.SpellSucceeded += OnSpellSucceeded;
                events.ActEnded += OnActEnded;
                QuestSpellEntry spell = events.spells != null ? events.spells.For(QuestSpell.Ignite) : null;
                if (spell != null) fire = spell.tint;
            }
            ShowCrystal(0f, 1f, 0f);
        }

        private void OnDestroy()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.SpellSucceeded -= OnSpellSucceeded;
            events.ActEnded -= OnActEnded;
        }

        private void ShowCrystal(float power, float glow, float wake)
        {
            if (crystal == null || crystal.visuals == null) return;
            block.Clear();
            block.SetVector(ColorId, tint.Scaled(brightness));
            block.SetFloat(PowerId, power);
            block.SetFloat(GlowId, glow);
            block.SetFloat(WakeId, wake);
            block.SetFloat(BaseYId, baseY);
            block.SetFloat(HeightId, height);
            block.SetVector(CoreId, Core);
            foreach (Renderer r in crystal.visuals) if (r != null) r.SetPropertyBlock(block);
            block.Clear();
        }

        private void OnSpellSucceeded(QuestCast cast)
        {
            if (crystal == null || cast.target != crystal || phase != Phase.Dark) return;
            phase = Phase.Cracking;
            castAt = Time.time;
            FxLibrary fx = FxLibrary.Instance;
            Vector3 struck = cast.aimPoint != Vector3.zero ? cast.aimPoint : Core;
            // The hand-off: Ignite's fire leaves the wand as at the lantern and strikes where the wand aimed, on the
            // crystal's face toward the player (inside it, the stars would be hidden).
            if (cast.spell != null) fire = cast.spell.tint;
            Vector3 toEye = viewCamera != null ? Vector3.ProjectOnPlane(viewCamera.position - Core, Vector3.up).normalized : Vector3.back;
            struck = new Vector3(Core.x, Mathf.Clamp(struck.y, baseY + 0.3f, baseY + height * 0.8f), Core.z) + toEye * (radius + 0.2f);
            struckAt = struck;
            WandRig rig = WandRig.Instance;
            if (rig != null)
            {
                Vector3 from = rig.TipPosition;
                if (WandTip.Instance != null) WandTip.Instance.Tint(fire.Hdr, 1f);
                fx.Star(from, fire.Scaled(0.6f), 0.08f, 0.4f, 0.18f, 250f);
                fx.Sparks(from, struck - from, 35f, 12, fire.color, 2f, 5f, 0.01f, 0.35f);      // small: next to the camera
                fx.lights.Flash(from + (struck - from).normalized * 0.4f, fire.color, 5f, 5f, 0.15f);
                ArenaAudio.Play(Sfx.BoltCast, from);
            }
            fx.Star(struck, fire.Scaled(0.5f), 0.2f, 1.6f, 0.25f, 150f);
            fx.Embers(struck, 0.25f, 14, fire.color, 0.8f, 0.035f, 1.1f);
            QuestWorldAudio.Play(QuestWorldSfx.DawnChord, Core, 0.85f, 1f, 0.1f);        // a beat after the whoosh
            QuestWorldAudio.Play(QuestWorldSfx.CrystalCrack, Core, 0.9f, 1f, 0.1f);
            fx.Star(struck, tint.Scaled(0.4f), 0.1f, 1.2f, 0.3f, 120f);
            fx.FloorRing(new Vector3(Core.x, baseY + 0.03f, Core.z), tint.Scaled(0.35f), 0.5f, 4f, 0.9f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.Rumble(0.1f, crackSeconds);
        }

        private void OnActEnded(int act, bool questGoesOn)
        {
            if (act != 3) return;
            if (phase == Phase.Dark) { castAt = Time.time - riseSeconds; phase = Phase.Rising; }      // a jump straight to the dawn
            phase = Phase.Dawn;
            dawnAt = Time.time;
            FxLibrary fx = FxLibrary.Instance;
            fx.Glow(Core, tint.Scaled(0.6f), 2f, 7f, 0.8f);
            fx.Shards(Core, radius + 0.4f, Vector3.up, 120f, 24, Color.Lerp(tint.color, dawnGold, 0.5f), 2f, 0.16f, 1.4f);
            fx.Sparks(Tip, Vector3.up, 25f, 60, Color.Lerp(tint.color, Color.white, 0.5f), 5f, 12f, 0.04f, 1.6f);
            // My own glow over the opening only where LEVEL has no sky card of its own.
            if (skyGlow != null) skyGlow.enabled = skyCard == null || skyColorId == 0;
            if (skyCard != null) skyCard.enabled = true;
            if (dawnShaft != null) dawnShaft.enabled = true;
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.15f);
        }

        private void Update()
        {
            if (phase == Phase.Dark) return;
            float now = Time.time, dt = Time.deltaTime;
            float t = now - castAt;
            FxLibrary fx = FxLibrary.Instance;

            // ---- the hand-off's fire: for its first moments it streams from the wand to where it struck
            WandRig wand = WandRig.Instance;
            if (t < 0.3f && wand != null)
            {
                streamCarry += dt * 50f;
                int s = (int)streamCarry;
                streamCarry -= s;
                Vector3 from = wand.TipPosition;
                float distance = Vector3.Distance(from, struckAt);
                for (int i = 0; i < s; i++)
                    fx.Emit(fx.motes, 1, from, 0.03f, struckAt - from, 3f, 12f, 12f, fire.color, 0.04f, distance / 12f);
            }

            // ---- the cracks: glints of light breaking out of its faces, quicker and quicker; a shudder
            if (t < crackSeconds + 0.6f)
            {
                glintCarry += dt * Mathf.Lerp(6f, 26f, Mathf.Clamp01(t / crackSeconds));
                int n = (int)glintCarry;
                glintCarry -= n;
                for (int i = 0; i < n; i++)
                {
                    float a = Random.value * Mathf.PI * 2f, h = Random.Range(0.1f, 0.95f);
                    Vector3 at = new Vector3(Core.x + Mathf.Cos(a) * radius * (1.05f - h * 0.6f), baseY + h * height, Core.z + Mathf.Sin(a) * radius * (1.05f - h * 0.6f));
                    Vector3 outward = (at - new Vector3(Core.x, at.y, Core.z)).normalized;
                    fx.Star(at, tint.Scaled(0.35f), 0.05f, 0.5f, 0.22f, 200f);
                    // A fissure of light opening there: a short bright streak that grows and fades.
                    fx.Streak(at, tint.Scaled(0.5f), 0.15f, Random.Range(0.4f, 0.9f), 0.35f);
                    fx.Sparks(at, outward, 40f, 3, tint.color, 1f, 3f, 0.02f, 0.4f);
                    if (Random.value < 0.25f) fx.Shards(at, 0.05f, outward, 50f, 1, tint.color, 1.2f, 0.1f, 0.8f);
                }
            }
            // The light floods the crystal from the foot in a rush once the cracks have opened.
            float flood = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - crackSeconds * 0.7f) / 1.2f));
            float dawn = dawnAt >= 0f ? Mathf.Clamp01((now - dawnAt) / skySeconds) : 0f;
            float blaze = dawnAt >= 0f ? Mathf.Exp(-(now - dawnAt) * 1.2f) : 0f;
            float breath = 0.06f * Mathf.Sin(now * Mathf.PI * 0.5f);
            // (Bright, but never a white blot: the push-in brings it close and the dawn's light falls on it too.)
            ShowCrystal(flood, 0.8f + 0.7f * flood + 0.8f * blaze + 0.2f * dawn + breath, Mathf.Clamp01(t * 3f));

            // ---- the pillar: out of the tip, straight up through the roof into the sky within riseSeconds
            float reach = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - crackSeconds) / Mathf.Max(0.3f, riseSeconds - crackSeconds)));
            if (reach > 0f)
            {
                Vector3 tip = Tip;
                Vector3 top = tip + Vector3.up * (pillarHeight * reach);
                float pulse = 0.9f + 0.1f * Mathf.Sin(now * 11f) * Mathf.Sin(now * 4.1f);
                Line(pillar, tip, top, 0.35f * (0.6f + 0.4f * reach) * pulse * (1f + 0.6f * blaze), Color.Lerp(tint.color, Color.white, 0.45f) * (1.6f + blaze), true);
                Line(pillarHalo, tip, top, 1.6f * (0.7f + 0.3f * reach) * (1f + 0.4f * blaze), tint.color * (0.35f + 0.2f * blaze + 0.1f * dawn), true);
                // Motes spiral up the pillar; a ring of light where it passes the roof's opening.
                moteCarry += dt * 30f;
                int m = (int)moteCarry;
                moteCarry -= m;
                for (int i = 0; i < m; i++)
                {
                    float a = Random.value * Mathf.PI * 2f;
                    Vector3 at = tip + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Random.Range(0.2f, 0.8f) + Vector3.up * Random.Range(0f, pillarHeight * reach * 0.5f);
                    fx.Motes(at, 0.05f, Vector3.up, 8f, 1, Color.Lerp(tint.color, dawnGold, dawn), 2.5f, 0.05f, 1.6f);
                }
                if (reach >= 1f && dawnAt < 0f && Random.value < dt * 2f) fx.AirRing(SkyPoint, tint.Scaled(0.3f), 0.8f, 3f, 0.8f);
            }

            // ---- the dawn: the sky turns pale gold; the light pours down the opening and floods the cave
            if (dawnAt >= 0f)
            {
                float d = Mathf.SmoothStep(0f, 1f, dawn);
                if (lighting != null)
                {
                    lighting.SetRestored(3, d);
                    lighting.FinalLight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((now - dawnAt) / (skySeconds * 0.75f))) * (1f + 0.3f * blaze);
                }
                Vector4 gold = new Vector4(dawnGold.r, dawnGold.g, dawnGold.b, 1f);
                if (skyCard != null && skyColorId != 0)
                {
                    // LEVEL's sky card holds the dawn's full colour (built off): from nothing up to it.
                    block.Clear();
                    Vector4 full = skyNight;
                    block.SetVector(skyColorId, new Vector4(full.x * d, full.y * d, full.z * d, full.w));
                    skyCard.SetPropertyBlock(block);
                    block.Clear();
                }
                if (skyGlow != null && skyGlow.enabled)
                {
                    block.Clear();
                    block.SetVector(ColorId, gold * (1.8f * d));
                    skyGlow.SetPropertyBlock(block);
                    block.Clear();
                }
                if (dawnShaft != null)
                {
                    // From the opening down past the crystal toward the player: the light falls on the player.
                    Vector3 from = SkyPoint + Vector3.up * 1f;
                    Vector3 toward = viewCamera != null ? viewCamera.position : Core;
                    Vector3 to = Vector3.Lerp(new Vector3(Core.x, baseY, Core.z), new Vector3(toward.x, baseY + 0.2f, toward.z), 0.35f);
                    Line(dawnShaft, from, to, 4.2f, dawnGold * (0.55f * d), false);
                }
            }
        }

        private static void Line(LineRenderer l, Vector3 from, Vector3 to, float width, Color color, bool show)
        {
            if (l == null) return;
            if (!l.enabled) l.enabled = true;
            l.positionCount = 2;
            l.SetPosition(0, from);
            l.SetPosition(1, to);
            l.widthMultiplier = width;
            color.a = 1f;
            l.startColor = color;
            l.endColor = show ? color * 0.6f : color;
        }
    }
}
