using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// IGNITE and the lantern (obstacle 1). Three states:
    ///  - ember: before the spell an ember glows in the lantern, pulsing slowly, with a spark now and then,
    ///    so the lantern can be found in the dark hall
    ///  - flight (0.25 s): the tip flares and a streak of fire flies from the wand to the lantern
    ///  - burning: the lantern catches (flash, star, sparks, embers, a ring of light over the floor, a small
    ///    shake), the room's flames and warm lights come up as a wave from the lantern outward
    ///    (RoomReactions.IgniteAll) and the hall's ambient light rises (QuestLighting.RaiseLit)
    /// The lantern's flame itself belongs to the level's flame mesh; this script adds the glow at its heart.
    /// </summary>
    public class QuestIgniteFx : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        public QuestLighting lighting;
        public QuestTargetGlow targetGlow;
        public WandRig rig;
        public WandTip tip;
        public Transform viewCamera;
        public Renderer ember;              // glow card at the lantern's flame: the ember, later the flame's heart
        public Light emberLight;            // a very small light, so the lantern's own shape shows in the dark
        public TrailRenderer streak;        // the fire flying from the wand to the lantern
        public Renderer streakHead;         // glow card at the front of the streak

        [Header("Timing and look")]
        public float flightSeconds = 0.25f;
        [Tooltip("Seconds the hall takes to brighten after the lantern caught (Ignite's 3 s minus the flight, with a rest).")]
        public float brightenSeconds = 2.05f;
        public float emberLightIntensity = 0.5f;

        private enum Phase { Ember, Flying, Burning }

        private Phase phase = Phase.Ember;
        private Tint tint = new Tint(0xFF, 0x8A, 0x2A, 5f);
        private MaterialPropertyBlock block;
        private Vector3 from, control;
        private float phaseAt, sparkAt, emberCarry;
        private Light travelLight;
        private float flickerSeed;

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            flickerSeed = Random.value * 50f;
            streak.emitting = false;
            streakHead.enabled = false;
        }

        private void Start()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events != null)
            {
                events.SpellSucceeded += OnSpellSucceeded;
                QuestSpellEntry spell = events.spells != null ? events.spells.For(QuestSpell.Ignite) : null;
                if (spell != null) tint = spell.tint;
            }
            // The quest has no "nobody is there" state: the room counts as attended from the start. Its flames and
            // warm lights still stay dark until IgniteAll.
            if (RoomReactions.Instance != null) RoomReactions.Instance.SetPresent(true);
            sparkAt = Time.time + Random.Range(1.5f, 3f);
        }

        private void OnDestroy()
        {
            if (QuestEvents.Instance != null) QuestEvents.Instance.SpellSucceeded -= OnSpellSucceeded;
        }

        private void OnSpellSucceeded(QuestCast cast)
        {
            // The lantern's effect follows its target, not the spell kind: an Ignite elsewhere (the dive, a Shade) is not the lantern's.
            if (cast.target == null || cast.target != level.lantern || phase != Phase.Ember) return;
            FxLibrary fx = FxLibrary.Instance;
            phase = Phase.Flying;
            phaseAt = Time.time;

            // The fire leaves along the wand and bends to the lantern.
            from = rig.TipPosition;
            Vector3 to = level.lanternFlame.position;
            control = from + rig.TipDirection * Mathf.Min(1.5f, Vector3.Distance(from, to) * 0.35f);

            tip.Tint(tint.Hdr, 1f);
            rig.Recoil(0.06f);
            fx.Star(from, tint.Scaled(0.6f), 0.08f, 0.4f, 0.18f, 250f);
            fx.Sparks(from, to - from, 35f, 14, tint.color, 2f, 5f, 0.01f, 0.35f);      // small: next to the camera
            fx.lights.Flash(from + (to - from).normalized * 0.4f, tint.color, 5f, 5f, 0.15f);
            ArenaAudio.Play(Sfx.BoltCast, from);
            ArenaAudio.Play(Sfx.BoltFly, Vector3.Lerp(from, to, 0.5f), 0.7f);

            streak.transform.position = from;
            streak.Clear();
            streak.emitting = true;
            streakHead.enabled = true;
            travelLight = fx.lights.Hold(from, tint.color, 8f, 7f);
        }

        private void Update()
        {
            switch (phase)
            {
                case Phase.Ember: UpdateEmber(); break;
                case Phase.Flying: UpdateFlight(); break;
                case Phase.Burning: UpdateBurning(); break;
            }
        }

        // ---------------------------------------------------------------- the ember

        private void UpdateEmber()
        {
            Vector3 at = level.lanternFlame.position;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 1.3f);
            ShowGlow(at, 0.28f + 0.08f * pulse, tint.Scaled(0.10f + 0.10f * pulse));
            emberLight.transform.position = at;
            emberLight.intensity = emberLightIntensity * (0.6f + 0.4f * pulse);

            // Now and then one spark rises.
            if (Time.time >= sparkAt)
            {
                sparkAt = Time.time + Random.Range(2.5f, 5f);
                FxLibrary.Instance.Embers(at, 0.03f, 1, tint.color, 0.5f, 0.02f, 1.6f);
            }
        }

        private void ShowGlow(Vector3 at, float size, Vector4 hdrColor)
        {
            ember.transform.SetPositionAndRotation(at, viewCamera.rotation);
            ember.transform.localScale = new Vector3(size, size, 1f);
            block.SetVector(ColorId, hdrColor);
            ember.SetPropertyBlock(block);
        }

        // ---------------------------------------------------------------- the streak of fire

        private void UpdateFlight()
        {
            FxLibrary fx = FxLibrary.Instance;
            float k = Mathf.Clamp01((Time.time - phaseAt) / flightSeconds);
            Vector3 to = level.lanternFlame.position;
            Vector3 previous = streak.transform.position;
            Vector3 position = (1f - k) * (1f - k) * from + 2f * (1f - k) * k * control + k * k * to;
            streak.transform.position = position;

            float pulse = 1f + 0.15f * Mathf.Sin(Time.time * 60f);
            streakHead.transform.SetPositionAndRotation(position, viewCamera.rotation);
            streakHead.transform.localScale = Vector3.one * (0.3f * pulse);
            block.SetVector(ColorId, tint.Scaled(0.8f));
            streakHead.SetPropertyBlock(block);
            if (travelLight != null) travelLight.transform.position = position + Vector3.up * 0.1f;

            // Embers shed along the way, about 12 per metre.
            emberCarry += Vector3.Distance(previous, position) * 12f;
            int n = (int)emberCarry;
            emberCarry -= n;
            if (n > 0) fx.Embers(position, 0.05f, Mathf.Min(n, 6), tint.color, 0.6f, 0.02f, 0.8f);

            // The ember still waits in the lantern until the fire arrives.
            UpdateEmber();
            if (k >= 1f) Catch();
        }

        // ---------------------------------------------------------------- the lantern burns

        private void Catch()
        {
            FxLibrary fx = FxLibrary.Instance;
            Vector3 at = level.lanternFlame.position;
            Vector4 hot = tint.Hdr * 0.5f + new Vector4(2f, 2f, 2f, 0.5f);    // the fire's colour, nearly white (w stays 1)
            phase = Phase.Burning;
            phaseAt = Time.time;

            streak.emitting = false;
            streakHead.enabled = false;
            if (travelLight != null) { fx.lights.Release(travelLight, 0.1f); travelLight = null; }
            emberLight.enabled = false;         // the level's lantern light takes over

            // The flames and warm lights of the whole temple wake, the lantern first; the hall brightens.
            if (RoomReactions.Instance != null) RoomReactions.Instance.IgniteAll();
            lighting.RaiseLit(brightenSeconds);

            // The flash and the star run on unscaled time: they are what the frozen frame shows.
            HitStop.Freeze(0.04f);
            fx.Glow(at, hot, 1.2f, 2.6f, 0.12f, true);
            fx.Star(at, hot, 0.6f, 2.6f, 0.3f, 90f, true);
            fx.Streak(at, tint.Scaled(0.5f), 1.5f, 5f, 0.25f, true);
            fx.Glow(at, tint.Scaled(0.3f), 0.8f, 2.4f, 0.5f);
            fx.Fire(at, 0.15f, 6, tint.color, 1.6f, 0.9f, 0.4f);
            fx.Sparks(at, Vector3.up, 75f, 40, tint.color, 2f, 6f, 0.035f, 0.9f);
            fx.Embers(at, 0.25f, 16, tint.color, 0.9f, 0.035f, 2.4f);
            fx.FloorRing(at, tint.Scaled(0.35f), 0.4f, 7.5f, 0.9f);              // the light runs out over the floor
            fx.lights.Flash(at + Vector3.up * 0.2f, tint.color, 30f, 13f, 0.6f);
            targetGlow.Flash(level.lantern);

            if (CameraFeedback.Instance != null)
            {
                CameraFeedback.Instance.AddTrauma(0.3f);
                CameraFeedback.Instance.KickFov(2f);
            }
            if (PostPulse.Instance != null) PostPulse.Instance.Pulse(PostBeat.BoltImpact, 0.01f, 0.05f, 0.15f);
            QuestAudio.Play(QuestSfx.IgniteCatch, at);
            QuestAudio.Play(QuestSfx.FireSwell, at, 0.8f, 1f, 0.1f);
        }

        private void UpdateBurning()
        {
            Vector3 at = level.lanternFlame.position;
            float age = Time.time - phaseAt;
            // The heart of the flame: comes up in a third of a second, then flickers like the fire around it.
            float flicker = 0.8f + 0.4f * Mathf.PerlinNoise(flickerSeed, Time.time * 6f);
            ShowGlow(at, 0.7f + 0.15f * flicker, tint.Scaled(0.3f * flicker * Mathf.Clamp01(age / 0.3f)));

            // Embers rise: many while the fire takes hold, a few afterwards.
            emberCarry += Time.deltaTime * (age < 2.5f ? 5f : 0.7f);
            if (emberCarry >= 1f)
            {
                emberCarry -= 1f;
                FxLibrary.Instance.Embers(at, 0.12f, 1, tint.color, 0.7f, 0.025f, 2f);
            }
        }
    }
}
