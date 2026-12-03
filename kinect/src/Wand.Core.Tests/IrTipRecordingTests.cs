using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Wand.Core.IrTip;

namespace Wand.Core.Tests
{
    /// <summary>The optional infrared tip records in recordings (run --ir-tip --record; replay/eval/segments --ir-tip).</summary>
    public class IrTipRecordingTests
    {
        private static List<SensorFrame> Frames()
        {
            var frames = new List<SensorFrame>();
            for (int i = 0; i < 4; i++)
            {
                var hand = new Vec3(0.3f + 0.01f * i, -0.1f, 2.0f);
                BodyFrame body = TestBodies.Arm(72057594037930000UL, new Vec3(0f, 0.3f, 2.1f), hand + new Vec3(-0.25f, 0f, 0.05f), hand);
                frames.Add(TestBodies.Frame(100.0 + i / 30.0, body));
            }
            return frames;
        }

        private static readonly IrTipObservation Seen = new IrTipObservation
        {
            Found = true,
            PixelX = 301.25f,
            PixelY = 187.5f,
            Size = 23,
            Peak = 65535,
            TipCamera = new Vec3(0.1234f, -0.0567f, 1.8765f),
            ImpliedLength = 0.2617f,
            WandLength = 0.3712f,
            SpotLength = 0.0815f,
        };

        private static readonly IrTipObservation NotSeen = new IrTipObservation { Found = false, WandLength = 0.37f };

        private static string Write(IList<SensorFrame> frames, IList<IrTipObservation?> tips)
        {
            var text = new StringWriter();
            using (var writer = new RecordingWriter(text, new Dictionary<string, string> { ["label"] = "ir" }, leaveOpen: true))
            {
                for (int i = 0; i < frames.Count; i++)
                    writer.Write(frames[i], tips[i]);
                Assert.Equal(frames.Count, writer.FrameCount); // a tip record is no extra frame
            }
            return text.ToString();
        }

        private static List<RecordedFrame> ReadWithTips(string text, out bool truncated)
        {
            using (var reader = new RecordingReader(new StringReader(text)))
            {
                List<RecordedFrame> records = reader.ReadFramesWithTips().ToList();
                truncated = reader.TruncatedLastLine;
                return records;
            }
        }

        private static void AssertSameTip(IrTipObservation expected, IrTipObservation actual)
        {
            Assert.Equal(expected.Found, actual.Found);
            Assert.Equal(expected.PixelX, actual.PixelX, 0.005f);
            Assert.Equal(expected.PixelY, actual.PixelY, 0.005f);
            Assert.Equal(expected.Size, actual.Size);
            Assert.Equal(expected.Peak, actual.Peak);
            AssertVec.Near(expected.TipCamera, actual.TipCamera, 1e-4f);
            Assert.Equal(expected.ImpliedLength, actual.ImpliedLength, 1e-4f);
            Assert.Equal(expected.WandLength, actual.WandLength, 1e-4f);
            Assert.Equal(expected.SpotLength, actual.SpotLength, 1e-4f);
        }

        [Fact]
        public void RoundTrip_WithTips_UnderFinnishCulture()
        {
            using (CultureScope.Finnish())
            {
                List<SensorFrame> frames = Frames();
                var tips = new List<IrTipObservation?> { Seen, null, NotSeen, Seen };
                string text = Write(frames, tips);

                // Version 2: version 1's fields and the spot length.
                Assert.Contains("\n#ir 2 1 301.25 187.50 23 65535 0.1234,-0.0567,1.8765 0.2617 0.3712 0.0815\n", text);
                Assert.Contains("\n#ir 2 0 0.00 0.00 0 0 0.0000,0.0000,0.0000 0.0000 0.3700 0.0000\n", text);
                Assert.DoesNotContain("−", text);

                List<RecordedFrame> read = ReadWithTips(text, out bool truncated);
                Assert.False(truncated);
                Assert.Equal(frames.Count, read.Count);
                for (int i = 0; i < frames.Count; i++)
                {
                    Assert.Equal(frames[i].Time, read[i].Frame.Time, 1e-6);
                    AssertVec.Near(frames[i].Bodies[0][JointId.HandRight].Position, read[i].Frame.Bodies[0][JointId.HandRight].Position, 1e-6f);
                    Assert.Equal(tips[i].HasValue, read[i].Tip.HasValue);
                    if (tips[i].HasValue)
                        AssertSameTip(tips[i].Value, read[i].Tip.Value);
                }

                // ReadFrames gives the same frames and skips the tip records, as any old reader does.
                using (var reader = new RecordingReader(new StringReader(text)))
                    Assert.Equal(frames.Select(f => Math.Round(f.Time, 6)), reader.ReadFrames().Select(f => Math.Round(f.Time, 6)));
            }
        }

        [Fact]
        public void WithoutTips_TheFileIsExactlyWhatItWasBefore()
        {
            List<SensorFrame> frames = Frames();
            string withNullTips = Write(frames, new IrTipObservation?[frames.Count]);

            var plain = new StringWriter();
            using (var writer = new RecordingWriter(plain, new Dictionary<string, string> { ["label"] = "ir" }, leaveOpen: true))
                foreach (SensorFrame frame in frames)
                    writer.Write(frame);

            string expected = RecordingFormat.Header + "\n# label=ir\n"
                              + string.Concat(frames.Select(f => RecordingFormat.FormatFrame(f) + "\n"));
            Assert.Equal(expected, plain.ToString());
            Assert.Equal(expected, withNullTips);
            Assert.DoesNotContain("#ir", withNullTips);
        }

        [Fact]
        public void AnOldRecording_ReadsAsBefore_WithoutTips()
        {
            string old = RecordingFormat.Header + "\n# label=circle_01\n"
                         + "0.000000 0 0\n"
                         + "# a comment between frames\n"
                         + "\n"
                         + RecordingFormat.FormatFrame(Frames()[0]) + "\n"
                         + "#irrelevant comment, not a tip record\n"
                         + RecordingFormat.FormatFrame(Frames()[1]) + "\n";

            List<RecordedFrame> read = ReadWithTips(old, out bool truncated);

            Assert.False(truncated);
            Assert.Equal(3, read.Count);
            Assert.All(read, r => Assert.Null(r.Tip));
        }

        [Fact]
        public void TheRealRecordings_HaveNoTips_AndTheSameFramesBothWays()
        {
            string folder = Path.Combine(AppContext.BaseDirectory, "TestData", "real");
            string[] files = Directory.GetFiles(folder, "*.rec");
            Assert.NotEmpty(files);
            foreach (string path in files)
            {
                int plain;
                using (var reader = new RecordingReader(path))
                    plain = reader.ReadFrames().Count();
                using (var reader = new RecordingReader(path))
                {
                    List<RecordedFrame> records = reader.ReadFramesWithTips().ToList();
                    Assert.Equal(plain, records.Count);
                    Assert.All(records, r => Assert.Null(r.Tip));
                }
            }
        }

        [Fact]
        public void ACommentBetweenTheFrameAndItsTip_IsSkipped()
        {
            List<SensorFrame> frames = Frames();
            string text = RecordingFormat.Header + "\n"
                          + RecordingFormat.FormatFrame(frames[0]) + "\n"
                          + "# note\n"
                          + RecordingFormat.FormatIrTip(Seen) + "\n"
                          + RecordingFormat.FormatFrame(frames[1]) + "\n";

            List<RecordedFrame> read = ReadWithTips(text, out _);

            Assert.Equal(2, read.Count);
            AssertSameTip(Seen, read[0].Tip.Value);
            Assert.Null(read[1].Tip);
        }

        [Fact]
        public void ACutOffTipRecord_AtTheEnd_KeepsItsFrame()
        {
            List<SensorFrame> frames = Frames();
            string full = Write(frames.Take(2).ToList(), new IrTipObservation?[] { Seen, Seen });
            string cut = full.Substring(0, full.Length - 12); // inside the last tip record

            List<RecordedFrame> read = ReadWithTips(cut, out bool truncated);

            Assert.True(truncated);
            Assert.Equal(2, read.Count);
            Assert.True(read[0].Tip.HasValue);
            Assert.Null(read[1].Tip);
        }

        [Fact]
        public void ABadTipRecord_InTheMiddle_NamesItsLine()
        {
            List<SensorFrame> frames = Frames();
            string text = RecordingFormat.Header + "\n"
                          + RecordingFormat.FormatFrame(frames[0]) + "\n"
                          + "#ir 1 1 300.00 nonsense\n"
                          + RecordingFormat.FormatFrame(frames[1]) + "\n";

            var error = Assert.Throws<InvalidDataException>(() => ReadWithTips(text, out _));
            Assert.Contains("line 3", error.Message);
            Assert.Contains("tip record", error.Message);

            // ReadFrames never looks at tip records: for it they are comments, as they always were.
            using (var reader = new RecordingReader(new StringReader(text)))
                Assert.Equal(2, reader.ReadFrames().Count());
        }

        [Fact]
        public void ALaterTipRecordVersion_WithMoreFields_IsReadForTheFieldsItKnows()
        {
            // (Version 2 now exists, with the spot length appended; a version 3 with more fields after it.)
            string line = "#ir 3 1 301.25 187.50 23 65535 0.1234,-0.0567,1.8765 0.2617 0.3712 0.0815 some new field 42";

            Assert.True(RecordingFormat.TryParseIrTip(line, out IrTipObservation tip, out string error), error);
            AssertSameTip(Seen, tip);

            Assert.False(RecordingFormat.TryParseIrTip("#ir 0 1 301.25 187.50 23 65535 0,0,0 0 0", out _, out error));
            Assert.False(RecordingFormat.TryParseIrTip("#ir 1 1 301.25", out _, out error));
            Assert.False(RecordingFormat.IsIrTipLine("#irrelevant"));
            Assert.False(RecordingFormat.IsIrTipLine("# ir 1"));
            Assert.True(RecordingFormat.IsIrTipLine("  #ir 1 0"));
        }

        [Fact]
        public void AVersion1TipRecord_IsReadWithoutItsSpotLength_AndVersion2NeedsIt()
        {
            // Recordings made before the spot length was recorded (tip record version 1, which also any version 1
            // reader reads from a version 2 line: it ignores the field it does not know).
            string v1 = "#ir 1 1 301.25 187.50 23 65535 0.1234,-0.0567,1.8765 0.2617 0.3712";
            Assert.True(RecordingFormat.TryParseIrTip(v1, out IrTipObservation tip, out string error), error);
            IrTipObservation expected = Seen;
            expected.SpotLength = 0f;
            AssertSameTip(expected, tip);

            // A version 2 line without its spot length, or with a bad one, is a bad record.
            Assert.False(RecordingFormat.TryParseIrTip("#ir 2 1 301.25 187.50 23 65535 0.1234,-0.0567,1.8765 0.2617 0.3712", out _, out error));
            Assert.Contains("10 fields", error);
            Assert.False(RecordingFormat.TryParseIrTip("#ir 2 1 301.25 187.50 23 65535 0.1234,-0.0567,1.8765 0.2617 0.3712 x", out _, out error));
            Assert.Contains("spot length", error);

            // What this code writes, it reads back.
            Assert.True(RecordingFormat.TryParseIrTip(RecordingFormat.FormatIrTip(Seen), out tip, out error), error);
            AssertSameTip(Seen, tip);
        }
    }
}
