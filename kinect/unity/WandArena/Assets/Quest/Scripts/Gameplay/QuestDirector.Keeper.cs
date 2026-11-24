using System.Globalization;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The Keeper's holds in the quest (phase 3): the game waits for him, so nothing is rushed. Each hold plays one of
    /// his lines (QuestNarrator) and goes on only after NarratorDone; the operator's Enter skips the line (and with it
    /// the wait):
    ///  - the sanctum's vision (Ending, medium and full): k07 begins with the vision; the far wall opens and Act II
    ///    starts (EndEnding) only once the walk's time has come and k07 is over (QuestDirector.Flow.cs)
    ///  - the yard: when the camera arrives at the yard's station (the first stage there, DragonFire), the phase is
    ///    Listening and k08 plays; the stage (the dragon's arrival) begins only after it
    ///  - the cave: on arriving for FinalCrystal, Listening with k09; the final crystal goes live after it
    ///  - the dawn (Outro): k10 begins with the push-in; Victory and RunFinished come once outroSeconds are up and k10 is
    ///    over (QuestDirector.Flow.cs)
    /// Short has none of these (no vision, no yard, no cave, no dawn), so its log is today's. Without a narrator (none
    /// in the scene) or with -quest-no-narrator (every line skipped at once) nothing waits. The Keeper's speaking time
    /// is left out of the run's time budget (it only logs, 2.9).
    /// </summary>
    public partial class QuestDirector
    {
        /// <summary>Listening: the line the next stage waits for ("" otherwise).</summary>
        public string ListeningFor { get; private set; } = "";

        /// <summary>Listening: the stage that begins after the line.</summary>
        public QuestStage ListeningStage { get; private set; } = QuestStage.Victory;

        private bool yardSaid, caveSaid;
        private float keeperSeconds;       // the run's time the Keeper spoke (left out of the budget)

        /// <summary>
        /// The Keeper's line that holds an arrival, as a plain function: k09 before the final crystal, k08 on the first
        /// arrival at the yard's station; null when the stage begins at once.
        /// </summary>
        public static string ArrivalLine(QuestStage next, int nextStation, int yardStation, bool yardSaid, bool caveSaid)
        {
            if (next == QuestStage.FinalCrystal && !caveSaid) return QuestKeeperLines.FinalCrystal;
            if (yardStation >= 0 && nextStation == yardStation && !yardSaid) return QuestKeeperLines.Yard;
            return null;
        }

        /// <summary>True while the Keeper speaks this line (false without a narrator: nothing waits).</summary>
        private bool KeeperSaying(string key) => narrator != null && narrator.Saying(key);

        private void KeeperSay(string key)
        {
            if (narrator != null) narrator.Say(key);
        }

        private void KeeperSkip(string key)
        {
            if (narrator != null) narrator.Skip(key);
        }

        /// <summary>Every frame (Update): counts the Keeper's speaking time once the run has begun.</summary>
        private void KeeperTick()
        {
            if (narrator != null && narrator.Speaking && RunIndex >= 0) keeperSeconds += Time.unscaledDeltaTime;
        }

        /// <summary>
        /// Arrive (and a jump's arrival): the Keeper speaks before the next stage begins (true: the phase is Listening and
        /// the stage begins in UpdateListening once he is done; a cast kept from the walk's end is dropped). False: begin
        /// it now.
        /// </summary>
        private bool KeeperHoldsArrival(QuestStage next, QuestStageEntry nextRow)
        {
            if (narrator == null || nextRow == null) return false;
            string key = ArrivalLine(next, nextRow.station, StationOf(QuestStage.DragonFire), yardSaid, caveSaid);
            if (key == null) return false;
            if (key == QuestKeeperLines.Yard) yardSaid = true;
            if (key == QuestKeeperLines.FinalCrystal) caveSaid = true;
            narrator.Say(key);
            if (!narrator.Saying(key)) return false;       // -quest-no-narrator: said and skipped at once
            ListeningFor = key;
            ListeningStage = next;
            if (aim != null) aim.SetTarget(null);
            if (earlyPending)
            {
                // A cast from the walk's last moments is not kept through the hold: it would answer the stage seconds
                // later with the player standing still. The player casts again once the Keeper is done.
                earlyPending = false;
                Debug.Log("[Narrator] the " + earlyGesture + " cast before " + key + " is dropped (the Keeper speaks first)");
            }
            Enter(QuestPhase.Listening);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Narrator] hold: {0} begins after {1} ({2:0.0} s)", next, key, narrator.SecondsLeft));
            return true;
        }

        /// <summary>Listening: the stage begins once the Keeper's line is over (or skipped with Enter).</summary>
        private void UpdateListening(float now)
        {
            if (KeeperSaying(ListeningFor)) return;
            QuestStage next = ListeningStage;
            ListeningFor = "";
            ListeningStage = QuestStage.Victory;
            RunIndex++;
            BeginStage(next);
        }

        /// <summary>Enter while Listening: the line is skipped; the stage begins in the next frame.</summary>
        private void KeeperSkipListening()
        {
            Debug.Log("[Narrator] Enter: " + ListeningFor + " skipped, " + ListeningStage + " begins (operator)");
            if (narrator != null) narrator.Skip();
        }
    }
}
