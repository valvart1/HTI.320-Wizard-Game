using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace WandBridge
{
    /// <summary>A mistake in the command line: printed as "error: ..." with a hint to --help (exit code 2).</summary>
    internal sealed class UsageException : Exception
    {
        public UsageException(string message) : base(message) { }
    }

    /// <summary>The infrared tip in run and record: off, detected and recorded only (--ir-record), or also steering the wand (--ir-tip).</summary>
    internal enum IrMode
    {
        Off,
        Record,
        Steer,
    }

    /// <summary>
    /// The game's pointer, the "screen" field of every wand message (run, replay): --aim box (the default) = the wand
    /// tip's position in a fixed box in front of the shoulders, as always; --aim pointing = where the wand points on
    /// the TV, from the calibration that calibrate-pointing made (Wand.Core.Pointing). The gestures are the same in both.
    /// </summary>
    internal enum AimMode
    {
        Box,
        Pointing,
    }

    /// <summary>
    /// A tiny hand-written command line parser (no NuGet packages):
    /// <c>WandBridge [command] [positional arguments] [--option value] [--flag]</c>.
    /// Options may appear anywhere after the command and may also be written as <c>--option=value</c>.
    /// Every command declares which options it accepts, so a typo is an error instead of being ignored.
    /// </summary>
    internal sealed class CommandLine
    {
        private sealed class Spec
        {
            public string[] Values = new string[0];   // options that take a value
            public string[] Flags = new string[0];    // options without a value
            public int MinArgs;
            public int MaxArgs;
            public string ArgsHelp = "";
        }

        private static readonly string[] PipelineOptions = { "templates", "classifier", "model", "seconds" };
        private static readonly string[] PipelineFlags = { "left-handed", "verbose", "verbose-wand", "swipe-from-rest" };

        private static readonly Dictionary<string, Spec> Commands = new Dictionary<string, Spec>
        {
            ["run"] = new Spec
            {
                Values = PipelineOptions.Concat(new[] { "host", "port", "record", "wand-length", "meta", "aim", "pointing",
                                                        "attune-port", "attune-reply-port", "attune-dir", "screen-inches", "demo-corner-at",
                                                        "stop-file", "demo-error" }).ToArray(),
                Flags = PipelineFlags.Concat(new[] { "skip-mic-check", "ir-tip", "ir-record", "demo-aimer" }).ToArray(),
            },
            ["replay"] = new Spec
            {
                Values = PipelineOptions.Concat(new[] { "host", "port", "speed", "aim", "pointing" }).ToArray(),
                Flags = PipelineFlags.Concat(new[] { "loop", "ir-tip" }).ToArray(),
                MinArgs = 1, MaxArgs = 1, ArgsHelp = "replay FILE",
            },
            ["record"] = new Spec
            {
                Values = PipelineOptions.Concat(new[] { "label", "wand-length", "meta" }).ToArray(),
                Flags = PipelineFlags.Concat(new[] { "skip-mic-check", "ir-tip", "ir-record" }).ToArray(),
                MinArgs = 1, MaxArgs = 1, ArgsHelp = "record FILE",
            },
            ["train"] = new Spec
            {
                Flags = new[] { "no-defaults", "left-handed" },
                MinArgs = 2, MaxArgs = int.MaxValue, ArgsHelp = "train OUT_TEMPLATES REC_FILES...",
            },
            ["eval"] = new Spec
            {
                Values = new[] { "templates", "classifier", "model" },
                Flags = new[] { "left-handed", "swipe-from-rest", "ir-tip" },
                MinArgs = 1, MaxArgs = int.MaxValue, ArgsHelp = "eval REC_FILES...",
            },
            ["synth"] = new Spec
            {
                Values = new[] { "seed", "repeat" },
                MinArgs = 2, MaxArgs = 2, ArgsHelp = "synth OUT_FILE GESTURE",
            },
            ["segments"] = new Spec
            {
                Values = new[] { "out", "templates", "classifier", "model" },
                Flags = new[] { "left-handed", "swipe-from-rest", "ir-tip" },
                MinArgs = 1, MaxArgs = int.MaxValue, ArgsHelp = "segments REC_FILES... --out FILE",
            },
            ["listen"] = new Spec
            {
                Values = new[] { "port", "seconds" },
            },
            ["calibrate-pointing"] = new Spec
            {
                Values = new[] { "out", "dir", "person", "screen-inches", "display", "wand-length" },
                Flags = new[] { "left-handed", "no-test", "skip-mic-check", "auto" },
            },
            ["pointing-fit"] = new Spec
            {
                Values = new[] { "out", "predictions", "screen-inches" },
                MinArgs = 1, MaxArgs = int.MaxValue, ArgsHelp = "pointing-fit SAMPLES_TSV... --out FILE",
            },
            ["help"] = new Spec { MaxArgs = int.MaxValue },
        };

        private readonly Dictionary<string, string> _values = new Dictionary<string, string>();
        private readonly HashSet<string> _flags = new HashSet<string>();

        private CommandLine(string command) { Command = command; }

        /// <summary>run, replay, record, train, eval, segments, synth, listen, calibrate-pointing, pointing-fit or help.</summary>
        public string Command { get; }

        /// <summary>The arguments that are not options, in order (e.g. file names).</summary>
        public List<string> Args { get; } = new List<string>();

        public static CommandLine Parse(string[] args)
        {
            // No command (or an option first) means "run".
            int start = 0;
            string command = "run";
            if (args.Length > 0 && !args[0].StartsWith("-", StringComparison.Ordinal))
            {
                command = args[0].ToLowerInvariant();
                start = 1;
                if (!Commands.ContainsKey(command))
                    throw new UsageException("unknown command '" + args[0] + "' (commands: run, record, replay, train, eval, segments, synth, listen, calibrate-pointing, pointing-fit, help)");
            }

            if (args.Any(a => a == "--help" || a == "-h" || a == "-?" || a == "/?"))
                return new CommandLine("help");

            Spec spec = Commands[command];
            var result = new CommandLine(command);
            for (int i = start; i < args.Length; i++)
            {
                string arg = args[i];
                if (!arg.StartsWith("--", StringComparison.Ordinal) || arg.Length == 2)
                {
                    result.Args.Add(arg);
                    continue;
                }

                string name = arg.Substring(2);
                string inlineValue = null;
                int eq = name.IndexOf('=');
                if (eq >= 0)
                {
                    inlineValue = name.Substring(eq + 1);
                    name = name.Substring(0, eq);
                }
                name = name.ToLowerInvariant();

                if (spec.Flags.Contains(name))
                {
                    if (inlineValue != null)
                        throw new UsageException("--" + name + " does not take a value");
                    result._flags.Add(name);
                }
                else if (spec.Values.Contains(name))
                {
                    string value = inlineValue;
                    if (value == null)
                    {
                        if (i + 1 >= args.Length)
                            throw new UsageException("--" + name + " needs a value");
                        value = args[++i];
                    }
                    result._values[name] = value;
                }
                else
                {
                    throw new UsageException("'" + command + "' does not know the option --" + name);
                }
            }

            if (result.Args.Count < spec.MinArgs)
                throw new UsageException("missing arguments, usage: WandBridge " + spec.ArgsHelp + " [options]");
            if (result.Args.Count > spec.MaxArgs)
                throw new UsageException(spec.MaxArgs == 0
                    ? "'" + command + "' takes no arguments, but got '" + result.Args[0] + "'"
                    : "too many arguments, usage: WandBridge " + spec.ArgsHelp + " [options]");
            return result;
        }

        public bool Has(string flag) => _flags.Contains(flag);

        public bool HasValue(string option) => _values.ContainsKey(option);

        public string GetString(string option, string fallback) =>
            _values.TryGetValue(option, out string value) ? value : fallback;

        public int GetInt(string option, int fallback, int min, int max)
        {
            if (!_values.TryGetValue(option, out string text))
                return fallback;
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) || value < min || value > max)
                throw new UsageException("--" + option + " must be a whole number from " + min + " to " + max + ", not '" + text + "'");
            return value;
        }

        /// <summary>A decimal number; accepts both "0.5" and the Finnish "0,5".</summary>
        public double GetDouble(string option, double fallback, double min, double max)
        {
            if (!_values.TryGetValue(option, out string text))
                return fallback;
            if (!double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                || double.IsNaN(value) || value < min || value > max)
            {
                throw new UsageException("--" + option + " must be a number from "
                    + min.ToString(CultureInfo.InvariantCulture) + " to " + max.ToString(CultureInfo.InvariantCulture) + ", not '" + text + "'");
            }
            return value;
        }

        /// <summary>
        /// Throws a usage error if <paramref name="path"/> cannot be a file name on Windows, e.g. "a|b.rec",
        /// "C:\rec\x:y.rec" or "" (otherwise .NET reports these with a stack trace, and only when the file
        /// is finally opened). '*' and '?' are refused too, unless <paramref name="wildcards"/> is true.
        /// </summary>
        public static void CheckPath(string path, bool wildcards = false)
        {
            string problem = null;
            if (string.IsNullOrWhiteSpace(path))
            {
                problem = "it is empty";
            }
            else
            {
                try
                {
                    string plain = wildcards ? path.Replace('*', 'x').Replace('?', 'x') : path;
                    string name = Path.GetFileName(plain); // .NET Framework already throws here for '|', '<', '>', '"'
                    if (name.Length == 0)
                        problem = "it is a folder, not a file";
                    else if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                        problem = "a file name cannot contain \\ / : * ? \" < > |";
                    else
                        Path.GetFullPath(plain); // throws e.g. for a path that is too long
                }
                catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
                {
                    problem = ex.Message;
                }
            }
            if (problem != null)
                throw new UsageException("'" + path + "' is not a valid file name: " + problem);
        }

        /// <summary>Shortest and longest wand (grip to tape) that --wand-length accepts, meters.</summary>
        public const double MinWandLength = 0.2, MaxWandLength = 0.8;

        /// <summary>
        /// --wand-length M (run, record, calibrate-pointing): the infrared tip detector's fixed wand length, grip to tape,
        /// in meters; null when not given (the detector calibrates the length itself). Only together with --ir-tip or
        /// --ir-record (--aim pointing counts as --ir-record, see <see cref="GetIrMode"/>); calibrate-pointing always
        /// looks for the tape.
        /// </summary>
        public float? GetWandLength()
        {
            if (!HasValue("wand-length"))
                return null;
            if (Command != "calibrate-pointing" && GetIrMode() == IrMode.Off)
                throw new UsageException("--wand-length only works together with --ir-tip or --ir-record");
            return (float)GetDouble("wand-length", 0, MinWandLength, MaxWandLength);
        }

        /// <summary>
        /// The infrared tip (run and record): --ir-tip = the tips are detected, recorded and steer the wand;
        /// --ir-record = the tips are detected and recorded only, the wand follows the skeleton exactly as without
        /// infrared. Both at once is a usage error. Replay, eval and segments only know --ir-tip (Steer).
        /// run --aim pointing without either flag is Record: the pointer needs the tips, the gestures keep the arm's
        /// direction (<see cref="IrModeFromAim"/> tells that case apart).
        /// </summary>
        public IrMode GetIrMode()
        {
            bool steer = Has("ir-tip"), record = Has("ir-record");
            if (steer && record)
                throw new UsageException("--ir-tip and --ir-record cannot be used together (--ir-tip: the tip steers the wand; --ir-record: the tip is only recorded)");
            if (IrModeFromAim)
                return IrMode.Record;
            return steer ? IrMode.Steer : record ? IrMode.Record : IrMode.Off;
        }

        /// <summary>
        /// True for run --aim pointing without --ir-tip and --ir-record: <see cref="GetIrMode"/> is Record only because
        /// the pointer needs the tips. Then run goes on without infrared (pointer from the arm, or the box pointer when the
        /// calibration cannot be used) instead of stopping with exit code 4.
        /// </summary>
        public bool IrModeFromAim =>
            Command == "run" && !Has("ir-tip") && !Has("ir-record") && GetAim() == AimMode.Pointing;

        /// <summary>
        /// --aim box|pointing (run, replay): the game's pointer. Without --aim: pointing when --pointing FILE is given,
        /// else box (as always). --aim box with --pointing is a usage error, and so is any other word.
        /// </summary>
        public AimMode GetAim()
        {
            if (!Commands[Command].Values.Contains("aim"))
                return AimMode.Box;
            string text = GetString("aim", null);
            AimMode mode;
            if (text == null)
                mode = HasValue("pointing") ? AimMode.Pointing : AimMode.Box;
            else if (text.Trim().Equals("box", StringComparison.OrdinalIgnoreCase))
                mode = AimMode.Box;
            else if (text.Trim().Equals("pointing", StringComparison.OrdinalIgnoreCase) || text.Trim().Equals("point", StringComparison.OrdinalIgnoreCase))
                mode = AimMode.Pointing;
            else
                throw new UsageException("--aim must be 'box' (the wand tip in a box in front of the shoulders, the default) or 'pointing' (where the wand points, needs a calibration), not '" + text + "'");
            if (mode == AimMode.Box && HasValue("pointing"))
                throw new UsageException("--pointing FILE only works with --aim pointing");
            return mode;
        }

        /// <summary>--pointing FILE (with --aim pointing): the calibration file; default <see cref="PointingAim.DefaultCalibrationFile"/>.</summary>
        public string GetPointingFile()
        {
            string path = GetString("pointing", PointingAim.DefaultCalibrationFile);
            CheckPath(path);
            return path;
        }

        /// <summary>--screen-inches N (calibrate-pointing, pointing-fit, run's attunement): the TV's diagonal in inches, default 65.</summary>
        public float GetScreenInches(float fallback = 65f) => (float)GetDouble("screen-inches", fallback, 20, 200);

        /// <summary>
        /// run: the attunement's UDP ports (--attune-port, default 5066; 0 = no attunement) and --attune-reply-port
        /// (default 5067). Only with --aim pointing.
        /// </summary>
        public int GetAttunePort()
        {
            if ((HasValue("attune-port") || HasValue("attune-reply-port") || HasValue("attune-dir")) && GetAim() != AimMode.Pointing)
                throw new UsageException("--attune-port, --attune-reply-port and --attune-dir only work with --aim pointing (the attunement makes the pointing calibration)");
            return GetInt("attune-port", AttuneProtocol.DefaultPort, 0, 65535);
        }

        public int GetAttuneReplyPort() => GetInt("attune-reply-port", AttuneProtocol.DefaultReplyPort, 1, 65535);

        /// <summary>
        /// --meta "k=v;k=v" (run --record and record): extra "# k=v" metadata lines for the recording, in the given
        /// order; empty without --meta. See <see cref="ParseMeta"/> for the rules. Only with a recording: run needs
        /// --record. A "hand" item must agree with --left-handed and is not written twice (the bridge writes hand itself).
        /// </summary>
        public List<KeyValuePair<string, string>> GetMeta()
        {
            if (!HasValue("meta"))
                return new List<KeyValuePair<string, string>>();
            if (Command == "run" && !HasValue("record"))
                throw new UsageException("--meta only works together with --record (it goes into the recording)");
            List<KeyValuePair<string, string>> meta = ParseMeta(GetString("meta", ""));
            string expectedHand = Has("left-handed") ? "left" : "right";
            for (int i = meta.Count - 1; i >= 0; i--)
            {
                if (!meta[i].Key.Equals("hand", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!meta[i].Value.Equals(expectedHand, StringComparison.OrdinalIgnoreCase))
                    throw new UsageException("--meta says hand=" + meta[i].Value + " but the bridge records the " + expectedHand
                                             + " hand (" + (expectedHand == "left" ? "--left-handed is given" : "add --left-handed for the left hand") + ")");
                meta.RemoveAt(i); // the bridge's own "# hand=" line already says it
            }
            return meta;
        }

        /// <summary>Metadata keys the bridge writes itself, so --meta may not set them (case does not matter).</summary>
        public static readonly string[] ReservedMetaKeys = { "label", "created", "source", "tool", "ir_tip", "ir_mode", "wand_length" };

        /// <summary>
        /// Parses --meta "k=v;k=v": items are separated by ';' (empty items are skipped), each item is split at its
        /// first '=' and both sides are trimmed. Keys: letters, digits, '_', '-' and '.', each key once, not one of
        /// <see cref="ReservedMetaKeys"/>. Values may be empty and may contain '=' and spaces, but no line breaks,
        /// tabs or other control characters. Anything else is a usage error.
        /// </summary>
        public static List<KeyValuePair<string, string>> ParseMeta(string text)
        {
            var result = new List<KeyValuePair<string, string>>();
            if (text == null)
                return result;
            if (text.IndexOf('\r') >= 0 || text.IndexOf('\n') >= 0)
                throw new UsageException("--meta must not contain line breaks");
            foreach (string raw in text.Split(';'))
            {
                string item = raw.Trim();
                if (item.Length == 0)
                    continue;
                int eq = item.IndexOf('=');
                if (eq < 0)
                    throw new UsageException("--meta: '" + item + "' is not key=value (items are separated by ';')");
                string key = item.Substring(0, eq).Trim();
                string value = item.Substring(eq + 1).Trim();
                if (key.Length == 0)
                    throw new UsageException("--meta: '" + item + "' has no key before the '='");
                foreach (char c in key)
                {
                    if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '-' || c == '.'))
                        throw new UsageException("--meta: the key '" + key + "' may only contain letters, digits, '_', '-' and '.'");
                }
                if (value.Any(char.IsControl))
                    throw new UsageException("--meta: the value of '" + key + "' contains a tab or another control character");
                if (ReservedMetaKeys.Any(r => r.Equals(key, StringComparison.OrdinalIgnoreCase)))
                {
                    string instead = key.Equals("label", StringComparison.OrdinalIgnoreCase) ? " (use --label)"
                        : key.Equals("wand_length", StringComparison.OrdinalIgnoreCase) ? " (use --wand-length)" : "";
                    throw new UsageException("--meta cannot set '" + key + "': the bridge writes it itself" + instead);
                }
                if (result.Any(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)))
                    throw new UsageException("--meta: the key '" + key + "' is given twice");
                result.Add(new KeyValuePair<string, string>(key, value));
            }
            return result;
        }

        /// <summary>--seconds N as a stop time, or null when not given (run until Ctrl+C).</summary>
        public double? GetSeconds()
        {
            if (!HasValue("seconds"))
                return null;
            return GetDouble("seconds", 0, 0.1, 1e7);
        }
    }
}
