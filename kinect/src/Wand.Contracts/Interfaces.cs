using System;
using System.Collections.Generic;

namespace Wand
{
    /// <summary>Live Kinect or a replayed recording.</summary>
    public interface IBodySource : IDisposable
    {
        /// <summary>For logs, e.g. "kinect" or "replay:circle_01.rec".</summary>
        string Name { get; }

        /// <summary>False while the sensor is missing or stalled.</summary>
        bool IsAvailable { get; }

        /// <summary>True when a replay has reached its end. Always false for a live sensor.</summary>
        bool IsFinished { get; }

        /// <summary>Non-blocking. True if a new frame arrived since the previous call.</summary>
        bool TryGetFrame(out SensorFrame frame);
    }

    /// <summary>Picks the one player who controls the wand from the tracked bodies.</summary>
    public interface IPlayerSelector
    {
        /// <summary>Returns the selected body or null if nobody suitable is tracked.</summary>
        BodyFrame Select(SensorFrame frame);

        void Reset();
    }

    /// <summary>Wand state in game space (PROTOCOL.md "Coordinates").</summary>
    public struct WandPose
    {
        public double Time;

        /// <summary>False when the wand hand is not tracked; the other fields then hold the last good values.</summary>
        public bool Tracked;

        /// <summary>Wand tip, game space meters (x = player's right, y = up, z = toward screen; origin SpineShoulder).</summary>
        public Vec3 Position;

        /// <summary>Unit pointing direction, game space.</summary>
        public Vec3 Direction;

        /// <summary>0..1 viewport coordinates, (0,0) = bottom-left.</summary>
        public float ScreenX;
        public float ScreenY;

        /// <summary>Smoothed tip speed, m/s.</summary>
        public float Speed;
    }

    /// <summary>Turns the selected body's joints into a smoothed wand pose.</summary>
    public interface IWandEstimator
    {
        /// <summary>body == null means no player this frame (returns Tracked = false).</summary>
        WandPose Update(double time, BodyFrame body);

        void Reset();
    }

    public enum GestureEventKind { CastStarted, Recognized, Failed }

    public sealed class GestureEvent
    {
        public GestureEventKind Kind { get; set; }
        public double Time { get; set; }

        /// <summary>Recognized: the gesture. Failed: closest gesture or "".</summary>
        public string Gesture { get; set; } = "";

        /// <summary>Recognized only (see SpellBook).</summary>
        public string Spell { get; set; } = "";

        /// <summary>0..1.</summary>
        public float Confidence { get; set; }

        /// <summary>Gesture length in seconds (Recognized / Failed).</summary>
        public float Duration { get; set; }

        /// <summary>Failed only: "unrecognized", "too_short", "too_long" or "lost_tracking".</summary>
        public string Reason { get; set; } = "";
    }

    /// <summary>Segments the wand pose stream into gestures and classifies them.</summary>
    public interface IGestureRecognizer
    {
        /// <summary>Feed every wand pose (~30 Hz). Returns the events this pose produced (usually none).</summary>
        IReadOnlyList<GestureEvent> Update(WandPose pose);

        void Reset();
    }

    /// <summary>Where protocol messages go (UDP in the bridge, a list in tests).</summary>
    public interface IMessageSink : IDisposable
    {
        void Send(string json);
    }

    /// <summary>Gesture → spell mapping (PROTOCOL.md).</summary>
    public static class SpellBook
    {
        public const string Thrust = "thrust";
        public const string Circle = "circle";
        public const string Zigzag = "zigzag";
        public const string SwipeUp = "swipe_up";

        public static readonly IReadOnlyDictionary<string, string> GestureToSpell = new Dictionary<string, string>
        {
            [Thrust] = "bolt",
            [Circle] = "shield",
            [Zigzag] = "lightning",
            [SwipeUp] = "levitate",
        };

        /// <summary>Spell name for a gesture, or the gesture name itself for gestures without a mapping.</summary>
        public static string SpellFor(string gesture) =>
            gesture != null && GestureToSpell.TryGetValue(gesture, out var spell) ? spell : gesture ?? "";
    }
}
