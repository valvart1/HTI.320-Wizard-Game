using System;
using System.Globalization;
using KinectWand;
using UnityEngine;

namespace WandDemo
{
    /// <summary>
    /// For testing: writes one line per second to the log (Player.log in a build) with the number of UDP
    /// messages received per second and the bridge state, and quits by itself when the player is started
    /// with "-demo-quit-after &lt;seconds&gt;".
    /// </summary>
    public class DemoDiagnostics : MonoBehaviour
    {
        public const string QuitAfterArgument = "-demo-quit-after";

        private WandInput wand;
        private float quitAfter = -1f;
        private float startTime;
        private float lastLogTime;
        private int lastMessageCount;
        private int framesSinceLog;

        public void Init(WandInput wandInput)
        {
            wand = wandInput;
            startTime = Time.unscaledTime;
            lastLogTime = startTime;
            lastMessageCount = wand.Receiver != null ? wand.Receiver.MessageCount : 0;
            quitAfter = ReadQuitAfter();

            Debug.Log(Format("[WandDemo] Started after {6:0.0} s. Unity {0}, window {1}x{2}, runInBackground={3}, UDP port {4}{5}.",
                Application.unityVersion, Screen.width, Screen.height, Application.runInBackground,
                wand.Receiver != null ? wand.Receiver.Port : 0,
                quitAfter > 0f ? Format(", quitting after {0:0.#} s ({1})", quitAfter, QuitAfterArgument) : "",
                Time.realtimeSinceStartup));
        }

        private void Update()
        {
            if (wand == null) return;
            framesSinceLog++;
            float now = Time.unscaledTime;

            if (now - lastLogTime >= 1f) LogRates(now);

            if (quitAfter > 0f && now - startTime >= quitAfter)
            {
                quitAfter = -1f;
                Debug.Log("[WandDemo] " + QuitAfterArgument + " time reached, quitting.");
                Application.Quit();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#endif
            }
        }

        private void LogRates(float now)
        {
            float seconds = now - lastLogTime;
            WandReceiver receiver = wand.Receiver;
            int count = receiver != null ? receiver.MessageCount : 0;
            int received = count >= lastMessageCount ? count - lastMessageCount : count; // the count resets if the port changes
            Debug.Log(Format("[WandDemo] udp msgs/s: {0:0} (total {1}, lost {2}, bad {3}) | bridge: {4}, sensor {5}, " +
                             "{6:0.0} fps, player {7} | fake: {8} | render: {9:0} fps",
                received / seconds, count,
                receiver != null ? receiver.DroppedCount : 0,
                receiver != null ? receiver.MalformedCount : 0,
                wand.IsConnected ? "connected" : "not connected", wand.SensorStatus, wand.BridgeFps,
                wand.PlayerPresent ? "yes" : "no", wand.IsFakeActive ? "on" : "off",
                framesSinceLog / seconds));
            lastLogTime = now;
            lastMessageCount = count;
            framesSinceLog = 0;
        }

        /// <summary>The number after -demo-quit-after on the command line, or -1.</summary>
        private static float ReadQuitAfter()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], QuitAfterArgument, StringComparison.OrdinalIgnoreCase) &&
                    float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds) &&
                    seconds > 0f)
                {
                    return seconds;
                }
            }
            return -1f;
        }

        private static string Format(string format, params object[] args)
        {
            return string.Format(CultureInfo.InvariantCulture, format, args);
        }
    }
}
