using System;
using System.Globalization;

namespace WandQuest
{
    /// <summary>Which sketch the box runs (-quest-box): today's (FIRE, SHIELD, LIGHT, OFF) or wizard_box.ino (also HEAL, WIN, HIT, SHOW).</summary>
    public enum QuestBox { Basic, Wizard }

    /// <summary>
    /// The wizard box's ambient light (-quest-box-ambient): on (the default with -quest-box wizard: the RGB LED rests
    /// in the screen's colour, "BG r g b"), off, or log (on, and every BG is logged).
    /// </summary>
    public enum QuestBoxAmbientMode { On, Off, Log }

    /// <summary>Whether the code door uses the box's keypad (-quest-keypad).</summary>
    public enum QuestKeypadMode { Off, On, Sim }

    /// <summary>The run's time budget (-quest-budget): on (2.9), off, or over from the first stage it can touch.</summary>
    public enum QuestBudgetMode { On, Off, Over }

    /// <summary>
    /// The quest's command line switches, parsed once at start (the arena's -arena-* switches are in
    /// ArenaCommandLine and keep working):
    ///   -quest-autopilot               the game plays itself (QuestAutopilot) and quits 6 s after the victory
    ///   -quest-autopilot-delay &lt;s&gt;     pause at each station before the autopilot aims (default 3)
    ///   -quest-autopilot-mistakes      first a wrong spell at the lantern (the Shield's circle) and a cast beside the
    ///                                  barrier (fizzle, hint)
    ///   -quest-autopilot-trouble       Kinect trouble on the way: the player leaves while steering, a lost result, a sensor stall
    ///   -quest-autopilot-stuck         a player who cannot do the gestures: the help times are cut to a fifth; it
    ///                                  shows every help level (by misses and by time) and that nothing solves
    ///                                  itself, then presses Enter as the operator would, StuckEnterSeconds (15 s,
    ///                                  x 0.2) after the step's highest help (QuestDirector.StuckSkipDue)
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
    ///   -quest-length &lt;short|medium|full&gt;  the length of the run (QUEST-SPEC-ACTS-2-3.md 7.2, 7.3). Default full (the
    ///                                  class demo plays only the complete story, 22 Nov 2026: full plays as medium
    ///                                  until the Shades exist); short and medium stay as test modes (gate step 6,
    ///                                  Tools/b2-runs.sh). F3 picks the next run's (the operator's); the box's keypad
    ///                                  no longer does (its A / B / C are ignored)
    ///   -quest-no-title                no title screen: the quest starts at the lantern as before (the tests' switch;
    ///                                  QuestDirector.Title.cs). Without it every start and restart shows the title
    ///   -quest-title-demo              TITLE FX's look development of the title (it raises the title's events itself):
    ///                                  the director does nothing (no camera, no event, no circle, no Enter, no dive)
    ///   -quest-no-narrator             testing: the Keeper is silent: every line is logged as said and skipped at once
    ///                                  (QuestNarrator), so the holds and the prologue's beats pass at once
    ///   -quest-no-prologue             testing: the circle at the title goes straight to the dive (no prologue)
    ///   -quest-box &lt;basic|wizard&gt;     which sketch the board runs (2.8): basic (today's, the default) gets only FIRE,
    ///                                  SHIELD, LIGHT and OFF; wizard (wizard_box.ino) also HEAL, WIN, HIT and SHOW
    ///   -quest-box-ambient &lt;on|off|log&gt;  with -quest-box wizard: the box's RGB LED rests in the screen's colour
    ///                                  (QuestBoxAmbient, QuestArduino's "BG r g b"); on by default, off turns it off,
    ///                                  log logs every BG (else the first and one line every 10 s). Never on the basic box
    ///   -quest-keypad &lt;on|off|sim&gt;    whether the code door uses the box's keypad: on (with -quest-box wizard and the
    ///                                  board connected), off (the default: no keypad, the code is typed on the
    ///                                  computer's keyboard), sim (only injected keys: QuestKeypad.Inject; the
    ///                                  autopilot's default). The keyboard (0-9, Backspace) works in every mode; the
    ///                                  door never opens by itself (THE PLAYER DOES IT)
    ///   -quest-code &lt;dddd&gt;            testing: forces the code (four digits)
    ///   -quest-shield &lt;circle|swipe_side&gt;  testing: the Shield's gesture for this run (2.3). One gesture, one spell
    ///                                  (decision 48): with swipe_side the circle casts nothing in the quest; swipe_up
    ///                                  is refused (it is Levitation's)
    ///   -quest-budget &lt;off|over&gt;      testing: no time budget, or "budget behind" logged at the first stage it can
    ///                                  touch (2.9: the budget only logs for the operator; it changes nothing)
    ///   -quest-start-act &lt;2|3&gt;        testing: start at the foot of the stair or before the yard (8.2's Jumping; medium/full)
    ///   -quest-dragon placeholder      testing: the grey-box dragon instead of Dragon.fbx
    ///   -quest-fight &lt;demo|classic|spec&gt;  the dragon fight's plan (QuestFightPlan; QUEST-README "Changing the fight"):
    ///                                  default demo; classic is the long fight; a spec such as demo,rage=off; a bad
    ///                                  spec: one warning, then demo. Logged at boot: "[Quest] fight plan: ..."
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
            public QuestLength length;
            public bool dragonPlaceholder;
            public QuestBox box;
            public QuestBoxAmbientMode boxAmbient;   // -quest-box-ambient (only with the wizard box: BoxAmbientOf)
            public QuestKeypadMode keypad;
            public bool keypadGiven;         // -quest-keypad was on the command line (else the autopilot uses sim)
            public string code;              // "" = a random code per run
            public string shield;            // "" = the table's Shield gesture
            public QuestBudgetMode budget;
            public int startAct;             // 0 = from the start
            public bool noTitle;             // -quest-no-title: the quest starts at the lantern (no title screen)
            public bool titleDemo;           // -quest-title-demo: TITLE FX's look development (the title stays)
            public bool noNarrator;          // -quest-no-narrator: the Keeper's lines are skipped at once
            public bool noPrologue;          // -quest-no-prologue: the circle goes straight to the dive
            public string fight;             // -quest-fight: the fight plan's spec ("" = QuestFightPlan.DefaultPreset)
        }

        /// <summary>
        /// The length when -quest-length is not given: full (22 Nov 2026, "We only want the full version": the game is
        /// a demo for the whole class, one player while everyone watches). Full plays as medium while the Shades are
        /// not built (the director logs it once); short and medium are test modes (-quest-length, F3).
        /// </summary>
        public const QuestLength DefaultLength = QuestLength.Full;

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
        public static QuestLength Length => Current.length;
        public static bool DragonPlaceholder => Current.dragonPlaceholder;
        public static QuestBox Box => Current.box;
        /// <summary>-quest-box-ambient as given (on unless it says off or log).</summary>
        public static QuestBoxAmbientMode BoxAmbient => Current.boxAmbient;
        /// <summary>Whether the box's RGB LED follows the screen's colour this run (BG): the wizard box, not switched off.</summary>
        public static bool BoxAmbientOn => BoxAmbientOf(Current);

        /// <summary>The ambient light of a set of switches (a plain function): only the wizard box, unless -quest-box-ambient off.</summary>
        public static bool BoxAmbientOf(Settings s) => s.box == QuestBox.Wizard && s.boxAmbient != QuestBoxAmbientMode.Off;
        /// <summary>
        /// The keypad mode. The autopilot uses sim (it types with QuestKeypad.Inject) unless -quest-keypad is given:
        /// "-quest-keypad off" tests the door without a keypad (it waits; the keyboard types the code), "on" with the
        /// fake box the real KEY lines (12.2).
        /// </summary>
        public static QuestKeypadMode Keypad => KeypadOf(Current);

        /// <summary>The keypad mode of a set of switches (a plain function).</summary>
        public static QuestKeypadMode KeypadOf(Settings s) => s.autopilot && !s.keypadGiven ? QuestKeypadMode.Sim : s.keypad;
        public static string Code => Current.code;
        public static string Shield => Current.shield;
        public static QuestBudgetMode Budget => Current.budget;
        public static int StartAct => Current.startAct;
        /// <summary>-quest-no-title: no title screen (the quest starts at the lantern, as before the title existed).</summary>
        public static bool NoTitle => Current.noTitle;
        /// <summary>-quest-title-demo: TITLE FX's look development; the director shows the title and leaves it to TITLE FX.</summary>
        public static bool TitleDemo => Current.titleDemo;
        /// <summary>-quest-no-narrator: the Keeper is silent; each line is logged as said and skipped at once (tests).</summary>
        public static bool NoNarrator => Current.noNarrator;
        /// <summary>-quest-no-prologue: no prologue after the title's circle (tests).</summary>
        public static bool NoPrologue => Current.noPrologue;
        /// <summary>-quest-fight as given ("" = the default plan): QuestFightPlan.Parse reads it (QuestDirector.Awake).</summary>
        public static string Fight => Current.fight;

        /// <summary>Reads the switches from an argument list (public for the self test).</summary>
        public static Settings Parse(string[] args)
        {
            var s = new Settings
            {
                autopilotDelay = 3f, victorySeconds = 14f, autopilotShots = "", record = "", recordFps = 60, length = DefaultLength,
                box = QuestBox.Basic, keypad = QuestKeypadMode.Off, code = "", shield = "", budget = QuestBudgetMode.On, fight = "",
            };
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
                    case "-quest-length": s.length = ParseLength(next, s.length); break;
                    case "-quest-dragon": s.dragonPlaceholder = string.Equals(next, "placeholder", StringComparison.OrdinalIgnoreCase); break;
                    case "-quest-box": s.box = string.Equals(next, "wizard", StringComparison.OrdinalIgnoreCase) ? QuestBox.Wizard : QuestBox.Basic; break;
                    case "-quest-box-ambient": s.boxAmbient = ParseAmbient(next, s.boxAmbient); break;
                    case "-quest-keypad": s.keypad = ParseKeypad(next, s.keypad); s.keypadGiven = true; break;
                    case "-quest-code": s.code = QuestKeypad.IsValidCode(next) ? next : ""; break;
                    case "-quest-shield": s.shield = ParseShield(next); break;
                    case "-quest-budget": s.budget = ParseBudget(next, s.budget); break;
                    case "-quest-start-act": s.startAct = next == "2" ? 2 : next == "3" ? 3 : 0; break;
                    case "-quest-no-title": s.noTitle = true; break;
                    case "-quest-title-demo": s.titleDemo = true; break;
                    case "-quest-no-narrator": s.noNarrator = true; break;
                    case "-quest-no-prologue": s.noPrologue = true; break;
                    case "-quest-fight": s.fight = next != null && !next.StartsWith("-") ? next : ""; break;
                }
            }
            return s;
        }

        /// <summary>short, medium or full (any case); anything else keeps the fallback.</summary>
        public static QuestLength ParseLength(string text, QuestLength fallback)
        {
            switch ((text ?? "").ToLowerInvariant())
            {
                case "short": return QuestLength.Short;
                case "medium": return QuestLength.Medium;
                case "full": return QuestLength.Full;
                default: return fallback;
            }
        }

        private static QuestKeypadMode ParseKeypad(string text, QuestKeypadMode fallback)
        {
            switch ((text ?? "").ToLowerInvariant())
            {
                case "on": return QuestKeypadMode.On;
                case "off": return QuestKeypadMode.Off;
                case "sim": return QuestKeypadMode.Sim;
                default: return fallback;
            }
        }

        /// <summary>on, off or log (any case); anything else keeps the fallback.</summary>
        public static QuestBoxAmbientMode ParseAmbient(string text, QuestBoxAmbientMode fallback)
        {
            switch ((text ?? "").ToLowerInvariant())
            {
                case "on": return QuestBoxAmbientMode.On;
                case "off": return QuestBoxAmbientMode.Off;
                case "log": return QuestBoxAmbientMode.Log;
                default: return fallback;
            }
        }

        /// <summary>circle or swipe_side (any case); anything else, swipe_up too (Levitation's gesture): "" (the table's gesture).</summary>
        private static string ParseShield(string text)
        {
            string t = (text ?? "").ToLowerInvariant();
            return t == "circle" || t == "swipe_side" ? t : "";
        }

        private static QuestBudgetMode ParseBudget(string text, QuestBudgetMode fallback)
        {
            switch ((text ?? "").ToLowerInvariant())
            {
                case "off": return QuestBudgetMode.Off;
                case "over": return QuestBudgetMode.Over;
                case "on": return QuestBudgetMode.On;
                default: return fallback;
            }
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
