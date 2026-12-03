using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// The glowing quartz tip of the wand: emission, halo, streak and a small light. It reacts to
    ///  - speed: brighter when the wand moves fast, sparks above 1 m/s
    ///  - charge: ChargeEffect raises <see cref="Charge"/> while a gesture is being drawn
    ///  - tracking: dim and slowly pulsing while the hand is lost, with a ring of motes; a sparkle when it returns
    ///  - spells: Blink (dark for a moment), Stutter (a fizzle), Soot (dull afterwards)
    /// </summary>
    [DefaultExecutionOrder(80)]     // after WandRig moved the tip
    public class WandTip : MonoBehaviour
    {
        public static WandTip Instance { get; private set; }

        [Header("Scene references")]
        public WandRig rig;
        public Renderer wandRenderer;       // material slot 1 = quartz tip
        public Renderer halo;               // glow card at the tip
        public Renderer streak;             // anamorphic streak card
        public Light tipLight;
        public Transform viewCamera;
        public ArenaAssets assets;

        [Header("Look")]
        public Tint color = new Tint(0xE6, 0xF0, 0xFF, 1f);
        public float haloSize = 0.10f;
        public Vector2 streakSize = new Vector2(0.30f, 0.02f);
        public float idleLight = 0.6f, chargeLight = 2.5f;

        /// <summary>0..1, set every frame by ChargeEffect while charging; relaxes by itself.</summary>
        public float Charge { get; set; }

        /// <summary>Current brightness factor (1 = idle); other effects read it to match the tip.</summary>
        public float Brightness { get; private set; } = 1f;

        private Material quartz;
        private MaterialPropertyBlock block;
        private float charge;
        private float blinkUntil;
        private float stutterStart = -10f;
        private float soot;
        private float sparkCarry, moteTimer;
        private bool wasTracked;
        private Vector4 overrideColor;
        private float overrideAmount;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly float[] StutterLevels = { 6f, 1f, 4f, 0.5f, 2f, 0f };

        private void Awake()
        {
            Instance = this;
            block = new MaterialPropertyBlock();
            quartz = wandRenderer.materials[1];     // our own copy: the emission is animated
        }

        /// <summary>The tip goes dark for a moment (the breath before a bolt leaves).</summary>
        public void Blink(float seconds)
        {
            blinkUntil = Time.unscaledTime + seconds;
        }

        /// <summary>The fizzle: the tip stutters 6, 1, 4, 0.5, 2, 0 over 300 ms and stays sooty for a while.</summary>
        public void Stutter(float sootSeconds)
        {
            stutterStart = Time.unscaledTime;
            soot = sootSeconds;
        }

        /// <summary>Tints the tip toward a spell colour for a moment (amount fades by itself).</summary>
        public void Tint(Vector4 hdrColor, float amount)
        {
            overrideColor = hdrColor;
            overrideAmount = amount;
        }

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            float now = Time.unscaledTime;
            charge = Mathf.MoveTowards(charge, Charge, dt * (Charge > charge ? 4f : 3f));
            Charge = Mathf.MoveTowards(Charge, 0f, dt * 6f);
            soot = Mathf.Max(0f, soot - dt);
            overrideAmount = Mathf.MoveTowards(overrideAmount, 0f, dt * 2.5f);

            float tracked = rig.TrackedBlend;
            float speed = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 1.2f, rig.Speed));

            // Emission level: idle breathing, plus speed, plus charge; dim slow pulse while not tracked.
            float idle = 1.5f + 0.3f * Mathf.Sin(now * Mathf.PI * 2f * 0.4f);
            float lost = 0.3f + 0.15f * Mathf.Sin(now * Mathf.PI * 2f * 0.2f);
            float level = Mathf.Lerp(lost, idle * (1f + 0.6f * speed), tracked);
            level = Mathf.Lerp(level, 4.5f, charge);
            float stutterAge = now - stutterStart;
            if (stutterAge < 0.3f) level = StutterLevels[Mathf.Min((int)(stutterAge / 0.05f), StutterLevels.Length - 1)];
            else if (soot > 0f) level *= 0.12f;
            if (now < blinkUntil) level = 0.05f;
            Brightness = level / 1.5f;

            Vector4 tint = Vector4.Lerp(color.Hdr, overrideColor, Mathf.Clamp01(overrideAmount));
            quartz.SetVector(EmissionId, tint * level);

            // Halo and streak face the camera.
            Quaternion facing = viewCamera.rotation;
            float haloScale = haloSize * (1f + 0.5f * speed + 0.6f * charge) * Mathf.Lerp(0.6f, 1f, tracked);
            halo.transform.SetPositionAndRotation(rig.TipPosition, facing);
            halo.transform.localScale = new Vector3(haloScale, haloScale, 1f);
            block.SetVector(ColorId, tint * (level * 0.3f));
            halo.SetPropertyBlock(block);
            streak.transform.SetPositionAndRotation(rig.TipPosition, facing);
            streak.transform.localScale = new Vector3(streakSize.x * (1f + charge), streakSize.y * (1f + 0.5f * charge), 1f);
            block.SetVector(ColorId, tint * (level * 0.25f));
            streak.SetPropertyBlock(block);

            tipLight.transform.position = rig.TipPosition - rig.TipDirection * 0.03f;
            tipLight.intensity = Mathf.Lerp(idleLight * (1f + 0.6f * speed), chargeLight, charge) * Mathf.Clamp01(level / 1.5f) * Mathf.Lerp(0.3f, 1f, tracked);

            FxLibrary fx = FxLibrary.Instance;
            if (fx == null) return;

            // Fast wand: sparks shed along the path, about 8 per metre.
            if (rig.Tracked && rig.Speed > 1f)
            {
                sparkCarry += rig.Speed * dt * 8f;
                int n = (int)sparkCarry;
                sparkCarry -= n;
                if (n > 0) fx.Sparks(rig.TipPosition, -rig.TipVelocity.normalized, 60f, Mathf.Min(n, 4), color.color, 0.3f, 1.2f, 0.007f, 0.35f);
            }

            // Not tracked: a few motes circle the resting tip, a sign that the wand waits.
            if (tracked < 0.5f)
            {
                moteTimer -= dt;
                if (moteTimer <= 0f)
                {
                    moteTimer = 0.14f;
                    float a = now * 2.2f;
                    Vector3 offset = viewCamera.right * Mathf.Cos(a) * 0.05f + viewCamera.up * Mathf.Sin(a) * 0.05f;
                    fx.Motes(rig.TipPosition + offset, 0.004f, Vector3.up, 180f, 1, color.color, 0.02f, 0.012f, 0.7f);
                }
            }

            // Tracking is back: a small re-ignite sparkle.
            if (rig.Tracked && !wasTracked && Time.timeSinceLevelLoad > 2f)
            {
                fx.Star(rig.TipPosition, color.Scaled(3f), 0.05f, 0.22f, 0.25f);
                fx.Sparks(rig.TipPosition, Vector3.up, 180f, 10, color.color, 0.3f, 1f, 0.007f, 0.4f);
            }
            wasTracked = rig.Tracked;
        }
    }
}
