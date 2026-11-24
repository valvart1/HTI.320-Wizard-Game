using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The big dragon's stand marks and its flap-hop between them (polish, 23 Nov: "the movement is a bit awkward and
    /// repetitive"; on the ground it stood on one spot for about a minute, every breath the same picture). There is no
    /// walk clip, so a slide would skate its feet: in a rest that is long enough it hops to its next mark instead
    /// (TakeOff from its crouch, a low arc, Land from just before its touchdown), and every landing in the rage comes
    /// down on the next mark. The marks lie round DragonLand, never nearer the camera, inside the scorched ring; the body
    /// faces the player, turned a little toward the yard's middle.
    ///
    /// A hop is Move.Hop with the state left Idle (no Enter, so no '[Quest] dragon' line), between a recoil or a landing
    /// and the next breath or slash, only when its wind-up is at least MinHopRest away; it lands HopMargin before the
    /// wind-up, so every attack's timing stays. Never in a plate step (the plate is open while it stands), a stun, or a
    /// short rest. An answer or a skip during a hop puts it on its target mark (a short blend). FX keys its light dust on
    /// Hopping. The self test (QuestGameplaySelfTest.Dragon.cs) holds every mark, every hop and every launch and landing
    /// from a mark to the 7 m rule and the castle's clearance.
    /// </summary>
    public partial class QuestDragon
    {
        /// <summary>The stand marks (world metres from DragonLand): its landing, one to the camera's left and one to its right, both farther back.</summary>
        public static readonly Vector3[] StandMarks = { Vector3.zero, new Vector3(-1.5f, 0f, 1.5f), new Vector3(3.5f, 0f, 1.5f) };

        /// <summary>Degrees each mark's body turns off facing the player (toward the yard's middle; the landing's own rotation at the first).</summary>
        public static readonly float[] StandYawOffsets = { 0f, -10f, 8f };

        /// <summary>A hop: from TakeOff's crouch to its lift-off (seconds at HopLiftSpeed), from Land's reach to its touchdown, and the settle.</summary>
        public const float HopLiftSpeed = 1.4f, HopLandSpeed = 1.3f, HopSettle = 0.3f;
        /// <summary>How high its arc goes (metres) and its seconds in the air at most and at least.</summary>
        public const float HopHeight = 1f, HopArcMax = 0.85f, HopArcMin = 0.55f;
        /// <summary>It lands this long before the wind-up; a rest needs at least MinHopRest left for a hop.</summary>
        public const float HopMargin = 0.3f, MinHopRest = 1.8f;
        /// <summary>The body turns at most this many degrees toward the way it hops (its wings stay across the view: the 7 m rule).</summary>
        public const float HopTurn = 15f;

        private int standIndex, hopFrom, hopTo;
        private float hopAt, hopArc, hopRestDue = float.NaN;
        private bool hopLanding;
        private Vector3 hopBlendFrom;
        private float hopBlendAt = -10f;

        // ---------------------------------------------------------------- plain functions (the self test uses them)

        /// <summary>Mark i's position (DragonLand's position 'land').</summary>
        public static Vector3 StandMarkPoint(Vector3 land, int i) => land + StandMarks[Mathf.Clamp(i, 0, StandMarks.Length - 1)];

        /// <summary>Mark i's rotation: the landing's at the first; else facing the station 'eye', turned its StandYawOffsets.</summary>
        public static Quaternion StandRotation(Vector3 land, Quaternion landRot, Vector3 eye, int i)
        {
            i = Mathf.Clamp(i, 0, StandMarks.Length - 1);
            if (i == 0) return landRot;
            return Quaternion.Euler(0f, QuestDragonFlight.YawToward(StandMarkPoint(land, i), eye) + StandYawOffsets[i], 0f);
        }

        /// <summary>The mark after mark i (the landing, then the right, then the left: the longest way round first).</summary>
        public static int NextMark(int i) => (Mathf.Clamp(i, 0, StandMarks.Length - 1) + 2) % StandMarks.Length;

        /// <summary>The hop's root at p (0..1 of its arc): along the ground from mark to mark, over a parabola HopHeight high.</summary>
        public static Vector3 HopPoint(Vector3 from, Vector3 to, float p)
        {
            p = Mathf.Clamp01(p);
            float s = Mathf.Lerp(p, QuestDragonFlight.Ease(p), 0.5f);
            return Vector3.Lerp(from, to, s) + Vector3.up * (HopHeight * 4f * p * (1f - p));
        }

        /// <summary>The hop's rotation at p: from the first mark's rotation to the second's, turned toward the way it hops at most HopTurn, nose up off the ground and down into the landing.</summary>
        public static Quaternion HopRotation(Vector3 from, Vector3 to, Quaternion fromRot, Quaternion toRot, float p)
        {
            p = Mathf.Clamp01(p);
            float yaw0 = fromRot.eulerAngles.y, yaw1 = toRot.eulerAngles.y;
            float yaw = Mathf.LerpAngle(yaw0, yaw1, QuestDragonFlight.Ease(p));
            float travel = (to - from).sqrMagnitude > 0.01f ? QuestDragonFlight.YawToward(from, to) : yaw;
            yaw += Mathf.Clamp(Mathf.DeltaAngle(yaw, travel), -HopTurn, HopTurn) * Mathf.Sin(Mathf.PI * p);
            float pitch = Mathf.Lerp(-8f, 6f, p) * Mathf.Sin(Mathf.PI * Mathf.Min(1f, p * 1.2f));
            return Quaternion.Euler(pitch, yaw, 0f);
        }

        // ---------------------------------------------------------------- the boss's marks

        private Vector3 StandPos => StandMarkPoint(LandPos, standIndex);
        private Quaternion StandRot => StandRotation(LandPos, LandRot, eye, standIndex);

        /// <summary>The TakeOff clip from its crouch to its lift-off, and Land from its reach to its touchdown, in seconds.</summary>
        private float HopLift
        {
            get
            {
                float airborne = row != null && row.dragon != null ? row.dragon.takeOffAirborneAt : 0.85f;
                return Mathf.Max(0.05f, airborne - TakeOffOffset) / (HopLiftSpeed * Mathf.Max(0.1f, speed));
            }
        }

        private float HopReach => 0.3f / (HopLandSpeed * Mathf.Max(0.1f, speed));

        /// <summary>
        /// In a rest before a breath or a slash (Grounded, Idle, nothing pending): a hop to the next mark if it lands
        /// HopMargin before the wind-up. Once per rest.
        /// </summary>
        private bool TryHop(float now)
        {
            if (!bossActive || move != Move.Grounded || clip != "Idle" || phaseDone || knockback || holding || Answered) return false;
            QuestAttackKind k = StepAttack;
            if (k != QuestAttackKind.Breath && k != QuestAttackKind.Swipe) return false;
            if (windUpDue == float.PositiveInfinity || windUpDue == hopRestDue || now - moveAt < 0.1f) return false;
            float left = windUpDue - now;
            if (left < MinHopRest) return false;
            float arc = left - HopMargin - HopLift - HopSettle;
            if (arc < HopArcMin) return false;
            hopRestDue = windUpDue;
            hopArc = Mathf.Min(arc, HopArcMax);
            hopFrom = standIndex;
            hopTo = NextMark(standIndex);
            hopAt = now;
            hopLanding = false;
            Play("TakeOff", HopLiftSpeed, 0.25f, true, TakeOffOffset);
            To(Move.Hop, now);
            if (DragonDebugOn) Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                                       "[QuestDragonMotion] hop from mark {0} to {1}, {2:0.00} s in the air, {3:0.00} s before the wind-up", hopFrom, hopTo, hopArc, left));
            return true;
        }

        private void UpdateHop(float now)
        {
            Vector3 from = StandMarkPoint(LandPos, hopFrom), to = StandMarkPoint(LandPos, hopTo);
            Quaternion fromRot = StandRotation(LandPos, LandRot, eye, hopFrom), toRot = StandRotation(LandPos, LandRot, eye, hopTo);
            float t = now - hopAt, lift = HopLift;
            float p = Mathf.Clamp01((t - lift) / Mathf.Max(0.1f, hopArc));
            bossPos = HopPoint(from, to, p);
            bossRot = HopRotation(from, to, fromRot, toRot, p);
            // Land from its reach, so it touches down as the arc ends.
            if (!hopLanding && t >= lift + hopArc - HopReach)
            {
                hopLanding = true;
                float touchdown = row != null && row.dragon != null ? row.dragon.landTouchdownAt : 1f;
                Play("Land", HopLandSpeed, 0.2f, true, Mathf.Max(0f, touchdown - 0.3f));
            }
            // Down and settled (or the wind-up is due: never late for it): it stands on its new mark.
            if (t < lift + hopArc + HopSettle && now < windUpDue - 0.05f) return;
            standIndex = hopTo;
            bossPos = to;
            To(Move.Grounded, now);
            PlayIdle(0.35f);
        }

        /// <summary>A hop cut short (an answer, a skip, the phase's end): it stands on its target mark, blended there over 0.35 s.</summary>
        private void LeaveHop(float now)
        {
            hopBlendFrom = bossWrapper != null ? bossWrapper.position : bossPos;
            hopBlendAt = now;
            standIndex = hopTo;
            bossPos = StandPos;
        }

        /// <summary>The wrapper's position while a cut-short hop blends onto its mark.</summary>
        private Vector3 HopBlend(float now, Vector3 pos)
        {
            float b = (now - hopBlendAt) / 0.35f;
            return b < 1f ? Vector3.Lerp(hopBlendFrom, pos, QuestDragonFlight.Ease(b)) : pos;
        }
    }
}
