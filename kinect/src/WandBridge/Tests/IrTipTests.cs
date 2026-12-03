using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Wand;
using Wand.Core;
using Wand.Core.IrTip;

namespace WandBridge.Tests
{
    /// <summary>
    /// --ir-tip in the bridge: the tip the provider gives reaches the wand estimator, a provider that never sees
    /// the tape changes nothing, recordings carry the tips so replay / eval / segments reproduce the live run,
    /// and the Kinect-free pieces of the live glue (camera rays, the 5 s log line).
    /// </summary>
    public class IrTipTests
    {
        private const int Seed = 11;

        /// <summary>
        /// A stand-in for the live Kinect source: "sees" the tape straight above the player's wand hand (a wand
        /// held upright, never the arm's direction) in the calls <paramref name="sees"/> picks. The tip is rounded
        /// to 0.1 mm, as a recording keeps it.
        /// </summary>
        private sealed class FakeTape : IIrTipProvider
        {
            private readonly Func<int, bool> _sees;
            private int _calls;

            public FakeTape(Func<int, bool> sees) { _sees = sees; }

            public float Length { get; set; } = 0.37f;

            public IrTipObservation? TipFor(SensorFrame frame, BodyFrame player, JointId hand)
            {
                bool seen = _sees(_calls++);
                Vec3 h = player[hand].Position;
                return new IrTipObservation
                {
                    Found = seen,
                    PixelX = seen ? 250 : 0,
                    PixelY = seen ? 120 : 0,
                    Size = seen ? 7 : 0,
                    Peak = seen ? (ushort)65535 : (ushort)0,
                    TipCamera = seen ? Round(h + Vec3.Up * Length) : Vec3.Zero,
                    ImpliedLength = seen ? 0.2625f : 0f,
                    WandLength = Length,
                };
            }

            public float? WandLength => Length;

            public int? StuckPixelCount => 1;

            private static Vec3 Round(Vec3 v) =>
                new Vec3((float)Math.Round(v.X, 4), (float)Math.Round(v.Y, 4), (float)Math.Round(v.Z, 4));
        }

        /// <summary>A provider that never has anything to look in.</summary>
        private sealed class NoInfrared : IIrTipProvider
        {
            public IrTipObservation? TipFor(SensorFrame frame, BodyFrame player, JointId hand) => null;
            public float? WandLength => null;
            public int? StuckPixelCount => 0;
        }

        /// <summary>One synthetic circle, saved and loaded again (positions rounded as in every recording).</summary>
        private static List<SensorFrame> CircleFrames() => Bridge.SaveAndLoad(SynthCommand.MakeFrames(SpellBook.Circle, Seed, 1)).Frames;

        /// <summary>
        /// Runs <paramref name="frames"/> through a pipeline like the live loop does (ProcessFrame, then Tick), and,
        /// if <paramref name="recorder"/> is given, writes every frame with the tip the pipeline used, exactly as
        /// BridgeLoop does for run --ir-tip --record.
        /// </summary>
        private static ListSink Run(IReadOnlyList<SensorFrame> frames, IIrTipProvider tips, RecordingWriter recorder = null,
            List<IrTipObservation?> usedTips = null)
        {
            var sink = new ListSink();
            var pipeline = new BridgePipeline(new PipelineSettings { Replay = true, IrTips = tips }, new[] { sink });
            double[] times = OfflineRecording.ElapsedTimes(frames);
            for (int i = 0; i < frames.Count; i++)
            {
                pipeline.ProcessFrame(frames[i], times[i]);
                pipeline.Tick(times[i], true);
                usedTips?.Add(pipeline.LastIrTip);
                if (recorder != null)
                    IrTipRecording.Write(recorder, frames[i], pipeline.LastIrTip);
            }
            pipeline.Finish(times[frames.Count - 1]);
            return sink;
        }

        private static double AngleDegrees(Vec3 a, Vec3 b) =>
            Math.Acos(Math.Max(-1.0, Math.Min(1.0, Vec3.Dot(a.Normalized, b.Normalized)))) * 180.0 / Math.PI;

        private static string TempPath() => Path.Combine(Path.GetTempPath(), "wandbridge-irtip-" + Guid.NewGuid().ToString("N") + ".rec");

        // ------------------------------------------------------------ the pipeline

        [Fact]
        public void SeenTape_GivesTheWandsDirection_TheTipStaysAtTheUsualLever()
        {
            List<SensorFrame> frames = CircleFrames();
            ulong player = Bridge.PlayerId(Seed);
            List<Message> withTape = Run(frames, new FakeTape(_ => true)).OfType("wand").Where(m => m.Bool("tracked")).ToList();
            List<Message> armOnly = Run(frames, null).OfType("wand").Where(m => m.Bool("tracked")).ToList();
            Assert.True(withTape.Count > 100);

            // The arm alone never points straight up in this recording, so the tape must be what turns the wand.
            Assert.True(armOnly.Min(m => AngleDegrees(m.Vector("dir"), Vec3.Up)) > 20);

            // The wand turns to the tape (about 80 degrees from the arm) while the hand is quiet; the turn waits while the
            // arm circles (this tape stays upright instead of moving with the forearm, so the held direction drifts off
            // it meanwhile), and the wand points at the tape (straight up) once the hand rests after the circle.
            List<Message> onTape = withTape.Where(m => AngleDegrees(m.Vector("dir"), Vec3.Up) < 5).ToList();
            Assert.True(onTape.Count > 30, onTape.Count + " messages on the tape");
            double end = withTape[withTape.Count - 1].T;
            foreach (Message m in withTape.Where(m => m.T >= end - 0.5))
                Assert.True(AngleDegrees(m.Vector("dir"), Vec3.Up) < 5, m.Json);

            // The tip sent to Unity stays the estimator's 0.25 m from the hand (game space), not the wand's 0.37 m.
            var expected = new WandEstimatorOptions().WandLength;
            var lever = new List<double>();
            foreach (Message m in onTape)
            {
                int i = Bridge.FrameAt(frames, m.T);
                BodyFrame body = frames[i].Bodies.First(b => b.TrackingId == player);
                Vec3 hand = WandEstimator.ToGameSpace(body[JointId.HandRight].Position, body[JointId.SpineShoulder].Position);
                lever.Add(Vec3.Distance(m.Vector("pos"), hand));
            }
            Assert.InRange(lever.Average(), expected - 0.03, expected + 0.03);
        }

        [Fact]
        public void TapeNeverSeen_ChangesNothing()
        {
            List<SensorFrame> frames = CircleFrames();
            ListSink armOnly = Run(frames, null);
            Assert.Contains(SpellBook.Circle, armOnly.Spells);

            // No infrared at all, and a detector that looks every frame but never finds the tape: the very same
            // messages (the estimator promises the old output without a found tip).
            foreach (IIrTipProvider tips in new IIrTipProvider[] { new NoInfrared(), new FakeTape(_ => false) })
                Assert.Equal(armOnly.Messages.Select(m => m.Json), Run(frames, tips).Messages.Select(m => m.Json));
        }

        [Fact]
        public void LastIrTip_IsTheObservationOfTheLatestFrameOnly()
        {
            List<SensorFrame> frames = CircleFrames();
            var used = new List<IrTipObservation?>();
            Run(frames, new FakeTape(i => i % 2 == 0), null, used);

            // Before the player appears there is nothing to look for; then every frame has an observation.
            Assert.False(used[0].HasValue);
            int first = used.FindIndex(t => t.HasValue);
            Assert.True(first > 0);
            Assert.All(used.Skip(first), t => Assert.True(t.HasValue));
            Assert.True(used[first].Value.Found);
            Assert.False(used[first + 1].Value.Found);

            var pipeline = new BridgePipeline(new PipelineSettings(), null);
            pipeline.ProcessFrame(frames[frames.Count / 2], 1.0);
            Assert.Null(pipeline.LastIrTip);   // no --ir-tip
            Assert.Null(pipeline.IrTipLog);
        }

        // ------------------------------------------------------------ recordings, replay, eval, segments

        [Fact]
        public void RecordedTips_ReproduceTheLiveRun_InReplayEvalAndSegments()
        {
            List<SensorFrame> frames = CircleFrames();
            string path = TempPath();
            try
            {
                // "run --ir-tip --record": the tape seen in blocks (two thirds of the time), so it is held and taken again.
                ListSink live;
                var liveTips = new List<IrTipObservation?>();
                var metadata = new[]
                {
                    new KeyValuePair<string, string>("label", "circle"),
                    new KeyValuePair<string, string>(IrTipSettings.MetadataKey, "on"),
                };
                using (var writer = new RecordingWriter(path, metadata))
                    live = Run(frames, new FakeTape(i => (i / 10) % 3 != 0), writer, liveTips);
                Assert.Contains(liveTips, t => t.HasValue && t.Value.Found);
                Assert.Contains(liveTips, t => t.HasValue && !t.Value.Found);

                // eval / segments: the recording loaded with its tips gives the same tip for every frame...
                OfflineRecording recording = OfflineRecording.Load(path, irTips: true);
                Assert.Equal(frames.Count, recording.Frames.Count);
                Assert.Equal(liveTips.Select(t => t.HasValue), recording.IrTips.Select(t => t.HasValue));
                for (int i = 0; i < frames.Count; i++)
                {
                    if (!liveTips[i].HasValue)
                        continue;
                    Assert.Equal(liveTips[i].Value.Found, recording.IrTips[i].Value.Found);
                    Assert.True(Vec3.Distance(liveTips[i].Value.TipCamera, recording.IrTips[i].Value.TipCamera) < 1e-3f);
                    Assert.Equal(liveTips[i].Value.WandLength, recording.IrTips[i].Value.WandLength, 3);
                }

                // ... and so the same messages.
                ListSink offline = Run(recording.Frames, recording.IrTipProvider());
                Assert.Equal(live.Messages.Select(m => m.Type), offline.Messages.Select(m => m.Type));
                Assert.Equal(live.Spells, offline.Spells);
                List<Message> liveWand = live.OfType("wand"), offlineWand = offline.OfType("wand");
                for (int i = 0; i < liveWand.Count; i++)
                {
                    Assert.True(Vec3.Distance(liveWand[i].Vector("pos"), offlineWand[i].Vector("pos")) < 0.003f, liveWand[i] + " / " + offlineWand[i]);
                    Assert.True(Vec3.Distance(liveWand[i].Vector("dir"), offlineWand[i].Vector("dir")) < 0.003f, liveWand[i] + " / " + offlineWand[i]);
                }
                // Without --ir-tip the same file gives the arm-only wand.
                Assert.Equal(Run(frames, null).Messages.Select(m => m.Json), Run(OfflineRecording.Load(path).Frames, null).Messages.Select(m => m.Json));

                // eval's own run (simulated clock) works with the recorded tips and counts them.
                var evalPipeline = new BridgePipeline(new PipelineSettings { Replay = true, IrTips = recording.IrTipProvider() }, null);
                recording.RunThrough(evalPipeline);
                Assert.Equal(liveTips.Count(t => t.HasValue), evalPipeline.IrTipLog.TotalFrames);
                Assert.Equal(liveTips.Count(t => t.HasValue && t.Value.Found), evalPipeline.IrTipLog.TotalFound);

                // replay: hands out the tip recorded with the frame it returned last, and only for that frame.
                var replay = new ReplayBodySource(path, speed: 1000, irTips: true);
                Assert.Equal(liveTips.Count(t => t.HasValue), replay.IrTipCount);
                int index = 0;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (!replay.IsFinished && watch.Elapsed.TotalSeconds < 30)
                {
                    if (!replay.TryGetFrame(out SensorFrame played))
                        continue;
                    IrTipObservation? tip = replay.TipFor(played, null, JointId.HandRight);
                    Assert.Equal(liveTips[index].HasValue, tip.HasValue);
                    if (tip.HasValue)
                        Assert.Equal(recording.IrTips[index].Value.TipCamera, tip.Value.TipCamera);
                    Assert.Null(replay.TipFor(frames[index], null, JointId.HandRight)); // another frame object
                    index++;
                }
                Assert.Equal(frames.Count, index);

                // segments: the wand poses use the recorded tips (straight up while the tape is seen).
                List<WandPose> poses = recording.WandPoses(false, irTips: true);
                int seen = Enumerable.Range(0, frames.Count).Last(i => i >= 9 && liveTips[i].HasValue && liveTips[i].Value.Found
                                                                       && Enumerable.Range(i - 9, 10).All(k => liveTips[k].HasValue && liveTips[k].Value.Found));
                Assert.True(AngleDegrees(poses[seen].Direction, Vec3.Up) < 10, poses[seen].Direction.ToString());
                Assert.True(AngleDegrees(recording.WandPoses(false)[seen].Direction, Vec3.Up) > 20);
                List<ExportedStroke> strokes = StrokeExport.Run(recording, null, false, null, false, irTips: true);
                Assert.NotEmpty(strokes);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void IrTipOnARecordingWithoutTips_IsAClearError()
        {
            string path = Bridge.TempRecording(SynthCommand.MakeFrames(SpellBook.Thrust, Seed, 1));
            try
            {
                var ex = Assert.Throws<InvalidDataException>(() => OfflineRecording.Load(path, irTips: true));
                Assert.StartsWith(path + ": ", ex.Message);
                Assert.Contains("no infrared tip records", ex.Message);
                Assert.Contains("--ir-tip or --ir-record", ex.Message);

                ex = Assert.Throws<InvalidDataException>(() => new ReplayBodySource(path, irTips: true));
                Assert.Contains("no infrared tip records", ex.Message);

                // Without --ir-tip it loads as always, and has no tips to hand out.
                OfflineRecording plain = OfflineRecording.Load(path);
                Assert.Null(plain.IrTips);
                Assert.Null(plain.IrTipProvider());
                Assert.Throws<InvalidOperationException>(() => plain.WandPoses(false, irTips: true));
                Assert.Equal(0, new ReplayBodySource(path).IrTipCount);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void RecordingMadeWithIrTip_CountsAsHavingTips_EvenIfTheTapeWasNeverLookedFor()
        {
            var metadata = new Dictionary<string, string> { [IrTipSettings.MetadataKey] = "on" };
            Assert.True(IrTipSettings.HasTips(metadata, new IrTipObservation?[] { null, null }));
            Assert.False(IrTipSettings.HasTips(new Dictionary<string, string>(), new IrTipObservation?[] { null, null }));
            Assert.True(IrTipSettings.HasTips(new Dictionary<string, string>(), new IrTipObservation?[] { null, new IrTipObservation() }));
            Assert.False(IrTipSettings.HasTips(new Dictionary<string, string> { [IrTipSettings.MetadataKey] = "off" }, new IrTipObservation?[0]));
        }

        [Fact]
        public void RecordedIrTips_MatchFramesByIdentity()
        {
            var a = new SensorFrame { Time = 1 };
            var b = new SensorFrame { Time = 1 };   // the same contents, another frame
            var tips = new RecordedIrTips(new[] { a, b }, new IrTipObservation?[] { new IrTipObservation { Found = true, WandLength = 0.41f }, null });
            Assert.Equal(1, tips.Count);
            Assert.Null(tips.WandLength);
            Assert.True(tips.TipFor(a, null, JointId.HandRight).Value.Found);
            Assert.Equal((float?)0.41f, tips.WandLength);
            Assert.Null(tips.TipFor(b, null, JointId.HandRight));
            Assert.Null(tips.TipFor(new SensorFrame(), null, JointId.HandRight));
            Assert.Null(tips.StuckPixelCount);
            Assert.Throws<ArgumentException>(() => new RecordedIrTips(new[] { a }, new IrTipObservation?[0]));
        }

        // ------------------------------------------------------------ the log line

        [Fact]
        public void LogLine_SaysHowOftenTheTapeWasSeen()
        {
            using (CultureScope.Finnish())
            {
                var log = new IrTipLog();
                for (int i = 0; i < 20; i++)
                    log.Add(i < 11 ? new IrTipObservation { Found = true } : i < 15 ? new IrTipObservation() : (IrTipObservation?)null);
                Assert.Equal("ir tip: seen 55% (5 s), wand length 0.37 m, stuck pixels 1", log.TakeLine(5.004, 0.37f, 1));

                // The next interval starts from zero; recorded tips have no stuck pixel count.
                Assert.Equal("ir tip: no player (5 s), wand length 0.41 m", log.TakeLine(4.98, 0.41f, null));
                log.Add(new IrTipObservation { Found = true });
                Assert.Equal("ir tip: seen 100% (5 s)", log.TakeLine(5, null, null));

                Assert.Equal(21, log.TotalFrames);
                Assert.Equal(12, log.TotalFound);
                Assert.Equal("ir tip: seen in 57% of the player's frames (12 of 21), wand length 0.40 m, stuck pixels 2", log.SummaryLine(0.4f, 2));
                Assert.Equal("ir tip: no frame with the player, stuck pixels 0", new IrTipLog().SummaryLine(null, 0));
            }
        }

        [Fact]
        public void Pipeline_CountsTheTapeInThePlayersFramesOnly()
        {
            List<SensorFrame> frames = CircleFrames();
            var sink = new ListSink();
            var pipeline = new BridgePipeline(new PipelineSettings { Replay = true, IrTips = new FakeTape(i => i % 4 != 0) }, new[] { sink });
            double[] times = OfflineRecording.ElapsedTimes(frames);
            for (int i = 0; i < frames.Count; i++)
                pipeline.ProcessFrame(frames[i], times[i]);
            Assert.Equal(pipeline.PlayerFrames, pipeline.IrTipLog.TotalFrames);
            Assert.InRange(pipeline.IrTipLog.TotalFound, pipeline.PlayerFrames * 3 / 4 - 1, pipeline.PlayerFrames * 3 / 4 + 1);
        }

        // ------------------------------------------------------------ camera rays

        /// <summary>A pinhole camera's table: X and Y at 1 m for every pixel (image y down, camera Y up, as on the Kinect).</summary>
        private static float[][] PinholeTable(int width, int height, float focal)
        {
            float cx = (width - 1) / 2f, cy = (height - 1) / 2f;
            var x = new float[width * height];
            var y = new float[width * height];
            for (int py = 0; py < height; py++)
            {
                for (int px = 0; px < width; px++)
                {
                    x[py * width + px] = (px - cx) / focal;
                    y[py * width + px] = (cy - py) / focal;
                }
            }
            return new[] { x, y };
        }

        private static Vec3 PinholeRay(float px, float py, int width, int height, float focal) =>
            new Vec3((px - (width - 1) / 2f) / focal, ((height - 1) / 2f - py) / focal, 1f).Normalized;

        [Theory]
        [InlineData(0f, 0f)]
        [InlineData(100f, 50f)]
        [InlineData(235.5f, 179.25f)]
        [InlineData(511f, 423f)]
        [InlineData(510.9f, 0.1f)]
        public void Ray_IsTheTablesDirectionInterpolatedBetweenPixels(float px, float py)
        {
            float[][] t = PinholeTable(512, 424, 366f);
            var rays = new PixelRayTable(512, 424, t[0], t[1]);
            Vec3 ray = rays.Ray(px, py);
            Assert.Equal(1f, ray.Length, 4);
            Assert.True(Vec3.Distance(PinholeRay(px, py, 512, 424, 366f), ray) < 1e-5f, ray.ToString());
        }

        [Fact]
        public void Ray_OutsideTheImage_IsClampedToItsEdge()
        {
            float[][] t = PinholeTable(512, 424, 366f);
            var rays = new PixelRayTable(512, 424, t[0], t[1]);
            Assert.Equal(rays.Ray(0, 0), rays.Ray(-20, -5));
            Assert.Equal(rays.Ray(511, 423), rays.Ray(600, 1000));
            Assert.Equal(Vec3.Zero, rays.Ray(float.NaN, 3));
        }

        [Fact]
        public void IsPlausible_RefusesATableTheSensorHasNotFilledIn()
        {
            float[][] t = PinholeTable(512, 424, 366f);
            Assert.True(PixelRayTable.IsPlausible(512, 424, t[0], t[1]));
            Assert.False(PixelRayTable.IsPlausible(512, 424, new float[512 * 424], new float[512 * 424]));   // all zeros
            Assert.False(PixelRayTable.IsPlausible(512, 424, t[0], new float[10]));
            Assert.False(PixelRayTable.IsPlausible(512, 424, null, t[1]));
            float[] broken = (float[])t[0].Clone();
            broken[1000] = float.NaN;
            Assert.False(PixelRayTable.IsPlausible(512, 424, broken, t[1]));
            float[] mirroredSame = t[0].Select(v => Math.Abs(v)).ToArray(); // every column on one side of the axis
            Assert.False(PixelRayTable.IsPlausible(512, 424, mirroredSame, t[1]));
        }

        [Fact]
        public void DetectorOptions_FixOrCalibrateTheWandLength()
        {
            Assert.False(IrTipSettings.DetectorOptions(null).FixedWandLength.HasValue);
            Assert.Equal(0.42f, (float)IrTipSettings.DetectorOptions(0.42f).FixedWandLength.Value, 5);

            // The search radius: the library's 0.45 m, opened up for a fixed length that needs more.
            Assert.Equal(0.45f, IrTipSettings.DetectorOptions(null).MaxReach, 5);
            Assert.Equal(0.45f, IrTipSettings.DetectorOptions(0.38f).MaxReach, 5);
            Assert.Equal(0.65f, IrTipSettings.DetectorOptions(0.6f).MaxReach, 5);
        }

        [Theory]
        [InlineData(0.40f)]
        [InlineData(0.55f)]
        public void ALongWand_IsFoundAcrossTheCamera_WithItsLengthFixed(float meters)
        {
            // --wand-length 0.6: the tape 0.40 or 0.55 m from the hand, the wand held across the camera (no foreshortening).
            var detector = new IrTipDetector(IrTipSettings.DetectorOptions(0.6f));
            var hand = new Vec3(0.3f, 0.2f, 1.6f);
            (float X, float Y) Project(Vec3 p) => (256f + 366f * p.X / p.Z, 212f - 366f * p.Y / p.Z);
            var (hx, hy) = Project(hand);
            var (tx, ty) = Project(hand + new Vec3(meters, 0f, 0f));
            var image = new ushort[512 * 424];
            for (int y = (int)ty - 2; y <= (int)ty + 2; y++)
                for (int x = (int)tx - 2; x <= (int)tx + 2; x++)
                    image[y * 512 + x] = 65535;
            IrTipObservation tip = detector.Detect(1.0, image, new IrJoints { HandX = hx, HandY = hy, HandCamera = hand },
                (x, y) => new Vec3((x - 256f) / 366f, -(y - 212f) / 366f, 1f).Normalized);
            Assert.True(tip.Found);
            Assert.Equal(meters, tip.ImpliedLength, 0.01f);
        }

        // ------------------------------------------------------------ the tape flickering at an angle to the arm

        [Theory]
        [InlineData(35f, 15, 75)]   // seen 0.5 s every 2.5 s
        [InlineData(50f, 15, 75)]
        [InlineData(90f, 3, 15)]    // seen 0.1 s every 0.5 s
        [InlineData(35f, 0, 0)]     // seen in 13% of the frames at random (the probe's "pointing at the screen")
        public void StillRaisedArm_TapeFlickeringAtAnAngleToTheArm_IsNoCast(float angle, int seenFrames, int period)
        {
            // The arm raised and held still (3 mm of joint noise) for a minute while the tape on a wand held at an angle
            // to the forearm comes and goes. Blending the tape in over 0.1 s and out over 0.2 s swung the published tip
            // 0.15 m within 0.1 s at every appearance: 24 cast_start + cast_fail a minute with the bridge's templates.
            Vec3 shoulder = new Vec3(0f, 0.35f, 2.0f), elbow = new Vec3(0.25f, 0.10f, 1.85f), hand = new Vec3(0.30f, 0.22f, 1.60f);
            Vec3 forearm = (hand - elbow).Normalized;
            Vec3 side = (Vec3.Up - forearm * Vec3.Dot(forearm, Vec3.Up)).Normalized;
            double a = angle * Math.PI / 180.0;
            Vec3 wand = forearm * (float)Math.Cos(a) + side * (float)Math.Sin(a);

            var estimator = new WandEstimator(PipelineSettings.EstimatorOptions(false));
            var recognizer = new Wand.Gestures.TemplateGestureRecognizer(Bridge.ShippedTemplates(), PipelineSettings.GestureOptions(false));
            var random = new Random(7);
            float Noise() => (float)(0.003 * Math.Sqrt(-2.0 * Math.Log(1.0 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble()));
            int casts = 0;
            float fastest = 0f;
            for (int i = 0; i < 1800; i++)
            {
                double t = 5.0 + i / 30.0;
                Vec3 h = hand + new Vec3(Noise(), Noise(), Noise()), e = elbow + new Vec3(Noise(), Noise(), Noise());
                var body = new BodyFrame { TrackingId = 1 };
                body[JointId.SpineShoulder] = new JointSample(shoulder, TrackingLevel.Tracked);
                body[JointId.SpineBase] = new JointSample(shoulder - new Vec3(0f, 0.55f, 0f), TrackingLevel.Tracked);
                body[JointId.ElbowRight] = new JointSample(e, TrackingLevel.Tracked);
                body[JointId.WristRight] = new JointSample(Vec3.Lerp(e, h, 0.8f), TrackingLevel.Tracked);
                body[JointId.HandRight] = new JointSample(h, TrackingLevel.Tracked);

                bool seen = period > 0 ? i % period < seenFrames : random.NextDouble() < 0.13;
                var tip = new IrTipObservation { WandLength = 0.37f };
                if (seen && IrTipDetector.TryTipOnRay((hand + wand * 0.37f).Normalized, h, 0.37f, out Vec3 placed))
                    tip = new IrTipObservation { Found = true, Size = 20, Peak = 65535, TipCamera = placed, ImpliedLength = 0.3f, WandLength = 0.37f };

                WandPose pose = estimator.Update(t, body, tip);
                if (i > 30)
                    fastest = Math.Max(fastest, pose.Speed);
                foreach (GestureEvent ev in recognizer.Update(pose))
                {
                    if (ev.Kind == GestureEventKind.CastStarted)
                        casts++;
                }
            }
            Assert.Equal(0, casts);
            Assert.True(fastest < 0.7f, "the published tip reached " + fastest + " m/s (the Segmenter starts a stroke above 0.7)");
        }
    }
}
