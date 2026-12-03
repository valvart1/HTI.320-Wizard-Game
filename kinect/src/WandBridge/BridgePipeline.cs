using System;
using System.Collections.Generic;
using Wand;
using Wand.Core;
using Wand.Core.IrTip;
using Wand.Core.Pointing;
using Wand.Gestures;

namespace WandBridge
{
    internal sealed class PipelineSettings
    {
        /// <summary>The wand is in the left hand.</summary>
        public bool LeftHanded { get; set; }

        /// <summary>Gesture templates; null = the built-in ones.</summary>
        public GestureTemplates Templates { get; set; }

        /// <summary>Names the movements instead of the templates (--classifier ml); null = the templates.</summary>
        public IStrokeClassifier StrokeClassifier { get; set; }

        /// <summary>Playing a recording: the status message says sensor "replay".</summary>
        public bool Replay { get; set; }

        /// <summary>--swipe-from-rest: a decisive swipe up from the hanging arm counts (RecognizerOptions.SwipeFromRest).</summary>
        public bool SwipeFromRest { get; set; }

        /// <summary>
        /// --ir-tip: where the wand tip seen in infrared comes from (the live Kinect, or the tips recorded with a
        /// recording). The estimator then takes the wand's direction from the tape while it is seen. Null (the
        /// default) = the skeleton alone, exactly as without the option.
        /// </summary>
        public IIrTipProvider IrTips { get; set; }

        /// <summary>
        /// --ir-record: the tips from <see cref="IrTips"/> are looked up, counted and kept for the recording
        /// (<see cref="BridgePipeline.LastIrTip"/>), but never reach the estimator, so the wand poses and the gesture
        /// events are exactly those without infrared. False (the default, --ir-tip) = the tips steer the wand.
        /// </summary>
        public bool IrTipsRecordOnly { get; set; }

        /// <summary>
        /// --aim pointing: the calibration made by calibrate-pointing. The "screen" field of every wand message is then
        /// where the wand points on the TV (Wand.Core.Pointing.PointingEstimator, fed with the player's body and the tip
        /// from <see cref="IrTips"/> of every frame; without tips it follows the arm). Nothing else changes: the wand
        /// estimator and the gesture recognizer get exactly what they get without it. Null (the default) = the box
        /// pointer (--aim box), exactly as before.
        /// </summary>
        public PointingCalibration Pointing { get; set; }

        /// <summary>No frame for this long (while the sensor claims to be available) = stalled, seconds.</summary>
        public double StallTimeout { get; set; } = 1.0;

        /// <summary>Once the sensor reports itself unavailable, frames may be missing only this long, seconds.</summary>
        public double UnavailableTimeout { get; set; } = 0.2;

        /// <summary>
        /// A player whose body vanishes is kept (wand "tracked": false) for this long before "player left",
        /// and nobody else can take over meanwhile. The faulty Kinect sometimes drops a body for a frame or
        /// two; without this grace period each drop would end the player's turn and fail a gesture in
        /// progress, or hand the wand to a bystander (see <see cref="PlayerTracker"/>).
        /// </summary>
        public double PlayerLostGrace { get; set; } = 0.5;

        /// <summary>
        /// For a replay at <paramref name="speed"/> times real time. The timeouts above are measured on the
        /// bridge's clock (wall-clock time), so they are scaled with the speed: then a replay notices exactly
        /// the stalls and body drops that are in the recording, at any speed. Without this, a slow replay
        /// would turn ordinary frame gaps into stalls and a fast one would hide real stalls.
        /// </summary>
        public void ScaleTimeoutsForReplaySpeed(double speed)
        {
            StallTimeout /= speed;
            UnavailableTimeout /= speed;
            PlayerLostGrace /= speed;
        }

        /// <summary>
        /// Wand estimator settings for the bridge. Live, replay, eval and train all use these, so templates
        /// are trained on the same kind of poses they are matched against. These are the library defaults
        /// (WandEstimatorOptions explains the tuning, e.g. PositionBeta 10 and the glitch guard).
        /// </summary>
        public static WandEstimatorOptions EstimatorOptions(bool leftHanded) =>
            new WandEstimatorOptions { LeftHanded = leftHanded };

        /// <summary>
        /// Gesture recognizer settings for the bridge: the library defaults (RecognizerOptions explains the tuning),
        /// plus --swipe-from-rest. Live, replay, eval and segments all use these.
        /// </summary>
        public static RecognizerOptions GestureOptions(bool swipeFromRest) =>
            new RecognizerOptions { SwipeFromRest = swipeFromRest };
    }

    /// <summary>
    /// The bridge's processing, one frame at a time:
    /// SensorFrame -> PlayerTracker (PlayerSelector) -> WandEstimator -> TemplateGestureRecognizer -> ProtocolWriter -> sinks.
    /// With --ir-tip (<see cref="PipelineSettings.IrTips"/>) the estimator also gets the tip that the infrared
    /// camera saw for the player in that frame; with --ir-record (<see cref="PipelineSettings.IrTipsRecordOnly"/>)
    /// the tip is only looked up and kept for the recording. With --aim pointing (<see cref="PipelineSettings.Pointing"/>)
    /// the PointingEstimator gets the same body and tip and replaces the wand message's "screen" field, after the
    /// recognizer has had the pose, so the gestures never see it.
    /// <para>
    /// No clocks or threads in here: the caller passes "now" (seconds since the bridge started, the
    /// protocol's "t"), so exactly the same code runs live, from a replay and offline in "eval".
    /// Call <see cref="ProcessFrame"/> for every frame and <see cref="Tick"/> often (also when no frames
    /// come), it notices stalls and sends the once-per-second status.
    /// </para>
    /// <para>
    /// Rules kept here (PROTOCOL.md):
    /// wand every frame while a player is present; player on change; status once per second always;
    /// estimator and recognizer reset when the player changes or the sensor goes away; and every
    /// cast_start gets exactly one spell or cast_fail, so Unity is never left waiting for a result.
    /// The player and cast pairing rules hold even when something throws while a cast or the player's
    /// turn is being closed.
    /// </para>
    /// </summary>
    internal sealed class BridgePipeline
    {
        private readonly PipelineSettings _settings;
        private readonly IReadOnlyList<IMessageSink> _sinks;
        private readonly ProtocolWriter _writer = new ProtocolWriter();
        private readonly PlayerTracker _tracker;
        private readonly WandEstimator _estimator;
        private readonly TemplateGestureRecognizer _recognizer;
        private readonly IrTipLog _irTipLog;
        private PointingEstimator _pointer;   // --aim pointing with a calibration, else null (SetPointing changes it)
        private AimLog _aimLog;
        private bool _suppressGestures;
        private float _screenX = 0.5f, _screenY = 0.5f; // --aim pointing: the pointer sent last (held while it has none)
        private int _pointingErrors;

        private bool _sensorUp;
        private double _lastFrameAt = double.NegativeInfinity;
        private bool _playerPresent;      // as last told to Unity
        private ulong _playerId;
        private bool _castOpen;
        private double _castStartedAt;
        private double _nextStatusAt;
        private double _lastStatusAt;
        private int _framesSinceStatus;

        public BridgePipeline(PipelineSettings settings, IReadOnlyList<IMessageSink> sinks)
        {
            _settings = settings ?? new PipelineSettings();
            _sinks = sinks ?? new IMessageSink[0];
            _tracker = new PlayerTracker(_settings.PlayerLostGrace);
            _estimator = new WandEstimator(PipelineSettings.EstimatorOptions(_settings.LeftHanded));
            _recognizer = new TemplateGestureRecognizer(_settings.Templates ?? GestureTemplates.CreateDefault(),
                PipelineSettings.GestureOptions(_settings.SwipeFromRest))
            {
                StrokeClassifier = _settings.StrokeClassifier,
            };
            if (_settings.IrTips != null)
                _irTipLog = new IrTipLog();
            if (_settings.Pointing != null)
            {
                _pointer = new PointingEstimator(_settings.Pointing);
                _aimLog = new AimLog();
            }
        }

        /// <summary>A spell/cast message went out (after the cast_start/result pairing checks). Time = now.</summary>
        public event Action<GestureEvent> GestureEventSent;

        /// <summary>A player message went out: (now, present, trackingId).</summary>
        public event Action<double, bool, ulong> PlayerChanged;

        /// <summary>The sensor came back (true) or went away / stalled (false): (now, up).</summary>
        public event Action<double, bool> SensorChanged;

        /// <summary>A problem worth a line that did not stop anything (--aim pointing: the pointer failed for a frame).</summary>
        public event Action<string> Warning;

        /// <summary>
        /// Every frame after the player was picked: (frame, the player's body or null, the tip looked up for it or null,
        /// now). The attunement feeds its calibration session from here (the same body and tip the pointer gets).
        /// </summary>
        public event Action<SensorFrame, BodyFrame, IrTipObservation?, double> FrameSeen;

        /// <summary>The calibration the pointer uses now (null: the box pointer).</summary>
        public PointingCalibration Pointing => _pointer?.Calibration;

        /// <summary>The "screen" field of the wand message sent last (0.5, 0.5 before the first).</summary>
        public float LastScreenX { get; private set; } = 0.5f;
        public float LastScreenY { get; private set; } = 0.5f;

        /// <summary>Gesture events (cast_start, spell, cast_fail) left out while <see cref="SuppressGestures"/> was on.</summary>
        public long SuppressedEvents { get; private set; }

        /// <summary>
        /// The pointer switches to <paramref name="calibration"/> at once (the attunement after every saved round): a new
        /// PointingEstimator, so nothing of the old calibration's filter or hold offset is carried over; the pointer sent
        /// last stays until the new one has a position. Null = back to the box pointer.
        /// </summary>
        public void SetPointing(PointingCalibration calibration)
        {
            if (calibration == null)
            {
                _pointer = null;
                return;
            }
            _pointer = new PointingEstimator(calibration);
            if (_aimLog == null)
                _aimLog = new AimLog();
        }

        /// <summary>
        /// While true (the attunement), no cast_start, spell or cast_fail goes out: the recognizer still runs, its events are
        /// dropped. A cast that is open when it turns on gets its cast_fail first (lost_tracking), so Unity is never left
        /// waiting; the recognizer starts afresh at both ends, so a movement from the attunement is never announced later.
        /// </summary>
        public bool SuppressGestures
        {
            get => _suppressGestures;
            set
            {
                if (value == _suppressGestures)
                    return;
                if (value && _castOpen)
                    FailOpenCast(_lastFrameAt > double.NegativeInfinity ? _lastFrameAt : 0);
                _suppressGestures = value;
                try { _recognizer.Reset(); } catch (Exception) { }
            }
        }

        public TemplateGestureRecognizer Recognizer => _recognizer;
        public bool IsReplay => _settings.Replay;
        public bool SensorUp => _sensorUp;
        public bool PlayerPresent => _playerPresent;
        public ulong PlayerId => _playerId;
        public bool IsCastOpen => _castOpen;

        /// <summary>--ir-tip: the tip provider (null without --ir-tip).</summary>
        public IIrTipProvider IrTips => _settings.IrTips;

        /// <summary>--ir-tip: how often the tape was seen, for the log lines (null without --ir-tip).</summary>
        public IrTipLog IrTipLog => _irTipLog;

        /// <summary>
        /// --ir-tip: the tip observation the estimator got for the latest frame, null when there was none (no
        /// player body in it, nothing to look in, or no --ir-tip). run --record saves it with the frame.
        /// </summary>
        public IrTipObservation? LastIrTip { get; private set; }

        /// <summary>--aim pointing: where the pointer came from, for the log lines (null with the box pointer).</summary>
        public AimLog AimLog => _aimLog;

        /// <summary>--aim pointing: the PointingEstimator's output for the latest frame with the player (default otherwise).</summary>
        public PointingOutput LastPointing { get; private set; }

        /// <summary>--aim pointing: frames in which the pointer threw (the last pointer position was sent instead).</summary>
        public int PointingErrors => _pointingErrors;

        /// <summary>Frames per second measured for the latest status message.</summary>
        public float Fps { get; private set; }

        /// <summary>The latest wand pose (Time = the frame's sensor time).</summary>
        public WandPose LastPose { get; private set; }

        public long FramesProcessed { get; private set; }

        /// <summary>Frames in which the player's body was seen (0 = nobody was ever tracked).</summary>
        public long PlayerFrames { get; private set; }

        // Counts of the messages sent, by type.
        public long WandMessages { get; private set; }
        public long StatusMessages { get; private set; }
        public long PlayerMessages { get; private set; }
        public long CastStarts { get; private set; }
        public long Spells { get; private set; }
        public long CastFails { get; private set; }
        public long MessagesSent => _writer.LastSeq;

        public string SensorText => _settings.Replay ? ProtocolWriter.SensorReplay
            : _sensorUp ? ProtocolWriter.SensorOk : ProtocolWriter.SensorUnavailable;

        /// <summary>Handles one sensor frame that arrived at <paramref name="now"/>.</summary>
        public void ProcessFrame(SensorFrame frame, double now)
        {
            LastIrTip = null; // set below only for this frame
            if (frame == null)
                return;
            FramesProcessed++;
            _framesSinceStatus++;
            _lastFrameAt = now;
            SetSensor(true, now);

            // body == null: no player, or the player's body is missing during the grace period.
            BodyFrame body = _tracker.Update(frame, now);
            if (_playerPresent && (!_tracker.HasPlayer || _tracker.PlayerId != _playerId))
                LosePlayer(now);              // gone for good, or someone else took over: "left" (then "appeared")
            if (!_playerPresent && _tracker.HasPlayer)
                FindPlayer(_tracker.PlayerId, now);
            if (body != null)
                PlayerFrames++;

            if (!_playerPresent)
            {
                FrameSeen?.Invoke(frame, null, null, now);
                return;
            }

            // During the grace period the estimator gets null and reports Tracked = false.
            WandPose pose;
            IrTipObservation? tip = null;
            if (_settings.IrTips == null)
            {
                pose = _estimator.Update(frame.Time, body);
            }
            else
            {
                // --ir-tip: the tape seen near the player's wand hand gives the wand's direction (null = not seen).
                // --ir-record: the same tip is looked up and kept for the recording, but the estimator never sees it.
                if (body != null)
                {
                    tip = _settings.IrTips.TipFor(frame, body, _estimator.HandJoint);
                    _irTipLog.Add(tip);
                }
                LastIrTip = tip;
                pose = _settings.IrTipsRecordOnly ? _estimator.Update(frame.Time, body) : _estimator.Update(frame.Time, body, tip);
            }
            LastPose = pose;
            IReadOnlyList<GestureEvent> events = _recognizer.Update(pose);

            pose.Time = now; // the protocol's "t" is bridge time, not the sensor's clock
            if (_pointer != null)
                AimPointer(ref pose, frame.Time, body, tip); // after the recognizer: only the message changes
            Send(_writer.Wand(pose));
            WandMessages++;
            LastScreenX = pose.ScreenX;
            LastScreenY = pose.ScreenY;
            SendGestureEvents(events, now);
            FrameSeen?.Invoke(frame, body, tip, now);
        }

        /// <summary>
        /// --aim pointing: the "screen" field becomes where the wand points (clamped to 0..1), and "dir"/"pos" turn toward
        /// it (<see cref="AimWandAtPointer"/>); "tracked" and "speed" stay the wand estimator's. While the pointer has no position (no body during the grace period, a
        /// failure), the last one is sent again (the screen centre before the first). An exception in the pointer only
        /// costs that frame's pointer: the player's turn and the gesture in progress go on.
        /// </summary>
        private void AimPointer(ref WandPose pose, double sensorTime, BodyFrame body, IrTipObservation? tip)
        {
            PointingOutput output;
            try
            {
                output = body != null
                    ? _pointer.Update(AimInput.From(sensorTime, body, tip, _settings.LeftHanded))
                    : _pointer.NoBody(sensorTime);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                _pointingErrors++;
                if (_pointingErrors <= 3)
                    Warning?.Invoke("aim: the pointer failed for a frame (" + ex.GetType().Name + ": " + ex.Message + "); the last pointer position was sent.");
                else if (_pointingErrors == 4)
                    Warning?.Invoke("aim: more pointer failures; they are only counted from now on.");
                output = new PointingOutput { Tracked = false, U = _screenX, V = _screenY, Source = PointingSource.None };
                try { _pointer.Reset(); } catch (Exception) { }
            }
            LastPointing = output;
            _aimLog.Add(output.Tracked ? output.Source : PointingSource.None);
            if (output.Tracked && PointingAim.IsFinite(output.U) && PointingAim.IsFinite(output.V))
            {
                _screenX = PointingAim.Clamp01(output.U);
                _screenY = PointingAim.Clamp01(output.V);
            }
            pose.ScreenX = _screenX;
            pose.ScreenY = _screenY;
            if (body != null && output.Tracked)
                AimWandAtPointer(ref pose, body, output);
        }

        /// <summary>
        /// --aim pointing: the message's "dir" turns from the hand toward the pointer's point on the TV, and "pos" (the tip)
        /// moves with it (the estimator's smoothed hand + dir * its wand length), so the game's wand tilts with the real
        /// wand (the wrist) and agrees with the pointer. Before (29 Nov) both came from the forearm alone and the drawn wand
        /// ignored the wrist. The recognizer has already seen the estimator's pose: spells do not change.
        /// </summary>
        private void AimWandAtPointer(ref WandPose pose, BodyFrame body, PointingOutput output)
        {
            if (!pose.Tracked || !PointingAim.IsFinite(output.U) || !PointingAim.IsFinite(output.V))
                return;
            JointSample hand = body[_settings.LeftHanded ? JointId.HandLeft : JointId.HandRight];
            JointSample shoulder = body[JointId.SpineShoulder];
            if (hand.State == TrackingLevel.NotTracked || !hand.Position.IsFinite)
                return;
            Vec3 target = _pointer.Calibration.Screen.PointAt(output.U, output.V);
            Vec3 d = target - hand.Position;
            float len = d.Length;
            if (!(len > 0.05f) || float.IsInfinity(len))
                return;
            Vec3 direction = WandEstimator.ToGameDirection(d * (1f / len));
            float wandLength = _estimator.Options.WandLength;
            Vec3 handGame = pose.Position - pose.Direction * wandLength;   // the estimator's smoothed hand
            if (!handGame.IsFinite)
                handGame = WandEstimator.ToGameSpace(hand.Position, shoulder.Position);
            pose.Direction = direction;
            pose.Position = handGame + direction * wandLength;
        }

        /// <summary>
        /// Call regularly, frames or not. Notices a stalled or unavailable sensor (and then ends the
        /// player's turn) and sends the status message once per second.
        /// </summary>
        public void Tick(double now, bool sourceAvailable)
        {
            double allowedSilence = sourceAvailable ? _settings.StallTimeout : _settings.UnavailableTimeout;
            if (_sensorUp && now - _lastFrameAt > allowedSilence)
                SetSensor(false, now);

            if (now >= _nextStatusAt)
            {
                double elapsed = now - _lastStatusAt;
                Fps = elapsed >= 0.25 ? (float)(_framesSinceStatus / elapsed) : 0f;
                _framesSinceStatus = 0;
                _lastStatusAt = now;
                _nextStatusAt += 1.0;
                if (_nextStatusAt <= now)
                    _nextStatusAt = now + 1.0; // fell behind (e.g. the process was paused): no burst of status messages

                Send(_writer.Status(now, SensorText, Fps, _playerPresent));
                StatusMessages++;
            }
        }

        /// <summary>
        /// End of the session (Ctrl+C, --seconds, end of a replay): resolves an open cast and reports
        /// the player as gone, so Unity is left in a clean state.
        /// </summary>
        public void Finish(double now)
        {
            if (_playerPresent)
                LosePlayer(now); // resolves the open cast first
            else
                CloseCast(now);
        }

        /// <summary>After an unexpected error: forget everything about the current player and gesture.</summary>
        public void ResetTracking(double now)
        {
            try
            {
                Finish(now);
            }
            finally
            {
                _tracker.Reset();
                _estimator.Reset();
                _recognizer.Reset();
                ResetPointer();
            }
        }

        private void SetSensor(bool up, double now)
        {
            if (up == _sensorUp)
                return;
            _sensorUp = up;
            if (!up)
                ResetTracking(now); // we cannot see the player any more
            SensorChanged?.Invoke(now, up);
        }

        private void FindPlayer(ulong trackingId, double now)
        {
            _estimator.Reset();
            _recognizer.Reset();
            ResetPointer();
            _playerPresent = true;
            _playerId = trackingId;
            Send(_writer.Player(now, true, trackingId));
            PlayerMessages++;
            PlayerChanged?.Invoke(now, true, trackingId);
        }

        private void LosePlayer(double now)
        {
            try
            {
                CloseCast(now);
            }
            finally
            {
                // Even if closing the cast threw, Unity must hear that the player is gone.
                _estimator.Reset();
                _recognizer.Reset();
                ResetPointer();
                _playerPresent = false;
                Send(_writer.Player(now, false, _playerId));
                PlayerMessages++;
                PlayerChanged?.Invoke(now, false, _playerId);
            }
        }

        /// <summary>
        /// Resolves a cast in progress before the recognizer is reset. Flush completes the gesture if the
        /// wand had already stopped (the faulty Kinect often stalls right after a gesture) and fails it
        /// with lost_tracking otherwise. If a cast is still open after that (also when Flush throws, i.e.
        /// a recognizer bug), it is failed here, so the cast_start never stays without a result.
        /// </summary>
        private void CloseCast(double now)
        {
            try
            {
                SendGestureEvents(_recognizer.Flush(), now);
            }
            finally
            {
                if (_castOpen)
                    FailOpenCast(now);
            }
        }

        private void FailOpenCast(double now)
        {
            SendGestureEvents(new[]
            {
                new GestureEvent
                {
                    Kind = GestureEventKind.Failed,
                    Reason = "lost_tracking",
                    Duration = (float)Math.Max(0, now - _castStartedAt),
                },
            }, now);
        }

        /// <summary>--aim pointing: a new player (or none) starts with a fresh pointer at the screen centre.</summary>
        private void ResetPointer()
        {
            if (_pointer == null)
                return;
            _screenX = 0.5f;
            _screenY = 0.5f;
            LastPointing = default(PointingOutput);
            try { _pointer.Reset(); } catch (Exception) { }
        }

        private void SendGestureEvents(IReadOnlyList<GestureEvent> events, double now)
        {
            foreach (GestureEvent e in events)
            {
                if (_suppressGestures && !_castOpen)
                {
                    SuppressedEvents++;
                    continue;       // the attunement: nothing for Unity (an open cast still gets its result)
                }
                if (e.Kind == GestureEventKind.CastStarted)
                {
                    if (_castOpen)
                        FailOpenCast(now); // cannot happen with TemplateGestureRecognizer; keeps the pairs intact anyway
                    _castOpen = true;
                    _castStartedAt = now;
                }
                else
                {
                    if (!_castOpen)
                        continue;       // a result without a cast_start (Unity never saw the start): drop it
                    _castOpen = false;
                }

                // The recognizer stamps events with the sensor time; the protocol wants bridge time.
                // The event objects are new for every call, so changing them here is safe.
                e.Time = now;
                Send(_writer.FromGestureEvent(e));
                switch (e.Kind)
                {
                    case GestureEventKind.CastStarted: CastStarts++; break;
                    case GestureEventKind.Recognized: Spells++; break;
                    default: CastFails++; break;
                }
                GestureEventSent?.Invoke(e);
            }
        }

        private void Send(string json)
        {
            foreach (IMessageSink sink in _sinks)
                sink.Send(json);
        }
    }
}
