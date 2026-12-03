using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Wand;
using Wand.Core;
using Wand.Core.IrTip;

namespace WandBridge.Tests
{
    // The additions for the class wand-training kit: --ir-record, --meta, ir_mode, the [summary] line and exit code 4.

    /// <summary>A live infrared source stand-in for run and record (see <see cref="IInfraredBodySource"/>).</summary>
    internal sealed class FakeInfraredSource : IInfraredBodySource
    {
        private readonly List<SensorFrame> _frames;
        private readonly Func<int, bool> _hasInfrared;
        private readonly double _speed;
        private readonly Stopwatch _clock = new Stopwatch();
        private int _next;
        private SensorFrame _last;
        private bool _lastHasInfrared;
        private bool _again;

        /// <summary>
        /// Hands out <paramref name="frames"/> in real time divided by <paramref name="speed"/> (frame i once its
        /// recorded time since the first frame has passed), each with an infrared image where
        /// <paramref name="hasInfrared"/> says so (default: all). TipFor "sees" the tape straight above the wand hand.
        /// </summary>
        public FakeInfraredSource(List<SensorFrame> frames, double speed = 1.0, Func<int, bool> hasInfrared = null)
        {
            _frames = frames ?? new List<SensorFrame>();
            _speed = speed;
            _hasInfrared = hasInfrared ?? (_ => true);
        }

        /// <summary>IsFinished after the last frame, so run and record end by themselves ("end of recording").</summary>
        public bool FinishAtEnd { get; set; } = true;

        /// <summary>A read error (no frame) on every call while no frames are left or none was given.</summary>
        public bool FailEveryRead { get; set; }

        /// <summary>The first this many calls are read errors (no frame), as a burst right after opening.</summary>
        public int FailFirstReads { get; set; }

        public int Disposed { get; private set; }
        public int Delivered { get; private set; }
        public int TipCalls { get; private set; }

        public string Name => "fake-ir";
        public bool IsAvailable => true;
        public bool IsFinished => FinishAtEnd && _next >= _frames.Count && !_again;
        public bool LastFrameHasInfrared => _last != null && _lastHasInfrared;
        public int ReadErrors { get; private set; }
        public int FramesWithoutInfrared { get; private set; }
        public int TipErrors => 0;
        public string FirstError { get; private set; }
        public float? WandLength => 0.37f;
        public int? StuckPixelCount => 0;

        public void ReturnLastFrameAgain() => _again = _last != null;

        public bool TryGetFrame(out SensorFrame frame)
        {
            frame = null;
            if (_again)
            {
                _again = false;
                frame = _last;
                return true;
            }
            if (FailFirstReads > 0)
            {
                FailFirstReads--;
                ReadErrors++;
                FirstError = FirstError ?? "IOException: the fake reader fails at first";
                return false;
            }
            if (_next >= _frames.Count)
            {
                if (FailEveryRead)
                {
                    ReadErrors++;
                    FirstError = FirstError ?? "IOException: the fake reader fails";
                }
                return false;
            }
            if (!_clock.IsRunning)
                _clock.Start();
            double due = (_frames[_next].Time - _frames[0].Time) / _speed;
            if (_clock.Elapsed.TotalSeconds < due)
                return false;
            _lastHasInfrared = _hasInfrared(_next);
            if (!_lastHasInfrared)
                FramesWithoutInfrared++;
            _last = _frames[_next++];
            Delivered++;
            frame = _last;
            return true;
        }

        public IrTipObservation? TipFor(SensorFrame frame, BodyFrame player, JointId hand)
        {
            TipCalls++;
            if (player == null || !ReferenceEquals(frame, _last) || !_lastHasInfrared)
                return null;
            Vec3 h = player[hand].Position;
            return new IrTipObservation
            {
                Found = true, PixelX = 250, PixelY = 120, Size = 7, Peak = 65535,
                TipCamera = Round(h + Vec3.Up * 0.37f), ImpliedLength = 0.2625f, WandLength = 0.37f,
            };
        }

        public void Dispose() => Disposed++;

        private static Vec3 Round(Vec3 v) => new Vec3((float)Math.Round(v.X, 4), (float)Math.Round(v.Y, 4), (float)Math.Round(v.Z, 4));
    }

    /// <summary>The live sensor stand-in for LiveCommands.Run/Record.</summary>
    internal sealed class FakeSensor : ILiveSensor
    {
        public Func<IBodySource> Bodies { get; set; } = () => new FakeInfraredSource(new List<SensorFrame>());
        public Func<IrTipOptions, IInfraredBodySource> Infrared { get; set; } = _ => new FakeInfraredSource(new List<SensorFrame>());
        public int MicChecks { get; private set; }
        public int BodyOpens { get; private set; }
        public int InfraredOpens { get; private set; }
        public IrTipOptions LastOptions { get; private set; }

        public void CheckMicrophone(ConsoleOutput console) => MicChecks++;

        public IBodySource OpenBodies(Action<string> log)
        {
            BodyOpens++;
            return Bodies();
        }

        public IInfraredBodySource OpenInfrared(IrTipOptions options, Action<string> log)
        {
            InfraredOpens++;
            LastOptions = options;
            return Infrared(options);
        }

        public void PrintErrors(ConsoleOutput console, IBodySource source)
        {
            if (source is IInfraredBodySource ir)
                LiveCommands.PrintInfraredErrors(console, ir);
        }
    }

    /// <summary>Runs a command with Console.Out/Error captured (tests using it are in the "console" collection).</summary>
    internal static class Captured
    {
        public const string Collection = "console";

        public sealed class Result
        {
            public int Code;
            public string Out = "";
            public string Error = "";
            public Exception Thrown;

            public string[] OutLines => Out.Replace("\r", "").Split('\n').Where(l => l.Length > 0).ToArray();
            public string LastOutLine => OutLines.LastOrDefault() ?? "";
        }

        public static Result Run(Func<int> command)
        {
            var result = new Result();
            TextWriter oldOut = Console.Out, oldError = Console.Error;
            var output = new StringWriter();
            var error = new StringWriter();
            Console.SetOut(output);
            Console.SetError(error);
            try
            {
                result.Code = command();
            }
            catch (Exception ex)
            {
                result.Thrown = ex;
                result.Code = -1;
            }
            finally
            {
                Console.SetOut(oldOut);
                Console.SetError(oldError);
            }
            result.Out = output.ToString();
            result.Error = error.ToString();
            return result;
        }
    }

    [CollectionDefinition(Captured.Collection, DisableParallelization = true)]
    public class ConsoleCollection
    {
    }

    /// <summary>--ir-record, --meta and the other new options on the command line.</summary>
    public class ClassKitCommandLineTests
    {
        [Fact]
        public void IrRecord_IsAFlagOfRunAndRecordOnly()
        {
            Assert.Equal(IrMode.Record, CommandLine.Parse(new[] { "run", "--ir-record" }).GetIrMode());
            Assert.Equal(IrMode.Record, CommandLine.Parse(new[] { "--ir-record" }).GetIrMode());
            Assert.Equal(IrMode.Record, CommandLine.Parse(new[] { "record", "x.rec", "--IR-RECORD" }).GetIrMode());
            Assert.Equal(IrMode.Steer, CommandLine.Parse(new[] { "record", "x.rec", "--ir-tip" }).GetIrMode());
            Assert.Equal(IrMode.Off, CommandLine.Parse(new[] { "record", "x.rec" }).GetIrMode());
            Assert.Equal(IrMode.Steer, CommandLine.Parse(new[] { "replay", "x.rec", "--ir-tip" }).GetIrMode());

            // Offline the recorded tips either steer (--ir-tip) or are ignored: --ir-record means nothing there.
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "replay", "x.rec", "--ir-record" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "eval", "x.rec", "--ir-record" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "segments", "x.rec", "--out", "y.jsonl", "--ir-record" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "train", "t.txt", "x.rec", "--ir-record" }));
            var ex = Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--ir-record=yes" }));
            Assert.Equal("--ir-record does not take a value", ex.Message);
        }

        [Fact]
        public void IrTipAndIrRecordTogether_IsAUsageError()
        {
            foreach (string[] args in new[] { new[] { "run", "--ir-tip", "--ir-record" }, new[] { "record", "x.rec", "--ir-record", "--ir-tip" } })
            {
                CommandLine cmd = CommandLine.Parse(args);
                var ex = Assert.Throws<UsageException>(() => cmd.GetIrMode());
                Assert.StartsWith("--ir-tip and --ir-record cannot be used together", ex.Message);
            }
            CommandLine withLength = CommandLine.Parse(new[] { "run", "--ir-tip", "--ir-record", "--wand-length", "0.4" });
            Assert.Throws<UsageException>(() => withLength.GetWandLength()); // asks the mode too, before anything opens
        }

        [Fact]
        public void WandLength_WorksWithIrRecordToo()
        {
            Assert.Equal(0.4f, CommandLine.Parse(new[] { "record", "x.rec", "--ir-record", "--wand-length", "0.4" }).GetWandLength());
            Assert.Equal(0.4f, CommandLine.Parse(new[] { "run", "--ir-record", "--wand-length=0,4" }).GetWandLength());
        }

        [Fact]
        public void Meta_IsSplitAtSemicolonsAndTheFirstEquals_AndTrimmed()
        {
            List<KeyValuePair<string, string>> meta = CommandLine.ParseMeta(
                " person=p01 ; take = thrust-chest;gesture=thrust;variant=;session=class-20261127; notes = two words, a=b ;");
            Assert.Equal(new[] { "person", "take", "gesture", "variant", "session", "notes" }, meta.Select(p => p.Key));
            Assert.Equal(new[] { "p01", "thrust-chest", "thrust", "", "class-20261127", "two words, a=b" }, meta.Select(p => p.Value));
            Assert.Empty(CommandLine.ParseMeta(""));
            Assert.Empty(CommandLine.ParseMeta(" ; ;"));
            Assert.Empty(CommandLine.ParseMeta(null));
        }

        [Theory]
        [InlineData("person=p01\nhand=right", "line breaks")]
        [InlineData("person=p01\r", "line breaks")]
        [InlineData("person", "is not key=value")]
        [InlineData("person=p01;take", "is not key=value")]
        [InlineData("=p01", "has no key")]
        [InlineData("per son=p01", "may only contain")]
        [InlineData("person#=p01", "may only contain")]
        [InlineData("notes=a\tb", "control character")]
        [InlineData("label=circle", "use --label")]
        [InlineData("Label=circle", "the bridge writes it itself")]
        [InlineData("created=today", "the bridge writes it itself")]
        [InlineData("ir_mode=steer", "the bridge writes it itself")]
        [InlineData("ir_tip=off", "the bridge writes it itself")]
        [InlineData("wand_length=0.4", "use --wand-length")]
        [InlineData("person=p01;person=p02", "given twice")]
        [InlineData("person=p01;PERSON=p02", "given twice")]
        public void Meta_Mistakes_AreUsageErrors(string text, string message)
        {
            var ex = Assert.Throws<UsageException>(() => CommandLine.ParseMeta(text));
            Assert.Contains(message, ex.Message);
            Assert.StartsWith("--meta", ex.Message);
        }

        [Fact]
        public void Meta_OnlyWithARecording()
        {
            Assert.Single(CommandLine.Parse(new[] { "record", "x.rec", "--meta", "person=p01" }).GetMeta());
            Assert.Single(CommandLine.Parse(new[] { "run", "--record", "x.rec", "--meta=person=p01" }).GetMeta());
            Assert.Empty(CommandLine.Parse(new[] { "record", "x.rec" }).GetMeta());
            var ex = Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--meta", "person=p01" }).GetMeta());
            Assert.Equal("--meta only works together with --record (it goes into the recording)", ex.Message);
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "replay", "x.rec", "--meta", "person=p01" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "eval", "x.rec", "--meta", "person=p01" }));
        }

        [Fact]
        public void MetaHand_MustAgreeWithLeftHanded_AndIsNotWrittenTwice()
        {
            Assert.Equal(new[] { "person" }, CommandLine.Parse(new[] { "record", "x.rec", "--meta", "person=p01;hand=right" }).GetMeta().Select(p => p.Key));
            Assert.Equal(new[] { "person" }, CommandLine.Parse(new[] { "record", "x.rec", "--left-handed", "--meta", "hand=Left;person=p01" }).GetMeta().Select(p => p.Key));
            var ex = Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "record", "x.rec", "--meta", "hand=left" }).GetMeta());
            Assert.Contains("add --left-handed", ex.Message);
            ex = Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "record", "x.rec", "--left-handed", "--meta", "hand=right" }).GetMeta());
            Assert.Contains("--left-handed is given", ex.Message);
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "record", "x.rec", "--meta", "hand=both" }).GetMeta());
        }

        [Fact]
        public void ShippedTemplatesAndModels_AreFoundNextToTheProgram_WhateverItIsCalled()
        {
            // KinectRecorder.exe is a renamed copy of WandBridge.exe: the files are looked up in the program's folder
            // (AppDomain base directory), never by the program's name.
            string folder = AppDomain.CurrentDomain.BaseDirectory;
            Assert.Equal(Path.Combine(folder, "templates", "gestures.txt"), LiveCommands.DefaultTemplatesFile);
            Assert.Equal(Path.Combine(folder, "models", "veto.txt"), ClassifierOption.DefaultVetoFile);
            Assert.Equal(Path.Combine(folder, "models", "gesture-mlp.txt"), ClassifierOption.DefaultModelFile);
            Assert.True(File.Exists(LiveCommands.DefaultTemplatesFile));
            Assert.True(File.Exists(ClassifierOption.DefaultVetoFile));
        }
    }

    /// <summary>--ir-record in the pipeline and in recordings; ir_mode and --meta in the metadata; the summary line.</summary>
    public class IrRecordTests
    {
        private const int Seed = 11;

        /// <summary>The tape "seen" straight above the wand hand in every frame: when it steers, the wand points up.</summary>
        private sealed class UprightTape : IIrTipProvider
        {
            public IrTipObservation? TipFor(SensorFrame frame, BodyFrame player, JointId hand)
            {
                Vec3 h = player[hand].Position;
                Vec3 tip = h + Vec3.Up * 0.37f;
                return new IrTipObservation
                {
                    Found = true, PixelX = 250, PixelY = 120, Size = 7, Peak = 65535,
                    TipCamera = new Vec3((float)Math.Round(tip.X, 4), (float)Math.Round(tip.Y, 4), (float)Math.Round(tip.Z, 4)),
                    ImpliedLength = 0.2625f, WandLength = 0.37f,
                };
            }

            public float? WandLength => 0.37f;
            public int? StuckPixelCount => 1;
        }

        private static List<SensorFrame> CircleFrames() => Bridge.SaveAndLoad(SynthCommand.MakeFrames(SpellBook.Circle, Seed, 1)).Frames;

        private static (ListSink Sink, BridgePipeline Pipeline) Run(IReadOnlyList<SensorFrame> frames, IIrTipProvider tips, bool recordOnly,
            RecordingWriter recorder = null)
        {
            var sink = new ListSink();
            var pipeline = new BridgePipeline(new PipelineSettings { Replay = true, IrTips = tips, IrTipsRecordOnly = recordOnly }, new[] { sink });
            double[] times = OfflineRecording.ElapsedTimes(frames);
            for (int i = 0; i < frames.Count; i++)
            {
                pipeline.ProcessFrame(frames[i], times[i]);
                pipeline.Tick(times[i], true);
                if (recorder != null)
                    IrTipRecording.Write(recorder, frames[i], pipeline.LastIrTip);
            }
            pipeline.Finish(times[frames.Count - 1]);
            return (sink, pipeline);
        }

        private static double AngleDegrees(Vec3 a, Vec3 b) =>
            Math.Acos(Math.Max(-1.0, Math.Min(1.0, Vec3.Dot(a.Normalized, b.Normalized)))) * 180.0 / Math.PI;

        private static string TempPath() => Path.Combine(Path.GetTempPath(), "wandbridge-irrecord-" + Guid.NewGuid().ToString("N") + ".rec");

        [Fact]
        public void IrRecord_GivesExactlyTheMessagesWithoutInfrared_WhileKeepingEveryTip()
        {
            List<SensorFrame> frames = CircleFrames();
            ListSink armOnly = Run(frames, null, false).Sink;
            var (recorded, pipeline) = Run(frames, new UprightTape(), true);
            ListSink steered = Run(frames, new UprightTape(), false).Sink;
            Assert.Contains(SpellBook.Circle, armOnly.Spells);

            // Byte for byte the same messages (wand poses, player, cast and spell events) as without infrared...
            Assert.Equal(armOnly.Messages.Select(m => m.Json), recorded.Messages.Select(m => m.Json));
            // ... although the same tape, when it steers, turns the wand straight up.
            Assert.NotEqual(armOnly.Messages.Select(m => m.Json), steered.Messages.Select(m => m.Json));
            Assert.Contains(steered.OfType("wand"), m => m.Bool("tracked") && AngleDegrees(m.Vector("dir"), Vec3.Up) < 5);
            Assert.DoesNotContain(recorded.OfType("wand"), m => m.Bool("tracked") && AngleDegrees(m.Vector("dir"), Vec3.Up) < 5);

            // The tips were looked up and counted in every frame with the player, as with --ir-tip.
            Assert.True(pipeline.PlayerFrames > 100);
            Assert.Equal(pipeline.PlayerFrames, pipeline.IrTipLog.TotalFrames);
            Assert.Equal(pipeline.PlayerFrames, pipeline.IrTipLog.TotalLooked);
            Assert.Equal(pipeline.PlayerFrames, pipeline.IrTipLog.TotalFound);
        }

        [Fact]
        public void IrRecordRecording_ReplaysEvalsAndSegments_WithIrTip_AndWithout()
        {
            List<SensorFrame> frames = CircleFrames();
            string path = TempPath();
            try
            {
                ListSink live;
                var metadata = LiveCommands.RecordingMetadata("circle", false, "record", IrTipSettings.DetectorOptions(null), IrMode.Record,
                    new[] { new KeyValuePair<string, string>("person", "p01") });
                using (var writer = new RecordingWriter(path, metadata))
                    live = Run(frames, new UprightTape(), true, writer).Sink;

                // With --ir-tip the recorded tips steer the wand (as a live --ir-tip run would have)...
                OfflineRecording recording = OfflineRecording.Load(path, irTips: true);
                Assert.True(IrTipSettings.WasRecordOnly(recording.Metadata));
                Assert.Equal(frames.Count, recording.Frames.Count);
                Assert.True(recording.IrTips.Count(t => t.HasValue) > 100);
                ListSink offlineSteered = Run(recording.Frames, recording.IrTipProvider(), false).Sink;
                ListSink liveSteered = Run(frames, new UprightTape(), false).Sink;
                Assert.Equal(liveSteered.Messages.Select(m => m.Type), offlineSteered.Messages.Select(m => m.Type));
                List<Message> a = liveSteered.OfType("wand"), b = offlineSteered.OfType("wand");
                for (int i = 0; i < a.Count; i++)
                    Assert.True(Vec3.Distance(a[i].Vector("dir"), b[i].Vector("dir")) < 0.003f, a[i] + " / " + b[i]);

                // ... and without it the file gives exactly what the live --ir-record run sent.
                Assert.Equal(live.Messages.Select(m => m.Json), Run(OfflineRecording.Load(path).Frames, null, false).Sink.Messages.Select(m => m.Json));

                // eval's simulated run, replay and segments accept it.
                var eval = new BridgePipeline(new PipelineSettings { Replay = true, IrTips = recording.IrTipProvider() }, null);
                recording.RunThrough(eval);
                Assert.Equal(recording.IrTips.Count(t => t.HasValue), eval.IrTipLog.TotalLooked);
                Assert.True(new ReplayBodySource(path, irTips: true).IrTipCount > 100);
                Assert.NotEmpty(StrokeExport.Run(recording, null, false, null, false, irTips: true));
                Assert.True(AngleDegrees(recording.WandPoses(false, irTips: true).Last().Direction, Vec3.Up) < 10);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void Metadata_SaysTheIrMode_ThenTheMetaLinesInOrder()
        {
            var meta = new[]
            {
                new KeyValuePair<string, string>("person", "p03"), new KeyValuePair<string, string>("take", "thrust-hip-2"),
                new KeyValuePair<string, string>("variant", ""), new KeyValuePair<string, string>("notes", "two words, a=b"),
            };
            List<KeyValuePair<string, string>> record = LiveCommands.RecordingMetadata("thrust", true, "record", IrTipSettings.DetectorOptions(0.42f), IrMode.Record, meta);
            Assert.Equal(new[] { "label", "created", "source", "hand", "tool", "ir_tip", "ir_mode", "wand_length", "person", "take", "variant", "notes" },
                record.Select(p => p.Key));
            Assert.Equal("left", record.Single(p => p.Key == "hand").Value);
            Assert.Equal("on", record.Single(p => p.Key == "ir_tip").Value);
            Assert.Equal("record", record.Single(p => p.Key == "ir_mode").Value);

            List<KeyValuePair<string, string>> steer = LiveCommands.RecordingMetadata(null, false, "run", IrTipSettings.DetectorOptions(null), IrMode.Steer);
            Assert.Equal("steer", steer.Single(p => p.Key == "ir_mode").Value);
            Assert.DoesNotContain(steer, p => p.Key == "label" || p.Key == "wand_length");

            // Without infrared: exactly the lines of before (no ir_tip, no ir_mode).
            List<KeyValuePair<string, string>> plain = LiveCommands.RecordingMetadata("circle", false, "record", null, IrMode.Off, meta.Take(1));
            Assert.Equal(new[] { "label", "created", "source", "hand", "tool", "person" }, plain.Select(p => p.Key));

            // Written and read back unchanged ("# k=v" lines before the first frame).
            string path = TempPath();
            try
            {
                using (var writer = new RecordingWriter(path, record))
                    writer.Write(new SensorFrame { Time = 1.0, SensorAvailable = true });
                string[] lines = File.ReadAllLines(path);
                Assert.Contains("# ir_mode=record", lines);
                Assert.Contains("# person=p03", lines);
                Assert.Contains("# variant=", lines);
                Assert.Contains("# notes=two words, a=b", lines);
                using (var reader = new RecordingReader(path))
                {
                    Assert.Equal("thrust-hip-2", reader.Metadata["take"]);
                    Assert.Equal("", reader.Metadata["variant"]);
                    Assert.Equal("two words, a=b", reader.Metadata["notes"]);
                    Assert.Equal("record", reader.Metadata[IrTipSettings.ModeMetadataKey]);
                    Assert.Single(reader.ReadFrames());
                }
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void SummaryLine_HasTheFixedFormat_InEveryCulture()
        {
            using (CultureScope.Finnish())
            {
                var summary = new RecordSummary
                {
                    Frames = 1032, PlayerFrames = 1001, TapeSeen = 702, TapeLooked = 954, WandLength = 0.374f, Spells = 5, Fizzles = 1,
                    File = @"C:\kinect\class\recordings\class-20261127\p01\thrust-chest.rec",
                };
                Assert.Equal(@"[summary] frames=1032 player_frames=1001 tape_seen=702 tape_looked=954 wand_length=0.37 spells=5 fizzles=1 file=C:\kinect\class\recordings\class-20261127\p01\thrust-chest.rec",
                    summary.Line());

                Assert.Equal("[summary] frames=0 player_frames=0 tape_seen=0 tape_looked=0 wand_length=0 spells=0 fizzles=0 file=-", new RecordSummary().Line());
                Assert.EndsWith("wand_length=0 spells=0 fizzles=0 file=-", new RecordSummary { WandLength = float.NaN, File = "" }.Line());
                Assert.EndsWith("file=C:\\my recordings\\a b.rec", new RecordSummary { File = "C:\\my recordings\\a b.rec" }.Line());
            }
        }

        [Fact]
        public void Summary_TakesTheCountsFromThePipeline()
        {
            List<SensorFrame> frames = CircleFrames();
            var (sink, pipeline) = Run(frames, new UprightTape(), true);
            var summary = new RecordSummary();
            summary.TakeFrom(pipeline, frames.Count);
            Assert.Equal(frames.Count, summary.Frames);
            Assert.Equal(pipeline.PlayerFrames, summary.PlayerFrames);
            Assert.Equal(pipeline.IrTipLog.TotalFound, summary.TapeSeen);
            Assert.Equal(pipeline.IrTipLog.TotalLooked, summary.TapeLooked);
            Assert.Equal(sink.Spells.Count, summary.Spells);
            Assert.Equal(sink.OfType("cast_fail").Count, summary.Fizzles);
            Assert.Contains("wand_length=0.37 ", summary.Line());

            var plain = new RecordSummary();
            plain.TakeFrom(Run(frames, null, false).Pipeline, 10);
            Assert.Contains("tape_seen=0 tape_looked=0 wand_length=0 ", plain.Line());
        }
    }

    /// <summary>The check before anything is written with --ir-tip / --ir-record: does the infrared image arrive?</summary>
    public class IrStartCheckTests
    {
        private static List<SensorFrame> Frames(int count) =>
            Enumerable.Range(0, count).Select(i => new SensorFrame { Time = 100 + i / 30.0, SensorAvailable = true }).ToList();

        private static IrStartCheck Fast() => new IrStartCheck { NoFrameTimeout = 0.2, MaxFramesWithoutInfrared = 5, MaxReadErrors = 4, MinReadErrorSeconds = 0.05, PollMilliseconds = 1 };

        private static double Now(Stopwatch watch) => watch.Elapsed.TotalSeconds;

        [Fact]
        public void FirstFrameWithInfrared_IsReady_AndThatFrameComesAgain()
        {
            var source = new FakeInfraredSource(Frames(10), speed: 1000, hasInfrared: i => i >= 2);
            var watch = Stopwatch.StartNew();
            IrStartResult result = Fast().Wait(source, () => Now(watch), CancellationToken.None, null);
            Assert.Equal(IrStartOutcome.Ready, result.Outcome);
            Assert.Equal(2, result.DroppedFrames);
            Assert.Null(result.Message);

            Assert.True(source.TryGetFrame(out SensorFrame again));
            Assert.Equal(100 + 2 / 30.0, again.Time, 6);
            Assert.True(source.LastFrameHasInfrared);
            Assert.NotNull(source.TipFor(again, Bridge.Moved(SynthCommand.MakeFrames(SpellBook.Circle, 1, 1)[60].Bodies[0], 1, Vec3.Zero), JointId.HandRight));
        }

        [Fact]
        public void FramesWithoutInfrared_Fail()
        {
            var source = new FakeInfraredSource(Frames(100), speed: 1000, hasInfrared: _ => false);
            var watch = Stopwatch.StartNew();
            IrStartResult result = Fast().Wait(source, () => Now(watch), CancellationToken.None, null);
            Assert.Equal(IrStartOutcome.Failed, result.Outcome);
            Assert.Equal(5, result.DroppedFrames);
            Assert.Contains("without an infrared image", result.Message);
        }

        [Fact]
        public void AReaderThatFailsEveryTime_Fails()
        {
            var source = new FakeInfraredSource(new List<SensorFrame>()) { FailEveryRead = true };
            var watch = Stopwatch.StartNew();
            IrStartResult result = Fast().Wait(source, () => Now(watch), CancellationToken.None, null);
            Assert.Equal(IrStartOutcome.Failed, result.Outcome);
            Assert.Matches(@"failed to read \d+ frames in a row", result.Message);
            Assert.Contains("the fake reader fails", result.Message);
            Assert.True(watch.Elapsed.TotalSeconds >= 0.05);   // only once the errors went on for MinReadErrorSeconds
        }

        [Fact]
        public void AShortBurstOfReadErrors_ThenFrames_IsReady()
        {
            // Far more errors than MaxReadErrors, but over well under MinReadErrorSeconds: not a broken reader.
            var source = new FakeInfraredSource(Frames(10), speed: 1000) { FailFirstReads = 40 };
            var check = new IrStartCheck { NoFrameTimeout = 5, MaxFramesWithoutInfrared = 5, MaxReadErrors = 4, MinReadErrorSeconds = 2, PollMilliseconds = 1 };
            var watch = Stopwatch.StartNew();
            IrStartResult result = check.Wait(source, () => Now(watch), CancellationToken.None, null);
            Assert.Equal(IrStartOutcome.Ready, result.Outcome);
            Assert.Equal(40, source.ReadErrors);
        }

        [Fact]
        public void NoFrameAtAll_IsNotBlamedOnTheInfrared()
        {
            var watch = Stopwatch.StartNew();
            IrStartResult result = Fast().Wait(new FakeInfraredSource(new List<SensorFrame>()), () => Now(watch), CancellationToken.None, null);
            Assert.Equal(IrStartOutcome.Unchecked, result.Outcome);
            Assert.Contains("could not be checked", result.Message);
            Assert.True(watch.Elapsed.TotalSeconds >= 0.2);
        }

        [Fact]
        public void SomeFramesWithoutInfrared_ThenSilence_Fail()
        {
            var source = new FakeInfraredSource(Frames(3), speed: 1000, hasInfrared: _ => false);
            var watch = Stopwatch.StartNew();
            IrStartResult result = Fast().Wait(source, () => Now(watch), CancellationToken.None, null);
            Assert.Equal(IrStartOutcome.Failed, result.Outcome);
            Assert.Contains("3 frame(s), none with an infrared image", result.Message);
        }

        [Fact]
        public void CtrlCOrSeconds_StopTheWait()
        {
            var watch = Stopwatch.StartNew();
            using (var stop = new CancellationTokenSource())
            {
                stop.Cancel();
                Assert.Equal(IrStartOutcome.Unchecked, Fast().Wait(new FakeInfraredSource(Frames(5)), () => Now(watch), stop.Token, null).Outcome);
            }
            IrStartResult late = new IrStartCheck { NoFrameTimeout = 30 }.Wait(new FakeInfraredSource(new List<SensorFrame>()), () => Now(watch), CancellationToken.None, Now(watch) + 0.05);
            Assert.Equal(IrStartOutcome.Unchecked, late.Outcome);
            Assert.True(watch.Elapsed.TotalSeconds < 5);
        }
    }

    /// <summary>
    /// record and run --record end to end, with stand-ins for the Kinect: the files, the metadata, the tips, the
    /// [summary] line and the exit codes, including 4 (no infrared image: nothing written).
    /// </summary>
    [Collection(Captured.Collection)]
    public class LiveRecordTests
    {
        private const int Seed = 11;
        private static readonly Regex SummaryFormat = new Regex(
            @"^\[summary\] frames=(\d+) player_frames=(\d+) tape_seen=(\d+) tape_looked=(\d+) wand_length=(0|\d+\.\d\d) spells=(\d+) fizzles=(\d+) file=(.+)$");

        private static string TempPath() => Path.Combine(Path.GetTempPath(), "wandbridge-live-" + Guid.NewGuid().ToString("N"), "p01", "circle.rec");

        private static void DeleteFolder(string path)
        {
            string folder = Path.GetDirectoryName(Path.GetDirectoryName(path));
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }

        private static Captured.Result Record(ILiveSensor sensor, params string[] args) =>
            Captured.Run(() => LiveCommands.Record(CommandLine.Parse(new[] { "record" }.Concat(args).ToArray()), CancellationToken.None, Stopwatch.StartNew(), sensor));

        private static Match Summary(Captured.Result result)
        {
            Match m = SummaryFormat.Match(result.LastOutLine);
            Assert.True(m.Success, "the last line is not the summary: '" + result.LastOutLine + "'\n" + result.Out + "\n" + result.Error);
            return m;
        }

        private static long Field(Match m, int group) => long.Parse(m.Groups[group].Value);

        private static List<string> FrameLines(string path) => File.ReadAllLines(path).Where(l => !l.StartsWith("#")).ToList();

        [Fact]
        public void RecordWithIrRecord_SavesTheTipsAndMeta_AndTheSameSpellsAsWithout()
        {
            // A synthetic circle at twice the speed (the player still stands still for the 0.5 s it takes to be picked).
            List<SensorFrame> frames = Bridge.SaveAndLoad(SynthCommand.MakeFrames(SpellBook.Circle, Seed, 1)).Frames;
            string plainPath = TempPath(), irPath = TempPath();
            try
            {
                var plainSensor = new FakeSensor { Bodies = () => new FakeInfraredSource(frames, speed: 2) };
                Captured.Result plain = Record(plainSensor, plainPath, "--label", "circle", "--meta", "person=p01;take=circle;gesture=circle;variant=;hand=right;session=class-20261127");
                FakeInfraredSource irSource = null;
                var irSensor = new FakeSensor { Infrared = _ => irSource = new FakeInfraredSource(frames, speed: 2) };
                Captured.Result ir = Record(irSensor, irPath, "--label", "circle", "--ir-record", "--skip-mic-check",
                    "--meta", "person=p01;take=circle;gesture=circle;variant=;hand=right;session=class-20261127");

                Assert.True(plain.Thrown == null, plain.Thrown?.ToString());
                Assert.True(ir.Thrown == null, ir.Thrown?.ToString());
                Assert.Equal(0, plain.Code);
                Assert.Equal(0, ir.Code);
                Assert.Equal(1, plainSensor.MicChecks);
                Assert.Equal(0, irSensor.MicChecks);     // --skip-mic-check
                Assert.Equal(1, irSensor.InfraredOpens);
                Assert.Equal(0, irSensor.BodyOpens);
                Assert.Equal(1, irSource.Disposed);

                // The same frames in both files; the --ir-record one also has ir_tip, ir_mode and a tip per player frame.
                Assert.Equal(FrameLines(plainPath), FrameLines(irPath));
                string[] irLines = File.ReadAllLines(irPath);
                Assert.Contains("# ir_tip=on", irLines);
                Assert.Contains("# ir_mode=record", irLines);
                Assert.Contains("# person=p01", irLines);
                Assert.Contains("# variant=", irLines);
                Assert.Contains("# session=class-20261127", irLines);
                Assert.Single(irLines, l => l.StartsWith("# hand="));
                Assert.DoesNotContain("# ir_mode=record", File.ReadAllLines(plainPath));
                Assert.DoesNotContain(File.ReadAllLines(plainPath), l => l.StartsWith("#ir "));

                Match p = Summary(plain), s = Summary(ir);
                Assert.Equal(frames.Count, Field(s, 1));
                Assert.Equal(frames.Count, Field(p, 1));
                Assert.Equal(Field(p, 2), Field(s, 2));          // player frames
                Assert.True(Field(s, 2) > 50);
                Assert.Equal(Field(s, 2), Field(s, 3));          // the fake sees the tape in every player frame...
                Assert.Equal(Field(s, 2), Field(s, 4));
                Assert.Equal(Field(s, 4), irLines.Count(l => l.StartsWith("#ir ")));   // ... and each has its record
                Assert.Equal("0.37", s.Groups[5].Value);
                Assert.Equal("0", p.Groups[5].Value);
                Assert.Equal(0, Field(p, 3));
                Assert.Equal(1, Field(s, 6));                    // the circle, in both: the tips did not steer
                Assert.Equal(Field(p, 6), Field(s, 6));
                Assert.Equal(Field(p, 7), Field(s, 7));
                Assert.Equal(irPath, s.Groups[8].Value);
                Assert.Contains("spell shield (circle", ir.Out);
                Assert.Contains("--ir-record", ir.Out);
            }
            finally
            {
                DeleteFolder(plainPath);
                DeleteFolder(irPath);
            }
        }

        [Fact]
        public void InfraredThatCannotBeOpened_Exit4_NothingWritten()
        {
            string path = TempPath();
            try
            {
                var sensor = new FakeSensor { Infrared = _ => throw new FileNotFoundException("Kinect20.dll is missing") };
                Captured.Result result = Record(sensor, path, "--ir-record", "--seconds", "5");
                Assert.Null(result.Thrown);
                Assert.Equal(4, result.Code);
                Assert.False(File.Exists(path));
                Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
                Assert.Contains("infrared image could not be opened (FileNotFoundException: Kinect20.dll is missing)", result.Error);
                Assert.Contains("exit code 4", result.Error);
                Assert.Equal("[summary] frames=0 player_frames=0 tape_seen=0 tape_looked=0 wand_length=0 spells=0 fizzles=0 file=-", result.LastOutLine);

                // run --record --ir-tip the same way.
                Captured.Result run = Captured.Run(() => LiveCommands.Run(CommandLine.Parse(new[] { "run", "--record", path, "--ir-tip", "--port", "59999" }),
                    CancellationToken.None, Stopwatch.StartNew(), sensor));
                Assert.Equal(4, run.Code);
                Assert.False(File.Exists(path));
                Assert.EndsWith("file=-", run.LastOutLine);
            }
            finally
            {
                DeleteFolder(path);
            }
        }

        [Fact]
        public void FramesWithoutAnInfraredImage_Exit4_NothingWritten()
        {
            List<SensorFrame> frames = SynthCommand.MakeFrames(SpellBook.Thrust, Seed, 1);
            string path = TempPath();
            try
            {
                FakeInfraredSource source = null;
                var sensor = new FakeSensor { Infrared = _ => source = new FakeInfraredSource(frames, speed: 20, hasInfrared: _ => false) };
                Captured.Result result = Record(sensor, path, "--ir-record");
                Assert.Null(result.Thrown);
                Assert.Equal(4, result.Code);
                Assert.False(File.Exists(path));
                Assert.Contains("no infrared image: the Kinect delivers frames, but the first 45 came without an infrared image", result.Error);
                Assert.Equal(1, source.Disposed);
                Assert.EndsWith("frames=0 player_frames=0 tape_seen=0 tape_looked=0 wand_length=0 spells=0 fizzles=0 file=-", result.LastOutLine);
            }
            finally
            {
                DeleteFolder(path);
            }
        }

        [Fact]
        public void NoFramesAtAll_Exit1_TheEmptyFileIsDeleted_AndTheSummaryStillComes()
        {
            string path = TempPath();
            try
            {
                var sensor = new FakeSensor { Bodies = () => new FakeInfraredSource(new List<SensorFrame>()) { FinishAtEnd = false } };
                Captured.Result result = Record(sensor, path, "--seconds", "0.3", "--meta", "person=p02");
                Assert.Null(result.Thrown);
                Assert.Equal(1, result.Code);
                Assert.False(File.Exists(path));
                Assert.Contains("No frames were recorded", result.Error);
                Assert.Contains("(--seconds)", result.Out);
                Assert.EndsWith("file=-", result.LastOutLine);
                Assert.StartsWith("[summary] frames=0 ", result.LastOutLine);
            }
            finally
            {
                DeleteFolder(path);
            }
        }

        [Fact]
        public void Seconds_CountFromTheStartOfRecording_NotFromTheProgramStart()
        {
            // The Kinect takes 0.6 s to open; --seconds 0.5 must still record about 0.5 s of frames (before, the
            // take was measured from the program start and this one ended before its first frame).
            List<SensorFrame> frames = SynthCommand.MakeFrames(SpellBook.Thrust, Seed, 1);
            string path = TempPath();
            try
            {
                var sensor = new FakeSensor { Bodies = () => { Thread.Sleep(600); return new FakeInfraredSource(frames, speed: 1) { FinishAtEnd = false }; } };
                var clock = Stopwatch.StartNew();
                Captured.Result result = Captured.Run(() => LiveCommands.Record(CommandLine.Parse(new[] { "record", path, "--seconds", "0.5", "--skip-mic-check" }),
                    CancellationToken.None, clock, sensor));
                Assert.True(result.Thrown == null, result.Thrown?.ToString());
                Assert.True(result.Code == 0, result.Out + result.Error);
                Assert.Contains("(--seconds)", result.Out);
                Match m = Summary(result);
                Assert.InRange(Field(m, 1), 8, 25);              // ~15 frames at 30 fps in 0.5 s
                Assert.True(clock.Elapsed.TotalSeconds >= 1.05);
            }
            finally
            {
                DeleteFolder(path);
            }
        }

        [Fact]
        public void CtrlC_EndsTheRecording_WithTheSummary()
        {
            List<SensorFrame> frames = SynthCommand.MakeFrames(SpellBook.Thrust, Seed, 1);
            string path = TempPath();
            try
            {
                var sensor = new FakeSensor { Infrared = _ => new FakeInfraredSource(frames, speed: 1) { FinishAtEnd = false } };
                Captured.Result result;
                using (var stop = new CancellationTokenSource(TimeSpan.FromSeconds(0.8)))
                {
                    result = Captured.Run(() => LiveCommands.Record(CommandLine.Parse(new[] { "record", path, "--ir-record", "--left-handed", "--meta", "hand=left;person=p01" }),
                        stop.Token, Stopwatch.StartNew(), sensor));
                }
                Assert.Null(result.Thrown);
                Assert.Equal(0, result.Code);
                Assert.Contains("(Ctrl+C)", result.Out);
                Match m = Summary(result);
                Assert.True(Field(m, 1) > 5);
                Assert.Equal(path, m.Groups[8].Value);
                string[] lines = File.ReadAllLines(path);
                Assert.Contains("# hand=left", lines);
                Assert.Single(lines, l => l.StartsWith("# hand="));
                Assert.Contains("# person=p01", lines);
                Assert.Equal(Field(m, 1), FrameLines(path).Count);
            }
            finally
            {
                DeleteFolder(path);
            }
        }

        [Fact]
        public void Label_ComesFromLabel_ElseTheMetaGesture_ElseTheFileName()
        {
            List<SensorFrame> frames = SynthCommand.MakeFrames(SpellBook.Thrust, Seed, 1).Take(10).ToList();
            string folder = Path.Combine(Path.GetTempPath(), "wandbridge-label-" + Guid.NewGuid().ToString("N"));
            try
            {
                string Label(string file, params string[] args)
                {
                    string path = Path.Combine(folder, file);
                    var sensor = new FakeSensor { Bodies = () => new FakeInfraredSource(frames, speed: 50) };
                    Captured.Result result = Record(sensor, new[] { path, "--skip-mic-check" }.Concat(args).ToArray());
                    Assert.True(result.Code == 0, result.Out + result.Error + result.Thrown);
                    return File.ReadAllLines(path).Single(l => l.StartsWith("# label=")).Substring("# label=".Length);
                }
                Assert.Equal("thrust", Label("thrust-hip.rec", "--meta", "gesture=thrust;variant=hip"));
                Assert.Equal("idle", Label("idle.rec", "--meta", "gesture=idle"));
                Assert.Equal("zigzag", Label("thrust-hip-2.rec", "--label", "zigzag", "--meta", "gesture=thrust"));
                Assert.Equal("circle", Label("circle_07.rec", "--meta", "variant="));
                Assert.Equal("thrust-chest", Label("thrust-chest.rec"));   // no --label, no gesture: the file name as always
            }
            finally
            {
                if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void RunRecordWithIrTip_WritesSteer_AndTheSummary()
        {
            List<SensorFrame> frames = SynthCommand.MakeFrames(SpellBook.Thrust, Seed, 1);
            string path = TempPath();
            try
            {
                var sensor = new FakeSensor { Infrared = _ => new FakeInfraredSource(frames, speed: 4) };
                Captured.Result result = Captured.Run(() => LiveCommands.Run(
                    CommandLine.Parse(new[] { "run", "--record", path, "--ir-tip", "--wand-length", "0.42", "--port", "59999", "--skip-mic-check", "--meta", "gesture=play;person=p04" }),
                    CancellationToken.None, Stopwatch.StartNew(), sensor));
                Assert.True(result.Thrown == null, result.Thrown?.ToString());
                Assert.Equal(0, result.Code);
                Assert.Equal(0.42f, sensor.LastOptions.FixedWandLength.Value, 3);
                string[] lines = File.ReadAllLines(path);
                Assert.Contains("# ir_mode=steer", lines);
                Assert.Contains("# wand_length=0.42", lines);
                Assert.Contains("# gesture=play", lines);
                Assert.DoesNotContain(lines, l => l.StartsWith("# label="));
                Match m = Summary(result);
                Assert.Equal(frames.Count, Field(m, 1));
                Assert.True(Field(m, 4) > 0);
                Assert.Equal(path, m.Groups[8].Value);

                // Plain run (no --record) prints no summary line.
                Captured.Result plainRun = Captured.Run(() => LiveCommands.Run(CommandLine.Parse(new[] { "run", "--port", "59999", "--seconds", "0.2" }),
                    CancellationToken.None, Stopwatch.StartNew(), new FakeSensor()));
                Assert.Equal(0, plainRun.Code);
                Assert.DoesNotContain("[summary]", plainRun.Out);
            }
            finally
            {
                DeleteFolder(path);
            }
        }
    }
}
