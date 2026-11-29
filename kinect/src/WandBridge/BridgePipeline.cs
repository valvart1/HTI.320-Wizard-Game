using System;
using System.Collections.Generic;
using Wand;
using Wand.Core;
using Wand.Core.IrTip;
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
    /// the tip is only looked up and kept for the recording.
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
        }

        /// <summary>A spell/cast message went out (after the cast_start/result pairing checks). Time = now.</summary>
        public event Action<GestureEvent> GestureEventSent;

        /// <summary>A player message went out: (now, present, trackingId).</summary>
        public event Action<double, bool, ulong> PlayerChanged;

        /// <summary>The sensor came back (true) or went away / stalled (false): (now, up).</summary>
        public event Action<double, bool> SensorChanged;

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
                return;

            // During the grace period the estimator gets null and reports Tracked = false.
            WandPose pose;
            if (_settings.IrTips == null)
            {
                pose = _estimator.Update(frame.Time, body);
            }
            else
            {
                // --ir-tip: the tape seen near the player's wand hand gives the wand's direction (null = not seen).
                // --ir-record: the same tip is looked up and kept for the recording, but the estimator never sees it.
                IrTipObservation? tip = null;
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
            Send(_writer.Wand(pose));
            WandMessages++;
            SendGestureEvents(events, now);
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

        private void SendGestureEvents(IReadOnlyList<GestureEvent> events, double now)
        {
            foreach (GestureEvent e in events)
            {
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
