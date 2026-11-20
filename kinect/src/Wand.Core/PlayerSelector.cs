using System;
using System.Collections.Generic;

namespace Wand.Core
{
    /// <summary>
    /// Settings for <see cref="PlayerSelector"/>. Positions are the SpineShoulder joint in Kinect camera
    /// space (meters): x = sideways from the sensor's center line, z = distance from the sensor.
    /// </summary>
    public sealed class PlayerSelectorOptions
    {
        // ---- The play area: where a new player must stand.

        /// <summary>Closest allowed distance from the sensor for a new player (meters).</summary>
        public float MinZ { get; set; } = 0.8f;

        /// <summary>
        /// Farthest allowed distance for a new player (meters). People farther back are in the background,
        /// not playing (and the Kinect's skeletons get poor beyond about 3.5 m).
        /// </summary>
        public float MaxZ { get; set; } = 3.5f;

        /// <summary>
        /// A new player may stand at most this far to the side of the sensor's center line (meters), so the
        /// play area is 2 m wide. The phantom body in the test room was 1.3-1.5 m to the side.
        /// </summary>
        public float MaxSideways { get; set; } = 1.0f;

        // ---- Is it a real person?

        /// <summary>
        /// The body's torso (SpineShoulder to SpineBase) must be at least this long (meters). This is what
        /// rejects phantom bodies: the Kinect sometimes "sees" a person in furniture or clutter, and those
        /// skeletons are much too small. Measured: real adults 0.52-0.68 m (the test player about 0.55 m),
        /// the test room's phantom 0.25-0.40 m. 0.42 m lets in people from about 1.35 m tall; lower it
        /// for small children.
        /// </summary>
        public float MinTorsoLength { get; set; } = 0.42f;

        /// <summary>A torso longer than this (meters) is a broken skeleton whose joints flew apart.</summary>
        public float MaxTorsoLength { get; set; } = 0.8f;

        /// <summary>
        /// A body must stand in the play area and look like a real person in every frame for this long
        /// (seconds) before it can become the player. Glitches and phantoms that flicker into view for a
        /// few frames never get the wand. 0 = at once.
        /// </summary>
        public double AcquireTime { get; set; } = 0.5;

        /// <summary>
        /// While a body waits for <see cref="AcquireTime"/>, it may be missing from the frames for up to
        /// this long (seconds) without starting over: the faulty Kinect drops bodies for a frame or two.
        /// </summary>
        public double MaxDropout { get; set; } = 0.25;

        // ---- When does the player lose the wand?

        /// <summary>
        /// Once chosen, the player may move this much (meters) beyond <see cref="MaxZ"/> and
        /// <see cref="MaxSideways"/> and still count as being in the play area, so a player standing at
        /// its edge does not lose the wand.
        /// </summary>
        public float LeaveMargin { get; set; } = 0.3f;

        /// <summary>
        /// A player who has been out of the play area (beyond <see cref="LeaveMargin"/>) for longer than this
        /// (seconds) loses the wand, so that someone else can take over. Stepping out briefly keeps it.
        /// </summary>
        public double LeaveTime { get; set; } = 1.5;

        // ---- Ranking: who is the best new player?

        /// <summary>The most comfortable playing distance (meters).</summary>
        public float PreferredZ { get; set; } = 2.0f;

        /// <summary>Weight of |z - PreferredZ| against |x| when ranking candidates.</summary>
        public float DepthWeight { get; set; } = 0.5f;
    }

    /// <summary>
    /// Picks the player who controls the wand.
    /// <list type="bullet">
    /// <item>A body can become the player only when it looks like a real person standing in the play
    ///   area (see <see cref="LooksLikeAPlayer"/>), and has done so in every frame for
    ///   <see cref="PlayerSelectorOptions.AcquireTime"/> (0.5 s). One frame in which it does not look
    ///   like a player starts the wait over; frames in which it is missing for a moment do not.</item>
    /// <item>Of those, the body with the lowest |x| + DepthWeight*|z - PreferredZ| wins: the one closest to
    ///   the sensor's center line at a comfortable distance.</item>
    /// <item>Sticky: once chosen, a player stays chosen for as long as the Kinect keeps tracking their body
    ///   (same TrackingId), even if someone else stands in a better spot, until they leave the play area:
    ///   farther than MaxZ + LeaveMargin from the sensor or more than MaxSideways + LeaveMargin to the side
    ///   for longer than <see cref="PlayerSelectorOptions.LeaveTime"/> (1.5 s). Then someone who stands in
    ///   the play area can become the player; stepping out briefly and back keeps the wand.</item>
    /// </list>
    /// Times are the frames' own times (<see cref="SensorFrame.Time"/>), so the acquisition time is the
    /// same live, in a replay at any speed and offline.
    /// </summary>
    public sealed class PlayerSelector : IPlayerSelector
    {
        private readonly PlayerSelectorOptions _options;
        private bool _hasPlayer;
        private ulong _trackingId;
        private double _outsideSince = double.NaN; // since when the player has been out of the play area (NaN = inside)

        // The bodies that look like a player, by TrackingId: how long they have been waiting.
        private readonly Dictionary<ulong, Candidate> _candidates = new Dictionary<ulong, Candidate>();

        private sealed class Candidate
        {
            public double Since;     // has looked like a player in every frame since then
            public double LastSeen;  // the latest frame it was in
        }

        public PlayerSelector() : this(null) { }

        public PlayerSelector(PlayerSelectorOptions options)
        {
            _options = options ?? new PlayerSelectorOptions();
        }

        public PlayerSelectorOptions Options => _options;

        /// <summary>Call for every frame. Returns the player's body, or null if nobody suitable is tracked.</summary>
        public BodyFrame Select(SensorFrame frame)
        {
            if (frame == null)
                return Remember(null);
            Watch(frame);

            // Sticky: keep the current player while their body is still tracked, unless they have left the
            // play area. Someone who left cannot come straight back either: they are no candidate until they
            // have stood in the play area for AcquireTime again.
            ulong leaving = 0;
            if (_hasPlayer)
            {
                foreach (var body in frame.Bodies)
                {
                    if (body == null || body.TrackingId != _trackingId)
                        continue;
                    if (!HasLeftThePlayArea(body, frame.Time))
                        return body;
                    leaving = body.TrackingId;
                }
            }

            BodyFrame best = null;
            float bestScore = float.MaxValue;
            foreach (var body in frame.Bodies)
            {
                if (body == null || body.TrackingId == leaving || !IsReady(body.TrackingId, frame.Time))
                    continue;

                Vec3 shoulder = body[JointId.SpineShoulder].Position;
                float score = Math.Abs(shoulder.X) + _options.DepthWeight * Math.Abs(shoulder.Z - _options.PreferredZ);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = body;
                }
            }

            return Remember(best);
        }

        /// <summary>
        /// Updates how long each body has looked like a player, without choosing anyone. <see cref="Select"/>
        /// does this itself; call Watch for the frames in which you do not call Select (for example while a
        /// player is briefly missing), so that someone who has been waiting in the play area can take over
        /// at once. Calling it twice for the same frame does no harm.
        /// </summary>
        public void Watch(SensorFrame frame)
        {
            if (frame == null || double.IsNaN(frame.Time) || double.IsInfinity(frame.Time))
                return;
            double now = frame.Time;

            // Forget the bodies that have been missing for too long. (Also all of them if the clock went
            // backwards, e.g. a replay started over.)
            var forget = new List<ulong>();
            foreach (var pair in _candidates)
            {
                double missing = now - pair.Value.LastSeen;
                if (missing > _options.MaxDropout || missing < 0)
                    forget.Add(pair.Key);
            }
            foreach (ulong id in forget)
                _candidates.Remove(id);

            // A body that does not look like a player in this frame starts over; one that does keeps waiting.
            foreach (var body in frame.Bodies)
            {
                if (body == null)
                    continue;
                if (!LooksLikeAPlayer(body))
                    _candidates.Remove(body.TrackingId);
                else if (_candidates.TryGetValue(body.TrackingId, out Candidate waiting))
                    waiting.LastSeen = now;
                else
                    _candidates[body.TrackingId] = new Candidate { Since = now, LastSeen = now };
            }
        }

        /// <summary>
        /// True if the body could be the player in this frame: the SpineShoulder and SpineBase joints are
        /// seen (Tracked or Inferred), the SpineShoulder is in the play area, and the torso between them has
        /// the length of a real person's. (The Kinect's own "Tracked" flags do not help here: the phantom
        /// in the test room had its spine joints Tracked in every frame.)
        /// </summary>
        public bool LooksLikeAPlayer(BodyFrame body)
        {
            JointSample shoulder = body[JointId.SpineShoulder];
            JointSample spineBase = body[JointId.SpineBase];
            if (shoulder.State == TrackingLevel.NotTracked || spineBase.State == TrackingLevel.NotTracked
                || !shoulder.Position.IsFinite || !spineBase.Position.IsFinite)
            {
                return false;
            }

            Vec3 s = shoulder.Position;
            bool inPlayArea = s.Z >= _options.MinZ && s.Z <= _options.MaxZ && Math.Abs(s.X) <= _options.MaxSideways;
            float torso = Vec3.Distance(s, spineBase.Position);
            return inPlayArea && torso >= _options.MinTorsoLength && torso <= _options.MaxTorsoLength;
        }

        /// <summary>
        /// True if the player's SpineShoulder is out of the play area plus <see cref="PlayerSelectorOptions.LeaveMargin"/>:
        /// too far from the sensor or too far to the side. (Coming very close to the sensor does not count:
        /// that is still in front of the screen.)
        /// </summary>
        public bool IsOutOfThePlayArea(BodyFrame body)
        {
            Vec3 s = body[JointId.SpineShoulder].Position;
            if (!s.IsFinite)
                return false; // cannot tell
            return s.Z > _options.MaxZ + _options.LeaveMargin || Math.Abs(s.X) > _options.MaxSideways + _options.LeaveMargin;
        }

        public void Reset()
        {
            _hasPlayer = false;
            _trackingId = 0;
            _outsideSince = double.NaN;
            _candidates.Clear();
        }

        /// <summary>Notes when the player stepped out of the play area; true once they have been out for longer than LeaveTime.</summary>
        private bool HasLeftThePlayArea(BodyFrame player, double now)
        {
            if (!IsOutOfThePlayArea(player))
            {
                _outsideSince = double.NaN; // back inside: the time out starts over
                return false;
            }
            if (double.IsNaN(_outsideSince) || now < _outsideSince) // (or the clock went backwards)
                _outsideSince = now;
            return now - _outsideSince > _options.LeaveTime;
        }

        /// <summary>Has this body looked like a player for long enough (as of the last watched frame)?</summary>
        private bool IsReady(ulong trackingId, double now) =>
            _candidates.TryGetValue(trackingId, out Candidate waiting) && now - waiting.Since >= _options.AcquireTime;

        private BodyFrame Remember(BodyFrame body)
        {
            _hasPlayer = body != null;
            _trackingId = body?.TrackingId ?? 0;
            _outsideSince = double.NaN;
            return body;
        }
    }
}
