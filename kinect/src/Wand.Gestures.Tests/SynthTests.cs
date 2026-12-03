using System;
using System.Collections.Generic;
using System.Linq;
using Wand.Gestures.Synthetic;

namespace Wand.Gestures.Tests
{
    public class SynthTests
    {
        private static List<WandPose> Build(int seed) =>
            new GestureSynth(seed).Idle(0.5).Perform(SpellBook.Circle).Drift(1).Untracked(0.2).Gap(1).Perform(SpellBook.Zigzag).Idle(0.5).ToList();

        [Fact]
        public void SameSeed_SameStream()
        {
            List<WandPose> a = Build(5), b = Build(5);
            Assert.Equal(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.Equal(a[i].Time, b[i].Time);
                Assert.Equal(a[i].Position, b[i].Position);
                Assert.Equal(a[i].Tracked, b[i].Tracked);
                Assert.Equal(a[i].Speed, b[i].Speed);
            }
            Assert.NotEqual(a.Select(p => p.Position), Build(6).Select(p => p.Position));
        }

        [Fact]
        public void Stream_LooksLikeEstimatorOutput()
        {
            List<WandPose> poses = Build(7);
            for (int i = 1; i < poses.Count; i++)
                Assert.True(poses[i].Time > poses[i - 1].Time);
            Assert.All(poses, p =>
            {
                Assert.True(p.Position.IsFinite);
                Assert.InRange(p.Direction.Length, 0.99f, 1.01f);
                Assert.InRange(p.ScreenX, 0f, 1f);
                Assert.InRange(p.ScreenY, 0f, 1f);
                Assert.True(p.Speed >= 0f);
            });
            // the stall shows up as a time gap of ~1 s
            Assert.Contains(Enumerable.Range(1, poses.Count - 1), i => poses[i].Time - poses[i - 1].Time > 0.9);
            // untracked frames repeat the last good values
            int u = poses.FindIndex(p => !p.Tracked);
            Assert.Equal(poses[u - 1].Position, poses[u].Position);
        }

        [Theory]
        [InlineData(SpellBook.Thrust)]
        [InlineData(SpellBook.Circle)]
        [InlineData(SpellBook.Zigzag)]
        [InlineData(SpellBook.SwipeUp)]
        public void NominalGestures_HaveTheRightSizeAndDirection(string gesture)
        {
            var synth = new GestureSynth(8) { NoiseStdDev = 0 };
            synth.StartAt(Vec3.Zero);
            var shape = new GestureShape(gesture) { Duration = 0.8, Turns = 1.0, Strokes = 4 };
            List<WandPose> poses = synth.Perform(shape).ToList();
            Vec3 min = new Vec3(poses.Min(p => p.Position.X), poses.Min(p => p.Position.Y), poses.Min(p => p.Position.Z));
            Vec3 max = new Vec3(poses.Max(p => p.Position.X), poses.Max(p => p.Position.Y), poses.Max(p => p.Position.Z));
            Vec3 size = max - min;
            Vec3 end = poses.Last().Position;
            Assert.InRange(poses.Count, 23, 25); // 0.8 s at 30 Hz
            switch (gesture)
            {
                case SpellBook.Thrust:
                    Assert.InRange(end.Z, 0.34f, 0.36f);
                    break;
                case SpellBook.SwipeUp:
                    Assert.InRange(end.Y, 0.44f, 0.46f);
                    break;
                case SpellBook.Circle:
                    Assert.InRange(size.X, 0.38f, 0.41f);
                    Assert.InRange(size.Y, 0.38f, 0.41f);
                    Assert.True(end.Length < 0.02f); // closed loop
                    break;
                case SpellBook.Zigzag:
                    Assert.InRange(size.X, 0.22f, 0.34f); // rounded, slightly jittered corners
                    Assert.InRange(end.Y, -0.51f, -0.45f); // goes down
                    break;
            }
        }

        [Fact]
        public void Mirrored_FlipsLeftAndRight()
        {
            GestureShape shape = new GestureShape(SpellBook.Zigzag) { Duration = 0.8 };
            List<WandPose> normal = new GestureSynth(9) { NoiseStdDev = 0 }.StartAt(Vec3.Zero).Perform(shape).ToList();
            shape.Mirrored = true;
            List<WandPose> mirrored = new GestureSynth(9) { NoiseStdDev = 0 }.StartAt(Vec3.Zero).Perform(shape).ToList();
            for (int i = 0; i < normal.Count; i++)
            {
                Assert.Equal(-normal[i].Position.X, mirrored[i].Position.X, 4);
                Assert.Equal(normal[i].Position.Y, mirrored[i].Position.Y, 4);
            }
        }

        [Fact]
        public void Recording_IsStillGestureStill()
        {
            List<WandPose> poses = GestureSynth.Recording(SpellBook.SwipeUp, 10);
            Assert.True(poses.First().Speed < 0.5f);
            Assert.True(poses.Max(p => p.Speed) > 0.7f);
            Assert.Single(Segmenter.SegmentAll(poses));
        }

        [Fact]
        public void Helpers_DropTrackingAndRemoveFrames()
        {
            List<WandPose> poses = new GestureSynth(11).Idle(2).ToList();
            GestureSynth.DropTracking(poses, 0.5, 1.0);
            Assert.All(poses.Where(p => p.Time >= 0.5 && p.Time < 1.0), p => Assert.False(p.Tracked));
            Assert.All(poses.Where(p => p.Time < 0.5 || p.Time >= 1.0), p => Assert.True(p.Tracked));
            int before = poses.Count;
            GestureSynth.RemoveFrames(poses, 1.21, 1.51);
            Assert.Equal(before - 9, poses.Count);
            Assert.Throws<ArgumentException>(() => new GestureSynth(1).Perform(new GestureShape("wave")));
        }
    }
}
