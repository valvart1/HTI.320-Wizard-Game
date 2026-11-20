using UnityEngine;
using UnityEngine.SceneManagement;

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
}
