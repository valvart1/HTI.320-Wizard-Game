using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// The room's own life: candle and brazier flames, the warm lights, and the Moonwell's rune ring.
    /// It reacts to two things:
    ///  - presence: nobody in front of the sensor = the room rests (flames low, lights dim, shafts faint,
    ///    runes off); when a player steps in, the flames wake as a wave from near to far.
    ///  - spells: other scripts call LeanFlames, DimFlames, FlareFlames, StretchFlames and PulseRunes.
    /// The flames are one mesh with one shader (Arena/Flame), so all of this is a handful of shader globals.
    /// </summary>
    public class RoomReactions : MonoBehaviour
    {
        public static RoomReactions Instance { get; private set; }

        [Header("Scene references")]
        public MoonBeams moonBeams;
        public Renderer moonwellRunes;          // additive rune ring on the Moonwell
        public Renderer[] warmGlows;            // halo cards and wall washes around the candles
        public Transform[] idleSway;            // moved a little while the room rests (camera rig)

        [Header("Look")]
        public Tint runeColor = new Tint(0x9D, 0xB8, 0xFF, 1.6f);
        public float runeBaseLevel = 0.5f;

        /// <summary>0 = resting, 1 = a player is present (smoothed).</summary>
        public float PresenceLevel { get; private set; }

        private bool present;
        private float ignite;            // start-of-show wave, 0 -> 1.25
        private bool igniteRunning;
        private float wake;              // presence wave, 0 -> 1.25
        private float dim = 1f, dimTarget = 1f, dimRecover = 1f;
        private float stretch = 1f, stretchTarget = 1f;
        private Vector3 leanPoint;
        private float lean, leanTarget;
        private Vector4 runePulseColor;
        private float runePulse, runeBoost, runeBoostTarget, runeMute;
        private MaterialPropertyBlock block;
        private Vector4[] glowBase;

        private static readonly int Ignite = Shader.PropertyToID("_ArenaFlameIgnite");
        private static readonly int Wake = Shader.PropertyToID("_ArenaFlameWake");
        private static readonly int Dim = Shader.PropertyToID("_ArenaFlameDim");
        private static readonly int Stretch = Shader.PropertyToID("_ArenaFlameStretch");
        private static readonly int Lean = Shader.PropertyToID("_ArenaFlameLean");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            Instance = this;
            block = new MaterialPropertyBlock();
            glowBase = new Vector4[warmGlows.Length];
            for (int i = 0; i < warmGlows.Length; i++) glowBase[i] = warmGlows[i].sharedMaterial.GetVector(ColorId);
            Apply(0f);
        }

        /// <summary>Starts the first ignite wave (ArenaBootstrap calls it when the picture fades in).</summary>
        public void IgniteAll()
        {
            igniteRunning = true;
        }

        public void SetPresent(bool value)
        {
            present = value;
        }

        // ---------------------------------------------------------------- spell reactions

        /// <summary>Flames lean toward a world point (the wand tip while a spell charges). Call every frame; it relaxes by itself.</summary>
        public void LeanFlames(Vector3 point, float metres)
        {
            leanPoint = point;
            leanTarget = metres;
        }

        /// <summary>Flames and warm lights drop to 'level' (0..1) and recover over 'recoverSeconds'.</summary>
        public void DimFlames(float level, float recoverSeconds)
        {
            dimTarget = Mathf.Min(dimTarget, level);
            dimRecover = Mathf.Max(0.05f, recoverSeconds);
        }

        /// <summary>Flames flare up briefly (factor above 1).</summary>
        public void FlareFlames(float factor)
        {
            dim = Mathf.Max(dim, factor);
        }

        /// <summary>Flames stretch upward (factor above 1) for a moment; call every frame to hold.</summary>
        public void StretchFlames(float factor)
        {
            stretchTarget = factor;
        }

        /// <summary>The Moonwell runes take this colour (linear HDR) and fade back over about 1.5 s.</summary>
        public void PulseRunes(Vector4 hdrColor)
        {
            runePulseColor = hdrColor;
            runePulse = 1f;
        }

        /// <summary>Extra rune brightness while a spell charges (0..1). Call every frame; it relaxes by itself.</summary>
        public void BoostRunes(float amount)
        {
            runeBoostTarget = amount;
        }

        /// <summary>Runes go dark for about a second (a fizzled spell).</summary>
        public void MuteRunes()
        {
            runeMute = 1f;
        }

        // ---------------------------------------------------------------- update

        private void Update()
        {
            Apply(Time.deltaTime);
        }

        private void Apply(float dt)
        {
            if (igniteRunning) ignite = Mathf.MoveTowards(ignite, 1.25f, dt / 1.2f * 1.25f);
            wake = Mathf.MoveTowards(wake, present && ignite > 0.3f ? 1.25f : 0f, dt / (present ? 1.2f : 1.8f) * 1.25f);
            PresenceLevel = Mathf.MoveTowards(PresenceLevel, present ? 1f : 0f, dt / 1.5f);

            // Spell dimming: drop fast, recover slowly; flares decay back to 1.
            if (dimTarget < 1f)
            {
                dim = Mathf.MoveTowards(dim, dimTarget, dt * 8f);
                if (Mathf.Approximately(dim, dimTarget)) dimTarget = 1f;
            }
            else dim = Mathf.MoveTowards(dim, 1f, dt / dimRecover);
            stretch = Mathf.Lerp(stretch, stretchTarget, 1f - Mathf.Exp(-dt * 6f));
            stretchTarget = Mathf.MoveTowards(stretchTarget, 1f, dt * 2f);
            lean = Mathf.Lerp(lean, leanTarget, 1f - Mathf.Exp(-dt * 8f));
            leanTarget = Mathf.MoveTowards(leanTarget, 0f, dt * 0.5f);

            Shader.SetGlobalFloat(Ignite, ignite);
            Shader.SetGlobalFloat(Wake, wake);
            Shader.SetGlobalFloat(Dim, dim);
            Shader.SetGlobalFloat(Stretch, stretch);
            Shader.SetGlobalVector(Lean, new Vector4(leanPoint.x, leanPoint.y, leanPoint.z, lean));

            // Warm lights and their glow cards follow the flames.
            float lit = Mathf.Clamp01(ignite / 1.25f);
            float warm = lit * Mathf.Lerp(0.3f, 1f, PresenceLevel);
            FlickerLight.Master = warm;
            FlickerLight.SpellDim = Mathf.Min(dim, 1.3f);
            for (int i = 0; i < warmGlows.Length; i++)
            {
                block.SetVector(ColorId, glowBase[i] * (warm * Mathf.Min(dim, 1.3f)));
                warmGlows[i].SetPropertyBlock(block);
            }
            if (moonBeams != null) moonBeams.Presence = Mathf.Lerp(0.6f, 1f, PresenceLevel);

            // Moonwell runes: a base glow while someone plays, plus spell pulses.
            runePulse = Mathf.MoveTowards(runePulse, 0f, dt / 1.5f);
            runeBoost = Mathf.Lerp(runeBoost, runeBoostTarget, 1f - Mathf.Exp(-dt * 6f));
            runeBoostTarget = Mathf.MoveTowards(runeBoostTarget, 0f, dt * 2f);
            runeMute = Mathf.MoveTowards(runeMute, 0f, dt);
            if (moonwellRunes != null)
            {
                float level = runeBaseLevel * PresenceLevel * (1f + 1.5f * runeBoost) * (1f - Mathf.Clamp01(runeMute * 1.5f));
                level *= 0.9f + 0.1f * Mathf.Sin(Time.time * 1.3f);
                Vector4 color = runeColor.Scaled(level) + runePulseColor * (runePulse * runePulse);
                block.SetVector(ColorId, color);
                moonwellRunes.SetPropertyBlock(block);
            }

            // A slow sway of the camera rig while the room rests.
            if (idleSway != null)
            {
                float rest = 1f - PresenceLevel;
                float a = Time.time * (Mathf.PI * 2f / 8f);
                foreach (Transform t in idleSway)
                    t.localRotation = Quaternion.Euler(Mathf.Sin(a * 0.7f) * 0.25f * rest, Mathf.Sin(a) * 0.4f * rest, 0f);
            }
        }
    }
}
