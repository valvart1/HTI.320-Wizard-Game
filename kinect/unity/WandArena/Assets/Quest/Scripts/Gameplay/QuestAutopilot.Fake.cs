using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using KinectWand;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif

namespace WandQuest
{
    /// <summary>
    /// -quest-autopilot -quest-autopilot-fake: the autopilot plays FAKE MODE, the way a tester without a Kinect plays
    /// (the mouse is the wand, the keys 1-4 cast: 1 thrust, 2 circle, 3 zigzag, 4 swipe up, 0 a failed cast). It
    /// switches WandInput to FakeMode.Always (the stand-in bridge's datagrams are then ignored, as a real bridge's
    /// are) and drives a virtual Input System mouse and keyboard that WandInput's fake mode reads: the pointer is
    /// the mouse, each gesture a digit key pressed so that its result comes when the bridge's would. At the code
    /// door (run it with -quest-keypad off) the code is typed at once: each key reaches fake mode as a digit key
    /// (the director must ignore those casts in the code phase) and the code entry as QuestKeys hands it on
    /// (QuestKeypad.Keyboard; QuestKeys reads the old Input Manager, which a virtual device cannot reach).
    /// Only the plain run: with -quest-autopilot-mistakes, -trouble or -stuck it says so and plays them as they are.
    /// Proves on the Mac that fake mode plays every stage of the run (QUEST-SPEC-ACTS-2-3.md 8.7).
    /// </summary>
    public partial class QuestAutopilot
    {
        private const string FakeSwitch = "-quest-autopilot-fake";

        private bool fakeRun;
        private float fakeCastDelay = 0.4f;     // WandInput's: the fake cast's result comes this long after the key
#if ENABLE_INPUT_SYSTEM
        private Mouse fakeMouse;
        private Keyboard fakeKeyboard;
        private InputSettings.BackgroundBehavior backgroundBefore;
        private bool backgroundChanged;
        private Vector2 fakeMouseSent = new Vector2(-1f, -1f);
#endif

        /// <summary>True when this run plays fake mode (the switch on the command line).</summary>
        private bool FakeRun => fakeRun;

        private static bool FakeSwitchGiven()
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (string.Equals(arg, FakeSwitch, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Start: fake mode on, the virtual mouse and keyboard added (only with the switch).</summary>
        private void StartFake()
        {
            if (!FakeSwitchGiven()) return;
#if ENABLE_INPUT_SYSTEM
            if (Mistakes || TroubleRun || StuckRun)
                Debug.LogWarning("[Quest] AUTOPILOT fake mode plays the plain run; the mistakes, trouble and stuck variants are played as they are");
            FieldInfo delay = typeof(WandInput).GetField("fakeCastDelay", BindingFlags.Instance | BindingFlags.NonPublic);
            if (delay != null && delay.FieldType == typeof(float)) fakeCastDelay = (float)delay.GetValue(wand);
            // The player window may not have the focus (or there is none: -batchmode): the virtual devices must still be read.
            backgroundBefore = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            backgroundChanged = true;
            fakeMouse = InputSystem.AddDevice<Mouse>("QuestAutopilotMouse");
            fakeKeyboard = InputSystem.AddDevice<Keyboard>("QuestAutopilotKeyboard");
            fakeMouse.MakeCurrent();
            fakeKeyboard.MakeCurrent();
            fakeRun = true;
            wand.FakeMode = FakeMode.Always;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[Quest] AUTOPILOT fake mode: a virtual mouse is the wand, the keys 1-4 cast (each result {0:0.00} s after its key)", fakeCastDelay));
#else
            Debug.LogWarning("[Quest] AUTOPILOT fake mode needs the Input System (Active Input Handling): playing through the stand-in bridge");
#endif
        }

        private void StopFake()
        {
#if ENABLE_INPUT_SYSTEM
            if (fakeMouse != null) InputSystem.RemoveDevice(fakeMouse);
            if (fakeKeyboard != null) InputSystem.RemoveDevice(fakeKeyboard);
            fakeMouse = null;
            fakeKeyboard = null;
            if (backgroundChanged) InputSystem.settings.backgroundBehavior = backgroundBefore;
            backgroundChanged = false;
#endif
            fakeRun = false;
        }

        /// <summary>Every frame of a fake run: the virtual mouse goes where the pointer (the hand) is.</summary>
        private void FakeUpdate()
        {
#if ENABLE_INPUT_SYSTEM
            if (fakeMouse == null) return;
            Vector2 pixels = new Vector2(Mathf.Clamp01(pointer.x) * Screen.width, Mathf.Clamp01(pointer.y) * Screen.height);
            if ((pixels - fakeMouseSent).sqrMagnitude < 0.01f) return;
            fakeMouseSent = pixels;
            InputSystem.QueueStateEvent(fakeMouse, new MouseState { position = pixels });
            fakeMouse.MakeCurrent();
#endif
        }

        /// <summary>
        /// A gesture in fake mode: its digit key, pressed so that the result comes when the bridge's would (after
        /// 'duration'): cast_start at the key, the result fakeCastDelay later. Then the hand's usual half second.
        /// </summary>
        private IEnumerator FakeGesture(string gesture, float duration)
        {
            yield return new WaitForSecondsRealtime(Mathf.Max(0f, duration - fakeCastDelay));
            int digit = FakeDigit(gesture);
            if (digit < 0)
            {
                Debug.LogWarning("[Quest] AUTOPILOT fake mode has no key for the gesture " + gesture + ": a failed cast (0) instead");
                digit = 0;
            }
            yield return PressDigit(digit);
            yield return new WaitForSecondsRealtime(fakeCastDelay + 0.5f);
        }

        /// <summary>Fake mode's keys (WandInput): 1 thrust, 2 circle, 3 zigzag, 4 swipe up; 0 a failed cast; -1 none.</summary>
        public static int FakeDigit(string gesture)
        {
            switch (gesture)
            {
                case "thrust": return 1;
                case "circle": return 2;
                case "zigzag": return 3;
                case "swipe_up": return 4;
                case "": return 0;
                default: return -1;
            }
        }

        /// <summary>The digit key down for two frames, then up (the top row's key).</summary>
        private IEnumerator PressDigit(int digit)
        {
#if ENABLE_INPUT_SYSTEM
            if (fakeKeyboard == null || digit < 0 || digit > 9) yield break;
            yield return PressKey(digit == 0 ? Key.Digit0 : Key.Digit1 + (digit - 1));
#else
            yield break;
#endif
        }

#if ENABLE_INPUT_SYSTEM
        // Key.Digit1 .. Key.Digit9, Key.Digit0 follow each other in the Input System's Key enum (Digit0 is last).
        private IEnumerator PressKey(Key key)
        {
            InputSystem.QueueStateEvent(fakeKeyboard, new KeyboardState(key));
            fakeKeyboard.MakeCurrent();
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(fakeKeyboard, new KeyboardState());
            yield return null;
        }
#endif

        /// <summary>
        /// The code typed on the computer's keyboard in a fake run, 0.5 s apart ('\b' = Backspace). One key reaches both
        /// input systems in the same frame, as a real key does: fake mode's digit key (WandInput, execution order -90,
        /// starts its cast; the director ignores casts begun at the code door) and then the code entry
        /// (QuestKeypad.Keyboard, as QuestKeys, order 0, hands the same key on).
        /// </summary>
        private IEnumerator FakeTypeKeyboard(string keys)
        {
            foreach (char key in keys)
            {
                float start = Time.unscaledTime;
#if ENABLE_INPUT_SYSTEM
                bool down = false;
                if (fakeKeyboard != null && (key == '\b' || (key >= '0' && key <= '9')))
                {
                    Key k = key == '\b' ? Key.Backspace : key == '0' ? Key.Digit0 : Key.Digit1 + (key - '1');
                    InputSystem.QueueStateEvent(fakeKeyboard, new KeyboardState(k));
                    fakeKeyboard.MakeCurrent();
                    down = true;
                    yield return null;      // the next frame: the input update has the key down, WandInput's Update has seen it
                }
#endif
                if (keypad != null) keypad.Keyboard(key);
#if ENABLE_INPUT_SYSTEM
                if (down)
                {
                    yield return null;
                    InputSystem.QueueStateEvent(fakeKeyboard, new KeyboardState());
                }
#endif
                yield return new WaitForSecondsRealtime(Mathf.Max(0f, 0.5f - (Time.unscaledTime - start)));
            }
        }
    }
}
