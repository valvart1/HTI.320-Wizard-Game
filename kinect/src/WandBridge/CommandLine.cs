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
                Values = PipelineOptions.Concat(new[] { "host", "port", "record", "wand-length" }).ToArray(),
                Flags = PipelineFlags.Concat(new[] { "skip-mic-check", "ir-tip" }).ToArray(),
            },
            ["replay"] = new Spec
            {
                Values = PipelineOptions.Concat(new[] { "host", "port", "speed" }).ToArray(),
                Flags = PipelineFlags.Concat(new[] { "loop", "ir-tip" }).ToArray(),
                MinArgs = 1, MaxArgs = 1, ArgsHelp = "replay FILE",
            },
            ["record"] = new Spec
            {
                Values = PipelineOptions.Concat(new[] { "label", "wand-length" }).ToArray(),
                Flags = PipelineFlags.Concat(new[] { "skip-mic-check", "ir-tip" }).ToArray(),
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
            ["help"] = new Spec { MaxArgs = int.MaxValue },
        };

        private readonly Dictionary<string, string> _values = new Dictionary<string, string>();
        private readonly HashSet<string> _flags = new HashSet<string>();

        private CommandLine(string command) { Command = command; }

        /// <summary>run, replay, record, train, eval, segments, synth, listen or help.</summary>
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
                    throw new UsageException("unknown command '" + args[0] + "' (commands: run, record, replay, train, eval, segments, synth, listen, help)");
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
        /// --wand-length M (run and record): the infrared tip detector's fixed wand length, grip to tape, in meters;
        /// null when not given (the detector calibrates the length itself). Only together with --ir-tip.
        /// </summary>
        public float? GetWandLength()
        {
            if (!HasValue("wand-length"))
                return null;
            if (!Has("ir-tip"))
                throw new UsageException("--wand-length only works together with --ir-tip");
            return (float)GetDouble("wand-length", 0, MinWandLength, MaxWandLength);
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
