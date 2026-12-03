using System;

namespace WandBridge
{
    /// <summary>
    /// Console output for the long-running commands: a status line once per second plus ordinary log lines.
    /// In an interactive console window the status line is rewritten in place (with '\r'), so it does
    /// not scroll the log away. When the output is redirected (a file, a pipe, run-in-desktop.ps1)
    /// every status is a plain line of its own, because '\r' tricks only make a mess of log files.
    /// </summary>
    internal sealed class ConsoleOutput
    {
        private readonly object _lock = new object();
        private readonly bool _inPlace = !Console.IsOutputRedirected;
        private int _statusLength;   // characters of the in-place status line now on screen (0 = none)

        /// <summary>A normal line of output (events, messages, warnings).</summary>
        public void Line(string text)
        {
            lock (_lock)
            {
                ClearStatus();
                Console.WriteLine(text);
            }
        }

        /// <summary>An error or warning, to stderr.</summary>
        public void Error(string text)
        {
            lock (_lock)
            {
                ClearStatus();
                Console.Out.Flush();
                Console.Error.WriteLine(text);
            }
        }

        /// <summary>The once-per-second status line.</summary>
        public void Status(string text)
        {
            lock (_lock)
            {
                if (!_inPlace)
                {
                    Console.WriteLine(text);
                    return;
                }

                // A line longer than the window would wrap and '\r' would only return to its last row.
                int width = WindowWidth();
                if (text.Length > width - 1)
                    text = text.Substring(0, Math.Max(0, width - 1));
                Console.Write("\r" + text.PadRight(_statusLength));
                _statusLength = text.Length;
            }
        }

        /// <summary>Ends an in-place status line so the next output starts on a fresh line.</summary>
        public void EndStatus()
        {
            lock (_lock)
            {
                if (_statusLength > 0)
                {
                    Console.WriteLine();
                    _statusLength = 0;
                }
            }
        }

        private void ClearStatus()
        {
            if (_statusLength == 0)
                return;
            Console.Write("\r" + new string(' ', _statusLength) + "\r");
            _statusLength = 0;
        }

        private static int WindowWidth()
        {
            try
            {
                int width = Console.WindowWidth;
                return width > 10 ? width : 120;
            }
            catch (Exception)
            {
                return 120; // no real console window
            }
        }
    }
}
