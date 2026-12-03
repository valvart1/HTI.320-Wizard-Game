using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The long fight's poses on top of the Animator (phase 3; the model and its clips are ART's and stay as they are),
    /// added in LateUpdate like QuestDragon.Heave.cs, about the boss's own side and forward axes in world space:
    ///  - the fire slash (Swipe): in the wind-up it rears (the Roar clip) and raises one wing high, the body turned so
    ///    that wing is cocked back (the cue: a raised wing means a slash); at the launch the wing sweeps down past its rest
    ///    in 0.3 s while the body turns square again, then settles in 0.8 s. The wings alternate. The wing turns about the
    ///    forward axis (it stays out to the side) and the body only away from the player, so nothing comes nearer the camera.
    ///    (Polish, 23 Nov: a bigger raise and sweep; the forearm and the hand follow the arm a little later, a whip, and
    ///    the wing comes back up past its rest by a tenth of the sweep before it settles; the body is square again 0.1 s
    ///    before the wing's bottom. The whip adds up down the chain, so the forearm and the hand are held, softly, to
    ///    swipeDownMaxDegrees below their rest and swipeUpMaxDegrees above it in all: the swept wing's fingers stay off
    ///    the paving and the raised wing stands up instead of folding over the back. The whole chain turns on the wing
    ///    arm's side: a raised hand reaches past the body's middle, where its own position would give the wrong side.)
    ///  - the torn wing: each dive's flare tears its left wing (WingWound 0.5, then 1): the hand droops, the outer finger
    ///    hangs and trembles, in every clip after it (it flies lopsided).
    ///  - the limp: after the dive's crash-landing (LegWound 1) it favours its left leg on the ground: the shin is drawn
    ///    up and the body leans to its good side, turned about its good foot so that foot stays on the paving (polish,
    ///    23 Nov: the old rhythmic dip of the whole dragon read as bouncing and sank a foot into the paving); at each hit
    ///    the bad side gives way for a moment.
    /// Only the boss's real model is touched (the grey box has no bones); FX adds the smoke, the embers and the glow.
    /// </summary>
    public partial class QuestDragon
    {
        [Header("The long fight's poses (phase 3)")]
        [Tooltip("The slash: degrees the raised wing lifts (about the forward axis), and how far it sweeps down past its rest.")]
        public float swipeRaiseDegrees = 60f, swipeSweepDegrees = 30f;
        [Tooltip("The slash: how far the forearm and the hand follow the arm (share of its angle) and how much later (seconds): the whip.")]
        public float swipeForearmShare = 0.6f, swipeForearmDelay = 0.08f, swipeHandShare = 0.4f, swipeHandDelay = 0.12f;
        [Tooltip("The slash: the forearm and the hand go at most this many degrees below their rest, and above it, in all (the arm's turn and their own whip together; approached softly): the fingers stay off the paving, the raised wing stands up.")]
        public float swipeDownMaxDegrees = 25f, swipeUpMaxDegrees = 95f;
        [Tooltip("The slash: the body's turn that cocks the raised wing back in the wind-up (degrees, at most 16); square again as it slashes.")]
        public float swipeYawDegrees = 12f;
        [Tooltip("The torn wing at full wound: the hand droops, the outer finger hangs (degrees).")]
        public float tornHandDegrees = 16f, tornFingerDegrees = 26f;
        [Tooltip("The limp at full wound: the shin drawn up (degrees) and the lean to its good side (degrees, about its good foot).")]
        public float limpShinDegrees = 14f, limpLeanDegrees = 3f;
        [Tooltip("The limp: at each hit the bad side gives way (degrees back toward it, over this many seconds).")]
        public float limpHitDipDegrees = 3.5f, limpHitDipSeconds = 0.2f;
        /// <summary>The good foot's ball in the wrapper's frame, on the paving (dg_spec.BALL: 0.8 m to the side, 0.12 m ahead); its side comes from the bone.</summary>
        private const float LimpFootSide = 0.8f, LimpFootAhead = 0.12f;

        /// <summary>The left wing torn by the flares (0..1): FX trails smoke and embers from it.</summary>
        public float WingWound { get; private set; }

        /// <summary>The left leg hurt in the crash-landing (0..1): it limps.</summary>
        public float LegWound { get; private set; }

        /// <summary>The wing raised for a slash (0..1, the cue) and which: +1 its right, -1 its left (FX glows its edge).</summary>
        public float SwipeRaise => swipeRaise;
        public int SwipeSide => swipeSide;

        private Transform woundArmL, woundArmR, woundForearmL, woundForearmR, woundHandL, woundHandR, woundF3L, woundF2L, woundShinL, woundFootR;
        private QuestDragonModel woundModel;
        private int swipeSide = -1;
        private float swipeRaiseAt = -10f, swipeRaiseSeconds = 1f, swipeSlashAt = float.PositiveInfinity, swipeRaise;
        private float limpGoodSign = 1f;        // +1: the good (right) foot is on the wrapper's +x side
        private float limpWeight, limpHitAt = -10f;
        private int limpFrame = -1;
        private Move limpLastMove = Move.None;

        /// <summary>The raised wing's hand (where the slash leaves); null without the real model.</summary>
        private Transform SwipeHand
        {
            get
            {
                FindWoundBones();
                return swipeSide > 0 ? woundHandR : woundHandL;
            }
        }

        private void FindWoundBones()
        {
            if (woundModel == model) return;
            woundModel = model;
            woundArmL = woundArmR = woundForearmL = woundForearmR = woundHandL = woundHandR = woundF3L = woundF2L = woundShinL = woundFootR = null;
            if (model == null || model.placeholder) return;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                switch (t.name)
                {
                    case "WingArm_L": woundArmL = t; break;
                    case "WingArm_R": woundArmR = t; break;
                    case "WingForearm_L": woundForearmL = t; break;
                    case "WingForearm_R": woundForearmR = t; break;
                    case "WingHand_L": woundHandL = t; break;
                    case "WingHand_R": woundHandR = t; break;
                    case "WingF3a_L": woundF3L = t; break;
                    case "WingF2a_L": woundF2L = t; break;
                    case "Shin_L": woundShinL = t; break;
                    case "Foot_R": woundFootR = t; break;
                }
            }
            if (woundFootR != null && bossWrapper != null)
            {
                float x = Vector3.Dot(woundFootR.position - bossWrapper.position, bossWrapper.right);
                if (Mathf.Abs(x) > 0.05f) limpGoodSign = Mathf.Sign(x);
            }
        }

        // ---------------------------------------------------------------- the wounds (QuestDragon.Boss.cs calls these)

        /// <summary>A dive's flare tears its left wing a little more.</summary>
        private void WoundWing()
        {
            WingWound = Mathf.Min(1f, WingWound + 0.5f);
        }

        /// <summary>The crash-landing hurts its left leg: it limps from now on.</summary>
        private void WoundLeg()
        {
            LegWound = 1f;
        }

        // ---------------------------------------------------------------- the slash's pose

        /// <summary>The slash's wind-up begins: the next wing rises over 'windUp' seconds.</summary>
        private void BeginSwipePose(float now, float windUp)
        {
            swipeSide = -swipeSide;
            swipeRaiseAt = now;
            swipeRaiseSeconds = Mathf.Max(0.2f, windUp);
            swipeSlashAt = float.PositiveInfinity;
        }

        /// <summary>The slash: the raised wing sweeps down now.</summary>
        private void BeginSlash(float now)
        {
            swipeSlashAt = now;
        }

        /// <summary>The slash's pose at 'age' seconds into the wind-up (raise 0..1) and 'since' seconds after the launch (sweep: 1 at the bottom, back to 0): a plain function.</summary>
        public static void SwipePose(float age, float raiseSeconds, float since, out float raise, out float sweep)
        {
            raise = 0f;
            sweep = 0f;
            if (age < 0f) return;
            if (since < 0f)
            {
                raise = QuestDragonFlight.Ease(age / Mathf.Max(0.05f, raiseSeconds));
                return;
            }
            // Down in 0.3 s (from the raised wing to past its rest), then back to rest in 0.8 s.
            if (since < 0.3f)
            {
                float u = QuestDragonFlight.EaseOut(since / 0.3f);
                raise = 1f - u;
                sweep = u;
                return;
            }
            sweep = 1f - QuestDragonFlight.Ease((since - 0.3f) / 0.8f);
        }

        /// <summary>
        /// The body's turn for the slash now (degrees about its up axis): it cocks the raised wing back (away from the
        /// player) in the wind-up and turns square again as it slashes, never past (so the swept wing never swings toward
        /// the camera: the 7 m rule; the first build swung it 16 degrees forward and it filled the view's side).
        /// </summary>
        private float SwipeYaw(float now)
        {
            float since = swipeSlashAt == float.PositiveInfinity ? -1f : now - swipeSlashAt;
            SwipePose(now - swipeRaiseAt, swipeRaiseSeconds, since, out float raise, out float sweep);
            // Square 0.1 s before the wing's bottom (0.3 s into the sweep), and never past square.
            float cocked = since < 0f ? raise : 1f - QuestDragonFlight.EaseOut(since / 0.2f);
            return swipeSide * Mathf.Min(16f, swipeYawDegrees) * Mathf.Clamp01(cocked);
        }

        /// <summary>
        /// The return's overshoot (a share of the sweep, negative: above the rest): after its bottom the wing comes back up
        /// past its rest by a tenth of the sweep and settles (0.6 .. 1.5 s after the launch). Kept apart from SwipePose,
        /// whose rise, 0.3 s sweep and 0.8 s settle the self test holds. A plain function.
        /// </summary>
        public static float SwipeOvershoot(float since)
        {
            if (since < 0.6f || since > 1.5f) return 0f;
            return -0.1f * Mathf.Sin(Mathf.PI * (since - 0.6f) / 0.9f);
        }

        /// <summary>
        /// A soft limit (degrees): 'x' as it is between 'low' + 'knee' and 'high' - 'knee', then bent smoothly toward the
        /// limit, never past it (the same slope where the bend starts, so the motion does not stop with a kink). A plain
        /// function.
        /// </summary>
        public static float SwipeSoftLimit(float x, float low, float high, float knee = 10f)
        {
            knee = Mathf.Max(1f, knee);
            if (x < low + knee) return low + knee - knee * (1f - Mathf.Exp((x - low - knee) / knee));
            if (x > high - knee) return high - knee + knee * (1f - Mathf.Exp((high - knee - x) / knee));
            return x;
        }

        /// <summary>The raised wing's angle 'delay' seconds ago (degrees about the forward axis, up positive), with the overshoot; 'raise' its raise then.</summary>
        private float SwipeDegrees(float now, float delay, out float raise)
        {
            float since = swipeSlashAt == float.PositiveInfinity ? -1f : now - delay - swipeSlashAt;
            SwipePose(now - delay - swipeRaiseAt, swipeRaiseSeconds, since, out raise, out float sweep);
            if (move == Move.SwipeWindUp) sweep = 0f;
            return swipeRaiseDegrees * raise - swipeSweepDegrees * (sweep + SwipeOvershoot(since));
        }

        // ---------------------------------------------------------------- the limp (on the wrapper, before LateUpdate)

        private bool Limping => LegWound > 0f && OnTheGround && move != Move.Shatter;

        /// <summary>
        /// The lean now (degrees toward its good side): a steady lean while it limps, eased in and out over 0.3 s, less
        /// for a moment at each hit (the bad side gives way). Updated once a frame (ApplyPose asks twice).
        /// </summary>
        private float LimpAngle(float now)
        {
            if (limpFrame != Time.frameCount)
            {
                limpFrame = Time.frameCount;
                limpWeight = Mathf.MoveTowards(limpWeight, Limping ? 1f : 0f, Time.unscaledDeltaTime / 0.3f);
                if (move == Move.Recoil && limpLastMove != Move.Recoil) limpHitAt = now;
                limpLastMove = move;
            }
            float t = now - limpHitAt;
            float dip = t >= 0f && t < limpHitDipSeconds ? Mathf.Sin(Mathf.PI * t / Mathf.Max(0.02f, limpHitDipSeconds)) : 0f;
            return LegWound * limpWeight * (limpLeanDegrees - limpHitDipDegrees * dip);
        }

        /// <summary>The lean as the wrapper's local roll (its good side down).</summary>
        private Quaternion LimpRollOf(float degrees) => Quaternion.Euler(0f, 0f, -limpGoodSign * degrees);

        /// <summary>
        /// The root's offset that turns the lean about its good foot instead of about the root (between the feet): the
        /// good foot stays on the paving and the wounded one lifts, never into the ground. No rhythmic dip.
        /// </summary>
        private Vector3 LimpOffset(float now)
        {
            float a = LimpAngle(now);
            if (Mathf.Abs(a) < 0.001f) return Vector3.zero;
            var foot = new Vector3(limpGoodSign * LimpFootSide, 0f, LimpFootAhead);
            return bossRot * (foot - LimpRollOf(a) * foot);
        }

        /// <summary>The lean toward its good side (the wrapper's rotation is multiplied by it).</summary>
        private Quaternion LimpRoll(float now)
        {
            float a = LimpAngle(now);
            return Mathf.Abs(a) < 0.001f ? Quaternion.identity : LimpRollOf(a);
        }

        // ---------------------------------------------------------------- LateUpdate, after the Animator (and the heave)

        private void ApplyWounds(float now, float dt)
        {
            FindWoundBones();
            if (model == null || model.placeholder || bossWrapper == null) { swipeRaise = 0f; return; }
            Vector3 side = bossWrapper.right, ahead = bossWrapper.forward;
            Vector3 centre = bossWrapper.position;
            bool slashing = move == Move.SwipeWindUp || move == Move.Swipe || move == Move.Recoil || move == Move.Grounded;
            float raise = 0f, degrees = 0f, foreDegrees = 0f, handDegrees = 0f;
            if (slashing && now - swipeRaiseAt < 6f)
            {
                // The arm, then the forearm and the hand a little later (each on top of its parent): a whip down and back.
                degrees = SwipeDegrees(now, 0f, out raise);
                foreDegrees = swipeForearmShare * SwipeDegrees(now, swipeForearmDelay, out _);
                handDegrees = swipeHandShare * SwipeDegrees(now, swipeHandDelay, out _);
                // Down the chain the angles add up (the first build: 45 + 27 + 18 degrees at the bottom, the fingers on
                // the paving; 60 + 36 + 24 at the top, the hand folded over the back): the forearm and the hand within
                // swipeDownMaxDegrees below and swipeUpMaxDegrees above their rest in all, the torn wing's droop (below)
                // included when the torn wing slashes. The limp's lean (on the wrapper) lowers a wing on its good side by
                // as many degrees: that wing's floor rises by the lean, so its fingers stay off the paving in the rage too.
                float torn = swipeSide < 0 && move != Move.Dying && move != Move.Dead ? -tornHandDegrees * WingWound : 0f;
                float leant = LegWound > 0f && WingSide(swipeSide > 0 ? woundArmR : woundArmL, centre, side, swipeSide) * limpGoodSign > 0f
                    ? -Mathf.Max(0f, LimpAngle(now)) : 0f;
                float foreAll = SwipeSoftLimit(degrees + foreDegrees + leant, -swipeDownMaxDegrees, swipeUpMaxDegrees) - leant;
                float handAll = SwipeSoftLimit(degrees + foreDegrees + handDegrees + torn + leant, -swipeDownMaxDegrees, swipeUpMaxDegrees) - torn - leant;
                foreDegrees = foreAll - degrees;
                handDegrees = handAll - foreAll;
            }
            swipeRaise = move == Move.SwipeWindUp || move == Move.Swipe ? raise : 0f;
            if (Mathf.Abs(degrees) > 0.01f || Mathf.Abs(foreDegrees) > 0.01f || Mathf.Abs(handDegrees) > 0.01f)
            {
                Transform arm = swipeSide > 0 ? woundArmR : woundArmL, fore = swipeSide > 0 ? woundForearmR : woundForearmL;
                Transform hand = swipeSide > 0 ? woundHandR : woundHandL;
                float on = WingSide(arm, centre, side, swipeSide);
                LiftWingOn(arm, on, ahead, degrees);
                LiftWingOn(fore, on, ahead, foreDegrees);
                LiftWingOn(hand, on, ahead, handDegrees);
            }
            if (WingWound > 0f && move != Move.Dying && move != Move.Dead)
            {
                float tremble = Mathf.Sin(now * 13f) * 2f + Mathf.Sin(now * 7.3f) * 1.5f;
                float left = WingSide(woundArmL, centre, side, -1f);
                LiftWingOn(woundHandL, left, ahead, -tornHandDegrees * WingWound);
                LiftWingOn(woundF3L, left, ahead, -(tornFingerDegrees * WingWound + tremble * WingWound));
                LiftWingOn(woundF2L, left, ahead, -tornFingerDegrees * 0.4f * WingWound);
            }
            if (LegWound > 0f && limpWeight > 0.001f) Turn(woundShinL, side, limpShinDegrees * LegWound * limpWeight);
        }

        /// <summary>The side a wing lies on (+1 the boss's right), from its wing arm's root (which never crosses the body's middle).</summary>
        private static float WingSide(Transform arm, Vector3 centre, Vector3 side, float fallback)
        {
            if (arm == null) return fallback >= 0f ? 1f : -1f;
            float x = Vector3.Dot(arm.position - centre, side);
            return Mathf.Abs(x) > 1e-4f ? Mathf.Sign(x) : (fallback >= 0f ? 1f : -1f);
        }

        /// <summary>Lifts a wing bone's far end by 'degrees' about the boss's forward axis, for a wing on side 'sign' (see WingSide).</summary>
        private static void LiftWingOn(Transform bone, float sign, Vector3 ahead, float degrees)
        {
            if (bone == null || Mathf.Abs(degrees) < 0.01f) return;
            bone.rotation = Quaternion.AngleAxis(sign * degrees, ahead) * bone.rotation;
        }
    }
}
