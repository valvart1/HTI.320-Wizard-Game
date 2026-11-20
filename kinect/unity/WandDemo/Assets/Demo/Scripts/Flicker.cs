using UnityEngine;

namespace WandDemo
{
    /// <summary>Makes a torch light flicker gently. Add it after the Light is set up.</summary>
    [RequireComponent(typeof(Light))]
    public class Flicker : MonoBehaviour
    {
        private Light lightSource;
        private float baseIntensity;
        private float seed;

        private void Start()
        {
            lightSource = GetComponent<Light>();
            baseIntensity = lightSource.intensity;
            seed = Random.value * 100f;
        }

        private void Update()
        {
            float noise = Mathf.PerlinNoise(seed, Time.time * 4f);
            lightSource.intensity = baseIntensity * (0.75f + 0.5f * noise);
        }
    }
}
