using System.Collections.Generic;
using System.Linq;

namespace WandBridge.Tests
{
    /// <summary>
    /// The whole bridge on real Kinect recordings (copies of kinect/recordings/real/*_162804.rec in
    /// src/TestData/real). The test room has a phantom body: the Kinect reports a small "person" in every
    /// frame, about 1.4 m to the side of the sensor. The player complained that the bridge "picks up my
    /// body when there is none": before the PlayerSelector checked for a real person in the play area,
    /// the phantom became the player as soon as the real player had left.
    /// </summary>
    public class RealRecordingTests
    {
        private const string Phantom = "72057594037928007";
        private const string LeavingPlayer = "72057594037928654"; // empty_162804.rec
        private const string Player = "72057594037928816";        // idle_162804.rec

        [Fact]
        public void EmptyRoom_NoPlayerAndNothingElseOnceThePlayerHasLeft()
        {
            // The player is still in front of the sensor when the recording starts, then walks out (last
            // seen at 10.1 s). For the last 4.7 s only the phantom (and for 3 s a body 4 m away) is in view.
            ListSink sent = Bridge.EvalRealRecording("empty_162804.rec");

            Assert.Equal(new[] { "+" + LeavingPlayer, "-" + LeavingPlayer }, sent.PlayerChanges);
            List<Message> players = sent.OfType("player");
            Assert.InRange(players[0].T, 0.5, 0.55);  // after the selector's 0.5 s
            Assert.InRange(players[1].T, 10.5, 10.8); // 0.5 s grace after the player's body is gone

            // Afterwards Unity only gets the status, which says nobody is there.
            List<Message> after = sent.Messages.Where(m => m.T > players[1].T).ToList();
            Assert.NotEmpty(after);
            Assert.All(after, m => Assert.Equal("status", m.Type));
            Assert.All(after, m => Assert.False(m.Bool("player")));
            Assert.DoesNotContain(sent.Messages, m => m.Json.Contains(Phantom));
        }

        [Fact]
        public void PlayerWithThePhantomInView_IsFoundWithinASecondAndKeptToTheEnd()
        {
            // 30 s of the player moving naturally (no spells), the phantom in view all the time.
            ListSink sent = Bridge.EvalRealRecording("idle_162804.rec");

            Assert.Equal(new[] { "+" + Player, "-" + Player }, sent.PlayerChanges);
            List<Message> players = sent.OfType("player");
            Assert.InRange(players[0].T, 0.5, 0.55);
            Assert.InRange(players[1].T, 29.8, 29.95); // at the end of the recording (eval's Finish)

            // A wand message for every frame from then on; the hand is tracked in nearly all of them.
            List<Message> wand = sent.OfType("wand");
            Assert.InRange(wand.Count, 870, 880);
            Assert.True(wand.Count(m => m.Bool("tracked")) > 0.95 * wand.Count);
        }

        [Theory]
        [InlineData("idle_162804.rec", 0)]
        [InlineData("empty_162804.rec", 2)]
        public void ShippedTemplates_NoSpellWhenThePlayerCastsNone(string file, int maxCasts)
        {
            // With the templates the bridge uses by default (built-in + trained on this player's real spells),
            // ordinary movements must not become spells. idle: 30 s of moving naturally, including raising the
            // arm above the head; empty: the player walking out of view (2 cast_start / cast_fail lost_tracking).
            // idle had 3 cast_start / cast_fail before the follow-through rule and 2 before the rest-pose rule:
            // its remaining movements all start with the arm hanging, so they are getting ready and send nothing.
            ListSink sent = Bridge.EvalRealRecording(file, templates: Bridge.ShippedTemplates());

            Assert.Empty(sent.Spells);
            int starts = sent.OfType("cast_start").Count;
            Assert.Equal(starts, sent.OfType("cast_fail").Count); // every cast_start got its cast_fail
            Assert.InRange(starts, 0, maxCasts);
        }
    }
}
