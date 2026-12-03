using System;
using System.Globalization;
using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// Logging for automated runs and the HUD's fps numbers.
    ///   [WandArena] Started: ...           once at startup (Unity version, GPU, resolution, quality level)
    ///   [WandArena] Ready                  logged by ArenaBootstrap after the start fade and prewarm
    ///   [WandArena] fps avg=.. low1=..     every 5 s with -arena-fps-log
    ///   [WandArena] SUMMARY ...            at quit, covering Ready to quit
    /// low1 is the fps of the mean of the slowest 1 % of frames. Everything uses unscaled time, so hit-stop
    /// (Time.timeScale) does not disturb it. -arena-quit-after is handled here too.
    /// </summary>
    public class ArenaDiagnostics : MonoBehaviour
    {
        private const float WindowSeconds = 5f;
        private const int MaxFrames = 1 << 17;

        public static ArenaDiagnostics Instance { get; private set; }

        /// <summary>Average fps over the last half second (for the HUD).</summary>
        public float Fps { get; private set; }

        /// <summary>1 % low of the last complete 5 s window (0 until the first window ends).</summary>
        public float Low1 { get; private set; }

        private readonly float[] windowFrames = new float[4096];
        private int windowCount;
        private float windowTime;
        private float[] allFrames;        // every frame time since Ready, for the summary
        private int allCount;
        private double allTime;
        private bool ready;
        private float startTime;
        private float hudTime;
        private int hudFrames;
        private bool summaryLogged;

        private void Awake()
        {
            Instance = this;
            startTime = Time.realtimeSinceStartup;
            allFrames = new float[MaxFrames];
        }

        private void Start()
        {
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[WandArena] Started: Unity {0}, GPU {1} ({2}), {3}x{4}, quality {5}",
                Application.unityVersion, SystemInfo.graphicsDeviceName, SystemInfo.graphicsDeviceType,
                Screen.width, Screen.height, QualityLadder.Level));
        }

        /// <summary>Called by ArenaBootstrap when the scene is on screen; frame statistics start here.</summary>
        public void MarkReady()
        {
            ready = true;
            windowCount = 0;
            windowTime = 0f;
            Debug.Log("[WandArena] Ready");
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            hudTime += dt;
            hudFrames++;
            if (hudTime >= 0.5f)
            {
                Fps = hudFrames / hudTime;
                hudTime = 0f;
                hudFrames = 0;
            }

            if (ready)
            {
                if (allCount < MaxFrames) allFrames[allCount++] = dt;
                allTime += dt;
                if (windowCount < windowFrames.Length) windowFrames[windowCount++] = dt;
                windowTime += dt;
                if (windowTime >= WindowSeconds) CloseWindow();
            }

            if (ArenaCommandLine.QuitAfter > 0f && Time.realtimeSinceStartup - startTime >= ArenaCommandLine.QuitAfter)
            {
                LogSummary();
                Application.Quit();
            }
        }

        private void CloseWindow()
        {
            float average = windowCount / windowTime;
            float slowest = windowFrames[0];
            for (int i = 1; i < windowCount; i++) slowest = Mathf.Max(slowest, windowFrames[i]);
            Low1 = LowOnePercent(windowFrames, windowCount);
            if (ArenaCommandLine.FpsLog)
            {
                Debug.Log(string.Format(CultureInfo.InvariantCulture,
                    "[WandArena] fps avg={0:0.0} low1={1:0.0} min={2:0.0} frames={3} t={4:0.0}",
                    average, Low1, 1f / Mathf.Max(slowest, 1e-5f), windowCount, allTime));
            }
            QualityLadder.ReportWindow(average);
            windowCount = 0;
            windowTime = 0f;
        }

        /// <summary>fps of the mean of the slowest 1 % of the frame times (sorts the array in place).</summary>
        private static float LowOnePercent(float[] frames, int count)
        {
            if (count == 0) return 0f;
            Array.Sort(frames, 0, count);
            int n = Mathf.Max(1, count / 100);
            float sum = 0f;
            for (int i = count - n; i < count; i++) sum += frames[i];
            return n / Mathf.Max(sum, 1e-5f);
        }

        private void LogSummary()
        {
            if (summaryLogged || !ready) return;
            summaryLogged = true;
            float average = allTime > 0.0 ? (float)(allCount / allTime) : 0f;
            float low = LowOnePercent(allFrames, allCount);
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[WandArena] SUMMARY avg={0:0.0} low1={1:0.0} frames={2} seconds={3:0.0} gpu={4}",
                average, low, allCount, allTime, SystemInfo.graphicsDeviceName));
        }

        private void OnApplicationQuit()
        {
            LogSummary();
        }
    }
}
