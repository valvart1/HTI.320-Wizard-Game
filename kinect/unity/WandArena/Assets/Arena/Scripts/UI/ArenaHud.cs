using System.Globalization;
using KinectWand;
using UnityEngine;
using UnityEngine.UI;

namespace WandArena
{
    /// <summary>
    /// The heads-up display (a Screen Space Overlay canvas built by ArenaSceneBuilder, drawn after the
    /// post-processing so it stays crisp):
    ///  - status chip, top left: bridge connection, sensor and player state, render fps
    ///  - spell bar, bottom centre: four rune icons with their gesture names; the last cast one stays lit,
    ///    a caption says what was recognized ("BOLT · thrust · 91 %") or why a cast fizzled
    ///  - fake-mode help while the mouse and keyboard drive the wand
    ///  - a toast when the wand is not tracked, the sensor stalls or nobody stands in front of it
    ///  - a warning, top centre, while the live Kinect runs slowly (see UpdateKinectWarning)
    ///  - the bridge line turns amber if WandBridge speaks another protocol version than this game
    /// Texts are only rebuilt when something changed (twice a second at most), so the HUD does not allocate
    /// every frame. -arena-no-hud hides it; H toggles it.
    /// </summary>
    public class ArenaHud : MonoBehaviour
    {
        private static readonly string[] SpellNames = { "bolt", "shield", "lightning", "levitate" };
        private const string LabelColor = "#8FA0BD";
        private const string WarningColor = "#FFB347";
        private const float KinectRecoverSeconds = 2f;   // the Kinect warning hides after this long back at full speed

        [Header("Scene references")]
        public Canvas canvas;
        public SpellDirector director;
        public SpellPalette palette;

        [Header("Status chip")]
        public Image bridgeDot;
        public Text bridgeText;
        public Text sensorText;
        public Text renderText;

        [Header("Spell bar (order: bolt, shield, lightning, levitate)")]
        public RawImage[] icons;
        public Text[] gestureLabels;
        public Text[] keyBadges;
        public Text caption;
        public Text toast;
        public Text help;

        [Header("Slow Kinect warning, top centre")]
        [Tooltip("Shown while the live Kinect runs slowly (hidden in the saved scene).")]
        public GameObject kinectWarning;
        public Text kinectWarningText;
        [Tooltip("Warn when WandBridge reports fewer Kinect frames per second than this (normal: 30)...")]
        public float slowKinectFps = 24f;
        [Tooltip("...for this many seconds in a row.")]
        public float slowKinectSeconds = 3f;

        [Header("Colours")]
        public Color connectedColor = new Color(0.42f, 1f, 0.6f);
        public Color disconnectedColor = new Color(1f, 0.7f, 0.28f);
        public Color ashColor = new Color(0.62f, 0.6f, 0.57f);

        private WandInput wand;
        private float refreshTimer;
        private int statusKey = -1, renderKey = -1;
        private string statusSensor = "";
        private string toastShown = "";
        private bool kinectSlow;               // the latest Kinect fps is below slowKinectFps
        private float kinectSlowChangedAt;     // when kinectSlow last changed (unscaled time)
        private bool kinectWarningShown;
        private int kinectWarningFps = -1;
        private bool helpShown = true;

        private int litIcon = -1;
        private readonly float[] punch = new float[4];
        private int flickerIcon = -1;
        private float flickerUntil;
        private Color captionColor = Color.white;
        private float captionAge = 100f;

        private void Awake()
        {
            if (ArenaCommandLine.NoHud) canvas.enabled = false;
        }

        private void Start()
        {
            wand = WandInput.Instance;
            if (director != null)
            {
                director.SpellResolved += OnSpell;
                director.Fizzled += OnFizzle;
            }
            caption.text = "";
            toast.text = "";
            if (kinectWarning != null) kinectWarning.SetActive(false);
            for (int i = 0; i < icons.Length; i++) icons[i].color = IconColor(i, 0.45f);
            Refresh();
        }

        private void OnDestroy()
        {
            if (director == null) return;
            director.SpellResolved -= OnSpell;
            director.Fizzled -= OnFizzle;
        }

        private Color IconColor(int index, float alpha)
        {
            Color c = palette.SpellTint(SpellNames[index]).color;
            // Lift dark hues a little so the icons read on the dark floor.
            c = Color.Lerp(c, Color.white, 0.25f);
            c.a = alpha;
            return c;
        }

        private void OnSpell(string spell, string gesture, float confidence, ArenaTarget target)
        {
            int index = System.Array.IndexOf(SpellNames, spell);
            if (index < 0) return;
            litIcon = index;
            punch[index] = 1f;
            captionColor = IconColor(index, 1f);
            captionAge = 0f;
            caption.text = string.Format(CultureInfo.InvariantCulture, "{0} · {1} · {2:0} %",
                spell.ToUpperInvariant(), gesture.Replace('_', ' '), confidence * 100f);
        }

        private void OnFizzle(string reason, string best)
        {
            litIcon = -1;
            captionColor = ashColor;
            captionAge = 0f;
            caption.text = "fizzle · " + reason.Replace('_', ' ') +
                           (best.Length > 0 ? " (closest: " + best.Replace('_', ' ') + ")" : "");
            flickerIcon = ArenaAssets.SpellGlyph(best);
            flickerUntil = Time.unscaledTime + 0.5f;
        }

        private void Update()
        {
            if (!canvas.enabled) return;
            float dt = Time.unscaledDeltaTime;

            // Icons: the last cast spell stays lit; a cast punches its icon; a fizzle flickers the closest one.
            for (int i = 0; i < icons.Length; i++)
            {
                punch[i] = Mathf.MoveTowards(punch[i], 0f, dt * 4f);
                float alpha = i == litIcon ? 1f : 0.45f;
                if (i == flickerIcon && Time.unscaledTime < flickerUntil)
                    alpha = Mathf.PerlinNoise(Time.unscaledTime * 30f, 0.5f) > 0.5f ? 0.9f : 0.2f;
                icons[i].color = IconColor(i, alpha);
                float scale = 1f + 0.3f * punch[i] * punch[i];
                icons[i].rectTransform.localScale = new Vector3(scale, scale, 1f);
            }

            // The caption stays readable but steps back after two seconds.
            captionAge += dt;
            Color c = captionColor;
            c.a = Mathf.Lerp(1f, 0.6f, Mathf.Clamp01((captionAge - 2f) / 0.5f));
            caption.color = c;

            refreshTimer -= dt;
            if (refreshTimer <= 0f)
            {
                refreshTimer = 0.5f;
                Refresh();
            }
        }

        /// <summary>Rebuilds the texts whose content changed.</summary>
        private void Refresh()
        {
            if (wand == null) return;
            bool connected = wand.IsConnected, tracked = wand.IsTracked, present = wand.PlayerPresent, fake = wand.IsFakeActive;
            bool versionMismatch = wand.IsVersionMismatch;
            string sensor = wand.SensorStatus;
            int bridgeFps = Mathf.RoundToInt(wand.BridgeFps);

            int key = (connected ? 1 : 0) | (tracked ? 2 : 0) | (present ? 4 : 0) | (fake ? 8 : 0) | (versionMismatch ? 16 : 0) | (bridgeFps << 5);
            if (key != statusKey || sensor != statusSensor)
            {
                statusKey = key;
                statusSensor = sensor;
                bridgeDot.color = connected && !versionMismatch ? connectedColor : disconnectedColor;
                bridgeText.text = "<color=" + LabelColor + ">Bridge:</color> " + (connected ? "connected" : fake ? "not connected (fake input)" : "not connected") +
                                  (versionMismatch
                                      ? " · <color=" + WarningColor + ">protocol \"" + wand.BridgeVersion + "\", game expects \"" + WandInput.ProtocolVersion + "\"</color>"
                                      : "");
                sensorText.text = connected
                    ? string.Format(CultureInfo.InvariantCulture,
                        "<color={0}>Sensor:</color> {1} · Kinect {2} fps · <color={0}>Player:</color> {3} · {4}",
                        LabelColor, sensor, bridgeFps, present ? "yes" : "no", tracked ? "tracked" : "untracked")
                    : "<color=" + LabelColor + ">Sensor:</color> – · start WandBridge.exe to use the Kinect";

                if (fake != helpShown)
                {
                    helpShown = fake;
                    help.enabled = fake;
                    foreach (Text badge in keyBadges) badge.enabled = fake;
                }

                string message = "";
                if (connected && !present) message = "step in front of the sensor";
                else if (connected && sensor == "unavailable") message = "sensor stalled, waiting";
                else if (connected && !tracked) message = "wand not tracked";
                if (message != toastShown)
                {
                    toastShown = message;
                    toast.text = message;
                }
            }

            UpdateKinectWarning();

            ArenaDiagnostics diagnostics = ArenaDiagnostics.Instance;
            if (diagnostics == null) return;
            int fps = Mathf.RoundToInt(diagnostics.Fps), low = Mathf.RoundToInt(diagnostics.Low1);
            int lost = wand.Receiver != null ? wand.Receiver.DroppedCount : 0;
            int render = fps | (low << 10) | (lost << 20);
            if (render != renderKey)
            {
                renderKey = render;
                renderText.text = string.Format(CultureInfo.InvariantCulture,
                    "<color={0}>Render</color> {1} fps{2} · <color={0}>lost</color> {3}",
                    LabelColor, fps, low > 0 ? " (1 % low " + low.ToString(CultureInfo.InvariantCulture) + ")" : "", lost);
            }
        }

        /// <summary>
        /// On this laptop, full-screen rendering starves the Kinect runtime's GPU work and the sensor delivers
        /// fewer frames, which makes tracking and gestures worse. Warn once WandBridge has reported fewer than
        /// slowKinectFps for slowKinectSeconds; hide the warning when the rate has been back up for
        /// KinectRecoverSeconds, so a rate that wavers around the limit does not make it blink.
        /// Only a live Kinect counts: a replay's rate says nothing about this machine, and a stalled sensor
        /// ("unavailable") has its own toast. Changes are logged ("[WandArena] Kinect slowed down ...").
        /// </summary>
        private void UpdateKinectWarning()
        {
            bool live = wand.IsConnected && wand.SensorStatus == "ok" && wand.BridgeFps > 0f;
            bool slow = live && wand.BridgeFps < slowKinectFps;
            float now = Time.unscaledTime;
            if (slow != kinectSlow)
            {
                kinectSlow = slow;
                kinectSlowChangedAt = now;
            }
            float steady = now - kinectSlowChangedAt;   // seconds the rate has stayed on this side of the limit

            bool show;
            if (!live) show = false;
            else if (slow) show = kinectWarningShown || steady >= slowKinectSeconds;
            else show = kinectWarningShown && steady < KinectRecoverSeconds;

            int fps = Mathf.RoundToInt(wand.BridgeFps);
            if (show && slow && fps != kinectWarningFps)
            {
                kinectWarningFps = fps;
                if (kinectWarningText != null)
                {
                    kinectWarningText.text = string.Format(CultureInfo.InvariantCulture,
                        "<b>Kinect slowed down ({0} fps):</b>\nmake the game window smaller or close other programs", fps);
                }
            }

            if (show == kinectWarningShown) return;
            kinectWarningShown = show;
            if (kinectWarning != null) kinectWarning.SetActive(show);
            Debug.Log(show
                ? string.Format(CultureInfo.InvariantCulture, "[WandArena] Kinect slowed down: {0} fps for {1:0} s, warning shown", fps, steady)
                : string.Format(CultureInfo.InvariantCulture, "[WandArena] Kinect warning hidden ({0})",
                                live ? fps.ToString(CultureInfo.InvariantCulture) + " fps" : "sensor " + wand.SensorStatus));
            if (!show) kinectWarningFps = -1;
        }
    }
}
