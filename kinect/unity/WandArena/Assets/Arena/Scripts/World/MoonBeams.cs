using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// Owns the moonlight: the directional light with the window cookie, and the shader globals that make
    /// the light shafts, dust and smoke agree with it (see ArenaCommon.hlsl). It also carries the two
    /// things that change the moonlight at runtime: the presence level (shafts dim while nobody plays) and
    /// the lightning flash (moon, shafts and window glass flare together).
    /// </summary>
    public class MoonBeams : MonoBehaviour
    {
        public static MoonBeams Instance { get; private set; }

        [Header("Scene references")]
        public Light moon;
        public ArenaAssets assets;

        [Header("Geometry (must match ArenaTextureGen)")]
        public Vector4 windowRect = new Vector4(-4.5f, 1.5f, 1f / 9f, 1f / 9f);   // x0, y0, 1/width, 1/height
        public float wallZ = 20f;

        [Header("Look")]
        public float moonIntensity = 2.2f;
        public Color moonColor = new Color(0.616f, 0.722f, 1f);
        [Tooltip("How strongly beam-lit smoke and dust pick up the moon colour.")]
        public float particleLight = 1.2f;
        public Color particleAmbient = new Color(0.10f, 0.13f, 0.2f);

        /// <summary>Shaft and dust brightness: 1 while a player is present, lower when the room rests.</summary>
        public float Presence { get; set; } = 1f;

        /// <summary>0 at rest, 1 on a lit frame of a lightning strike. Set every frame by LightningSpell.</summary>
        public float Flash { get; set; }

        /// <summary>
        /// Colours the moonlight (floor pools, rims, shafts) toward 'color' by 'amount' (0..1) while called
        /// every frame; it relaxes by itself. LevitateSpell turns the moon rose with it.
        /// </summary>
        public void Tint(Color color, float amount)
        {
            tintColor = color;
            tintTarget = amount;
        }

        private Color tintColor = Color.white;
        private float tint, tintTarget;

        /// <summary>Unit vector from the scene toward the moon.</summary>
        public Vector3 TowardMoon => -moon.transform.forward;

        private static readonly int WindowTex = Shader.PropertyToID("_ArenaWindowTex");
        private static readonly int NoiseTex = Shader.PropertyToID("_ArenaNoiseTex");
        private static readonly int WindowRect = Shader.PropertyToID("_ArenaWindowRect");
        private static readonly int MoonDir = Shader.PropertyToID("_ArenaMoonDir");
        private static readonly int MoonColor = Shader.PropertyToID("_ArenaMoonColor");
        private static readonly int Ambient = Shader.PropertyToID("_ArenaAmbient");
        private static readonly int ShaftBoost = Shader.PropertyToID("_ArenaShaftBoost");
        private static readonly int FlashId = Shader.PropertyToID("_ArenaFlash");
        private static readonly int WindowBoost = Shader.PropertyToID("_ArenaWindowBoost");
        private static readonly int ShaftTint = Shader.PropertyToID("_ArenaShaftTint");

        private void Awake()
        {
            Instance = this;
        }

        private void OnEnable()
        {
            Shader.SetGlobalTexture(WindowTex, assets.windowGlass);
            Shader.SetGlobalTexture(NoiseTex, assets.noise);
            Shader.SetGlobalVector(WindowRect, windowRect);
            Apply();
        }

        private void LateUpdate()
        {
            tint = Mathf.MoveTowards(tint, tintTarget, Time.unscaledDeltaTime * 2.5f);
            tintTarget = 0f;        // must be asked for again next frame
            Apply();
        }

        private void Apply()
        {
            Vector3 toward = TowardMoon;
            Shader.SetGlobalVector(MoonDir, new Vector4(toward.x, toward.y, toward.z, wallZ));

            float flash = Mathf.Clamp01(Flash);
            // On a lit frame the moon is several times brighter and nearly white: crisp shadows in the pools.
            moon.intensity = moonIntensity * (1f + 3f * flash);
            Color tinted = Color.Lerp(moonColor, tintColor, tint);
            moon.color = Color.Lerp(tinted, Color.white, 0.8f * flash);
            // The shafts have their own colour: push it the same way (kept as bright as before).
            Color shaft = Color.Lerp(Color.white, tintColor.linear * 1.6f, tint);
            Shader.SetGlobalVector(ShaftTint, new Vector4(shaft.r, shaft.g, shaft.b, 1f));

            Color linear = moon.color.linear * (moonIntensity * particleLight * (1f + 2f * flash));
            Shader.SetGlobalVector(MoonColor, new Vector4(linear.r, linear.g, linear.b, 1f));
            Color ambient = particleAmbient.linear;
            Shader.SetGlobalVector(Ambient, new Vector4(ambient.r, ambient.g, ambient.b, 1f));
            Shader.SetGlobalFloat(ShaftBoost, Presence * (1f + 2f * flash));
            Shader.SetGlobalFloat(FlashId, 0.8f * flash);
            Shader.SetGlobalFloat(WindowBoost, 1f + 1.5f * flash);
        }
    }
}
