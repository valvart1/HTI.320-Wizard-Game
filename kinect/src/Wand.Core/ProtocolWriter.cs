using System;
using System.Globalization;
using System.Threading;

namespace Wand.Core
{
    /// <summary>
    /// Builds the JSON messages of PROTOCOL.md (field names and order exactly as documented,
    /// numbers with 3 decimals in the invariant culture). One instance owns the "seq" counter:
    /// the first message gets seq 1 and every message built after that gets the next number,
    /// also when several threads build messages at once. Use a single instance per bridge run.
    /// </summary>
    public sealed class ProtocolWriter
    {
        /// <summary>Value of the "version" field in status messages.</summary>
        public const string ProtocolVersion = "1";

        // Values for the status message's "sensor" field.
        public const string SensorOk = "ok";
        public const string SensorUnavailable = "unavailable";
        public const string SensorReplay = "replay";

        private long _seq;

        /// <summary>The seq of the most recently built message (0 before the first one).</summary>
        public long LastSeq => Interlocked.Read(ref _seq);

        /// <summary>{"type":"wand","seq":..,"t":..,"tracked":..,"pos":[x,y,z],"dir":[x,y,z],"screen":[x,y],"speed":..}</summary>
        public string Wand(WandPose pose)
        {
            return Begin("wand", pose.Time)
                .Bool("tracked", pose.Tracked)
                .Array("pos", pose.Position.X, pose.Position.Y, pose.Position.Z)
                .Array("dir", pose.Direction.X, pose.Direction.Y, pose.Direction.Z)
                .Array("screen", pose.ScreenX, pose.ScreenY)
                .Number("speed", pose.Speed)
                .ToString();
        }

        /// <summary>{"type":"cast_start","seq":..,"t":..}</summary>
        public string CastStart(double t)
        {
            return Begin("cast_start", t).ToString();
        }

        /// <summary>
        /// {"type":"spell","seq":..,"t":..,"gesture":..,"spell":..,"confidence":..,"duration":..}.
        /// If the event has no Spell, it is looked up from the gesture with <see cref="SpellBook"/>.
        /// </summary>
        public string Spell(GestureEvent e)
        {
            if (e == null) throw new ArgumentNullException(nameof(e));
            string spell = string.IsNullOrEmpty(e.Spell) ? SpellBook.SpellFor(e.Gesture) : e.Spell;
            return Begin("spell", e.Time)
                .String("gesture", e.Gesture)
                .String("spell", spell)
                .Number("confidence", e.Confidence)
                .Number("duration", e.Duration)
                .ToString();
        }

        /// <summary>
        /// {"type":"cast_fail","seq":..,"t":..,"reason":..,"best":..,"confidence":..,"duration":..}.
        /// "best" is the event's Gesture; an empty Reason is sent as "unrecognized".
        /// </summary>
        public string CastFail(GestureEvent e)
        {
            if (e == null) throw new ArgumentNullException(nameof(e));
            string reason = string.IsNullOrEmpty(e.Reason) ? "unrecognized" : e.Reason;
            return Begin("cast_fail", e.Time)
                .String("reason", reason)
                .String("best", e.Gesture)
                .Number("confidence", e.Confidence)
                .Number("duration", e.Duration)
                .ToString();
        }

        /// <summary>The message for a gesture event: cast_start, spell or cast_fail depending on its Kind.</summary>
        public string FromGestureEvent(GestureEvent e)
        {
            if (e == null) throw new ArgumentNullException(nameof(e));
            switch (e.Kind)
            {
                case GestureEventKind.CastStarted: return CastStart(e.Time);
                case GestureEventKind.Recognized: return Spell(e);
                case GestureEventKind.Failed: return CastFail(e);
                default: throw new ArgumentOutOfRangeException(nameof(e), e.Kind, "Unknown gesture event kind");
            }
        }

        /// <summary>{"type":"player","seq":..,"t":..,"present":..,"id":"&lt;tracking id&gt;"}</summary>
        public string Player(double t, bool present, ulong trackingId)
        {
            return Begin("player", t)
                .Bool("present", present)
                .String("id", trackingId.ToString(CultureInfo.InvariantCulture))
                .ToString();
        }

        /// <summary>
        /// {"type":"status","seq":..,"t":..,"sensor":..,"fps":..,"player":..,"version":"1"}.
        /// <paramref name="sensor"/> is <see cref="SensorOk"/>, <see cref="SensorUnavailable"/> or <see cref="SensorReplay"/>.
        /// </summary>
        public string Status(double t, string sensor, float fps, bool player)
        {
            return Begin("status", t)
                .String("sensor", sensor)
                .Number("fps", fps)
                .Bool("player", player)
                .String("version", ProtocolVersion)
                .ToString();
        }

        private JsonObjectBuilder Begin(string type, double t)
        {
            return new JsonObjectBuilder()
                .String("type", type)
                .Integer("seq", Interlocked.Increment(ref _seq))
                .Number("t", t);
        }
    }
}
