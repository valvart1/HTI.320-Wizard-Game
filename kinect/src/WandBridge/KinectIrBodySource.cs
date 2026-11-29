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
    /// Per frame the infrared image is copied into one of two reused buffers (the other still holds the previous
    /// image until the stuck-pixel learner has had it). When the pipeline has picked the player,
    /// it asks for their tip: the hand and head joints are mapped to depth-image pixels with the
    /// CoordinateMapper, and the detector gets the image, those pixels and the camera ray through any pixel
    /// (<see cref="PixelRayTable"/>, from the mapper's depth-frame-to-camera-space table, made once; until the
    /// sensor has filled that table in, MapDepthPointToCameraSpace at 1 m, one pixel at a time). An image in
    /// which nobody looked for the tip (no player yet, the hand outside the image) still teaches the detector
    /// the stuck pixels (<see cref="IrTipDetector.ObserveWithoutPlayer"/>), so they are known before the first
    /// player steps in; when another player takes over, the detector forgets the previous tip.
    /// </para>
    /// <para>
    /// The same robustness as <see cref="KinectBodySource"/>: polled without blocking, the Body array reused, an
    /// exception while reading a frame only skips that frame. The body, infrared and depth frames of a
    /// MultiSourceFrame are all acquired, copied and disposed first thing, before any processing (a frame held too
    /// long expires, an undisposed one blocks the reader); a missing frame reference or an expired frame (null)
    /// never throws. The depth frame is not used (the rays come from the mapper) but is read and disposed like the
    /// others, the exact reader setup of the infrared probe that ran on the laptop. A frame whose infrared image is
    /// missing (expired, or an error reading it) still delivers its bodies; it just has no tip. An exception in the
    /// tip search (mapping or detector) only means "no tip" for that frame, so the wand falls back to the skeleton
    /// instead of the bridge resetting the player.
    /// </para>
    /// <para>
    /// Kinect for Windows SDK 2.0 calls used. The same way in the infrared probe that was built against the real SDK
    /// and ran on the laptop (24 Nov 2026), or in <see cref="KinectBodySource"/>: KinectSensor.GetDefault, Open, Close,
    /// IsAvailable, CoordinateMapper, BodyFrameSource.BodyCount, OpenMultiSourceFrameReader(FrameSourceTypes),
    /// MultiSourceFrameReader.AcquireLatestFrame, MultiSourceFrame.Body/Infrared/DepthFrameReference.AcquireFrame
    /// (IDisposable frames, null when expired), BodyFrame.GetAndRefreshBodyData and RelativeTime,
    /// InfraredFrame.CopyFrameDataToArray(ushort[]), CoordinateMapper.MapCameraPointToDepthSpace and
    /// MapDepthPointToCameraSpace(DepthSpacePoint, ushort). Only checked against the SDK's documented API:
    /// InfraredFrame.FrameDescription (Width, Height) and CoordinateMapper.GetDepthFrameToCameraSpaceTable()
    /// (PointF[]; if it throws, the rays come from MapDepthPointToCameraSpace). MultiSourceFrame is not IDisposable
    /// in the SDK; it is disposed anyway if it ever is.
    /// </para>
    /// </summary>
    internal sealed class KinectIrBodySource : IInfraredBodySource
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
        private ushort[] _infrared = new ushort[ImageWidth * ImageHeight];   // the image of _lastFrame (when _lastHasInfrared)
        private ushort[] _incoming = new ushort[ImageWidth * ImageHeight];   // the new frame's image is copied here first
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
        private bool _tableErrorLogged;
        private bool _returnLastAgain;     // ReturnLastFrameAgain: the next TryGetFrame hands out _lastFrame once more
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
            try
            {
                _mapper = _sensor.CoordinateMapper;
                // Body, infrared and depth: the reader setup of the probe that ran on the laptop (depth is read and dropped).
                _reader = _sensor.OpenMultiSourceFrameReader(FrameSourceTypes.Body | FrameSourceTypes.Infrared | FrameSourceTypes.Depth);
                _bodies = new Body[_sensor.BodyFrameSource.BodyCount];
            }
            catch
            {
                // The caller gets the exception (exit code 4, then the take without infrared): leave the sensor closed.
                try { _reader?.Dispose(); } catch (Exception) { }
                try { _sensor.Close(); } catch (Exception) { }
                throw;
            }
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

        /// <summary>The first frame read or infrared image problem, "Type: message"; null while there was none.</summary>
        public string FirstError { get; private set; }

        /// <summary>True when the frame returned last came with an infrared image.</summary>
        public bool LastFrameHasInfrared => _lastFrame != null && _lastHasInfrared;

        /// <summary>The next TryGetFrame returns the frame returned last once more (see <see cref="IrStartCheck"/>).</summary>
        public void ReturnLastFrameAgain() => _returnLastAgain = _lastFrame != null;

        public float? WandLength => _detector.WandLength;

        public int? StuckPixelCount => _detector.StuckPixelCount;

        public bool TryGetFrame(out SensorFrame frame)
        {
            frame = null;
            if (_returnLastAgain)
            {
                _returnLastAgain = false; // the frame and its image are unchanged: nobody has looked at it yet
                frame = _lastFrame;
                return frame != null;
            }

            MultiSourceFrame multi = null;
            try
            {
                multi = _reader.AcquireLatestFrame();
                if (multi == null)
                    return false; // no new frame since the last call (normal between frames and during stalls)

                // First acquire, copy and dispose every frame of the moment; only then process anything.
                double time;
                using (KinectBodyFrame bodyFrame = multi.BodyFrameReference?.AcquireFrame())
                {
                    if (bodyFrame == null)
                        return false; // expired before it was read: skipped, like a missing frame
                    bodyFrame.GetAndRefreshBodyData(_bodies);
                    time = bodyFrame.RelativeTime.TotalSeconds;
                }
                bool hasInfrared = CopyInfrared(multi, _incoming);
                ReleaseDepth(multi);

                LearnFromUnsearchedImage(); // the previous image, still in _infrared, before it is replaced
                if (hasInfrared)
                {
                    ushort[] previous = _infrared;
                    _infrared = _incoming;
                    _incoming = previous;
                }
                else
                {
                    FramesWithoutInfrared++;
                }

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
                if (FirstError == null)
                    FirstError = ex.GetType().Name + ": " + ex.Message;
                if (_errors <= MaxReportedErrors)
                    _log("Kinect: could not read a frame (" + ex.GetType().Name + ": " + ex.Message + "), skipped it.");
                else if (_errors == MaxReportedErrors + 1)
                    _log("Kinect: more frame read errors; they are only counted from now on.");
                return false;
            }
            finally
            {
                DisposeIfDisposable(multi);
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

        /// <summary>Copies the frame's infrared image into <paramref name="buffer"/> and disposes the frame; false if it has none.</summary>
        private bool CopyInfrared(MultiSourceFrame multi, ushort[] buffer)
        {
            try
            {
                using (InfraredFrame infrared = multi.InfraredFrameReference?.AcquireFrame())
                {
                    if (infrared == null)
                        return false; // expired: this frame has no tip
                    FrameDescription description = infrared.FrameDescription;
                    if (description.Width != ImageWidth || description.Height != ImageHeight)
                    {
                        if (FirstError == null)
                            FirstError = "the infrared image is " + description.Width + " x " + description.Height + " pixels, not " + ImageWidth + " x " + ImageHeight;
                        return false;
                    }
                    infrared.CopyFrameDataToArray(buffer);
                    return true;
                }
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                _infraredErrors++;
                if (FirstError == null)
                    FirstError = ex.GetType().Name + ": " + ex.Message;
                if (_infraredErrors <= MaxReportedErrors)
                    _log("Kinect: could not read an infrared image (" + ex.GetType().Name + ": " + ex.Message + "); that frame has no tip.");
                return false;
            }
        }

        /// <summary>Acquires and disposes the depth frame of the moment (opened only to match the probe's reader setup).</summary>
        private static void ReleaseDepth(MultiSourceFrame multi)
        {
            try
            {
                using (multi.DepthFrameReference?.AcquireFrame())
                {
                }
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                // the depth image is not used: nothing lost
            }
        }

        /// <summary>
        /// MultiSourceFrame is not IDisposable in the Kinect SDK 2.0 (its frames are acquired and disposed through the
        /// references); if a version ever makes it one, it is disposed here. The cast through object compiles either way.
        /// </summary>
        private static void DisposeIfDisposable(MultiSourceFrame multi)
        {
            try
            {
                ((object)multi as IDisposable)?.Dispose();
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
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
                PointF[] table = DepthToCameraTable();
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

        /// <summary>The mapper's depth-frame-to-camera-space table, or null when it cannot give one (yet).</summary>
        private PointF[] DepthToCameraTable()
        {
            try
            {
                return _mapper.GetDepthFrameToCameraSpaceTable();
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                if (!_tableErrorLogged)
                {
                    _tableErrorLogged = true;
                    _log("ir tip: the camera's ray table is not available (" + ex.GetType().Name + ": " + ex.Message + "); the rays come from the mapper one pixel at a time.");
                }
                return null;
            }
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
