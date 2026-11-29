using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Wand;
using Wand.Core;
using Wand.Core.IrTip;
using Wand.Gestures;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// What run and record need from the live sensor. <see cref="KinectLiveSensor"/> is the real Kinect (Program.cs
    /// passes it); the tests pass stand-ins, so this file has no Kinect code and runs in the tests.
    /// </summary>
    internal interface ILiveSensor
    {
        /// <summary>Before the sensor is opened: the Windows 11 microphone check (see <see cref="KinectMicCheck"/>).</summary>
        void CheckMicrophone(ConsoleOutput console);

        /// <summary>The body source without infrared.</summary>
        IBodySource OpenBodies(Action<string> log);

        /// <summary>The body source that also reads the infrared image and looks for the tape; throws if it cannot be opened.</summary>
        IInfraredBodySource OpenInfrared(IrTipOptions options, Action<string> log);

        /// <summary>The sensor's own problems at the end of run and record (only when there were any).</summary>
        void PrintErrors(ConsoleOutput console, IBodySource source);
    }

    /// <summary>The real-time commands: run (live Kinect), replay (a recording) and record.</summary>
    internal static class LiveCommands
    {
        public const string DefaultHost = "127.0.0.1";
        public const int DefaultPort = 5065;

        /// <summary>
        /// Exit code of run and record with --ir-tip or --ir-record when the infrared image cannot be opened or never
        /// arrives (see <see cref="IrStartCheck"/>). Nothing was recorded then: the caller can repeat without infrared.
        /// </summary>
        public const int NoInfraredExitCode = 4;

        /// <summary>run: live Kinect -> Unity, optionally also saving the raw session (--record).</summary>
        public static int Run(CommandLine cmd, CancellationToken token, Stopwatch clock, ILiveSensor sensor)
        {
            // Check the whole command line before opening the Kinect.
            var console = new ConsoleOutput();
            double? seconds = cmd.GetSeconds();
            string recordPath = cmd.GetString("record", null);
            if (recordPath != null)
                CheckNewFile(recordPath);
            List<KeyValuePair<string, string>> meta = cmd.GetMeta();
            GestureTemplates templates = LoadTemplates(cmd);
            IStrokeClassifier classifier = ClassifierOption.Load(cmd, templates);
            bool leftHanded = cmd.Has("left-handed");
            IrMode irMode = cmd.GetIrMode();
            IrTipOptions irTip = ReadIrTipOptions(cmd);

            // run --record ends with the [summary] line, whichever way it ends from here on.
            RecordSummary summary = recordPath != null ? new RecordSummary() : null;
            try
            {
                CheckKinectMicrophone(cmd, console, sensor);
                int recordedFrames;
                using (UdpMessageSink udp = CreateUdp(cmd, console))
                {
                    IBodySource source = OpenLive(sensor, irTip, console, clock, token);
                    if (source == null)
                        return NoInfraredExitCode; // nothing written: the recording is only created below
                    using (source)
                    using (RecordingWriter recorder = recordPath == null ? null : new RecordingWriter(recordPath, RecordingMetadata(null, leftHanded, "run", irTip, irMode, meta)))
                    {
                        var pipeline = new BridgePipeline(
                            new PipelineSettings
                            {
                                LeftHanded = leftHanded, Templates = templates, StrokeClassifier = classifier, SwipeFromRest = cmd.Has("swipe-from-rest"),
                                IrTips = irTip != null ? (IIrTipProvider)source : null, IrTipsRecordOnly = irMode == IrMode.Record,
                            },
                            Sinks(udp, cmd, console));
                        console.Line("WandBridge: live Kinect -> UDP " + udp.Target + ", " + Describe(leftHanded, templates, cmd, classifier) + ".");
                        if (irTip != null)
                            console.Line(IrTipStartLine(irTip, irMode));
                        if (recorder != null)
                            console.Line("Recording the raw session to " + recordPath + (irTip != null ? ", with the infrared tips." : "."));
                        console.Line(StopHint(seconds));

                        var loop = new BridgeLoop(source, pipeline, console, clock) { Recorder = recorder, RecordIrTips = irTip != null };
                        loop.StopAfter = StopAfterFromNow(clock, seconds);
                        loop.Run(token);
                        PrintSummary(console, loop, pipeline, udp);
                        sensor.PrintErrors(console, source);
                        recordedFrames = recorder?.FrameCount ?? 0;
                        summary?.TakeFrom(pipeline, recordedFrames);
                    }
                }

                if (recordPath != null)
                {
                    if (recordedFrames > 0)
                    {
                        console.Line(Invariant($"Saved {recordedFrames} frames to {recordPath}."));
                        summary.File = recordPath;
                    }
                    else
                    {
                        DeleteEmptyRecording(recordPath, console);
                    }
                }
                return 0;
            }
            finally
            {
                if (summary != null)
                    console.Line(summary.Line());
            }
        }

        /// <summary>replay: the same pipeline as run, but the frames come from a recording in real time.</summary>
        public static int Replay(CommandLine cmd, CancellationToken token, Stopwatch clock)
        {
            // Check the whole command line before reading the (possibly long) recording.
            var console = new ConsoleOutput();
            double speed = cmd.GetDouble("speed", 1.0, 0.05, 100.0);
            double? seconds = cmd.GetSeconds();
            GestureTemplates templates = LoadTemplates(cmd);
            IStrokeClassifier classifier = ClassifierOption.Load(cmd, templates);
            string path = cmd.Args[0];
            bool irTip = cmd.Has("ir-tip");

            using (UdpMessageSink udp = CreateUdp(cmd, console))
            using (ReplayBodySource source = OpenReplay(path, speed, cmd.Has("loop"), irTip))
            {
                bool leftHanded = cmd.Has("left-handed")
                    || (source.Metadata.TryGetValue("hand", out string hand) && hand.Trim().Equals("left", StringComparison.OrdinalIgnoreCase));
                var settings = new PipelineSettings
                {
                    LeftHanded = leftHanded, Templates = templates, StrokeClassifier = classifier, Replay = true,
                    SwipeFromRest = cmd.Has("swipe-from-rest"), IrTips = irTip ? source : null,
                };
                settings.ScaleTimeoutsForReplaySpeed(speed);
                var pipeline = new BridgePipeline(settings, Sinks(udp, cmd, console));

                string label = source.Metadata.TryGetValue("label", out string l) ? ", label " + l : "";
                console.Line(Invariant($"WandBridge: replaying {path} ({source.FrameCount} frames, {source.Duration:F1} s recorded{label}) -> UDP {udp.Target}, ")
                             + Describe(leftHanded, templates, cmd, classifier) + Invariant($", speed {speed:0.##}") + (source.Loop ? ", looping" : "") + ".");
                if (irTip)
                {
                    console.Line(Invariant($"Infrared tip: the wand direction comes from the tips recorded with the frames (--ir-tip, {source.IrTipCount} frames have one); a line every 5 s says how often the tape was seen."));
                    if (IrTipSettings.WasRecordOnly(source.Metadata))
                        console.Line("Note: this recording was made with --ir-record, so live the tips did not steer the wand; here they do.");
                }
                if (source.TruncatedLastLine)
                    console.Line("Note: the last line of the recording was cut off and is skipped.");
                if (source.FrameCount == 0)
                    console.Line("Note: the recording has no frames.");
                console.Line(source.Loop || seconds.HasValue ? StopHint(seconds) : "Stops at the end of the recording (or Ctrl+C).");

                var loop = new BridgeLoop(source, pipeline, console, clock) { StopAfter = seconds };
                loop.Run(token);
                PrintSummary(console, loop, pipeline, udp);
            }
            return 0;
        }

        /// <summary>record: saves raw Kinect frames with a label; the recognizer runs along as feedback (no UDP).</summary>
        public static int Record(CommandLine cmd, CancellationToken token, Stopwatch clock, ILiveSensor sensor)
        {
            // Check the whole command line before opening the Kinect.
            var console = new ConsoleOutput();
            double? seconds = cmd.GetSeconds();
            string path = cmd.Args[0];
            CheckNewFile(path);
            GestureTemplates templates = LoadTemplates(cmd);
            IStrokeClassifier classifier = ClassifierOption.Load(cmd, templates);
            bool leftHanded = cmd.Has("left-handed");

            IrMode irMode = cmd.GetIrMode();
            IrTipOptions irTip = ReadIrTipOptions(cmd);
            List<KeyValuePair<string, string>> meta = cmd.GetMeta();

            // The label: --label, else a --meta gesture= (thrust-hip.rec with gesture=thrust is a thrust), else the file name.
            var known = OfflineRecording.BuiltInGestures.Concat(templates?.Gestures ?? new string[0]).ToList();
            string metaGesture = meta.Where(p => p.Key.Equals("gesture", StringComparison.OrdinalIgnoreCase) && p.Value.Length > 0)
                                     .Select(p => p.Value).FirstOrDefault();
            string label = cmd.GetString("label", null)
                           ?? metaGesture
                           ?? OfflineRecording.GestureName(Path.GetFileNameWithoutExtension(path), known);
            if (label.Length == 0 || label.Any(char.IsWhiteSpace))
                throw new UsageException(cmd.HasValue("label") || metaGesture == null
                    ? "--label must be one word without spaces, e.g. circle or swipe_up"
                    : "--meta gesture= must be one word without spaces (it is the recording's label unless --label is given)");

            // From here on, whichever way record ends, its last line is the [summary] line.
            var summary = new RecordSummary();
            try
            {
                CheckKinectMicrophone(cmd, console, sensor);
                IBodySource source = OpenLive(sensor, irTip, console, clock, token);
                if (source == null)
                    return NoInfraredExitCode; // nothing written: the recording is only created below

                int frames;
                long playerFrames;
                bool recorderFailed;
                using (source)
                using (var recorder = new RecordingWriter(path, RecordingMetadata(label, leftHanded, "record", irTip, irMode, meta)))
                {
                    var sinks = new List<IMessageSink>();
                    if (cmd.Has("verbose") || cmd.Has("verbose-wand"))
                        sinks.Add(new ConsoleMessageSink(console, cmd.Has("verbose-wand")));
                    var pipeline = new BridgePipeline(new PipelineSettings
                    {
                        LeftHanded = leftHanded, Templates = templates, StrokeClassifier = classifier, SwipeFromRest = cmd.Has("swipe-from-rest"),
                        IrTips = irTip != null ? (IIrTipProvider)source : null, IrTipsRecordOnly = irMode == IrMode.Record,
                    }, sinks);

                    console.Line("WandBridge: recording '" + label + "' to " + path + " (" + Describe(leftHanded, templates, cmd, classifier) + ").");
                    if (irTip != null)
                        console.Line(IrTipStartLine(irTip, irMode) + " The tips are saved with the frames.");
                    if (!known.Contains(label))
                        console.Line("Note: '" + label + "' is not a known gesture yet; 'train' will add it as a new one.");
                    console.Line("Do the gesture several times, holding the wand still for a moment before and after each one,");
                    console.Line("and move back to the start slowly. Recognized spells are shown as feedback. " + StopHint(seconds));

                    var loop = new BridgeLoop(source, pipeline, console, clock)
                    {
                        Recorder = recorder,
                        RecordIrTips = irTip != null,
                        StopOnRecorderError = true,
                    };
                    loop.StopAfter = StopAfterFromNow(clock, seconds);
                    loop.Run(token);
                    PrintSummary(console, loop, pipeline, null);
                    if (irTip != null)
                        sensor.PrintErrors(console, source); // (record never printed the body reader's errors)
                    frames = recorder.FrameCount;
                    playerFrames = pipeline.PlayerFrames;
                    recorderFailed = loop.RecorderFailed;
                    summary.TakeFrom(pipeline, frames);
                }

                if (frames == 0)
                {
                    // A file with only the header is useless and would block a retry with the same name.
                    DeleteEmptyRecording(path, console);
                    console.Error("No frames were recorded. Is the Kinect connected (try KinectCheck)?");
                    return 1;
                }
                summary.File = path;
                console.Line(Invariant($"Saved {frames} frames to {path}."));
                if (recorderFailed)
                    return 1;
                if (playerFrames == 0)
                {
                    console.Error("Warning: nobody was tracked in any frame, so this recording is of no use for train or eval.");
                    console.Error("Stand 1-3.5 m in front of the sensor (at most 1 m to the side), facing it, and check that your body is shown in KinectCheck.");
                    return 0;
                }
                console.Line(Invariant($"A player was tracked in {playerFrames} of {frames} frames."));
                console.Line("Next: WandBridge eval " + path + "   or   WandBridge train my_templates.txt " + path);
                return 0;
            }
            finally
            {
                console.Line(summary.Line());
            }
        }

        // ------------------------------------------------------------ shared helpers

        /// <summary>
        /// Before the Kinect is opened: makes sure Windows' audio enhancements are off on the Kinect
        /// microphone, which on Windows 11 make the Kinect stall every 10-15 s (see <see cref="KinectMicCheck"/>).
        /// Only prints; never stops the bridge. --skip-mic-check leaves it out.
        /// </summary>
        private static void CheckKinectMicrophone(CommandLine cmd, ConsoleOutput console, ILiveSensor sensor)
        {
            if (cmd.Has("skip-mic-check"))
                return;
            sensor.CheckMicrophone(console);
        }

        /// <summary>
        /// The gesture templates shipped with the bridge (templates\gestures.txt next to WandBridge.exe: the
        /// built-in ones plus templates trained from real recordings). Used when --templates is not given.
        /// </summary>
        public static string DefaultTemplatesFile =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "templates", "gestures.txt");

        /// <summary>--templates FILE, else the shipped <see cref="DefaultTemplatesFile"/> if it exists, else null (built-in).</summary>
        public static string TemplatesPath(CommandLine cmd) =>
            cmd.GetString("templates", null) ?? (File.Exists(DefaultTemplatesFile) ? DefaultTemplatesFile : null);

        /// <summary>The templates from <see cref="TemplatesPath"/>, or null for the built-in templates.</summary>
        public static GestureTemplates LoadTemplates(CommandLine cmd)
        {
            string path = TemplatesPath(cmd);
            if (path == null)
                return null;
            try
            {
                GestureTemplates templates = GestureTemplates.LoadFromFile(path);
                if (templates.Count == 0)
                    throw new InvalidDataException(path + ": the file contains no templates");
                return templates;
            }
            catch (Exception ex) when (OfflineRecording.IsFileProblem(ex) || ex is FormatException)
            {
                throw new InvalidDataException("cannot load templates from " + path + ": " + ex.Message, ex);
            }
        }

        /// <summary>--ir-tip or --ir-record (run, record): the infrared tip detector's settings, with --wand-length; null without either.</summary>
        private static IrTipOptions ReadIrTipOptions(CommandLine cmd)
        {
            float? wandLength = cmd.GetWandLength(); // also refuses --wand-length without --ir-tip/--ir-record
            return cmd.GetIrMode() != IrMode.Off ? IrTipSettings.DetectorOptions(wandLength) : null;
        }

        /// <summary>
        /// Opens the live Kinect: the body reader as always, or with --ir-tip / --ir-record (<paramref name="irTip"/>
        /// not null) the reader that also delivers the infrared image, checked with <see cref="IrStartCheck"/> before
        /// anything is written. Null when the infrared image cannot be opened or never arrives: the reason has been
        /// printed and the caller returns <see cref="NoInfraredExitCode"/>.
        /// </summary>
        internal static IBodySource OpenLive(ILiveSensor sensor, IrTipOptions irTip, ConsoleOutput console, Stopwatch clock,
            CancellationToken token, IrStartCheck check = null)
        {
            if (irTip == null)
                return sensor.OpenBodies(console.Error);

            IInfraredBodySource source;
            try
            {
                source = sensor.OpenInfrared(irTip, console.Error);
                if (source == null)
                    throw new InvalidOperationException("no infrared source");
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                console.Error("error: the Kinect's infrared image could not be opened (" + ex.GetType().Name + ": " + ex.Message + ").");
                console.Error(NoInfraredHint);
                return null;
            }

            try
            {
                // --seconds counts from the start of the loop (StopAfterFromNow), so the check is bounded only by its own timeout.
                IrStartResult start = (check ?? new IrStartCheck()).Wait(source, () => clock.Elapsed.TotalSeconds, token, null);
                if (start.Outcome == IrStartOutcome.Failed)
                {
                    console.Error("error: no infrared image: " + start.Message + ".");
                    console.Error(NoInfraredHint);
                    source.Dispose();
                    return null;
                }
                if (start.Message != null)
                    console.Line("Note: " + start.Message + ".");
                return source;
            }
            catch
            {
                source.Dispose();
                throw;
            }
        }

        /// <summary>
        /// run/record --seconds N: the bridge time at which the loop stops, N seconds from now (just before the loop
        /// starts). So opening the Kinect and the infrared start check do not come out of a take's length.
        /// </summary>
        internal static double? StopAfterFromNow(Stopwatch clock, double? seconds) =>
            seconds.HasValue ? clock.Elapsed.TotalSeconds + seconds.Value : (double?)null;

        private const string NoInfraredHint =
            "Nothing was recorded (exit code 4). Repeat without --ir-record / --ir-tip to use the skeleton alone.";

        private static string IrTipStartLine(IrTipOptions irTip, IrMode mode) =>
            "Infrared tip: " + IrTipSettings.DescribeLive(irTip, mode) + "; a line every 5 s says how often the tape is seen.";

        /// <summary>The infrared reader's problems at the end of run and record (only when there were any).</summary>
        internal static void PrintInfraredErrors(ConsoleOutput console, IInfraredBodySource ir)
        {
            if (ir.ReadErrors > 0)
                console.Line("Kinect frame read errors (skipped frames): " + ir.ReadErrors);
            if (ir.FramesWithoutInfrared > 0)
                console.Line("Frames without an infrared image (no tip in them): " + ir.FramesWithoutInfrared);
            if (ir.TipErrors > 0)
                console.Line("Infrared tip searches that failed (the skeleton alone was used): " + ir.TipErrors);
        }

        /// <summary>Loads a recording for replay; a bad file gives an error with the file name.</summary>
        private static ReplayBodySource OpenReplay(string path, double speed, bool loop, bool irTips)
        {
            try
            {
                return new ReplayBodySource(path, speed, loop, irTips: irTips);
            }
            catch (Exception ex) when (OfflineRecording.IsFileProblem(ex))
            {
                throw new InvalidDataException(path + ": " + ex.Message, ex);
            }
        }

        /// <summary>
        /// The metadata stored at the top of a recording made by the bridge. With --ir-tip or --ir-record
        /// (<paramref name="irTip"/> not null) also "ir_tip=on", "ir_mode=steer|record" and a fixed --wand-length;
        /// then the --meta lines (<paramref name="meta"/>) in their order. Without these exactly as before.
        /// </summary>
        public static List<KeyValuePair<string, string>> RecordingMetadata(string label, bool leftHanded, string mode, IrTipOptions irTip = null,
            IrMode irMode = IrMode.Steer, IEnumerable<KeyValuePair<string, string>> meta = null)
        {
            var metadata = new List<KeyValuePair<string, string>>();
            if (label != null)
                metadata.Add(new KeyValuePair<string, string>("label", label));
            metadata.Add(new KeyValuePair<string, string>("created", DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture)));
            metadata.Add(new KeyValuePair<string, string>("source", "kinect"));
            metadata.Add(new KeyValuePair<string, string>("hand", leftHanded ? "left" : "right"));
            metadata.Add(new KeyValuePair<string, string>("tool", "WandBridge " + mode));
            if (irTip != null)
            {
                metadata.Add(new KeyValuePair<string, string>(IrTipSettings.MetadataKey, "on"));
                metadata.Add(new KeyValuePair<string, string>(IrTipSettings.ModeMetadataKey, IrTipSettings.ModeValue(irMode == IrMode.Off ? IrMode.Steer : irMode)));
                if (irTip.FixedWandLength.HasValue)
                    metadata.Add(new KeyValuePair<string, string>(IrTipSettings.WandLengthMetadataKey, Invariant($"{irTip.FixedWandLength.Value:0.00}")));
            }
            if (meta != null)
                metadata.AddRange(meta);
            return metadata;
        }

        private static UdpMessageSink CreateUdp(CommandLine cmd, ConsoleOutput console) =>
            new UdpMessageSink(cmd.GetString("host", DefaultHost), cmd.GetInt("port", DefaultPort, 1, 65535), console.Error);

        private static List<IMessageSink> Sinks(IMessageSink udp, CommandLine cmd, ConsoleOutput console)
        {
            var sinks = new List<IMessageSink> { udp };
            if (cmd.Has("verbose") || cmd.Has("verbose-wand"))
                sinks.Add(new ConsoleMessageSink(console, cmd.Has("verbose-wand")));
            return sinks;
        }

        /// <summary>Refuses an invalid file name, and to overwrite a recording: they take effort to make.</summary>
        private static void CheckNewFile(string path)
        {
            CommandLine.CheckPath(path);
            if (File.Exists(path))
                throw new UsageException(path + " already exists; delete it first or choose another file name");
        }

        /// <summary>Removes a recording that got no frames (only the header).</summary>
        private static void DeleteEmptyRecording(string path, ConsoleOutput console)
        {
            try
            {
                File.Delete(path);
                console.Line("Nothing was recorded, so " + path + " was deleted again.");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                console.Error("Nothing was recorded, but " + path + " could not be deleted: " + ex.Message);
            }
        }

        private static string Describe(bool leftHanded, GestureTemplates templates, CommandLine cmd, IStrokeClassifier classifier)
        {
            string hand = leftHanded ? "left hand" : "right hand";
            string model = ClassifierOption.Describe(classifier, cmd);
            if (ClassifierOption.Kind(cmd) == ClassifierOption.Ml)
                return hand + ", " + model;
            string source = templates == null
                ? "built-in templates"
                : Invariant($"{templates.Count} templates from {TemplatesPath(cmd)}");
            IReadOnlyList<string> gestures = (templates ?? GestureTemplates.CreateDefault()).Gestures;
            return hand + ", " + source + " (" + string.Join(", ", gestures) + ")" + (model != null ? " with the " + model : "")
                   + (cmd.Has("swipe-from-rest") ? ", swipe up from the rest pose on" : "");
        }

        private static string StopHint(double? seconds) =>
            seconds.HasValue ? Invariant($"Stops after {seconds.Value:0.#} s (or Ctrl+C).") : "Press Ctrl+C to stop.";

        private static void PrintSummary(ConsoleOutput console, BridgeLoop loop, BridgePipeline pipeline, UdpMessageSink udp)
        {
            double fps = loop.EndTime > 0 ? pipeline.FramesProcessed / loop.EndTime : 0;
            console.Line(Invariant($"Stopped ({loop.StopReason}) at {loop.EndTime:F1} s. Frames: {pipeline.FramesProcessed} (average {fps:F1} fps)."));
            console.Line(Invariant($"Messages: {pipeline.MessagesSent} = wand {pipeline.WandMessages}, status {pipeline.StatusMessages}, player {pipeline.PlayerMessages}, ")
                         + Invariant($"cast_start {pipeline.CastStarts}, spell {pipeline.Spells}, cast_fail {pipeline.CastFails}."));
            if (udp != null)
                console.Line(Invariant($"UDP: {udp.Sent} datagrams sent to {udp.Target}, {udp.Errors} send errors."));
            if (pipeline.IrTipLog != null)
                console.Line(pipeline.IrTipLog.SummaryLine(pipeline.IrTips.WandLength, pipeline.IrTips.StuckPixelCount) + ".");
        }
    }
}
