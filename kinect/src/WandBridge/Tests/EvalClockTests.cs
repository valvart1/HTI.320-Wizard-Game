using System;
using System.Collections.Generic;
using System.Linq;
using Wand;

namespace WandBridge.Tests
{
    /// <summary>
    /// eval's simulated clock (OfflineRecording.RunThrough): it must behave like the live loop when the
    /// recorded clock jumps backwards or the recording has a long stall.
    /// </summary>
    public class EvalClockTests
    {
        private const int Seed = 11;

        private static List<SensorFrame> FiveCircles() => SynthCommand.MakeFrames(SpellBook.Circle, Seed, 5);

        [Fact]
        public void ElapsedTimes_AddOnlyForwardSteps()
        {
            var frames = new[] { 100.0, 100.1, 40.0, 40.1, 40.1, 40.3 }
                .Select(t => new SensorFrame { Time = t, SensorAvailable = true }).ToList();

            double[] times = OfflineRecording.ElapsedTimes(frames);

            Assert.Equal(new[] { 0.0, 0.1, 0.1, 0.2, 0.2, 0.4 }, times.Select(t => Math.Round(t, 6)));
        }

        [Fact]
        public void RecordedClockJumpsBackwards_TheSimulatedClockKeepsRunning()
        {
            // The Kinect's clock is reset by -60 s at 5.8 s (the review's f_timeback.rec).
            List<SensorFrame> frames = FiveCircles();
            double length = Bridge.Elapsed(frames, frames.Count - 1);
            int jump = Bridge.FrameAt(frames, 5.8);
            Bridge.ShiftTimes(frames, jump, -60.0);

            OfflineRecording recording = Bridge.SaveAndLoad(frames);
            ListSink sent = Bridge.Eval(frames);

            // Only the one frame step at the jump is lost (it counts as 0).
            Assert.InRange(recording.Duration, length - 0.05, length);
            // Events after the jump get their own, later times (the clock used to freeze at 5.8 s).
            List<Message> events = sent.Messages.Where(m => m.Type != "status").ToList();
            for (int i = 1; i < events.Count; i++)
                Assert.True(events[i].T >= events[i - 1].T, "time went backwards at " + events[i]);
            List<Message> spells = sent.OfType("spell");
            Assert.True(spells.Count(m => m.T > 7.0) >= 3, "spells after the jump: " + string.Join(", ", spells.Select(m => m.T)));
            Assert.InRange(sent.OfType("player").Last().T, length - 0.05, length + 0.01);
        }

        [Fact]
        public void LongStall_IsNoticedOneSecondAfterTheLastFrame()
        {
            // An 11 s stall in the middle of the recording (the review's f_stalls.rec had one).
            List<SensorFrame> frames = FiveCircles();
            int resume = Bridge.FrameAt(frames, 9.85);
            double lastFrameBefore = Bridge.Elapsed(frames, resume - 1);
            Bridge.ShiftTimes(frames, resume, 11.0);

            var sensorDown = new List<double>();
            ListSink sent = Bridge.Eval(frames, p => p.SensorChanged += (now, up) => { if (!up) sensorDown.Add(now); });

            // Live, the stall is noticed StallTimeout (1 s) after the last frame, not 5 s later.
            double stallTimeout = new PipelineSettings().StallTimeout;
            Assert.Single(sensorDown);
            Assert.InRange(sensorDown[0] - lastFrameBefore, stallTimeout, stallTimeout + 0.02);
            List<Message> left = sent.OfType("player").Where(m => !m.Bool("present")).ToList();
            Assert.Equal(sensorDown[0], left[0].T, 3);
            // After the stall the recording goes on at its recorded time. The stall reset the player
            // selection, so the player is chosen again once they have been in view for 0.5 s
            // (PlayerSelectorOptions.AcquireTime).
            Message back = sent.OfType("player")[2];
            Assert.True(back.Bool("present"));
            Assert.InRange(back.T - (lastFrameBefore + 11.0), 0.5, 0.6);
        }
    }
}
