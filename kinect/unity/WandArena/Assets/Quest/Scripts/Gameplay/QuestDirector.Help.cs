using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// QuestDirector's help for tests and for whoever runs the demo, under THE PLAYER DOES IT (a team decision of
    /// 21 Nov 2026): nothing completes a step for the player, so a player who cannot do a gesture waits at the step's
    /// highest help until the operator presses Enter (QuestDirector.Skip). This part says when a step has all the
    /// help it will ever get, and for how long, so the stuck autopilot can press Enter a fixed time after it (rule 7:
    /// stuckSkipSeconds, 15 s, times helpTimeScale: 3 s in the stuck run):
    ///   Aiming, Window  the help ladder's top for the stage (AimAnywhere where the row's time or misses can bring
    ///                   it, else Hint, e.g. the final crystal, whose aim and near misses count from the start anyway)
    ///   Steering        the carry's drop zone at its widest (PlankController.AtWidestZone)
    ///   Code            the box shows the digits (QuestKeypad.HelpShown: after 2 wrong codes or 40 s)
    /// The time at the top counts while someone is there (at the code door always: away is fine there), and starts
    /// again at every new step. When a live step's help reaches Hint it is logged once for the operator and the
    /// tests ("[Quest] hint at Lantern: after 20 s ..."); AimAnywhere has its own lines (Aiming: UpdateHelp's "the aim
    /// now covers the whole screen"; an attack stage: "... a near miss now counts", here). It also keeps fake mode's spell keys out of the code door: there the digits type the
    /// code (QuestKeys, QuestKeypad.Keyboard), so the casts they start in WandInput's fake mode are ignored.
    /// </summary>
    public partial class QuestDirector
    {
        [Header("THE PLAYER DOES IT: the operator's skip in the stuck test")]
        [Tooltip("A stuck test presses Enter this many seconds after a step reached its highest help (times helpTimeScale; QuestStageRows.StuckEnterSeconds).")]
        public float stuckSkipSeconds = QuestStageRows.StuckEnterSeconds;

        /// <summary>The operator's Enter, by its name (QuestKeys' Enter and N, the stuck autopilot): the same as Skip().</summary>
        public void OperatorSkip() => Skip();

        /// <summary>"[Quest] skip Lantern Aiming (operator)": the operator's skip as Skip() logs it (a plain function).</summary>
        public static string SkipLine(QuestStage stage, QuestPhase phase) => "[Quest] skip " + stage + " " + phase + " (operator)";

        /// <summary>The highest help the current step can reach (None outside Aiming, Window, Steering and Code).</summary>
        public QuestHelp TopHelp
        {
            get
            {
                switch (Phase)
                {
                    case QuestPhase.Aiming:
                    case QuestPhase.Window:
                        QuestHelp top = LadderTop(StageHelp);
                        return top > stepStartHelp ? top : stepStartHelp;
                    case QuestPhase.Steering:
                    case QuestPhase.Code:
                        return QuestHelp.Hint;    // the zone at its widest, the box showing the digits: guidance, the top there
                    default:
                        return QuestHelp.None;
                }
            }
        }

        /// <summary>True while the current step has all the help it will ever get (see the class comment).</summary>
        public bool AtTopHelp
        {
            get
            {
                switch (Phase)
                {
                    case QuestPhase.Aiming:
                    case QuestPhase.Window:
                        return Help >= TopHelp;
                    case QuestPhase.Steering:
                        return plank != null && plank.AtWidestZone;
                    case QuestPhase.Code:
                        return keypad != null && keypad.HelpShown;
                    default:
                        return false;
                }
            }
        }

        /// <summary>Seconds the current step has been at its highest help (-1 while it is not).</summary>
        public float SecondsAtTopHelp { get; private set; } = -1f;

        /// <summary>How long after the highest help the stuck test presses Enter: stuckSkipSeconds times helpTimeScale.</summary>
        public float StuckSkipSeconds => stuckSkipSeconds * helpTimeScale;

        /// <summary>True once the current step has been at its highest help for StuckSkipSeconds: time for the stuck test's Enter.</summary>
        public bool StuckSkipDue => SecondsAtTopHelp >= 0f && SecondsAtTopHelp >= StuckSkipSeconds;

        /// <summary>
        /// The highest level a help set's ladder can reach, as a plain function: AimAnywhere when its time or its
        /// misses can bring it, else Hint when they can bring that, else None. (The flags aimAnywhereFromStart and
        /// nearMissFromStart work beside the ladder.)
        /// </summary>
        public static QuestHelp LadderTop(QuestHelpSet help)
        {
            if (help == null) return QuestHelp.None;
            int[] t = help.missThresholds;
            if (help.aimAnywhereSeconds >= 0f || (t != null && t.Length > 1 && t[1] >= 0)) return QuestHelp.AimAnywhere;
            if (help.hintSeconds >= 0f || (t != null && t.Length > 0 && t[0] >= 0)) return QuestHelp.Hint;
            return QuestHelp.None;
        }

        private QuestPhase topPhase;
        private QuestStage topStage = QuestStage.Victory;
        private int topStep = -1;
        private bool codeKeyCast;
        private bool hintLogged, anywhereLogged;
        private string carriedLine;     // "help carried forward ..." of the step that begins (StartStep), logged once it is live

        /// <summary>Every frame (QuestDirector.Update): the time at the highest help, from zero at every new step.</summary>
        private void UpdateTopHelp()
        {
            if (Phase != topPhase || Stage != topStage || StepIndex != topStep)
            {
                topPhase = Phase;
                topStage = Stage;
                topStep = StepIndex;
                SecondsAtTopHelp = -1f;
                hintLogged = false;
                anywhereLogged = false;
            }
            LogHint();
            if (!AtTopHelp)
            {
                SecondsAtTopHelp = -1f;
                return;
            }
            if (SecondsAtTopHelp < 0f) SecondsAtTopHelp = 0f;
            if (Phase == QuestPhase.Code || PlayerPresent) SecondsAtTopHelp += Time.unscaledDeltaTime;
        }

        /// <summary>
        /// The first time a live step's help reaches Hint (not when it started there: "help carried forward" said so),
        /// and in an attack stage the first time it reaches AimAnywhere.
        /// </summary>
        private void LogHint()
        {
            if (carriedLine != null && (Phase == QuestPhase.Aiming || Phase == QuestPhase.Window))
            {
                Debug.Log(carriedLine);
                carriedLine = null;
            }
            if (!anywhereLogged && Phase == QuestPhase.Window && Help >= QuestHelp.AimAnywhere)
            {
                anywhereLogged = true;
                bool aimed = StepTarget != null && !StepTarget.noAim;
                string at = Stage + (StepCount > 1 ? " step " + (StepIndex + 1) : "");
                string what = aimed ? "a near miss now counts and the aim covers the whole screen" : "a near miss now counts";
                if (HelpByTime(StuckSeconds, StageHelp, EffectiveScale) >= QuestHelp.AimAnywhere)
                    Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[Quest] {0} s at {1} without success: {2}", AssistSeconds, at, what));
                else
                    Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[Quest] {0} {1} at {2}: {3}", StepMisses, StepMisses == 1 ? "miss" : "misses", at, what));
            }
            if (hintLogged || (Phase != QuestPhase.Aiming && Phase != QuestPhase.Window)) return;
            if (stepStartHelp >= QuestHelp.Hint) { hintLogged = true; return; }
            if (Help < QuestHelp.Hint) return;
            hintLogged = true;
            Debug.Log("[Quest] hint at " + Stage + (StepCount > 1 ? " step " + (StepIndex + 1) : "") + ": after " + After(QuestHelp.Hint, HintSeconds) +
                      (Phase == QuestPhase.Window ? ": the hints stay on screen and the attacks come slower" : ": the hints stay on screen and the target pulses"));
        }

        /// <summary>
        /// True for a cast that fake mode's spell keys started while the code door takes keys (the digit was the
        /// code's): its cast_start and its result are ignored (THE PLAYER DOES IT 4). 'start': called by
        /// OnCastStarted (else by a result).
        /// </summary>
        private bool IgnoreCastAtCodeDoor(bool start)
        {
            // keypad.Active, or the code's last key typed this frame or just before: it opened the door before fake mode read the same key
            bool atDoor = wand != null && wand.IsFakeActive && keypad != null && (keypad.Active || Time.frameCount - keypad.KeyboardFrame <= 2);
            if (start)
            {
                codeKeyCast = atDoor;
                return atDoor;
            }
            if (codeKeyCast)
            {
                codeKeyCast = false;
                return true;
            }
            return atDoor;
        }
    }
}
