using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Wand;
using Wand.Core;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// The real-time shell around <see cref="BridgePipeline"/> for run, replay and record: polls the body
    /// source (non-blocking), optionally records every raw frame, ticks the pipeline and prints the status
    /// line once per second, until Ctrl+C, --seconds or the end of a replay. With --ir-tip it also prints how
    /// often the tape was seen every 5 s, and the recording gets each frame's tip. With --aim pointing it prints
    /// where the pointer came from every 5 s (tape / hold / arm).
    /// </summary>
    internal sealed class BridgeLoop
    {
        private const int PollMilliseconds = 4;   // the Kinect delivers a frame every ~33 ms
        private const int MaxReportedErrors = 5;

        private readonly IBodySource _source;
        private readonly BridgePipeline _pipeline;
        private readonly ConsoleOutput _console;
        private readonly Stopwatch _clock;
        private string _lastEvent = "-";
        private double _lastEventAt;
        private int _errors;

        /// <param name="clock">Started when the bridge started: its seconds are the protocol's "t".</param>
        public BridgeLoop(IBodySource source, BridgePipeline pipeline, ConsoleOutput console, Stopwatch clock)
        {
            _source = source;
            _pipeline = pipeline;
            _console = console;
            _clock = clock;

            // Events are rare, so each one also gets a line of its own.
            _pipeline.GestureEventSent += e => ShowEvent(e.Time, EventText(e));
            _pipeline.PlayerChanged += (now, present, id) =>
                ShowEvent(now, present ? "player " + id + " appeared" : "player " + id + " left");
            _pipeline.SensorChanged += (now, up) => ShowEvent(now, SensorChangeText(up));
            _pipeline.Warning += text => _console.Error(text);
        }

        /// <summary>Optional: every raw frame is also written here.</summary>
        public RecordingWriter Recorder { get; set; }

        /// <summary>--ir-tip with a recorder: each frame is written with the tip the pipeline used for it.</summary>
        public bool RecordIrTips { get; set; }

        /// <summary>Stop when the recorder fails (record command) instead of just ending the recording (run --record).</summary>
        public bool StopOnRecorderError { get; set; }

        /// <summary>Stop after this many seconds of bridge time (null = until Ctrl+C or the end of a replay).</summary>
        public double? StopAfter { get; set; }

        /// <summary>Why the loop ended: "Ctrl+C", "--seconds", "end of recording" or "recording failed".</summary>
        public string StopReason { get; private set; } = "";

        public bool RecorderFailed { get; private set; }

        /// <summary>Seconds of bridge time when the loop ended.</summary>
        public double EndTime { get; private set; }

        public void Run(CancellationToken token)
        {
            uint timerResult = BeginTimerResolution();
            double now = _clock.Elapsed.TotalSeconds;
            double nextConsoleAt = now;
            double irTipLogFrom = now;
            double aimLogFrom = now;
            try
            {
                while (true)
                {
                    now = _clock.Elapsed.TotalSeconds;
                    if (token.IsCancellationRequested) { StopReason = "Ctrl+C"; break; }
                    if (StopAfter.HasValue && now >= StopAfter.Value) { StopReason = "--seconds"; break; }

                    // A replay can have several frames due at once; the Kinect gives at most the latest one.
                    // With --ir-tip each frame is recorded after the pipeline has seen it, so its tip can go with
                    // it; without it, before (as always).
                    while (_source.TryGetFrame(out SensorFrame frame))
                    {
                        if (!RecordIrTips)
                            Record(frame);
                        Safely(() => _pipeline.ProcessFrame(frame, now), now);
                        if (RecordIrTips)
                            Record(frame);
                    }
                    if (RecorderFailed && StopOnRecorderError) { StopReason = "recording failed"; break; }

                    bool available = _source.IsAvailable;
                    Safely(() => _pipeline.Tick(now, available), now);

                    if (now >= nextConsoleAt)
                    {
                        _console.Status(StatusLine(now));
                        nextConsoleAt = Math.Max(nextConsoleAt + 1.0, now + 0.5);
                    }

                    if (_pipeline.IrTipLog != null && now - irTipLogFrom >= IrTipLog.Interval)
                    {
                        IIrTipProvider tips = _pipeline.IrTips;
                        _console.Line(_pipeline.IrTipLog.TakeLine(now - irTipLogFrom, tips.WandLength, tips.StuckPixelCount));
                        irTipLogFrom = now;
                    }

                    if (_pipeline.AimLog != null && now - aimLogFrom >= AimLog.Interval)
                    {
                        _console.Line(_pipeline.AimLog.TakeLine(now - aimLogFrom));
                        aimLogFrom = now;
                    }

                    if (_source.IsFinished) { StopReason = "end of recording"; break; }
                    Thread.Sleep(PollMilliseconds);
                }

                EndTime = now;
                Safely(() => _pipeline.Finish(now), now);
                _console.Status(StatusLine(now));
            }
            finally
            {
                _console.EndStatus();
                EndTimerResolution(timerResult);
            }
        }

        private void Record(SensorFrame frame)
        {
            if (Recorder == null || RecorderFailed)
                return;
            try
            {
                if (RecordIrTips)
                    IrTipRecording.Write(Recorder, frame, _pipeline.LastIrTip);
                else
                    Recorder.Write(frame);
            }
            catch (Exception ex)
            {
                RecorderFailed = true;
                _console.Error("Recording failed, no more frames are saved: " + ex.Message);
            }
        }

        private void Safely(Action step, double now)
        {
            try
            {
                step();
            }
            catch (Exception ex)
            {
                // A bug must not end a live demo: report it, forget the current player/gesture and go on.
                _errors++;
                if (_errors <= MaxReportedErrors)
                    _console.Error("Error in the bridge pipeline (continuing): " + ex);
                try { _pipeline.ResetTracking(now); } catch (Exception) { }
            }
        }

        private void ShowEvent(double now, string text)
        {
            _lastEvent = text;
            _lastEventAt = now;
            _console.Line(Invariant($"[{now,7:F2}s] {text}"));
        }

        private string StatusLine(double now)
        {
            string player = _pipeline.PlayerPresent ? "player " + _pipeline.PlayerId : "no player";
            string wand = !_pipeline.PlayerPresent ? "wand -" : _pipeline.LastPose.Tracked ? "wand tracked" : "wand lost";
            string last = _lastEvent == "-" ? "-" : Invariant($"{_lastEvent} ({now - _lastEventAt:F1} s ago)");
            string recording = Recorder == null ? "" : Invariant($"  rec {Recorder.FrameCount} frames") + (RecorderFailed ? " FAILED" : "");
            return Invariant($"[{now,7:F2}s] sensor {_pipeline.SensorText}  fps {_pipeline.Fps,4:F1}  {player}  {wand}  last: {last}{recording}");
        }

        private string SensorChangeText(bool up)
        {
            if (_pipeline.IsReplay)
                return up ? "frames arriving" : "no frames (a stall in the recording): player and gesture reset";
            return up ? "sensor ok (frames arriving)" : "sensor unavailable (no frames): player and gesture reset";
        }

        public static string EventText(GestureEvent e)
        {
            switch (e.Kind)
            {
                case GestureEventKind.CastStarted:
                    return "cast_start";
                case GestureEventKind.Recognized:
                    return Invariant($"spell {e.Spell} ({e.Gesture}, confidence {e.Confidence:F2}, {e.Duration:F2} s)");
                default:
                    string best = string.IsNullOrEmpty(e.Gesture) ? "" : Invariant($", best {e.Gesture} {e.Confidence:F2}");
                    return Invariant($"cast_fail {e.Reason}{best} ({e.Duration:F2} s)");
            }
        }

        // Windows sleeps in steps of ~15.6 ms by default; 1 ms steps make polling and replay timing smoother.
        [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint milliseconds);
        [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint milliseconds);

        private static uint BeginTimerResolution()
        {
            try { return timeBeginPeriod(1); }
            catch (Exception) { return 1; }
        }

        private static void EndTimerResolution(uint beginResult)
        {
            if (beginResult != 0)
                return; // timeBeginPeriod did not succeed, nothing to undo
            try { timeEndPeriod(1); }
            catch (Exception) { }
        }
    }
}
