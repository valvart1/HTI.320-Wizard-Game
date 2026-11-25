using System;
using System.Diagnostics;
using Microsoft.Kinect;
using Wand;
using Wand.Core.IrTip;
using KinectBodyFrame = Microsoft.Kinect.BodyFrame;
using WandBodyFrame = Wand.BodyFrame;

namespace WandBridge
{
    /// <summary>
    /// The live Kinect v2 with --ir-tip: the bodies as in <see cref="KinectBodySource"/>, plus the infrared image
    /// of the same moment, in which <see cref="TipFor"/> looks for the retroreflective tape at the tip of the
    /// player's wand (<see cref="IrTipDetector"/>). Bodies, infrared and depth come through one
    /// MultiSourceFrameReader, so the image always belongs to the frame the bodies came with.
    /// <para>
    /// Per frame the infrared image is copied into one reused buffer. When the pipeline has picked the player,
    /// it asks for their tip: the hand and head joints are mapped to depth-image pixels with the
    /// CoordinateMapper, and the detector gets the image, those pixels and the camera ray through any pixel
    /// (<see cref="PixelRayTable"/>, from the mapper's depth-frame-to-camera-space table, made once; until the
    /// sensor has filled that table in, MapDepthPointToCameraSpace at 1 m, one pixel at a time). An image in
    /// which nobody looked for the tip (no player yet, the hand outside the image) still teaches the detector
    /// the stuck pixels (<see cref="IrTipDetector.ObserveWithoutPlayer"/>), so they are known before the first
    /// player steps in; when another player takes over, the detector forgets the previous tip.
    /// </para>
    /// <para>
    /// The same robustness as <see cref="KinectBodySource"/>: polled without blocking, every frame disposed right
    /// away, the Body array reused, an exception while reading a frame only skips that frame. A frame whose
    /// infrared image is missing (expired, or an error reading it) still delivers its bodies; it just has no
    /// tip. An exception in the tip search (mapping or detector) only means "no tip" for that frame, so the wand
    /// falls back to the skeleton instead of the bridge resetting the player.
    /// </para>
    /// </summary>
    internal sealed class KinectIrBodySource : IBodySource, IIrTipProvider
    {
        /// <summary>The Kinect v2 depth and infrared image size.</summary>
        public const int ImageWidth = 512;
        public const int ImageHeight = 424;

        private const ushort RayDepthMillimeters = 1000;
        private const double TableRetrySeconds = 1.0;
        private const int MaxReportedErrors = 3;

        private readonly KinectSensor _sensor;
        private readonly CoordinateMapper _mapper;
        private readonly MultiSourceFrameReader _reader;
        private readonly Body[] _bodies;
        private readonly ushort[] _infrared = new ushort[ImageWidth * ImageHeight];
        private readonly IrTipDetector _detector;
        private readonly PixelRay _ray;
        private readonly Action<string> _log;
        private readonly Stopwatch _tableClock = new Stopwatch();
        private PixelRayTable _rays;
        private double _nextTableTry;

        private SensorFrame _lastFrame;    // the frame returned last; its infrared image is in _infrared
        private bool _lastHasInfrared;
        private bool _lastLookedAt;        // the detector has seen _lastFrame's image (Detect or ObserveWithoutPlayer)
        private ulong _lastPlayerId;       // whose tip the detector followed last
        private int _errors;
        private int _infraredErrors;
        private int _tipErrors;

        public KinectIrBodySource(IrTipOptions options, Action<string> log)
        {
            _log = log ?? (_ => { });
            _detector = new IrTipDetector(options ?? new IrTipOptions());
            _ray = Ray; // one delegate for all frames
            _tableClock.Start();

            _sensor = KinectSensor.GetDefault();
            if (_sensor == null)
                throw new InvalidOperationException("No Kinect sensor object. Is the Kinect for Windows Runtime 2.0 installed?");
            _sensor.Open();
            _mapper = _sensor.CoordinateMapper;
            _reader = _sensor.OpenMultiSourceFrameReader(FrameSourceTypes.Body | FrameSourceTypes.Infrared | FrameSourceTypes.Depth);
            _bodies = new Body[_sensor.BodyFrameSource.BodyCount];
        }

        public string Name => "kinect";

        public bool IsAvailable
        {
            get
            {
                try { return _sensor.IsAvailable; }
                catch (Exception) { return false; }
            }
        }

        public bool IsFinished => false;

        /// <summary>Frames that could not be read (exceptions from the SDK); they were skipped.</summary>
        public int ReadErrors => _errors;

        /// <summary>Frames delivered without an infrared image (expired or unreadable): no tip for them.</summary>
        public int FramesWithoutInfrared { get; private set; }

        /// <summary>Tip searches that threw (mapping or detector); each only meant "no tip" for its frame.</summary>
        public int TipErrors => _tipErrors;

        public float? WandLength => _detector.WandLength;

        public int? StuckPixelCount => _detector.StuckPixelCount;

        public bool TryGetFrame(out SensorFrame frame)
        {
            frame = null;
            try
            {
                MultiSourceFrame multi = _reader.AcquireLatestFrame();
                if (multi == null)
                    return false; // no new frame since the last call (normal between frames and during stalls)

                double time;
                using (KinectBodyFrame bodyFrame = multi.BodyFrameReference.AcquireFrame())
                {
                    if (bodyFrame == null)
                        return false; // expired before it was read: skipped, like a missing frame
                    bodyFrame.GetAndRefreshBodyData(_bodies);
                    time = bodyFrame.RelativeTime.TotalSeconds;
                }
                LearnFromUnsearchedImage(); // before the buffer gets the new image
                bool hasInfrared = CopyInfrared(multi);
                if (!hasInfrared)
                    FramesWithoutInfrared++;

                // The Body objects keep their data after the frame is disposed.
                var result = new SensorFrame { Time = time, SensorAvailable = IsAvailable };
                foreach (Body body in _bodies)
                {
                    if (body != null && body.IsTracked)
                        result.Bodies.Add(KinectBodySource.Convert(body));
                }
                _lastFrame = result;
                _lastHasInfrared = hasInfrared;
                _lastLookedAt = false;
                frame = result;
                return true;
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                _errors++;
                if (_errors <= MaxReportedErrors)
                    _log("Kinect: could not read a frame (" + ex.GetType().Name + ": " + ex.Message + "), skipped it.");
                else if (_errors == MaxReportedErrors + 1)
                    _log("Kinect: more frame read errors; they are only counted from now on.");
                return false;
            }
        }

        /// <summary>
        /// The tape seen near <paramref name="player"/>'s wand hand in the infrared image that came with
        /// <paramref name="frame"/> (which must be the frame returned last), or null when there is nothing to look
        /// in: no infrared image, the hand not tracked or outside the image, the camera rays not known yet.
        /// </summary>
        public IrTipObservation? TipFor(SensorFrame frame, WandBodyFrame player, JointId hand)
        {
            if (player == null || !_lastHasInfrared || !ReferenceEquals(frame, _lastFrame))
                return null;
            try
            {
                JointSample wandHand = player[hand];
                if (wandHand.State == TrackingLevel.NotTracked || !wandHand.Position.IsFinite || !(wandHand.Position.Z > 0f))
                    return null;
                if (!TryMapToImage(wandHand.Position, out float handX, out float handY) || !RaysReady())
                    return null;

                if (player.TrackingId != _lastPlayerId)
                {
                    _detector.Reset(); // someone else: the previous tip says nothing about where theirs is
                    _lastPlayerId = player.TrackingId;
                }
                var joints = new IrJoints { HandX = handX, HandY = handY, HandCamera = wandHand.Position };
                JointSample head = player[JointId.Head];
                if (head.State != TrackingLevel.NotTracked && head.Position.IsFinite && head.Position.Z > 0f
                    && TryMapToImage(head.Position, out float headX, out float headY))
                {
                    joints.HasHead = true; // its glasses can glint: the detector skips the eyes
                    joints.HeadX = headX;
                    joints.HeadY = headY;
                }
                _lastLookedAt = true; // Detect also feeds the stuck-pixel learner
                return _detector.Detect(frame.Time, _infrared, joints, _ray);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                _tipErrors++;
                if (_tipErrors <= MaxReportedErrors)
                    _log("ir tip: the tip search failed (" + ex.GetType().Name + ": " + ex.Message + "); the skeleton alone is used for this frame.");
                else if (_tipErrors == MaxReportedErrors + 1)
                    _log("ir tip: more tip search errors; they are only counted from now on.");
                return null;
            }
        }

        public void Dispose()
        {
            try { _reader?.Dispose(); } catch (Exception) { }
            try { _sensor?.Close(); } catch (Exception) { }
        }

        /// <summary>
        /// The previous frame's image, if nobody looked for the tip in it, still shows the stuck pixels: the
        /// detector's learner gets it before the buffer is overwritten.
        /// </summary>
        private void LearnFromUnsearchedImage()
        {
            if (!_lastHasInfrared || _lastLookedAt)
                return;
            _lastLookedAt = true;
            try
            {
                _detector.ObserveWithoutPlayer(_infrared);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                _tipErrors++;
                if (_tipErrors <= MaxReportedErrors)
                    _log("ir tip: learning the stuck pixels failed (" + ex.GetType().Name + ": " + ex.Message + ").");
            }
        }

        /// <summary>Copies the frame's infrared image into the reused buffer; false if it has none.</summary>
        private bool CopyInfrared(MultiSourceFrame multi)
        {
            try
            {
                using (InfraredFrame infrared = multi.InfraredFrameReference.AcquireFrame())
                {
                    if (infrared == null)
                        return false; // expired: this frame has no tip
                    FrameDescription description = infrared.FrameDescription;
                    if (description.Width != ImageWidth || description.Height != ImageHeight)
                        return false;
                    infrared.CopyFrameDataToArray(_infrared);
                    return true;
                }
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                _infraredErrors++;
                if (_infraredErrors <= MaxReportedErrors)
                    _log("Kinect: could not read an infrared image (" + ex.GetType().Name + ": " + ex.Message + "); that frame has no tip.");
                return false;
            }
        }

        /// <summary>A camera-space point as a depth-image pixel position; false if it falls outside the image.</summary>
        private bool TryMapToImage(Vec3 point, out float x, out float y)
        {
            DepthSpacePoint p = _mapper.MapCameraPointToDepthSpace(new CameraSpacePoint { X = point.X, Y = point.Y, Z = point.Z });
            x = p.X;
            y = p.Y;
            // The mapper gives -Infinity for a point it cannot map.
            return x >= 0f && x <= ImageWidth - 1 && y >= 0f && y <= ImageHeight - 1;
        }

        /// <summary>
        /// True when <see cref="Ray"/> can give rays: from the table once the sensor has filled it in (tried again
        /// at most once a second until then), else from the mapper one pixel at a time if that already works.
        /// </summary>
        private bool RaysReady()
        {
            if (_rays != null)
                return true;
            double now = _tableClock.Elapsed.TotalSeconds;
            if (now >= _nextTableTry)
            {
                _nextTableTry = now + TableRetrySeconds;
                PointF[] table = _mapper.GetDepthFrameToCameraSpaceTable();
                if (table != null && table.Length == ImageWidth * ImageHeight)
                {
                    var x = new float[table.Length];
                    var y = new float[table.Length];
                    for (int i = 0; i < table.Length; i++)
                    {
                        x[i] = table[i].X;
                        y[i] = table[i].Y;
                    }
                    if (PixelRayTable.IsPlausible(ImageWidth, ImageHeight, x, y))
                    {
                        _rays = new PixelRayTable(ImageWidth, ImageHeight, x, y);
                        return true;
                    }
                }
            }
            Vec3 centre = MapperRay(ImageWidth / 2f, ImageHeight / 2f);
            return centre != Vec3.Zero && centre.Z > 0f;
        }

        /// <summary>The detector's PixelRay: the unit camera-space ray through a depth-image position.</summary>
        private Vec3 Ray(float x, float y) => _rays != null ? _rays.Ray(x, y) : MapperRay(x, y);

        private Vec3 MapperRay(float x, float y)
        {
            CameraSpacePoint p = _mapper.MapDepthPointToCameraSpace(new DepthSpacePoint { X = x, Y = y }, RayDepthMillimeters);
            var ray = new Vec3(p.X, p.Y, p.Z);
            return ray.IsFinite ? ray.Normalized : Vec3.Zero;
        }
    }
}
