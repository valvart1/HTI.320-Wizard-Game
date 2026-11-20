namespace Wand.Gestures.Synthetic
{
    /// <summary>
    /// Shape and timing of one synthetic gesture for <see cref="GestureSynth"/>. Sizes are relative to
    /// the nominal gesture: thrust 35 cm toward the screen, swipe_up 45 cm up, circle 40 cm across,
    /// zigzag 30 cm wide x 50 cm tall.
    /// </summary>
    public sealed class GestureShape
    {
        public GestureShape() { }

        public GestureShape(string gesture) { Gesture = gesture; }

        /// <summary>One of the SpellBook gesture names.</summary>
        public string Gesture { get; set; } = SpellBook.Thrust;

        /// <summary>Size multiplier (1 = nominal size).</summary>
        public double Scale { get; set; } = 1.0;

        /// <summary>Seconds from the first to the last moving frame.</summary>
        public double Duration { get; set; } = 0.6;

        /// <summary>Tilts the whole gesture by this angle about <see cref="RotationAxis"/> (degrees).</summary>
        public double RotationDegrees { get; set; }

        public Vec3 RotationAxis { get; set; } = Vec3.Up;

        /// <summary>Left/right mirror. Circle: clockwise instead of counter-clockwise. Zigzag: first stroke goes left.</summary>
        public bool Mirrored { get; set; }

        /// <summary>Circle: where on the circle the tip starts (0 = right of the center, 90 = top).</summary>
        public double StartAngleDegrees { get; set; } = -90;

        /// <summary>Circle: number of loops (people often overshoot a little).</summary>
        public double Turns { get; set; } = 1.05;

        /// <summary>Circle: height / width. Zigzag: width multiplier.</summary>
        public double Aspect { get; set; } = 1.0;

        /// <summary>Zigzag: number of left/right strokes.</summary>
        public int Strokes { get; set; } = 4;

        /// <summary>Thrust / swipe_up: sideways bulge of the stroke as a fraction of its length.</summary>
        public double Bow { get; set; }

        /// <summary>Thrust / swipe_up: direction of the bulge around the stroke axis (degrees).</summary>
        public double BowAngleDegrees { get; set; }

        /// <summary>Thrust: pull the wand back this fraction of the stab right afterwards, without a pause (0 = no pull back).</summary>
        public double ReturnFraction { get; set; }

        /// <summary>Slow random wobble of the path as a fraction of the gesture size (hands are not exact).</summary>
        public double Wobble { get; set; }

        /// <summary>
        /// Fraction of the duration spent speeding up (and again slowing down) at the ends. 0.5 gives a
        /// bell-shaped speed profile (a single stroke); null = a typical value for the gesture.
        /// </summary>
        public double? Ease { get; set; }

        public GestureShape Clone() => (GestureShape)MemberwiseClone();
    }
}
