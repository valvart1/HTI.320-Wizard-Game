using System.Globalization;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The director's part of the long fight (phase 3, QuestDragon.Fight.cs): every hit of the boss is a step of its
    /// stage, so the stage machinery stays as it is; this adds
    ///  - the operator's Enter in a boss phase (an attack stage of Act III) skips the WHOLE phase: the steps left count as
    ///    skipped on the end screen, the last one goes through AnswerStep as the skip it is (the dragon plays the phase's
    ///    end), logged "[Quest] skip &lt;stage&gt; Window (operator)" as before;
    ///  - a phase that starts again when the player's ward breaks (QuestDragon calls RestartBossPhase after the
    ///    knockback): the steps from 0, the phase's first-try / helped / skipped counts as they were when it began
    ///    (SnapshotBossPhase, called by QuestDragon as the phase's moves begin), its help one level below where it was
    ///    (help carried forward, 2.2; the time ladder's clock starts again), StepChanged(stage, 0, n). The stage's own
    ///    time and misses go on.
    /// Hooks: QuestDirector.Skip calls BossSkipPhase first in the Window case.
    /// </summary>
    public partial class QuestDirector
    {
        private int bossFirstTry, bossHelped, bossSkipped;

        /// <summary>True for a boss phase of the long fight: an attack stage of Act III that plays the dragon.</summary>
        public static bool IsBossPhase(QuestStageEntry row) => row != null && row.usesDragon && row.act >= 3 && row.kind == QuestStageKind.Attack;

        /// <summary>The phase's numbers as it begins (QuestDragon.BossPhaseBegins): a restart puts them back.</summary>
        public void SnapshotBossPhase()
        {
            bossFirstTry = Stats.firstTry;
            bossHelped = Stats.helped;
            bossSkipped = Stats.skipped;
        }

        /// <summary>
        /// The ward broke and the knockback is over (QuestDragon): the current boss phase starts again from its first step.
        /// Only in the phase's Window; the dragon then plans its first attack.
        /// </summary>
        public void RestartBossPhase()
        {
            QuestStageEntry row = Row;
            if (Phase != QuestPhase.Window || !IsBossPhase(row)) return;
            stepEndedHelp = HelpNow;
            Stats.firstTry = bossFirstTry;
            Stats.helped = bossHelped;
            Stats.skipped = bossSkipped;
            StepIndex = 0;
            StepMisses = 0;
            StuckSeconds = 0f;          // the time ladder starts again: the carried-forward level is where the phase starts
            keptPending = false;
            missThisAttack = false;
            fizzlePending = false;
            StartStep(row, true);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] {0} starts again from step 1 of {1}: the ward broke (help {2})", Stage, StepCount, stepStartHelp));
            events.RaiseStepChanged(Stage, 0, StepCount);
        }

        /// <summary>
        /// Skip's Window case for a boss phase: the whole phase ends (true: handled). The steps after the live one are
        /// counted as skipped here; the last goes through AnswerStep with the skip's bookkeeping (skipped, not solved).
        /// </summary>
        private bool BossSkipPhase(string line)
        {
            QuestStageEntry row = Row;
            if (!IsBossPhase(row) || Phase != QuestPhase.Window) return false;
            int last = StepCount - 1;
            QuestSpellEntry entry = events.spells.ForStep(Stage, last);
            if (entry == null) return false;
            Debug.Log(line);
            keptPending = false;
            int left = StepCount - StepIndex;
            if (left > 1)
            {
                for (int i = 1; i < left; i++) Stats.StepSkipped(Time.unscaledTime);
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] skip: the whole of {0} ({1} step(s) left)", Stage, left));
            }
            StepIndex = last;
            skipping = true;
            try { AnswerStep(NewCast(entry, entry.gesture, 1f, new Vector2(0.5f, 0.5f), ""), true, "", false); }
            finally { skipping = false; }
            return true;
        }
    }
}
