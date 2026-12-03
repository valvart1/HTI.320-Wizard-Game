using System;
using System.Collections.Generic;

namespace Wand.Gestures
{
    /// <summary>
    /// Watches a movement's path as it grows and says when it has drawn one closed loop (<see cref="ClosedLoopOptions"/>).
    /// Feed the (averaged) tip positions in order with <see cref="Add"/>; <see cref="Reset"/> for a new movement. The path is
    /// taken in the screen plane (x, y) and followed at points <see cref="ClosedLoopOptions.Step"/> apart. Each new point is
    /// the end of the candidate loop: walking back from it, the shortest stretch that turns one way through
    /// <see cref="ClosedLoopOptions.TurnDegrees"/> decides. A twin of the Python tuning script (study/loop/loop.py).
    /// </summary>
    public sealed class ClosedLoopDetector
    {
        private readonly ClosedLoopOptions _options;
        private readonly List<double> _x = new List<double>(), _y = new List<double>();
        private readonly List<double> _heading = new List<double>(); // _heading[k]: from point k to point k+1
        private readonly List<double> _turn = new List<double>();    // _turn[k]: degrees at point k+1

        public ClosedLoopDetector(ClosedLoopOptions options)
        {
            _options = options ?? new ClosedLoopOptions();
        }

        /// <summary>The loop's size when <see cref="Add"/> last said true: its smaller side, meters.</summary>
        public double LoopSize { get; private set; }

        public void Reset()
        {
            _x.Clear();
            _y.Clear();
            _heading.Clear();
            _turn.Clear();
            LoopSize = 0;
        }

        /// <summary>The next position of the path. True when the path has just closed a loop.</summary>
        public bool Add(Vec3 position)
        {
            double x = position.X, y = position.Y;
            int n = _x.Count;
            if (n > 0)
            {
                double dx = x - _x[n - 1], dy = y - _y[n - 1];
                if (dx * dx + dy * dy < _options.Step * _options.Step)
                    return false;
                double h = Math.Atan2(dy, dx);
                if (_heading.Count > 0)
                    _turn.Add(Wrap(h - _heading[_heading.Count - 1]) * 180.0 / Math.PI);
                _heading.Add(h);
            }
            _x.Add(x);
            _y.Add(y);
            return _x.Count >= 6 && Check();
        }

        private bool Check()
        {
            double pos = 0, neg = 0, sharp = 0;
            for (int m = _turn.Count - 1; m >= 0; m--)
            {
                double t = _turn[m];
                if (t > 0) pos += t; else neg -= t;
                if (Math.Abs(t) > _options.SharpStepDegrees)
                    sharp += Math.Abs(t);
                double net = pos - neg;
                if (Math.Abs(net) < _options.TurnDegrees)
                    continue;
                // the shortest stretch that turned far enough: points m .. last
                return IsLoop(m, net > 0 ? neg : pos, sharp, pos + neg);
            }
            return false;
        }

        private bool IsLoop(int first, double reverse, double sharp, double turning)
        {
            int last = _x.Count - 1;
            double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
            for (int k = first; k <= last; k++)
            {
                minX = Math.Min(minX, _x[k]); maxX = Math.Max(maxX, _x[k]);
                minY = Math.Min(minY, _y[k]); maxY = Math.Max(maxY, _y[k]);
            }
            double w = maxX - minX, h = maxY - minY, small = Math.Min(w, h), large = Math.Max(w, h);
            if (reverse > _options.MaxReverseDegrees || small < _options.MinSize || small < _options.MinAspect * large)
                return false;
            if (sharp > _options.MaxSharpShare * turning)
                return false;

            // closed: the newest point came back near the loop's first quarter
            int count = last - first + 1, quarter = Math.Max(2, count / 4);
            double gap = double.MaxValue;
            for (int k = first; k < first + quarter && k <= last; k++)
                gap = Math.Min(gap, Math.Sqrt((_x[k] - _x[last]) * (_x[k] - _x[last]) + (_y[k] - _y[last]) * (_y[k] - _y[last])));
            if (gap > _options.MaxGap * large)
                return false;

            // corners: two neighbouring steps turning sharply together (a corner counts once)
            int corners = 0;
            int turns = _turn.Count - first; // the loop's turns: _turn[first ..]
            if (turns == 1)
            {
                if (Math.Abs(_turn[first]) > _options.CornerDegrees) corners++;
            }
            else
            {
                for (int q = 0; q < turns - 1; )
                {
                    if (Math.Abs(_turn[first + q] + _turn[first + q + 1]) > _options.CornerDegrees) { corners++; q += 3; }
                    else q++;
                }
            }
            if (corners > _options.MaxCorners)
                return false;
            if (small < _options.BigSize && Fullness(first, last) < _options.MinFullness)
                return false;

            LoopSize = small;
            return true;
        }

        /// <summary>The area points first..last enclose (closed back to the first) over the area of their convex hull.</summary>
        private double Fullness(int first, int last)
        {
            int n = last - first + 1;
            double area = 0;
            for (int k = 0; k < n; k++)
            {
                int a = first + k, b = first + (k + 1) % n;
                area += _x[a] * _y[b] - _x[b] * _y[a];
            }
            area = Math.Abs(area) / 2;

            // the convex hull (monotone chain)
            var pts = new List<KeyValuePair<double, double>>(n);
            for (int k = first; k <= last; k++)
                pts.Add(new KeyValuePair<double, double>(_x[k], _y[k]));
            pts.Sort((p, q) => p.Key != q.Key ? p.Key.CompareTo(q.Key) : p.Value.CompareTo(q.Value));
            var hull = new List<KeyValuePair<double, double>>(2 * n);
            for (int pass = 0; pass < 2; pass++)
            {
                int start = hull.Count;
                for (int k = 0; k < n; k++)
                {
                    var p = pts[pass == 0 ? k : n - 1 - k];
                    while (hull.Count >= start + 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0)
                        hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count - 1); // the last point of each chain is the first of the other
            }
            double hullArea = 0;
            for (int k = 0; k < hull.Count; k++)
            {
                var a = hull[k];
                var b = hull[(k + 1) % hull.Count];
                hullArea += a.Key * b.Value - b.Key * a.Value;
            }
            hullArea = Math.Abs(hullArea) / 2;
            return hullArea > 1e-9 ? area / hullArea : 0;
        }

        private static double Cross(KeyValuePair<double, double> o, KeyValuePair<double, double> a, KeyValuePair<double, double> b) =>
            (a.Key - o.Key) * (b.Value - o.Value) - (a.Value - o.Value) * (b.Key - o.Key);

        private static double Wrap(double a)
        {
            while (a > Math.PI) a -= 2 * Math.PI;
            while (a < -Math.PI) a += 2 * Math.PI;
            return a;
        }
    }
}
