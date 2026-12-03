using System;
using System.Globalization;

namespace Wand.Core.Tests
{
    /// <summary>Switches CurrentCulture for the duration of a using block (the laptop runs fi-FI: decimal comma, U+2212 minus).</summary>
    internal sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _previous;

        public CultureScope(string name)
        {
            _previous = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = new CultureInfo(name);
        }

        public void Dispose() => CultureInfo.CurrentCulture = _previous;

        public static CultureScope Finnish()
        {
            var scope = new CultureScope("fi-FI");
            // Make sure the trap is really armed: Finnish formats 1.5 as "1,5".
            Assert.Equal("1,5", 1.5.ToString(CultureInfo.CurrentCulture));
            return scope;
        }
    }

    /// <summary>Builds test bodies in Kinect camera space.</summary>
    internal static class TestBodies
    {
        /// <summary>A body with only SpineShoulder set; every other joint is NotTracked at the origin.</summary>
        public static BodyFrame WithShoulder(ulong id, Vec3 spineShoulder, TrackingLevel state = TrackingLevel.Tracked)
        {
            var body = new BodyFrame { TrackingId = id };
            body[JointId.SpineShoulder] = new JointSample(spineShoulder, state);
            return body;
        }

        /// <summary>
        /// A person standing upright for the PlayerSelector: SpineShoulder, and SpineBase
        /// <paramref name="torso"/> meters below it (an adult's torso is about 0.55 m).
        /// </summary>
        public static BodyFrame Person(ulong id, Vec3 spineShoulder, TrackingLevel state = TrackingLevel.Tracked, float torso = 0.55f)
        {
            var body = WithShoulder(id, spineShoulder, state);
            body[JointId.SpineBase] = new JointSample(spineShoulder + new Vec3(0f, -torso, 0f), TrackingLevel.Tracked);
            return body;
        }

        /// <summary>
        /// A body with SpineShoulder plus one arm (elbow, wrist 70% of the way to the hand, hand).
        /// The hand tip is left NotTracked unless set by the test.
        /// </summary>
        public static BodyFrame Arm(ulong id, Vec3 spineShoulder, Vec3 elbow, Vec3 hand, bool left = false)
        {
            var body = WithShoulder(id, spineShoulder);
            body[left ? JointId.ElbowLeft : JointId.ElbowRight] = new JointSample(elbow, TrackingLevel.Tracked);
            body[left ? JointId.WristLeft : JointId.WristRight] = new JointSample(Vec3.Lerp(elbow, hand, 0.7f), TrackingLevel.Tracked);
            body[left ? JointId.HandLeft : JointId.HandRight] = new JointSample(hand, TrackingLevel.Tracked);
            return body;
        }

        /// <summary>Right arm pointing straight at the sensor with the hand at (x, y, z).</summary>
        public static BodyFrame PointingAtSensor(ulong id, Vec3 spineShoulder, Vec3 hand) =>
            Arm(id, spineShoulder, hand + new Vec3(0f, 0f, 0.3f), hand);

        public static SensorFrame Frame(double time, params BodyFrame[] bodies)
        {
            var frame = new SensorFrame { Time = time, SensorAvailable = true };
            frame.Bodies.AddRange(bodies);
            return frame;
        }
    }

    internal static class AssertVec
    {
        public static void Near(Vec3 expected, Vec3 actual, float tolerance = 1e-5f)
        {
            Assert.True(Vec3.Distance(expected, actual) <= tolerance, $"expected {expected} but got {actual}");
        }
    }
}
