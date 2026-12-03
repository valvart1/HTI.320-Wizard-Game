using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// Act III's part of the colour grades (QUEST-SPEC-ACTS-2-3.md 5.6, 8.3): the dawn's grade (QuestLightWhen.Dawn)
    /// follows the cave's DawnLight as FX's QuestDawnFx raises it, the way the restored grade follows the first
    /// crystal's lamp.
    /// </summary>
    public partial class QuestLightGrade
    {
        [Header("Act III: the dawn (QuestLightWhen.Dawn)")]
        [Tooltip("The cave's DawnLight (QuestLevel.finalLights[0]); the effects raise it from 0 at the dawn.")]
        public Light dawnLight;
        [Tooltip("Its intensity when the dawn has fully come.")]
        public float dawnLightFull = 1f;

        /// <summary>0..1: how far the dawn has come (0 while the cave is switched off or the light is dark).</summary>
        private float DawnState()
        {
            if (dawnLight == null || !dawnLight.isActiveAndEnabled || dawnLightFull <= 0f) return 0f;
            return Mathf.Clamp01(dawnLight.intensity / dawnLightFull);
        }
    }
}
