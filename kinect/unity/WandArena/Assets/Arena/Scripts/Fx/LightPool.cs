using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// The spell lights: a few point lights that exist from the start and are only moved and dimmed,
    /// never created during play. Use <see cref="Flash"/> for a burst that decays by itself, or
    /// <see cref="Hold"/> / <see cref="Release"/> for a light that follows something (the bolt in flight).
    /// </summary>
    public class LightPool : MonoBehaviour
    {
        public Light[] lights;      // disabled point lights, built by ArenaSceneBuilder

        private float[] start;      // intensity at the start of the decay
        private float[] decay;      // seconds to reach zero (0 = held)
        private float[] age;
        private bool[] held;

        private void Awake()
        {
            int n = lights.Length;
            start = new float[n];
            decay = new float[n];
            age = new float[n];
            held = new bool[n];
            foreach (Light light in lights) light.enabled = false;
        }

        /// <summary>A flash at a point that fades to nothing over 'seconds'.</summary>
        public Light Flash(Vector3 position, Color color, float intensity, float range, float seconds)
        {
            int i = Pick();
            Setup(i, position, color, intensity, range);
            held[i] = false;
            decay[i] = Mathf.Max(seconds, 0.01f);
            return lights[i];
        }

        /// <summary>A light that stays on until Release. Move it and change its intensity freely.</summary>
        public Light Hold(Vector3 position, Color color, float intensity, float range)
        {
            int i = Pick();
            Setup(i, position, color, intensity, range);
            held[i] = true;
            return lights[i];
        }

        /// <summary>Lets a held light fade out from its current intensity.</summary>
        public void Release(Light light, float seconds)
        {
            int i = System.Array.IndexOf(lights, light);
            if (i < 0 || !held[i]) return;
            held[i] = false;
            start[i] = light.intensity;
            age[i] = 0f;
            decay[i] = Mathf.Max(seconds, 0.01f);
        }

        private void Setup(int i, Vector3 position, Color color, float intensity, float range)
        {
            Light light = lights[i];
            light.transform.position = position;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.enabled = true;
            start[i] = intensity;
            age[i] = 0f;
        }

        // A free light, or else the dimmest one that is not held.
        private int Pick()
        {
            int best = -1;
            for (int i = 0; i < lights.Length; i++)
            {
                if (!lights[i].enabled) return i;
                if (held[i]) continue;
                if (best < 0 || lights[i].intensity < lights[best].intensity) best = i;
            }
            return best >= 0 ? best : 0;
        }

        private void Update()
        {
            for (int i = 0; i < lights.Length; i++)
            {
                if (!lights[i].enabled || held[i]) continue;
                age[i] += Time.deltaTime;
                float t = age[i] / decay[i];
                if (t >= 1f) { lights[i].enabled = false; continue; }
                lights[i].intensity = start[i] * (1f - t) * (1f - t);
            }
        }
    }
}
