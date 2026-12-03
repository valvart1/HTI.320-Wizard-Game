using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Wand;
using Wand.Core;
using Wand.Core.IrTip;
using Wand.Core.Pointing;

namespace WandBridge.Tests
{
    /// <summary>Shared pieces of the --aim pointing tests: a synthetic calibration, a tape provider, temp folders.</summary>
    internal static class PointingTestData
    {
        private static PointingCalibration _calibration;
        private static readonly object Lock = new object();

        /// <summary>
        /// A real calibration: Wand.Core's synthetic player (one person, 2 m, the Kinect below the TV) fitted by the same
        /// PointingFitter as calibrate-pointing. Made once.
        /// </summary>
        public static PointingCalibration Calibration()
        {
            lock (Lock)
            {
                if (_calibration == null)
                {
                    PointingFitResult result = PointingFitter.Fit(Samples(), new PointingFitOptions());
                    Assert.NotNull(result.Best);
                    _calibration = result.Best;
                }
                return _calibration.Clone();
            }
        }

        /// <summary>Synthetic calibration samples (Wand.Core.Pointing.PointingSynthetic): one person, one round at 2 m.</summary>
        public static List<PointingSample> Samples(int seed = 3) =>
            PointingSynthetic.Generate(new PointingSynthOptions { Seed = seed, People = 1, Distances = new[] { 2f } }).Samples;

        public static string TempFolder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "wandbridge-pointing-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        public static void Delete(string folder)
        {
            try
            {
                if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
        }

        /// <summary>Saves <see cref="Calibration"/> to a new temp file (the caller deletes its folder).</summary>
        public static string CalibrationFile(string folder)
        {
            string path = Path.Combine(folder, "pointing.txt");
            Calibration().Save(path);
            return path;
        }
    }

    /// <summary>
    /// A tip provider like the live detector for the synthetic player: the tape 0.37 m from the wand hand along the
    /// forearm (elbow -> hand), seen in the frames <see cref="Sees"/> picks. Always a fresh observation per call.
    /// </summary>
    internal sealed class ForearmTape : IIrTipProvider
    {
        private int _calls;

        public Func<int, bool> Sees { get; set; } = _ => true;

        public IrTipObservation? TipFor(SensorFrame frame, BodyFrame player, JointId hand)
        {
            bool seen = Sees(_calls++);
            Vec3 h = player[hand].Position;
            Vec3 e = player[hand == JointId.HandLeft ? JointId.ElbowLeft : JointId.ElbowRight].Position;
            Vec3 tip = h + (h - e).Normalized * 0.37f;
            return new IrTipObservation { Found = seen, TipCamera = seen ? tip : Vec3.Zero, WandLength = 0.37f, PixelX = seen ? 250 : 0, PixelY = seen ? 120 : 0, Size = seen ? 6 : 0 };
        }

        public float? WandLength => 0.37f;

        public int? StuckPixelCount => 0;
    }

    /// <summary>--aim, --pointing and the two new commands on the command line.</summary>
    public class PointingCommandLineTests
    {
        [Fact]
        public void Aim_IsBoxByDefault_AndPointingWithTheOptionOrAFile()
        {
            Assert.Equal(AimMode.Box, CommandLine.Parse(new[] { "run" }).GetAim());
            Assert.Equal(AimMode.Box, CommandLine.Parse(new string[0]).GetAim());
            Assert.Equal(AimMode.Box, CommandLine.Parse(new[] { "run", "--aim", "box" }).GetAim());
            Assert.Equal(AimMode.Pointing, CommandLine.Parse(new[] { "run", "--aim", "pointing" }).GetAim());
            Assert.Equal(AimMode.Pointing, CommandLine.Parse(new[] { "run", "--aim=Pointing" }).GetAim());
            Assert.Equal(AimMode.Pointing, CommandLine.Parse(new[] { "run", "--pointing", "p.txt" }).GetAim());   // the file alone means pointing
            Assert.Equal(AimMode.Pointing, CommandLine.Parse(new[] { "replay", "x.rec", "--aim", "pointing" }).GetAim());
            Assert.Equal(AimMode.Box, CommandLine.Parse(new[] { "record", "x.rec" }).GetAim());              // record has no pointer
        }

        [Fact]
        public void Aim_Mistakes_AreUsageErrors()
        {
            var ex = Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--aim", "laser" }).GetAim());
            Assert.Contains("--aim must be 'box'", ex.Message);
            Assert.Contains("'laser'", ex.Message);
            ex = Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--aim", "box", "--pointing", "p.txt" }).GetAim());
            Assert.Equal("--pointing FILE only works with --aim pointing", ex.Message);
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "record", "x.rec", "--aim", "pointing" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "eval", "x.rec", "--aim", "pointing" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--aim" }));
        }

        [Fact]
        public void PointingFile_DefaultsToTheCalibrationsPlace()
        {
            Assert.Equal(@"C:\kinect\pointing\pointing.txt", CommandLine.Parse(new[] { "run", "--aim", "pointing" }).GetPointingFile());
            Assert.Equal(PointingAim.DefaultCalibrationFile, CommandLine.Parse(new[] { "run", "--aim", "pointing" }).GetPointingFile());
            Assert.Equal(@"D:\cal\p.txt", CommandLine.Parse(new[] { "run", "--aim", "pointing", "--pointing", @"D:\cal\p.txt" }).GetPointingFile());
        }

        [Fact]
        public void AimPointing_TurnsOnTheRecordOnlyInfrared_UnlessAnIrFlagIsGiven()
        {
            CommandLine aim = CommandLine.Parse(new[] { "run", "--aim", "pointing" });
            Assert.Equal(IrMode.Record, aim.GetIrMode());
            Assert.True(aim.IrModeFromAim);

            CommandLine steer = CommandLine.Parse(new[] { "run", "--aim", "pointing", "--ir-tip" });
            Assert.Equal(IrMode.Steer, steer.GetIrMode());
            Assert.False(steer.IrModeFromAim);

            CommandLine record = CommandLine.Parse(new[] { "run", "--aim", "pointing", "--ir-record" });
            Assert.Equal(IrMode.Record, record.GetIrMode());
            Assert.False(record.IrModeFromAim);

            CommandLine box = CommandLine.Parse(new[] { "run" });
            Assert.Equal(IrMode.Off, box.GetIrMode());
            Assert.False(box.IrModeFromAim);

            // --wand-length goes with the implied --ir-record too.
            Assert.Equal(0.42f, CommandLine.Parse(new[] { "run", "--aim", "pointing", "--wand-length", "0.42" }).GetWandLength());
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--aim", "box", "--wand-length", "0.42" }).GetWandLength());
        }

        [Fact]
        public void CalibratePointing_Options()
        {
            using (CultureScope.Finnish())
            {
                CommandLine cmd = CommandLine.Parse(new[]
                {
                    "calibrate-pointing", "--out", @"C:\kinect\pointing\p.txt", "--dir", @"C:\kinect\class\recordings\pointing-20261129",
                    "--person", "p07", "--screen-inches", "55,5", "--left-handed", "--display", "2", "--no-test", "--wand-length", "0.4",
                    "--skip-mic-check",
                });
                Assert.Equal("calibrate-pointing", cmd.Command);
                Assert.Equal(@"C:\kinect\pointing\p.txt", cmd.GetString("out", null));
                Assert.Equal("p07", cmd.GetString("person", null));
                Assert.Equal(55.5f, cmd.GetScreenInches());
                Assert.True(cmd.Has("left-handed"));
                Assert.True(cmd.Has("no-test"));
                Assert.Equal(2, cmd.GetInt("display", 0, 1, 32));
                Assert.Equal(0.4f, cmd.GetWandLength()); // the calibration always looks for the tape
            }
            Assert.Equal(65f, CommandLine.Parse(new[] { "calibrate-pointing" }).GetScreenInches());
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "calibrate-pointing", "extra" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "calibrate-pointing", "--aim", "pointing" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "calibrate-pointing", "--screen-inches", "5" }).GetScreenInches());
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "calibrate-pointing", "--display", "0" }).GetInt("display", 0, 1, 32));
            Assert.Throws<UsageException>(() => CalibrationFiles.CheckPerson("p 07"));
            Assert.Throws<UsageException>(() => CalibrationFiles.CheckPerson(@"..\p07"));
            CalibrationFiles.CheckPerson("p07");
        }

        [Fact]
        public void PointingFit_NeedsSamplesFiles()
        {
            CommandLine cmd = CommandLine.Parse(new[] { "pointing-fit", "a.tsv", "b.tsv", "--out", "p.txt", "--predictions", "pred.tsv" });
            Assert.Equal(new[] { "a.tsv", "b.tsv" }, cmd.Args);
            Assert.Equal("pred.tsv", cmd.GetString("predictions", null));
            var ex = Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "pointing-fit", "--out", "p.txt" }));
            Assert.Contains("pointing-fit SAMPLES_TSV...", ex.Message);
            Assert.Throws<UsageException>(() => PointingFitCommand.Run(CommandLine.Parse(new[] { "pointing-fit", "a.tsv" })));   // no --out
        }

        [Fact]
        public void UnknownCommand_ListsTheNewOnes()
        {
            var ex = Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "calibrate" }));
            Assert.Contains("calibrate-pointing", ex.Message);
            Assert.Contains("pointing-fit", ex.Message);
        }
    }

    /// <summary>
    /// --aim pointing in the pipeline: only the "screen" field of the wand messages changes; the gestures, pos, dir, tracked
    /// and speed are exactly those of the box pointer, with and without the infrared tips.
    /// </summary>
    public class PointingPipelineTests
    {
        private const int Seed = 11;

        private static List<SensorFrame> Frames(string gesture = SpellBook.Circle, int repeat = 2) =>
            Bridge.SaveAndLoad(SynthCommand.MakeFrames(gesture, Seed, repeat)).Frames;

        /// <summary>Runs the frames like the live loop (ProcessFrame, Tick) and returns what was sent; <paramref name="each"/> sees the pipeline after every frame.</summary>
        private static ListSink Run(List<SensorFrame> frames, PipelineSettings settings, Action<BridgePipeline, int> each = null)
        {
            var sink = new ListSink();
            var pipeline = new BridgePipeline(settings, new[] { sink });
            double[] times = OfflineRecording.ElapsedTimes(frames);
            using (CultureScope.Finnish())
            {
                for (int i = 0; i < frames.Count; i++)
                {
                    pipeline.ProcessFrame(frames[i], times[i]);
                    each?.Invoke(pipeline, i);
                    pipeline.Tick(times[i], true);
                }
                pipeline.Finish(times[times.Length - 1]);
            }
            return sink;
        }

        private static void SameExceptTheScreen(ListSink box, ListSink pointing)
        {
            Assert.Equal(box.Messages.Count, pointing.Messages.Count);
            for (int i = 0; i < box.Messages.Count; i++)
            {
                Message a = box.Messages[i], b = pointing.Messages[i];
                Assert.Equal(a.Type, b.Type);
                if (a.Type != "wand")
                {
                    Assert.Equal(a.Json, b.Json);
                    continue;
                }
                // "pos" and "dir" turn toward the pointer since 29 Nov (the drawn wand follows the real one); the
                // gestures and everything else are the box run's.
                foreach (string field in new[] { "t", "tracked", "speed" })
                    Assert.Equal(a.Raw(field), b.Raw(field));
            }
        }

        private static float[] Screen(Message m) =>
            m.Raw("screen").Trim('[', ']').Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();

        [Fact]
        public void Pointing_ChangesOnlyTheScreen_TheGesturesAreTheSame()
        {
            List<SensorFrame> frames = Frames();
            ListSink box = Run(frames, new PipelineSettings { Replay = true });
            ListSink pointing = Run(frames, new PipelineSettings { Replay = true, Pointing = PointingTestData.Calibration() });

            SameExceptTheScreen(box, pointing);
            Assert.Contains(SpellBook.Circle, box.Spells);
            Assert.Equal(box.Spells, pointing.Spells);
            // The pointer really is another one: some screen values differ from the box's.
            List<Message> boxWand = box.OfType("wand"), pointWand = pointing.OfType("wand");
            Assert.Contains(Enumerable.Range(0, boxWand.Count), i => boxWand[i].Raw("screen") != pointWand[i].Raw("screen"));
            Assert.All(pointWand, m => Assert.All(Screen(m), x => Assert.InRange(x, 0f, 1f)));
            // The wand's direction turns toward the pointer (unit length, toward the screen: +z in game space).
            Assert.Contains(Enumerable.Range(0, boxWand.Count), i => boxWand[i].Raw("dir") != pointWand[i].Raw("dir"));
            foreach (Message m in pointWand.Where(m => m.Raw("tracked") == "true"))
            {
                float[] d = m.Raw("dir").Trim('[', ']').Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                Assert.InRange(Math.Sqrt(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]), 0.98, 1.02);
                Assert.True(d[2] > 0f, "dir points toward the screen: " + m.Raw("dir"));
            }
        }

        [Fact]
        public void Pointing_SendsTheEstimatorsPointer_Clamped()
        {
            List<SensorFrame> frames = Frames(SpellBook.Thrust, 1);
            var expected = new List<string>();
            int wandBefore = 0;
            var tape = new ForearmTape();
            ListSink sent = Run(frames, new PipelineSettings { Replay = true, Pointing = PointingTestData.Calibration(), IrTips = tape, IrTipsRecordOnly = true },
                (pipeline, i) =>
                {
                    if (pipeline.WandMessages == wandBefore)
                        return; // no wand message for this frame (no player yet)
                    wandBefore = (int)pipeline.WandMessages;
                    PointingOutput p = pipeline.LastPointing;
                    expected.Add(p.Tracked ? string.Format(CultureInfo.InvariantCulture, "[{0:F3},{1:F3}]", PointingAim.Clamp01(p.U), PointingAim.Clamp01(p.V)) : null);
                });
            List<Message> wand = sent.OfType("wand");
            Assert.Equal(expected.Count, wand.Count);
            int tracked = 0;
            for (int i = 0; i < wand.Count; i++)
            {
                if (expected[i] == null)
                    continue;
                tracked++;
                Assert.Equal(expected[i], wand[i].Raw("screen"));
            }
            Assert.True(tracked > wand.Count / 2, tracked + " of " + wand.Count);
        }

        [Fact]
        public void Pointing_WithRecordOnlyTips_KeepsTheArmsWand_AndAimsFromTheTape()
        {
            List<SensorFrame> frames = Frames();
            ListSink box = Run(frames, new PipelineSettings { Replay = true });
            var sources = new List<PointingSource>();
            ListSink pointing = Run(frames,
                new PipelineSettings { Replay = true, Pointing = PointingTestData.Calibration(), IrTips = new ForearmTape { Sees = i => i % 10 < 7 }, IrTipsRecordOnly = true },
                (pipeline, i) => sources.Add(pipeline.LastPointing.Source));

            SameExceptTheScreen(box, pointing);      // the tips did not steer the wand
            Assert.Contains(PointingSource.Tape, sources);
        }

        [Fact]
        public void Pointing_ResetsForANewPlayer_AndCountsTheSources()
        {
            List<SensorFrame> frames = Frames(SpellBook.Circle, 1);
            BridgePipeline seen = null;
            Run(frames, new PipelineSettings { Replay = true, Pointing = PointingTestData.Calibration(), IrTips = new ForearmTape(), IrTipsRecordOnly = true },
                (pipeline, i) => seen = pipeline);
            Assert.NotNull(seen.AimLog);
            Assert.Equal(seen.WandMessages, seen.AimLog.TotalFrames);
            Assert.True(seen.AimLog.Total(PointingSource.Tape) > 0);
            Assert.Equal(0, seen.PointingErrors);
            Assert.StartsWith("aim: tape ", seen.AimLog.SummaryLine());

            // Box: no aim log at all.
            BridgePipeline plain = new BridgePipeline(new PipelineSettings(), new IMessageSink[0]);
            Assert.Null(plain.AimLog);
        }

        [Fact]
        public void AimLog_Lines()
        {
            var log = new AimLog();
            Assert.Equal("aim: no player (5 s)", log.TakeLine(5));
            for (int i = 0; i < 81; i++) log.Add(PointingSource.Tape);
            for (int i = 0; i < 7; i++) log.Add(PointingSource.Hold);
            for (int i = 0; i < 12; i++) log.Add(PointingSource.Arm);
            Assert.Equal("aim: tape 81% hold 7% arm 12% (5 s)", log.TakeLine(5.02));
            log.Add(PointingSource.None);
            log.Add(PointingSource.Arm);
            Assert.Equal("aim: tape 0% hold 0% arm 50% lost 50% (5 s)", log.TakeLine(5));
            Assert.Equal("aim: tape 79% hold 7% arm 13% lost 1% of the player's 102 frames", log.SummaryLine());   // 81, 7, 13, 1 of 102
        }

        [Fact]
        public void TryLoad_AMissingOrBadFile_IsOneWarning_AndTheBoxPointer()
        {
            string folder = PointingTestData.TempFolder();
            try
            {
                var warnings = new List<string>();
                Assert.Null(PointingAim.TryLoad(Path.Combine(folder, "none.txt"), warnings.Add));
                string warning = Assert.Single(warnings);
                Assert.Contains("none.txt", warning);
                Assert.Contains("calibrate-pointing", warning);
                Assert.Contains("box pointer", warning);

                string bad = Path.Combine(folder, "bad.txt");
                File.WriteAllText(bad, "this is not a calibration\n");
                warnings.Clear();
                Assert.Null(PointingAim.TryLoad(bad, warnings.Add));
                Assert.Contains("cannot read " + bad, Assert.Single(warnings));

                string good = PointingTestData.CalibrationFile(folder);
                warnings.Clear();
                PointingCalibration loaded = PointingAim.TryLoad(good, warnings.Add);
                Assert.NotNull(loaded);
                Assert.Empty(warnings);
                Assert.Contains("Pointer: where the wand points on the TV (--aim pointing, " + good, PointingAim.StartLine(AimMode.Pointing, loaded, good, true));
                Assert.Contains("box", PointingAim.StartLine(AimMode.Pointing, null, good, true));
                Assert.Contains("the default", PointingAim.StartLine(AimMode.Box, null, null, false));
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }

        [Fact]
        public void SaveWithBackup_KeepsThePreviousFile_AndLeavesNothingHalfWritten()
        {
            string folder = PointingTestData.TempFolder();
            try
            {
                string path = Path.Combine(folder, "sub", "pointing.txt");
                PointingCalibration c = PointingTestData.Calibration();
                PointingAim.SaveWithBackup(c, path, keepBackup: true);
                Assert.True(File.Exists(path));
                Assert.False(File.Exists(path + ".bak"));   // nothing was there before
                File.WriteAllText(path, File.ReadAllText(path) + "# the first one\n");
                PointingAim.SaveWithBackup(c, path, keepBackup: true);
                Assert.Contains("# the first one", File.ReadAllText(path + ".bak"));
                Assert.DoesNotContain("# the first one", File.ReadAllText(path));
                Assert.False(File.Exists(path + ".new"));
                Assert.NotNull(PointingCalibration.Load(path));
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }
    }

    /// <summary>run and replay with --aim pointing end to end (fake Kinect, console captured).</summary>
    [Collection(Captured.Collection)]
    public class PointingLiveTests
    {
        private const int Seed = 11;

        private static Captured.Result Run(ILiveSensor sensor, params string[] args) =>
            Captured.Run(() => LiveCommands.Run(CommandLine.Parse(new[] { "run", "--port", "59999", "--skip-mic-check" }.Concat(args).ToArray()),
                CancellationToken.None, Stopwatch.StartNew(), sensor));

        private static string FreeUdpPort()
        {
            using (var probe = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0)))
                return ((System.Net.IPEndPoint)probe.Client.LocalEndPoint).Port.ToString(CultureInfo.InvariantCulture);
        }

        [Fact]
        public void RunAimPointing_OpensTheInfraredRecordOnly_AndSaysWhichPointer()
        {
            List<SensorFrame> frames = Bridge.SaveAndLoad(SynthCommand.MakeFrames(SpellBook.Circle, Seed, 1)).Frames;
            string folder = PointingTestData.TempFolder();
            try
            {
                string file = PointingTestData.CalibrationFile(folder);
                FakeInfraredSource source = null;
                var sensor = new FakeSensor { Infrared = _ => source = new FakeInfraredSource(frames, speed: 4) };
                Captured.Result result = Run(sensor, "--aim", "pointing", "--pointing", file, "--verbose-wand");
                Assert.True(result.Thrown == null, result.Thrown?.ToString());
                Assert.Equal(0, result.Code);
                Assert.Equal(1, sensor.InfraredOpens);
                Assert.Equal(0, sensor.BodyOpens);
                Assert.Equal(1, source.Disposed);
                Assert.Contains("Pointer: where the wand points on the TV (--aim pointing, " + file, result.Out);
                Assert.Contains("--ir-record", result.Out);
                Assert.Contains("aim: tape ", result.Out);
                Assert.Contains("spell shield (circle", result.Out);
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }

        [Fact]
        public void RunAimPointing_WithoutTheFile_IsTheBoxPointer_ButKeepsTheInfraredForTheAttunement()
        {
            // 30 Nov: the infrared stays on (record-only) without a usable file, so the game's attunement can make one.
            List<SensorFrame> frames = Bridge.SaveAndLoad(SynthCommand.MakeFrames(SpellBook.Circle, Seed, 1)).Frames;
            string folder = PointingTestData.TempFolder();
            try
            {
                var sensor = new FakeSensor { Infrared = _ => new FakeInfraredSource(frames, speed: 4) };
                // Free ports: on the laptop the game's own bridge holds the usual attunement port while the tests run.
                Captured.Result result = Run(sensor, "--aim", "pointing", "--pointing", Path.Combine(folder, "missing.txt"), "--attune-dir", folder,
                                             "--attune-port", FreeUdpPort(), "--attune-reply-port", FreeUdpPort());
                Assert.True(result.Thrown == null, result.Thrown?.ToString());
                Assert.Equal(0, result.Code);
                Assert.Equal(1, sensor.InfraredOpens);
                Assert.Equal(0, sensor.BodyOpens);
                Assert.Single(result.Error.Split('\n'), l => l.Contains("--aim pointing"));
                Assert.Contains("missing.txt", result.Error);
                Assert.Contains("(--aim box), because the pointing calibration cannot be used", result.Out);
                Assert.Contains("--ir-record", result.Out);
                Assert.Contains("Attunement: the game can start one from its title", result.Out);
                Assert.DoesNotContain("aim: tape", result.Out);
                Assert.Contains("spell shield (circle", result.Out);
                Assert.Equal(IrTipSettings.PointingWandLength, sensor.LastOptions.FixedWandLength);
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }

        [Fact]
        public void RunAimPointing_WhenTheInfraredFails_GoesOnWithTheArm_NotExitCode4()
        {
            List<SensorFrame> frames = Bridge.SaveAndLoad(SynthCommand.MakeFrames(SpellBook.Circle, Seed, 1)).Frames;
            string folder = PointingTestData.TempFolder();
            try
            {
                string file = PointingTestData.CalibrationFile(folder);
                var sensor = new FakeSensor
                {
                    Infrared = _ => throw new FileNotFoundException("Kinect20.dll is missing"),
                    Bodies = () => new FakeInfraredSource(frames, speed: 4),
                };
                Captured.Result result = Run(sensor, "--aim", "pointing", "--pointing", file);
                Assert.True(result.Thrown == null, result.Thrown?.ToString());
                Assert.Equal(0, result.Code);
                Assert.Equal(1, sensor.InfraredOpens);
                Assert.Equal(1, sensor.BodyOpens);
                Assert.Contains("warning: the Kinect's infrared image could not be opened", result.Error);
                Assert.Contains("the pointer follows the arm alone", result.Error);
                Assert.Contains("from the arm alone (no infrared tips)", result.Out);
                Assert.Contains("aim: tape 0% hold 0% arm", result.Out);
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }

        [Fact]
        public void ReplayAimPointing_WorksWithAndWithoutRecordedTips()
        {
            List<SensorFrame> frames = SynthCommand.MakeFrames(SpellBook.Thrust, Seed, 1);
            string folder = PointingTestData.TempFolder();
            string plain = Bridge.TempRecording(frames, "thrust");
            try
            {
                string file = PointingTestData.CalibrationFile(folder);
                Captured.Result result = Captured.Run(() => LiveCommands.Replay(
                    CommandLine.Parse(new[] { "replay", plain, "--aim", "pointing", "--pointing", file, "--speed", "8", "--port", "59999" }),
                    CancellationToken.None, Stopwatch.StartNew()));
                Assert.True(result.Thrown == null, result.Thrown?.ToString());
                Assert.Equal(0, result.Code);
                Assert.Contains("from the arm alone (no infrared tips)", result.Out);
                Assert.Contains("aim: tape 0% hold 0% arm", result.Out);

                // --ir-tip still needs tips: an error as before.
                Captured.Result strict = Captured.Run(() => LiveCommands.Replay(
                    CommandLine.Parse(new[] { "replay", plain, "--aim", "pointing", "--pointing", file, "--ir-tip", "--port", "59999" }),
                    CancellationToken.None, Stopwatch.StartNew()));
                Assert.NotNull(strict.Thrown);
                Assert.Contains("no infrared tip records", strict.Thrown.Message);
            }
            finally
            {
                File.Delete(plain);
                PointingTestData.Delete(folder);
            }
        }
    }

    /// <summary>calibrate-pointing's logic without the window: dots, samples, repeats, pauses, the fit, files and test mode.</summary>
    public class PointingCalibrationTests
    {
        private const double Fps = 30;

        /// <summary>A frame at <paramref name="now"/> for a player pointing at nothing in particular (the session does not look).</summary>
        private static CalibrationFrame Frame(double now, bool body = true, bool tape = true, AimInput? input = null) =>
            new CalibrationFrame
            {
                Now = now, SensorTime = now + 100, HasBody = body, TapeFound = body && tape, Distance = body ? 2.1f : 0f,
                Input = input ?? new AimInput { Time = now + 100, HandTracked = body, Hand = new Vec3(0.2f, 0.1f, 2f), TapeFound = body && tape },
            };

        /// <summary>Feeds frames at 30 fps from <paramref name="from"/> to <paramref name="to"/> (with Tick after each).</summary>
        private static double Feed(CalibrationSession s, double from, double to, Func<double, bool> body = null, Func<double, bool> tape = null,
            Func<double, CalibrationDot, AimInput?> input = null)
        {
            double t = from;
            for (; t < to; t += 1 / Fps)
            {
                bool b = body?.Invoke(t) ?? true;
                s.OnFrame(Frame(t, b, tape?.Invoke(t) ?? true, input?.Invoke(t, s.CurrentDot)));
                s.Tick(t + 0.001);
            }
            return t;
        }

        private static CalibrationSession Started(out double t, CalibrationOptions options = null)
        {
            var s = new CalibrationSession(options ?? new CalibrationOptions { Person = "p05" });
            t = Feed(s, 0, 1.0);                   // the player is there before ENTER
            Assert.Equal(CalibrationPhase.Intro, s.Phase);
            Assert.True(s.PlayerSeen);
            s.Press(CalibrationKey.Enter, t);
            Assert.Equal(CalibrationPhase.Countdown, s.Phase);
            Assert.Equal(1, s.Round);
            return s;
        }

        /// <summary>--auto: one round fed through to its fit, which is answered with <paramref name="qualityCm"/>.</summary>
        private static double AutoRound(CalibrationSession s, double t, double qualityCm)
        {
            // Intro until it starts by itself (instructions 5 s, the player seen 2 s), then the countdown and 13 dots.
            double start = t;
            while (s.Phase == CalibrationPhase.Intro && t < start + 20)
                t = Feed(s, t, t + 0.5);
            Assert.Equal(CalibrationPhase.Countdown, s.Phase);
            t = Feed(s, t, t + 4.0 + 13 * 3.2 + 0.2);
            Assert.Equal(CalibrationPhase.Fitting, s.Phase);
            Assert.NotNull(s.TakeFitRequest());
            s.FitFinished(new CalibrationFitOutcome { Calibration = PointingTestData.Calibration(), SavedTo = "x.txt", Headline = "ok",
                                                      ErrorCm = qualityCm, QualityCm = qualityCm }, t);
            Assert.Equal(CalibrationPhase.Results, s.Phase);
            return t;
        }

        private static readonly Vec3 QuickHead = new Vec3(0f, 0.7f, 2.3f);

        /// <summary>A frame of a player 2.3 m away whose wand tip is at <paramref name="tip"/> (null: the tape unseen).</summary>
        private static CalibrationFrame QuickFrame(double now, Vec3? tip) =>
            new CalibrationFrame
            {
                Now = now, SensorTime = now + 100, HasBody = true, TapeFound = tip.HasValue, Distance = 2.3f,
                Input = new AimInput
                {
                    Time = now + 100, HandTracked = true, HeadTracked = true, Hand = new Vec3(0.25f, 0.3f, 1.9f), Head = QuickHead,
                    TapeFound = tip.HasValue, TapePoint = tip ?? Vec3.Zero, TapeRay = tip.HasValue ? tip.Value.Normalized : Vec3.Zero,
                },
            };

        /// <summary>
        /// Quick: the seconds from the first dot's appearance to its hold, the tip at <paramref name="tip"/>(seconds since it
        /// appeared); checks the 9 dots and the 1.2 s hold on the way.
        /// </summary>
        private static double QuickMoveSeconds(Func<double, Vec3?> tip)
        {
            CalibrationSession s = Started(out double t, new CalibrationOptions { Person = "p05", Quick = true });
            Assert.Equal(9, s.Queue.Count);
            Assert.Equal(9, s.DotsPerRound);
            for (; s.Phase == CalibrationPhase.Countdown && t < 10; t += 1 / Fps) { s.OnFrame(QuickFrame(t, tip(0))); s.Tick(t + 0.001); }
            Assert.Equal(CalibrationPhase.Move, s.Phase);
            double appeared = s.PhaseStart;
            for (; s.Phase == CalibrationPhase.Move && t < appeared + 5; t += 1 / Fps) { s.OnFrame(QuickFrame(t, tip(t - appeared))); s.Tick(t + 0.001); }
            Assert.Equal(CalibrationPhase.Hold, s.Phase);
            double holdStart = s.PhaseStart;
            for (; s.Phase == CalibrationPhase.Hold && t < holdStart + 3; t += 1 / Fps) { s.OnFrame(QuickFrame(t, tip(t - appeared))); s.Tick(t + 0.001); }
            Assert.Equal(CalibrationPhase.Move, s.Phase);
            Assert.InRange(s.PhaseStart - holdStart, 1.19, 1.21);
            return holdStart - appeared;
        }

        [Fact]
        public void Quick_TheHoldStartsOnceTheWandRests()
        {
            // The tip sweeps for 0.8 s (about 1.3 cm a frame), then rests with a 0.3 mm tremor: the hold starts once the
            // rest window (0.3 s) has only resting frames.
            double held = QuickMoveSeconds(a => new Vec3(0.25f + 0.4f * (float)Math.Min(a, 0.8) + 0.0003f * (float)Math.Sin(a * 40), 0.3f, 1.8f));
            Assert.InRange(held, 1.0, 1.2);
        }

        [Fact]
        public void Quick_NotBeforeTheShortestMove()
        {
            double held = QuickMoveSeconds(a => new Vec3(0.25f, 0.3f, 1.8f));   // resting there all along
            Assert.InRange(held, 0.39, 0.5);
        }

        [Fact]
        public void Quick_AWandThatNeverRests_GetsTheLongestMove()
        {
            double held = QuickMoveSeconds(a => new Vec3(0.25f + 0.1f * (float)a, 0.3f, 1.8f));   // a steady drift, 10 cm/s
            Assert.InRange(held, 2.45, 2.55);
        }

        [Fact]
        public void Quick_WithTheTapeUnseen_TheHoldStartsAfterTheUsualMove()
        {
            double held = QuickMoveSeconds(a => null);
            Assert.InRange(held, 1.15, 1.3);
        }

        [Fact]
        public void Quick_IsOffByDefault_ThirteenDots()
        {
            CalibrationSession s = Started(out double _);
            Assert.Equal(13, s.Queue.Count);
            Assert.Equal(13, s.DotsPerRound);
        }

        [Fact]
        public void Auto_LeavesOutARoundThatMakesTheCalibrationWorse()
        {
            string folder = PointingTestData.TempFolder();
            try
            {
                List<PointingSample> all = PointingSynthetic.Generate(new PointingSynthOptions { Seed = 7, People = 1, Distances = new[] { 2f, 2f, 2f } }).Samples;
                // Round 3 is spoiled: every frame is labelled with another dot (as if the player pointed elsewhere).
                var spoiled = all.Select(p =>
                {
                    if (p.Round != 3) return p;
                    float[] other = PointingDots.Standard[(p.Dot + 5) % PointingDots.Standard.Length];
                    PointingSample q = p;
                    q.U = other[0];
                    q.V = other[1];
                    return q;
                }).ToList();
                foreach (bool keepBest in new[] { true, false })
                {
                    var fitting = new CalibrationFitting { KeepBest = keepBest, OutPath = Path.Combine(folder, keepBest + ".txt"), FitOptions = new PointingFitOptions() };
                    CalibrationFitOutcome two = fitting.FitAndSave(spoiled.Where(p => p.Round <= 2).ToList());
                    Assert.NotNull(two.Calibration);
                    Assert.Equal(0, two.DroppedRound);
                    CalibrationFitOutcome three = fitting.FitAndSave(spoiled);
                    Assert.NotNull(three.Calibration);
                    if (keepBest)
                    {
                        Assert.Equal(3, three.DroppedRound);
                        Assert.Contains(3, fitting.ExcludedRounds);
                        Assert.True(three.QualityCm <= two.QualityCm + 0.5, three.QualityCm + " vs " + two.QualityCm);
                    }
                    else
                    {
                        Assert.Equal(0, three.DroppedRound);
                        Assert.True(three.QualityCm > two.QualityCm + 1.0, three.QualityCm + " vs " + two.QualityCm);
                    }
                }
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        }

        [Fact]
        public void Auto_StartsWhenThePlayerIsSeen_WithoutKeys()
        {
            var s = new CalibrationSession(new CalibrationOptions { Person = "p05", Auto = true });
            Assert.False(s.CanTest);
            // Nobody there: it waits.
            double t = Feed(s, 0, 10, body: _ => false);
            Assert.Equal(CalibrationPhase.Intro, s.Phase);
            Assert.False(s.PlayerSeen);
            // The player steps in: after 2 s in view it starts (the instructions were up for 5 s already).
            t = Feed(s, t, t + 1.5);
            Assert.Equal(CalibrationPhase.Intro, s.Phase);
            Assert.InRange(s.AutoSecondsLeft(t), 1, 2);
            t = Feed(s, t, t + 0.7);
            Assert.Equal(CalibrationPhase.Countdown, s.Phase);
            Assert.Equal(1, s.Round);
            Assert.Equal(CalibrationSession.AutoPlans[0].Where, s.Plan.Where);
        }

        [Fact]
        public void Auto_GoesOnWithAnotherGrip_UntilThreeGripsAreIn_AndTheCalibrationIsGood()
        {
            var s = new CalibrationSession(new CalibrationOptions { Person = "p05", Auto = true });
            Assert.Equal(3, s.Options.AutoMinRounds);
            double t = AutoRound(s, 0, 5.0);
            Assert.False(s.AutoFinished);                    // good, but one round is not enough
            t = Feed(s, t, t + 6.5);                          // the results stay up 6 s, then the next round's instructions
            Assert.Equal(CalibrationPhase.Intro, s.Phase);
            Assert.Equal(CalibrationSession.AutoPlans[1].Where, s.Plan.Where);
            t = AutoRound(s, t, 5.0);                        // round 2: good, but two grips are not enough either (30 Nov)
            Assert.False(s.AutoFinished);
            t = Feed(s, t, t + 6.5);
            Assert.Equal(CalibrationPhase.Intro, s.Phase);
            Assert.Equal(CalibrationSession.AutoPlans[2].Where, s.Plan.Where);
            t = AutoRound(s, t, 7.5);                        // round 3: good enough
            Assert.Equal(3, s.Round);
            Assert.True(s.AutoFinished);
            Assert.Equal(3, s.AutoSecondsLeft(t));           // the last results stay up 3 s only (the end says it again)
            t = Feed(s, t, t + 2.7);
            Assert.Equal(CalibrationPhase.Results, s.Phase);
            t = Feed(s, t, t + 0.5);
            Assert.Equal(CalibrationPhase.Done, s.Phase);
            Assert.True(s.Saved);
        }

        [Fact]
        public void Auto_ThePlans_AreTheWayYouPlay_ArmOut_AndAStepToEitherSide()
        {
            // 30 Nov: no "wand near the chest" round any more (it added nothing at the height people play).
            Assert.Equal(4, CalibrationSession.AutoPlans.Length);
            Assert.Contains("the way you do when you play", CalibrationSession.AutoPlans[0].Where);
            Assert.Contains("no need to raise it to your eye", CalibrationSession.AutoPlans[0].Where);
            Assert.Contains("stretch your arm out", CalibrationSession.AutoPlans[1].Where);
            Assert.Contains("LEFT", CalibrationSession.AutoPlans[2].Where);
            Assert.Contains("RIGHT", CalibrationSession.AutoPlans[3].Where);
            Assert.DoesNotContain(CalibrationSession.AutoPlans, p => p.Where.Contains("chest") || p.Where.Contains("wrist"));
            Assert.All(CalibrationSession.AutoPlans, p => Assert.Equal(2.0f, p.DistanceHint));
            Assert.Equal(4, new CalibrationOptions().AutoMaxRounds);
            Assert.Equal(16.0, new CalibrationOptions().AutoGoodCm);
        }

        [Fact]
        public void Auto_EnterSkipsTheResultsWait_AfterTheLastOneItFinishes()
        {
            var s = new CalibrationSession(new CalibrationOptions { Person = "p05", Auto = true, AutoMinRounds = 1 });
            s.Begin(0);
            double t = AutoRound(s, 0, 20.0);                // not good (over 16 cm): another round follows
            s.Press(CalibrationKey.Enter, t);
            Assert.Equal(CalibrationPhase.Intro, s.Phase);
            Assert.Equal(1, s.Round);
            t = AutoRound(s, t, 4.0);                        // good: these results are the last
            Assert.True(s.AutoFinished);
            s.Press(CalibrationKey.Enter, t + 1);
            Assert.Equal(CalibrationPhase.Done, s.Phase);

            // A session made long after the bridge started: its first instructions are up for the full 8 s (the first
            // round's intro is longer than the next ones' 5 s: it has more to read).
            var late = new CalibrationSession(new CalibrationOptions { Auto = true });
            late.Begin(100);
            Feed(late, 100, 104);
            Assert.Equal(CalibrationPhase.Intro, late.Phase);
            Assert.Equal(4, late.AutoSecondsLeft(104));
            Feed(late, 104, 107.5);
            Assert.Equal(CalibrationPhase.Intro, late.Phase);
            Feed(late, 107.5, 108.2);
            Assert.Equal(CalibrationPhase.Countdown, late.Phase);
        }

        [Fact]
        public void Auto_TheFirstIntroIs8s_TheNextOnes5s_TheLastResults3s()
        {
            var o = new CalibrationOptions();
            Assert.Equal(8.0, o.AutoFirstIntroSeconds);
            Assert.Equal(5.0, o.AutoIntroSeconds);
            Assert.Equal(6.0, o.AutoResultSeconds);
            Assert.Equal(3.0, o.AutoLastResultSeconds);
            var s = new CalibrationSession(new CalibrationOptions { Person = "p05", Auto = true });
            s.Begin(0);
            Assert.Equal(8.0, s.IntroSeconds);
            double t = 0;
            while (s.Phase == CalibrationPhase.Intro && t < 20)
                t = Feed(s, t, t + 0.1);
            Assert.InRange(t, 7.9, 8.4);                     // round 1's intro: 8 s
            t = AutoRound(s, t, 5.0);
            Assert.Equal(6.0, s.ResultSeconds);              // not the last: 6 s
            t = Feed(s, t, t + 6.2);
            Assert.Equal(CalibrationPhase.Intro, s.Phase);
            Assert.Equal(5.0, s.IntroSeconds);               // round 2's intro: 5 s
            double intro = s.PhaseStart;
            while (s.Phase == CalibrationPhase.Intro && t < intro + 10)
                t = Feed(s, t, t + 0.1);
            Assert.InRange(t - intro, 4.9, 5.4);
        }

        [Fact]
        public void TheSteadyTape_IgnoresSingleMissedFrames_ButNotALongerLoss()
        {
            var s = new CalibrationSession(new CalibrationOptions { Person = "p05", Auto = true });
            Assert.False(s.TapeSteady);                      // nothing seen yet
            // Every fourth frame without the tape (a Kinect that misses it now and then): TapeNow flickers, TapeSteady not.
            int frame = 0, nowFlips = 0, steadyFlips = 0;
            bool lastNow = true, lastSteady = true;
            double t = 0;
            for (; t < 3; t += 1 / Fps, frame++)
            {
                s.OnFrame(Frame(t, tape: frame % 4 != 3));
                if (frame > 0 && s.TapeNow != lastNow) nowFlips++;
                if (frame > 0 && s.TapeSteady != lastSteady) steadyFlips++;
                lastNow = s.TapeNow;
                lastSteady = s.TapeSteady;
            }
            Assert.True(nowFlips > 30, nowFlips + " flips of TapeNow");
            Assert.Equal(0, steadyFlips);
            Assert.True(s.TapeSteady);
            // The tape gone for good: TapeSteady follows within about a third of a second (fewer than 5 of 15 frames).
            for (double end = t + 1; t < end; t += 1 / Fps)
                s.OnFrame(Frame(t, tape: true));
            double lost = t;
            while (s.TapeSteady && t < lost + 2)
            {
                s.OnFrame(Frame(t, tape: false));
                t += 1 / Fps;
            }
            Assert.False(s.TapeSteady);
            Assert.InRange(t - lost, 0.3, 0.45);
            // Back: true again as soon as half of the window has it (8 of 15 frames).
            double back = t;
            while (!s.TapeSteady && t < back + 2)
            {
                s.OnFrame(Frame(t, tape: true));
                t += 1 / Fps;
            }
            Assert.InRange(t - back, 0.2, 0.35);
        }

        [Fact]
        public void Auto_StopsAfterTheLastRound_EvenIfNotGood()
        {
            var s = new CalibrationSession(new CalibrationOptions { Person = "p05", Auto = true, AutoMaxRounds = 3 });
            double t = 0;
            for (int round = 1; round <= 3; round++)
            {
                t = AutoRound(s, t, 20.0);
                if (round < 3)
                {
                    Assert.False(s.AutoFinished);
                    t = Feed(s, t, t + 6.5);
                }
            }
            Assert.True(s.AutoFinished);
            t = Feed(s, t, t + 6.5);
            Assert.Equal(CalibrationPhase.Done, s.Phase);
        }

        [Fact]
        public void Manual_DoesNotStartOrFinishByItself()
        {
            var s = new CalibrationSession(new CalibrationOptions { Person = "p05" });
            double t = Feed(s, 0, 20);
            Assert.Equal(CalibrationPhase.Intro, s.Phase);
            s.Press(CalibrationKey.Enter, t);
            t = Feed(s, t, t + 4.0 + 13 * 3.2 + 0.2);
            s.TakeFitRequest();
            s.FitFinished(new CalibrationFitOutcome { Calibration = PointingTestData.Calibration(), SavedTo = "x.txt", QualityCm = 3 }, t);
            t = Feed(s, t, t + 30);
            Assert.Equal(CalibrationPhase.Results, s.Phase);
        }

        [Fact]
        public void TheDots_AreTheCoresLayout_ShownCentreFirst()
        {
            Assert.Equal(13, CalibrationSession.Dots.Length);
            Assert.Equal(13, CalibrationSession.Order.Distinct().Count());
            Assert.Equal(0, CalibrationSession.Order[0]);
            for (int i = 0; i < 13; i++)
            {
                Assert.Equal(i, CalibrationSession.Dots[i].Id);
                Assert.Equal(PointingDots.Standard[i][0], CalibrationSession.Dots[i].U);
                Assert.Equal(PointingDots.Standard[i][1], CalibrationSession.Dots[i].V);
            }
            Assert.Equal(0.5f, CalibrationSession.Dots[0].U);
            Assert.Equal(9, CalibrationSession.Dots.Count(d => (d.U == 0.1f || d.U == 0.5f || d.U == 0.9f) && (d.V == 0.1f || d.V == 0.5f || d.V == 0.9f)));
        }

        [Fact]
        public void ARound_GivesThirteenDots_ItsHoldFramesAsSamples_AndAFitRequest()
        {
            CalibrationSession s = Started(out double t);
            double end = Feed(s, t, t + 4.0 + 13 * 3.2 + 0.2);
            Assert.Equal(CalibrationPhase.Fitting, s.Phase);
            Assert.Equal(13, s.DotRecords.Count);
            Assert.Equal(CalibrationSession.Order, s.DotRecords.Select(d => d.Dot).ToArray());
            List<DotRecord> finished = s.TakeFinishedDots();
            Assert.Equal(13, finished.Count);
            Assert.Empty(s.TakeFinishedDots());

            foreach (DotRecord d in s.DotRecords)
            {
                Assert.InRange(d.Samples, 48, 53);      // (2.0 - 0.3) s at 30 fps
                Assert.Equal(d.Samples, d.Frames);
                Assert.Equal(1f, d.TapeShare);
                Assert.False(d.Repeat);
                Assert.Equal(2.0, d.TEnd - d.TStart, 1e-6);
                Assert.Equal(2.0f, d.DistanceHint);
            }
            Assert.Equal(s.DotRecords.Sum(d => d.Samples), s.Samples.Count);
            Assert.All(s.Samples, p => Assert.Equal("p05", p.Person));
            Assert.All(s.Samples, p => Assert.Equal(1, p.Round));
            Assert.All(s.Samples, p => Assert.Equal(CalibrationSession.Dots[p.Dot].U, p.U));
            Assert.All(s.Samples, p => Assert.Equal(CalibrationSession.Dots[p.Dot].V, p.V));
            // The samples are the hold's frames after the first 0.3 s, on the recording's clock (+100 here).
            DotRecord first = s.DotRecords[0];
            Assert.All(s.Samples.Where(p => p.Dot == first.Dot), p => Assert.InRange(p.Input.Time, first.TStart + 0.3 - 1e-6, first.TEnd));

            IReadOnlyList<PointingSample> request = s.TakeFitRequest();
            Assert.NotNull(request);
            Assert.Equal(s.Samples.Count, request.Count);
            Assert.Null(s.TakeFitRequest());          // once

            s.FitFinished(new CalibrationFitOutcome { Calibration = PointingTestData.Calibration(), SavedTo = "x.txt", Headline = "ok" }, end);
            Assert.Equal(CalibrationPhase.Results, s.Phase);
            Assert.True(s.Saved);
            Assert.True(s.CanTest);
            Assert.Equal(1.5f, s.NextPlan.DistanceHint);
            s.Press(CalibrationKey.Enter, end + 1);
            Assert.Equal(CalibrationPhase.Intro, s.Phase);
            Assert.Equal(1.5f, s.Plan.DistanceHint);
            s.Press(CalibrationKey.Enter, end + 2);
            Assert.Equal(2, s.Round);
            Assert.Equal(CalibrationPhase.Countdown, s.Phase);
        }

        [Fact]
        public void ADotWithTooLittleTape_IsRepeatedOnceAtTheEnd()
        {
            CalibrationSession s = Started(out double t);
            // The tape is seen only 20 % of the time while dot 5 (the third shown) is up, every time it is up.
            double end = Feed(s, t, t + 4.0 + 15 * 3.2, tape: x => s.CurrentDot.Id != 5 || (int)(x * Fps) % 5 == 0);
            Assert.Equal(CalibrationPhase.Fitting, s.Phase);
            Assert.Equal(14, s.DotRecords.Count);
            List<DotRecord> five = s.DotRecords.Where(d => d.Dot == 5).ToList();
            Assert.Equal(2, five.Count);
            Assert.False(five[0].Repeat);
            Assert.True(five[1].Repeat);              // the repeat still had little tape: not repeated again
            Assert.InRange(five[0].TapeShare, 0.1f, 0.3f);
            Assert.Equal(5, s.DotRecords.Last().Dot);
        }

        [Fact]
        public void ALostPlayer_PausesTheRound_AndTheDotStartsAgain()
        {
            CalibrationSession s = Started(out double t);
            t = Feed(s, t, t + 4.0 + 3.2 + 1.2 + 0.5);    // the second dot's hold has started
            Assert.Equal(CalibrationPhase.Hold, s.Phase);
            CalibrationDot dot = s.CurrentDot;
            Assert.Equal(1, s.DotRecords.Count);
            int samplesBefore = s.Samples.Count;

            t = Feed(s, t, t + 1.5, body: _ => false);
            Assert.Equal(CalibrationPhase.Paused, s.Phase);
            Assert.False(s.PlayerSeen);
            Assert.Equal(samplesBefore, s.Samples.Count);  // the interrupted hold gave nothing
            t = Feed(s, t, t + 0.3);
            Assert.Equal(CalibrationPhase.Paused, s.Phase); // back, but not long enough yet
            t = Feed(s, t, t + 0.4);
            Assert.Equal(CalibrationPhase.Move, s.Phase);
            Assert.Equal(dot.Id, s.CurrentDot.Id);

            Feed(s, t, t + 12 * 3.2 + 0.5);
            Assert.Equal(CalibrationPhase.Fitting, s.Phase);
            Assert.Equal(13, s.DotRecords.Count);
            Assert.Single(s.DotRecords, d => d.Dot == dot.Id);
        }

        [Fact]
        public void NoPlayerAtTheEndOfTheCountdown_WaitsForThem()
        {
            var s = new CalibrationSession(new CalibrationOptions());
            s.Press(CalibrationKey.Enter, 0);
            double t = Feed(s, 0, 4.5, body: _ => false);
            Assert.Equal(CalibrationPhase.Paused, s.Phase);
            t = Feed(s, t, t + 0.7);
            Assert.Equal(CalibrationPhase.Move, s.Phase);
            Assert.Equal(0, s.CurrentDot.Id);
        }

        [Fact]
        public void Escape_FinishesFromAnywhere_TestModeGoesBack()
        {
            CalibrationSession s = Started(out double t);
            t = Feed(s, t, t + 6);
            s.Press(CalibrationKey.Escape, t);
            Assert.Equal(CalibrationPhase.Done, s.Phase);
            Assert.False(s.Saved);

            var intro = new CalibrationSession(new CalibrationOptions());
            intro.Press(CalibrationKey.Test, 0);         // no calibration yet: T does nothing
            Assert.Equal(CalibrationPhase.Intro, intro.Phase);
            intro.Press(CalibrationKey.Escape, 0.1);
            Assert.Equal(CalibrationPhase.Done, intro.Phase);
        }

        [Fact]
        public void TestMode_AimsWithTheSavedCalibration_AndCountsHits()
        {
            CalibrationSession s = Started(out double t, new CalibrationOptions { Seed = 4 });
            t = Feed(s, t, t + 4.0 + 13 * 3.2 + 0.2);
            Assert.NotNull(s.TakeFitRequest());
            PointingCalibration calibration = PointingTestData.Calibration();
            s.FitFinished(new CalibrationFitOutcome { Calibration = calibration, SavedTo = "x.txt" }, t);
            s.Press(CalibrationKey.Test, t);
            Assert.Equal(CalibrationPhase.Test, s.Phase);

            // A player aiming exactly where the target is: the synthetic samples of the dot nearest to it.
            List<PointingSample> samples = PointingTestData.Samples();
            int k = 0;
            Func<double, CalibrationDot, AimInput?> aimAtTarget = (x, dot) =>
            {
                List<PointingSample> near = samples.OrderBy(p => s.Distance(p.U, p.V, s.TargetU, s.TargetV)).Take(1).ToList();
                PointingSample best = samples.Where(p => p.Dot == near[0].Dot && p.Input.TapeFound).Skip(k++ % 20).First();
                AimInput a = best.Input;
                a.Time = x + 100;
                return a;
            };
            t = Feed(s, t, t + 8, input: aimAtTarget);
            Assert.True(s.TestOutput.Tracked);
            Assert.Equal(PointingSource.Tape, s.TestOutput.Source);
            s.Press(CalibrationKey.Escape, t);
            Assert.Equal(CalibrationPhase.Results, s.Phase);
        }

        [Fact]
        public void NextPersonId_IsOneMoreThanTheHighest()
        {
            string folder = PointingTestData.TempFolder();
            try
            {
                Assert.Equal("p01", CalibrationFiles.NextPersonId(Path.Combine(folder, "none")));
                Assert.Equal("p01", CalibrationFiles.NextPersonId(folder));
                Directory.CreateDirectory(Path.Combine(folder, "p01"));
                Directory.CreateDirectory(Path.Combine(folder, "p03"));
                Directory.CreateDirectory(Path.Combine(folder, "practice"));
                Assert.Equal("p04", CalibrationFiles.NextPersonId(folder));

                CalibrationFiles a = CalibrationFiles.Create(folder, "p04", new DateTime(2026, 11, 29, 21, 5, 9));
                Assert.Equal("calib-210509", a.BaseName);
                File.WriteAllText(a.RecordingPath, "");
                CalibrationFiles b = CalibrationFiles.Create(folder, "p04", new DateTime(2026, 11, 29, 21, 5, 9));
                Assert.Equal("calib-210509-2", b.BaseName);
                Assert.Equal(Path.Combine(folder, "p04", "calib-210509-2.dots.tsv"), b.DotsPath);
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }

        [Fact]
        public void TheSensorLoop_PicksThePlayer_RecordsTheTips_AndQueuesFrames()
        {
            List<SensorFrame> frames = Bridge.SaveAndLoad(SynthCommand.MakeFrames(SpellBook.Thrust, 11, 1)).Frames;
            string folder = PointingTestData.TempFolder();
            try
            {
                string rec = Path.Combine(folder, "calib.rec");
                var tips = new ForearmTape { Sees = i => i % 2 == 0 };
                using (var recorder = new RecordingWriter(rec, LiveCommands.RecordingMetadata(null, false, "calibrate-pointing",
                           IrTipSettings.DetectorOptions(null), IrMode.Record, null, aim: "calibration")))
                {
                    var loop = new CalibrationSensorLoop(new FakeInfraredSource(frames), tips, recorder, false, Stopwatch.StartNew(), null);
                    foreach (SensorFrame f in frames)
                        loop.Process(f);
                    Assert.Equal(frames.Count, loop.FramesRead);
                    Assert.Equal(frames.Count, loop.Frames.Count);
                    List<CalibrationFrame> queued = loop.Frames.ToList();
                    Assert.True(queued.Count(f => f.HasBody) > frames.Count / 2);
                    Assert.Contains(queued, f => f.HasBody && f.TapeFound && f.Input.TapeFound);
                    Assert.Contains(queued, f => f.HasBody && !f.TapeFound);
                    Assert.All(queued.Where(f => f.HasBody), f => Assert.InRange(f.Distance, 1f, 3f));
                    Assert.Equal(loop.PlayerFrames, queued.Count(f => f.HasBody));
                    Assert.Equal(frames.Count, recorder.FrameCount);
                }
                string[] lines = File.ReadAllLines(rec);
                Assert.Contains("# aim=calibration", lines);
                Assert.Contains("# ir_mode=record", lines);
                Assert.Contains(lines, l => l.StartsWith("#ir "));
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }

        [Fact]
        public void TheRunner_FitsAfterARound_WithTheRealFitter_AndWritesTheFiles()
        {
            string folder = PointingTestData.TempFolder();
            try
            {
                string outPath = Path.Combine(folder, "cal", "pointing.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllText(outPath, "# an older calibration\n");
                CalibrationFiles files = CalibrationFiles.Create(folder, "p02", new DateTime(2026, 11, 29, 20, 0, 0));
                var fitting = new CalibrationFitting
                {
                    OutPath = outPath, Files = files, FitOptions = new PointingFitOptions(),
                    Metadata = new Dictionary<string, string> { ["screen_inches"] = "65", ["person"] = "p02" },
                };
                var session = new CalibrationSession(new CalibrationOptions { Person = "p02" });
                var queue = new ConcurrentQueue<CalibrationFrame>();
                double clock = 0;
                var log = new List<string>();
                var runner = new CalibrationRunner(session, queue, () => clock, fitting.FitAndSave, files, l => { lock (log) log.Add(l); });

                // The synthetic player of Wand.Core aims at whichever dot is up (its samples for that dot, in turn).
                List<PointingSample> synthetic = PointingTestData.Samples(5);
                var byDot = synthetic.GroupBy(p => p.Dot).ToDictionary(g => g.Key, g => g.ToList());
                int k = 0;
                void FeedUntil(double until)
                {
                    for (; clock < until; clock += 1 / Fps)
                    {
                        List<PointingSample> list = byDot[session.CurrentDot.Id];
                        AimInput input = list[k++ % list.Count].Input;
                        input.Time = clock;
                        queue.Enqueue(new CalibrationFrame { Now = clock, SensorTime = clock, HasBody = true, TapeFound = input.TapeFound, Input = input, Distance = 2f });
                        runner.Step();
                    }
                }

                FeedUntil(1.0);
                runner.Press(CalibrationKey.Enter);
                FeedUntil(1.0 + 4.0 + 13 * 3.2 + 0.5);
                Assert.Equal(CalibrationPhase.Fitting, session.Phase);
                var wait = Stopwatch.StartNew();
                while (session.Phase == CalibrationPhase.Fitting && wait.Elapsed.TotalSeconds < 120)
                {
                    Thread.Sleep(20);
                    runner.Step();
                }
                Assert.Equal(CalibrationPhase.Results, session.Phase);
                CalibrationFitOutcome fit = session.LastFit;
                Assert.True(fit.Error == null, fit.Error);
                Assert.Equal(outPath, fit.SavedTo);
                Assert.Null(fit.SaveError);
                Assert.True(session.Saved);
                Assert.NotNull(fit.ErrorCm);
                Assert.InRange(fit.ErrorCm.Value, 0.1, 25);
                Assert.StartsWith("Pointer error about ", fit.Headline);
                Assert.NotEmpty(fit.Table);

                Assert.Contains("# an older calibration", File.ReadAllText(outPath + ".bak"));
                Assert.NotNull(PointingCalibration.Load(outPath));
                Assert.NotNull(PointingCalibration.Load(files.CalibrationCopyPath));
                string[] dots = File.ReadAllLines(files.DotsPath);
                Assert.Equal(CalibrationFiles.DotsHeader, dots[0]);
                Assert.Equal(14, dots.Length);
                List<PointingSample> saved = PointingSamplesTsv.Read(files.SamplesPath, out Dictionary<string, string> meta);
                Assert.Equal(session.Samples.Count, saved.Count);
                Assert.Equal("65", meta["screen_inches"]);
                Assert.Equal(13, saved.Select(p => p.Dot).Distinct().Count());

                // Another round's save keeps the .bak from before the session.
                Assert.Null(runner.Finish(TimeSpan.FromSeconds(1)));
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }

        [Fact]
        public void AFailingFit_IsShown_AndNothingIsSaved()
        {
            var session = new CalibrationSession(new CalibrationOptions());
            var queue = new ConcurrentQueue<CalibrationFrame>();
            double clock = 0;
            var runner = new CalibrationRunner(session, queue, () => clock, _ => throw new InvalidOperationException("boom"), null, null);
            runner.Press(CalibrationKey.Enter);
            for (; clock < 4.0 + 13 * 3.2 + 0.5; clock += 1 / Fps)
            {
                queue.Enqueue(Frame(clock));
                runner.Step();
            }
            var wait = Stopwatch.StartNew();
            while (session.Phase == CalibrationPhase.Fitting && wait.Elapsed.TotalSeconds < 10)
            {
                Thread.Sleep(10);
                runner.Step();
            }
            Assert.Equal(CalibrationPhase.Results, session.Phase);
            Assert.Contains("boom", session.LastFit.Error);
            Assert.False(session.Saved);
            Assert.False(session.CanTest);
        }
    }

    /// <summary>pointing-fit: the offline refit from samples files, with the predictions for the ML tools.</summary>
    [Collection(Captured.Collection)]
    public class PointingFitCommandTests
    {
        [Fact]
        public void PointingFit_SavesTheCalibration_AndThePredictions()
        {
            string folder = PointingTestData.TempFolder();
            try
            {
                string a = Path.Combine(folder, "a.samples.tsv"), b = Path.Combine(folder, "b.samples.tsv");
                List<PointingSample> samples = PointingTestData.Samples(7);
                int half = samples.Count / 2;
                PointingSamplesTsv.Write(a, samples.Take(half), new Dictionary<string, string> { ["screen_inches"] = "65" });
                PointingSamplesTsv.Write(b, samples.Skip(half));
                string outPath = Path.Combine(folder, "pointing.txt"), pred = Path.Combine(folder, "pred.tsv");

                Captured.Result result = Captured.Run(() => PointingFitCommand.Run(CommandLine.Parse(new[] { "pointing-fit", a, b, "--out", outPath, "--predictions", pred })));
                Assert.True(result.Thrown == null, result.Thrown?.ToString());
                Assert.Equal(0, result.Code);
                Assert.Contains("Saved the calibration to " + outPath, result.Out);
                Assert.NotNull(PointingCalibration.Load(outPath));

                string[] lines = File.ReadAllLines(pred);
                Assert.Contains("# screen_inches=65", lines);
                Assert.Contains(lines, l => l.StartsWith("# best_model="));
                string header = lines.First(l => !l.StartsWith("#"));
                foreach (string model in new[] { "hand-tape", "eye-tape", "elbow-tape", "forearm" })
                    Assert.Contains("\tpred_" + model + "_u\tpred_" + model + "_v", header);
                Assert.EndsWith("\tbest_model", header);
                Assert.Equal(samples.Count, lines.Count(l => !l.StartsWith("#")) - 1);
                Assert.StartsWith(PointingSamplesTsv.Header, header);
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }
    }
}
