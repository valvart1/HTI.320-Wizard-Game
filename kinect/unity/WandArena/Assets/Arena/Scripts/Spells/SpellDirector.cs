using System;
using System.Globalization;
using KinectWand;
using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// The one place that listens to the wand (WandInput's events) and tells the effects what happened.
    /// Real Kinect input and fake input (mouse + number keys) arrive through the same events:
    ///   CastStarted            -> ChargeEffect (the tip brightens, the ribbon keeps the stroke)
    ///   SpellCast "bolt"       -> BoltSpell at the aimed target
    ///   SpellCast "shield"     -> ShieldSpell around the player
    ///   SpellCast "lightning"  -> LightningSpell at the aimed target
    ///   SpellCast "levitate"   -> LevitateSpell lifts the aimed target
    ///   CastFailed             -> FizzleEffect
    ///   PlayerChanged          -> RoomReactions (the room rests while nobody plays)
    /// The bridge's confidence (0..1) scales each spell a little (size, light, spark count).
    /// To add a spell: write its effect script, add a field here and a case in OnSpellCast.
    /// </summary>
    public class SpellDirector : MonoBehaviour
    {
        [Header("Scene references")]
        public ArenaAssets assets;
        public RoomReactions room;
        public AimService aim;
        public ChargeEffect charge;
        public GestureRibbon ribbon;
        public SpellGlyphPop glyph;
        public BoltSpell bolt;
        public ShieldSpell shield;
        public LightningSpell lightning;
        public LevitateSpell levitate;
        public FizzleEffect fizzle;

        /// <summary>A spell was cast: (spell, gesture, confidence, target or null). For the HUD and sound.</summary>
        public event Action<string, string, float, ArenaTarget> SpellResolved;

        /// <summary>A cast failed: (reason, closest gesture or "").</summary>
        public event Action<string, string> Fizzled;

        /// <summary>A gesture started.</summary>
        public event Action ChargeStarted;

        private WandInput wand;

        private void Start()
        {
            wand = WandInput.Instance;
            if (wand == null)
            {
                Debug.LogError("[WandArena] No WandInput in the scene.");
                enabled = false;
                return;
            }
            wand.CastStarted += OnCastStarted;
            wand.SpellCast += OnSpellCast;
            wand.CastFailed += OnCastFailed;
            wand.PlayerChanged += OnPlayerChanged;
            OnPlayerChanged(wand.PlayerPresent);
        }

        private void OnDestroy()
        {
            if (wand == null) return;
            wand.CastStarted -= OnCastStarted;
            wand.SpellCast -= OnSpellCast;
            wand.CastFailed -= OnCastFailed;
            wand.PlayerChanged -= OnPlayerChanged;
        }

        private void OnPlayerChanged(bool present)
        {
            if (room != null) room.SetPresent(present);
            if (!present) charge.End();
        }

        private void OnCastStarted()
        {
            charge.Begin();
            ChargeStarted?.Invoke();
        }

        private void OnSpellCast(string spell, string gesture, float confidence)
        {
            charge.End();
            Tint tint = assets.palette.SpellTint(spell);
            float power = Mathf.Lerp(0.85f, 1.15f, Mathf.Clamp01(confidence));
            // Every spell has its own short anticipation, so this also works when cast_start was lost.
            ArenaTarget target = aim.PickForSpell();
            switch (spell)
            {
                case "bolt": bolt.Cast(target, power); break;
                case "shield": shield.Cast(power); target = null; break;      // reads the ribbon's stroke: before EndSuccess
                case "lightning": lightning.Cast(target, power); break;
                case "levitate": levitate.Cast(target, power); break;
                default:
                    Debug.LogWarning("[WandArena] unknown spell '" + spell + "' (gesture " + gesture + ")");
                    ribbon.EndFail(false);
                    return;
            }
            ribbon.EndSuccess(tint);
            glyph.Pop(ArenaAssets.SpellGlyph(spell), tint.Hdr);

            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[WandArena] spell {0} ({1}, {2:0.00}){3}",
                spell, gesture, confidence, target != null ? " target=" + target.id : ""));
            SpellResolved?.Invoke(spell, gesture, confidence, target);
        }

        private void OnCastFailed(string reason, string best)
        {
            charge.End();
            fizzle.Play(reason, best ?? "");
            Debug.Log("[WandArena] fizzle (" + reason + (string.IsNullOrEmpty(best) ? "" : ", closest " + best) + ")");
            Fizzled?.Invoke(reason, best ?? "");
        }
    }
}
