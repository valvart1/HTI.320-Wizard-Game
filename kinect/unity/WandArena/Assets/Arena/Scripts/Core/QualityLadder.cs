using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WandArena
{
    /// <summary>
    /// Trades looks for speed in fixed steps. Level 0 is the full picture; each step removes the next most
    /// expensive thing. -arena-quality N starts at level N. Without that switch (and without -arena-fps-log,
    /// which wants stable numbers) the ladder also steps down by itself when a 5 s window averages under
    /// 40 fps. It never steps up again.
    ///   1  MSAA 4x -> 2x
    ///   2  planar reflection at one third resolution, every second frame
    ///   3  shadow map 2048 -> 1024
    ///   4  bloom from a quarter-resolution image
    ///   5  half the light-shaft slices and dust
    ///   6  no planar reflection (the floor uses the environment cubemap), render scale 0.85
    /// </summary>
    public static class QualityLadder
    {
        public const int MaxLevel = 6;
        public const int DefaultLevel = 0;
        private const float StepDownBelowFps = 40f;

        public static int Level { get; private set; }

        /// <summary>Raised after the level changed, so effects can adapt (shafts, dust, reflection).</summary>
        public static event System.Action<int> LevelChanged;

        private static bool automatic;
        private static int slowWindows;

        public static void Initialize()
        {
            int requested = ArenaCommandLine.Quality;
            automatic = requested < 0 && !ArenaCommandLine.FpsLog;
            Level = -1;
            Apply(Mathf.Clamp(requested < 0 ? DefaultLevel : requested, 0, MaxLevel));
        }

        /// <summary>ArenaDiagnostics reports each 5 s window's average fps.</summary>
        public static void ReportWindow(float averageFps)
        {
            if (!automatic || Level >= MaxLevel) return;
            slowWindows = averageFps < StepDownBelowFps ? slowWindows + 1 : 0;
            if (slowWindows < 2) return;   // two slow windows in a row: not just a hiccup
            slowWindows = 0;
            Apply(Level + 1);
        }

        private static void Apply(int level)
        {
            if (level == Level) return;
            Level = level;

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.msaaSampleCount = level >= 1 ? 2 : 4;
                urp.mainLightShadowmapResolution = level >= 3 ? 1024 : 2048;
                urp.renderScale = level >= 6 ? 0.85f : 1f;
            }
            Debug.Log("[WandArena] quality level " + level);
            LevelChanged?.Invoke(level);
        }

        // What the other systems ask.
        public static bool ReflectionEnabled => Level < 6;
        public static int ReflectionDivisor => Level >= 2 ? 3 : 2;       // of the screen resolution
        public static int ReflectionFrameInterval => Level >= 2 ? 2 : 1;
        public static bool BloomQuarter => Level >= 4;
        public static bool HalfAtmosphere => Level >= 5;
    }
}
