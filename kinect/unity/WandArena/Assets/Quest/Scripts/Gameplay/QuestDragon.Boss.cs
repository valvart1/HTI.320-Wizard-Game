using System.Collections.Generic;
using System.Globalization;
using KinectWand;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The big dragon of Act III (QUEST-SPEC-ACTS-2-3.md 5.0-5.4, 8.2; phase 3: the long fight): one state machine over
    /// the five phases, the numbers from the stage rows, every key time measured on the clip, the flight from
    /// QuestDragonFlight. Every hit is a step of its stage: the step's attack (QuestStepEntry.attack) decides what the
    /// dragon does next, so the same moves serve every phase (QuestDragon.Fight.cs: its health, the player's ward, the
    /// rage's order and pace, which target each step aims at).
    ///
    ///  - DragonFire (Begin): a roar; it comes in from DragonSky (Hover, then Land; through the level's pass point when
    ///    DragonSky has one: the hole it smashes in the yard's right-hand wall, QuestDragonFlight.ArrivalPassName, flying
    ///    there on Dive with its wings folded and spreading them on Hover ArrivalUnfoldPast metres past it; the root
    ///    touches DragonLand at Land's touchdownAt: dust and a shake), roars (Roar; the step goes live at roarFrom:
    ///    Landed) and breathes, its breaths (the fight plan's). A breath: the wind-up is FireBreath up to fireFrom (the inhale and the
    ///    throat's glow; 1.2 s, the first breath of a run and every one after a miss or from Hint on 2.4 s at half
    ///    speed), then the fire (AttackStarted(Breath, 1.4 s)): its stream holds at a faint shimmer 1 m short of the
    ///    ward (FX) and reaches the ward only when the window closes unanswered, landsBeforeFireEnds (0.6 s) before the
    ///    fire stops (WardHit); a gesture under way holds it (the sustain at Animator speed 0.2) up to holdMax.
    ///    Answered, the fire turns back into its mouth at once (AttackEnded(Breath, true); in the wind-up at the fire's
    ///    start + keptDelay): it chokes (GetHit, the recoil), then the next step goes live (Rested) and it breathes again
    ///    rest later. Unanswered, it breathes again rest after the fire stops. Its end move follows the next phase the
    ///    run plays (QuestFightPlan.ExitBefore; QuestDragon.Exit.cs): before the armour or the rage it is Stunned until
    ///    that phase goes live; before the dive or the portcullis it reels and shrieks first, then takes off.
    ///  - DragonArmour: it shakes off the stun (Raging, Roar), then sways (Idle and a slow turn of the body), snapping
    ///    now and then. A plate step (no attack) is open while it stands: Disintegration on its chest shatters the next
    ///    group of plates (FX) and it reels (the recoil). A slash step (Swipe): it rears and raises a wing (the wind-up,
    ///    1.0 s; 1.8 s at the Hint speed), then slashes: a crescent of fire flies from its wing hand to the ward
    ///    (AttackStarted(Swipe, 1.2 s)); the Shield throws it back to its chest (AttackEnded(Swipe, true); reboundSeconds),
    ///    where it splashes off the armour (no damage); unanswered it bursts on the ward (WardHit) and it slashes again
    ///    rest later. After the last plate: GetHit (Hit), the shriek (Raging, Roar to roarTo), then the end move of the
    ///    next phase played: before the dive the take-off (TakingOff; the lift from airborneAt) and the climb onto its
    ///    circle (Circling); before the rage Stunned; before the portcullis the take-off, the rise and the veer.
    ///  - DragonDive (Begin, after the reaction): it circles over the yard (Hover; QuestDragonFlight.Circle from the
    ///    DragonOrbit anchors) so that it reaches the back of its circle (DragonDiveStart's side) circleSeconds (4 s)
    ///    after the stage went live: a cast is Busy in its first busyCircleSeconds and kept in the last keepBefore. The
    ///    wind-up (1.0 s) is the bank and the turn of its head to the player; the dive (Dive) follows a curve to
    ///    DragonPullUp in 3.0 s (4.5 s at the Hint speed). Unanswered: it brakes there (a gesture under way holds it
    ///    hovering up to holdMax) and rakes the ward as it pulls up with a roar and a gust (PullingUp; WardHit(Dive),
    ///    AttackEnded(Dive, false)), climbs back round to the back of its circle and dives again rest (4 s) after the
    ///    pull-up. Answered: the flare (AttackEnded(Dive, true); at once in the dive, at the dive's start + keptDelay
    ///    from the wind-up). A flare that does not end the phase blinds it: it veers off, climbs back and dives again (the
    ///    next step goes live blindedSeconds after the flare). The last (its end move follows the next phase played):
    ///    before the rage it crash-lands in the yard (LandBack, hard) and lies Stunned, wounded, until the rage; before
    ///    the portcullis it veers into the gatehouse.
    ///  - DragonRage: it rises in fury (Raging, Roar) and attacks, its attacks (the fight plan's: the breath, the slash
    ///    and the dive) in the run's order, faster each time (QuestDragon.Fight.cs). A dive is a leap: TakeOff from the
    ///    ground, the climb straight to the back of its circle (leapSeconds), the bank and the dive; a flare and it flies
    ///    back down to its landing (LandBack) before a ground attack; a rake and it climbs back to dive again. Its end
    ///    (before the portcullis): a last dive's flare and, blinded, it veers right into the gatehouse (still Diving),
    ///    Crash (Crashing; the impact at crashImpactAt on the clip, sliding to DragonCrash by the clip's end: its Chest
    ///    under the arch), then Pinned (Downed); ended on the ground, it reels, shrieks, takes off, rises and veers in.
    ///  - DragonPortcullis: Pinned, Downed at the speed that makes one heave the row's heaveSeconds (FX builds the
    ///    embers and the cough on the clip); no attack. The success (SpellSucceeded on Portcullis; FX breaks the chain
    ///    that holds the portcullis and drops it, decision 48): Dying when it lands, DyingAfter (1.7 s) later, Death; Dead at its end.
    ///
    /// No wind-up begins while the player is away or untracked (and tracked again for 1 s), nor while the ward is broken
    /// (the knockback); an attack under way then fades (the fire stops; the slash gutters; the dive breaks off),
    /// counting nothing. Nothing ends a phase but the player's right results or the operator's skip (THE PLAYER DOES
    /// IT). It moves the dragon's wrapper and the boss's target roots (DragonBreath, DragonChest, DragonHead) with the
    /// Mouth, Chest and Head sockets.
    /// </summary>
    public partial class QuestDragon
    {
        [Header("The big dragon (Act III)")]
        [Tooltip("Its drop out of the dark (Hover) before Land starts; it touches down at Land's touchdownAt after this.")]
        public float bossApproachSeconds = 1.4f;
        [Tooltip("From the end of the roar on landing to the first wind-up.")]
        public float bossFirstWindUpDelay = 0.4f;
        [Tooltip("One loop of its circling over the yard (the speed it circles at between dives and in the reaction).")]
        public float circleLoopSeconds = 9f;
        [Tooltip("+1: it circles left side, back, right side, front (a right-hand turn seen from above); -1 the other way.")]
        public float circleDirection = 1f;
        [Tooltip("Up and down while it circles (metres, seconds).")]
        public float circleBobMetres = 0.5f, circleBobSeconds = 3.7f;
        [Tooltip("The climb from the lift-off (TakeOff's airborneAt) onto its circle.")]
        public float climbSeconds = 3.0f;
        [Tooltip("At its pull-up: braking, the roar and the gust, before it climbs away.")]
        public float pullUpSeconds = 1.0f;
        /// <summary>The crash's slide as built (the self test measures the veer with it).</summary>
        public const float DefaultCrashSlideMetres = 4f;
        [Tooltip("It hits the ground this far short of DragonCrash and slides the rest (Crash: impactAt to its end). Far enough that the wings it flares as it is blinded stay clear of the gatehouse.")]
        public float crashSlideMetres = DefaultCrashSlideMetres;
        [Tooltip("The walk to the gatehouse waits this long after Crash's impactAt, so the impact is seen from the yard's station.")]
        public float crashHoldSeconds = 0.6f;
        [Tooltip("The armour phase: the body turns this far each way, once in this many seconds.")]
        public float swayDegrees = 7f, swaySeconds = 5.5f;
        [Tooltip("The armour phase: a snap (part of a Roar) this often.")]
        public float snapSeconds = 8f;
        [Tooltip("Roll into a turn: degrees per degree a second of turning, at most maxBank.")]
        public float bankPerYawRate = 0.45f, maxBank = 32f;

        [Header("The long fight (phase 3)")]
        [Tooltip("A hit (a breath turned back, a plate shattered, a slash thrown back): GetHit at this speed.")]
        public float recoilSpeed = 1.1f;
        [Tooltip("The rage's leap: from the lift-off (TakeOff's airborneAt) to the back of its circle, before the rage's pace.")]
        public float leapSeconds = 2.6f;
        [Tooltip("Back down to its landing after a flare or a rake in the rage: the glide to above the landing, before Land's last part.")]
        public float landBackSeconds = 1.8f;
        [Tooltip("The dive's end: the blinded glide down before it slams into the yard.")]
        public float hardLandingSeconds = 1.3f;
        [Tooltip("After a dive's flare that does not end the phase: the blinded thrash before its next step goes live.")]
        public float blindedSeconds = 1.0f;
        [Tooltip("A fire slash flies in a flat arc this high above the straight line (metres).")]
        public float slashArc = 0.9f;

        private enum Move
        {
            None, Approach, Grounded, BreathWindUp, Breath, Stunned, ShakeOff, Sway, Shatter, Shriek, TakeOff, Circle, Join,
            Bank, Dive, PullUp, Veer, Pinned, Dying, Dead,
            // phase 3, the long fight
            Recoil, SwipeWindUp, Swipe, LandBack, Fury,
            // polish: a short flap-hop between two stand marks in a rest (the state stays Idle, no [Quest] line)
            Hop,
        }

        // ---------------------------------------------------------------- the polish contract (shared by its packages)

        /// <summary>True while the boss flap-hops between stand marks in a rest (Move.Hop; its state stays Idle).
        /// The FX keys its light dust on it instead of the heavy touchdown.</summary>
        public bool Hopping => move == Move.Hop;

        /// <summary>The dragon's Animator has this clip (QuestStageRows.ClipNames lists every state the dragon asset builds).
        /// New clips (Fly, Glide, GetHitB, FireBreathB) are used only when present, so the code works before and after the
        /// model is rebuilt.</summary>
        private static bool HasClip(string name) => System.Array.IndexOf(QuestStageRows.ClipNames, name) >= 0;

        /// <summary>The clip for forward flight: Fly once the model has it, else Hover.</summary>
        private static string FlightClip => HasClip("Fly") ? "Fly" : "Hover";

        /// <summary>QuestDragon.Alive.cs: the living layer on top of the Animator's pose (head aim, breathing, flight pose).
        /// Called in LateUpdate after the heave and the wounds, before the sockets are followed.</summary>
        partial void ApplyAlive(float now, float dt);

        private bool bossActive;            // the big dragon plays (from DragonFire's Begin, or a later stage's)
        private Move move = Move.None;
        private float moveAt;
        private QuestStage bossStage = QuestStage.Victory;
        private Transform bossWrapper, sky, landing, pullUpAnchor, crashAnchor, diveStartAnchor;
        private QuestTarget[] mouthTargets = new QuestTarget[0], chestTargets = new QuestTarget[0], headTargets = new QuestTarget[0];
        private QuestDragonFlight.Circle circle;
        private Vector3 eye;                // the stage's station (the camera)
        private Vector3 bossPos;            // the wrapper's pose (kept also without a model)
        private Quaternion bossRot = Quaternion.Euler(0f, 180f, 0f);
        private Vector3 lastPos, velocity;
        private float lastYaw, yawRate;
        private Quaternion blendFrom;
        private float blendAt = -10f, blendSeconds = BlendSeconds;
        private const float BlendSeconds = 0.35f;

        private bool phaseDone;             // the boss stage's last step is answered: the dragon plays the phase's end
        private bool answerLast;            // the answer still to be turned back (kept, in the wind-up) is the phase's last
        private bool stunAfterArrival, landedRaised, snapping, waitingForPlayer, joinOnCircle, leaping, leapJoin, furyPending, hardLanding;
        private bool restedPending;         // raise Rested (the next step goes live) when the recoil or the landing is over
        private float restedAt = float.PositiveInfinity;    // ... or at this time (after a dive's flare)
        private float fireEndAt, dyingAt = float.PositiveInfinity, nextSnapAt, airborneAt;
        private float circleAngle, circleSpeed;        // radians, radians a second along circle.dir
        private float joinAt, joinSeconds, joinTheta0, joinDelta, joinM0, joinM1;
        private Vector3 pathFrom, pathM0, pathTo, pathM1;
        private float bankYaw0, bankYaw1;
        private Vector3 bankFrom, bankVelocity, diveFrom, pullFrom, impact;
        private float diveSeconds, veerSeconds, veerTotal;
        private float recoverSide = 1f;
        // polish (23 Nov): the dives take turns through the plan's variants (the table's diveOrder; a counter: never at random)
        private int diveCount;                          // dives launched so far: the next one is Variant(diveCount, diveOrder)
        private QuestDragonFlight.DiveVariant diveVar = QuestDragonFlight.DiveVariants[0];  // the dive under way (or banking)
        private Vector3 bankTip, arriveVelocity;        // the bank's fall into the dive; the velocity a join arrived with
        private float bankEndPitch = 30f, bankTurn = 1f, diveRoll0;
        private float joinAngle;                        // where on the circle a flight join ends (NaN: off it, at an off-circle dive's start)
        private bool joinBack;                          // this flight join takes it back onto its circle (no dive at its end)
        private int takeOffCount, hitCount, breathCount, idleCount;
        private string hitClip = "GetHit", breathClip = "FireBreath";
        private float flapSpeed = 1f, flapOverrideUntil = -10f, flapOverrideSpeed = 1.6f;
        private float flinchAt = -10f, flinchSide = 1f, kickAt = -10f, kickSide = 1f, tumbleAt;
        /// <summary>A take-off starts this far into TakeOff (its crouch, not the Idle frame before it).</summary>
        public const float TakeOffOffset = 0.35f;
        /// <summary>The slash's strike: the Roar nearly holds (this speed) for its first seconds, so the wing's cut is seen, not the roar's lunge.</summary>
        private const float SlashRoarSlow = 0.25f, SlashRoarSlowSeconds = 0.45f;
        private Vector3 landFrom, landM0;
        private float landSeconds, landOffset;
        private bool landClip, landTouched;
        // the fire slash (Swipe)
        private Vector3 slashFrom, slashPoint, slashBackFrom;
        private bool slashFlying, slashReturning;
        private float slashBackAt;

        private float BaseOmega => 2f * Mathf.PI / Mathf.Max(2f, circleLoopSeconds);
        private Vector3 diveStartPos;       // DragonDiveStart's position (or -quest-dragon-orbit's)
        private bool hasDiveStart;
        private float BackAngle => hasDiveStart ? QuestDragonFlight.AngleOf(circle, diveStartPos) : 0f;

        /// <summary>The ward of the stage being played (QuestLevel.WardPoint: 1.5 m before the station's camera).</summary>
        public Vector3 Ward => ward;

        /// <summary>A fire slash is in the air (flying at the ward, or thrown back to the dragon's chest): FX draws it at SlashPoint.</summary>
        public bool SlashLive => bossActive && (slashFlying || slashReturning);

        /// <summary>Where the fire slash is now (world).</summary>
        public Vector3 SlashPoint => slashPoint;

        /// <summary>The fire slash was thrown back by the Shield and flies back to the dragon.</summary>
        public bool SlashReturning => slashReturning;

        /// <summary>The slash's way: from where it left the wing to the ward (FX orients the crescent along it).</summary>
        public Vector3 SlashFrom => slashFrom;

        /// <summary>
        /// The text of a Busy cast while the dragon is between attacks (2.4, 2.6): "Wait for it to dive ..." while it
        /// takes off and circles before a dive, "Wait for its fire ..." in a rest before a breath or a slash; "" otherwise
        /// (the HUD has "Wait for the dragon ..." for a reaction).
        /// </summary>
        public string WaitText
        {
            get
            {
                if (!bossActive) return Playing && State == QuestDragonState.Idle ? "Wait for its fire ..." : "";
                if (phaseDone || knockback) return "";
                switch (StepAttack)
                {
                    case QuestAttackKind.Dive:
                        return move == Move.TakeOff || move == Move.Circle || move == Move.Join || move == Move.PullUp || move == Move.LandBack ||
                               move == Move.Recoil || move == Move.Grounded || move == Move.Hop || move == Move.Fury ? "Wait for it to dive ..." : "";
                    case QuestAttackKind.Breath:
                    case QuestAttackKind.Swipe:
                        return move == Move.Grounded || move == Move.Hop || move == Move.Recoil || move == Move.LandBack || move == Move.Fury || move == Move.ShakeOff
                            ? "Wait for its fire ..." : "";
                    default:
                        return "";
                }
            }
        }

        /// <summary>
        /// The blinded veer and Crash up to its impactAt + crashHoldSeconds (5.3; polish, 22 Nov: "the crash does not
        /// land"): the walk to the gatehouse waits for it (QuestDirector.Flow.cs), so the camera stands still at the
        /// yard's station when the dragon hits the ground and FX's dust, stones, sound and shake go off. Also through a
        /// gatehouse exit from the ground (QuestDragon.Exit.cs: the hit, the shriek, the take-off and the rise first).
        /// </summary>
        public bool CrashHeld
        {
            get
            {
                if (bossActive && gatehouseExit) return true;
                if (!bossActive || move != Move.Veer) return false;
                if (clip != "Crash") return true;
                float impactAt = row != null && row.dragon != null ? row.dragon.crashImpactAt : 0.5f;
                return ClipTime("Crash") < impactAt + crashHoldSeconds;
            }
        }

        /// <summary>
        /// A step answered before its attack's effect (a Shield in the wind-up, a thrust kept for the dive): the fire has
        /// not yet been turned back, the slash not yet thrown back, the dive not yet flared. A boss reaction counts its
        /// seconds from the turn-back, not from the result (QuestDirector.Flow.cs; polish, 22 Nov).
        /// </summary>
        public bool AnswerPending => bossActive && Answered &&
                                     (move == Move.BreathWindUp || move == Move.Breath || move == Move.SwipeWindUp || (move == Move.Swipe && !slashReturning) ||
                                      move == Move.Bank || move == Move.Dive);

        // ---------------------------------------------------------------- the window and the timing (QuestDirector, the autopilot)

        private QuestWindow BossWindow
        {
            get
            {
                if (Answered || phaseDone || knockback) return QuestWindow.Closed;
                float now = Time.unscaledTime;
                QuestAttackKind k = StepAttack;
                switch (move)
                {
                    case Move.BreathWindUp:
                    case Move.SwipeWindUp:
                    case Move.Bank:
                        return QuestWindow.WindUp;
                    case Move.Breath:
                    case Move.Dive:
                        return QuestWindow.Flight;      // until it lands, or its hold ends
                    case Move.Swipe:
                        return slashReturning ? QuestWindow.Closed : QuestWindow.Flight;
                    case Move.Grounded:
                    case Move.Hop:          // a flap-hop between its stand marks in a rest: the same as standing
                        if (k == QuestAttackKind.None) return QuestWindow.Flight;
                        return (k == QuestAttackKind.Breath || k == QuestAttackKind.Swipe) && PlayerReady
                            ? QuestDragonFlight.CircleWindow(now, windUpDue, KeepBefore) : QuestWindow.Closed;
                    case Move.ShakeOff:
                    case Move.Sway:
                        return k == QuestAttackKind.None ? QuestWindow.Flight : QuestWindow.Closed;     // a plate: open while it stands
                    case Move.TakeOff:
                    case Move.Circle:
                    case Move.Join:
                    case Move.PullUp:
                        return k == QuestAttackKind.Dive && !waitingForPlayer && PlayerReady
                            ? QuestDragonFlight.CircleWindow(now, windUpDue, KeepBefore) : QuestWindow.Closed;
                    default:
                        return QuestWindow.Closed;
                }
            }
        }

        private float BossSecondsToWindUp
        {
            get
            {
                if (phaseDone || knockback || windUpDue == float.PositiveInfinity || !PlayerReady) return float.PositiveInfinity;
                QuestAttackKind k = StepAttack;
                bool waits = ((move == Move.Grounded || move == Move.Hop) && (k == QuestAttackKind.Breath || k == QuestAttackKind.Swipe)) ||
                             (k == QuestAttackKind.Dive && !waitingForPlayer &&
                              (move == Move.TakeOff || move == Move.Circle || move == Move.Join || move == Move.PullUp));
                return waits ? Mathf.Max(0f, windUpDue - Time.unscaledTime) : float.PositiveInfinity;
            }
        }

        private float BossSecondsToLand => (move == Move.Breath || move == Move.Dive || (move == Move.Swipe && !slashReturning)) && !Answered
            ? landAt - Time.unscaledTime : float.PositiveInfinity;

        // ---------------------------------------------------------------- the stages begin

        private void OnEnable()
        {
            if (events == null) return;
            events.StepChanged += OnBossStepChanged;
            events.StageChanged += OnBossStageChanged;
            events.SpellSucceeded += OnBossSpell;
        }

        private void OnDisable()
        {
            if (events == null) return;
            events.StepChanged -= OnBossStepChanged;
            events.StageChanged -= OnBossStageChanged;
            events.SpellSucceeded -= OnBossSpell;
        }

        /// <summary>
        /// A step goes live: a Single stage of the boss (the portcullis) begins with it; in an attack stage it is the
        /// step the dragon's next attack answers (the attack stages begin with the director's Begin).
        /// </summary>
        private void OnBossStepChanged(QuestStage stage, int step, int steps)
        {
            QuestStageEntry r = events != null && events.spells != null ? events.spells.Stage(stage) : null;
            if (r == null || !r.usesDragon || r.act < 2) return;
            if (r.kind != QuestStageKind.Attack)
            {
                BeginBoss(stage, r);
                return;
            }
            if (bossActive && stage == bossStage) FightStepLive(step);      // QuestDragon.Fight.cs
        }

        /// <summary>The portcullis brought down: the dragon's death follows (the success of a Single stage).</summary>
        private void OnBossSpell(QuestCast cast)
        {
            if (!bossActive || cast.target == null) return;
            float now = Time.unscaledTime;
            if (cast.target.stage == QuestStage.DragonPortcullis && dyingAt == float.PositiveInfinity)
            {
                QuestStageEntry r = events.spells != null ? events.spells.Stage(QuestStage.DragonPortcullis) : row;
                dyingAt = now + QuestDragonFlight.DyingAfter(r);
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] dragon: the portcullis lands on it in {0:0.0} s", dyingAt - now));
            }
        }

        /// <summary>A stage of the big dragon begins (once per stage): it goes on from wherever it is.</summary>
        private void BeginBoss(QuestStage s, QuestStageEntry r)
        {
            if (level == null || r == null) return;
            if (bossActive && bossStage == s) return;
            float now = Time.unscaledTime;
            bool first = !bossActive;
            bossStage = s;
            stage = s;
            row = r;
            wand = WandInput.Instance;
            fightStep = 0;
            QuestStepEntry step = r.Step(0);
            Kind = step != null ? step.attack : QuestAttackKind.None;
            FirstWindUpBegan = false;
            Answered = false;
            afterMiss = false;
            holding = false;
            waitingForPlayer = false;
            phaseDone = false;
            answerLast = false;
            restedPending = false;
            restedAt = float.PositiveInfinity;
            leaping = furyPending = false;
            knockback = false;
            slashFlying = slashReturning = false;
            turnBackAt = float.PositiveInfinity;
            if (s != QuestStage.DragonPortcullis) ResetExit();     // the portcullis keeps a gatehouse exit still under way (QuestDragon.Exit.cs)
            ward = level.WardPoint(r.station, r.wardMetres);
            eye = r.station >= 0 && r.station < level.stations.Length && level.stations[r.station] != null
                ? level.stations[r.station].position : ward + Vector3.back * Mathf.Max(0.1f, r.wardMetres);
            if (first) ActivateBoss(r);
            BossPhaseBegins(s, r);      // QuestDragon.Fight.cs: the phase's health, the targets, the stats' snapshot
            Debug.Log("[Quest] dragon: " + s + " begins (" + move + ")");
            UseDiveOrder(s);            // QuestDragon.Exit.cs: the dives' variants for this phase (the table's diveOrder)
            switch (s)
            {
                case QuestStage.DragonFire: StartArrival(now); break;
                case QuestStage.DragonArmour: StartArmour(now); break;
                case QuestStage.DragonDive: StartDive(now); break;
                case QuestStage.DragonRage: StartRage(now); break;
                case QuestStage.DragonPortcullis: StartPortcullis(now); break;
            }
        }

        private void ActivateBoss(QuestStageEntry r)
        {
            bossActive = true;
            bossWrapper = level.dragon;
            sky = level.Anchor(QuestNames.DragonSky);
            landing = level.Anchor(QuestNames.DragonLand);
            pullUpAnchor = level.Anchor(QuestNames.DragonPullUp);
            crashAnchor = level.Anchor(QuestNames.DragonCrash);
            diveStartAnchor = level.Anchor(QuestNames.DragonDiveStart);
            var orbit = new List<Vector3>();
            for (int i = 1; i <= 12; i++)
            {
                Transform a = level.Anchor(QuestNames.DragonOrbit + i);
                if (a == null) break;
                orbit.Add(a.position);
            }
            hasDiveStart = diveStartAnchor != null;
            if (hasDiveStart) diveStartPos = diveStartAnchor.position;
            OrbitOverride(orbit);
            LookSideOverride();
            circle = QuestDragonFlight.CircleOf(orbit, circleDirection);
            CollectBossTargets();
            speed = r.dragon != null && r.dragon.animatorSpeed > 0f ? r.dragon.animatorSpeed : 1f;
            if (bossWrapper == null || landing == null)
            {
                Debug.LogWarning("[Quest] QuestDragon: the level has no big dragon or no landing point: the phases run without a dragon");
            }
            if (bossWrapper != null)
            {
                bossWrapper.gameObject.SetActive(true);
                model = QuestDragonModel.Use(bossWrapper, QuestCommandLine.DragonPlaceholder);
                if (model != null && model.animator != null)
                {
                    model.animator.speed = speed;
                    model.animator.updateMode = AnimatorUpdateMode.UnscaledTime;    // on the director's clock
                    model.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
            }
            Vector3 land = LandPos;
            bossPos = lastPos = land;
            bossRot = LandRot;
            lastYaw = bossRot.eulerAngles.y;
            velocity = Vector3.zero;
        }

        /// <summary>Every target of the boss's stages, by the socket it follows (DragonBreath the Mouth, DragonChest the Chest, DragonHead the Head).</summary>
        private void CollectBossTargets()
        {
            var mouth = new List<QuestTarget>();
            var chest = new List<QuestTarget>();
            var head = new List<QuestTarget>();
            foreach (QuestTarget t in level.AllTargets())
            {
                if (t == null || t.stage < QuestStage.DragonFire || t.stage == QuestStage.CaveShades || t.stage == QuestStage.FinalCrystal) continue;
                if (t.id == QuestNames.DragonBreath) mouth.Add(t);
                else if (t.id == QuestNames.DragonChest) chest.Add(t);
                else if (t.id == QuestNames.DragonHead) head.Add(t);
            }
            mouthTargets = mouth.ToArray();
            chestTargets = chest.ToArray();
            headTargets = head.ToArray();
        }

        /// <summary>
        /// -quest-dragon-orbit cx,cy,cz,radius,dsx,dsy,dsz: a circle (8 points round the centre) and a dive start in place
        /// of the level's DragonOrbit and DragonDiveStart anchors, to try one out before LEVEL builds it (a test switch;
        /// the self test's QUEST_DRAGON_ORBIT takes the same numbers).
        /// </summary>
        private void OrbitOverride(List<Vector3> orbit)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int at = System.Array.IndexOf(args, "-quest-dragon-orbit");
            if (at < 0 || at + 1 >= args.Length) return;
            string[] p = args[at + 1].Split(',');
            var v = new float[p.Length];
            for (int i = 0; i < p.Length; i++)
                if (!float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return;
            if (v.Length < 7) return;
            var centre = new Vector3(v[0], v[1], v[2]);
            orbit.Clear();
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                orbit.Add(centre + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * v[3]);
            }
            diveStartPos = new Vector3(v[4], v[5], v[6]);
            hasDiveStart = true;
            Debug.Log("[Quest] dragon: the circle and the dive start from -quest-dragon-orbit " + args[at + 1]);
        }

        /// <summary>-quest-dragon-look-side degrees: lookSideMaxDegrees for this run (a test switch).</summary>
        private void LookSideOverride()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int at = System.Array.IndexOf(args, "-quest-dragon-look-side");
            if (at < 0 || at + 1 >= args.Length || !float.TryParse(args[at + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float degrees)) return;
            lookSideMaxDegrees = Mathf.Max(0f, degrees);
            Debug.Log("[Quest] dragon: the view follows it sideways up to " + lookSideMaxDegrees.ToString("0.#", CultureInfo.InvariantCulture) + " degrees (-quest-dragon-look-side)");
        }

        private Vector3 LandPos => landing != null ? landing.position : new Vector3(0f, 6f, 92.5f);
        private Quaternion LandRot => landing != null ? landing.rotation : Quaternion.Euler(0f, 180f, 0f);
        private Vector3 PullUpPos => pullUpAnchor != null ? pullUpAnchor.position : LandPos + new Vector3(0f, 4.5f, 0f);
        private Vector3 CrashPos => crashAnchor != null ? crashAnchor.position : new Vector3(9f, 6f, 102.1f);
        private Quaternion CrashRot => crashAnchor != null ? crashAnchor.rotation : Quaternion.identity;
        private Vector3 SkyPos => sky != null ? sky.position : LandPos + new Vector3(0f, 24f, 7.5f);

        /// <summary>The arrival's pass point under DragonSky (QuestDragonFlight.ArrivalPassName; the hole it smashes on the way in), or null.</summary>
        private Transform SkyPass => sky != null ? sky.Find(QuestDragonFlight.ArrivalPassName) : null;

        /// <summary>The arrival at s: through the level's pass point when it gives one (idea 2, 23 Nov), else the plain drop.</summary>
        private Vector3 ArrivalAt(Vector3 sky0, Vector3 land, float s, out Vector3 tangent)
        {
            Transform pass = SkyPass;
            if (pass == null)
            {
                tangent = QuestDragonFlight.ArrivalTangent(sky0, land, s);
                return QuestDragonFlight.ArrivalPoint(sky0, land, s);
            }
            tangent = QuestDragonFlight.ArrivalTangent(sky0, pass.position, pass.forward, land, s);
            return QuestDragonFlight.ArrivalPoint(sky0, pass.position, pass.forward, land, s);
        }

        /// <summary>It stands on its landing (the ground moves); false in the air, in the crash and under the arch.</summary>
        private bool OnTheGround => move == Move.Grounded || move == Move.Hop || move == Move.Stunned || move == Move.ShakeOff || move == Move.Sway ||
                                    move == Move.BreathWindUp || move == Move.Breath || move == Move.SwipeWindUp || move == Move.Swipe ||
                                    move == Move.Recoil || move == Move.Fury || move == Move.Shatter || move == Move.Shriek ||
                                    (move == Move.TakeOff && airborneAt == float.PositiveInfinity);

        /// <summary>It flies (circling, joining, banking, diving, pulling up, gliding down, climbing).</summary>
        private bool Airborne => move == Move.Circle || move == Move.Join || move == Move.Bank || move == Move.Dive || move == Move.PullUp ||
                                 move == Move.LandBack || move == Move.Approach || (move == Move.TakeOff && airborneAt < float.PositiveInfinity);

        // ---------------------------------------------------------------- the next attack (every step decides by its kind)

        /// <summary>
        /// After a hit, a landing, a ward hit or the start of a phase: the live step's attack from wherever it is. A breath
        /// or a slash on the ground ('delay' to the wind-up; flying, it lands first); a plate: it sways; a dive: from the
        /// ground a leap, in the air round to the back of its circle.
        /// </summary>
        private void NextAttack(float now, float delay)
        {
            Answered = false;
            holding = false;
            answerLast = false;
            turnBackAt = float.PositiveInfinity;
            slashFlying = slashReturning = false;
            if (phaseDone) return;
            switch (StepAttack)
            {
                case QuestAttackKind.Dive:
                    if (OnTheGround) { Leap(now); return; }
                    if (move == Move.Circle || move == Move.Join) PlanCircleJoin(now, now + Mathf.Max(delay, 1.5f));
                    else Recover(now, now + Mathf.Max(delay, 1.2f));
                    return;
                case QuestAttackKind.None:
                    if (!OnTheGround) { LandBack(now, false); return; }
                    ToSway(now);
                    return;
                default:
                    if (!OnTheGround) { LandBack(now, false); return; }
                    GroundIdle(now + delay, false);
                    return;
            }
        }

        // ---------------------------------------------------------------- DragonFire: the arrival and the breath

        private void StartArrival(float now)
        {
            stunAfterArrival = false;
            landedRaised = false;
            roared = false;
            standIndex = 0;                     // it lands on its first mark (DragonLand)
            bossPos = lastPos = SkyPos;
            bossRot = LandRot;
            Enter(QuestDragonState.Arriving);
            // Through the level's pass point (the hole it smashes in the yard's wall) it comes in with its wings folded.
            Play(SkyPass != null && HasClip("Dive") ? "Dive" : "Hover", 1f, 0f, true, 0f);
            To(Move.Approach, now);
        }

        private void UpdateApproach(float now)
        {
            float touchdown = row.dragon != null ? row.dragon.landTouchdownAt : 1f;
            float approach = Mathf.Max(0.1f, bossApproachSeconds);
            float elapsed = now - moveAt;
            if ((clip == "Hover" || clip == "Dive") && elapsed >= approach) Play("Land", 1f, 0.2f, true, 0f);
            float along = clip == "Land" || clip == "Roar" ? approach + (clip == "Land" ? ClipTime("Land") : touchdown) : elapsed;
            float s = QuestDragonFlight.Ease(along / Mathf.Max(0.1f, approach + touchdown));
            Vector3 sky0 = SkyPos, land = LandPos;
            bossPos = ArrivalAt(sky0, land, s, out Vector3 tangent);
            // Through the hole: it spreads its wings once its root is ArrivalUnfoldPast metres past the pass (the wings clear of the hole's sides).
            Transform pass = clip == "Dive" ? SkyPass : null;
            if (pass != null && Vector3.Dot(bossPos - pass.position, pass.forward) >= QuestDragonFlight.ArrivalUnfoldPast) Play("Hover", 1f, 0.25f, true, 0f);
            Quaternion flying = QuestDragonFlight.Facing(tangent, 0f, 35f, LandRot.eulerAngles.y);
            bossRot = Quaternion.Slerp(flying, LandRot, s);
            if (clip == "Land" && ClipTime("Land") >= ClipLength("Land"))
            {
                Play("Roar", 1f, 0.2f, true, 0f);
                roared = true;
            }
            if (!roared) return;
            float roarFrom = row.dragon != null ? row.dragon.roarFrom : 0.6f;
            if (!landedRaised && ClipTime("Roar") >= roarFrom)
            {
                landedRaised = true;
                Landed?.Invoke();       // phase 1 goes live as it rears (5.0)
            }
            if (ClipTime("Roar") >= ClipLength("Roar"))
            {
                bossPos = LandPos;
                To(Move.Grounded, now);
                // Skipped during the arrival: down first, then its end move (no shriek: it has just roared).
                if (stunAfterArrival || phaseDone) { stunAfterArrival = false; Exit(now); return; }
                NextAttack(now, bossFirstWindUpDelay);
            }
        }

        /// <summary>On the ground between attacks: the next wind-up at 'windUpAt'; 'tail' lets a FireBreath clip finish first.</summary>
        private void GroundIdle(float windUpAt, bool tail)
        {
            windUpDue = windUpAt;
            launchDue = landAt = holdUntil = turnBackAt = float.PositiveInfinity;
            Answered = false;
            holding = false;
            slashFlying = slashReturning = false;
            bossPos = StandPos;
            if (State != QuestDragonState.Idle) Enter(QuestDragonState.Idle);
            if (!tail) PlayIdle(0.3f);
            else SetClipSpeed(1f);
            To(Move.Grounded, Time.unscaledTime);
        }

        private void UpdateGrounded(float now)
        {
            bossPos = StandPos;
            bossRot = Quaternion.Slerp(bossRot, StandRot, Time.unscaledDeltaTime * 3f);
            if ((clip == "FireBreath" || clip == "FireBreathB" || clip == "Roar" || clip == "GetHit" || clip == "GetHitB" || clip == "Land") &&
                ClipTime(clip) >= ClipLength(clip)) PlayIdle(0.3f);
            if (phaseDone || knockback) return;
            QuestAttackKind k = StepAttack;
            if (k == QuestAttackKind.None) { ToSway(now); return; }
            if (TryHop(now)) return;            // QuestDragon.Stand.cs: a flap-hop to its next mark in a long enough rest
            float trackedFor = trackedSince >= 0f ? now - trackedSince : 0f;
            bool there = wand == null || (wand.PlayerPresent && wand.IsTracked);
            if (!QuestAttackTiming.CanWindUp(there, there, trackedFor, now, windUpDue)) return;
            if (k == QuestAttackKind.Breath) BeginBreathWindUp(now);
            else if (k == QuestAttackKind.Swipe) BeginSwipeWindUp(now);
            else if (k == QuestAttackKind.Dive) Leap(now);
        }

        private void BeginBreathWindUp(float now)
        {
            QuestStageEntry t = AttackRow(QuestAttackKind.Breath);
            bool first = !seenKinds.Contains(QuestAttackKind.Breath);
            seenKinds.Add(QuestAttackKind.Breath);
            windUpWasFirst = first;
            QuestHelp help = director != null ? director.Help : QuestHelp.None;
            SlowAttack = QuestAttackTiming.Slow(first, t.firstAtHintSpeed, afterMiss, help);
            float windUp = AttackWindUp(t, SlowAttack);
            launchDue = now + windUp;
            Answered = false;
            answerLast = false;
            holding = false;
            turnBackAt = float.PositiveInfinity;
            FirstWindUpBegan = true;
            // The wind-up is FireBreath up to fireFrom: the inhale (at half speed for the Hint speed's 2.4 s).
            float fireFrom = t.dragon != null ? t.dragon.breathFireFrom : 1.2f;
            // Every other breath sweeps the other way (FireBreathB, the same key times) once the model has it.
            breathClip = HasClip("FireBreathB") && breathCount % 2 == 1 ? "FireBreathB" : "FireBreath";
            breathCount++;
            Play(breathClip, Mathf.Clamp(fireFrom / Mathf.Max(0.05f, windUp), 0.1f, 4f), 0.25f, true, 0f);
            Enter(QuestDragonState.WindUp);
            To(Move.BreathWindUp, now);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] dragon wind-up {0:0.0} s{1}", windUp, SlowAttack ? " (Hint speed)" : ""));
            WindUpBegan?.Invoke();
        }

        private void UpdateBreathWindUp(float now)
        {
            bossPos = StandPos;
            QuestStageEntry t = AttackRow(QuestAttackKind.Breath);
            float fireFrom = t.dragon != null ? t.dragon.breathFireFrom : 1.2f;
            if (ClipTime(breathClip) >= fireFrom || now >= launchDue + 0.5f) LaunchBreath(now);
        }

        private void LaunchBreath(float now)
        {
            SetClipSpeed(Mathf.Clamp(1f / Pace, 1f, 1.6f));     // the rage's fire pours faster
            QuestStageEntry t = AttackRow(QuestAttackKind.Breath);
            float fire = AttackFlight(t, SlowAttack);
            float lands = Mathf.Max(0.1f, fire - Mathf.Min(Mathf.Max(0f, t.landsBeforeFireEnds), fire * 0.4f));
            launchDue = now;
            landAt = now + lands;
            holdUntil = landAt;
            holding = false;
            fireEndAt = now + fire;
            // A result before the fire (in the wind-up, or kept) turns it back keptDelay after it starts.
            if (Answered) turnBackAt = QuestAttackTiming.TurnBackAt(QuestWindow.WindUp, now, now, t.keptDelay);
            Enter(QuestDragonState.Attacking);
            To(Move.Breath, now);
            events.RaiseAttackStarted(QuestAttackKind.Breath, lands);
        }

        private void UpdateBreath(float now)
        {
            bossPos = StandPos;
            if (Answered && now >= turnBackAt)
            {
                TurnBreathBack(now, answerLast);
                return;
            }
            if (Answered || now < landAt) return;
            bool underWay = director != null && director.GestureUnderWay;
            if (!holding && underWay)
            {
                holding = true;
                holdUntil = QuestAttackTiming.HoldUntil(landAt, AttackRow(QuestAttackKind.Breath).holdMax, true);
                SetClipSpeed(QuestDragonFlight.HoldSpeed);      // the fire still pours when the hold ends
                Debug.Log("[Quest] dragon: a gesture is under way, the breath's shimmer holds before the ward");
            }
            if (!holding || !underWay || now >= holdUntil) BreathWardHit(now);
        }

        private void TurnBreathBack(float now, bool last)
        {
            Answered = true;
            holding = false;
            events.RaiseAttackEnded(QuestAttackKind.Breath, true);
            AttackOver?.Invoke(true, false);
            afterMiss = false;
            if (last) { PhaseEnd(now); return; }
            TakeHit();
            Recoil(now);        // it chokes on its own fire
        }

        private void BreathWardHit(float now)
        {
            SetClipSpeed(1f);
            QuestStageEntry t = AttackRow(QuestAttackKind.Breath);
            float fireTo = t.dragon != null ? t.dragon.breathFireTo : 3.2f;
            fireEndAt = now + Mathf.Max(0f, fireTo - ClipTime(breathClip));
            events.RaiseWardHit(QuestAttackKind.Breath.ToString());
            events.RaiseAttackEnded(QuestAttackKind.Breath, false);
            afterMiss = true;
            AttackOver?.Invoke(false, false);
            WardStruck(now);
            // The flames stay on the ward until the clip's fireTo; the next breath rest (2.5 s) after the fire stops.
            GroundIdle(fireEndAt + RestSeconds, true);
        }

        private void Stun(float now)
        {
            holding = false;
            bossPos = StandPos;
            Enter(QuestDragonState.Stunned);
            Play("Stunned", 1f, 0.5f, false, 0f);
            To(Move.Stunned, now);
        }

        /// <summary>A hit that does not end the phase: it reels (GetHit), then the next step goes live and it attacks again.</summary>
        private void Recoil(float now)
        {
            holding = false;
            restedPending = true;
            slashFlying = slashReturning = false;
            if (!OnTheGround && move != Move.Swipe) PlaceOnGround();
            Enter(QuestDragonState.Hit);
            Play(NextHitClip(), recoilSpeed, 0.18f, true, 0f);
            StartKick(now);
            To(Move.Recoil, now);
        }

        private void UpdateRecoil(float now)
        {
            bossPos = StandPos;
            bossRot = Quaternion.Slerp(bossRot, StandRot, Time.unscaledDeltaTime * 4f);
            if (ClipTime(hitClip) < ClipLength(hitClip)) return;
            Enter(QuestDragonState.Idle);
            PlayIdle(0.3f);
            To(Move.Grounded, now);
            RaiseRested();
            NextAttack(now, RestSeconds);
        }

        // ---------------------------------------------------------------- DragonArmour: the plates and the fire slash

        private void StartArmour(float now)
        {
            if (!OnTheGround) PlaceOnGround();
            Enter(QuestDragonState.Raging);     // it shakes off the stun; FX flares the plates
            Play("Roar", 1f, 0.7f, true, 0f);
            To(Move.ShakeOff, now);
            FirstWindUpBegan = true;            // its first plate is live from now: the stage's time ladder runs (2.2)
        }

        private void PlaceOnGround()
        {
            bossPos = lastPos = StandPos;
            bossRot = StandRot;
            velocity = Vector3.zero;
        }

        private void UpdateShakeOff(float now)
        {
            bossPos = StandPos;
            bossRot = Quaternion.Slerp(bossRot, StandRot, Time.unscaledDeltaTime * 4f);
            float roarTo = row.dragon != null ? row.dragon.roarTo : 2.3f;
            if (ClipTime("Roar") < roarTo + 0.3f && ClipTime("Roar") < ClipLength("Roar")) return;
            To(Move.Grounded, now);
            NextAttack(now, RestSeconds * 0.5f);
        }

        /// <summary>A plate step: it stands and sways, snapping now and then; the plate is open to the player's Disintegration.</summary>
        private void ToSway(float now)
        {
            Answered = false;
            holding = false;
            windUpDue = float.PositiveInfinity;
            Enter(QuestDragonState.Idle);
            PlayIdle(0.4f);
            snapping = false;
            nextSnapAt = now + snapSeconds * 0.6f;
            FirstWindUpBegan = true;
            To(Move.Sway, now);
        }

        private void UpdateSway(float now)
        {
            float t = now - moveAt;
            // A slow turn of the body each way (it never comes nearer: only its snout swings round the root).
            float yaw = Mathf.Sin(t * 2f * Mathf.PI / Mathf.Max(1f, swaySeconds)) * swayDegrees * Mathf.Clamp01(t / 1.5f);
            bossPos = StandPos;
            bossRot = StandRot * Quaternion.Euler(0f, yaw, 0f);
            if (phaseDone || knockback) return;
            if (StepAttack != QuestAttackKind.None) { To(Move.Grounded, now); NextAttack(now, RestSeconds); return; }
            float roarFrom = row.dragon != null ? row.dragon.roarFrom : 0.6f, roarTo = row.dragon != null ? row.dragon.roarTo : 2.3f;
            if (!snapping && now >= nextSnapAt)
            {
                snapping = true;
                Play("Roar", 1f, 0.25f, true, Mathf.Max(0f, roarFrom - 0.3f));    // a snap: the head thrown forward with a snarl
            }
            else if (snapping && ClipTime("Roar") >= roarTo - 0.4f)
            {
                snapping = false;
                PlayIdle(0.45f);
                nextSnapAt = now + snapSeconds;
            }
        }

        /// <summary>Disintegration on its chest: the next group of plates shatters (FX); the last one ends the phase (the shriek, then the end move).</summary>
        private void PlateShattered(float now, bool last)
        {
            Answered = true;
            StartBlend();
            Enter(QuestDragonState.Hit);
            Play(NextHitClip(), 1f, 0.18f, true, 0f);
            StartKick(now);
            if (last)
            {
                phaseDone = true;
                TakeHitThrough(row.StepCount - 1);
                ChooseExit();           // QuestDragon.Exit.cs: after the shriek, the next phase's end move
                Debug.Log("[Quest] dragon: its last plates shatter; it shrieks" + (phaseExit == QuestFightExit.Air ? " and takes to the air" : ""));
                To(Move.Shatter, now);
                return;
            }
            TakeHit();
            Debug.Log("[Quest] dragon: plate " + PlateNumber(fightStep) + " of " + PlateNumber(row.StepCount - 1) + " shatters");
            restedPending = true;
            To(Move.Recoil, now);
        }

        /// <summary>The plate a plate step shatters, counted among the armour's plate steps (1-based).</summary>
        private int PlateNumber(int step)
        {
            int n = 0;
            if (row != null && row.steps != null)
                for (int i = 0; i <= step && i < row.steps.Length; i++) if (row.steps[i] != null && row.steps[i].attack == QuestAttackKind.None) n++;
            return n;
        }

        private void UpdateShatter(float now)
        {
            bossPos = StandPos;
            bossRot = Quaternion.Slerp(bossRot, StandRot, Time.unscaledDeltaTime * 4f);
            if (ClipTime(hitClip) < ClipLength(hitClip)) return;
            Enter(QuestDragonState.Raging);     // the shriek
            Play("Roar", 1f, 0.2f, true, 0f);
            To(Move.Shriek, now);
        }

        private void UpdateShriek(float now)
        {
            bossPos = StandPos;
            bossRot = Quaternion.Slerp(bossRot, StandRot, Time.unscaledDeltaTime * 4f);
            float roarTo = row.dragon != null ? row.dragon.roarTo : 2.3f;
            if (ClipTime("Roar") >= roarTo) Exit(now);         // QuestDragon.Exit.cs: the end move the phase chose
        }

        private void BeginSwipeWindUp(float now)
        {
            QuestStageEntry t = AttackRow(QuestAttackKind.Swipe);
            bool first = !seenKinds.Contains(QuestAttackKind.Swipe);
            seenKinds.Add(QuestAttackKind.Swipe);
            windUpWasFirst = first;
            QuestHelp help = director != null ? director.Help : QuestHelp.None;
            SlowAttack = QuestAttackTiming.Slow(first, t.firstAtHintSpeed, afterMiss, help);
            float windUp = AttackWindUp(t, SlowAttack);
            launchDue = now + windUp;
            Answered = false;
            answerLast = false;
            holding = false;
            turnBackAt = float.PositiveInfinity;
            slashFlying = slashReturning = false;
            FirstWindUpBegan = true;
            // It rears (Roar up to its roarFrom, slowed to the wind-up) and raises a wing to slash (QuestDragon.Wounds.cs).
            float roarFrom = row.dragon != null ? row.dragon.roarFrom : 0.6f;
            Play("Roar", Mathf.Clamp(roarFrom / Mathf.Max(0.05f, windUp), 0.15f, 2f), 0.25f, true, 0f);
            BeginSwipePose(now, windUp);
            Enter(QuestDragonState.WindUp);
            To(Move.SwipeWindUp, now);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] dragon wind-up {0:0.0} s: it raises a wing to slash{1}", windUp, SlowAttack ? " (Hint speed)" : ""));
            WindUpBegan?.Invoke();
        }

        private void UpdateSwipeWindUp(float now)
        {
            bossPos = StandPos;
            bossRot = StandRot * Quaternion.Euler(0f, SwipeYaw(now), 0f);
            if (now >= launchDue) LaunchSwipe(now);
        }

        private void LaunchSwipe(float now)
        {
            QuestStageEntry t = AttackRow(QuestAttackKind.Swipe);
            float flight = AttackFlight(t, SlowAttack);
            launchDue = now;
            landAt = now + flight;
            holdUntil = landAt;
            holding = false;
            slashFrom = SlashOrigin();
            slashPoint = slashFrom;
            slashFlying = true;
            slashReturning = false;
            BeginSlash(now);                    // the wing sweeps down (QuestDragon.Wounds.cs)
            // The roar nearly holds while the wing cuts (its lunge, both wings up, read as a roar on the strike), then goes on.
            SetClipSpeed(SlashRoarSlow);
            if (Answered) turnBackAt = QuestAttackTiming.TurnBackAt(QuestWindow.WindUp, now, now, t.keptDelay);
            Enter(QuestDragonState.Attacking);
            To(Move.Swipe, now);
            events.RaiseAttackStarted(QuestAttackKind.Swipe, flight);
        }

        private void UpdateSwipe(float now)
        {
            bossPos = StandPos;
            bossRot = StandRot * Quaternion.Euler(0f, SwipeYaw(now), 0f);
            if (clip == "Roar" && clipSpeed < 0.99f && now - launchDue >= SlashRoarSlowSeconds) SetClipSpeed(1f);
            if (slashReturning)
            {
                UpdateSlashBack(now);
                return;
            }
            if (Answered && now >= turnBackAt)
            {
                SlashBack(now);
                return;
            }
            float flight = Mathf.Max(0.05f, landAt - launchDue);
            float u = (now - launchDue) / flight;
            if (u >= 1f && !Answered)
            {
                bool underWay = director != null && director.GestureUnderWay;
                if (!holding && underWay)
                {
                    holding = true;
                    holdUntil = QuestAttackTiming.HoldUntil(landAt, AttackRow(QuestAttackKind.Swipe).holdMax, true);
                    Debug.Log("[Quest] dragon: a gesture is under way, the fire slash holds before the ward");
                }
                if (!holding || !underWay || now >= holdUntil)
                {
                    SwipeWardHit(now);
                    return;
                }
            }
            float distance = Mathf.Max(0.1f, Vector3.Distance(slashFrom, ward));
            float held = 1f - holdShortMetres / distance;
            u = holding ? held : Mathf.Min(u, 1f);
            slashPoint = SlashCurve(slashFrom, ward, u, slashArc);
        }

        /// <summary>The slash's way at u (0..1): the straight line to the ward, lifted in a flat arc (no higher than 'arc').</summary>
        public static Vector3 SlashCurve(Vector3 from, Vector3 to, float u, float arc)
        {
            u = Mathf.Clamp01(u);
            return Vector3.Lerp(from, to, u) + Vector3.up * (arc * Mathf.Sin(Mathf.PI * u));
        }

        /// <summary>The Shield throws the slash back: it flies back to the dragon's chest (reboundSeconds).</summary>
        private void SlashBack(float now)
        {
            Answered = true;
            holding = false;
            slashReturning = true;
            slashBackAt = now;
            slashBackFrom = slashPoint;
            events.RaiseAttackEnded(QuestAttackKind.Swipe, true);
            AttackOver?.Invoke(true, false);
            afterMiss = false;
        }

        private void UpdateSlashBack(float now)
        {
            QuestStageEntry t = AttackRow(QuestAttackKind.Swipe);
            float u = (now - slashBackAt) / Mathf.Max(0.05f, t.reboundSeconds > 0f ? t.reboundSeconds : 0.5f);
            Vector3 chest = model != null && model.chest != null ? model.chest.position : bossPos + bossRot * new Vector3(0f, 2.2f, 1.5f);
            slashPoint = Vector3.Lerp(slashBackFrom, chest, QuestEase.Smoothstep(Mathf.Clamp01(u)));
            if (u < 1f) return;
            slashFlying = slashReturning = false;
            if (answerLast) { PhaseEnd(now); return; }
            TakeHit();          // on the armour it splashes off (no damage); in the rage it burns
            Recoil(now);
        }

        private void SwipeWardHit(float now)
        {
            slashFlying = false;
            holding = false;
            events.RaiseWardHit(QuestAttackKind.Swipe.ToString());
            events.RaiseAttackEnded(QuestAttackKind.Swipe, false);
            afterMiss = true;
            AttackOver?.Invoke(false, false);
            // On the ground first, so that a ward that breaks gets its roar over the fallen wizard (WardStruck plays it
            // when grounded; GroundIdle's Idle would cut it).
            GroundIdle(now + RestSeconds, false);
            WardStruck(now);
        }

        /// <summary>Where a slash leaves the dragon: its raised wing's hand, else above its right shoulder.</summary>
        private Vector3 SlashOrigin()
        {
            Transform hand = SwipeHand;
            if (hand != null) return hand.position;      // from the wing hand itself (it read as a fireball above the head)
            return bossPos + bossRot * new Vector3(-2.5f, 4.5f, 1.5f);
        }

        // ---------------------------------------------------------------- the take-off and the circling

        private void StartTakeOff(float now)
        {
            pathFrom = bossPos;
            airborneAt = float.PositiveInfinity;
            Enter(QuestDragonState.TakingOff);
            // From its crouch (not TakeOff's first frame, the Idle pose: a wasted flap after the roar), a long fade.
            Play("TakeOff", 1f, 0.35f, true, TakeOffOffset);
            To(Move.TakeOff, now);
        }

        /// <summary>The side the next take-off or leap launches to (+1 the camera's right, -1 its left): they take turns.</summary>
        private float NextLaunchSide() => takeOffCount++ % 2 == 0 ? 1f : -1f;

        /// <summary>The rage's dive: a leap from the ground straight to the back of its circle (TakeOff, then the climbing join), then the bank.</summary>
        private void Leap(float now)
        {
            leaping = true;
            windUpDue = float.PositiveInfinity;
            StartTakeOff(now);
            Debug.Log("[Quest] dragon: it leaps into the air to dive");
        }

        private void UpdateTakeOff(float now)
        {
            float airborne = row.dragon != null ? row.dragon.takeOffAirborneAt : 0.85f;
            if (clip == "TakeOff" && ClipTime("TakeOff") >= ClipLength("TakeOff") - 0.3f) Play(FlightClip, 1f, 0.3f, false, 0f);
            if (veerAtLiftOff && airborneAt < float.PositiveInfinity) { UpdateRise(now); return; }     // QuestDragon.Exit.cs
            if (airborneAt == float.PositiveInfinity)
            {
                if (clip == "TakeOff" && ClipTime("TakeOff") < airborne) return;
                airborneAt = now;
                if (veerAtLiftOff) { PlanRise(); return; }         // a gatehouse exit from the ground: the rise, then the veer
                float side = NextLaunchSide();
                if (leaping)
                {
                    // The rage: straight up and round to the back of its circle, then the bank. The take-off starts in its
                    // crouch (TakeOffOffset into the clip): the climb takes that much longer, so its wind-up comes when it did.
                    leaping = false;
                    Enter(QuestDragonState.Circling);
                    bankYaw0 = bossRot.eulerAngles.y;
                    PlanFlightJoin(now, now + LeapSeconds + TakeOffOffset / Mathf.Max(0.1f, speed), QuestDragonFlight.ClimbStartVelocity(bossPos, eye, side) * 2.2f);
                    leapJoin = true;
                    return;
                }
                // Lift-off: the climb onto the circle, joining it a quarter before the back, flying along it.
                StartBlend();
                float a = QuestDragonFlight.EntryAngle(circle);
                pathFrom = bossPos;
                float T = Mathf.Max(0.5f, climbSeconds);
                pathTo = CirclePos(a, now + T);
                pathM0 = QuestDragonFlight.ClimbStartVelocity(pathFrom, eye, side) * T;
                pathM1 = QuestDragonFlight.CircleTangent(circle, a) * (BaseOmega * circle.radius) * T;
                bankYaw0 = bossRot.eulerAngles.y;
            }
            float u = (now - airborneAt) / Mathf.Max(0.5f, climbSeconds);
            Vector3 tangent = QuestDragonFlight.HermiteTangent(pathFrom, pathM0, pathTo, pathM1, u);
            bossPos = QuestDragonFlight.Hermite(pathFrom, pathM0, pathTo, pathM1, u);
            bossRot = QuestDragonFlight.ClimbRotation(tangent, u, bankYaw0, clip == "Fly");
            if (u < 1f) return;
            circleAngle = QuestDragonFlight.EntryAngle(circle);
            circleSpeed = BaseOmega;
            Enter(QuestDragonState.Circling);
            To(Move.Circle, now);
            if (StepAttack == QuestAttackKind.Dive && !phaseDone) PlanCircleJoin(now, Mathf.Max(windUpDue, now + 1.5f));
        }

        private void UpdateCircle(float now, float dt)
        {
            circleSpeed = Mathf.MoveTowards(circleSpeed, BaseOmega, 0.4f * dt);
            circleAngle += circle.dir * circleSpeed * dt;
            bossPos = CirclePos(circleAngle, now);
            bossRot = Fly(QuestDragonFlight.CircleTangent(circle, circleAngle), 25f, true);
            if (phaseDone || knockback) return;
            // A ground attack next (the rage after its ward broke the player's): down it comes.
            if (StepAttack != QuestAttackKind.Dive) { LandBack(now, false); return; }
            if (StepAttack != QuestAttackKind.Dive) return;
            if (waitingForPlayer && PlayerReady)
            {
                // Back and tracked for 1 s: round once more to the back of the circle, then the wind-up.
                waitingForPlayer = false;
                Debug.Log("[Quest] dragon: the player is back, it circles round to dive");
                PlanCircleJoin(now, now + CircleSecondsOf(row));
            }
        }

        private Vector3 CirclePos(float angle, float now)
        {
            return QuestDragonFlight.CirclePoint(circle, angle) +
                   Vector3.up * (circleBobMetres * Mathf.Sin(now * 2f * Mathf.PI / Mathf.Max(0.5f, circleBobSeconds)));
        }

        private static float CircleSecondsOf(QuestStageEntry r) => r != null && r.circleSeconds > 0f ? r.circleSeconds : 4f;

        /// <summary>The pull-up of the dive under way (its variant's, beside DragonPullUp).</summary>
        private Vector3 DivePullUp => QuestDragonFlight.PullUpOf(diveVar, PullUpPos, eye);

        /// <summary>The clip the dive under way flies on: its variant's glide (wings spread) once the model has it, else the stoop (Dive).</summary>
        private string DiveClip => diveVar.glide && HasClip("Glide") ? "Glide" : "Dive";

        /// <summary>The next dive's variant (the plan's order for this phase, by the count of dives launched).</summary>
        private QuestDragonFlight.DiveVariant NextDive => QuestDragonFlight.Variant(diveCount, diveOrder);

        /// <summary>Where on its circle a dive variant starts (radians; the circle's back for the classic one).</summary>
        private float DiveAngle(QuestDragonFlight.DiveVariant v) => BackAngle + circle.dir * v.angle;

        /// <summary>Where the next dive's bank starts at 'at' (on the circle with its bob, or its off-circle point).</summary>
        private Vector3 DiveStart(QuestDragonFlight.DiveVariant v, float at) =>
            v.onCircle ? CirclePos(DiveAngle(v), at) : QuestDragonFlight.OffCircleStart(v, PullUpPos, eye);

        /// <summary>The velocity it arrives at a dive variant's start with (along the circle, or its off-circle heading; 60 % of the circle's speed).</summary>
        private Vector3 DiveArrival(QuestDragonFlight.DiveVariant v)
        {
            Vector3 dir = v.onCircle ? QuestDragonFlight.CircleTangent(circle, DiveAngle(v)) : QuestDragonFlight.OffCircleArrival(v, PullUpPos, eye);
            return dir * (0.6f * BaseOmega * circle.radius);
        }

        /// <summary>
        /// Round the circle to the next dive's start at 'arriveAt': a speed profile with no reversing (Fritsch-Carlson). A dive
        /// that starts off the circle is flown to from where it is (a flight join).
        /// </summary>
        private void PlanCircleJoin(float now, float arriveAt)
        {
            // A dive that starts off the circle is not flown to across the yard from it (the gatehouse): on the circle, the
            // next dive from it takes its turn instead.
            for (int i = 0; i < diveOrder.Length && !NextDive.onCircle; i++) diveCount++;
            QuestDragonFlight.DiveVariant v = NextDive;
            float T = Mathf.Max(1.5f, arriveAt - now);
            windUpDue = now + T;
            joinAt = now;
            joinSeconds = T;
            joinTheta0 = circleAngle;
            float delta = Mathf.Repeat((DiveAngle(v) - circleAngle) * circle.dir, 2f * Mathf.PI);
            if (delta / T < 0.35f * BaseOmega) delta += 2f * Mathf.PI;
            joinDelta = delta;
            float a = circleSpeed * T / delta, b = 0.6f * BaseOmega * T / delta;
            float n = a * a + b * b;
            if (n > 9f) { float k = 3f / Mathf.Sqrt(n); a *= k; b *= k; }
            joinM0 = a * delta;
            joinM1 = b * delta;
            joinOnCircle = true;
            joinBack = false;
            waitingForPlayer = false;
            To(Move.Join, now);
        }

        /// <summary>
        /// Off the circle (after a pull-up, a flare, a broken-off dive, a leap): a climbing turn to the next dive's start at
        /// 'arriveAt' (the back of the circle, another point of it, or an off-circle start).
        /// </summary>
        private void PlanFlightJoin(float now, float arriveAt, Vector3 leaveVelocity)
        {
            float T = Mathf.Max(1.2f, arriveAt - now);
            QuestDragonFlight.DiveVariant v = NextDive;
            windUpDue = now + T;
            joinAt = now;
            joinSeconds = T;
            pathFrom = bossPos;
            pathTo = DiveStart(v, now + T);
            pathM0 = leaveVelocity * T;
            pathM1 = DiveArrival(v) * T;
            joinAngle = v.onCircle ? DiveAngle(v) : float.NaN;
            joinOnCircle = false;
            joinBack = false;
            waitingForPlayer = false;
            leapJoin = false;
            StartBlend();
            To(Move.Join, now);
        }

        /// <summary>
        /// Off its circle with no dive to start (an off-circle start reached with nobody there, the phase over, a knockback, a
        /// bank broken off): a flight join back onto the circle, where it circles on (never a jump onto it).
        /// </summary>
        private void FlyBackToCircle(float now)
        {
            float T = FlyBackSeconds;
            float a = QuestDragonFlight.AngleOf(circle, bossPos) + circle.dir * 0.6f;
            joinAt = now;
            joinSeconds = T;
            pathFrom = bossPos;
            pathTo = CirclePos(a, now + T);
            pathM0 = FlyBackVelocity(velocity, bossPos, eye, BaseOmega * circle.radius) * T;
            pathM1 = QuestDragonFlight.CircleTangent(circle, a) * (0.6f * BaseOmega * circle.radius) * T;
            joinAngle = a;
            joinOnCircle = false;
            joinBack = true;
            leapJoin = false;
            StartBlend();
            To(Move.Join, now);
        }

        /// <summary>The flight back onto the circle's seconds (FlyBackToCircle).</summary>
        public const float FlyBackSeconds = 2.5f;

        /// <summary>
        /// The velocity the flight back onto the circle leaves with: its own momentum without any part toward the camera (a
        /// bank broken off in its tip already falls along the dive at the camera: the 7 m rule), never sinking, and no
        /// faster than 'maxSpeed' (the circle's own speed), so the curve back never swings out toward the player.
        /// </summary>
        public static Vector3 FlyBackVelocity(Vector3 velocity, Vector3 position, Vector3 eye, float maxSpeed)
        {
            Vector3 away = position - eye;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.forward;
            Vector3 v = velocity;
            float toward = -Vector3.Dot(v, away);
            if (toward > 0f) v += away * toward;
            v.y = Mathf.Max(v.y, 0f);
            return Vector3.ClampMagnitude(v, Mathf.Max(0f, maxSpeed));
        }

        /// <summary>It circles on from where it is: on the circle at once; off it (an off-circle dive start), it flies back first.</summary>
        private void CircleOn(float now)
        {
            if (move == Move.Bank || (move == Move.Join && !joinOnCircle && float.IsNaN(joinAngle))) { FlyBackToCircle(now); return; }
            To(Move.Circle, now);
        }

        private void UpdateJoin(float now)
        {
            float u = Mathf.Clamp01((now - joinAt) / Mathf.Max(0.1f, joinSeconds));
            // The rage's leap: TakeOff ends (ClampForever) while it still climbs; its wings beat on (no wing held up).
            if (clip == "TakeOff" && ClipTime("TakeOff") >= ClipLength("TakeOff") - 0.3f) Play(FlightClip, 1f, 0.3f, false, 0f);
            if (joinOnCircle)
            {
                float u2 = u * u, u3 = u2 * u;
                float s = (u3 - 2f * u2 + u) * joinM0 + (-2f * u3 + 3f * u2) * joinDelta + (u3 - u2) * joinM1;
                float ds = (3f * u2 - 4f * u + 1f) * joinM0 + (-6f * u2 + 6f * u) * joinDelta + (3f * u2 - 2f * u) * joinM1;
                circleAngle = joinTheta0 + circle.dir * s;
                circleSpeed = Mathf.Max(0f, ds / Mathf.Max(0.1f, joinSeconds));
                bossPos = CirclePos(circleAngle, now);
                bossRot = Fly(QuestDragonFlight.CircleTangent(circle, circleAngle), 25f, true);
                arriveVelocity = QuestDragonFlight.CircleTangent(circle, circleAngle) * (circleSpeed * circle.radius);
            }
            else
            {
                bossPos = QuestDragonFlight.Hermite(pathFrom, pathM0, pathTo, pathM1, u);
                Vector3 tangent = QuestDragonFlight.HermiteTangent(pathFrom, pathM0, pathTo, pathM1, u);
                // The rage's leap rears up facing the player and turns into its flight once up (QuestDragonFlight.ClimbRotation).
                bossRot = leapJoin ? QuestDragonFlight.ClimbRotation(tangent, u, bankYaw0, clip == "Fly") : Fly(tangent, 35f, true);
                arriveVelocity = pathM1 / Mathf.Max(0.1f, joinSeconds);
                if (u >= 1f && !float.IsNaN(joinAngle))
                {
                    circleAngle = joinAngle;
                    circleSpeed = 0.6f * BaseOmega;
                }
            }
            if (u < 1f) return;
            bool offCircle = !joinOnCircle && float.IsNaN(joinAngle);
            joinOnCircle = true;
            leapJoin = false;
            if (joinBack)
            {
                // Back on its circle: it circles on, round to its next dive if one is due.
                joinBack = false;
                To(Move.Circle, now);
                if (StepAttack == QuestAttackKind.Dive && !phaseDone && !knockback && !waitingForPlayer)
                    PlanCircleJoin(now, windUpDue > now + 1.5f && windUpDue < float.PositiveInfinity ? windUpDue : now + CircleSecondsOf(row));
                return;
            }
            if (StepAttack != QuestAttackKind.Dive || phaseDone || knockback)
            {
                if (offCircle) { joinOnCircle = false; FlyBackToCircle(now); }
                else To(Move.Circle, now);
                return;
            }
            float trackedFor = trackedSince >= 0f ? now - trackedSince : 0f;
            bool there = wand == null || (wand.PlayerPresent && wand.IsTracked);
            if (QuestAttackTiming.CanWindUp(there, there, trackedFor, now, windUpDue))
            {
                BeginBank(now);
                return;
            }
            // Nobody there (or not yet for 1 s): it circles on, and comes round again once the player is back.
            waitingForPlayer = true;
            windUpDue = float.PositiveInfinity;
            Debug.Log("[Quest] dragon: nobody to dive at, it circles on");
            if (offCircle) { joinOnCircle = false; FlyBackToCircle(now); }
            else To(Move.Circle, now);
        }

        // ---------------------------------------------------------------- DragonDive (and the rage's dives)

        private void StartDive(float now)
        {
            phaseDone = false;
            windUpDue = now + CircleSecondsOf(row);
            switch (move)
            {
                case Move.Circle:
                case Move.Join:
                    PlanCircleJoin(now, windUpDue);
                    break;
                case Move.TakeOff:
                    break;      // it joins at the end of its climb (UpdateTakeOff)
                case Move.None:
                    // Nothing before (a jump): it is up on its circle already.
                    circleAngle = QuestDragonFlight.EntryAngle(circle);
                    circleSpeed = BaseOmega;
                    bossPos = lastPos = CirclePos(circleAngle, now);
                    Enter(QuestDragonState.Circling);
                    PlanCircleJoin(now, windUpDue);
                    break;
                default:
                    // Still on the ground (the armour skipped at once): it takes off now.
                    if (State != QuestDragonState.TakingOff) StartTakeOff(now);
                    break;
            }
        }

        private void BeginBank(float now)
        {
            QuestStageEntry t = AttackRow(QuestAttackKind.Dive);
            bool first = !seenKinds.Contains(QuestAttackKind.Dive);
            seenKinds.Add(QuestAttackKind.Dive);
            windUpWasFirst = first;
            QuestHelp help = director != null ? director.Help : QuestHelp.None;
            SlowAttack = QuestAttackTiming.Slow(first, t.firstAtHintSpeed, afterMiss, help);
            float windUp = AttackWindUp(t, SlowAttack);
            launchDue = now + windUp;
            Answered = false;
            answerLast = false;
            holding = false;
            turnBackAt = float.PositiveInfinity;
            FirstWindUpBegan = true;
            diveVar = NextDive;
            bankFrom = bossPos;
            bankVelocity = arriveVelocity;
            bankYaw0 = bossRot.eulerAngles.y;
            // The bank turns it onto its dive's first heading and pitches it over into the dive; its last part (the tip)
            // already falls along the dive at the speed the dive starts with, so nothing stalls or jumps at the launch.
            Vector3 end = QuestDragonFlight.BankPoint(bankFrom, bankVelocity, windUp, windUp, diveVar.rise, Vector3.zero);
            Vector3 first0 = QuestDragonFlight.DiveTangent(end, DivePullUp, eye, 0f, diveVar);
            float flight = AttackFlight(t, SlowAttack);
            bankTip = first0 * (QuestDragonFlight.DiveStartSpeed / Mathf.Max(0.1f, flight));
            bankYaw1 = QuestDragonFlight.YawToward(Vector3.zero, first0);
            bankEndPitch = Mathf.Clamp(Mathf.Atan2(-first0.y, Mathf.Max(0.1f, new Vector2(first0.x, first0.z).magnitude)) * Mathf.Rad2Deg, 10f, QuestDragonFlight.DiveMaxPitch);
            bankTurn = Mathf.Sign(Mathf.DeltaAngle(bankYaw0, bankYaw1));
            StartBlend();
            Play("Hover", 1f, 0.3f, false, 0f);
            Enter(QuestDragonState.WindUp);
            To(Move.Bank, now);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] dragon wind-up {0:0.0} s: it banks to dive{1}", windUp, SlowAttack ? " (Hint speed)" : ""));
            if (DragonDebugOn) Debug.Log(string.Format(CultureInfo.InvariantCulture, "[QuestDragonMotion] dive {0} ({1}) from {2:F1}, turning {3:0} degrees",
                                                       diveCount + 1, diveVar.name, bossPos, Mathf.DeltaAngle(bankYaw0, bankYaw1)));
            WindUpBegan?.Invoke();
        }

        private void UpdateBank(float now)
        {
            float T = Mathf.Max(0.1f, launchDue - moveAt);
            float t = Mathf.Clamp(now - moveAt, 0f, T), u = t / T;
            // A wing-over: it keeps most of its speed and rises (or sinks) while it banks round onto its dive's heading, nose
            // up, then tips over and falls into the dive; its wings fold back from two thirds of the way.
            bossPos = QuestDragonFlight.BankPoint(bankFrom, bankVelocity, t, T, diveVar.rise, bankTip);
            float yaw = Mathf.LerpAngle(bankYaw0, bankYaw1, QuestDragonFlight.Ease(u));
            bossRot = Quaternion.Euler(QuestDragonFlight.BankPitch(u, bankEndPitch), yaw, QuestDragonFlight.BankRoll(u, bankTurn, diveVar.roll));
            if (u >= 0.65f && clip != DiveClip) Play(DiveClip, 1f, 0.4f, false, 0f);
            if (now >= launchDue) LaunchDive(now);
        }

        private void LaunchDive(float now)
        {
            QuestStageEntry t = AttackRow(QuestAttackKind.Dive);
            diveSeconds = AttackFlight(t, SlowAttack);
            diveFrom = bossPos;
            diveRoll0 = QuestDragonFlight.BankRoll(1f, bankTurn, diveVar.roll);
            diveCount++;                        // the next dive takes the next variant
            launchDue = now;
            landAt = now + diveSeconds;
            holdUntil = landAt;
            holding = false;
            if (Answered) turnBackAt = QuestAttackTiming.TurnBackAt(QuestWindow.WindUp, now, now, t.keptDelay);
            StartBlend();
            Enter(QuestDragonState.Diving);
            Play(DiveClip, 1f, 0.45f, false, 0f);
            To(Move.Dive, now);
            events.RaiseAttackStarted(QuestAttackKind.Dive, diveSeconds);
        }

        private void UpdateDive(float now)
        {
            if (Answered && now >= turnBackAt)
            {
                DiveFlare(now, answerLast);
                return;
            }
            float t = (now - launchDue) / Mathf.Max(0.1f, diveSeconds);
            Vector3 end = DivePullUp;
            if (t < 1f)
            {
                float u = QuestDragonFlight.DiveEase(t);
                bossPos = QuestDragonFlight.DivePoint(diveFrom, end, eye, u, diveVar);
                bossRot = Fly(QuestDragonFlight.DiveTangent(diveFrom, end, eye, u, diveVar), QuestDragonFlight.DiveMaxPitch) *
                          Quaternion.Euler(0f, 0f, QuestDragonFlight.DiveRoll(t, diveRoll0));
                return;
            }
            // At its pull-up: it brakes; a gesture under way holds it hovering there, up to holdMax.
            bossPos = end;
            bossRot = Quaternion.Slerp(bossRot, Quaternion.Euler(0f, QuestDragonFlight.YawToward(end, eye), 0f), Time.unscaledDeltaTime * 6f);
            if (Answered) return;
            bool underWay = director != null && director.GestureUnderWay;
            if (!holding && underWay)
            {
                holding = true;
                holdUntil = QuestAttackTiming.HoldUntil(landAt, AttackRow(QuestAttackKind.Dive).holdMax, true);
                Play("Hover", 1f, 0.25f, false, 0f);
                Debug.Log("[Quest] dragon: a gesture is under way, it brakes and hovers at its pull-up");
            }
            if (!holding || !underWay || now >= holdUntil) PullUp(now);
        }

        private void PullUp(float now)
        {
            holding = false;
            pullFrom = bossPos;
            // Unanswered: its claws rake the ward as it pulls up (a ward hit; one miss), then the roar and the gust.
            events.RaiseWardHit(QuestAttackKind.Dive.ToString());
            events.RaiseAttackEnded(QuestAttackKind.Dive, false);
            afterMiss = true;
            AttackOver?.Invoke(false, false);
            Enter(QuestDragonState.PullingUp);
            Play("Hover", 1f, 0.35f, false, 0f);
            windUpDue = now + RestSeconds;     // it dives again rest (4 s) after the pull-up
            StartBlend();
            To(Move.PullUp, now);
            WardStruck(now);
        }

        private void UpdatePullUp(float now)
        {
            float u = Mathf.Clamp01((now - moveAt) / Mathf.Max(0.1f, pullUpSeconds));
            // It rears up and rises a little with its roar (FX: the roar, the gust, the shake); then it climbs away.
            bossPos = pullFrom + Vector3.up * (1.6f * QuestDragonFlight.EaseOut(u));
            float yaw = QuestDragonFlight.YawToward(pullFrom, eye);
            bossRot = Quaternion.Euler(-22f * Mathf.Sin(Mathf.PI * u), yaw, 0f);
            if (u < 1f) return;
            if (StepAttack != QuestAttackKind.Dive && !phaseDone) { LandBack(now, false); return; }
            Recover(now, Mathf.Max(windUpDue, now + 1.2f), false);
        }

        /// <summary>
        /// The leave velocity off a dive or a pull-up: its own momentum without any part toward the camera, curling up and to
        /// the camera's right ('side' +1) or left (-1; 'viewRight' the station's right over the ground).
        /// </summary>
        public static Vector3 RecoverVelocity(Vector3 velocity, Vector3 position, Vector3 eye, Vector3 viewRight, float side)
        {
            Vector3 away = position - eye;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.forward;
            Vector3 v = velocity;
            float toward = -Vector3.Dot(v, away);
            if (toward > 0f) v += away * toward;        // never toward the camera (the 7 m rule)
            return v * 0.6f + Vector3.up * 4f + viewRight * (4f * Mathf.Sign(side)) + away * 0.5f;
        }

        /// <summary>The station's right over the ground, looking at the pull-up.</summary>
        private Vector3 ViewRight
        {
            get
            {
                Vector3 away = PullUpPos - eye;
                away.y = 0f;
                return Vector3.Cross(Vector3.up, away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.forward);
            }
        }

        /// <summary>
        /// From its pull-up (or a broken-off dive, a flare) back round to the next dive's start, by 'arriveAt'. It carries its
        /// momentum (less any part toward the camera) and curls up and away to the side it was already going (or the other
        /// side from last time). Its wings beat again at once (a blinded thrash first: fast beats for blindedSeconds).
        /// </summary>
        private void Recover(float now, float arriveAt, bool blinded = false)
        {
            // Toward the next dive's start when it lies well to one side; else the way its momentum goes, or the other side from last time.
            Vector3 right = ViewRight;
            float toStart = Vector3.Dot(DiveStart(NextDive, now) - bossPos, right), lateral = Vector3.Dot(velocity, right);
            float side = Mathf.Abs(toStart) > 4f ? Mathf.Sign(toStart) : Mathf.Abs(lateral) > 1.5f ? Mathf.Sign(lateral) : recoverSide;
            recoverSide = -side;
            Enter(QuestDragonState.Circling);
            Play(FlightClip, blinded ? flapOverrideSpeed : 1f, 0.4f, false, 0f);
            if (blinded)
            {
                flapOverrideUntil = now + blindedSeconds;
                Flinch(now, side);
            }
            PlanFlightJoin(now, arriveAt, RecoverVelocity(velocity, bossPos, eye, right, side));
            blendSeconds = 0.6f;                // the flare: the turn out of the dive takes a little longer
        }

        private void DiveFlare(float now, bool last)
        {
            Answered = true;
            holding = false;
            events.RaiseAttackEnded(QuestAttackKind.Dive, true);
            AttackOver?.Invoke(true, false);
            afterMiss = false;
            if (last) { PhaseEnd(now); return; }
            TakeHit();
            WoundWing();                        // QuestDragon.Wounds.cs: the flare tore its wing
            if (NextStepAttack != QuestAttackKind.Dive)
            {
                Debug.Log("[Quest] dragon: blinded, it drops back to the ground");
                restedPending = true;
                Flinch(now, -bankTurn);         // before LandBack: it flaps frantically through the flinch
                LandBack(now, false);
                return;
            }
            Debug.Log("[Quest] dragon: blinded, it veers off and climbs to dive again");
            restedAt = now + blindedSeconds;
            Recover(now, now + blindedSeconds + RestSeconds, true);
        }

        // ---------------------------------------------------------------- back to the ground (the rage, the dive's end)

        /// <summary>
        /// Down to its landing: a glide to above the landing spot (landBackSeconds; hardLandingSeconds when 'hard'), then
        /// Land's last part (the touchdown at touchdownAt: dust and a shake). 'hard': the dive's end, it slams down and lies
        /// stunned and wounded until the rage; otherwise its next attack follows (and the next step goes live).
        /// </summary>
        private void LandBack(float now, bool hard)
        {
            hardLanding = hard;
            standIndex = NextMark(standIndex);  // QuestDragon.Stand.cs: each landing comes down on another of its marks
            landFrom = bossPos;
            Vector3 v = velocity;
            Vector3 toEye = eye - bossPos;
            toEye.y = 0f;
            toEye = toEye.sqrMagnitude > 1e-6f ? toEye.normalized : Vector3.back;
            float toward = Vector3.Dot(v, toEye);
            if (toward > 0f) v -= toEye * toward;          // never toward the camera (the 7 m rule)
            landSeconds = Mathf.Max(0.6f, hard ? hardLandingSeconds : landBackSeconds * Mathf.Lerp(1f, Pace, 0.5f));
            // Blinded, it falls: it starts down at once (a tumble, its wings tucked); else it glides down to its mark.
            landM0 = (v * 0.5f + Vector3.up * (hard ? -1f : 3f)) * landSeconds;
            landClip = landTouched = false;
            windUpDue = float.PositiveInfinity;
            Answered = false;
            tumbleAt = now;
            if (State != QuestDragonState.Circling) Enter(QuestDragonState.Circling);
            if (hard) Play("Dive", 1.4f, 0.3f, false, 0f);                     // tucked, fluttering: out of control
            else if (now - flinchAt < 0.1f) Play("Hover", flapOverrideSpeed, 0.3f, false, 0f);   // the blinded flinch: frantic beats
            else Play(HasClip("Glide") ? "Glide" : "Hover", 1f, 0.5f, false, 0f);
            StartBlend(0.6f);
            To(Move.LandBack, now);
        }

        private void UpdateLandBack(float now)
        {
            float touchdown = row.dragon != null ? row.dragon.landTouchdownAt : 1f;
            Vector3 mark = StandPos;
            Quaternion markRot = StandRot;
            Vector3 above = mark + Vector3.up * (hardLanding ? 2.2f : 3.5f);
            if (!landClip)
            {
                float u = Mathf.Clamp01((now - moveAt) / landSeconds);
                Vector3 m1 = Vector3.down * (hardLanding ? 10f : 3f) * landSeconds;
                bossPos = QuestDragonFlight.Hermite(landFrom, landM0, above, m1, u);
                // It heads along its glide at first, then comes in facing the player (its wings mostly across the view: the 7 m rule).
                bossRot = QuestDragonFlight.LandingRotation(QuestDragonFlight.HermiteTangent(landFrom, landM0, above, m1, u), markRot.eulerAngles.y, u);
                if (hardLanding)
                {
                    // Blinded, it tumbles (a roll wobble, the nose down) with its wings tucked, and flaps wildly at the last.
                    bossRot *= QuestDragonFlight.Tumble(u, now - tumbleAt);
                    if (u >= 0.75f && clip == "Dive") Play("Hover", 1.6f, 0.25f, false, 0f);
                }
                else if (clip == "Glide" && u >= 0.6f) Play("Hover", 1f, 0.4f, false, 0f);
                else if (clip == "Hover" && now >= flapOverrideUntil && now - flinchAt >= 0.4f && now - flinchAt < 0.5f && HasClip("Glide") && u < 0.5f)
                    Play("Glide", 1f, 0.4f, false, 0f);
                if (u < 1f) return;
                // Land's last part: from 0.45 s before its touchdown (0.3 s for the slam).
                landClip = true;
                landOffset = Mathf.Max(0f, touchdown - (hardLanding ? 0.3f : 0.45f));
                Play("Land", hardLanding ? 1.3f : 1f, 0.3f, true, landOffset);
            }
            float t = ClipTime("Land");
            float k = Mathf.Clamp01((t - landOffset) / Mathf.Max(0.05f, touchdown - landOffset));
            bossPos = Vector3.Lerp(above, mark, hardLanding ? k * k : QuestDragonFlight.Ease(k));
            bossRot = Quaternion.Slerp(bossRot, markRot, Time.unscaledDeltaTime * 8f);
            if (!landTouched && t >= touchdown)
            {
                landTouched = true;
                Debug.Log(hardLanding ? "[Quest] dragon: blinded, it slams into the yard" : "[Quest] dragon: it lands again");
            }
            bool settled = t >= ClipLength("Land") || (landTouched && t >= touchdown + (hardLanding ? 0.5f : 0.35f));
            if (!settled) return;
            bossPos = mark;
            if (hardLanding)
            {
                hardLanding = false;
                WoundLeg();                     // QuestDragon.Wounds.cs: it limps from now on
                Stun(now);
                return;
            }
            To(Move.Grounded, now);
            if (furyPending)
            {
                furyPending = false;
                Fury(now);
                return;
            }
            Enter(QuestDragonState.Idle);
            PlayIdle(0.3f);
            RaiseRested();
            NextAttack(now, RestSeconds);
        }

        // ---------------------------------------------------------------- DragonRage

        private void StartRage(float now)
        {
            phaseDone = false;
            if (move == Move.LandBack)
            {
                // Still coming down (a quick skip): the fury once it stands.
                if (hardLanding) { hardLanding = false; WoundLeg(); }
                furyPending = true;
                return;
            }
            if (Airborne)
            {
                furyPending = true;
                LandBack(now, false);
                return;
            }
            Fury(now);
        }

        /// <summary>The rage begins: wounded, it rises in fury (Raging, Roar), then attacks.</summary>
        private void Fury(float now)
        {
            if (!OnTheGround) PlaceOnGround();
            Enter(QuestDragonState.Raging);
            Play("Roar", 1.1f, 0.7f, true, 0f);       // out of the stun: a long fade (the hips rise 0.6 m)
            To(Move.Fury, now);
            Debug.Log("[Quest] dragon: wounded, it rises in fury");
        }

        private void UpdateFury(float now)
        {
            bossPos = StandPos;
            bossRot = Quaternion.Slerp(bossRot, StandRot, Time.unscaledDeltaTime * 4f);
            float roarTo = row.dragon != null ? row.dragon.roarTo : 2.3f;
            if (ClipTime("Roar") < roarTo && ClipTime("Roar") < ClipLength("Roar")) return;
            To(Move.Grounded, now);
            NextAttack(now, 0.5f);
        }

        // ---------------------------------------------------------------- the phases' ends

        /// <summary>
        /// The phase's last step is answered (or skipped by the operator): its end. Each phase keeps its own beat (the
        /// armour's last plates shatter and it shrieks; the dive's last flare tears its wing), then the end move follows
        /// the next phase the run plays (QuestFightPlan.ExitBefore; QuestDragon.Exit.cs): stunned or the crash-landing
        /// before a ground phase, the take-off before the dive, the veer into the gatehouse before the portcullis (on the
        /// ground: the hit and the shriek, the take-off and the rise first).
        /// </summary>
        private void PhaseEnd(float now)
        {
            phaseDone = true;
            slashFlying = slashReturning = false;
            holding = false;
            restedPending = false;              // no step follows in this phase
            restedAt = float.PositiveInfinity;
            TakeHitThrough(row != null ? row.StepCount - 1 : fightStep);
            if (bossStage == QuestStage.DragonArmour) { PlateShattered(now, true); return; }   // its beat; it chooses the exit
            ChooseExit();
            if (bossStage == QuestStage.DragonDive) WoundWing();              // the last flare tore its wing
            if (move == Move.Approach) { stunAfterArrival = true; return; }   // a skip in the arrival: it lands first
            bool crouching = move == Move.TakeOff && airborneAt == float.PositiveInfinity;
            if (phaseExit != QuestFightExit.Ground && crouching) { KeepTakeOff(); return; }     // it lifts off into the exit
            if (phaseExit != QuestFightExit.Ground && OnTheGround) { ShriekBeforeExit(now); return; }
            Exit(now);
        }

        // ---------------------------------------------------------------- the crash (5.3)

        private void StartVeer(float now) => StartVeer(now, velocity);

        /// <summary>The blinded veer into the gatehouse, leaving with 'leaving' (its velocity; the rise's end velocity after a take-off).</summary>
        private void StartVeer(float now, Vector3 leaving)
        {
            gatehouseExit = false;
            holding = false;
            Vector3 crash = CrashPos;
            Vector3 forward = CrashRot * Vector3.forward;
            impact = QuestDragonFlight.ImpactPoint(crash, forward, crashSlideMetres);
            impact.y = crash.y;
            float impactAt = row.dragon != null ? row.dragon.crashImpactAt : 0.5f;
            veerSeconds = QuestDragonFlight.VeerSeconds(bossPos, impact);
            veerTotal = veerSeconds + impactAt;
            pathFrom = bossPos;
            pathTo = impact;
            pathM0 = QuestDragonFlight.VeerVelocity(leaving, bossPos, eye, impact) * veerTotal;
            pathM1 = QuestDragonFlight.ImpactVelocity(forward) * veerTotal;
            StartBlend();
            // Blinded, it plunges on out of control (the Dive pose, fluttering; Crash starts from it), no hovering stop.
            Play("Dive", 1.6f, 0.3f, false, 0f);
            if (State != QuestDragonState.Diving) Enter(QuestDragonState.Diving);
            To(Move.Veer, now);
        }

        private void UpdateVeer(float now)
        {
            float elapsed = now - moveAt;
            float impactAt = row.dragon != null ? row.dragon.crashImpactAt : 0.5f;
            // The slide eases out over the clip's settling too (restAt to its end), so a wing still splayed at restAt is
            // not yet pushed into the gatehouse's jambs.
            float restAt = ClipLength("Crash");
            if (clip != "Crash" && elapsed >= veerSeconds)
            {
                Enter(QuestDragonState.Crashing);
                Play("Crash", 1f, 0.25f, true, 0f);
            }
            float crashTime = clip == "Crash" ? ClipTime("Crash") : 0f;
            float u = clip == "Crash" ? (veerSeconds + crashTime) / veerTotal : elapsed / veerTotal;
            if (u < 1f)
            {
                bossPos = QuestDragonFlight.Hermite(pathFrom, pathM0, pathTo, pathM1, u);
                Quaternion flying = Fly(QuestDragonFlight.HermiteTangent(pathFrom, pathM0, pathTo, pathM1, u), 40f) *
                                    Quaternion.Euler(0f, 0f, QuestDragonFlight.VeerWobble(elapsed, u));
                bossRot = Quaternion.Slerp(flying, CrashRot, QuestDragonFlight.Ease((u - 0.55f) / 0.45f));
            }
            else
            {
                float k = (crashTime - impactAt) / Mathf.Max(0.1f, restAt - impactAt);
                bossPos = Vector3.Lerp(impact, CrashPos, QuestDragonFlight.EaseOut(k));
                bossRot = CrashRot;
            }
            if (clip == "Crash" && crashTime >= ClipLength("Crash")) Pin(now);
        }

        private void Pin(float now)
        {
            bossPos = lastPos = CrashPos;
            bossRot = CrashRot;
            velocity = Vector3.zero;
            QuestStageEntry portRow = events != null && events.spells != null ? events.spells.Stage(QuestStage.DragonPortcullis) : null;
            Enter(QuestDragonState.Pinned);
            Play("Downed", QuestDragonFlight.HeaveSpeed(portRow), 0.35f, false, 0f);
            To(Move.Pinned, now);
        }

        // ---------------------------------------------------------------- DragonPortcullis

        private void StartPortcullis(float now)
        {
            phaseDone = false;
            // A gatehouse exit still under way (QuestDragon.Exit.cs) carries on to its own Pin: no jump under the arch.
            if (gatehouseExit || move == Move.Veer || move == Move.Pinned || move == Move.Dying || move == Move.Dead) return;
            // Nothing before it brought the dragon here (a jump, a skip): it lies under the arch already.
            Pin(now);
        }

        private void UpdatePinned(float now)
        {
            bossPos = CrashPos;
            bossRot = CrashRot;
            if (now < dyingAt) return;
            Enter(QuestDragonState.Dying);
            Play("Death", 1f, 0.08f, true, 0f);
            To(Move.Dying, now);
            SetHealth(0f);          // the grate lands: the last of its health
        }

        private void UpdateDying(float now)
        {
            bossPos = CrashPos;
            bossRot = CrashRot;
            if (ClipTime("Death") < ClipLength("Death")) return;
            Enter(QuestDragonState.Dead);
            Debug.Log("[Quest] dragon: it is dead");
            To(Move.Dead, now);
        }

        // ---------------------------------------------------------------- the answers (QuestDirector)

        /// <summary>
        /// A right result (or the operator's skip with 'last'): the breath turns back, the slash is thrown back, the dive
        /// ends in the flare, a plate shatters. In the wind-up it waits for the attack (turned back at launch +
        /// keptDelay). The operator's skip with nothing live ends the phase now.
        /// </summary>
        private void BossAnswer(bool last)
        {
            float now = Time.unscaledTime;
            if (phaseDone) return;
            if (Answered)
            {
                // A kept answer still waits for its attack: the operator's skip makes it the phase's last.
                if (last) answerLast = true;
                if (last && !AnswerPending) PhaseEndNow(now);
                return;
            }
            if (knockback)
            {
                if (last) PhaseEndNow(now);
                return;
            }
            QuestWindow window = BossWindow;
            QuestAttackKind k = StepAttack;
            if (k == QuestAttackKind.None)
            {
                if (window == QuestWindow.Flight || last) PlateShattered(now, last);
                return;
            }
            if (window == QuestWindow.Flight)
            {
                answerLast = last;
                switch (move)
                {
                    case Move.Breath: TurnBreathBack(now, last); return;
                    case Move.Swipe: SlashBack(now); return;
                    case Move.Dive: DiveFlare(now, last); return;
                }
            }
            else if (window == QuestWindow.WindUp)
            {
                Answered = true;
                answerLast = last;
                turnBackAt = QuestAttackTiming.TurnBackAt(QuestWindow.WindUp, now, launchDue, AttackRow(k).keptDelay);
                return;
            }
            if (last)
            {
                PhaseEndNow(now);
                return;
            }
            // Nothing live and not the last (only an odd skip): the hit lands now.
            TakeHit();
            if (OnTheGround) Recoil(now);
            else { restedPending = true; RaiseRested(); NextAttack(now, RestSeconds); }
        }

        /// <summary>The operator's skip with no attack live (or a ward broken): whatever flies fades, and the phase ends now.</summary>
        private void PhaseEndNow(float now)
        {
            // Skipped during a knockback: the ward is whole again (the rage's end has no next attack stage to refill it).
            if (knockback)
            {
                wardLevel = 1f;
                events.RaiseWard(wardLevel);
            }
            knockback = false;
            if (move == Move.Breath && !Answered)
            {
                LogFaded(QuestAttackKind.Breath);
                events.RaiseAttackEnded(QuestAttackKind.Breath, false);
            }
            if (slashFlying && !slashReturning)
            {
                LogFaded(QuestAttackKind.Swipe);
                events.RaiseAttackEnded(QuestAttackKind.Swipe, false);
            }
            Debug.Log("[Quest] dragon: skipped, " + bossStage + " ends now");
            PhaseEnd(now);
        }

        // ---------------------------------------------------------------- every frame

        private void UpdateBoss()
        {
            if (row == null) return;
            float now = Time.unscaledTime, dt = Mathf.Max(1e-4f, Time.unscaledDeltaTime);
            clipClock += dt * speed * clipSpeed;
            BossPresence(now);
            UpdateFight(now);           // QuestDragon.Fight.cs: the knockback, a timed Rested
            switch (move)
            {
                case Move.Approach: UpdateApproach(now); break;
                case Move.Grounded: UpdateGrounded(now); break;
                case Move.BreathWindUp: UpdateBreathWindUp(now); break;
                case Move.Breath: UpdateBreath(now); break;
                case Move.Stunned: bossPos = StandPos; bossRot = Quaternion.Slerp(bossRot, StandRot, dt * 4f); break;
                case Move.ShakeOff: UpdateShakeOff(now); break;
                case Move.Sway: UpdateSway(now); break;
                case Move.Shatter: UpdateShatter(now); break;
                case Move.Shriek: UpdateShriek(now); break;
                case Move.TakeOff: UpdateTakeOff(now); break;
                case Move.Circle: UpdateCircle(now, dt); break;
                case Move.Join: UpdateJoin(now); break;
                case Move.Bank: UpdateBank(now); break;
                case Move.Dive: UpdateDive(now); break;
                case Move.PullUp: UpdatePullUp(now); break;
                case Move.Veer: UpdateVeer(now); break;
                case Move.Pinned: UpdatePinned(now); break;
                case Move.Dying: UpdateDying(now); break;
                case Move.Recoil: UpdateRecoil(now); break;
                case Move.SwipeWindUp: UpdateSwipeWindUp(now); break;
                case Move.Swipe: UpdateSwipe(now); break;
                case Move.LandBack: UpdateLandBack(now); break;
                case Move.Fury: UpdateFury(now); break;
                case Move.Hop: UpdateHop(now); break;
            }
            UpdateFlap(now, dt);
            ApplyPose(now, dt);
        }

        private void BossPresence(float now)
        {
            if (wand == null) wand = WandInput.Instance;
            bool there = wand == null || (wand.PlayerPresent && wand.IsTracked);
            if (there)
            {
                if (trackedSince < 0f) trackedSince = now;
                lostSince = -1f;
                return;
            }
            trackedSince = -1f;
            if (lostSince < 0f) lostSince = now;
            if (now - lostSince < untrackedGrace || Answered || phaseDone) return;
            // Nobody there: no attack goes on (2.4). A wind-up stops; the fire stops; the slash gutters; the dive breaks off. Nothing counts.
            switch (move)
            {
                case Move.BreathWindUp:
                    Debug.Log("[Quest] dragon: the player is gone, the wind-up stops");
                    ForgetUnseen(QuestAttackKind.Breath);
                    GroundIdle(now + 1f, false);
                    break;
                case Move.Breath:
                    Debug.Log("[Quest] dragon: the player is gone, the fire stops");
                    ForgetUnseen(QuestAttackKind.Breath);
                    LogFaded(QuestAttackKind.Breath);
                    events.RaiseAttackEnded(QuestAttackKind.Breath, false);
                    AttackOver?.Invoke(false, true);
                    GroundIdle(now + 1f, false);
                    break;
                case Move.SwipeWindUp:
                    Debug.Log("[Quest] dragon: the player is gone, it lowers its wing");
                    ForgetUnseen(QuestAttackKind.Swipe);
                    GroundIdle(now + 1f, false);
                    break;
                case Move.Swipe:
                    if (slashReturning) break;
                    Debug.Log("[Quest] dragon: the player is gone, the fire slash gutters out");
                    ForgetUnseen(QuestAttackKind.Swipe);
                    LogFaded(QuestAttackKind.Swipe);
                    slashFlying = false;
                    events.RaiseAttackEnded(QuestAttackKind.Swipe, false);
                    AttackOver?.Invoke(false, true);
                    GroundIdle(now + 1f, false);
                    break;
                case Move.Bank:
                    Debug.Log("[Quest] dragon: the player is gone, it circles on");
                    ForgetUnseen(QuestAttackKind.Dive);
                    Enter(QuestDragonState.Circling);
                    waitingForPlayer = true;
                    windUpDue = float.PositiveInfinity;
                    Play(FlightClip, 1f, 0.4f, false, 0f);
                    CircleOn(now);
                    break;
                case Move.Dive:
                    Debug.Log("[Quest] dragon: the player is gone, it breaks off its dive");
                    ForgetUnseen(QuestAttackKind.Dive);
                    LogFaded(QuestAttackKind.Dive);
                    events.RaiseAttackEnded(QuestAttackKind.Dive, false);
                    AttackOver?.Invoke(false, true);
                    Recover(now, now + RestSeconds);
                    break;
            }
        }

        /// <summary>
        /// The rotation for flying along 'tangent', banked into the turn by its yaw rate. 'lean': in forward flight on the
        /// hovering clip (an upright hover by design) the body leans nose-down with its speed (the Fly clip is level itself).
        /// </summary>
        private Quaternion Fly(Vector3 tangent, float maxPitch, bool lean = false)
        {
            Quaternion level = QuestDragonFlight.Facing(tangent, 0f, maxPitch, bossRot.eulerAngles.y);
            if (lean && clip == "Hover") level *= Quaternion.Euler(QuestDragonFlight.FlightLean(velocity.magnitude), 0f, 0f);
            return level * Quaternion.Euler(0f, 0f, QuestDragonFlight.Bank(yawRate, bankPerYawRate, maxBank));
        }

        /// <summary>
        /// The wingbeat follows the flight (polish, 23 Nov): every frame it flies on the hovering or the flying clip, hard
        /// beats climbing and slow ones sinking (smoothed over 0.3 s); a blinded thrash beats fast. Not on the arrival's
        /// braking, the pull-up, a hold at the pull-up or the blinded fall. Nothing is timed on these clips (the FX's
        /// wingbeat sound reads the clip's own time, so it keeps in step).
        /// </summary>
        private void UpdateFlap(float now, float dt)
        {
            if (!Airborne || (clip != "Hover" && clip != "Fly") || holding || move == Move.PullUp || move == Move.Approach || move == Move.Bank ||
                (move == Move.LandBack && (hardLanding || landClip)))
            {
                flapSpeed = Mathf.MoveTowards(flapSpeed, 1f, dt * 2f);
                return;
            }
            float goal = now < flapOverrideUntil || now - flinchAt < 0.4f ? flapOverrideSpeed : QuestDragonFlight.FlapSpeed(velocity.y);
            flapSpeed = now < flapOverrideUntil || now - flinchAt < 0.4f ? goal : Mathf.Lerp(flapSpeed, goal, Mathf.Clamp01(dt / 0.3f));
            SetClipSpeed(flapSpeed);
        }

        /// <summary>The next move starts from the current rotation and blends into its own over 'seconds' (BlendSeconds).</summary>
        private void StartBlend(float seconds = BlendSeconds)
        {
            blendFrom = bossWrapper != null ? bossWrapper.rotation : bossRot;
            blendAt = Time.unscaledTime;
            blendSeconds = Mathf.Max(0.05f, seconds);
        }

        private void To(Move next, float now)
        {
            if (move == Move.Hop && next != Move.Hop) LeaveHop(now);    // QuestDragon.Stand.cs: cut short, it lands on its target mark
            move = next;
            moveAt = now;
        }

        /// <summary>The blinded flinch at a flare: the head and chest thrown back, a roll jolt to 'side', frantic beats (0.4 s).</summary>
        private void Flinch(float now, float side)
        {
            flinchAt = now;
            flinchSide = side >= 0f ? 1f : -1f;
        }

        /// <summary>A hit's jolt: the body twists to alternate sides and is knocked back from the camera, then settles.</summary>
        private void StartKick(float now)
        {
            kickAt = now;
            kickSide = hitCount % 2 == 0 ? 1f : -1f;
        }

        /// <summary>The next hit's clip: GetHit and its mirror GetHitB take turns once the model has it (the same length).</summary>
        private string NextHitClip()
        {
            hitClip = HasClip("GetHitB") && hitCount % 2 == 1 ? "GetHitB" : "GetHit";
            hitCount++;
            return hitClip;
        }

        /// <summary>
        /// Idle from another frame and at a slightly other speed each time (by a counter, never at random), so no two rests
        /// show the same head turn and tail swing.
        /// </summary>
        private void PlayIdle(float fade)
        {
            idleCount++;
            float length = ClipLength("Idle");
            float offset = Mathf.Repeat(idleCount * 1.37f, length);
            float rate = 0.92f + 0.16f * Mathf.Repeat(idleCount * 0.618f, 1f);
            if (clip == "Idle") { SetClipSpeed(rate); return; }
            Play("Idle", rate, fade, false, offset);
        }

        private void ApplyPose(float now, float dt)
        {
            Quaternion rot = bossRot;
            float b = (now - blendAt) / blendSeconds;
            if (b < 1f) rot = Quaternion.Slerp(blendFrom, rot, QuestDragonFlight.Ease(b));
            float yaw = rot.eulerAngles.y;
            yawRate = Mathf.Lerp(yawRate, Mathf.DeltaAngle(lastYaw, yaw) / dt, Mathf.Clamp01(dt * 4f));
            lastYaw = yaw;
            velocity = Vector3.Lerp(velocity, (bossPos - lastPos) / dt, Mathf.Clamp01(dt * 8f));
            lastPos = bossPos;
            // A hit: a twist to one side (0.15 s in, 0.5 s out) and a knock straight back from the camera (back in 0.4 s).
            float kt = now - kickAt;
            if (kt >= 0f && kt < 0.65f)
            {
                float twist = kt < 0.15f ? QuestDragonFlight.Ease(kt / 0.15f) : 1f - QuestDragonFlight.Ease((kt - 0.15f) / 0.5f);
                rot *= Quaternion.Euler(0f, 8f * kickSide * twist, 0f);
            }
            // The blinded flinch: thrown back and rolled, dying out over half a second.
            float ft = now - flinchAt;
            if (ft >= 0f && ft < 0.6f)
            {
                float k = ft < 0.08f ? ft / 0.08f : 1f - QuestDragonFlight.Ease((ft - 0.08f) / 0.52f);
                rot *= Quaternion.Euler(-25f * k, 0f, 15f * flinchSide * k);
            }
            Vector3 pos = bossPos + LimpOffset(now) + KickJolt(now);    // QuestDragon.Wounds.cs: the wounded leg's dip on the ground
            pos = HopBlend(now, pos);                                   // QuestDragon.Stand.cs: a hop cut short lands on its mark smoothly
            if (bossWrapper != null) bossWrapper.SetPositionAndRotation(pos, rot * LimpRoll(now));
        }

        /// <summary>A hit's knock straight back from the camera (0.25 m, never toward it), back within 0.4 s.</summary>
        private Vector3 KickJolt(float now)
        {
            float kt = now - kickAt;
            if (kt < 0f || kt >= 0.4f) return Vector3.zero;
            Vector3 away = bossPos - eye;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.forward;
            float k = kt < 0.08f ? kt / 0.08f : 1f - QuestDragonFlight.Ease((kt - 0.08f) / 0.32f);
            return away * (0.25f * k);
        }

        private static int debugMode = -1;
        private float debugNext;

        /// <summary>-quest-dragon-debug is on (diagnostics only).</summary>
        private static bool DragonDebugOn
        {
            get
            {
                if (debugMode < 0) debugMode = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-quest-dragon-debug") >= 0 ? 1 : 0;
                return debugMode == 1;
            }
        }

        /// <summary>-quest-dragon-debug: four times a second, where the boss and the camera chain are (diagnostics only).</summary>
        private void DebugPose()
        {
            if (debugMode < 0) debugMode = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-quest-dragon-debug") >= 0 ? 1 : 0;
            if (debugMode == 0 || Time.unscaledTime < debugNext) return;
            debugNext = Time.unscaledTime + 0.25f;
            Camera cam = Camera.main;
            var sb = new System.Text.StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "[Quest] dragon debug {0:0.00} {1} {2} boss {3:F1} rot {4:F0}", Time.unscaledTime, move, State, bossPos, bossRot.eulerAngles);
            if (cam != null)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, " | cam {0} {1:F1} rot {2:F0}", cam.name, cam.transform.position, cam.transform.eulerAngles);
                for (Transform t = cam.transform.parent; t != null; t = t.parent) sb.AppendFormat(CultureInfo.InvariantCulture, " < {0} {1:F0}", t.name, t.localEulerAngles);
            }
            foreach (Camera c in Camera.allCameras) if (c != cam) sb.Append(" | other camera ").Append(c.name).Append(" depth ").Append(c.depth.ToString(CultureInfo.InvariantCulture));
            Debug.Log(sb.ToString());
        }

        /// <summary>The boss's attack targets follow its sockets (after the Animator has posed the bones).</summary>
        private void LateUpdate()
        {
            if (!bossActive) return;
            UpdateLook();
            float now = Time.unscaledTime, dt = Mathf.Max(1e-4f, Time.unscaledDeltaTime);
            ApplyHeave(now, dt);        // QuestDragon.Heave.cs: on top of the Animator's pose
            ApplyWounds(now, dt);       // QuestDragon.Wounds.cs: the slash's wing, the torn wing, the limp
            ApplyAlive(now, dt);        // QuestDragon.Alive.cs: the living layer (head aim, breathing, flight pose)
            DebugPose();
            Transform root = bossWrapper;
            Vector3 p = bossPos;
            Quaternion r = root != null ? root.rotation : bossRot;
            foreach (QuestTarget t in mouthTargets) Follow(t, model != null ? model.mouth : null, p + r * new Vector3(0f, 1.75f, 4.6f), r);
            foreach (QuestTarget t in chestTargets) Follow(t, model != null ? model.chest : null, p + r * new Vector3(0f, 0.9f, 1.9f), r);
            foreach (QuestTarget t in headTargets) Follow(t, model != null ? model.head : null, p + r * new Vector3(0f, 2.25f, 4.0f), r);
        }

        private static void Follow(QuestTarget target, Transform socket, Vector3 fallback, Quaternion fallbackRot)
        {
            if (target == null) return;
            if (socket != null) target.transform.SetPositionAndRotation(socket.position, socket.rotation);
            else target.transform.SetPositionAndRotation(fallback, fallbackRot);
        }
    }
}
