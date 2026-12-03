using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// QuestCameraSpringGuard's hook between the arena's two spring owners: after CameraFeedback (50) has stepped the
    /// view's springs it puts their right velocity back, and before WandRig (70) it prepares the wand's recoil.
    /// Added with the guard (QuestCameraSpringGuard.Install); does nothing on its own.
    /// </summary>
    [DefaultExecutionOrder(55)]     // after CameraFeedback (50), before CardPool (60) and WandRig (70)
    public class QuestCameraSpringGuardMid : MonoBehaviour
    {
        internal QuestCameraSpringGuard guard;

        private void LateUpdate()
        {
            if (guard == null) return;
            guard.AfterShake();
            guard.BeforeWand();
        }
    }
}
