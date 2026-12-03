using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// BOLT (gesture: thrust). Three beats:
    ///  - anticipation (0.1 s): the tip blinks dark, a four-point star snaps open, the wand recoils
    ///  - flight: a BoltProjectile carries a warm light across the nave
    ///  - impact and aftermath: hit-stop, flash, fire puffs, sparks, shock rings, debris, the target rocks
    ///    back; then a glowing scorch that cools, rising embers and smoke lit by the moonbeam
    /// </summary>
    public class BoltSpell : MonoBehaviour, IPrewarm
    {
        public WandRig rig;
        public WandTip tip;
        public BoltProjectile[] projectiles;        // a small pool (two are plenty)
        public float anticipation = 0.1f;
        public float speed = 22f;

        private ArenaTarget pendingTarget;
        private float pendingPower;
        private float releaseAt = -1f;
        // Aftermath smoke is spread over a moment instead of one burst.
        private Vector3 smokeAt;
        private int smokeLeft;
        private float smokeTimer;

        public void Cast(ArenaTarget target, float power)
        {
            pendingTarget = target;
            pendingPower = power;
            releaseAt = Time.time + anticipation;

            FxLibrary fx = FxLibrary.Instance;
            tip.Blink(0.045f);
            tip.Tint(fx.Palette.boltBody.Hdr, 1f);
            rig.Recoil(0.06f);
            fx.Star(rig.TipPosition, fx.Palette.boltCore.Scaled(0.5f), 0.05f, 0.3f, 0.16f, 300f);
        }

        private void Update()
        {
            if (releaseAt >= 0f && Time.time >= releaseAt)
            {
                releaseAt = -1f;
                Release();
            }

            if (smokeLeft > 0)
            {
                smokeTimer -= Time.deltaTime;
                if (smokeTimer <= 0f)
                {
                    smokeTimer = 0.12f;
                    smokeLeft--;
                    FxLibrary.Instance.Smoke(smokeAt + Vector3.up * 0.3f, 0.3f, 1, 1.0f, 3.2f, 0.6f);
                }
            }
        }

        private void Release()
        {
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            Vector3 origin = rig.TipPosition;
            Vector3 direction = rig.TipDirection;
            Vector3 toTarget = (pendingTarget.AimPoint - origin).normalized;
            // Leave along the wand, but never backwards or wildly off target.
            Vector3 start = Vector3.Slerp(toTarget, direction, 0.6f).normalized;

            // Muzzle: star, ring, sparks, a short flash of light, a small upward kick of the view.
            fx.Star(origin, palette.boltCore.Scaled(0.7f), 0.2f, 0.55f, 0.18f, -200f);
            fx.AirRing(origin + start * 0.1f, palette.boltBody.Scaled(0.5f), 0.03f, 0.22f, 0.2f);
            fx.Sparks(origin, start, 35f, Mathf.RoundToInt(24 * pendingPower), palette.boltBody.color, 2f, 6f, 0.01f, 0.4f);   // small: next to the camera
            fx.lights.Flash(origin + start * 0.4f, palette.boltLight.color, 6f, 5f, 0.15f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.KickPitch(0.6f);
            ArenaAudio.Play(Sfx.BoltCast, origin);
            ArenaAudio.Play(Sfx.BoltFly, origin + start * 3f, 0.8f);
            ShieldSpell shield = ShieldSpell.Instance;
            if (shield != null) shield.RippleAlong(origin, start);

            // The oldest free projectile takes it.
            BoltProjectile projectile = projectiles[0];
            foreach (BoltProjectile candidate in projectiles)
            {
                if (!candidate.Flying) { projectile = candidate; break; }
                if (candidate.LaunchTime < projectile.LaunchTime) projectile = candidate;
            }
            projectile.Launch(this, origin, start, pendingTarget, speed, pendingPower);
        }

        /// <summary>Called by the projectile when it arrives.</summary>
        public void Impact(BoltProjectile bolt)
        {
            FxLibrary fx = FxLibrary.Instance;
            SpellPalette palette = fx.Palette;
            ArenaTarget target = bolt.Target;
            Vector3 at = bolt.transform.position;
            Vector3 direction = bolt.Direction;
            float power = bolt.Power;
            Vector3 feet = new Vector3(at.x, 0f, at.z);
            Vector3 back = (-direction + Vector3.up * 0.5f).normalized;

            HitStop.Freeze(0.06f);
            ArenaAudio.Play(Sfx.BoltImpact, at);
            // The flash and the star run on unscaled time: they are what the frozen frame shows.
            fx.Glow(at, palette.boltCore.Scaled(0.5f), 2.2f * power, 3.4f * power, 0.1f, true);
            fx.Streak(at, palette.boltCore.Scaled(0.6f), 3f, 8f * power, 0.24f, true);
            fx.Star(at, palette.boltCore.Scaled(0.7f), 1.5f, 4.5f * power, 0.26f, 120f, true);
            fx.Glow(at, palette.boltBody.Scaled(0.3f), 1.0f, 3.2f * power, 0.4f);        // the fire ball's soft outer glow
            fx.Fire(at, 0.3f, 10, palette.boltBody.color, 2.8f, 1.8f * power, 0.45f);
            fx.Fire(at, 0.1f, 3, palette.boltCore.color, 0.8f, 1.1f * power, 0.3f);        // a white-hot heart
            fx.Sparks(at, back, 80f, Mathf.RoundToInt(55 * power), palette.boltBody.color, 3f, 10f, 0.045f, 0.9f);
            fx.FloorRing(feet, palette.boltBody.Scaled(0.5f), 0.3f, 3.2f, 0.4f);
            fx.AirRing(at, palette.boltCore.Scaled(0.25f), 0.2f, 1.6f, 0.22f);
            fx.Debris(at, back, 55f, 10, target.debrisColor, 2f, 5.5f, 0.07f, 1.8f);
            fx.lights.Flash(at - direction * 0.5f + Vector3.up * 0.3f, palette.boltLight.color, 26f * power, 12f, 0.45f);

            target.Hit(direction, power);
            target.FlashOverlay(palette.boltBody.Hdr, 1.6f, 0.08f, 2.2f, 0.45f);
            if (FloorPulse.Instance != null) FloorPulse.Instance.Pulse(feet, palette.boltBody, "bolt");
            RoomReactions room = RoomReactions.Instance;
            if (room != null) room.FlareFlames(1.25f);

            // Closer hits shake more.
            float distance = Vector3.Distance(at, rig.viewCamera.position);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.4f * power * Mathf.Clamp(7f / distance, 0.5f, 1.2f));
            if (PostPulse.Instance != null) PostPulse.Instance.Pulse(PostBeat.BoltImpact, 0.01f, 0.06f, 0.12f);

            // Aftermath: a scorch on the floor in front of the target, embers, smoke, a wisp from the wand tip.
            // In front of the target (toward the caster), large enough to read at a grazing angle.
            if (ScorchPool.Instance != null) ScorchPool.Instance.Crack(feet - new Vector3(direction.x, 0f, direction.z).normalized * 0.9f, 2.6f, 5f);
            fx.Embers(at, 0.3f, 12, palette.boltEmber.color, 0.8f, 0.035f, 2.2f);
            smokeAt = at;
            smokeLeft = 10;
            smokeTimer = 0.08f;
            fx.Smoke(rig.TipPosition, 0.01f, 2, 0.09f, 1.2f, 0.25f);
        }

        public void PrewarmBegin()
        {
            // The projectile's trail and cards draw once, hidden behind the start fade.
            foreach (BoltProjectile projectile in projectiles)
            {
                projectile.head.enabled = true;
                projectile.flare.enabled = true;
                projectile.trail.emitting = true;
            }
        }

        public void PrewarmEnd()
        {
            foreach (BoltProjectile projectile in projectiles)
            {
                if (projectile.Flying) continue;
                projectile.head.enabled = false;
                projectile.flare.enabled = false;
                projectile.trail.emitting = false;
                projectile.trail.Clear();
            }
        }
    }
}
