using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Wand;
using Wand.Core;
using Wand.Core.IrTip;
using Wand.Core.Pointing;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// The attunement's datagrams (kinect/PROTOCOL.md "Attunement"): the game's commands come in, the attune_state
    /// messages go out. <see cref="UdpAttuneTransport"/> is the real one; the tests pass an in-memory one.
    /// Used on the bridge loop's thread only.
    /// </summary>
    internal interface IAttuneTransport : IDisposable
    {
        /// <summary>Non-blocking: the next datagram that arrived (its UTF-8 text), or false when there is none.</summary>
        bool TryReceive(out string text);

        /// <summary>One datagram to the game. Never throws.</summary>
        void Send(string text);

        /// <summary>For the start-up line, e.g. "UDP 127.0.0.1:5066 -> :5067".</summary>
        string Describe { get; }
    }

    /// <summary>
    /// The attunement over localhost UDP: listens for the game's commands on one port (5066), answers to the address
    /// the latest command came from on the reply port (5067; before any command: --host). Two sockets, so a reply to a
    /// port nobody listens on (Windows reports that on the next receive) never disturbs the commands. Bound to the
    /// loopback address when the game is on this PC (no firewall prompt), else to all addresses.
    /// </summary>
    internal sealed class UdpAttuneTransport : IAttuneTransport
    {
        private readonly UdpClient _listen;
        private readonly UdpClient _send;
        private readonly int _replyPort;
        private readonly Action<string> _log;
        private IPAddress _replyTo;

        /// <summary>Throws SocketException when <paramref name="listenPort"/> is taken (another bridge running).</summary>
        public UdpAttuneTransport(int listenPort, string host, int replyPort, Action<string> log)
        {
            _log = log ?? (_ => { });
            _replyPort = replyPort;
            _replyTo = Resolve(host);
            bool local = IPAddress.IsLoopback(_replyTo);
            _listen = new UdpClient(new IPEndPoint(local ? IPAddress.Loopback : IPAddress.Any, listenPort));
            try
            {
                _send = new UdpClient(AddressFamily.InterNetwork);
            }
            catch
            {
                _listen.Dispose();
                throw;
            }
            ListenPort = ((IPEndPoint)_listen.Client.LocalEndPoint).Port;
        }

        /// <summary>The port the commands arrive on (the one asked for; a free one for 0).</summary>
        public int ListenPort { get; }

        public long Received { get; private set; }
        public long Sent { get; private set; }
        public long Errors { get; private set; }

        public string Describe => Invariant($"UDP port {ListenPort}, answers to port {_replyPort}");

        public bool TryReceive(out string text)
        {
            text = null;
            try
            {
                if (_listen.Available <= 0)
                    return false;
                var from = new IPEndPoint(IPAddress.Any, 0);
                byte[] data = _listen.Receive(ref from);
                _replyTo = from.Address;
                Received++;
                text = Encoding.UTF8.GetString(data);
                return true;
            }
            catch (SocketException)
            {
                return false; // e.g. Windows' "connection reset" after a reply nobody received: nothing to read
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }

        public void Send(string text)
        {
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
                _send.Send(bytes, bytes.Length, new IPEndPoint(_replyTo, _replyPort));
                Sent++;
            }
            catch (Exception ex) when (ex is SocketException || ex is ObjectDisposedException || ex is InvalidOperationException)
            {
                Errors++;
                if (Errors == 1)
                    _log("attunement: sending to " + _replyTo + ":" + _replyPort + " failed (" + ex.Message + "). Further errors are only counted.");
            }
        }

        public void Dispose()
        {
            _listen.Dispose();
            _send.Dispose();
        }

        private static IPAddress Resolve(string host)
        {
            if (string.IsNullOrWhiteSpace(host))
                return IPAddress.Loopback;
            if (IPAddress.TryParse(host, out IPAddress address))
                return address.AddressFamily == AddressFamily.InterNetwork ? address : IPAddress.Loopback;
            try
            {
                return Dns.GetHostAddresses(host).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? IPAddress.Loopback;
            }
            catch (Exception ex) when (ex is SocketException || ex is ArgumentException)
            {
                return IPAddress.Loopback;
            }
        }
    }

    internal enum AttuneCommand
    {
        None,
        Ping,
        Start,
        Next,
        Stop,
    }

    /// <summary>The attunement's messages: the game's commands and the bridge's attune_state (PROTOCOL.md "Attunement").</summary>
    internal static class AttuneProtocol
    {
        public const int DefaultPort = 5066;
        public const int DefaultReplyPort = 5067;

        private static readonly Regex TypeField = new Regex("\"type\"\\s*:\\s*\"([^\"]*)\"");
        private static readonly Regex CmdField = new Regex("\"cmd\"\\s*:\\s*\"([^\"]*)\"");

        /// <summary>{"type":"attune","cmd":"ping|start|next|stop"}; anything else is None.</summary>
        public static AttuneCommand Parse(string json)
        {
            if (string.IsNullOrEmpty(json))
                return AttuneCommand.None;
            Match type = TypeField.Match(json), cmd = CmdField.Match(json);
            if (!type.Success || !cmd.Success || !type.Groups[1].Value.Equals("attune", StringComparison.OrdinalIgnoreCase))
                return AttuneCommand.None;
            switch (cmd.Groups[1].Value.Trim().ToLowerInvariant())
            {
                case "ping": return AttuneCommand.Ping;
                case "start": return AttuneCommand.Start;
                case "next": return AttuneCommand.Next;
                case "stop": return AttuneCommand.Stop;
                default: return AttuneCommand.None;
            }
        }

        /// <summary>The phase's word in attune_state.</summary>
        public static string PhaseName(CalibrationPhase phase)
        {
            switch (phase)
            {
                case CalibrationPhase.Intro: return "intro";
                case CalibrationPhase.Countdown: return "countdown";
                case CalibrationPhase.Move: return "move";
                case CalibrationPhase.Hold: return "hold";
                case CalibrationPhase.Paused: return "paused";
                case CalibrationPhase.Fitting: return "fitting";
                case CalibrationPhase.Results: return "results";
                case CalibrationPhase.Test: return "results";
                default: return "done";
            }
        }
    }

    /// <summary>One attune_state message (the fields of PROTOCOL.md "Attunement", in that order).</summary>
    internal sealed class AttuneState
    {
        public string Phase = "off";
        public int Round;
        public int Dot = -1;
        public float U = 0.5f, V = 0.5f;
        public float Progress;
        public int DotsDone, DotsTotal = 13;
        public bool Player, Tape;
        public float Distance;
        public string Text = "";
        public int SecondsLeft;
        public double QualityCm = -1;
        public string Headline = "";
        public bool Finished, Saved;
        public int DroppedRound;
        public string Error = "";

        public string ToJson()
        {
            var sb = new StringBuilder(400);
            sb.Append("{\"type\":\"attune_state\",\"phase\":");
            Str(sb, Phase);
            sb.Append(",\"round\":").Append(Round.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"dot\":").Append(Dot.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"u\":").Append(Num(U, 3));
            sb.Append(",\"v\":").Append(Num(V, 3));
            sb.Append(",\"progress\":").Append(Num(Progress, 3));
            sb.Append(",\"dots_done\":").Append(DotsDone.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"dots_total\":").Append(DotsTotal.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"player\":").Append(Player ? "true" : "false");
            sb.Append(",\"tape\":").Append(Tape ? "true" : "false");
            sb.Append(",\"distance\":").Append(Num(Distance, 2));
            sb.Append(",\"text\":");
            Str(sb, Text);
            sb.Append(",\"seconds_left\":").Append(SecondsLeft.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"quality_cm\":").Append(QualityCm < 0 ? "-1" : Num(QualityCm, 1));
            sb.Append(",\"headline\":");
            Str(sb, Headline);
            sb.Append(",\"finished\":").Append(Finished ? "true" : "false");
            sb.Append(",\"saved\":").Append(Saved ? "true" : "false");
            sb.Append(",\"dropped_round\":").Append(DroppedRound.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"error\":");
            Str(sb, Error);
            sb.Append('}');
            return sb.ToString();
        }

        private static string Num(double value, int decimals)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                value = 0;
            string text = value.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            return text.StartsWith("-", StringComparison.Ordinal) && text.Trim('-', '0', '.').Length == 0 ? text.Substring(1) : text;
        }

        private static void Str(StringBuilder sb, string value)
        {
            sb.Append('"');
            foreach (char c in value ?? "")
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ')
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }

    /// <summary>What the attunement is doing, for the demo player (<see cref="DemoAimer"/>).</summary>
    internal struct AttuneTarget
    {
        /// <summary>An attunement runs (from the game's start until its final done).</summary>
        public bool Active;

        public CalibrationPhase Phase;

        /// <summary>The round under way, or in Intro the one about to start (1, 2, ...).</summary>
        public int Round;

        /// <summary>A crystal is up (Countdown, Move, Hold, Paused): <see cref="U"/>, <see cref="V"/>, <see cref="Dot"/>.</summary>
        public bool HasDot;
        public int Dot;
        public float U, V;

        /// <summary>Which dot of the round it is (the queue index): a new value = a new crystal.</summary>
        public int Attempt;

        /// <summary>Attunements that have ended so far.</summary>
        public int Ended;
    }

    /// <summary>The attunement's settings (run --aim pointing).</summary>
    internal sealed class AttuneSettings
    {
        /// <summary>Where the calibration is saved after every round (--pointing FILE; the file before is kept as .bak).</summary>
        public string OutPath = PointingAim.DefaultCalibrationFile;

        /// <summary>The session folder (--attune-dir); null = calibrate-pointing's default for today.</summary>
        public string Dir;

        public float ScreenInches = 65f;
        public bool LeftHanded;

        /// <summary>
        /// A fit is saved (and the live pointer switched to it) only when it used the tape and its quality is at most this
        /// (cm; CalibrationFitting.MaxSaveCm). 30 cm: the game calls up to 25 cm "attuned"; 0 = every fit is saved.
        /// </summary>
        public double MaxSaveCm = 30.0;

        /// <summary>The infrared detector's settings (the recording's metadata); null = the bridge runs without infrared.</summary>
        public IrTipOptions IrTip;

        /// <summary>attune_state messages a second while an attunement runs.</summary>
        public double StatesPerSecond = 30;

        /// <summary>At the end of run: how long to wait for a fit that is still running (real time).</summary>
        public TimeSpan ShutdownWait = TimeSpan.FromSeconds(60);

        /// <summary>Tests: instead of the real fit and save (CalibrationFitting.FitAndSave).</summary>
        public Func<IReadOnlyList<PointingSample>, CalibrationFitOutcome> Fit { get; set; }

        /// <summary>Tests: changes to the session's settings (times).</summary>
        public Action<CalibrationOptions> Tweak { get; set; }
    }

    /// <summary>
    /// The wand attunement in run --aim pointing (kinect/PROTOCOL.md "Attunement"): the game draws the crystals and asks,
    /// the bridge does the rest. On the game's "start" it runs a <see cref="CalibrationSession"/> in auto mode (three
    /// grips at least, <see cref="CalibrationSession.AutoPlans"/>) fed with the run's own frames (the pipeline's player and
    /// tip), fits after every round with <see cref="CalibrationFitting"/> (KeepBest), writes the same files as
    /// calibrate-pointing and saves the calibration to --pointing FILE (with .bak). After every saved fit the live pointer
    /// switches to it at once (<see cref="BridgePipeline.SetPointing"/>). While it runs, no spell events go to the game.
    /// It answers with attune_state about 30 times a second, once per ping, and a final "done".
    /// <para>
    /// Everything runs on the bridge loop's thread (<see cref="Step"/> once per loop step, the frames through
    /// <see cref="BridgePipeline.FrameSeen"/>); only the fit runs in the background (<see cref="CalibrationRunner"/>).
    /// Nothing in here may stop the bridge: problems are logged and the attunement goes on or ends.
    /// </para>
    /// </summary>
    internal sealed class AttuneController : IDisposable
    {
        private const int FinalRepeats = 2;             // the final "done" goes out this many more times (0.1 s apart)

        private readonly BridgePipeline _pipeline;
        private readonly IAttuneTransport _transport;
        private readonly AttuneSettings _settings;
        private readonly Action<string> _log;
        private readonly Action<string> _warn;

        private CalibrationSession _session;
        private CalibrationRunner _runner;
        private CalibrationFitting _fitting;
        private CalibrationFiles _files;
        private RecordingWriter _recorder;
        private ConcurrentQueue<CalibrationFrame> _frames;
        private CalibrationFitOutcome _appliedFit;
        private double _now;
        private double _lastSentAt = double.NegativeInfinity;
        private string _finalJson;
        private int _finalLeft;
        private double _closingSince = double.NaN;
        private string _lastPhase = "off";
        private int _errors;
        private SensorFrame _lastFrame;
        private BodyFrame _lastBody;
        private IrTipObservation? _lastTip;
        private double _lastFrameAt = double.NegativeInfinity;

        // The latest attunement's result (for "off" states and the summary).
        private bool _lastSaved;
        private double _lastQuality = -1;

        public AttuneController(BridgePipeline pipeline, IAttuneTransport transport, AttuneSettings settings, Action<string> log, Action<string> warn = null)
        {
            _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _settings = settings ?? new AttuneSettings();
            _log = log ?? (_ => { });
            _warn = warn ?? _log;
            _pipeline.FrameSeen += OnFrame;
        }

        /// <summary>An attunement runs (until its final done has been sent).</summary>
        public bool Active => _session != null;

        /// <summary>The session under way (null when none).</summary>
        public CalibrationSession Session => _session;

        public int Started { get; private set; }
        public int Ended { get; private set; }

        /// <summary>Calibrations saved (and switched to) by all attunements so far.</summary>
        public int SavedFits { get; private set; }

        /// <summary>The calibration saved last (in use since), or null.</summary>
        public PointingCalibration LastSaved { get; private set; }

        /// <summary>The files of the attunement under way or the latest one (null without files).</summary>
        public CalibrationFiles Files => _files;

        public long StatesSent { get; private set; }

        /// <summary>For the demo player: what the attunement shows now.</summary>
        public AttuneTarget Target
        {
            get
            {
                var t = new AttuneTarget { Active = _session != null, Ended = Ended };
                if (_session == null)
                    return t;
                CalibrationSession s = _session;
                t.Phase = s.Phase;
                t.Round = s.Phase == CalibrationPhase.Intro ? s.Round + 1 : Math.Max(1, s.Round);
                t.HasDot = HasDot(s.Phase);
                CalibrationDot dot = s.CurrentDot;
                t.Dot = dot.Id;
                t.U = dot.U;
                t.V = dot.V;
                t.Attempt = s.Round * 100 + s.QueueIndex;
                return t;
            }
        }

        /// <summary>One loop step: the game's commands, the session (frames, time, fits), the pointer switch, the states.</summary>
        public void Step(double now)
        {
            _now = now;
            while (_transport.TryReceive(out string text))
                Handle(AttuneProtocol.Parse(text), text, now);

            if (_session != null)
            {
                try
                {
                    _runner.Step();
                    ApplyNewFit();
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    Problem("the attunement failed in a step", ex);
                }
                if (_session.Phase == CalibrationPhase.Done)
                    Close(now, wait: TimeSpan.Zero);
            }
            _pipeline.SuppressGestures = _session != null;

            if (_session != null && now - _lastSentAt >= 0.99 / Math.Max(1.0, _settings.StatesPerSecond))
                SendState(State(now), now);
            else if (_finalLeft > 0 && now - _lastSentAt >= 0.1)
            {
                _finalLeft--;
                _transport.Send(_finalJson);
                StatesSent++;
                _lastSentAt = now;
            }
        }

        /// <summary>The end of run (Ctrl+C, --seconds): an attunement under way ends as with "stop" (a running fit is waited for).</summary>
        public void Shutdown(double now)
        {
            _now = now;
            if (_session == null)
                return;
            _log("attunement: the bridge stops, so the attunement ends (the rounds so far are saved).");
            _session.Finish(now);
            Close(now, _settings.ShutdownWait);
        }

        public void Dispose()
        {
            _pipeline.FrameSeen -= OnFrame;
            try { _recorder?.Dispose(); } catch (Exception) { }
            _recorder = null;
            _transport.Dispose();
        }

        /// <summary>One line for the end of run.</summary>
        public string SummaryLine() =>
            Started == 0
                ? "Attunement: none (the game can start one from its title; " + _transport.Describe + ")."
                : Invariant($"Attunement: {Started} started, {SavedFits} calibration(s) saved")
                  + (LastSaved != null ? " to " + _settings.OutPath + (_lastQuality >= 0 ? Invariant($" (quality {_lastQuality:0.0} cm)") : "") : "") + ".";

        // ------------------------------------------------------------------ the game's commands

        private void Handle(AttuneCommand command, string text, double now)
        {
            switch (command)
            {
                case AttuneCommand.Ping:
                    SendState(State(now), now);
                    break;
                case AttuneCommand.Start:
                    if (_session != null)
                    {
                        _log("attunement: start ignored, one is running.");
                        SendState(State(now), now);
                    }
                    else
                    {
                        Begin(now);
                    }
                    break;
                case AttuneCommand.Next:
                    if (_session != null)
                    {
                        _session.Press(CalibrationKey.Enter, now);
                        _log("attunement: next (" + AttuneProtocol.PhaseName(_session.Phase) + ").");
                    }
                    break;
                case AttuneCommand.Stop:
                    if (_session != null && _session.Phase != CalibrationPhase.Done)
                    {
                        _log("attunement: stopped by the game (the rounds so far stay saved).");
                        _session.Finish(now);
                    }
                    break;
                default:
                    Problem("a message that is no attune command: " + Shorten(text), null);
                    break;
            }
        }

        private void Begin(double now)
        {
            Started++;
            string dir = _settings.Dir ?? CalibrationFiles.DefaultDir(DateTime.Now);
            string person = CalibrationFiles.NextPersonId(dir);
            _files = null;
            _recorder = null;
            try
            {
                _files = CalibrationFiles.Create(dir, person, DateTime.Now);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                _warn("warning: attunement: the files cannot be written in " + dir + " (" + ex.Message + "); the calibration is still saved to " + _settings.OutPath + ".");
            }

            string session = SessionName(dir);
            string inches = Invariant($"{_settings.ScreenInches:0.#}");
            if (_files != null)
            {
                try
                {
                    var meta = new List<KeyValuePair<string, string>>
                    {
                        new KeyValuePair<string, string>("person", person),
                        new KeyValuePair<string, string>("session", session),
                        new KeyValuePair<string, string>("screen_inches", inches),
                    };
                    _recorder = new RecordingWriter(_files.RecordingPath,
                        LiveCommands.RecordingMetadata(null, _settings.LeftHanded, "run attunement", _settings.IrTip, IrMode.Record, meta, aim: "calibration"));
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    _warn("warning: attunement: the recording " + _files.RecordingPath + " cannot be written (" + ex.Message + "); it goes on without it.");
                }
            }

            var options = new CalibrationOptions { Person = person, LeftHanded = _settings.LeftHanded, TestMode = false, Auto = true, AutoMinRounds = 3, Quick = true };
            _settings.Tweak?.Invoke(options);
            _session = new CalibrationSession(options);
            _session.Begin(now);
            _fitting = new CalibrationFitting
            {
                KeepBest = true,
                MaxSaveCm = _settings.MaxSaveCm,
                OutPath = _settings.OutPath,
                Files = _files,
                FitOptions = new PointingFitOptions { DiagonalInches = _settings.ScreenInches },
                Metadata = new Dictionary<string, string>
                {
                    ["screen_inches"] = inches,
                    ["left_handed"] = _settings.LeftHanded ? "1" : "0",
                    ["person"] = person,
                    ["session"] = session,
                    ["recording"] = _files != null ? Path.GetFileName(_files.RecordingPath) : "",
                    ["created"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                    ["tool"] = "WandBridge run attunement",
                },
            };
            _frames = new ConcurrentQueue<CalibrationFrame>();
            _runner = new CalibrationRunner(_session, _frames, () => _now, _settings.Fit ?? _fitting.FitAndSave, _files, l => _log("attunement: " + l));
            _appliedFit = null;
            _closingSince = double.NaN;
            _finalLeft = 0;
            if (_lastFrame != null && now - _lastFrameAt <= 0.25)
            {
                try
                {
                    _frames.Enqueue(MakeFrame(_lastFrame, _lastBody, _lastTip, _lastFrameAt));
                    _runner.Step();
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    Problem("the latest frame could not be used", ex);
                }
            }
            _log("attunement: started by the game for " + person + (_files != null ? ", files " + Path.Combine(_files.Folder, _files.BaseName) + ".*" : "")
                 + "; the calibration is saved to " + _settings.OutPath + " after every round.");
            SendState(State(now), now);
        }

        // ------------------------------------------------------------------ frames, fits, the end

        private CalibrationFrame MakeFrame(SensorFrame frame, BodyFrame body, IrTipObservation? tip, double now)
        {
            var item = new CalibrationFrame
            {
                Now = now, SensorTime = frame.Time, HasBody = body != null,
                TapeFound = body != null && tip.HasValue && tip.Value.Found,
                Input = AimInput.From(frame.Time, body, tip, _settings.LeftHanded),
            };
            if (body != null)
            {
                Vec3 spine = body[JointId.SpineBase].Position;
                item.Distance = spine.IsFinite ? spine.Z : 0f;
            }
            return item;
        }

        private void OnFrame(SensorFrame frame, BodyFrame body, IrTipObservation? tip, double now)
        {
            if (frame == null)
                return;
            _lastFrame = frame;      // the start's first state already knows whether the player is there
            _lastBody = body;
            _lastTip = tip;
            _lastFrameAt = now;
            if (_session == null || _session.Phase == CalibrationPhase.Done)
                return;
            try
            {
                _frames.Enqueue(MakeFrame(frame, body, tip, now));
                if (_recorder != null)
                {
                    try
                    {
                        IrTipRecording.Write(_recorder, frame, tip);
                    }
                    catch (Exception ex) when (!(ex is OutOfMemoryException))
                    {
                        _warn("warning: attunement: the recording failed, no more frames are saved: " + ex.Message);
                        try { _recorder.Dispose(); } catch (Exception) { }
                        _recorder = null;
                    }
                }
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                Problem("a frame could not be used", ex);
            }
        }

        /// <summary>A new saved fit: the live pointer uses it from now on.</summary>
        private void ApplyNewFit()
        {
            CalibrationFitOutcome fit = _session?.LastFit;
            if (fit == null || ReferenceEquals(fit, _appliedFit))
                return;
            _appliedFit = fit;
            if (fit.Refused != null)
                _log("attunement: this fit is not used (" + fit.SaveError + ").");
            if (fit.Calibration == null || fit.SavedTo == null)
                return;
            if (fit.QualityCm.HasValue)
                _lastQuality = fit.QualityCm.Value;   // only a saved fit's: the quality of the aim in use
            _pipeline.SetPointing(fit.Calibration);
            LastSaved = fit.Calibration;
            SavedFits++;
            _lastSaved = true;
            _log("attunement: the pointer uses the new calibration now (" + fit.Headline
                 + (fit.QualityCm.HasValue ? Invariant($", {fit.QualityCm.Value:0.0} cm across the rounds") : "")
                 + (fit.DroppedRound > 0 ? Invariant($", round {fit.DroppedRound} left out") : "") + ").");
        }

        /// <summary>
        /// The session is done: once no fit runs any more (or <paramref name="wait"/> is up), the samples, the recording and
        /// the final "done". While a fit still runs (stopped during "Computing"), the states say "fitting".
        /// </summary>
        private void Close(double now, TimeSpan wait)
        {
            if (_session == null)
                return;
            try
            {
                if (_runner.Fitting)
                {
                    if (double.IsNaN(_closingSince))
                        _closingSince = now;
                    if (wait > TimeSpan.Zero)
                        _runner.Finish(wait);
                    else if (now - _closingSince < _settings.ShutdownWait.TotalSeconds)
                        return; // the next steps collect it
                }
                if (!_runner.Fitting)
                    _runner.Finish(TimeSpan.Zero); // the last dots to the file (no fit to wait for)
                ApplyNewFit();
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                Problem("the last fit could not be collected", ex);
            }

            string samplesProblem = null;
            if (_session.Samples.Count > 0)
                samplesProblem = _fitting.WriteSamples(_session.Samples);
            if (samplesProblem != null)
                _warn("warning: attunement: " + samplesProblem);
            int frames = 0;
            try
            {
                frames = _recorder?.FrameCount ?? 0;
                _recorder?.Dispose();
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                _warn("warning: attunement: closing the recording failed: " + ex.Message);
            }
            _recorder = null;
            if (_files != null && frames == 0)
            {
                try { if (File.Exists(_files.RecordingPath)) File.Delete(_files.RecordingPath); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            }

            AttuneState final = State(now);
            final.Phase = "done";
            final.Finished = true;
            final.Dot = -1;
            final.Progress = 0;
            final.SecondsLeft = 0;
            final.Text = _session.Saved ? "The wand is attuned." : "No attunement was saved.";
            int rounds = _session.DotRecords.Select(d => d.Round).Distinct().Count();
            _log(Invariant($"attunement: done, {rounds} round(s), {_session.Samples.Count} samples, ")
                 + (_session.Saved ? "saved to " + _settings.OutPath + (_lastQuality >= 0 ? Invariant($" (quality {_lastQuality:0.0} cm)") : "") : "nothing saved")
                 + (frames > 0 && _files != null ? Invariant($"; {frames} frames in {_files.RecordingPath}") : "") + ".");
            _lastSaved = _session.Saved;
            if (!_session.Saved)
                _lastQuality = -1;
            _session = null;
            _runner = null;
            _frames = null;
            Ended++;
            _pipeline.SuppressGestures = false;
            _finalJson = final.ToJson();
            SendJson(_finalJson, "done", final.Round, now);
            _finalLeft = FinalRepeats;
        }

        // ------------------------------------------------------------------ the states

        private static bool HasDot(CalibrationPhase phase) =>
            phase == CalibrationPhase.Countdown || phase == CalibrationPhase.Move || phase == CalibrationPhase.Hold || phase == CalibrationPhase.Paused;

        /// <summary>The attune_state for now ("off" when no attunement runs).</summary>
        public AttuneState State(double now)
        {
            CalibrationSession s = _session;
            if (s == null)
                return new AttuneState { Phase = "off", Saved = _lastSaved, QualityCm = _lastQuality };

            var state = new AttuneState { Phase = AttuneProtocol.PhaseName(s.Phase) };
            bool closing = s.Phase == CalibrationPhase.Done;
            if (closing)
                state.Phase = "fitting"; // stopped while a fit runs: done follows once it is in
            state.Round = s.Phase == CalibrationPhase.Intro ? s.Round + 1 : Math.Max(1, s.Round);
            bool dot = HasDot(s.Phase);
            CalibrationDot d = s.CurrentDot;
            state.Dot = dot ? d.Id : -1;
            state.U = dot ? d.U : 0.5f;
            state.V = dot ? d.V : 0.5f;
            state.Progress = s.Progress(now);
            bool inRound = s.Phase != CalibrationPhase.Intro && s.Phase != CalibrationPhase.Done && s.Queue.Count > 0;
            state.DotsTotal = inRound ? s.Queue.Count : s.DotsPerRound;
            state.DotsDone = !inRound ? 0 : s.Phase == CalibrationPhase.Fitting || s.Phase == CalibrationPhase.Results ? s.Queue.Count : s.DotsDone;
            state.Player = s.PlayerSeen;
            state.Tape = s.PlayerSeen && s.TapeSteady;    // not the last frame's flag: every reader would flicker with the Kinect's single misses
            state.Distance = s.PlayerSeen ? s.PlayerDistance : 0f;
            state.SecondsLeft = s.Phase == CalibrationPhase.Countdown ? s.CountdownLeft(now) : s.AutoSecondsLeft(now);

            CalibrationFitOutcome fit = s.LastFit;
            // A fit too poor to keep (CalibrationFitting.MaxSaveCm): its round's results say so in the player's words and
            // show no quality ("the light did not hold"); afterwards the quality is the one of the aim in use.
            bool refused = fit?.Refused != null;
            bool refusedNow = refused && s.Phase == CalibrationPhase.Results;
            state.QualityCm = refusedNow ? -1
                : fit?.Calibration != null && !refused && fit.QualityCm.HasValue ? fit.QualityCm.Value
                : s.Saved ? _lastQuality : -1;
            state.Headline = fit?.Headline ?? "";
            state.DroppedRound = fit?.DroppedRound ?? 0;
            state.Saved = s.Saved;
            state.Finished = closing || (s.Phase == CalibrationPhase.Results && s.AutoFinished);
            if (refusedNow)
                state.Error = fit.Refused;
            else if (fit?.Error != null)
                state.Error = fit.Error;
            else if (fit?.SaveError != null && !refused)
                state.Error = fit.SaveError;
            else
                state.Error = _settings.IrTip == null ? "The wand's tip cannot be seen: the bridge runs without the Kinect's infrared image." : "";

            switch (s.Phase)
            {
                case CalibrationPhase.Intro:
                    state.Text = s.Plan.Where;      // (too far with the tape unseen: the round waits, the game says "come closer" from distance and tape)
                    break;
                case CalibrationPhase.Countdown:
                case CalibrationPhase.Move:
                case CalibrationPhase.Hold:
                    state.Text = s.Plan.Where;
                    break;
                case CalibrationPhase.Paused:
                    state.Text = "Step back in front of the TV: the round waits for you.";
                    break;
                case CalibrationPhase.Fitting:
                    state.Text = "Reading the crystals...";
                    break;
                case CalibrationPhase.Results:
                    state.Text = !s.AutoFinished ? "Next: " + s.NextPlan.Where
                        : s.Calibration == null ? "No attunement could be made: check the tape at the wand's tip."
                        : s.Round < s.Options.AutoMaxRounds ? "The wand is attuned."
                        : "That was the last round: the best attunement is saved.";
                    break;
                default:
                    state.Text = "Finishing the attunement...";
                    break;
            }
            return state;
        }

        private void SendState(AttuneState state, double now) => SendJson(state.ToJson(), state.Phase, state.Round, now);

        private void SendJson(string json, string phase, int round, double now)
        {
            _transport.Send(json);
            StatesSent++;
            _lastSentAt = now;
            if (phase != _lastPhase)
            {
                _lastPhase = phase;
                if (phase != "move" && phase != "hold")
                    _log(Invariant($"attunement: phase {phase}") + (phase != "off" ? Invariant($" (round {round})") : "") + ".");
            }
        }

        private void Problem(string what, Exception ex)
        {
            _errors++;
            if (_errors <= 5)
                _warn("warning: attunement: " + what + (ex != null ? " (" + ex.GetType().Name + ": " + ex.Message + ")" : "") + ".");
        }

        private static string SessionName(string dir)
        {
            try { return Path.GetFileName(Path.GetFullPath(dir).TrimEnd('\\', '/')); }
            catch (Exception ex) when (!(ex is OutOfMemoryException)) { return ""; }
        }

        private static string Shorten(string text) =>
            text == null ? "(null)" : text.Length <= 80 ? text : text.Substring(0, 80) + "...";
    }
}
