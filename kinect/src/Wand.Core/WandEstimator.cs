using System;
using Wand.Core.IrTip;

namespace Wand.Core
{
    /// <summary>
    /// Turns the selected player's arm joints into a smoothed wand pose in game space.
    /// <para>
    /// Pointing direction: the Kinect cannot see a thin stick, so we infer it from the arm.
    /// The base is the forearm line elbow -> hand: those two joints are the most stable ones on
    /// the arm and a wand held in a fist mostly continues that line. Its weakness is that it
    /// ignores wrist bending. The hand-tip joint would show the bend, but it jumps around when the
    /// fingers are wrapped around a stick, so it only nudges the forearm direction
    /// (<see cref="WandEstimatorOptions.HandTipWeight"/>; at most ~13 degrees with the default 0.3)
    /// and only when the wrist and hand tip are both fully Tracked and the wrist -> hand-tip line
    /// roughly agrees with the forearm (within 60 degrees). If the elbow is lost we fall back to
    /// wrist -> hand, and if that is unusable too we keep the previous direction.
    /// </para>
    /// <para>
    /// Tip = hand + direction * WandLength, converted to game space (PROTOCOL.md), then the tip
    /// and the direction are smoothed with One Euro filters. Speed is the filtered tip's movement
    /// per second, lightly smoothed. The filters restart (speed 0) when the player changes or
    /// after a gap longer than ResetGap, so a stalled sensor never produces a speed spike.
    /// </para>
    /// <para>
    /// Glitch guard: Kinect hand joints sometimes snap 20-50 cm away for a frame or longer (often in
    /// depth, when the arm points at the sensor). The smoothing would turn such a snap into a smooth,
    /// fast stab, which looks exactly like a thrust. So a sudden raw jump (in one frame at least
    /// GlitchMinJump, at least GlitchMinSpeed and GlitchSpeedRatio times faster than the step before;
    /// a hand cannot start that abruptly) is held back for one frame, and the wand is reported as not
    /// tracked meanwhile. The next frame decides:
    /// back near where the tip was: a one-frame glitch, dropped (never shown);
    /// still where it jumped to: the joint snapped away and stays there, so the filters restart there
    /// instead of smoothing the snap into a fast stroke (the gesture Segmenter recognizes such a clean
    /// jump as a glitch);
    /// moved on: a real, very fast start, fed to the filters one frame late.
    /// </para>
    /// <para>
    /// The real wand (--ir-tip): when the Kinect's infrared camera sees the tape at the wand's tip
    /// (<see cref="IrTipDetector"/>), the direction hand -> tape takes over from the skeleton direction above. The
    /// tape is seen in about half of the frames, so how it takes over and hands back matters more than anything else:
    /// every turn of the direction moves the published tip, and a quick one looks like a stroke to the recognizer.
    /// So the direction only ever turns on its own slowly, and keeps the tape's direction through dropouts:
    /// <list type="bullet">
    /// <item>The tape appears (or comes back after a dropout): within <see cref="WandEstimatorOptions.IrTipSnapAngle"/>
    /// of the direction in use it is taken at once; farther away, the direction turns toward it at most
    /// <see cref="WandEstimatorOptions.IrTipTurnRate"/> (Turning) until it reaches it.</item>
    /// <item>From then on, while the tape stays seen, the direction is the tape's (Following), so wrist flicks show.
    /// A change faster than <see cref="WandEstimatorOptions.IrTipFollowRate"/> relative to the arm is no wrist (the hand
    /// joint jumped, or another spot was taken for the tape): back to Turning.</item>
    /// <item>The tape is lost: its last direction relative to the arm is kept for
    /// <see cref="WandEstimatorOptions.IrTipHoldTime"/> (Holding), then the direction turns back to the skeleton
    /// direction at <see cref="WandEstimatorOptions.IrTipFadeRate"/> (Fading).</item>
    /// <item>"Relative to the arm": whenever the skeleton direction turns, the tape direction is turned with it by the
    /// same rotation (the smallest one between the two skeleton directions), so the wand moves with the arm.</item>
    /// <item>Turning and Fading only make progress while the hand joint is quiet
    /// (<see cref="WandEstimatorOptions.IrTipQuietSpeed"/>): a turn during a stroke would bend it into another shape
    /// (in tests on real recordings it turned a slow idle movement into a thrust). Within one turn step of the tape (or
    /// within IrTipSnapAngle of a tape seen again) the direction takes it at once, moving or not.</item>
    /// <item>A tape more than <see cref="WandEstimatorOptions.IrTipMaxAngle"/> from the skeleton direction is ignored (a
    /// reflection behind or beside the hand).</item>
    /// <item>Which of the two possible tips: the image fixes the tape's camera ray, not its depth, and the ray meets the
    /// wand's sphere around the hand twice, at mirror images across the plane through the hand square to the ray. The
    /// detector reports the root nearer the camera; when the skeleton direction points away from the camera along the
    /// ray (<see cref="WandEstimatorOptions.IrTipFarRootMinAlong"/>), the farther root is used instead: the tip on the
    /// arm's side of that plane.</item>
    /// </list>
    /// Only the direction changes: the tip is still hand + direction * WandLength, so the gesture templates' scale stays
    /// valid, and the filters and the glitch guard work on it as before. Without a tip (the old Update, a null
    /// observation, or one with Found = false) the output is exactly what it was before.
    /// </para>
    /// </summary>
    public sealed class WandEstimator : IWandEstimator
    {
        private const float MinForearmLength = 0.05f; // m; shorter means the joints collapsed
        private const float MinWristToHand = 0.02f;   // m
        private const float MinFingerLength = 0.04f;  // m, wrist -> hand tip
        private const float MaxHandTipAngleCos = 0.5f; // cos(60 degrees)

        private readonly WandEstimatorOptions _options;
        private readonly JointId _elbow, _wrist, _hand, _handTip;
        private readonly Vec3OneEuroFilter _tipFilter;
        private readonly Vec3OneEuroFilter _directionFilter;

        private WandPose _pose;        // last returned pose; holds the last good values while untracked
        private bool _hasGoodPose;     // _pose came from a tracked frame at least once
        private double _lastGoodTime;
        private ulong _trackingId;
        private bool _hasFrame;
        private double _lastFrameTime;
        private float _speed;          // smoothed speed state

        // Glitch guard (see the class comment). Raw = before filtering.
        private Vec3 _lastRawTip;      // the last raw tip fed to the filters
        private double _lastRawTime;
        private float _lastRawSpeed;   // speed of the raw step into _lastRawTip (0 after a restart)
        private bool _hasHeldJump;     // a sudden jump is waiting for the next frame to decide
        private Vec3 _heldTip, _heldDirection;
        private double _heldTime;

        // The infrared tip (see the class comment). Directions in Kinect space, unit length.
        private const double MaxIrTurnStep = 0.05;  // s; a longer frame gap turns the direction as if it were this long
        private const float MinIrOffset = 0.02f;    // m, hand -> tape; shorter (or longer than MaxIrOffset) is no direction
        private const float MaxIrOffset = 1.5f;
        private const float FarRootHysteresis = 0.1f; // once on the far root, stay there until 0.1 below IrTipFarRootMinAlong
        private const double DegreesToRadians = Math.PI / 180.0;
        private const double AngleTolerance = 1e-4; // rad: a last turn step that lands exactly on the tape counts as reaching it
        private IrTipSteering _irSteering;          // None: the skeleton direction alone; _irDirection is unused then
        private Vec3 _irDirection;                  // the direction used while steering
        private Vec3 _irSkeleton;                   // the skeleton direction _irDirection was last turned with
        private double _irLostTime;                 // s since the tape was last seen (Holding, Fading)
        private bool _irFarRoot;                    // the previous tape was the far root (hysteresis)
        private const int HandWindow = 6;           // frames: the hand speed is the displacement over 5 frame intervals
        private readonly Vec3[] _irHands = new Vec3[HandWindow];   // the last frames' hand positions (ring)
        private readonly double[] _irHandTimes = new double[HandWindow];
        private int _irHandCount, _irHandNext;      // consecutive frames in the ring, and the next slot
        private float _irAngle;                     // degrees between the direction used and the skeleton direction

        public WandEstimator() : this(null) { }

        public WandEstimator(WandEstimatorOptions options)
        {
            _options = options ?? new WandEstimatorOptions();
            bool left = _options.LeftHanded;
            _elbow = left ? JointId.ElbowLeft : JointId.ElbowRight;
            _wrist = left ? JointId.WristLeft : JointId.WristRight;
            _hand = left ? JointId.HandLeft : JointId.HandRight;
            _handTip = left ? JointId.HandTipLeft : JointId.HandTipRight;

            _tipFilter = new Vec3OneEuroFilter(_options.PositionMinCutoff, _options.PositionBeta,
                _options.PositionDCutoff, _options.ResetGap);
            _directionFilter = new Vec3OneEuroFilter(_options.DirectionMinCutoff, _options.DirectionBeta,
                _options.DirectionDCutoff, _options.ResetGap);
            Reset();
        }

        public WandEstimatorOptions Options => _options;

        /// <summary>The Kinect joint the wand is held in (HandRight, or HandLeft when LeftHanded).</summary>
        public JointId HandJoint => _hand;

        /// <summary>How the infrared tip steers the direction now (see the class comment); None without --ir-tip.</summary>
        public IrTipSteering IrTipSteering => _irSteering;

        /// <summary>
        /// Degrees between the direction used in the last frame (before the filters) and the skeleton direction: how far
        /// the infrared tip turned the wand. 0 when it does not steer.
        /// </summary>
        public float IrTipAngle => _irAngle;

        /// <summary>Kinect camera space point -> game space (PROTOCOL.md): (kx - sx, ky - sy, -(kz - sz)).</summary>
        public static Vec3 ToGameSpace(Vec3 kinectPoint, Vec3 spineShoulder) =>
            new Vec3(kinectPoint.X - spineShoulder.X, kinectPoint.Y - spineShoulder.Y, -(kinectPoint.Z - spineShoulder.Z));

        /// <summary>Kinect camera space direction -> game space: only the z axis flips.</summary>
        public static Vec3 ToGameDirection(Vec3 kinectDirection) =>
            new Vec3(kinectDirection.X, kinectDirection.Y, -kinectDirection.Z);

        public WandPose Update(double time, BodyFrame body) => Update(time, body, null);

        /// <summary>
        /// Like <see cref="Update(double, BodyFrame)"/>, with the infrared tip seen in the same frame for the same
        /// body's wand hand (<see cref="HandJoint"/>), or null when nobody looked. Its direction (TipCamera - hand)
        /// steers the wand's direction while it is found (see the class comment).
        /// </summary>
        public WandPose Update(double time, BodyFrame body, IrTipObservation? tip)
        {
            if (double.IsNaN(time) || double.IsInfinity(time))
                return _pose;

            double frameDt = 0;
            if (_hasFrame)
            {
                double dt = time - _lastFrameTime;
                if (dt < -_options.ResetGap)
                    Reset();          // time jumped far back (a replay restarted): start fresh
                else if (dt <= 0)
                    return _pose;     // duplicate or out-of-order frame: ignore it
                else
                    frameDt = dt;
            }
            _hasFrame = true;
            _lastFrameTime = time;

            bool restart = body != null
                           && (!_hasGoodPose
                               || body.TrackingId != _trackingId
                               || time - _lastGoodTime > _options.ResetGap);

            if (!TryMeasure(body, tip, frameDt, restart, out Vec3 rawTip, out Vec3 rawDirection))
            {
                IrTipWithoutHand(frameDt); // no hand, so no use for the tape either
                _hasHeldJump = false; // without a next measurement we cannot tell: drop it
                return HoldLastPose(time);
            }

            if (restart)
            {
                _hasHeldJump = false;
                _tipFilter.Reset();
                _directionFilter.Reset();
                _speed = 0f;
            }
            else if (_hasHeldJump)
            {
                // Decide about the jump held back on the previous frame (see the class comment).
                _hasHeldJump = false;
                float jump = Vec3.Distance(_heldTip, _lastRawTip);
                bool cameBack = Vec3.Distance(rawTip, _lastRawTip) <= 0.5f * jump;
                bool stayed = Vec3.Distance(rawTip, _heldTip) <= 0.5f * jump;
                if (stayed)
                {
                    _tipFilter.Reset();
                    _directionFilter.Reset();
                    _speed = 0f;
                    Accept(_heldTime, _heldTip, _heldDirection, true);
                }
                else if (!cameBack)
                {
                    Accept(_heldTime, _heldTip, _heldDirection, false);
                }
                // else it came back: a one-frame glitch, dropped.
            }
            else if (IsSuddenJump(time, rawTip))
            {
                _hasHeldJump = true;
                _heldTip = rawTip;
                _heldDirection = rawDirection;
                _heldTime = time;
                return HoldLastPose(time);
            }

            Accept(time, rawTip, rawDirection, restart);
            _trackingId = body.TrackingId;
            return _pose;
        }

        /// <summary>Feeds one raw measurement to the filters and makes it the current pose.</summary>
        private void Accept(double time, Vec3 rawTip, Vec3 rawDirection, bool restart)
        {
            Vec3 tip = _tipFilter.Filter(time, rawTip);
            Vec3 direction = _directionFilter.Filter(time, rawDirection).Normalized;
            if (direction == Vec3.Zero)
                direction = rawDirection;

            if (!restart)
            {
                double dt = time - _lastGoodTime; // > 0 here, and at most ResetGap
                float rawSpeed = (float)((tip - _pose.Position).Length / dt);
                rawSpeed = Math.Min(rawSpeed, _options.MaxSpeed);
                float a = (float)(1.0 - Math.Exp(-dt / Math.Max(_options.SpeedSmoothingTime, 1e-4f)));
                _speed += a * (rawSpeed - _speed);
            }

            _lastRawSpeed = restart ? 0f : (float)(Vec3.Distance(rawTip, _lastRawTip) / (time - _lastRawTime));
            _lastRawTip = rawTip;
            _lastRawTime = time;

            _pose = new WandPose
            {
                Time = time,
                Tracked = true,
                Position = tip,
                Direction = direction,
                ScreenX = MapToUnit(tip.X, _options.ScreenMinX, _options.ScreenMaxX),
                ScreenY = MapToUnit(tip.Y, _options.ScreenMinY, _options.ScreenMaxY),
                Speed = _speed,
            };
            _hasGoodPose = true;
            _lastGoodTime = time;
        }

        /// <summary>
        /// Glitch guard: did the raw tip jump at least GlitchMinJump since the last accepted frame, at
        /// least GlitchMinSpeed fast and GlitchSpeedRatio times faster than the step before? (After a
        /// restart the step before counts as rest.)
        /// </summary>
        private bool IsSuddenJump(double time, Vec3 rawTip)
        {
            if (!(_options.GlitchMinJump > 0f))
                return false;
            float jump = Vec3.Distance(rawTip, _lastRawTip);
            double dt = time - _lastRawTime; // > 0: frames with dt <= 0 never get here
            if (jump < _options.GlitchMinJump || !(dt > 0))
                return false;
            double speed = jump / dt;
            return speed >= _options.GlitchMinSpeed && speed >= _options.GlitchSpeedRatio * _lastRawSpeed;
        }

        public void Reset()
        {
            _tipFilter.Reset();
            _directionFilter.Reset();
            _hasGoodPose = false;
            _hasFrame = false;
            _trackingId = 0;
            _speed = 0f;
            _hasHeldJump = false;
            _irSteering = IrTipSteering.None;
            _irLostTime = 0;
            _irFarRoot = false;
            _irAngle = 0f;
            _irHandCount = 0;

            // Before the first tracked frame: tip at the shoulder center, pointing at the screen.
            _pose = new WandPose
            {
                Time = 0,
                Tracked = false,
                Position = Vec3.Zero,
                Direction = Vec3.Forward,
                ScreenX = MapToUnit(0f, _options.ScreenMinX, _options.ScreenMaxX),
                ScreenY = MapToUnit(0f, _options.ScreenMinY, _options.ScreenMaxY),
                Speed = 0f,
            };
        }

        private WandPose HoldLastPose(double time)
        {
            _speed = 0f;
            _pose.Time = time;
            _pose.Tracked = false;
            _pose.Speed = 0f;
            return _pose;
        }

        /// <summary>Raw (unfiltered) wand tip and direction in game space, or false if the hand is not usable.</summary>
        private bool TryMeasure(BodyFrame body, IrTipObservation? irTip, double frameDt, bool restart, out Vec3 tip, out Vec3 direction)
        {
            tip = Vec3.Zero;
            direction = Vec3.Forward;
            if (body == null)
                return false;

            JointSample hand = body[_hand];
            JointSample shoulder = body[JointId.SpineShoulder];
            if (!IsUsable(hand) || !IsUsable(shoulder))
                return false;

            // The game <-> Kinect direction conversion is its own inverse.
            bool armMeasured = TryPointingDirection(body, out Vec3 measured);
            Vec3 kinectDirection = armMeasured ? measured : ToGameDirection(_pose.Direction);
            kinectDirection = SteerByIrTip(kinectDirection, armMeasured, hand.Position, irTip, frameDt, restart);

            Vec3 kinectTip = hand.Position + kinectDirection * _options.WandLength;
            tip = ToGameSpace(kinectTip, shoulder.Position);
            direction = ToGameDirection(kinectDirection);
            return true;
        }

        /// <summary>
        /// Moves the infrared tip's steering on by one frame and returns the direction to use (Kinect space): the skeleton
        /// direction <paramref name="direction"/> itself (unchanged, the same value) while the tape does not steer, else
        /// the tape's direction as described in the class comment.
        /// </summary>
        /// <param name="armMeasured">False when <paramref name="direction"/> is not from the arm this frame (the previous
        /// published direction): the tape direction then stays where it was.</param>
        private Vec3 SteerByIrTip(Vec3 direction, bool armMeasured, Vec3 hand, IrTipObservation? irTip, double frameDt, bool restart)
        {
            if (restart)
            {
                _irSteering = IrTipSteering.None; // a new start begins from the skeleton (the filters restart anyway)
                _irFarRoot = false;
                _irHandCount = 0;
            }
            bool quiet = HandSpeed(hand, _lastFrameTime) <= _options.IrTipQuietSpeed;
            bool wasOnTape = _irSteering == IrTipSteering.Following || _irSteering == IrTipSteering.Turning;

            Vec3 skeleton = direction;
            if (_irSteering != IrTipSteering.None)
            {
                if (armMeasured)
                {
                    _irDirection = Transport(_irDirection, _irSkeleton, skeleton);
                    _irSkeleton = skeleton;
                }
                else
                {
                    skeleton = _irSkeleton;
                }
            }

            double step = restart ? 0.0 : Math.Min(frameDt, MaxIrTurnStep);
            if (irTip.HasValue && TryIrDirection(irTip.Value, hand, skeleton, out Vec3 tape))
            {
                _irLostTime = 0;
                if (_irSteering == IrTipSteering.None)
                {
                    _irDirection = skeleton;
                    _irSkeleton = skeleton;
                }
                double gap = AngleBetween(_irDirection, tape);
                if (_irSteering == IrTipSteering.Following && gap <= _options.IrTipFollowRate * DegreesToRadians * step + AngleTolerance)
                {
                    _irDirection = tape;
                }
                else
                {
                    double turn = Math.Max(0f, _options.IrTipTurnRate) * DegreesToRadians * step;
                    double take = wasOnTape ? turn : Math.Max(turn, _options.IrTipSnapAngle * DegreesToRadians);
                    if (gap <= take + AngleTolerance)
                    {
                        _irDirection = tape;
                        _irSteering = IrTipSteering.Following;
                    }
                    else
                    {
                        if (quiet)
                            _irDirection = TurnToward(_irDirection, tape, turn, skeleton);
                        _irSteering = IrTipSteering.Turning;
                    }
                }
            }
            else if (_irSteering != IrTipSteering.None)
            {
                _irLostTime += restart ? 0.0 : frameDt;
                if (_irLostTime <= _options.IrTipHoldTime + 1e-6) // (a sum of frame times)
                {
                    _irSteering = IrTipSteering.Holding;
                }
                else
                {
                    double turn = Math.Max(0f, _options.IrTipFadeRate) * DegreesToRadians * step;
                    if (!quiet)
                    {
                        _irSteering = IrTipSteering.Fading; // waits for the hand to be quiet
                    }
                    else if (AngleBetween(_irDirection, skeleton) <= turn + AngleTolerance)
                    {
                        _irSteering = IrTipSteering.None;
                    }
                    else
                    {
                        _irDirection = TurnToward(_irDirection, skeleton, turn, skeleton);
                        _irSteering = IrTipSteering.Fading;
                    }
                }
            }

            if (_irSteering == IrTipSteering.None)
            {
                _irAngle = 0f;
                return direction;
            }
            _irAngle = (float)(AngleBetween(_irDirection, skeleton) / DegreesToRadians);
            return _irDirection;
        }

        /// <summary>
        /// Adds this frame's hand to the ring and returns the hand joint's speed (m/s): its displacement since the oldest
        /// frame in the ring (up to 5 frame intervals back), so per-frame jitter does not read as movement. 0 until there
        /// are two frames.
        /// </summary>
        private float HandSpeed(Vec3 hand, double time)
        {
            _irHands[_irHandNext] = hand;
            _irHandTimes[_irHandNext] = time;
            _irHandNext = (_irHandNext + 1) % HandWindow;
            if (_irHandCount < HandWindow)
                _irHandCount++;
            if (_irHandCount < 2)
                return 0f;
            int oldest = (_irHandNext - _irHandCount + HandWindow) % HandWindow;
            double span = time - _irHandTimes[oldest];
            return span > 0 ? (float)(Vec3.Distance(hand, _irHands[oldest]) / span) : 0f;
        }

        /// <summary>A frame without a usable hand: the tape counts as lost, and its direction waits for the arm.</summary>
        private void IrTipWithoutHand(double frameDt)
        {
            _irHandCount = 0;
            if (_irSteering == IrTipSteering.None)
                return;
            _irLostTime += frameDt;
            if (_irSteering != IrTipSteering.Fading)
                _irSteering = _irLostTime <= _options.IrTipHoldTime + 1e-6 ? IrTipSteering.Holding : IrTipSteering.Fading;
        }

        /// <summary>
        /// Unit direction hand -> tape in Kinect space, if the observation is a found tip that can belong to this hand's
        /// wand: the nearer or the farther root (see the class comment), at most IrTipMaxAngle from the skeleton direction.
        /// </summary>
        private bool TryIrDirection(IrTipObservation tip, Vec3 hand, Vec3 skeleton, out Vec3 direction)
        {
            direction = Vec3.Zero;
            if (!tip.Found || !tip.TipCamera.IsFinite)
                return false;
            Vec3 point = tip.TipCamera;
            Vec3 offset = point - hand;
            float length = offset.Length;
            if (!(length >= MinIrOffset && length <= MaxIrOffset))
                return false; // not this hand's wand (or garbage)

            // The far root: the mirror image of the reported tip across the plane through the hand square to its ray.
            float along = Vec3.Dot(skeleton, point.Normalized);
            float minAlong = _options.IrTipFarRootMinAlong - (_irFarRoot ? FarRootHysteresis : 0f);
            Vec3 other = Vec3.Zero;
            bool far = along >= minAlong && _options.IrTipFarRootMinAlong <= 1f
                       && IrTipDetector.TryOtherRoot(point, hand, out other);
            if (far)
                offset = other - hand; // the same length: the two roots are equally far from the hand
            _irFarRoot = far;

            direction = offset / length;
            if (!direction.IsFinite)
                return false;
            double maxAngle = _options.IrTipMaxAngle * DegreesToRadians;
            return AngleBetween(direction, skeleton) <= maxAngle;
        }

        /// <summary>Angle between two unit vectors, radians (accurate near 0 and 180 degrees).</summary>
        private static double AngleBetween(Vec3 a, Vec3 b) =>
            Math.Atan2(Vec3.Cross(a, b).Length, Vec3.Dot(a, b));

        /// <summary>
        /// <paramref name="from"/> turned toward <paramref name="to"/> by <paramref name="angle"/> radians on the great
        /// circle (unit vectors; the caller checks that <paramref name="to"/> is farther away than that). When the two
        /// point in opposite directions, the turn goes through <paramref name="via"/>'s side.
        /// </summary>
        private static Vec3 TurnToward(Vec3 from, Vec3 to, double angle, Vec3 via)
        {
            Vec3 axis = Vec3.Cross(from, to);
            if (axis.Length < 1e-6f)
            {
                axis = Vec3.Cross(from, via);
                if (axis.Length < 1e-6f)
                    axis = Vec3.Cross(from, Math.Abs(from.X) < 0.9f ? new Vec3(1f, 0f, 0f) : new Vec3(0f, 1f, 0f));
            }
            return Rotate(from, axis.Normalized, angle).Normalized;
        }

        /// <summary>
        /// <paramref name="v"/> turned by the smallest rotation that takes the unit vector <paramref name="from"/> to
        /// <paramref name="to"/> (how the tape direction moves with the arm). An arm direction that flipped (180 degrees in
        /// one frame) is no rotation: <paramref name="v"/> stays.
        /// </summary>
        private static Vec3 Transport(Vec3 v, Vec3 from, Vec3 to)
        {
            Vec3 axis = Vec3.Cross(from, to);
            float sin = axis.Length;
            if (sin < 1e-7f)
                return v;
            double angle = Math.Atan2(sin, Vec3.Dot(from, to));
            return Rotate(v, axis / sin, angle).Normalized;
        }

        /// <summary>Rodrigues: <paramref name="v"/> rotated by <paramref name="angle"/> radians about the unit <paramref name="axis"/>.</summary>
        private static Vec3 Rotate(Vec3 v, Vec3 axis, double angle)
        {
            float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
            return v * cos + Vec3.Cross(axis, v) * sin + axis * (Vec3.Dot(axis, v) * (1f - cos));
        }

        /// <summary>Unit pointing direction in Kinect space (see the class comment for the reasoning).</summary>
        private bool TryPointingDirection(BodyFrame body, out Vec3 direction)
        {
            direction = Vec3.Zero;
            JointSample elbow = body[_elbow], wrist = body[_wrist], hand = body[_hand], handTip = body[_handTip];

            Vec3 forearm;
            if (IsUsable(elbow) && Vec3.Distance(elbow.Position, hand.Position) >= MinForearmLength)
                forearm = (hand.Position - elbow.Position).Normalized;
            else if (IsUsable(wrist) && Vec3.Distance(wrist.Position, hand.Position) >= MinWristToHand)
                forearm = (hand.Position - wrist.Position).Normalized;
            else
                return false;

            direction = forearm;
            if (_options.HandTipWeight > 0f
                && wrist.State == TrackingLevel.Tracked && handTip.State == TrackingLevel.Tracked
                && wrist.Position.IsFinite && handTip.Position.IsFinite)
            {
                Vec3 fingers = handTip.Position - wrist.Position;
                if (fingers.Length >= MinFingerLength)
                {
                    Vec3 fingersDirection = fingers.Normalized;
                    if (Vec3.Dot(fingersDirection, forearm) >= MaxHandTipAngleCos)
                        direction = (forearm + fingersDirection * _options.HandTipWeight).Normalized;
                }
            }
            return true;
        }

        private static bool IsUsable(JointSample joint) =>
            joint.State != TrackingLevel.NotTracked && joint.Position.IsFinite;

        /// <summary>Linear map of value from [min, max] to [0, 1], clamped.</summary>
        private static float MapToUnit(float value, float min, float max)
        {
            if (!(max > min))
                return 0.5f;
            float t = (value - min) / (max - min);
            return t < 0f ? 0f : t > 1f ? 1f : t;
        }
    }
}
