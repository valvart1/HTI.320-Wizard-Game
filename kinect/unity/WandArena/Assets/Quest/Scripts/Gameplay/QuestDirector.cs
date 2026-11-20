using System;
using System.Collections;
using System.Globalization;
using KinectWand;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WandQuest
{
    /// <summary>The phases of QuestDirector's state machine.</summary>
    public enum QuestPhase
    {
        Starting,     // the start fade runs
        Aiming,       // the obstacle waits for its spell
        Succeeding,   // the spell's effect plays out (successSeconds)
        Steering,     // the chasm: the plank follows the wand
        Placing,      // the plank lies in the slot and settles
        Travelling,   // the camera glides to the next station
        Victory,      // the crystal shines; the quest restarts by itself
        Restarting,   // the screen fades to black, then the scene reloads
    }

    /// <summary>
    /// How much help a player stuck at an obstacle gets (QuestDirector.Help). Each step adds to the ones before;
    /// the times are the director's fields and count only while someone stands in front of the Kinect.
    /// </summary>
    public enum QuestHelp
    {
        None,          // the normal rules
        Hint,          // 20 s: the hints stay on screen (taking turns) and the target pulses
        AimAnywhere,   // 45 s: the aim covers the whole screen, and a failed gesture whose closest match is the
                       //       obstacle's own gesture counts as that gesture
        AnyCast,       // 75 s: any gesture the bridge reports solves the obstacle ("the temple lends you its magic")
    }

    /// <summary>
    /// The rules of the quest, as a state machine. It is the only script that listens to WandInput's cast events,
    /// and it tells everyone else what happened through QuestEvents (the effects, sounds and HUD listen there):
    ///
    ///   Starting -> Aiming(Lantern) -> Succeeding -> Travelling -> Aiming(Chasm) -> Succeeding -> Steering
    ///            -> Placing -> Travelling -> Aiming(Barrier) -> Succeeding -> Travelling -> Aiming(Crystal)
    ///            -> Succeeding -> Victory -> Restarting -> (the scene reloads)
    ///
    /// A cast during Aiming is judged by Judge(): the right spell on the target succeeds; a wrong spell, a miss or
    /// an unrecognized gesture fizzles (it costs nothing, the HUD gives a hint). A cast in any other phase is
    /// answered with Busy, except a recognized spell in the last moments of a camera move: it is kept and judged
    /// on arrival. An unrecognized gesture is reported a moment late (see HoldFizzle), because the bridge often
    /// fails the first pieces of a zigzag drawn with stops just before it recognizes the whole.
    ///
    /// Nothing here can get stuck: every phase ends on a timer or on something that is guaranteed to end (the
    /// camera move, the plank's own help timer); a player who cannot get a gesture recognized gets more and more
    /// help (QuestHelp) until the obstacle solves itself; the player being away for long restarts the quest; and
    /// R (restart) and N (skip the obstacle) always work. A restart is a scene reload, so no script needs reset code.
    /// </summary>
    [DefaultExecutionOrder(-20)]   // after WandInput (-90), before the aim, the plank and the HUD
    public class QuestDirector : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestEvents events;
        public QuestLevel level;
        public QuestAim aim;
        public PlankController plank;
        public QuestCameraMover mover;
        public QuestFade fade;

        [Header("Timing (seconds)")]
        [Tooltip("From the start until the first obstacle is active (the start fade runs meanwhile).")]
        public float startSeconds = 1.5f;
        [Tooltip("The plank lies in the slot this long before the camera crosses the bridge.")]
        public float plankSettleSeconds = 1.2f;
        public float restartFadeSeconds = 0.8f;
        [Tooltip("How long the victory holds before the quest starts again. 0 = from the command line (-quest-victory-seconds, default 14).")]
        public float victorySeconds = 0f;

        [Header("Help and timeouts (seconds)")]
        [Tooltip("At an obstacle this long without success, the hint stays on screen and the target pulses.")]
        public float stuckHintSeconds = 20f;
        [Tooltip("At an obstacle this long without success, the aim assist covers the whole screen, and a failed gesture whose " +
                 "closest match ('best') is the obstacle's gesture counts. Not earlier: everyday movements often come close to a zigzag.")]
        public float stuckAssistSeconds = 45f;
        [Tooltip("At an obstacle this long without success, any gesture the bridge reports solves it.")]
        public float anyCastSeconds = 75f;
        [Tooltip("At an obstacle this long without success (someone there), it solves itself.")]
        public float solveItselfSeconds = 105f;
        [Tooltip("Nobody in front of the Kinect for this long after any progress: the quest starts over for the next player.")]
        public float nobodyThereSeconds = 45f;
        [Tooltip("Someone stepping in after an absence this long counts as a new player: the stuck timer starts again.")]
        public float newPlayerSeconds = 10f;

        [Header("Gestures in pieces, and casts on arrival")]
        [Tooltip("An unrecognized gesture is reported only once the wand has been slower than this (m/s)...")]
        public float fizzleStillSpeed = 0.4f;
        [Tooltip("...for this long (seconds), or after fizzleHoldMax; a spell recognized meanwhile cancels it.")]
        public float fizzleStillSeconds = 0.5f;
        public float fizzleHoldMax = 2f;
        [Tooltip("A recognized spell this many seconds before the camera arrives is kept and judged on arrival.")]
        public float earlyCastSeconds = 1.5f;

        /// <summary>The current phase.</summary>
        public QuestPhase Phase { get; private set; } = QuestPhase.Starting;

        /// <summary>Seconds since the current phase began.</summary>
        public float PhaseSeconds => Time.unscaledTime - phaseStartedAt;

        /// <summary>Seconds at the current obstacle without a success, counted while someone is there.</summary>
        public float StuckSeconds { get; private set; }

        /// <summary>True when the player seems stuck: the HUD keeps the hint on screen.</summary>
        public bool IsStuck => Phase == QuestPhase.Aiming && StuckSeconds >= stuckHintSeconds;

        /// <summary>How much help the player gets at the current obstacle (None outside Aiming).</summary>
        public QuestHelp Help => Phase != QuestPhase.Aiming ? QuestHelp.None : HelpAt(StuckSeconds, stuckHintSeconds, stuckAssistSeconds, anyCastSeconds);

        /// <summary>True when the last success came from the help (a near miss, any gesture, or the obstacle solving itself).</summary>
        public bool LastSuccessHelped { get; private set; }

        /// <summary>The help step after 'stuck' seconds, as a plain function (QuestGameplaySelfTest checks it).</summary>
        public static QuestHelp HelpAt(float stuck, float hint, float aimAnywhere, float anyCast)
        {
            if (stuck >= anyCast) return QuestHelp.AnyCast;
            if (stuck >= aimAnywhere) return QuestHelp.AimAnywhere;
            return stuck >= hint ? QuestHelp.Hint : QuestHelp.None;
        }

        /// <summary>Seconds until the quest restarts after the victory.</summary>
        public float VictorySecondsLeft => Phase == QuestPhase.Victory ? Mathf.Max(0f, VictoryHold - PhaseSeconds) : 0f;

        /// <summary>The obstacle the player is at (Victory at the end).</summary>
        public QuestStage Stage => events != null ? events.Stage : QuestStage.Lantern;

        /// <summary>The spell the current obstacle needs (null in the victory).</summary>
        public QuestSpellEntry StageSpell => events != null && events.spells != null ? events.spells.ForStage(Stage) : null;

        private float VictoryHold => victorySeconds > 0f ? victorySeconds : QuestCommandLine.VictorySeconds;

        private WandInput wand;
        private float phaseStartedAt;
        private float successSeconds;
        private bool victoryArrived;
        private float absentSince = -1f;

        // An unrecognized gesture waiting to be reported (HoldFizzle).
        private bool fizzlePending;
        private QuestCast pendingFizzle;
        private float fizzleSince, stillSince;

        // A spell recognized just before the camera arrived (earlyCastSeconds).
        private bool earlyPending;
        private string earlySpell, earlyGesture;
        private float earlyConfidence;

        // ---------------------------------------------------------------- start and end

        private void Start()
        {
            if (events == null) events = QuestEvents.Instance;
            if (level == null) level = QuestLevel.Instance;
            if (events == null || level == null || events.spells == null)
            {
                Debug.LogError("[Quest] QuestDirector is missing QuestEvents, QuestLevel or the spell table: the quest cannot run.");
                enabled = false;
                return;
            }
            wand = WandInput.Instance;
            if (wand != null)
            {
                wand.CastStarted += OnCastStarted;
                wand.SpellCast += OnSpellCast;
                wand.CastFailed += OnCastFailed;
            }
            else
            {
                Debug.LogWarning("[Quest] No WandInput in the scene: only the keys drive the quest (N = skip).");
            }
            level.ShowRoomsUpTo(2);
            if (aim != null) aim.SetTarget(null);
            Enter(QuestPhase.Starting);
        }

        private void OnDestroy()
        {
            if (wand == null) return;
            wand.CastStarted -= OnCastStarted;
            wand.SpellCast -= OnSpellCast;
            wand.CastFailed -= OnCastFailed;
        }

        // ---------------------------------------------------------------- the phases

        private void Update()
        {
            UpdatePresence();
            if (fizzlePending) UpdatePendingFizzle();
            switch (Phase)
            {
                case QuestPhase.Starting:
                    if (PhaseSeconds >= startSeconds) BeginStage(QuestStage.Lantern);
                    break;
                case QuestPhase.Aiming:
                    UpdateHelp();
                    break;
                case QuestPhase.Succeeding:
                    if (PhaseSeconds >= successSeconds) AfterSuccess();
                    break;
                case QuestPhase.Steering:
                    if (plank == null || plank.IsPlaced)
                    {
                        events.RaisePlankPlaced();
                        Enter(QuestPhase.Placing);
                    }
                    break;
                case QuestPhase.Placing:
                    if (PhaseSeconds >= plankSettleSeconds) StartTravel();
                    break;
                case QuestPhase.Travelling:
                    if (mover == null || !mover.IsMoving) Arrive();
                    break;
                case QuestPhase.Victory:
                    if (!victoryArrived && (mover == null || !mover.IsMoving))
                    {
                        victoryArrived = true;
                        events.RaiseCameraArrived((int)QuestStage.Victory);
                    }
                    if (PhaseSeconds >= VictoryHold) Restart(null);
                    break;
            }
        }

        /// <summary>An obstacle becomes active: its target can be aimed at and cast on.</summary>
        private void BeginStage(QuestStage stage)
        {
            StuckSeconds = 0f;
            if (aim != null) aim.SetTarget(level.TargetFor(stage));
            Enter(QuestPhase.Aiming);
            events.RaiseStageChanged(stage);
            if (earlyPending)
            {
                // Cast in the last moments of the walk: judged now, as if it had come a moment later.
                earlyPending = false;
                Debug.Log("[Quest] judging the " + earlyGesture + " cast just before arriving");
                if (aim != null) aim.ForgiveNextCast();
                OnSpellCast(earlySpell, earlyGesture, earlyConfidence);
            }
        }

        /// <summary>The right spell hit: the effect plays for the spell's successSeconds.</summary>
        private void Succeed(QuestCast cast, bool helped = false)
        {
            fizzlePending = false;
            LastSuccessHelped = helped;
            QuestTarget target = level.TargetFor(Stage);
            cast.target = target;
            cast.aimPoint = aim != null ? aim.PointOnTarget(cast.viewportPoint, target) : target.AimPoint;
            successSeconds = Mathf.Max(0.1f, cast.spell.successSeconds);
            if (aim != null) aim.SetTarget(null);
            Enter(QuestPhase.Succeeding);
            if (Stage == QuestStage.Chasm && plank != null) plank.Lift(successSeconds);
            events.RaiseSpellSucceeded(cast);
        }

        private void AfterSuccess()
        {
            switch (Stage)
            {
                case QuestStage.Chasm:
                    if (plank != null) plank.BeginFollow();
                    Enter(QuestPhase.Steering);
                    events.RaisePlankGrabbed();
                    break;
                case QuestStage.Crystal:
                    Enter(QuestPhase.Victory);
                    victoryArrived = false;
                    events.RaiseVictory();
                    StartMove((int)QuestStage.Crystal);     // the slow push-in on the shining crystal
                    break;
                default:
                    StartTravel();
                    break;
            }
        }

        /// <summary>On to the next station; the rooms ahead are switched on first.</summary>
        private void StartTravel()
        {
            int from = (int)Stage;
            level.ShowRoomsUpTo(from + 3);
            Enter(QuestPhase.Travelling);
            StartMove(from);
        }

        private void StartMove(int path)
        {
            float seconds = path >= 0 && path < level.paths.Length && level.paths[path] != null ? level.paths[path].seconds : 0f;
            events.RaiseCameraMoveStarted(path, path + 1, seconds);
            if (mover != null) mover.Move(path);
        }

        private void Arrive()
        {
            var next = (QuestStage)((int)Stage + 1);
            events.RaiseCameraArrived((int)next);
            BeginStage(next);
        }

        private void Enter(QuestPhase phase)
        {
            Phase = phase;
            phaseStartedAt = Time.unscaledTime;
        }

        // ---------------------------------------------------------------- casts (WandInput's events)

        private void OnCastStarted()
        {
            if (aim != null) aim.Latch();
            events.RaiseCastBegan();
        }

        private void OnSpellCast(string spell, string gesture, float confidence)
        {
            fizzlePending = false;     // the failed pieces before were part of this gesture
            if (Phase == QuestPhase.Travelling && mover != null && mover.SecondsLeft <= earlyCastSeconds && (int)Stage + 1 < (int)QuestStage.Victory)
            {
                earlyPending = true;
                earlySpell = spell;
                earlyGesture = gesture;
                earlyConfidence = confidence;
                return;
            }

            QuestSpellEntry entry = events.spells.ForGesture(gesture);
            bool onTarget = ResolveAim(out Vector2 point);
            QuestCast cast = NewCast(entry, gesture, confidence, point, "");
            if (Judge(Phase == QuestPhase.Aiming, StageSpell, entry, onTarget, out QuestFizzle why))
            {
                Succeed(cast);
                return;
            }
            if (Help >= QuestHelp.AnyCast)
            {
                Gift(point, "any gesture after " + anyCastSeconds.ToString("0", CultureInfo.InvariantCulture) + " s: " + gesture);
                return;
            }
            if (why == QuestFizzle.OffTarget && aim != null) aim.WidenAssist();
            events.RaiseSpellFizzled(why, cast);
        }

        private void OnCastFailed(string reason, string best)
        {
            ResolveAim(out Vector2 point);
            QuestCast cast = NewCast(null, "", 0f, point, reason);
            if (Phase != QuestPhase.Aiming)
            {
                events.RaiseSpellFizzled(QuestFizzle.Busy, cast);
                return;
            }

            // A long-stuck player: a near miss of the right gesture counts, later any movement at all.
            bool unsure = reason == "unrecognized" || reason == "too_short";
            QuestSpellEntry needed = StageSpell;
            QuestHelp help = Help;
            if (help >= QuestHelp.AimAnywhere && unsure && needed != null && string.Equals(best, needed.gesture, StringComparison.OrdinalIgnoreCase))
            {
                Gift(point, "a near miss (best " + best + ") after " + stuckAssistSeconds.ToString("0", CultureInfo.InvariantCulture) + " s");
                return;
            }
            if (help >= QuestHelp.AnyCast && reason != "lost_tracking")
            {
                Gift(point, "any gesture after " + anyCastSeconds.ToString("0", CultureInfo.InvariantCulture) + " s: " + reason);
                return;
            }
            if (unsure) HoldFizzle(cast);
            else events.RaiseSpellFizzled(QuestFizzle.NotRecognized, cast);
        }

        /// <summary>The help solves the obstacle: as if its spell had been cast where the wand points.</summary>
        private void Gift(Vector2 point, string why)
        {
            QuestSpellEntry entry = StageSpell;
            if (entry == null) return;
            Debug.Log("[Quest] help: " + Stage + " solved by " + why);
            Succeed(NewCast(entry, entry.gesture, 0.5f, point, ""), true);
        }

        /// <summary>
        /// An unrecognized piece of a gesture is reported only once the wand has come to rest (or after
        /// fizzleHoldMax): a zigzag drawn with stops at its corners often fails piece by piece before the
        /// bridge recognizes the joined whole, and a fizzle just before the success would spoil it.
        /// </summary>
        private void HoldFizzle(QuestCast cast)
        {
            if (fizzlePending) return;     // the earlier piece is still waiting: one fizzle for the whole movement
            fizzlePending = true;
            pendingFizzle = cast;
            fizzleSince = Time.unscaledTime;
            stillSince = -1f;
        }

        private void UpdatePendingFizzle()
        {
            float now = Time.unscaledTime;
            bool moving = wand != null && wand.Speed > fizzleStillSpeed;
            if (moving) stillSince = -1f;
            else if (stillSince < 0f) stillSince = now;
            bool rested = stillSince >= 0f && now - stillSince >= fizzleStillSeconds;
            if (!rested && now - fizzleSince < fizzleHoldMax) return;
            fizzlePending = false;
            if (Phase == QuestPhase.Aiming) events.RaiseSpellFizzled(QuestFizzle.NotRecognized, pendingFizzle);
        }

        /// <summary>
        /// The rules for a recognized gesture, as a plain function (QuestGameplaySelfTest checks it):
        /// only while an obstacle waits; the right story spell for this obstacle; pointed at its target.
        /// </summary>
        public static bool Judge(bool aiming, QuestSpellEntry needed, QuestSpellEntry cast, bool onTarget, out QuestFizzle why)
        {
            why = QuestFizzle.Busy;
            if (!aiming || needed == null) return false;
            if (cast == null || cast.stage != needed.stage)
            {
                why = QuestFizzle.WrongSpell;
                return false;
            }
            if (!onTarget)
            {
                why = QuestFizzle.OffTarget;
                return false;
            }
            return true;
        }

        private bool ResolveAim(out Vector2 point)
        {
            if (aim == null)
            {
                point = wand != null ? wand.ScreenPoint : new Vector2(0.5f, 0.5f);
                return true;
            }
            return aim.ResolveCast(out point);
        }

        private QuestCast NewCast(QuestSpellEntry entry, string gesture, float confidence, Vector2 point, string reason)
        {
            // The obstacle's target while there is one; null between obstacles (QuestCast.target).
            bool atObstacle = Phase == QuestPhase.Aiming || Phase == QuestPhase.Succeeding ||
                              Phase == QuestPhase.Steering || Phase == QuestPhase.Placing;
            return new QuestCast
            {
                spell = entry,
                gesture = gesture ?? "",
                confidence = confidence,
                target = atObstacle ? level.TargetFor(Stage) : null,
                viewportPoint = point,
                aimPoint = aim != null ? aim.PointAlongRay(point, 5f) : Vector3.zero,
                reason = reason ?? "",
            };
        }

        // ---------------------------------------------------------------- help, absence, keys

        private bool PlayerPresent => wand == null || wand.PlayerPresent;

        private void UpdateHelp()
        {
            if (PlayerPresent) StuckSeconds += Time.unscaledDeltaTime;
            if (StuckSeconds >= solveItselfSeconds)
            {
                Vector2 point = new Vector2(0.5f, 0.5f);
                if (aim != null) aim.TargetViewport(out point);
                Gift(point, "itself after " + solveItselfSeconds.ToString("0", CultureInfo.InvariantCulture) + " s");
                return;
            }
            if (aim == null) return;
            aim.Beacon = StuckSeconds >= stuckHintSeconds;
            bool everywhere = StuckSeconds >= stuckAssistSeconds;
            if (everywhere && !aim.AssistEverywhere)
            {
                Debug.Log(string.Format(CultureInfo.InvariantCulture,
                    "[Quest] {0} s at {1} without success: the aim now covers the whole screen", stuckAssistSeconds, Stage));
            }
            aim.AssistEverywhere = everywhere;
        }

        /// <summary>Nobody there for long after some progress: start over, so the next player begins at the lantern.</summary>
        private void UpdatePresence()
        {
            float now = Time.unscaledTime;
            if (PlayerPresent)
            {
                // Someone stepping in after a longer absence is probably a new player: their help timer starts fresh.
                if (absentSince >= 0f && now - absentSince >= newPlayerSeconds) StuckSeconds = 0f;
                absentSince = -1f;
                return;
            }
            if (absentSince < 0f) absentSince = now;
            bool progress = !(Stage == QuestStage.Lantern && (Phase == QuestPhase.Starting || Phase == QuestPhase.Aiming));
            if (progress && Phase != QuestPhase.Restarting && now - absentSince >= nobodyThereSeconds)
            {
                Restart(string.Format(CultureInfo.InvariantCulture, "nobody in front of the Kinect for {0:0} s", nobodyThereSeconds));
            }
        }

        /// <summary>R, the victory's end, or nobody there: fade out and reload the scene. reason is logged (null = none).</summary>
        public void Restart(string reason)
        {
            if (Phase == QuestPhase.Restarting || !enabled) return;
            if (!string.IsNullOrEmpty(reason)) Debug.Log("[Quest] " + reason + ": starting over");
            QuestPhase before = Phase;
            Enter(QuestPhase.Restarting);
            if (aim != null) aim.SetTarget(null);
            events.RaiseRestarting();
            if (fade != null) fade.FadeOut(restartFadeSeconds);
            StartCoroutine(ReloadAfterFade(before));
        }

        private IEnumerator ReloadAfterFade(QuestPhase before)
        {
            yield return new WaitForSecondsRealtime(restartFadeSeconds);
            Time.timeScale = 1f;     // in case a hit-stop was running
            Scene scene = gameObject.scene;
            if (scene.buildIndex >= 0)
            {
                SceneManager.LoadScene(scene.buildIndex);
                yield break;
            }
            // Only in the editor, with the scene missing from the build settings (QuestSceneBuilder adds it).
            Debug.LogError("[Quest] Cannot reload " + scene.name + ": it is not in the build settings. Run Wizard Quest/Build Scene.");
            if (fade != null) fade.FadeIn(0.5f);
            Enter(before);
        }

        /// <summary>N: skip the current obstacle as if the right spell had hit (for whoever runs the demo).</summary>
        public void Skip()
        {
            switch (Phase)
            {
                case QuestPhase.Aiming:
                {
                    QuestSpellEntry entry = StageSpell;
                    if (entry == null) return;
                    Debug.Log("[Quest] skip " + Stage);
                    Vector2 point = new Vector2(0.5f, 0.5f);
                    if (aim != null) aim.TargetViewport(out point);
                    Succeed(NewCast(entry, entry.gesture, 1f, point, ""), true);
                    break;
                }
                case QuestPhase.Steering:
                    Debug.Log("[Quest] skip " + Stage + ": the plank goes into place");
                    if (plank != null) plank.SnapNow();
                    break;
                default:
                    Debug.Log("[Quest] skip: nothing to skip while " + Phase);
                    break;
            }
        }
    }
}
