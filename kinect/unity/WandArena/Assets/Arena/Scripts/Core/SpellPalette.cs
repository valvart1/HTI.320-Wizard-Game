using System;
using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// A colour plus an HDR intensity. Use <see cref="Hdr"/> for shader vectors (linear, values above 1 glow
    /// through the bloom) and <see cref="color"/> for things Unity converts itself (lights, particle and line
    /// vertex colours, UI).
    /// </summary>
    [Serializable]
    public struct Tint
    {
        public Color color;
        public float intensity;

        public Tint(int r, int g, int b, float intensity)
        {
            color = new Color(r / 255f, g / 255f, b / 255f, 1f);
            this.intensity = intensity;
        }

        /// <summary>Linear colour x intensity, for Material/MaterialPropertyBlock.SetVector.</summary>
        public Vector4 Hdr => Scaled(1f);

        public Vector4 Scaled(float scale)
        {
            float k = intensity * scale;
            return new Vector4(ToLinear(color.r) * k, ToLinear(color.g) * k, ToLinear(color.b) * k, 1f);
        }

        // Plain C# (no Unity call), so it is safe in field initializers.
        public static float ToLinear(float c)
        {
            return c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f);
        }
    }

    /// <summary>
    /// Every spell colour in one asset (Assets/Arena/Settings/SpellPalette.asset).
    /// Rule of the scene: warm = fire (candles and the bolt), everything else magical is cold.
    /// </summary>
    [CreateAssetMenu(menuName = "Wand Arena/Spell Palette")]
    public class SpellPalette : ScriptableObject
    {
        [Header("Wand")]
        public Tint charge = new Tint(0xE6, 0xF0, 0xFF, 1f);

        [Header("Bolt (ember gold)")]
        public Tint boltCore = new Tint(0xFF, 0xF4, 0xD6, 8f);
        public Tint boltBody = new Tint(0xFF, 0x8A, 0x2A, 5f);
        public Tint boltEmber = new Tint(0xD3, 0x30, 0x1A, 2f);
        public Tint boltLight = new Tint(0xFF, 0x9A, 0x45, 1f);

        [Header("Shield (azure + gold)")]
        public Tint shield = new Tint(0x2F, 0xA8, 0xFF, 3f);
        public Tint shieldSigil = new Tint(0xFF, 0xD2, 0x7A, 4f);

        [Header("Lightning (white violet)")]
        public Tint lightningCore = new Tint(0xFF, 0xFF, 0xFF, 12f);
        public Tint lightningFringe = new Tint(0xA6, 0x90, 0xFF, 5f);
        public Tint lightningAfter = new Tint(0x5A, 0x3F, 0xD0, 1.5f);

        [Header("Levitate (magenta)")]
        public Tint levitate = new Tint(0xFF, 0x5F, 0xCF, 3.5f);
        public Tint levitateDeep = new Tint(0x9A, 0x5C, 0xFF, 3f);
        public Tint levitateMote = new Tint(0xFF, 0xE9, 0xC2, 2f);

        [Header("Fizzle (ash)")]
        public Tint failAsh = new Tint(0x6B, 0x66, 0x60, 1f);
        public Tint failSpark = new Tint(0xB5, 0x47, 0x1F, 1.2f);
        public Tint failSoot = new Tint(0x15, 0x11, 0x0F, 1f);

        /// <summary>The colour that stands for a spell in the HUD, ribbons and rune flashes.</summary>
        public Tint SpellTint(string spell)
        {
            switch (spell)
            {
                case "bolt": return boltBody;
                case "shield": return shield;
                case "lightning": return lightningFringe;
                case "levitate": return levitate;
                default: return charge;
            }
        }
    }
}
