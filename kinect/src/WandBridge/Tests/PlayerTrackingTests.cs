using System.Collections.Generic;
using System.Linq;
using Wand;

namespace WandBridge.Tests
{
    /// <summary>
    /// Who controls the wand when the faulty Kinect drops the player's body for a moment while other
    /// people are in view (review finding: a one-frame drop handed the wand to a bystander for good).
    /// </summary>
    public class PlayerTrackingTests
    {
        private const int Seed = 11;
        private const ulong Bystander1 = 72057594037999999;
        private const ulong Bystander2 = 72057594037999998;

        // Five circles by a player 2 m from the sensor, like "WandBridge synth x.rec circle --repeat 5".
        private static List<SensorFrame> FiveCircles() => SynthCommand.MakeFrames(SpellBook.Circle, Seed, 5);

        private static readonly ulong Player = Bridge.PlayerId(Seed);

        [Fact]
        public void Baseline_FiveCirclesWithABystanderInView()
        {
            List<SensorFrame> frames = FiveCircles();
            Bridge.AddBystander(frames, Bystander1, new Vec3(0.85f, 0f, 1.0f));

            ListSink sent = Bridge.Eval(frames);

            Assert.Equal(Enumerable.Repeat(SpellBook.Circle, 5), sent.Spells);
            Assert.Equal(new[] { "+" + Player, "-" + Player }, sent.PlayerChanges);
        }

        [Fact]
        public void PlayerMissingForOneFrame_BystanderDoesNotTakeOver()
        {
            List<SensorFrame> frames = FiveCircles();
            Bridge.AddBystander(frames, Bystander1, new Vec3(0.85f, 0f, 1.0f));
            Bridge.DropBody(frames, Bridge.FrameAt(frames, 4.0), Player);

            ListSink sent = Bridge.Eval(frames);

            Assert.Equal(Enumerable.Repeat(SpellBook.Circle, 5), sent.Spells);
            Assert.Empty(sent.OfType("cast_fail"));
            Assert.Equal(new[] { "+" + Player, "-" + Player }, sent.PlayerChanges);
        }

        [Fact]
        public void CrowdAndPlayerMissingForOneFrameEveryTwoSeconds_PlayerKeepsTheWand()
        {
            List<SensorFrame> frames = FiveCircles();
            Bridge.AddBystander(frames, Bystander1, new Vec3(0.85f, 0f, 1.0f));
            Bridge.AddBystander(frames, Bystander2, new Vec3(-0.7f, 0f, 0.5f));
            for (double t = 1.0; t < Bridge.Elapsed(frames, frames.Count - 1); t += 2.0)
                Bridge.DropBody(frames, Bridge.FrameAt(frames, t), Player);

            ListSink sent = Bridge.Eval(frames);

            Assert.Equal(Enumerable.Repeat(SpellBook.Circle, 5), sent.Spells);
            Assert.Equal(new[] { "+" + Player, "-" + Player }, sent.PlayerChanges);
            // Each drop is one wand message with tracked:false, not a change of player.
            Assert.Contains(sent.OfType("wand"), m => !m.Bool("tracked"));
        }

        [Fact]
        public void PlayerGoneLongerThanTheGracePeriod_BystanderTakesOverAndKeepsTheWand()
        {
            List<SensorFrame> frames = FiveCircles();
            Bridge.AddBystander(frames, Bystander1, new Vec3(0.85f, 0f, 1.0f));
            int from = Bridge.QuietFrameAfter(frames, 3.0, Player);
            for (int i = from; i < from + 30; i++) // 1 s
                Bridge.DropBody(frames, i, Player);

            ListSink sent = Bridge.Eval(frames);

            // Left after the 0.5 s grace period, then the bystander is the player, also after the
            // original player is back (the selection is sticky).
            Assert.Equal(new[] { "+" + Player, "-" + Player, "+" + Bystander1, "-" + Bystander1 }, sent.PlayerChanges);
            List<Message> changes = sent.OfType("player");
            Assert.InRange(changes[1].T - Bridge.Elapsed(frames, from - 1), 0.5, 0.6);
            Assert.Equal(changes[1].T, changes[2].T);
            Assert.True(sent.Spells.Count < 5);
        }

        [Fact]
        public void PlayerWalksOutOfThePlayArea_BystanderTakesOverAfterOneAndAHalfSeconds()
        {
            // The player (2 m from the sensor) walks back to 4.2 m for 3 s, beyond MaxZ + LeaveMargin (3.8 m),
            // while a bystander stands in the play area. Then the player comes back.
            List<SensorFrame> frames = FiveCircles();
            Bridge.AddBystander(frames, Bystander1, new Vec3(0.85f, 0f, 1.0f));
            int from = Bridge.QuietFrameAfter(frames, 3.0, Player);
            Bridge.MoveBody(frames, from, from + 90, Player, new Vec3(0f, 0f, 2.2f));

            ListSink sent = Bridge.Eval(frames);

            Assert.Equal(new[] { "+" + Player, "-" + Player, "+" + Bystander1, "-" + Bystander1 }, sent.PlayerChanges);
            List<Message> changes = sent.OfType("player");
            Assert.InRange(changes[1].T - Bridge.Elapsed(frames, from), 1.5, 1.6);
            Assert.Equal(changes[1].T, changes[2].T);
        }

        [Fact]
        public void PlayerStepsOutOfThePlayAreaBriefly_KeepsTheWand()
        {
            // 1 s to the side (1.5 m from the sensor's center line), twice, with a bystander in view.
            List<SensorFrame> frames = FiveCircles();
            Bridge.AddBystander(frames, Bystander1, new Vec3(0.85f, 0f, 1.0f));
            foreach (double t in new[] { 3.0, 9.0 })
            {
                int from = Bridge.QuietFrameAfter(frames, t, Player);
                Bridge.MoveBody(frames, from, from + 30, Player, new Vec3(-1.5f, 0f, 0f));
            }

            ListSink sent = Bridge.Eval(frames);

            Assert.Equal(new[] { "+" + Player, "-" + Player }, sent.PlayerChanges);
            Assert.Equal(Enumerable.Repeat(SpellBook.Circle, 5), sent.Spells);
        }

        [Fact]
        public void PlayerAloneAndMissingForOneFrameEveryHalfSecond_KeepsThePlayer()
        {
            List<SensorFrame> frames = FiveCircles();
            for (double t = 0.5; t < Bridge.Elapsed(frames, frames.Count - 1); t += 0.5)
                Bridge.DropBody(frames, Bridge.FrameAt(frames, t), Player);

            ListSink sent = Bridge.Eval(frames);

            Assert.Equal(Enumerable.Repeat(SpellBook.Circle, 5), sent.Spells);
            Assert.Equal(new[] { "+" + Player, "-" + Player }, sent.PlayerChanges);
        }

        [Fact]
        public void SkeletonCollapsedToTheSensor_IsIgnoredLikeAMissingBody()
        {
            // A Kinect glitch: for 3 frames every joint of the player is "Tracked" at (0,0,0).
            List<SensorFrame> frames = FiveCircles();
            int from = Bridge.QuietFrameAfter(frames, 8.0, Player);
            for (int i = from; i < from + 3; i++)
            {
                Bridge.DropBody(frames, i, Player);
                var collapsed = new BodyFrame { TrackingId = Player };
                for (int j = 0; j < BodyFrame.JointCount; j++)
                    collapsed.Joints[j] = new JointSample(Vec3.Zero, TrackingLevel.Tracked);
                frames[i].Bodies.Add(collapsed);
            }

            ListSink sent = Bridge.Eval(frames);

            Assert.Equal(Enumerable.Repeat(SpellBook.Circle, 5), sent.Spells);
            Assert.Equal(new[] { "+" + Player, "-" + Player }, sent.PlayerChanges);
            // The wand never jumps to the glitch position: those frames are sent as tracked:false.
            List<Message> tracked = sent.OfType("wand").Where(m => m.Bool("tracked")).ToList();
            for (int i = 1; i < tracked.Count; i++)
                Assert.True(Vec3.Distance(tracked[i - 1].Vector("pos"), tracked[i].Vector("pos")) < 0.15f, "wand jumped at " + tracked[i]);
            Assert.Equal(3, sent.OfType("wand").Count(m => !m.Bool("tracked")));
        }

        [Fact]
        public void PlayerFrames_CountsTheFramesWithThePlayersBody()
        {
            List<SensorFrame> frames = FiveCircles();
            Bridge.DropBody(frames, Bridge.FrameAt(frames, 4.0), Player);
            var pipeline = new BridgePipeline(new PipelineSettings(), null);
            int appeared = -1;
            for (int i = 0; i < frames.Count; i++)
            {
                pipeline.ProcessFrame(frames[i], Bridge.Elapsed(frames, i));
                if (appeared < 0 && pipeline.PlayerPresent)
                    appeared = i;
            }
            // The player is chosen after standing in view for 0.5 s (PlayerSelectorOptions.AcquireTime);
            // from then on every frame counts except the one with the dropped body.
            Assert.InRange(Bridge.Elapsed(frames, appeared), 0.5, 0.55);
            Assert.Equal(frames.Count - appeared - 1, pipeline.PlayerFrames);

            // Nobody in view: what "record" warns about.
            var nobody = new BridgePipeline(new PipelineSettings(), null);
            nobody.ProcessFrame(new SensorFrame { Time = 1.0, SensorAvailable = true }, 0.0);
            Assert.Equal(0, nobody.PlayerFrames);
        }
    }
}
