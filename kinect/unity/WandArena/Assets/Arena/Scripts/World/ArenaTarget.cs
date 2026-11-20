using System;
using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// Something spells can hit: the two training dummies and the marble bust. Hierarchy (built by
    /// ArenaSceneBuilder):
    ///   Target (this script, fixed on the floor)
    ///     LiftPart   moved and tumbled by LevitateSpell (the whole dummy, or only the bust on its plinth)
    ///       RockPivot  tilts about its base on a damped spring when hit, jitters when shocked
    ///         visual mesh(es), overlay copies of them (Arena/EnergyOverlay), AimPoint
    /// </summary>
    public class ArenaTarget : MonoBehaviour
    {
        [Header("Identity")]
        public string id = "Target";
        [Tooltip("x of the window whose moonbeam this target stands in (lightning rides that beam).")]
        public float beamWindowX;

        [Header("Parts")]
        public Transform liftPart;
        public Transform rockPivot;
        public Transform aimPoint;
        public Renderer[] overlays;         // same meshes as the visual, energy overlay material

        [Header("Reaction to hits")]
        public float rockPeakDegrees = 16f;
        public float rockFrequency = 2.2f;
        [Range(0f, 1f)] public float rockDamping = 0.25f;
        public Color debrisColor = new Color(0.55f, 0.42f, 0.3f);

        /// <summary>Where spells should hit (chest height), following the target as it moves.</summary>
        public Vector3 AimPoint => aimPoint.position;

        /// <summary>The aim point at rest (for choosing a target on screen).</summary>
        public Vector3 RestAimPoint { get; private set; }

        /// <summary>True while a levitation holds the target.</summary>
        public bool IsLifted { get; private set; }

        /// <summary>Raised when a spell hits: (direction, strength).</summary>
        public event Action<Vector3, float> WasHit;

        private Vector3 liftHome;
        private Quaternion liftHomeRotation;
        private Vector2 tilt, tiltVelocity;         // degrees around x and z
        private float shockUntil, shockLength;
        private Vector3 liftOffset;
        private Quaternion liftRotation = Quaternion.identity;

        // Overlay state: one colour at a time; amounts decay on their own timers.
        private MaterialPropertyBlock block;
        private Vector4 effectColor = Vector4.one, aimColor = new Vector4(0.6f, 0.72f, 1f, 1f);
        private float fill, fillDecay = 1f, rim, rimDecay = 1f, arcs, arcsUntil, aura, auraTarget, aimCue;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int RimId = Shader.PropertyToID("_Rim");
        private static readonly int FillId = Shader.PropertyToID("_Fill");
        private static readonly int ArcsId = Shader.PropertyToID("_Arcs");
        private static readonly int AuraId = Shader.PropertyToID("_Aura");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            liftHome = liftPart.localPosition;
            liftHomeRotation = liftPart.localRotation;
            RestAimPoint = aimPoint.position;
            foreach (Renderer overlay in overlays) overlay.enabled = false;
        }

        // ---------------------------------------------------------------- reactions

        /// <summary>A spell hit: rock away from it. direction = travel direction of the hit, strength about 0..1.</summary>
        public void Hit(Vector3 direction, float strength)
        {
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            flat.Normalize();
            float kick = rockPeakDegrees * strength * rockFrequency * Mathf.PI * 2f * 1.2f;
            // Tilting toward +z is a rotation around +x; toward +x is a rotation around -z.
            tiltVelocity += new Vector2(flat.z, -flat.x) * kick;
            WasHit?.Invoke(direction, strength);
        }

        /// <summary>Convulsive jitter for 'seconds' (lightning).</summary>
        public void Shock(float seconds)
        {
            shockLength = seconds;
            shockUntil = Time.time + seconds;
        }

        /// <summary>LevitateSpell takes over the lift part.</summary>
        public void BeginLift()
        {
            IsLifted = true;
        }

        /// <summary>Pose while lifted: offset from the rest position (world axes) and a tumble rotation.</summary>
        public void SetLiftPose(Vector3 offset, Quaternion tumble)
        {
            liftOffset = offset;
            liftRotation = tumble;
        }

        public void EndLift()
        {
            IsLifted = false;
            liftOffset = Vector3.zero;
            liftRotation = Quaternion.identity;
        }

        // ---------------------------------------------------------------- overlay

        /// <summary>A flash over the whole surface plus a rim glow, each fading over its own time.</summary>
        public void FlashOverlay(Vector4 hdrColor, float fillAmount, float fillSeconds, float rimAmount, float rimSeconds)
        {
            effectColor = hdrColor;
            fill = fillAmount;
            fillDecay = Mathf.Max(fillSeconds, 0.01f);
            rim = rimAmount;
            rimDecay = Mathf.Max(rimSeconds, 0.01f);
        }

        /// <summary>Crawling electric arcs for 'seconds'.</summary>
        public void ArcOverlay(Vector4 hdrColor, float amount, float seconds)
        {
            effectColor = hdrColor;
            arcs = amount;
            arcsUntil = Time.time + seconds;
        }

        /// <summary>A soft aura while levitating; call every frame, it fades when you stop.</summary>
        public void AuraOverlay(Vector4 hdrColor, float amount)
        {
            effectColor = hdrColor;
            auraTarget = amount;
        }

        /// <summary>The faint rim that marks the aimed-at target (AimCue).</summary>
        public void SetAimCue(float amount)
        {
            aimCue = amount;
        }

        // ---------------------------------------------------------------- update

        private void Update()
        {
            float dt = Time.deltaTime;

            // Rocking: a damped spring on the tilt.
            float w = rockFrequency * Mathf.PI * 2f;
            tiltVelocity += (-w * w * tilt - 2f * rockDamping * w * tiltVelocity) * dt;
            tilt += tiltVelocity * dt;
            tilt = Vector2.ClampMagnitude(tilt, 40f);
            Quaternion rock = Quaternion.Euler(tilt.x, 0f, tilt.y);

            // Shock: fast random twitches that die down.
            Vector3 jitter = Vector3.zero;
            if (Time.time < shockUntil)
            {
                float k = (shockUntil - Time.time) / shockLength;
                float t = Mathf.Floor(Time.time * 30f);
                float n1 = Mathf.PerlinNoise(t * 0.73f, 3.1f) - 0.5f, n2 = Mathf.PerlinNoise(t * 0.91f, 9.7f) - 0.5f;
                rock *= Quaternion.Euler(n1 * 14f * k, n2 * 20f * k, (n1 - n2) * 10f * k);
                jitter = new Vector3(n2, 0f, n1) * (0.05f * k);
            }
            rockPivot.localRotation = rock;
            rockPivot.localPosition = jitter;

            liftPart.localPosition = liftHome + transform.InverseTransformVector(liftOffset);
            liftPart.localRotation = liftHomeRotation * liftRotation;

            UpdateOverlay(dt);
        }

        private void UpdateOverlay(float dt)
        {
            fill = Mathf.MoveTowards(fill, 0f, dt / fillDecay * Mathf.Max(fill, 0.2f) * 3f);
            rim = Mathf.MoveTowards(rim, 0f, dt / rimDecay * Mathf.Max(rim, 0.2f) * 2f);
            float arcsNow = Time.time < arcsUntil ? arcs * Mathf.Clamp01((arcsUntil - Time.time) * 3f) : 0f;
            aura = Mathf.MoveTowards(aura, auraTarget, dt * 3f);
            auraTarget = 0f;

            float effect = fill + rim + arcsNow + aura;
            bool visible = effect > 0.004f || aimCue > 0.004f;
            foreach (Renderer overlay in overlays)
            {
                if (overlay.enabled != visible) overlay.enabled = visible;
                if (!visible) continue;
                bool useEffect = effect > 0.004f;
                block.SetVector(ColorId, useEffect ? effectColor : aimColor);
                block.SetFloat(RimId, useEffect ? rim + aimCue * 0.3f : aimCue);
                block.SetFloat(FillId, fill);
                block.SetFloat(ArcsId, arcsNow);
                block.SetFloat(AuraId, aura);
                overlay.SetPropertyBlock(block);
            }
        }
    }
}
