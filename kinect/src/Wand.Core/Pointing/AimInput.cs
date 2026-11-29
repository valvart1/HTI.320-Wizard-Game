using Wand.Core.IrTip;

namespace Wand.Core.Pointing
{
    /// <summary>
    /// One frame of what the pointing needs, in Kinect camera space (m): the wand arm's joints, the head and the torso,
    /// and the infrared tape at the wand's tip. Made by <see cref="From"/> for the player's body; read back from a
    /// samples file by <see cref="PointingSamplesTsv"/>.
    /// <para>
    /// A joint that is NotTracked (or not finite) is <see cref="Vec3.Zero"/>; an Inferred one keeps its position (the
    /// flags tell the quality). "Hand", "Wrist", "Elbow" and "HandTip" are the wand arm's (the right one, the left one
    /// when left-handed).
    /// </para>
    /// </summary>
    public struct AimInput
    {
        /// <summary>Seconds (the frame's time).</summary>
        public double Time;

        /// <summary>Hand: Tracked or Inferred. Elbow, Head: Tracked only.</summary>
        public bool HandTracked, ElbowTracked, HeadTracked;

        /// <summary>The joints (camera space, m); Zero when NotTracked.</summary>
        public Vec3 Hand, Wrist, Elbow, HandTip, Head, Neck, SpineShoulder, ShoulderLeft, ShoulderRight, SpineBase;

        /// <summary>True when the detector found the tape in this frame.</summary>
        public bool TapeFound;

        /// <summary>Unit ray from the camera origin through the tape pixel (normalize(TipCamera)); Zero when not found.</summary>
        public Vec3 TapeRay;

        /// <summary>The detector's TipCamera (on <see cref="TapeRay"/>); Zero when not found.</summary>
        public Vec3 TapePoint;

        /// <summary>The detector's wand length used for <see cref="TapePoint"/> (m); also when not found.</summary>
        public float WandLength;

        /// <summary>
        /// The frame for <paramref name="body"/> (null: nothing tracked) and the detector's observation for the same body's
        /// wand hand (null: nobody looked). Never throws.
        /// </summary>
        public static AimInput From(double time, BodyFrame body, IrTipObservation? tip, bool leftHanded)
        {
            var input = new AimInput { Time = time };
            if (body != null)
            {
                JointSample hand = body[leftHanded ? JointId.HandLeft : JointId.HandRight];
                JointSample elbow = body[leftHanded ? JointId.ElbowLeft : JointId.ElbowRight];
                JointSample head = body[JointId.Head];
                input.Hand = Position(hand);
                input.Wrist = Position(body[leftHanded ? JointId.WristLeft : JointId.WristRight]);
                input.Elbow = Position(elbow);
                input.HandTip = Position(body[leftHanded ? JointId.HandTipLeft : JointId.HandTipRight]);
                input.Head = Position(head);
                input.Neck = Position(body[JointId.Neck]);
                input.SpineShoulder = Position(body[JointId.SpineShoulder]);
                input.ShoulderLeft = Position(body[JointId.ShoulderLeft]);
                input.ShoulderRight = Position(body[JointId.ShoulderRight]);
                input.SpineBase = Position(body[JointId.SpineBase]);
                input.HandTracked = hand.State != TrackingLevel.NotTracked && input.Hand != Vec3.Zero;
                input.ElbowTracked = elbow.State == TrackingLevel.Tracked && input.Elbow != Vec3.Zero;
                input.HeadTracked = head.State == TrackingLevel.Tracked && input.Head != Vec3.Zero;
            }

            if (tip.HasValue)
            {
                IrTipObservation t = tip.Value;
                input.WandLength = float.IsNaN(t.WandLength) || float.IsInfinity(t.WandLength) ? 0f : t.WandLength;
                if (t.Found && t.TipCamera.IsFinite && t.TipCamera.LengthSquared > 1e-8f)
                {
                    input.TapeFound = true;
                    input.TapePoint = t.TipCamera;
                    input.TapeRay = t.TipCamera.Normalized;
                }
            }
            return input;
        }

        private static Vec3 Position(JointSample joint) =>
            joint.State != TrackingLevel.NotTracked && joint.Position.IsFinite ? joint.Position : Vec3.Zero;

        /// <summary>True when <paramref name="v"/> is a usable joint position (finite and not Zero).</summary>
        public static bool Has(Vec3 v) => v.IsFinite && v != Vec3.Zero;
    }
}
