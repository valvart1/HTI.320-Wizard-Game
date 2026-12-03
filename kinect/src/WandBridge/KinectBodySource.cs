using System;
using Microsoft.Kinect;
using Wand;
using KinectBodyFrame = Microsoft.Kinect.BodyFrame;
using WandBodyFrame = Wand.BodyFrame;

namespace WandBridge
{
    /// <summary>
    /// The live Kinect v2 as an <see cref="IBodySource"/>: polls the body frame reader without blocking
    /// and converts the tracked bodies to <see cref="SensorFrame"/>s (Kinect camera space, unchanged).
    /// <para>
    /// Written for the faulty unit: frames can stop for seconds and <see cref="KinectSensor.IsAvailable"/>
    /// flips false/true. The sensor object and the reader are opened once and kept; the Kinect service
    /// resumes delivering frames to them by itself when the device comes back. Every frame is disposed
    /// right away (an undisposed frame blocks all later ones), the Body array is reused, and an exception
    /// while reading one frame only skips that frame.
    /// </para>
    /// <para>
    /// This is the source without --ir-tip. With --ir-tip the bridge uses <see cref="KinectIrBodySource"/>,
    /// which reads the infrared image along with the bodies.
    /// </para>
    /// </summary>
    internal sealed class KinectBodySource : IBodySource
    {
        private readonly KinectSensor _sensor;
        private readonly BodyFrameReader _reader;
        private readonly Body[] _bodies;
        private readonly Action<string> _log;
        private int _errors;

        public KinectBodySource(Action<string> log)
        {
            _log = log ?? (_ => { });
            _sensor = KinectSensor.GetDefault();
            if (_sensor == null)
                throw new InvalidOperationException("No Kinect sensor object. Is the Kinect for Windows Runtime 2.0 installed?");
            _sensor.Open();
            _reader = _sensor.BodyFrameSource.OpenReader();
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

        public bool TryGetFrame(out SensorFrame frame)
        {
            frame = null;
            try
            {
                double time;
                using (KinectBodyFrame kinectFrame = _reader.AcquireLatestFrame())
                {
                    if (kinectFrame == null)
                        return false; // no new frame since the last call (normal between frames and during stalls)
                    kinectFrame.GetAndRefreshBodyData(_bodies);
                    time = kinectFrame.RelativeTime.TotalSeconds;
                }

                // The Body objects keep their data after the frame is disposed.
                var result = new SensorFrame { Time = time, SensorAvailable = IsAvailable };
                foreach (Body body in _bodies)
                {
                    if (body != null && body.IsTracked)
                        result.Bodies.Add(Convert(body));
                }
                frame = result;
                return true;
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                _errors++;
                if (_errors <= 3)
                    _log("Kinect: could not read a body frame (" + ex.GetType().Name + ": " + ex.Message + "), skipped it.");
                else if (_errors == 4)
                    _log("Kinect: more body frame read errors; they are only counted from now on.");
                return false;
            }
        }

        public void Dispose()
        {
            try { _reader?.Dispose(); } catch (Exception) { }
            try { _sensor?.Close(); } catch (Exception) { }
        }

        /// <summary>One tracked Kinect body as the bridge's BodyFrame (also used by <see cref="KinectIrBodySource"/>).</summary>
        internal static WandBodyFrame Convert(Body body)
        {
            var result = new WandBodyFrame
            {
                TrackingId = body.TrackingId,
                LeftHand = (HandPose)(int)body.HandLeftState,
                RightHand = (HandPose)(int)body.HandRightState,
            };

            // JointType and JointId use the same numbering. Body.Joints builds a new dictionary on
            // every access, so read it once.
            var joints = body.Joints;
            for (int i = 0; i < WandBodyFrame.JointCount; i++)
            {
                if (!joints.TryGetValue((JointType)i, out Joint joint))
                    continue; // stays (0,0,0) NotTracked
                CameraSpacePoint p = joint.Position;
                result.Joints[i] = new JointSample(new Vec3(p.X, p.Y, p.Z), (TrackingLevel)(int)joint.TrackingState);
            }
            return result;
        }
    }
}
