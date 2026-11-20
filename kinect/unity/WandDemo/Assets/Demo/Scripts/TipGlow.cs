using KinectWand;
using UnityEngine;

namespace WandDemo
{
    /// <summary>
    /// A glow on the wand tip. Small while idle, it charges up (grows and pulses) when a cast starts,
    /// flares in the spell's color when the spell is cast and dies down grey when the cast fails.
    /// </summary>
    public class TipGlow : MonoBehaviour
    {
        private static readonly Color IdleColor = new Color(1f, 0.85f, 0.45f);
        private static readonly Color ChargeColor = new Color(1f, 0.95f, 0.8f);

        private WandInput wand;
        private Transform anchor;
        private Billboard glow;
        private Light tipLight;
        private bool charging;
        private float chargeStart;
        private float releaseTime = -100f;
        private Color releaseColor;
        private bool releaseIsFizzle;

        /// <summary>The wand tip in world space.</summary>
        public Vector3 TipPosition => wand.GetWorldTip(anchor);

        public void Init(WandInput wandInput, Transform playerAnchor)
        {
            wand = wandInput;
            anchor = playerAnchor;
            glow = DemoFx.CreateGlow("Tip glow", transform, IdleColor, 0.05f);
            tipLight = gameObject.AddComponent<Light>();
            tipLight.type = LightType.Point;
            tipLight.range = 1.5f;
            tipLight.intensity = 0f;
            tipLight.shadows = LightShadows.None;
        }

        public void StartCharging()
        {
            charging = true;
            chargeStart = Time.time;
        }

        public void Release(Color color)
        {
            charging = false;
            releaseTime = Time.time;
            releaseColor = color;
            releaseIsFizzle = false;
        }

        public void Fizzle()
        {
            charging = false;
            releaseTime = Time.time;
            releaseColor = new Color(0.5f, 0.5f, 0.5f);
            releaseIsFizzle = true;
        }

        private void LateUpdate()
        {
            if (wand == null) return;
            // Visible whenever there is a wand to show (real player or fake input).
            bool visible = wand.PlayerPresent && (wand.IsConnected || wand.IsFakeActive);
            if (glow.gameObject.activeSelf != visible) glow.gameObject.SetActive(visible);
            tipLight.enabled = visible;
            if (!visible) return;

            transform.position = TipPosition;
            float dimmed = wand.IsTracked ? 1f : 0.4f;

            float sinceRelease = Time.time - releaseTime;
            Color color;
            float size, brightness, lightIntensity;
            if (charging)
            {
                float t = Mathf.Clamp01((Time.time - chargeStart) / 0.5f);
                float pulse = Mathf.Sin(Time.time * 18f) * 0.15f;
                color = ChargeColor;
                size = Mathf.Lerp(0.06f, 0.16f, t) * (1f + pulse);
                brightness = 1.3f + pulse;
                lightIntensity = 1.5f * t;
            }
            else if (sinceRelease < 0.35f)
            {
                float t = sinceRelease / 0.35f;
                color = releaseColor;
                size = releaseIsFizzle ? Mathf.Lerp(0.12f, 0.04f, t) : Mathf.Lerp(0.35f, 0.05f, t);
                brightness = Mathf.Lerp(releaseIsFizzle ? 0.8f : 2f, 0.8f, t);
                lightIntensity = releaseIsFizzle ? 0f : 3f * (1f - t);
            }
            else
            {
                color = IdleColor;
                size = 0.05f + Mathf.Sin(Time.time * 3f) * 0.005f;
                brightness = 0.9f;
                lightIntensity = 0.3f;
            }

            glow.Color = color;
            glow.Size = size;
            glow.Brightness = brightness * dimmed;
            tipLight.color = color;
            tipLight.intensity = lightIntensity * dimmed;
        }
    }
}
