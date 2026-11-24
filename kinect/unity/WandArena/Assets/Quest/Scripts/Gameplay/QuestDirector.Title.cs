using System;
using System.Globalization;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The title screen before the quest (22 Nov 2026; the game is shown to the whole class: one player plays while
    /// everyone watches). At every start and restart, unless -quest-no-title, the level tour, or a level without
    /// QuestLevel.titlePose (then the quest starts at the lantern as before), the director begins in QuestPhase.Title:
    ///
    ///  - the camera high in the night sky at level.titlePose, swaying very gently (QuestCameraMover.HoldTitle), the
    ///    title music looping (QuestTitleAudio), the quest's HUD off (QuestHud); TitleShown in the first Update (every
    ///    listener has subscribed by then). The castle seen from outside, the far clip, fog and moon of the title are
    ///    LEVEL's (QuestCastleExterior listens to TitleShown / TitleEnded), the letters, the rune circle and the prompts
    ///    TITLE FX's
    ///  - a player on the mark, present and tracked for 1.0 s (the waiting stage's rule): TitlePlayerReady(true): the
    ///    rune circle (TITLE FX), the Keeper's greeting k01 (QuestNarrator; once per arrival), the box's shield pulse;
    ///    away for 3 s: TitlePlayerReady(false)
    ///  - the rune circle drawn with the wand (QuestStageRows.TitleGesture: the title's own, no spell's since decision 48)
    ///    while a player is there, or the operator's Enter at any time (QuestDirector.Skip): TitleStarted("circle" /
    ///    "operator"); the greeting stops
    ///  - the prologue (phase 3; not with -quest-no-prologue): PrologueStarted 1.4 s later (after TITLE FX's burst), then
    ///    five beats, each PrologueBeat(n) and the Keeper's line k02..k06, the next beat a short pause after his line
    ///    ends (QuestTitleFlow.GapAfter); each beat glides the camera to its own shot near the castle and back to the
    ///    title pose in beat 5 (QuestCameraMover.TitlePush / TitleBeat); LEVEL's castle lights and TITLE FX's shadow,
    ///    motes and embers follow the beats. PrologueEnded after the fifth line. Only
    ///    the operator's Enter skips the prologue to the dive (the line stops): the class is meant to see it, so a circle
    ///    (or any gesture) during the burst or the prologue is ignored and logged "[Title] ...: ignored"
    ///  - the dive along level.titleDive in QuestEvents.TitleDiveSeconds (QuestCameraMover.TitleDive), the music fades
    ///    out, the screen fades to black over the last half second (QuestFade)
    ///  - TitleEnded, then the quest starts exactly as before the title existed: the camera at station 0, the start
    ///    fade (QuestFade in, 1.2 s like the boot's), the Starting phase, stage Lantern 1.5 s later
    /// The rules are QuestTitleFlow's (a plain state machine the self test drives with its own clock). Casts during the
    /// title never reach the quest's judge: no fizzle, no CastBegan, no "[Quest]" line (the title logs "[Title] ...",
    /// so gate step 6's reference logs still match). Nobody being there never restarts the title.
    /// -quest-title-demo (TITLE FX's look development; it switches the gameplay off and raises the title's events itself):
    /// the director does nothing at all (no camera, no event, no presence rule, no circle, no Enter, no dive).
    /// </summary>
    public partial class QuestDirector
    {
        [Header("The title screen (QuestDirector.Title.cs)")]
        [Tooltip("After the dive's black, the quest fades in over this long (the boot's start fade, ArenaBootstrap.fadeSeconds).")]
        public float titleStartFadeSeconds = 1.2f;
        [Tooltip("The Keeper (QuestNarrator): the title's greeting and prologue, and the holds in the quest (QuestDirector.Keeper.cs). Empty: no Keeper, nothing waits.")]
        public QuestNarrator narrator;

        /// <summary>The title's state machine while the title plays (null when the quest started without one).</summary>
        public QuestTitleFlow TitleFlow { get; private set; }

        /// <summary>True while -quest-title-demo leaves the title to TITLE FX.</summary>
        public bool TitleDemo { get; private set; }

        /// <summary>
        /// Whether a run shows the title, as a plain function (the self test): the reason it does not ("-quest-no-title",
        /// the level tour, no title pose), or null when it does.
        /// </summary>
        public static string TitleOffReason(bool noTitle, bool hasPose, bool levelTour)
        {
            if (noTitle) return "-quest-no-title";
            if (levelTour) return "the level tour";
            if (!hasPose) return "the level has no title pose (QuestLevel.titlePose)";
            return null;
        }

        /// <summary>True when the player was started for the level tour (it moves the camera itself).</summary>
        private static bool LevelTourRun()
        {
            foreach (string arg in Environment.GetCommandLineArgs())
            {
                string a = (arg ?? "").ToLowerInvariant();
                if (a == "-quest-level-tour" || a == "-quest-level-tour-stay") return true;
            }
            return false;
        }

        /// <summary>The gesture that starts the quest: the title's rune circle (not a spell; decision 48 moved Levitation to the swipe up).</summary>
        private string TitleGesture => QuestStageRows.TitleGesture;

        /// <summary>The waiting stage's rule: present and tracked.</summary>
        private bool TitleHere => PlayerPresent && (wand == null || wand.IsTracked);

        /// <summary>Start: the title begins (true: the phase is Title), or the reason it does not is logged and the quest starts as before.</summary>
        private bool TitleBegin()
        {
            string off = TitleOffReason(QuestCommandLine.NoTitle, level != null && level.titlePose != null, LevelTourRun());
            if (off != null)
            {
                Debug.Log("[Title] off: " + off + ": the quest starts at the lantern");
                return false;
            }
            TitleFlow = new QuestTitleFlow(events, QuestEvents.TitleDiveSeconds, !QuestCommandLine.NoPrologue);
            TitleDemo = QuestCommandLine.TitleDemo;
            Enter(QuestPhase.Title);
            if (TitleDemo)
            {
                Debug.Log("[Title] -quest-title-demo: TITLE FX runs the title; the director does nothing");
                return true;
            }
            if (mover != null) mover.HoldTitle(level.titlePose);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Title] the title: the camera at the title pose, {0} dive waypoint(s), the dive {1:0.0} s, {2}",
                                    CountDive(), TitleFlow.DiveSeconds, TitleFlow.HasPrologue ? "the prologue after the circle" : "no prologue (-quest-no-prologue)"));
            return true;
        }

        private int CountDive()
        {
            int n = 0;
            if (level != null && level.titleDive != null)
                foreach (Transform t in level.titleDive) if (t != null) n++;
            return n;
        }

        /// <summary>One frame of the title (Update, with Time.unscaledTime).</summary>
        private void UpdateTitle(float now)
        {
            if (TitleFlow == null || TitleDemo) return;
            if (!TitleFlow.Shown) TitleFlow.Show();
            switch (TitleFlow.Tick(now, TitleHere, narrator != null && narrator.Speaking))
            {
                case QuestTitleFlow.Step.Ready:
                    // The Keeper greets each new arrival (k01), unless he is still speaking.
                    if (narrator != null && !narrator.Speaking) narrator.Say(QuestKeeperLines.Greeting);
                    break;
                case QuestTitleFlow.Step.Prologue:
                    if (mover != null) mover.TitlePush();
                    break;
                case QuestTitleFlow.Step.Beat:
                    if (narrator != null) narrator.Say(QuestKeeperLines.PrologueLine(TitleFlow.Beat));
                    if (mover != null) mover.TitleBeat(TitleFlow.Beat);     // each beat its own camera move (QuestCameraMover.TitleShots)
                    break;
                case QuestTitleFlow.Step.Dive:
                    BeginDive();
                    break;
                case QuestTitleFlow.Step.FadeOut:
                    // Black a moment before the end, so the jump to station 0 is never seen.
                    if (fade != null) fade.FadeOut(QuestTitleFlow.FadeSeconds * 0.9f);
                    break;
                case QuestTitleFlow.Step.Ended:
                    EndTitle();
                    break;
            }
        }

        /// <summary>
        /// A recognized gesture during the title: the circle starts the quest (a player is there); anything else is
        /// ignored. From the start on (the burst and the whole prologue) every gesture is ignored, the circle too: only
        /// the operator's Enter skips the prologue (TitleSkip).
        /// </summary>
        private void TitleCast(string gesture, float now)
        {
            if (TitleFlow == null || TitleDemo || TitleFlow.Current == QuestTitleFlow.State.Diving || TitleFlow.Current == QuestTitleFlow.State.Ended) return;
            string name = string.IsNullOrEmpty(gesture) ? "gesture" : gesture;
            if (TitleFlow.Current == QuestTitleFlow.State.Prologue)
            {
                Debug.Log("[Title] a " + name + " during the " + (TitleFlow.PrologueRunning ? "prologue" : "start's burst") + ": ignored (Enter skips the prologue)");
                return;
            }
            if (!string.Equals(gesture, TitleGesture, StringComparison.OrdinalIgnoreCase))
            {
                Debug.Log("[Title] a " + name + ": only the " + TitleGesture + " starts the quest");
                return;
            }
            if (TitleFlow.Circle(now, PlayerPresent)) AfterTitleStart();
            else Debug.Log("[Title] a " + gesture + " with nobody on the mark: ignored");
        }

        /// <summary>
        /// The operator's Enter (or N) during the title: before the start the quest starts at once, player or not; during
        /// the burst or the prologue it skips to the dive (the only way to skip it).
        /// </summary>
        private void TitleSkip(float now)
        {
            if (TitleFlow == null) return;
            if (TitleDemo)
            {
                Debug.Log("[Title] Enter: -quest-title-demo keeps the title");
                return;
            }
            if (TitleFlow.Current == QuestTitleFlow.State.Prologue)
            {
                Debug.Log("[Title] Enter during the prologue: on to the dive (operator)");
                SkipPrologue(now);
                return;
            }
            if (TitleFlow.Operator(now)) AfterTitleStart();
            else Debug.Log("[Title] Enter: the dive is under way");
        }

        /// <summary>The title has started (TitleStarted raised): the greeting stops; without a prologue the dive begins now.</summary>
        private void AfterTitleStart()
        {
            if (narrator != null) narrator.Skip(QuestKeeperLines.Greeting);
            if (TitleFlow.Current == QuestTitleFlow.State.Diving) BeginDive();
        }

        private void SkipPrologue(float now)
        {
            if (narrator != null) narrator.Skip();
            if (TitleFlow.SkipPrologue(now)) BeginDive();
        }

        private void BeginDive()
        {
            if (mover != null) mover.TitleDive(level != null ? level.titleDive : null, TitleFlow.DiveSeconds);
        }

        /// <summary>
        /// The dive is over and the screen black (TitleEnded was raised: LEVEL has put the castle's outside away and its
        /// far clip, fog and moon back): the quest starts as before the title existed: the camera at station 0, the
        /// start fade, the Starting phase.
        /// </summary>
        private void EndTitle()
        {
            if (mover != null) mover.JumpTo(0);
            if (fade != null) fade.FadeIn(titleStartFadeSeconds);
            Enter(QuestPhase.Starting);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Title] the quest starts: station 0, the start fade ({0:0.0} s)", titleStartFadeSeconds));
        }
    }
}
