using System.Collections.Generic;
using KinectWand;
using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// SHIELD (gesture: circle). Three beats:
    ///  - anticipation (0.15 s): a circle is fitted to the stroke the player drew and the ribbon snaps into
    ///    a gold rune ring there
    ///  - formation: a dome of hexagonal cells (radius 3.8 m, seen from inside) pops in as a wave spreading
    ///    from where the circle was drawn; a rune band runs around the floor seam
    ///  - sustain (about 4 s) and aftermath: caustics drift over the cells, the dome ripples where the wand
    ///    points when it moves fast and where a bolt leaves, a wisp from the Moonwell tests it once; then the
    ///    cells flicker out and shards drift away
    /// The dome's shader keeps the middle of the screen nearly clear, so the targets stay visible.
    /// </summary>
    public class ShieldSpell : MonoBehaviour, IPrewarm
    {
        public static ShieldSpell Instance { get; private set; }

        [Header("Scene references")]
        public WandRig rig;
        public WandTip tip;
        public GestureRibbon ribbon;
        public Camera viewCamera;
        public Renderer dome;               // unit hemisphere, Arena/ShieldDome
        public Renderer wisp;               // glow card for the practice wisp
        public Vector3 wispStart = new Vector3(-1.2f, 0.1f, 6.1f);     // on the Moonwell's ring

        [Header("Shape and timing")]
        public float radius = 3.8f;
        public float anticipation = 0.15f;
        public float waveSpeed = 14f;       // metres per second over the dome
        public float sustain = 3.3f;        // seconds from the cast until it dissolves
        public float dissolve = 0.6f;

        public bool IsUp => phase == Phase.Forming || phase == Phase.Up;

        private enum Phase { Idle, Anticipation, Forming, Up, Dissolving }

        private Phase phase;
        private float castAt, phaseAt;
        private float power;
        private Material material;
        private MaterialPropertyBlock block;
        private Vector3 origin;             // where on the dome the circle was drawn
        private readonly List<Vector3> stroke = new List<Vector3>(64);
        private int nextRipple;
        private float lastWandRipple;
        private Light glow;
        private int sigilCard, bandCard;
        private float moteTimer;
        // The practice wisp.
        private bool wispLaunched, wispFlying;
        private float wispAge;
        private Vector3 wispHit;
        private WandInput wand;

        private static readonly int OriginId = Shader.PropertyToID("_Origin");
        private static readonly int WaveId = Shader.PropertyToID("_Wave");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private static readonly int TimeId = Shader.PropertyToID("_ShieldTime");
        private static readonly int RadiusId = Shader.PropertyToID("_Radius");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int[] RippleIds =
        {
            Shader.PropertyToID("_Ripple0"), Shader.PropertyToID("_Ripple1"), Shader.PropertyToID("_Ripple2"), Shader.PropertyToID("_Ripple3"),
        };

        private Vector3 Centre => dome.transform.position;

        private void Awake()
        {
            Instance = this;
            block = new MaterialPropertyBlock();
            material = dome.material;        // our own copy: its properties are animated
            dome.transform.localScale = Vector3.one * radius;
            material.SetFloat(RadiusId, radius);
            dome.enabled = false;
            wisp.enabled = false;
        }

        private void Start()
        {
            wand = WandInput.Instance;
        }

        public void Cast(float castPower)
        {
            power = castPower;
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;

            // Fit a circle to the drawn stroke: centre = mean of the points, radius = mean distance to it.
            ribbon.GetWorldPoints(stroke);
            Vector3 centre = rig.TipPosition;
            float ringRadius = 0.12f;
            if (stroke.Count >= 8)
            {
                Vector3 sum = Vector3.zero;
                foreach (Vector3 p in stroke) sum += p;
                Vector3 mean = sum / stroke.Count;
                float r = 0f;
                foreach (Vector3 p in stroke) r += Vector3.Distance(p, mean);
                r /= stroke.Count;
                if (r > 0.04f && r < 0.35f) { centre = mean; ringRadius = r; }   // otherwise the fit is poor: use the tip
            }

            // The ribbon becomes a gold rune ring where the circle was drawn.
            CardSpec ring = CardSpec.Default;
            ring.texture = fx.assets.runeRingB;
            ring.position = centre;
            ring.color = palette.shieldSigil.Hdr;
            ring.startSize = ringRadius * 1.6f;
            ring.endSize = ringRadius * 2.5f;
            ring.life = 0.55f;
            ring.spin = 240f;
            ring.reflect = false;
            fx.cards.Spawn(ring);
            tip.Tint(palette.shieldSigil.Hdr, 1f);

            // The wave starts where the line from the dome's centre through the drawn circle meets the dome.
            Vector3 direction = (centre - Centre).normalized;
            if (direction.y < 0.15f) { direction.y = 0.15f; direction.Normalize(); }
            origin = Centre + direction * radius;

            // A new cast replaces a shield that is still up.
            fx.cards.Stop(sigilCard);
            fx.cards.Stop(bandCard);

            phase = Phase.Anticipation;
            castAt = phaseAt = Time.time;
            wispLaunched = wispFlying = false;
            wisp.enabled = false;
            for (int i = 0; i < RippleIds.Length; i++) material.SetVector(RippleIds[i], new Vector4(0f, 0f, 0f, -100f));
        }

        /// <summary>A ripple at a world position on (or near) the dome.</summary>
        public void RippleAt(Vector3 position)
        {
            if (!IsUp) return;
            Vector3 onDome = Centre + (position - Centre).normalized * radius;
            material.SetVector(RippleIds[nextRipple], new Vector4(onDome.x, onDome.y, onDome.z, Time.time));
            nextRipple = (nextRipple + 1) % RippleIds.Length;
            ArenaAudio.Play(Sfx.Ting, onDome, 0.35f, Random.Range(0.8f, 1.3f));
        }

        /// <summary>A ripple where a ray starting inside the dome leaves it (a bolt flying out).</summary>
        public void RippleAlong(Vector3 from, Vector3 direction)
        {
            if (!IsUp) return;
            if (DomeExit(from, direction, out Vector3 exit))
            {
                RippleAt(exit);
                FxLibrary.Instance.Sparks(exit, -direction, 80f, 8, FxLibrary.Instance.Palette.shield.color, 0.5f, 2f, 0.025f, 0.4f);
            }
        }

        private bool DomeExit(Vector3 from, Vector3 direction, out Vector3 exit)
        {
            Vector3 o = from - Centre;
            float b = Vector3.Dot(o, direction);
            float c = o.sqrMagnitude - radius * radius;
            float discriminant = b * b - c;
            exit = Vector3.zero;
            if (discriminant < 0f) return false;
            float t = -b + Mathf.Sqrt(discriminant);
            if (t <= 0f) return false;
            exit = from + direction * t;
            return exit.y > 0.05f;
        }

        private void Update()
        {
            if (phase == Phase.Idle) return;
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            float age = Time.time - castAt;
            material.SetFloat(TimeId, Time.time);

            switch (phase)
            {
                case Phase.Anticipation:
                    if (age >= anticipation) BeginForming();
                    break;

                case Phase.Forming:
                case Phase.Up:
                {
                    float wave = (Time.time - phaseAt) * waveSpeed;
                    material.SetFloat(WaveId, wave);
                    if (phase == Phase.Forming)
                    {
                        if (PostPulse.Instance != null) PostPulse.Instance.Hold(PostBeat.ShieldForm, 1f);
                        if (wave > radius * Mathf.PI + 2f) phase = Phase.Up;
                    }
                    Sustain(age);
                    if (age >= sustain) BeginDissolve();
                    break;
                }

                case Phase.Dissolving:
                {
                    float k = (Time.time - phaseAt) / dissolve;
                    material.SetFloat(DissolveId, Mathf.Clamp01(k));
                    if (k >= 1f)
                    {
                        phase = Phase.Idle;
                        dome.enabled = false;
                    }
                    break;
                }
            }
        }

        private void BeginForming()
        {
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            phase = Phase.Forming;
            phaseAt = Time.time;
            material.SetVector(OriginId, origin);
            material.SetFloat(WaveId, 0f);
            material.SetFloat(DissolveId, 0f);
            material.SetVector(ColorId, palette.shield.Scaled(0.55f * power));   // thin, glassy lines: the bloom adds the glow
            dome.enabled = true;
            ArenaAudio.Play(Sfx.ShieldForm, origin);

            CameraFeedback feedback = CameraFeedback.Instance;
            if (feedback != null) feedback.KickFov(3f);
            if (glow != null) fx.lights.Release(glow, 0.1f);
            glow = fx.lights.Hold(Centre + new Vector3(0f, 2f, 2.5f), palette.shield.color, 1.5f, 6f);
            fx.Glow(origin, palette.shieldSigil.Scaled(0.5f), 0.4f, 1.6f, 0.3f);

            // A gold sigil on the dome where the circle was drawn, and a rune band around the floor seam.
            float remaining = sustain - anticipation;
            CardSpec sigil = CardSpec.Default;
            sigil.texture = fx.assets.runeRingA;
            sigil.position = Centre + (origin - Centre) * 0.985f;
            sigil.facing = CardFacing.Fixed;
            sigil.rotation = Quaternion.LookRotation(origin - Centre);
            sigil.color = palette.shieldSigil.Scaled(0.55f);
            sigil.startSize = 0.6f;
            sigil.endSize = 1.5f;
            sigil.growPower = 4f;
            sigil.life = remaining + dissolve * 0.5f;
            sigil.fadePower = 0.35f;
            sigil.spin = 12f;
            sigil.reflect = false;
            sigilCard = fx.cards.Spawn(sigil);

            CardSpec band = CardSpec.Default;
            band.texture = fx.assets.runeRingB;
            band.position = new Vector3(Centre.x, 0.035f, Centre.z);
            band.facing = CardFacing.Floor;
            band.flat = true;
            band.color = palette.shieldSigil.Scaled(0.5f);
            band.startSize = band.endSize = radius / 0.4425f;     // the rune band sits at 0.4425 of the texture
            band.life = remaining + dissolve;
            band.fadeIn = 0.1f;
            band.fadePower = 0.35f;
            band.spin = 8f;
            band.reflect = false;
            bandCard = fx.cards.Spawn(band);
        }

        private void Sustain(float age)
        {
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            if (PostPulse.Instance != null) PostPulse.Instance.Hold(PostBeat.Shield, 1f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.HoldFov(1f);
            ArenaAudio.Hold(SfxLoop.ShieldHum, 0.35f);
            if (glow != null) glow.intensity = 1.5f * power * (0.9f + 0.1f * Mathf.Sin(Time.time * 5f));

            // A few motes ride the dome near the floor.
            moteTimer -= Time.deltaTime;
            if (moteTimer <= 0f)
            {
                moteTimer = 0.25f;
                float a = Random.Range(-1.2f, 1.2f), e = Random.Range(0.05f, 0.5f);
                Vector3 on = Centre + new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e)) * (radius * 0.98f);
                Vector3 along = Vector3.Cross(Vector3.up, on - Centre).normalized * (Random.value < 0.5f ? 1f : -1f);
                fx.Motes(on, 0.02f, along, 10f, 1, palette.shield.color, 0.5f, 0.05f, 2.2f);
            }

            // The dome answers the wand: a ripple where it points whenever it moves fast.
            if (wand != null && wand.IsTracked && wand.Speed > 1.5f && Time.time - lastWandRipple > 0.35f)
            {
                lastWandRipple = Time.time;
                Ray ray = wand.GetScreenRay(viewCamera);
                if (DomeExit(ray.origin, ray.direction, out Vector3 exit)) RippleAt(exit);
            }

            UpdateWisp(age);
        }

        /// <summary>The proof: a wisp rises from the Moonwell, darts at the player and splashes on the dome.</summary>
        private void UpdateWisp(float age)
        {
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            if (!wispLaunched && age >= 1.1f)
            {
                wispLaunched = wispFlying = true;
                wispAge = 0f;
                // It will hit the dome a little left of and above the screen centre.
                Ray ray = viewCamera.ViewportPointToRay(new Vector3(0.42f, 0.58f, 0f));
                if (!DomeExit(ray.origin, ray.direction, out wispHit)) wispFlying = false;
                wisp.enabled = wispFlying;
            }
            if (!wispFlying) return;

            wispAge += Time.deltaTime;
            const float rise = 0.25f, dart = 0.25f;
            Vector3 hover = wispStart + new Vector3(0.1f, 0.9f, 0f);
            Vector3 position;
            if (wispAge < rise) position = Vector3.Lerp(wispStart, hover, Mathf.SmoothStep(0f, 1f, wispAge / rise));
            else
            {
                float k = Mathf.Clamp01((wispAge - rise) / dart);
                position = Vector3.Lerp(hover, wispHit, k * k);
            }
            wisp.transform.SetPositionAndRotation(position, viewCamera.transform.rotation);
            wisp.transform.localScale = Vector3.one * 0.35f;
            block.SetVector(ColorId, new Vector4(2.2f, 2.6f, 3.2f, 1f));
            wisp.SetPropertyBlock(block);
            fx.Motes(position, 0.03f, Vector3.up, 180f, 1, new Color(0.8f, 0.88f, 1f), 0.15f, 0.04f, 0.5f);

            if (wispAge >= rise + dart)
            {
                wispFlying = false;
                wisp.enabled = false;
                RippleAt(wispHit);
                Vector3 inward = (Centre + Vector3.up * 1.5f - wispHit).normalized;
                fx.AirRing(wispHit, palette.shieldSigil.Scaled(0.4f), 0.1f, 0.9f, 0.35f);
                fx.Glow(wispHit, palette.shield.Scaled(0.3f), 0.2f, 0.8f, 0.25f);
                fx.Sparks(wispHit, (Vector3.down + inward * 0.2f).normalized, 80f, 30, palette.shield.color, 0.8f, 3f, 0.03f, 0.6f);
                if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.15f);
            }
        }

        private void BeginDissolve()
        {
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            phase = Phase.Dissolving;
            phaseAt = Time.time;
            wisp.enabled = false;
            wispFlying = false;
            if (glow != null) { fx.lights.Release(glow, dissolve); glow = null; }

            // Hex shards drift outward from the part of the dome in view; a last gold pulse on the floor band.
            for (int i = 0; i < 40; i++)
            {
                float a = Random.Range(-0.9f, 0.9f), e = Random.Range(0.05f, 0.7f);
                Vector3 outward = new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
                fx.Shards(Centre + outward * (radius * 0.97f), 0.05f, outward, 25f, 1, palette.shield.color, 1.2f, 0.2f, 0.8f);
            }
            fx.FloorRing(Centre, palette.shieldSigil.Scaled(0.5f), radius * 0.97f, radius * 1.12f, 0.5f);
        }

        public void PrewarmBegin()
        {
            material.SetFloat(WaveId, 100f);
            material.SetFloat(DissolveId, 0f);
            material.SetVector(ColorId, new Vector4(0.01f, 0.01f, 0.01f, 1f));
            dome.enabled = true;
            wisp.enabled = true;
        }

        public void PrewarmEnd()
        {
            if (phase != Phase.Idle) return;
            dome.enabled = false;
            wisp.enabled = false;
        }
    }
}
