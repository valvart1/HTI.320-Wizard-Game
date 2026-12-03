using System.Globalization;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The boss's living layer (polish, 23 Nov: "the movement is a bit awkward and repetitive"; on the ground it stood
    /// like a turret, in the air it moved round the yard as one rigid piece). Small procedural moves on top of the
    /// Animator's pose, in LateUpdate after the heave and the wounds and before the targets follow the sockets
    /// (QuestDragon.Boss.cs calls ApplyAlive). As in QuestDragon.Heave.cs every turn is about the boss wrapper's own up,
    /// side and forward axes in world space, so the FBX's bone axes do not matter; the Animator writes the whole pose
    /// again every frame, so nothing adds up from frame to frame.
    ///  - The head aim: Neck3, Neck5 and the head (30/30/40 %) turn the snout toward the stage's station (the player),
    ///    at most aliveAimYawMax / aliveAimPitchMax, on a spring with the head a little behind the neck, and never past
    ///    the player (the spring is held between no turn and the error, so a body that turns fast does not swing the head
    ///    beyond him). On in a rest on the ground (Idle), the armour's sway, the circling, the joins, the first part of
    ///    the bank, the glide down, a hop and the breath's wind-up up to its last 0.3 s. Faded out (aliveAimFadeSeconds)
    ///    wherever a target or the fire must stay steady: the late bank (let go gradually from 0.35 to 0.85 of it, while
    ///    the body turns toward the player) and the dive (QuestAim latches the head for Ignite), the breath, the slash, a
    ///    hit, a roar, the stun, the veer, the pin and the death; and while it is
    ///    blinded after a flare (it comes back to the player slowly after that).
    ///  - The 7 m rule (QuestGameplaySelfTest.Dragon.cs samples the clips' poses only, not this layer): every overlay in
    ///    the air or in a hop (the tail, the leg tuck, the bend, the neck lead, the wing tilt and the head aim) is scaled
    ///    down to nothing as the boss's root comes within aliveNearFull .. aliveNearFrom metres of the camera, so on the
    ///    paths near it (the climb from a mark, the leap, the joins after a pull-up or a flare, the dive's end, the hop,
    ///    the glide down) the pose is the clip's own, as sampled.
    ///  - On the ground (Idle in a rest or in the armour's sway): the neck prowls (two slow sines on Neck1-Neck3; the aim
    ///    keeps the head on the player, so the neck moves under a steady stare), the upper body shifts its weight
    ///    (Spine1/Spine2 roll; the hips stay, so the feet stay planted) and the chest breathes.
    ///  - The breath's wind-up: the chest and the head rear back and the wings lift with the inhale (the clip's time up
    ///    to fireFrom), and let go in 0.15 s as the fire starts.
    ///  - The stun: a dazed, damped head shake and a short wing twitch, the sides alternating.
    ///  - In flight: the legs tucked back while the Hover clip plays at speed (the Fly clip has its own legs), each tail
    ///    bone following the heading the one before it had aliveTailLag earlier (the tail streams along the path), and,
    ///    far up (the circle, the joins and the bank's first half, away from the camera), the spine bending into the
    ///    turn, the neck leading it and the outer wing lifting.
    ///  - The jaw opens on the screeches: the bank's first 0.6 s, the slash's first 0.5 s.
    /// Everything is a function of the time since the move began, the clip's time and the wrapper's own motion: no
    /// random numbers, so autopilot runs stay the same. Nothing here changes a time, a window or a log line; only the
    /// real model is touched (the grey box has no bones). -quest-alive-debug logs the aim four times a second and, per
    /// move, how near the camera the bones came with and without this layer ([Alive]).
    /// </summary>
    public partial class QuestDragon
    {
        [Header("The living layer (polish)")]
        [Tooltip("The head aim at the player: at most this many degrees of yaw and of pitch in all (Neck3, Neck5, Head).")]
        public float aliveAimYawMax = 40f, aliveAimPitchMax = 20f;
        [Tooltip("The head aim's spring (seconds), the head's extra lag behind the neck (seconds) and its fade in or out (seconds).")]
        public float aliveAimSeconds = 0.35f, aliveAimHeadLag = 0.15f, aliveAimFadeSeconds = 0.2f;
        [Tooltip("The snout aims this many degrees below the player's eyes (a stare down the snout, not a pointed nose).")]
        public float aliveAimBelowDegrees = 12f;
        [Tooltip("On the ground: the neck's prowl (degrees of yaw and of pitch in all), the weight shift (roll) and the breathing (chest pitch).")]
        public float aliveProwlYaw = 12f, aliveProwlPitch = 5f, aliveShiftDegrees = 2.5f, aliveBreathDegrees = 1.5f;
        [Tooltip("The breath's wind-up rears back: the chest (Spine2 and Chest together), the head and the wings, degrees at the fire's start.")]
        public float aliveRearChest = 14f, aliveRearHead = 18f, aliveRearWings = 14f;
        [Tooltip("The stun: the dazed head shake (degrees, once every so many seconds) and the wing twitch (degrees, once every so many seconds).")]
        public float aliveStunShake = 12f, aliveStunShakeSeconds = 1.3f, aliveStunTwitch = 12f, aliveStunTwitchSeconds = 1.7f;
        [Tooltip("In flight, while the Hover clip plays at speed: the legs tucked back (thigh, shin and foot, degrees).")]
        public float aliveTuckThigh = 50f, aliveTuckShin = 30f, aliveTuckFoot = 20f;
        [Tooltip("In flight on the circle: the spine's bend into a turn (degrees per degree a second of yaw rate, at most this many per bone).")]
        public float aliveBendPerYawRate = 0.08f, aliveBendMax = 6f;
        [Tooltip("In flight on the circle: the neck leads the turn by this many seconds (at most this many degrees in all); the outer wing lifts this many degrees.")]
        public float aliveNeckLead = 0.25f, aliveNeckLeadMax = 20f, aliveWingTilt = 6f;
        [Tooltip("In flight: each tail bone follows the heading of the one before it this many seconds later (at most so many degrees each).")]
        public float aliveTailLag = 0.06f, aliveTailMax = 6f;
        [Tooltip("The jaw opens to this many degrees on the screeches (the bank's first 0.6 s, the slash's first 0.5 s).")]
        public float aliveJawDegrees = 28f;
        [Tooltip("The 7 m rule: the overlays in the air and in a hop fade out as the root comes nearer the camera than aliveNearFull and are gone at aliveNearFrom (metres).")]
        public float aliveNearFrom = 14f, aliveNearFull = 16f;
        [Tooltip("After a flare's blinding the head aim comes back to the player over this many seconds.")]
        public float aliveAimReturnSeconds = 0.7f;

        private QuestDragonModel aliveModel;
        private Transform aliveSpine1, aliveSpine2, aliveChest, aliveHead, aliveJaw, aliveArmL, aliveArmR;
        private readonly Transform[] aliveNeck = new Transform[5], aliveTail = new Transform[8];
        private readonly Transform[] aliveThigh = new Transform[2], aliveShin = new Transform[2], aliveFoot = new Transform[2];
        private Vector3 aliveBoneAxis = Vector3.up;     // a bone's own axis in its local space (Neck1 toward Neck2)

        // the weights (0..1), each eased in and out
        private float aliveAimWeight, aliveGround, aliveFlight, aliveBend, aliveTuck, aliveRear, aliveJawOpen, aliveStun;
        // the aim's springs (degrees in the wrapper's frame) and their velocities
        private float aliveAimYaw, aliveAimPitch, aliveHeadYaw, aliveHeadPitch;
        private float aliveAimYawV, aliveAimPitchV, aliveHeadYawV, aliveHeadPitchV;
        private float aliveAimErrYaw, aliveAimErrPitch;     // the last measured error (for the debug line)
        private float aliveJawWas, aliveJawNow;             // the jaw's opening before and after the layer (for the debug line)
        // the wrapper's heading over the last seconds (unwrapped degrees): the tail follows it
        private const int AliveHistory = 256;
        private readonly float[] aliveHistT = new float[AliveHistory], aliveHistYaw = new float[AliveHistory];
        private int aliveHistHead, aliveHistCount;
        private float aliveYawAcc, aliveYawLast;
        private bool aliveYawValid;
        private static int aliveDebug = -1;
        private float aliveDebugNext;
        private float aliveRootDistance, aliveFar = 1f;     // the root's distance from the camera, and the 7 m rule's scale (0..1)
        // -quest-alive-debug only: the points that stand in for the mesh (every bone and socket, the wing fingers' tips)
        private Transform[] alivePoints = new Transform[0], aliveWingPoints = new Transform[0], aliveFingerEnds = new Transform[0];
        private float aliveNearBefore, aliveNearAfter;
        private Move aliveSegMove = Move.None;
        private float aliveSegFrom, aliveSegRoot, aliveSegNear, aliveSegNearBefore, aliveSegCloser, aliveSegCloserAt, aliveSegCloserD, aliveSegWingLow;

        private void FindAliveBones()
        {
            if (aliveModel == model) return;
            aliveModel = model;
            aliveSpine1 = aliveSpine2 = aliveChest = aliveHead = aliveJaw = aliveArmL = aliveArmR = null;
            System.Array.Clear(aliveNeck, 0, aliveNeck.Length);
            System.Array.Clear(aliveTail, 0, aliveTail.Length);
            System.Array.Clear(aliveThigh, 0, 2);
            System.Array.Clear(aliveShin, 0, 2);
            System.Array.Clear(aliveFoot, 0, 2);
            aliveYawValid = false;
            aliveHistCount = 0;
            if (model == null || model.placeholder) return;
            // The sockets Chest and Head hang on the bones of the same name (DESIGN.md 11): the bones are their parents.
            aliveChest = model.chest != null ? model.chest.parent : null;
            aliveHead = model.head != null ? model.head.parent : null;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                switch (n)
                {
                    case "Spine1": aliveSpine1 = t; break;
                    case "Spine2": aliveSpine2 = t; break;
                    case "Jaw": aliveJaw = t; break;
                    case "WingArm_L": aliveArmL = t; break;
                    case "WingArm_R": aliveArmR = t; break;
                    case "Thigh_L": aliveThigh[0] = t; break;
                    case "Thigh_R": aliveThigh[1] = t; break;
                    case "Shin_L": aliveShin[0] = t; break;
                    case "Shin_R": aliveShin[1] = t; break;
                    case "Foot_L": aliveFoot[0] = t; break;
                    case "Foot_R": aliveFoot[1] = t; break;
                    default:
                        if (n.Length == 5 && n.StartsWith("Neck") && n[4] >= '1' && n[4] <= '5') aliveNeck[n[4] - '1'] = t;
                        else if (n.Length == 5 && n.StartsWith("Tail") && n[4] >= '1' && n[4] <= '8') aliveTail[n[4] - '1'] = t;
                        break;
                }
            }
            if (aliveNeck[0] != null && aliveNeck[1] != null)
            {
                Vector3 axis = aliveNeck[0].InverseTransformDirection(aliveNeck[1].position - aliveNeck[0].position);
                if (axis.sqrMagnitude > 1e-8f) aliveBoneAxis = axis.normalized;
            }
            if (AliveDebugOn)
            {
                var all = new System.Collections.Generic.List<Transform>();
                var wings = new System.Collections.Generic.List<Transform>();
                var ends = new System.Collections.Generic.List<Transform>();
                foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
                {
                    if (t == model.transform) continue;
                    all.Add(t);
                    if (!t.name.StartsWith("Wing")) continue;
                    wings.Add(t);
                    // A finger's last bone (WingF1c_L ...): its tip lies about one bone length further on.
                    if (t.name.Length == 9 && t.name[4] == 'F' && t.name[6] == 'c' && t.parent != null) ends.Add(t);
                }
                alivePoints = all.ToArray();
                aliveWingPoints = wings.ToArray();
                aliveFingerEnds = ends.ToArray();
            }
        }

        private static bool AliveDebugOn
        {
            get
            {
                if (aliveDebug < 0) aliveDebug = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-quest-alive-debug") >= 0 ? 1 : 0;
                return aliveDebug == 1;
            }
        }

        /// <summary>
        /// -quest-alive-debug only: how near the camera the boss came this frame, measured on its bones, sockets and finger
        /// tips (a stand-in for the mesh, which a player cannot read), before this layer ('after' false) and after it; per
        /// move it logs the nearest point with and without the layer, how much nearer the layer brought it within 10 m,
        /// and, on the ground, the wings' lowest point above the paving (the slash's sweep).
        /// </summary>
        private void AliveMeasure(float now, Vector3 centre, bool after)
        {
            float nearest = float.PositiveInfinity, wingLow = float.PositiveInfinity;
            foreach (Transform t in alivePoints)
                if (t != null) nearest = Mathf.Min(nearest, (t.position - eye).magnitude);
            foreach (Transform t in aliveFingerEnds)
            {
                if (t == null) continue;
                Vector3 tip = t.position + (t.position - t.parent.position);
                nearest = Mathf.Min(nearest, (tip - eye).magnitude);
                wingLow = Mathf.Min(wingLow, tip.y - centre.y);
            }
            if (!after) { aliveNearBefore = nearest; return; }
            aliveNearAfter = nearest;
            foreach (Transform t in aliveWingPoints)
                if (t != null) wingLow = Mathf.Min(wingLow, t.position.y - centre.y);
            if (move != aliveSegMove)
            {
                if (aliveSegMove != Move.None && aliveSegNear < float.PositiveInfinity)
                    Debug.Log(string.Format(CultureInfo.InvariantCulture,
                        "[Alive] near {0}: {1:0.00}-{2:0.00} root at least {3:0.0} m; nearest bone point {4:0.00} m (without the layer {5:0.00}); within 10 m the layer brought it nearer by at most {6:0.00} m{7}{8}",
                        aliveSegMove, aliveSegFrom, now, aliveSegRoot, aliveSegNear, aliveSegNearBefore, aliveSegCloser,
                        aliveSegCloser > 0.005f ? string.Format(CultureInfo.InvariantCulture, " ({0:0.00}, at {1:0.00} m)", aliveSegCloserAt, aliveSegCloserD) : "",
                        aliveSegWingLow < float.PositiveInfinity ? string.Format(CultureInfo.InvariantCulture, "; the wings' lowest point {0:0.00} m above the paving", aliveSegWingLow) : ""));
                aliveSegMove = move;
                aliveSegFrom = now;
                aliveSegRoot = aliveSegNear = aliveSegNearBefore = aliveSegWingLow = float.PositiveInfinity;
                aliveSegCloser = 0f;
            }
            aliveSegRoot = Mathf.Min(aliveSegRoot, aliveRootDistance);
            aliveSegNear = Mathf.Min(aliveSegNear, nearest);
            aliveSegNearBefore = Mathf.Min(aliveSegNearBefore, aliveNearBefore);
            float closer = aliveNearBefore - nearest;
            if (nearest < 10f && closer > aliveSegCloser) { aliveSegCloser = closer; aliveSegCloserAt = now; aliveSegCloserD = nearest; }
            if (OnTheGround) aliveSegWingLow = Mathf.Min(aliveSegWingLow, wingLow);
        }

        /// <summary>LateUpdate, after the Animator, the heave and the wounds: the living layer on top of the pose.</summary>
        partial void ApplyAlive(float now, float dt)
        {
            FindAliveBones();
            if (model == null || model.placeholder || bossWrapper == null || aliveHead == null || model.head == null)
            {
                aliveAimWeight = aliveGround = aliveFlight = aliveBend = aliveTuck = aliveRear = aliveJawOpen = aliveStun = 0f;
                return;
            }
            Vector3 up = bossWrapper.up, side = bossWrapper.right, ahead = bossWrapper.forward, centre = bossWrapper.position;
            AliveRecordHeading(now);
            if (AliveDebugOn) AliveMeasure(now, centre, false);

            bool flying = Airborne || move == Move.Veer;
            bool flightClip = clip == "Hover" || clip == "Fly" || clip == "Glide";
            float speed = velocity.magnitude;
            float bankShare = move == Move.Bank ? (now - moveAt) / Mathf.Max(0.1f, launchDue - moveAt) : 0f;
            // The 7 m rule: how far from the camera the overlays in the air and in a hop may act (0 near it .. 1 far up).
            aliveRootDistance = (centre - eye).magnitude;
            float far = Mathf.Clamp01((aliveRootDistance - aliveNearFrom) / Mathf.Max(0.1f, aliveNearFull - aliveNearFrom));
            aliveFar = far;

            // ---- the weights (the ones in the air never above 'far': near the camera the pose is the clip's own)
            bool restingPose = (move == Move.Grounded || move == Move.Sway) && clip == "Idle";
            aliveGround = Mathf.MoveTowards(aliveGround, restingPose ? 1f : 0f, dt / 0.5f);
            aliveFlight = Mathf.Min(far, Mathf.MoveTowards(aliveFlight, flying && (flightClip || clip == "Dive" || clip == "TakeOff") ? 1f : 0f, dt / 0.4f));
            // The bend into turns only far up (the circle, the joins, the bank's first half), never on the ways that come
            // near the camera (the climb from a mark, the dive, the pull-up, the glide down, the veer), and a join only
            // once it is well away from the camera ('far'): the 7 m rule holds on the clips' sampled poses.
            bool bendOn = flightClip && (move == Move.Circle || move == Move.Join || (move == Move.Bank && bankShare < 0.5f));
            aliveBend = Mathf.Min(far, Mathf.MoveTowards(aliveBend, bendOn ? 1f : 0f, dt / 0.25f));
            float tuckGoal = 0f;
            if (flying && clip == "Hover" && move != Move.PullUp && move != Move.Veer)
            {
                tuckGoal = Mathf.Clamp01((speed - 3f) / 3f);
                // The legs come down again for the landing (the glide down's second half).
                if (move == Move.LandBack) tuckGoal *= landClip ? 0f : Mathf.Clamp01((0.55f - (now - moveAt) / Mathf.Max(0.1f, landSeconds)) / 0.15f);
            }
            aliveTuck = Mathf.Min(far, Mathf.MoveTowards(aliveTuck, tuckGoal, dt / 0.4f));
            // The aim: on the ground in full; in the air and in a hop it goes toward 'far' (at the fade's pace, so a hop
            // from a rest does not snap the head; the paths in the air reach the band near the camera slower than that).
            // After a blinding it comes back to the player slowly.
            bool aimOn = AliveAimOn(now, bankShare);
            bool aimOnGround = move == Move.Grounded || move == Move.Sway || move == Move.BreathWindUp;
            float aimGoal = aimOn ? (aimOnGround ? 1f : far) : 0f;
            // The bank: let go gradually from 0.35 to 0.85 of it, while the body turns toward the player, so the head is
            // handed over to the clip without a swing back (in a short bank a quick fade from a full correction swung
            // the head 30 degrees away and back); at the dive it is the clip's own.
            if (move == Move.Bank) aimGoal = Mathf.Min(aimGoal, 1f - Mathf.Clamp01((bankShare - 0.35f) / 0.5f));
            float aimFade = aimGoal > aliveAimWeight && now < Mathf.Max(flapOverrideUntil, flinchAt + 0.5f) + 1f
                ? aliveAimReturnSeconds : aliveAimFadeSeconds;
            aliveAimWeight = Mathf.MoveTowards(aliveAimWeight, aimGoal, dt / Mathf.Max(0.02f, aimFade));

            // ---- 1. the ground: the neck prowls, the weight shifts, the chest breathes
            if (aliveGround > 0.001f)
            {
                float g = aliveGround;
                float prowlYaw = aliveProwlYaw * g * (0.6f * Mathf.Sin(now * 2f * Mathf.PI / 3.3f) + 0.4f * Mathf.Sin(now * 2f * Mathf.PI / 5.1f + 1.3f));
                float prowlPitch = aliveProwlPitch * g * Mathf.Sin(now * 2f * Mathf.PI / 5.1f + 0.4f);
                for (int i = 0; i < 3; i++)
                {
                    AliveTurn(aliveNeck[i], up, prowlYaw / 3f);
                    Turn(aliveNeck[i], side, prowlPitch / 3f);
                }
                float shift = aliveShiftDegrees * g * Mathf.Sin(now * 2f * Mathf.PI / 4.6f);
                AliveTurn(aliveSpine1, ahead, shift * 0.6f);
                AliveTurn(aliveSpine2, ahead, shift * 0.4f);
                Turn(aliveChest, side, aliveBreathDegrees * g * Mathf.Sin(now * 2f * Mathf.PI / 3.2f));
            }

            // ---- 2. flight: the legs tucked, the tail along the path, the spine and the neck into the turn, the wings tilted
            if (aliveTuck > 0.001f)
            {
                for (int i = 0; i < 2; i++)
                {
                    AliveTurn(aliveThigh[i], side, aliveTuckThigh * aliveTuck);   // about the side axis: the knee swings back
                    AliveTurn(aliveShin[i], side, aliveTuckShin * aliveTuck);
                    AliveTurn(aliveFoot[i], side, aliveTuckFoot * aliveTuck);
                }
            }
            if (aliveFlight > 0.001f)
            {
                float stream = aliveFlight * Mathf.Clamp01((speed - 2f) / 4f);
                for (int i = 0; i < aliveTail.Length; i++)
                {
                    // Each bone points along the heading the one before it had aliveTailLag ago (it trails the path).
                    float rel = AliveHeadingAt(now - (i + 1) * aliveTailLag) - AliveHeadingAt(now - i * aliveTailLag);
                    rel = Mathf.Clamp(rel, -aliveTailMax, aliveTailMax) * aliveFlight;
                    rel += 1.2f * stream * Mathf.Sin(now * 2f * Mathf.PI / 1.1f - i * 0.55f);     // a slow ripple as it streams
                    AliveTurn(aliveTail[i], up, rel);
                }
            }
            if (aliveBend > 0.001f)
            {
                float bend = Mathf.Clamp(aliveBendPerYawRate * yawRate, -aliveBendMax, aliveBendMax) * aliveBend;
                AliveTurn(aliveSpine1, up, bend);
                AliveTurn(aliveSpine2, up, bend);
                AliveTurn(aliveChest, up, bend);
                float lead = Mathf.Clamp(yawRate * aliveNeckLead, -aliveNeckLeadMax, aliveNeckLeadMax) * aliveBend;
                for (int i = 0; i < aliveNeck.Length; i++) AliveTurn(aliveNeck[i], up, lead / aliveNeck.Length);
                // The outer wing up, the inner one down (a right turn, yawRate > 0: the right wing is the inner one).
                float tilt = aliveWingTilt * Mathf.Clamp(yawRate / 30f, -1f, 1f) * aliveBend;
                AliveTilt(aliveArmL, centre, ahead, side, tilt);
                AliveTilt(aliveArmR, centre, ahead, side, tilt);
            }

            // ---- 3. the head aim at the player (measured after the prowl and the bends, so the stare stays on the player)
            AliveAim(dt, up, side);

            // ---- 4. the breath's wind-up rears back (and lets go as the fire starts)
            if (move == Move.BreathWindUp)
            {
                QuestStageEntry t = AttackRow(QuestAttackKind.Breath);
                float fireFrom = t != null && t.dragon != null ? t.dragon.breathFireFrom : 1.2f;
                aliveRear = QuestDragonFlight.Ease(ClipTime(clip) / Mathf.Max(0.05f, fireFrom));
            }
            else aliveRear = Mathf.MoveTowards(aliveRear, 0f, dt / 0.15f);
            if (aliveRear > 0.001f)
            {
                Turn(aliveSpine2, side, aliveRearChest * 0.4f * aliveRear);
                Turn(aliveChest, side, aliveRearChest * 0.6f * aliveRear);
                Turn(aliveHead, side, aliveRearHead * aliveRear);
                LiftWing(aliveArmL, centre, ahead, side, aliveRearWings * aliveRear);
                LiftWing(aliveArmR, centre, ahead, side, aliveRearWings * aliveRear);
            }

            // ---- 5. the stun: a dazed head shake, a wing twitch now and then
            aliveStun = Mathf.MoveTowards(aliveStun, move == Move.Stunned && now - moveAt > 0.35f ? 1f : 0f, dt / 0.5f);
            if (aliveStun > 0.001f)
            {
                float t = Mathf.Max(0f, now - moveAt);
                float p = Mathf.Max(0.3f, aliveStunShakeSeconds);
                int k = Mathf.FloorToInt(t / p);
                float tp = t - k * p;
                float shake = aliveStunShake * aliveStun * (k % 2 == 0 ? 1f : -1f) * Mathf.Sin(tp * 2f * Mathf.PI * 2.2f) * Mathf.Exp(-3.2f * tp);
                AliveTurn(aliveNeck[2], up, shake * 0.4f);
                AliveTurn(aliveHead, up, shake * 0.6f);
                float q = Mathf.Max(0.5f, aliveStunTwitchSeconds);
                int w = Mathf.FloorToInt(t / q);
                float tq = t - w * q;
                if (tq < 0.25f)
                {
                    float twitch = aliveStunTwitch * aliveStun * Mathf.Sin(Mathf.PI * tq / 0.25f);
                    Transform arm = AliveWingOnSide(centre, side, w % 2 == 0 ? -1f : 1f);
                    LiftWing(arm, centre, ahead, side, twitch);
                }
            }

            // ---- 6. the jaw on the screeches
            bool screech = (move == Move.Bank && now - moveAt < 0.6f) || (move == Move.Swipe && now - moveAt < 0.5f);
            aliveJawOpen = Mathf.MoveTowards(aliveJawOpen, screech ? 1f : 0f, dt / (screech ? 0.1f : 0.25f));
            if (aliveJaw != null && (aliveJawOpen > 0.001f || aliveDebug > 0))
            {
                // The jaw's opening now: its bone's axis against the head's (parallel at rest), signed about the head's
                // side axis (positive: the jaw's tip down, open).
                Vector3 hinge = Vector3.Cross(model.head.up, model.head.forward).normalized;
                float open = Vector3.SignedAngle(aliveHead.rotation * aliveBoneAxis, aliveJaw.rotation * aliveBoneAxis, hinge);
                float more = Mathf.Max(0f, aliveJawDegrees - Mathf.Max(0f, open)) * aliveJawOpen;
                if (more > 0.01f && hinge.sqrMagnitude > 1e-6f) aliveJaw.rotation = Quaternion.AngleAxis(more, hinge) * aliveJaw.rotation;
                aliveJawWas = open;
                aliveJawNow = Vector3.SignedAngle(aliveHead.rotation * aliveBoneAxis, aliveJaw.rotation * aliveBoneAxis, hinge);
            }

            if (AliveDebugOn) AliveMeasure(now, centre, true);
            AliveDebug(now, speed);
        }

        /// <summary>Whether the head aims at the player now (see the class summary for where it is off, and why).</summary>
        private bool AliveAimOn(float now, float bankShare)
        {
            // Blinded by a flare (the thrash after it, or the flinch): it does not stare at the player.
            if (now < flapOverrideUntil || now - flinchAt < 0.5f) return false;
            switch (move)
            {
                case Move.Grounded:
                case Move.Sway:
                    return clip == "Idle";              // not over a hit, a roar's snap or the breath's last fire
                case Move.LandBack:
                    return now - moveAt > 0.5f && clip != "Dive";     // not in the flinch as it turns down (after a flare it is blinded)
                case Move.Circle:
                case Move.Join:
                case Move.Hop:
                    return clip != "Dive" && clip != "Roar";
                case Move.Bank:
                    return bankShare < 0.85f;           // let go before the dive (the head target must be steady; see the weight)
                case Move.BreathWindUp:
                    return launchDue - now > 0.3f + aliveAimFadeSeconds;    // off for the wind-up's last 0.3 s: the fire leaves the mouth
                default:
                    return false;
            }
        }

        /// <summary>The head aim: measures where the snout points and where the player is, and turns Neck3, Neck5 and the head toward him.</summary>
        private void AliveAim(float dt, Vector3 up, Vector3 side)
        {
            Transform socket = model.head;
            Quaternion inv = Quaternion.Inverse(bossWrapper.rotation);
            Vector3 snout = inv * socket.forward;
            Vector3 toEye = inv * (eye - socket.position);
            float eyeYaw = AliveYawOf(toEye);
            float errYaw = Mathf.DeltaAngle(AliveYawOf(snout), eyeYaw);
            float errPitch = AlivePitchOf(toEye) - aliveAimBelowDegrees - AlivePitchOf(snout);
            // The player behind it (a turn on the circle): no aim, rather than a head flipping from one shoulder to the other.
            float behind = 1f - Mathf.Clamp01((Mathf.Abs(eyeYaw) - 100f) / 50f);
            aliveAimErrYaw = errYaw;
            aliveAimErrPitch = errPitch;
            float goalYaw = Mathf.Clamp(errYaw, -aliveAimYawMax, aliveAimYawMax) * behind;
            float goalPitch = Mathf.Clamp(errPitch, -aliveAimPitchMax, aliveAimPitchMax) * behind;
            float s = Mathf.Max(0.02f, aliveAimSeconds), h = Mathf.Max(0.02f, aliveAimHeadLag);
            aliveAimYaw = AliveNotPast(Mathf.SmoothDamp(aliveAimYaw, goalYaw, ref aliveAimYawV, s, Mathf.Infinity, dt), errYaw, ref aliveAimYawV);
            aliveAimPitch = AliveNotPast(Mathf.SmoothDamp(aliveAimPitch, goalPitch, ref aliveAimPitchV, s, Mathf.Infinity, dt), errPitch, ref aliveAimPitchV);
            aliveHeadYaw = AliveNotPast(Mathf.SmoothDamp(aliveHeadYaw, aliveAimYaw, ref aliveHeadYawV, h, Mathf.Infinity, dt), errYaw, ref aliveHeadYawV);
            aliveHeadPitch = AliveNotPast(Mathf.SmoothDamp(aliveHeadPitch, aliveAimPitch, ref aliveHeadPitchV, h, Mathf.Infinity, dt), errPitch, ref aliveHeadPitchV);
            float w = aliveAimWeight;
            if (w <= 0.001f) return;
            float ny = aliveAimYaw * w, np = aliveAimPitch * w, hy = aliveHeadYaw * w, hp = aliveHeadPitch * w;
            AliveTurn(aliveNeck[2], up, 0.3f * ny);
            Turn(aliveNeck[2], side, 0.3f * np);
            AliveTurn(aliveNeck[4], up, 0.3f * ny);
            Turn(aliveNeck[4], side, 0.3f * np);
            AliveTurn(aliveHead, up, 0.4f * hy);
            Turn(aliveHead, side, 0.4f * hp);
        }

        /// <summary>
        /// The aim's spring held between no turn and the error now (degrees): the head never turns past the player. When
        /// the body turns toward him faster than the spring follows, the turn shrinks with the error instead of lagging.
        /// </summary>
        private static float AliveNotPast(float value, float error, ref float velocity)
        {
            float held = Mathf.Clamp(value, Mathf.Min(0f, error), Mathf.Max(0f, error));
            if (held != value) velocity = 0f;
            return held;
        }

        /// <summary>Records the wrapper's heading (unwrapped degrees about the world's up) for the tail.</summary>
        private void AliveRecordHeading(float now)
        {
            Vector3 f = bossWrapper.forward;
            if (f.x * f.x + f.z * f.z < 1e-4f) f = -bossWrapper.up;     // nose straight up or down: its belly says the heading
            float yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            if (!aliveYawValid)
            {
                aliveYawValid = true;
                aliveYawLast = aliveYawAcc = yaw;
                aliveHistCount = 0;
            }
            aliveYawAcc += Mathf.DeltaAngle(aliveYawLast, yaw);
            aliveYawLast = yaw;
            aliveHistHead = (aliveHistHead + 1) % AliveHistory;
            aliveHistT[aliveHistHead] = now;
            aliveHistYaw[aliveHistHead] = aliveYawAcc;
            aliveHistCount = Mathf.Min(AliveHistory, aliveHistCount + 1);
        }

        /// <summary>The wrapper's heading at time 't' (unwrapped degrees; the oldest one kept before that).</summary>
        private float AliveHeadingAt(float t)
        {
            if (aliveHistCount == 0) return aliveYawAcc;
            int i = aliveHistHead;
            float newerT = aliveHistT[i], newerYaw = aliveHistYaw[i];
            if (t >= newerT) return newerYaw;
            for (int n = 1; n < aliveHistCount; n++)
            {
                int j = (aliveHistHead - n + AliveHistory) % AliveHistory;
                float tj = aliveHistT[j], yj = aliveHistYaw[j];
                if (tj <= t) return Mathf.Lerp(yj, newerYaw, Mathf.Clamp01((t - tj) / Mathf.Max(1e-5f, newerT - tj)));
                newerT = tj;
                newerYaw = yj;
            }
            return newerYaw;
        }

        /// <summary>The wing arm on one side of the body (+1 its right, the wrapper's +x; -1 its left), found by where it is.</summary>
        private Transform AliveWingOnSide(Vector3 centre, Vector3 side, float sign)
        {
            if (aliveArmL == null) return aliveArmR;
            if (aliveArmR == null) return aliveArmL;
            return Mathf.Sign(Vector3.Dot(aliveArmR.position - centre, side)) == Mathf.Sign(sign) ? aliveArmR : aliveArmL;
        }

        /// <summary>Tilts a wing for a turn: 'degrees' > 0 (a right turn) drops the right wing and lifts the left one.</summary>
        private static void AliveTilt(Transform arm, Vector3 centre, Vector3 ahead, Vector3 side, float degrees)
        {
            if (arm == null) return;
            float onRight = Mathf.Sign(Vector3.Dot(arm.position - centre, side));
            LiftWing(arm, centre, ahead, side, -onRight * degrees);
        }

        /// <summary>Turns a bone by 'degrees' about a world axis through its own pivot (on top of its pose).</summary>
        private static void AliveTurn(Transform bone, Vector3 axis, float degrees)
        {
            if (bone == null || Mathf.Abs(degrees) < 0.01f) return;
            bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
        }

        private static float AliveYawOf(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

        private static float AlivePitchOf(Vector3 v) => Mathf.Atan2(v.y, Mathf.Sqrt(v.x * v.x + v.z * v.z)) * Mathf.Rad2Deg;

        /// <summary>-quest-alive-debug: four times a second, the living layer's state (diagnostics only, not a [Quest] line).</summary>
        private void AliveDebug(float now, float speed)
        {
            if (!AliveDebugOn || now < aliveDebugNext) return;
            if (aliveDebugNext == 0f && bossWrapper != null)
            {
                Quaternion inv = Quaternion.Inverse(bossWrapper.rotation);
                Vector3 c = bossWrapper.position;
                string X(Transform t) => t != null ? (inv * (t.position - c)).ToString("F2") : "none";
                Debug.Log("[Alive] bones (wrapper frame): WingArm_L " + X(aliveArmL) + " WingArm_R " + X(aliveArmR) + " Foot_L " + X(aliveFoot[0]) +
                          " Foot_R " + X(aliveFoot[1]) + " Head " + X(aliveHead) + " Jaw " + X(aliveJaw) + " bone axis " + aliveBoneAxis.ToString("F2"));
            }
            aliveDebugNext = now + 0.25f;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[Alive] {0:0.00} {1} {2} aim {3:0.00} err {4:0} {5:0} applied {6:0} {7:0} ground {8:0.00} flight {9:0.00} bend {10:0.00} tuck {11:0.00} rear {12:0.00} jaw {13:0.00} ({17:0}->{18:0}) stun {14:0.00} speed {15:0.0} yawRate {16:0} root {19:0.0} m far {20:0.00} near {21:0.00}/{22:0.00} m",
                now, move, clip, aliveAimWeight, aliveAimErrYaw, aliveAimErrPitch, aliveAimYaw * aliveAimWeight, aliveAimPitch * aliveAimWeight,
                aliveGround, aliveFlight, aliveBend, aliveTuck, aliveRear, aliveJawOpen, aliveStun, speed, yawRate, aliveJawWas, aliveJawNow,
                aliveRootDistance, aliveFar, aliveNearBefore, aliveNearAfter));
        }
    }
}
