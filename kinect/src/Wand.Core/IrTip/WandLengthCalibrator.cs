using System;

namespace Wand.Core.IrTip
{
    /// <summary>
    /// The wand length from the image: a high percentile of the samples of the latest found frames, clamped. A sample is
    /// the hand's distance from the tape's camera ray (see <see cref="IrTipDetector.RayDistance"/>): never more than the
    /// wand's length, and equal to it when the wand is square to the ray, so the longest samples are the wand's length.
    /// Keeps a ring of the samples and a sorted copy (insert and remove by binary search), so every update is exact and
    /// allocation-free.
    /// </summary>
    internal sealed class WandLengthCalibrator
    {
        private readonly float[] _ring;      // the samples in arrival order
        private readonly float[] _sorted;    // the same samples, ascending; the first _count entries are used
        private readonly float _percentile;
        private readonly int _minSamples;
        private readonly float _min, _max;
        private int _count;
        private int _next;                   // ring slot of the next sample (the oldest one once the ring is full)

        public WandLengthCalibrator(int capacity, int minSamples, float percentile, float initial, float min, float max)
        {
            capacity = Math.Max(1, capacity);
            _ring = new float[capacity];
            _sorted = new float[capacity];
            _minSamples = Math.Max(1, Math.Min(minSamples, capacity));
            _percentile = Math.Max(0f, Math.Min(1f, percentile));
            _min = min;
            _max = Math.Max(min, max);
            Length = initial;
        }

        /// <summary>The wand length now: the initial one until there are enough samples.</summary>
        public float Length { get; private set; }

        /// <summary>Samples in the window.</summary>
        public int Count => _count;

        public void Add(float sample)
        {
            if (float.IsNaN(sample) || float.IsInfinity(sample))
                return;

            if (_count == _ring.Length)
            {
                // The oldest sample leaves: take it out of the sorted copy.
                int old = Array.BinarySearch(_sorted, 0, _count, _ring[_next]);
                if (old < 0)
                    old = _count - 1; // cannot happen (every sample in the ring is in the sorted copy); stay in bounds anyway
                Array.Copy(_sorted, old + 1, _sorted, old, _count - old - 1);
                _count--;
            }

            int at = Array.BinarySearch(_sorted, 0, _count, sample);
            if (at < 0)
                at = ~at;
            Array.Copy(_sorted, at, _sorted, at + 1, _count - at);
            _sorted[at] = sample;
            _count++;

            _ring[_next] = sample;
            _next = _next + 1 == _ring.Length ? 0 : _next + 1;

            if (_count >= _minSamples)
            {
                int index = Math.Min(_count - 1, (int)(_percentile * _count));
                float value = _sorted[index];
                Length = value < _min ? _min : value > _max ? _max : value;
            }
        }
    }
}
