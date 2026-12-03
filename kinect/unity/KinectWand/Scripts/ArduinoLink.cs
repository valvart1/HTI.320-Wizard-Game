using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
#if NET_4_6 || NET_UNITY_4_8
using System.IO.Ports;
#endif

namespace KinectWand
{
    /// <summary>
    /// Physical spell feedback: sends each cast spell to the team's Arduino (LEDs + buzzer) over USB serial.
    ///
    /// The Arduino runs the team's sketch (GitHub: valvart1/HTI.320-Wizard-Game, WIzard_game_LED_BUZZ.ino, or
    /// kinect/arduino/wizard_box/wizard_box.ino): 9600 baud, one command per line: LIGHT (yellow LED, 880 Hz), FIRE
    /// (red LED, 220 Hz), SHIELD (blue LED, 523 Hz) or OFF (wizard_box.ino also HEAL, WIN, HIT, SHOW ...). It answers
    /// every command with "Spell cast: &lt;command&gt;" (wizard_box.ino: anything else with "Unknown command: ...").
    ///
    /// By default it follows WandInput: every SpellCast is sent (real Kinect spells and fake-mode keys alike),
    /// a failed cast or a player leaving sends OFF. Turn off Follow Wand Input and call PlaySpell()/Send() from
    /// your own game logic if the game should decide (cooldowns, misses, ...).
    ///
    /// Lines the board sends by itself (wizard_box.ino's keypad: "KEY 4", "KEY *", "KEY A") are raised on the main
    /// thread as LineReceived, in the order they came. Answers to commands are not raised (see LastReply).
    ///
    /// All serial work runs on a background thread: a missing, busy or unplugged Arduino never stalls the game,
    /// and the link reconnects by itself. With Port Name "auto" it uses the first serial port whose board answers
    /// like the wizard sketch: on Windows every COM port; elsewhere (macOS) only USB serial ports
    /// (/dev/cu.usbmodem*, /dev/cu.usbserial*, /dev/cu.wchusbserial*), never terminals or Bluetooth ports.
    /// The command line switch -arduino-port &lt;name|auto|none&gt; overrides Port Name (none: open no port).
    ///
    /// Needs Project Settings > Player > Other Settings > Api Compatibility Level = .NET Framework (System.IO.Ports).
    /// With .NET Standard it compiles too, but only logs a warning and does nothing. Windows (and macOS) players.
    /// </summary>
    public class ArduinoLink : MonoBehaviour
    {
        [Serializable]
        public class SpellCommand
        {
            [Tooltip("Spell name as WandInput reports it (bolt, shield, lightning, levitate).")]
            public string spell;
            [Tooltip("Line sent to the Arduino (LIGHT, FIRE, SHIELD, OFF). Empty = nothing.")]
            public string command;
        }

        [Tooltip("Serial port, e.g. COM3, or \"auto\" to find the board that answers like the wizard sketch. " +
                 "The command line switch -arduino-port <name|auto|none> overrides it.")]
        public string portName = "auto";

        public int baudRate = 9600;

        [Tooltip("Send WandInput's spells automatically. Turn off to call PlaySpell() from your own game logic.")]
        public bool followWandInput = true;

        [Tooltip("Game spell -> Arduino command.")]
        public SpellCommand[] spellCommands =
        {
            new SpellCommand { spell = "bolt", command = "FIRE" },
            new SpellCommand { spell = "shield", command = "SHIELD" },
            new SpellCommand { spell = "lightning", command = "LIGHT" },
            new SpellCommand { spell = "levitate", command = "LIGHT" },
        };

        [Tooltip("Sent when a cast fails (fizzle). Empty = nothing.")]
        public string castFailCommand = "OFF";

        [Tooltip("Send OFF this many seconds after a spell, because the sketch leaves the spell's LED on until the " +
                 "next command. 0 = keep it on until the next spell.")]
        public float offAfterSeconds = 3f;

        [Tooltip("Log every command and the Arduino's answer to the Console / Player.log.")]
        public bool logTraffic = true;

        /// <summary>The active link (the last one enabled), or null.</summary>
        public static ArduinoLink Instance { get; private set; }

        /// <summary>
        /// A line the board sent by itself, raised on the main thread (in Update) in the order the lines came:
        /// the keypad's "KEY 0" ... "KEY 9", "KEY A" ... "KEY D", "KEY *", "KEY #" (wizard_box.ino sends them only
        /// after the game's first command), and any other line that is not an answer to a command. The line is
        /// trimmed ("\r" and spaces removed). Answers ("Spell cast: ...", "Unknown command: ...") are not raised.
        /// </summary>
        public event Action<string> LineReceived;

        /// <summary>True while a board running the wizard sketch is connected.</summary>
        public bool IsConnected => connected;

        /// <summary>The serial port in use, or "" when not connected.</summary>
        public string ConnectedPort => connectedPort;

        /// <summary>The Arduino's last answer to a command, e.g. "Spell cast: FIRE" (never a KEY line).</summary>
        public string LastReply => lastReply;

        /// <summary>
        /// The port this link uses: "auto", "none" or a port name. Port Name, or -arduino-port from the command line.
        /// Set in OnEnable.
        /// </summary>
        public string PortSetting => wantedPort ?? "auto";

        /// <summary>The device names "auto" probes outside Windows (in /dev): USB serial ports only.</summary>
        public static readonly string[] UsbSerialPatterns = { "cu.usbmodem*", "cu.usbserial*", "cu.wchusbserial*" };

        // Shared with the worker thread.
        private readonly ConcurrentQueue<string> outbox = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> log = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> received = new ConcurrentQueue<string>();   // for LineReceived
        private volatile bool running;
        private volatile bool connected;
        private volatile string connectedPort = "";
        private volatile string lastReply = "";
        private Thread worker;
        private string wantedPort;
        private int wantedBaud;
        private bool onWindows;

        private WandInput subscribedTo;
        private float offAt = -1f;                   // unscaled time to send the automatic OFF, or -1

        private const int MaxQueued = 8;            // drop commands if the board stops reading
        private const int MaxReceived = 64;         // drop the board's lines if nobody empties the queue
        private const int MaxPending = 1024;        // characters without a line end: noise, dropped
        private const int ResetWaitMs = 2200;       // opening the port resets the board; its bootloader needs ~2 s
        private const int ProbeTimeoutMs = 1500;
        private const int RetryMs = 3000;
        private const int DeviceCheckMs = 500;      // off Windows: how often the device node is checked (unplugged?)

        // ------------------------------------------------------------------ public API

        /// <summary>Sends the Arduino command mapped to this spell (see Spell Commands).</summary>
        public void PlaySpell(string spell)
        {
            if (string.IsNullOrEmpty(spell)) return;
            foreach (SpellCommand mapping in spellCommands)
            {
                if (mapping != null && string.Equals(mapping.spell, spell, StringComparison.OrdinalIgnoreCase))
                {
                    Send(mapping.command);
                    offAt = offAfterSeconds > 0f && connected ? Time.unscaledTime + offAfterSeconds : -1f;
                    return;
                }
            }
        }

        /// <summary>
        /// Sends one raw command line (LIGHT, FIRE, SHIELD, OFF, ...). Ignored while not connected. At most 8 wait:
        /// a command beyond that is dropped and logged as "[ArduinoLink] dropped &lt;command&gt;".
        /// </summary>
        public void Send(string command)
        {
            if (string.IsNullOrEmpty(command) || !connected) return;   // never replay stale effects on reconnect
            string line = command.Trim().ToUpperInvariant();
            if (outbox.Count >= MaxQueued)
            {
                Debug.Log("[ArduinoLink] dropped " + line + " (" + MaxQueued + " commands are waiting)");
                return;
            }
            if (line == "OFF") offAt = -1f;          // an explicit OFF replaces the pending automatic one
            outbox.Enqueue(line);
        }

        // ------------------------------------------------------------------ pure helpers (self test, no board)

        /// <summary>
        /// Splits serial text into whole lines: appends <paramref name="text"/> to <paramref name="pending"/>,
        /// moves every line ended by '\n' into <paramref name="lines"/> (trimmed, so "\r\n" and "\n" both end a
        /// line; empty lines are skipped) and keeps the unfinished rest in <paramref name="pending"/> for the next
        /// read. More than 1024 characters without a line end are noise and dropped. Returns the lines added.
        /// </summary>
        public static int SplitLines(StringBuilder pending, string text, List<string> lines)
        {
            if (pending == null || lines == null) return 0;
            if (!string.IsNullOrEmpty(text)) pending.Append(text);
            int added = 0, start = 0;
            for (int i = 0; i < pending.Length; i++)
            {
                if (pending[i] != '\n') continue;
                string line = pending.ToString(start, i - start).Trim();
                start = i + 1;
                if (line.Length == 0) continue;
                lines.Add(line);
                added++;
            }
            pending.Remove(0, start);
            if (pending.Length > MaxPending) pending.Clear();
            return added;
        }

        /// <summary>True for a keypad line of wizard_box.ino ("KEY 4", "KEY *").</summary>
        public static bool IsKeyLine(string line)
        {
            return line != null && line.StartsWith("KEY ", StringComparison.Ordinal);
        }

        /// <summary>True for the board's answer to a command ("Spell cast: ...", "Unknown command: ...").</summary>
        public static bool IsAnswer(string line)
        {
            return line != null && (line.StartsWith("Spell cast", StringComparison.OrdinalIgnoreCase) ||
                                    line.StartsWith("Unknown command", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The value of -arduino-port in <paramref name="args"/> (the last one wins), else the fallback.</summary>
        public static string PortFromCommandLine(string[] args, string fallback)
        {
            string found = fallback;
            if (args == null) return found;
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (!string.Equals(args[i], "-arduino-port", StringComparison.OrdinalIgnoreCase)) continue;
                string value = args[i + 1] == null ? "" : args[i + 1].Trim();
                if (value.Length > 0 && !value.StartsWith("-", StringComparison.Ordinal)) found = value;
            }
            return found;
        }

        /// <summary>True for a name "auto" may probe outside Windows: /dev/cu.usbmodem*, cu.usbserial*, cu.wchusbserial*.</summary>
        public static bool IsUsbSerialName(string path)
        {
            if (string.IsNullOrEmpty(path) || !path.StartsWith("/dev/", StringComparison.Ordinal)) return false;
            string name = path.Substring(5);
            foreach (string pattern in UsbSerialPatterns)
            {
                string prefix = pattern.TrimEnd('*');
                if (name.Length > prefix.Length && name.StartsWith(prefix, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static bool IsAuto(string port) => string.Equals(port, "auto", StringComparison.OrdinalIgnoreCase);
        private static bool IsNone(string port) => string.Equals(port, "none", StringComparison.OrdinalIgnoreCase);

        // ------------------------------------------------------------------ Unity lifecycle

        private void OnEnable()
        {
            Instance = this;
            string configured = string.IsNullOrEmpty(portName) ? "auto" : portName.Trim();
            wantedPort = PortFromCommandLine(Environment.GetCommandLineArgs(), configured);
            wantedBaud = baudRate > 0 ? baudRate : 9600;
            onWindows = Application.platform == RuntimePlatform.WindowsPlayer ||
                        Application.platform == RuntimePlatform.WindowsEditor;
            if (wantedPort != configured) Debug.Log("[ArduinoLink] -arduino-port " + wantedPort + " (Port Name says " + configured + ")");
            if (IsNone(wantedPort))
            {
                Debug.Log("[ArduinoLink] port none: no serial port is opened");
                return;
            }
#if NET_4_6 || NET_UNITY_4_8
            running = true;
            worker = new Thread(Run) { IsBackground = true, Name = "ArduinoLink" };
            worker.Start();
#else
            Debug.LogWarning("[ArduinoLink] Disabled: set Project Settings > Player > Api Compatibility Level to " +
                             ".NET Framework (System.IO.Ports is not part of .NET Standard).");
#endif
        }

        private void Update()
        {
            if (followWandInput && subscribedTo == null && WandInput.Instance != null) Subscribe(WandInput.Instance);
            if (!followWandInput && subscribedTo != null) Unsubscribe();

            if (offAt > 0f && Time.unscaledTime >= offAt) Send("OFF");

            while (log.TryDequeue(out string line)) Debug.Log("[ArduinoLink] " + line);

            while (received.TryDequeue(out string boardLine))
            {
                try { LineReceived?.Invoke(boardLine); }
                catch (Exception e) { Debug.LogException(e); }   // one bad listener must not stop the others' lines
            }
        }

        private void OnDisable()
        {
            Unsubscribe();
            running = false;                         // the worker sends OFF and closes the port
            if (worker != null && !worker.Join(1500)) Debug.LogWarning("[ArduinoLink] serial thread did not stop in time");
            worker = null;
            connected = false;
            connectedPort = "";
            while (log.TryDequeue(out string line)) Debug.Log("[ArduinoLink] " + line);
            while (received.TryDequeue(out _)) { }   // keys pressed while disabled are not raised later
            if (Instance == this) Instance = null;
        }

        // ------------------------------------------------------------------ WandInput

        private void Subscribe(WandInput input)
        {
            subscribedTo = input;
            input.SpellCast += OnSpellCast;
            input.CastFailed += OnCastFailed;
            input.PlayerChanged += OnPlayerChanged;
        }

        private void Unsubscribe()
        {
            if (subscribedTo == null) return;
            subscribedTo.SpellCast -= OnSpellCast;
            subscribedTo.CastFailed -= OnCastFailed;
            subscribedTo.PlayerChanged -= OnPlayerChanged;
            subscribedTo = null;
        }

        private void OnSpellCast(string spell, string gesture, float confidence) => PlaySpell(spell);

        private void OnCastFailed(string reason, string best) => Send(castFailCommand);

        private void OnPlayerChanged(bool present)
        {
            if (!present) Send("OFF");
        }

        // ------------------------------------------------------------------ serial worker thread

#if NET_4_6 || NET_UNITY_4_8
        private void Run()
        {
            SerialPort port = null;
            var incoming = new StringBuilder();
            var lines = new List<string>();
            bool warnedNotFound = false;
            int nextDeviceCheck = 0;

            while (running)
            {
                try
                {
                    if (port == null)
                    {
                        port = Connect(out string reason);
                        if (port == null)
                        {
                            if (!warnedNotFound) { log.Enqueue("no Arduino found (" + reason + "); retrying every 3 s"); warnedNotFound = true; }
                            SleepWhileRunning(RetryMs);
                            continue;
                        }
                        warnedNotFound = false;
                        while (outbox.TryDequeue(out _)) { }   // drop anything queued before the link was up
                        incoming.Clear();
                        connectedPort = port.PortName;
                        connected = true;
                        nextDeviceCheck = Environment.TickCount + DeviceCheckMs;
                        log.Enqueue("connected to the wizard Arduino on " + port.PortName);
                    }

                    while (outbox.TryDequeue(out string command))
                    {
                        port.Write(command + "\n");
                        if (logTraffic) log.Enqueue("-> " + command);
                    }

                    if (port.BytesToRead > 0)
                    {
                        lines.Clear();
                        SplitLines(incoming, port.ReadExisting(), lines);
                        foreach (string line in lines)
                        {
                            if (logTraffic) log.Enqueue("<- " + line);
                            if (IsAnswer(line)) { lastReply = line; continue; }
                            if (received.Count < MaxReceived) received.Enqueue(line);
                            else log.Enqueue("dropped the board's line \"" + line + "\": nothing reads LineReceived");
                        }
                    }

                    // Off Windows an unplugged USB board's device node goes away (/dev/cu.usbmodem...): notice it
                    // even while nothing is sent or received. (Windows: unchanged; BytesToRead throws there.)
                    if (!onWindows && unchecked(Environment.TickCount - nextDeviceCheck) >= 0)
                    {
                        nextDeviceCheck = Environment.TickCount + DeviceCheckMs;
                        if (!File.Exists(port.PortName)) throw new IOException(port.PortName + " is gone (unplugged)");
                    }

                    Thread.Sleep(10);
                }
                catch (Exception e)
                {
                    // Unplugged, port taken by another program, driver hiccup: drop the port and try again.
                    if (connected) log.Enqueue("lost the Arduino on " + connectedPort + " (" + e.Message + "); reconnecting");
                    connected = false;
                    connectedPort = "";
                    CloseQuietly(port);
                    port = null;
                    incoming.Clear();
                    SleepWhileRunning(RetryMs);
                }
            }

            // Shutting down: leave the LEDs and the buzzer off.
            try { if (port != null && port.IsOpen) port.Write("OFF\n"); } catch (Exception) { }
            CloseQuietly(port);
            connected = false;
        }

        /// <summary>The ports to probe: the configured one, or for "auto" every COM port (Windows) or USB serial port.</summary>
        private string[] Candidates(out string none)
        {
            if (!IsAuto(wantedPort))
            {
                none = "";
                return new[] { wantedPort };
            }
            if (onWindows)
            {
                none = "no serial ports";
                return SerialPort.GetPortNames();
            }
            none = "no USB serial port: /dev/" + string.Join(", /dev/", UsbSerialPatterns) + "; -arduino-port <name> picks one";
            var found = new List<string>();
            foreach (string pattern in UsbSerialPatterns)
            {
                try { found.AddRange(Directory.GetFiles("/dev", pattern)); }
                catch (Exception) { }
            }
            found.Sort(StringComparer.Ordinal);
            return found.ToArray();
        }

        /// <summary>Opens the configured port, or with "auto" the first port whose board answers like the sketch.</summary>
        private SerialPort Connect(out string reason)
        {
            string[] candidates = Candidates(out string none);
            if (candidates.Length == 0) { reason = none; return null; }

            reason = "no board answered on " + string.Join(", ", candidates);
            foreach (string name in candidates)
            {
                if (!running) return null;
                SerialPort port = null;
                try
                {
                    port = new SerialPort(name, wantedBaud, Parity.None, 8, StopBits.One)
                    {
                        NewLine = "\n", ReadTimeout = ProbeTimeoutMs, WriteTimeout = 1000, DtrEnable = true,
                    };
                    port.Open();
                    SleepWhileRunning(ResetWaitMs);
                    port.DiscardInBuffer();
                    port.Write("OFF\n");
                    string answer = ReadProbeAnswer(port);
                    if (answer.StartsWith("Spell cast", StringComparison.OrdinalIgnoreCase))
                    {
                        port.ReadTimeout = SerialPort.InfiniteTimeout;
                        return port;
                    }
                    reason = name + " answered \"" + answer + "\", not the wizard sketch";
                }
                catch (Exception e)
                {
                    reason = name + ": " + e.Message;
                }
                CloseQuietly(port);
            }
            return null;
        }

        /// <summary>
        /// The probe's answer: the first line within 1.5 s that is not empty and not a KEY line (a board that was
        /// not reset when the port opened may still send keys; they are skipped, never taken for an answer).
        /// </summary>
        private static string ReadProbeAnswer(SerialPort port)
        {
            int deadline = Environment.TickCount + ProbeTimeoutMs;
            while (true)
            {
                int left = unchecked(deadline - Environment.TickCount);
                if (left <= 0) throw new TimeoutException("no answer to OFF within " + ProbeTimeoutMs + " ms");
                port.ReadTimeout = left;
                string line = port.ReadLine().Trim();
                if (line.Length == 0 || IsKeyLine(line)) continue;
                return line;
            }
        }

        private static void CloseQuietly(SerialPort port)
        {
            try { if (port != null && port.IsOpen) port.Close(); } catch (Exception) { }
            try { port?.Dispose(); } catch (Exception) { }
        }
#endif

        private void SleepWhileRunning(int milliseconds)
        {
            for (int waited = 0; running && waited < milliseconds; waited += 100) Thread.Sleep(100);
        }
    }
}
