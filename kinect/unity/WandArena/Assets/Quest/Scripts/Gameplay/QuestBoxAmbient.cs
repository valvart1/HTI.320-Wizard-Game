using System.Collections;
using System.Diagnostics;
using System.Globalization;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace WandQuest
{
    /// <summary>
    /// The screen's colour for the wizard box's ambient light (a TV backlight: QuestArduino sends it as "BG r g b";
    /// -quest-box wizard, -quest-box-ambient on|off|log). QuestArduino adds this component to its own object at the
    /// start when the ambient light is on; without it nothing here runs.
    ///
    /// Every SampleSeconds (0.25 s) the finished frame (what the projector shows) is copied on the GPU at the end of
    /// the frame (ScreenCapture, as QuestRecorder does for every frame of a video), shrunk with one small blit to
    /// 320 x 180, whose mips average it down to 40 x 22 pixels, and that mip (3.5 KB) is read back asynchronously
    /// (AsyncGPUReadback, as the recorder: the game never waits for the GPU). Nothing is allocated per sample: the
    /// textures are made once (again only if the window's size changes) and the pixels are read in place.
    /// The HUD's band at the top of the screen (HudRows, the top 4 of the 22 rows, 18 %: the objective card and the
    /// boss's bars, orange, violet or blue by the spell) is left out, because its colours are not the scene's (with
    /// it the quiet yard read lavender). Which rows of the readback are the top: the same rule as QuestRecorder's
    /// flip (SystemInfo.graphicsUVStartsAtTop: on Direct3D and Metal the screen's copy lies top row first).
    ///
    /// The colour (plain functions; the self test checks them on synthetic pixels):
    ///   each pixel weighs (0.1 + luma) x (0.05 + saturation)^3: the coloured light counts (torchlight, the crystal's
    ///   teal, the dragon's fire, the dawn), the grey and white almost not (snow, clouds, stone, the flame's white core,
    ///   the white rune circle), so the fire's orange is not washed out to white, and black not at all;
    ///   the weighted mean's hue and saturation, brightened until its largest channel is 255,
    ///   times the screen's brightness clamp(mean luma x 3, 0.30, 1) (mean luma: the plain mean of every pixel's luma),
    ///   so a dark night stays a dim glow and the dawn is bright;
    ///   smoothed exponentially (time constant 0.5 s).
    /// Values are in gamma space (what the eye sees), 0-255. A black screen (the restart's fade) is black (0 0 0).
    /// A medium run's BG lines (24 Nov): the title moonlit blue (166 189 255), Act I's torchlight amber (hue 24-27), the
    /// crystal teal (hue 145-181), the yard in the dive blue (hue 231), the fight's breath flashes warm orange (hue 12-18,
    /// saturation 0.27-0.36, where the first weight, (0.1 + luma) x (0.3 + saturation), gave a near-white pink), the dawn
    /// gold (hue 36). Between the breaths the camera looks at the dragon on the ground: the braziers and the lit floor
    /// keep it a dim warm brown (hue 0-10), and a breath makes it brighter and more orange.
    /// </summary>
    public class QuestBoxAmbient : MonoBehaviour
    {
        /// <summary>How often the screen is sampled (seconds).</summary>
        public const float SampleSeconds = 0.25f;
        /// <summary>The smoothing's time constant (seconds).</summary>
        public const float SmoothSeconds = 0.5f;
        /// <summary>The brightness factor: mean luma times this ...</summary>
        public const float BrightnessGain = 3f;
        /// <summary>... never under this (a dark night is a dim glow, not off; 0.15 left dark scenes dark on the LED) and never over 1.</summary>
        public const float MinBrightness = 0.30f;
        /// <summary>A weighted mean whose largest channel is under this (0-1) is black: the restart's fade, not a hue.</summary>
        public const float BlackLevel = 2f / 255f;
        /// <summary>The small blit's size; its mip ReadMip (40 x 22) is read back.</summary>
        public const int ShrinkWidth = 320, ShrinkHeight = 180, ReadMip = 3;
        /// <summary>
        /// The readback's top rows left out: the HUD's band (the objective card, 14-132 px of 720, and the boss's bars;
        /// 4 of 22 rows = 18 % of the screen).
        /// </summary>
        public const int HudRows = 4;

        /// <summary>The running sums of one sample (plain data).</summary>
        public struct Sums
        {
            public float r, g, b;          // weighted channel sums, 0-1
            public float weight;           // the sum of the weights
            public float luma;             // the plain sum of the pixels' luma
            public int pixels;
        }

        // ---------------------------------------------------------------- the colour (plain functions)

        /// <summary>A pixel's luma (Rec. 601 on gamma values, 0-1).</summary>
        public static float Luma(float r, float g, float b) => 0.299f * r + 0.587f * g + 0.114f * b;

        /// <summary>A pixel's saturation (HSV: (max - min) / max; 0 for black), 0-1.</summary>
        public static float Saturation(float r, float g, float b)
        {
            float max = Mathf.Max(r, Mathf.Max(g, b));
            if (max <= 0f) return 0f;
            return (max - Mathf.Min(r, Mathf.Min(g, b))) / max;
        }

        /// <summary>
        /// A pixel's weight: (0.1 + luma) x (0.05 + saturation)^3. Lit, colourful pixels count most; grey and white
        /// (snow, stone, the flame's white core) almost not, so they cannot wash a coloured light out to white.
        /// </summary>
        public static float Weight(float r, float g, float b)
        {
            float s = 0.05f + Saturation(r, g, b);
            return (0.1f + Luma(r, g, b)) * s * s * s;
        }

        /// <summary>Adds one pixel (bytes 0-255, gamma) to the sums.</summary>
        public static void Add(ref Sums s, byte r8, byte g8, byte b8)
        {
            const float k = 1f / 255f;
            float r = r8 * k, g = g8 * k, b = b8 * k;
            float w = Weight(r, g, b);
            s.r += w * r;
            s.g += w * g;
            s.b += w * b;
            s.weight += w;
            s.luma += Luma(r, g, b);
            s.pixels++;
        }

        /// <summary>
        /// One sample's colour before smoothing (0-255, gamma): the weighted mean's hue and saturation with its largest
        /// channel at 255, times clamp(mean luma x 3, 0.30, 1). Black for no pixels or a black screen.
        /// </summary>
        public static Vector3 Target(Sums s)
        {
            if (s.pixels <= 0 || s.weight <= 0f) return Vector3.zero;
            var mean = new Vector3(s.r / s.weight, s.g / s.weight, s.b / s.weight);
            float max = Mathf.Max(mean.x, Mathf.Max(mean.y, mean.z));
            if (max < BlackLevel) return Vector3.zero;
            return mean * (255f / max * Brightness(s.luma / s.pixels));
        }

        /// <summary>The brightness factor of a screen whose mean luma is this: clamp(luma x 3, 0.30, 1).</summary>
        public static float Brightness(float meanLuma) => Mathf.Clamp(meanLuma * BrightnessGain, MinBrightness, 1f);

        /// <summary>Exponential smoothing: 'current' moves toward 'target' as dt seconds pass (time constant 0.5 s).</summary>
        public static Vector3 Smooth(Vector3 current, Vector3 target, float dt)
        {
            float a = 1f - Mathf.Exp(-Mathf.Max(0f, dt) / SmoothSeconds);
            return current + (target - current) * a;
        }

        /// <summary>A colour as whole numbers 0-255.</summary>
        public static Vector3Int Round(Vector3 c) =>
            new Vector3Int(Mathf.Clamp(Mathf.RoundToInt(c.x), 0, 255), Mathf.Clamp(Mathf.RoundToInt(c.y), 0, 255), Mathf.Clamp(Mathf.RoundToInt(c.z), 0, 255));

        /// <summary>True when some channel differs by at least 'threshold' (or 'last' is unset: a negative channel).</summary>
        public static bool Changed(Vector3Int now, Vector3Int last, int threshold)
        {
            if (last.x < 0 || last.y < 0 || last.z < 0) return true;
            return Mathf.Abs(now.x - last.x) >= threshold || Mathf.Abs(now.y - last.y) >= threshold || Mathf.Abs(now.z - last.z) >= threshold;
        }

        /// <summary>The box's command: "BG r g b" (decimal, single spaces).</summary>
        public static string Command(Vector3Int c) =>
            string.Format(CultureInfo.InvariantCulture, "BG {0} {1} {2}", c.x, c.y, c.z);

        /// <summary>The unsmoothed colour of RGBA pixels (4 bytes a pixel; the self test's synthetic screens), every row counted.</summary>
        public static Vector3 Measure(byte[] rgba) => Measure(rgba, 1, 0, true);

        /// <summary>
        /// The unsmoothed colour of a 'width' pixels wide RGBA image without the HUD's band: its 'hudRows' top rows,
        /// which are the first rows when 'topRowFirst', else the last (the self test's synthetic screens).
        /// </summary>
        public static Vector3 Measure(byte[] rgba, int width, int hudRows, bool topRowFirst)
        {
            var s = new Sums();
            if (rgba == null) return Target(s);
            int stride = Mathf.Max(1, width) * 4, rows = rgba.Length / stride;
            for (int y = 0; y < rows; y++)
            {
                if (InHud(y, rows, hudRows, topRowFirst)) continue;
                for (int i = y * stride; i < (y + 1) * stride; i += 4) Add(ref s, rgba[i], rgba[i + 1], rgba[i + 2]);
            }
            return Target(s);
        }

        /// <summary>
        /// Whether row 'row' of 'rows' (in memory order) lies in the HUD's band at the top of the screen: the first
        /// 'hudRows' when the top row comes first (Direct3D, Metal: SystemInfo.graphicsUVStartsAtTop), else the last.
        /// Never every row: at least one row is always measured.
        /// </summary>
        public static bool InHud(int row, int rows, int hudRows, bool topRowFirst)
        {
            int band = Mathf.Clamp(hudRows, 0, Mathf.Max(0, rows - 1));
            return topRowFirst ? row < band : row >= rows - band;
        }

        // ---------------------------------------------------------------- the sampler

        /// <summary>True once the first sample has arrived.</summary>
        public bool HasColour { get; private set; }

        /// <summary>The smoothed colour, 0-255 (gamma).</summary>
        public Vector3Int Colour { get; private set; }

        /// <summary>The last sample's colour before smoothing.</summary>
        public Vector3 LastTarget { get; private set; }

        /// <summary>The samples so far (it grows with every new colour: QuestArduino reads each one once).</summary>
        public int Samples { get; private set; }

        /// <summary>
        /// The main thread's time per sample (the capture, the blit, the request and reading the pixels), ms, after the
        /// first; the first (FirstMs) also makes the textures.
        /// </summary>
        public double AverageMs => Samples > 1 ? totalTicks * 1000.0 / Stopwatch.Frequency / (Samples - 1) : 0.0;
        public double MaxMs => maxTicks * 1000.0 / Stopwatch.Frequency;
        public double FirstMs { get; private set; }

        private static bool announced;
        private bool topRowFirst;                   // the readback's first row is the screen's top (QuestRecorder's flip rule)
        private RenderTexture grab;                 // the screen as ScreenCapture copies it
        private RenderTexture shrink;               // 320 x 180 with mips
        private AsyncGPUReadbackRequest request;
        private bool pending;
        private float nextAt;
        private float capturedAt, lastCapturedAt = -1f;
        private long sampleTicks, totalTicks, maxTicks;
        private Vector3 smoothed;
        private int failed;
        private Coroutine routine;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            announced = false;
        }

        /// <summary>Whether this player can sample the screen (no GPU in -nographics: then the light stays off).</summary>
        public static bool Supported(out string why)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) { why = "no graphics device"; return false; }
            if (!SystemInfo.supportsAsyncGPUReadback) { why = "no asynchronous GPU readback on " + SystemInfo.graphicsDeviceType; return false; }
            why = "";
            return true;
        }

        private void OnEnable()
        {
            if (!Supported(out string why))
            {
                Debug.Log("[Quest] box ambient: cannot sample the screen here (" + why + "); no BG");
                enabled = false;
                return;
            }
            nextAt = Time.unscaledTime;
            topRowFirst = SystemInfo.graphicsUVStartsAtTop;
            routine = StartCoroutine(Run());
        }

        private void OnDisable()
        {
            if (routine != null) StopCoroutine(routine);
            routine = null;
        }

        private void OnDestroy()
        {
            // Never wait for a pending readback here: its copy was issued with the request, and nothing reads it any more.
            pending = false;
            Release(ref grab);
            Release(ref shrink);
        }

        private static void Release(ref RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            Destroy(rt);
            rt = null;
        }

        private IEnumerator Run()
        {
            var endOfFrame = new WaitForEndOfFrame();
            while (true)
            {
                if (pending || Time.unscaledTime < nextAt)
                {
                    yield return null;
                    continue;
                }
                yield return endOfFrame;            // the frame is finished, the HUD drawn over it (its band is left out)
                Capture();
            }
        }

        private void Capture()
        {
            long start = Stopwatch.GetTimestamp();
            float now = Time.unscaledTime;
            nextAt += SampleSeconds;
            if (nextAt <= now) nextAt = now + SampleSeconds;
            int width = Mathf.Max(1, Screen.width), height = Mathf.Max(1, Screen.height);
            if (grab == null || grab.width != width || grab.height != height)
            {
                Release(ref grab);
                Release(ref shrink);
                grab = new RenderTexture(width, height, 0) { name = "QuestBoxAmbient screen" };   // as QuestRecorder's
                grab.Create();
                // The small one has the screen copy's sRGB-ness, so the blit and the mips keep its bytes (gamma).
                var desc = new RenderTextureDescriptor(ShrinkWidth, ShrinkHeight,
                    grab.sRGB ? GraphicsFormat.R8G8B8A8_SRGB : GraphicsFormat.R8G8B8A8_UNorm, 0, ReadMip + 1)
                {
                    useMipMap = true,
                    autoGenerateMips = false,
                };
                shrink = new RenderTexture(desc) { name = "QuestBoxAmbient shrink", filterMode = FilterMode.Bilinear };
                shrink.Create();
                if (!announced)
                {
                    announced = true;
                    Debug.Log(string.Format(CultureInfo.InvariantCulture,
                        "[Quest] box ambient: sampling the screen every {0} s ({1}x{2} -> {3}x{4} -> {5}x{6}, async readback; the HUD's top {7} rows left out, {8} in memory)",
                        SampleSeconds, width, height, ShrinkWidth, ShrinkHeight, ShrinkWidth >> ReadMip, ShrinkHeight >> ReadMip,
                        HudRows, topRowFirst ? "the first" : "the last"));
                }
            }
            ScreenCapture.CaptureScreenshotIntoRenderTexture(grab);
            Graphics.Blit(grab, shrink);
            shrink.GenerateMips();
            request = AsyncGPUReadback.Request(shrink, ReadMip);
            pending = true;
            capturedAt = now;
            sampleTicks = Stopwatch.GetTimestamp() - start;
        }

        private void Update()
        {
            if (!pending) return;
            if (!request.done)
            {
                // A readback that never arrives (a device hiccup) must not stop the sampling for good: drop it.
                if (Time.unscaledTime - capturedAt > 2f)
                {
                    pending = false;
                    if (failed++ == 0) Debug.LogWarning("[Quest] box ambient: a GPU readback did not arrive within 2 s (dropped)");
                }
                return;
            }
            pending = false;
            if (request.hasError)
            {
                if (failed++ == 0) Debug.LogWarning("[Quest] box ambient: a GPU readback failed (the colour keeps its last value)");
                return;
            }
            long start = Stopwatch.GetTimestamp();
            NativeArray<byte> data = request.GetData<byte>();
            var s = new Sums();
            int stride = Mathf.Max(1, request.width) * 4, rows = data.Length / stride;
            for (int y = 0; y < rows; y++)
            {
                if (InHud(y, rows, HudRows, topRowFirst)) continue;
                for (int i = y * stride, end = i + stride; i < end; i += 4) Add(ref s, data[i], data[i + 1], data[i + 2]);
            }
            Vector3 target = Target(s);
            LastTarget = target;
            float dt = lastCapturedAt < 0f ? 0f : Mathf.Clamp(capturedAt - lastCapturedAt, 0f, 2f);
            smoothed = HasColour ? Smooth(smoothed, target, dt) : target;
            lastCapturedAt = capturedAt;
            Colour = Round(smoothed);
            HasColour = true;
            long ticks = sampleTicks + Stopwatch.GetTimestamp() - start;
            if (Samples == 0) FirstMs = ticks * 1000.0 / Stopwatch.Frequency;
            else
            {
                totalTicks += ticks;
                if (ticks > maxTicks) maxTicks = ticks;
            }
            Samples++;
        }
    }
}
