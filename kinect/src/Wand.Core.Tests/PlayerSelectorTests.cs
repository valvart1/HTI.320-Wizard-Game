using static Wand.Core.Tests.TestBodies;

namespace Wand.Core.Tests
{
    public class PlayerSelectorTests
    {
        private const double Dt = 1.0 / 30.0;

        /// <summary>For the tests about who is chosen: no waiting time before someone can become the player.</summary>
        private static PlayerSelector Instant() => new PlayerSelector(new PlayerSelectorOptions { AcquireTime = 0 });

        [Fact]
        public void ReturnsNullWhenNobodyIsTracked()
        {
            var selector = new PlayerSelector();
            Assert.Null(selector.Select(Frame(0.0)));
            Assert.Null(selector.Select(null));
        }

        [Fact]
        public void PicksTheBodyClosestToTheCenterLineAtAComfortableDistance()
        {
            var selector = Instant();
            var offToTheSide = Person(1, new Vec3(0.8f, 0.3f, 2.0f));   // score 0.8
            var centeredButFar = Person(2, new Vec3(0.1f, 0.3f, 3.0f)); // score 0.1 + 0.5*1.0 = 0.6
            var centeredClose = Person(3, new Vec3(-0.1f, 0.3f, 1.0f)); // score 0.1 + 0.5*1.0 = 0.6, listed later

            Assert.Same(centeredButFar, selector.Select(Frame(0.0, offToTheSide, centeredButFar, centeredClose)));

            selector.Reset();
            var best = Person(4, new Vec3(-0.2f, 0.3f, 2.1f));          // score 0.25
            Assert.Same(best, selector.Select(Frame(0.0, offToTheSide, centeredButFar, best)));
        }

        [Fact]
        public void IgnoresBodiesOutsideThePlayArea()
        {
            // The play area: 0.8-3.5 m from the sensor, at most 1 m to the side.
            var selector = Instant();
            var tooClose = Person(1, new Vec3(0f, 0.3f, 0.5f));
            var tooFar = Person(2, new Vec3(0f, 0.3f, 3.8f));
            var tooFarToTheSide = Person(3, new Vec3(-1.2f, 0.3f, 2.0f));
            Assert.Null(selector.Select(Frame(0.0, tooClose, tooFar, tooFarToTheSide)));

            var atTheEdge = Person(4, new Vec3(1.0f, 0.3f, 3.5f));
            Assert.Same(atTheEdge, selector.Select(Frame(0.1, tooClose, tooFar, tooFarToTheSide, atTheEdge)));
        }

        [Fact]
        public void IgnoresBodiesWithoutATrackedSpineShoulderOrSpineBase()
        {
            var selector = Instant();
            var noShoulder = Person(1, new Vec3(0f, 0.3f, 2.0f), TrackingLevel.NotTracked);
            var noSpineBase = WithShoulder(2, new Vec3(0f, 0.3f, 2.0f));
            Assert.Null(selector.Select(Frame(0.0, noShoulder, noSpineBase)));

            // Inferred is still good enough to pick a player.
            var inferred = Person(3, new Vec3(0.5f, 0.3f, 2.0f), TrackingLevel.Inferred);
            Assert.Same(inferred, selector.Select(Frame(0.1, noShoulder, noSpineBase, inferred)));
        }

        [Fact]
        public void KeepsTheCurrentPlayerWhileTheyAreTracked()
        {
            var selector = Instant();
            var alice = Person(10, new Vec3(0.1f, 0.3f, 2.0f));
            var bob = Person(20, new Vec3(0.6f, 0.3f, 2.0f));
            Assert.Same(alice, selector.Select(Frame(0.0, alice, bob)));

            // Bob walks to the perfect spot and Alice drifts to the edge (even briefly out of the play area): still Alice.
            var alice2 = Person(10, new Vec3(1.2f, 0.3f, 4.3f));
            var bob2 = Person(20, new Vec3(0.0f, 0.3f, 2.0f));
            Assert.Same(alice2, selector.Select(Frame(0.1, bob2, alice2)));

            // Alice leaves: Bob takes over.
            var bob3 = Person(20, new Vec3(0.0f, 0.3f, 2.0f));
            Assert.Same(bob3, selector.Select(Frame(0.2, bob3)));

            // Alice comes back to the better spot: Bob keeps the wand.
            var alice4 = Person(10, new Vec3(0.0f, 0.3f, 2.0f));
            var bob4 = Person(20, new Vec3(0.3f, 0.3f, 2.0f));
            Assert.Same(bob4, selector.Select(Frame(0.3, alice4, bob4)));
        }

        // ------------------------------------------------------------------ leaving the play area

        [Fact]
        public void PlayerOutOfThePlayAreaForMoreThanLeaveTime_LosesTheWand_SomeoneElseTakesOver()
        {
            // The play area for keeping the wand: up to MaxZ + LeaveMargin = 3.8 m from the sensor and
            // MaxSideways + LeaveMargin = 1.3 m to the side.
            var selector = Instant();
            var alice = Person(10, new Vec3(0.0f, 0.3f, 2.0f));
            var bob = Person(20, new Vec3(0.6f, 0.3f, 2.2f));
            Assert.Same(alice, selector.Select(Frame(0.0, alice, bob)));

            // Alice walks back to 4 m at t = 1 s: she keeps the wand for 1.5 s, then Bob gets it.
            var aliceAway = Person(10, new Vec3(0.0f, 0.3f, 4.0f));
            for (int i = 0; i <= 45; i++)                       // 1.0 .. 2.5 s
                Assert.Same(aliceAway, selector.Select(Frame(1.0 + i * Dt, aliceAway, bob)));
            Assert.Same(bob, selector.Select(Frame(2.5 + Dt, aliceAway, bob)));

            // Bob keeps it when Alice comes back (sticky as always).
            var aliceBack = Person(10, new Vec3(0.0f, 0.3f, 2.0f));
            for (int i = 0; i < 60; i++)
                Assert.Same(bob, selector.Select(Frame(3.0 + i * Dt, aliceBack, bob)));
        }

        [Fact]
        public void LeavingToTheSide_CountsToo()
        {
            var selector = Instant();
            var alice = Person(10, new Vec3(0.0f, 0.3f, 2.0f));
            var bob = Person(20, new Vec3(0.6f, 0.3f, 2.2f));
            selector.Select(Frame(0.0, alice, bob));

            var aliceAside = Person(10, new Vec3(-1.5f, 0.3f, 2.0f));
            for (int i = 0; i <= 45; i++)
                Assert.Same(aliceAside, selector.Select(Frame(1.0 + i * Dt, aliceAside, bob)));
            Assert.Same(bob, selector.Select(Frame(2.5 + Dt, aliceAside, bob)));
        }

        [Fact]
        public void SteppingOutBrieflyAndBack_KeepsTheWand()
        {
            var selector = Instant();
            var alice = Person(10, new Vec3(0.0f, 0.3f, 2.0f));
            var aliceAway = Person(10, new Vec3(1.4f, 0.3f, 2.0f));
            var bob = Person(20, new Vec3(0.6f, 0.3f, 2.2f));
            selector.Select(Frame(0.0, alice, bob));

            // Out for 1.2 s, back for a moment, out for 1.2 s again: the time out starts over each time.
            double t = 0.0;
            for (int round = 0; round < 3; round++)
            {
                for (int i = 0; i < 36; i++, t += Dt)
                    Assert.Same(aliceAway, selector.Select(Frame(t, aliceAway, bob)));
                for (int i = 0; i < 3; i++, t += Dt)
                    Assert.Same(alice, selector.Select(Frame(t, alice, bob)));
            }
        }

        [Fact]
        public void PlayerJustBeyondTheEdge_WithinTheMargin_KeepsTheWand()
        {
            var selector = Instant();
            var alice = Person(10, new Vec3(0.0f, 0.3f, 2.0f));
            var bob = Person(20, new Vec3(0.6f, 0.3f, 2.2f));
            selector.Select(Frame(0.0, alice, bob));

            var aliceFar = Person(10, new Vec3(1.25f, 0.3f, 3.75f));   // beyond MaxZ and MaxSideways, inside the margin
            var aliceClose = Person(10, new Vec3(0.0f, 0.3f, 0.6f));   // nearer than MinZ: still in front of the screen
            for (int i = 0; i < 300; i++)
                Assert.Same(aliceFar, selector.Select(Frame(1.0 + i * Dt, aliceFar, bob)));
            for (int i = 0; i < 300; i++)
                Assert.Same(aliceClose, selector.Select(Frame(11.0 + i * Dt, aliceClose, bob)));

            Assert.False(selector.IsOutOfThePlayArea(aliceFar));
            Assert.True(selector.IsOutOfThePlayArea(Person(10, new Vec3(0.0f, 0.3f, 3.85f))));
            Assert.True(selector.IsOutOfThePlayArea(Person(10, new Vec3(-1.35f, 0.3f, 2.0f))));
        }

        [Fact]
        public void PlayerWhoLeftAlone_IsNobody_UntilTheyStandInThePlayAreaAgain()
        {
            var selector = new PlayerSelector(); // with the usual 0.5 s before someone becomes the player
            var alice = Person(10, new Vec3(0.0f, 0.3f, 2.0f));
            BodyFrame chosen = null;
            double t = 0.0;
            for (; chosen == null; t += Dt)
                chosen = selector.Select(Frame(t, alice));

            // She walks out (4.2 m from the sensor): still the player for 1.5 s, then nobody.
            var aliceAway = Person(10, new Vec3(0.0f, 0.3f, 4.2f));
            double leftAt = t;
            for (; t < leftAt + 1.45; t += Dt)
                Assert.Same(aliceAway, selector.Select(Frame(t, aliceAway)));
            for (; t < leftAt + 1.55; t += Dt)
                selector.Select(Frame(t, aliceAway));
            for (int i = 0; i < 60; i++, t += Dt)
                Assert.Null(selector.Select(Frame(t, aliceAway)));

            // Back in the play area, she gets the wand again after 0.5 s, like anyone new.
            double backAt = t;
            chosen = null;
            for (; chosen == null && t < backAt + 1.0; t += Dt)
                chosen = selector.Select(Frame(t, alice));
            Assert.Same(alice, chosen);
            Assert.InRange(t - Dt - backAt, 0.49, 0.55);
        }

        [Fact]
        public void ResetForgetsTheCurrentPlayer()
        {
            var selector = Instant();
            var alice = Person(10, new Vec3(0.1f, 0.3f, 2.0f));
            var bob = Person(20, new Vec3(0.6f, 0.3f, 2.0f));
            selector.Select(Frame(0.0, alice, bob));

            var alice2 = Person(10, new Vec3(0.9f, 0.3f, 2.0f));
            selector.Reset();
            Assert.Same(bob, selector.Select(Frame(0.1, alice2, bob)));
        }

        [Fact]
        public void UsesCustomOptions()
        {
            var selector = new PlayerSelector(new PlayerSelectorOptions { MinZ = 2.5f, MaxZ = 3.5f, PreferredZ = 3.0f, AcquireTime = 0 });
            var near = Person(1, new Vec3(0f, 0.3f, 2.0f));
            var far = Person(2, new Vec3(0.4f, 0.3f, 3.0f));
            Assert.Same(far, selector.Select(Frame(0.0, near, far)));
        }

        // ------------------------------------------------------------------ phantom bodies

        [Fact]
        public void ANewPlayerMustLookRealForHalfASecond()
        {
            var selector = new PlayerSelector();
            var alice = Person(10, new Vec3(0.1f, 0.3f, 2.0f));
            for (int i = 0; i < 15; i++)
                Assert.Null(selector.Select(Frame(10.0 + i * Dt, alice)));
            Assert.Same(alice, selector.Select(Frame(10.0 + 15 * Dt, alice))); // 0.5 s
        }

        [Fact]
        public void BodiesMuchSmallerThanAPerson_NeverBecomeThePlayer()
        {
            // The phantom in the test room: a skeleton with a 0.33 m torso (the real player's was 0.55 m).
            // Here it even stands in the middle of the play area.
            var selector = new PlayerSelector();
            var phantom = Person(7, new Vec3(0.1f, 0.3f, 2.0f), torso: 0.33f);
            for (int i = 0; i < 300; i++)
                Assert.Null(selector.Select(Frame(i * Dt, phantom)));

            // A real person who steps in next to it gets the wand after half a second.
            var alice = Person(10, new Vec3(0.3f, 0.3f, 2.2f));
            BodyFrame chosen = null;
            for (int i = 300; chosen == null && i < 330; i++)
                chosen = selector.Select(Frame(i * Dt, phantom, alice));
            Assert.Same(alice, chosen);
        }

        [Fact]
        public void BrokenSkeletonWithATorsoMuchTooLong_IsNotAPlayer()
        {
            var selector = Instant();
            Assert.Null(selector.Select(Frame(0.0, Person(1, new Vec3(0f, 0.3f, 2.0f), torso: 1.2f))));
            Assert.True(selector.LooksLikeAPlayer(Person(2, new Vec3(0f, 0.3f, 2.0f), torso: 0.45f)));
            Assert.False(selector.LooksLikeAPlayer(Person(3, new Vec3(0f, 0.3f, 2.0f), torso: 0.40f)));
        }

        [Fact]
        public void OneFrameThatLooksWrong_StartsTheWaitOver()
        {
            var selector = new PlayerSelector();
            var alice = Person(10, new Vec3(0.1f, 0.3f, 2.0f));
            var aliceGlitch = Person(10, new Vec3(0.1f, 0.3f, 2.0f), torso: 0.2f); // a garbled skeleton
            for (int i = 0; i < 10; i++)
                Assert.Null(selector.Select(Frame(i * Dt, alice)));
            Assert.Null(selector.Select(Frame(10 * Dt, aliceGlitch)));

            // Waiting again from frame 11: not at frame 25 (0.47 s), but at frame 26 (0.5 s).
            for (int i = 11; i < 26; i++)
                Assert.Null(selector.Select(Frame(i * Dt, alice)));
            Assert.Same(alice, selector.Select(Frame(26 * Dt, alice)));
        }

        [Fact]
        public void ABodyMissingForAFrameOrTwo_KeepsWaiting_ButNotForLonger()
        {
            var selector = new PlayerSelector();
            var alice = Person(10, new Vec3(0.1f, 0.3f, 2.0f));

            // Missing in frames 5 and 6 (the faulty Kinect drops bodies): still the player at 0.5 s.
            for (int i = 0; i < 15; i++)
                Assert.Null(selector.Select(i == 5 || i == 6 ? Frame(i * Dt) : Frame(i * Dt, alice)));
            Assert.Same(alice, selector.Select(Frame(15 * Dt, alice)));

            // Bob is missing for 0.4 s while he waits: he starts over.
            selector.Reset();
            var bob = Person(20, new Vec3(0.1f, 0.3f, 2.0f));
            for (int i = 0; i < 10; i++)
                selector.Select(Frame(i * Dt, bob));
            for (int i = 22; i < 37; i++)                            // back after 0.4 s away
                Assert.Null(selector.Select(Frame(i * Dt, bob)));
            Assert.Same(bob, selector.Select(Frame(37 * Dt, bob))); // 0.5 s after he came back
        }

        [Fact]
        public void WatchedFrames_CountForTheWait()
        {
            // PlayerTracker only lets the selector Watch while someone else is playing. Bob, who has been
            // standing in the play area all along, can take over at once when the selector is asked.
            var selector = new PlayerSelector();
            var bob = Person(20, new Vec3(0.4f, 0.3f, 2.0f));
            for (int i = 0; i < 30; i++)
                selector.Watch(Frame(i * Dt, bob));
            Assert.Same(bob, selector.Select(Frame(30 * Dt, bob)));

            // Watching the same frame twice does not change anything.
            selector.Reset();
            for (int i = 0; i < 15; i++)
            {
                selector.Watch(Frame(i * Dt, bob));
                selector.Watch(Frame(i * Dt, bob));
            }
            Assert.Same(bob, selector.Select(Frame(15 * Dt, bob)));
        }

        [Fact]
        public void ClockGoingBackwards_StartsTheWaitOver()
        {
            // E.g. a replay that starts over.
            var selector = new PlayerSelector();
            var alice = Person(10, new Vec3(0.1f, 0.3f, 2.0f));
            for (int i = 0; i < 10; i++)
                selector.Select(Frame(10.0 + i * Dt, alice));
            for (int i = 0; i < 15; i++)
                Assert.Null(selector.Select(Frame(5.0 + i * Dt, alice)));
            Assert.Same(alice, selector.Select(Frame(5.0 + 15 * Dt, alice)));
        }

        [Fact]
        public void ResetForgetsTheWaitingBodies()
        {
            var selector = new PlayerSelector();
            var alice = Person(10, new Vec3(0.1f, 0.3f, 2.0f));
            for (int i = 0; i < 14; i++)
                selector.Select(Frame(i * Dt, alice));
            selector.Reset();
            Assert.Null(selector.Select(Frame(15 * Dt, alice)));
        }
    }
}
