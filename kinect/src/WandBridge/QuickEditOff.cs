using System;
using System.Runtime.InteropServices;

namespace WandBridge
{
    /// <summary>
    /// Turns off QuickEdit in the console window while WandBridge runs, and turns it back on at the end.
    /// <para>
    /// With QuickEdit on (the default for classic console windows), a click into the window or a text
    /// selection pauses the program at its next console write, until Enter or Esc is pressed. The bridge
    /// writes a status line every second from its main loop, so the whole bridge would freeze: no wand
    /// or status messages, and Unity reports the bridge as disconnected after 2 s.
    /// </para>
    /// <para>
    /// Does nothing when there is no console window to change (input redirected, e.g. run-in-desktop.ps1)
    /// or when QuickEdit is already off. In Windows Terminal selecting text never pauses the program, and
    /// changing the mode there is harmless.
    /// </para>
    /// </summary>
    internal sealed class QuickEditOff : IDisposable
    {
        private const int StdInputHandle = -10;
        private const uint EnableQuickEditMode = 0x0040;
        private const uint EnableExtendedFlags = 0x0080; // must be set for a QuickEdit change to take effect

        private readonly IntPtr _input;
        private readonly uint _oldMode;
        private readonly bool _changed;

        public QuickEditOff()
        {
            try
            {
                if (Console.IsInputRedirected)
                    return;
                _input = GetStdHandle(StdInputHandle);
                if (_input == IntPtr.Zero || _input == new IntPtr(-1) || !GetConsoleMode(_input, out _oldMode))
                    return;
                if ((_oldMode & EnableQuickEditMode) == 0)
                    return;
                _changed = SetConsoleMode(_input, (_oldMode & ~EnableQuickEditMode) | EnableExtendedFlags);
            }
            catch (Exception)
            {
                // No console API here: then there is no QuickEdit to worry about either.
            }
        }

        public void Dispose()
        {
            if (!_changed)
                return;
            try { SetConsoleMode(_input, _oldMode | EnableExtendedFlags); }
            catch (Exception) { }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetConsoleMode(IntPtr handle, out uint mode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleMode(IntPtr handle, uint mode);
    }
}
