using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The wand attunement's look without a bridge, a Kinect or the gameplay (FX's look development, like
    /// -quest-title-demo). With the player switch
    ///   -quest-attune-fake [all|quick|round|ends]
    /// it switches the gameplay and the HUD off before they start, shows the title (the camera at level.titlePose,
    /// swaying; TitleShown, TitlePlayerReady) and plays the bridge's part itself: it publishes a scripted sequence of
    /// QuestAttuneState into the hub, 30 a second, exactly as the game's link would, and sets the menu option's values
    /// and the wand's pointer (QuestAttuneFx.DemoPointer: the star on the way to the option, and after the attunement).
    /// As with a real Kinect, the wand's tip is missed in about one state in ten, in runs of about 0.1 s (TapeMissed):
    /// nothing on the screen may follow that.
    ///   all    the menu option (the pointer finding it, idle, the dwell with a slip, full), round 1 whole (a hold with
    ///          the wand's tip hidden, one with the tip gone for 0.4 s only, a pause, a crystal that is shown again),
    ///          two short rounds (one dropped), Done, the title back with the pointer; then NoBridge, and an
    ///          attunement that ends unsaved (the default; about 2.8 minutes)
    ///   quick  the menu option, one short round, Done, the title back (about 45 s)
    ///   round  the menu option and round 1 whole, Done
    ///   ends   NoBridge, a round of the bridge's own words, no fit, the unsaved end
    ///   -quest-attune-fake-shots &lt;dir&gt;   also save a still of every main moment there (1280 x 720), named in order
    /// Then it quits (a recording ends cleanly). Without the switch it does nothing at all.
    /// </summary>
    [DefaultExecutionOrder(-65)]    // before the gameplay scripts wake up, so they can be switched off in time
    public class QuestAttuneDemoFx : MonoBehaviour
    {
        public QuestLevel level;
        public QuestTitleFx titleFx;
        public Transform cameraRig;
        public Camera viewCamera;
        [Tooltip("Systems/Gameplay: off while the reel runs.")]
        public GameObject gameplay;
        [Tooltip("The HUD's canvas: off while the reel runs.")]
        public GameObject hud;
        public AudioSource music;

        /// <summary>True when this run plays the attunement's reel (-quest-attune-fake).</summary>
        public static bool Active { get; private set; }

        /// <summary>The bridge's order of a round's thirteen crystals (PointingDots.Standard).</summary>
        private static readonly float[] Dots =
        {
            0.5f, 0.5f,   0.1f, 0.9f,   0.5f, 0.9f,   0.9f, 0.9f,   0.9f, 0.5f,   0.9f, 0.1f,   0.5f, 0.1f,
            0.1f, 0.1f,   0.1f, 0.5f,   0.3f, 0.7f,   0.7f, 0.7f,   0.7f, 0.3f,   0.3f, 0.3f,
        };

        private string mode = "all", shotsDir;
        private int shotCount;
        private readonly HashSet<string> taken = new HashSet<string>();
        private readonly QuestAttuneState state = new QuestAttuneState();
        private Transform pose;
        private float swayStart;
        private bool swaying;

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            Active = false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = (args[i] ?? "").ToLowerInvariant();
                string next = i + 1 < args.Length ? args[i + 1] : null;
                if (a == "-quest-attune-fake")
                {
                    Active = true;
                    if (next != null && !next.StartsWith("-")) mode = next.ToLowerInvariant();
                }
                if (a == "-quest-attune-fake-shots" && next != null && !next.StartsWith("-")) shotsDir = next;
            }
            if (!Active) { enabled = false; return; }
            if (gameplay != null) gameplay.SetActive(false);
            if (hud != null) hud.SetActive(false);
        }

        private IEnumerator Start()
        {
            if (!Active) yield break;
            QuestEvents events = QuestEvents.Instance;
            if (events == null || titleFx == null) { Debug.LogWarning("[QuestFx] attune fake: no QuestEvents or no title in this scene"); yield break; }
            if (!string.IsNullOrEmpty(shotsDir))
            {
                Directory.CreateDirectory(shotsDir);
                if (Screen.width != 1280 || Screen.height != 720) Screen.SetResolution(1280, 720, Screen.fullScreenMode);
            }
            yield return null;

            pose = titleFx.Pose;
            if (pose != null && cameraRig != null) cameraRig.SetPositionAndRotation(pose.position, pose.rotation);
            swayStart = Time.time;
            swaying = true;
            Debug.Log("[QuestFx] attune fake: mode " + mode + " (the bridge's states are scripted)");
            if (!events.InTitle) events.RaiseTitleShown();
            if (music != null)
            {
                var theme = Resources.Load<AudioClip>("QuestTitle/TitleThemeLoop");
                if (theme != null) { music.clip = theme; music.loop = true; music.volume = 0.5f; music.Play(); }
            }
            QuestAttune.MenuVisible = true;

            bool menu = mode != "ends";
            if (menu)
            {
                yield return Wait(4.6f);
                Shot("menu-idle");
                events.RaiseTitlePlayerReady(true);
                yield return Wait(2.2f);
                Shot("menu-ready");
                // the wand's pointer comes down from the middle of the screen: its star shows once it is on the way to the corner
                yield return Point(new Vector2(0.66f, 0.46f), new Vector2(0.34f, 0.31f), 1.5f, "menu-pointer", 0.93f);
                yield return Point(new Vector2(0.34f, 0.31f), Corner, 0.9f, null, 1f);
            }
            else yield return Wait(4.0f);

            if (mode == "all" || mode == "round")
            {
                yield return Dwell(true);
                yield return RoundOne();
                if (mode == "all")
                {
                    yield return Results(1, 3.7f, 0, false, 6f, "results", "13 crystals, 742 samples: 3.7 cm");
                    yield return Round(2, 4, 4f, 3f, "intro-2");
                    yield return Results(2, 11.2f, 2, false, 5f, "results-dropped", "round 2 left out: 11.2 cm with it, 3.7 cm without");
                    yield return Round(3, 3, 3.5f, 3f, "intro-3");
                    yield return Results(3, 4.1f, 0, true, 3.5f, "results-finished", "3 rounds, 1 left out: 4.1 cm");
                    yield return Done(true, 4.1f);
                }
                else
                {
                    yield return Results(1, 3.7f, 0, true, 3.5f, "results", "13 crystals, 742 samples: 3.7 cm");
                    yield return Done(true, 3.7f);
                }
            }
            else if (mode == "quick")
            {
                yield return Dwell(false);
                yield return Round(1, 3, 4.2f, 3f, "intro");
                yield return Results(1, 3.7f, 0, true, 3.5f, "results", "3 crystals: 3.7 cm");
                yield return Done(true, 3.7f);
            }

            if (mode == "all" || mode == "ends")
            {
                // ---- the C key with no bridge answering
                yield return Wait(1.0f);
                state.Phase = QuestAttunePhase.Connecting;
                state.Round = 0;
                Clear();
                yield return Run(QuestAttunePhase.Connecting, QuestAttune.ConnectSeconds, t => At(t, 1.4f, "connecting"));
                yield return Run(QuestAttunePhase.NoBridge, QuestAttuneFx.NoBridgeSeconds, t => At(t, 1.6f, "nobridge"));
                yield return Off(2.0f, null);

                // ---- a round in the bridge's own words, a fit that did not hold, and the unsaved end
                yield return Run(QuestAttunePhase.Connecting, 0.15f, null);
                state.Round = 6;
                state.Text = "Stand about 2 m from the TV and hold the wand the way you do when you play.";
                state.PlayerSeen = true;
                state.TapeSeen = true;
                state.Distance = 3.1f;
                yield return Run(QuestAttunePhase.Intro, 3.2f, t => { state.SecondsLeft = Mathf.Max(0, Mathf.CeilToInt(2.6f - t)); At(t, 2.0f, "intro-other"); });
                state.Distance = 2.2f;
                state.DotsDone = 13;
                state.Error = "Too few crystals were seen: 4 of 13.";
                yield return Run(QuestAttunePhase.Fitting, 1.6f, null);
                state.QualityCm = -1f;
                yield return Run(QuestAttunePhase.Results, 3.6f, t => { state.SecondsLeft = Mathf.Max(0, Mathf.CeilToInt(3.6f - t)); At(t, 3.0f, "results-nofit"); });
                state.Error = "";
                state.Saved = false;
                state.Finished = true;
                state.DotsDone = 0;
                yield return Run(QuestAttunePhase.Done, 3f, t => At(t, 1.6f, "done-unsaved"));
                yield return Off(2.2f, null);
            }

            yield return Wait(0.6f);
            QuestAttuneFx.DemoPointer = null;
            Debug.Log("[QuestFx] attune fake done (" + shotCount.ToString(CultureInfo.InvariantCulture) + " stills)");
            Application.Quit();
        }

        private void Update()
        {
            if (!swaying || pose == null || cameraRig == null) return;
            // A slow sway, rotation only (as the gameplay's title camera).
            float t = Time.time - swayStart;
            float yaw = 1.2f * Mathf.Sin(t * Mathf.PI * 2f / 23f);
            float pitch = 0.5f * Mathf.Sin(t * Mathf.PI * 2f / 31f + 1.1f);
            cameraRig.SetPositionAndRotation(pose.position, pose.rotation * Quaternion.Euler(pitch, yaw, 0f));
        }

        // ------------------------------------------------------------------ the script's parts

        private void Clear()
        {
            state.Dot = -1;
            state.U = state.V = 0.5f;
            state.Progress = 0f;
            state.DotsDone = 0;
            state.DotsTotal = 13;
            state.PlayerSeen = false;
            state.TapeSeen = false;
            state.Distance = 0f;
            state.Text = "";
            state.SecondsLeft = 0;
            state.QualityCm = -1f;
            state.Headline = "";
            state.Finished = false;
            state.Saved = false;
            state.DroppedRound = 0;
            state.Error = "";
        }

        /// <summary>Where the pointer rests on the option, and where it slips to.</summary>
        private static readonly Vector2 Corner = new Vector2(0.09f, 0.12f), Slipped = new Vector2(0.29f, 0.19f);

        /// <summary>A hand's small tremor about a point (viewport).</summary>
        private static Vector2 Tremor(float time) =>
            new Vector2(Mathf.Sin(time * 7.3f) + 0.6f * Mathf.Sin(time * 13.1f + 1f), Mathf.Sin(time * 6.1f + 2f) + 0.6f * Mathf.Sin(time * 11.7f)) * 0.004f;

        /// <summary>
        /// The wand's tip is missed in this state: about one in ten, in runs of 0.1 s (now and then 0.2 or 0.3 s), as
        /// the bridge's demo player and a real Kinect give it. The same every run.
        /// </summary>
        private static bool TapeMissed(float time)
        {
            uint h = (uint)Mathf.FloorToInt(time / 0.1f) * 2654435761u;
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            return h % 100u < 11u;
        }

        /// <summary>The wand's pointer glides from one place to another (a still when it is 'shotAt' of the way).</summary>
        private IEnumerator Point(Vector2 from, Vector2 to, float seconds, string shot, float shotAt)
        {
            float start = Time.unscaledTime;
            while (true)
            {
                float k = (Time.unscaledTime - start) / seconds;
                if (k >= 1f) break;
                QuestAttuneFx.DemoPointer = Vector2.Lerp(from, to, Mathf.SmoothStep(0f, 1f, k)) + Tremor(Time.unscaledTime);
                if (k >= shotAt) Shot(shot);
                yield return null;
            }
            QuestAttuneFx.DemoPointer = to;
        }

        /// <summary>The pointer finds the corner: the option wakes and fills (with a slip out of it on the way), then fires.</summary>
        private IEnumerator Dwell(bool withSlip)
        {
            float dwell = 0f, slipAt = 0f;
            QuestAttune.MenuHot = true;
            while (dwell < 1f)
            {
                float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
                bool away = withSlip && slipAt > 0f && now - slipAt > 0.12f && now - slipAt < 0.75f;
                QuestAttuneFx.DemoPointer = (away ? Slipped : Corner) + Tremor(now);
                if (dwell >= 0.62f && slipAt <= 0f)
                {
                    Shot("menu-hot");
                    slipAt = now;
                }
                // the slip: out of the region for 0.6 s (held during the grace, 0.35 s, then draining), and back
                float since = slipAt > 0f ? now - slipAt : -1f;
                bool slipping = withSlip && since > 0.12f && since < 0.75f;
                QuestAttune.MenuHot = !slipping;
                if (!slipping) dwell += dt / QuestAttune.MenuDwellSeconds;
                else if (since > 0.47f)
                {
                    dwell = Mathf.Max(0f, dwell - dt / 0.8f);
                    if (since > 0.6f) Shot("menu-slip");
                }
                QuestAttune.MenuDwell = Mathf.Clamp01(dwell);
                if (dwell >= 0.97f) Shot("menu-full");
                yield return null;
            }
            QuestAttune.MenuHot = false;
            // the option fired: the game asks the bridge (a blink), which answers with the first Intro
            Clear();
            state.Round = 0;
            yield return Run(QuestAttunePhase.Connecting, 0.2f, t => { QuestAttune.MenuDwell = t > 0.02f ? 0f : 1f; At(t, 0.13f, "start"); });
            QuestAttune.MenuDwell = 0f;
        }

        /// <summary>Round 1 as the bridge runs it: the Intro, the countdown, thirteen crystals and one again.</summary>
        private IEnumerator RoundOne()
        {
            state.Round = 1;
            state.Text = "Hold the wand the way you do when you play.";
            // ---- the Intro: nobody yet, then the player, then the wand's tip; it starts by itself
            yield return Run(QuestAttunePhase.Intro, 6.4f, t =>
            {
                state.PlayerSeen = t > 1.5f;
                state.TapeSeen = t > 2.4f;
                state.Distance = state.PlayerSeen ? 2.2f : 0f;
                state.SecondsLeft = state.PlayerSeen ? Mathf.Clamp(Mathf.CeilToInt(6.4f - t), 0, 4) : 0;
                At(t, 1.2f, "intro-nobody");
                At(t, 2.3f, "intro-notape");
                At(t, 4.6f, "intro");
            });
            yield return Countdown("countdown");

            int total = 13, done = 0;
            for (int i = 0; i < total; i++)
            {
                int id = i < 13 ? i : 3;                    // the crystal that slipped comes again at the end
                bool again = i >= 13;
                state.Dot = id;
                state.U = Dots[id * 2];
                state.V = Dots[id * 2 + 1];
                state.DotsDone = done;
                state.DotsTotal = total;
                state.TapeSeen = true;
                int index = i;
                yield return Run(QuestAttunePhase.Move, QuestAttuneFx.MoveSeconds, t =>
                {
                    if (index == 1) At(t, 0.3f, "move-corner");
                    if (index == 2) At(t, 0.55f, "move");
                    if (index == 3) At(t, 0.2f, "lit");
                    if (index == 4) At(t, 0.45f, "hollow-marker");
                });
                if (index == 5)
                {
                    // the player steps away in this hold: the round waits, then this crystal starts again
                    yield return Run(QuestAttunePhase.Hold, 0.9f, t => { state.Progress = t / QuestAttuneFx.HoldSeconds; state.PlayerSeen = t < 0.5f; state.TapeSeen = t < 0.5f; });
                    yield return Run(QuestAttunePhase.Paused, 3.4f, t => At(t, 2.0f, "paused"));
                    state.PlayerSeen = true;
                    state.TapeSeen = true;
                    yield return Run(QuestAttunePhase.Move, QuestAttuneFx.MoveSeconds, null);
                }
                yield return Run(QuestAttunePhase.Hold, QuestAttuneFx.HoldSeconds, t =>
                {
                    if (index == 0) At(t, 1.0f, "hold-centre");
                    if (index == 2) At(t, 1.16f, "hold");
                    // the tip hidden nearly all the hold: amber after 0.7 s, the warning after 1.0 s; hollow, and it comes again
                    if (index == 3) { state.TapeSeen = t < 0.2f; At(t, 1.75f, "hold-notape"); }
                    // the tip gone for 0.4 s only: nothing changes
                    if (index == 9) { state.TapeSeen = t < 0.6f || t > 1.0f; At(t, 0.98f, "hold-blip"); }
                    if (index == 6) At(t, 1.3f, "hold-bottom");
                    if (index == 11) At(t, 1.0f, "hold-beside");
                    if (index == 12) At(t, 1.9f, "hold-full");
                    if (again) At(t, 1.0f, "again");
                });
                if (index == 3) total = 14;
                done++;
            }
            state.DotsDone = total;
            state.DotsTotal = total;
            state.TapeSeen = true;
            yield return Run(QuestAttunePhase.Fitting, 1.9f, t => { At(t, 0.75f, "web-drawing"); At(t, 1.6f, "fitting"); });
        }

        /// <summary>A short round (the script's own shortening: a real one has thirteen crystals).</summary>
        private IEnumerator Round(int round, int crystals, float intro, float countdown, string introShot)
        {
            Clear();
            state.Round = round;
            state.Saved = round > 1;
            state.QualityCm = round > 1 ? 3.7f : -1f;
            state.PlayerSeen = true;
            state.TapeSeen = true;
            state.Distance = 2.2f;
            yield return Run(QuestAttunePhase.Intro, intro, t =>
            {
                state.SecondsLeft = Mathf.Max(0, Mathf.CeilToInt(intro - t));
                // round 2: the Kinect loses the player for 0.3 s (and the tip with him): nothing changes
                state.PlayerSeen = state.TapeSeen = !(round == 2 && t > 1.3f && t < 1.6f);
                At(t, intro * 0.7f, introShot);
            });
            // In round 2 the Keeper still speaks during the countdown (his subtitle is at the foot of the screen): the status line makes way.
            QuestEvents events = QuestEvents.Instance;
            bool keeper = round == 2 && events != null && !events.NarratorSpeaking;
            if (keeper) events.RaiseNarratorLine("attune-fake", "", 2f);
            yield return Countdown(round == 1 ? "countdown" : keeper ? "countdown-keeper" : null, countdown);
            if (keeper) events.RaiseNarratorDone("attune-fake", false);
            for (int i = 0; i < crystals; i++)
            {
                state.Dot = i;
                state.U = Dots[i * 2];
                state.V = Dots[i * 2 + 1];
                state.DotsDone = i;
                state.DotsTotal = 13;
                int index = i;
                yield return Run(QuestAttunePhase.Move, QuestAttuneFx.MoveSeconds, t => { if (round == 1 && index == 1) At(t, 0.2f, "lit"); });
                yield return Run(QuestAttunePhase.Hold, QuestAttuneFx.HoldSeconds, t =>
                {
                    if (round == 1 && index == 1) { state.TapeSeen = t < 0.5f || t > 1.5f; At(t, 1.25f, "hold-notape"); }
                    if (round == 1 && index == 2) At(t, 1.16f, "hold");
                });
            }
            state.DotsDone = 13;
            yield return Run(QuestAttunePhase.Fitting, 1.7f, t => { if (round == 1) At(t, 1.5f, "fitting"); });
        }

        private IEnumerator Countdown(string shot, float seconds = 4f)
        {
            state.Dot = 0;
            state.U = state.V = 0.5f;
            state.DotsDone = 0;
            yield return Run(QuestAttunePhase.Countdown, seconds, t =>
            {
                state.SecondsLeft = Mathf.Max(1, Mathf.CeilToInt(seconds - t));
                if (shot == null) return;
                if (seconds > 3.2f) At(t, 0.75f, shot + "-first");       // the crystal and its line alone, before 3, 2, 1
                At(t, seconds - 2.5f, shot);
            });
        }

        private IEnumerator Results(int round, float cm, int dropped, bool finished, float seconds, string shot, string headline)
        {
            state.Round = round;
            state.QualityCm = cm;
            state.DroppedRound = dropped;
            state.Finished = finished;
            state.Saved = true;
            state.Headline = headline;
            state.Dot = -1;
            yield return Run(QuestAttunePhase.Results, seconds, t => { state.SecondsLeft = Mathf.Max(0, Mathf.CeilToInt(seconds - t)); At(t, seconds * 0.62f, shot); });
        }

        /// <summary>The end: Done for the game's own hold, then Off and the title as it was, with the pointer star to try the new aim.</summary>
        private IEnumerator Done(bool saved, float cm)
        {
            state.Saved = saved;
            state.QualityCm = cm;
            state.Finished = true;
            state.Dot = -1;
            state.DotsDone = 0;
            state.Headline = "";
            yield return Run(QuestAttunePhase.Done, QuestAttuneFlow.DoneSeconds, t => { At(t, 0.3f, "done-gather"); At(t, 0.62f, "done-burst"); At(t, 2.0f, "done"); });
            yield return Off(6.2f, t =>
            {
                // the player points around the screen
                QuestAttuneFx.DemoPointer = new Vector2(0.52f + 0.30f * Mathf.Sin(t * Mathf.PI * 2f / 5.2f - 1.1f), 0.47f + 0.27f * Mathf.Sin(t * Mathf.PI * 2f / 3.4f + 0.4f)) +
                                            Tremor(Time.unscaledTime);
                At(t, 0.45f, "return");
                At(t, 2.8f, "title-back");
                At(t, 4.7f, "try-aim");
            });
            QuestAttuneFx.DemoPointer = null;
        }

        private IEnumerator Off(float seconds, Action<float> each)
        {
            Clear();
            state.Round = 0;
            yield return Run(QuestAttunePhase.Off, seconds, each);
        }

        /// <summary>One phase for 'seconds': a new state 30 times a second, its Progress 0..1 (Move, Hold, Countdown).</summary>
        private IEnumerator Run(QuestAttunePhase phase, float seconds, Action<float> each)
        {
            state.Phase = phase;
            bool timed = phase == QuestAttunePhase.Move || phase == QuestAttunePhase.Hold || phase == QuestAttunePhase.Countdown;
            float start = Time.unscaledTime, next = 0f;
            while (true)
            {
                float t = Time.unscaledTime - start;
                if (t >= seconds) break;
                if (t >= next)
                {
                    state.Progress = timed ? Mathf.Clamp01(t / seconds) : 0f;
                    if (each != null) each(t);
                    QuestAttuneState sent = state.Clone();
                    if (sent.TapeSeen && TapeMissed(Time.unscaledTime)) sent.TapeSeen = false;      // as a Kinect misses it
                    QuestAttune.Publish(sent);
                    next += 1f / 30f;
                    if (next < t - 0.1f) next = t;
                }
                yield return null;
            }
        }

        private static IEnumerator Wait(float seconds)
        {
            float start = Time.unscaledTime;
            while (Time.unscaledTime - start < seconds) yield return null;
        }

        // ------------------------------------------------------------------ the stills

        /// <summary>A still once the phase's clock passes 'at'.</summary>
        private void At(float t, float at, string shot)
        {
            if (t >= at) Shot(shot);
        }

        private void Shot(string shot)
        {
            if (string.IsNullOrEmpty(shot) || !taken.Add(shot)) return;
            Debug.Log("[QuestFx] attune fake: " + shot);
            if (string.IsNullOrEmpty(shotsDir)) return;
            StartCoroutine(Capture(Path.Combine(shotsDir, string.Format(CultureInfo.InvariantCulture, "{0:00}-{1}.jpg", ++shotCount, shot))));
        }

        private static IEnumerator Capture(string path)
        {
            yield return new WaitForEndOfFrame();
            var picture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try
            {
                picture.ReadPixels(new Rect(0f, 0f, Screen.width, Screen.height), 0, 0, false);
                picture.Apply(false);
                File.WriteAllBytes(path, picture.EncodeToJPG(93));
            }
            finally
            {
                Destroy(picture);
            }
        }
    }
}
