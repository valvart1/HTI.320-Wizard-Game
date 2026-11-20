using System;
using System.Collections.Concurrent;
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
    /// The Arduino runs the team's sketch (GitHub: valvart1/HTI.320-Wizard-Game, WIzard_game_LED_BUZZ.ino):
    /// 9600 baud, one command per line: LIGHT (yellow LED, 880 Hz), FIRE (red LED, 220 Hz), SHIELD (blue LED,
    /// 523 Hz) or OFF. It answers every command with "Spell cast: &lt;command&gt;".
    ///
    /// By default it follows WandInput: every SpellCast is sent (real Kinect spells and fake-mode keys alike),
    /// a failed cast or a player leaving sends OFF. Turn off Follow Wand Input and call PlaySpell()/Send() from
    /// your own game logic if the game should decide (cooldowns, misses, ...).
    ///
    /// All serial work runs on a background thread: a missing, busy or unplugged Arduino never stalls the game,
    /// and the link reconnects by itself. With Port Name "auto" it uses the first serial port whose board answers
    /// like the wizard sketch.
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

        [Tooltip("Serial port, e.g. COM3, or \"auto\" to find the board that answers like the wizard sketch.")]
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

        /// <summary>True while a board running the wizard sketch is connected.</summary>
        public bool IsConnected => connected;

        /// <summary>The serial port in use, or "" when not connected.</summary>
        public string ConnectedPort => connectedPort;

        /// <summary>The Arduino's last answer, e.g. "Spell cast: FIRE".</summary>
        public string LastReply => lastReply;

        // Shared with the worker thread.
        private readonly ConcurrentQueue<string> outbox = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> log = new ConcurrentQueue<string>();
        private volatile bool running;
        private volatile bool connected;
        private volatile string connectedPort = "";
        private volatile string lastReply = "";
        private Thread worker;
        private string wantedPort;
        private int wantedBaud;

        private WandInput subscribedTo;
        private float offAt = -1f;                   // unscaled time to send the automatic OFF, or -1

        private const int MaxQueued = 8;            // drop commands if the board stops reading
        private const int ResetWaitMs = 2200;       // opening the port resets the board; its bootloader needs ~2 s
        private const int ProbeTimeoutMs = 1500;
        private const int RetryMs = 3000;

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

        /// <summary>Sends one raw command line (LIGHT, FIRE, SHIELD, OFF). Ignored while not connected.</summary>
        public void Send(string command)
        {
            if (string.IsNullOrEmpty(command) || !connected) return;   // never replay stale effects on reconnect
            if (outbox.Count >= MaxQueued) return;
            string line = command.Trim().ToUpperInvariant();
            if (line == "OFF") offAt = -1f;          // an explicit OFF replaces the pending automatic one
            outbox.Enqueue(line);
        }

        // ------------------------------------------------------------------ Unity lifecycle

        private void OnEnable()
        {
            Instance = this;
            wantedPort = string.IsNullOrEmpty(portName) ? "auto" : portName.Trim();
            wantedBaud = baudRate > 0 ? baudRate : 9600;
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
            bool warnedNotFound = false;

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
                        connectedPort = port.PortName;
                        connected = true;
                        log.Enqueue("connected to the wizard Arduino on " + port.PortName);
                    }

                    while (outbox.TryDequeue(out string command))
                    {
                        port.Write(command + "\n");
                        if (logTraffic) log.Enqueue("-> " + command);
                    }

                    if (port.BytesToRead > 0)
                    {
                        incoming.Append(port.ReadExisting());
                        string text = incoming.ToString();
                        int newline;
                        while ((newline = text.IndexOf('\n')) >= 0)
                        {
                            string reply = text.Substring(0, newline).Trim();
                            text = text.Substring(newline + 1);
                            if (reply.Length == 0) continue;
                            lastReply = reply;
                            if (logTraffic) log.Enqueue("<- " + reply);
                        }
                        incoming.Clear().Append(text);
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

        /// <summary>Opens the configured port, or with "auto" the first port whose board answers like the sketch.</summary>
        private SerialPort Connect(out string reason)
        {
            string[] candidates = string.Equals(wantedPort, "auto", StringComparison.OrdinalIgnoreCase)
                ? SerialPort.GetPortNames()
                : new[] { wantedPort };
            if (candidates.Length == 0) { reason = "no serial ports"; return null; }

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
                    string answer = port.ReadLine().Trim();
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
