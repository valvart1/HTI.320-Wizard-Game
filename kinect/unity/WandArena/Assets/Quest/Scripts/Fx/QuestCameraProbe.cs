using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// Test switches for the camera at a low frame rate (QuestCameraSpringGuard). Only exists when one is given:
    ///   -quest-fps-cap &lt;n&gt;            run at n frames a second (Application.targetFrameRate, vsync off; wins over
    ///                                   ArenaBootstrap's 60). -quest-record &lt;dir&gt; -quest-record-fps &lt;n&gt; caps it too.
    ///   -quest-hitch &lt;s,s,...&gt;         one long frame (the game sleeps) at each of these seconds since the start
    ///   -quest-hitch-ms &lt;ms&gt;           how long each of those frames takes (default 500)
    ///   -quest-camera-kicks [s]         kicks the camera every s seconds (default 2) from 5 s on, in turn as a fizzle
    ///                                   (pitch -0.4), a barrier (fov 3), the portcullis (pitch 1.2), lightning (roll
    ///                                   1.2) and Ignite (the wand's recoil 0.06 m), each logged "[CameraProbe] kick"
    ///   -quest-camera-log &lt;file.csv&gt;    every frame: time, frame time, ShakePivot's pitch/yaw/roll (degrees, signed),
    ///                                   the field of view, the wand's recoil (m), whether the guard sub-stepped it;
    ///                                   "[CameraProbe]" summary lines every 10 s and at the end
    /// None of its lines start with "[Quest]", so the checks (b2-check.py, compare-act1.py) never see them.
    /// </summary>
    [DefaultExecutionOrder(1000)]   // after everything that moves the camera
    public class QuestCameraProbe : MonoBehaviour
    {
        private static QuestCameraProbe instance;

        private int fpsCap = -1;
        private readonly List<float> hitches = new List<float>();
        private int hitchMs = 500;
        private float kickEvery = -1f, nextKick = 5f;
        private int kickIndex;
        private string logPath;
        private StreamWriter log;
        private FieldInfo recoilField;
        private int lastGuarded;

        // summary
        private int frames, longFrames, broken;
        private float maxPitch, maxRoll, maxYaw, minFov = float.MaxValue, maxFov = float.MinValue, maxRecoil, maxDt;
        private float nextSummary = 10f;

        private static readonly string[] KickNames = { "fizzle pitch -0.4", "barrier fov 3", "portcullis pitch 1.2", "lightning roll 1.2", "ignite recoil 0.06" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (instance != null) return;
            string[] args = Environment.GetCommandLineArgs();
            bool wanted = false;
            foreach (string arg in args)
            {
                string a = arg.ToLowerInvariant();
                if (a == "-quest-fps-cap" || a == "-quest-hitch" || a == "-quest-camera-kicks" || a == "-quest-camera-log") wanted = true;
            }
            if (!wanted) return;
            var go = new GameObject(nameof(QuestCameraProbe));
            DontDestroyOnLoad(go);
            instance = go.AddComponent<QuestCameraProbe>();
            instance.Parse(args);
        }

        private void Parse(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string next = i + 1 < args.Length ? args[i + 1] : null;
                switch (args[i].ToLowerInvariant())
                {
                    case "-quest-fps-cap": fpsCap = (int)Number(next, -1f); break;
                    case "-quest-hitch":
                        if (next != null)
                            foreach (string part in next.Split(','))
                                if (float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out float at)) hitches.Add(at);
                        break;
                    case "-quest-hitch-ms": hitchMs = Mathf.Clamp((int)Number(next, 500f), 1, 5000); break;
                    case "-quest-camera-kicks":
                        kickEvery = next != null && !next.StartsWith("-", StringComparison.Ordinal) ? Mathf.Max(0.2f, Number(next, 2f)) : 2f;
                        break;
                    case "-quest-camera-log": logPath = next; break;
                }
            }
            hitches.Sort();
            recoilField = typeof(WandRig).GetField("recoil", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (!string.IsNullOrEmpty(logPath))
            {
                string folder = Path.GetDirectoryName(Path.GetFullPath(logPath));
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                log = new StreamWriter(logPath, false, new UTF8Encoding(false));
                log.WriteLine("frame,t,dt,pitch,yaw,roll,fov,recoil,guarded");
            }
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[CameraProbe] on: fps cap {0}, hitches {1} ({2} ms), kicks {3}, log {4}",
                fpsCap > 0 ? fpsCap.ToString(CultureInfo.InvariantCulture) : "none",
                hitches.Count > 0 ? string.Join(",", hitches.ConvertAll(h => h.ToString("0.##", CultureInfo.InvariantCulture))) : "none", hitchMs,
                kickEvery > 0f ? "every " + kickEvery.ToString("0.##", CultureInfo.InvariantCulture) + " s" : "none", logPath ?? "none"));
        }

        private static float Number(string text, float fallback)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : fallback;
        }

        private void Update()
        {
            if (fpsCap > 0)
            {
                if (QualitySettings.vSyncCount != 0) QualitySettings.vSyncCount = 0;
                if (Application.targetFrameRate != fpsCap) Application.targetFrameRate = fpsCap;
            }
            if (kickEvery > 0f && Time.unscaledTime >= nextKick && CameraFeedback.Instance != null)
            {
                CameraFeedback feedback = CameraFeedback.Instance;
                switch (kickIndex % KickNames.Length)
                {
                    case 0: feedback.KickPitch(-0.4f); break;
                    case 1: feedback.KickFov(3f); break;
                    case 2: feedback.KickPitch(1.2f); break;
                    case 3: feedback.KickRoll(1.2f); break;
                    case 4: if (WandRig.Instance != null) WandRig.Instance.Recoil(0.06f); break;
                }
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[CameraProbe] kick {0} at {1:0.000} (frame {2})", KickNames[kickIndex % KickNames.Length], Time.unscaledTime, Time.frameCount));
                kickIndex++;
                nextKick += kickEvery;
            }
        }

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            CameraFeedback feedback = CameraFeedback.Instance;
            if (feedback != null)
            {
                Vector3 e = feedback.transform.localEulerAngles;
                float pitch = Mathf.DeltaAngle(0f, e.x), yaw = Mathf.DeltaAngle(0f, e.y), roll = Mathf.DeltaAngle(0f, e.z);
                float fov = feedback.viewCamera != null ? feedback.viewCamera.fieldOfView : float.NaN;
                float recoil = WandRig.Instance != null && recoilField != null ? (float)recoilField.GetValue(WandRig.Instance) : 0f;
                bool guarded = QuestCameraSpringGuard.FramesGuarded != lastGuarded;
                lastGuarded = QuestCameraSpringGuard.FramesGuarded;
                Count(dt, pitch, yaw, roll, fov, recoil);
                if (log != null)
                {
                    log.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0},{1:0.0000},{2:0.0000},{3:G6},{4:G6},{5:G6},{6:G6},{7:G6},{8}",
                        Time.frameCount, Time.unscaledTime, dt, pitch, yaw, roll, fov, recoil, guarded ? 1 : 0));
                }
            }
            if (Time.unscaledTime >= nextSummary)
            {
                nextSummary += 10f;
                Summary("at " + Time.unscaledTime.ToString("0", CultureInfo.InvariantCulture) + " s");
            }
            if (hitches.Count > 0 && Time.unscaledTime >= hitches[0])
            {
                hitches.RemoveAt(0);
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[CameraProbe] hitch: this frame takes {0} ms more (at {1:0.000}, frame {2})", hitchMs, Time.unscaledTime, Time.frameCount));
                Thread.Sleep(hitchMs);
            }
        }

        private void Count(float dt, float pitch, float yaw, float roll, float fov, float recoil)
        {
            frames++;
            if (dt > 0.0343f) longFrames++;
            if (float.IsNaN(pitch) || float.IsNaN(roll) || float.IsNaN(fov) || float.IsInfinity(fov) || float.IsNaN(recoil)) { broken++; return; }
            maxDt = Mathf.Max(maxDt, dt);
            maxPitch = Mathf.Max(maxPitch, Mathf.Abs(pitch));
            maxYaw = Mathf.Max(maxYaw, Mathf.Abs(yaw));
            maxRoll = Mathf.Max(maxRoll, Mathf.Abs(roll));
            minFov = Mathf.Min(minFov, fov);
            maxFov = Mathf.Max(maxFov, fov);
            maxRecoil = Mathf.Max(maxRecoil, Mathf.Abs(recoil));
        }

        private void Summary(string when)
        {
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[CameraProbe] {0}: {1} frames, {2} over 34.3 ms (longest {3:0.0} ms), guarded {4}, max |pitch| {5:0.00} |yaw| {6:0.00} |roll| {7:0.00} deg, fov {8:0.00}..{9:0.00}, max |recoil| {10:0.000} m, broken {11}",
                when, frames, longFrames, maxDt * 1000f, QuestCameraSpringGuard.FramesGuarded, maxPitch, maxYaw, maxRoll,
                minFov == float.MaxValue ? 0f : minFov, maxFov == float.MinValue ? 0f : maxFov, maxRecoil, broken));
            if (log != null) log.Flush();
        }

        private void OnApplicationQuit()
        {
            Summary("end");
            if (log != null) { log.Dispose(); log = null; }
        }
    }
}
