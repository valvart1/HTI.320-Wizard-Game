using System.Globalization;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// What one run of the quest is, kept across the scene reload that a restart is (static): its length, and the
    /// length the next run will have. Set from -quest-length at start; F3 and the keypad's A / B / C change the
    /// next run's length (QUEST-SPEC-ACTS-2-3.md 7.3), and the director makes it the run's length when it starts
    /// (BeginRun). The run's numbers are QuestRunStats'.
    /// </summary>
    public static class QuestRun
    {
        /// <summary>The length of this run.</summary>
        public static QuestLength Length = QuestCommandLine.Length;

        /// <summary>The length the next run gets (F3, the keypad's A / B / C); this run's until someone changes it.</summary>
        public static QuestLength Next = QuestCommandLine.Length;

        /// <summary>When the next length was last chosen (unscaled time; the HUD shows the choice for 2 s).</summary>
        public static float NextChosenAt = float.NegativeInfinity;

        /// <summary>The director calls this when a run starts: the chosen next length becomes the run's.</summary>
        public static void BeginRun()
        {
            Length = Next;
        }

        /// <summary>F3: the next length in the cycle short, medium, full.</summary>
        public static QuestLength CycleNext()
        {
            return ChooseNext(Cycle(Next), "F3");
        }

        /// <summary>The length after this one in the cycle (a plain function).</summary>
        public static QuestLength Cycle(QuestLength length)
        {
            return length == QuestLength.Short ? QuestLength.Medium : length == QuestLength.Medium ? QuestLength.Full : QuestLength.Short;
        }

        /// <summary>Picks the next run's length ('by' says who: F3, keypad A ...) and logs it.</summary>
        public static QuestLength ChooseNext(QuestLength length, string by)
        {
            Next = length;
            NextChosenAt = Time.unscaledTime;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] length {0} for the next run ({1}; R starts it now)", Name(length), by));
            return length;
        }

        /// <summary>short, medium or full.</summary>
        public static string Name(QuestLength length) => length.ToString().ToLowerInvariant();
    }
}
