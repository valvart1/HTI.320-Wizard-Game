using System;
using Wand;

namespace WandBridge
{
    /// <summary>
    /// Turns a synthetic wand pose (game space, from Wand.Gestures.Synthetic.GestureSynth) back into a
    /// whole Kinect body (camera space), for synthetic recordings that exercise the full pipeline.
    /// <para>
    /// A right-handed player stands still about 2 m in front of the sensor; only the wand arm moves.
    /// The wand tip is mapped back to camera space with the inverse of the game-space mapping
    /// (PROTOCOL.md): k = (gx + sx, gy + sy, sz - gz). The arm is then placed so that the WandEstimator
    /// measures exactly that tip again: elbow, wrist, hand, hand tip and the wand tip lie on one line,
    /// and the hand is WandLength short of the tip. Where the elbow sits comes from a simple two-bone
    /// "IK" (shoulder -> elbow -> tip) with the elbow hanging down and out, so the arm looks natural.
    /// </para>
    /// </summary>
    internal sealed class SyntheticSkeleton
    {
        private const float UpperArm = 0.30f;    // shoulder -> elbow, m
        private const float Forearm = 0.27f;     // elbow -> hand, m
        private const float JointNoise = 0.002f; // m, jitter on the joints that are not part of the wand arm

        /// <summary>Where the player's SpineShoulder is, Kinect camera space (sensor at about 1 m height).</summary>
        public static readonly Vec3 SpineShoulderPosition = new Vec3(0.05f, 0.45f, 2.0f);

        // Joint positions relative to SpineShoulder for a relaxed standing person facing the sensor
        // (Kinect axes: +x = the player's right, +y = up, +z = away from the sensor).
        // The right arm entries are replaced by the wand arm in every frame.
        private static readonly Vec3[] Offsets = BuildOffsets();

        private readonly Random _random;
        private readonly ulong _trackingId;
        private readonly float _wandLength = PipelineSettings.EstimatorOptions(false).WandLength;

        public SyntheticSkeleton(int seed)
        {
            _random = new Random(seed ^ 0x5EED);
            _trackingId = 72057594037927936UL + (uint)seed; // looks like a real Kinect TrackingId
        }

        public ulong TrackingId => _trackingId;

        /// <summary>One sensor frame with one tracked body whose right hand puts the wand tip at the pose's Position.</summary>
        public SensorFrame Frame(WandPose pose)
        {
            Vec3 s = SpineShoulderPosition;
            var body = new BodyFrame { TrackingId = _trackingId, LeftHand = HandPose.Open, RightHand = HandPose.Closed };
            for (int i = 0; i < BodyFrame.JointCount; i++)
            {
                Vec3 noise = i == (int)JointId.SpineShoulder ? Vec3.Zero : Jitter(); // the origin stays exact
                body.Joints[i] = new JointSample(s + Offsets[i] + noise, TrackingLevel.Tracked);
            }

            // Wand tip: game space -> camera space (the inverse of WandEstimator.ToGameSpace).
            Vec3 g = pose.Position;
            Vec3 tip = new Vec3(g.X + s.X, g.Y + s.Y, s.Z - g.Z);

            Vec3 shoulder = body[JointId.ShoulderRight].Position;
            Vec3 elbow = SolveElbow(shoulder, tip, UpperArm, Forearm + _wandLength, new Vec3(0.5f, -1f, 0.2f));
            Vec3 along = (tip - elbow).Normalized;
            if (along == Vec3.Zero)
                along = new Vec3(0f, 0f, -1f); // degenerate: point at the sensor
            Vec3 hand = tip - along * _wandLength;
            Vec3 thumbSide = Vec3.Cross(along, Vec3.Up).Normalized * 0.03f;

            SetJoint(body, JointId.ElbowRight, hand - along * Forearm);
            SetJoint(body, JointId.WristRight, hand - along * 0.07f);
            SetJoint(body, JointId.HandRight, hand);
            SetJoint(body, JointId.HandTipRight, hand + along * 0.07f);
            SetJoint(body, JointId.ThumbRight, hand + along * 0.02f + thumbSide);

            var frame = new SensorFrame { Time = pose.Time, SensorAvailable = true };
            frame.Bodies.Add(body);
            return frame;
        }

        /// <summary>
        /// Two-bone IK: the elbow position with |elbow - shoulder| = a and |end - elbow| = b, bent towards
        /// <paramref name="pole"/>. If the end is out of reach, the arm is as straight (or bent) as it can be.
        /// </summary>
        private static Vec3 SolveElbow(Vec3 shoulder, Vec3 end, float a, float b, Vec3 pole)
        {
            Vec3 toEnd = end - shoulder;
            float d = toEnd.Length;
            Vec3 u = d > 1e-4f ? toEnd / d : new Vec3(0f, 0f, -1f);
            d = Math.Max(Math.Abs(a - b) + 1e-3f, Math.Min(a + b - 1e-3f, d));

            // Angle at the shoulder from the law of cosines.
            float cos = (a * a + d * d - b * b) / (2 * a * d);
            cos = Math.Max(-1f, Math.Min(1f, cos));
            float sin = (float)Math.Sqrt(1 - cos * cos);

            // Bend direction: the pole hint without its component along shoulder -> end.
            Vec3 bend = (pole - u * Vec3.Dot(pole, u)).Normalized;
            if (bend == Vec3.Zero)
                bend = Vec3.Cross(u, Vec3.Forward).Normalized;
            return shoulder + (u * cos + bend * sin) * a;
        }

        private static void SetJoint(BodyFrame body, JointId joint, Vec3 position) =>
            body[joint] = new JointSample(position, TrackingLevel.Tracked);

        private Vec3 Jitter() => new Vec3(
            (float)((_random.NextDouble() * 2 - 1) * JointNoise),
            (float)((_random.NextDouble() * 2 - 1) * JointNoise),
            (float)((_random.NextDouble() * 2 - 1) * JointNoise));

        private static Vec3[] BuildOffsets()
        {
            var o = new Vec3[BodyFrame.JointCount];
            void Set(JointId j, float x, float y, float z) => o[(int)j] = new Vec3(x, y, z);

            Set(JointId.SpineBase, 0f, -0.50f, 0.04f);
            Set(JointId.SpineMid, 0f, -0.28f, 0.03f);
            Set(JointId.Neck, 0f, 0.07f, 0.01f);
            Set(JointId.Head, 0f, 0.22f, 0.02f);
            Set(JointId.SpineShoulder, 0f, 0f, 0f);

            Set(JointId.ShoulderLeft, -0.17f, -0.04f, 0.03f);
            Set(JointId.ElbowLeft, -0.21f, -0.31f, 0.05f);
            Set(JointId.WristLeft, -0.22f, -0.54f, 0.03f);
            Set(JointId.HandLeft, -0.22f, -0.61f, 0.02f);
            Set(JointId.HandTipLeft, -0.22f, -0.69f, 0.02f);
            Set(JointId.ThumbLeft, -0.19f, -0.63f, -0.01f);
            Set(JointId.ShoulderRight, 0.17f, -0.04f, 0.03f);
            Set(JointId.ElbowRight, 0.21f, -0.31f, 0.05f);
            Set(JointId.WristRight, 0.22f, -0.54f, 0.03f);
            Set(JointId.HandRight, 0.22f, -0.61f, 0.02f);
            Set(JointId.HandTipRight, 0.22f, -0.69f, 0.02f);
            Set(JointId.ThumbRight, 0.19f, -0.63f, -0.01f);

            Set(JointId.HipLeft, -0.08f, -0.53f, 0.04f);
            Set(JointId.KneeLeft, -0.09f, -0.97f, 0.03f);
            Set(JointId.AnkleLeft, -0.09f, -1.36f, 0.06f);
            Set(JointId.FootLeft, -0.09f, -1.42f, -0.04f);
            Set(JointId.HipRight, 0.08f, -0.53f, 0.04f);
            Set(JointId.KneeRight, 0.09f, -0.97f, 0.03f);
            Set(JointId.AnkleRight, 0.09f, -1.36f, 0.06f);
            Set(JointId.FootRight, 0.09f, -1.42f, -0.04f);
            return o;
        }
    }
}
