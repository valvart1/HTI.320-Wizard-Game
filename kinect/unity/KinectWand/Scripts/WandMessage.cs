using System;

namespace KinectWand
{
    /// <summary>
    /// One message from WandBridge (the wire format is described in kinect/PROTOCOL.md).
    /// Every field of every message type lives in this one class so JsonUtility can parse any datagram;
    /// fields that a message type does not use simply keep their default value (0, false, null).
    /// The field names must stay exactly equal to the JSON keys.
    /// </summary>
    [Serializable]
    public class WandMessage
    {
        // Values of the "type" field.
        public const string TypeWand = "wand";
        public const string TypeCastStart = "cast_start";
        public const string TypeSpell = "spell";
        public const string TypeCastFail = "cast_fail";
        public const string TypePlayer = "player";
        public const string TypeStatus = "status";

        // --- every message ---
        public string type;
        public int seq;      // +1 per message sent by the bridge (gaps = lost datagrams)
        public double t;     // seconds since the bridge started

        // --- "wand" ---
        public bool tracked;
        public float[] pos;     // [x, y, z] tip position, game space meters
        public float[] dir;     // [x, y, z] unit pointing direction, game space
        public float[] screen;  // [x, y] viewport coordinates 0..1
        public float speed;     // m/s

        // --- "spell" and "cast_fail" ---
        public string gesture;
        public string spell;
        public float confidence;
        public float duration;
        public string reason;
        public string best;

        // --- "player" ---
        public bool present;
        public string id;

        // --- "status" ---
        public string sensor;
        public float fps;
        public bool player;
        public string version;

        /// <summary>True for the message types this version of the protocol defines.</summary>
        public static bool IsKnownType(string type)
        {
            switch (type)
            {
                case TypeWand:
                case TypeCastStart:
                case TypeSpell:
                case TypeCastFail:
                case TypePlayer:
                case TypeStatus:
                    return true;
                default:
                    return false;
            }
        }
    }
}
