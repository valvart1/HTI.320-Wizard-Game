using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Wand.Core.Tests
{
    public class RecordingTests
    {
        /// <summary>Three frames: sensor unavailable, two bodies, one body. Positions have 4 decimals at most.</summary>
        private static List<SensorFrame> SampleFrames()
        {
            var random = new Random(42);
            float Coord() => (float)Math.Round(random.NextDouble() * 6.0 - 2.0, 4);

            BodyFrame Body(ulong id, HandPose left, HandPose right)
            {
                var body = new BodyFrame { TrackingId = id, LeftHand = left, RightHand = right };
                for (int j = 0; j < BodyFrame.JointCount; j++)
                    body.Joints[j] = new JointSample(new Vec3(Coord(), Coord(), Coord()), (TrackingLevel)(j % 3));
                return body;
            }

            var unavailable = new SensorFrame { Time = 0.0, SensorAvailable = false };
            var two = new SensorFrame { Time = 0.033333, SensorAvailable = true };
            two.Bodies.Add(Body(72057594037930000UL, HandPose.Open, HandPose.Closed));
            two.Bodies.Add(Body(ulong.MaxValue, HandPose.Lasso, HandPose.NotTracked));
            var one = new SensorFrame { Time = 12.5, SensorAvailable = true };
            one.Bodies.Add(Body(7, HandPose.Unknown, HandPose.Open));
            return new List<SensorFrame> { unavailable, two, one };
        }

        private static string WriteToString(IEnumerable<SensorFrame> frames, IEnumerable<KeyValuePair<string, string>> metadata = null)
        {
            var text = new StringWriter();
            using (var writer = new RecordingWriter(text, metadata, leaveOpen: true))
            {
                foreach (var frame in frames)
                    writer.Write(frame);
                Assert.Equal(frames.Count(), writer.FrameCount);
            }
            return text.ToString();
        }

        private static void AssertSameFrame(SensorFrame expected, SensorFrame actual)
        {
            Assert.Equal(expected.Time, actual.Time, 1e-6);
            Assert.Equal(expected.SensorAvailable, actual.SensorAvailable);
            Assert.Equal(expected.Bodies.Count, actual.Bodies.Count);
            for (int b = 0; b < expected.Bodies.Count; b++)
            {
                BodyFrame e = expected.Bodies[b], a = actual.Bodies[b];
                Assert.Equal(e.TrackingId, a.TrackingId);
                Assert.Equal(e.LeftHand, a.LeftHand);
                Assert.Equal(e.RightHand, a.RightHand);
                for (int j = 0; j < BodyFrame.JointCount; j++)
                {
                    Assert.Equal(e.Joints[j].State, a.Joints[j].State);
                    AssertVec.Near(e.Joints[j].Position, a.Joints[j].Position, 1e-6f);
                }
            }
        }

        [Fact]
        public void RoundTripUnderFinnishCulture()
        {
            using (CultureScope.Finnish())
            {
                var frames = SampleFrames();
                string text = WriteToString(frames);

                Assert.DoesNotContain("\u2212", text);   // Finnish minus sign must not leak in
                Assert.StartsWith(RecordingFormat.Header + "\n", text);
                Assert.DoesNotContain("\r", text);

                using (var reader = new RecordingReader(new StringReader(text)))
                {
                    var read = reader.ReadFrames().ToList();
                    Assert.Equal(frames.Count, read.Count);
                    for (int i = 0; i < frames.Count; i++)
                        AssertSameFrame(frames[i], read[i]);
                    Assert.False(reader.TruncatedLastLine);
                    Assert.Empty(reader.Metadata);
                }
            }
        }

        [Fact]
        public void FrameLineIsHumanReadable()
        {
            var body = new BodyFrame { TrackingId = 42, LeftHand = HandPose.Open, RightHand = HandPose.Closed };
            body[JointId.SpineShoulder] = new JointSample(new Vec3(0.1f, -0.2f, 2f), TrackingLevel.Tracked);
            var frame = new SensorFrame { Time = 1.25, SensorAvailable = true };
            frame.Bodies.Add(body);

            string line = RecordingFormat.FormatFrame(frame);

            Assert.StartsWith("1.250000 1 1 | 42 2 3 0.0000,0.0000,0.0000,0 ", line);
            Assert.Contains(" 0.1000,-0.2000,2.0000,2 ", line);
            Assert.Equal(25, line.Split('|')[1].Trim().Split(' ').Length - 3);
            Assert.Equal("3.000000 0 0", RecordingFormat.FormatFrame(new SensorFrame { Time = 3, SensorAvailable = false }));
        }

        [Fact]
        public void MetadataIsWrittenAndRead()
        {
            var metadata = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("label", "circle_01"),
                new KeyValuePair<string, string>("note", "a=b\nsecond line"),
                new KeyValuePair<string, string>(" player ", "Aino"),
            };
            string text = WriteToString(SampleFrames(), metadata);
            Assert.Contains("\n# label=circle_01\n", text);

            using (var reader = new RecordingReader(new StringReader(text)))
            {
                Assert.Equal("circle_01", reader.Metadata["label"]);
                Assert.Equal("a=b second line", reader.Metadata["note"]);
                Assert.Equal("Aino", reader.Metadata["player"]);
                Assert.Equal(3, reader.ReadFrames().Count());
            }
        }

        [Fact]
        public void InvalidMetadataKeyIsRejected()
        {
            var bad = new[] { new KeyValuePair<string, string>("a=b", "x") };
            Assert.Throws<ArgumentException>(() => new RecordingWriter(new StringWriter(), bad));
        }

        [Fact]
        public void TruncatedLastLineIsSkippedWhereverItIsCut()
        {
            string text = WriteToString(SampleFrames());
            int lastLineStart = text.TrimEnd('\n').LastIndexOf('\n') + 1;
            int lastLineEnd = text.Length - 1; // the final "\n"

            // Cut the last line at every possible point, as an interrupted recording would.
            for (int cut = lastLineStart + 1; cut < lastLineEnd; cut++)
            {
                using (var reader = new RecordingReader(new StringReader(text.Substring(0, cut))))
                {
                    var frames = reader.ReadFrames().ToList();
                    Assert.True(frames.Count == 2, $"cut at {cut - lastLineStart}: got {frames.Count} frames");
                    Assert.True(reader.TruncatedLastLine);
                }
            }

            // Only the newline missing: the line is complete and kept.
            using (var reader = new RecordingReader(new StringReader(text.Substring(0, lastLineEnd))))
            {
                Assert.Equal(3, reader.ReadFrames().Count());
                Assert.False(reader.TruncatedLastLine);
            }
        }

        [Fact]
        public void GarbledLastLineFollowedByBlankLinesIsSkipped()
        {
            string text = WriteToString(SampleFrames().Take(2)) + "12.0 1 1 | garbage\n\n  \n";
            using (var reader = new RecordingReader(new StringReader(text)))
            {
                Assert.Equal(2, reader.ReadFrames().Count());
                Assert.True(reader.TruncatedLastLine);
            }
        }

        [Fact]
        public void GarbledLineInTheMiddleThrowsWithTheLineNumber()
        {
            string[] lines = WriteToString(SampleFrames()).Split('\n');
            lines[2] = lines[2].Replace(',', ';'); // line 3 = the second frame
            string text = string.Join("\n", lines);

            using (var reader = new RecordingReader(new StringReader(text)))
            {
                var error = Assert.Throws<InvalidDataException>(() => reader.ReadFrames().ToList());
                Assert.Contains("line 3", error.Message);
            }
        }

        [Fact]
        public void CommentsAndBlankLinesBetweenFramesAreIgnored()
        {
            string[] lines = WriteToString(SampleFrames()).Split('\n');
            string text = lines[0] + "\n# label=x\n\n" + lines[1] + "\n# a comment\n\n" + lines[2] + "\n" + lines[3] + "\n";
            using (var reader = new RecordingReader(new StringReader(text)))
            {
                Assert.Equal("x", reader.Metadata["label"]);
                Assert.Equal(3, reader.ReadFrames().Count());
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("hello\n1.0 1 0\n")]
        [InlineData("# wandrec v2\n1.0 1 0\n")]
        [InlineData("1.000000 1 0\n")]
        public void WrongHeaderIsRejected(string text)
        {
            var error = Assert.Throws<InvalidDataException>(() => new RecordingReader(new StringReader(text)));
            Assert.Contains("# wandrec v1", error.Message);
        }

        [Fact]
        public void HeaderWithBomAndWindowsLineEndingsIsAccepted()
        {
            string text = "\uFEFF# wandrec v1\r\n# label=x\r\n1.000000 1 0\r\n2.000000 0 0\r\n";
            using (var reader = new RecordingReader(new StringReader(text)))
            {
                Assert.Equal("x", reader.Metadata["label"]);
                var frames = reader.ReadFrames().ToList();
                Assert.Equal(2, frames.Count);
                Assert.False(frames[1].SensorAvailable);
            }
        }

        [Fact]
        public void FramesCanBeEnumeratedOnlyOnce()
        {
            using (var reader = new RecordingReader(new StringReader(WriteToString(SampleFrames()))))
            {
                reader.ReadFrames().ToList();
                Assert.Throws<InvalidOperationException>(() => reader.ReadFrames());
            }
        }

        [Fact]
        public void FileRoundTripCreatesMissingFolders()
        {
            string folder = Path.Combine(Path.GetTempPath(), "wandrec-test-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "nested", "circle_01.rec");
            try
            {
                var frames = SampleFrames();
                var metadata = new Dictionary<string, string> { ["label"] = "circle" };
                using (var writer = new RecordingWriter(path, metadata))
                {
                    foreach (var frame in frames)
                        writer.Write(frame);
                }

                byte[] bytes = File.ReadAllBytes(path);
                Assert.Equal((byte)'#', bytes[0]); // UTF-8 without BOM

                using (var reader = new RecordingReader(path))
                {
                    Assert.Equal("circle", reader.Metadata["label"]);
                    var read = reader.ReadFrames().ToList();
                    Assert.Equal(frames.Count, read.Count);
                    for (int i = 0; i < frames.Count; i++)
                        AssertSameFrame(frames[i], read[i]);
                }

                // The reader closed the file: it can be deleted right away.
                File.Delete(path);
            }
            finally
            {
                if (Directory.Exists(folder))
                    Directory.Delete(folder, recursive: true);
            }
        }

        [Fact]
        public void ReaderClosesTheFileWhenTheHeaderIsWrong()
        {
            string path = Path.Combine(Path.GetTempPath(), "wandrec-bad-" + Guid.NewGuid().ToString("N") + ".rec");
            File.WriteAllText(path, "not a recording\n");
            try
            {
                Assert.Throws<InvalidDataException>(() => new RecordingReader(path));
            }
            finally
            {
                File.Delete(path); // would throw on Windows if the reader leaked the handle
            }
        }

        [Fact]
        public void NonFiniteCoordinatesAreWrittenAsZero()
        {
            var body = new BodyFrame { TrackingId = 1 };
            body[JointId.HandRight] = new JointSample(new Vec3(float.NaN, float.PositiveInfinity, -0.00001f), TrackingLevel.Inferred);
            var frame = new SensorFrame { Time = 1, SensorAvailable = true };
            frame.Bodies.Add(body);

            string line = RecordingFormat.FormatFrame(frame);
            Assert.Contains(" 0.0000,0.0000,0.0000,1", line);
            Assert.True(RecordingFormat.TryParseFrame(line, out SensorFrame parsed, out _));
            Assert.Equal(Vec3.Zero, parsed.Bodies[0][JointId.HandRight].Position);
        }
    }
}
