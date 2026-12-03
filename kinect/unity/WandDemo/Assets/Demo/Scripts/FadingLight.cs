using UnityEngine;

namespace WandDemo
{
    /// <summary>A short flash of light that fades out and then removes itself. Spawn with FadingLight.Spawn.</summary>
    public class FadingLight : MonoBehaviour
    {
        private Light lightSource;
        private float startIntensity;
        private float duration = 0.3f;
        private float age;

        public static FadingLight Spawn(Vector3 position, Color color, float intensity, float range, float duration)
        {
            var go = new GameObject("Light flash");
            go.transform.position = position;
            var lamp = go.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = color;
            lamp.intensity = intensity;
            lamp.range = range;
            lamp.shadows = LightShadows.None;
            lamp.renderMode = LightRenderMode.ForcePixel; // flashes should light the scene properly

            var flash = go.AddComponent<FadingLight>();
            flash.lightSource = lamp;
            flash.startIntensity = intensity;
            flash.duration = Mathf.Max(0.01f, duration);
            return flash;
        }

        private void Update()
        {
            age += Time.deltaTime;
            float k = 1f - age / duration;
            if (k <= 0f)
            {
                Destroy(gameObject);
                return;
            }
            lightSource.intensity = startIntensity * k * k;
        }
    }
}
