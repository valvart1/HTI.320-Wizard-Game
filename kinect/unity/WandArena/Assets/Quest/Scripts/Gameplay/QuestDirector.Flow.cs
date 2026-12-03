using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using KinectWand;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The storyline's flow (QUEST-SPEC-ACTS-2-3.md 3.5, 4, 5, 8.2; Build 2): what happens between the stages of Acts
    /// II and III, as director phases of their own.
    ///
    ///  - Ending (3.5, medium and full): the sanctum crystal's light climbs (its success, 7 s); the vision at
    ///    endingVisionAt (4 s); ActEnded(1, true) at 7 s in place of the victory, the stair and the gate chamber switch
    ///    on behind the far wall; at endingWalkAt (9 s) ActStarted(2) (the far wall opens) and the climb begins.
    ///  - The climb (4.1): path 8; at its swapAt waypoint (StairsLanding) rooms 0-3 switch off and rooms 6-7 on, one
    ///    room per frame, then RoomsSwapped(2). On arriving at the yard's station rooms 4-5 switch off.
    ///  - Reacting (2.6, 5.0): between two boss phases at one station the dragon reacts (the previous row's
    ///    reactSeconds, at least 5 s). The next phase's stage begins at once (its card, StageChanged), its target goes
    ///    live when the reaction ends; a right cast during it is kept and judged then (aim forgiven), others are Busy.
    ///  - Outro (5.6): after the final crystal's effect ActEnded(3, false), the push-in to the dawn (path 12); Victory
    ///    and RunFinished outroSeconds (6 s) after the effect.
    ///  - Jumping (8.2): a dip to black (QuestFade out, QuestCameraMover.JumpTo, the rooms, fade in) when a walk has no
    ///    path (7.2's fallback). -quest-start-act jumps behind the start's own black instead.
    ///  - -quest-start-act 2|3 (7.3, testing; medium and full): the run starts at the act's first stage. 3: at
    ///    Station7_Gate with the gate open, rooms 4-7 on and RoomsSwapped(2), then path 9 into the yard. 2: at
    ///    Station3_Sanctum with the far wall open, rooms 1-5, then the climb (path 8). The jump raises ActStarted(act)
    ///    in the run's first frame with no ActStarted before it: listeners show that act's doors open at once.
    ///  - GateKey (4.2): the key's own PlankController (keyCarrier, made at run time from the plank's when the scene has
    ///    none) becomes the director's 'plank' when the stage begins, so the carry code serves either carry.
    /// </summary>
    public partial class QuestDirector
    {
        [Header("The storyline's flow (QuestDirector.Flow.cs)")]
        [Tooltip("A dip to black (Jumping): seconds to black, then seconds back.")]
        public float jumpFadeOutSeconds = 0.35f;
        public float jumpFadeInSeconds = 0.5f;
        [Tooltip("The key's carry (a PlankController on the key's QuestCarry). Empty: made at run time from the plank's controller.")]
        public PlankController keyCarrier;

        /// <summary>-quest-start-act's act for this run (2 or 3), 0 when the run starts at its beginning.</summary>
        public int StartAct { get; private set; }

        /// <summary>Reacting: the stage whose reaction plays (the one just done); Victory otherwise.</summary>
        public QuestStage ReactingAfter { get; private set; } = QuestStage.Victory;

        /// <summary>Reacting: seconds until the stage's target goes live (0 otherwise).</summary>
        public float ReactSecondsLeft => Phase == QuestPhase.Reacting ? Mathf.Max(0f, reactSeconds - PhaseSeconds) : 0f;

        /// <summary>Ending: seconds since the crystal's success (0 otherwise). The vision is at Row.endingVisionAt, the walk at Row.endingWalkAt.</summary>
        public float EndingSeconds => Phase == QuestPhase.Ending ? endingFrom + PhaseSeconds : 0f;

        /// <summary>True once the rooms have swapped for the yard (RoomsSwapped(2): on the climb's landing, or by a jump).</summary>
        public bool RoomsSwappedUp { get; private set; }

        /// <summary>True when the sanctum crystal ends in the new ending (3.5): medium and full, with a stage after it in the run.</summary>
        public bool EndingPlays => Stage == QuestStage.Crystal && EndsInEnding(Length, Row, RunIndex + 1 < RunStages.Length);

        // ---------------------------------------------------------------- the flow's rules as plain functions (the self test checks them)

        /// <summary>A stage ends in the sanctum's new ending (3.5): medium and full, a row with endingWalkAt, and a stage after it in the run.</summary>
        public static bool EndsInEnding(QuestLength length, QuestStageEntry row, bool stageAfter)
        {
            return length != QuestLength.Short && row != null && row.endingWalkAt > 0f && stageAfter;
        }

        /// <summary>The run's last stage ends in the dawn (5.6, the Outro) rather than today's victory: medium and full, a row with outroSeconds.</summary>
        public static bool EndsInDawn(QuestLength length, QuestStageEntry row, bool last)
        {
            return length != QuestLength.Short && row != null && row.outroSeconds > 0f && last;
        }

        /// <summary>The dragon reacts between two stages (2.6, 5.0): the next one is at the same station in the same act and the row has reactSeconds.</summary>
        public static bool ReactsBetween(QuestStageEntry row, QuestStageEntry next)
        {
            return row != null && next != null && next.station == row.station && next.act == row.act && row.reactSeconds > 0f;
        }

        /// <summary>-quest-start-act: the index in a run of the act's first stage (the first with that act or a later one); -1 when none, 0 = no stage before it.</summary>
        public static int ActStartIndex(QuestSpellTable table, IList<QuestStage> run, int act)
        {
            if (table == null || run == null) return -1;
            for (int i = 0; i < run.Count; i++)
            {
                QuestStageEntry row = table.Stage(run[i]);
                if (row != null && row.act >= act) return i;
            }
            return -1;
        }

        private QuestStage[] lengthRun = new QuestStage[0];     // the length's whole list (before -quest-start-act cut it)
        private int jumpStation = -1;
        private bool jumpDone;
        private bool reactionPending;
        private float reactSeconds;
        private bool reactUntilDown;            // Reacting until the crashed dragon lies still (the portcullis), at most reactSeconds
        private float reactClockAt;             // the reaction's seconds count from here (its start, or the answer's turn-back)
        private bool reactClockHeld;            // the clock waited for a turn-back (logged once)
        private bool attackLive;                // between AttackStarted and AttackEnded (the dive's walk waits for its end)
        private float walkHeldSince = -1f;
        private float endingFrom;
        private bool visionShown, endingActEnded;
        private bool outroArrived;
        private int jumpTo = -1;
        private QuestStage jumpNext = QuestStage.Victory;
        private bool jumpAtBlack;
        private bool fullLogged;

        // ---------------------------------------------------------------- hooks called from QuestDirector.cs

        /// <summary>Start, once the run's stages are known: -quest-start-act, the camera's waypoints, arrivals.</summary>
        private void FlowStart()
        {
            lengthRun = RunStages;
            if (mover != null) mover.WaypointPassed += OnWaypointPassed;
            events.CameraArrived += OnFlowCameraArrived;
            events.AttackStarted += OnFlowAttackStarted;
            events.AttackEnded += OnFlowAttackEnded;
            PrepareStartAct();
            HideOtherTargets();
            // The key's carrier is made now, so its Start has run before the key can be lifted.
            foreach (QuestStage stage in RunStages)
            {
                QuestStageEntry row = events.spells.Stage(stage);
                QuestTarget target = row != null && row.kind == QuestStageKind.Carry ? level.TargetFor(stage, 0) : null;
                if (target != null && target != level.plank && keyCarrier == null) keyCarrier = MakeCarrier(target);
            }
        }

        private void FlowDestroy()
        {
            if (mover != null) mover.WaypointPassed -= OnWaypointPassed;
            if (events == null) return;
            events.CameraArrived -= OnFlowCameraArrived;
            events.AttackStarted -= OnFlowAttackStarted;
            events.AttackEnded -= OnFlowAttackEnded;
        }

        /// <summary>The run's log lines about its stages (Start): which stages of the length this build plays.</summary>
        private void FlowLogRun()
        {
            int listed = events.spells.StagesOf(Length).Length;
            if (!fullLogged && listed > lengthRun.Length)
            {
                fullLogged = true;
                Debug.Log("[Quest] " + QuestRun.Name(Length) + " plays " + lengthRun.Length + " of its " + listed +
                          " stages: Shades not built (Build 3)");
            }
        }

        /// <summary>Every frame, before the phase's own update: the start's jump, the vision during the crystal's light.</summary>
        private void FlowTick(float now)
        {
            if (FlowTestSeconds > 0f) UpdateFlowTest(now);
            if (Phase == QuestPhase.Starting && StartAct > 0 && !jumpDone) DoStartJump();
            if (Phase == QuestPhase.Succeeding && !visionShown && EndingPlays && PhaseSeconds >= Row.endingVisionAt) ShowVision();
        }

        /// <summary>The Starting phase is over: with -quest-start-act the run walks in from the act's start (true: handled).</summary>
        private bool FlowBeginRun(float now)
        {
            if (StartAct <= 0) return false;
            if (!jumpDone) DoStartJump();
            runStartedAt = now;
            RunIndex = -1;
            QuestStageEntry first = events.spells.Stage(RunStages[0]);
            int to = first != null ? first.station : jumpStation;
            if (to == jumpStation || level.PathIndex(jumpStation, to) < 0)
            {
                RunIndex = 0;
                BeginStage(RunStages[0]);
                return true;
            }
            Enter(QuestPhase.Travelling);
            StartMove(jumpStation, to, RunStages[0]);
            return true;
        }

        /// <summary>The new phases' updates.</summary>
        private void UpdateFlow(float now)
        {
            switch (Phase)
            {
                case QuestPhase.Ending: UpdateEnding(); break;
                case QuestPhase.Reacting:
                    // A step answered in the wind-up: its reaction counts from the turn-back, not the result (QuestDragon.AnswerPending).
                    if (!reactUntilDown && dragon != null && dragon.AnswerPending)
                    {
                        if (!reactClockHeld)
                            Debug.Log("[Quest] reacting: the answer is not turned back yet, " + Stage + "'s " +
                                      reactSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s count from the turn-back");
                        reactClockHeld = true;
                        reactClockAt = now;
                    }
                    if (now - reactClockAt >= reactSeconds || (reactUntilDown && DragonDown)) EndReaction();
                    break;
                case QuestPhase.Outro: UpdateOutro(); break;
                case QuestPhase.Jumping: UpdateJump(); break;
            }
        }

        /// <summary>
        /// BeginStage, after the step's bookkeeping and before the stage's kind decides: the key's carrier; a stage after a
        /// boss reaction begins its card now and goes live when the reaction ends (true: BeginStage stops here).
        /// </summary>
        private bool FlowHoldsStage(QuestStage stage, QuestStageEntry row)
        {
            if (row != null && row.kind == QuestStageKind.Carry) UseCarrierFor(stage);
            if (!reactionPending && row != null && row.usesDragon && row.kind != QuestStageKind.Attack && DragonFalling)
            {
                // The camera arrived before the crashed dragon lies still (a dive answered high up): the stage's card
                // shows, its target goes live once the dragon is down (at most 6 s).
                reactionPending = true;
                reactUntilDown = true;
                reactSeconds = 6f;
                ReactingAfter = QuestStage.Victory;
            }
            if (!reactionPending) return false;
            reactionPending = false;
            if (aim != null) aim.SetTarget(null);
            Enter(QuestPhase.Reacting);
            reactClockAt = Time.unscaledTime;
            reactClockHeld = false;
            events.RaiseStageChanged(stage);
            if (reactUntilDown)
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] reacting: the dragon is still falling, {0} goes live when it lies still (at most {1:0.0} s)",
                                        stage, reactSeconds));
            else
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] reacting: the dragon after {0}, {1} goes live in {2:0.0} s",
                                        ReactingAfter, stage, reactSeconds));
            return true;
        }

        /// <summary>
        /// AfterStage: the sanctum crystal's new ending (medium, full), a boss reaction before the next phase at the same
        /// station, the dawn after the final crystal (true: handled; false: Act I's old flow goes on).
        /// </summary>
        private bool FlowAfterStage()
        {
            QuestStageEntry row = Row;
            if (row == null) return false;
            QuestStage next = NextStage;
            QuestStageEntry nextRow = events.spells.Stage(next);
            if (WalkWaitsForAttack(row, nextRow)) return true;
            if (EndingPlays)
            {
                BeginEnding();
                return true;
            }
            if (next == QuestStage.Victory && EndsInDawn(Length, row, true))
            {
                BeginOutro(row);
                return true;
            }
            if (ReactsBetween(row, nextRow))
            {
                // The dragon reacts at this station (stunned, shrieking, taking off): the next phase's card comes up now.
                reactionPending = true;
                reactSeconds = row.reactSeconds;
                ReactingAfter = Stage;
                RunIndex++;
                BeginStage(next);
                return true;
            }
            return false;
        }

        /// <summary>StartTravel: the rooms for a walk outside Act I's own rooms (true: handled, Act I's rule left alone).</summary>
        private bool FlowRoomsForTravel(int from, int to)
        {
            QuestStageEntry row = Row;
            return RoomsSwappedUp || (row != null && row.act >= 2);
        }

        /// <summary>OnSpellCast: a recognized spell during a boss reaction is kept for the next target (2.6); true: handled.</summary>
        private bool FlowKeepsCast(string spell, string gesture, float confidence)
        {
            if (Phase != QuestPhase.Reacting) return false;
            ResolveAim(out Vector2 point);
            QuestSpellEntry needed = StageSpell;
            bool right = needed != null && string.Equals(gesture, needed.gesture, StringComparison.OrdinalIgnoreCase);
            if (right && !earlyPending)
            {
                earlyPending = true;
                earlySpell = spell;
                earlyGesture = gesture;
                earlyConfidence = confidence;
                Debug.Log("[Quest] keeping the " + gesture + " cast for " + Stage + " (cast while the dragon reacts)");
                return true;
            }
            Fizzle(QuestFizzle.Busy, NewCast(events.spells.ForGesture(gesture), gesture, confidence, point, ""));
            return true;
        }

        /// <summary>
        /// Skip (Enter, N) in a phase of the flow: the ending, a reaction, the dawn end early (logs 'line'); true: handled.
        /// The sanctum crystal's light in medium and full is part of its ending (3.5: 0-9 s): Enter during it goes to the
        /// walk as in the Ending phase. Enter during the final crystal's effect begins the dawn at once (a second Enter
        /// then ends it). Any other stage's success has nothing to skip, as before.
        /// </summary>
        private bool FlowSkip(string line)
        {
            switch (Phase)
            {
                case QuestPhase.Succeeding:
                {
                    QuestStageEntry row = Row;
                    if (EndingPlays)
                    {
                        Debug.Log(line);
                        BeginEnding();
                        if (!visionShown) ShowVision();
                        KeeperSkip(QuestKeeperLines.Vision);
                        EndEnding();
                        return true;
                    }
                    if (row != null && NextStage == QuestStage.Victory && EndsInDawn(Length, row, true))
                    {
                        Debug.Log(line);
                        BeginOutro(row);
                        return true;
                    }
                    return false;
                }
                case QuestPhase.Ending:
                    Debug.Log(line);
                    if (!visionShown) ShowVision();
                    KeeperSkip(QuestKeeperLines.Vision);
                    if (!endingActEnded) EndActOne();
                    EndEnding();
                    return true;
                case QuestPhase.Reacting:
                    Debug.Log(line);
                    EndReaction();
                    return true;
                case QuestPhase.Outro:
                    Debug.Log(line);
                    KeeperSkip(QuestKeeperLines.Dawn);
                    FinishRun();
                    return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- -quest-start-act (7.3, 8.2)

        /// <summary>Cuts the run to start at the act's first stage (medium and full; ignored in short).</summary>
        private void PrepareStartAct()
        {
            int act = QuestCommandLine.StartAct;
            if (act < 2) return;
            if (Length == QuestLength.Short)
            {
                Debug.Log("[Quest] -quest-start-act " + act + " ignored: the short length is Act I only");
                return;
            }
            int first = ActStartIndex(events.spells, RunStages, act);
            if (first <= 0)
            {
                Debug.Log("[Quest] -quest-start-act " + act + " ignored: the " + QuestRun.Name(Length) + " length has no act " + act + " in this build");
                return;
            }
            QuestStageEntry before = events.spells.Stage(RunStages[first - 1]);
            QuestStageEntry firstRow = events.spells.Stage(RunStages[first]);
            jumpStation = before != null ? before.station : firstRow.station;
            // Until the walk exists (7.2), the run starts at the act's first station.
            if (level.PathIndex(jumpStation, firstRow.station) < 0) jumpStation = firstRow.station;
            StartAct = act;
            var cut = new QuestStage[RunStages.Length - first];
            Array.Copy(RunStages, first, cut, 0, cut.Length);
            RunStages = cut;
        }

        /// <summary>The jump at the run's start, behind the start's black: camera, rooms, the act begun, the yard's moon.</summary>
        private void DoStartJump()
        {
            jumpDone = true;
            if (mover != null) mover.JumpTo(jumpStation);
            hallOff = true;
            if (StartAct >= 3) level.ShowRooms(4, LastRoom);
            else level.ShowRooms(1, 5);
            level.ShowLengthParts(lengthRun);
            events.RaiseActStarted(StartAct);
            if (StartAct >= 3)
            {
                RoomsSwappedUp = true;
                events.RaiseRoomsSwapped(2);
            }
            Debug.Log("[Quest] jump to station " + jumpStation + " (-quest-start-act " + StartAct + "): " +
                      (StartAct >= 3 ? "the gate open, rooms 4-7" : "the far wall open, rooms 1-5") + ", behind the start's black; " +
                      RunStages.Length + " stage(s): " + string.Join(", ", RunStages));
        }

        // ---------------------------------------------------------------- the sanctum's new ending (3.5)

        private void ShowVision()
        {
            visionShown = true;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] ending: the vision ({0:0.0} s into the crystal's light)",
                                    Row != null ? Row.endingVisionAt : 0f));
            KeeperSay(QuestKeeperLines.Vision);     // the Keeper on the thief; the far wall waits for his last word (QuestDirector.Keeper.cs)
        }

        private void BeginEnding()
        {
            QuestStageEntry row = Row;
            endingFrom = row != null ? Mathf.Max(0.1f, row.successSeconds) : 7f;
            if (aim != null) aim.SetTarget(null);
            Enter(QuestPhase.Ending);
            if (!visionShown && row != null && endingFrom >= row.endingVisionAt) ShowVision();
            EndActOne();
        }

        /// <summary>
        /// ActEnded(1, true) in place of the victory (no push-in); the stair and the gate chamber switch on behind the far
        /// wall, one room per frame (as the swap does: no frame over 33 ms from the crystal's success to the top of the
        /// stair, 3.5), while every room that is not Act I's or theirs stays off.
        /// </summary>
        private void EndActOne()
        {
            endingActEnded = true;
            events.RaiseActEnded(Row != null ? Row.act : 1, true);
            if (hallOff) SetRoom(0, false);
            for (int i = 6; i <= LastRoom; i++) SetRoom(i, false);
            StartCoroutine(SwitchOn(4, 5));
        }

        /// <summary>Switches the rooms first..last on, one room per frame.</summary>
        private IEnumerator SwitchOn(int first, int last)
        {
            for (int i = first; i <= last; i++)
            {
                if (!SetRoom(i, true)) continue;
                if (i < last) yield return null;
            }
        }

        private void UpdateEnding()
        {
            QuestStageEntry row = Row;
            float at = EndingSeconds;
            if (!visionShown && row != null && at >= row.endingVisionAt) ShowVision();
            // The walk at endingWalkAt, but not before the Keeper's k07 is over (the hold, QuestDirector.Keeper.cs).
            if (row == null || (at >= row.endingWalkAt && !KeeperSaying(QuestKeeperLines.Vision))) EndEnding();
        }

        /// <summary>The far wall opens (ActStarted(2), "The Ascent") and the climb begins.</summary>
        private void EndEnding()
        {
            QuestStage next = NextStage;
            QuestStageEntry nextRow = events.spells.Stage(next);
            if (nextRow != null) events.RaiseActStarted(nextRow.act);
            int from = CurrentStation, to = nextRow != null ? nextRow.station : from;
            Enter(QuestPhase.Travelling);
            if (to == from) return;
            if (level.PathIndex(from, to) < 0) BeginJump(to, next);
            else StartMove(from, to, next);
        }

        // ---------------------------------------------------------------- the climb's room swap (4.1, 8.3)

        private const int LastRoom = 7;

        private void OnWaypointPassed(int index)
        {
            if (mover == null || RoomsSwappedUp) return;
            int path = mover.PathIndex;
            if (path < 0 || path >= level.paths.Length || level.paths[path] == null || level.paths[path].swapAt != index) return;
            RoomsSwappedUp = true;
            StartCoroutine(SwapRoomsUp());
        }

        /// <summary>On the landing, behind closed walls: rooms 0-3 off and rooms 6-7 on, one room per frame, then RoomsSwapped(2).</summary>
        private IEnumerator SwapRoomsUp()
        {
            Debug.Log("[Quest] the rooms swap on the landing: 0-3 off, 6-7 on");
            for (int i = 0; i <= LastActOneRoom; i++)
            {
                if (!SetRoom(i, false)) continue;
                yield return null;
            }
            for (int i = 6; i <= LastRoom; i++)
            {
                if (!SetRoom(i, true)) continue;
                yield return null;
            }
            events.RaiseRoomsSwapped(2);
        }

        /// <summary>Switches one room; false when it was already so (or the level lacks it).</summary>
        private bool SetRoom(int index, bool on)
        {
            if (index < 0 || index >= level.rooms.Length || level.rooms[index] == null || level.rooms[index].activeSelf == on) return false;
            level.rooms[index].SetActive(on);
            return true;
        }

        private void OnFlowCameraArrived(int station)
        {
            // At the yard's station the stair and the gate chamber are behind the player: off (8.3).
            if (RoomsSwappedUp && station == StationOf(QuestStage.DragonFire)) level.ShowRooms(6, LastRoom);
        }

        // ---------------------------------------------------------------- boss reactions (2.6, 5.0)

        /// <summary>
        /// The dragon is still in the air or crashing (not yet lying still), or still on its way into the gatehouse from the
        /// ground (QuestDragon.CrashHeld: the hit, the shriek, the take-off and the rise, should the walk's cap ever fire
        /// before the veer): a stage that needs it down waits.
        /// </summary>
        private bool DragonFalling => dragon != null && (dragon.State == QuestDragonState.WindUp || dragon.State == QuestDragonState.Diving ||
                                                         dragon.State == QuestDragonState.Attacking || dragon.State == QuestDragonState.PullingUp ||
                                                         dragon.State == QuestDragonState.Crashing || dragon.State == QuestDragonState.Circling ||
                                                         dragon.CrashHeld);

        /// <summary>The dragon is still in the air before its crash (the dive's walk waits for the crash).</summary>
        private bool DragonBeforeCrash => dragon != null && (dragon.State == QuestDragonState.WindUp || dragon.State == QuestDragonState.Diving ||
                                                             dragon.State == QuestDragonState.Attacking || dragon.State == QuestDragonState.PullingUp ||
                                                             dragon.State == QuestDragonState.Circling || dragon.State == QuestDragonState.TakingOff);

        /// <summary>The crashed dragon lies still (Pinned), or there is no dragon to wait for.</summary>
        private bool DragonDown => dragon == null || !DragonFalling;

        private void OnFlowAttackStarted(QuestAttackKind kind, float seconds) => attackLive = true;
        private void OnFlowAttackEnded(QuestAttackKind kind, bool answered) => attackLive = false;

        /// <summary>
        /// An attack stage whose success leads to a walk to a stage that needs the dragon (the dive -> path 10 -> the
        /// portcullis): the walk starts with the crash (5.0: "path 10, 5 s, starting with Crash"), not before: the player
        /// sees the flare in its eyes and the blinded veer from the yard's station, then the camera turns as it hits the
        /// gatehouse. While the answered attack is still live or the dragon is still in the air (winding up: a cast kept
        /// from the circling is judged at the wind-up; diving or veering; circling or climbing when the operator's Enter
        /// came then), the walk waits. Polled from AfterStage; at most 8 s. A phase that ends with the dragon on the ground
        /// right before the portcullis (the fight plan: QuestDragon.Exit.cs) has its own cap: the hit, the shriek, the
        /// take-off, the rise and the veer take about 7 s, so the walk waits up to QuestDragon.GroundExitHoldSeconds (12 s)
        /// counted from that exit's start. The young dragon's walk to the sanctum never waits (the crystal does not need
        /// the dragon), as in Build 1.
        /// </summary>
        private bool WalkWaitsForAttack(QuestStageEntry row, QuestStageEntry nextRow)
        {
            // (Polish, 22 Nov: and until the crash has landed, Crash's impactAt + 0.6 s: QuestDragon.CrashHeld.)
            bool waits = row.kind == QuestStageKind.Attack && dragon != null && nextRow != null && nextRow.station != row.station &&
                         nextRow.usesDragon && (attackLive || DragonBeforeCrash || dragon.CrashHeld);
            float now = Time.unscaledTime;
            float limit = dragon != null && dragon.GroundExitSince < float.PositiveInfinity
                ? dragon.GroundExitSince + QuestDragon.GroundExitHoldSeconds
                : walkHeldSince + 8f;
            if (!waits || (walkHeldSince >= 0f && now > limit))
            {
                if (walkHeldSince >= 0f)
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] the crash has landed: the walk starts ({0:0.0} s held)", now - walkHeldSince));
                walkHeldSince = -1f;
                return false;
            }
            if (walkHeldSince < 0f)
            {
                walkHeldSince = now;
                Debug.Log("[Quest] the walk waits for the crash (" + Stage + " done while the dragon still flies)");
            }
            return true;
        }

        /// <summary>
        /// Targets of stages this length never plays (the Shades in medium, a fight phase the plan switches off) are
        /// hidden, so their stand-ins never show.
        /// </summary>
        private void HideOtherTargets()
        {
            foreach (QuestTarget target in level.AllTargets())
            {
                if (target == null || Array.IndexOf(lengthRun, target.stage) >= 0) continue;
                // not a storyline stage (neither the full story's nor a fight phase, which a plan may leave out of both lists)
                if (Array.IndexOf(events.spells.StagesOf(QuestLength.Full), target.stage) < 0 && Array.IndexOf(QuestFightPlan.Stages, target.stage) < 0) continue;
                if (target.gameObject.activeSelf) target.gameObject.SetActive(false);
            }
        }

        /// <summary>The reaction is over: the stage's target goes live (an attack stage: its attacks begin).</summary>
        private void EndReaction()
        {
            reactUntilDown = false;
            QuestStage stage = Stage;
            QuestStageEntry row = Row;
            ReactingAfter = QuestStage.Victory;
            stageStartedAt = Time.unscaledTime;     // the stage's time (done ... time=) counts from its target going live
            QuestStageKind kind = row != null ? row.kind : QuestStageKind.Single;
            if (kind == QuestStageKind.Attack)
            {
                if (aim != null) aim.SetTarget(level.TargetFor(stage, 0));
                Enter(QuestPhase.Window);
                if (earlyPending)
                {
                    // Kept from the reaction: judged at the first wind-up (2.6).
                    earlyPending = false;
                    QuestSpellEntry needed = StageSpell;
                    if (needed != null && string.Equals(earlyGesture, needed.gesture, StringComparison.OrdinalIgnoreCase))
                        Keep(NewCast(needed, earlyGesture, earlyConfidence, new Vector2(0.5f, 0.5f), ""), false, "");
                }
                // The dragon is already up (after a reaction it goes on from wherever it is): the step is live now.
                // A dragon that still has to arrive raises Landed, and the step goes live then (OnDragonLanded).
                if (dragon != null) dragon.Begin(stage, row);
                if (dragon == null || (dragon.State != QuestDragonState.Hidden && dragon.State != QuestDragonState.Arriving))
                    events.RaiseStepChanged(stage, 0, StepCount);
                return;
            }
            // A right cast kept from the reaction is judged now, as if it came a moment later, with the aim forgiven (2.6).
            bool kept = earlyPending;
            earlyPending = false;
            GoLive(stage, false);
            if (!kept || Phase != QuestPhase.Aiming) return;
            Debug.Log("[Quest] judging the " + earlyGesture + " cast kept from the dragon's reaction");
            if (aim != null) aim.ForgiveNextCast();
            OnSpellCast(earlySpell, earlyGesture, earlyConfidence);
        }

        // ---------------------------------------------------------------- the dawn (5.6)

        private void BeginOutro(QuestStageEntry row)
        {
            events.RaiseActEnded(row.act, false);
            if (aim != null) aim.SetTarget(null);
            Enter(QuestPhase.Outro);
            outroArrived = false;
            int from = CurrentStation;
            victoryStation = row.victoryStation >= 0 ? row.victoryStation : from;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] dawn: the victory in {0:0.0} s", row.outroSeconds));
            if (victoryStation != from) StartMove(from, victoryStation, QuestStage.Victory);
            KeeperSay(QuestKeeperLines.Dawn);       // the Keeper's farewell; the victory waits for it (QuestDirector.Keeper.cs)
        }

        private void UpdateOutro()
        {
            if (!outroArrived && (mover == null || !mover.IsMoving))
            {
                outroArrived = true;
                events.RaiseCameraArrived(victoryStation);
            }
            QuestStageEntry row = Row;
            if (PhaseSeconds >= (row != null ? row.outroSeconds : 0f) && !KeeperSaying(QuestKeeperLines.Dawn)) FinishRun();
        }

        /// <summary>The run is won: Victory and RunFinished (the end screen follows 1.5 s later, the HUD's).</summary>
        private void FinishRun()
        {
            Enter(QuestPhase.Victory);
            victoryArrived = outroArrived;
            events.RaiseVictory();
            events.RaiseRunFinished(Stats.Result(events.spells.wardHitsShownPerStage, ArduinoLink.Instance != null && ArduinoLink.Instance.IsConnected));
        }

        // ---------------------------------------------------------------- a dip to black (Jumping, 8.2)

        /// <summary>A walk without a path (7.2's fallback): fade to black, jump to the station, fade in, then the next stage begins.</summary>
        private void BeginJump(int station, QuestStage next)
        {
            jumpTo = station;
            jumpNext = next;
            jumpAtBlack = false;
            Enter(QuestPhase.Jumping);
            Debug.Log("[Quest] no path from station " + CurrentStation + " to " + station + ": a dip to black");
            if (fade != null) fade.FadeOut(jumpFadeOutSeconds);
        }

        private void UpdateJump()
        {
            if (!jumpAtBlack)
            {
                if (fade != null && fade.Level < 0.999f && PhaseSeconds < jumpFadeOutSeconds + 1f) return;
                jumpAtBlack = true;
                if (mover != null) mover.JumpTo(jumpTo);
                if (fade != null) fade.FadeIn(jumpFadeInSeconds);
                Enter(QuestPhase.Jumping);
                return;
            }
            if (PhaseSeconds < jumpFadeInSeconds * 0.5f) return;
            QuestStageEntry nextRow = events.spells.Stage(jumpNext);
            if (!RoomsSwappedUp && nextRow != null && nextRow.act >= 2)
            {
                // No climb, so no landing to swap on: the rooms of Acts II-III are on from here.
                RoomsSwappedUp = true;
                level.ShowRooms(4, LastRoom);
                events.RaiseRoomsSwapped(2);
            }
            if (nextRow != null) events.RaiseCameraArrived(nextRow.station);
            if (KeeperHoldsArrival(jumpNext, nextRow)) return;     // the Keeper speaks first (QuestDirector.Keeper.cs)
            RunIndex++;
            BeginStage(jumpNext);
        }

        // ---------------------------------------------------------------- -quest-flow-test <s> (testing the flow alone)

        private static float flowTestSeconds = -2f;     // -2: not read yet; <= 0: off
        private float flowLiveSince = -1f;
        private int flowLiveKey = -1;

        /// <summary>
        /// -quest-flow-test &lt;seconds&gt; (testing; off by default): the operator's Enter (Skip) is pressed whenever a
        /// step, the code door, a carry, a wait, the ending, a reaction or the dawn has lasted that long, so a run walks
        /// through every phase and walk without casts and Enter is tried in each of the flow's phases (under 2 s the
        /// Ending phase is cut short too; under 1 s Enter already cuts the sanctum crystal's light and the final
        /// crystal's effect short); the autopilot plays the casts, this checks the flow alone.
        /// </summary>
        public static float FlowTestSeconds
        {
            get
            {
                if (flowTestSeconds < -1.5f)
                {
                    flowTestSeconds = 0f;
                    string[] args = Environment.GetCommandLineArgs();
                    for (int i = 0; i + 1 < args.Length; i++)
                        if (args[i] == "-quest-flow-test" && float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float s)) flowTestSeconds = s;
                }
                return flowTestSeconds;
            }
        }

        private void UpdateFlowTest(float now)
        {
            // Every phase Enter acts in: the live ones, and the flow's own (the ending, a reaction, the dawn end early).
            // (The title too: Enter starts its dive, QuestDirector.Title.cs.)
            bool live = Phase == QuestPhase.Aiming || Phase == QuestPhase.Window || Phase == QuestPhase.Code || Phase == QuestPhase.Steering ||
                        Phase == QuestPhase.Waiting || Phase == QuestPhase.Ending || Phase == QuestPhase.Reacting || Phase == QuestPhase.Outro ||
                        (Phase == QuestPhase.Title && TitleFlow != null && TitleFlow.Current != QuestTitleFlow.State.Diving) ||
                        (FlowTestSeconds < 1f && Phase == QuestPhase.Succeeding && (EndingPlays || (NextStage == QuestStage.Victory && EndsInDawn(Length, Row, true))));
            if (!live) { flowLiveKey = -1; return; }
            int key = RunIndex * 1000 + StepIndex * 100 + (int)Phase;
            if (key != flowLiveKey) { flowLiveKey = key; flowLiveSince = now; }
            if (now - flowLiveSince < FlowTestSeconds) return;
            flowLiveSince = now;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] flow test: Enter after {0:0.0} s at {1} {2}", FlowTestSeconds, Stage, Phase));
            Skip();
        }

        // ---------------------------------------------------------------- the key's carry (4.2)

        /// <summary>The carry stage's controller becomes the director's 'plank' (the plank's for the chasm, the key's for the gate).</summary>
        private void UseCarrierFor(QuestStage stage)
        {
            QuestTarget target = level.TargetFor(stage, 0);
            if (target == null || target == level.plank) return;
            if (keyCarrier != null) plank = keyCarrier;
        }

        /// <summary>A second PlankController for a carried target, from the plank's settings and the target's QuestCarry.</summary>
        private PlankController MakeCarrier(QuestTarget target)
        {
            int index = -1;
            for (int i = 0; i < level.carries.Length && index < 0; i++)
                if (level.carries[i].target == target) index = i;
            if (index < 0)
            {
                Debug.LogWarning("[Quest] no carry for " + target.id + " in the level: it cannot be carried");
                return null;
            }
            var go = new GameObject("Carry_" + target.id);
            if (plank != null) go.transform.SetParent(plank.transform.parent, false);
            var carrier = go.AddComponent<PlankController>();
            if (plank != null) JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(plank), carrier);
            carrier.level = level;
            if (plank != null) carrier.viewCamera = plank.viewCamera;
            carrier.carryIndex = index;
            return carrier;
        }
    }
}
