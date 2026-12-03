using System.Collections.Generic;
using System.Globalization;
using KinectWand;
using UnityEngine;

namespace WandDemo
{
    /// <summary>
    /// Listens to WandInput's events and plays the spell effects. This is the part of the demo that shows
    /// how a game uses the wand: subscribe to CastStarted / SpellCast / CastFailed, aim with GetScreenRay,
    /// place things at the wand tip with GetWorldTip.
    /// </summary>
    public class DemoSpells : MonoBehaviour
    {
        public static readonly Color BoltColor = new Color(1f, 0.55f, 0.15f);
        public static readonly Color ShieldColor = new Color(0.3f, 0.8f, 1f);
        public static readonly Color LightningColor = new Color(0.55f, 0.7f, 1f);
        public static readonly Color LevitateColor = new Color(0.75f, 0.4f, 1f);
        public static readonly Color FailColor = new Color(0.62f, 0.62f, 0.62f);

        private WandInput wand;
        private Camera cam;
        private List<DemoTarget> targets;
        private DemoHud hud;
        private TipGlow tipGlow;

        // Lightning lights up the whole sky for a moment.
        private Color baseBackground;
        private Color baseFog;
        private Color baseAmbient;
        private float skyFlash;

        public void Init(WandInput wandInput, Transform playerAnchor, Camera mainCamera, List<DemoTarget> allTargets, DemoHud demoHud)
        {
            wand = wandInput;
            cam = mainCamera;
            targets = allTargets;
            hud = demoHud;
            baseBackground = cam.backgroundColor;
            baseFog = RenderSettings.fogColor;
            baseAmbient = RenderSettings.ambientLight;

            tipGlow = new GameObject("Wand tip glow").AddComponent<TipGlow>();
            tipGlow.Init(wand, playerAnchor);

            wand.CastStarted += OnCastStarted;
            wand.SpellCast += OnSpellCast;
            wand.CastFailed += OnCastFailed;
        }

        private void OnDestroy()
        {
            if (wand == null) return;
            wand.CastStarted -= OnCastStarted;
            wand.SpellCast -= OnSpellCast;
            wand.CastFailed -= OnCastFailed;
        }

        // ------------------------------------------------------------------ WandInput events

        private void OnCastStarted()
        {
            tipGlow.StartCharging();
        }

        private void OnSpellCast(string spell, string gesture, float confidence)
        {
            Debug.Log("[WandDemo] Spell: " + spell + " (gesture " + gesture + ", confidence " +
                      confidence.ToString("0.00", CultureInfo.InvariantCulture) + ")");
            Color color = ColorOf(spell);
            tipGlow.Release(color);
            hud.ShowSpell(spell, gesture, confidence, color);

            switch (spell)
            {
                case "bolt": CastBolt(color); break;
                case "shield": CastShield(color); break;
                case "lightning": CastLightning(color); break;
                case "levitate": CastLevitate(color); break;
                default: DemoFx.Burst(tipGlow.TipPosition, color, 30, 1.5f, 0.1f, 0.5f); break; // a newer bridge's spell
            }
        }

        private void OnCastFailed(string reason, string best)
        {
            Debug.Log("[WandDemo] Cast failed: " + reason + (string.IsNullOrEmpty(best) ? "" : " (closest: " + best + ")"));
            tipGlow.Fizzle();
            hud.ShowFail(reason, best);
            Vector3 tip = tipGlow.TipPosition;
            DemoFx.Burst(tip, new Color(0.55f, 0.55f, 0.55f, 0.85f), 28, 0.9f, 0.22f, 1.1f, gravity: -0.08f, smoke: true);
            DemoFx.Burst(tip, new Color(0.7f, 0.65f, 0.55f), 12, 1.2f, 0.04f, 0.6f, gravity: 1f); // a few dying sparks
        }

        // ------------------------------------------------------------------ the spells

        private void CastBolt(Color color)
        {
            Ray ray = wand.GetScreenRay(cam);
            DemoTarget target = FindTarget(ray, 12f, false);  // a little aim assist
            if (target != null)
            {
                BoltProjectile.Launch(tipGlow.TipPosition, target.AimPoint, target, true, color);
            }
            else if (Physics.Raycast(ray, out RaycastHit hit, 40f))
            {
                BoltProjectile.Launch(tipGlow.TipPosition, hit.point, hit.collider.GetComponentInParent<DemoTarget>(), true, color);
            }
            else
            {
                BoltProjectile.Launch(tipGlow.TipPosition, ray.GetPoint(25f), null, false, color);
            }
        }

        private void CastShield(Color color)
        {
            // Centered a little below and in front of the eyes, so the bubble surrounds the player.
            Vector3 center = cam.transform.position + new Vector3(0f, -0.2f, 0.1f);
            ShieldBubble.Create(center, 1.3f, color);
            FadingLight.Spawn(center + Vector3.forward * 1.2f, color, 2.5f, 5f, 1.5f);
        }

        private void CastLightning(Color color)
        {
            Ray ray = wand.GetScreenRay(cam);
            DemoTarget target = FindTarget(ray, 180f, false); // always strikes the target closest to the pointer
            Vector3 point;
            if (target != null) point = target.AimPoint;
            else if (Physics.Raycast(ray, out RaycastHit hit, 40f)) point = hit.point;
            else point = ray.GetPoint(6f);

            LightningStrike.Create(tipGlow.TipPosition, point, color);
            if (target != null) target.Shock(color);
            skyFlash = 1f;
        }

        private void CastLevitate(Color color)
        {
            Ray ray = wand.GetScreenRay(cam);
            DemoTarget target = FindTarget(ray, 180f, true);
            if (target != null && target.Levitate(color)) return;
            DemoFx.Burst(tipGlow.TipPosition, color, 30, 1.5f, 0.1f, 0.6f, gravity: -0.3f); // nothing to lift
        }

        /// <summary>The target closest (by angle) to the ray, within maxAngle degrees; null if none.</summary>
        private DemoTarget FindTarget(Ray ray, float maxAngle, bool skipLevitating)
        {
            DemoTarget best = null;
            float bestAngle = maxAngle;
            foreach (DemoTarget target in targets)
            {
                if (target == null || (skipLevitating && target.IsLevitating)) continue;
                float angle = Vector3.Angle(ray.direction, target.AimPoint - ray.origin);
                if (angle < bestAngle)
                {
                    bestAngle = angle;
                    best = target;
                }
            }
            return best;
        }

        public static Color ColorOf(string spell)
        {
            switch (spell)
            {
                case "bolt": return BoltColor;
                case "shield": return ShieldColor;
                case "lightning": return LightningColor;
                case "levitate": return LevitateColor;
                default: return Color.white;
            }
        }

        // ------------------------------------------------------------------ sky flash

        private void Update()
        {
            if (skyFlash <= 0f) return;
            skyFlash = Mathf.MoveTowards(skyFlash, 0f, Time.deltaTime * 2.5f);
            float k = skyFlash * skyFlash * (0.7f + 0.3f * Random.value);
            var flashColor = new Color(0.45f, 0.5f, 0.75f);
            cam.backgroundColor = Color.Lerp(baseBackground, flashColor, k);
            RenderSettings.fogColor = Color.Lerp(baseFog, flashColor, k);
            RenderSettings.ambientLight = Color.Lerp(baseAmbient, new Color(0.6f, 0.65f, 0.9f), k);
        }
    }
}
