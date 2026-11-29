using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using System.Text;
#endif

namespace WandQuest
{
    /// <summary>
    /// F2 switches between the quest (build index 0) and the arena, the practice room (build index 1). Created
    /// once when the game starts and kept across scene loads, so the arena scene needs no script of its own for
    /// it. The player's scene list is ArenaBuild.PlayerScenes: the quest first, then the arena.
    /// </summary>
    public class QuestSceneSwitch : MonoBehaviour
    {
        private const int QuestIndex = 0, ArenaIndex = 1;

        private static QuestSceneSwitch instance;
        private bool warned;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;      // "Enter Play Mode Options" without a domain reload keep statics alive
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (instance != null) return;
            var go = new GameObject(nameof(QuestSceneSwitch));
            DontDestroyOnLoad(go);
            instance = go.AddComponent<QuestSceneSwitch>();
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F2)) Switch();
        }
#endif

        /// <summary>Loads the other scene: the arena from the quest, the quest from anywhere else.</summary>
        public void Switch()
        {
            if (SceneManager.sceneCountInBuildSettings <= ArenaIndex)
            {
                if (!warned) Debug.LogWarning("[Quest] F2: the build has only one scene, nothing to switch to.");
                warned = true;
                return;
            }
            int next = SceneManager.GetActiveScene().buildIndex == QuestIndex ? ArenaIndex : QuestIndex;
            Debug.Log("[Quest] F2: loading " + (next == QuestIndex ? "the quest" : "the practice arena"));
            Time.timeScale = 1f;      // in case a hit-stop was running
            SceneManager.LoadScene(next);
        }
    }

    /// <summary>
    /// The game's name on the window (its title bar, the taskbar, Alt+Tab) in the Windows player: "The Spell of the
    /// Crystals" (29 Nov 2026). Unity names the window after the productName, "Wand Arena", which stays: it names the
    /// folder of Player.log that the tools read (LocalLow\KinectWand\Wand Arena), and the exe stays WandArena.exe. So
    /// only the shown title changes: at the start and after every scene load (F2), on the process's Unity window.
    /// Elsewhere (the editor, the Mac player) it does nothing. Logged once as "[QuestWindow] ..." (not a [Quest] line:
    /// the tools compare those).
    /// </summary>
    public static class QuestWindowTitle
    {
        public const string Title = "The Spell of the Crystals";

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private delegate bool EnumWindowsProc(IntPtr window, IntPtr data);

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr data);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr window, StringBuilder name, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetWindowTextW(IntPtr window, string text);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();

        private static IntPtr found;
        private static uint processId;
        private static bool logged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Start()
        {
            Apply();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Apply();

        [AOT.MonoPInvokeCallback(typeof(EnumWindowsProc))]
        private static bool Visit(IntPtr window, IntPtr data)
        {
            GetWindowThreadProcessId(window, out uint owner);
            if (owner != processId) return true;
            var name = new StringBuilder(64);
            GetClassNameW(window, name, name.Capacity);
            if (name.ToString() != "UnityWndClass") return true;
            found = window;
            return false;
        }

        private static void Apply()
        {
            try
            {
                found = IntPtr.Zero;
                processId = GetCurrentProcessId();
                EnumWindows(Visit, IntPtr.Zero);
                bool ok = found != IntPtr.Zero && SetWindowTextW(found, Title);
                if (!logged) Debug.Log(ok ? "[QuestWindow] the window's title: " + Title : "[QuestWindow] the window's title was not set (no Unity window found)");
                logged = true;
            }
            catch (Exception e)
            {
                if (!logged) Debug.LogWarning("[QuestWindow] the window's title was not set: " + e.Message);
                logged = true;
            }
        }
#endif
    }
}
