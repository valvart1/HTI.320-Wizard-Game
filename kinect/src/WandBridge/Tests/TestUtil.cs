using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Wand;
using Wand.Core;
using Wand.Gestures;

namespace WandBridge.Tests
{
    /// <summary>Switches CurrentCulture for a using block (the laptop runs fi-FI: decimal comma).</summary>
    internal sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentCulture;

        private CultureScope(string name)
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
        }

        public static CultureScope Finnish()
        {
            var scope = new CultureScope("fi-FI");
            Assert.Equal("1,5", 1.5.ToString(CultureInfo.CurrentCulture)); // the trap is really armed
            return scope;
        }

        public void Dispose() => CultureInfo.CurrentCulture = _previous;
    }

    /// <summary>One protocol message as sent by the bridge, with just enough JSON reading for the tests.</summary>
    internal sealed class Message
    {
        // Every message starts like this, with '.' as the decimal separator (PROTOCOL.md).
        private static readonly Regex Start = new Regex(@"^\{""type"":""([a-z_]+)"",""seq"":\d+,""t"":(\d+\.\d{3})[,}]");

        private Message(string json, string type, double t)
        {
            Json = json;
            Type = type;
            T = t;
        }

        public string Json { get; }
        public string Type { get; }
        public double T { get; }

        public static Message Parse(string json)
        {
            Match m = Start.Match(json);
            Assert.True(m.Success, "not a well-formed protocol message: " + json);
            return new Message(json, m.Groups[1].Value, double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
        }

        /// <summary>The raw text of a field's value ("abc" without the quotes, [..] with the brackets).</summary>
        public string Raw(string name)
        {
            Match m = Regex.Match(Json, "\"" + name + "\":(\"[^\"]*\"|\\[[^\\]]*\\]|[^,}]*)");
            Assert.True(m.Success, "no field " + name + " in " + Json);
            return m.Groups[1].Value.Trim('"');
        }

        public bool Bool(string name) => Raw(name) == "true";

        public Vec3 Vector(string name)
        {
            float[] v = Raw(name).Trim('[', ']').Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            return new Vec3(v[0], v[1], v[2]);
        }

        public override string ToString() => Json;
    }

    /// <summary>Collects the messages a pipeline sends.</summary>
    internal sealed class ListSink : IMessageSink
    {
        public List<Message> Messages { get; } = new List<Message>();

        public void Send(string json) => Messages.Add(Message.Parse(json));

        public void Dispose() { }

        public List<Message> OfType(string type) => Messages.Where(m => m.Type == type).ToList();

        /// <summary>The recognized gestures, in order.</summary>
        public List<string> Spells => OfType("spell").Select(m => m.Raw("gesture")).ToList();

        /// <summary>The player messages as "+id" (appeared) or "-id" (left).</summary>
        public List<string> PlayerChanges => OfType("player").Select(m => (m.Bool("present") ? "+" : "-") + m.Raw("id")).ToList();

        /// <summary>The message types except wand and status: the events Unity reacts to.</summary>
        public List<string> Events => Messages.Where(m => m.Type != "wand" && m.Type != "status").Select(m => m.Type).ToList();
    }

    /// <summary>Makes test recordings and runs them through the bridge pipeline.</summary>
    internal static class Bridge
    {
        /// <summary>The synthetic player of <see cref="SynthCommand.MakeFrames"/> with this seed.</summary>
        public static ulong PlayerId(int seed) => new SyntheticSkeleton(seed).TrackingId;

        /// <summary>Recorded seconds since the first frame.</summary>
        public static double Elapsed(List<SensorFrame> frames, int index) => frames[index].Time - frames[0].Time;

        /// <summary>The index of the frame nearest to <paramref name="seconds"/> after the first one.</summary>
        public static int FrameAt(List<SensorFrame> frames, double seconds)
        {
            int best = 0;
            for (int i = 1; i < frames.Count; i++)
            {
                if (Math.Abs(Elapsed(frames, i) - seconds) < Math.Abs(Elapsed(frames, best) - seconds))
                    best = i;
            }
            return best;
        }

        /// <summary>
        /// The first frame at or after <paramref name="seconds"/> in the middle of half a second in which the
        /// player's wand hand moved slower than 0.25 m/s: between two gestures. (Measured with 5-frame
        /// averages, because the synthetic hand has 1 cm of noise.)
        /// </summary>
        public static int QuietFrameAfter(List<SensorFrame> frames, double seconds, ulong playerId)
        {
            Vec3 Hand(int i) => frames[i].Bodies.First(b => b.TrackingId == playerId)[JointId.HandRight].Position;
            Vec3 Mean(int from) => (Hand(from) + Hand(from + 1) + Hand(from + 2) + Hand(from + 3) + Hand(from + 4)) / 5f;
            for (int i = Math.Max(FrameAt(frames, seconds), 15); i + 15 < frames.Count; i++)
            {
                bool still = true;
                for (int from = i - 15; from + 10 <= i + 15 && still; from += 5)
                    still = Vec3.Distance(Mean(from), Mean(from + 5)) < 0.04f;
                if (still)
                    return i;
            }
            throw new InvalidOperationException("no quiet moment after " + seconds + " s");
        }

        /// <summary>A copy of <paramref name="model"/> moved by <paramref name="offset"/>, with another TrackingId.</summary>
        public static BodyFrame Moved(BodyFrame model, ulong trackingId, Vec3 offset)
        {
            var body = new BodyFrame { TrackingId = trackingId, LeftHand = model.LeftHand, RightHand = model.RightHand };
            for (int i = 0; i < BodyFrame.JointCount; i++)
                body.Joints[i] = new JointSample(model.Joints[i].Position + offset, model.Joints[i].State);
            return body;
        }

        /// <summary>Adds a person standing still (the player's starting pose, moved by <paramref name="offset"/>) to every frame.</summary>
        public static void AddBystander(List<SensorFrame> frames, ulong trackingId, Vec3 offset)
        {
            BodyFrame bystander = Moved(frames[0].Bodies[0], trackingId, offset);
            foreach (SensorFrame frame in frames)
                frame.Bodies.Add(bystander);
        }

        /// <summary>
        /// Moves the body of <paramref name="trackingId"/> by <paramref name="offset"/> in the frames
        /// <paramref name="from"/> up to (not including) <paramref name="to"/>, e.g. the player stepping out of
        /// the play area. The whole body moves, so the wand (relative to the shoulders) is the same.
        /// </summary>
        public static void MoveBody(List<SensorFrame> frames, int from, int to, ulong trackingId, Vec3 offset)
        {
            for (int i = from; i < to && i < frames.Count; i++)
            {
                int k = frames[i].Bodies.FindIndex(b => b.TrackingId == trackingId);
                if (k >= 0)
                    frames[i].Bodies[k] = Moved(frames[i].Bodies[k], trackingId, offset);
            }
        }

        /// <summary>The body of <paramref name="trackingId"/> is missing from frame <paramref name="index"/>.</summary>
        public static void DropBody(List<SensorFrame> frames, int index, ulong trackingId) =>
            frames[index].Bodies.RemoveAll(b => b.TrackingId == trackingId);

        /// <summary>Shifts the recorded time of every frame from <paramref name="index"/> on.</summary>
        public static void ShiftTimes(List<SensorFrame> frames, int index, double shift)
        {
            for (int i = index; i < frames.Count; i++)
                frames[i].Time += shift;
        }

        /// <summary>Saves the frames as a recording and loads it again, as eval does.</summary>
        public static OfflineRecording SaveAndLoad(List<SensorFrame> frames, string label = "circle")
        {
            string path = TempRecording(frames, label);
            try
            {
                return OfflineRecording.Load(path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>Writes the frames to a new temporary recording file (the caller deletes it).</summary>
        public static string TempRecording(List<SensorFrame> frames, string label = "circle")
        {
            string path = Path.Combine(Path.GetTempPath(), "wandbridge-test-" + Guid.NewGuid().ToString("N") + ".rec");
            using (var writer = new RecordingWriter(path, new[] { new KeyValuePair<string, string>("label", label) }))
            {
                foreach (SensorFrame frame in frames)
                    writer.Write(frame);
            }
            return path;
        }

        /// <summary>
        /// Runs the frames through a bridge pipeline exactly like <c>WandBridge eval</c> (recorded through a
        /// file, simulated clock), under the Finnish culture, and returns everything that was sent.
        /// </summary>
        public static ListSink Eval(List<SensorFrame> frames, Action<BridgePipeline> watch = null)
        {
            using (CultureScope.Finnish())
                return Eval(SaveAndLoad(frames), watch);
        }

        /// <summary>
        /// Runs a real recording from src/TestData/real (copied next to the tests) like <c>WandBridge eval</c>,
        /// under the Finnish culture, and returns everything that was sent. Templates null = the built-in ones.
        /// </summary>
        public static ListSink EvalRealRecording(string name, Action<BridgePipeline> watch = null, GestureTemplates templates = null)
        {
            using (CultureScope.Finnish())
                return Eval(OfflineRecording.Load(Path.Combine(AppContext.BaseDirectory, "TestData", "real", name)), watch, templates);
        }

        /// <summary>
        /// The templates shipped with the bridge (src/WandBridge/templates/gestures.txt, copied next to the
        /// tests): what the live bridge uses by default.
        /// </summary>
        public static GestureTemplates ShippedTemplates() =>
            GestureTemplates.LoadFromFile(Path.Combine(AppContext.BaseDirectory, "templates", "gestures.txt"));

        private static ListSink Eval(OfflineRecording recording, Action<BridgePipeline> watch, GestureTemplates templates = null)
        {
            var sink = new ListSink();
            var pipeline = new BridgePipeline(new PipelineSettings { Replay = true, Templates = templates }, new[] { sink });
            watch?.Invoke(pipeline);
            recording.RunThrough(pipeline);
            return sink;
        }
    }
}
