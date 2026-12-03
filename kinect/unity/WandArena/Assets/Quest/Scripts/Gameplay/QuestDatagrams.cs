using System.Globalization;
using System.Text;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// Writes WandBridge's UDP messages (kinect/PROTOCOL.md, version 1) as JSON, for QuestAutopilot, which plays
    /// the bridge's part inside the game. Numbers always use '.' (invariant culture): the laptop's locale writes
    /// a decimal comma, and WandReceiver would drop such a message as malformed.
    /// </summary>
    public static class QuestDatagrams
    {
        private static readonly StringBuilder Text = new StringBuilder(256);
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>The wand pose, about 30 times a second.</summary>
        public static string Wand(int seq, double t, bool tracked, Vector3 pos, Vector3 dir, Vector2 screen, float speed)
        {
            Begin("wand", seq, t);
            Text.Append(",\"tracked\":").Append(tracked ? "true" : "false");
            Text.Append(",\"pos\":"); Vector(pos);
            Text.Append(",\"dir\":"); Vector(dir);
            Text.Append(",\"screen\":[").Append(Number(screen.x)).Append(',').Append(Number(screen.y)).Append(']');
            Text.Append(",\"speed\":").Append(Number(speed));
            return End();
        }

        /// <summary>A gesture started.</summary>
        public static string CastStart(int seq, double t)
        {
            Begin("cast_start", seq, t);
            return End();
        }

        /// <summary>A gesture was recognized. The bridge's spell name is left out: WandInput then uses the gesture.</summary>
        public static string Spell(int seq, double t, string gesture, float confidence, float duration)
        {
            Begin("spell", seq, t);
            Text.Append(",\"gesture\":"); Quoted(gesture);
            Text.Append(",\"confidence\":").Append(Number(confidence));
            Text.Append(",\"duration\":").Append(Number(duration));
            return End();
        }

        /// <summary>A gesture was not accepted (reason: unrecognized, too_short, too_long, lost_tracking).</summary>
        public static string CastFail(int seq, double t, string reason, string best, float confidence, float duration)
        {
            Begin("cast_fail", seq, t);
            Text.Append(",\"reason\":"); Quoted(reason);
            Text.Append(",\"best\":"); Quoted(best);
            Text.Append(",\"confidence\":").Append(Number(confidence));
            Text.Append(",\"duration\":").Append(Number(duration));
            return End();
        }

        /// <summary>A player stepped in or left.</summary>
        public static string Player(int seq, double t, bool present, string id)
        {
            Begin("player", seq, t);
            Text.Append(",\"present\":").Append(present ? "true" : "false");
            Text.Append(",\"id\":"); Quoted(id);
            return End();
        }

        /// <summary>The heartbeat, once a second.</summary>
        public static string Status(int seq, double t, string sensor, float fps, bool player, string version)
        {
            Begin("status", seq, t);
            Text.Append(",\"sensor\":"); Quoted(sensor);
            Text.Append(",\"fps\":").Append(Number(fps));
            Text.Append(",\"player\":").Append(player ? "true" : "false");
            Text.Append(",\"version\":"); Quoted(version);
            return End();
        }

        // ---------------------------------------------------------------- plumbing

        private static void Begin(string type, int seq, double t)
        {
            Text.Length = 0;
            Text.Append("{\"type\":\"").Append(type).Append("\",\"seq\":").Append(seq.ToString(Inv));
            Text.Append(",\"t\":").Append(t.ToString("0.000", Inv));
        }

        private static string End()
        {
            Text.Append('}');
            return Text.ToString();
        }

        private static string Number(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) value = 0f;
            return value.ToString("0.000", Inv);
        }

        private static void Vector(Vector3 v)
        {
            Text.Append('[').Append(Number(v.x)).Append(',').Append(Number(v.y)).Append(',').Append(Number(v.z)).Append(']');
        }

        private static void Quoted(string value)
        {
            Text.Append('"');
            foreach (char c in value ?? "")
            {
                if (c == '"' || c == '\\') Text.Append('\\');
                if (c >= ' ') Text.Append(c);
            }
            Text.Append('"');
        }
    }
}
