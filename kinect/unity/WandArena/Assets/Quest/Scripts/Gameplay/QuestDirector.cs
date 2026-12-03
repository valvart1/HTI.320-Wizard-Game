using System;
using System.Collections;
using System.Collections.Generic;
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
        Code,         // the code door: the code is typed on the box's keypad (no cast; the player may leave)
        Window,       // an attack stage: the dragon attacks, and a cast answers an attack in its window (QuestDragon)
        Waiting,      // a stage after the code door waits for the player to be back and tracked for 1 s (waitForPlayer)
        Ending,       // the sanctum crystal's new ending (medium, full): the vision, ActEnded(1), the far wall opens (QuestDirector.Flow.cs)
        Reacting,     // the dragon reacts between two boss phases (at least 5 s): the next phase's card shows, its target not live yet
        Outro,        // the dawn after the final crystal: the push-in, then Victory and RunFinished
        Jumping,      // a dip to black: fade out, the camera jumps to a station, fade in (a walk without a path)
        Title,        // the title screen before the quest: the castle in the sky, waiting for a player to draw the circle (QuestEvents.Title*)
        Listening,    // the Keeper speaks before the next stage begins (the yard's k08, the cave's k09; QuestDirector.Keeper.cs)
    }

    /// <summary>
    /// How much help a player stuck at an obstacle gets (QuestDirector.Help). The help is guidance: the player still
    /// does the action (THE PLAYER DOES IT, a team decision of 21 Nov 2026): nothing ever solves a step by itself,
    /// and AimAnywhere is the highest level. Each level adds to the ones before; the times (and, for the new stages,
    /// the misses) are in the stage's row (QuestStageEntry, QuestHelpSet) and count only while someone stands in
    /// front of the Kinect. Act I's four in short: Hint at 20 s, AimAnywhere at 45 s. The rows' anyCastSeconds,
    /// solveSeconds and third miss threshold are no longer read. Only the operator's Enter (or N) skips a step.
    /// </summary>
    public enum QuestHelp
    {
        None,          // the normal rules
        Hint,          // the hints stay on screen (taking turns) and the target pulses
        AimAnywhere,   // the top: the aim covers the whole screen, and a failed gesture whose closest match is the
                       // obstacle's own gesture counts as that gesture (a near miss: the player still drew it)
                       // (Build 1's fourth level, AnyCast, is gone: no gesture but the step's own ever counts)
    }

    /// <summary>
    /// The rules of the quest, as a state machine. It is the only script that listens to WandInput's cast events,
    /// and it tells everyone else what happened through QuestEvents (the effects, sounds and HUD listen there):
    ///
    ///   (Title ->) Starting -> Aiming(Lantern) -> Succeeding -> Travelling -> Aiming(Chasm) -> Succeeding -> Steering
    ///            -> Placing -> Travelling -> Aiming(Barrier) -> Succeeding -> Travelling -> Aiming(Crystal)
    ///            -> Succeeding -> Victory -> Restarting -> (the scene reloads, to the title again)
    ///
    /// The title screen comes first at every start and restart (QuestDirector.Title.cs; -quest-no-title or a level
    /// without its title pose start at the lantern as before): the castle in the night sky until a player on the mark
    /// draws the circle (or the operator presses Enter), the dive into the castle, then Starting as before.
    ///
    /// A run plays the stages of its length (QuestRun.Length; the lists in the stage table) that this director can
    /// play (Built). What a stage does is decided by its row (its kind, its steps, its station), not by a switch over
    /// stages: Single and Carry stages aim (Aiming; a carry then Steering and Placing); the code door (Code) waits for
    /// the code typed on the box (QuestKeypad), with its own clock; an attack stage (Window) lets QuestDragon attack
    /// and judges a cast against the attack's window; a stage after the code door waits for the player (Waiting).
    /// Build 1 of the dragon storyline plays Act I's six stages (medium: up to the sanctum's crystal, which then ends
    /// in today's victory); the sanctum's new ending, the stair and Acts II-III are Build 2's.
    ///
    /// A cast during Aiming is judged by Judge(): the right spell on the target succeeds; a wrong spell, a miss or
    /// an unrecognized gesture fizzles (it costs nothing, the HUD gives a hint). A cast in any other phase is
    /// answered with Busy, except a recognized spell in the last moments of a camera move: it is kept and judged
    /// on arrival. An unrecognized gesture is reported a moment late (see HoldFizzle), because the bridge often
    /// fails the first pieces of a zigzag drawn with stops just before it recognizes the whole.
    ///
    /// THE PLAYER DOES IT (21 Nov 2026): a step waits for the player. A player who cannot get a gesture recognized
    /// gets more and more guidance (QuestHelp, by time and by misses: the hints, the pulsing target, slower attacks,
    /// at the top AimAnywhere with near misses), a carry's drop zone grows, the code door's box shows the digits;
    /// but nothing completes an action for the player: no step solves itself, no carry places itself, the code door
    /// opens only on the right code (box keypad or the computer's keyboard). The player being away for long
    /// restarts the quest (not at the code door: it waits for the code); ENTER (the operator's emergency key; N is
    /// its alias for the test tools) skips to the next sequence, and R restarts. A restart is a scene reload, so no
    /// script needs reset code.
    /// </summary>
    [DefaultExecutionOrder(-20)]   // after WandInput (-90), before the aim, the plank and the HUD
    public partial class QuestDirector : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestEvents events;
        public QuestLevel level;
        public QuestAim aim;
        public PlankController plank;
        public QuestCameraMover mover;
        public QuestFade fade;
        public QuestDragon dragon;
        public QuestKeypad keypad;

        [Header("Timing (seconds)")]
        [Tooltip("From the start until the first obstacle is active (the start fade runs meanwhile).")]
        public float startSeconds = 1.5f;
        [Tooltip("A carried object lies in its slot this long before the game moves on, when its stage row has no placedSeconds.")]
        public float plankSettleSeconds = 1.2f;
        public float restartFadeSeconds = 0.8f;
        [Tooltip("How long the victory holds before the quest starts again. 0 = from the command line (-quest-victory-seconds, default 14).")]
        public float victorySeconds = 0f;
        [Tooltip("The lantern's light reaches the door and the code's numerals appear this long into its success effect (3.1).")]
        public float codeShowDelay = 1.2f;
        [Tooltip("waitForPlayer: the player must have been present and tracked this long before the stage goes live (2.5).")]
        public float backAndTrackedSeconds = 1f;

        [Header("Help and timeouts (seconds)")]
        [Tooltip("The help times of the stage rows (QuestStageRows) are multiplied by this (the stuck autopilot: 0.2).")]
        public float helpTimeScale = 1f;
        [Tooltip("Nobody in front of the Kinect for this long after any progress: the quest starts over for the next player.")]
        public float nobodyThereSeconds = 45f;
        [Tooltip("The code door (awayOk, so the restart above is off there): nobody in front of the Kinect and no code key for this long, and the quest starts over (a run abandoned at the door; polish, 22 Nov). 0: never.")]
        public float abandonedDoorSeconds = 120f;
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
        [Tooltip("A gesture counts as under way (an attack holds before the ward) from cast_start until its result, at most this long...")]
        public float castUnderWaySeconds = 5f;
        [Tooltip("...or while the wand has moved faster than fizzleStillSpeed within this many seconds (2.4).")]
        public float wandMovingSeconds = 0.5f;

        /// <summary>The current phase.</summary>
        public QuestPhase Phase { get; private set; } = QuestPhase.Starting;

        /// <summary>Seconds since the current phase began.</summary>
        public float PhaseSeconds => Time.unscaledTime - phaseStartedAt;

        /// <summary>Seconds at the current obstacle without a success, counted while someone is there (an attack stage: from its first wind-up, per stage).</summary>
        public float StuckSeconds { get; private set; }

        /// <summary>True when the player seems stuck: the HUD keeps the hint on screen.</summary>
        public bool IsStuck => (Phase == QuestPhase.Aiming || Phase == QuestPhase.Window) && Help >= QuestHelp.Hint;

        /// <summary>How much help the player gets at the current step (None outside Aiming and Window).</summary>
        public QuestHelp Help => Phase != QuestPhase.Aiming && Phase != QuestPhase.Window ? QuestHelp.None : HelpNow;

        private QuestHelp HelpNow => HelpAt(StuckSeconds, StageHelp, StepMisses, 0, stepStartHelp, EffectiveScale);

        /// <summary>True when the last success came with help (a near miss that the help let count) or from the operator's skip.</summary>
        public bool LastSuccessHelped { get; private set; }

        /// <summary>Misses on the current step (fizzles NotRecognized, WrongSpell, OffTarget, and unanswered attacks, at most one per attack; Busy is never one).</summary>
        public int StepMisses { get; private set; }

        /// <summary>The help level the current step started at (help carried forward, 2.2).</summary>
        public QuestHelp StepStartHelp => stepStartHelp;

        /// <summary>A gesture is under way: cast_start without a result yet, or the wand moving fast just now (an attack holds before the ward, 2.4).</summary>
        public bool GestureUnderWay
        {
            get
            {
                float now = Time.unscaledTime;
                bool pending = castBeganAt > castResolvedAt && now - castBeganAt < castUnderWaySeconds;
                return pending || now - wandFastAt <= wandMovingSeconds;
            }
        }

        /// <summary>The run's numbers so far (the end screen's).</summary>
        public QuestRunStats Stats { get; } = new QuestRunStats();

        /// <summary>True once the run's time budget has logged "budget behind" for the operator (2.9; it changes nothing).</summary>
        public bool BudgetBehind { get; private set; }

        /// <summary>
        /// The help step after 'stuck' seconds, as a plain function (QuestGameplaySelfTest checks it). A time below 0
        /// never comes. AimAnywhere is the top: there is no level after it (THE PLAYER DOES IT).
        /// </summary>
        public static QuestHelp HelpAt(float stuck, float hint, float aimAnywhere)
        {
            if (aimAnywhere >= 0f && stuck >= aimAnywhere) return QuestHelp.AimAnywhere;
            return hint >= 0f && stuck >= hint ? QuestHelp.Hint : QuestHelp.None;
        }

        /// <summary>
        /// The help step of a row's help set after 'stuck' seconds (times multiplied by 'scale') and 'misses' on
        /// the step: whichever of the two gives more help (2.2). A plain function (QuestGameplaySelfTest checks it).
        /// The set's two flags (aimAnywhereFromStart, nearMissFromStart) are not levels: the director applies them
        /// beside the ladder (the aim, the near miss), so the Hint still comes by its own time or misses.
        /// </summary>
        public static QuestHelp HelpAt(float stuck, QuestHelpSet help, int misses, float scale = 1f)
        {
            QuestHelp byTime = HelpByTime(stuck, help, scale), byMisses = HelpByMisses(help, misses);
            return byTime > byMisses ? byTime : byMisses;
        }

        /// <summary>
        /// The whole rule (2.2, 8.2): the level by time and by the step's misses and strikes (a Shade's blow counts as
        /// a miss), never below the level the step started at (help carried forward). A plain function.
        /// </summary>
        public static QuestHelp HelpAt(float stuck, QuestHelpSet help, int misses, int strikes, QuestHelp startLevel, float scale = 1f)
        {
            QuestHelp level = HelpAt(stuck, help, misses + strikes, scale);
            return level > startLevel ? level : startLevel;
        }

        /// <summary>The same with the row and the run's length (the row's shortHelp in short). A plain function.</summary>
        public static QuestHelp HelpAt(float stuck, QuestStageEntry row, QuestLength length, int misses, int strikes, QuestHelp startLevel, float scale = 1f)
        {
            return HelpAt(stuck, row != null ? row.Help(length) : null, misses, strikes, startLevel, scale);
        }

        /// <summary>The help step by time alone (times multiplied by 'scale'; below 0 = never). anyCastSeconds and solveSeconds are not read.</summary>
        public static QuestHelp HelpByTime(float stuck, QuestHelpSet help, float scale = 1f)
        {
            if (help == null) return QuestHelp.None;
            return HelpAt(stuck, help.hintSeconds * scale, help.aimAnywhereSeconds * scale);
        }

        /// <summary>The help step by the misses on the step alone (missThresholds: Hint, AimAnywhere; -1 = never; a third value is not read).</summary>
        public static QuestHelp HelpByMisses(QuestHelpSet help, int misses)
        {
            int[] t = help != null ? help.missThresholds : null;
            if (t == null) return QuestHelp.None;
            if (t.Length > 1 && t[1] >= 0 && misses >= t[1]) return QuestHelp.AimAnywhere;
            if (t.Length > 0 && t[0] >= 0 && misses >= t[0]) return QuestHelp.Hint;
            return QuestHelp.None;
        }

        /// <summary>
        /// Help carried forward to a new step (2.2), as a plain function: a further step of the same stage starts one
        /// level below where the last step ended; a step whose gesture needed AimAnywhere or more earlier in the run
        /// starts at Hint at least (and its near misses count from its first cast).
        /// </summary>
        public static QuestHelp CarriedHelp(bool sameStage, QuestHelp lastStepEnded, bool gestureNeededHelp)
        {
            QuestHelp level = sameStage && lastStepEnded > QuestHelp.None ? lastStepEnded - 1 : QuestHelp.None;
            if (gestureNeededHelp && level < QuestHelp.Hint) level = QuestHelp.Hint;
            return level;
        }

        /// <summary>
        /// The rule of QuestStageEntry.waitForPlayer, as a plain function: the stage at 'index' of a run waits for
        /// the player (present and tracked for 1 s) only if its row says so and the run's stage before it let the
        /// player leave (awayOk: the chasm after the code door). In short the chasm goes live as today.
        /// </summary>
        public static bool WaitsForPlayer(QuestSpellTable table, IList<QuestStage> run, int index)
        {
            if (table == null || run == null || index <= 0 || index >= run.Count) return false;
            QuestStageEntry row = table.Stage(run[index]), before = table.Stage(run[index - 1]);
            return row != null && row.waitForPlayer && before != null && before.awayOk;
        }

        /// <summary>
        /// The away rule (2.5), as a plain function: whether nobody being there may restart the quest. Not before any
        /// progress (the first stage, still at the start), not while the code door's stage runs (awayOk), and only
        /// after nobodyThere seconds of absence.
        /// </summary>
        public static bool NobodyThereRestarts(bool progress, bool awayOk, float absentFor, float nobodyThere)
        {
            return progress && !awayOk && absentFor >= nobodyThere;
        }

        /// <summary>The away rule's other half (2.5): a return after newPlayer seconds away resets the help clock, except while away is ok.</summary>
        public static bool ReturnResetsHelp(bool awayOk, float absentFor, float newPlayer)
        {
            return !awayOk && absentFor >= newPlayer;
        }

        /// <summary>
        /// The run's time budget (2.9), as a plain function: at the start of a stage after Act I's barrier (medium and
        /// full), the run is behind when it is more than 'behindLimit' seconds behind its plan (the planned live
        /// seconds of the stages before) or has 'missLimit' misses. It is only logged for the operator ("[Quest]
        /// budget behind ..."): THE PLAYER DOES IT removed the quick rules, so it changes nothing in the game.
        /// </summary>
        public static bool BudgetOver(float elapsed, float planned, int misses, float behindLimit, int missLimit)
        {
            return elapsed - planned > behindLimit || (missLimit > 0 && misses >= missLimit);
        }

        /// <summary>The length of this run.</summary>
        public QuestLength Length => QuestRun.Length;

        /// <summary>The stages this run plays, in order: the length's list, without the stages not built yet.</summary>
        public QuestStage[] RunStages { get; private set; } = new QuestStage[0];

        /// <summary>
        /// The stages this director can play. Build 2: every stage but the Shades (GateShades, CaveShades: Build 3), so
        /// medium plays the whole storyline and full plays as medium (logged once). Short is today's game.
        /// </summary>
        public static bool Built(QuestStage stage)
        {
            return stage != QuestStage.GateShades && stage != QuestStage.CaveShades && stage != QuestStage.Victory;
        }

        /// <summary>The stage list of a length that this director plays (a plain function).</summary>
        public static QuestStage[] RunOf(QuestSpellTable table, QuestLength length)
        {
            var list = new List<QuestStage>();
            if (table != null)
                foreach (QuestStage stage in table.StagesOf(length))
                    if (Built(stage) && table.Stage(stage) != null) list.Add(stage);
            return list.ToArray();
        }

        /// <summary>The current stage's place in RunStages (-1 before the first).</summary>
        public int RunIndex { get; private set; } = -1;

        /// <summary>The stage after the current one in this run (Victory after the last).</summary>
        public QuestStage NextStage => RunIndex + 1 < RunStages.Length ? RunStages[RunIndex + 1] : QuestStage.Victory;

        /// <summary>The current stage's row in the stage table (null in the victory).</summary>
        public QuestStageEntry Row => events != null && events.spells != null ? events.spells.Stage(Stage) : null;

        /// <summary>The current step of the stage (0 = the first).</summary>
        public int StepIndex { get; private set; }

        /// <summary>The help numbers of the current stage in this length (null in the victory).</summary>
        public QuestHelpSet StageHelp => Row != null ? Row.Help(Length) : null;

        /// <summary>The current stage's help times as this run uses them (times helpTimeScale; infinite when a time is below 0: never).</summary>
        public float HintSeconds => Scaled(StageHelp != null ? StageHelp.hintSeconds : -1f);
        public float AssistSeconds => Scaled(StageHelp != null ? StageHelp.aimAnywhereSeconds : -1f);

        /// <summary>The help times' factor at this stage: helpTimeScale (the budget no longer changes it, 2.9).</summary>
        public float EffectiveScale => helpTimeScale;

        private float Scaled(float seconds) => seconds < 0f ? float.PositiveInfinity : seconds * EffectiveScale;

        /// <summary>How long a placed carry lies before the game moves on: the row's placedSeconds (the plank 1.2 s, the key 3.1 s).</summary>
        private float PlacedSeconds => Row != null && Row.placedSeconds > 0f ? Row.placedSeconds : plankSettleSeconds;

        /// <summary>Seconds until the quest restarts after the victory.</summary>
        public float VictorySecondsLeft => Phase == QuestPhase.Victory ? Mathf.Max(0f, VictoryHold - PhaseSeconds) : 0f;

        /// <summary>The obstacle the player is at (Victory at the end).</summary>
        public QuestStage Stage => events != null ? events.Stage : QuestStage.Lantern;

        /// <summary>The spell the current step needs (null in the victory).</summary>
        public QuestSpellEntry StageSpell => events != null && events.spells != null ? events.spells.ForStep(Stage, StepIndex) : null;

        /// <summary>The current step's target (null between stages).</summary>
        public QuestTarget StepTarget => level != null ? level.TargetFor(Stage, StepIndex) : null;

        /// <summary>The steps the current stage asks for in this run.</summary>
        public int StepCount => Row != null ? StepsOf(Row) : 1;

        /// <summary>True while the player may leave the Kinect's view (2.5): from the code showing until the code door opens.</summary>
        public bool AwayOk => (codeShown && !codeOpened) || Phase == QuestPhase.Code;

        /// <summary>The code door opened (and how), or "" before.</summary>
        public string CodeDoorHow { get; private set; } = "";

        private float VictoryHold => victorySeconds > 0f ? victorySeconds : QuestCommandLine.VictorySeconds;

        private WandInput wand;
        private float phaseStartedAt;
        private float successSeconds;
        private bool victoryArrived;
        private float absentSince = -1f;
        private bool awayWas;
        private float stageStartedAt;
        private bool stageHelped;
        private int stageMisses;

        // An unrecognized gesture waiting to be reported (HoldFizzle).
        private bool fizzlePending;
        private QuestCast pendingFizzle;
        private float fizzleSince, stillSince;

        // A spell recognized just before the camera arrived (earlyCastSeconds).
        private bool earlyPending;
        private string earlySpell, earlyGesture;
        private float earlyConfidence;

        // The run's numbers, the first-try rule, help carried forward.
        private int judgedOnStep;
        private bool unansweredOnStep;
        private QuestHelp stepStartHelp;
        private bool nearMissCarried;
        private readonly HashSet<string> gesturesHelped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private float runStartedAt;

        // The code door.
        private bool codeShown, codeOpened;
        private float codeShowAt = float.PositiveInfinity;
        private string codePendingHow = "";

        // waitForPlayer.
        private float readySince = -1f;

        // An attack stage: a kept result (judged at the next wind-up), the per-attack miss, what the cast was.
        private bool keptPending, keptHelped;
        private QuestCast keptCast;
        private string keptWhy = "";
        private bool missThisAttack;

        // Gestures under way (the attack's hold).
        private float castBeganAt = -1f, castResolvedAt = -1f, wandFastAt = float.NegativeInfinity;

        // The hall switched off behind the corridor's station.
        private bool hallOff;

        // The operator's skip (Enter, N): the step it ends counts as skipped on the end screen.
        private bool skipping;

        // ---------------------------------------------------------------- start and end

        private void Awake()
        {
            if (events == null) events = QuestEvents.Instance;
            // The run's own copy of the table (made once, when a switch changes it), so the asset stays as built.
            QuestSpellTable own = null;
            QuestSpellTable Own()
            {
                if (own == null)
                {
                    own = Instantiate(events.spells);
                    events.spells = own;
                }
                return own;
            }
            // -quest-shield: the Shield's gesture for this run only (2.3).
            string shield = QuestCommandLine.Shield;
            if (events != null && events.spells != null && !string.IsNullOrEmpty(shield))
            {
                QuestSpellTable copy = Own();
                QuestSpellEntry entry = copy.For(QuestSpell.Shield);
                if (entry != null)
                {
                    entry.gesture = shield;
                    entry.gestureLabel = shield == "swipe_side" ? "sweep the wand sideways" : "draw a circle";
                }
                Debug.Log("[Quest] shield " + shield + " for this run (-quest-shield)");
            }
            // -quest-fight: the fight plan of this run (QuestFightPlan; the default without it). Applied here, before the
            // dragon's Awake shuffles the rage (-15) and before any Start reads the rows (the HUD, FX, the music, the box).
            // An asset that does not hold the plan's fight (another plan, an older asset: fightPlan "", or a preset edited
            // in code since the scene build: rows compared field by field, QuestStageRows.HoldsFight) gets it on the copy.
            QuestFightPlan plan = QuestFightPlan.Parse(QuestCommandLine.Fight, out List<string> refused);
            if (refused.Count > 0)
                Debug.LogWarning("[Quest] fight spec '" + QuestCommandLine.Fight + "' refused (" + string.Join("; ", refused) + "): the " + plan.name + " plan instead");
            if (events != null && events.spells != null)
            {
                if (!QuestStageRows.HoldsFight(events.spells, plan)) QuestStageRows.ApplyFight(Own(), plan);
                // One line per run, only when this run's length plays the fight (short's logs stay as they were).
                if (QuestFightPlan.PlaysFight(events.spells, QuestRun.Next)) Debug.Log(plan.LogLine());
            }
            // One gesture, one spell (decision 48): a table where two spells share a gesture is a stale
            // QuestSpells.asset (before 23 Nov the circle was Levitation and Shield). Said at the start of every run.
            string shared = events != null && events.spells != null ? SharedGesture(events.spells.spells) : "";
            if (shared.Length > 0) Debug.LogError("[Quest] spell table: two spells share the gesture " + shared);
        }

        /// <summary>
        /// The first gesture that two spell entries share (any case; "" when every gesture is one spell's: decision 48).
        /// A plain function: the self test checks it on today's spells and on the old table's.
        /// </summary>
        public static string SharedGesture(QuestSpellEntry[] spells)
        {
            if (spells == null) return "";
            for (int i = 0; i < spells.Length; i++)
            {
                if (spells[i] == null || string.IsNullOrEmpty(spells[i].gesture)) continue;
                for (int j = i + 1; j < spells.Length; j++)
                    if (spells[j] != null && string.Equals(spells[i].gesture, spells[j].gesture, StringComparison.OrdinalIgnoreCase))
                        return spells[i].gesture;
            }
            return "";
        }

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
            QuestRun.BeginRun();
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
            RunStages = RunOf(events.spells, Length);
            if (RunStages.Length == 0)
            {
                Debug.LogError("[Quest] The " + Length + " length has no stage this director can play: the quest cannot run.");
                enabled = false;
                return;
            }
            FlowStart();     // -quest-start-act, the climb's room swap, the key's carrier (QuestDirector.Flow.cs)
            if (dragon != null)
            {
                dragon.Landed += OnDragonLanded;
                dragon.WindUpBegan += OnDragonWindUp;
                dragon.AttackOver += OnAttackOver;
                dragon.Rested += OnDragonRested;
            }
            events.WardHit += OnWardHit;
            level.ShowRoomsUpTo(2);
            level.ShowLengthParts(RunStages);
            if (aim != null) aim.SetTarget(null);
            PrepareStats();
            // The title screen first (QuestDirector.Title.cs); without it (-quest-no-title, no title pose) the start as before.
            if (!TitleBegin()) Enter(QuestPhase.Starting);
            // Which length this log is of (the gate ignores the kind "length"); ActStarted comes with the first stage.
            Debug.Log("[Quest] length " + Length.ToString().ToLowerInvariant() + " (" + RunStages.Length + " stage(s): " + string.Join(", ", RunStages) + ")");
            FlowLogRun();    // full: "Shades not built (Build 3)", once (QuestDirector.Flow.cs)
        }

        private void OnDestroy()
        {
            FlowDestroy();
            if (events != null) events.WardHit -= OnWardHit;
            if (dragon != null)
            {
                dragon.Landed -= OnDragonLanded;
                dragon.WindUpBegan -= OnDragonWindUp;
                dragon.AttackOver -= OnAttackOver;
                dragon.Rested -= OnDragonRested;
            }
            if (wand == null) return;
            wand.CastStarted -= OnCastStarted;
            wand.SpellCast -= OnSpellCast;
            wand.CastFailed -= OnCastFailed;
        }

        /// <summary>The run's fixed numbers: its length, its steps, the Shield's gesture, the budget's mode.</summary>
        private void PrepareStats()
        {
            Stats.length = Length;
            int steps = 0;
            foreach (QuestStage stage in RunStages)
            {
                QuestStageEntry row = events.spells.Stage(stage);
                if (row != null) steps += row.StepCount;
            }
            Stats.steps = steps;
            QuestSpellEntry shield = events.spells.For(QuestSpell.Shield);
            Stats.shield = shield != null ? shield.gesture : "";
            Stats.code = "none";        // the code door sets it when it opens
            Stats.budget = Length == QuestLength.Short ? "ok" : QuestCommandLine.Budget == QuestBudgetMode.Off ? "off" : "ok";
        }

        // ---------------------------------------------------------------- the phases

        private void Update()
        {
            float now = Time.unscaledTime;
            if (wand != null && wand.Speed > fizzleStillSpeed) wandFastAt = now;
            UpdatePresence();
            if (fizzlePending) UpdatePendingFizzle();
            if (!codeShown && now >= codeShowAt) ShowCode();
            FlowTick(now);   // the start's jump, the vision (QuestDirector.Flow.cs)
            KeeperTick();    // the Keeper's speaking time (QuestDirector.Keeper.cs)
            switch (Phase)
            {
                case QuestPhase.Title:
                    UpdateTitle(now);     // QuestDirector.Title.cs: the presence rule, the prologue, the dive, then Starting
                    break;
                case QuestPhase.Listening:
                    UpdateListening(now);     // QuestDirector.Keeper.cs: the stage begins after the Keeper's line
                    break;
                case QuestPhase.Starting:
                    if (PhaseSeconds >= startSeconds)
                    {
                        if (FlowBeginRun(now)) break;     // -quest-start-act: the run walks in from the act's start
                        // Raised here, not in Start: every listener has subscribed in its own Start by now.
                        events.RaiseActStarted(events.spells.Stage(RunStages[0]).act);
                        RunIndex = 0;
                        runStartedAt = now;
                        BeginStage(RunStages[0]);
                    }
                    break;
                case QuestPhase.Aiming:
                    UpdateHelp();
                    break;
                case QuestPhase.Window:
                    UpdateAttackHelp();
                    break;
                case QuestPhase.Waiting:
                    UpdateWaiting(now);
                    break;
                case QuestPhase.Succeeding:
                    if (PhaseSeconds >= successSeconds) AfterSuccess();
                    break;
                case QuestPhase.Steering:
                    if (plank == null || plank.IsPlaced)
                    {
                        QuestTarget carried = StepTarget;
                        if (carried == level.plank) events.RaisePlankPlaced();
                        events.RaiseCarryPlaced(carried);
                        Enter(QuestPhase.Placing);
                        StageDone();
                    }
                    break;
                case QuestPhase.Placing:
                    if (PhaseSeconds >= PlacedSeconds) AfterStage();
                    break;
                case QuestPhase.Travelling:
                    if (mover == null || !mover.IsMoving) Arrive();
                    break;
                case QuestPhase.Victory:
                    if (!victoryArrived && (mover == null || !mover.IsMoving))
                    {
                        victoryArrived = true;
                        events.RaiseCameraArrived(victoryStation);
                    }
                    if (PhaseSeconds >= VictoryHold) Restart(null);
                    break;
                case QuestPhase.Ending:
                case QuestPhase.Reacting:
                case QuestPhase.Outro:
                case QuestPhase.Jumping:
                    UpdateFlow(now);     // QuestDirector.Flow.cs
                    break;
            }
            UpdateTopHelp();     // QuestDirector.Help.cs: how long the step has had all its help (the stuck test's Enter)
        }

        /// <summary>An obstacle becomes active: by its kind, its target can be aimed at, its code typed, its attacks answered.</summary>
        private void BeginStage(QuestStage stage)
        {
            StuckSeconds = 0f;
            StepIndex = 0;
            StepMisses = 0;
            stageMisses = 0;
            stageHelped = false;
            stageStartedAt = Time.unscaledTime;
            judgedOnStep = 0;
            unansweredOnStep = false;
            Stats.StageBegan(stageStartedAt);
            QuestStageEntry row = events.spells.Stage(stage);
            CheckBudget(stage, row);
            StartStep(row, false);
            if (FlowHoldsStage(stage, row)) return;     // the key's carrier; a stage after a boss reaction (QuestDirector.Flow.cs)
            QuestStageKind kind = row != null ? row.kind : QuestStageKind.Single;
            if (kind == QuestStageKind.Code)
            {
                if (aim != null) aim.SetTarget(null);
                Enter(QuestPhase.Code);
                events.RaiseStageChanged(stage);
                events.RaiseStepChanged(stage, 0, 1);
                earlyPending = false;
                // A code typed during the walk (box or keyboard) opens the door now.
                if (codePendingHow.Length > 0) OpenCodeDoor(codePendingHow);
                return;
            }
            if (kind == QuestStageKind.Attack)
            {
                // The rooms behind are out of view from the corridor's station: the hall goes off (8.3), freeing its lights.
                if (row.station == StationOf(QuestStage.CorridorDragon) && row.act == 1)
                {
                    hallOff = true;
                    ShowActOneRooms(LastActOneRoom);
                }
                if (aim != null) aim.SetTarget(level.TargetFor(stage, 0));
                Enter(QuestPhase.Window);
                events.RaiseStageChanged(stage);
                // A spell recognized at the walk's end is kept for the first wind-up (2.6); its step goes live once the dragon has landed.
                if (earlyPending)
                {
                    earlyPending = false;
                    QuestSpellEntry needed = StageSpell;
                    if (needed != null && string.Equals(earlyGesture, needed.gesture, StringComparison.OrdinalIgnoreCase))
                        Keep(NewCast(needed, earlyGesture, earlyConfidence, new Vector2(0.5f, 0.5f), ""), false, "");
                }
                if (dragon != null) dragon.Begin(stage, row);
                else events.RaiseStepChanged(stage, 0, StepCount);
                return;
            }
            if (WaitsForPlayer(events.spells, RunStages, RunIndex))
            {
                // Back from the box (2.5): the stage's card shows, its target goes live once the player is tracked for 1 s.
                if (aim != null) aim.SetTarget(null);
                Enter(QuestPhase.Waiting);
                events.RaiseStageChanged(stage);
                readySince = -1f;
                Debug.Log("[Quest] waiting for the player at " + stage + ": present and tracked for " +
                          backAndTrackedSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s");
                return;
            }
            GoLive(stage, true);
        }

        /// <summary>A Single or Carry stage's target goes live (Aiming); 'announce': the stage begins now (StageChanged), not after a wait.</summary>
        private void GoLive(QuestStage stage, bool announce)
        {
            if (aim != null) aim.SetTarget(level.TargetFor(stage, 0));
            Enter(QuestPhase.Aiming);
            if (announce) events.RaiseStageChanged(stage);
            QuestStageEntry row = Row;
            events.RaiseStepChanged(stage, 0, row != null ? Mathf.Max(1, row.StepCount) : 1);
            if (aim != null && StageHelp != null && StageHelp.aimAnywhereFromStart) aim.AssistEverywhere = true;
            if (earlyPending)
            {
                // Cast in the last moments of the walk: judged now, as if it had come a moment later.
                earlyPending = false;
                Debug.Log("[Quest] judging the " + earlyGesture + " cast just before arriving");
                if (aim != null) aim.ForgiveNextCast();
                OnSpellCast(earlySpell, earlyGesture, earlyConfidence);
            }
        }

        private void UpdateWaiting(float now)
        {
            bool ready = PlayerPresent && (wand == null || wand.IsTracked);
            if (!ready) { readySince = -1f; return; }
            if (readySince < 0f) readySince = now;
            if (now - readySince < backAndTrackedSeconds) return;
            Debug.Log("[Quest] the player is back at " + Stage);
            GoLive(Stage, false);
        }

        /// <summary>A step begins: its help carried forward (2.2), its first-try bookkeeping.</summary>
        private void StartStep(QuestStageEntry row, bool sameStage)
        {
            QuestHelp ended = stepEndedHelp;
            QuestSpellEntry spell = row != null ? events.spells.ForStep(row.stage, StepIndex) : null;
            bool helpedBefore = spell != null && gesturesHelped.Contains(spell.gesture);
            stepStartHelp = CarriedHelp(sameStage, ended, helpedBefore);
            nearMissCarried = helpedBefore;
            judgedOnStep = 0;
            unansweredOnStep = false;
            // Logged when the step goes live (QuestDirector.Help.cs, LogHint), so after "[Quest] stage <Stage>".
            carriedLine = stepStartHelp > QuestHelp.None
                ? "[Quest] help carried forward: " + row.stage + " step " + (StepIndex + 1) + " starts at " + stepStartHelp +
                  (helpedBefore ? " (its gesture needed help earlier in the run)" : "")
                : null;
        }

        private QuestHelp stepEndedHelp;

        /// <summary>The steps a row asks for in this run (every step: the budget no longer takes any, 2.9).</summary>
        private int StepsOf(QuestStageEntry row)
        {
            return Mathf.Max(1, row.StepCount);
        }

        /// <summary>The right spell hit: the effect plays for the stage row's successSeconds.</summary>
        private void Succeed(QuestCast cast, bool helped = false, bool nearMiss = false)
        {
            fizzlePending = false;
            LastSuccessHelped = helped;
            stageHelped |= helped && !skipping;     // the done line: a skipped step is not a helped one
            QuestTarget target = StepTarget;
            QuestStageEntry row = Row;
            cast.target = target;
            cast.step = StepIndex;
            cast.aimPoint = aim != null ? aim.PointOnTarget(cast.viewportPoint, target) : target.AimPoint;
            successSeconds = Mathf.Max(0.1f, row != null ? row.successSeconds : 2.5f);
            if (aim != null) aim.SetTarget(null);
            StepSolved(helped, nearMiss);
            Enter(QuestPhase.Succeeding);
            bool carry = row != null && row.kind == QuestStageKind.Carry;
            if (carry && plank != null) plank.Lift(successSeconds);
            events.RaiseSpellSucceeded(cast);
            // A stage is done with its last step; a carry once it lies in its slot (Steering, above).
            if (!carry && StepIndex + 1 >= StepCount) StageDone();
            // The lantern's light finds the code on the door (3.1): the code shows while its success plays.
            if (NextStage == QuestStage.CodeDoor && !codeShown && StepIndex + 1 >= StepCount) codeShowAt = Time.unscaledTime + Mathf.Min(codeShowDelay, successSeconds);
        }

        /// <summary>
        /// The step's bookkeeping at its success: the end screen's numbers, the help it ended at (carried forward).
        /// A step the operator skipped (Enter, N) counts as skipped, not as solved (THE PLAYER DOES IT 5).
        /// </summary>
        private void StepSolved(bool helped, bool nearMiss)
        {
            judgedOnStep++;
            stepEndedHelp = HelpNow;
            QuestSpellEntry spell = StageSpell;
            if (spell != null && stepEndedHelp >= QuestHelp.AimAnywhere) gesturesHelped.Add(spell.gesture);
            if (skipping)
            {
                Stats.StepSkipped(Time.unscaledTime);
                return;
            }
            // A first try: the first judged cast, no attack of the step unanswered before it; a near miss that counted is one (7.1).
            bool first = judgedOnStep == 1 && !unansweredOnStep && (!helped || nearMiss);
            Stats.StepSolved(Time.unscaledTime, first, helped);
        }

        private void StageDone()
        {
            events.RaiseStageDone(Stage, Time.unscaledTime - stageStartedAt, stageMisses, stageHelped);
        }

        /// <summary>The success effect has played: by the stage's kind and steps, what comes next.</summary>
        private void AfterSuccess()
        {
            QuestStageEntry row = Row;
            if (row != null && row.kind == QuestStageKind.Carry)
            {
                // The carried object follows the wand until it lies in its slot (Steering), then AfterStage.
                if (plank != null) plank.BeginFollow();
                Enter(QuestPhase.Steering);
                QuestTarget carried = StepTarget;
                if (carried == level.plank) events.RaisePlankGrabbed();
                events.RaiseCarryStarted(carried);
                return;
            }
            if (row != null && row.kind != QuestStageKind.Attack && StepIndex + 1 < StepCount)
            {
                // The next step of the same stage goes live (the Shades of Build 3 add the beat between steps).
                StepIndex++;
                StepMisses = 0;
                StuckSeconds = 0f;
                StartStep(row, true);
                if (aim != null) aim.SetTarget(StepTarget);
                Enter(QuestPhase.Aiming);
                events.RaiseStepChanged(Stage, StepIndex, StepCount);
                return;
            }
            AfterStage();
        }

        /// <summary>A stage is over: the act ends with the victory, or the camera walks on to the next stage.</summary>
        private void AfterStage()
        {
            if (FlowAfterStage()) return;     // the sanctum's new ending, a boss reaction, the dawn (QuestDirector.Flow.cs)
            QuestStageEntry row = Row;
            QuestStage next = NextStage;
            QuestStageEntry nextRow = events.spells.Stage(next);
            bool actEnds = next == QuestStage.Victory || nextRow == null || row == null || nextRow.act != row.act;
            if (actEnds && row != null) events.RaiseActEnded(row.act, next != QuestStage.Victory);
            if (next == QuestStage.Victory)
            {
                Enter(QuestPhase.Victory);
                victoryArrived = false;
                // The push-in on the shining crystal (short: to Station4_Victory); its arrival is reported with
                // that station's own index. (The station is read before RaiseVictory: the stage is Victory after it.)
                int from = CurrentStation;
                victoryStation = row != null && row.victoryStation >= 0 ? row.victoryStation : from;
                events.RaiseVictory();
                events.RaiseRunFinished(Stats.Result(events.spells.wardHitsShownPerStage, ArduinoLink.Instance != null && ArduinoLink.Instance.IsConnected));
                StartMove(from, victoryStation, QuestStage.Victory);
                return;
            }
            if (actEnds && nextRow != null) events.RaiseActStarted(nextRow.act);
            StartTravel();
        }

        /// <summary>The station the current stage is played at.</summary>
        private int CurrentStation => Row != null ? Row.station : 0;

        private int StationOf(QuestStage stage)
        {
            QuestStageEntry row = events.spells.Stage(stage);
            return row != null ? row.station : -1;
        }

        /// <summary>The station of the push-in after the run's last stage.</summary>
        private int victoryStation;

        /// <summary>On to the next stage's station; the rooms ahead are switched on first.</summary>
        private void StartTravel()
        {
            int from = CurrentStation;
            QuestStageEntry nextRow = events.spells.Stage(NextStage);
            int to = nextRow != null ? nextRow.station : from;
            // Act I's rooms (0-3) are all shown on the way (the hall stays off once the corridor's station is
            // reached, medium and full): the rooms of Acts II and III follow the ascent (QuestDirector.Flow.cs).
            if (!FlowRoomsForTravel(from, to)) ShowActOneRooms(Mathf.Min(from + 3, LastActOneRoom));
            Enter(QuestPhase.Travelling);
            if (to == from) return;        // the next stage is at the same station: no walk (Arrive at once)
            StartMove(from, to, NextStage);
        }

        /// <summary>Act I's rooms are 0-3 (QuestNames.Rooms).</summary>
        private const int LastActOneRoom = 3;

        private void ShowActOneRooms(int last)
        {
            if (hallOff) level.ShowRooms(1, last);
            else level.ShowRoomsUpTo(last);
        }

        private void StartMove(int from, int to, QuestStage next)
        {
            int path = level.PathIndex(from, to);
            float seconds = path >= 0 && level.paths[path] != null ? level.paths[path].seconds : 0f;
            if (path < 0) Debug.LogWarning("[Quest] no path from station " + from + " to " + to + ": the camera stays");
            events.RaiseCameraMoveStarted(from, to, seconds, next);
            if (mover != null && path >= 0) mover.Move(path);
        }

        private void Arrive()
        {
            QuestStage next = NextStage;
            QuestStageEntry nextRow = events.spells.Stage(next);
            if (nextRow != null && nextRow.station != CurrentStation) events.RaiseCameraArrived(nextRow.station);
            if (KeeperHoldsArrival(next, nextRow)) return;     // the Keeper speaks first: the yard's k08, the cave's k09 (QuestDirector.Keeper.cs)
            RunIndex++;
            BeginStage(next);
        }

        private void Enter(QuestPhase phase)
        {
            Phase = phase;
            phaseStartedAt = Time.unscaledTime;
        }

        // ---------------------------------------------------------------- the time budget (2.9)

        /// <summary>
        /// At a stage's start (after Act I's barrier, medium and full): once the run is behind its plan, one line for the
        /// operator and the result's budget value. Nothing in the game changes (THE PLAYER DOES IT 1: no quick rules).
        /// </summary>
        private void CheckBudget(QuestStage stage, QuestStageEntry row)
        {
            if (BudgetBehind || Length == QuestLength.Short || row == null || QuestCommandLine.Budget == QuestBudgetMode.Off) return;
            int barrier = Array.IndexOf(RunStages, QuestStage.Barrier);
            if (barrier < 0 || RunIndex <= barrier) return;
            float planned = 0f;
            for (int i = 0; i < RunIndex && i < RunStages.Length; i++)
            {
                QuestStageEntry before = events.spells.Stage(RunStages[i]);
                if (before != null) planned += before.liveSeconds;
            }
            float elapsed = Time.unscaledTime - runStartedAt - keeperSeconds;     // the Keeper's lines are not the player's time
            bool forced = QuestCommandLine.Budget == QuestBudgetMode.Over;
            if (!forced && !BudgetOver(elapsed, planned, Stats.Misses, events.spells.budgetBehindSeconds, events.spells.budgetMisses)) return;
            BudgetBehind = true;
            Stats.budget = "behind from " + stage;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] budget behind ({0:0} s behind the plan, {1} misses{2}) at {3}: for the operator only, the game does not change",
                                    Mathf.Max(0f, elapsed - planned), Stats.Misses, forced ? ", -quest-budget over" : "", stage));
        }

        // ---------------------------------------------------------------- the code door (3.2)

        /// <summary>The lantern's light shows the run's code on the door: from now on the keypad counts (CodeShown).</summary>
        private void ShowCode()
        {
            codeShown = true;
            codeShowAt = float.PositiveInfinity;
            string code = QuestCommandLine.Code;
            if (!QuestKeypad.IsValidCode(code)) code = QuestKeypad.NewCode(new System.Random(Environment.TickCount));
            events.RaiseCodeShown(code);
            Stats.keypad = keypad != null ? keypad.Mode : "none";
        }

        /// <summary>
        /// The code door opens: "keypad" (the right code on the box), "keyboard" (the right code on the computer's
        /// keyboard) or "skip" (the operator's Enter, or N). It never opens by itself (THE PLAYER DOES IT 1, 4).
        /// Called by QuestKeypad and Skip; while the camera still walks to the door it opens on arrival.
        /// </summary>
        public void OpenCodeDoor(string how)
        {
            if (codeOpened || Phase == QuestPhase.Restarting) return;
            if (Phase != QuestPhase.Code)
            {
                if (codePendingHow.Length == 0) codePendingHow = how ?? "";
                return;
            }
            codeOpened = true;
            CodeDoorHow = how;
            events.RaiseCodeDoorOpened(how);
            Stats.code = how == "keypad" ? "right" : how;
            Stats.wrongCodes = keypad != null ? keypad.WrongCodes : 0;
            Stats.keypad = keypad != null ? keypad.Mode : "none";
            StageDone();
            QuestStageEntry row = Row;
            successSeconds = Mathf.Max(0.1f, row != null ? row.successSeconds : 0.1f);
            Enter(QuestPhase.Succeeding);
        }

        // ---------------------------------------------------------------- an attack stage (2.4, QuestDragon)

        private void OnDragonLanded()
        {
            if (Phase != QuestPhase.Window && Phase != QuestPhase.Succeeding) return;
            if (Phase == QuestPhase.Window) events.RaiseStepChanged(Stage, StepIndex, StepCount);
        }

        private void OnDragonRested()
        {
            if (Phase == QuestPhase.Window) events.RaiseStepChanged(Stage, StepIndex, StepCount);
        }

        private void OnDragonWindUp()
        {
            missThisAttack = false;
            if (Phase != QuestPhase.Window || !keptPending) return;
            // The result kept from just before the wind-up is judged now; it turns the attack back at launch + keptDelay.
            keptPending = false;
            keptCast.kept = true;
            Debug.Log("[Quest] judging the " + keptCast.gesture + " cast kept from before the wind-up");
            AnswerStep(keptCast, keptHelped, keptWhy, false);
        }

        private void OnAttackOver(bool answered, bool faded)
        {
            if (answered || faded || Phase != QuestPhase.Window) return;
            // Unanswered on the ward: one miss on the step, however many casts failed during the attack.
            unansweredOnStep = true;
            Stats.Unanswered();
            if (QuestAttackTiming.CountMiss(ref missThisAttack))
            {
                StepMisses++;
                stageMisses++;
            }
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] attack missed: {0} miss(es) on {1} step {2}", StepMisses, Stage, StepIndex + 1));
        }

        private void OnWardHit(string by, int count, bool shown)
        {
            Stats.WardHit(Stage);
        }

        /// <summary>A right result before a window (keepBefore): judged at the next wind-up (2.4, 2.6).</summary>
        private void Keep(QuestCast cast, bool helped, string why)
        {
            if (keptPending) return;
            keptPending = true;
            keptCast = cast;
            keptHelped = helped;
            keptWhy = why;
            Debug.Log("[Quest] keeping the " + (string.IsNullOrEmpty(cast.gesture) ? cast.reason : cast.gesture) + " cast for the next wind-up");
        }

        /// <summary>A recognized gesture in an attack stage (Window), judged by when it arrived (2.4).</summary>
        private void AttackCast(string gesture, float confidence, Vector2 point, bool onTarget = true)
        {
            QuestSpellEntry needed = StageSpell;
            QuestWindow window = dragon != null ? dragon.Window : QuestWindow.Flight;
            bool right = needed != null && string.Equals(gesture, needed.gesture, StringComparison.OrdinalIgnoreCase);
            if (window == QuestWindow.Closed || (window == QuestWindow.Keep && !right))
            {
                Fizzle(QuestFizzle.Busy, NewCast(events.spells.ForGesture(gesture), gesture, confidence, point, ""));
                return;
            }
            // An aimed attack step (the dive's Ignite at the head; not the Shield's noAim targets): the right gesture
            // beside the target is OffTarget, as at a Single stage (AimAnywhere makes the aim count everywhere).
            QuestTarget aimed = StepTarget;
            if (right && !onTarget && aimed != null && !aimed.noAim)
            {
                if (aim != null) aim.WidenAssist();
                Fizzle(QuestFizzle.OffTarget, NewCast(needed, gesture, confidence, point, ""));
                return;
            }
            if (right)
            {
                QuestCast cast = NewCast(needed, needed.gesture, confidence, point, "");
                if (window == QuestWindow.Keep) { Keep(cast, false, ""); return; }
                AnswerStep(cast, false, "", false);
                return;
            }
            Fizzle(QuestFizzle.WrongSpell, NewCast(events.spells.ForGesture(gesture), gesture, confidence, point, ""));
        }

        /// <summary>A failed cast in an attack stage: a near miss (AimAnywhere, or from the first cast) answers it; else a miss once per attack.</summary>
        private void AttackCastFailed(string reason, string best, Vector2 point)
        {
            QuestCast cast = NewCast(null, "", 0f, point, reason);
            QuestWindow window = dragon != null ? dragon.Window : QuestWindow.Flight;
            if (window == QuestWindow.Closed || window == QuestWindow.Keep)
            {
                Fizzle(QuestFizzle.Busy, cast);
                return;
            }
            bool unsure = reason == "unrecognized" || reason == "too_short";
            QuestSpellEntry needed = StageSpell;
            QuestHelp help = Help;
            bool nearMissCounts = help >= QuestHelp.AimAnywhere || nearMissCarried || (StageHelp != null && StageHelp.nearMissFromStart);
            if (nearMissCounts && unsure && needed != null && string.Equals(best, needed.gesture, StringComparison.OrdinalIgnoreCase))
            {
                string when = help >= QuestHelp.AimAnywhere ? "after " + After(QuestHelp.AimAnywhere, AssistSeconds) : "from the first cast";
                AnswerStep(NewCast(needed, needed.gesture, 0.5f, point, ""), true, "a near miss (best " + best + ") " + when, true);
                return;
            }
            if (unsure) HoldFizzle(cast);
            else Fizzle(QuestFizzle.NotRecognized, cast);
        }

        /// <summary>
        /// A step of an attack stage is answered: its success (logged as the spell on its target), the dragon turns the
        /// attack back (QuestDragon.Answer), and after the last step the stage is done (the dragon flees meanwhile).
        /// Only the player's cast (or the operator's skip) answers a step: nothing drives the dragon off by itself.
        /// </summary>
        private void AnswerStep(QuestCast cast, bool helped, string why, bool nearMiss)
        {
            if (cast.spell == null) return;
            fizzlePending = false;
            if (helped && !string.IsNullOrEmpty(why)) Debug.Log("[Quest] help: " + Stage + " solved by " + why);
            LastSuccessHelped = helped;
            stageHelped |= helped && !skipping;     // the done line: a skipped step is not a helped one
            QuestStageEntry row = Row;
            cast.target = StepTarget;
            cast.step = StepIndex;
            cast.aimPoint = cast.target != null ? cast.target.AimPoint : Vector3.zero;
            bool last = StepCount - StepIndex <= 1;
            StepSolved(helped, nearMiss);
            events.RaiseSpellSucceeded(cast);
            if (dragon != null) dragon.Answer(last);
            if (last)
            {
                StepIndex = Mathf.Max(StepIndex, StepCount - 1);
                StageDone();
                successSeconds = Mathf.Max(0.1f, row != null ? row.successSeconds : 2.5f);
                if (aim != null) aim.SetTarget(null);
                keptPending = false;
                Enter(QuestPhase.Succeeding);
                return;
            }
            // The next step: it goes live when the dragon's rest after the hit begins (QuestDragon.Rested).
            StepIndex++;
            StepMisses = 0;
            if (IsBossPhase(row)) StuckSeconds = 0f;     // the long fight: the help's clock runs per hit (QuestDirector.Boss.cs)
            StartStep(row, true);
        }

        /// <summary>
        /// The attack stage's time ladder (2.2): per stage, from the first wind-up, while someone is there. It only
        /// brings guidance (Hint: slower attacks, the hints; AimAnywhere: near misses count); nothing ends the stage
        /// by itself (THE PLAYER DOES IT 1).
        /// </summary>
        private void UpdateAttackHelp()
        {
            if (PlayerPresent && (dragon == null || dragon.FirstWindUpBegan)) StuckSeconds += Time.unscaledDeltaTime;
            // An aimed step (the dive): the target pulses from Hint, the aim covers the screen at AimAnywhere.
            QuestTarget aimed = StepTarget;
            if (aim == null || aimed == null || aimed.noAim) return;
            QuestHelp help = Help;
            aim.Beacon = help >= QuestHelp.Hint;
            aim.AssistEverywhere = help >= QuestHelp.AimAnywhere || (StageHelp != null && StageHelp.aimAnywhereFromStart);
        }

        // ---------------------------------------------------------------- casts (WandInput's events)

        private void OnCastStarted()
        {
            if (Phase == QuestPhase.Title) return;      // the title's gestures are not the quest's (QuestDirector.Title.cs)
            if (IgnoreCastAtCodeDoor(true)) return;     // a digit typed at the code door in fake mode: the code's, not a spell
            castBeganAt = Time.unscaledTime;
            Stats.Cast(castBeganAt);
            if (aim != null) aim.Latch();
            events.RaiseCastBegan();
        }

        private void OnSpellCast(string spell, string gesture, float confidence)
        {
            if (Phase == QuestPhase.Title)
            {
                TitleCast(gesture, Time.unscaledTime);     // the circle starts the quest (QuestDirector.Title.cs)
                return;
            }
            if (IgnoreCastAtCodeDoor(false)) return;
            castResolvedAt = Time.unscaledTime;
            Stats.Cast(castResolvedAt);
            fizzlePending = false;     // the failed pieces before were part of this gesture
            if (Phase == QuestPhase.Travelling && mover != null && mover.SecondsLeft <= earlyCastSeconds && NextStage != QuestStage.Victory)
            {
                earlyPending = true;
                earlySpell = spell;
                earlyGesture = gesture;
                earlyConfidence = confidence;
                return;
            }
            if (FlowKeepsCast(spell, gesture, confidence)) return;     // a cast during a boss reaction (QuestDirector.Flow.cs)
            if (Phase == QuestPhase.Window)
            {
                bool attackOnTarget = ResolveAim(out Vector2 at);
                AttackCast(gesture, confidence, at, attackOnTarget);
                return;
            }

            QuestSpellEntry needed = StageSpell;
            bool onTarget = ResolveAim(out Vector2 point);
            bool right = Judge(Phase == QuestPhase.Aiming, needed, gesture, onTarget, out QuestFizzle why);
            // A right cast is the step's spell; a stray one is named by the spell of its gesture (one gesture, one
            // spell: decision 48).
            QuestCast cast = NewCast(right ? needed : events.spells.ForGesture(gesture), gesture, confidence, point, "");
            if (right)
            {
                Succeed(cast);
                return;
            }
            if (why == QuestFizzle.OffTarget && aim != null) aim.WidenAssist();
            Fizzle(why, cast);
        }

        private void OnCastFailed(string reason, string best)
        {
            if (Phase == QuestPhase.Title) return;      // a failed gesture at the title does nothing
            if (IgnoreCastAtCodeDoor(false)) return;
            castResolvedAt = Time.unscaledTime;
            Stats.Cast(castResolvedAt);
            ResolveAim(out Vector2 point);
            if (Phase == QuestPhase.Window)
            {
                AttackCastFailed(reason, best, point);
                return;
            }
            QuestCast cast = NewCast(null, "", 0f, point, reason);
            if (Phase != QuestPhase.Aiming)
            {
                Fizzle(QuestFizzle.Busy, cast);
                return;
            }

            // A long-stuck player (AimAnywhere, or from the first cast where the row says so): a near miss of the right
            // gesture counts. The player still drew it: no other gesture and no movement at all ever counts.
            bool unsure = reason == "unrecognized" || reason == "too_short";
            QuestSpellEntry needed = StageSpell;
            QuestHelp help = Help;
            bool nearMissCounts = help >= QuestHelp.AimAnywhere || nearMissCarried || (StageHelp != null && StageHelp.nearMissFromStart);
            if (nearMissCounts && unsure && needed != null && string.Equals(best, needed.gesture, StringComparison.OrdinalIgnoreCase))
            {
                string when = help >= QuestHelp.AimAnywhere ? "after " + After(QuestHelp.AimAnywhere, AssistSeconds) : "from the first cast";
                Gift(point, "a near miss (best " + best + ") " + when);
                return;
            }
            if (unsure) HoldFizzle(cast);
            else Fizzle(QuestFizzle.NotRecognized, cast);
        }

        /// <summary>What brought a help level, for the log: "45 s" when the time did, else "2 misses" (the step's misses did).</summary>
        private string After(QuestHelp level, float seconds)
        {
            if (HelpByTime(StuckSeconds, StageHelp, EffectiveScale) >= level) return seconds.ToString("0", CultureInfo.InvariantCulture) + " s";
            if (HelpByMisses(StageHelp, StepMisses) < level && stepStartHelp >= level) return "help carried forward";
            return StepMisses.ToString(CultureInfo.InvariantCulture) + (StepMisses == 1 ? " miss" : " misses");
        }

        /// <summary>A near miss the help lets count (AimAnywhere): as if its spell had been cast where the wand points.</summary>
        private void Gift(Vector2 point, string why)
        {
            QuestSpellEntry entry = StageSpell;
            if (entry == null) return;
            Debug.Log("[Quest] help: " + Stage + " solved by " + why);
            Succeed(NewCast(entry, entry.gesture, 0.5f, point, ""), true, true);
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
            if (Phase == QuestPhase.Aiming || Phase == QuestPhase.Window) Fizzle(QuestFizzle.NotRecognized, pendingFizzle);
        }

        /// <summary>A cast that did nothing: counted as a miss on the step unless it was Busy (2.2; in an attack stage at most one per attack), then raised.</summary>
        private void Fizzle(QuestFizzle why, QuestCast cast)
        {
            if (why != QuestFizzle.Busy && (Phase == QuestPhase.Aiming || Phase == QuestPhase.Window))
            {
                judgedOnStep++;
                if (Phase == QuestPhase.Aiming || QuestAttackTiming.CountMiss(ref missThisAttack))
                {
                    StepMisses++;
                    stageMisses++;
                    Stats.Miss(why);
                }
            }
            cast.step = StepIndex;
            events.RaiseSpellFizzled(why, cast);
        }

        /// <summary>
        /// The rules for a recognized gesture, as a plain function (QuestGameplaySelfTest checks it): only while a
        /// step waits; the gesture of the spell this step needs (one gesture, one spell, decision 48: the circle is
        /// Shield, the swipe up Levitation, the thrust Ignite, the zigzag Disintegration); pointed at its target.
        /// </summary>
        public static bool Judge(bool aiming, QuestSpellEntry needed, string gesture, bool onTarget, out QuestFizzle why)
        {
            why = QuestFizzle.Busy;
            if (!aiming || needed == null) return false;
            if (string.IsNullOrEmpty(gesture) || !string.Equals(gesture, needed.gesture, StringComparison.OrdinalIgnoreCase))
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
            bool atObstacle = Phase == QuestPhase.Aiming || Phase == QuestPhase.Succeeding || Phase == QuestPhase.Steering ||
                              Phase == QuestPhase.Placing || Phase == QuestPhase.Window || Phase == QuestPhase.Code || Phase == QuestPhase.Waiting;
            return new QuestCast
            {
                spell = entry,
                gesture = gesture ?? "",
                confidence = confidence,
                step = StepIndex,
                target = atObstacle ? StepTarget : null,
                viewportPoint = point,
                aimPoint = aim != null ? aim.PointAlongRay(point, 5f) : Vector3.zero,
                reason = reason ?? "",
            };
        }

        // ---------------------------------------------------------------- help, absence, keys

        private bool PlayerPresent => wand == null || wand.PlayerPresent;

        /// <summary>The help ladder while a step is live (Aiming): guidance only; the step never solves itself (THE PLAYER DOES IT 1).</summary>
        private void UpdateHelp()
        {
            if (PlayerPresent) StuckSeconds += Time.unscaledDeltaTime;
            if (aim == null) return;
            QuestHelp help = Help;
            aim.Beacon = help >= QuestHelp.Hint;
            bool fromStart = StageHelp != null && StageHelp.aimAnywhereFromStart;
            bool everywhere = help >= QuestHelp.AimAnywhere || fromStart;
            if (everywhere && !aim.AssistEverywhere && !fromStart)
            {
                if (HelpByTime(StuckSeconds, StageHelp, EffectiveScale) >= QuestHelp.AimAnywhere)
                    Debug.Log(string.Format(CultureInfo.InvariantCulture,
                        "[Quest] {0} s at {1} without success: the aim now covers the whole screen", AssistSeconds, Stage));
                else
                    Debug.Log(string.Format(CultureInfo.InvariantCulture,
                        "[Quest] {0} {1} at {2}: the aim now covers the whole screen", StepMisses, StepMisses == 1 ? "miss" : "misses", Stage));
            }
            aim.AssistEverywhere = everywhere;
        }

        /// <summary>
        /// Nobody there for long after some progress: start over, so the next player begins at the lantern. While the
        /// code door's stage runs (awayOk) neither the restart nor the new-player reset counts; when it ends the
        /// absence clock starts again from zero (2.5).
        /// </summary>
        private void UpdatePresence()
        {
            float now = Time.unscaledTime;
            bool awayOk = AwayOk;
            if (awayWas && !awayOk && absentSince >= 0f) absentSince = now;     // the awayOk stage ended: from zero
            awayWas = awayOk;
            if (PlayerPresent)
            {
                // Someone stepping in after a longer absence is probably a new player: their help timer starts fresh.
                if (absentSince >= 0f && ReturnResetsHelp(awayOk, now - absentSince, newPlayerSeconds)) StuckSeconds = 0f;
                absentSince = -1f;
                return;
            }
            if (absentSince < 0f) absentSince = now;
            // (The title is no progress: nobody being there never restarts it.)
            bool progress = !(RunIndex <= 0 && (Phase == QuestPhase.Starting || Phase == QuestPhase.Aiming || Phase == QuestPhase.Title));
            if (Phase != QuestPhase.Restarting && NobodyThereRestarts(progress, awayOk, now - absentSince, nobodyThereSeconds))
            {
                Restart(string.Format(CultureInfo.InvariantCulture, "nobody in front of the Kinect for {0:0} s", nobodyThereSeconds));
            }
            else if (Phase == QuestPhase.Code && keypad != null &&
                     DoorAbandoned(now - absentSince, now - keypad.LastKeyAt, abandonedDoorSeconds))
            {
                Restart(string.Format(CultureInfo.InvariantCulture, "nobody at the code door for {0:0} s", abandonedDoorSeconds));
            }
        }

        /// <summary>
        /// The code door left alone (the rule above is off there, 2.5): nobody in front of the Kinect and no key from the
        /// box or the keyboard for 'limit' seconds (0: never). The box stands in view of the Kinect (decision 10), so a
        /// player typing is never affected. A plain function (the self test).
        /// </summary>
        public static bool DoorAbandoned(float absentFor, float sinceKey, float limit)
        {
            return limit > 0f && absentFor >= limit && sinceKey >= limit;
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

        /// <summary>
        /// The operator's emergency key, ENTER (Return or the numpad's Enter; N is its alias for the test tools; the
        /// box's keypad no longer skips): on to the next sequence, as if the right spell had hit: a target is solved,
        /// the code door opens ("skip"), the live attack is answered, a carry snaps into place (a reaction or an
        /// ending is cut short by the phases that add their case here). Logged "[Quest] skip &lt;stage&gt; &lt;phase&gt;
        /// (operator)". A skipped step counts as skipped on the end screen (QuestRunStats.skipped), not as solved.
        /// Others add a case for their own phase to the switch (a small hook).
        /// </summary>
        public void Skip()
        {
            string line = SkipLine(Stage, Phase);
            switch (Phase)
            {
                case QuestPhase.Title:
                    TitleSkip(Time.unscaledTime);     // the start, or the prologue's end (QuestDirector.Title.cs; logged "[Title] ...")
                    break;
                case QuestPhase.Listening:
                    KeeperSkipListening();            // the Keeper's line ends now; the stage begins (logged "[Narrator] ...")
                    break;
                case QuestPhase.Aiming:
                case QuestPhase.Waiting:
                {
                    QuestSpellEntry entry = StageSpell;
                    if (entry == null) return;
                    Debug.Log(line);
                    Vector2 point = new Vector2(0.5f, 0.5f);
                    if (aim != null) aim.TargetViewport(out point);
                    skipping = true;
                    try { Succeed(NewCast(entry, entry.gesture, 1f, point, ""), true); }
                    finally { skipping = false; }
                    break;
                }
                case QuestPhase.Code:
                    Debug.Log(line);
                    OpenCodeDoor("skip");
                    break;
                case QuestPhase.Window:
                {
                    if (BossSkipPhase(line)) break;     // a boss phase of the long fight: the whole phase (QuestDirector.Boss.cs)
                    QuestSpellEntry entry = StageSpell;
                    if (entry == null) return;
                    Debug.Log(line);
                    keptPending = false;
                    bool last = StepIndex + 1 >= StepCount;
                    bool live = dragon == null || dragon.Window == QuestWindow.WindUp || dragon.Window == QuestWindow.Flight;
                    skipping = true;
                    try { AnswerStep(NewCast(entry, entry.gesture, 1f, new Vector2(0.5f, 0.5f), ""), true, "", false); }
                    finally { skipping = false; }
                    // No attack was live: the dragon has no hit to rest after, so the next step goes live now.
                    if (!live && !last && Phase == QuestPhase.Window) events.RaiseStepChanged(Stage, StepIndex, StepCount);
                    break;
                }
                case QuestPhase.Steering:
                    Debug.Log(line);
                    if (plank != null) plank.SnapNow();
                    break;
                default:
                    if (FlowSkip(line)) break;     // the ending, a reaction, the dawn end early (QuestDirector.Flow.cs)
                    Debug.Log("[Quest] skip: nothing to skip while " + Phase + " (operator)");
                    break;
            }
        }
    }
}
