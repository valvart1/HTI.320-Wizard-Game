using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// The open spell book on the lectern. Its pages show the four gesture glyphs in softly glowing ink;
    /// the glyph of the spell that was just cast flares in the spell's colour.
    /// </summary>
    public class Grimoire : MonoBehaviour
    {
        public static Grimoire Instance { get; private set; }

        public Renderer[] glyphs;       // order: bolt, shield, lightning, levitate
        public Tint ink = new Tint(0x9D, 0xB8, 0xFF, 1.1f);

        private float[] level;
        private Vector4[] flareColor;
        private MaterialPropertyBlock block;
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            Instance = this;
            block = new MaterialPropertyBlock();
            level = new float[glyphs.Length];
            flareColor = new Vector4[glyphs.Length];
        }

        /// <summary>Flares glyph 'index' (see ArenaAssets.SpellGlyph) in an HDR colour. strength 1 = a cast, less = a hint.</summary>
        public void Flare(int index, Vector4 hdrColor, float strength = 1f)
        {
            if (index < 0 || index >= glyphs.Length) return;
            flareColor[index] = hdrColor;
            level[index] = strength;
        }

        private void Update()
        {
            float breathe = 0.75f + 0.25f * Mathf.Sin(Time.time * 1.1f);
            for (int i = 0; i < glyphs.Length; i++)
            {
                level[i] = Mathf.MoveTowards(level[i], 0f, Time.deltaTime / 1.4f);
                float k = level[i] * level[i];
                block.SetVector(ColorId, Vector4.Lerp(ink.Scaled(breathe), flareColor[i] * 2.5f, k));
                glyphs[i].SetPropertyBlock(block);
            }
        }
    }
}
