using System;

namespace Wand.Core
{
    /// <summary>
    /// One Euro filter for a 3D point or direction. Same rules as <see cref="OneEuroFilter"/>
    /// (dt &lt;= 0 skipped, re-initialize after <see cref="ResetGap"/>).
    /// <para>
    /// Unlike three independent scalar filters, all axes share one cutoff driven by the speed of
    /// the whole vector. That keeps the smoothing isotropic: a diagonal movement is not bent
    /// because one axis happens to move faster than another.
    /// </para>
    /// </summary>
    public sealed class Vec3OneEuroFilter
    {
        /// <summary>Cutoff frequency (Hz) while the signal is still.</summary>
        public float MinCutoff { get; set; } = 1.0f;

        /// <summary>How much the cutoff rises per unit/s of speed (vector magnitude).</summary>
        public float Beta { get; set; } = 0.0f;

        /// <summary>Cutoff frequency (Hz) of the velocity estimate.</summary>
        public float DCutoff { get; set; } = 1.0f;

        /// <summary>Seconds without samples after which the filter re-initializes.</summary>
        public double ResetGap { get; set; } = 0.5;

        private bool _initialized;
        private double _lastTime;
        private Vec3 _value;      // filtered
        private Vec3 _lastRaw;    // previous input, for the derivative
        private Vec3 _derivative;

        public Vec3OneEuroFilter() { }

        public Vec3OneEuroFilter(float minCutoff, float beta, float dCutoff = 1.0f, double resetGap = 0.5)
        {
            MinCutoff = minCutoff;
            Beta = beta;
            DCutoff = dCutoff;
            ResetGap = resetGap;
        }

        public bool IsInitialized => _initialized;

        /// <summary>The latest filtered vector.</summary>
        public Vec3 Value => _value;

        /// <summary>The latest smoothed velocity (units per second).</summary>
        public Vec3 Derivative => _derivative;

        /// <summary>Feeds one sample taken at <paramref name="time"/> seconds; returns the filtered vector.</summary>
        public Vec3 Filter(double time, Vec3 value)
        {
            if (!value.IsFinite || double.IsNaN(time) || double.IsInfinity(time))
                return _value;

            double dt = time - _lastTime;
            if (_initialized && Math.Abs(dt) <= ResetGap)
            {
                if (dt <= 0)
                    return _value;

                Vec3 rawDerivative = (value - _lastRaw) / (float)dt;
                _derivative += (rawDerivative - _derivative) * OneEuroFilter.SmoothingFactor(dt, DCutoff);
                double cutoff = MinCutoff + Beta * _derivative.Length;
                _value += (value - _value) * OneEuroFilter.SmoothingFactor(dt, cutoff);
            }
            else
            {
                // First sample, or a gap too long to bridge: start over from this sample.
                _value = value;
                _derivative = Vec3.Zero;
                _initialized = true;
            }

            _lastRaw = value;
            _lastTime = time;
            return _value;
        }

        public void Reset()
        {
            _initialized = false;
            _value = Vec3.Zero;
            _lastRaw = Vec3.Zero;
            _derivative = Vec3.Zero;
        }
    }
}
