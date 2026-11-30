using System;

namespace Wand.Core.Pointing
{
    /// <summary>Where the pointer came from in a frame.</summary>
    public enum PointingSource
    {
        /// <summary>No pointer (no body for too long, or nothing to aim with).</summary>
        None,

        /// <summary>The tape model.</summary>
        Tape,

        /// <summary>The tape was lost: the forearm with the tape's last, then average, offset (then fading out), or the last pointer.</summary>
        Hold,

        /// <summary>The forearm fallback alone.</summary>
        Arm,
    }

    /// <summary>The pointer in one frame.</summary>
    public struct PointingOutput
    {
        /// <summary>True when (U, V) is a pointer to show.</summary>
        public bool Tracked;

        /// <summary>Viewport position, smoothed, NOT clamped (0..1 is on the TV).</summary>
        public float U, V;

        /// <summary>Where it came from.</summary>
        public PointingSource Source;
    }

    /// <summary>Settings for <see cref="PointingEstimator"/> (read when it is created).</summary>
    public sealed class PointingEstimatorOptions
    {
        /// <summary>After the tape is lost, its last offset from the forearm is kept this long (s).</summary>
        public double HoldSeconds { get; set; } = 0.6;

        /// <summary>
        /// Then the offset fades over this long (s) to the tape's average offset from the forearm
        /// (<see cref="MeanOffsetSeconds"/>), which is kept for <see cref="KeepMeanSeconds"/>; then it fades out over
        /// this long again and the pointer is the forearm model alone.
        /// </summary>
        public double FadeSeconds { get; set; } = 0.8;

        /// <summary>
        /// Time constant (s) of the running average of the tape's offset from the forearm. In play the wand is held at an
        /// angle to the forearm (29 Nov: a median 25-45 cm apart on the TV, against 3 cm while calibrating with a straight
        /// arm), so the bare forearm is a poor fallback: for a tape lost 1-2 s, the 3 s average offset put the pointer a
        /// median 21-33 cm from the tape's aim, the bare forearm 42-61 cm.
        /// </summary>
        public double MeanOffsetSeconds { get; set; } = 3.0;

        /// <summary>
        /// How long (s) after hold and fade the average offset is kept before the pointer fades to the bare forearm
        /// (0 = straight from the last offset to the forearm, as before 29 Nov).
        /// </summary>
        public double KeepMeanSeconds { get; set; } = 8.0;

        /// <summary>A tape more than this from the forearm's direction (hand -> tape vs elbow -> hand, degrees) is a reflection.</summary>
        public float GateDegrees { get; set; } = 110f;

        /// <summary>
        /// Spike guard: a tape pointer that jumps farther than this (m on the TV, beyond what the forearm moved) from the
        /// last one is not believed until <see cref="SpikeConfirmFrames"/> frames in a row agree with it.
        /// </summary>
        public float SpikeJumpMeters { get; set; } = 0.35f;

        /// <summary>The spike guard's allowance for real movement during a gap in the tape (m on the TV per second).</summary>
        public float SpikeSpeed { get; set; } = 3f;

        /// <summary>
        /// One Euro filter on the forearm pointer before it is used (the elbow joint is noisy: the raw forearm line
        /// jitters by several degrees): cutoff while still (Hz) and its rise per m/s on the TV.
        /// </summary>
        public float ArmMinCutoff { get; set; } = 0.6f;

        /// <summary>See <see cref="ArmMinCutoff"/>.</summary>
        public float ArmBeta { get; set; } = 0.7f;

        /// <summary>
        /// One Euro filter on the tape pointer before it is used: the eye -> tip line magnifies the tip's shake (a game on
        /// 30 Nov: the tape pointer shook 2.5 times as much as the arm pointer on the same moves). Cutoff while still (Hz)
        /// and its rise per m/s on the TV; 0 = no filter of its own (only the final one).
        /// </summary>
        public float TapeMinCutoff { get; set; } = 0.6f;

        /// <summary>See <see cref="TapeMinCutoff"/>.</summary>
        public float TapeBeta { get; set; } = 0.7f;

        /// <summary>Frames in a row (near each other) after which a jump counts as real.</summary>
        public int SpikeConfirmFrames { get; set; } = 3;

        /// <summary>When the tape comes back, the pointer slides from where it was to the tape over this long (s).</summary>
        public double ReturnSeconds { get; set; } = 0.2;

        /// <summary>Without a body the last pointer is kept (Hold) this long (s), then None.</summary>
        public double NoBodySeconds { get; set; } = 0.6;

        /// <summary>One Euro filter on the pointer (in meters on the TV, both axes alike): cutoff while still (Hz).</summary>
        public float MinCutoff { get; set; } = 1.0f;

        /// <summary>One Euro filter: cutoff rise (Hz) per m/s of the pointer on the TV.</summary>
        public float Beta { get; set; } = 3.0f;

        /// <summary>One Euro filter: derivative cutoff (Hz).</summary>
        public float DCutoff { get; set; } = 1.0f;

        /// <summary>One Euro filter: a gap longer than this (s) restarts it.</summary>
        public double FilterResetGap { get; set; } = 0.5;
    }

    /// <summary>
    /// The live pointer: where the wand points on the TV, frame by frame, from a <see cref="PointingCalibration"/>.
    /// <para>
    /// While the tape is seen the calibration's tape model aims (Tape). A tape farther than
    /// <see cref="PointingEstimatorOptions.GateDegrees"/> from the forearm's direction is a reflection and is ignored, and
    /// a sudden jump of the tape pointer that the forearm did not make (a spike) is ignored until it lasts
    /// <see cref="PointingEstimatorOptions.SpikeConfirmFrames"/> frames. When the tape is lost, the forearm fallback aims
    /// with the tape's last offset from it kept for <see cref="PointingEstimatorOptions.HoldSeconds"/>, then blending
    /// over <see cref="PointingEstimatorOptions.FadeSeconds"/> to the tape's average offset, kept for
    /// <see cref="PointingEstimatorOptions.KeepMeanSeconds"/> (Hold), then fading to the forearm alone (Arm). The result goes
    /// through a One Euro filter (still = steady, moving = responsive).
    /// </para>
    /// <para>Cheap: no allocations per frame; never throws on missing or NaN joints. Not thread-safe.</para>
    /// </summary>
    public sealed class PointingEstimator
    {
        private readonly PointingCalibration _calibration;
        private readonly PointingEstimatorOptions _options;
        private readonly bool _useTape;
        private readonly Vec3OneEuroFilter _filter;     // the pointer, in meters on the TV (u W, v H, 0)
        private readonly Vec3OneEuroFilter _armFilter;  // the forearm pointer, the same units
        private readonly Vec3OneEuroFilter _tapeFilter; // the tape pointer, the same units (null: TapeMinCutoff 0)
        private readonly float _width, _height;

        private bool _hasFrame;
        private double _lastTime;

        private bool _hasTape;          // a tape pointer was accepted at least once
        private double _lastTapeTime;
        private float _lastTapeU, _lastTapeV;
        private bool _armAtTape;        // the arm pointer was known at the last tape frame
        private float _armAtTapeU, _armAtTapeV;
        private bool _hasOffset;        // tape - arm at the last tape frame
        private float _offsetU, _offsetV;
        private float _meanOffsetU, _meanOffsetV;   // its running average (MeanOffsetSeconds)
        private double _meanOffsetTime;

        private int _spikeCount;        // frames in a row of a jumped tape pointer
        private float _spikeU, _spikeV;

        private bool _returning;        // sliding from the old pointer to the tape after a loss
        private double _returnTime;
        private float _returnU, _returnV;

        private bool _hasRaw;           // the last raw (unfiltered) pointer
        private float _rawU, _rawV;
        private PointingSource _lastSource;
        private double _lastRawTime;

        private PointingOutput _output;
        private bool _hasOutput;
        private double _lastBodyTime;

        /// <summary>A pointer for <paramref name="calibration"/> (kept by reference; do not change it while in use).</summary>
        public PointingEstimator(PointingCalibration calibration, PointingEstimatorOptions options = null)
        {
            _calibration = calibration ?? throw new ArgumentNullException(nameof(calibration));
            _options = options ?? new PointingEstimatorOptions();
            _useTape = AimModels.UsesTape(calibration.Model);
            _width = calibration.Screen.Width > 0.1f ? calibration.Screen.Width : 1.44f;
            _height = calibration.Screen.Height > 0.1f ? calibration.Screen.Height : 0.81f;
            _filter = new Vec3OneEuroFilter(_options.MinCutoff, _options.Beta, _options.DCutoff, _options.FilterResetGap);
            _armFilter = new Vec3OneEuroFilter(_options.ArmMinCutoff, _options.ArmBeta, _options.DCutoff, _options.FilterResetGap);
            if (_options.TapeMinCutoff > 0f)
                _tapeFilter = new Vec3OneEuroFilter(_options.TapeMinCutoff, _options.TapeBeta, _options.DCutoff, _options.FilterResetGap);
            Reset();
        }

        /// <summary>The calibration in use.</summary>
        public PointingCalibration Calibration => _calibration;

        /// <summary>The settings.</summary>
        public PointingEstimatorOptions Options => _options;

        /// <summary>The last output.</summary>
        public PointingOutput Last => _output;

        /// <summary>Forgets everything (a new player).</summary>
        public void Reset()
        {
            _hasFrame = false;
            _hasTape = false;
            _armAtTape = false;
            _hasOffset = false;
            _spikeCount = 0;
            _returning = false;
            _hasRaw = false;
            _hasOutput = false;
            _lastSource = PointingSource.None;
            _output = new PointingOutput { Tracked = false, U = 0.5f, V = 0.5f, Source = PointingSource.None };
            _filter.Reset();
            _armFilter.Reset();
            _tapeFilter?.Reset();
        }

        /// <summary>One frame with the player's body (<see cref="AimInput.From"/>).</summary>
        public PointingOutput Update(in AimInput input)
        {
            double time = input.Time;
            if (double.IsNaN(time) || double.IsInfinity(time))
                return _output;
            if (_hasFrame)
            {
                double dt = time - _lastTime;
                if (dt < -_options.FilterResetGap) Reset();      // time jumped back (a replay restarted)
                else if (dt <= 0) return _output;                // duplicate or out-of-order frame
            }
            _hasFrame = true;
            _lastTime = time;
            _lastBodyTime = time;

            bool armOk = _calibration.TryAimForearmLive(input, out float armU, out float armV) && Finite(armU, armV);
            if (armOk)
            {
                Vec3 a = _armFilter.Filter(time, new Vec3(armU * _width, armV * _height, 0f));
                armU = a.X / _width;
                armV = a.Y / _height;
            }

            bool tapeOk = false;
            float tapeU = 0f, tapeV = 0f;
            if (_useTape && input.TapeFound)
            {
                tapeOk = _calibration.TryAimLive(input, out tapeU, out tapeV) && Finite(tapeU, tapeV);
                if (tapeOk && AimInput.Has(input.Elbow) && AimInput.Has(input.Hand) && AimInput.Has(input.TapePoint)
                    && AimModels.AngleDegrees(input.TapePoint - input.Hand, input.Hand - input.Elbow) > _options.GateDegrees)
                    tapeOk = false; // a reflection behind or beside the hand
                if (tapeOk)
                    tapeOk = PassesSpikeGuard(time, tapeU, tapeV, armOk, armU, armV);
            }
            // The spike guard keeps comparing the unfiltered tape (_lastTapeU/V); the pointer uses the filtered one.
            float guardU = tapeU, guardV = tapeV;
            if (tapeOk && _tapeFilter != null)
            {
                Vec3 t = _tapeFilter.Filter(time, new Vec3(tapeU * _width, tapeV * _height, 0f));
                tapeU = t.X / _width;
                tapeV = t.Y / _height;
            }

            float rawU, rawV;
            PointingSource source;
            if (tapeOk)
            {
                bool wasLost = _hasRaw && _lastSource != PointingSource.Tape;
                if (wasLost && _options.ReturnSeconds > 0)
                {
                    _returning = true;
                    _returnTime = time;
                    _returnU = _rawU - tapeU;
                    _returnV = _rawV - tapeV;
                }
                _hasTape = true;
                _lastTapeTime = time;
                _lastTapeU = guardU;
                _lastTapeV = guardV;
                _armAtTape = armOk;
                if (armOk)
                {
                    _armAtTapeU = armU;
                    _armAtTapeV = armV;
                    float du = tapeU - armU, dv = tapeV - armV;
                    if (!_hasOffset)
                    {
                        _meanOffsetU = du;
                        _meanOffsetV = dv;
                    }
                    else
                    {
                        double dt = Math.Min(Math.Max(time - _meanOffsetTime, 0.0), _options.MeanOffsetSeconds);
                        float alpha = _options.MeanOffsetSeconds > 0 ? (float)(1.0 - Math.Exp(-dt / _options.MeanOffsetSeconds)) : 1f;
                        _meanOffsetU += (du - _meanOffsetU) * alpha;
                        _meanOffsetV += (dv - _meanOffsetV) * alpha;
                    }
                    _meanOffsetTime = time;
                    _hasOffset = true;
                    _offsetU = du;
                    _offsetV = dv;
                }
                rawU = tapeU;
                rawV = tapeV;
                if (_returning)
                {
                    double k = 1.0 - (time - _returnTime) / _options.ReturnSeconds;
                    if (k <= 0) _returning = false;
                    else
                    {
                        rawU += (float)(_returnU * k);
                        rawV += (float)(_returnV * k);
                    }
                }
                source = PointingSource.Tape;
            }
            else
            {
                _returning = false;
                double lost = _hasTape ? time - _lastTapeTime : double.PositiveInfinity;
                if (armOk)
                {
                    double hold = _options.HoldSeconds, fade = _options.FadeSeconds;
                    double keep = Math.Max(0.0, _options.KeepMeanSeconds);
                    double end = keep > 0 ? hold + fade + keep + fade : hold + fade;
                    if (_hasOffset && lost <= end)
                    {
                        // last offset -> (fade) -> average offset, kept -> (fade) -> none; without keep: last -> none.
                        float tu = keep > 0 ? _meanOffsetU : 0f, tv = keep > 0 ? _meanOffsetV : 0f;
                        float k1 = lost <= hold ? 1f : (float)Math.Max(0.0, 1.0 - (lost - hold) / Math.Max(fade, 1e-6));
                        float ou = tu + (_offsetU - tu) * k1, ov = tv + (_offsetV - tv) * k1;
                        if (keep > 0 && lost > hold + fade + keep)
                        {
                            float k2 = (float)Math.Max(0.0, 1.0 - (lost - hold - fade - keep) / Math.Max(fade, 1e-6));
                            ou = tu * k2;
                            ov = tv * k2;
                        }
                        rawU = armU + ou;
                        rawV = armV + ov;
                        source = PointingSource.Hold;
                    }
                    else
                    {
                        rawU = armU;
                        rawV = armV;
                        source = PointingSource.Arm;
                    }
                }
                else if (_hasRaw && time - _lastRawTime <= _options.HoldSeconds)
                {
                    rawU = _rawU;
                    rawV = _rawV;
                    source = PointingSource.Hold;
                }
                else
                {
                    return Untracked();
                }
            }

            if (source != PointingSource.Hold || armOk)
                _lastRawTime = time;
            _hasRaw = true;
            _rawU = rawU;
            _rawV = rawV;
            _lastSource = source;
            Vec3 f = _filter.Filter(time, new Vec3(rawU * _width, rawV * _height, 0f));
            _output.U = f.X / _width;
            _output.V = f.Y / _height;
            _output.Tracked = true;
            _output.Source = source;
            _hasOutput = true;
            return _output;
        }

        /// <summary>A frame without the player's body: the last pointer is held for a while (Hold), then None.</summary>
        public PointingOutput NoBody(double time)
        {
            if (double.IsNaN(time) || double.IsInfinity(time))
                return _output;
            if (_hasOutput && time - _lastBodyTime <= _options.NoBodySeconds && time >= _lastBodyTime)
            {
                _output.Tracked = true;
                _output.Source = PointingSource.Hold;
                return _output;
            }
            return Untracked();
        }

        private PointingOutput Untracked()
        {
            _output.Tracked = false;
            _output.Source = PointingSource.None;
            _lastSource = PointingSource.None;
            return _output;
        }

        /// <summary>The spike guard (see the class comment): false while a jumped tape pointer is not yet believed.</summary>
        private bool PassesSpikeGuard(double time, float tapeU, float tapeV, bool armOk, float armU, float armV)
        {
            if (!_hasTape || time - _lastTapeTime > 0.3)
            {
                _spikeCount = 0;
                return true; // nothing recent to compare with
            }
            float expectU = _lastTapeU, expectV = _lastTapeV;
            if (armOk && _armAtTape)
            {
                expectU += armU - _armAtTapeU;
                expectV += armV - _armAtTapeV;
            }
            float w = _calibration.Screen.Width, h = _calibration.Screen.Height;
            float limit = _options.SpikeJumpMeters + (float)(_options.SpikeSpeed * (time - _lastTapeTime));
            if (Meters(tapeU - expectU, tapeV - expectV, w, h) <= limit
                || Meters(tapeU - _lastTapeU, tapeV - _lastTapeV, w, h) <= limit)
            {
                _spikeCount = 0;
                return true;
            }
            if (_spikeCount > 0 && Meters(tapeU - _spikeU, tapeV - _spikeV, w, h) <= _options.SpikeJumpMeters)
                _spikeCount++;
            else
                _spikeCount = 1;
            _spikeU = tapeU;
            _spikeV = tapeV;
            if (_spikeCount >= Math.Max(1, _options.SpikeConfirmFrames))
            {
                _spikeCount = 0;
                return true; // it stayed there: real
            }
            return false;
        }

        private static float Meters(float du, float dv, float w, float h)
        {
            float x = du * w, y = dv * h;
            return (float)Math.Sqrt(x * x + y * y);
        }

        private static bool Finite(float u, float v) =>
            !float.IsNaN(u) && !float.IsInfinity(u) && !float.IsNaN(v) && !float.IsInfinity(v)
            && Math.Abs(u) < 100f && Math.Abs(v) < 100f;
    }
}
