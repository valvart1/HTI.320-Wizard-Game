using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Wand;
using Wand.Core;

namespace WandBridge
{
    /// <summary>
    /// Plays a recording (kinect/RECORDING.md) back as an <see cref="IBodySource"/>, in real time: each
    /// frame comes out when its recorded time is due, so the rest of the bridge cannot tell it from the
    /// live Kinect. Frames keep their recorded times (the filters and the gesture segmenter see exactly
    /// what was recorded, gaps included); only the waiting is changed:
    /// <list type="bullet">
    /// <item>A recorded gap (sensor stall) is waited out, but at most <see cref="MaxWait"/> recorded
    ///   seconds. That is still longer than the bridge's 1 s stall timeout, so the stall is noticed.</item>
    /// <item><see cref="Speed"/> divides all the waiting (2 = twice as fast). The bridge's timeouts must
    ///   be scaled the same way (<see cref="PipelineSettings.ScaleTimeoutsForReplaySpeed"/>).</item>
    /// <item>With <see cref="Loop"/>, the recording starts again after a short pause; the times of every
    ///   new pass are shifted so they keep increasing, as the Kinect's clock would.</item>
    /// </list>
    /// The whole recording is read into memory up front (about 1 MB per minute).
    /// </summary>
    internal sealed class ReplayBodySource : IBodySource
    {
        /// <summary>
        /// Recorded time inserted between two passes of a looped replay, seconds. Longer than the wand
        /// estimator's 0.5 s ResetGap (its filters restart instead of smoothing the jump back to the start)
        /// and shorter than the bridge's 1 s stall timeout (a loop is not a sensor stall).
        /// </summary>
        public const double LoopPause = 0.75;

        private readonly List<SensorFrame> _frames;
        private readonly double[] _due;        // real seconds from the start of a pass when frame i is due
        private readonly double _passLength;   // recorded seconds from the first frame to the latest one
        private readonly Stopwatch _clock = new Stopwatch();
        private int _next;
        private double _passStart;             // wall-clock start of the current pass
        private double _timeShift;             // added to the recorded times in the current pass

        public ReplayBodySource(string path, double speed = 1.0, bool loop = false, double maxWait = 2.0)
        {
            if (!(speed > 0)) throw new ArgumentOutOfRangeException(nameof(speed));
            Path = path;
            Speed = speed;
            Loop = loop;
            MaxWait = maxWait;

            using (var reader = new RecordingReader(path))
            {
                Metadata = new Dictionary<string, string>(reader.Metadata.ToDictionary(p => p.Key, p => p.Value));
                _frames = reader.ReadFrames().ToList();
                TruncatedLastLine = reader.TruncatedLastLine;
            }

            _due = new double[_frames.Count];
            for (int i = 1; i < _frames.Count; i++)
            {
                double gap = _frames[i].Time - _frames[i - 1].Time;
                if (!(gap > 0)) gap = 0;                  // duplicate or backwards time: no waiting
                _due[i] = _due[i - 1] + Math.Min(gap, maxWait) / speed;
            }
            if (_frames.Count > 0)
            {
                _passLength = _frames.Max(f => f.Time) - _frames[0].Time;
                Duration = OfflineRecording.ElapsedTimes(_frames)[_frames.Count - 1];
            }
        }

        public string Path { get; }
        public double Speed { get; }
        public bool Loop { get; }
        public double MaxWait { get; }
        public IReadOnlyDictionary<string, string> Metadata { get; }
        public bool TruncatedLastLine { get; }
        public int FrameCount => _frames.Count;

        /// <summary>Recorded length, seconds (a backwards jump of the recorded clock adds nothing).</summary>
        public double Duration { get; }

        /// <summary>How long one pass takes to play, real seconds (gaps capped, speed applied).</summary>
        public double PlayTime => _due.Length > 0 ? _due[_due.Length - 1] : 0;

        /// <summary>When frame <paramref name="index"/> is played: real seconds after the start of its pass.</summary>
        public double DueTime(int index) => _due[index];

        public string Name => "replay:" + System.IO.Path.GetFileName(Path);

        /// <summary>As recorded in the latest frame that was played (true before the first one).</summary>
        public bool IsAvailable { get; private set; } = true;

        public bool IsFinished => !Loop && _next >= _frames.Count;

        /// <summary>Number of the current pass (0 = first).</summary>
        public int Pass { get; private set; }

        public bool TryGetFrame(out SensorFrame frame)
        {
            frame = null;
            if (_frames.Count == 0)
                return false;
            if (!_clock.IsRunning)
                _clock.Start(); // playback starts with the first poll

            if (_next >= _frames.Count)
            {
                if (!Loop)
                    return false;
                // Next pass: after a short pause, with times continuing from the previous pass.
                _passStart += PlayTime + LoopPause / Speed;
                _timeShift += _passLength + LoopPause;
                _next = 0;
                Pass++;
            }

            if (_clock.Elapsed.TotalSeconds < _passStart + _due[_next])
                return false;

            SensorFrame recorded = _frames[_next++];
            frame = _timeShift == 0 ? recorded : Shift(recorded, _timeShift);
            IsAvailable = frame.SensorAvailable;
            return true;
        }

        public void Dispose() { }

        private static SensorFrame Shift(SensorFrame frame, double shift)
        {
            // The bodies are shared: nothing in the bridge modifies a frame's bodies.
            var copy = new SensorFrame { Time = frame.Time + shift, SensorAvailable = frame.SensorAvailable };
            copy.Bodies.AddRange(frame.Bodies);
            return copy;
        }
    }
}
