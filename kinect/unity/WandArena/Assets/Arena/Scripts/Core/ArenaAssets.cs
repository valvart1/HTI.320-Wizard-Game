using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// The textures and materials that scripts need at runtime (Assets/Arena/Settings/ArenaAssets.asset,
    /// filled by ArenaMaterialGen). Scripts reference this asset instead of calling Shader.Find or
    /// Resources.Load, so the build contains exactly what is used and nothing turns magenta.
    /// </summary>
    public class ArenaAssets : ScriptableObject
    {
        [Header("Palette")]
        public SpellPalette palette;

        [Header("Effect sprites (shape in the alpha channel)")]
        public Texture2D glow;
        public Texture2D star;
        public Texture2D streak;
        public Texture2D ring;
        public Texture2D shard;
        public Texture2D runeAtlas;     // 4x4; cells 0..3 = bolt, shield, lightning, levitate
        public Texture2D runeRingA;     // full magic circle
        public Texture2D runeRingB;     // band of runes

        [Header("Shared textures")]
        public Texture2D windowGlass;
        public Texture2D noise;

        [Header("Card materials (Arena/FX/Additive; texture and colour come per card)")]
        public Material cardMaterial;       // fades softly into geometry
        public Material cardFlatMaterial;   // no depth fade: for cards lying on the floor or a wall

        [Header("Meshes")]
        public Mesh quad;
        public Mesh floorQuad;

        /// <summary>Scale/offset (_MainTex_ST) that selects one cell of the 4x4 rune atlas.</summary>
        public static Vector4 RuneCell(int index)
        {
            return new Vector4(0.25f, 0.25f, (index % 4) * 0.25f, (index / 4) * 0.25f);
        }

        /// <summary>Atlas cell of a spell's glyph (-1 if the name is not a spell).</summary>
        public static int SpellGlyph(string spell)
        {
            switch (spell)
            {
                case "bolt": case "thrust": return 0;
                case "shield": case "circle": return 1;
                case "lightning": case "zigzag": return 2;
                case "levitate": case "swipe_up": return 3;
                default: return -1;
            }
        }
    }
}
