using UnityEngine;

namespace WandDemo
{
    /// <summary>
    /// The "bolt" spell: a glowing ball with a trail that flies from the wand tip to a point (following the
    /// target if it moves) and bursts there. Start one with BoltProjectile.Launch.
    /// </summary>
    public class BoltProjectile : MonoBehaviour
    {
        private const float Speed = 7f;          // m/s, slow enough to see it fly
        private const float MaxFlightTime = 3f;

        private Vector3 targetPoint;
        private DemoTarget target;
        private bool burstOnArrival;
        private Color color;
        private float age;
        private bool done;
        private Billboard core;
        private Billboard innerCore;
        private TrailRenderer trail;
        private Light glowLight;

        /// <summary>
        /// target may be null (then the bolt flies to point). burstOnArrival = false for a miss into the
        /// distance: it just fades out.
        /// </summary>
        public static BoltProjectile Launch(Vector3 from, Vector3 point, DemoTarget target, bool burstOnArrival, Color color)
        {
            var go = new GameObject("Bolt");
            go.transform.position = from;
            var bolt = go.AddComponent<BoltProjectile>();
            bolt.targetPoint = point;
            bolt.target = target;
            bolt.burstOnArrival = burstOnArrival;
            bolt.color = color;

            bolt.core = DemoFx.CreateGlow("Bolt glow", go.transform, color, 0.55f, 1.6f);
            bolt.innerCore = DemoFx.CreateGlow("Bolt core", go.transform, Color.white, 0.14f, 1.4f);

            bolt.trail = go.AddComponent<TrailRenderer>();
            bolt.trail.sharedMaterial = DemoArt.AdditiveLine;
            bolt.trail.time = 0.35f;
            bolt.trail.startWidth = 0.2f;
            bolt.trail.endWidth = 0f;
            bolt.trail.minVertexDistance = 0.03f;
            bolt.trail.textureMode = LineTextureMode.Stretch;
            bolt.trail.colorGradient = DemoFx.FadeGradient(color);
            DemoArt.NoShadows(bolt.trail);

            bolt.glowLight = go.AddComponent<Light>();
            bolt.glowLight.type = LightType.Point;
            bolt.glowLight.color = color;
            bolt.glowLight.range = 3.5f;
            bolt.glowLight.intensity = 3f;
            bolt.glowLight.shadows = LightShadows.None;

            // Sparks shed along the way.
            DemoFx.Emitter("Bolt sparks", go.transform, Vector3.zero, color, rate: 60f, lifetime: 0.35f, speed: 0.6f,
                size: 0.06f, shapeType: ParticleSystemShapeType.Sphere, shapeScale: Vector3.one * 0.1f,
                gravity: 0.3f, destroyWhenStopped: false);
            return bolt;
        }

        private void Update()
        {
            if (done) return;
            age += Time.deltaTime;
            if (target != null) targetPoint = target.AimPoint; // follow a levitating target

            Vector3 next = Vector3.MoveTowards(transform.position, targetPoint, Speed * Time.deltaTime);
            transform.position = next;
            float pulse = 1.4f + 0.3f * Mathf.Sin(age * 40f);
            core.Brightness = pulse;

            if ((next - targetPoint).sqrMagnitude < 0.0001f || age > MaxFlightTime) Arrive();
        }

        private void Arrive()
        {
            done = true;
            if (burstOnArrival)
            {
                DemoFx.Burst(transform.position, color, 90, 5f, 0.24f, 0.8f, gravity: 0.4f);
                DemoFx.Burst(transform.position, Color.white, 30, 3f, 0.14f, 0.4f);
                FadingLight.Spawn(transform.position, color, 8f, 7f, 0.6f);
                if (target != null) target.Hit(color);
            }

            // Hide the ball, let the trail fade out, then remove everything.
            core.gameObject.SetActive(false);
            innerCore.gameObject.SetActive(false);
            glowLight.enabled = false;
            foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>()) ps.Stop();
            Destroy(gameObject, trail.time + 0.4f);
        }
    }
}
