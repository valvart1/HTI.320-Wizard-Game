using System.Collections.Generic;

namespace Wand
{
    /// <summary>Kinect v2 joints. Same numbering as Microsoft.Kinect.JointType.</summary>
    public enum JointId
    {
        SpineBase = 0, SpineMid = 1, Neck = 2, Head = 3,
        ShoulderLeft = 4, ElbowLeft = 5, WristLeft = 6, HandLeft = 7,
        ShoulderRight = 8, ElbowRight = 9, WristRight = 10, HandRight = 11,
        HipLeft = 12, KneeLeft = 13, AnkleLeft = 14, FootLeft = 15,
        HipRight = 16, KneeRight = 17, AnkleRight = 18, FootRight = 19,
        SpineShoulder = 20, HandTipLeft = 21, ThumbLeft = 22, HandTipRight = 23, ThumbRight = 24,
    }

    /// <summary>Same numbering as Microsoft.Kinect.TrackingState.</summary>
    public enum TrackingLevel { NotTracked = 0, Inferred = 1, Tracked = 2 }

    /// <summary>Same numbering as Microsoft.Kinect.HandState.</summary>
    public enum HandPose { Unknown = 0, NotTracked = 1, Open = 2, Closed = 3, Lasso = 4 }

    public struct JointSample
    {
        /// <summary>Kinect camera space, meters.</summary>
        public Vec3 Position;
        public TrackingLevel State;

        public JointSample(Vec3 position, TrackingLevel state) { Position = position; State = state; }
    }

    /// <summary>One tracked person in one sensor frame, raw Kinect camera space.</summary>
    public sealed class BodyFrame
    {
        public const int JointCount = 25;

        public ulong TrackingId { get; set; }

        /// <summary>Indexed by (int)JointId, always length 25.</summary>
        public JointSample[] Joints { get; } = new JointSample[JointCount];

        public HandPose LeftHand { get; set; }
        public HandPose RightHand { get; set; }

        public JointSample this[JointId joint]
        {
            get => Joints[(int)joint];
            set => Joints[(int)joint] = value;
        }
    }

    /// <summary>Everything the sensor (or a replayed recording) produced at one instant.</summary>
    public sealed class SensorFrame
    {
        /// <summary>Seconds, monotonic (Kinect frame RelativeTime, or the recorded time when replaying).</summary>
        public double Time { get; set; }

        public bool SensorAvailable { get; set; }

        /// <summary>Tracked bodies only (0..6).</summary>
        public List<BodyFrame> Bodies { get; } = new List<BodyFrame>();
    }
}
