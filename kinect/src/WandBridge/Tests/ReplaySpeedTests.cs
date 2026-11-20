using System.Collections.Generic;
using System.IO;
using System.Linq;
using Wand;

namespace WandBridge.Tests
{
    /// <summary>
    /// replay --speed: the bridge's stall and grace timeouts are wall-clock times, so they must scale with
    /// the speed, or a slow replay invents stalls and a fast one hides the recorded ones.
    /// </summary>
    public class ReplaySpeedTests
    {
        private const int Seed = 11;

        private static List<SensorFrame> FiveCircles() => SynthCommand.MakeFrames(SpellBook.Circle, Seed, 5);

        /// <summary>
        /// What "WandBridge replay FILE --speed X" does, without waiting in real time: every frame is
        /// processed when ReplayBodySource would play it, and the pipeline is ticked every 4 ms in between
        /// like BridgeLoop does. Returns the times (bridge seconds) at which the sensor counted as stalled.
        /// </summary>
        private static List<double> Replay(List<SensorFrame> frames, double speed, bool scaleTimeouts, out ListSink sent)
        {
            string path = Bridge.TempRecording(frames);
            try
            {
                var source = new ReplayBodySource(path, speed);
                List<SensorFrame> played = OfflineRecording.Load(path).Frames;
                var settings = new PipelineSettings { Replay = true };
                if (scaleTimeouts)
                    settings.ScaleTimeoutsForReplaySpeed(speed);
                sent = new ListSink();
                var pipeline = new BridgePipeline(settings, new[] { sent });
                var stalls = new List<double>();
                pipeline.SensorChanged += (now, up) => { if (!up) stalls.Add(now); };

                double clock = 0;
                for (int i = 0; i < played.Count; i++)
                {
                    double due = source.DueTime(i);
                    while (clock + 0.004 < due)
                    {
                        clock += 0.004;
                        pipeline.Tick(clock, true);
                    }
                    clock = due;
                    pipeline.ProcessFrame(played[i], clock);
                    pipeline.Tick(clock, true);
                }
                pipeline.Finish(clock);
                return stalls;
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ScaleTimeoutsForReplaySpeed_DividesAllThree()
        {
            var settings = new PipelineSettings();
            settings.ScaleTimeoutsForReplaySpeed(0.1);

            Assert.Equal(10.0, settings.StallTimeout, 9);
            Assert.Equal(2.0, settings.UnavailableTimeout, 9);
            Assert.Equal(5.0, settings.PlayerLostGrace, 9);
        }

        [Fact]
        public void SlowReplay_ThreeDroppedFramesAreNotAStall()
        {
            // 3 frames missing (a 0.13 s gap) take 1.3 s to play at speed 0.1 (the review's f_drop3.rec).
            List<SensorFrame> frames = FiveCircles();
            int drop = Bridge.FrameAt(frames, 5.8);
            frames.RemoveRange(drop, 3);

            List<double> stalls = Replay(frames, 0.1, scaleTimeouts: true, out ListSink sent);

            Assert.Empty(stalls);
            Assert.Equal(2, sent.OfType("player").Count);
            Assert.Equal(Enumerable.Repeat(SpellBook.Circle, 5), sent.Spells);

            // Without the scaling the same replay would report a stall (the old behaviour).
            Assert.NotEmpty(Replay(frames, 0.1, scaleTimeouts: false, out _));
        }

        [Fact]
        public void FastReplay_StillNoticesARecordedStall()
        {
            // A 1.5 s stall in the recording plays as 0.75 s at speed 2.
            List<SensorFrame> frames = FiveCircles();
            int resume = Bridge.FrameAt(frames, 9.85);
            Bridge.ShiftTimes(frames, resume, 1.5);

            List<double> stalls = Replay(frames, 2.0, scaleTimeouts: true, out ListSink sent);

            Assert.Single(stalls);
            Assert.Equal(4, sent.OfType("player").Count); // left at the stall, back after it
            Assert.Empty(Replay(frames, 2.0, scaleTimeouts: false, out _)); // the old behaviour missed it
        }

        [Fact]
        public void LongRecordedStall_IsShortenedToTwoRecordedSecondsAtAnySpeed()
        {
            List<SensorFrame> frames = FiveCircles();
            int resume = Bridge.FrameAt(frames, 9.85);
            Bridge.ShiftTimes(frames, resume, 11.0);
            string path = Bridge.TempRecording(frames);
            try
            {
                foreach (double speed in new[] { 0.25, 1.0, 4.0 })
                {
                    var source = new ReplayBodySource(path, speed);
                    double wait = source.DueTime(resume) - source.DueTime(resume - 1);
                    Assert.Equal(source.MaxWait / speed, wait, 6);
                    Assert.True(source.MaxWait > new PipelineSettings().StallTimeout); // so the stall is still noticed
                }
            }
            finally
            {
                File.Delete(path);
            }

            // ... and it is a stall at every speed.
            foreach (double speed in new[] { 0.25, 1.0, 4.0 })
                Assert.Single(Replay(frames, speed, scaleTimeouts: true, out _));
        }
    }
}
