using System;
using System.Collections.Generic;

namespace Wand.Gestures.Synthetic
{
    /// <summary>
    /// Builds realistic synthetic wand pose streams (game space, like the WandEstimator outputs) for
    /// tests and synthetic recordings. Deterministic for a given seed. Chain calls to build a timeline:
    /// <code>
    /// var poses = new GestureSynth(seed: 7).Idle(1.0).Perform(SpellBook.Circle).Idle(0.8).ToList();
    /// </code>
    /// Realism: Gaussian position jitter on every frame, smooth speed-up/slow-down, slower movement in
    /// tight turns (as real hands do), optional wobble, tilt, mirroring and size/speed variation.
    /// </summary>
    public sealed class GestureSynth
    {
        /// <summary>Where the wand tip rests by default: a bit right of, below and in front of the shoulder center.</summary>
        public static readonly Vec3 DefaultRestPosition = new Vec3(0.2f, -0.15f, 0.35f);

        // Nominal gesture sizes, meters.
        public const double ThrustLength = 0.35;
        public const double SwipeLength = 0.45;
        public const double CircleDiameter = 0.4;
        public const double ZigzagWidth = 0.3;
        public const double ZigzagHeight = 0.5;

        private static readonly Vec3 PointerPivot = new Vec3(0.18f, -0.05f, -0.05f); // ~right shoulder, for Direction

        private readonly Random _random;
        private readonly List<WandPose> _poses = new List<WandPose>();
        private Vec3 _position;           // noise-free tip position
        private double _time;             // time of the next frame
        private WandPose _lastGood;       // last tracked pose (held while untracked)
        private bool _hasLastGood;
        private bool _speedValid;         // false after a gap: speed restarts from 0
        private Vec3 _lastNoisy;
        private float _speed;

        public GestureSynth(int seed, double frameRate = 30.0, double startTime = 0.0)
        {
            if (frameRate <= 0) throw new ArgumentOutOfRangeException(nameof(frameRate));
            _random = new Random(seed);
            FrameRate = frameRate;
            _time = startTime;
            _position = DefaultRestPosition;
        }

        public double FrameRate { get; }
        public double FrameTime => 1.0 / FrameRate;

        /// <summary>Standard deviation of the per-axis position jitter added to every frame, meters.</summary>
        public double NoiseStdDev { get; set; } = 0.01;

        /// <summary>Time the next frame will get.</summary>
        public double Time => _time;

        /// <summary>Current noise-free tip position.</summary>
        public Vec3 Position => _position;

        /// <summary>The seeded random source (use it for your own random choices to stay deterministic).</summary>
        public Random Random => _random;

        public IReadOnlyList<WandPose> Poses => _poses;

        public List<WandPose> ToList() => new List<WandPose>(_poses);

        /// <summary>Moves the noise-free tip without producing frames (sets where the next gesture starts).</summary>
        public GestureSynth StartAt(Vec3 position)
        {
            _position = position;
            return this;
        }

        /// <summary>Holds the wand still (with jitter).</summary>
        public GestureSynth Idle(double seconds)
        {
            int frames = (int)Math.Round(seconds * FrameRate);
            for (int i = 0; i < frames; i++)
                Emit(true);
            return this;
        }

        /// <summary>Wand hand not tracked: frames with Tracked = false that repeat the last good values.</summary>
        public GestureSynth Untracked(double seconds)
        {
            int frames = (int)Math.Round(seconds * FrameRate);
            for (int i = 0; i < frames; i++)
                Emit(false);
            return this;
        }

        /// <summary>Sensor stall: no frames at all for this long.</summary>
        public GestureSynth Gap(double seconds)
        {
            _time += seconds;
            _speedValid = false;
            return this;
        }

        /// <summary>A straight move by <paramref name="delta"/> with a bell-shaped speed profile (e.g. a twitch).</summary>
        public GestureSynth Move(Vec3 delta, double seconds)
        {
            if (!(seconds > 0)) throw new ArgumentOutOfRangeException(nameof(seconds));
            var path = new List<Vec3> { Vec3.Zero, delta };
            Follow(PathMath.Resample(path, 50), seconds, 0.5, double.PositiveInfinity);
            return this;
        }

        /// <summary>
        /// A move along a curved path with a bell-shaped speed profile, e.g. raising the arm in an arc.
        /// <paramref name="path"/> is relative to the current position (its first point is normally Zero).
        /// </summary>
        public GestureSynth MoveAlong(IReadOnlyList<Vec3> path, double seconds)
        {
            if (path == null || path.Count < 2) throw new ArgumentException("a path needs at least 2 points", nameof(path));
            if (!(seconds > 0)) throw new ArgumentOutOfRangeException(nameof(seconds));
            Follow(PathMath.Resample(path, 50), seconds, 0.5, double.PositiveInfinity);
            return this;
        }

        /// <summary>
        /// Slow wandering around the current position for <paramref name="seconds"/>; the noise-free tip
        /// speed never exceeds <paramref name="maxSpeed"/> (m/s). Brief stops between legs.
        /// </summary>
        public GestureSynth Drift(double seconds, double maxSpeed = 0.3)
        {
            if (!(maxSpeed > 0)) throw new ArgumentOutOfRangeException(nameof(maxSpeed));
            Vec3 home = _position;
            double end = _time + seconds;
            const double ease = 0.2;
            double averageOverPeak = EaseTable(ease)[EaseSteps]; // mean speed / peak speed of the profile
            while (end - _time >= FrameTime - 1e-9) // stop when not even one more frame fits
            {
                Vec3 target = home + new Vec3((float)Uniform(-0.25, 0.25), (float)Uniform(-0.2, 0.2), (float)Uniform(-0.15, 0.15));
                Vec3 delta = target - _position;
                if (delta.Length < 0.05)
                    continue;
                double peak = maxSpeed * Uniform(0.6, 1.0);
                double duration = delta.Length / (peak * averageOverPeak);
                Follow(PathMath.Resample(new List<Vec3> { Vec3.Zero, delta }, 50), duration, ease, end - _time);
            }
            return this;
        }

        /// <summary>Performs a gesture with random realistic parameters (<see cref="RandomShape"/>).</summary>
        public GestureSynth Perform(string gesture) => Perform(RandomShape(gesture));

        /// <summary>Performs one gesture starting at the current tip position.</summary>
        public GestureSynth Perform(GestureShape shape)
        {
            if (shape == null) throw new ArgumentNullException(nameof(shape));
            if (!(shape.Duration > 0)) throw new ArgumentOutOfRangeException(nameof(shape), "Duration must be > 0");
            Vec3[] path = BuildPath(shape);
            double ease = shape.Ease ?? (shape.Gesture == SpellBook.Thrust || shape.Gesture == SpellBook.SwipeUp ? 0.5 : 0.2);
            Follow(path, shape.Duration, ease, double.PositiveInfinity);
            return this;
        }

        /// <summary>
        /// Random but realistic parameters: scale 0.6-1.5, tilt up to 20 degrees about a random axis, either
        /// direction/side, random circle start, 3-4 zigzag strokes, small bow and wobble. Durations:
        /// thrust 0.2-0.45 s, swipe_up 0.25-0.6 s, circle 0.5-1.2 s, zigzag 0.6-1.4 s.
        /// </summary>
        public GestureShape RandomShape(string gesture)
        {
            var shape = new GestureShape(gesture)
            {
                Scale = Uniform(0.6, 1.5),
                RotationDegrees = Uniform(0, 20),
                RotationAxis = RandomUnitVector(),
                Mirrored = _random.Next(2) == 1,
                StartAngleDegrees = Uniform(0, 360),
                Turns = Uniform(0.95, 1.2),
                Aspect = Uniform(0.8, 1.25),
                Strokes = _random.Next(3, 5),
                Bow = Uniform(-0.08, 0.08),
                BowAngleDegrees = Uniform(0, 360),
                Wobble = Uniform(0, 0.04),
            };
            switch (gesture)
            {
                case SpellBook.Thrust: shape.Duration = Uniform(0.2, 0.45); break;
                case SpellBook.SwipeUp: shape.Duration = Uniform(0.25, 0.6); break;
                case SpellBook.Circle: shape.Duration = Uniform(0.5, 1.2); break;
                default: shape.Duration = Uniform(0.6, 1.4); break;
            }
            return shape;
        }

        /// <summary>A complete short recording: still, one random gesture, still again.</summary>
        public static List<WandPose> Recording(string gesture, int seed)
        {
            var synth = new GestureSynth(seed);
            synth.StartAt(DefaultRestPosition + synth.RandomOffset(0.1));
            return synth.Idle(synth.Uniform(0.5, 1.0)).Perform(gesture).Idle(synth.Uniform(0.6, 1.0)).ToList();
        }

        /// <summary>Random vector with each component in [-size, size].</summary>
        public Vec3 RandomOffset(double size) =>
            new Vec3((float)Uniform(-size, size), (float)Uniform(-size, size), (float)Uniform(-size, size));

        public double Uniform(double min, double max) => min + (max - min) * _random.NextDouble();

        /// <summary>Marks the frames in [from, to) as untracked (holding the last good values), like a lost hand.</summary>
        public static void DropTracking(List<WandPose> poses, double from, double to)
        {
            WandPose? held = null;
            for (int i = 0; i < poses.Count; i++)
            {
                WandPose p = poses[i];
                if (p.Time < from)
                {
                    if (p.Tracked) held = p;
                    continue;
                }
                if (p.Time >= to)
                    break;
                WandPose q = held ?? p;
                q.Time = p.Time;
                q.Tracked = false;
                poses[i] = q;
            }
        }

        /// <summary>Removes the frames in [from, to), like a sensor stall.</summary>
        public static void RemoveFrames(List<WandPose> poses, double from, double to) =>
            poses.RemoveAll(p => p.Time >= from && p.Time < to);

        // ---------------------------------------------------------------- shapes

        /// <summary>Noise-free path of the gesture starting at the origin, meters.</summary>
        private Vec3[] BuildPath(GestureShape s)
        {
            var points = new List<Vec3>();
            double scale = s.Scale;
            switch (s.Gesture)
            {
                case SpellBook.Thrust:
                {
                    double length = ThrustLength * scale;
                    Vec3 side = new Vec3((float)Math.Cos(Deg(s.BowAngleDegrees)), (float)Math.Sin(Deg(s.BowAngleDegrees)), 0f);
                    AddStroke(points, Vec3.Zero, Vec3.Forward * (float)length, side * (float)(s.Bow * length));
                    if (s.ReturnFraction > 0)
                    {
                        Vec3 end = points[points.Count - 1];
                        Vec3 back = end + new Vec3(0f, -0.05f, -1f) * (float)(length * s.ReturnFraction);
                        AddStroke(points, end, back, Vec3.Zero);
                    }
                    break;
                }
                case SpellBook.SwipeUp:
                {
                    double length = SwipeLength * scale;
                    Vec3 side = new Vec3((float)Math.Cos(Deg(s.BowAngleDegrees)), 0f, (float)Math.Sin(Deg(s.BowAngleDegrees)));
                    // The tip swings around the shoulder, so the middle of the sweep is a bit further forward.
                    Vec3 bulge = side * (float)(s.Bow * length) + Vec3.Forward * (float)(0.06 * length);
                    AddStroke(points, Vec3.Zero, Vec3.Up * (float)length, bulge);
                    break;
                }
                case SpellBook.Circle:
                {
                    double rx = CircleDiameter / 2 * scale, ry = rx * s.Aspect;
                    double a0 = Deg(s.StartAngleDegrees);
                    Vec3 start = new Vec3((float)(rx * Math.Cos(a0)), (float)(ry * Math.Sin(a0)), 0f);
                    int n = (int)(120 * Math.Max(0.2, s.Turns));
                    for (int i = 0; i <= n; i++)
                    {
                        double a = a0 + 2 * Math.PI * s.Turns * i / n; // counter-clockwise as the player sees it
                        points.Add(new Vec3((float)(rx * Math.Cos(a)), (float)(ry * Math.Sin(a)), 0f) - start);
                    }
                    break;
                }
                case SpellBook.Zigzag:
                {
                    double w = ZigzagWidth * scale * s.Aspect, h = ZigzagHeight * scale;
                    int strokes = Math.Max(2, s.Strokes);
                    var corners = new List<Vec3>();
                    for (int i = 0; i <= strokes; i++)
                    {
                        // People never hit the corners exactly: jitter the inner ones a little.
                        bool inner = i > 0 && i < strokes;
                        double x = (i % 2 == 0 ? -w / 2 : w / 2) + (inner ? Uniform(-0.1, 0.1) * w : 0);
                        double y = h / 2 - h * i / strokes + (inner ? Uniform(-0.05, 0.05) * h : 0);
                        corners.Add(new Vec3((float)x, (float)y, 0f));
                    }
                    List<Vec3> rounded = Chaikin(Chaikin(corners)); // rounded corners
                    foreach (Vec3 p in rounded)
                        points.Add(p - rounded[0]);
                    break;
                }
                default:
                    throw new ArgumentException("unknown gesture '" + s.Gesture + "'", nameof(s));
            }

            Vec3[] path = PathMath.Resample(points, 240);
            AddWobble(path, s.Wobble * scale * 0.4);
            if (s.Mirrored)
                path = PathMath.MirrorX(path);
            if (s.RotationDegrees != 0)
            {
                Vec3 axis = s.RotationAxis.Normalized;
                if (axis != Vec3.Zero)
                {
                    for (int i = 0; i < path.Length; i++)
                        path[i] = PathMath.Rotate(path[i], axis, s.RotationDegrees);
                }
            }
            return path;
        }

        /// <summary>Line from a to b whose middle is pushed sideways by <paramref name="bulge"/>.</summary>
        private static void AddStroke(List<Vec3> points, Vec3 a, Vec3 b, Vec3 bulge)
        {
            for (int i = points.Count == 0 ? 0 : 1; i <= 60; i++)
            {
                float u = i / 60f;
                points.Add(Vec3.Lerp(a, b, u) + bulge * (float)Math.Sin(Math.PI * u));
            }
        }

        /// <summary>Corner cutting: replaces each corner by two points at 1/4 and 3/4 of its edges.</summary>
        private static List<Vec3> Chaikin(List<Vec3> points)
        {
            var result = new List<Vec3> { points[0] };
            for (int i = 0; i < points.Count - 1; i++)
            {
                if (i > 0) result.Add(Vec3.Lerp(points[i], points[i + 1], 0.25f));
                if (i < points.Count - 2) result.Add(Vec3.Lerp(points[i], points[i + 1], 0.75f));
            }
            result.Add(points[points.Count - 1]);
            return result;
        }

        /// <summary>Adds a smooth random deviation (two slow sine waves per axis), zero at the start.</summary>
        private void AddWobble(Vec3[] path, double amplitude)
        {
            if (amplitude <= 0)
                return;
            var phase = new double[6];
            var freq = new double[6];
            for (int k = 0; k < 6; k++)
            {
                phase[k] = Uniform(0, 2 * Math.PI);
                freq[k] = Uniform(0.5, 2.0);
            }
            for (int i = 0; i < path.Length; i++)
            {
                double u = (double)i / (path.Length - 1);
                var w = new double[3];
                for (int axis = 0; axis < 3; axis++)
                {
                    for (int k = axis * 2; k < axis * 2 + 2; k++)
                        w[axis] += Math.Sin(2 * Math.PI * freq[k] * u + phase[k]) - Math.Sin(phase[k]);
                    w[axis] *= amplitude / 2;
                }
                path[i] = path[i] + new Vec3((float)w[0], (float)w[1], (float)w[2]);
            }
        }

        // ---------------------------------------------------------------- timing

        /// <summary>
        /// Moves the tip along <paramref name="path"/> (relative to the current position) in
        /// <paramref name="duration"/> seconds, emitting frames; stops early after <paramref name="maxTime"/>.
        /// Speed: smooth start/stop (<paramref name="ease"/>) and slower in tight turns (speed ~ curvature^-1/3).
        /// </summary>
        private void Follow(Vec3[] path, double duration, double ease, double maxTime)
        {
            Vec3 origin = _position;
            double[] shapeTime = ShapeTime(path);
            double[] easeTable = EaseTable(ease);
            double total = shapeTime[shapeTime.Length - 1];

            // Frames keep the exact duration (the last one lands on the end), so speeds are exactly as asked.
            int frames = Math.Max(1, (int)Math.Ceiling(duration * FrameRate - 1e-6));
            for (int f = 1; f <= frames; f++)
            {
                double t = Math.Min(1.0, f * FrameTime / duration); // 0..1 through the movement
                if (f * FrameTime > maxTime + 1e-9)
                    return;
                double progress = Interpolate(easeTable, t) / easeTable[EaseSteps];
                _position = origin + PointAtTime(path, shapeTime, progress * total);
                Emit(true);
            }
        }

        private const int EaseSteps = 400;

        /// <summary>Cumulative movement for a speed profile that ramps up/down over the first/last ease fraction.</summary>
        private static double[] EaseTable(double ease)
        {
            ease = Math.Max(0.01, Math.Min(0.5, ease));
            var table = new double[EaseSteps + 1];
            for (int i = 1; i <= EaseSteps; i++)
            {
                double u = (i - 0.5) / EaseSteps;
                double v = SmoothStep(u / ease) * SmoothStep((1 - u) / ease);
                table[i] = table[i - 1] + v / EaseSteps;
            }
            return table;
        }

        private static double SmoothStep(double x)
        {
            x = x < 0 ? 0 : x > 1 ? 1 : x;
            return x * x * (3 - 2 * x);
        }

        private static double Interpolate(double[] table, double u)
        {
            double x = u * (table.Length - 1);
            int i = Math.Min(table.Length - 2, (int)x);
            return table[i] + (table[i + 1] - table[i]) * (x - i);
        }

        /// <summary>
        /// Time to reach each path point at "natural" speed: hands slow down in tight turns
        /// (speed ~ curvature^-1/3, the two-thirds power law), smoothed over a few cm of path.
        /// </summary>
        private static double[] ShapeTime(Vec3[] path)
        {
            int n = path.Length;
            var curvature = new double[n];
            for (int i = 1; i < n - 1; i++)
            {
                Vec3 a = path[i] - path[i - 1], b = path[i + 1] - path[i];
                double la = a.Length, lb = b.Length;
                if (la < 1e-9 || lb < 1e-9)
                    continue;
                double cos = Math.Max(-1, Math.Min(1, Vec3.Dot(a, b) / (la * lb)));
                curvature[i] = Math.Acos(cos) / ((la + lb) / 2);
            }

            var times = new double[n];
            const double window = 0.03; // m
            const double baseCurvature = 3; // 1/m, keeps straight parts from being infinitely fast
            double arc = 0;
            var arcs = new double[n];
            for (int i = 1; i < n; i++) { arc += Vec3.Distance(path[i - 1], path[i]); arcs[i] = arc; }
            for (int i = 1; i < n; i++)
            {
                // average curvature within +-window of this point
                double sum = 0; int count = 0;
                for (int k = 0; k < n; k++)
                {
                    if (Math.Abs(arcs[k] - arcs[i]) <= window) { sum += curvature[k]; count++; }
                }
                double speed = Math.Pow(sum / Math.Max(1, count) + baseCurvature, -1.0 / 3.0);
                times[i] = times[i - 1] + (arcs[i] - arcs[i - 1]) / speed;
            }
            if (times[n - 1] <= 0)
            {
                for (int i = 0; i < n; i++) times[i] = (double)i / Math.Max(1, n - 1);
            }
            return times;
        }

        private static Vec3 PointAtTime(Vec3[] path, double[] times, double t)
        {
            if (t <= 0) return path[0];
            int last = path.Length - 1;
            if (t >= times[last]) return path[last];
            int lo = 0, hi = last;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (times[mid] <= t) lo = mid; else hi = mid;
            }
            double span = times[hi] - times[lo];
            float u = span > 1e-12 ? (float)((t - times[lo]) / span) : 0f;
            return Vec3.Lerp(path[lo], path[hi], u);
        }

        // ---------------------------------------------------------------- frames

        private void Emit(bool tracked)
        {
            WandPose pose;
            if (tracked)
            {
                Vec3 noisy = _position + new Vec3(Gaussian(), Gaussian(), Gaussian()) * (float)NoiseStdDev;
                // Smoothed speed like an estimator would report (the segmenter measures its own).
                if (_speedValid)
                {
                    float raw = (noisy - _lastNoisy).Length / (float)FrameTime;
                    _speed += 0.4f * (raw - _speed);
                }
                else
                {
                    _speed = 0f;
                }
                _speedValid = true;
                _lastNoisy = noisy;

                Vec3 direction = (noisy - PointerPivot).Normalized;
                if (direction == Vec3.Zero) direction = Vec3.Forward;
                pose = new WandPose
                {
                    Time = _time,
                    Tracked = true,
                    Position = noisy,
                    Direction = direction,
                    ScreenX = Clamp01(0.5f + 1.2f * direction.X),
                    ScreenY = Clamp01(0.5f + 1.2f * direction.Y),
                    Speed = _speed,
                };
                _lastGood = pose;
                _hasLastGood = true;
            }
            else
            {
                pose = _hasLastGood ? _lastGood : new WandPose { Position = _position, Direction = Vec3.Forward, ScreenX = 0.5f, ScreenY = 0.5f };
                pose.Time = _time;
                pose.Tracked = false;
                _speedValid = false;
            }
            _poses.Add(pose);
            _time += FrameTime;
        }

        private float Gaussian()
        {
            // Box-Muller
            double u1 = 1.0 - _random.NextDouble(), u2 = _random.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2));
        }

        private Vec3 RandomUnitVector()
        {
            while (true)
            {
                var v = new Vec3((float)Uniform(-1, 1), (float)Uniform(-1, 1), (float)Uniform(-1, 1));
                float len = v.Length;
                if (len > 0.1f && len <= 1f)
                    return v / len;
            }
        }

        private static double Deg(double degrees) => degrees * Math.PI / 180.0;

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
