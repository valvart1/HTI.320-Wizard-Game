using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WandQuest
{
    /// <summary>
    /// How the attunement talks to the bridge (kinect/PROTOCOL.md "Attunement"): commands out, attune_state messages in.
    /// QuestAttuneLink is the real one (UDP on localhost); the self test passes its own.
    /// </summary>
    public interface IQuestAttuneLink
    {
        /// <summary>Sends {"type":"attune","cmd":"&lt;cmd&gt;"} (ping, start, next, stop). Never throws.</summary>
        void Send(string cmd);

        /// <summary>The next attune_state text that arrived (oldest first), or false when there is none. Main thread.</summary>
        bool TryReceive(out string json);
    }

    /// <summary>
    /// The attunement's UDP link: commands to the bridge on 127.0.0.1:5066, its attune_state on 127.0.0.1:5067 (a
    /// receiving thread queues them; the main thread takes them with TryReceive). Loopback only: the bridge runs on the
    /// same PC, and a loopback socket never brings up the Windows Firewall prompt. One link for the whole run (Shared):
    /// the scene reloads on every restart and must not fight over the port. Opened on the first use in Play mode,
    /// never in the editor's tests (Application.isPlaying false: Send and TryReceive do nothing there). Robust when no
    /// bridge runs: a send to nobody is fine, a reply port already taken is logged once and tried again every few
    /// seconds (meanwhile an attunement shows NoBridge). -quest-attune-port N / -quest-attune-reply-port N change the
    /// ports (the bridge's --attune-port / --attune-reply-port).
    /// On every scene load (SceneManager.sceneLoaded: after the new scene's Awake and OnEnable, before any Start) an
    /// attunement still under way is stopped ("stop" to the bridge) and QuestAttune.Reset() runs: subscribe to
    /// QuestAttune's events in Start, as its own example does.
    /// </summary>
    public sealed class QuestAttuneLink : IQuestAttuneLink
    {
        public const int DefaultPort = 5066, DefaultReplyPort = 5067;

        /// <summary>At most this many states wait in the queue (the oldest are dropped: only the latest matter).</summary>
        public const int QueueLimit = 64;

        private static QuestAttuneLink shared;

        /// <summary>The run's link (made on first use).</summary>
        public static QuestAttuneLink Shared => shared ?? (shared = new QuestAttuneLink(PortArg("-quest-attune-port", DefaultPort), PortArg("-quest-attune-reply-port", DefaultReplyPort)));

        /// <summary>Tests: the link the director's attunement uses (null: Shared, or a silent one in test runs).</summary>
        public static IQuestAttuneLink ForTest;

        /// <summary>
        /// The link for the title's attunement: ForTest, else none in the autopilot's and -quest-ignore-bridge's test runs
        /// (they stay hermetic: a start shows NoBridge), else Shared.
        /// </summary>
        public static IQuestAttuneLink ForGame()
        {
            if (ForTest != null) return ForTest;
            if (QuestCommandLine.Autopilot || QuestCommandLine.IgnoreBridge) return Silent.Instance;
            return Shared;
        }

        /// <summary>The command's datagram: {"type":"attune","cmd":"start"}. A plain function.</summary>
        public static string Command(string cmd)
        {
            var text = new StringBuilder(40);
            text.Append("{\"type\":\"attune\",\"cmd\":\"");
            foreach (char c in cmd ?? "")
                if (c > ' ' && c != '"' && c != '\\') text.Append(c);
            return text.Append("\"}").ToString();
        }

        public int Port { get; }
        public int ReplyPort { get; }

        /// <summary>Datagrams sent, received; receive problems (counted, the first logged).</summary>
        public long Sent { get; private set; }
        public long Received => Interlocked.Read(ref received);
        public long Errors => Interlocked.Read(ref errors);

        /// <summary>True once the reply port could not be opened (another program has it).</summary>
        public bool PortTaken { get; private set; }

        private readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();
        private readonly object gate = new object();
        private UdpClient sender, listener;
        private Thread thread;
        private volatile bool closing;
        private bool opened;
        private bool draining;
        private float drainUntil, retryAt;
        private long received, errors;

        public QuestAttuneLink(int port, int replyPort)
        {
            Port = port;
            ReplyPort = replyPort;
        }

        public void Send(string cmd)
        {
            if (!Application.isPlaying) return;
            Open();
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(Command(cmd));
                lock (gate)
                {
                    if (sender == null) return;
                    sender.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, Port));
                }
                Sent++;
            }
            catch (Exception ex) when (ex is SocketException || ex is ObjectDisposedException || ex is InvalidOperationException)
            {
                if (Interlocked.Increment(ref errors) == 1)
                    Debug.LogWarning("[Attune] sending to 127.0.0.1:" + Port + " failed (" + ex.Message + "); further problems are only counted");
            }
        }

        public bool TryReceive(out string json)
        {
            json = null;
            if (!Application.isPlaying) return false;
            Open();
            while (inbox.TryDequeue(out json))
            {
                if (!draining) return true;
                // After a stop for a scene change: the states still in flight are the old attunement's; its end closes it.
                if (EndOfAttunement(json) || Time.realtimeSinceStartup >= drainUntil) draining = false;
            }
            json = null;
            return false;
        }

        /// <summary>
        /// The states of an attunement just stopped are not taken (they are still in flight, or waited in the queue during
        /// the restart's fade) until its done (or off) has come, or DrainSeconds have passed: a new scene does not show
        /// the attunement it has just stopped.
        /// </summary>
        public void DrainUntilEnd()
        {
            draining = true;
            drainUntil = Time.realtimeSinceStartup + DrainSeconds;
            while (inbox.TryDequeue(out _)) { }
        }

        /// <summary>DrainUntilEnd gives up waiting for the done after this long.</summary>
        public const float DrainSeconds = 3f;

        /// <summary>True for a datagram that ends an attunement: phase done or off (the bridge writes no spaces there). A plain function.</summary>
        public static bool EndOfAttunement(string json) =>
            json != null && (json.IndexOf("\"phase\":\"done\"", StringComparison.Ordinal) >= 0 || json.IndexOf("\"phase\":\"off\"", StringComparison.Ordinal) >= 0);

        /// <summary>
        /// The sockets and the receiving thread (once). A reply port that is taken is logged once and tried again every
        /// RetrySeconds (a game that was just closed may still hold it).
        /// </summary>
        private void Open()
        {
            if (!opened)
            {
                opened = true;
                closing = false;
                try
                {
                    // Its own socket for sending, bound to the loopback (no firewall question): a send to a port nobody
                    // listens on makes Windows report "connection reset" on that socket, never on the listener's.
                    sender = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
                    NoConnectionReset(sender);
                }
                catch (SocketException ex)
                {
                    Debug.LogWarning("[Attune] no socket for the commands (" + ex.Message + "): the attunement cannot start");
                }
                Application.quitting -= OnQuit;
                Application.quitting += OnQuit;
                Listen(true);
                return;
            }
            if (listener == null && PortTaken && Time.realtimeSinceStartup >= retryAt) Listen(false);
        }

        /// <summary>A taken reply port is tried again this often.</summary>
        public const float RetrySeconds = 5f;

        /// <summary>Opens the reply port and starts the receiving thread ('first': the run's first try, which logs).</summary>
        private void Listen(bool first)
        {
            UdpClient socket;
            try
            {
                socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, ReplyPort));
            }
            catch (SocketException ex)
            {
                retryAt = Time.realtimeSinceStartup + RetrySeconds;
                if (!PortTaken)
                    Debug.LogWarning("[Attune] UDP 127.0.0.1:" + ReplyPort + " is taken (" + ex.Message + "): the bridge's answers cannot arrive " +
                                     "(another game running?); tried again every " + RetrySeconds.ToString("0", CultureInfo.InvariantCulture) + " s");
                PortTaken = true;
                return;
            }
            lock (gate) listener = socket;
            thread = new Thread(() => Receive(socket)) { IsBackground = true, Name = "QuestAttuneLink" };
            thread.Start();
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Attune] link: commands to 127.0.0.1:{0}, answers on 127.0.0.1:{1}{2}",
                                    Port, ReplyPort, first ? "" : " (the port is free now)"));
            PortTaken = false;
        }

        /// <summary>
        /// Windows: a datagram to a port nobody listens on (the bridge does not run) comes back as ICMP "port
        /// unreachable", which fails the socket's next call with "connection reset" (WSAECONNRESET). Off
        /// (SIO_UDP_CONNRESET); elsewhere the call is not known and nothing changes.
        /// </summary>
        private static void NoConnectionReset(UdpClient socket)
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor) return;
            try { socket.Client.IOControl(unchecked((int)0x9800000C), new byte[] { 0, 0, 0, 0 }, null); }
            catch (Exception) { }
        }

        private void Receive(UdpClient socket)
        {
            var from = new IPEndPoint(IPAddress.Any, 0);
            while (!closing)
            {
                try
                {
                    byte[] data = socket.Receive(ref from);
                    if (data == null || data.Length == 0) continue;
                    inbox.Enqueue(Encoding.UTF8.GetString(data));
                    Interlocked.Increment(ref received);
                    while (inbox.Count > QueueLimit && inbox.TryDequeue(out _)) { }
                }
                catch (SocketException)
                {
                    if (closing) return;
                    Interlocked.Increment(ref errors);     // e.g. Windows' "connection reset": go on listening
                    Thread.Sleep(5);
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    if (closing) return;
                    if (Interlocked.Increment(ref errors) == 1) Debug.LogWarning("[Attune] receiving failed (" + ex.Message + "); it goes on");
                    Thread.Sleep(20);
                }
            }
        }

        /// <summary>Closes the sockets (the application quits); an attunement under way is stopped first.</summary>
        public void Close()
        {
            closing = true;
            lock (gate)
            {
                try { sender?.Close(); } catch (Exception) { }
                try { listener?.Close(); } catch (Exception) { }
                sender = null;
                listener = null;
            }
            thread = null;
            opened = false;
            while (inbox.TryDequeue(out _)) { }
        }

        private void OnQuit()
        {
            if (QuestAttuneFlow.BridgePhase(QuestAttune.Current.Phase) || QuestAttune.Current.Phase == QuestAttunePhase.Connecting)
            {
                Debug.Log("[Attune] the game quits: stop");
                Send("stop");
            }
            Close();
        }

        private static int PortArg(string name, int fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int port) && port > 0 && port < 65536)
                    return port;
            return fallback;
        }

        // ---------------------------------------------------------------- the scene's start

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install()
        {
            shared?.Close();        // the editor without a domain reload: the last play's sockets
            shared = null;
            ForTest = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        /// <summary>
        /// A scene loaded (the quest restarts by reloading it): an attunement still under way is stopped, then the hub is
        /// reset (Off, no listeners, the menu's values 0). Before any Start of the new scene.
        /// </summary>
        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            QuestAttunePhase phase = QuestAttune.Current.Phase;
            if ((QuestAttuneFlow.BridgePhase(phase) || phase == QuestAttunePhase.Connecting) && shared != null)
            {
                Debug.Log("[Attune] the scene reloads while attuning: stop");
                shared.Send("stop");
                shared.DrainUntilEnd();
            }
            QuestAttune.Reset();
        }

        /// <summary>A link that sends nothing and hears nothing (test runs).</summary>
        public sealed class Silent : IQuestAttuneLink
        {
            public static readonly Silent Instance = new Silent();
            public void Send(string cmd) { }
            public bool TryReceive(out string json) { json = null; return false; }
        }
    }

    /// <summary>
    /// The bridge's attune_state as it comes over the wire (the JSON's own field names, for JsonUtility), and its
    /// translation into QuestAttuneState. A plain class: the self test parses with it.
    /// </summary>
    [Serializable]
    public sealed class QuestAttuneMessage
    {
        public string type = "";
        public string phase = "";
        public int round;
        public int dot = -1;
        public float u = 0.5f, v = 0.5f;
        public float progress;
        public int dots_done;
        public int dots_total = 13;
        public bool player, tape;
        public float distance;
        public string text = "";
        public int seconds_left;
        public float quality_cm = -1f;
        public string headline = "";
        public bool finished, saved;
        public int dropped_round;
        public string error = "";

        /// <summary>The phase's word ("intro", ...) as a QuestAttunePhase; false for a word the game does not know.</summary>
        public static bool PhaseOf(string word, out QuestAttunePhase phase)
        {
            switch ((word ?? "").Trim().ToLowerInvariant())
            {
                case "off": phase = QuestAttunePhase.Off; return true;
                case "intro": phase = QuestAttunePhase.Intro; return true;
                case "countdown": phase = QuestAttunePhase.Countdown; return true;
                case "move": phase = QuestAttunePhase.Move; return true;
                case "hold": phase = QuestAttunePhase.Hold; return true;
                case "paused": phase = QuestAttunePhase.Paused; return true;
                case "fitting": phase = QuestAttunePhase.Fitting; return true;
                case "results": phase = QuestAttunePhase.Results; return true;
                case "done": phase = QuestAttunePhase.Done; return true;
                default: phase = QuestAttunePhase.Off; return false;
            }
        }

        /// <summary>
        /// One attune_state datagram as a state (false: not JSON, not an attune_state, or a phase the game does not
        /// know). Numbers are kept in range (U, V, Progress 0..1, counts at least 0). A plain function.
        /// </summary>
        public static bool TryParse(string json, out QuestAttuneState state)
        {
            state = null;
            if (string.IsNullOrEmpty(json) || json.IndexOf("attune_state", StringComparison.Ordinal) < 0) return false;
            var m = new QuestAttuneMessage();
            try { JsonUtility.FromJsonOverwrite(json, m); }
            catch (Exception) { return false; }
            if (!string.Equals(m.type, "attune_state", StringComparison.OrdinalIgnoreCase)) return false;
            if (!PhaseOf(m.phase, out QuestAttunePhase phase)) return false;
            state = new QuestAttuneState
            {
                Phase = phase,
                Round = Mathf.Max(0, m.round),
                Dot = m.dot < 0 ? -1 : m.dot,
                U = Finite01(m.u),
                V = Finite01(m.v),
                Progress = Finite01(m.progress),
                DotsDone = Mathf.Max(0, m.dots_done),
                DotsTotal = Mathf.Max(1, m.dots_total),
                PlayerSeen = m.player,
                TapeSeen = m.tape,
                Distance = float.IsNaN(m.distance) || float.IsInfinity(m.distance) ? 0f : Mathf.Max(0f, m.distance),
                Text = m.text ?? "",
                SecondsLeft = Mathf.Max(0, m.seconds_left),
                QualityCm = float.IsNaN(m.quality_cm) || float.IsInfinity(m.quality_cm) || m.quality_cm < 0f ? -1f : m.quality_cm,
                Headline = m.headline ?? "",
                Finished = m.finished,
                Saved = m.saved,
                DroppedRound = Mathf.Max(0, m.dropped_round),
                Error = m.error ?? "",
            };
            return true;
        }

        private static float Finite01(float x) => float.IsNaN(x) || float.IsInfinity(x) ? 0.5f : Mathf.Clamp01(x);
    }
}
