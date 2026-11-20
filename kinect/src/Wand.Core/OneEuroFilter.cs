using System;

namespace Wand.Core
{
    /// <summary>
    /// One Euro filter (Casiez, Roussel and Vogel, CHI 2012) for a single value: an adaptive
    /// low-pass filter that smooths strongly while the signal is still (removes jitter) and
    /// follows quickly while it moves (little lag).
    /// <para>
    /// Robustness for the flaky Kinect: samples with dt &lt;= 0 (duplicate or out-of-order frames)
    /// are skipped, NaN/Infinity samples are skipped, and when the time since the previous sample
    /// is larger than <see cref="ResetGap"/> (a stall, or time jumping backwards when a replay
    /// restarts) the filter starts over from the new sample instead of sliding from stale state.
    /// </para>
    /// </summary>
    public sealed class OneEuroFilter
    {
        /// <summary>Cutoff frequency (Hz) while the signal is still. Lower = smoother but more lag.</summary>
        public float MinCutoff { get; set; } = 1.0f;

        /// <summary>How much the cutoff rises per unit/s of speed. Higher = less lag on fast moves.</summary>
        public float Beta { get; set; } = 0.0f;

        /// <summary>Cutoff frequency (Hz) of the derivative estimate that drives the adaptation.</summary>
        public float DCutoff { get; set; } = 1.0f;

        /// <summary>Seconds without samples after which the filter re-initializes.</summary>
        public double ResetGap { get; set; } = 0.5;

        private bool _initialized;
        private double _lastTime;
        private float _value;      // filtered
        private float _lastRaw;    // previous input, for the derivative (as in the reference implementation)
        private float _derivative;

        public OneEuroFilter() { }

        public OneEuroFilter(float minCutoff, float beta, float dCutoff = 1.0f, double resetGap = 0.5)
        {
            MinCutoff = minCutoff;
            Beta = beta;
            DCutoff = dCutoff;
            ResetGap = resetGap;
        }

        /// <summary>True once the filter has accepted a sample (false again after <see cref="Reset"/>).</summary>
        public bool IsInitialized => _initialized;

        /// <summary>The latest filtered value.</summary>
        public float Value => _value;

        /// <summary>The latest smoothed derivative (units per second).</summary>
        public float Derivative => _derivative;

        /// <summary>Feeds one sample taken at <paramref name="time"/> seconds; returns the filtered value.</summary>
        public float Filter(double time, float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || double.IsNaN(time) || double.IsInfinity(time))
                return _value;

            double dt = time - _lastTime;
            if (_initialized && Math.Abs(dt) <= ResetGap)
            {
                if (dt <= 0)
                    return _value;

                float rawDerivative = (float)((value - _lastRaw) / dt);
                _derivative += SmoothingFactor(dt, DCutoff) * (rawDerivative - _derivative);
                double cutoff = MinCutoff + Beta * Math.Abs(_derivative);
                _value += SmoothingFactor(dt, cutoff) * (value - _value);
            }
            else
            {
                // First sample, or a gap too long to bridge: start over from this sample.
                _value = value;
                _derivative = 0f;
                _initialized = true;
            }

            _lastRaw = value;
            _lastTime = time;
            return _value;
        }

        public void Reset()
        {
            _initialized = false;
            _value = 0f;
            _lastRaw = 0f;
            _derivative = 0f;
        }

        /// <summary>
        /// Exponential smoothing factor of a first-order low-pass filter with the given cutoff (Hz)
        /// for a sample interval dt (s): alpha = r / (r + 1) with r = 2*pi*cutoff*dt.
        /// </summary>
        internal static float SmoothingFactor(double dt, double cutoff)
        {
            double r = 2.0 * Math.PI * Math.Max(cutoff, 1e-4) * dt;
            return (float)(r / (r + 1.0));
        }
    }
}
