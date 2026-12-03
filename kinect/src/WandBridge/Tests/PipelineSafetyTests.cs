using System;
using System.Collections.Generic;
using System.Linq;
using Wand;

namespace WandBridge.Tests
{
    /// <summary>
    /// After an exception, BridgeLoop calls ResetTracking. Unity must still get the result of an open
    /// cast_start and a player:false, even if something throws again while they are being sent.
    /// </summary>
    public class PipelineSafetyTests
    {
        private const int Seed = 11;

        [Fact]
        public void ErrorWhileTheCastIsClosed_PlayerStillLeavesAndTheBridgeGoesOn()
        {
            List<SensorFrame> frames = SynthCommand.MakeFrames(SpellBook.Circle, Seed, 2);
            var sent = new ListSink();
            var pipeline = new BridgePipeline(new PipelineSettings(), new[] { sent });

            // Play until a gesture is in progress.
            int i = 0;
            while (!pipeline.IsCastOpen)
            {
                pipeline.ProcessFrame(frames[i], Bridge.Elapsed(frames, i));
                i++;
            }

            // A bug that throws once, right after the cast's result went out.
            bool thrown = false;
            pipeline.GestureEventSent += e =>
            {
                if (e.Kind != GestureEventKind.CastStarted && !thrown)
                {
                    thrown = true;
                    throw new InvalidOperationException("test: a bug while the cast is being closed");
                }
            };
            Assert.Throws<InvalidOperationException>(() => pipeline.ResetTracking(Bridge.Elapsed(frames, i - 1)));

            Assert.False(pipeline.IsCastOpen);
            Assert.False(pipeline.PlayerPresent);
            Assert.Equal(new[] { "player", "cast_start", "cast_fail", "player" }, sent.Events);
            Assert.False(sent.OfType("player").Last().Bool("present"));

            // The pipeline keeps working: the player is found again and the second circle is recognized.
            for (; i < frames.Count; i++)
                pipeline.ProcessFrame(frames[i], Bridge.Elapsed(frames, i));
            pipeline.Finish(Bridge.Elapsed(frames, frames.Count - 1));
            Assert.Equal(SpellBook.Circle, sent.Spells.Last());
            Assert.Equal(4, sent.OfType("player").Count);
            Assert.Equal(sent.OfType("cast_start").Count, sent.OfType("spell").Count + sent.OfType("cast_fail").Count);
        }

        [Fact]
        public void Finish_ResolvesTheOpenCastBeforeThePlayerLeaves()
        {
            List<SensorFrame> frames = SynthCommand.MakeFrames(SpellBook.Circle, Seed, 1);
            var sent = new ListSink();
            var pipeline = new BridgePipeline(new PipelineSettings(), new[] { sent });
            int i = 0;
            while (!pipeline.IsCastOpen)
            {
                pipeline.ProcessFrame(frames[i], Bridge.Elapsed(frames, i));
                i++;
            }

            pipeline.Finish(Bridge.Elapsed(frames, i - 1));

            Assert.Equal(new[] { "player", "cast_start", "cast_fail", "player" }, sent.Events);
            Assert.Equal("lost_tracking", sent.OfType("cast_fail")[0].Raw("reason"));
        }
    }
}
