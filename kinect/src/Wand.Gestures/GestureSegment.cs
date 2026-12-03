using System;
using System.Collections.Generic;

namespace Wand.Gestures
{
    /// <summary>One finished movement cut out of the pose stream: tip positions (game space) with their times.</summary>
    public sealed class GestureSegment
    {
        public GestureSegment(IReadOnlyList<Vec3> points, IReadOnlyList<double> times)
        {
            if (points == null) throw new ArgumentNullException(nameof(points));
            if (times == null) throw new ArgumentNullException(nameof(times));
            if (points.Count != times.Count) throw new ArgumentException("points and times must have the same length");
            if (points.Count == 0) throw new ArgumentException("a segment needs at least one point");
            Points = points;
            Times = times;
        }

        public IReadOnlyList<Vec3> Points { get; }
        public IReadOnlyList<double> Times { get; }

        public double StartTime => Times[0];
        public double EndTime => Times[Times.Count - 1];
        public double Duration => EndTime - StartTime;

        /// <summary>
        /// Consecutive movements joined into one (in time order, each starting after the previous one ended).
        /// A gap between two of them of 1.5 to <paramref name="maxGap"/>/<paramref name="step"/> steps is filled
        /// in along a straight line, <paramref name="step"/> seconds apart, as the Segmenter fills gaps in the
        /// poses (SegmenterOptions.InterpolationStep, MaxFrameGap); a longer gap stays a jump.
        /// </summary>
        public static GestureSegment Join(IReadOnlyList<GestureSegment> parts, double step, double maxGap)
        {
            if (parts == null || parts.Count == 0) throw new ArgumentException("nothing to join");
            var points = new List<Vec3>();
            var times = new List<double>();
            foreach (GestureSegment part in parts)
            {
                if (times.Count > 0)
                {
                    if (part.StartTime <= times[times.Count - 1]) throw new ArgumentException("the parts must follow each other in time");
                    Vec3 from = points[points.Count - 1];
                    double fromTime = times[times.Count - 1], gap = part.StartTime - fromTime;
                    if (step > 0 && gap >= 1.5 * step && gap <= maxGap)
                    {
                        int steps = (int)Math.Round(gap / step);
                        for (int k = 1; k < steps; k++)
                        {
                            double s = (double)k / steps;
                            points.Add(Vec3.Lerp(from, part.Points[0], (float)s));
                            times.Add(fromTime + s * gap);
                        }
                    }
                }
                points.AddRange(part.Points);
                times.AddRange(part.Times);
            }
            return new GestureSegment(points, times);
        }
    }

    public enum SegmentEventKind
    {
        /// <summary>A real cast started (maps to GestureEventKind.CastStarted).</summary>
        Started,

        /// <summary>The cast ended normally; <see cref="SegmentEvent.Segment"/> holds the movement to classify.</summary>
        Completed,

        /// <summary>The cast was aborted; <see cref="SegmentEvent.Reason"/> says why.</summary>
        Failed,
    }

    /// <summary>Output of <see cref="Segmenter.Update"/>. Every Started is followed by exactly one Completed or Failed.</summary>
    public sealed class SegmentEvent
    {
        public SegmentEvent(SegmentEventKind kind, double time, double duration, GestureSegment segment = null, string reason = "",
                            Vec3 startPosition = default, bool closedLoop = false)
        {
            ClosedLoop = closedLoop;
            Kind = kind;
            Time = time;
            Duration = duration;
            Segment = segment;
            Reason = reason ?? "";
            StartPosition = startPosition;
        }

        public SegmentEventKind Kind { get; }

        /// <summary>Time of the pose that produced this event.</summary>
        public double Time { get; }

        /// <summary>Completed/Failed: how long the cast lasted, seconds.</summary>
        public double Duration { get; }

        /// <summary>Completed only.</summary>
        public GestureSegment Segment { get; }

        /// <summary>Failed only: "too_long" or "lost_tracking".</summary>
        public string Reason { get; }

        /// <summary>
        /// Completed only: the movement was ended early because its path closed a loop (SegmenterOptions.ClosedLoop):
        /// the wand may still be moving. The recognizer casts the circle.
        /// </summary>
        public bool ClosedLoop { get; }

        /// <summary>Started only: where the wand tip was when the movement began (game space).</summary>
        public Vec3 StartPosition { get; }

        public override string ToString() =>
            Kind + "@" + Time.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + (Reason.Length > 0 ? " " + Reason : "")
            + (ClosedLoop ? " closed_loop" : "");
    }
}
