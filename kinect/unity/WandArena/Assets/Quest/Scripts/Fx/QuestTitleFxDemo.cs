using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace WandQuest
{
    /// <summary>
    /// The title's reel, for looking at (and tuning) the title's effects without the gameplay's title flow. With the
    /// player switch
    ///   -quest-title-demo [loop|operator|leave|noprologue]   loop: start over instead of quitting; operator: nobody
    ///                                     stands ready, the start comes from the operator's Enter (the circle appears
    ///                                     at once and traces); leave: the player steps away for 3 s and comes back;
    ///                                     noprologue: the dive right after the burst (no prologue)
    /// After the burst it plays the prologue (phase 3: PrologueStarted, PrologueBeat 1..5, PrologueEnded), each beat as
    /// long as the Keeper's line (Resources/QuestKeeper/k02..k06, played if present) and a pause, then the dive.
    ///   -quest-title-demo-shots &lt;dir&gt;    (or -quest-autopilot-shots &lt;dir&gt;) also save stills of every state there
    ///   -quest-title-demo-pose x,y,z,yaw,pitch   look development: lay the title out for this camera pose instead
    /// it switches the gameplay (Systems/Gameplay) and the HUD off before they start, puts the camera rig at
    /// level.titlePose (or QuestTitleFx's fallback view) with a slow sway, and raises the title's events itself on a
    /// timer: TitleShown, after 8 s TitlePlayerReady(true), after 5 s more TitleStarted, then the dive along
    /// level.titleDive (QuestEvents.TitleDiveSeconds; a push forward without waypoints), a fade to black and
    /// TitleEnded; then it quits (Application.Quit: a recording ends cleanly). Only in this mode does an effects
    /// script raise QuestEvents; without the switch it does nothing at all. The music, if the title's clips are in
    /// Resources/QuestTitle (TITLE FLOW's), plays as in the game.
    /// </summary>
    [DefaultExecutionOrder(-60)]    // before the gameplay scripts wake up, so they can be switched off in time
    public class QuestTitleFxDemo : MonoBehaviour
    {
        public QuestLevel level;
        public QuestTitleFx titleFx;
        public Transform cameraRig;
        public Camera viewCamera;
        [Tooltip("Systems/Gameplay: off while the reel runs.")]
        public GameObject gameplay;
        [Tooltip("The HUD's canvas: off while the reel runs.")]
        public GameObject hud;
        [Tooltip("The wand (WandRig): off while the reel runs (without a Kinect it would follow the mouse into the picture).")]
        public GameObject wand;
        public Image black;
        [Tooltip("The fade's canvas (switched on for the dive).")]
        public GameObject fadeCanvas;
        [Tooltip("Where -quest-title-demo-pose puts the title camera (moved there at the start).")]
        public Transform customPose;
        public AudioSource music;
        public AudioSource voice;
        public float shownSeconds = 8f;
        public float readySeconds = 5f;

        /// <summary>True when this run plays the title reel (-quest-title-demo).</summary>
        public static bool Active { get; private set; }

        private bool loop, operatorStart, leave, noPrologue;
        private static readonly float[] BeatSeconds = { 7.1f, 5.8f, 7.3f, 3.8f, 4.2f };     // the Keeper's lines k02..k06
        private static readonly string[] BeatClips = { "k02-prologue-1", "k03-prologue-2", "k04-prologue-3", "k05-prologue-4", "k06-prologue-5" };
        private string shotsDir;
        private int shotCount;
        private bool swaying;
        private Transform pose;
        private float swayStart;

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            Active = false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = (args[i] ?? "").ToLowerInvariant();
                string next = i + 1 < args.Length ? args[i + 1] : null;
                if (a == "-quest-title-demo")
                {
                    Active = true;
                    loop = string.Equals(next, "loop", StringComparison.OrdinalIgnoreCase);
                    operatorStart = string.Equals(next, "operator", StringComparison.OrdinalIgnoreCase);
                    leave = string.Equals(next, "leave", StringComparison.OrdinalIgnoreCase);
                    noPrologue = string.Equals(next, "noprologue", StringComparison.OrdinalIgnoreCase);
                }
                if ((a == "-quest-title-demo-shots" || a == "-quest-autopilot-shots") && next != null && !next.StartsWith("-")) shotsDir = next;
                if (a == "-quest-title-demo-pose" && next != null) ParsePose(next);
            }
            if (!Active) { enabled = false; return; }
            if (posed && titleFx != null && customPose != null) titleFx.overridePose = customPose;
            if (titleFx != null) titleFx.demoNoPrologue = noPrologue;      // the sky's fade then follows the burst
            if (gameplay != null) gameplay.SetActive(false);
            if (hud != null) hud.SetActive(false);
            if (wand != null) wand.SetActive(false);
        }

        private IEnumerator Start()
        {
            if (!Active) yield break;
            QuestEvents events = QuestEvents.Instance;
            if (events == null || titleFx == null) yield break;
            if (!string.IsNullOrEmpty(shotsDir))
            {
                Directory.CreateDirectory(shotsDir);
                if (Screen.width != 1280 || Screen.height != 720) Screen.SetResolution(1280, 720, Screen.fullScreenMode);
            }
            yield return null;

            pose = titleFx.Pose;
            if (level.titlePose == null && !posed) Yard();
            if (posed && viewCamera != null) viewCamera.farClipPlane = 1500f;      // a pose of one's own: the title's far clip
            if (pose != null) cameraRig.SetPositionAndRotation(pose.position, pose.rotation);
            swayStart = Time.time;
            swaying = true;
            Debug.Log("[QuestFx] title demo: the title's events on a timer" + (level.titlePose == null ? " (no title pose: the yard's view)" : ""));
            if (!events.InTitle) events.RaiseTitleShown();
            Play(music, "QuestTitle/TitleThemeLoop", 0.5f);

            // ---- nobody there
            yield return Wait(2.6f, "intro");
            yield return Wait(shownSeconds - 2.6f, "idle");
            // ---- a player stands ready (not with "operator": the operator's Enter starts with nobody there)
            if (!operatorStart)
            {
                events.RaiseTitlePlayerReady(true);
                Play(voice, "QuestTitle/TitleOpening", 1f);
                yield return Wait(1.2f, "ready-drawing");
                if (leave)
                {
                    yield return Wait(1.8f, "ready-before-leaving");
                    events.RaiseTitlePlayerReady(false);
                    yield return Wait(0.4f, "leaving");
                    yield return Wait(2.6f, "left");
                    events.RaiseTitlePlayerReady(true);
                    yield return Wait(1.2f, "back");
                }
                yield return Wait(readySeconds - 1.2f, "ready");
            }
            // ---- the start and the dive
            events.RaiseTitleStarted(operatorStart ? "operator" : "demo");
            if (!noPrologue) yield return Prologue(events);
            yield return Dive(events);
            yield return new WaitForSeconds(0.8f);
            if (loop) { SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); yield break; }
            Debug.Log("[QuestFx] title demo done");
            Application.Quit();
        }

        /// <summary>The fallback view stands in the yard: its rooms, the yard's moon, the outdoor far clip.</summary>
        private void Yard()
        {
            for (int i = 0; i < level.rooms.Length; i++) if (level.rooms[i] != null) level.rooms[i].SetActive(i >= 6);
            QuestEvents.Instance.RaiseRoomsSwapped(2);
            if (viewCamera != null) viewCamera.farClipPlane = level.farClipOutdoor;
        }

        private void Play(AudioSource source, string clip, float volume)
        {
            if (source == null) return;
            var audio = Resources.Load<AudioClip>(clip);
            if (audio == null) return;
            source.clip = audio;
            source.volume = volume;
            source.Play();
        }

        private void Update()
        {
            if (!swaying || pose == null) return;
            // A slow sway, rotation only (as the gameplay's title camera).
            float t = Time.time - swayStart;
            float yaw = 1.2f * Mathf.Sin(t * Mathf.PI * 2f / 23f);
            float pitch = 0.5f * Mathf.Sin(t * Mathf.PI * 2f / 31f + 1.1f);
            cameraRig.SetPositionAndRotation(pose.position, pose.rotation * Quaternion.Euler(pitch, yaw, 0f));
        }

        private IEnumerator Wait(float seconds, string shot)
        {
            float half = seconds * 0.85f;
            int frames = Time.frameCount;
            float since = Time.realtimeSinceStartup;
            yield return new WaitForSeconds(half);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[QuestFx] title demo: {0} at {1:0} fps", shot,
                                    (Time.frameCount - frames) / Mathf.Max(Time.realtimeSinceStartup - since, 1e-3f)));
            Shot(shot);
            yield return new WaitForSeconds(seconds - half);
        }

        /// <summary>The prologue at the title pose (the camera keeps swaying): its five beats on the Keeper's lines.</summary>
        private IEnumerator Prologue(QuestEvents events)
        {
            // the burst's moments, at the same times as in the dive without a prologue
            yield return Wait(0.25f, "trace");
            yield return Wait(0.25f, "flare");
            yield return Wait(0.3f, "burst");
            yield return Wait(0.7f, "dissolve");
            events.RaisePrologueStarted();
            yield return new WaitForSeconds(0.4f);          // as the gameplay's flow (QuestTitleFlow.FirstBeatSeconds)
            for (int b = 1; b <= QuestEvents.PrologueBeats; b++)
            {
                events.RaisePrologueBeat(b);
                float seconds = BeatSeconds[Mathf.Min(b - 1, BeatSeconds.Length - 1)];
                var clip = Resources.Load<AudioClip>("QuestKeeper/" + BeatClips[Mathf.Min(b - 1, BeatClips.Length - 1)]);
                if (clip != null && voice != null) { voice.clip = clip; voice.volume = 1f; voice.Play(); seconds = clip.length; }
                seconds += 0.8f;
                if (b == 3)
                {
                    yield return Wait(seconds * 0.22f, "prologue-3-moon");
                    yield return Wait(seconds * 0.3f, "prologue-3-sweep");
                    yield return Wait(seconds * 0.48f, "prologue-3-away");
                }
                else yield return Wait(seconds, "prologue-" + b);
            }
            events.RaisePrologueEnded();
        }

        /// <summary>From the swaying pose along the dive's waypoints, accelerating; the fade at its end; TitleEnded.</summary>
        private IEnumerator Dive(QuestEvents events)
        {
            swaying = false;
            float seconds = QuestEvents.TitleDiveSeconds;
            Transform[] dive = level.titleDive ?? new Transform[0];
            int n = dive.Length + 1;
            var points = new Vector3[n];
            var turns = new Quaternion[n];
            points[0] = cameraRig.position;
            turns[0] = cameraRig.rotation;
            for (int i = 0; i < dive.Length; i++)
            {
                points[i + 1] = dive[i] != null ? dive[i].position : points[i];
                turns[i + 1] = dive[i] != null ? dive[i].rotation : turns[i];
            }
            if (n == 1)
            {
                Array.Resize(ref points, 2);
                Array.Resize(ref turns, 2);
                points[1] = points[0] + turns[0] * new Vector3(0f, -6f, 30f);
                turns[1] = turns[0] * Quaternion.Euler(8f, 0f, 0f);
                n = 2;
            }
            if (fadeCanvas != null) fadeCanvas.SetActive(true);
            if (black != null) black.color = new Color(0f, 0f, 0f, 0f);
            string[] shots = noPrologue ? new[] { "trace", "flare", "burst", "dissolve", "dive", "dive-late" } : new[] { "dive-early", "dive", "dive-late" };
            float[] shotTimes = noPrologue ? new[] { 0.22f, 0.47f, 0.7f, 1.0f, 1.7f, 2.45f } : new[] { 0.9f, 1.7f, 2.45f };
            int nextShot = 0;
            float start = Time.time;
            while (true)
            {
                float t = Mathf.Clamp01((Time.time - start) / seconds);
                float p = t * t * (0.6f + 0.4f * t);
                float u = p * (n - 1);
                int i = Mathf.Min((int)u, n - 2);
                float s = u - i;
                Vector3 at = CatmullRom(points[Mathf.Max(i - 1, 0)], points[i], points[i + 1], points[Mathf.Min(i + 2, n - 1)], s);
                Quaternion look = Quaternion.Slerp(turns[i], turns[i + 1], s * s * (3f - 2f * s));
                cameraRig.SetPositionAndRotation(at, look);
                if (black != null) black.color = new Color(0f, 0f, 0f, Mathf.Clamp01((Time.time - start - (seconds - 0.5f)) / 0.5f));
                if (nextShot < shots.Length && Time.time - start >= shotTimes[nextShot]) Shot(shots[nextShot++]);
                if (t >= 1f) break;
                yield return null;
            }
            events.RaiseTitleEnded();
        }

        private bool posed;

        private void ParsePose(string text)
        {
            string[] parts = text.Split(',');
            if (parts.Length < 5 || customPose == null) return;
            var v = new float[5];
            for (int i = 0; i < 5; i++)
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return;
            customPose.SetPositionAndRotation(new Vector3(v[0], v[1], v[2]), Quaternion.Euler(v[4], v[3], 0f));
            posed = true;
        }

        private static Vector3 CatmullRom(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t2 + (3f * b - a - 3f * c + d) * t3);
        }

        private void Shot(string name)
        {
            if (string.IsNullOrEmpty(shotsDir)) return;
            StartCoroutine(Capture(Path.Combine(shotsDir, string.Format(CultureInfo.InvariantCulture, "{0:00}-title-{1}.jpg", ++shotCount, name))));
        }

        private static IEnumerator Capture(string path)
        {
            yield return new WaitForEndOfFrame();
            var picture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try
            {
                picture.ReadPixels(new Rect(0f, 0f, Screen.width, Screen.height), 0, 0, false);
                picture.Apply(false);
                File.WriteAllBytes(path, picture.EncodeToJPG(92));
                Debug.Log("[QuestFx] title shot " + path);
            }
            finally
            {
                Destroy(picture);
            }
        }
    }
}
