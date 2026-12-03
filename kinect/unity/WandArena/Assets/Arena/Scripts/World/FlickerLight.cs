using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// Makes a warm point light breathe like fire: smooth noise on the intensity and a few centimetres of
    /// position jitter. All flickering lights share <see cref="Master"/> (the room dims when nobody plays)
    /// and <see cref="SpellDim"/> (flames gutter before lightning).
    /// </summary>
    public class FlickerLight : MonoBehaviour
    {
        /// <summary>Scales every flickering light (RoomReactions drives it).</summary>
        public static float Master = 1f;

        /// <summary>A second multiplier for short spell reactions.</summary>
        public static float SpellDim = 1f;

        public float baseIntensity = 4f;
        [Range(0f, 0.5f)] public float amount = 0.18f;
        public float frequency = 7f;
        public float jitter = 0.03f;

        private Light target;
        private Vector3 home;
        private float seed;

        private void Awake()
        {
            target = GetComponent<Light>();
            home = transform.localPosition;
            seed = Random.value * 100f;
        }

        private void Update()
        {
            float t = Time.time * frequency;
            // Two noise octaves: a slow swell and a fast flutter.
            float n = Mathf.PerlinNoise(seed, t) * 0.7f + Mathf.PerlinNoise(seed + 31f, t * 2.7f) * 0.3f;
            target.intensity = baseIntensity * Master * SpellDim * (1f + (n - 0.5f) * 2f * amount);
            if (jitter > 0f)
            {
                transform.localPosition = home + new Vector3(
                    Mathf.PerlinNoise(seed + 7f, t * 0.6f) - 0.5f,
                    Mathf.PerlinNoise(seed + 13f, t * 0.6f) - 0.5f,
                    Mathf.PerlinNoise(seed + 19f, t * 0.6f) - 0.5f) * (2f * jitter);
            }
        }
    }
}
