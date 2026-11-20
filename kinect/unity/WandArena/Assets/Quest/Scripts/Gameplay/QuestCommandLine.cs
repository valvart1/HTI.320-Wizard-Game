using System;
using System.Globalization;

namespace WandQuest
{
    /// <summary>
    /// The quest's command line switches, parsed once at start (the arena's -arena-* switches are in
    /// ArenaCommandLine and keep working):
    ///   -quest-autopilot               the game plays itself (QuestAutopilot) and quits 6 s after the victory
    ///   -quest-autopilot-delay &lt;s&gt;     pause at each station before the autopilot aims (default 3)
    ///   -quest-autopilot-mistakes      first a wrong spell at the lantern and a cast beside the barrier (fizzle, hint)
    ///   -quest-autopilot-trouble       Kinect trouble on the way: the player leaves while steering, a lost result, a sensor stall
    ///   -quest-autopilot-stuck         a player who cannot do the gestures: the help times are cut to a fifth and
    ///                                  the help solves the obstacles (near miss, any gesture, by itself); also
    ///                                  steers the plank only roughly and casts just before the camera arrives
    ///   -quest-autopilot-loop          do not quit after the victory: restart and play again
    ///   -quest-autopilot-shots &lt;dir&gt;   also save a screenshot of every beat into this folder
    ///   -quest-victory-seconds &lt;s&gt;     how long the victory holds before the quest restarts (default 14)
    ///   -quest-ignore-bridge           listen on a private port, so a running WandBridge is not heard and fake mode
    ///                                  (mouse = wand, keys 1-4 and 0) can be tested without stopping the bridge
    ///   -quest-loopback                listen on 127.0.0.1 only (QuestTestNetwork). The autopilot and
    ///                                  -quest-ignore-bridge imply it; Tools/quest-smoke adds it to every test run
    ///   -quest-record &lt;dir&gt;           record a video into this folder (QuestRecorder): every frame as a JPG (the HUD
    ///                                  included), frames.txt (when each was shown) and the sound (audio.wav)
    ///   -quest-record-fps &lt;n&gt;          the video's frame rate, which the game then runs at (default 60)
    /// Numbers use the invariant culture ("2.5"): the laptop's own locale writes a decimal comma.
    /// </summary>
    public static class QuestCommandLine
    {
        /// <summary>The switches of one run.</summary>
        public struct Settings
        {
            public bool autopilot;
            public float autopilotDelay;
            public bool autopilotMistakes;
            public bool autopilotTrouble;
            public bool autopilotStuck;
            public bool autopilotLoop;
            public string autopilotShots;    // "" = no screenshots
            public float victorySeconds;
            public bool ignoreBridge;
            public bool loopback;
            public string record;            // "" = no recording
            public int recordFps;
        }

        /// <summary>The switches this player was started with.</summary>
        public static readonly Settings Current = Parse(Environment.GetCommandLineArgs());

        public static bool Autopilot => Current.autopilot;
        public static float AutopilotDelay => Current.autopilotDelay;
        public static bool AutopilotMistakes => Current.autopilotMistakes;
        public static bool AutopilotTrouble => Current.autopilotTrouble;
        public static bool AutopilotStuck => Current.autopilotStuck;
        public static bool AutopilotLoop => Current.autopilotLoop;
        public static string AutopilotShots => Current.autopilotShots;
        public static float VictorySeconds => Current.victorySeconds;
        public static bool IgnoreBridge => Current.ignoreBridge;
        public static bool Loopback => Current.loopback || Current.autopilot || Current.ignoreBridge;
        public static string Record => Current.record;
        public static int RecordFps => Current.recordFps;

        /// <summary>Reads the switches from an argument list (public for the self test).</summary>
        public static Settings Parse(string[] args)
        {
            var s = new Settings { autopilotDelay = 3f, victorySeconds = 14f, autopilotShots = "", record = "", recordFps = 60 };
            if (args == null) return s;
            for (int i = 0; i < args.Length; i++)
            {
                string next = i + 1 < args.Length ? args[i + 1] : null;
                switch ((args[i] ?? "").ToLowerInvariant())
                {
                    case "-quest-autopilot": s.autopilot = true; break;
                    case "-quest-autopilot-delay": s.autopilotDelay = Math.Max(0f, ParseFloat(next, 3f)); break;
                    case "-quest-autopilot-mistakes": s.autopilotMistakes = true; break;
                    case "-quest-autopilot-trouble": s.autopilotTrouble = true; break;
                    case "-quest-autopilot-stuck": s.autopilotStuck = true; break;
                    case "-quest-autopilot-loop": s.autopilotLoop = true; break;
                    case "-quest-autopilot-shots": s.autopilotShots = next != null && !next.StartsWith("-") ? next : ""; break;
                    case "-quest-victory-seconds": s.victorySeconds = Math.Max(1f, ParseFloat(next, 14f)); break;
                    case "-quest-ignore-bridge": s.ignoreBridge = true; break;
                    case "-quest-loopback": s.loopback = true; break;
                    case "-quest-record": s.record = next != null && !next.StartsWith("-") ? next : ""; break;
                    case "-quest-record-fps": s.recordFps = Math.Max(1, Math.Min(240, (int)Math.Round(ParseFloat(next, 60f)))); break;
                }
            }
            return s;
        }

        private static float ParseFloat(string text, float fallback)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) &&
                   !float.IsNaN(value) && !float.IsInfinity(value)
                ? value
                : fallback;
        }
    }
}
