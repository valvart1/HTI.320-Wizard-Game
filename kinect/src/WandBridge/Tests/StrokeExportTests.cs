using System.Collections.Generic;
using System.IO;
using System.Linq;
using Wand;

namespace WandBridge.Tests
{
    /// <summary>
    /// The "segments" command (StrokeExport): every movement the Segmenter finds, with its frames and what
    /// the bridge did with it. The export must agree with what eval (the real pipeline) sends.
    /// </summary>
    public class StrokeExportTests
    {
        [Fact]
        public void SyntheticCircles_EachIsOneAnnouncedStrokeWithItsFrames()
        {
            List<SensorFrame> frames = SynthCommand.MakeFrames(SpellBook.Circle, 5, 3);
            OfflineRecording recording = Bridge.SaveAndLoad(frames);

            List<ExportedStroke> strokes = StrokeExport.Run(recording, null, false);

            // The synthetic return moves are slow, so only the 3 circles are movements.
            Assert.Equal(3, strokes.Count);
            Assert.Equal(new[] { 0, 1, 2 }, strokes.Select(s => s.Index));
            Assert.Equal(Bridge.Eval(frames).Spells, strokes.Select(s => s.Gesture));
            foreach (ExportedStroke s in strokes)
            {
                Assert.Equal("completed", s.Segmenter);
                Assert.True(s.Announced);
                Assert.Equal("", s.Quiet);
                Assert.Equal("spell", s.Bridge);
                Assert.InRange(s.End - s.Start, 0.5, 4.0);
                Assert.True(s.Frames.Count >= 15, "a circle has many frames, got " + s.Frames.Count);
                double t0 = frames[0].Time;
                Assert.All(s.Frames, p => Assert.InRange(p.Time - t0, s.Start - 1e-6, s.End + 1e-6));
            }
            Assert.True(strokes[0].End < strokes[1].Start && strokes[1].End < strokes[2].Start);
        }

        [Theory]
        [InlineData("idle_162804.rec")]
        [InlineData("empty_162804.rec")]
        public void RealRecording_AnnouncedStrokesAreExactlyTheCastsEvalSends(string file)
        {
            ListSink sent = Bridge.EvalRealRecording(file, templates: Bridge.ShippedTemplates());
            OfflineRecording recording = OfflineRecording.Load(Path.Combine(System.AppContext.BaseDirectory, "TestData", "real", file));

            List<ExportedStroke> strokes = StrokeExport.Run(recording, Bridge.ShippedTemplates(), false);

            Assert.Equal(sent.OfType("cast_start").Count, strokes.Count(s => s.Announced || s.Bridge == "spell"));
            Assert.Equal(sent.Spells, strokes.Where(s => s.Bridge == "spell").Select(s => s.Gesture));
            Assert.Equal(sent.OfType("cast_fail").Select(m => m.Raw("reason")), strokes.Where(s => s.Bridge == "cast_fail").Select(s => s.Reason));
            // Silent movements are only the quiet ones, and every stroke has frames.
            Assert.All(strokes.Where(s => s.Bridge == "silent"), s => Assert.NotEqual("", s.Quiet));
            Assert.All(strokes, s => Assert.NotEmpty(s.Frames));
        }

        [Fact]
        public void IdleRecording_ListsTheSilentArmRaisesToo()
        {
            // idle_162804.rec: 30 s of moving naturally; the movements that start with the arm hanging send
            // nothing (RealRecordingTests), but the export must still list them.
            OfflineRecording recording = OfflineRecording.Load(Path.Combine(System.AppContext.BaseDirectory, "TestData", "real", "idle_162804.rec"));

            List<ExportedStroke> strokes = StrokeExport.Run(recording, Bridge.ShippedTemplates(), false);

            Assert.Contains(strokes, s => s.Quiet == "rest_pose" && s.Bridge == "silent");
        }

        [Fact]
        public void JsonLine_UsesTheInvariantCultureAndListsEveryFrame()
        {
            var stroke = new ExportedStroke
            {
                Index = 2, Start = 1.5, End = 1.5333, Segmenter = "completed", Announced = false, Quiet = "rest_pose",
                Bridge = "silent", Gesture = "swipe_up", Confidence = 0.5f,
            };
            stroke.Frames.Add(new WandPose { Time = 101.5, Tracked = true, Position = new Vec3(0.1f, -0.7f, 0.25f), Direction = new Vec3(0, 0, 1), Speed = 1.25f });
            stroke.Frames.Add(new WandPose { Time = 101.5333, Tracked = false, Position = new Vec3(-0.00001f, -0.65f, 0.25f), Direction = new Vec3(0, 0, 1) });

            string json;
            using (CultureScope.Finnish())
                json = StrokeExport.ToJsonLine("idle_1.rec", "idle", stroke, 100.0);

            Assert.Equal(
                "{\"file\":\"idle_1.rec\",\"recording_label\":\"idle\",\"stroke\":2,\"start\":1.500,\"end\":1.533,"
                + "\"segmenter\":\"completed\",\"announced\":false,\"quiet\":\"rest_pose\",\"bridge\":\"silent\","
                + "\"bridge_gesture\":\"swipe_up\",\"bridge_confidence\":0.500,\"bridge_reason\":\"\",\"bridge_joined\":1,\"frames\":["
                + "[1.5000,0.1000,-0.7000,0.2500,0.000,0.000,1.000,1.250,1],"
                + "[1.5333,0.0000,-0.6500,0.2500,0.000,0.000,1.000,0.000,0]]}",
                json);
        }

        [Fact]
        public void CommandLine_SegmentsTakesFilesAndOptions()
        {
            CommandLine cmd = CommandLine.Parse(new[] { "segments", "a.rec", "b*.rec", "--out", "x.jsonl", "--templates", "t.txt", "--left-handed" });
            Assert.Equal("segments", cmd.Command);
            Assert.Equal(new[] { "a.rec", "b*.rec" }, cmd.Args);
            Assert.Equal("x.jsonl", cmd.GetString("out", null));
            Assert.True(cmd.Has("left-handed"));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "segments", "--out", "x.jsonl" }));          // no recordings
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "segments", "a.rec", "--seconds", "3" })); // not an option of segments
        }
    }
}
