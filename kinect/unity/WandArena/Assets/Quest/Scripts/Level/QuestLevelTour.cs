using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>One view of the tour: where the camera stands and which state the temple is in.</summary>
    [Serializable]
    public class QuestTourShot
    {
        public string name = "shot";
        public Vector3 position;
        [Tooltip("Degrees the camera looks down (negative = up).")]
        public float pitch;
        [Tooltip("Degrees the camera is turned to the right (0 = along the way through the temple).")]
        public float yaw;
        [Tooltip("The lantern burns (flames, warm lights, the lit ambient light).")]
        public bool lit = true;
        [Tooltip("The crystal is restored (its lights and glows, the restored ambient light).")]
        public bool restored;
        [Tooltip("The plank lies in the bridge slot instead of beside the gap.")]
        public bool plankPlaced;
        [Tooltip("The barrier is gone.")]
        public bool barrierGone;
        [Tooltip("The last room that is switched on, as the gameplay does it (QuestLevel.ShowRoomsUpTo).")]
        public int lastRoom = 3;
    }

    /// <summary>
    /// A developer's look at the temple without the game: start the player with
    ///   -quest-level-tour [seconds per view]
    /// and the camera visits every station in each lighting state (dark hall, lantern lit, crystal restored),
    /// saves a picture of each view to &lt;persistentDataPath&gt;/level-tour and logs the frame rate there
    /// ("[QuestLevelTour] 03-chasm fps=58.1"), then quits. With -quest-level-tour-stay it does not quit and
    /// the views change with the left and right arrow keys.
    ///   -quest-level-tour-only chasm,barrier   only the views whose name contains one of these words
    ///   -quest-level-tour-dir mine             save to &lt;persistentDataPath&gt;/level-tour-mine instead
    ///                                          (so two people's tours do not overwrite each other)
    /// The dark hall can only be shown first: once the flames burn, nothing puts them out again.
    /// Without the switch this script switches itself off at once and costs nothing. During a tour it
    /// switches the game's own objects off (director, effects) after the start fade, so nothing else moves
    /// the camera or the lights; add -arena-no-hud to hide the game's HUD as well.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class QuestLevelTour : MonoBehaviour
    {
        [Header("Scene references (set by the level's scene builder)")]
        public Transform cameraRig;
        public QuestLevel level;
        [Tooltip("Switched off during a tour: the gameplay and effects roots.")]
        public GameObject[] gameObjects = new GameObject[0];

        [Header("The views")]
        public QuestTourShot[] shots = new QuestTourShot[0];
        public float secondsPerShot = 4f;

        private bool stay;
        private string[] only = new string[0];  // -quest-level-tour-only: parts of view names
        private string folderSuffix = "";       // -quest-level-tour-dir
        private float[] lightIntensity;         // the restored lights' saved (full) intensities
        private Vector3 plankHomePosition;
        private Quaternion plankHomeRotation;

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            bool tour = false;
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i].ToLowerInvariant();
                if (arg == "-quest-level-tour-stay") tour = stay = true;
                if (arg == "-quest-level-tour-only" && i + 1 < args.Length) only = args[i + 1].ToLowerInvariant().Split(',');
                if (arg == "-quest-level-tour-dir" && i + 1 < args.Length) folderSuffix = "-" + args[i + 1];
                if (arg != "-quest-level-tour") continue;
                tour = true;
                if (i + 1 < args.Length && float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds))
                    secondsPerShot = Mathf.Max(1f, seconds);
            }
            if (!tour || cameraRig == null || level == null)
            {
                enabled = false;
                return;
            }
            // This runs before the effects wake up (execution order) and switch the restored lights off:
            // remember them as the level saved them.
            lightIntensity = new float[level.restoredLights.Length];
            for (int i = 0; i < lightIntensity.Length; i++) lightIntensity[i] = level.restoredLights[i].intensity;
            plankHomePosition = level.plank.transform.position;
            plankHomeRotation = level.plank.transform.rotation;
            // The pictures are always 1280 x 720, the size the game is tuned for.
            if (Screen.width != 1280 || Screen.height != 720) Screen.SetResolution(1280, 720, Screen.fullScreenMode);
        }

        private IEnumerator Start()
        {
            string folder = Path.Combine(Application.persistentDataPath, "level-tour" + folderSuffix);
            Directory.CreateDirectory(folder);
            // The start fade first: the arena's bootstrap warms every effect up behind it and needs them all.
            yield return new WaitForSecondsRealtime(3f);
            foreach (GameObject game in gameObjects)
                if (game != null) game.SetActive(false);
            if (RoomReactions.Instance != null) RoomReactions.Instance.SetPresent(true);

            int index = 0;
            while (index < shots.Length)
            {
                QuestTourShot shot = shots[index];
                if (!stay && !Wanted(shot)) { index++; continue; }
                Apply(shot);
                // Let the flames and lights settle, then count frames for the rest of the view.
                yield return new WaitForSecondsRealtime(secondsPerShot * 0.4f);
                int frames = Time.frameCount;
                float time = Time.realtimeSinceStartup;
                yield return new WaitForSecondsRealtime(secondsPerShot * 0.6f);
                float fps = (Time.frameCount - frames) / Mathf.Max(Time.realtimeSinceStartup - time, 1e-3f);

                // The finished frame, read back from the screen (the project has no screen capture module).
                yield return new WaitForEndOfFrame();
                var picture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                picture.ReadPixels(new Rect(0f, 0f, Screen.width, Screen.height), 0, 0);
                picture.Apply(false);
                string file = Path.Combine(folder, (index + 1).ToString("00", CultureInfo.InvariantCulture) + "-" + shot.name + ".jpg");
                File.WriteAllBytes(file, picture.EncodeToJPG(88));
                Destroy(picture);
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[QuestLevelTour] {0:00}-{1} fps={2:0.0}", index + 1, shot.name, fps));

                if (!stay) { index++; continue; }
                // Stay mode: wait for an arrow key.
                int step = 0;
                while (step == 0)
                {
#if ENABLE_LEGACY_INPUT_MANAGER
                    if (Input.GetKeyDown(KeyCode.RightArrow)) step = 1;
                    if (Input.GetKeyDown(KeyCode.LeftArrow)) step = -1;
#endif
                    yield return null;
                }
                index = (index + step + shots.Length) % shots.Length;
            }
            Debug.Log("[QuestLevelTour] DONE " + folder);
            Application.Quit();
        }

        /// <summary>Without -quest-level-tour-only every view is wanted. The dark hall cannot be shown after a lit view.</summary>
        private bool Wanted(QuestTourShot shot)
        {
            if (only.Length == 0) return true;
            foreach (string part in only)
                if (part.Length > 0 && shot.name.ToLowerInvariant().Contains(part)) return true;
            return false;
        }

        /// <summary>Puts the camera and the temple into the state of one view.</summary>
        private void Apply(QuestTourShot shot)
        {
            cameraRig.SetPositionAndRotation(shot.position, Quaternion.Euler(shot.pitch, shot.yaw, 0f));
            level.ShowRoomsUpTo(shot.lastRoom);
            level.ApplyLighting(shot.lit ? 1f : 0f, shot.restored ? 1f : 0f);
            if (shot.lit && RoomReactions.Instance != null) RoomReactions.Instance.IgniteAll();

            for (int i = 0; i < level.restoredLights.Length; i++)
            {
                // The effects switch these lamps off altogether while they are dark, so switch them on again as well.
                level.restoredLights[i].intensity = shot.restored ? lightIntensity[i] : 0f;
                level.restoredLights[i].enabled = shot.restored;
            }
            foreach (Renderer glow in level.restoredGlows) glow.enabled = shot.restored;
            foreach (Renderer wall in level.barrier.visuals) wall.enabled = !shot.barrierGone;
            if (shot.plankPlaced) level.plank.transform.SetPositionAndRotation(level.plankSlot.position, level.plankSlot.rotation);
            else level.plank.transform.SetPositionAndRotation(plankHomePosition, plankHomeRotation);
        }
    }
}
