using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// Scorch marks on the floor: a few quads that exist from the start and are reused. A mark appears
    /// glowing hot, cools within a few seconds, stays as soot for a while and then fades away.
    /// </summary>
    public class ScorchPool : MonoBehaviour
    {
        public static ScorchPool Instance { get; private set; }

        public Renderer[] cracks;       // bolt impacts (Arena/Scorch with T_Scorch)
        public Renderer[] ferns;        // lightning strikes (T_Lichtenberg)
        public float coolSeconds = 4f;
        public float sootSeconds = 20f;
        public float fadeSeconds = 3f;

        private float[] crackAge, fernAge, crackHeat, fernHeat;
        private int nextCrack, nextFern;
        private MaterialPropertyBlock block;

        private static readonly int Heat = Shader.PropertyToID("_Heat");
        private static readonly int Fade = Shader.PropertyToID("_Fade");

        private void Awake()
        {
            Instance = this;
            block = new MaterialPropertyBlock();
            crackAge = new float[cracks.Length];
            fernAge = new float[ferns.Length];
            crackHeat = new float[cracks.Length];
            fernHeat = new float[ferns.Length];
            foreach (Renderer r in cracks) r.enabled = false;
            foreach (Renderer r in ferns) r.enabled = false;
        }

        /// <summary>A cracked scorch (bolt). size = edge length of the mark in metres.</summary>
        public void Crack(Vector3 position, float size, float heat)
        {
            Place(cracks, crackAge, crackHeat, ref nextCrack, position, size, heat);
        }

        /// <summary>A branching Lichtenberg scorch (lightning).</summary>
        public void Fern(Vector3 position, float size, float heat)
        {
            Place(ferns, fernAge, fernHeat, ref nextFern, position, size, heat);
        }

        private static void Place(Renderer[] pool, float[] age, float[] heats, ref int next, Vector3 position, float size, float heat)
        {
            int i = next;
            next = (next + 1) % pool.Length;
            Transform t = pool[i].transform;
            // Each mark a hair higher than the one before, so overlapping marks do not flicker.
            t.position = new Vector3(position.x, 0.017f + 0.001f * i, position.z);
            t.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            t.localScale = new Vector3(size, 1f, size);
            age[i] = 0f;
            heats[i] = heat;
            pool[i].enabled = true;
        }

        private void Update()
        {
            Tick(cracks, crackAge, crackHeat);
            Tick(ferns, fernAge, fernHeat);
        }

        private void Tick(Renderer[] pool, float[] age, float[] heats)
        {
            for (int i = 0; i < pool.Length; i++)
            {
                if (!pool[i].enabled) continue;
                age[i] += Time.deltaTime;
                float fade = 1f - Mathf.Clamp01((age[i] - sootSeconds) / fadeSeconds);
                if (fade <= 0f) { pool[i].enabled = false; continue; }
                block.SetFloat(Heat, heats[i] * Mathf.Exp(-age[i] * 3f / coolSeconds));
                block.SetFloat(Fade, fade * Mathf.Clamp01(age[i] * 12f + 0.3f));
                pool[i].SetPropertyBlock(block);
            }
        }
    }
}
