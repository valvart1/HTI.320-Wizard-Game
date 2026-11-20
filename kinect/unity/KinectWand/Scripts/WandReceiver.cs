using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace KinectWand
{
    /// <summary>
    /// Receives WandBridge's UDP messages (kinect/PROTOCOL.md).
    /// A background thread only copies datagrams into a queue; parsing and the MessageReceived event
    /// happen on Unity's main thread in Update, so handlers may use any Unity API.
    /// Game code normally uses WandInput instead of this component.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)] // hand out messages before WandInput (-90) and game scripts (0) run
    [AddComponentMenu("Kinect Wand/Wand Receiver")]
    public class WandReceiver : MonoBehaviour
    {
        [Tooltip("UDP port WandBridge sends to (WandBridge --port). Default 5065.")]
        [SerializeField] private int port = 5065;

        [Tooltip("At most this many messages are handled per frame; the rest wait for the next frame.")]
        [SerializeField] private int maxMessagesPerFrame = 64;

        [Tooltip("Sets Application.runInBackground so the game keeps receiving when its window loses focus " +
                 "(for example when you click the WandBridge console).")]
        [SerializeField] private bool runInBackground = true;

        [Tooltip("Print every received message to the Console. Very chatty, for debugging only.")]
        [SerializeField] private bool logMessages = false;

        /// <summary>
        /// A well-formed message of a known type arrived. Raised on the main thread.
        /// A late datagram (one that a newer message overtook on the network) is passed on only if it is a
        /// gesture event (cast_start, spell, cast_fail); a late wand, status or player message is out of date
        /// and skipped.
        /// </summary>
        public event Action<WandMessage> MessageReceived;

        /// <summary>
        /// WandBridge was restarted: its "seq" and "t" started again from the beginning. Raised on the main
        /// thread, just before MessageReceived for the new run's first message.
        /// </summary>
        public event Action BridgeRestarted;

        private const int MaxQueuedMessages = 1000;   // backlog limit while the main thread is not running
        private const float WarningInterval = 5f;     // seconds between repeated "malformed message" warnings
        private const float RetryInterval = 2f;       // seconds between attempts to open a busy port
        private const int MaxLoggedUnknownTypes = 32;
        // "seq" went back and the bridge clock "t" went back by more than this = a new bridge run.
        // A datagram that is merely late is only a few frames (milliseconds) older than the newest one.
        private const double RestartClockJump = 1.0;

        // What TrackSequence found out about a message.
        private enum Arrival { InOrder, Late, NewBridgeRun }

        [NonSerialized] private Listener listener;
        private float retryAt = float.PositiveInfinity;
        private float lastMessageTime = float.NegativeInfinity;
        private int lastSeq = -1;
        private double lastT;
        private float nextMalformedWarning;
        private readonly HashSet<string> loggedUnknownTypes = new HashSet<string>();

        /// <summary>
        /// Listen on this PC only (127.0.0.1) instead of on every network interface. Off by default, so
        /// WandBridge may run on another PC. A program that listens on the network makes Windows Firewall ask
        /// "allow access?" the first time it runs; a loopback-only listener never does, which is what automated
        /// test runs want. Set it before the scene loads (the socket opens in OnEnable): it applies the next
        /// time the socket is opened.
        /// </summary>
        public static bool LoopbackOnly { get; set; }

        /// <summary>The UDP port. Setting it while running reopens the socket on the new port.</summary>
        public int Port
        {
            get { return port; }
            set
            {
                if (value == port) return;
                port = value;
                if (isActiveAndEnabled) StartListening();
            }
        }

        /// <summary>True while the UDP socket is open.</summary>
        public bool IsListening => listener != null;

        /// <summary>Seconds since the last well-formed message (infinity if none since listening started).</summary>
        public float SecondsSinceLastMessage => Time.unscaledTime - lastMessageTime;

        /// <summary>Well-formed messages received since listening started.</summary>
        public int MessageCount { get; private set; }

        /// <summary>Messages the bridge sent that never arrived (gaps in "seq" that no late datagram filled).</summary>
        public int DroppedCount { get; private set; }

        /// <summary>Datagrams that were not valid protocol JSON.</summary>
        public int MalformedCount { get; private set; }

        private void OnEnable()
        {
            if (runInBackground) Application.runInBackground = true;
            StartListening();
        }

        private void OnDisable() => StopListening();

        private void OnDestroy() => StopListening();

        private void OnApplicationQuit() => StopListening();

        private void OnValidate()
        {
            port = Mathf.Clamp(port, 1, 65535);
            maxMessagesPerFrame = Mathf.Max(1, maxMessagesPerFrame);
            // Port changed in the Inspector during Play mode: reopen the socket.
            if (listener != null && listener.Port != port) StartListening();
        }

        private void Update()
        {
            if (listener == null)
            {
                // The port was busy: try again now and then, so the game recovers once the other program closes.
                if (Time.unscaledTime >= retryAt) OpenSocket(logFailure: false);
                return;
            }

            Listener current = listener;
            int budget = maxMessagesPerFrame;
            // "listener == current": a handler may have disabled us or changed the port meanwhile.
            while (budget-- > 0 && listener == current && current.TryDequeue(out string json))
            {
                Handle(json);
            }
        }

        private void StartListening()
        {
            StopListening();
            lastMessageTime = float.NegativeInfinity;
            lastSeq = -1;
            lastT = 0;
            MessageCount = 0;
            DroppedCount = 0;
            MalformedCount = 0;
            OpenSocket(logFailure: true);
        }

        private void OpenSocket(bool logFailure)
        {
            retryAt = float.PositiveInfinity;
            try
            {
                listener = new Listener(port, LoopbackOnly);
                Debug.Log("[WandReceiver] Listening for WandBridge on UDP port " + port + (LoopbackOnly ? " (this PC only)." : "."), this);
            }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.AddressAlreadyInUse ||
                                            e.SocketErrorCode == SocketError.AccessDenied)
            {
                if (logFailure)
                {
                    Debug.LogError("[WandReceiver] UDP port " + port + " is already in use, so no wand messages can be " +
                                   "received. Another program is listening on it (a second Unity Editor, a running build " +
                                   "of the game, or another WandReceiver). Close it (we retry every few seconds), or pick " +
                                   "another port here and start WandBridge with --port <n>.", this);
                }
                retryAt = Time.unscaledTime + RetryInterval;
            }
            catch (Exception e)
            {
                Debug.LogError("[WandReceiver] Could not listen on UDP port " + port + ": " + e.Message, this);
            }
        }

        private void StopListening()
        {
            retryAt = float.PositiveInfinity;
            if (listener == null) return;
            listener.Stop();
            listener = null;
        }

        private void Handle(string json)
        {
            if (logMessages) Debug.Log("[WandReceiver] " + json, this);

            WandMessage msg = null;
            try
            {
                msg = JsonUtility.FromJson<WandMessage>(json);
            }
            catch (Exception)
            {
                // Not JSON at all; reported below.
            }

            if (msg == null || string.IsNullOrEmpty(msg.type))
            {
                ReportMalformed(json);
                return;
            }

            // Any well-formed message shows the bridge is alive, even a type we do not know yet.
            lastMessageTime = Time.unscaledTime;
            MessageCount++;
            Arrival arrival = TrackSequence(msg);

            if (arrival == Arrival.NewBridgeRun)
            {
                try
                {
                    BridgeRestarted?.Invoke();
                }
                catch (Exception e)
                {
                    Debug.LogException(e, this); // a handler (game code) threw: log it and keep receiving
                }
            }

            if (!WandMessage.IsKnownType(msg.type))
            {
                // PROTOCOL.md: unknown types must be ignored (a newer bridge). Mention each one once.
                if (loggedUnknownTypes.Count < MaxLoggedUnknownTypes && loggedUnknownTypes.Add(msg.type))
                    Debug.Log("[WandReceiver] Ignoring unknown message type \"" + msg.type + "\".", this);
                return;
            }

            // A late wand, status or player message describes a moment that newer messages already
            // replaced; applying it would make the wand jump back or the player flicker. Gesture events
            // happen only once, so they are passed on even when late.
            if (arrival == Arrival.Late && IsStateMessage(msg.type)) return;

            try
            {
                MessageReceived?.Invoke(msg);
            }
            catch (Exception e)
            {
                // A handler (game code) threw. Log it and keep receiving.
                Debug.LogException(e, this);
            }
        }

        /// <summary>
        /// Follows "seq" (+1 per message, from 1 in every bridge run) to count lost datagrams, and tells a
        /// late datagram apart from a bridge restart. Both make seq go back. The bridge clock "t" only runs
        /// forward within one run, so a late datagram's t is just a little older than the newest one, while
        /// a restarted bridge's t starts again from 0.
        /// </summary>
        private Arrival TrackSequence(WandMessage msg)
        {
            // No "seq" at all (a hand-made test message; the bridge counts from 1): nothing to check.
            if (msg.seq <= 0) return Arrival.InOrder;

            if (lastSeq < 0 || msg.seq > lastSeq)
            {
                if (lastSeq >= 0 && msg.seq > lastSeq + 1) DroppedCount += msg.seq - lastSeq - 1;
                lastSeq = msg.seq;
                lastT = msg.t;
                return Arrival.InOrder;
            }

            if (msg.t < lastT - RestartClockJump)
            {
                // A new bridge run: nothing was lost, counting starts again.
                lastSeq = msg.seq;
                lastT = msg.t;
                return Arrival.NewBridgeRun;
            }

            // A late datagram: when the newer one arrived, this one was counted as lost.
            if (msg.seq < lastSeq && DroppedCount > 0) DroppedCount--;
            return Arrival.Late;
        }

        private static bool IsStateMessage(string type)
        {
            return type == WandMessage.TypeWand || type == WandMessage.TypeStatus || type == WandMessage.TypePlayer;
        }

        private void ReportMalformed(string json)
        {
            MalformedCount++;
            if (Time.unscaledTime < nextMalformedWarning) return; // don't spam the Console
            nextMalformedWarning = Time.unscaledTime + WarningInterval;

            string sample = json.Length > 120 ? json.Substring(0, 120) + "..." : json;
            Debug.LogWarning("[WandReceiver] Ignoring a datagram that is not WandBridge JSON (" + MalformedCount +
                             " so far; further ones are only counted for a few seconds): " + sample, this);
        }

        /// <summary>
        /// One open UDP socket plus its receive thread. A fresh one is made every time listening starts,
        /// so an old thread that is slow to exit can never push stale messages into a new session.
        /// </summary>
        private sealed class Listener
        {
            public readonly int Port;
            private readonly UdpClient udp;
            private readonly Thread thread;
            private readonly ConcurrentQueue<string> queue = new ConcurrentQueue<string>();
            private volatile bool running = true;

            public Listener(int port, bool loopbackOnly)
            {
                Port = port;
                // All network interfaces, so WandBridge may also run on another PC (--host <this PC's IP>);
                // with LoopbackOnly just 127.0.0.1. Throws SocketException when the port is taken.
                udp = new UdpClient(new IPEndPoint(loopbackOnly ? IPAddress.Loopback : IPAddress.Any, port));
                try
                {
                    // Wake up regularly, so the thread notices Stop() even if closing the socket
                    // does not interrupt a blocked Receive on some platform.
                    udp.Client.ReceiveTimeout = 200;
                    thread = new Thread(ReceiveLoop) { IsBackground = true, Name = "WandReceiver UDP " + port };
                    thread.Start();
                }
                catch
                {
                    udp.Close(); // never leave the port blocked by a half-made listener
                    throw;
                }
            }

            public bool TryDequeue(out string json) => queue.TryDequeue(out json);

            public void Stop()
            {
                running = false;
                try { udp.Close(); } catch (Exception) { /* already closed */ }
                // The receive timeout ends the thread within ~0.2 s; never block Unity longer than this.
                if (thread.IsAlive) thread.Join(500);
            }

            private void ReceiveLoop()
            {
                var sender = new IPEndPoint(IPAddress.Any, 0);
                while (running)
                {
                    try
                    {
                        byte[] data = udp.Receive(ref sender);
                        if (data.Length == 0) continue;
                        queue.Enqueue(Encoding.UTF8.GetString(data));

                        // Main thread stuck (paused editor, long load)? Drop the oldest instead of growing forever.
                        while (queue.Count > MaxQueuedMessages && queue.TryDequeue(out _)) { }
                    }
                    catch (SocketException e)
                    {
                        if (!running) break;
                        // TimedOut/WouldBlock: nothing arrived within ReceiveTimeout (normal).
                        // ConnectionReset: Windows reports ICMP "port unreachable" this way; harmless.
                        // Anything else: wait a moment so a persistent error cannot burn a CPU core.
                        if (e.SocketErrorCode != SocketError.TimedOut &&
                            e.SocketErrorCode != SocketError.WouldBlock &&
                            e.SocketErrorCode != SocketError.ConnectionReset)
                        {
                            Thread.Sleep(100);
                        }
                    }
                    catch (ObjectDisposedException)
                    {
                        break; // socket closed by Stop()
                    }
                    catch (Exception)
                    {
                        if (!running) break;
                        Thread.Sleep(100);
                    }
                }
            }
        }
    }
}
