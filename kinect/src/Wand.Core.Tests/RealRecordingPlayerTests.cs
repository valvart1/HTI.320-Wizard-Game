using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Wand.Core.Tests
{
    /// <summary>
    /// The PlayerSelector on real Kinect recordings (copies of kinect/recordings/real/*_162804.rec in
    /// src/TestData/real). The test room has a phantom: the Kinect reports a small "person" in every frame,
    /// about 1.4 m to the side, 2.7 m away and 0.7 m above the real player's shoulders, with a torso of
    /// 0.25-0.40 m (the real player's: 0.52-0.68 m). It must never get the wand.
    /// </summary>
    public class RealRecordingPlayerTests
    {
        private const ulong Phantom = 72057594037928007;       // the small phantom, in every frame of both files
        private const ulong FarAway = 72057594037928790;       // empty: a body 4 m away and 1.1 m to the side for 3 s
        private const ulong LeavingPlayer = 72057594037928654; // empty: the player, walking out
        private const ulong Player = 72057594037928816;        // idle: the player

        internal static List<SensorFrame> Load(string name)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "TestData", "real", name);
            using (var reader = new RecordingReader(path))
                return reader.ReadFrames().ToList();
        }

        /// <summary>The TrackingId the selector chooses in each frame (0 = nobody).</summary>
        private static List<ulong> Choices(PlayerSelector selector, List<SensorFrame> frames) =>
            frames.Select(f => selector.Select(f)?.TrackingId ?? 0UL).ToList();

        [Fact]
        public void EmptyRoom_OnlyThePlayerWhoIsLeaving_ThenNobody()
        {
            // empty_162804.rec: the player is still in front of the sensor when the recording starts, stands
            // still for 5 s, then walks out to the back left (last seen at 10.1 s). The phantom is there all
            // 15 s, and another body appears 4 m away for 3 s.
            List<SensorFrame> frames = Load("empty_162804.rec");
            List<ulong> chosen = Choices(new PlayerSelector(), frames);

            Assert.DoesNotContain(Phantom, chosen);
            Assert.DoesNotContain(FarAway, chosen);

            int first = chosen.FindIndex(id => id != 0);
            Assert.InRange(frames[first].Time - frames[0].Time, 0.5, 0.55);
            int lastSeen = frames.FindLastIndex(f => f.Bodies.Any(b => b.TrackingId == LeavingPlayer));
            for (int i = first; i < frames.Count; i++)
                Assert.Equal(i <= lastSeen ? LeavingPlayer : 0UL, chosen[i]);
            Assert.True(frames[frames.Count - 1].Time - frames[lastSeen].Time > 4.5, "the room is empty for the last 4.7 s");
        }

        [Fact]
        public void PlayerWithThePhantomInView_IsFoundAfterHalfASecondAndKept()
        {
            List<SensorFrame> frames = Load("idle_162804.rec");
            Assert.All(frames, f => Assert.Contains(f.Bodies, b => b.TrackingId == Phantom));
            List<ulong> chosen = Choices(new PlayerSelector(), frames);

            int first = chosen.FindIndex(id => id != 0);
            Assert.InRange(frames[first].Time - frames[0].Time, 0.5, 0.55);
            Assert.All(chosen.Skip(first), id => Assert.Equal(Player, id));
        }

        [Fact]
        public void ThePhantomsSizeAlone_KeepsItOut()
        {
            // Even with a play area as big as the room, the phantom never looks like a person for 0.5 s:
            // its torso is far too short. (The play area keeps it out as well: it is 1.3-1.5 m to the side.)
            var wideOpen = new PlayerSelectorOptions { MaxSideways = 10f, MaxZ = 10f };
            foreach (string file in new[] { "empty_162804.rec", "idle_162804.rec" })
            {
                List<SensorFrame> phantomOnly = Load(file).Select(f => Only(f, Phantom)).ToList();
                Assert.All(Choices(new PlayerSelector(wideOpen), phantomOnly), id => Assert.Equal(0UL, id));
                Assert.All(phantomOnly, f => Assert.False(new PlayerSelector().LooksLikeAPlayer(f.Bodies[0])));
            }
        }

        [Fact]
        public void TheRealPlayer_LooksLikeAPlayerInEveryFrame()
        {
            var selector = new PlayerSelector();
            foreach (SensorFrame frame in Load("idle_162804.rec"))
                Assert.True(selector.LooksLikeAPlayer(frame.Bodies.Single(b => b.TrackingId == Player)), "frame at " + frame.Time);
        }

        private static SensorFrame Only(SensorFrame frame, ulong trackingId)
        {
            var copy = new SensorFrame { Time = frame.Time, SensorAvailable = frame.SensorAvailable };
            copy.Bodies.AddRange(frame.Bodies.Where(b => b.TrackingId == trackingId));
            return copy;
        }
    }
}
