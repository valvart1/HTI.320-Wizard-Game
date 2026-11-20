using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// LEVITATION and the plank (obstacle 2). The gameplay moves the plank; this script only dresses it:
    ///  - the spell takes hold (SpellSucceeded): a rune circle draws itself on the ground under the plank,
    ///    threads of light rise along it, the plank gets a rim of light (QuestPlankAura: the wood stays wood),
    ///    and the marker appears in the bridge slot (QuestPlankMarker): that is where it has to go
    ///  - the plank is carried (PlankGrabbed .. PlankPlaced): a thin sparkling tether from the wand tip, motes
    ///    rising from the plank, the arena's levitation pad whose pitch follows the plank's height, and the
    ///    marker grows brighter as the plank comes nearer
    ///  - it lands (PlankPlaced): thud and wooden knock, dust and sparks at both ends, rings on the ledges, a
    ///    small shake; marker, tether and rim fade
    /// </summary>
    public class QuestLevitationFx : MonoBehaviour
    {
        private const int TetherPoints = 20;

        [Header("Scene references")]
        public QuestLevel level;
        public QuestTargetGlow targetGlow;
        public WandRig rig;
        public WandTip tip;
        public LineRenderer tether;         // world space, from the wand tip to the plank
        public QuestPlankMarker marker;     // the outline, pillars and glow in the bridge slot
        public QuestPlankAura aura;         // the rim of light on the plank itself
        public Renderer runeCircle;         // a floor card with Quest/GroundGlow: the circle under the plank

        [Header("Timing and look")]
        [Tooltip("The plank trembles this long before it rises (the gameplay's PlankController does the same).")]
        public float trembleSeconds = 0.35f;
        public float lightIntensity = 3.5f;
        public float motesPerSecond = 30f;
        [Tooltip("Sparkles per second along the tether.")]
        public float tetherSparkles = 14f;
        [Tooltip("The rune circle: brightness as a part of the spell's colour, seconds to draw itself, degrees per second it turns.")]
        public float circleLevel = 0.7f, circleDrawSeconds = 0.5f, circleSpin = 20f;

        private enum Phase { Idle, Rising, Held, Settling }

        private Phase phase;
        private Tint tint = new Tint(0x4F, 0xB8, 0xFF, 3.5f);
        private MaterialPropertyBlock block;
        private readonly Vector3[] tetherPoints = new Vector3[TetherPoints];
        private Vector3 home;               // where the plank lay
        private float homeToSlot = 1f;
        private float phaseAt, markerLevel, moteCarry, sparkleCarry;
        private float circleShown, circleWanted, circleAge;
        private Light glow;
        private PlankController plankController;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int LevelId = Shader.PropertyToID("_Level");
        private static readonly int WipeId = Shader.PropertyToID("_Wipe");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            tether.enabled = false;
            runeCircle.enabled = false;
        }

        private void Start()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events != null)
            {
                events.SpellSucceeded += OnSpellSucceeded;
                events.PlankGrabbed += OnPlankGrabbed;
                events.PlankPlaced += OnPlankPlaced;
                QuestSpellEntry spell = events.spells != null ? events.spells.For(QuestSpell.Levitation) : null;
                if (spell != null) tint = spell.tint;
            }
            // The gameplay says when the carried plank is close enough to drop in: a bright pulse and a ting.
            plankController = FindFirstObjectByType<PlankController>();
            if (plankController != null) plankController.EnteredSnapZone += OnEnteredSnapZone;
        }

        private void OnDestroy()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.SpellSucceeded -= OnSpellSucceeded;
            events.PlankGrabbed -= OnPlankGrabbed;
            events.PlankPlaced -= OnPlankPlaced;
            if (plankController != null) plankController.EnteredSnapZone -= OnEnteredSnapZone;
        }

        private void OnEnteredSnapZone()
        {
            marker.Flash(0.6f);
            ArenaAudio.Play(Sfx.Ting, level.plankSlot.position, 0.5f, 1.2f);
        }

        // ---------------------------------------------------------------- the spell takes hold

        private void OnSpellSucceeded(QuestCast cast)
        {
            if (cast.spell == null || cast.spell.spell != QuestSpell.Levitation) return;
            FxLibrary fx = FxLibrary.Instance;
            Transform plank = level.plank.transform;
            phase = Phase.Rising;
            phaseAt = Time.time;
            home = plank.position;
            homeToSlot = Mathf.Max(1f, Vector3.Distance(home, level.plankSlot.position));
            markerLevel = 0f;

            // The rune circle draws itself on the ground under the plank and stays until the plank is carried away.
            // The card lies just above the ground the plank rests on, so the plank covers the part under it; the
            // shader puts the light on the ground itself and leaves out what hangs over the chasm.
            float circleSize = Mathf.Max(3f, level.plankSize.z * 0.72f);
            runeCircle.transform.position = new Vector3(home.x, home.y - level.plankSize.y * 0.5f + 0.04f, home.z);
            runeCircle.transform.localScale = new Vector3(circleSize, 1f, circleSize);
            circleShown = circleAge = 0f;
            circleWanted = 1f;

            // Threads of light pull taut along both edges of the plank.
            float halfWidth = level.plankSize.x * 0.5f + 0.1f, halfLength = level.plankSize.z * 0.5f;
            for (int i = 0; i < 10; i++)
            {
                float along = Mathf.Lerp(-halfLength, halfLength, (i / 2 + 0.5f) / 5f);
                CardSpec thread = CardSpec.Default;
                thread.texture = fx.assets.streak;
                thread.position = plank.TransformPoint(new Vector3(i % 2 == 0 ? -halfWidth : halfWidth, 0f, along)) + Vector3.up * 1.2f;
                thread.color = tint.Scaled(0.5f);
                thread.startSize = 0.6f;
                thread.endSize = 2.8f;
                thread.aspect = 0.012f;
                thread.growPower = 4f;
                thread.life = trembleSeconds + 0.6f;
                thread.fadeIn = 0.3f;
                thread.fadePower = 1f;
                thread.delay = i * 0.02f;
                thread.velocity = Vector3.up * 0.4f;
                fx.cards.Spawn(thread);
            }
            fx.Debris(home + Vector3.up * 0.05f, Vector3.up, 30f, 8, new Color(0.45f, 0.45f, 0.5f), 0.4f, 1.2f, 0.035f, 1.6f);

            // A light that travels with the plank: it rakes over the ledges and down the pit's walls.
            if (glow != null) fx.lights.Release(glow, 0.1f);
            glow = fx.lights.Hold(home + Vector3.up * 0.4f, tint.color, lightIntensity, 7f);
            ArenaAudio.Play(Sfx.LevitateRise, home, 0.8f, 1f, trembleSeconds);      // sounds when the plank leaves the ground
        }

        private void OnPlankGrabbed()
        {
            if (phase == Phase.Idle) return;
            FxLibrary fx = FxLibrary.Instance;
            phase = Phase.Held;
            phaseAt = Time.time;
            tether.enabled = true;
            circleWanted = 0f;
            fx.FloorRing(home, tint.Scaled(0.45f), 1f, 3.6f, 0.6f);
            fx.Dust(home + Vector3.up * 0.1f, 0.4f, Vector3.up, 80f, 6, 0.8f, 0.5f, 1.4f);
        }

        // ---------------------------------------------------------------- it lands

        private void OnPlankPlaced()
        {
            FxLibrary fx = FxLibrary.Instance;
            Transform slot = level.plankSlot;
            phase = Phase.Settling;
            phaseAt = Time.time;
            marker.Flash(1f);
            tether.enabled = false;
            circleWanted = 0f;
            if (glow != null) { fx.lights.Release(glow, 0.8f); glow = null; }

            ArenaAudio.Play(Sfx.Thud, slot.position, 0.9f);
            QuestAudio.Play(QuestSfx.WoodKnock, slot.position, 0.8f);
            QuestAudio.Play(QuestSfx.WoodKnock, slot.position, 0.4f, 1.25f, 0.09f);      // the second end follows

            // Dust and a ring of light where each end rests on its ledge.
            float reach = level.plankSize.z * 0.5f - 0.3f;
            for (int end = -1; end <= 1; end += 2)
            {
                Vector3 at = slot.TransformPoint(new Vector3(0f, 0f, end * reach));
                fx.Dust(at + Vector3.up * 0.1f, 0.3f, Vector3.up, 85f, 8, 1.4f, 0.55f, 1.2f);
                fx.Debris(at + Vector3.up * 0.1f, Vector3.up, 60f, 4, new Color(0.45f, 0.45f, 0.5f), 0.8f, 2.2f, 0.035f, 1.2f);
                fx.Sparks(at + Vector3.up * 0.08f, Vector3.up, 70f, 7, tint.color, 1f, 3.2f, 0.022f, 0.5f);
                fx.FloorRing(at, tint.Scaled(0.4f), 0.4f, 2.4f, 0.45f);
            }
            fx.Shards(slot.position + Vector3.up * 0.2f, 1.2f, Vector3.up, 60f, 12, tint.color, 1.2f, 0.14f, 0.7f);
            targetGlow.Flash(level.plank, 0.8f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.28f);
        }

        // ---------------------------------------------------------------- every frame

        private void Update()
        {
            UpdateCircle();
            if (phase == Phase.Idle) return;
            float dt = Time.deltaTime;
            Vector3 body = level.plank.AimPoint;

            if (phase == Phase.Settling)
            {
                // The marker flashes once as the plank fills it (OnPlankPlaced asked for that) and fades by itself.
                if (Time.time - phaseAt > 1f) phase = Phase.Idle;
                return;
            }

            // Rising and held: the rim on the plank, the travelling light, the marker in the slot.
            aura.Carry(1f);
            tip.Tint(tint.Hdr, 0.7f);
            if (glow != null)
            {
                glow.transform.position = body + Vector3.down * 0.45f;
                glow.intensity = lightIntensity * (0.85f + 0.15f * Mathf.Sin(Time.time * 4f));
            }
            // The nearer the plank, the brighter the marker.
            float near = 1f - Mathf.Clamp01(Vector3.Distance(body, level.plankSlot.position) / homeToSlot);
            markerLevel = Mathf.MoveTowards(markerLevel, 1f, dt * 1.5f);
            marker.Show(markerLevel, near, body, tint.Hdr);

            if (phase != Phase.Held) return;

            // The pad's pitch follows the plank's height above where it lay.
            ArenaAudio.Hold(SfxLoop.LevitatePad, 0.28f, Mathf.Lerp(0.85f, 1.25f, Mathf.InverseLerp(0.3f, 2.4f, body.y - home.y)));

            // Motes rise from all along the plank.
            FxLibrary fx = FxLibrary.Instance;
            moteCarry += dt * motesPerSecond;
            int n = (int)moteCarry;
            moteCarry -= n;
            Vector3 half = level.plankSize * 0.5f;
            for (int i = 0; i < n; i++)
            {
                Vector3 at = level.plank.transform.TransformPoint(new Vector3(Random.Range(-half.x, half.x), 0f, Random.Range(-half.z, half.z)));
                fx.Motes(at, 0.03f, Vector3.up, 25f, 1, tint.color, 0.7f, 0.045f, 1.4f);
            }
            if (Random.value < dt * 5f) fx.Dust(body + Vector3.down * 0.15f, 0.3f, Vector3.down, 20f, 1, 0.5f, 0.18f, 0.9f);

            if (PostPulse.Instance != null) PostPulse.Instance.Hold(PostBeat.Shield, 0.5f);       // a cool vignette while the spell holds
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.HoldFov(1f);
            UpdateTether(body);
        }

        /// <summary>The rune circle: draws itself (a radial wipe), turns slowly, and fades when it is no longer wanted.</summary>
        private void UpdateCircle()
        {
            if (circleWanted <= 0f && circleShown <= 0f) return;
            float dt = Time.deltaTime;
            circleAge += dt;
            circleShown = Mathf.MoveTowards(circleShown, circleWanted, dt * (circleWanted > circleShown ? 6f : 1.4f));
            bool show = circleShown > 0.003f;
            if (runeCircle.enabled != show) runeCircle.enabled = show;
            if (!show) return;
            runeCircle.transform.rotation = Quaternion.Euler(0f, circleAge * circleSpin, 0f);
            block.SetVector(ColorId, tint.Hdr);
            block.SetFloat(LevelId, circleLevel * circleShown * (0.9f + 0.1f * Mathf.Sin(Time.time * 6f)));
            block.SetFloat(WipeId, Mathf.Clamp01(circleAge / circleDrawSeconds));
            runeCircle.SetPropertyBlock(block);
        }

        /// <summary>The tether sags between the wand and the plank; a fast wand pulls it straight.</summary>
        private void UpdateTether(Vector3 to)
        {
            Vector3 start = rig.TipPosition;
            float sag = Mathf.Lerp(0.7f, 0.1f, Mathf.Clamp01(rig.Speed / 1.5f));
            Vector3 middle = (start + to) * 0.5f + Vector3.down * sag;
            for (int i = 0; i < TetherPoints; i++)
            {
                float k = i / (float)(TetherPoints - 1);
                Vector3 p = (1f - k) * (1f - k) * start + 2f * (1f - k) * k * middle + k * k * to;
                p += Vector3.up * (Mathf.Sin(k * 14f - Time.time * 9f) * 0.015f * Mathf.Sin(k * Mathf.PI));
                tetherPoints[i] = p;
            }
            tether.positionCount = TetherPoints;
            tether.SetPositions(tetherPoints);
            Color c = tint.color;
            tether.startColor = c * 0.6f;
            tether.endColor = c;

            // Sparkles run along it now and then.
            sparkleCarry += Time.deltaTime * tetherSparkles;
            int sparkles = (int)sparkleCarry;
            sparkleCarry -= sparkles;
            FxLibrary fx = FxLibrary.Instance;
            for (int i = 0; i < sparkles; i++)
                fx.Motes(tetherPoints[Random.Range(1, TetherPoints - 1)], 0.01f, Vector3.up, 180f, 1, Color.Lerp(c, Color.white, 0.5f), 0.12f, 0.03f, 0.45f);
        }
    }
}
