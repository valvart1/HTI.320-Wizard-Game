using KinectWand;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The quest's keys for whoever runs the demo:
    ///   Enter  (Return or the numpad's Enter) the operator's emergency key: skip to the next sequence, as if the
    ///          right spell had hit (QuestDirector.Skip, logs "[Quest] skip &lt;stage&gt; &lt;phase&gt; (operator)"); at the
    ///          code door it opens the door, in an attack it answers the live attack, a carry snaps into place.
    ///          Nothing else ever completes a step for the player (THE PLAYER DOES IT, 21 Nov 2026). At the title
    ///          screen Enter starts the quest at once, player or not, and during the prologue skips to the dive
    ///          (QuestDirector.Title.cs); while the Keeper speaks at a hold it skips his line (QuestNarrator)
    ///   N      the same as Enter (an alias for the test tools)
    ///   R      restart the quest now (to the title; with the length F3 picked)
    ///   F3     testing: the length of the next run, short, medium, full in turn (shown for 2 s; R starts that run at
    ///          once). The class demo plays full, the default (22 Nov 2026); the box's keypad no longer picks lengths
    ///   M      mute or unmute the music, the title's and the quest's (QuestTitleAudio.MusicMuted; kept over restarts)
    ///   C      the wand attunement (QuestAttuneFlow): on the title, before it starts, it begins at once (the backup of
    ///          the bottom-left option); while it runs C stops it. Enter is then its "next"
    ///   0-9    (top row or numpad) and Backspace: at the code door (from the code showing until the door opens)
    ///          they type the code (QuestKeypad.Keyboard, in every keypad mode; Backspace clears like the box's '*');
    ///          there the digits are the code's, not fake mode's spells (the director ignores fake mode's casts)
    /// F2 (quest / practice arena) is QuestSceneSwitch. F1 (KinectWand's debug view), H, [ ] and hold-Esc-to-quit
    /// come from the arena's ArenaHotkeys, which the scene also has; F1 also shows the presenter's panel
    /// (QuestPresenterOverlay). Elsewhere keys 1-4 and 0 are WandInput's fake spells. The box's keypad has ## (restart,
    /// QuestKeypad); it no longer skips or picks lengths (A / B / C are ignored).
    /// Read like ArenaHotkeys does, with the old Input Manager (the project has both input systems enabled).
    /// With -quest-ignore-bridge it also moves the receiver to a private port at start, so fake mode works while
    /// WandBridge runs (a tester does not have to stop the bridge).
    /// </summary>
    public class QuestKeys : MonoBehaviour
    {
        public QuestDirector director;
        [Tooltip("The code door's keypad (the keyboard types into it). Empty: the director's.")]
        public QuestKeypad keypad;

        private void Start()
        {
            if (!QuestCommandLine.IgnoreBridge || QuestCommandLine.Autopilot) return;   // the autopilot has its own port
            WandInput wand = WandInput.Instance;
            if (wand == null || wand.Receiver == null) return;
            int port = QuestAutopilot.FreePort();
            wand.Receiver.Port = port;
            Debug.Log("[Quest] ignoring WandBridge: listening on UDP " + port + ", fake input");
        }

        /// <summary>The attunement's key: C (start it on the title, stop it while it runs). A plain function.</summary>
        public static bool IsAttuneKey(KeyCode key) => key == KeyCode.C;

        /// <summary>The operator's skip keys: Return, the numpad's Enter, and N (its alias). A plain function.</summary>
        public static bool IsSkipKey(KeyCode key) => key == KeyCode.Return || key == KeyCode.KeypadEnter || key == KeyCode.N;

        /// <summary>What a key types at the code door: '0'-'9' (top row or numpad), '\b' for Backspace, else '\0'. A plain function.</summary>
        public static char CodeChar(KeyCode key)
        {
            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9) return (char)('0' + (key - KeyCode.Alpha0));
            if (key >= KeyCode.Keypad0 && key <= KeyCode.Keypad9) return (char)('0' + (key - KeyCode.Keypad0));
            return key == KeyCode.Backspace ? '\b' : '\0';
        }

        private static readonly KeyCode[] CodeKeys =
        {
            KeyCode.Alpha0, KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9,
            KeyCode.Keypad0, KeyCode.Keypad1, KeyCode.Keypad2, KeyCode.Keypad3, KeyCode.Keypad4, KeyCode.Keypad5, KeyCode.Keypad6, KeyCode.Keypad7, KeyCode.Keypad8, KeyCode.Keypad9,
            KeyCode.Backspace,
        };

#if ENABLE_LEGACY_INPUT_MANAGER
        private void Update()
        {
            if (director == null) return;
            if (keypad == null) keypad = director.keypad;
            // The code first: at the code door the digits and Backspace are the code's.
            if (keypad != null && keypad.Active)
                foreach (KeyCode key in CodeKeys)
                    if (Input.GetKeyDown(key)) keypad.Keyboard(CodeChar(key));
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.N)) director.Skip();
            if (Input.GetKeyDown(KeyCode.R)) director.Restart("key R");
            if (Input.GetKeyDown(KeyCode.F3)) QuestRun.CycleNext();
            if (Input.GetKeyDown(KeyCode.M)) QuestTitleAudio.ToggleMusic();
            if (Input.GetKeyDown(KeyCode.C)) director.AttuneKey();     // the wand attunement (QuestDirector.Title.cs)
        }
#endif
    }
}
