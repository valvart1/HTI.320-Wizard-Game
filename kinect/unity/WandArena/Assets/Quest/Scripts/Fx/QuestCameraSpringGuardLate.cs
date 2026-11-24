using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// QuestCameraSpringGuard's last hook: after WandRig (70) has stepped the wand's recoil it puts the right velocity
    /// back. Added with the guard (QuestCameraSpringGuard.Install); does nothing on its own.
    /// </summary>
    [DefaultExecutionOrder(75)]     // after WandRig (70), before WandTip (80)
    public class QuestCameraSpringGuardLate : MonoBehaviour
    {
        internal QuestCameraSpringGuard guard;

        private void LateUpdate()
        {
            if (guard != null) guard.AfterWand();
        }
    }
}
