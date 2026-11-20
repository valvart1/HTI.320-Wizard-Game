using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The light of the temple as a whole, in two steps the spells turn up:
    ///  - Lit: the dark hall -> the lantern burns (ambient light and fog; QuestIgniteFx calls RaiseLit)
    ///  - the restored crystal: Restored (ambient and fog), CrystalLight (the crystal's own lamp), Spread (the
    ///    other "restored" lamps and glows of the level come up as a wave outward from the crystal) and Breath
    ///    (all of them pulse together). QuestCrystalFx sets these every frame.
    /// This is the only script that calls QuestLevel.ApplyLighting and the only one that touches the level's
    /// restoredLights and restoredGlows. At the start it switches them off and remembers what the level saved.
    /// </summary>
    public class QuestLighting : MonoBehaviour
    {
        public QuestLevel level;

        /// <summary>0 = the dark hall, 1 = the lantern burns.</summary>
        public float Lit { get; private set; }

        /// <summary>0..1: how far the ambient light and fog have gone toward the restored crystal's.</summary>
        public float Restored { get; set; }

        /// <summary>0..1 and a little above: the crystal's own lamp (restoredLights[0]) as a part of its saved intensity.</summary>
        public float CrystalLight { get; set; }

        /// <summary>0..1: the wave that lights the other restored lamps and the glows, nearest to the crystal first.</summary>
        public float Spread { get; set; }

        /// <summary>Multiplies every restored lamp and glow (the crystal breathes: about 0.9..1.1).</summary>
        public float Breath { get; set; } = 1f;

        private float[] lightFull, lightDistance, glowDistance;
        private Vector4[] glowFull;
        private MaterialPropertyBlock block;
        private float litFrom, litTo, litSeconds, litAge = -1f;
        private float appliedLit = -1f, appliedRestored = -1f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private const float WaveWidth = 0.35f;      // how much of the wave's way a lamp takes to come up

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            Vector3 centre = level.crystalCore.position;

            // The level saved every restored lamp at full intensity and every glow with its full colour.
            Light[] lights = level.restoredLights;
            lightFull = new float[lights.Length];
            lightDistance = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++)
            {
                lightFull[i] = lights[i].intensity;
                lightDistance[i] = Vector3.Distance(lights[i].transform.position, centre);
                // A flicker script would write the intensity every frame; these lamps are ours.
                var flicker = lights[i].GetComponent<FlickerLight>();
                if (flicker != null) flicker.enabled = false;
            }
            Renderer[] glows = level.restoredGlows;
            glowFull = new Vector4[glows.Length];
            glowDistance = new float[glows.Length];
            for (int i = 0; i < glows.Length; i++)
            {
                glowFull[i] = glows[i].sharedMaterial.GetVector(ColorId);
                glowDistance[i] = Vector3.Distance(glows[i].transform.position, centre);
            }
            Normalise(lightDistance, glowDistance);
            Apply();
        }

        /// <summary>The lantern is lit: the hall's ambient light and fog go from dark to lit over 'seconds', fast first.</summary>
        public void RaiseLit(float seconds)
        {
            litFrom = Lit;
            litTo = 1f;
            litSeconds = Mathf.Max(seconds, 0.01f);
            litAge = 0f;
        }

        private void Update()
        {
            if (litAge >= 0f)
            {
                litAge += Time.deltaTime;
                float k = Mathf.Clamp01(litAge / litSeconds);
                Lit = Mathf.Lerp(litFrom, litTo, 1f - (1f - k) * (1f - k) * (1f - k));     // ease out
                if (k >= 1f) litAge = -1f;
            }
            Apply();
        }

        private void Apply()
        {
            if (!Mathf.Approximately(Lit, appliedLit) || !Mathf.Approximately(Restored, appliedRestored))
            {
                level.ApplyLighting(Lit, Restored);
                appliedLit = Lit;
                appliedRestored = Restored;
            }

            Light[] lights = level.restoredLights;
            for (int i = 0; i < lights.Length; i++)
            {
                float amount = (i == 0 ? CrystalLight : Wave(lightDistance[i])) * Breath;
                lights[i].intensity = lightFull[i] * amount;
                if (lights[i].enabled != amount > 0.002f) lights[i].enabled = amount > 0.002f;
            }
            Renderer[] glows = level.restoredGlows;
            for (int i = 0; i < glows.Length; i++)
            {
                float amount = Wave(glowDistance[i]) * Breath;
                // A black additive card still costs its pixels: switch it off instead.
                if (glows[i].enabled != amount > 0.002f) glows[i].enabled = amount > 0.002f;
                if (amount <= 0.002f) continue;
                block.SetVector(ColorId, glowFull[i] * amount);
                glows[i].SetPropertyBlock(block);
            }
        }

        // How far a lamp at 'distance' from the crystal's core (0 = there, 1 = the farthest one) has come up at the current Spread.
        private float Wave(float distance)
        {
            return Mathf.SmoothStep(0f, 1f, (Spread * (1f + WaveWidth) - distance) / WaveWidth);
        }

        // Distances as a part of the farthest one, so the wave reaches everything exactly at Spread = 1.
        private static void Normalise(float[] a, float[] b)
        {
            float farthest = 0.01f;
            foreach (float d in a) farthest = Mathf.Max(farthest, d);
            foreach (float d in b) farthest = Mathf.Max(farthest, d);
            for (int i = 0; i < a.Length; i++) a[i] /= farthest;
            for (int i = 0; i < b.Length; i++) b[i] /= farthest;
        }
    }
}
