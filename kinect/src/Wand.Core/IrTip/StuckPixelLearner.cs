using System;

namespace Wand.Core.IrTip
{
    /// <summary>
    /// Learns the sensor pixels that are (nearly) always saturated: a pixel saturated in at least share * window of
    /// the last window frames is stuck. Its neighbours do not matter, so a static reflection that is saturated just as
    /// often is masked as well. Exact sliding window: each frame's saturated pixels are remembered (sparse: usually a
    /// few dozen) and taken back out of the per-pixel counts when the frame leaves the window. No allocations once the
    /// per-frame lists have grown to the largest frame seen. The detector takes a moving tip spot back out of the latest
    /// frame (<see cref="RemoveFromLatest"/>), so a tape held still is not learned.
    /// </summary>
    internal sealed class StuckPixelLearner
    {
        /// <summary>
        /// At most this many saturated pixels of one frame are counted (in image order). A frame with more is
        /// pathological (something white right in front of the sensor); its other pixels are simply not counted.
        /// </summary>
        internal const int MaxRememberedPerFrame = 8192;

        private readonly int[] _counts;      // saturated frames per pixel within the window
        private readonly int[][] _history;   // per frame slot: the pixels counted for it
        private readonly int[] _historyLength;
        private readonly int _window;
        private readonly int _threshold;
        private int _next;                   // slot of the next frame
        private int _filled;                 // frames in the window so far

        public StuckPixelLearner(int pixelCount, int window, float share)
        {
            bool enabled = window > 0 && share > 0f && share <= 1f;
            _window = enabled ? window : 0;
            _threshold = enabled ? Math.Max(1, (int)Math.Ceiling(share * (double)window - 1e-6)) : int.MaxValue;
            _counts = new int[pixelCount];
            _history = new int[_window][];
            _historyLength = new int[_window];
            for (int i = 0; i < _window; i++)
                _history[i] = new int[32];
        }

        /// <summary>Pixels that are stuck now.</summary>
        public int StuckCount { get; private set; }

        /// <summary>Frames needed (saturated) before a pixel counts as stuck; int.MaxValue when the learner is off.</summary>
        public int Threshold => _threshold;

        public bool IsStuck(int index) => _counts[index] >= _threshold;

        /// <summary>Adds one frame: <paramref name="count"/> saturated pixel indices from <paramref name="pixels"/>.</summary>
        public void Add(int[] pixels, int count)
        {
            if (_window == 0)
                return;

            int slot = _next;
            if (_filled == _window)
            {
                // The oldest frame leaves the window.
                int[] old = _history[slot];
                int oldLength = _historyLength[slot];
                for (int k = 0; k < oldLength; k++)
                {
                    int index = old[k];
                    int c = _counts[index];
                    if (c == _threshold)
                        StuckCount--;
                    _counts[index] = c - 1;
                }
            }
            else
            {
                _filled++;
            }

            int remembered = Math.Min(count, MaxRememberedPerFrame);
            if (_history[slot].Length < remembered)
            {
                // With headroom, so that a frame with a few more pixels than the last does not grow it again.
                int capacity = Math.Max(remembered + remembered / 2, 2 * _history[slot].Length);
                _history[slot] = new int[Math.Min(MaxRememberedPerFrame, capacity)];
            }
            int[] list = _history[slot];
            for (int k = 0; k < remembered; k++)
            {
                int index = pixels[k];
                list[k] = index;
                int c = _counts[index] + 1;
                _counts[index] = c;
                if (c == _threshold)
                    StuckCount++;
            }
            _historyLength[slot] = remembered;
            _next = slot + 1 == _window ? 0 : slot + 1;
        }

        /// <summary>
        /// Takes pixels back out of the latest frame's counts, as if they had not been saturated in it (the detector's
        /// tip spot, see <see cref="IrTipDetector"/>). <paramref name="pixels"/>[start .. start + count) are pixel indices;
        /// the segment is sorted in place. Pixels the latest frame did not count are ignored.
        /// </summary>
        public void RemoveFromLatest(int[] pixels, int start, int count)
        {
            if (_window == 0 || _filled == 0 || count <= 0)
                return;
            Array.Sort(pixels, start, count);

            int slot = _next == 0 ? _window - 1 : _next - 1;
            int[] list = _history[slot];
            int length = _historyLength[slot];
            int read = 0, write = 0, remove = start, end = start + count;
            while (read < length)
            {
                int index = list[read++];
                while (remove < end && pixels[remove] < index)
                    remove++;
                if (remove < end && pixels[remove] == index)
                {
                    int c = _counts[index];
                    if (c == _threshold)
                        StuckCount--;
                    _counts[index] = c - 1;
                    continue;
                }
                list[write++] = index;
            }
            _historyLength[slot] = write;
        }
    }
}
