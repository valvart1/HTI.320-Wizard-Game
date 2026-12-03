using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WandArena;

namespace WandQuest
{
    /// <summary>One view of the tour: where the camera stands and which state the temple is in.</summary>
    [Serializable]
    public partial class QuestTourShot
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

        [Header("The dragon storyline (QUEST-SPEC-ACTS-2-3.md 8.3)")]
        [Tooltip("The run's length whose parts of the rooms show (QuestLevel.lengthParts). Act I's views are the short length's.")]
        public QuestLength length = QuestLength.Short;
        [Tooltip("How far the hall door's leaves stand open: 0 = shut, 1 = 95 degrees.")]
        public float doorOpen;
        [Tooltip("The code's numerals burn on the hall door (the tour's own 4721; in the game FX draws the run's code).")]
        public bool codeShown;
        [Tooltip("The young dragon on its heap: the clip to show (QuestStageRows.ClipNames; empty = no dragon) and where in it (0..1).")]
        public string dragonClip = "";
        public float dragonTime;
        [Tooltip("The fireball target where it starts, at the young dragon's mouth.")]
        public bool fireball;
        [Tooltip("Render check (8.3): these objects are switched over (on to off, off to on) for a second picture in the same " +
                 "frame; no pixel may differ by more than 2 of 255. Empty = no check.")]
        public GameObject[] renderCheck = new GameObject[0];
        [Tooltip("The check's control: the switched objects are in view, so the two pictures must differ (proves the check sees a change).")]
        public bool expectSeen;
        [Tooltip("The yard's right-hand wall as the boss leaves it on its arrival: the hole smashed, its broken edge and rubble showing " +
                 "(Room6_Yard's WallBreach, QuestLevelBuilder.WallBreach.cs; the thrown blocks are the game's and stay hidden).")]
        public bool wallBroken;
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
    /// The dragon storyline (QUEST-SPEC-ACTS-2-3.md 8.3): each view shows the parts of its length (short for
    /// Act I's views: no door, the vault whole), and can open the hall door, burn a code on it, put the young
    /// dragon on its heap in a pose of one of its clips, and make a render check: the view rendered twice in one
    /// frame, the second time with some objects switched over, logged as "[QuestLevelTour] render check ...:
    /// OK|FAILED" (no pixel may differ by more than 2 of 255; a control view must differ).
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public partial class QuestLevelTour : MonoBehaviour
    {
        [Header("Scene references (set by the level's scene builder)")]
        public Transform cameraRig;
        public QuestLevel level;
        [Tooltip("Switched off during a tour: the gameplay and effects roots.")]
        public GameObject[] gameObjects = new GameObject[0];

        [Header("The views")]
        public QuestTourShot[] shots = new QuestTourShot[0];
        public float secondsPerShot = 4f;

        [Header("The dragon storyline's parts (set by the level's scene builder)")]
        [Tooltip("The stage table: which length parts a length shows.")]
        public QuestSpellTable table;
        [Tooltip("The hall door's two leaves (LeafL, LeafR).")]
        public Transform[] doorLeaves = new Transform[0];
        [Tooltip("The code's four numeral cards, and the tour's own burning numerals for them.")]
        public Renderer[] codeCards = new Renderer[0];
        public Material[] codeShownMaterials = new Material[0];
        [Tooltip("The game's camera (the render checks render it twice) and the quest renderer's ambient occlusion, " +
                 "switched off for the checks: its noise changes from one rendering to the next.")]
        public Camera viewCamera;
        public ScriptableRendererFeature occlusion;

        private Material[] codeMaterials;      // the cards' own (FX's) materials
        private int checksFailed;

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
            codeMaterials = new Material[codeCards.Length];
            for (int i = 0; i < codeCards.Length; i++) codeMaterials[i] = codeCards[i] != null ? codeCards[i].sharedMaterial : null;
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

                if (shot.renderCheck != null && shot.renderCheck.Length > 0) RenderCheck(shot, folder, index + 1);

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
            Debug.Log("[QuestLevelTour] DONE " + folder + (checksFailed > 0 ? " (" + checksFailed + " render check(s) FAILED)" : ""));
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
            ApplyStory(shot);
            ApplyAct2(shot);
            ApplyAct3(shot);
            ApplyTitle(shot);
            ApplyWallBreach(shot.wallBroken);
        }

        /// <summary>The yard's right-hand wall whole, or broken as the boss leaves it on its arrival (QuestDragonFx.Boss.cs does it in the game).</summary>
        private void ApplyWallBreach(bool broken)
        {
            Transform root = level.rooms.Length > 6 && level.rooms[6] != null ? level.rooms[6].transform.Find("WallBreach") : null;
            if (root == null) return;
            void Show(string part, bool on)
            {
                Transform t = root.Find(part);
                Renderer r = t != null ? t.GetComponent<Renderer>() : null;
                if (r != null) r.enabled = on;
            }
            Show("WallBreachIntact", !broken);
            Show("WallBreachBroken", broken);
            Show("WallBreachHeap", broken);
        }

        // Acts II and III's states of a view (QuestLevelTour.Act2.cs, .Act3.cs; partial methods).
        partial void ApplyAct2(QuestTourShot shot);
        partial void ApplyAct3(QuestTourShot shot);
        // The title's views: the castle's exterior and the title's light (QuestLevelTour.Title.cs).
        partial void ApplyTitle(QuestTourShot shot);
        // What else a render check switches for its second picture (QuestLevelTour.RenderCheck.cs: the swap's moon).
        partial void RenderCheckSwitch(QuestTourShot shot, bool switched);

        /// <summary>The dragon storyline's parts: the length's parts, the door, the numerals, the young dragon and its fireball.</summary>
        private void ApplyStory(QuestTourShot shot)
        {
            if (table != null) level.ShowLengthParts(table.StagesOf(shot.length));
            for (int i = 0; i < doorLeaves.Length; i++)
            {
                // LeafL opens by a negative angle about its +y, LeafR by a positive one (QuestNames.LeafL).
                float sign = i == 0 ? -1f : 1f;
                if (doorLeaves[i] != null) doorLeaves[i].localRotation = Quaternion.Euler(0f, sign * 95f * Mathf.Clamp01(shot.doorOpen), 0f);
            }
            for (int i = 0; i < codeCards.Length; i++)
            {
                if (codeCards[i] == null) continue;
                Material shown = shot.codeShown && i < codeShownMaterials.Length ? codeShownMaterials[i] : codeMaterials[i];
                if (shown != null) codeCards[i].sharedMaterial = shown;
            }

            QuestTarget ball = level.TargetFor(QuestStage.CorridorDragon);
            if (ball != null) ball.gameObject.SetActive(shot.fireball);
            Transform young = level.smallDragon;
            if (young == null) return;
            bool show = !string.IsNullOrEmpty(shot.dragonClip);
            young.gameObject.SetActive(show);
            if (!show) return;
            Transform land = level.Anchor(QuestNames.SmallDragonLand);
            if (land != null) young.SetPositionAndRotation(land.position, land.rotation);
            QuestDragonModel model = QuestDragonModel.Use(young, false);
            if (model == null || model.animator == null) return;
            // The pose of one moment of the clip: played there and held.
            model.animator.speed = 1f;
            model.animator.Play(shot.dragonClip, 0, Mathf.Clamp01(shot.dragonTime));
            model.animator.Update(0f);
            model.animator.speed = 0f;
        }

        // ---------------------------------------------------------------- the render check (QUEST-SPEC-ACTS-2-3.md 8.3)

        /// <summary>
        /// Renders the view twice in one frame, once as it is and once with the shot's renderCheck objects
        /// switched over, and fails if any pixel differs by more than 2 of 255: a part that must stay hidden (the
        /// breach behind the short length's patch, a room switched off behind the camera) is proven unseen.
        /// Dithering and ambient occlusion are off for the two pictures (both draw new noise every rendering);
        /// nothing moves between them, since both are made in the same frame.
        /// </summary>
        private void RenderCheck(QuestTourShot shot, string folder, int number)
        {
            Camera cam = viewCamera;
            if (cam == null) { Debug.LogWarning("[QuestLevelTour] render check " + shot.name + ": no camera"); return; }
            var data = cam.GetComponent<UniversalAdditionalCameraData>();
            bool dithering = data != null && data.dithering;
            bool occluding = occlusion != null && occlusion.isActive;
            if (data != null) data.dithering = false;
            if (occlusion != null) occlusion.SetActive(false);
            RenderTexture target = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D before = Grab(cam, target);
            foreach (GameObject part in shot.renderCheck) if (part != null) part.SetActive(!part.activeSelf);
            RenderCheckSwitch(shot, true);
            Texture2D after = Grab(cam, target);
            foreach (GameObject part in shot.renderCheck) if (part != null) part.SetActive(!part.activeSelf);
            RenderCheckSwitch(shot, false);
            RenderTexture.ReleaseTemporary(target);
            if (data != null) data.dithering = dithering;
            if (occlusion != null) occlusion.SetActive(occluding);

            Color32[] a = before.GetPixels32(), b = after.GetPixels32();
            int worst = 0, over = 0, at = 0;
            for (int i = 0; i < a.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Max(Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)));
                if (d > 2) over++;
                if (d > worst) { worst = d; at = i; }
            }
            var names = new System.Text.StringBuilder();
            foreach (GameObject part in shot.renderCheck)
                if (part != null) names.Append(names.Length > 0 ? ", " : "").Append(part.name).Append(part.activeSelf ? " off" : " on");
            bool ok = shot.expectSeen ? over > 0 : over == 0;
            if (!ok)
            {
                checksFailed++;
                // Both pictures beside the tour's own, to see what showed.
                File.WriteAllBytes(Path.Combine(folder, number.ToString("00", CultureInfo.InvariantCulture) + "-" + shot.name + "-check-a.jpg"), before.EncodeToJPG(92));
                File.WriteAllBytes(Path.Combine(folder, number.ToString("00", CultureInfo.InvariantCulture) + "-" + shot.name + "-check-b.jpg"), after.EncodeToJPG(92));
            }
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                                    "[QuestLevelTour] render check {0} ({1}): largest difference {2} of 255 at ({3}, {4}), {5} pixel(s) over 2{6}: {7}",
                                    shot.name, names, worst, at % before.width, at / before.width, over,
                                    shot.expectSeen ? " (a control: they must differ)" : "", ok ? "OK" : "FAILED"));
            Destroy(before);
            Destroy(after);
        }

        /// <summary>One rendering of the camera into the texture, read back.</summary>
        private static Texture2D Grab(Camera cam, RenderTexture target)
        {
            var request = new RenderPipeline.StandardRequest { destination = target };
            if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
            else
            {
                RenderTexture keep = cam.targetTexture;
                cam.targetTexture = target;
                cam.Render();
                cam.targetTexture = keep;
            }
            RenderTexture active = RenderTexture.active;
            RenderTexture.active = target;
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0f, 0f, target.width, target.height), 0, 0);
            picture.Apply(false);
            RenderTexture.active = active;
            return picture;
        }
    }
}
