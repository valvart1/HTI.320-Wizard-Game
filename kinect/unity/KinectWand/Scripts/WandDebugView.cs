using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;

namespace KinectWand
{
    /// <summary>
    /// Optional visualizer for development: draws the wand (a line from tip - direction * wandLength to the tip)
    /// and a short trail of the tip relative to an anchor Transform, plus an on-screen panel with the
    /// connection, sensor, player and the last spell or failed cast. Add it to any GameObject; place that
    /// object (or the anchor) where the player's shoulders should be in the scene, its blue +z axis facing
    /// the screen.
    /// </summary>
    [AddComponentMenu("Kinect Wand/Wand Debug View")]
    public class WandDebugView : MonoBehaviour
    {
        [Tooltip("The WandInput to show. Empty = WandInput.Instance.")]
        [SerializeField] private WandInput wandInput = null;

        [Tooltip("Stands for the player's shoulder center in the scene (+z toward the screen). Empty = this object.")]
        [SerializeField] private Transform anchor = null;

        [Tooltip("Multiplies the real-world meters, e.g. 2 = the wand moves twice as far in the scene.")]
        [SerializeField] private float scale = 1f;

        [Header("Wand")]
        [SerializeField] private bool showWand = true;
        [Tooltip("Length of the drawn wand, meters (before scale).")]
        [SerializeField] private float wandLength = 0.25f;
        [Tooltip("Line width in world units.")]
        [SerializeField] private float lineWidth = 0.015f;
        [SerializeField] private Color trackedColor = new Color(1f, 0.8f, 0.2f, 1f);
        [SerializeField] private Color untrackedColor = new Color(0.55f, 0.55f, 0.55f, 0.6f);

        [Header("Trail")]
        [SerializeField] private bool showTrail = true;
        [Tooltip("How many seconds of tip positions the trail shows.")]
        [SerializeField, Range(0.05f, 3f)] private float trailSeconds = 0.6f;

        [Header("Overlay")]
        [SerializeField] private bool showOverlay = true;
        [Tooltip("Seconds the last spell / failed cast stays visible while fading out.")]
        [SerializeField, Range(0.5f, 10f)] private float messageSeconds = 3f;
        [SerializeField, Range(8, 40)] private int fontSize = 14;

        private const int MaxTrailPoints = 256;

        private LineRenderer wandLine;
        private LineRenderer trailLine;
        private Material lineMaterial;
        private readonly List<Vector3> trailPoints = new List<Vector3>();
        private readonly List<float> trailTimes = new List<float>();

        private WandInput boundInput;   // the WandInput whose events we are subscribed to
        private string lastSpellText = "";
        private float lastSpellTime = float.NegativeInfinity;
        private string lastFailText = "";
        private float lastFailTime = float.NegativeInfinity;

        private GUIStyle boxStyle;
        private GUIStyle labelStyle;

        private void Awake()
        {
            lineMaterial = CreateLineMaterial();
            wandLine = CreateLine("Wand (debug view)");
            trailLine = CreateLine("Wand trail (debug view)");
        }

        private void OnDisable()
        {
            Unbind();
            trailPoints.Clear();
            trailTimes.Clear();
            if (wandLine != null) wandLine.enabled = false;
            if (trailLine != null) trailLine.enabled = false;
        }

        private void OnDestroy()
        {
            if (wandLine != null) Destroy(wandLine.gameObject);
            if (trailLine != null) Destroy(trailLine.gameObject);
            if (lineMaterial != null) Destroy(lineMaterial);
        }

        // LateUpdate: after game scripts have moved the anchor this frame.
        private void LateUpdate()
        {
            WandInput input = ResolveInput();
            Transform origin = anchor != null ? anchor : transform;
            // Only draw when there is a player whose wand we know (real or fake).
            bool hasWand = input != null && input.PlayerPresent && (input.IsConnected || input.IsFakeActive);

            UpdateWand(input, origin, hasWand);
            UpdateTrail(input, origin, hasWand);
        }

        private void UpdateWand(WandInput input, Transform origin, bool hasWand)
        {
            if (wandLine == null) return;
            wandLine.enabled = showWand && hasWand;
            if (!wandLine.enabled) return;

            Vector3 tip = input.GetWorldTip(origin, scale);
            Vector3 handle = origin.TransformPoint((input.WandPosition - input.WandDirection * wandLength) * scale);
            wandLine.positionCount = 2;
            wandLine.SetPosition(0, handle);
            wandLine.SetPosition(1, tip);
            wandLine.startWidth = lineWidth;
            wandLine.endWidth = lineWidth * 0.5f;
            Color color = input.IsTracked ? trackedColor : untrackedColor;
            wandLine.startColor = color;
            wandLine.endColor = color;
        }

        private void UpdateTrail(WandInput input, Transform origin, bool hasWand)
        {
            if (trailLine == null) return;
            float now = Time.unscaledTime;

            if (hasWand && input.IsTracked)
            {
                trailPoints.Add(input.GetWorldTip(origin, scale));
                trailTimes.Add(now);
            }

            // Forget points older than trailSeconds (and never keep more than MaxTrailPoints).
            int expired = 0;
            while (expired < trailTimes.Count &&
                   (now - trailTimes[expired] > trailSeconds || trailTimes.Count - expired > MaxTrailPoints))
            {
                expired++;
            }
            if (expired > 0)
            {
                trailPoints.RemoveRange(0, expired);
                trailTimes.RemoveRange(0, expired);
            }

            trailLine.enabled = showTrail && trailPoints.Count >= 2;
            if (!trailLine.enabled) return;

            trailLine.positionCount = trailPoints.Count;
            for (int i = 0; i < trailPoints.Count; i++) trailLine.SetPosition(i, trailPoints[i]);
            trailLine.startWidth = lineWidth * 0.1f; // oldest point: thin and transparent
            trailLine.endWidth = lineWidth * 0.5f;   // newest point (at the tip)
            trailLine.startColor = new Color(trackedColor.r, trackedColor.g, trackedColor.b, 0f);
            trailLine.endColor = trackedColor;
        }

        private void OnGUI()
        {
            if (!showOverlay) return;
            WandInput input = ResolveInput();
            EnsureStyles();

            GUILayout.BeginArea(new Rect(10f, 10f, 30f * fontSize + 20f, 20f * fontSize));
            GUILayout.BeginVertical(boxStyle);
            GUILayout.Label("<b>Kinect Wand</b>", labelStyle);

            if (input == null)
            {
                GUILayout.Label("<color=#ff6060>No active WandInput in the scene.</color>", labelStyle);
            }
            else
            {
                GUILayout.Label(input.IsConnected
                    ? "Bridge: <color=#70ff70>connected</color>"
                    : "Bridge: <color=#ff6060>not connected</color> (is WandBridge running?)", labelStyle);
                if (input.IsVersionMismatch)
                    GUILayout.Label("<color=#ffd040>Protocol version \"" + input.BridgeVersion + "\"</color>, this code expects \"" +
                                    WandInput.ProtocolVersion + "\"", labelStyle);
                if (input.IsFakeActive)
                    GUILayout.Label("<color=#ffd040>FAKE INPUT</color>: mouse = wand, keys 1-4 = spells, 0 = fail", labelStyle);

                GUILayout.Label("Sensor: " + input.SensorStatus +
                                "    fps: " + input.BridgeFps.ToString("0.0", CultureInfo.InvariantCulture), labelStyle);
                GUILayout.Label("Player: " + YesNo(input.PlayerPresent) +
                                "    tracked: " + YesNo(input.IsTracked) +
                                "    speed: " + input.Speed.ToString("0.00", CultureInfo.InvariantCulture) + " m/s",
                                labelStyle);

                WandReceiver receiver = input.Receiver;
                if (receiver != null)
                {
                    GUILayout.Label("UDP " + receiver.Port + (receiver.IsListening ? "" : " <color=#ff6060>(not listening)</color>") +
                                    "    messages: " + receiver.MessageCount +
                                    "    lost: " + receiver.DroppedCount +
                                    "    bad: " + receiver.MalformedCount, labelStyle);
                }

                FadingLabel("Spell: " + lastSpellText, lastSpellTime);
                FadingLabel("Failed: " + lastFailText, lastFailTime);
            }

            GUILayout.EndVertical();
            GUILayout.EndArea();
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>The WandInput to show; (re)subscribes to its events when it changes.</summary>
        private WandInput ResolveInput()
        {
            WandInput target = wandInput != null ? wandInput : WandInput.Instance;
            if (target != boundInput)
            {
                Unbind();
                if (target != null)
                {
                    target.SpellCast += OnSpellCast;
                    target.CastFailed += OnCastFailed;
                    boundInput = target;
                }
            }
            return target;
        }

        private void Unbind()
        {
            if (boundInput != null)
            {
                boundInput.SpellCast -= OnSpellCast;
                boundInput.CastFailed -= OnCastFailed;
            }
            boundInput = null;
        }

        private void OnSpellCast(string spell, string gesture, float confidence)
        {
            lastSpellText = spell + " (" + gesture + ", " +
                            Mathf.RoundToInt(confidence * 100f).ToString(CultureInfo.InvariantCulture) + "%)";
            lastSpellTime = Time.unscaledTime;
        }

        private void OnCastFailed(string reason, string best)
        {
            lastFailText = reason + (string.IsNullOrEmpty(best) ? "" : " (closest: " + best + ")");
            lastFailTime = Time.unscaledTime;
        }

        private void FadingLabel(string text, float since)
        {
            float age = Time.unscaledTime - since;
            if (age > messageSeconds) return;
            Color previous = GUI.color;
            GUI.color = new Color(previous.r, previous.g, previous.b, previous.a * (1f - age / messageSeconds));
            GUILayout.Label(text, labelStyle);
            GUI.color = previous;
        }

        private static string YesNo(bool value) => value ? "yes" : "no";

        private void EnsureStyles()
        {
            if (labelStyle != null && labelStyle.fontSize == fontSize) return;
            labelStyle = new GUIStyle(GUI.skin.label) { fontSize = fontSize, richText = true, wordWrap = false };
            boxStyle = new GUIStyle(GUI.skin.box) { padding = new RectOffset(10, 10, 8, 8) };
        }

        private LineRenderer CreateLine(string objectName)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 0;
            line.numCapVertices = 4;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            if (lineMaterial != null) line.sharedMaterial = lineMaterial;
            return line;
        }

        private static Material CreateLineMaterial()
        {
            // "Sprites/Default" is unlit, uses the line's vertex colors and works in every render pipeline.
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Hidden/Internal-Colored"); // last resort, also built in
            if (shader == null)
            {
                Debug.LogWarning("[WandDebugView] No line shader found; the wand will be drawn magenta.");
                return null;
            }
            return new Material(shader) { name = "WandDebugView lines" };
        }
    }
}
