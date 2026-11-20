using System.Collections.Generic;
using System.Linq;
using Wand.Gestures.Synthetic;

namespace Wand.Gestures.Tests
{
    public class SegmenterTests
    {
        [Fact]
        public void SegmentAll_FindsEachGestureOfARecording()
        {
            var synth = new GestureSynth(42);
            var starts = new List<double>();
            var ends = new List<double>();
            synth.Idle(1);
            foreach (string gesture in TestUtil.AllGestures)
            {
                starts.Add(synth.Time);
                synth.Perform(gesture);
                ends.Add(synth.Time);
                synth.Idle(0.8);
            }

            List<GestureSegment> segments = Segmenter.SegmentAll(synth.Poses);
            Assert.Equal(4, segments.Count);
            for (int i = 0; i < 4; i++)
            {
                // The segment covers the movement: pre-roll reaches back to (about) its start and it ends
                // shortly after the wand stopped.
                Assert.InRange(segments[i].StartTime, starts[i] - 0.25, starts[i] + 0.1);
                Assert.InRange(segments[i].EndTime, ends[i] - 0.1, ends[i] + 0.25);
                Assert.Equal(segments[i].Points.Count, segments[i].Times.Count);
                Assert.Equal(segments[i].EndTime - segments[i].StartTime, segments[i].Duration, 9);
            }
        }

        [Fact]
        public void PreRoll_KeepsTheStartOfTheStroke()
        {
            var synth = new GestureSynth(43) { NoiseStdDev = 0.003 };
            synth.Idle(1);
            Vec3 restBefore = synth.Position;
            GestureShape shape = synth.RandomShape(SpellBook.SwipeUp);
            shape.Duration = 0.5;
            shape.RotationDegrees = 0;
            synth.Perform(shape);
            Vec3 restAfter = synth.Position;
            GestureSegment segment = Segmenter.SegmentAll(synth.Idle(1).Poses).Single();
            Assert.True(Vec3.Distance(segment.Points[0], restBefore) < 0.03, $"segment starts {Vec3.Distance(segment.Points[0], restBefore)} m from the stroke start");
            Assert.True(Vec3.Distance(segment.Points[segment.Points.Count - 1], restAfter) < 0.03);
        }

        [Fact]
        public void Events_ArePairedAndCarryTheSegment()
        {
            var synth = new GestureSynth(44);
            synth.Idle(1).Perform(SpellBook.Circle).Idle(1);
            var segmenter = new Segmenter();
            var events = synth.Poses.SelectMany(p => segmenter.Update(p)).ToList();
            Assert.Equal(new[] { SegmentEventKind.Started, SegmentEventKind.Completed }, events.Select(e => e.Kind));
            Assert.NotNull(events[1].Segment);
            Assert.Equal(events[1].Segment.Duration, events[1].Duration, 9);
            Assert.True(events[0].Time < events[1].Time);
            Assert.False(segmenter.IsCasting);
        }

        [Fact]
        public void At15Hz_MissingFramesAreFilledIn()
        {
            // The faulty Kinect delivers ~15 fps: the segmenter fills in the missing frames, so its averaging
            // and the classifier's smoothing work on the same sample spacing as at 30 Hz.
            var synth = new GestureSynth(46, frameRate: 15);
            List<WandPose> poses = synth.Idle(1).Perform(SpellBook.Zigzag).Idle(1).ToList();

            GestureSegment segment = Segmenter.SegmentAll(poses).Single();
            for (int i = 1; i < segment.Times.Count; i++)
                Assert.InRange(segment.Times[i] - segment.Times[i - 1], 1.0 / 30 - 1e-6, 1.0 / 30 + 1e-6);

            // InterpolationStep = 0 turns it off: then the segment holds the real 15 Hz frames only.
            GestureSegment raw = Segmenter.SegmentAll(poses, new SegmenterOptions { InterpolationStep = 0 }).Single();
            Assert.All(raw.Times, t => Assert.Contains(poses, p => p.Time == t));
        }

        [Fact]
        public void GesturesWithShortPausesBetween_AreAllFound()
        {
            var synth = new GestureSynth(45);
            synth.Idle(1);
            string[] sequence = { SpellBook.Thrust, SpellBook.SwipeUp, SpellBook.Circle, SpellBook.Zigzag, SpellBook.Thrust };
            foreach (string gesture in sequence)
            {
                GestureShape shape = synth.RandomShape(gesture);
                shape.RotationDegrees = 0;
                synth.Perform(shape).Idle(0.3); // only 0.3 s still between gestures
            }
            List<WandPose> poses = synth.Idle(1).ToList();

            Assert.Equal(sequence.Length, Segmenter.SegmentAll(poses).Count);
            List<GestureEvent> events = TestUtil.Run(new TemplateGestureRecognizer(), poses);
            Assert.Null(TestUtil.CheckPairing(events));
            Assert.Equal(sequence, events.Where(e => e.Kind == GestureEventKind.Recognized).Select(e => e.Gesture));
        }
    }
}
