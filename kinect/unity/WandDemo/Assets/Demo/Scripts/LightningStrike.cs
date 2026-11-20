using UnityEngine;

namespace WandDemo
{
    /// <summary>
    /// The "lightning" spell: a jagged bolt from the sky onto the target plus a thinner arc from the wand
    /// tip, flickering for a moment, with a flash of light. Create one with LightningStrike.Create.
    /// </summary>
    public class LightningStrike : MonoBehaviour
    {
        private const float StrikeTime = 0.6f;   // flickering, full brightness
        private const float FadeTime = 0.35f;
        private const float RebuildInterval = 0.06f;

        private Vector3 sky, ground, wandTip;
        private Color color;
        private float age;
        private float nextRebuild;
        private LineRenderer mainGlow, mainCore, arcGlow, arcCore, branchA, branchB;
        private Light flashLight;
        private float flashIntensity;

        public static LightningStrike Create(Vector3 wandTip, Vector3 targetPoint, Color color)
        {
            var go = new GameObject("Lightning");
            go.transform.position = targetPoint;
            var strike = go.AddComponent<LightningStrike>();
            strike.color = color;
            strike.ground = targetPoint;
            strike.wandTip = wandTip;
            strike.sky = targetPoint + new Vector3(Random.Range(-1.2f, 1.2f), 9f, Random.Range(0.5f, 2.5f));

            Transform t = go.transform;
            strike.mainGlow = DemoFx.CreateLine("Strike glow", t, 0.5f, color);
            strike.mainCore = DemoFx.CreateLine("Strike core", t, 0.09f, Color.white);
            strike.arcGlow = DemoFx.CreateLine("Arc glow", t, 0.18f, color);
            strike.arcCore = DemoFx.CreateLine("Arc core", t, 0.03f, Color.white);
            strike.branchA = DemoFx.CreateLine("Branch", t, 0.05f, color);
            strike.branchB = DemoFx.CreateLine("Branch", t, 0.04f, color);

            strike.flashLight = go.AddComponent<Light>();
            strike.flashLight.type = LightType.Point;
            strike.flashLight.color = Color.Lerp(color, Color.white, 0.4f);
            strike.flashLight.range = 10f;
            strike.flashIntensity = 8f;
            strike.flashLight.intensity = strike.flashIntensity;
            strike.flashLight.shadows = LightShadows.None;
            strike.flashLight.renderMode = LightRenderMode.ForcePixel;

            strike.Rebuild();
            DemoFx.Burst(targetPoint, color, 60, 5f, 0.12f, 0.6f, gravity: 0.8f);
            DemoFx.Burst(targetPoint, Color.white, 25, 3f, 0.08f, 0.3f);
            return strike;
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age < StrikeTime && age >= nextRebuild) Rebuild();

            float strength = age < StrikeTime
                ? 0.65f + 0.35f * Random.value                    // flicker
                : 1f - (age - StrikeTime) / FadeTime;              // fade out
            if (strength <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            SetAlpha(mainGlow, color, strength * 0.6f);
            SetAlpha(mainCore, Color.white, strength);
            SetAlpha(arcGlow, color, strength * 0.5f);
            SetAlpha(arcCore, Color.white, strength * 0.9f);
            SetAlpha(branchA, color, strength * 0.8f);
            SetAlpha(branchB, color, strength * 0.8f);
            flashLight.intensity = flashIntensity * strength;
        }

        private void Rebuild()
        {
            nextRebuild = age + RebuildInterval;
            Vector3[] main = Jagged(sky, ground, 22, 0.45f);
            mainGlow.positionCount = main.Length;
            mainGlow.SetPositions(main);
            mainCore.positionCount = main.Length;
            mainCore.SetPositions(main);

            Vector3[] arc = Jagged(wandTip, ground, 14, 0.18f);
            arcGlow.positionCount = arc.Length;
            arcGlow.SetPositions(arc);
            arcCore.positionCount = arc.Length;
            arcCore.SetPositions(arc);

            SetBranch(branchA, main);
            SetBranch(branchB, main);
        }

        // A short side branch starting somewhere on the main bolt, going down and sideways.
        private static void SetBranch(LineRenderer line, Vector3[] main)
        {
            Vector3 start = main[Random.Range(3, main.Length / 2)];
            Vector3 end = start + new Vector3(Random.Range(-1.8f, 1.8f), Random.Range(-2.5f, -1f), Random.Range(-0.8f, 0.8f));
            Vector3[] points = Jagged(start, end, 8, 0.2f);
            line.positionCount = points.Length;
            line.SetPositions(points);
        }

        /// <summary>Points from a to b with random sideways kinks, largest in the middle.</summary>
        private static Vector3[] Jagged(Vector3 a, Vector3 b, int segments, float amplitude)
        {
            var points = new Vector3[segments + 1];
            Vector3 along = b - a;
            Vector3 side1 = Vector3.Cross(along, Vector3.forward).normalized;
            if (side1.sqrMagnitude < 0.5f) side1 = Vector3.right;
            Vector3 side2 = Vector3.Cross(along, side1).normalized;
            float o1 = 0f, o2 = 0f;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                o1 = o1 * 0.5f + Random.Range(-1f, 1f) * amplitude;
                o2 = o2 * 0.5f + Random.Range(-1f, 1f) * amplitude;
                float taper = Mathf.Sin(t * Mathf.PI); // ends stay on a and b
                points[i] = a + along * t + (side1 * o1 + side2 * o2) * taper;
            }
            return points;
        }

        private static void SetAlpha(LineRenderer line, Color c, float alpha)
        {
            var colored = new Color(c.r, c.g, c.b, Mathf.Clamp01(alpha));
            line.startColor = colored;
            line.endColor = colored;
        }
    }
}
