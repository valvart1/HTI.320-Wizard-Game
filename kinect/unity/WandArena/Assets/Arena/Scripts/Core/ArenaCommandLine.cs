using System;
using System.Globalization;

namespace WandArena
{
    /// <summary>
    /// Command line switches of the player, parsed once:
    ///   -arena-quit-after &lt;s&gt;   quit by itself after this many seconds
    ///   -arena-fps-log          log average fps and 1 % low every 5 s (also removes the 60 fps cap)
    ///   -arena-no-hud           hide the HUD
    ///   -arena-mute             no sound (nothing is synthesised)
    ///   -arena-volume &lt;0..1&gt;   master volume (default 0.8)
    ///   -arena-shake &lt;0..1&gt;    scale camera shake (0 = none)
    ///   -arena-reduce-flash     one lightning flash instead of three, half as bright
    ///   -arena-quality &lt;0..6&gt;  start at this step of the quality ladder (0 = best)
    ///   -arena-exposure &lt;ev&gt;   brighten or darken the picture (also keys [ and ])
    ///   -arena-lefthanded       mirror the wand rig for a left-handed player
    /// </summary>
    public static class ArenaCommandLine
    {
        public static readonly float QuitAfter = -1f;
        public static readonly bool FpsLog;
        public static readonly bool NoHud;
        public static readonly bool Mute;
        public static readonly float Volume = -1f;    // -1 = the default
        public static readonly float Shake = 1f;
        public static readonly bool ReduceFlash;
        public static readonly int Quality = -1;      // -1 = the default level
        public static readonly float Exposure;
        public static readonly bool LeftHanded;

        static ArenaCommandLine()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string next = i + 1 < args.Length ? args[i + 1] : null;
                switch (args[i].ToLowerInvariant())
                {
                    case "-arena-quit-after": QuitAfter = ParseFloat(next, -1f); break;
                    case "-arena-fps-log": FpsLog = true; break;
                    case "-arena-no-hud": NoHud = true; break;
                    case "-arena-mute": Mute = true; break;
                    case "-arena-volume": Volume = Math.Max(0f, Math.Min(1f, ParseFloat(next, -1f))); break;
                    case "-arena-shake": Shake = Math.Max(0f, Math.Min(1f, ParseFloat(next, 1f))); break;
                    case "-arena-reduce-flash": ReduceFlash = true; break;
                    case "-arena-quality": Quality = (int)ParseFloat(next, -1f); break;
                    case "-arena-exposure": Exposure = ParseFloat(next, 0f); break;
                    case "-arena-lefthanded": LeftHanded = true; break;
                }
            }
        }

        // Invariant culture: the laptop's locale uses a decimal comma.
        private static float ParseFloat(string text, float fallback)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : fallback;
        }
    }
}
