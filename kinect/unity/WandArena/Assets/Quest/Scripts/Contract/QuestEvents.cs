using System;
using System.Globalization;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// What happens in the quest, as events. The gameplay scripts raise them (the Raise... methods); the effects,
    /// the sounds and the HUD listen. Nobody else needs to know who is on the other side.
    ///
    ///   private void Start()     { QuestEvents.Instance.SpellSucceeded += OnSpell; }
    ///   private void OnDestroy() { if (QuestEvents.Instance != null) QuestEvents.Instance.SpellSucceeded -= OnSpell; }
    ///
    /// One instance sits on the scene's "Quest" object. Restarting the quest reloads the scene, so listeners
    /// never have to reset themselves. Every event is also logged as a "[Quest] ..." line: automated runs read
    /// Player.log to see how far a playthrough got.
    /// A listener that throws is logged and skipped, so one broken effect cannot stop the game.
    /// </summary>
    [DefaultExecutionOrder(-80)]    // Instance is set before any other quest script wakes up
    public class QuestEvents : MonoBehaviour
    {
        public static QuestEvents Instance { get; private set; }

        [Tooltip("The gesture -> story spell table (Assets/Quest/Settings/QuestSpells.asset).")]
        public QuestSpellTable spells;

        // ---------------------------------------------------------------- state everyone may read

        /// <summary>The stage the player is at (Victory once the run is won).</summary>
        public QuestStage Stage { get; private set; } = QuestStage.Lantern;

        /// <summary>True from PlankGrabbed until PlankPlaced: the plank floats and follows the wand.</summary>
        public bool PlankHeld { get; private set; }

        /// <summary>True while the camera moves between two stations.</summary>
        public bool CameraMoving { get; private set; }

        /// <summary>The act being played (1 The Temple, 2 The Ascent, 3 The Dragon); 0 before the first ActStarted.</summary>
        public int Act { get; private set; }

        /// <summary>The live step of the current stage (0 = the first) and how many steps the stage has.</summary>
        public int Step { get; private set; }
        public int Steps { get; private set; } = 1;

        /// <summary>Ward hits in the current stage (every one; the end screen shows at most wardHitsShownPerStage).</summary>
        public int WardHits { get; private set; }

        /// <summary>The run's code once the lantern has shown it ("" before; the code door, 3.2).</summary>
        public string Code { get; private set; } = "";

        /// <summary>The stage the camera walks to (set with CameraMoveStarted; Victory for the victory's push-in).</summary>
        public QuestStage NextStage { get; private set; } = QuestStage.Lantern;

        // ---------------------------------------------------------------- events

        /// <summary>A new obstacle is active. Raised once at the start (Lantern) and after every camera move.</summary>
        public event Action<QuestStage> StageChanged;

        /// <summary>The player started a gesture (WandInput.CastStarted). A success or a fizzle follows.</summary>
        public event Action CastBegan;

        /// <summary>The right spell hit the current step's target. The stage row's successSeconds later the game moves on.</summary>
        public event Action<QuestCast> SpellSucceeded;

        /// <summary>A cast that did nothing, and why.</summary>
        public event Action<QuestFizzle, QuestCast> SpellFizzled;

        /// <summary>Levitation took hold of the plank: it rises and follows the wand until it is placed.</summary>
        public event Action PlankGrabbed;

        /// <summary>The plank snapped into the bridge slot (it is at QuestLevel.plankSlot from now on).</summary>
        public event Action PlankPlaced;

        /// <summary>The camera leaves a station: (from station, to station, seconds the move takes).</summary>
        public event Action<int, int, float> CameraMoveStarted;

        /// <summary>The camera arrived at a station (index into QuestLevel.stations).</summary>
        public event Action<int> CameraArrived;

        /// <summary>The run is won: after Act I's crystal in short, after the dawn in medium and full (RunFinished comes with it).</summary>
        public event Action Victory;

        /// <summary>The quest is about to start over: the screen fades out and the scene reloads.</summary>
        public event Action Restarting;

        // ---- the dragon storyline (QUEST-SPEC-ACTS-2-3.md 8.1)

        /// <summary>
        /// An act begins: the first act when the run's first stage goes live (after every Start, so a listener that
        /// subscribes in Start hears it), 2 when the sanctum's far wall opens, 3 when the gate opens. A listener that
        /// comes later reads <see cref="Act"/>.
        /// </summary>
        public event Action<int> ActStarted;

        /// <summary>The success effect of an act's last stage has ended (act, whether the quest goes on). In short Victory follows at once.</summary>
        public event Action<int, bool> ActEnded;

        /// <summary>The room groups have swapped (on the stair's landing, or behind the black of a jump): the act whose rooms now show.</summary>
        public event Action<int> RoomsSwapped;

        /// <summary>A step's target went live: (stage, step 0-based, steps of the stage).</summary>
        public event Action<QuestStage, int, int> StepChanged;

        /// <summary>A stage's last step succeeded (a carry: once placed): (stage, seconds at it, misses, solved with help).</summary>
        public event Action<QuestStage, float, int, bool> StageDone;

        /// <summary>The lantern's light showed the code on the door: from now on the keypad counts.</summary>
        public event Action<string> CodeShown;

        /// <summary>A key in the code stage: (the key, the entry so far, e.g. "47__").</summary>
        public event Action<char, string> CodeKey;

        /// <summary>The fourth digit was checked: (right, wrong codes so far).</summary>
        public event Action<bool, int> CodeChecked;

        /// <summary>
        /// The code door opens: "keypad" (the box), "keyboard" (the computer's keyboard) or "skip" (the operator's Enter).
        /// THE PLAYER DOES IT (21 Nov 2026): "no keypad" and "itself" never come now: the door never opens by itself.
        /// </summary>
        public event Action<string> CodeDoorOpened;

        /// <summary>The active dragon changed state (QuestDragon raises it; FX plays its effects on it).</summary>
        public event Action<QuestDragonState> DragonStateChanged;

        /// <summary>An attack began: a fireball's launch, a breath's start, a dive's start (kind, seconds until it lands).</summary>
        public event Action<QuestAttackKind, float> AttackStarted;

        /// <summary>An attack ended: answered (turned back, blinded) or not (it landed on the ward, or pulled up).</summary>
        public event Action<QuestAttackKind, bool> AttackEnded;

        /// <summary>Fire or a Shade's blow reached the ward: (by what, the stage's count, whether the end screen counts it).</summary>
        public event Action<string, int, bool> WardHit;

        /// <summary>A carried object (the plank, the key) was grabbed and follows the wand. The plank also raises PlankGrabbed.</summary>
        public event Action<QuestTarget> CarryStarted;

        /// <summary>A carried object lies in its slot. The plank also raises PlankPlaced.</summary>
        public event Action<QuestTarget> CarryPlaced;

        /// <summary>A carried object has just entered its drop zone (the moment to flash the outline and tick). PlankController logs it.</summary>
        public event Action<QuestTarget> CarryEnteredZone;

        /// <summary>The run is won: its numbers for the end screen (together with Victory).</summary>
        public event Action<QuestRunResult> RunFinished;

        // ---------------------------------------------------------------- the title screen (GAMEPLAY raises, FX and audio listen)

        /// <summary>How long the dive from the sky into the castle takes after TitleStarted, before the quest's start fade (s).</summary>
        public const float TitleDiveSeconds = 3.2f;
        /// <summary>True from TitleShown until TitleEnded.</summary>
        public bool InTitle { get; private set; }
        /// <summary>True while a player is ready at the title (on the mark 1 s; false again after 3 s away).</summary>
        public bool TitlePlayerIsReady { get; private set; }
        /// <summary>The title screen begins (at boot and after every restart, unless -quest-no-title).</summary>
        public event Action TitleShown;
        /// <summary>A player stands ready on the mark (true), or has left (false): the rune circle appears or fades.</summary>
        public event Action<bool> TitlePlayerReady;
        /// <summary>The start: the circle was drawn (or the operator pressed Enter). The dive begins (TitleDiveSeconds).</summary>
        public event Action TitleStarted;
        /// <summary>The dive is over: the quest's own start follows (the camera at the first station, the start fade).</summary>
        public event Action TitleEnded;

        // ---------------------------------------------------------------- phase 3: the Keeper (narrator), the prologue, the long fight

        /// <summary>The prologue's beats (the Keeper tells the backstory after the circle is drawn, before the dive).</summary>
        public const int PrologueBeats = 5;
        /// <summary>True while the Keeper speaks a line (GAMEPLAY's narrator; the flow holds at its waiting points).</summary>
        public bool NarratorSpeaking { get; private set; }
        /// <summary>True from PrologueStarted until PrologueEnded.</summary>
        public bool InPrologue { get; private set; }
        /// <summary>The dragon's health, 1 (whole) to 0 (dead); set by the boss fight.</summary>
        public float BossHealth { get; private set; } = 1f;
        /// <summary>The player's ward (shield strength), 1 to 0; at 0 the fight's phase restarts (never game over).</summary>
        public float Ward { get; private set; } = 1f;
        /// <summary>The Keeper begins a line: its key (e.g. "k07-vision"), the subtitle, its length in seconds.</summary>
        public event Action<string, string, float> NarratorLine;
        /// <summary>The Keeper's line is over (or was skipped with Enter: true).</summary>
        public event Action<string, bool> NarratorDone;
        public event Action PrologueStarted;
        /// <summary>A prologue beat begins (1..PrologueBeats): the picture changes with the Keeper's line.</summary>
        public event Action<int> PrologueBeat;
        public event Action PrologueEnded;
        public event Action<float> BossHealthChanged;
        public event Action<float> WardChanged;

        // ---------------------------------------------------------------- raised by the gameplay scripts only

        public void RaiseStageChanged(QuestStage stage)
        {
            Stage = stage;
            Step = 0;
            WardHits = 0;
            Debug.Log("[Quest] stage " + stage);
            Invoke(StageChanged, stage);
        }

        public void RaiseCastBegan()
        {
            Invoke(CastBegan);
        }

        public void RaiseSpellSucceeded(QuestCast cast)
        {
            // The spell's QuestSpell value (Ignite, Levitation, Disintegration, Shield), not its displayName (Ignira, ...):
            // Tools/b2-check.py, b1-check.py, the reference logs of gate step 6 and fake-quest.ps1 parse this line.
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] spell {0} on {1} ({2}, {3:0.00})",
                cast.spell != null ? cast.spell.spell.ToString() : "?", cast.target != null ? cast.target.id : "nothing",
                cast.gesture, cast.confidence));
            Invoke(SpellSucceeded, cast);
        }

        public void RaiseSpellFizzled(QuestFizzle why, QuestCast cast)
        {
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] fizzle {0} ({1}) at {2}",
                why, string.IsNullOrEmpty(cast.gesture) ? cast.reason : cast.gesture, Stage));
            Invoke(SpellFizzled, why, cast);
        }

        public void RaisePlankGrabbed()
        {
            PlankHeld = true;
            Debug.Log("[Quest] plank grabbed");
            Invoke(PlankGrabbed);
        }

        public void RaisePlankPlaced()
        {
            PlankHeld = false;
            Debug.Log("[Quest] plank placed");
            Invoke(PlankPlaced);
        }

        /// <summary>The camera leaves a station toward the stage 'next' (Victory for the victory's push-in).</summary>
        public void RaiseCameraMoveStarted(int fromStation, int toStation, float seconds, QuestStage next)
        {
            NextStage = next;
            RaiseCameraMoveStarted(fromStation, toStation, seconds);
        }

        public void RaiseCameraMoveStarted(int fromStation, int toStation, float seconds)
        {
            CameraMoving = true;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] camera {0} -> {1} ({2:0.0} s)", fromStation, toStation, seconds));
            Invoke(CameraMoveStarted, fromStation, toStation, seconds);
        }

        public void RaiseCameraArrived(int station)
        {
            CameraMoving = false;
            Debug.Log("[Quest] camera arrived " + station);
            Invoke(CameraArrived, station);
        }

        public void RaiseVictory()
        {
            Stage = QuestStage.Victory;
            Debug.Log("[Quest] VICTORY");
            Invoke(Victory);
        }

        public void RaiseTitleShown()
        {
            InTitle = true;
            TitlePlayerIsReady = false;
            Debug.Log("[Title] shown");
            Invoke(TitleShown);
        }

        public void RaiseTitlePlayerReady(bool ready)
        {
            if (TitlePlayerIsReady == ready) return;
            TitlePlayerIsReady = ready;
            Debug.Log("[Title] player " + (ready ? "ready" : "left"));
            Invoke(TitlePlayerReady, ready);
        }

        public void RaiseTitleStarted(string how)
        {
            Debug.Log("[Title] start (" + how + ")");
            Invoke(TitleStarted);
        }

        public void RaiseTitleEnded()
        {
            InTitle = false;
            TitlePlayerIsReady = false;
            Debug.Log("[Title] ended");
            Invoke(TitleEnded);
        }

        public void RaiseNarratorLine(string key, string subtitle, float seconds)
        {
            NarratorSpeaking = true;
            Debug.Log("[Narrator] say " + key + " (" + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s)");
            Invoke(NarratorLine, key, subtitle, seconds);
        }

        public void RaiseNarratorDone(string key, bool skipped)
        {
            NarratorSpeaking = false;
            Debug.Log("[Narrator] done " + key + (skipped ? " (skipped)" : ""));
            Invoke(NarratorDone, key, skipped);
        }

        public void RaisePrologueStarted()
        {
            InPrologue = true;
            Debug.Log("[Title] prologue start");
            Invoke(PrologueStarted);
        }

        public void RaisePrologueBeat(int beat)
        {
            Debug.Log("[Title] prologue beat " + beat.ToString(CultureInfo.InvariantCulture));
            Invoke(PrologueBeat, beat);
        }

        public void RaisePrologueEnded()
        {
            InPrologue = false;
            Debug.Log("[Title] prologue end");
            Invoke(PrologueEnded);
        }

        public void RaiseBossHealth(float health)
        {
            BossHealth = Mathf.Clamp01(health);
            Debug.Log("[Boss] health " + BossHealth.ToString("0.00", CultureInfo.InvariantCulture));
            Invoke(BossHealthChanged, BossHealth);
        }

        public void RaiseWard(float ward)
        {
            Ward = Mathf.Clamp01(ward);
            Debug.Log("[Boss] ward " + Ward.ToString("0.00", CultureInfo.InvariantCulture));
            Invoke(WardChanged, Ward);
        }

        public void RaiseRestarting()
        {
            Debug.Log("[Quest] restart");
            Invoke(Restarting);
        }

        public void RaiseActStarted(int act)
        {
            Act = act;
            Debug.Log("[Quest] act " + act.ToString(CultureInfo.InvariantCulture));
            Invoke(ActStarted, act);
        }

        public void RaiseActEnded(int act, bool questGoesOn)
        {
            Debug.Log("[Quest] act " + act.ToString(CultureInfo.InvariantCulture) + " ended");
            Invoke(ActEnded, act, questGoesOn);
        }

        public void RaiseRoomsSwapped(int act)
        {
            Debug.Log("[Quest] rooms act " + act.ToString(CultureInfo.InvariantCulture));
            Invoke(RoomsSwapped, act);
        }

        public void RaiseStepChanged(QuestStage stage, int step, int steps)
        {
            Step = step;
            Steps = Mathf.Max(1, steps);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] step {0} {1}/{2}", stage, step + 1, Steps));
            Invoke(StepChanged, stage, step, steps);
        }

        public void RaiseStageDone(QuestStage stage, float seconds, int misses, bool helped)
        {
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] done {0} time={1:0.0} misses={2} helped={3} wardHits={4}",
                stage, seconds, misses, helped ? 1 : 0, WardHits));
            Invoke(StageDone, stage, seconds, misses, helped);
        }

        public void RaiseCodeShown(string code)
        {
            Code = code ?? "";
            Debug.Log("[Quest] code " + Code);
            Invoke(CodeShown, Code);
        }

        public void RaiseCodeKey(char key, string entry)
        {
            Debug.Log("[Quest] keypad " + key + " (" + entry + ")");
            Invoke(CodeKey, key, entry);
        }

        /// <summary>A key typed at the code door on the computer's keyboard (THE PLAYER DOES IT 4): the same CodeKey event, logged "[Quest] keyboard k (entry)"; '*' is Backspace.</summary>
        public void RaiseCodeKeyboard(char key, string entry)
        {
            Debug.Log("[Quest] keyboard " + (key == '*' ? "Backspace" : key.ToString()) + " (" + entry + ")");
            Invoke(CodeKey, key, entry);
        }

        public void RaiseCodeChecked(bool right, int wrongCodes)
        {
            Debug.Log(right ? "[Quest] code right" : "[Quest] code wrong " + wrongCodes.ToString(CultureInfo.InvariantCulture));
            Invoke(CodeChecked, right, wrongCodes);
        }

        public void RaiseCodeDoorOpened(string how)
        {
            Debug.Log("[Quest] code door opens (" + how + ")");
            Invoke(CodeDoorOpened, how);
        }

        public void RaiseDragonStateChanged(QuestDragonState state)
        {
            Debug.Log("[Quest] dragon " + state);
            Invoke(DragonStateChanged, state);
        }

        public void RaiseAttackStarted(QuestAttackKind kind, float secondsToLand)
        {
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] attack {0} ({1:0.0} s)", kind, secondsToLand));
            Invoke(AttackStarted, kind, secondsToLand);
        }

        public void RaiseAttackEnded(QuestAttackKind kind, bool answered)
        {
            Debug.Log("[Quest] attack " + kind + (answered ? " answered" : " unanswered"));
            Invoke(AttackEnded, kind, answered);
        }

        /// <summary>Counts the hit in the stage (WardHits) and logs it; 'shown' is false past wardHitsShownPerStage.</summary>
        public void RaiseWardHit(string by)
        {
            WardHits++;
            int shownMax = spells != null ? spells.wardHitsShownPerStage : QuestStageRows.WardHitsShownPerStage;
            bool shown = WardHits <= shownMax;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] ward hit {0} ({1}{2})", by, WardHits, shown ? "" : ", not shown"));
            Invoke(WardHit, by, WardHits, shown);
        }

        public void RaiseCarryStarted(QuestTarget target)
        {
            Debug.Log("[Quest] carry " + (target != null ? target.id : "?"));
            Invoke(CarryStarted, target);
        }

        public void RaiseCarryPlaced(QuestTarget target)
        {
            Debug.Log("[Quest] placed " + (target != null ? target.id : "?"));
            Invoke(CarryPlaced, target);
        }

        /// <summary>No log line of its own: PlankController logs "the plank is over the slot" (a line of the reference logs).</summary>
        public void RaiseCarryEnteredZone(QuestTarget target)
        {
            Invoke(CarryEnteredZone, target);
        }

        public void RaiseRunFinished(QuestRunResult result)
        {
            Debug.Log(result.LogLine());
            Invoke(RunFinished, result);
        }

        // ---------------------------------------------------------------- plumbing

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // Each listener is called on its own, so an exception in one does not skip the others.
        private static void Invoke(Action handlers)
        {
            if (handlers == null) return;
            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try { ((Action)handler)(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        private static void Invoke<T>(Action<T> handlers, T value)
        {
            if (handlers == null) return;
            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try { ((Action<T>)handler)(value); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        private static void Invoke<T1, T2>(Action<T1, T2> handlers, T1 a, T2 b)
        {
            if (handlers == null) return;
            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try { ((Action<T1, T2>)handler)(a, b); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        private static void Invoke<T1, T2, T3>(Action<T1, T2, T3> handlers, T1 a, T2 b, T3 c)
        {
            if (handlers == null) return;
            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try { ((Action<T1, T2, T3>)handler)(a, b, c); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        private static void Invoke<T1, T2, T3, T4>(Action<T1, T2, T3, T4> handlers, T1 a, T2 b, T3 c, T4 d)
        {
            if (handlers == null) return;
            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try { ((Action<T1, T2, T3, T4>)handler)(a, b, c, d); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
