using UnityEngine;

namespace WandQuest
{
    /// <summary>The title's views of the level tour (QuestLevelTour.Title.cs): the castle from outside, from the title's pose and along the dive.</summary>
    public partial class QuestTourShot
    {
        [Header("The title screen (QuestLevelTour.Title.cs)")]
        [Tooltip("The castle seen from outside, with the title's light and air (QuestCastleExterior), as while the title runs.")]
        public bool title;
        [Tooltip("With title: the prologue's beat to show (1..5; 0 = none) and how many seconds into it.")]
        public int prologueBeat;
        public float prologueSeconds;
    }

    public partial class QuestLevelTour
    {
        [Header("The title screen (set by the level's scene builder)")]
        [Tooltip("Shows the castle's exterior and the title's light for the title's views, hides it for every other.")]
        public QuestCastleExterior castle;

        partial void ApplyTitle(QuestTourShot shot)
        {
            if (castle == null) return;
            if (shot.title)
            {
                castle.Show(true);
                castle.ShowPrologueForTour(shot.prologueBeat, shot.prologueSeconds);
            }
            else castle.HideForTour();
        }
    }
}
