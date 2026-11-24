using System.Collections.Generic;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The numbers of one run, for the end screen and the "[Quest] result ..." line (QUEST-SPEC-ACTS-2-3.md 7.1).
    /// A plain class the director owns and feeds (it knows what a cast meant); the self test checks it.
    ///  - steps: every step of the stages this run plays (the code is not a spell and not counted)
    ///  - asked: the end screen's denominator, the steps the player was asked to cast: every step (a step the
    ///    operator skipped stays in: "First-try spells 9 of 12", and the end screen says "Skipped 1" beside it)
    ///  - firstTry: steps solved by the first cast judged on them, with no attack of that step unanswered before it.
    ///    A near miss that counted is a first try
    ///  - helped: steps the player solved with help (a near miss that AimAnywhere or the row let count)
    ///  - autoSolved: always 0 since THE PLAYER DOES IT (21 Nov 2026): nothing solves itself (the result line keeps
    ///    the key, the contract's)
    ///  - skipped: steps the operator skipped (Enter, or N): not solved, not first tries, not helped
    ///  - wardHits: as the end screen shows them, at most wardHitsShownPerStage per stage; wardStrikes: every one
    ///  - time: from the first cast of the run to the last success
    /// </summary>
    public sealed class QuestRunStats
    {
        public QuestLength length;
        public int steps, firstTry, helped, skipped;
        public int notRecognized, wrongSpell, offTarget, unanswered;
        public int wardStrikes;
        public string code = "none";
        public int wrongCodes;
        public string keypad = "none";
        public string shield = "";
        public string budget = "ok";
        public float firstCastAt = -1f, lastSuccessAt = -1f;
        /// <summary>When the run's first stage began (the run's time counts from it when no cast was made: every step skipped).</summary>
        public float firstStageAt = -1f;

        private readonly Dictionary<QuestStage, int> wardByStage = new Dictionary<QuestStage, int>();

        /// <summary>The end screen's denominator: every step (the operator's skips included, 7.1 under THE PLAYER DOES IT).</summary>
        public int Asked => Mathf.Max(0, steps);

        /// <summary>Every miss of the run (the budget's log, 2.9): fizzles that were misses, and unanswered attacks.</summary>
        public int Misses => notRecognized + wrongSpell + offTarget + unanswered;

        /// <summary>The ward hits the end screen counts: at most 'perStage' in each stage.</summary>
        public int WardHitsShown(int perStage)
        {
            int n = 0;
            foreach (int hits in wardByStage.Values) n += Mathf.Min(hits, Mathf.Max(0, perStage));
            return n;
        }

        /// <summary>A cast began or its result came (the run's time starts at the first).</summary>
        public void Cast(float now)
        {
            if (firstCastAt < 0f) firstCastAt = now;
        }

        /// <summary>A fizzle that counted as a miss on its step.</summary>
        public void Miss(QuestFizzle why)
        {
            switch (why)
            {
                case QuestFizzle.NotRecognized: notRecognized++; break;
                case QuestFizzle.WrongSpell: wrongSpell++; break;
                case QuestFizzle.OffTarget: offTarget++; break;
            }
        }

        /// <summary>A stage begins (the first one starts the clock for a run without any cast).</summary>
        public void StageBegan(float now)
        {
            if (firstStageAt < 0f) firstStageAt = now;
        }

        /// <summary>An attack that ended unanswered (one miss, at most one per attack).</summary>
        public void Unanswered() => unanswered++;

        /// <summary>The player solved a step: by its first judged cast or not, with help (a near miss that counted) or not.</summary>
        public void StepSolved(float now, bool first, bool withHelp)
        {
            lastSuccessAt = now;
            if (first) firstTry++;
            if (withHelp) helped++;
        }

        /// <summary>The operator skipped a step (Enter, N): it counts as skipped (it stays in asked); the run goes on from it.</summary>
        public void StepSkipped(float now)
        {
            lastSuccessAt = now;
            skipped++;
        }

        /// <summary>Fire or a blow reached the ward in a stage.</summary>
        public void WardHit(QuestStage stage)
        {
            wardStrikes++;
            wardByStage[stage] = (wardByStage.TryGetValue(stage, out int n) ? n : 0) + 1;
        }

        /// <summary>The run's result (QuestRunResult) for RunFinished.</summary>
        public QuestRunResult Result(int wardHitsShownPerStage, bool arduinoConnected)
        {
            float from = firstCastAt >= 0f ? firstCastAt : firstStageAt;      // no cast at all (all skipped): from the first stage
            float time = from >= 0f && lastSuccessAt >= from ? lastSuccessAt - from : 0f;
            return new QuestRunResult
            {
                length = length, time = time, steps = steps, asked = Asked, firstTry = firstTry, helped = helped, autoSolved = 0,
                skipped = skipped, wardHits = WardHitsShown(wardHitsShownPerStage), wardStrikes = wardStrikes, notRecognized = notRecognized,
                wrongSpell = wrongSpell, offTarget = offTarget, code = code, wrongCodes = wrongCodes, keypad = keypad, shield = shield,
                budget = budget, arduino = arduinoConnected ? "connected" : "none",
            };
        }

        /// <summary>"4:54": minutes and seconds (the end screen).</summary>
        public static string Clock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.RoundToInt(seconds));
            return (s / 60).ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
