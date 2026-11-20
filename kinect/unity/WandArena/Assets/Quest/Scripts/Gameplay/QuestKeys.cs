using KinectWand;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The quest's keys for whoever runs the demo:
    ///   R   restart the quest now
    ///   N   skip the current obstacle, as if the right spell had hit (logs "[Quest] skip ...")
    /// F2 (quest / practice arena) is QuestSceneSwitch. F1, H, [ ] and hold-Esc-to-quit come from the arena's
    /// ArenaHotkeys, which the scene also has. Keys 1-4 and 0 are WandInput's fake spells.
    /// Read like ArenaHotkeys does, with the old Input Manager (the project has both input systems enabled).
    /// With -quest-ignore-bridge it also moves the receiver to a private port at start, so fake mode works while
    /// WandBridge runs (a tester does not have to stop the bridge).
    /// </summary>
    public class QuestKeys : MonoBehaviour
    {
        public QuestDirector director;

        private void Start()
        {
            if (!QuestCommandLine.IgnoreBridge || QuestCommandLine.Autopilot) return;   // the autopilot has its own port
            WandInput wand = WandInput.Instance;
            if (wand == null || wand.Receiver == null) return;
            int port = QuestAutopilot.FreePort();
            wand.Receiver.Port = port;
            Debug.Log("[Quest] ignoring WandBridge: listening on UDP " + port + ", fake input");
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        private void Update()
        {
            if (director == null) return;
            if (Input.GetKeyDown(KeyCode.R)) director.Restart("key R");
            if (Input.GetKeyDown(KeyCode.N)) director.Skip();
        }
#endif
    }
}
