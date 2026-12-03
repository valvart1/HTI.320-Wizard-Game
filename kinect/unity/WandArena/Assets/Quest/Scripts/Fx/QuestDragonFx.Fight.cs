using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The long fight's effects (phase 3). Like the rest of QuestDragonFx it plays on QuestDragon's events and state and
    /// decides nothing:
    ///   the fire slash (Swipe)   the wind-up: fire licks run along the raised wing's arm and its hand glows white-hot
    ///                            (with the wand's Shield flash and the cue's sound, the colour cue of a slash); the
    ///                            slash: a crescent of flame (two ribbons, the breath's flame and core, bent into an arc
    ///                            across its way and tilted with the wing) flies from the wing hand to the ward, growing,
    ///                            shedding sparks, its own light; thrown back by the Shield it turns silver-white and
    ///                            flies back to the chest: on the armour it splashes off in violet and silver sparks with
    ///                            a clang, in the rage it bursts on its chest in fire. Unanswered it bursts on the ward
    ///                            (QuestDragonFx.OnWardHit: the gold crackle, the thud, a splash of flame round the edge).
    ///   a dive's rake            the ward's crackle and three gold claw streaks across the ward.
    ///   the wounds               its torn wing trails smoke and embers (QuestDragon.WingWound), the bared furnace heart
    ///                            sheds embers once plates are gone, its jaws smoke when it is badly hurt (health under
    ///                            0.45), its fissures flicker under 0.3.
    ///   the knockback            the ward breaks (WardChanged(0)): a white-gold flash, the crackle held 0.9 s, a burst
    ///                            ring, the view thrown back (trauma 1, a kick of the pitch and the field of view), a deep
    ///                            boom and the ward's thud and shatter; the ward whole again (WardChanged from 0): a
    ///                            silver ring and a chime.
    ///   the plates               shatter one group per plate step (QuestDragonFx.Boss.cs), and are mended in a violet
    ///                            flash when the armour phase starts again.
    /// Its two ribbons are copies of the breath's, made once at Start (nothing is allocated while playing).
    /// </summary>
    public partial class QuestDragonFx
    {
        [Header("The long fight (phase 3; QuestDragonFx.Fight.cs)")]
        [Tooltip("The fire slash: the crescent's width across at its launch and at the ward (metres), and the flame's thickness.")]
        public float slashSizeStart = 1.8f, slashSizeEnd = 2.6f, slashWidth = 0.6f;
        public Color slashColor = new Color(1f, 0.6f, 0.22f);
        [Tooltip("The knockback: how long the ward's crackle holds when it breaks.")]
        public float knockbackCrackleSeconds = 0.9f;

        private const int SlashPoints = 12;
        private LineRenderer slashFlame, slashCore;
        private QuestDragon fight;
        private Transform foreL, foreR, handL, handR, tornL;
        private QuestDragonModel fightModel;
        private bool slashWasLive, slashWasReturning;
        private float lastCue, lastWound, lastHeart, lastJaw, slashSparkCarry, crackleHoldUntil = -10f, wardSeen = 1f;
        private Vector3 slashLast;

        // ---------------------------------------------------------------- set-up (Start, OnDestroy)

        private void FightStart()
        {
            fight = FindFirstObjectByType<QuestDragon>();
            slashFlame = CopyRibbon(breathFlame, "SlashFlame");
            slashCore = CopyRibbon(breathCore, "SlashCore");
            if (events != null)
            {
                events.WardChanged += OnFightWard;
                events.StepChanged += OnFightStep;
            }
        }

        private void FightDestroy()
        {
            if (events == null) return;
            events.WardChanged -= OnFightWard;
            events.StepChanged -= OnFightStep;
        }

        private static LineRenderer CopyRibbon(LineRenderer template, string name)
        {
            if (template == null) return null;
            LineRenderer copy = Instantiate(template, template.transform.parent);
            copy.name = name;
            copy.useWorldSpace = true;
            copy.loop = false;
            copy.positionCount = SlashPoints;
            // Thick in the middle, thin at the tips: a crescent.
            var curve = new AnimationCurve(new Keyframe(0f, 0.05f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.05f));
            copy.widthCurve = curve;
            copy.enabled = false;
            return copy;
        }

        /// <summary>What the live step of the current stage answers (the dragon's attack; None for a plate or no row).</summary>
        private QuestAttackKind AttackNow
        {
            get
            {
                if (fight != null && fight.Playing) return fight.StepAttack;
                QuestStageEntry r = events != null && events.spells != null ? events.spells.Stage(events.Stage) : null;
                QuestStepEntry e = r != null ? r.Step(events.Step) : null;
                return e != null ? e.attack : QuestAttackKind.None;
            }
        }

        /// <summary>The current stage's row (the yard's phases share their station and ward).</summary>
        private QuestStageEntry StageRow => events != null && events.spells != null ? events.spells.Stage(events.Stage) : null;

        private void FindWingBones()
        {
            if (fightModel == active) return;
            fightModel = active;
            foreL = foreR = handL = handR = tornL = null;
            if (active == null || active.placeholder) return;
            foreach (Transform t in active.GetComponentsInChildren<Transform>(true))
            {
                switch (t.name)
                {
                    case "WingForearm_L": foreL = t; break;
                    case "WingForearm_R": foreR = t; break;
                    case "WingHand_L": handL = t; break;
                    case "WingHand_R": handR = t; break;
                    case "WingF3b_L": tornL = t; break;
                }
            }
        }

        // ---------------------------------------------------------------- events

        private void OnFightWard(float ward)
        {
            float before = wardSeen;
            wardSeen = ward;
            if (ward <= 0.001f && before > 0.001f) Knockback();
            else if (before <= 0.001f && ward > 0.5f) WardRestored();
        }

        /// <summary>The armour phase starts again (its first step after plates were shattered): the plates are mended.</summary>
        private void OnFightStep(QuestStage stage, int step, int steps)
        {
            if (stage != QuestStage.DragonArmour || step != 0 || active == null) return;
            bool any = false;
            for (int i = 0; i < plateGone.Length; i++) any |= plateGone[i];
            if (!any) return;
            for (int i = 0; i < plateGone.Length; i++) plateGone[i] = false;
            platesHidden = false;
            shatterAt = -10f;
            shatterGroup = -1;
            foreach (Renderer plate in active.plates) if (plate != null) plate.enabled = true;
            for (int i = 0; i < plateApplied.Length; i++) plateApplied[i] = -1f;
            PlatesFlare();          // its magic mends them in a violet flash
        }

        // ---------------------------------------------------------------- every frame (BossUpdate)

        private void FightUpdate(float dt, float now)
        {
            FindWingBones();
            Slash(dt, now);
            SwipeCue(now);
            Wounds(now);
        }

        /// <summary>The fire slash: the crescent where QuestDragon flies it; its impact on the dragon when thrown back.</summary>
        private void Slash(float dt, float now)
        {
            bool live = fight != null && fight.SlashLive;
            if (!live)
            {
                if (slashWasLive && slashWasReturning) SlashImpact(slashLast);
                slashWasLive = slashWasReturning = false;
                if (slashFlame != null && slashFlame.enabled) slashFlame.enabled = false;
                if (slashCore != null && slashCore.enabled) slashCore.enabled = false;
                return;
            }
            bool back = fight.SlashReturning;
            if (back && !slashWasReturning)
            {
                // Thrown back: it flashes silver at the disc and turns.
                FxLibrary lib = FxLibrary.Instance;
                if (lib != null)
                {
                    lib.Star(fight.SlashPoint, shield.Scaled(0.9f), 0.3f, 1.8f, 0.25f, 120f);
                    lib.Sparks(fight.SlashPoint, (Chest() - fight.SlashPoint).normalized, 35f, 20, shield.color, 3f, 8f, 0.03f, 0.5f);
                }
                streakAt = now;
                if (strikeStreak != null) strikeStreak.enabled = true;
                discUntil = Mathf.Max(discAt + discHold, now + 0.25f);
                pendingStrike = false;
                QuestAudio.Play(QuestSfx.StrikeBack, fight.SlashPoint, 0.9f, 0.9f);
            }
            slashWasLive = true;
            slashWasReturning = back;
            Vector3 centre = fight.SlashPoint;
            slashLast = centre;
            Vector3 from = fight.SlashFrom, ward = fight.Ward;
            float total = Mathf.Max(0.1f, Vector3.Distance(from, ward));
            float u = Mathf.Clamp01(Vector3.Distance(from, centre) / total);
            Vector3 fwd = back ? (Chest() - centre) : (ward - from);
            fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.back;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            right = right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right;
            Vector3 up = Vector3.Cross(fwd, right);
            float tilt = (fight.SwipeSide > 0 ? -1f : 1f) * 28f + 6f * Mathf.Sin(now * 9f);
            Quaternion roll = Quaternion.AngleAxis(tilt, fwd);
            right = roll * right;
            up = roll * up;
            float radius = 0.5f * Mathf.Lerp(slashSizeStart, slashSizeEnd, u);
            // A crescent facing its way (it comes at the player face-on, like a thrown blade of fire), tilted with the wing's
            // stroke, its tips a little behind its middle.
            for (int i = 0; i < SlashPoints; i++)
            {
                float a = Mathf.Lerp(-1.25f, 1.25f, i / (float)(SlashPoints - 1));
                Vector3 p = centre + right * (Mathf.Sin(a) * radius) + up * ((Mathf.Cos(a) - 0.6f) * radius * 0.6f) - fwd * ((1f - Mathf.Cos(a)) * radius * 0.3f);
                if (slashFlame != null) slashFlame.SetPosition(i, p);
                if (slashCore != null) slashCore.SetPosition(i, p + fwd * 0.02f);
            }
            if (slashFlame != null)
            {
                slashFlame.enabled = true;
                slashFlame.colorGradient = back ? flameTurned : flameFire;
                slashFlame.widthMultiplier = slashWidth * Mathf.Lerp(0.85f, 1.25f, u);
            }
            if (slashCore != null)
            {
                slashCore.enabled = true;
                slashCore.colorGradient = back ? coreTurned : coreFire;
                slashCore.widthMultiplier = slashWidth * 0.45f * Mathf.Lerp(0.85f, 1.25f, u);
            }
            // Sparks and flames shed along the arc, and its light.
            FxLibrary fx = FxLibrary.Instance;
            slashSparkCarry += dt * 70f;
            while (fx != null && slashSparkCarry >= 1f)
            {
                slashSparkCarry -= 1f;
                float a = Random.Range(-1.2f, 1.2f);
                Vector3 p = centre + right * (Mathf.Sin(a) * radius) + up * ((Mathf.Cos(a) - 0.6f) * radius * 0.6f);
                Color c = back ? Color.Lerp(shield.color, Color.white, Random.value * 0.5f) : Color.Lerp(slashColor, new Color(1f, 0.85f, 0.5f), Random.value * 0.6f);
                if (Random.value < 0.35f) fx.Emit(fx.fire, 1, p, 0.04f, -fwd + up * 0.3f, 30f, 0.8f, 1.8f, c, Cap(p, 0.35f), 0.22f);
                else fx.Emit(fx.sparks, 1, p, 0.02f, -fwd + Random.insideUnitSphere * 0.4f, 25f, 2f, 5f, c, 0.03f, 0.35f);
            }
            if (fireLight != null && breathState == Breath.None)
            {
                fireLight.enabled = true;
                fireLight.color = back ? new Color(0.85f, 0.9f, 1f) : fireColor;
                fireLight.transform.position = centre;
                fireLight.range = fireLightRange;
                fireLight.intensity = fireLightIntensity * 1.6f;
            }
            QuestAudio.Hold(QuestLoop.FireballRoar, 0.55f, back ? 1.25f : 0.8f);
        }

        /// <summary>The slash thrown back reaches the dragon: off the armour in violet and silver sparks with a clang, else a burst of fire on its chest.</summary>
        private void SlashImpact(Vector3 at)
        {
            if (fight != null && fight.Health > 0f && events != null && events.Stage == QuestStage.DragonArmour)
            {
                FxLibrary fx = FxLibrary.Instance;
                Vector3 chest = Chest();
                Vector3 toward = viewCamera != null ? (viewCamera.position - chest).normalized : Vector3.back;
                if (fx != null)
                {
                    fx.Star(chest + toward * 0.4f, disintegration.Scaled(1.1f), 0.3f, 2.2f, 0.25f, 50f);
                    fx.Sparks(chest, toward, 75f, 30, violet, 3f, 8f, 0.035f, 0.6f);
                    fx.Sparks(chest, toward, 60f, 16, shield.color, 2f, 6f, 0.03f, 0.5f);
                    fx.lights.Flash(chest + toward * 0.6f, violet, 5f, 6f, 0.3f);
                }
                QuestAudio.Play(QuestSfx.Shatter, chest, 0.45f, 1.7f);
                QuestAudio.Play(QuestSfx.ShieldChime, chest, 0.5f, 0.6f);
                if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.12f);
                return;
            }
            ChestBurst();
            QuestAudio.Play(QuestSfx.BossRoar, Mouth(), 0.6f, 1.25f, 0.1f);
        }

        /// <summary>The slash's wind-up: fire licks along the raised wing's arm, its hand white-hot, its light at the hand.</summary>
        private void SwipeCue(float now)
        {
            if (fight == null || state != QuestDragonState.WindUp || AttackNow != QuestAttackKind.Swipe) return;
            float raise = fight.SwipeRaise;
            Transform hand = fight.SwipeSide > 0 ? handR : handL, fore = fight.SwipeSide > 0 ? foreR : foreL;
            Vector3 h = hand != null ? hand.position : Feet() + Vector3.up * 5f + (level.dragon != null ? level.dragon.right * fight.SwipeSide * 3f : Vector3.zero);
            Vector3 f = fore != null ? fore.position : Chest();
            if (fireLight != null)
            {
                fireLight.enabled = true;
                fireLight.color = Color.Lerp(fireColor, new Color(1f, 0.9f, 0.7f), 0.4f);
                fireLight.transform.position = h;
                fireLight.range = fireLightRange * 1.2f;
                fireLight.intensity = fireLightIntensity * (0.4f + 1.6f * raise) * (0.85f + 0.15f * Mathf.PerlinNoise(now * 11f, 3.1f));
            }
            FxLibrary fx = FxLibrary.Instance;
            if (fx == null || now - lastCue < 0.045f) return;
            lastCue = now;
            Vector3 p = Vector3.Lerp(f, h, Random.Range(0.2f, 1.1f));
            fx.Fire(p, 0.18f, 1, slashColor, 1.6f, Cap(p, 0.4f + 0.3f * raise), 0.28f);
            fx.Emit(fx.sparks, 2, h, 0.15f, Vector3.up, 60f, 1.5f, 4f, new Color(1f, 0.85f, 0.55f), 0.035f, 0.4f);
            if (Random.value < 0.3f) fx.Glow(h, new Vector4(1f, 0.8f, 0.5f, 1f) * (2f + 3f * raise), 0.3f, 1.2f + raise, 0.18f);
        }

        /// <summary>The wounds: the torn wing smokes and sheds embers, the bared heart embers, the jaws smoke when it is badly hurt.</summary>
        private void Wounds(float now)
        {
            FxLibrary fx = FxLibrary.Instance;
            if (fx == null || fight == null || dead || state == QuestDragonState.Hidden) return;
            if (fight.WingWound > 0f && now - lastWound > 0.16f)
            {
                lastWound = now;
                Vector3 a = handL != null ? handL.position : Feet() + Vector3.up * 5f;
                Vector3 b = tornL != null ? tornL.position : a;
                Vector3 p = Vector3.Lerp(a, b, Random.value);
                fx.Smoke(p, 0.25f, 1, 0.5f + 0.5f * fight.WingWound, 1.8f, 0.35f);
                fx.Embers(p, 0.3f, 1 + Mathf.RoundToInt(2f * fight.WingWound), fireColor, 0.8f, 0.04f, 1.3f);
            }
            int gone = 0;
            for (int i = 0; i < plateGone.Length; i++) if (plateGone[i]) gone++;
            if ((gone > 0 || platesHidden) && now - lastHeart > (platesHidden ? 0.12f : 0.3f))
            {
                lastHeart = now;
                Vector3 chest = Chest();
                fx.Embers(chest, 0.35f, 2, fireColor, 1.1f, 0.05f, 1.6f);
            }
            if (fight.Health < 0.45f && fight.Health > 0f && now - lastJaw > 0.7f)
            {
                lastJaw = now;
                fx.Smoke(Mouth(), 0.15f, 1, 0.6f, 2f, 0.45f);
            }
        }

        // ---------------------------------------------------------------- the knockback

        private void Knockback()
        {
            float now = Time.unscaledTime;
            Vector3 ward = viewCamera != null ? viewCamera.position + viewCamera.forward * 1.5f : Feet();
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null)
            {
                fx.Star(ward, crackleColor * 0.9f, 0.3f, 2.6f, 0.35f, 30f);
                fx.AirRing(ward, crackleColor * 0.6f, 0.4f, 2.8f, 0.55f);
                fx.AirRing(ward, shield.Scaled(0.4f), 0.2f, 2.2f, 0.4f);
                if (viewCamera != null)
                {
                    Vector3 right = viewCamera.right, upv = viewCamera.up;
                    for (int i = 0; i < 16; i++)
                    {
                        float a = i * Mathf.PI / 8f + Random.value * 0.2f;
                        Vector3 outward = right * Mathf.Cos(a) + upv * Mathf.Sin(a) * 0.65f;
                        fx.Emit(fx.sparks, 4, ward + outward * 0.5f, 0.05f, outward, 20f, 4f, 9f, new Color(1f, 0.82f, 0.4f), 0.035f, 0.6f);
                    }
                }
            }
            if (PostPulse.Instance != null)
            {
                if (ArenaCommandLine.ReduceFlash) PostPulse.Instance.Pulse(PostBeat.BoltImpact, 0.01f, 0.1f, 0.5f);
                else PostPulse.Instance.Pulse(PostBeat.LightningFlash, 0.01f, 0.08f, 0.5f);
                PostPulse.Instance.Pulse(PostBeat.Fail, 0.05f, 0.6f, 1.0f);
            }
            if (CameraFeedback.Instance != null)
            {
                CameraFeedback.Instance.AddTrauma(1f);
                CameraFeedback.Instance.KickPitch(-7f);
                CameraFeedback.Instance.KickFov(9f);
                CameraFeedback.Instance.KickRoll(Random.value < 0.5f ? -4f : 4f);
            }
            crackleAt = now;
            crackleHoldUntil = now + knockbackCrackleSeconds;
            if (wardCrackle != null) wardCrackle.enabled = true;
            PlaceCrackle();
            QuestAudio.Play(QuestSfx.Boom, ward, 1f, 0.7f);
            QuestAudio.Play(QuestSfx.WardThud, ward, 1f, 0.6f);
            QuestAudio.Play(QuestSfx.Shatter, ward, 0.8f, 0.55f, 0.05f);
            QuestAudio.Play(QuestSfx.BossRoar, Mouth(), 0.8f, 0.95f, 0.5f);       // it roars over the fallen ward
        }

        private void WardRestored()
        {
            Vector3 ward = viewCamera != null ? viewCamera.position + viewCamera.forward * 1.5f : Feet();
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null)
            {
                fx.AirRing(ward, shield.Scaled(0.5f), 0.3f, 1.9f, 0.5f);
                fx.Glow(ward, shield.Scaled(0.12f), 0.5f, 1.6f, 0.4f);
            }
            QuestAudio.Play(QuestSfx.ShieldChime, ward, 0.7f, 1.2f);
            QuestAudio.Play(QuestSfx.CrystalRise, ward, 0.35f, 1.5f);
        }

        /// <summary>The ward's crackle stays up a while when the ward breaks (Crackle reads it).</summary>
        private bool CrackleHeld(float now) => now < crackleHoldUntil;

        /// <summary>A dive's rake on the ward (WardHit "Dive"): three gold claw streaks across it.</summary>
        private void RakeStreaks(Vector3 ward)
        {
            FxLibrary fx = FxLibrary.Instance;
            if (fx == null || viewCamera == null) return;
            Vector3 right = viewCamera.right, upv = viewCamera.up;
            for (int i = -1; i <= 1; i++)
            {
                Vector3 at = ward + right * (0.42f + 0.1f * i) + upv * (0.22f - 0.08f * i);
                fx.Streak(at, crackleColor * 0.8f, 0.06f, 1.1f, 0.3f);
                fx.Sparks(at, (right - upv).normalized, 30f, 6, new Color(1f, 0.8f, 0.4f), 2f, 5f, 0.03f, 0.4f);
            }
            QuestAudio.Play(QuestSfx.Shatter, ward, 0.4f, 1.4f);
        }
    }
}
