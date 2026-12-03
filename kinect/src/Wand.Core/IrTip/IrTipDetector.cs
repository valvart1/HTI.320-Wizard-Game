using System;

namespace Wand.Core.IrTip
{
    /// <summary>
    /// Finds the real wand's tip, a piece of retroreflective tape, in the Kinect's infrared image, and places it in 3D.
    /// <para>
    /// The rule, per frame (measured with a probe, see <see cref="IrTipOptions"/>):
    /// the tape saturates the sensor, so only pixels at least <see cref="IrTipOptions.SaturatedLevel"/> count;
    /// stuck pixels (saturated in nearly every frame, learned at run time) are skipped;
    /// the rest form spots (8-connected). A spot's tip pixel is its far end: the mean of its pixels within
    /// <see cref="IrTipOptions.FarEndBand"/> of its pixel farthest from the hand in the image, so a band of tape wrapped
    /// round the end of the wand, or an end cap, gives the wand's end and not the middle of the band (a small spot gives
    /// its centre, see <see cref="IrTipOptions.FarEndBand"/>). A spot is a candidate when its tip pixel is
    /// <see cref="IrTipOptions.MinReach"/>..<see cref="IrTipOptions.MaxReach"/> from the hand in the image (at the
    /// hand's depth), its centre is not within <see cref="IrTipOptions.EyeRadius"/> of the Head joint (glasses), and it
    /// is not larger than <see cref="IrTipOptions.MaxBlobArea"/>. While the previous tip is at most
    /// <see cref="IrTipOptions.ContinuitySeconds"/> old, the candidate whose tip pixel is nearest to the previous one
    /// wins, unless even that one jumped more than <see cref="IrTipOptions.MaxJump"/> (then nothing is found this frame);
    /// otherwise the largest candidate wins. Continuity is measured in the image at the hand's depth like the reach, so a
    /// jump of the Kinect's hand joint (common when the wand points at the sensor) does not throw away a steady tape
    /// spot, and on the far end, so a band that is partly hidden for a moment (only the cap seen) is still the same tip.
    /// </para>
    /// <para>
    /// 3D: the depth at the tape's own pixels is mostly invalid and the pixels around a thin tip read the wall behind
    /// it, so the tip comes from the camera ray through the tip pixel and the wand's length: the point on the ray at
    /// <see cref="WandLength"/> from the hand, the root nearer to the camera (players face the screen and the sensor);
    /// if the ray passes farther than that from the hand, the ray's closest point to the hand.
    /// </para>
    /// <para>
    /// The wand length is <see cref="IrTipOptions.FixedWandLength"/>, or calibrated: the
    /// <see cref="IrTipOptions.CalibrationPercentile"/> of the hand's distance from the tip pixel's camera ray
    /// (<see cref="RayDistance"/>) over the last <see cref="IrTipOptions.CalibrationFrames"/> found frames that continue
    /// the tracked spot and whose spot (its centre) moved at least <see cref="IrTipOptions.CalibrationMinMotion"/> (a
    /// reflection in the room stands still, so it cannot pull the length up to the reach gate; its far end can shift a
    /// little with the hand joint, its centre cannot), clamped to
    /// <see cref="IrTipOptions.MinWandLength"/>..<see cref="IrTipOptions.MaxWandLength"/>, starting at
    /// <see cref="IrTipOptions.InitialWandLength"/>. The tape is on that ray at the wand's length from the hand, so the
    /// ray distance is never more than the wand's length (but for hand-joint noise) and equals it when the wand is square
    /// to the ray. The hand-to-tip distance in the image at the hand's depth (<see cref="IrTipObservation.ImpliedLength"/>,
    /// the reach gate's measure) is not: a tip nearer the camera than the hand looks longer there, so with the tip pixel at
    /// the wand's real end it calibrated a synthetic 0.40 m wand 0.5-3.6 cm long (2.5 m to 1.2 m from the sensor), and a
    /// length too long puts the tip of a wand held square to the ray toward the camera (2.5% too long: 13 degrees).
    /// </para>
    /// <para>
    /// Stuck pixels: every frame's saturated pixels go to the learner, except the found tip's spot when it (its centre)
    /// moved since the previous found tip (<see cref="IrTipOptions.StaticSpotTolerance"/>): a tape held still for a long
    /// time is not learned as stuck pixels, while a stuck pixel that is taken for the tip (it never moves) is still learned.
    /// </para>
    /// <para>
    /// Cost: one pass over the image (the stuck-pixel learner needs all of it), then work only on the saturated
    /// pixels (a second pass over a spot's pixels for its far end, when it is longer than the band and not too large to be
    /// the tape). No allocations per frame once warmed up (the stuck
    /// learner's per-frame lists and the spot list grow to the largest frame seen). Not thread-safe: call it from one
    /// thread.
    /// </para>
    /// </summary>
    public sealed class IrTipDetector
    {
        private const float MinHandDepth = 0.1f; // m; a hand nearer than this is a glitch

        private readonly IrTipOptions _options;
        private readonly int _width, _height, _pixels;
        private readonly ushort _saturatedLevel;
        private readonly float _focal, _eyeRadius, _minReach, _maxReach, _maxBlobArea, _maxJump, _calibrationMinMotion, _staticSpotTolerance;
        private readonly float _farEndBand;  // pixels
        private readonly double _continuitySeconds;
        private readonly float? _fixedLength;

        private readonly StuckPixelLearner _stuck;
        private readonly WandLengthCalibrator _calibration;

        // Per-frame scratch, allocated once.
        private readonly int[] _saturated;   // this frame's saturated pixels (indices), in image order
        private int _saturatedCount;
        private readonly int[] _candidates;  // saturated, not stuck, inside the search box
        private readonly int[] _stack;       // flood fill
        private readonly int[] _mark;        // == _stamp: candidate this frame; == _stamp + 1: already in a spot
        private int _stamp;
        private ushort[] _image;             // the current frame's infrared image (for the spots' peaks)

        // Spots of this frame (grow on demand). Spot s's pixels are _spotPixels[_spotFirst[s] .. _spotFirst[s] + _spotSize[s]).
        private float[] _spotTipX = new float[64], _spotTipY = new float[64];       // the far end (the tip pixel)
        private float[] _spotCenterX = new float[64], _spotCenterY = new float[64]; // the centre (mean of all its pixels)
        private float[] _spotExtent = new float[64];                                // nearest to farthest pixel from the hand, + 1 (px)
        private int[] _spotSize = new int[64], _spotFirst = new int[64];
        private ushort[] _spotPeak = new ushort[64];
        private readonly int[] _spotPixels;

        // Continuity: the previous found tip's tip pixel and its spot's centre.
        private bool _hasPrevious;
        private double _previousTime;
        private float _previousX, _previousY;
        private float _previousCenterX, _previousCenterY;

        // The last found tip's spot centre, however old (did the tip spot move? see the class comment).
        private bool _hasLastTip;
        private float _lastCenterX, _lastCenterY;

        // Counts for TakeStats.
        private int _statFrames, _statFound;

        public IrTipDetector() : this(null) { }

        public IrTipDetector(IrTipOptions options)
        {
            _options = options ?? new IrTipOptions();
            if (_options.Width <= 0 || _options.Height <= 0)
                throw new ArgumentException("IrTipOptions.Width and Height must be positive.", nameof(options));
            if (!(_options.FocalLengthPixels > 0f))
                throw new ArgumentException("IrTipOptions.FocalLengthPixels must be positive.", nameof(options));

            _width = _options.Width;
            _height = _options.Height;
            _pixels = _width * _height;
            _saturatedLevel = _options.SaturatedLevel;
            _focal = _options.FocalLengthPixels;
            _eyeRadius = _options.EyeRadius;
            _minReach = _options.MinReach;
            _maxReach = _options.MaxReach;
            _maxBlobArea = _options.MaxBlobArea;
            _maxJump = _options.MaxJump;
            _continuitySeconds = _options.ContinuitySeconds;
            _calibrationMinMotion = Math.Max(0f, _options.CalibrationMinMotion);
            _staticSpotTolerance = Math.Max(0f, _options.StaticSpotTolerance);
            _farEndBand = _options.FarEndBand >= 0f ? _options.FarEndBand : 0f; // NaN or negative: the farthest pixels alone
            _fixedLength = _options.FixedWandLength.HasValue && _options.FixedWandLength.Value > 0f
                ? _options.FixedWandLength
                : null;

            _stuck = new StuckPixelLearner(_pixels, _options.StuckWindowFrames, _options.StuckShare);
            _calibration = new WandLengthCalibrator(_options.CalibrationFrames, _options.CalibrationMinFrames,
                _options.CalibrationPercentile, _options.InitialWandLength, _options.MinWandLength, _options.MaxWandLength);

            _saturated = new int[_pixels];
            _candidates = new int[_pixels];
            _stack = new int[_pixels];
            _mark = new int[_pixels];
            _spotPixels = new int[_pixels];
            _stamp = 2;
        }

        /// <summary>The settings, as read when the detector was created (later changes have no effect).</summary>
        public IrTipOptions Options => _options;

        /// <summary>The wand length (hand joint to tape, m) the next tip will use.</summary>
        public float WandLength => _fixedLength ?? _calibration.Length;

        /// <summary>Pixels currently known to be stuck (skipped by the search).</summary>
        public int StuckPixelCount => _stuck.StuckCount;

        /// <summary>True when the pixel (x, y) is currently known to be stuck.</summary>
        public bool IsStuckPixel(int x, int y) =>
            x >= 0 && x < _width && y >= 0 && y < _height && _stuck.IsStuck(y * _width + x);

        /// <summary>
        /// Looks for the tape in one infrared frame (Width * Height values, row by row, as
        /// InfraredFrame.CopyFrameDataToArray gives them) of a frame with a player. Also feeds the stuck-pixel learner.
        /// </summary>
        /// <param name="time">The frame's time, seconds (monotonic; used for continuity).</param>
        /// <param name="infrared">The infrared image; it is only read.</param>
        /// <param name="joints">The player's wand hand and head (see <see cref="IrJoints"/>).</param>
        /// <param name="ray">Camera rays through depth-image positions; called once per found tip.</param>
        public IrTipObservation Detect(double time, ushort[] infrared, IrJoints joints, PixelRay ray)
        {
            if (ray == null) throw new ArgumentNullException(nameof(ray));
            Learn(infrared);
            _statFrames++;

            float wandLength = WandLength;
            var result = new IrTipObservation { WandLength = wandLength };

            float handZ = joints.HandCamera.Z;
            if (!IsFinite(joints.HandX) || !IsFinite(joints.HandY) || !joints.HandCamera.IsFinite || !(handZ >= MinHandDepth))
                return result;

            float metersPerPixel = handZ / _focal;
            float maxArea = _maxBlobArea / (metersPerPixel * metersPerPixel); // in pixels
            float glintArea = _options.EyeGlintMaxArea / (metersPerPixel * metersPerPixel); // in pixels
            int spots = FindSpots(joints.HandX, joints.HandY, metersPerPixel, maxArea);

            bool hasHead = joints.HasHead && IsFinite(joints.HeadX) && IsFinite(joints.HeadY);
            if (_hasPrevious && !(time >= _previousTime && time - _previousTime <= _continuitySeconds))
                _hasPrevious = false; // stale (or the clock went back, or no clock): no continuity

            int chosen = -1;
            float chosenScore = 0f;
            for (int s = 0; s < spots; s++)
            {
                float x = _spotTipX[s], y = _spotTipY[s];
                float reach = Distance(x, y, joints.HandX, joints.HandY) * metersPerPixel;
                if (reach < _minReach || reach > _maxReach)
                    continue;
                if (_spotSize[s] < _options.MinSpotPixels)
                    continue; // a single stuck pixel or glint, never the tape
                if (hasHead && _spotSize[s] < glintArea
                    && Distance(_spotCenterX[s], _spotCenterY[s], joints.HeadX, joints.HeadY) * metersPerPixel < _eyeRadius)
                    continue; // a glint on glasses (small); the tape in front of the face is much larger
                if (_spotSize[s] > maxArea)
                    continue;

                if (_hasPrevious)
                {
                    float jump = Distance(x, y, _previousX, _previousY) * metersPerPixel;
                    if (chosen < 0 || jump < chosenScore)
                    {
                        chosen = s;
                        chosenScore = jump;
                    }
                }
                else if (chosen < 0 || _spotSize[s] > _spotSize[chosen]
                         || (_spotSize[s] == _spotSize[chosen] && _spotPeak[s] > _spotPeak[chosen]))
                {
                    chosen = s;
                }
            }
            if (chosen < 0 || (_hasPrevious && chosenScore > _maxJump))
                return result;

            float tipX = _spotTipX[chosen], tipY = _spotTipY[chosen];
            Vec3 tipRay = ray(tipX, tipY);
            if (!TryTipOnRay(tipRay, joints.HandCamera, wandLength, out Vec3 tip))
                return result;

            // A moving tip spot is a tape in a hand: not a stuck pixel, whatever the learner counted (class comment). The
            // spot's centre, not its far end: the far end depends a little on where the hand joint is.
            float centerX = _spotCenterX[chosen], centerY = _spotCenterY[chosen];
            bool moved = _hasLastTip && (Math.Abs(centerX - _lastCenterX) > _staticSpotTolerance || Math.Abs(centerY - _lastCenterY) > _staticSpotTolerance);
            if (moved)
                _stuck.RemoveFromLatest(_spotPixels, _spotFirst[chosen], _spotSize[chosen]);
            _hasLastTip = true;
            _lastCenterX = centerX;
            _lastCenterY = centerY;

            // Calibration only from a tracked spot that moves (class comment): its centre's move since the previous tip.
            bool calibrate = !_fixedLength.HasValue
                             && (_calibrationMinMotion <= 0f
                                 || (_hasPrevious && Distance(centerX, centerY, _previousCenterX, _previousCenterY) * metersPerPixel >= _calibrationMinMotion));

            result.Found = true;
            result.PixelX = tipX;
            result.PixelY = tipY;
            result.Size = _spotSize[chosen];
            result.Peak = _spotPeak[chosen];
            result.TipCamera = tip;
            result.ImpliedLength = Distance(tipX, tipY, joints.HandX, joints.HandY) * metersPerPixel;
            result.SpotLength = _spotExtent[chosen] * metersPerPixel;

            _hasPrevious = true;
            _previousTime = time;
            _previousX = tipX;
            _previousY = tipY;
            _previousCenterX = centerX;
            _previousCenterY = centerY;
            _statFound++;
            if (calibrate)
                _calibration.Add(RayDistance(tipRay, joints.HandCamera));
            return result;
        }

        /// <summary>
        /// A frame without a player (optional): only the stuck-pixel learner looks at it, so stuck pixels are known
        /// before the first player steps in. Not counted in <see cref="TakeStats"/>.
        /// </summary>
        public void ObserveWithoutPlayer(ushort[] infrared) => Learn(infrared);

        /// <summary>Forgets the previous tip (a new player). The stuck pixels and the wand length stay.</summary>
        public void Reset() => _hasPrevious = false;

        /// <summary>The counts since the previous call (frames, found share), the wand length and the stuck pixels now.</summary>
        public IrTipStats TakeStats()
        {
            var stats = new IrTipStats
            {
                Frames = _statFrames,
                FoundFrames = _statFound,
                FoundShare = _statFrames > 0 ? (float)_statFound / _statFrames : 0f,
                WandLength = WandLength,
                StuckPixels = StuckPixelCount,
            };
            _statFrames = 0;
            _statFound = 0;
            return stats;
        }

        /// <summary>
        /// The tip on the unit ray <paramref name="ray"/> from the camera: <paramref name="length"/> from
        /// <paramref name="hand"/>, the nearer root; the ray's closest point to the hand if it passes farther away.
        /// </summary>
        public static bool TryTipOnRay(Vec3 ray, Vec3 hand, float length, out Vec3 tip)
        {
            tip = Vec3.Zero;
            Vec3 u = ray.Normalized;
            if (!ray.IsFinite || u == Vec3.Zero || !hand.IsFinite || !(length > 0f))
                return false;

            double b = (double)u.X * hand.X + (double)u.Y * hand.Y + (double)u.Z * hand.Z; // along the ray to the hand's foot point
            double c = (double)hand.X * hand.X + (double)hand.Y * hand.Y + (double)hand.Z * hand.Z - (double)length * length;
            double disc = b * b - c;
            double s;
            if (disc >= 0)
            {
                double root = Math.Sqrt(disc);
                s = b - root;          // nearer to the camera
                if (s <= 0)
                    s = b + root;      // the camera is inside the sphere: only the far root is in front of it
            }
            else
            {
                s = b;                 // the ray misses the sphere: its closest point to the hand
            }
            if (!(s > 0))
                return false;
            tip = u * (float)s;
            return tip.IsFinite;
        }

        /// <summary>
        /// How far <paramref name="hand"/> is from the camera ray <paramref name="ray"/> (m): the shortest wand whose tip can
        /// be seen on that ray, and the length at which <see cref="TryTipOnRay"/> puts the tip square to the ray. The
        /// calibration's sample (see the class comment). A recording gives it back as |hand x tip| / |tip| from the tip
        /// record's TipCamera (it lies on the ray) and the frame's hand joint.
        /// </summary>
        public static float RayDistance(Vec3 ray, Vec3 hand)
        {
            Vec3 u = ray.Normalized;
            return Vec3.Cross(hand, u).Length;
        }

        /// <summary>
        /// The other tip the same image allows: the second point on <paramref name="tip"/>'s camera ray at the same distance
        /// from <paramref name="hand"/> (the mirror image of <paramref name="tip"/> across the plane through the hand square
        /// to the ray). For the nearer root from <see cref="TryTipOnRay"/> that is the farther root (and the same point when
        /// the ray only passes the wand's sphere). False if it would lie behind the camera or is not finite.
        /// </summary>
        public static bool TryOtherRoot(Vec3 tip, Vec3 hand, out Vec3 other)
        {
            other = Vec3.Zero;
            Vec3 ray = tip.Normalized;
            if (!tip.IsFinite || !hand.IsFinite || ray == Vec3.Zero)
                return false;
            other = ray * (2f * Vec3.Dot(ray, hand)) - tip;
            return other.IsFinite && Vec3.Dot(other, ray) > 0f;
        }

        private void Learn(ushort[] infrared)
        {
            if (infrared == null) throw new ArgumentNullException(nameof(infrared));
            if (infrared.Length < _pixels)
                throw new ArgumentException("The infrared image has " + infrared.Length + " values; "
                                            + _width + " x " + _height + " = " + _pixels + " are needed.", nameof(infrared));

            ushort level = _saturatedLevel;
            int[] list = _saturated;
            int n = 0;
            for (int i = 0; i < _pixels; i++)
            {
                if (infrared[i] >= level)
                    list[n++] = i;
            }
            _saturatedCount = n;
            _stuck.Add(list, n);
            _image = infrared;
        }

        /// <summary>
        /// Groups this frame's usable saturated pixels near the hand into spots and finds each one's far end (the tip
        /// pixel), centre and extent from the hand; returns how many. <paramref name="maxArea"/>: the size gate in pixels
        /// (a larger spot gets its centre as its far end, it is dropped anyway).
        /// </summary>
        private int FindSpots(float handX, float handY, float metersPerPixel, float maxArea)
        {
            // The search box: every pixel within MaxReach of the hand, plus a margin of the far end's band and a pixel. A
            // spot the box cuts off has a pixel on the box's edge, at least MaxReach + band + 1 px from the hand, so its far
            // end (at most the band inside its farthest pixel) lies beyond MaxReach and the reach gate drops it, as the
            // whole spot would have been dropped.
            float band = _farEndBand;
            int radius = (int)Math.Ceiling(Math.Max(0f, _maxReach) / metersPerPixel + Math.Min(band, 3f)) + 1;
            int x0 = Math.Max(0, (int)Math.Floor(handX) - radius), x1 = Math.Min(_width - 1, (int)Math.Ceiling(handX) + radius);
            int y0 = Math.Max(0, (int)Math.Floor(handY) - radius), y1 = Math.Min(_height - 1, (int)Math.Ceiling(handY) + radius);
            if (x0 > x1 || y0 > y1)
                return 0;

            if (_stamp > int.MaxValue - 4)
            {
                Array.Clear(_mark, 0, _mark.Length);
                _stamp = 2;
            }
            _stamp += 2;
            int candidate = _stamp, taken = _stamp + 1;

            int candidates = 0;
            for (int k = 0; k < _saturatedCount; k++)
            {
                int index = _saturated[k];
                int y = index / _width;
                if (y < y0)
                    continue;
                if (y > y1)
                    break; // image order: no more rows inside the box
                int x = index - y * _width;
                if (x < x0 || x > x1 || _stuck.IsStuck(index))
                    continue;
                _mark[index] = candidate;
                _candidates[candidates++] = index;
            }

            int spots = 0, spotPixels = 0;
            ushort[] image = _image;
            for (int k = 0; k < candidates; k++)
            {
                int start = _candidates[k];
                if (_mark[start] != candidate)
                    continue; // already in a spot

                if (spots == _spotSize.Length)
                    GrowSpots();
                int first = spotPixels;
                _spotFirst[spots] = first;
                long sumX = 0, sumY = 0;
                int size = 0;
                ushort peak = 0;
                double nearest2 = double.MaxValue, farthest2 = -1.0; // squared pixel distances from the hand
                int top = 0;
                _mark[start] = taken;
                _stack[top++] = start;
                while (top > 0)
                {
                    int p = _stack[--top];
                    _spotPixels[spotPixels++] = p;
                    int py = p / _width, px = p - py * _width;
                    sumX += px;
                    sumY += py;
                    size++;
                    if (image[p] > peak)
                        peak = image[p];
                    double hx = px - (double)handX, hy = py - (double)handY, d2 = hx * hx + hy * hy;
                    if (d2 > farthest2)
                        farthest2 = d2;
                    if (d2 < nearest2)
                        nearest2 = d2;

                    for (int ny = py - 1; ny <= py + 1; ny++)
                    {
                        if (ny < 0 || ny >= _height)
                            continue;
                        int row = ny * _width;
                        for (int nx = px - 1; nx <= px + 1; nx++)
                        {
                            if (nx < 0 || nx >= _width)
                                continue;
                            int q = row + nx;
                            if (_mark[q] == candidate)
                            {
                                _mark[q] = taken;
                                _stack[top++] = q;
                            }
                        }
                    }
                }

                // The far end: the mean of the pixels at most the band inside the farthest one, in a second pass over the
                // spot's pixels (the farthest pixel itself always counts, so the mean has at least one pixel). Not needed
                // when every pixel is within the band (a small spot: its centre), nor for a spot too large to be the tape
                // (the size gate drops it; a white sweater can have thousands of pixels).
                double farthest = Math.Sqrt(farthest2), nearest = Math.Sqrt(nearest2);
                double inner = farthest - band;
                long endX = sumX, endY = sumY;
                int endCount = size;
                if (inner > nearest && size <= maxArea)
                {
                    double inner2 = inner * inner - 1e-9; // - 1e-9: the farthest pixel passes despite rounding
                    endX = 0;
                    endY = 0;
                    endCount = 0;
                    for (int k2 = first; k2 < spotPixels; k2++)
                    {
                        int p = _spotPixels[k2];
                        int py = p / _width, px = p - py * _width;
                        double hx = px - (double)handX, hy = py - (double)handY;
                        if (hx * hx + hy * hy >= inner2)
                        {
                            endX += px;
                            endY += py;
                            endCount++;
                        }
                    }
                }

                _spotCenterX[spots] = (float)((double)sumX / size);
                _spotCenterY[spots] = (float)((double)sumY / size);
                _spotTipX[spots] = endCount > 0 ? (float)((double)endX / endCount) : _spotCenterX[spots];
                _spotTipY[spots] = endCount > 0 ? (float)((double)endY / endCount) : _spotCenterY[spots];
                _spotExtent[spots] = (float)(farthest - nearest + 1.0);
                _spotSize[spots] = size;
                _spotPeak[spots] = peak;
                spots++;
            }
            return spots;
        }

        private void GrowSpots()
        {
            int capacity = _spotSize.Length * 2;
            Array.Resize(ref _spotTipX, capacity);
            Array.Resize(ref _spotTipY, capacity);
            Array.Resize(ref _spotCenterX, capacity);
            Array.Resize(ref _spotCenterY, capacity);
            Array.Resize(ref _spotExtent, capacity);
            Array.Resize(ref _spotSize, capacity);
            Array.Resize(ref _spotFirst, capacity);
            Array.Resize(ref _spotPeak, capacity);
        }

        private static float Distance(float x0, float y0, float x1, float y1)
        {
            float dx = x0 - x1, dy = y0 - y1;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
