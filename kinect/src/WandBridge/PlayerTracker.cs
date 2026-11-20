using Wand;
using Wand.Core;

namespace WandBridge
{
    /// <summary>
    /// Decides, frame by frame, whose body controls the wand.
    /// <list type="bullet">
    /// <item>The current player keeps control while their body is tracked (same TrackingId), unless they
    ///   have been out of the play area for longer than 1.5 s (the <see cref="PlayerSelector"/> decides that,
    ///   see <see cref="PlayerSelectorOptions.LeaveTime"/>).</item>
    /// <item>If their body vanishes, they still keep control for a grace period (the faulty Kinect drops
    ///   bodies for a frame or two). Nobody else can take over during it.</item>
    /// <item>Only after that does the <see cref="PlayerSelector"/> pick a new player, or nobody. It only
    ///   picks a body that has stood in the play area with the size of a real person for 0.5 s, so
    ///   phantom bodies (the Kinect "seeing" a person in furniture) never get the wand.</item>
    /// </list>
    /// The grace period must come before the selector: the selector is sticky, so if it were asked
    /// during a one-frame drop it would pick a bystander and keep them even after the player's body
    /// comes back. The selector still watches every frame (<see cref="PlayerSelector.Watch"/>), so a
    /// person who has been waiting in the play area can take over as soon as the grace period is over.
    /// <para>
    /// Bodies that cannot be real are ignored, as if they were not in the frame: a SpineShoulder that is
    /// not a finite position or nearer than 0.5 m, where the Kinect cannot see (for example a glitch
    /// frame with every joint at 0,0,0).
    /// </para>
    /// <para>
    /// Times are the caller's clock in seconds (bridge time live, simulated time offline).
    /// </para>
    /// </summary>
    internal sealed class PlayerTracker
    {
        /// <summary>The Kinect sees nothing nearer than this (meters); a SpineShoulder there is a glitch.</summary>
        public const float MinPlausibleZ = 0.5f;

        private readonly PlayerSelector _selector = new PlayerSelector();
        private readonly double _grace;
        private double _seenAt;

        /// <param name="grace">How long (seconds) a player whose body vanished keeps control.</param>
        public PlayerTracker(double grace)
        {
            _grace = grace;
        }

        /// <summary>True while someone is the player, also while their body is missing during the grace period.</summary>
        public bool HasPlayer { get; private set; }

        /// <summary>The player's TrackingId (only meaningful while <see cref="HasPlayer"/>).</summary>
        public ulong PlayerId { get; private set; }

        /// <summary>
        /// The player's body in this frame. Null when there is no player, or when the player's body is
        /// missing and the grace period is still running (then <see cref="HasPlayer"/> stays true).
        /// When someone new becomes the player, <see cref="PlayerId"/> changes.
        /// </summary>
        public BodyFrame Update(SensorFrame frame, double now)
        {
            SensorFrame candidates = WithoutImpossibleBodies(frame);
            _selector.Watch(candidates); // how long has each body looked like a real player?

            if (HasPlayer && !Contains(candidates, PlayerId) && now - _seenAt <= _grace)
                return null; // missing only briefly: keep the player and do not look for someone else yet

            // The selector keeps the player while their body is tracked and they stay in the play area. If
            // there is no player, the player has been gone longer than the grace period or has left the play
            // area, it picks someone else, or nobody.
            BodyFrame chosen = _selector.Select(candidates);
            HasPlayer = chosen != null;
            PlayerId = chosen?.TrackingId ?? 0;
            _seenAt = now;
            return chosen;
        }

        /// <summary>Forget the player (for example after a sensor stall).</summary>
        public void Reset()
        {
            _selector.Reset();
            HasPlayer = false;
            PlayerId = 0;
        }

        private static bool Contains(SensorFrame frame, ulong trackingId)
        {
            foreach (BodyFrame body in frame.Bodies)
            {
                if (body.TrackingId == trackingId)
                    return true;
            }
            return false;
        }

        /// <summary>The frame itself if all its bodies are possible, else a copy without the impossible ones.</summary>
        private static SensorFrame WithoutImpossibleBodies(SensorFrame frame)
        {
            bool allPossible = true;
            foreach (BodyFrame body in frame.Bodies)
                allPossible &= IsPossible(body);
            if (allPossible)
                return frame;

            // A copy, because frames are shared (with the recorder, and between passes of a looped replay).
            var copy = new SensorFrame { Time = frame.Time, SensorAvailable = frame.SensorAvailable };
            foreach (BodyFrame body in frame.Bodies)
            {
                if (IsPossible(body))
                    copy.Bodies.Add(body);
            }
            return copy;
        }

        private static bool IsPossible(BodyFrame body)
        {
            if (body == null)
                return false;
            Vec3 shoulder = body[JointId.SpineShoulder].Position;
            return shoulder.IsFinite && shoulder.Z >= MinPlausibleZ;
        }
    }
}
