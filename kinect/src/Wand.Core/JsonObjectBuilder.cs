using System.Globalization;
using System.Text;

namespace Wand.Core
{
    /// <summary>
    /// Minimal hand-written JSON object writer (no library dependencies). Fields are written in
    /// the order they are added. Numbers use the invariant culture with 3 decimals; NaN and
    /// Infinity become 0 because JSON has no way to express them.
    /// </summary>
    internal sealed class JsonObjectBuilder
    {
        private readonly StringBuilder _sb = new StringBuilder(160);
        private bool _first = true;

        public JsonObjectBuilder() => _sb.Append('{');

        public JsonObjectBuilder String(string name, string value)
        {
            Name(name);
            AppendString(_sb, value ?? "");
            return this;
        }

        public JsonObjectBuilder Integer(string name, long value)
        {
            Name(name);
            _sb.Append(value.ToString(CultureInfo.InvariantCulture));
            return this;
        }

        public JsonObjectBuilder Number(string name, double value)
        {
            Name(name);
            _sb.Append(FormatNumber(value));
            return this;
        }

        public JsonObjectBuilder Bool(string name, bool value)
        {
            Name(name);
            _sb.Append(value ? "true" : "false");
            return this;
        }

        public JsonObjectBuilder Array(string name, params double[] values)
        {
            Name(name);
            _sb.Append('[');
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) _sb.Append(',');
                _sb.Append(FormatNumber(values[i]));
            }
            _sb.Append(']');
            return this;
        }

        public override string ToString() => _sb.ToString() + "}";

        /// <summary>3 decimals, '.' separator, NaN/Infinity -> 0, never "-0.000".</summary>
        public static string FormatNumber(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                value = 0;
            string text = value.ToString("F3", CultureInfo.InvariantCulture);
            return text == "-0.000" ? "0.000" : text;
        }

        /// <summary>Appends a quoted JSON string with the required escapes.</summary>
        public static void AppendString(StringBuilder sb, string value)
        {
            sb.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        private void Name(string name)
        {
            if (!_first) _sb.Append(',');
            _first = false;
            AppendString(_sb, name);
            _sb.Append(':');
        }
    }
}
