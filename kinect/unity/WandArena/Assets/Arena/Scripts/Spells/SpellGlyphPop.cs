using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// The spell's glyph popping out of the wand tip when a gesture is recognized: it snaps open
    /// (0 -> 1.3 -> 1 in 0.12 s), rises a little and burns away. This replaces big on-screen text.
    /// </summary>
    [DefaultExecutionOrder(82)]
    public class SpellGlyphPop : MonoBehaviour, IPrewarm
    {
        public WandRig rig;
        public Renderer glyph;          // quad with the rune atlas material
        public Transform viewCamera;
        public float size = 0.11f;
        public float life = 0.55f;

        private MaterialPropertyBlock block;
        private float age = 10f;
        private Vector4 color;
        private float brightness;
        private Vector3 offset;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int MainTexSt = Shader.PropertyToID("_MainTex_ST");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            glyph.enabled = false;
        }

        /// <summary>Shows atlas cell 'cell' in an HDR colour. brightness below 1 = a faint hint (failed cast).</summary>
        public void Pop(int cell, Vector4 hdrColor, float brightness = 1f)
        {
            if (cell < 0) return;
            age = 0f;
            color = hdrColor;
            this.brightness = brightness;
            offset = Vector3.zero;
            block.SetVector(MainTexSt, ArenaAssets.RuneCell(cell));
            glyph.enabled = true;
        }

        private void LateUpdate()
        {
            if (!glyph.enabled) return;
            age += Time.unscaledDeltaTime;
            if (age >= life) { glyph.enabled = false; return; }

            float scale;
            if (age < 0.08f) scale = Mathf.Lerp(0f, 1.3f, age / 0.08f);
            else if (age < 0.12f) scale = Mathf.Lerp(1.3f, 1f, (age - 0.08f) / 0.04f);
            else scale = 1f + (age - 0.12f) * 0.5f;
            float alpha = age < 0.22f ? 1f : 1f - (age - 0.22f) / (life - 0.22f);
            // A quick shimmer while it burns away.
            alpha *= 0.85f + 0.15f * Mathf.Sin(age * 90f);

            offset += viewCamera.up * (0.12f * Time.unscaledDeltaTime);
            Vector3 position = rig.TipPosition + viewCamera.up * 0.1f - viewCamera.right * 0.05f + offset;
            glyph.transform.SetPositionAndRotation(position, viewCamera.rotation);
            glyph.transform.localScale = Vector3.one * (size * scale);
            block.SetVector(ColorId, color * (alpha * brightness));
            glyph.SetPropertyBlock(block);
        }

        public void PrewarmBegin() { Pop(0, new Vector4(0.01f, 0.01f, 0.01f, 1f)); }
        public void PrewarmEnd() { }
    }
}
