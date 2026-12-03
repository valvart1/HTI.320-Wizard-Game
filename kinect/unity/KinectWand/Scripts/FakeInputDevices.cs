using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace KinectWand
{
    /// <summary>
    /// Mouse and number keys for WandInput's fake mode. Works with the new Input System package, the old
    /// Input Manager, or both (Project Settings > Player > Active Input Handling); the new one wins when both
    /// are enabled. All the #if juggling lives here so WandInput stays readable.
    /// </summary>
    internal static class FakeInputDevices
    {
#if ENABLE_INPUT_SYSTEM
        private static readonly Key[] DigitKeys = { Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4 };
        private static readonly Key[] NumpadKeys = { Key.Numpad0, Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4 };
#elif ENABLE_LEGACY_INPUT_MANAGER
        private static readonly KeyCode[] DigitKeys = { KeyCode.Alpha0, KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4 };
        private static readonly KeyCode[] NumpadKeys = { KeyCode.Keypad0, KeyCode.Keypad1, KeyCode.Keypad2, KeyCode.Keypad3, KeyCode.Keypad4 };
#endif

        /// <summary>Mouse position in screen pixels, (0,0) = bottom-left. False if there is no mouse.</summary>
        public static bool TryGetMousePosition(out Vector2 pixels)
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                pixels = mouse.position.ReadValue();
                return true;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.mousePresent)
            {
                pixels = Input.mousePosition;
                return true;
            }
#endif
            pixels = Vector2.zero;
            return false;
        }

        /// <summary>
        /// The lowest digit 0..maxDigit whose key (top row or numpad) went down this frame, or -1 if none.
        /// </summary>
        public static int GetPressedDigit(int maxDigit)
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return -1;
            for (int digit = 0; digit <= maxDigit && digit < DigitKeys.Length; digit++)
            {
                KeyControl top = keyboard[DigitKeys[digit]];
                KeyControl pad = keyboard[NumpadKeys[digit]];
                if (top.wasPressedThisFrame || pad.wasPressedThisFrame) return digit;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            for (int digit = 0; digit <= maxDigit && digit < DigitKeys.Length; digit++)
            {
                if (Input.GetKeyDown(DigitKeys[digit]) || Input.GetKeyDown(NumpadKeys[digit])) return digit;
            }
#endif
            return -1;
        }

        /// <summary>False when neither input backend is enabled, so fake mode cannot read anything.</summary>
        public static bool IsAvailable
        {
            get
            {
#if ENABLE_INPUT_SYSTEM || ENABLE_LEGACY_INPUT_MANAGER
                return true;
#else
                return false;
#endif
            }
        }
    }
}
