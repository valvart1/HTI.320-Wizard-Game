using System.Globalization;
using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// Makes the arena's -arena-quit-after hold for the whole program. ArenaDiagnostics counts it from the start of
    /// its scene, but the quest reloads its scene on every restart (R, the end of the victory, nobody there), so a
    /// looping or restarted run would never quit. This object lives across scene loads and quits on the time since
    /// the program started. It only exists when -arena-quit-after is given (automated runs).
    /// </summary>
    public class QuestQuitAfter : MonoBehaviour
    {
        // A little later than ArenaDiagnostics, which logs its SUMMARY and quits first in a run without restarts.
        private const float Grace = 1f;

        private static QuestQuitAfter instance;
        private bool quitting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (instance != null || ArenaCommandLine.QuitAfter <= 0f) return;
            var go = new GameObject(nameof(QuestQuitAfter));
            DontDestroyOnLoad(go);
            instance = go.AddComponent<QuestQuitAfter>();
        }

        private void Update()
        {
            if (quitting || Time.realtimeSinceStartup < ArenaCommandLine.QuitAfter + Grace) return;
            quitting = true;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] -arena-quit-after {0:0} s reached: quitting", ArenaCommandLine.QuitAfter));
            Application.Quit();     // ArenaDiagnostics logs its SUMMARY on the way out
        }
    }
}
