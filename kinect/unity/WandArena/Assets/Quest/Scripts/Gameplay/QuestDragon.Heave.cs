using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The pinned boss under the arch (QUEST-SPEC-ACTS-2-3.md 5.4; polish, 22 Nov: the critics' "the climax kill does
    /// not read": no visible heave, no hit, the death without a moment). Added on top of the Animator's pose, in
    /// LateUpdate (QuestDragon.Boss.cs calls ApplyHeave before the sockets are followed):
    ///  - Pinned: with each of Downed's heaves (heaveFrom .. sagAt of the clip) the chest and the neck lift its head and
    ///    shoulders, about 0.7 m at first and up to about 1.3 m, stronger the longer it lies there (pressure only: it
    ///    never gets up and nothing solves itself; THE PLAYER DOES IT).
    ///  - The grate's slam (the Dying state, when the portcullis lands: Death's first frame): the lift is driven down
    ///    in heaveSlamSeconds, as if by the falling grate; then the head, beyond the grate, jerks up once and drops
    ///    (Death's own head-down and stillness follow).
    /// From station 9 the boss is seen from behind (its head lies in the passage), so its back and its spread wings carry
    /// the moment: the back rises with each heave and the wing arms lift their tips a little ("the wing claws push"); as the
    /// grate lands the wings jerk up in a spasm and sag back flat.
    /// (Polish, 23 Nov: from behind the heaves were barely seen. They start at nearly full strength and reach it in 6 s,
    /// the wing claws push harder, the tail lashes to one side and then the other at each heave's peak, and the death's
    /// spasm is bigger and held for half a second before the wings sag.)
    /// The rotations turn about the boss's own side and forward axes in world space (so the FBX's bone axes do not matter)
    /// and touch only the boss's Spine2, Chest, Neck1, Neck3, Head, WingArm and Tail2-Tail5 bones; the young dragon and the
    /// placeholder model are left alone.
    /// </summary>
    public partial class QuestDragon
    {
        [Header("The pinned boss heaves (5.4)")]
        [Tooltip("Degrees the chest, Neck1 and the head turn at a heave's peak at full strength (negative: nose down).")]
        public float heaveSpineDegrees = 9f, heaveChestDegrees = 12f, heaveNeckDegrees = 12f, heaveHeadDegrees = -14f;
        [Tooltip("Degrees the wing arms lift their tips at a heave's peak at full strength, and in the death's spasm.")]
        public float heaveWingDegrees = 12f, deathWingDegrees = 28f;
        [Tooltip("The first heave's strength (0..1 of the full lift); it grows to 1 over heaveFullSeconds of lying pinned.")]
        public float heaveStartStrength = 0.9f, heaveFullSeconds = 6f;
        [Tooltip("The tail's lash at each heave's peak: degrees each of Tail2-Tail5 turns about the up axis at full strength (the sides alternate).")]
        public float heaveTailDegrees = 5f;
        [Tooltip("The grate drives the lift down in this many seconds as it lands.")]
        public float heaveSlamSeconds = 0.12f;
        [Tooltip("The head's jerk beyond the grate as it lands: degrees on Neck3 and Head, and its seconds (up, then down).")]
        public float deathJerkDegrees = 16f, deathJerkSeconds = 0.75f;

        private Transform heaveSpine, heaveChest, heaveNeck1, heaveNeck3, heaveHead, heaveWingL, heaveWingR;
        private readonly Transform[] heaveTail = new Transform[4];     // Tail2 .. Tail5
        private QuestDragonModel heaveModel;
        private float heaveLift;                // 0..1 of the full lift, as applied last frame
        private float heaveLash;                // the tail's lash (-1..1), as applied last frame
        /// <summary>At the grate's slam a lash under way goes limp in this many seconds (the tail is not under the grate).</summary>
        private const float HeaveLashLimpSeconds = 0.3f;
        private float pinnedAt = -1f, dyingStartedAt = -1f;

        /// <summary>The lift applied now (0..1 of the full heave): the self test and the FX may read it.</summary>
        public float HeaveLift => heaveLift;

        private void FindHeaveBones()
        {
            if (heaveModel == model) return;
            heaveModel = model;
            heaveSpine = heaveChest = heaveNeck1 = heaveNeck3 = heaveHead = heaveWingL = heaveWingR = null;
            System.Array.Clear(heaveTail, 0, heaveTail.Length);
            if (model == null || model.placeholder) return;
            // The sockets Chest and Head hang on the bones of the same name (DESIGN.md 11).
            heaveChest = model.chest != null ? model.chest.parent : null;
            heaveHead = model.head != null ? model.head.parent : null;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Neck1") heaveNeck1 = t;
                else if (t.name == "Neck3") heaveNeck3 = t;
                else if (t.name == "Spine2") heaveSpine = t;
                else if (t.name == "WingArm_L") heaveWingL = t;
                else if (t.name == "WingArm_R") heaveWingR = t;
                else if (t.name.Length == 5 && t.name.StartsWith("Tail") && t.name[4] >= '2' && t.name[4] <= '5') heaveTail[t.name[4] - '2'] = t;
            }
        }

        /// <summary>One heave of Downed (its key times, 0..1): rises from heaveFrom to heavePeakAt, holds, sags from sagAt to restFrom.</summary>
        public static float HeaveShape(float clipSeconds)
        {
            float t = Mathf.Repeat(clipSeconds, Mathf.Max(0.1f, ClipLength("Downed")));
            const float from = 0.3f, peak = 1.5f, sag = 1.95f, rest = 2.5f;     // Dragon.clips.json, Downed's keyTimes
            if (t < from || t >= rest) return 0f;
            if (t < peak) return QuestDragonFlight.Ease((t - from) / (peak - from));
            if (t < sag) return 1f;
            return 1f - QuestDragonFlight.Ease((t - sag) / (rest - sag));
        }

        /// <summary>How strong the heaves are after lying pinned 'seconds' (0..1).</summary>
        public static float HeaveStrength(float seconds, float start, float fullAfter)
        {
            return Mathf.Lerp(Mathf.Clamp01(start), 1f, Mathf.Clamp01(seconds / Mathf.Max(0.1f, fullAfter)));
        }

        /// <summary>The head's jerk as the grate lands (0..1..0 over 'seconds': a quick rise, a slower fall).</summary>
        public static float DeathJerk(float age, float seconds)
        {
            float u = age / Mathf.Max(0.05f, seconds);
            if (u <= 0f || u >= 1f) return 0f;
            return u < 0.25f ? QuestDragonFlight.EaseOut(u / 0.25f) : 1f - QuestDragonFlight.Ease((u - 0.25f) / 0.75f);
        }

        /// <summary>The wings' spasm as the grate lands (degrees as a share of deathWingDegrees): up fast, held half a second, then a sag a little below flat.</summary>
        public static float DeathWings(float age)
        {
            if (age <= 0f || age >= 2.1f) return 0f;
            if (age < 0.22f) return QuestDragonFlight.EaseOut(age / 0.22f);
            if (age < 0.5f) return 1f;
            return Mathf.Lerp(1f, -0.25f, QuestDragonFlight.Ease((age - 0.5f) / 1.1f)) * (1f - QuestDragonFlight.Ease((age - 1.7f) / 0.4f));
        }

        /// <summary>The tail's lash at a heave's peak (Downed's own seconds, 0..1..0): out fast as the heave peaks, back as it sags.</summary>
        public static float HeaveLash(float clipSeconds)
        {
            float t = Mathf.Repeat(clipSeconds, Mathf.Max(0.1f, ClipLength("Downed")));
            const float from = 1.25f, peak = 1.5f, back = 2.2f;     // around Downed's heavePeakAt (1.5) and its sag (1.95)
            if (t < from || t >= back) return 0f;
            if (t < peak) return QuestDragonFlight.EaseOut((t - from) / (peak - from));
            return 1f - QuestDragonFlight.Ease((t - peak) / (back - peak));
        }

        /// <summary>LateUpdate, after the Animator posed the boss: the heave, the slam and the jerk on top of the clip.</summary>
        private void ApplyHeave(float now, float dt)
        {
            if (move != Move.Pinned && move != Move.Dying) { pinnedAt = dyingStartedAt = -1f; heaveLift = heaveLash = 0f; return; }
            FindHeaveBones();
            if (pinnedAt < 0f) pinnedAt = now;
            float goal = 0f, lash = 0f;
            if (move == Move.Pinned && now < dyingAt - 0.08f)
            {
                float downed = ClipTime("Downed"), strength = HeaveStrength(now - pinnedAt, heaveStartStrength, heaveFullSeconds);
                goal = HeaveShape(downed) * strength;
                int heave = Mathf.FloorToInt(downed / Mathf.Max(0.1f, ClipLength("Downed")));
                lash = HeaveLash(downed) * strength * (heave % 2 == 0 ? 1f : -1f);        // to one side, then the other
            }
            bool slam = move == Move.Dying || now >= dyingAt - 0.08f;
            if (slam)
            {
                heaveLift = Mathf.MoveTowards(heaveLift, 0f, dt / Mathf.Max(0.02f, heaveSlamSeconds));
                heaveLash = Mathf.MoveTowards(heaveLash, 0f, dt / HeaveLashLimpSeconds);    // no snap back if it lands mid-lash
            }
            else
            {
                heaveLift = goal;                                       // the heave follows the clip's shape
                heaveLash = lash;
            }
            lash = heaveLash;
            float jerk = 0f, spasm = 0f;
            if (move == Move.Dying)
            {
                if (dyingStartedAt < 0f) dyingStartedAt = now;
                jerk = DeathJerk(now - dyingStartedAt - 0.1f, deathJerkSeconds);
                spasm = DeathWings(now - dyingStartedAt - 0.04f);
            }
            if (heaveLift <= 0.0001f && jerk <= 0.0001f && Mathf.Abs(spasm) <= 0.0001f && Mathf.Abs(lash) <= 0.0001f) return;
            Vector3 side = bossWrapper != null ? bossWrapper.right : Vector3.right;
            Vector3 up = bossWrapper != null ? bossWrapper.up : Vector3.up;
            if (Mathf.Abs(lash) > 0.0001f)
                foreach (Transform tail in heaveTail)
                    if (tail != null) tail.rotation = Quaternion.AngleAxis(heaveTailDegrees * lash, up) * tail.rotation;
            Vector3 ahead = bossWrapper != null ? bossWrapper.forward : Vector3.forward;
            Turn(heaveSpine, side, heaveSpineDegrees * heaveLift);
            Turn(heaveChest, side, heaveChestDegrees * heaveLift);
            Turn(heaveNeck1, side, heaveNeckDegrees * heaveLift);
            Turn(heaveNeck3, side, deathJerkDegrees * 0.6f * jerk);
            Turn(heaveHead, side, heaveHeadDegrees * heaveLift + deathJerkDegrees * 0.4f * jerk);
            float wing = heaveWingDegrees * heaveLift + deathWingDegrees * spasm;
            Vector3 centre = bossWrapper != null ? bossWrapper.position : bossPos;
            LiftWing(heaveWingL, centre, ahead, side, wing);
            LiftWing(heaveWingR, centre, ahead, side, wing);
        }

        /// <summary>Lifts a wing's tip by 'degrees' about the boss's forward axis (each wing toward its own side's up).</summary>
        private static void LiftWing(Transform arm, Vector3 centre, Vector3 ahead, Vector3 side, float degrees)
        {
            if (arm == null || Mathf.Abs(degrees) < 0.01f) return;
            float sign = Mathf.Sign(Vector3.Dot(arm.position - centre, side));     // the arm's root lies on its wing's side
            arm.rotation = Quaternion.AngleAxis(sign * degrees, ahead) * arm.rotation;
        }

        /// <summary>Lifts a bone's far end by 'degrees' (nose up for positive) about the boss's side axis, on top of its pose.</summary>
        private static void Turn(Transform bone, Vector3 side, float degrees)
        {
            if (bone == null || Mathf.Abs(degrees) < 0.01f) return;
            bone.rotation = Quaternion.AngleAxis(-degrees, side) * bone.rotation;
        }
    }
}
