using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Wand;
using Wand.Core;
using Wand.Core.IrTip;
using Wand.Core.Pointing;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// The files of one calibrate-pointing session, in DIR\PERSON\: calib-HHmmss.rec (every frame with its infrared tip,
    /// the usual recording format), calib-HHmmss.samples.tsv (Wand.Core.Pointing.PointingSamplesTsv), calib-HHmmss.dots.tsv
    /// (one row per dot held to the end) and calib-HHmmss.pointing.txt (a copy of the calibration saved last).
    /// </summary>
    internal sealed class CalibrationFiles
    {
        /// <summary>The dots file's columns, tab-separated, one header line.</summary>
        public const string DotsHeader = "dot\tu\tv\tround\tt_start\tt_end\ttape_share\trepeat\tframes\tsamples\tdistance_hint\tperson";

        private CalibrationFiles(string folder, string baseName)
        {
            Folder = folder;
            BaseName = baseName;
        }

        public string Folder { get; }

        /// <summary>"calib-HHmmss" (with "-2", "-3" ... if that already exists).</summary>
        public string BaseName { get; }

        public string RecordingPath => Path.Combine(Folder, BaseName + ".rec");
        public string SamplesPath => Path.Combine(Folder, BaseName + ".samples.tsv");
        public string DotsPath => Path.Combine(Folder, BaseName + ".dots.tsv");
        public string CalibrationCopyPath => Path.Combine(Folder, BaseName + ".pointing.txt");

        /// <summary>--dir default: C:\kinect\class\recordings\pointing-YYYYMMDD (today, local time).</summary>
        public static string DefaultDir(DateTime now) =>
            @"C:\kinect\class\recordings\pointing-" + now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

        /// <summary>--person default: the next free pNN in <paramref name="dir"/> (one more than the highest pNN folder there).</summary>
        public static string NextPersonId(string dir)
        {
            int max = 0;
            try
            {
                if (Directory.Exists(dir))
                {
                    foreach (string folder in Directory.GetDirectories(dir))
                    {
                        Match m = Regex.Match(Path.GetFileName(folder), @"^p(\d+)$");
                        if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n > max)
                            max = n;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // cannot look: p01 (a folder that exists already is simply used)
            }
            return "p" + (max + 1).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>A person id must work as a folder name and a TSV value: letters, digits, '_' and '-'.</summary>
        public static void CheckPerson(string person)
        {
            if (string.IsNullOrEmpty(person) || person.Length > 40 || !Regex.IsMatch(person, @"^[A-Za-z0-9_-]+$"))
                throw new UsageException("--person must be one word of letters, digits, '_' and '-' (e.g. p03), not '" + person + "'");
        }

        /// <summary>Makes DIR\PERSON\ and picks a base name that no file uses yet.</summary>
        public static CalibrationFiles Create(string dir, string person, DateTime now)
        {
            string folder = Path.Combine(dir, person);
            Directory.CreateDirectory(folder);
            string stamp = "calib-" + now.ToString("HHmmss", CultureInfo.InvariantCulture);
            string name = stamp;
            for (int i = 2; File.Exists(Path.Combine(folder, name + ".rec")) || File.Exists(Path.Combine(folder, name + ".samples.tsv"))
                            || File.Exists(Path.Combine(folder, name + ".dots.tsv")); i++)
            {
                name = stamp + "-" + i.ToString(CultureInfo.InvariantCulture);
            }
            return new CalibrationFiles(folder, name);
        }

        /// <summary>For tests: the files in <paramref name="folder"/> with <paramref name="baseName"/>.</summary>
        public static CalibrationFiles At(string folder, string baseName) => new CalibrationFiles(folder, baseName);

        /// <summary>One dots-file row (times on the recording's clock, InvariantCulture).</summary>
        public static string DotLine(DotRecord d, string person) =>
            string.Join("\t",
                d.Dot.ToString(CultureInfo.InvariantCulture), Invariant($"{d.U:0.###}"), Invariant($"{d.V:0.###}"),
                d.Round.ToString(CultureInfo.InvariantCulture), Invariant($"{d.TStart:0.000}"), Invariant($"{d.TEnd:0.000}"),
                Invariant($"{d.TapeShare:0.000}"), d.Repeat ? "1" : "0", d.Frames.ToString(CultureInfo.InvariantCulture),
                d.Samples.ToString(CultureInfo.InvariantCulture), Invariant($"{d.DistanceHint:0.0}"), person);

        /// <summary>Appends rows to the dots file (the header first when the file is new). Flushed at once.</summary>
        public void AppendDots(IEnumerable<DotRecord> dots, string person)
        {
            var text = new StringBuilder();
            if (!File.Exists(DotsPath))
                text.Append(DotsHeader).Append('\n');
            foreach (DotRecord d in dots)
                text.Append(DotLine(d, person)).Append('\n');
            File.AppendAllText(DotsPath, text.ToString(), new UTF8Encoding(false));
        }
    }

    /// <summary>
    /// calibrate-pointing's Kinect side, on a background thread: polls the live source (body + infrared), picks the player
    /// exactly as run does (<see cref="PlayerTracker"/>), asks the source for the player's tip, records every frame with
    /// its tip (<see cref="IrTipRecording"/>), and queues a <see cref="CalibrationFrame"/> for the window's thread. Nothing
    /// here may stop the loop: a failing frame is skipped and counted, a failing recorder stops only the recording.
    /// </summary>
    internal sealed class CalibrationSensorLoop
    {
        /// <summary>The queue never holds more frames than this (about a minute): the oldest are dropped.</summary>
        public const int MaxQueued = 2000;

        private readonly IBodySource _source;
        private readonly IIrTipProvider _tips;
        private readonly RecordingWriter _recorder;
        private readonly bool _leftHanded;
        private readonly Stopwatch _clock;
        private readonly Action<string> _log;
        private readonly PlayerTracker _tracker = new PlayerTracker(new PipelineSettings().PlayerLostGrace);
        private readonly JointId _hand;
        private volatile bool _stop;
        private int _errors;

        public CalibrationSensorLoop(IBodySource source, IIrTipProvider tips, RecordingWriter recorder, bool leftHanded, Stopwatch clock, Action<string> log)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _tips = tips;
            _recorder = recorder;
            _leftHanded = leftHanded;
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _log = log ?? (_ => { });
            _hand = leftHanded ? JointId.HandLeft : JointId.HandRight;
        }

        public ConcurrentQueue<CalibrationFrame> Frames { get; } = new ConcurrentQueue<CalibrationFrame>();

        // Counters (written by the loop's thread, read by others: approximate while it runs).
        public int FramesRead => Volatile.Read(ref _framesRead);
        public int PlayerFrames => Volatile.Read(ref _playerFrames);
        public int TapeFrames => Volatile.Read(ref _tapeFrames);
        private int _framesRead, _playerFrames, _tapeFrames;

        public bool RecorderFailed { get; private set; }

        /// <summary>Why the loop ended by itself (null while it runs or after <see cref="Stop"/>).</summary>
        public string Failure { get; private set; }

        public bool Running { get; private set; }

        public void Stop() => _stop = true;

        /// <summary>The thread's body: runs until <see cref="Stop"/>.</summary>
        public void Run()
        {
            Running = true;
            try
            {
                while (!_stop)
                {
                    while (!_stop && _source.TryGetFrame(out SensorFrame frame))
                        Process(frame);
                    Thread.Sleep(4);
                }
            }
            catch (Exception ex)
            {
                Failure = ex.GetType().Name + ": " + ex.Message;
                _log("Kinect: the frame loop stopped (" + Failure + ").");
            }
            finally
            {
                Running = false;
            }
        }

        /// <summary>One frame (public for the tests, which call it without a thread).</summary>
        public void Process(SensorFrame frame)
        {
            if (frame == null)
                return;
            double now = _clock.Elapsed.TotalSeconds;
            Interlocked.Increment(ref _framesRead);
            BodyFrame body = null;
            IrTipObservation? tip = null;
            try
            {
                body = _tracker.Update(frame, now);
                if (body != null && _tips != null)
                    tip = _tips.TipFor(frame, body, _hand);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                Error("the player or tip search failed for a frame", ex);
            }

            if (_recorder != null && !RecorderFailed)
            {
                try
                {
                    IrTipRecording.Write(_recorder, frame, tip);
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    RecorderFailed = true;
                    _log("Recording failed, no more frames are saved: " + ex.Message);
                }
            }

            var item = new CalibrationFrame { Now = now, SensorTime = frame.Time, HasBody = body != null };
            try
            {
                item.Input = AimInput.From(frame.Time, body, tip, _leftHanded);
                item.TapeFound = body != null && tip.HasValue && tip.Value.Found;
                if (body != null)
                {
                    Vec3 spine = body[JointId.SpineBase].Position;
                    item.Distance = spine.IsFinite ? spine.Z : 0f;
                    Interlocked.Increment(ref _playerFrames);
                    if (item.TapeFound)
                        Interlocked.Increment(ref _tapeFrames);
                }
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                Error("a frame could not be prepared", ex);
                item.HasBody = false;
                item.TapeFound = false;
            }
            Frames.Enqueue(item);
            while (Frames.Count > MaxQueued && Frames.TryDequeue(out CalibrationFrame _))
            {
            }
        }

        private void Error(string what, Exception ex)
        {
            _errors++;
            if (_errors <= 3)
                _log("calibrate-pointing: " + what + " (" + ex.GetType().Name + ": " + ex.Message + "); skipped.");
            else if (_errors == 4)
                _log("calibrate-pointing: more frame errors; they are only counted from now on.");
        }
    }

    /// <summary>
    /// What calibrate-pointing does after a round, off the window's thread: write all samples so far, fit them
    /// (Wand.Core.Pointing.PointingFitter), save the calibration (the file there before the session kept as .bak) and
    /// a copy in the session folder. Never throws: problems are in the outcome.
    /// </summary>
    internal sealed class CalibrationFitting
    {
        private readonly object _lock = new object();
        private bool _backedUp;

        public string OutPath { get; set; }
        public CalibrationFiles Files { get; set; }
        public PointingFitOptions FitOptions { get; set; } = new PointingFitOptions();

        /// <summary>
        /// --auto: a round that makes the calibration more than <see cref="DropWorseCm"/> worse is left out (of this fit and
        /// all later ones; its samples stay in the samples file), when the fit without it is better. Only compared from the
        /// third round on, when both fits have at least two rounds (one round's error is not comparable: it has no
        /// leave-one-round-out part). 29 Nov: a round with the wand near the body (tape hidden) and one at 3 m spoiled a
        /// five-round session from about 8 to 15.6 cm.
        /// </summary>
        public bool KeepBest { get; set; }
        public double DropWorseCm { get; set; } = 1.0;
        private readonly HashSet<int> _excluded = new HashSet<int>();
        private double? _bestQuality; // the best quality saved so far from a fit of at least two rounds

        /// <summary>Rounds left out so far (KeepBest).</summary>
        public IReadOnlyCollection<int> ExcludedRounds => _excluded;

        /// <summary>
        /// The attunement (1 Dec user study): a fit is only saved, and so only replaces the live calibration, when it used
        /// the tape (not the <see cref="AimModelKind.Forearm"/> fallback) and its quality is at most this (cm); 0 = every fit
        /// is saved (calibrate-pointing). A player standing 3.1 m away whose tape was never seen got a forearm fit of 54 cm,
        /// saved over a 12 cm one. A refused fit still goes into the session's files (its copy, the samples), not to
        /// <see cref="OutPath"/>.
        /// </summary>
        public double MaxSaveCm { get; set; }

        /// <summary>Why a fit is not saved (<see cref="MaxSaveCm"/>), in the player's words, or null when it may be saved.</summary>
        public string Refusal(PointingCalibration best, double? qualityCm)
        {
            if (!(MaxSaveCm > 0) || best == null)
                return null;
            if (best.Model == AimModelKind.Forearm)
                return "I could not see the tip of your wand. Your old aim stays.";
            if (qualityCm.HasValue && qualityCm.Value > MaxSaveCm)
                return "Your aim wavered too much to keep. Your old aim stays.";
            return null;
        }

        private static double? Quality(PointingFitResult r)
        {
            if (r?.Best == null) return null;
            foreach (PointingModelReport m in r.Models)
                if (m != null && m.Ok && m.Model == r.Best.Model && m.Score > 0f)
                    return m.Score;
            return r.BestErrorCm > 0f ? r.BestErrorCm : ErrorCm(r.Best);
        }

        private static int RoundCount(IEnumerable<PointingSample> samples) => samples.Select(x => x.Round).Distinct().Count();

        /// <summary>The samples file's "# key=value" lines (screen_inches, left_handed, person, created, ...).</summary>
        public IDictionary<string, string> Metadata { get; set; }

        /// <summary>Writes the samples file (all samples of the session); returns the problem, or null.</summary>
        public string WriteSamples(IReadOnlyList<PointingSample> samples)
        {
            if (Files == null)
                return null;
            try
            {
                lock (_lock)
                    PointingSamplesTsv.Write(Files.SamplesPath, samples, Metadata);
                return null;
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                return "the samples could not be saved to " + Files.SamplesPath + ": " + ex.Message;
            }
        }

        public CalibrationFitOutcome FitAndSave(IReadOnlyList<PointingSample> samples)
        {
            var outcome = new CalibrationFitOutcome { SampleCount = samples?.Count ?? 0 };
            string samplesProblem = WriteSamples(samples ?? new List<PointingSample>());
            PointingFitResult result;
            try
            {
                List<PointingSample> use = (samples ?? new List<PointingSample>()).Where(x => !_excluded.Contains(x.Round)).ToList();
                result = PointingFitter.Fit(use, FitOptions);
                if (result == null)
                    throw new InvalidOperationException("the fit gave no result");
                double? q = Quality(result);
                int rounds = RoundCount(use);
                if (KeepBest && rounds >= 3 && _bestQuality.HasValue && (!q.HasValue || q.Value > _bestQuality.Value + DropWorseCm))
                {
                    int latest = use.Max(x => x.Round);
                    List<PointingSample> without = use.Where(x => x.Round != latest).ToList();
                    PointingFitResult other = PointingFitter.Fit(without, FitOptions);
                    double? q2 = Quality(other);
                    if (other?.Best != null && q2.HasValue && (!q.HasValue || q2.Value < q.Value))
                    {
                        result = other;
                        q = q2;
                        _excluded.Add(latest);
                        outcome.DroppedRound = latest;
                        rounds--;
                    }
                }
                if (q.HasValue && rounds >= 2)
                    _bestQuality = _bestQuality.HasValue ? Math.Min(_bestQuality.Value, q.Value) : q.Value;
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                outcome.Error = "The calibration could not be computed: " + ex.Message;
                if (samplesProblem != null)
                    outcome.Error += " (also: " + samplesProblem + ")";
                return outcome;
            }

            outcome.Table = SplitLines(Safe(() => result.Summary(), ""));
            if (result.Best == null)
            {
                // The fitter does not throw for bad data: the table's notes say why each model could not be fitted.
                outcome.Error = "No calibration: not enough dots with the player and the tape seen. Try another round (the tape must not be covered).";
                return outcome;
            }
            outcome.Calibration = result.Best;
            outcome.ErrorCm = result.BestErrorCm > 0f ? result.BestErrorCm : ErrorCm(result.Best);
            outcome.QualityCm = outcome.ErrorCm;
            foreach (PointingModelReport r in result.Models)
                if (r != null && r.Ok && r.Model == result.Best.Model && r.Score > 0f)
                    outcome.QualityCm = r.Score;
            outcome.Headline = Headline(result.Best, outcome.ErrorCm);
            outcome.Refused = Refusal(result.Best, outcome.QualityCm);
            if (outcome.Refused != null)
            {
                outcome.SaveError = "NOT saved to " + OutPath + " (" + Invariant($"{outcome.QualityCm ?? -1:0.0} cm, ")
                                    + Safe(() => AimModels.Name(result.Best.Model), "?") + "): the calibration in use stays";
            }
            else
            {
                try
                {
                    lock (_lock)
                    {
                        PointingAim.SaveWithBackup(result.Best, OutPath, keepBackup: !_backedUp);
                        _backedUp = true;
                    }
                    outcome.SavedTo = OutPath;
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    outcome.SaveError = "NOT saved to " + OutPath + ": " + ex.Message;
                }
            }
            if (Files != null)
            {
                try { result.Best.Save(Files.CalibrationCopyPath); }
                catch (Exception ex) when (!(ex is OutOfMemoryException)) { }
            }
            if (samplesProblem != null)
                outcome.SaveError = (outcome.SaveError != null ? outcome.SaveError + "; " : "") + samplesProblem;
            return outcome;
        }

        /// <summary>The chosen model's typical error on the TV (cm): the leave-one-dot-out median, else the fit's own median.</summary>
        public static double? ErrorCm(PointingCalibration c) =>
            c.LooMedianCm > 0f ? c.LooMedianCm : c.MedianErrorCm > 0f ? c.MedianErrorCm : (double?)null;

        /// <summary>The big line after a round, e.g. "Pointer error about 4.2 cm on the TV (eye-tape)".</summary>
        public static string Headline(PointingCalibration c, double? cm)
        {
            string model = Safe(() => AimModels.Name(c.Model), "?");
            return cm.HasValue ? Invariant($"Pointer error about {cm.Value:0.0} cm on the TV ({model})") : "Calibration ready (" + model + ")";
        }

        private static string Safe(Func<string> text, string fallback)
        {
            try { return text() ?? fallback; }
            catch (Exception ex) when (!(ex is OutOfMemoryException)) { return fallback; }
        }

        private static List<string> SplitLines(string text) =>
            (text ?? "").Replace("\r", "").Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0).ToList();
    }

    /// <summary>
    /// The glue between the frames, the session, the fit and the files, called on the window's thread (<see cref="Step"/>
    /// from its timer, <see cref="Press"/> from its keys). No WinForms and no Kinect in here, so it is tested.
    /// </summary>
    internal sealed class CalibrationRunner
    {
        private readonly ConcurrentQueue<CalibrationFrame> _frames;
        private readonly Func<double> _now;
        private readonly Func<IReadOnlyList<PointingSample>, CalibrationFitOutcome> _fit;
        private readonly CalibrationFiles _files;
        private readonly Action<string> _log;
        private Task<CalibrationFitOutcome> _running;
        private bool _dotsFailed;

        public CalibrationRunner(CalibrationSession session, ConcurrentQueue<CalibrationFrame> frames, Func<double> now,
            Func<IReadOnlyList<PointingSample>, CalibrationFitOutcome> fit, CalibrationFiles files, Action<string> log)
        {
            Session = session ?? throw new ArgumentNullException(nameof(session));
            _frames = frames ?? new ConcurrentQueue<CalibrationFrame>();
            _now = now ?? throw new ArgumentNullException(nameof(now));
            _fit = fit ?? throw new ArgumentNullException(nameof(fit));
            _files = files;
            _log = log ?? (_ => { });
        }

        public CalibrationSession Session { get; }

        /// <summary>A fit is running in the background.</summary>
        public bool Fitting => _running != null;

        /// <summary>The latest file problem (the dots file could not be written), for the window; null when none.</summary>
        public string FileProblem { get; private set; }

        public double Now => _now();

        /// <summary>Frames in, time on, finished dots to the file, the fit started or collected.</summary>
        public void Step()
        {
            while (_frames.TryDequeue(out CalibrationFrame frame))
                Session.OnFrame(frame);
            double now = _now();
            Session.Tick(now);
            WriteDots();

            IReadOnlyList<PointingSample> request = Session.TakeFitRequest();
            if (request != null && _running == null)
            {
                _log(Invariant($"Round {Session.Round} done: computing the calibration from {request.Count} samples..."));
                _running = Task.Run(() => FitSafely(request));
            }
            if (_running != null && _running.IsCompleted)
                Collect(now);
        }

        public void Press(CalibrationKey key) => Session.Press(key, _now());

        /// <summary>
        /// After the window has closed: waits for a fit still running (at most <paramref name="wait"/>), writes the last dots.
        /// Returns the fit that finished meanwhile, or null.
        /// </summary>
        public CalibrationFitOutcome Finish(TimeSpan wait)
        {
            WriteDots();
            if (_running == null)
                return null;
            _log("Waiting for the calibration fit to finish...");
            try { _running.Wait(wait); }
            catch (Exception) { }
            if (!_running.IsCompleted)
            {
                _log("The fit did not finish in time; it was left out.");
                return null;
            }
            CalibrationFitOutcome outcome = _running.Result;
            _running = null;
            Session.FitFinished(outcome, _now());
            return outcome;
        }

        private void Collect(double now)
        {
            CalibrationFitOutcome outcome = _running.Result; // FitSafely never throws
            _running = null;
            if (outcome.Error != null)
                _log(outcome.Error);
            else
                _log("Calibration: " + outcome.Headline + (outcome.SavedTo != null ? ", saved to " + outcome.SavedTo : "") + (outcome.SaveError != null ? ", " + outcome.SaveError : ""));
            Session.FitFinished(outcome, now);
        }

        private CalibrationFitOutcome FitSafely(IReadOnlyList<PointingSample> samples)
        {
            try
            {
                return _fit(samples) ?? new CalibrationFitOutcome { Error = "The calibration could not be computed.", SampleCount = samples.Count };
            }
            catch (Exception ex)
            {
                return new CalibrationFitOutcome { Error = "The calibration could not be computed: " + ex.Message, SampleCount = samples.Count };
            }
        }

        private void WriteDots()
        {
            List<DotRecord> dots = Session.TakeFinishedDots();
            if (dots.Count == 0 || _files == null || _dotsFailed)
                return;
            try
            {
                _files.AppendDots(dots, Session.Options.Person);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                _dotsFailed = true;
                FileProblem = "the dots file could not be written: " + ex.Message;
                _log("calibrate-pointing: " + FileProblem);
            }
        }
    }
}
