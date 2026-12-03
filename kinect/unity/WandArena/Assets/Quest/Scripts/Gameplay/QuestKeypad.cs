using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using KinectWand;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The box's keypad (QUEST-SPEC-ACTS-2-3.md 3.2, 7.3, 8.2, 8.6): the code door's code, and the operator keys.
    /// It hears the board's "KEY k" lines through ArduinoLink.LineReceived and the injected ones (Inject: the
    /// autopilot, the self test). ArduinoLink.Instance is new after every scene reload, so it subscribes lazily, in
    /// Update, to whichever link is there. The computer's keyboard types into the same entry (Keyboard: QuestKeys
    /// reads 0-9 on the top row or the numpad, Backspace clears like the box's '*'; the autopilot calls it too).
    ///
    /// The code door's own clock lives here too: from CodeShown (the lantern's light shows the numerals) the keys
    /// count, so digits typed during the camera's walk fill the slots. Digits fill the entry, '*' clears it, '#'
    /// only hints, the fourth digit is checked. After codeHelpWrong wrong codes or codeHelpSeconds the box shows the
    /// digits too (HelpGiven). THE PLAYER DOES IT (21 Nov 2026): the door opens only on the right code, from the box
    /// ("keypad") or the keyboard ("keyboard"), or on the operator's Enter ("skip"): never by itself, not at 90 s,
    /// not without a keypad (the box is not "wizard", the keypad is "off", or the board is not connected: Mode
    /// "none", the card says to type the code on the keyboard), not when the board drops mid-stage (Mode becomes
    /// "none"). The rows' codeSelfOpenSeconds and noKeypadSeconds are not read. The clock is unscaled and no presence
    /// rule touches it (2.5); the stuck autopilot's helpTimeScale shortens the help like every other help time.
    ///
    /// Outside the code door: '#' twice within keypadDoubleSeconds restarts (like R); the box never skips (the old "**"
    /// is gone: players touch the box; the operator's skip is the computer's Enter) and no longer picks lengths (22 Nov
    /// 2026: the class demo plays only the full version, and a player at the code door could change the next run by
    /// accident: A / B / C are logged "[Quest] keypad A: ignored (the lengths are gone ...)"); other keys are logged
    /// and ignored. Every line is ignored while the director restarts.
    /// The rules are plain functions (Route, Entry, Doubles, KeyboardChar), which the self test checks.
    /// Its Start runs before the Arduino's and the HUD's (execution order -19), so its CodeShown handler, which sets
    /// Mode, runs before theirs, which read it.
    /// </summary>
    [DefaultExecutionOrder(-19)]
    public class QuestKeypad : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestEvents events;
        public QuestDirector director;

        /// <summary>How the keypad works this run: "box" (real KEY lines), "sim" (injected only) or "none" (no usable keypad: the keyboard types the code).</summary>
        public string Mode { get; private set; } = "none";

        /// <summary>True at the code door while no keypad is usable (Mode "none"): the card says "Type the code on the keyboard".</summary>
        public bool KeyboardOnly => Active && Mode == "none";

        /// <summary>True from CodeShown until the door opens: the keys are the code's.</summary>
        public bool Active { get; private set; }

        /// <summary>Time.frameCount when the keyboard last gave the code door a key (the same key may still reach fake mode in that frame).</summary>
        public int KeyboardFrame { get; private set; } = -10;

        /// <summary>The entry so far, as the slots show it ("47__").</summary>
        public string Shown => entry != null ? entry.Shown : "____";

        /// <summary>Wrong codes so far.</summary>
        public int WrongCodes => entry != null ? entry.Wrong : 0;

        /// <summary>True once the box shows the digits too (after 2 wrong codes or 40 s).</summary>
        public bool HelpShown { get; private set; }

        /// <summary>True once the right code was typed.</summary>
        public bool Right => entry != null && entry.Right;

        /// <summary>Seconds since the code showed (unscaled; the code door's own clock).</summary>
        public float Seconds => Active || shownAt > 0f ? Time.unscaledTime - shownAt : 0f;

        /// <summary>When the help came (unscaled time; +inf before): the code door's highest help.</summary>
        public float HelpShownAt { get; private set; } = float.PositiveInfinity;

        /// <summary>When a code key last came (the box's or the keyboard's; the code's showing counts as one): the abandoned door's restart (QuestDirector).</summary>
        public float LastKeyAt { get; private set; } = float.NegativeInfinity;

        /// <summary>The help came (the box shows the code: SHOW CODE dddd, the card's line).</summary>
        public event Action HelpGiven;

        private Entry entry;
        private readonly Doubles doubles = new Doubles();
        private float shownAt;
        private QuestStageEntry row;
        private ArduinoLink subscribed;
        private Delegate handler;
        private bool warnedNoEvent;
        private readonly Queue<string> pending = new Queue<string>();

        // ArduinoLink's LineReceived (8.6), found by reflection: the event is the INTEGRATOR's change to a file
        // shared with the arena, so this compiles (and simply hears nothing from the board) until it lands.
        private static readonly EventInfo LineEvent = typeof(ArduinoLink).GetEvent("LineReceived", BindingFlags.Public | BindingFlags.Instance);

        // ---------------------------------------------------------------- start and end

        private void Start()
        {
            if (events == null) events = QuestEvents.Instance;
            if (events == null) { enabled = false; return; }
            events.CodeShown += OnCodeShown;
            events.CodeDoorOpened += OnDoorOpened;
            row = events.spells != null ? events.spells.Stage(QuestStage.CodeDoor) : null;
        }

        private void OnDestroy()
        {
            Unsubscribe();
            if (events == null) return;
            events.CodeShown -= OnCodeShown;
            events.CodeDoorOpened -= OnDoorOpened;
        }

        /// <summary>A line as the board sends it ("KEY 4"); the autopilot and the self test call this.</summary>
        public void Inject(string line)
        {
            Handle(line);
        }

        /// <summary>ArduinoLink.LineReceived (main thread).</summary>
        public void OnLine(string line)
        {
            // Only the box's own keys count as typed on the box: in sim mode the board is ignored.
            if (Active && Mode == "sim") return;
            pending.Enqueue(line);
        }

        // ---------------------------------------------------------------- the code door

        private void OnCodeShown(string code)
        {
            Active = true;
            shownAt = Time.unscaledTime;
            entry = new Entry(code, row != null && row.codeDigits > 0 ? row.codeDigits : 4);
            HelpShown = false;
            HelpShownAt = float.PositiveInfinity;
            LastKeyAt = shownAt;
            Mode = ModeNow();
            Debug.Log("[Quest] code door: keypad " + Mode + (Mode == "none" ? " (type the code on the keyboard)" : ""));
        }

        private void OnDoorOpened(string how)
        {
            Active = false;
        }

        /// <summary>The keypad's mode as the switches and the board say now.</summary>
        private static string ModeNow()
        {
            QuestKeypadMode mode = QuestCommandLine.Keypad;
            if (mode == QuestKeypadMode.Sim) return "sim";
            ArduinoLink link = ArduinoLink.Instance;
            bool board = link != null && link.IsConnected;
            return mode == QuestKeypadMode.On && QuestCommandLine.Box == QuestBox.Wizard && board ? "box" : "none";
        }

        private float Scale => director != null ? director.helpTimeScale : 1f;
        private float HelpSeconds => (row != null ? row.codeHelpSeconds : 40f) * Scale;
        private int HelpWrong => row != null && row.codeHelpWrong > 0 ? row.codeHelpWrong : 2;

        private void Update()
        {
            Subscribe();
            while (pending.Count > 0) Handle(pending.Dequeue());
            if (!Active || director == null) return;
            float now = Time.unscaledTime;
            // The board dropped during the stage: no keypad from now on; the door waits for the code on the keyboard (3.2).
            if (Mode == "box" && (ArduinoLink.Instance == null || !ArduinoLink.Instance.IsConnected))
            {
                Mode = "none";
                Debug.Log("[Quest] code door: the box dropped (type the code on the keyboard)");
            }
            else if (Mode == "none" && ModeNow() == "box")
            {
                // The box came back (plugged in again; the game reconnects by itself, 12.4): its keypad again, and the
                // card says "Type the code on the box" (QuestHud follows Mode). QuestArduino shows SHOW CODE again.
                Mode = "box";
                Debug.Log("[Quest] code door: the box is back (type the code on the box)");
            }
            if (!HelpShown && HelpSeconds >= 0f && now - shownAt >= HelpSeconds) GiveHelp(string.Format(CultureInfo.InvariantCulture, "{0:0} s", HelpSeconds));
        }

        private void GiveHelp(string why)
        {
            if (HelpShown) return;
            HelpShown = true;
            HelpShownAt = Time.unscaledTime;
            Debug.Log("[Quest] code help after " + why + ": the box shows the code too");
            HelpGiven?.Invoke();
        }

        // ---------------------------------------------------------------- the keys

        private void Handle(string line)
        {
            if (!TryParse(line, out char key)) return;
            bool restarting = director != null && director.Phase == QuestPhase.Restarting;
            switch (Route(Active, restarting, key))
            {
                case Routed.Ignored:
                    if (restarting) return;
                    Debug.Log("[Quest] keypad " + key + ": ignored" + (IsLengthKey(key) ? " (the lengths are gone: the demo plays the full version)" : ""));
                    return;
                case Routed.Code:
                    CodeKey(key, false);
                    return;
                case Routed.Operator:
                    OperatorKey(key);
                    return;
            }
        }

        /// <summary>
        /// A key typed on the computer's keyboard ('0'-'9'; '*' or '\b' = Backspace, which clears). It counts only at
        /// the code door (from CodeShown until the door opens, not while restarting) and then fills the same entry as
        /// the box's keys, in every keypad mode; returns true when it was taken (the key is then the code's, not fake
        /// mode's). Logged "[Quest] keyboard k (entry)"; the right code opens the door "(keyboard)". QuestKeys and the
        /// autopilot call this.
        /// </summary>
        public bool Keyboard(char key)
        {
            char k = KeyboardChar(key);
            if (k == '\0' || !Active || entry == null) return false;
            if (director != null && director.Phase == QuestPhase.Restarting) return false;
            KeyboardFrame = Time.frameCount;
            CodeKey(k, true);
            return true;
        }

        private void CodeKey(char key, bool keyboard)
        {
            LastKeyAt = Time.unscaledTime;
            Entry.Result result = entry.Press(key);
            if (result == Entry.Result.Ignored)
            {
                Debug.Log((keyboard ? "[Quest] keyboard " : "[Quest] keypad ") + KeyName(key, keyboard) + ": ignored at the code door");
                return;
            }
            // The fourth digit is logged with the whole try ("4721"), then checked; the slots clear after a wrong one.
            string shown = result == Entry.Result.Wrong || result == Entry.Result.Right ? entry.Checked : entry.Shown;
            // The box's key logs "[Quest] keypad k (entry)", the keyboard's "[Quest] keyboard k (entry)" (KeyboardLine); both raise CodeKey.
            if (keyboard) events.RaiseCodeKeyboard(key, shown);
            else events.RaiseCodeKey(key, shown);
            if (result == Entry.Result.Wrong)
            {
                events.RaiseCodeChecked(false, entry.Wrong);
                if (entry.Wrong >= HelpWrong) GiveHelp(entry.Wrong + " wrong codes");
            }
            else if (result == Entry.Result.Right)
            {
                events.RaiseCodeChecked(true, entry.Wrong);
                if (director != null) director.OpenCodeDoor(keyboard ? "keyboard" : "keypad");
            }
        }

        private static string KeyName(char key, bool keyboard) => keyboard && key == '*' ? "Backspace" : key.ToString();

        /// <summary>"[Quest] keyboard 4 (4___)", "[Quest] keyboard Backspace (____)": as QuestEvents.RaiseCodeKeyboard logs it (a plain function).</summary>
        public static string KeyboardLine(char key, string entry) => "[Quest] keyboard " + KeyName(key, true) + " (" + entry + ")";

        /// <summary>A keyboard key as the entry takes it: '0'-'9' as they are, Backspace ('\b' or '*') as '*'; anything else '\0' (a plain function).</summary>
        public static char KeyboardChar(char key)
        {
            if (key >= '0' && key <= '9') return key;
            return key == '\b' || key == '*' ? '*' : '\0';
        }

        private void OperatorKey(char key)
        {
            float window = events.spells != null ? events.spells.keypadDoubleSeconds : QuestStageRows.KeypadDoubleSeconds;
            Doubles.Action action = doubles.Press(key, Time.unscaledTime, window);
            if (action == Doubles.Action.Restart)
            {
                if (director != null) director.Restart("keypad ##");
            }
            else
            {
                Debug.Log("[Quest] keypad " + key + (key == '#' ? ": press it again within 2 s" : ": ignored"));
            }
        }

        // ---------------------------------------------------------------- ArduinoLink.LineReceived, lazily

        private void Subscribe()
        {
            ArduinoLink link = ArduinoLink.Instance;
            if (link == subscribed) return;
            Unsubscribe();
            if (link == null) return;
            if (LineEvent == null)
            {
                if (!warnedNoEvent && QuestCommandLine.Keypad == QuestKeypadMode.On)
                    Debug.LogWarning("[Quest] keypad: this ArduinoLink has no LineReceived yet, so only injected keys reach the game");
                warnedNoEvent = true;
                subscribed = link;
                return;
            }
            handler = Delegate.CreateDelegate(LineEvent.EventHandlerType, this, nameof(OnLine));
            LineEvent.AddEventHandler(link, handler);
            subscribed = link;
        }

        private void Unsubscribe()
        {
            if (subscribed != null && handler != null && LineEvent != null) LineEvent.RemoveEventHandler(subscribed, handler);
            subscribed = null;
            handler = null;
        }

        // ---------------------------------------------------------------- the rules, as plain functions (tested)

        /// <summary>Where a key goes.</summary>
        public enum Routed { Ignored, Code, Operator }

        /// <summary>
        /// Where a key goes: nothing while the director restarts; at the code door (from CodeShown until it opens) to
        /// the code; elsewhere '#' is the operator's (## restarts); '*', A-D and digits are ignored: the box never
        /// skips and no longer picks lengths (the class demo plays the full version, 22 Nov 2026).
        /// </summary>
        public static Routed Route(bool codeActive, bool restarting, char key)
        {
            if (restarting) return Routed.Ignored;
            if (codeActive) return Routed.Code;
            return key == '#' ? Routed.Operator : Routed.Ignored;
        }

        /// <summary>A, B and C: the old length keys (short, medium, full), now ignored.</summary>
        public static bool IsLengthKey(char key) => key == 'A' || key == 'B' || key == 'C';

        /// <summary>"KEY 4" (any case, spaces around) gives '4'; false for any other line.</summary>
        public static bool TryParse(string line, out char key)
        {
            key = '\0';
            if (string.IsNullOrEmpty(line)) return false;
            string t = line.Trim();
            if (t.Length != 5 || !t.StartsWith("KEY ", StringComparison.OrdinalIgnoreCase)) return false;
            key = char.ToUpperInvariant(t[4]);
            return (key >= '0' && key <= '9') || (key >= 'A' && key <= 'D') || key == '*' || key == '#';
        }

        /// <summary>
        /// A code as the door may show it (3.2): 4 digits 1-9, no digit twice in a row, never 1234 or 4321.
        /// </summary>
        public static bool IsValidCode(string code)
        {
            if (code == null || code.Length != 4) return false;
            for (int i = 0; i < 4; i++)
            {
                if (code[i] < '1' || code[i] > '9') return false;
                if (i > 0 && code[i] == code[i - 1]) return false;
            }
            return code != "1234" && code != "4321";
        }

        /// <summary>A random code that IsValidCode accepts.</summary>
        public static string NewCode(System.Random random)
        {
            var chars = new char[4];
            while (true)
            {
                for (int i = 0; i < 4; i++)
                {
                    char c;
                    do { c = (char)('1' + random.Next(9)); } while (i > 0 && c == chars[i - 1]);
                    chars[i] = c;
                }
                string code = new string(chars);
                if (IsValidCode(code)) return code;
            }
        }

        /// <summary>The entry at the code door: digits fill it, '*' clears it, '#' only hints, the last digit is checked.</summary>
        public sealed class Entry
        {
            public enum Result { Digit, Cleared, Hash, Wrong, Right, Ignored }

            public readonly string Code;
            public readonly int Digits;
            public string Typed { get; private set; } = "";
            public int Wrong { get; private set; }
            public bool Right { get; private set; }
            /// <summary>The last try that was checked ("4721").</summary>
            public string Checked { get; private set; } = "";

            public Entry(string code, int digits)
            {
                Code = code ?? "";
                Digits = Mathf.Max(1, digits);
            }

            /// <summary>The slots: the digits so far, then '_' ("47__").</summary>
            public string Shown => Typed.PadRight(Digits, '_');

            public Result Press(char key)
            {
                if (Right) return Result.Ignored;          // the door is open already
                if (key == '*') { Typed = ""; return Result.Cleared; }
                if (key == '#') return Result.Hash;
                if (key < '0' || key > '9') return Result.Ignored;
                Typed += key;
                if (Typed.Length < Digits) return Result.Digit;
                Checked = Typed;
                bool right = Typed == Code;
                if (right) { Right = true; return Result.Right; }
                Wrong++;
                Typed = "";      // the slots flash red and clear; the next digit starts a new try
                return Result.Wrong;
            }
        }

        /// <summary>The operator's double key: '#' twice within the window restarts ("**" no longer skips).</summary>
        public sealed class Doubles
        {
            public enum Action { None, Restart }

            private char last;
            private float lastAt = float.NegativeInfinity;

            public Action Press(char key, float now, float window)
            {
                bool twice = key == last && now - lastAt <= window;
                last = twice ? '\0' : key;
                lastAt = twice ? float.NegativeInfinity : now;
                if (!twice) return Action.None;
                return key == '#' ? Action.Restart : Action.None;
            }
        }
    }
}
