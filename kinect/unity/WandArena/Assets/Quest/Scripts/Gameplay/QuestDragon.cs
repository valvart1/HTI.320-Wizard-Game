using System;
using System.Collections.Generic;
using System.Globalization;
using KinectWand;
using UnityEngine;

namespace WandQuest
{
    /// <summary>Where a cast's result falls against an attack (QUEST-SPEC-ACTS-2-3.md 2.4; QuestAttackTiming.Classify).</summary>
    public enum QuestWindow
    {
        Closed,     // no attack near: a cast is Busy ("Wait for its fire ...")
        Keep,       // up to keepBefore before a wind-up: a right result is kept and turns the attack back at launch + keptDelay
        WindUp,     // from the wind-up's start until launch: answered, turned back at launch + keptDelay
        Flight,     // from launch until it lands, or its hold ends: answered, struck back at once
    }

    /// <summary>
    /// The attack cycle's timing as plain functions (the self test checks them; QuestDragon uses them). Every time
    /// is seconds; clip times are seconds on the clip (QuestDragon measures them on the Animator), so the Animator's
    /// speed (1.15 for the young dragon) is in them.
    /// </summary>
    public static class QuestAttackTiming
    {
        /// <summary>The whole wind-up (the clip's lead-in included): windUp, or slowWindUp at the Hint speed.</summary>
        public static float WindUpSeconds(QuestStageEntry row, bool slow) => slow && row.slowWindUp > 0f ? row.slowWindUp : row.windUp;

        /// <summary>From launch to landing: flight, or slowFlight at the Hint speed.</summary>
        public static float FlightSeconds(QuestStageEntry row, bool slow) => slow && row.slowFlight > 0f ? row.slowFlight : row.flight;

        /// <summary>
        /// The glow in Idle before FireballShot starts: the whole wind-up less the clip's lead-in up to launchAt at the
        /// Animator's speed (1.0 - 0.55 / 1.15 = 0.52 s; at the Hint speed 1.02 s).
        /// </summary>
        public static float GlowSeconds(QuestStageEntry row, bool slow)
        {
            float speed = Mathf.Max(0.01f, row.dragon != null ? row.dragon.animatorSpeed : 1f);
            float lead = (row.dragon != null ? row.dragon.fireballLaunchAt : 0.55f) / speed;
            return Mathf.Max(0f, WindUpSeconds(row, slow) - lead);
        }

        /// <summary>
        /// An attack comes at the Hint speed (2.2, 2.4): the first of its kind in a run (with firstAtHintSpeed), every
        /// one after an unanswered one, and every one once the help has reached Hint.
        /// </summary>
        public static bool Slow(bool firstOfKind, bool firstAtHintSpeed, bool afterMiss, QuestHelp help)
        {
            return (firstOfKind && firstAtHintSpeed) || afterMiss || help >= QuestHelp.Hint;
        }

        /// <summary>
        /// Where a result arriving at 'at' falls, judged by its arrival (2.4): up to keepBefore before the wind-up it
        /// is kept; in the wind-up and in flight (until it lands, or until its hold ends: holdUntil) it answers.
        /// Unknown times are +infinity.
        /// </summary>
        public static QuestWindow Classify(float at, float windUpAt, float launchAt, float holdUntil, float keepBefore)
        {
            if (at < windUpAt - keepBefore) return QuestWindow.Closed;
            if (at < windUpAt) return QuestWindow.Keep;
            if (at < launchAt) return QuestWindow.WindUp;
            if (at <= holdUntil) return QuestWindow.Flight;
            return QuestWindow.Closed;
        }

        /// <summary>When an answered attack is turned back: in flight at once; a result before launch at launch + keptDelay.</summary>
        public static float TurnBackAt(QuestWindow window, float at, float launchAt, float keptDelay)
        {
            return window == QuestWindow.Flight ? at : launchAt + Mathf.Max(0f, keptDelay);
        }

        /// <summary>A gesture under way when the attack would land holds it, at most holdMax, until its result arrives.</summary>
        public static float HoldUntil(float landAt, float holdMax, bool gestureUnderWay)
        {
            return gestureUnderWay ? landAt + Mathf.Max(0f, holdMax) : landAt;
        }

        /// <summary>No wind-up begins while the player is away or untracked; it begins once they have been tracked for 1 s (2.4).</summary>
        public static bool CanWindUp(bool present, bool tracked, float trackedFor, float now, float dueAt)
        {
            return present && tracked && trackedFor >= 1f && now >= dueAt;
        }

        /// <summary>An attack is at most one miss, however many casts failed during it (2.2): true the first time only.</summary>
        public static bool CountMiss(ref bool countedThisAttack)
        {
            if (countedThisAttack) return false;
            countedThisAttack = true;
            return true;
        }

        /// <summary>
        /// The young dragon's drop from the chamber to its heap: the root's height at u (0..1 of the time to
        /// touchdown), falling ever faster, so it stays above the vault's springing line for most of the drop
        /// (from 8 m above the heap: below 2.4 m only in the last tenth).
        /// </summary>
        public static float Descent(float fromY, float toY, float u)
        {
            u = Mathf.Clamp01(u);
            return Mathf.Lerp(fromY, toY, u * u);
        }

        /// <summary>The lift up the shaft after airborneAt: easing in, then out (0..1).</summary>
        public static float Ascent(float u) => QuestEase.Smoothstep(Mathf.Clamp01(u));

        /// <summary>The nearest a dragon whose root stands at 'root' comes to the camera at 'eye', with its snout 'reach' metres ahead of the root.</summary>
        public static float Nearest(Vector3 eye, Vector3 root, float reach)
        {
            return Mathf.Max(0f, Vector3.Distance(eye, root) - Mathf.Max(0f, reach));
        }
    }

    /// <summary>
    /// The dragon (QUEST-SPEC-ACTS-2-3.md 2.4, 3.4, 6.6, 8.2): the only script that moves a dragon or a fireball.
    /// The young dragon of the corridor (CorridorDragon, Build 1; its numbers from the stage row) drops out
    /// of the dark chamber above the breach onto its heap of rubble (Land; the root reaches the heap at
    /// touchdownAt), roars, and spits fireballs: a wind-up (the mouth's glow in Idle, then FireballShot up to
    /// launchAt), the launch from the Mouth socket, the flight to the ward (QuestLevel.WardPoint), and either the
    /// answer (struck back at once in flight; turned back at launch + keptDelay when the result came before launch;
    /// the fireball flies back to the Chest socket in reboundSeconds, then GetHit) or a ward hit; then the rest and
    /// the next wind-up. A gesture under way when a fireball would land holds it short of the ward, sputtering, for
    /// up to holdMax. The first fireball of a run, every one after a miss and every one from the Hint level on come
    /// at the Hint speed. No wind-up begins while the player is away or the wand is untracked, and a fireball under
    /// way fades before the ward (AttackEnded unanswered, no WardHit). After the last answer it flees up the shaft
    /// (TakeOff, then Hover; the lift starts at airborneAt).
    ///
    /// QuestDirector judges the casts (it asks Window) and calls Answer; this script tells the director what
    /// happened through its events. The clips are played by contract name on the model's Animator
    /// (CrossFadeInFixedTime); every key time is measured on the clip (normalized time times the contract's clip
    /// length), with the script's own clip clock (seconds times the Animator's speed) where the Animator cannot say.
    /// It raises DragonStateChanged, AttackStarted, AttackEnded and WardHit. The timing is QuestAttackTiming's.
    ///
    /// The big dragon of Act III (DragonFire, DragonArmour, DragonDive, DragonPortcullis) is QuestDragon.Boss.cs, its
    /// flight QuestDragonFlight. Nothing here ends a phase by itself (THE PLAYER DOES IT, 21 Nov): only a right
    /// result (Answer, or the director's success of a Single stage) or the operator's skip moves a stage on.
    /// </summary>
    [DefaultExecutionOrder(-15)]   // after the director (-20), before the aim and the HUD
    public partial class QuestDragon : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestEvents events;
        public QuestLevel level;
        public QuestDirector director;

        [Header("Timing (seconds)")]
        [Tooltip("From the end of the roar on landing to the first wind-up.")]
        public float firstWindUpDelay = 1.0f;
        [Tooltip("Cross-fade between clips.")]
        public float crossFadeSeconds = 0.15f;
        [Tooltip("A wand lost this long (or the player gone) fades a fireball in flight and stops a wind-up: shorter drops are the Kinect's blinks.")]
        public float untrackedGrace = 0.5f;
        [Tooltip("The whole flight up the shaft when it flees (TakeOff, then Hover), at the young dragon's speed.")]
        public float fleeSeconds = 2.5f;

        [Header("The fireball")]
        [Tooltip("A held fireball waits this far short of the ward (metres).")]
        public float holdShortMetres = 0.45f;

        /// <summary>The dragon's state (Hidden when no dragon plays).</summary>
        public QuestDragonState State { get; private set; } = QuestDragonState.Hidden;

        /// <summary>True from the stage's start until the dragon is gone.</summary>
        public bool Playing => State != QuestDragonState.Hidden;

        /// <summary>The attack it sends (Fireball for the young dragon).</summary>
        public QuestAttackKind Kind { get; private set; } = QuestAttackKind.Fireball;

        /// <summary>True once the first wind-up of the stage began (the stage's time ladder runs from then, 2.2).</summary>
        public bool FirstWindUpBegan { get; private set; }

        /// <summary>The current (or last) attack came at the Hint speed.</summary>
        public bool SlowAttack { get; private set; }

        /// <summary>The attack under way has been answered (it will be turned back, or is being struck back).</summary>
        public bool Answered { get; private set; }

        /// <summary>Seconds until the next wind-up begins (resting, the player there); +inf when none is due.</summary>
        public float SecondsToWindUp => bossActive ? BossSecondsToWindUp
            : State == QuestDragonState.Idle && !fleeAfter && windUpDue < float.PositiveInfinity && PlayerReady
            ? Mathf.Max(0f, windUpDue - Time.unscaledTime) : float.PositiveInfinity;

        /// <summary>Seconds until the launch (in the wind-up: the fireball, the breath's fire, the dive; +inf otherwise).</summary>
        public float SecondsToLaunch => State == QuestDragonState.WindUp ? Mathf.Max(0f, launchDue - Time.unscaledTime) : float.PositiveInfinity;

        /// <summary>Seconds until the attack under way lands: the fireball or the breath's flames reach the ward, the dive its pull-up (negative while it is held; +inf when none is under way).</summary>
        public float SecondsToLand => bossActive ? BossSecondsToLand
            : State == QuestDragonState.Attacking && !Answered ? landAt - Time.unscaledTime : float.PositiveInfinity;

        /// <summary>The window now (2.4): Keep shortly before a wind-up, WindUp, Flight (with the hold), else Closed.</summary>
        public QuestWindow Window
        {
            get
            {
                if (bossActive) return BossWindow;
                if (Answered || fleeAfter) return QuestWindow.Closed;
                float now = Time.unscaledTime;
                switch (State)
                {
                    case QuestDragonState.WindUp: return QuestWindow.WindUp;
                    case QuestDragonState.Attacking: return QuestWindow.Flight;
                    case QuestDragonState.Idle:
                        return QuestAttackTiming.Classify(now, windUpDue, float.PositiveInfinity, float.PositiveInfinity, KeepBefore) == QuestWindow.Keep && PlayerReady
                            ? QuestWindow.Keep : QuestWindow.Closed;
                    default: return QuestWindow.Closed;
                }
            }
        }

        /// <summary>The dragon has landed and roared: the stage's first step is live.</summary>
        public event Action Landed;
        /// <summary>A wind-up began (a kept result is judged now).</summary>
        public event Action WindUpBegan;
        /// <summary>An attack ended: answered or not (unanswered on the ward: a miss; faded because the player left: 'faded').</summary>
        public event Action<bool, bool> AttackOver;
        /// <summary>After a turned-back fireball's hit the rest begins: the next step is live.</summary>
        public event Action Rested;
        /// <summary>The dragon has flown off.</summary>
        public event Action Gone;

        private QuestStageEntry row;
        private QuestStage stage;
        private Transform wrapper;
        private QuestDragonModel model;
        private QuestTarget fireball;
        private Transform drop, land, flee;
        private Vector3 ward;
        private readonly HashSet<QuestAttackKind> seenKinds = new HashSet<QuestAttackKind>();

        private float stateAt;                  // unscaled time the state began
        private string clip = "";               // the clip last asked for
        private float clipClock;                // seconds of that clip since it was asked for (the Animator's speed included)
        private float speed = 1f;
        private float windUpDue = float.PositiveInfinity, launchDue = float.PositiveInfinity, landAt = float.PositiveInfinity;
        private float holdUntil = float.PositiveInfinity, turnBackAt = float.PositiveInfinity;
        private bool holding, reboundStarted, afterMiss, fleeAfter, roared, fleeLifted;
        private bool windUpWasFirst;            // the attack under way is the first of its kind this run (it came at the Hint speed for that)
        private Vector3 launchFrom, reboundFrom;
        private float reboundAt;
        private float trackedSince = -1f, lostSince = -1f;
        private WandInput wand;
        private float clipSpeed = 1f;           // the current clip's speed factor (Play)
        private bool youngBegun;
        // The young dragon alive on its heap (YoungPose): its sway since it began to rest, the turn of each wind-up
        // (the side it fires from alternates), the hit clip it plays (GetHit / GetHitB alternate), its flee's twist;
        // youngCalm fades the sway out once it is sure to flee (straight again before TakeOff).
        private int youngAttacks, youngHits;
        private float youngSwayAt = -1f, youngTurn, youngTurnVelocity, youngYaw, youngRoll, youngCalm = 1f, youngCalmVelocity;
        private string youngHitClip = "GetHit";

        private float KeepBefore => row != null ? row.keepBefore : 1.5f;

        // ---------------------------------------------------------------- called by QuestDirector

        /// <summary>The attack stage begins: the young dragon drops onto its heap (Build 1: CorridorDragon).</summary>
        public void Begin(QuestStage attackStage, QuestStageEntry stageRow)
        {
            if (level == null || stageRow == null) return;
            if (stageRow.act >= 2)
            {
                BeginBoss(attackStage, stageRow);
                return;
            }
            if (Playing && youngBegun && stage == attackStage) return;    // once per stage
            youngBegun = true;
            stage = attackStage;
            row = stageRow;
            wand = WandInput.Instance;
            QuestStepEntry step = row.Step(0);
            Kind = step != null && step.attack != QuestAttackKind.None ? step.attack : QuestAttackKind.Fireball;
            wrapper = row.act == 1 ? level.smallDragon : level.dragon;
            drop = level.Anchor(QuestNames.SmallDragonDrop);
            land = level.Anchor(QuestNames.SmallDragonLand);
            flee = level.Anchor(QuestNames.SmallDragonFlee);
            ward = level.WardPoint(row.station, row.wardMetres);
            fireball = level.TargetFor(stage, 0);
            if (wrapper == null || land == null)
            {
                Debug.LogWarning("[Quest] QuestDragon: the level has no young dragon or no landing point: the attacks come without a dragon");
            }
            else
            {
                wrapper.gameObject.SetActive(true);
                model = QuestDragonModel.Use(wrapper, QuestCommandLine.DragonPlaceholder);
                speed = row.dragon != null && row.dragon.animatorSpeed > 0f ? row.dragon.animatorSpeed : 1f;
                if (model != null && model.animator != null)
                {
                    model.animator.speed = speed;
                    model.animator.updateMode = AnimatorUpdateMode.UnscaledTime;    // on the director's clock: a hit-stop does not shift a window
                    model.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
                Vector3 from = drop != null ? drop.position : land.position + Vector3.up * 8f;
                wrapper.SetPositionAndRotation(from, land.rotation);
            }
            if (fireball != null) fireball.gameObject.SetActive(false);
            roared = false;
            youngAttacks = youngHits = 0;
            youngSwayAt = -1f;
            youngTurn = youngTurnVelocity = youngYaw = youngRoll = youngCalmVelocity = 0f;
            youngCalm = 1f;
            Enter(QuestDragonState.Arriving);
            Play("Land");
        }

        /// <summary>
        /// A right result arrived now and the window (Window) is WindUp or Flight: in flight the fireball is struck
        /// back at once, in the wind-up it is turned back at launch + keptDelay. 'last': the dragon flees after the hit.
        /// </summary>
        public void Answer(bool last)
        {
            if (bossActive)
            {
                BossAnswer(last);
                return;
            }
            if (Answered || !Playing) return;
            QuestWindow window = Window;
            fleeAfter |= last;
            if (window == QuestWindow.Flight)
            {
                Answered = true;
                StrikeBack();
            }
            else if (window == QuestWindow.WindUp)
            {
                Answered = true;
                turnBackAt = QuestAttackTiming.TurnBackAt(QuestWindow.WindUp, Time.unscaledTime, launchDue, row.keptDelay);
            }
            else if (last)
            {
                DriveOff();
            }
        }

        /// <summary>The step is solved without an attack to answer (N in a rest, the time ladder): 'last' drives the dragon off.</summary>
        public void SolvedWithoutAttack(bool last)
        {
            if (bossActive)
            {
                BossAnswer(last);
                return;
            }
            if (!Playing) return;
            if (State == QuestDragonState.WindUp || State == QuestDragonState.Attacking)
            {
                Answer(last);
                return;
            }
            if (last) DriveOff();
        }

        /// <summary>The ward drives it off (the step solving itself, or the last step skipped): a fireball in flight is struck back, then it flees.</summary>
        public void DriveOff()
        {
            if (bossActive)
            {
                BossAnswer(true);
                return;
            }
            fleeAfter = true;
            switch (State)
            {
                case QuestDragonState.Attacking:
                    if (!Answered) { Answered = true; StrikeBack(); }
                    break;
                case QuestDragonState.WindUp:
                case QuestDragonState.Idle:
                    Hit();
                    break;
                // Arriving: it flees once it has landed; Hit: once the hit is over.
            }
        }

        // ---------------------------------------------------------------- every frame

        private bool PlayerReady => trackedSince >= 0f && Time.unscaledTime - trackedSince >= 1f;

        private void Update()
        {
            if (bossActive)
            {
                UpdateBoss();
                return;
            }
            if (!Playing || row == null) return;
            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
            clipClock += dt * speed * clipSpeed;
            UpdatePresence(now);
            switch (State)
            {
                case QuestDragonState.Arriving: UpdateArriving(now); break;
                case QuestDragonState.Idle: UpdateIdle(now); break;
                case QuestDragonState.WindUp: UpdateWindUp(now); break;
                case QuestDragonState.Attacking: UpdateFlight(now); break;
                case QuestDragonState.Hit: UpdateHit(); break;
                case QuestDragonState.Fleeing: UpdateFleeing(now); break;
            }
            YoungPose(now, dt);
        }

        /// <summary>
        /// The young dragon alive on its heap (polish, 23 Nov: it stood frozen in the doorway for 13 s): from its first
        /// rest on, a slow look about (yaw, 4.5 s) and its weight shifting from foot to foot (a lean about its feet, so
        /// they stay on the heap; no slide); each wind-up turns it toward one side, the other side the next time, so the
        /// two fireballs differ. Deterministic (no randomness: the runs stay the same). Only the root turns: the mouth
        /// the fireball leaves from follows, the fireball's flight is the same.
        /// </summary>
        private void YoungPose(float now, float dt)
        {
            if (wrapper == null || land == null) return;
            bool onHeap = State == QuestDragonState.Idle || State == QuestDragonState.WindUp || State == QuestDragonState.Attacking || State == QuestDragonState.Hit;
            if (!onHeap) return;
            if (youngSwayAt < 0f) youngSwayAt = now;
            bool aiming = (State == QuestDragonState.WindUp || State == QuestDragonState.Attacking) && !reboundStarted;
            float turnTo = aiming ? (youngAttacks % 2 == 1 ? 10f : -10f) : 0f;
            youngTurn = Mathf.SmoothDamp(youngTurn, turnTo, ref youngTurnVelocity, 0.45f, Mathf.Infinity, Mathf.Max(dt, 1e-4f));
            float since = now - youngSwayAt;
            float k = QuestEase.Smoothstep(since / 1.5f);
            float a = since * Mathf.PI * 2f / 4.5f;
            // Once the last answer is in (fleeAfter: the fireball on its way back, then the hit) the sway and the turn
            // fade out, so TakeOff starts straight on the heap, as the corridor's fit check (QuestDragonCheck) samples it.
            youngCalm = Mathf.SmoothDamp(youngCalm, fleeAfter ? 0f : 1f, ref youngCalmVelocity, 0.25f, Mathf.Infinity, Mathf.Max(dt, 1e-4f));
            youngYaw = youngCalm * (k * 9f * Mathf.Sin(a) + youngTurn);
            youngRoll = youngCalm * k * 3.5f * Mathf.Sin(a * 0.5f + 0.7f);
            wrapper.SetPositionAndRotation(land.position, land.rotation * Quaternion.Euler(0f, youngYaw, youngRoll));
        }

        /// <summary>The young dragon's hit: GetHit, and GetHitB every other time when the model has it (the same length and key times).</summary>
        private string YoungHitClip()
        {
            const string b = "GetHitB";
            bool hasB = HasClip(b) && (model == null || model.animator == null || model.animator.HasState(0, Animator.StringToHash(b)));
            return hasB && youngHits % 2 == 1 ? b : "GetHit";
        }

        private void UpdatePresence(float now)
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
            if (now - lostSince < untrackedGrace) return;
            // Nobody there: a wind-up stops, a fireball in flight fades before the ward and counts nothing (2.4).
            if (State == QuestDragonState.WindUp && !Answered)
            {
                Debug.Log("[Quest] dragon: the player is gone, the wind-up stops");
                ForgetUnseen(Kind);
                ToIdle(now + 1f);
            }
            else if (State == QuestDragonState.Attacking && !Answered)
            {
                Debug.Log("[Quest] dragon: the player is gone, the fireball fades");
                FireballOff();
                ForgetUnseen(Kind);
                LogFaded(Kind);
                events.RaiseAttackEnded(Kind, false);
                AttackOver?.Invoke(false, true);
                ToIdle(now + 1f);
            }
        }

        private void UpdateArriving(float now)
        {
            if (wrapper == null) { FinishArrival(now); return; }
            float touchdown = row.dragon.landTouchdownAt;
            if (clip == "Land")
            {
                float t = ClipTime("Land");
                Vector3 from = drop != null ? drop.position : land.position + Vector3.up * 8f;
                float u = touchdown > 0f ? t / touchdown : 1f;
                Vector3 p = Vector3.Lerp(new Vector3(from.x, 0f, from.z), new Vector3(land.position.x, 0f, land.position.z), Mathf.Clamp01(u));
                p.y = QuestAttackTiming.Descent(from.y, land.position.y, u);
                wrapper.position = p;
                if (t >= ClipLength("Land")) { Play("Roar"); roared = true; }
                return;
            }
            wrapper.position = land.position;
            if (roared && ClipTime("Roar") >= ClipLength("Roar")) FinishArrival(now);
        }

        private void FinishArrival(float now)
        {
            if (fleeAfter) { Flee(); return; }
            ToIdle(now + firstWindUpDelay);
            Landed?.Invoke();
        }

        private void UpdateIdle(float now)
        {
            if (fleeAfter) { Flee(); return; }
            float trackedFor = trackedSince >= 0f ? now - trackedSince : 0f;
            bool there = wand == null || (wand.PlayerPresent && wand.IsTracked);
            if (QuestAttackTiming.CanWindUp(there, there, trackedFor, now, windUpDue)) BeginWindUp(now);
        }

        /// <summary>
        /// The attack the player left during was the first of its kind: they never saw it, so the next one still comes
        /// slowly (2.4: the first of each kind at the Hint speed).
        /// </summary>
        private void ForgetUnseen(QuestAttackKind kind)
        {
            if (!windUpWasFirst) return;
            windUpWasFirst = false;
            seenKinds.Remove(kind);
        }

        /// <summary>An attack faded because the player left: it counts nothing (the contract's AttackEnded line after it says "unanswered").</summary>
        private static void LogFaded(QuestAttackKind kind)
        {
            Debug.Log("[Quest] attack " + kind + " faded (player away): it counts nothing");
        }

        private void BeginWindUp(float now)
        {
            bool first = !seenKinds.Contains(Kind);
            seenKinds.Add(Kind);
            windUpWasFirst = first;
            QuestHelp help = director != null ? director.Help : QuestHelp.None;
            SlowAttack = QuestAttackTiming.Slow(first, row.firstAtHintSpeed, afterMiss, help);
            float windUp = QuestAttackTiming.WindUpSeconds(row, SlowAttack);
            launchDue = now + windUp;
            glowUntil = now + QuestAttackTiming.GlowSeconds(row, SlowAttack);
            Answered = false;
            turnBackAt = float.PositiveInfinity;
            FirstWindUpBegan = true;
            youngAttacks++;
            Enter(QuestDragonState.WindUp);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] dragon wind-up {0:0.0} s{1}", windUp, SlowAttack ? " (Hint speed)" : ""));
            WindUpBegan?.Invoke();
        }

        private float glowUntil;

        private void UpdateWindUp(float now)
        {
            if (clip != "FireballShot")
            {
                if (now >= glowUntil) Play("FireballShot");
                return;
            }
            // Launch when the clip reaches launchAt (measured on the clip: the Animator's speed is in it).
            if (ClipTime("FireballShot") >= row.dragon.fireballLaunchAt || now >= launchDue + 0.5f) Launch(now);
        }

        private void Launch(float now)
        {
            float flight = QuestAttackTiming.FlightSeconds(row, SlowAttack);
            launchDue = now;
            landAt = now + flight;
            holdUntil = landAt;
            holding = false;
            reboundStarted = false;
            launchFrom = model != null && model.mouth != null ? model.mouth.position : (wrapper != null ? wrapper.position + Vector3.up * 1.2f : ward + Vector3.forward * 5.6f);
            if (fireball != null)
            {
                fireball.transform.position = launchFrom;
                fireball.gameObject.SetActive(true);
            }
            // A result before launch (in the wind-up, or kept) turns it back keptDelay after the launch.
            if (Answered) turnBackAt = QuestAttackTiming.TurnBackAt(QuestWindow.WindUp, now, now, row.keptDelay);
            Enter(QuestDragonState.Attacking);
            events.RaiseAttackStarted(Kind, flight);
        }

        private void UpdateFlight(float now)
        {
            if (reboundStarted)
            {
                UpdateRebound(now);
                return;
            }
            if (Answered && now >= turnBackAt)
            {
                StrikeBack();
                return;
            }
            float flight = Mathf.Max(0.05f, landAt - launchDue);
            float distance = Mathf.Max(0.1f, Vector3.Distance(launchFrom, ward));
            float u = (now - launchDue) / flight;
            if (u >= 1f && !Answered)
            {
                bool underWay = director != null && director.GestureUnderWay;
                if (!holding && underWay)
                {
                    holding = true;
                    holdUntil = QuestAttackTiming.HoldUntil(landAt, row.holdMax, true);
                    Debug.Log("[Quest] dragon: a gesture is under way, the fireball holds before the ward");
                }
                if (!holding || !underWay || now >= holdUntil)
                {
                    WardHit();
                    return;
                }
            }
            float held = 1f - holdShortMetres / distance;
            u = holding ? held : Mathf.Min(u, 1f);
            if (fireball != null) fireball.transform.position = Vector3.Lerp(launchFrom, ward, u);
        }

        private void StrikeBack()
        {
            reboundStarted = true;
            reboundAt = Time.unscaledTime;
            reboundFrom = fireball != null && fireball.gameObject.activeSelf ? fireball.transform.position : ward;
            events.RaiseAttackEnded(Kind, true);
            AttackOver?.Invoke(true, false);
            afterMiss = false;
            if (State != QuestDragonState.Attacking) Enter(QuestDragonState.Attacking);
        }

        private void UpdateRebound(float now)
        {
            float u = (now - reboundAt) / Mathf.Max(0.05f, row.reboundSeconds);
            Vector3 chest = model != null && model.chest != null ? model.chest.position : (wrapper != null ? wrapper.position + Vector3.up : launchFrom);
            if (fireball != null) fireball.transform.position = Vector3.Lerp(reboundFrom, chest, QuestEase.Smoothstep(Mathf.Clamp01(u)));
            if (u >= 1f) Hit();
        }

        private void WardHit()
        {
            FireballOff();
            events.RaiseWardHit(Kind.ToString());
            events.RaiseAttackEnded(Kind, false);
            afterMiss = true;
            AttackOver?.Invoke(false, false);
            ToIdle(Time.unscaledTime + row.rest);
        }

        private void Hit()
        {
            FireballOff();
            Enter(QuestDragonState.Hit);
            youngHitClip = YoungHitClip();
            youngHits++;
            Play(youngHitClip);
        }

        private void UpdateHit()
        {
            if (ClipTime(youngHitClip) < ClipLength(youngHitClip)) return;
            if (fleeAfter) { Flee(); return; }
            ToIdle(Time.unscaledTime + row.rest);
            Rested?.Invoke();
        }

        private void Flee()
        {
            FireballOff();
            fleeLifted = false;
            Enter(QuestDragonState.Fleeing);
            Play("TakeOff");
        }

        private void UpdateFleeing(float now)
        {
            float airborne = row.dragon.takeOffAirborneAt;
            if (clip == "TakeOff" && ClipTime("TakeOff") >= ClipLength("TakeOff")) Play("Hover");
            if (wrapper != null && land != null)
            {
                // The lift starts at airborneAt (measured on TakeOff) and reaches the shaft's top at fleeSeconds.
                float liftFrom = airborne / Mathf.Max(0.01f, speed);
                if (!fleeLifted && (clip != "TakeOff" || ClipTime("TakeOff") >= airborne)) fleeLifted = true;
                float elapsed = now - stateAt;
                float u = fleeLifted ? (elapsed - liftFrom) / Mathf.Max(0.1f, fleeSeconds - liftFrom) : 0f;
                Vector3 top = flee != null ? flee.position : land.position + Vector3.up * 11f;
                Vector3 lift = Vector3.Lerp(land.position, top, QuestAttackTiming.Ascent(u));
                // Polish, 23 Nov (it rose like a lift): the chest thrown back into the climb and banking, it swings out
                // to one side and back to the shaft's middle at the top (0.4 m at most, across the breach, which spans
                // the vault from spring to spring). No yaw: its wings stay along the breach (2.3 m deep, the dragon
                // 3.2 m long), and leaning back (not forward) keeps its length in the hole shorter. Review, 23 Nov:
                // the heap's sway (yaw and lean) has faded out before TakeOff (youngCalm, from the last answer on);
                // whatever is left (a flight driven off from a rest) settles during TakeOff's crouch, before it leaves
                // the heap (the corridor's fit check samples TakeOff unturned), and the swing and the bank come in
                // only once it has climbed clear of the corridor's walls (from a fifth of the lift on, 1.2 m up:
                // lower, its spread wings reach the walls below the vault's springing line).
                float c = Mathf.Clamp01(u);
                float settle = Mathf.Max(QuestEase.Smoothstep(elapsed / Mathf.Max(0.05f, liftFrom)), QuestEase.Smoothstep(c / 0.35f));
                float arc = Mathf.Sin(c * Mathf.PI) * QuestEase.Smoothstep((c - 0.2f) / 0.25f);
                Vector3 side = land.rotation * Vector3.right;
                wrapper.SetPositionAndRotation(lift + side * (0.4f * arc),
                                               land.rotation * Quaternion.Euler(-10f * arc, youngYaw * (1f - settle), youngRoll * (1f - settle) - 8f * arc));
            }
            if (now - stateAt >= fleeSeconds)
            {
                if (wrapper != null) wrapper.gameObject.SetActive(false);
                Enter(QuestDragonState.Hidden);
                Gone?.Invoke();
            }
        }

        // ---------------------------------------------------------------- helpers

        private void ToIdle(float windUpAt)
        {
            windUpDue = windUpAt;
            launchDue = landAt = holdUntil = turnBackAt = float.PositiveInfinity;
            Answered = false;
            holding = reboundStarted = false;
            if (State != QuestDragonState.Idle) Enter(QuestDragonState.Idle);
            Play("Idle");
        }

        private void FireballOff()
        {
            if (fireball != null && fireball.gameObject.activeSelf) fireball.gameObject.SetActive(false);
        }

        private void Enter(QuestDragonState state)
        {
            State = state;
            stateAt = Time.unscaledTime;
            if (events != null) events.RaiseDragonStateChanged(state);
        }

        /// <summary>Cross-fades to a contract clip by its state name (a looping clip already playing goes on).</summary>
        private void Play(string name)
        {
            Play(name, 1f, crossFadeSeconds, false);
        }

        /// <summary>
        /// Cross-fades to a contract clip by its state name at 'clipSpeedFactor' times the dragon's Animator speed
        /// (the inhale at half speed, Downed's heave, the held breath at 0.2). 'restart' plays a clip from 'offset'
        /// seconds of it even when it is the one playing; otherwise a looping clip already playing goes on.
        /// </summary>
        private void Play(string name, float clipSpeedFactor, float fade, bool restart, float offset = 0f)
        {
            SetClipSpeed(clipSpeedFactor);
            if (!restart && clip == name && Loops(name)) return;
            clip = name;
            clipClock = Mathf.Max(0f, offset);
            if (model != null && model.animator != null && model.animator.isActiveAndEnabled)
                model.animator.CrossFadeInFixedTime(name, fade, 0, Mathf.Max(0f, offset));
        }

        /// <summary>The current clip's speed as a factor of the dragon's Animator speed (measured times stay on the clip).</summary>
        private void SetClipSpeed(float factor)
        {
            clipSpeed = Mathf.Max(0.01f, factor);
            if (model != null && model.animator != null) model.animator.speed = speed * clipSpeed;
        }

        /// <summary>The contract's looping clips (QuestStageRows.ClipLoops).</summary>
        public static bool Loops(string name)
        {
            int i = Array.IndexOf(QuestStageRows.ClipNames, name);
            return i >= 0 && i < QuestStageRows.ClipLoops.Length && QuestStageRows.ClipLoops[i];
        }

        /// <summary>
        /// Seconds into a clip since it was asked for, measured on the Animator (normalized time times the contract's
        /// length) while it plays that state, else the script's own clip clock (seconds times the Animator's speed).
        /// </summary>
        private float ClipTime(string name)
        {
            float clock = clip == name ? clipClock : 0f;
            Animator a = model != null ? model.animator : null;
            if (a == null || !a.isActiveAndEnabled || a.runtimeAnimatorController == null) return clock;
            AnimatorStateInfo info = a.IsInTransition(0) ? a.GetNextAnimatorStateInfo(0) : a.GetCurrentAnimatorStateInfo(0);
            if (!info.IsName(name)) return clock;
            return info.normalizedTime * ClipLength(name);
        }

        /// <summary>The contract's length of a clip (QuestStageRows.ClipLengths; QuestDragonCheck holds the FBX to it).</summary>
        public static float ClipLength(string name)
        {
            int i = Array.IndexOf(QuestStageRows.ClipNames, name);
            return i >= 0 && i < QuestStageRows.ClipLengths.Length ? QuestStageRows.ClipLengths[i] : 1f;
        }
    }
}
