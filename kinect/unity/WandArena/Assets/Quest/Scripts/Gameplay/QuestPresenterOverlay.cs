using System.Globalization;
using System.Text;
using KinectWand;
using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The presenter's panel (the class demo: one player plays while the class watches the screen): F1 shows or hides
    /// a small panel in the top right corner with what the presenter needs to know at a glance:
    ///   Bridge   connected or not (its frame rate and the sensor's state)
    ///   Player   present and tracked, present without the wand hand, or nobody on the mark
    ///   Box      the Arduino box connected (its port) or not
    ///   Frames   the game's frames per second (smoothed over half a second)
    ///   Quest    the director's phase (at the title: waiting, ready, diving), the run's length, and the next run's when
    ///            F3 chose another ("next medium (R starts it)")
    ///   Music    on (the title's, QuestTitleAudio, or the quest's, QuestMusic.Playing and its cue) or muted (M, QuestKeys;
    ///            QuestTitleAudio.MusicMuted mutes both), or "no sound" with -arena-mute
    ///   Keeper   the line he speaks and the seconds left (Enter skips it), or silent
    /// F1 also toggles KinectWand's own debug view (ArenaHotkeys: the raw wand and its panel, top left), so the two
    /// come and go together. Drawn with IMGUI only while shown; nothing in the game reads it.
    /// </summary>
    public class QuestPresenterOverlay : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestDirector director;

        [Tooltip("Shown at the start (F1 toggles it).")]
        public bool shown;

        private float fps, fpsTime;
        private int fpsFrames;
        private GUIStyle style, boxStyle;
        private Texture2D background;

        /// <summary>The text of the panel (also for the self test), from what the game knows now.</summary>
        public static string Lines(bool bridge, float bridgeFps, string sensor, bool present, bool tracked, bool box, string port,
                                   float fps, string quest, bool mute, bool musicMuted, bool musicPlaying, string keeper = "")
        {
            var sb = new StringBuilder(256);
            sb.Append("PRESENTER  (F1 hides)\n");
            sb.Append("Bridge   ").Append(bridge ? string.Format(CultureInfo.InvariantCulture, "connected, {0:0} fps, sensor {1}", bridgeFps, sensor) : "NOT CONNECTED").Append('\n');
            sb.Append("Player   ").Append(!bridge ? "-" : !present ? "nobody on the mark" : tracked ? "present, wand tracked" : "present, wand NOT tracked").Append('\n');
            sb.Append("Box      ").Append(box ? "connected" + (string.IsNullOrEmpty(port) ? "" : " (" + port + ")") : "not connected").Append('\n');
            sb.Append("Frames   ").Append(fps.ToString("0", CultureInfo.InvariantCulture)).Append(" fps\n");
            sb.Append("Quest    ").Append(quest).Append('\n');
            sb.Append("Music    ").Append(mute ? "no sound (-arena-mute)" : musicMuted ? "MUTED (M)" : musicPlaying ? "on (M mutes)" : "off (M mutes)").Append('\n');
            sb.Append("Keeper   ").Append(string.IsNullOrEmpty(keeper) ? "silent" : keeper);
            return sb.ToString();
        }

        private void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.F1)) shown = !shown;
#endif
            fpsFrames++;
            fpsTime += Time.unscaledDeltaTime;
            if (fpsTime >= 0.5f)
            {
                fps = fpsFrames / fpsTime;
                fpsFrames = 0;
                fpsTime = 0f;
            }
        }

        private string QuestLine()
        {
            if (director == null) return "-";
            string length = QuestRun.Name(QuestRun.Length);
            // F3's choice for the next run (also at the title, where the HUD's caption is off).
            if (QuestRun.Next != QuestRun.Length) length += ", next " + QuestRun.Name(QuestRun.Next) + " (R starts it)";
            if (director.Phase == QuestPhase.Title && director.TitleFlow != null)
            {
                string at = director.TitleDemo ? "demo" : director.TitleFlow.Current.ToString().ToLowerInvariant();
                return "title (" + at + "), " + length + "; Enter starts";
            }
            return director.Phase + " at " + director.Stage + ", " + length;
        }

        private string KeeperLine()
        {
            QuestNarrator keeper = director != null ? director.narrator : null;
            if (keeper == null) return "";
            if (keeper.skipAll) return "off (-quest-no-narrator)";
            return keeper.Speaking ? keeper.Current + ", " + keeper.SecondsLeft.ToString("0", CultureInfo.InvariantCulture) + " s left (Enter skips)" : "";
        }

        private void OnGUI()
        {
            if (!shown) return;
            WandInput wand = WandInput.Instance;
            ArduinoLink link = ArduinoLink.Instance;
            string lines = Lines(wand != null && wand.IsConnected, wand != null ? wand.BridgeFps : 0f, wand != null ? wand.SensorStatus : "-",
                                 wand != null && wand.PlayerPresent, wand != null && wand.IsTracked,
                                 link != null && link.IsConnected, link != null ? link.ConnectedPort : "",
                                 fps, QuestLine(), ArenaCommandLine.Mute, QuestTitleAudio.MusicMuted, QuestTitleAudio.MusicPlaying || QuestMusic.Playing, KeeperLine());
            if (style == null)
            {
                background = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                background.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.72f));
                background.Apply();
                boxStyle = new GUIStyle { normal = { background = background } };
                style = new GUIStyle { richText = false, wordWrap = false, normal = { textColor = new Color(0.92f, 0.9f, 0.8f) } };
                style.font = Font.CreateDynamicFontFromOSFont(new[] { "Menlo", "Consolas", "Courier New" }, 14);
            }
            style.fontSize = Mathf.Max(11, Mathf.RoundToInt(Screen.height / 48f));
            Vector2 size = style.CalcSize(new GUIContent(lines));
            float pad = style.fontSize * 0.6f;
            var rect = new Rect(Screen.width - size.x - pad * 3f, pad, size.x + pad * 2f, size.y + pad * 2f);
            GUI.Box(rect, GUIContent.none, boxStyle);
            GUI.Label(new Rect(rect.x + pad, rect.y + pad, size.x, size.y), lines, style);
        }

        private void OnDestroy()
        {
            if (background != null) Destroy(background);
        }
    }
}
