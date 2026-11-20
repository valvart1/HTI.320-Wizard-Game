using System.Collections;
using UnityEngine;

namespace WandDemo
{
    /// <summary>
    /// Something to cast spells at: a floating crystal or a training dummy (DemoBootstrap builds them).
    /// It flashes and shakes when hit, jitters when struck by lightning and floats up when levitated.
    /// The root object holds the collider; the "visual" child holds the meshes and does the idle animation.
    /// </summary>
    public class DemoTarget : MonoBehaviour
    {
        private Transform visual;
        private Material[] glowMaterials;
        private Color[] baseEmission;
        private Light glowLight;
        private float glowLightIntensity;
        private bool spins;            // crystals turn slowly and bob
        private Vector3 aimOffset;     // local point spells aim at (chest of a dummy, center of a crystal)
        private Vector3 homePosition;  // where it stands when not levitating
        private Quaternion visualRotation;

        private Color flashColor;
        private float flash;           // 0..1+, decays
        private float shake;           // meters, decays
        private Color levitateColor;
        private bool levitating;
        private float bobPhase;

        /// <summary>World point spells aim at.</summary>
        public Vector3 AimPoint => transform.TransformPoint(aimOffset);

        /// <summary>True while floating (a second levitate is ignored).</summary>
        public bool IsLevitating => levitating;

        /// <summary>Set up by DemoBootstrap. glowRenderers' materials must be per-target copies (DemoArt.NewGlow).</summary>
        public void Init(Transform visualRoot, Renderer[] glowRenderers, Light light, Vector3 aimPointOffset, bool idleSpin)
        {
            visual = visualRoot;
            visualRotation = visual.localRotation;
            glowMaterials = new Material[glowRenderers.Length];
            baseEmission = new Color[glowRenderers.Length];
            for (int i = 0; i < glowRenderers.Length; i++)
            {
                glowMaterials[i] = glowRenderers[i].sharedMaterial;
                baseEmission[i] = glowMaterials[i].GetColor(DemoArt.EmissionColorId);
            }
            glowLight = light;
            glowLightIntensity = light != null ? light.intensity : 0f;
            aimOffset = aimPointOffset;
            spins = idleSpin;
            homePosition = transform.position;
            bobPhase = Random.value * 10f;
        }

        /// <summary>Hit by a bolt.</summary>
        public void Hit(Color color)
        {
            flashColor = color;
            flash = 1.5f;
            shake = 0.06f;
        }

        /// <summary>Struck by lightning: a brighter flash and a longer jitter.</summary>
        public void Shock(Color color)
        {
            flashColor = color;
            flash = 2.5f;
            shake = 0.12f;
        }

        /// <summary>Float up, hover, settle down again. Returns false if already floating.</summary>
        public bool Levitate(Color color)
        {
            if (levitating) return false;
            StartCoroutine(LevitateRoutine(color));
            return true;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            Vector3 offset = Vector3.zero;

            // Idle: crystals bob and turn.
            if (spins)
            {
                bobPhase += dt;
                offset.y += Mathf.Sin(bobPhase * 1.7f) * 0.06f;
                visualRotation = Quaternion.Euler(0f, 25f * dt, 0f) * visualRotation;
            }

            // Shake after a hit.
            if (shake > 0.001f)
            {
                offset += Random.insideUnitSphere * shake;
                shake = Mathf.MoveTowards(shake, 0f, dt * 0.25f);
            }

            visual.localPosition = offset;
            visual.localRotation = visualRotation;

            // Glow: base emission + hit flash + steady violet while levitating.
            flash = Mathf.MoveTowards(flash, 0f, dt * 3f);
            float levitateGlow = levitating ? 0.55f + 0.15f * Mathf.Sin(Time.time * 8f) : 0f;
            for (int i = 0; i < glowMaterials.Length; i++)
            {
                Color emission = baseEmission[i] + flashColor * flash + levitateColor * levitateGlow;
                glowMaterials[i].SetColor(DemoArt.EmissionColorId, emission);
            }
            if (glowLight != null) glowLight.intensity = glowLightIntensity * (1f + flash * 2f + levitateGlow);
        }

        private IEnumerator LevitateRoutine(Color color)
        {
            levitating = true;
            levitateColor = color;
            float height = 1.1f;
            Vector3 start = homePosition;

            ParticleSystem sparkles = DemoFx.Emitter("Levitate sparkles", transform, aimOffset, color,
                rate: 40f, lifetime: 0.9f, speed: 0.25f, size: 0.09f,
                shapeType: ParticleSystemShapeType.Sphere, shapeScale: new Vector3(1f, 1.4f, 1f),
                gravity: -0.15f, destroyWhenStopped: true);
            LineRenderer ring = DemoFx.CreateLine("Levitate ring", null, 0.1f, color);
            DemoFx.SetFlatCircle(ring, new Vector3(start.x, 0.06f, start.z), 0.6f, 48);

            // A beam of violet light from the ring up to the target, and a violet light in front of it, so the
            // spell reads on any target (a magenta crystal that glows a bit more violet is hard to notice).
            LineRenderer beam = DemoFx.CreateLine("Levitate beam", null, 1f, color);
            beam.positionCount = 2;
            beam.numCapVertices = 0;
            beam.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.5f));
            var beamLight = new GameObject("Levitate light").AddComponent<Light>();
            beamLight.transform.SetParent(transform, false);
            beamLight.transform.localPosition = aimOffset + new Vector3(0f, 0f, -0.8f); // the side facing the player
            beamLight.type = LightType.Point;
            beamLight.color = color;
            beamLight.range = 3.5f;
            beamLight.intensity = 0f;
            beamLight.shadows = LightShadows.None;
            beamLight.renderMode = LightRenderMode.ForcePixel;

            // Rise (ease out), with a slow wobble.
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.1f)
            {
                float e = 1f - Mathf.Pow(1f - t, 3f);
                transform.position = start + Vector3.up * (height * e);
                transform.rotation = Quaternion.Euler(Mathf.Sin(t * 6f) * 6f * e, 0f, Mathf.Cos(t * 5f) * 6f * e);
                PulseRing(ring, color, 1f);
                UpdateBeam(beam, beamLight, start, color, Mathf.Clamp01(t * 4f));
                yield return null;
            }

            // Hover.
            for (float t = 0f; t < 1.6f; t += Time.deltaTime)
            {
                transform.position = start + Vector3.up * (height + Mathf.Sin(t * 3f) * 0.07f);
                transform.rotation = Quaternion.Euler(Mathf.Sin(t * 2.3f) * 6f, 0f, Mathf.Cos(t * 1.9f) * 6f);
                PulseRing(ring, color, 1f);
                UpdateBeam(beam, beamLight, start, color, 1f);
                yield return null;
            }

            // Settle (ease in = speeds up as it falls), straightening up.
            Vector3 top = transform.position;
            Quaternion tilt = transform.rotation;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.7f)
            {
                float e = t * t;
                transform.position = Vector3.Lerp(top, start, e);
                transform.rotation = Quaternion.Slerp(tilt, Quaternion.identity, e);
                PulseRing(ring, color, 1f - t);
                UpdateBeam(beam, beamLight, start, color, 1f - t);
                yield return null;
            }

            transform.SetPositionAndRotation(start, Quaternion.identity);
            sparkles.Stop();
            Destroy(ring.gameObject);
            Destroy(beam.gameObject);
            Destroy(beamLight.gameObject);
            // Landing: a little dust and a bump.
            DemoFx.Burst(new Vector3(start.x, 0.05f, start.z), new Color(0.55f, 0.5f, 0.6f, 0.8f), 18, 1.2f, 0.25f, 0.8f, smoke: true);
            shake = 0.04f;
            levitating = false;
        }

        private void UpdateBeam(LineRenderer beam, Light lamp, Vector3 home, Color color, float strength)
        {
            float pulse = (0.8f + 0.2f * Mathf.Sin(Time.time * 10f)) * strength;
            // Slightly in front of the target (toward the player at -z), so a pedestal or the dummy's post
            // does not hide the lower part; additive, so the target still shows through.
            var front = new Vector3(0f, 0f, -0.45f);
            beam.SetPosition(0, new Vector3(home.x, 0.06f, home.z) + front);
            beam.SetPosition(1, AimPoint + Vector3.up * 0.6f + front);
            beam.startColor = new Color(color.r, color.g, color.b, 0.75f * pulse);
            beam.endColor = new Color(color.r, color.g, color.b, 0f);
            lamp.intensity = 3f * pulse;
        }

        private static void PulseRing(LineRenderer ring, Color color, float strength)
        {
            float pulse = (0.6f + 0.4f * Mathf.Sin(Time.time * 10f)) * strength;
            Color c = new Color(color.r, color.g, color.b, pulse);
            ring.startColor = c;
            ring.endColor = c;
        }
    }
}
