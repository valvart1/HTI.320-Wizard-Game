using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The yard's shadows in the warm-up (medium and full). In the yard the moon casts its shadows to 45 m in 2
    /// cascades (QuestLighting at RoomsSwapped(2)), which needs other shader variants than Act I's single cascade:
    /// drawn for the first time on the stair's landing they would cost a stutter there. The arena's warm-up draws
    /// every sample for 4 frames behind the start's black; this switches the pipeline to the yard's cascades and the
    /// moon to the yard's shadows for the last two of them, so both sets of variants are ready, and puts everything
    /// back at PrewarmEnd (before the picture fades in).
    /// </summary>
    public class QuestYardPrewarm : MonoBehaviour, IPrewarm
    {
        public QuestLevel level;
        [Tooltip("Only when this is active at the warm-up (the corridor's breach: medium and full).")]
        public GameObject onlyIfActive;
        public float yardShadowDistance = 45f;
        public int yardShadowCascades = 2;

        private bool warming, switched;
        private int frames;
        private UniversalRenderPipelineAsset urp;
        private float savedDistance;
        private int savedCascades;
        private LightShadows savedShadows;

        public void PrewarmBegin()
        {
            warming = onlyIfActive == null || onlyIfActive.activeInHierarchy;
            frames = 0;
            switched = false;
        }

        public void PrewarmEnd()
        {
            if (switched) Restore();
            warming = false;
        }

        private void Update()
        {
            if (!warming || switched) return;
            if (++frames < 2) return;
            urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) { warming = false; return; }
            switched = true;
            savedDistance = urp.shadowDistance;
            savedCascades = urp.shadowCascadeCount;
            urp.shadowDistance = yardShadowDistance;
            urp.shadowCascadeCount = yardShadowCascades;
            if (level != null && level.moon != null)
            {
                savedShadows = level.moon.shadows;
                if (level.moonYard.IsSet) level.moon.shadows = level.moonYard.shadows;
            }
        }

        private void Restore()
        {
            switched = false;
            if (urp != null)
            {
                urp.shadowDistance = savedDistance;
                urp.shadowCascadeCount = savedCascades;
            }
            if (level != null && level.moon != null) level.moon.shadows = savedShadows;
        }

        private void OnDestroy()
        {
            if (switched) Restore();
        }
    }
}
