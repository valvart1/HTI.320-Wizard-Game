using System;
using System.Collections.Generic;

namespace Wand.Gestures
{
    /// <summary>
    /// Cuts the wand pose stream into gesture segments (movements between pauses).
    /// <para>
    /// States: Idle -> (speed above StartSpeed for StartFrames frames) Candidate -> (tip moved
    /// ConfirmDistance within ConfirmWindow) Active -> (speed below EndSpeed for EndHoldTime) Idle.
    /// Only the step to Active is reported (Started), so twitches and slow drifting that never get
    /// confirmed produce no events at all, and every Started is followed by exactly one Completed or
    /// Failed. After too_long / lost_tracking we wait until the wand is still before arming again, so a
    /// movement that is already halfway done is never picked up as a new cast.
    /// </para>
    /// <para>
    /// Speed is measured here from the positions (distance moved over <see cref="SegmenterOptions.SpeedWindow"/>)
    /// rather than taken from <see cref="WandPose.Speed"/>, so the thresholds mean the same for live data,
    /// replays and synthetic data whatever smoothing the estimator uses.
    /// </para>
    /// <para>
    /// A slow or faulty sensor (~15 fps, dropped frames, short stalls) is evened out: frames missing in a
    /// short gap are filled in along a straight line (<see cref="SegmenterOptions.InterpolationStep"/>), so
    /// the averaging, the speed and the classifier's path smoothing see the same sample spacing as at 30 Hz.
    /// Tracking glitches end the current movement like lost tracking: a tip that "teleports"
    /// (<see cref="SegmenterOptions.MaxTipSpeed"/>) or makes one isolated jump between two calm steps
    /// (<see cref="SegmenterOptions.GlitchMinJump"/>), which is what a Kinect hand joint snapping away
    /// and back looks like.
    /// </para>
    /// </summary>
    public sealed class Segmenter
    {
        private enum State { Idle, Candidate, Active, WaitForRest }

        private struct Sample
        {
            public double Time;
            public Vec3 Position;
            public Vec3 Averaged;        // mean of the newest 3 positions (jitter / sqrt(3))
            public double AveragedTime;  // mean time of those 3 samples
            public bool FullAverage;     // false for the first 2 samples after an interruption
            public bool HasSpeed;        // false until a whole SpeedWindow lies behind it (Speed is then 0, but unknown)
            public float Speed;
            public bool Interpolated;    // filled in across a gap, not a real pose
        }

        private static readonly SegmentEvent[] NoEvents = new SegmentEvent[0];

        private readonly SegmenterOptions _options;
        // Tracked samples since the last interruption: pre-roll plus the current segment.
        private readonly List<Sample> _history = new List<Sample>();
        private readonly List<SegmentEvent> _events = new List<SegmentEvent>();

        private State _state;
        private bool _hasTime;
        private double _lastTime;
        private bool _hasTracked;
        private double _lastTrackedTime;
        private double _armedAfter;   // cooldown: no new start before this time
        private double _usedUntil;    // samples up to this time belong to an earlier movement (no pre-roll from them)
        private int _fastFrames;      // Idle: consecutive frames above StartSpeed
        private int _segmentStart;    // Candidate/Active: history index of the first segment sample
        private int _quietStart;      // history index where the current slow run began, -1 while moving
        private readonly ClosedLoopDetector _loop; // SegmenterOptions.ClosedLoop (null = off)
        private int _loopNext;        // Active: the next history index the loop detector has not seen

        public Segmenter() : this(null) { }

        public Segmenter(SegmenterOptions options)
        {
            _options = options ?? new SegmenterOptions();
            _loop = _options.ClosedLoop != null ? new ClosedLoopDetector(_options.ClosedLoop) : null;
            Reset();
        }

        public SegmenterOptions Options => _options;

        /// <summary>True between Started and its Completed/Failed.</summary>
        public bool IsCasting => _state == State.Active;

        /// <summary>While <see cref="IsCasting"/>: time of the first sample of the cast's segment (else NaN).</summary>
        public double CastStartTime => _state == State.Active && _history.Count > 0 ? _history[_segmentStart].Time : double.NaN;

        /// <summary>Tip speed of the latest tracked sample as the segmenter measured it, m/s (for debugging).</summary>
        public float CurrentSpeed => _history.Count > 0 ? _history[_history.Count - 1].Speed : 0f;

        public void Reset()
        {
            _history.Clear();
            _events.Clear();
            _state = State.Idle;
            _hasTime = false;
            _hasTracked = false;
            _armedAfter = double.NegativeInfinity;
            _usedUntil = double.NegativeInfinity;
            _fastFrames = 0;
            _segmentStart = 0;
            _quietStart = -1;
        }

        /// <summary>Feed every pose in time order. Returns the events this pose produced (usually none).</summary>
        public IReadOnlyList<SegmentEvent> Update(WandPose pose)
        {
            _events.Clear();
            double t = pose.Time;
            if (double.IsNaN(t) || double.IsInfinity(t))
                return NoEvents;

            if (_hasTime)
            {
                double dt = t - _lastTime;
                if (dt == 0)
                    return NoEvents; // duplicate frame
                if (dt < 0)
                {
                    // Time went backwards (e.g. a replay restarted): finish what we can and start over.
                    Interrupt(t);
                    _hasTracked = false;
                    _armedAfter = double.NegativeInfinity;
                    _usedUntil = double.NegativeInfinity;
                }
                else if (dt > _options.MaxFrameGap)
                {
                    Interrupt(t); // sensor stall
                }
            }
            _hasTime = true;
            _lastTime = t;

            if (!pose.Tracked || !pose.Position.IsFinite)
            {
                if (_hasTracked && t - _lastTrackedTime > _options.MaxUntrackedTime)
                    Interrupt(t);
                return Result();
            }

            if (_history.Count > 0)
            {
                Sample previous = _history[_history.Count - 1];
                if (Vec3.Distance(pose.Position, previous.Position) > _options.MaxTipSpeed * (t - previous.Time))
                    Interrupt(t); // the tip "teleported": a tracking glitch, not a movement
                else if (EndsAnIsolatedJump(pose.Position, t))
                    Interrupt(t); // the hand joint snapped away (or back): a tracking glitch, not a movement
            }

            _hasTracked = true;
            _lastTrackedTime = t;
            FillGap(t, pose.Position);
            AddSample(t, pose.Position, false);
            Step(t);
            return Result();
        }

        /// <summary>
        /// Call at the end of a stream (e.g. a replay ended). A cast whose movement had already stopped is
        /// completed; any other open cast fails with lost_tracking.
        /// </summary>
        public IReadOnlyList<SegmentEvent> Flush()
        {
            _events.Clear();
            if (_hasTime)
                Interrupt(_lastTime);
            return Result();
        }

        /// <summary>
        /// Offline segmentation, e.g. for building templates from a recording: all movements that ended
        /// normally (the same ones that would be Completed live). Without options, whole movements: the closed-loop rule
        /// (<see cref="SegmenterOptions.ClosedLoop"/>, which ends a circle as soon as it closes) is off.
        /// </summary>
        public static List<GestureSegment> SegmentAll(IEnumerable<WandPose> poses, SegmenterOptions options = null)
        {
            var segmenter = new Segmenter(options ?? new SegmenterOptions { ClosedLoop = null });
            var segments = new List<GestureSegment>();
            foreach (WandPose pose in poses)
                Collect(segmenter.Update(pose), segments);
            Collect(segmenter.Flush(), segments);
            return segments;
        }

        private static void Collect(IReadOnlyList<SegmentEvent> events, List<GestureSegment> into)
        {
            foreach (SegmentEvent e in events)
            {
                if (e.Kind == SegmentEventKind.Completed)
                    into.Add(e.Segment);
            }
        }

        private IReadOnlyList<SegmentEvent> Result() => _events.Count == 0 ? NoEvents : _events.ToArray();

        /// <summary>
        /// Frames missing since the last tracked sample (a slow sensor, dropped frames, a short stall or
        /// tracking loss) are filled in along a straight line, InterpolationStep apart. Gaps longer than
        /// MaxFrameGap are left alone (a stall that long has normally interrupted the movement already).
        /// </summary>
        private void FillGap(double t, Vec3 position)
        {
            double step = _options.InterpolationStep;
            if (_history.Count == 0 || !(step > 0))
                return;
            Sample last = _history[_history.Count - 1];
            double gap = t - last.Time;
            if (gap < 1.5 * step || gap > _options.MaxFrameGap)
                return;
            int parts = (int)Math.Round(gap / step);
            for (int k = 1; k < parts; k++)
            {
                double s = (double)k / parts;
                double time = last.Time + s * gap;
                AddSample(time, Vec3.Lerp(last.Position, position, (float)s), true);
                Step(time);
            }
        }

        /// <summary>
        /// Glitch check, made when the pose after the newest real sample arrives: did the newest sample
        /// get there by a jump of at least GlitchMinJump that was GlitchSpeedRatio times faster than both
        /// the step before it and the step after it? A hand cannot start and stop that abruptly; a Kinect
        /// hand joint that snaps away (or back) and stays there can. Interpolated samples are skipped, so
        /// this compares real frames.
        /// </summary>
        private bool EndsAnIsolatedJump(Vec3 position, double t)
        {
            if (!(_options.GlitchMinJump > 0))
                return false;
            int b = _history.Count - 1; // always real: interpolated samples only come before a real one
            int a = PreviousReal(b);
            int z = a >= 0 ? PreviousReal(a) : -1;
            if (z < 0)
                return false;

            float jump = Vec3.Distance(_history[a].Position, _history[b].Position);
            if (jump < _options.GlitchMinJump)
                return false;
            double jumpSpeed = jump / (_history[b].Time - _history[a].Time);
            double before = Vec3.Distance(_history[z].Position, _history[a].Position) / (_history[a].Time - _history[z].Time);
            double after = Vec3.Distance(_history[b].Position, position) / (t - _history[b].Time);
            return jumpSpeed >= _options.GlitchSpeedRatio * before && jumpSpeed >= _options.GlitchSpeedRatio * after;
        }

        private int PreviousReal(int index)
        {
            int k = index - 1;
            while (k >= 0 && _history[k].Interpolated)
                k--;
            return k;
        }

        private void AddSample(double t, Vec3 position, bool interpolated)
        {
            var sample = new Sample { Time = t, Position = position, Interpolated = interpolated };
            Vec3 sum = position;
            double timeSum = t;
            int count = 1;
            for (int k = Math.Max(0, _history.Count - 2); k < _history.Count; k++)
            {
                sum += _history[k].Position;
                timeSum += _history[k].Time;
                count++;
            }
            sample.Averaged = sum / count;
            sample.AveragedTime = timeSum / count;
            sample.FullAverage = count == 3;

            // Speed = distance between averaged positions SpeedWindow apart. Averaging and the window keep
            // 1 cm jitter well below EndSpeed. Until the history covers a whole window the speed is 0, so
            // the first frames after tracking returns can never look like a fast movement.
            if (sample.FullAverage)
            {
                for (int k = _history.Count - 1; k >= 0; k--)
                {
                    double dt = sample.AveragedTime - _history[k].AveragedTime;
                    if (_history[k].FullAverage && dt >= _options.SpeedWindow - 1e-3)
                    {
                        sample.Speed = (float)(Vec3.Distance(sample.Averaged, _history[k].Averaged) / dt);
                        sample.HasSpeed = true;
                        break;
                    }
                }
            }
            _history.Add(sample);
        }

        private void Step(double t)
        {
            int i = _history.Count - 1;
            float speed = _history[i].Speed;

            switch (_state)
            {
                case State.Idle:
                    _fastFrames = t >= _armedAfter && speed > _options.StartSpeed ? _fastFrames + 1 : 0;
                    if (_fastFrames >= Math.Max(1, _options.StartFrames))
                        BeginCandidate(i);
                    break;

                case State.WaitForRest:
                    // Right after an interruption the speed is not measured yet (0). That is not rest: the
                    // interrupted movement may still be going on.
                    if (!_history[i].HasSpeed)
                        break;
                    if (speed >= _options.EndSpeed)
                        _quietStart = -1;
                    else if (_quietStart < 0)
                        _quietStart = i;
                    if (_quietStart >= 0 && t - _history[_quietStart].Time >= _options.EndHoldTime)
                        GoIdle(t, 0);
                    break;

                default: // Candidate or Active
                    TrackSegment(i, t);
                    break;
            }

            if (_state == State.Idle || _state == State.WaitForRest)
                TrimHistory(t);
        }

        private void BeginCandidate(int i)
        {
            int trigger = i - (Math.Max(1, _options.StartFrames) - 1);
            double triggerTime = _history[trigger].Time;

            // Pre-roll: walk back over the slower first part of the stroke ...
            int k = trigger;
            while (k > 0 && IsFree(k - 1) && _history[k - 1].Speed >= _options.EndSpeed
                   && triggerTime - _history[k - 1].Time <= _options.MaxPreRoll)
            {
                k--;
            }
            // ... and since a sample's speed compares averaged positions one SpeedWindow apart, the
            // stroke really began up to a window (plus the averaging span) before the first moving sample.
            Sample first = _history[k];
            double from = first.Time - _options.SpeedWindow - 2 * (first.Time - first.AveragedTime) - 1e-3;
            while (k > 0 && IsFree(k - 1) && _history[k - 1].Time >= from)
                k--;

            _segmentStart = k;
            _quietStart = -1;
            _state = State.Candidate;
        }

        private bool IsFree(int index) => _history[index].Time > _usedUntil;

        private void TrackSegment(int i, double t)
        {
            // An unconfirmed candidate (e.g. slow drifting that a jitter spike started) only keeps its
            // most recent second, so a real gesture that follows does not drag the drift along.
            if (_state == State.Candidate)
            {
                double keep = _options.MaxPreRoll + 2 * _options.ConfirmWindow;
                while (_segmentStart < i && t - _history[_segmentStart].Time > keep)
                    _segmentStart++;
            }

            if (_history[i].Speed < _options.EndSpeed)
            {
                if (_quietStart < 0)
                    _quietStart = i;
            }
            else
            {
                _quietStart = -1;
            }

            double start = _history[_segmentStart].Time;
            double movingUntil = _quietStart >= 0 ? _history[_quietStart].Time : t;
            if (movingUntil - start > _options.MaxDuration)
            {
                if (_state == State.Active)
                    _events.Add(new SegmentEvent(SegmentEventKind.Failed, t, movingUntil - start, reason: "too_long"));
                EnterWaitForRest(t);
                return;
            }

            if (_state == State.Candidate && IsConfirmed(i, t))
            {
                _state = State.Active;
                _events.Add(new SegmentEvent(SegmentEventKind.Started, t, 0, startPosition: _history[_segmentStart].Position));
                _loop?.Reset();
                _loopNext = _segmentStart;
            }

            if (_state == State.Active && ClosesALoop(i))
            {
                CompleteLoop(t, i);
                return;
            }

            if (_quietStart >= 0 && t - _history[_quietStart].Time >= _options.EndHoldTime)
            {
                if (_state == State.Active)
                {
                    Complete(t);
                }
                else
                {
                    GoIdle(t, 0); // never confirmed: a twitch, drop it silently
                }
            }
        }

        /// <summary>
        /// Did the tip move at least ConfirmDistance during the last ConfirmWindow? Uses the averaged
        /// positions so a single jittery frame cannot confirm a cast.
        /// </summary>
        private bool IsConfirmed(int i, double t)
        {
            int k = i;
            while (k > _segmentStart && t - _history[k - 1].Time <= _options.ConfirmWindow + 1e-3)
                k--;
            return Vec3.Distance(_history[i].Averaged, _history[k].Averaged) >= _options.ConfirmDistance;
        }

        private void Complete(double t)
        {
            int end = _quietStart >= 0 ? _quietStart : _history.Count - 1;
            var points = new Vec3[end - _segmentStart + 1];
            var times = new double[points.Length];
            for (int k = 0; k < points.Length; k++)
            {
                points[k] = _history[_segmentStart + k].Position;
                times[k] = _history[_segmentStart + k].Time;
            }
            var segment = new GestureSegment(points, times);
            _events.Add(new SegmentEvent(SegmentEventKind.Completed, t, segment.Duration, segment));
            GoIdle(t, _options.Cooldown);
        }

        /// <summary>
        /// SegmenterOptions.ClosedLoop: feeds the detector the samples it has not seen (from the movement's start, the
        /// averaged positions); true when the path has just closed a loop.
        /// </summary>
        private bool ClosesALoop(int i)
        {
            if (_loop == null)
                return false;
            bool closed = false;
            for (; _loopNext <= i && !closed; _loopNext++)
                closed = _loop.Add(_history[_loopNext].Averaged);
            return closed;
        }

        /// <summary>
        /// The movement drew a closed loop: it is completed now, up to the newest sample, even though the wand still
        /// moves, and nothing new starts until the wand rests (the rest of the circling is used up).
        /// </summary>
        private void CompleteLoop(double t, int i)
        {
            var points = new Vec3[i - _segmentStart + 1];
            var times = new double[points.Length];
            for (int k = 0; k < points.Length; k++)
            {
                points[k] = _history[_segmentStart + k].Position;
                times[k] = _history[_segmentStart + k].Time;
            }
            var segment = new GestureSegment(points, times);
            _events.Add(new SegmentEvent(SegmentEventKind.Completed, t, segment.Duration, segment, closedLoop: true));
            EnterWaitForRest(t);
        }

        /// <summary>Tracking was lost / the sensor stalled / time jumped: end the current movement.</summary>
        private void Interrupt(double t)
        {
            if (_state == State.Active)
            {
                if (_quietStart >= 0)
                {
                    Complete(t); // the movement had already stopped: it is a finished gesture
                }
                else
                {
                    double duration = _history.Count > 0 ? _history[_history.Count - 1].Time - _history[_segmentStart].Time : 0;
                    _events.Add(new SegmentEvent(SegmentEventKind.Failed, t, duration, reason: "lost_tracking"));
                    _state = State.WaitForRest;
                }
            }
            else if (_state == State.Candidate)
            {
                _state = State.WaitForRest;
            }

            _history.Clear();
            _fastFrames = 0;
            _quietStart = -1;
        }

        private void EnterWaitForRest(double t)
        {
            _state = State.WaitForRest;
            _usedUntil = t;
            _quietStart = -1;
            _fastFrames = 0;
        }

        private void GoIdle(double t, double cooldown)
        {
            _state = State.Idle;
            _usedUntil = t;
            _armedAfter = t + cooldown;
            _quietStart = -1;
            _fastFrames = 0;
        }

        /// <summary>Outside a segment only the last moment is needed (pre-roll and the speed window).</summary>
        private void TrimHistory(double t)
        {
            double keepFrom = t - (_options.MaxPreRoll + _options.SpeedWindow + 0.2);
            int remove = 0;
            while (remove < _history.Count - 1 && _history[remove].Time < keepFrom)
                remove++;
            if (remove == 0)
                return;
            _history.RemoveRange(0, remove);
            if (_quietStart >= 0)
                _quietStart = Math.Max(0, _quietStart - remove);
        }
    }
}
