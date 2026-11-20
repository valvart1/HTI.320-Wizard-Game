using System;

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

        /// <summary>Kinect camera space point -> game space (PROTOCOL.md): (kx - sx, ky - sy, -(kz - sz)).</summary>
        public static Vec3 ToGameSpace(Vec3 kinectPoint, Vec3 spineShoulder) =>
            new Vec3(kinectPoint.X - spineShoulder.X, kinectPoint.Y - spineShoulder.Y, -(kinectPoint.Z - spineShoulder.Z));

        /// <summary>Kinect camera space direction -> game space: only the z axis flips.</summary>
        public static Vec3 ToGameDirection(Vec3 kinectDirection) =>
            new Vec3(kinectDirection.X, kinectDirection.Y, -kinectDirection.Z);

        public WandPose Update(double time, BodyFrame body)
        {
            if (double.IsNaN(time) || double.IsInfinity(time))
                return _pose;

            if (_hasFrame)
            {
                double dt = time - _lastFrameTime;
                if (dt < -_options.ResetGap)
                    Reset();          // time jumped far back (a replay restarted): start fresh
                else if (dt <= 0)
                    return _pose;     // duplicate or out-of-order frame: ignore it
            }
            _hasFrame = true;
            _lastFrameTime = time;

            if (!TryMeasure(body, out Vec3 rawTip, out Vec3 rawDirection))
            {
                _hasHeldJump = false; // without a next measurement we cannot tell: drop it
                return HoldLastPose(time);
            }

            bool restart = !_hasGoodPose
                           || body.TrackingId != _trackingId
                           || time - _lastGoodTime > _options.ResetGap;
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
        private bool TryMeasure(BodyFrame body, out Vec3 tip, out Vec3 direction)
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
            Vec3 kinectDirection = TryPointingDirection(body, out Vec3 measured)
                ? measured
                : ToGameDirection(_pose.Direction);

            Vec3 kinectTip = hand.Position + kinectDirection * _options.WandLength;
            tip = ToGameSpace(kinectTip, shoulder.Position);
            direction = ToGameDirection(kinectDirection);
            return true;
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
