using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// One bolt in flight: a white-hot head, a flare, a ribbon tail, embers shed along the path and a warm
    /// light that travels with it (that moving light raking over the piers and streaking in the floor is
    /// most of the effect). The path is a quadratic Bezier curve: it leaves the wand along the wand's
    /// direction and bends to the target, which is followed if it moves.
    /// </summary>
    public class BoltProjectile : MonoBehaviour
    {
        public TrailRenderer trail;
        public Renderer head;               // glow card
        public Renderer flare;              // star card
        public Transform viewCamera;

        public bool Flying { get; private set; }
        public ArenaTarget Target { get; private set; }
        public float Power { get; private set; }
        public Vector3 Direction { get; private set; } = Vector3.forward;
        public float LaunchTime { get; private set; }

        private BoltSpell owner;
        private Vector3 from, control;
        private float t, duration;
        private Light travelLight;
        private float emberCarry;
        private MaterialPropertyBlock block;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private const float LightIntensity = 14f;       // strong: the dark polished floor shows little diffuse light

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            SetVisible(false);
            trail.emitting = false;
        }

        public void Launch(BoltSpell spell, Vector3 start, Vector3 startDirection, ArenaTarget target, float speed, float power)
        {
            owner = spell;
            Target = target;
            Power = power;
            from = start;
            float distance = Vector3.Distance(start, target.AimPoint);
            control = start + startDirection * Mathf.Min(2.5f, distance * 0.4f);
            duration = distance / speed;
            t = 0f;
            Flying = true;
            LaunchTime = Time.time;
            transform.position = start;
            trail.Clear();
            trail.emitting = true;
            SetVisible(true);

            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            if (travelLight != null) fx.lights.Release(travelLight, 0.05f);
            travelLight = fx.lights.Hold(start, palette.boltLight.color, LightIntensity * power, 10f);
        }

        private void SetVisible(bool visible)
        {
            head.enabled = visible;
            flare.enabled = visible;
        }

        private void Update()
        {
            if (!Flying) return;
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;

            t += Time.deltaTime / duration;
            float k = Mathf.Clamp01(t);
            Vector3 to = Target.AimPoint;
            Vector3 previous = transform.position;
            Vector3 position = (1f - k) * (1f - k) * from + 2f * (1f - k) * k * control + k * k * to;
            transform.position = position;
            Vector3 step = position - previous;
            if (step.sqrMagnitude > 1e-8f) Direction = step.normalized;

            // Head and flare face the camera; the flare turns and pulses.
            Quaternion facing = viewCamera.rotation;
            float pulse = 1f + 0.15f * Mathf.Sin(Time.time * 60f);
            head.transform.SetPositionAndRotation(position, facing);
            head.transform.localScale = Vector3.one * (0.34f * Power * pulse);
            block.SetVector(ColorId, palette.boltCore.Scaled(0.7f));
            head.SetPropertyBlock(block);
            flare.transform.SetPositionAndRotation(position, facing * Quaternion.Euler(0f, 0f, Time.time * 200f));
            flare.transform.localScale = Vector3.one * (1.3f * Power * pulse);
            block.SetVector(ColorId, palette.boltBody.Scaled(0.8f));
            flare.SetPropertyBlock(block);

            if (travelLight != null)
            {
                travelLight.transform.position = position + Vector3.up * 0.15f;
                travelLight.intensity = LightIntensity * Power * pulse;
            }

            // Embers: about 14 per metre.
            emberCarry += step.magnitude * 14f;
            int n = (int)emberCarry;
            emberCarry -= n;
            if (n > 0) fx.Embers(position, 0.07f, Mathf.Min(n, 6), palette.boltBody.color, 0.6f, 0.02f, 0.8f);

            if (t >= 1f)
            {
                Flying = false;
                trail.emitting = false;
                SetVisible(false);
                if (travelLight != null) { fx.lights.Release(travelLight, 0.08f); travelLight = null; }
                owner.Impact(this);
            }
        }
    }
}
