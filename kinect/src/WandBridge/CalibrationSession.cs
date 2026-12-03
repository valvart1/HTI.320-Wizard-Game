using System;
using System.Collections.Generic;
using System.Linq;
using Wand;
using Wand.Core.Pointing;

namespace WandBridge
{
    /// <summary>One Kinect frame as calibrate-pointing sees it (made on the sensor thread, read on the window's thread).</summary>
    internal sealed class CalibrationFrame
    {
        /// <summary>Bridge time when the frame arrived, seconds (drives the dots).</summary>
        public double Now;

        /// <summary>The frame's own time: the recording's clock (AimInput.Time, the files' t columns).</summary>
        public double SensorTime;

        /// <summary>The player's body is in this frame (<see cref="Input"/> is only meaningful then).</summary>
        public bool HasBody;

        /// <summary>The infrared detector saw the tape for the player's wand hand.</summary>
        public bool TapeFound;

        /// <summary>The player's frame for the pointing maths.</summary>
        public AimInput Input;

        /// <summary>How far the player stands from the Kinect (SpineBase z, m); 0 without a body.</summary>
        public float Distance;
    }

    /// <summary>Where calibrate-pointing is.</summary>
    internal enum CalibrationPhase
    {
        /// <summary>The text before a round ("stand about 2 m from the TV ... ENTER to start") with the live status.</summary>
        Intro,

        /// <summary>A few seconds after ENTER to get to the spot; the first dot is already shown.</summary>
        Countdown,

        /// <summary>A dot appeared: time to point at it (a shrinking ring).</summary>
        Move,

        /// <summary>Holding the wand on the dot (it fills); these frames become the samples.</summary>
        Hold,

        /// <summary>The player is not seen: the round waits and repeats the current dot when they are back.</summary>
        Paused,

        /// <summary>The round is over and the calibration is being computed.</summary>
        Fitting,

        /// <summary>The fit's table and the saved file; ENTER = another round, T = test, ESC = finish.</summary>
        Results,

        /// <summary>A cursor where the wand points and a target to hold it on.</summary>
        Test,

        /// <summary>Finished: the window closes.</summary>
        Done,
    }

    internal enum CalibrationKey
    {
        Enter,
        Test,
        Escape,
    }

    /// <summary>A dot on the TV: viewport (u, v), (0,0) bottom-left, as the player sees it.</summary>
    internal struct CalibrationDot
    {
        public int Id;
        public float U, V;

        /// <summary>This attempt repeats one whose hold had too little tape.</summary>
        public bool Repeat;

        public CalibrationDot(int id, float u, float v, bool repeat = false) { Id = id; U = u; V = v; Repeat = repeat; }
    }

    /// <summary>One dot attempt that was held to the end (a row of the dots file).</summary>
    internal sealed class DotRecord
    {
        public int Dot;
        public float U, V;
        public int Round;
        public float DistanceHint;
        public bool Repeat;

        /// <summary>The hold, on the recording's clock (s); the samples are its frames after the first SkipSeconds.</summary>
        public double TStart, TEnd;

        /// <summary>Share of the sample window's frames in which the tape was seen (frames without the player count as not).</summary>
        public float TapeShare;

        /// <summary>Frames in the sample window, and those with the player's body (= the samples).</summary>
        public int Frames, Samples;
    }

    /// <summary>A round's instruction and the distance (m) that goes into the samples as distance_hint (0 = any).</summary>
    internal struct CalibrationRoundPlan
    {
        public float DistanceHint;
        public string Where;

        public CalibrationRoundPlan(float distanceHint, string where) { DistanceHint = distanceHint; Where = where; }
    }

    /// <summary>What the fit after a round gave (made by the runner, shown by the window).</summary>
    internal sealed class CalibrationFitOutcome
    {
        /// <summary>The chosen calibration; null when the fit failed.</summary>
        public PointingCalibration Calibration;

        /// <summary>The big line, e.g. the calibration's Describe().</summary>
        public string Headline = "";

        /// <summary>The per-model table, line by line (monospace).</summary>
        public List<string> Table = new List<string>();

        /// <summary>The chosen model's typical error on the TV (cm), when known.</summary>
        public double? ErrorCm;

        /// <summary>
        /// How good the calibration is for the automatic mode (cm, lower is better): the chosen model's score, the mean of
        /// its leave-one-dot-out and leave-one-round-out medians (with one round: leave-one-dot-out alone). The
        /// leave-one-round-out part says how well it holds when the grip changes.
        /// </summary>
        public double? QualityCm;

        /// <summary>--auto: the round this fit left out because it made the calibration worse (0 = none).</summary>
        public int DroppedRound;

        /// <summary>Why the fit failed (null when it worked).</summary>
        public string Error;

        /// <summary>Where the calibration was saved, or null; SaveError says why not.</summary>
        public string SavedTo;
        public string SaveError;

        /// <summary>
        /// The fit worked but was too poor to replace the calibration in use (CalibrationFitting.MaxSaveCm): why, in the
        /// player's words; null otherwise. Calibration is still set (for the table and the logs), SavedTo is null.
        /// </summary>
        public string Refused;

        /// <summary>Samples the fit used (all rounds so far).</summary>
        public int SampleCount;
    }

    internal sealed class CalibrationOptions
    {
        public string Person = "p01";
        public bool LeftHanded { get; set; }

        /// <summary>T after a round = test mode (--no-test: off).</summary>
        public bool TestMode = true;

        /// <summary>
        /// --auto: no keys needed. A round starts by itself once the player has been seen for <see cref="AutoStartSeconds"/>
        /// (and the instructions were up for <see cref="AutoIntroSeconds"/>, the first round's for
        /// <see cref="AutoFirstIntroSeconds"/>); after a round the results stay up for <see cref="AutoResultSeconds"/>,
        /// then the next round (with another grip, <see cref="CalibrationSession.AutoPlans"/>) or, once the calibration is
        /// good enough (<see cref="AutoGoodCm"/> after at least <see cref="AutoMinRounds"/> rounds) or after
        /// <see cref="AutoMaxRounds"/> rounds, the end (the last results stay up <see cref="AutoLastResultSeconds"/>).
        /// ENTER / ESC still work. Good enough is 16 cm (30 Nov): a calibration at the height people play (an elbow-tape
        /// fit, 15.6 cm) felt accurate in the game, whose targets and aim margin are generous; 8 cm was only ever reached
        /// by aiming along the wand at eye level, which made the game want the wand that high.
        /// </summary>
        public bool Auto;
        public int AutoMinRounds = 3;
        public int AutoMaxRounds = 4;
        public double AutoGoodCm = 16.0;
        public double AutoStartSeconds = 2.0;
        public double AutoIntroSeconds = 5.0;
        public double AutoFirstIntroSeconds = 8.0;    // the first round's intro has more to read (and the Keeper's first line)
        public double AutoResultSeconds = 6.0;
        public double AutoLastResultSeconds = 3.0;    // the end follows at once (it says "attuned" itself)

        /// <summary>
        /// --auto (1 Dec user study): a round does not start by itself while the player stands further than this from the
        /// Kinect (m) with the tape unseen (the game says "come closer"), for at most <see cref="AutoFarWaitSeconds"/> past the
        /// usual start. A player at 3.1 m had the tape unseen in a whole round; everyone whose tape was seen stood 2.1-2.3 m away.
        /// </summary>
        public double AutoFarMeters = 2.6;
        public double AutoFarWaitSeconds = 20.0;

        public double CountdownSeconds = 4.0;
        public double MoveSeconds = 1.2;
        public double HoldSeconds = 2.0;

        /// <summary>
        /// The attunement and --auto (30 Nov, from the 29 Nov data): 9 dots a round (the 3 x 3 grid: the inner four added
        /// nothing), a <see cref="QuickHoldSeconds"/> hold (a longer one added nothing), and the hold starts once the wand
        /// rests (the tape's ray from the Kinect, i.e. its pixel, within <see cref="RestDegrees"/> for
        /// <see cref="RestSeconds"/>: no skeleton noise in it), at the earliest
        /// <see cref="MoveMinSeconds"/> and at the latest <see cref="MoveMaxSeconds"/> after the dot appeared; with the tape
        /// unseen, after <see cref="MoveSeconds"/> as before. The players reached a dot 1.4 s after it appeared (median,
        /// 2.2 s 90th), so the fixed 1.2 s move started most holds before they were there.
        /// </summary>
        public bool Quick;
        public double QuickHoldSeconds = 1.2;
        public double MoveMinSeconds = 0.4;
        public double MoveMaxSeconds = 2.5;
        public double RestSeconds = 0.3;
        public double RestDegrees = 0.15;

        /// <summary>The first part of the hold that is not used (the wand still settling), seconds.</summary>
        public double SkipSeconds = 0.3;

        /// <summary>A dot whose sample window saw the tape less often than this is repeated once at the end of the round.</summary>
        public float MinTapeShare = 0.3f;

        /// <summary>No player for this long during a round: pause, the dot is repeated when they are back.</summary>
        public double LostSeconds = 1.0;

        /// <summary>After a pause, the player must be seen this long before the dot starts again.</summary>
        public double BackSeconds = 0.5;

        /// <summary>Test mode: the cursor must stay this long on the target (s), within this radius (in screen heights).</summary>
        public double TestDwellSeconds = 1.0;
        public float TestTargetRadius = 0.09f;

        /// <summary>The TV's width / height (for distances in the test mode).</summary>
        public float Aspect = 16f / 9f;

        public int Seed = 1;
    }

    /// <summary>
    /// calibrate-pointing's logic, without the window, the Kinect or files (so it is tested): which dot is shown when,
    /// which frames become samples, repeats, pauses, the round's end (a fit request), the results and the test mode.
    /// Driven by the caller on ONE thread: <see cref="OnFrame"/> for every frame in arrival order, <see cref="Tick"/> often,
    /// <see cref="Press"/> for the keys, <see cref="FitFinished"/> when the requested fit is done. Times are bridge seconds.
    /// <para>
    /// A round: 13 dots (3 x 3 at 0.1 / 0.5 / 0.9 and 4 at 0.3 / 0.7, the centre first; Quick: the 9 of the 3 x 3 grid and
    /// the hold starts once the wand rests, see <see cref="CalibrationOptions.Quick"/>), each MoveSeconds to get there
    /// and HoldSeconds to hold; the hold's frames after SkipSeconds that have the player's body become samples. A dot
    /// whose sample window had the tape less than MinTapeShare of the time is repeated once at the end of the round.
    /// No player for LostSeconds pauses the round (the dot's samples so far are dropped) until they are back.
    /// </para>
    /// </summary>
    internal sealed class CalibrationSession
    {
        /// <summary>
        /// The 13 dots by id = their index in Wand.Core.Pointing.PointingDots.Standard (the samples' dot column): 0 = the
        /// centre, 1-8 = the 3 x 3 ring from the top left clockwise, 9-12 = the inner four at 0.3 / 0.7.
        /// </summary>
        public static readonly CalibrationDot[] Dots =
            PointingDots.Standard.Select((uv, i) => new CalibrationDot(i, uv[0], uv[1])).ToArray();

        /// <summary>
        /// The order the dots are shown in (ids): the centre first, then jumps that change direction every time, so the
        /// wand never just creeps along a row. Every round shows all 13.
        /// </summary>
        public static readonly int[] Order = { 0, 1, 10, 5, 12, 3, 11, 7, 9, 2, 4, 6, 8 };

        /// <summary><see cref="CalibrationOptions.Quick"/>: the 3 x 3 grid, the centre first, every jump a new direction.</summary>
        public static readonly int[] QuickOrder = { 0, 1, 6, 3, 8, 5, 2, 7, 4 };

        /// <summary>The dots of a round without repeats (13, or 9 when quick).</summary>
        public int DotsPerRound => (_options.Quick ? QuickOrder : Order).Length;

        /// <summary>Where to stand, round by round (the last one repeats).</summary>
        public static readonly CalibrationRoundPlan[] Plans =
        {
            new CalibrationRoundPlan(2.0f, "Stand about 2 m from the TV, in front of its middle."),
            new CalibrationRoundPlan(1.5f, "Now stand about 1.5 m from the TV."),
            new CalibrationRoundPlan(3.0f, "Now stand about 3 m from the TV."),
            new CalibrationRoundPlan(2.0f, "Now stand about 2 m from the TV, one big step to the LEFT."),
            new CalibrationRoundPlan(2.0f, "Now stand about 2 m from the TV, one big step to the RIGHT."),
            new CalibrationRoundPlan(0f, "Stand anywhere 1.5 - 3 m from the TV."),
        };

        private const int RecentFrames = 60; // the live tape share: about 2 s
        private const int SteadyFrames = 15; // the steady tape flag: about 0.5 s

        private readonly CalibrationOptions _options;
        private readonly Random _random;
        private readonly List<CalibrationDot> _queue = new List<CalibrationDot>();
        private readonly List<PointingSample> _samples = new List<PointingSample>();
        private readonly List<PointingSample> _attempt = new List<PointingSample>();
        private readonly List<DotRecord> _dots = new List<DotRecord>();
        private readonly List<DotRecord> _newDots = new List<DotRecord>();
        private readonly Queue<bool> _recentTape = new Queue<bool>();
        private int _recentTapeCount;
        private readonly Queue<bool> _steadyTape = new Queue<bool>();
        private int _steadyTapeCount;
        private int _attemptFrames, _attemptTape;
        private double _now = double.NegativeInfinity;
        private double _lastFrameAt = double.NegativeInfinity;
        private double _lastBodyAt = double.NegativeInfinity;
        private double _bodySince = double.NaN;         // start of the current run of frames with the body
        private double _clockOffset;                    // SensorTime - Now of the latest frame
        private List<PointingSample> _fitRequest;
        private PointingEstimator _testPointer;
        private CalibrationPhase _testReturn;
        private readonly HashSet<int> _droppedRounds = new HashSet<int>();
        private readonly List<RestFrame> _rest = new List<RestFrame>();   // Quick: the move's latest frames with the body

        private struct RestFrame
        {
            public double T;
            public bool Tape;
            public Vec3 Dir;   // the tape's ray from the Kinect, unit (when Tape)
        }

        /// <summary>--auto: the rounds left out because they made the calibration worse.</summary>
        public IReadOnlyCollection<int> DroppedRounds => _droppedRounds;
        private double _onTargetSince = double.NaN;

        public CalibrationSession(CalibrationOptions options)
        {
            _options = options ?? new CalibrationOptions();
            _random = new Random(_options.Seed);
        }

        public CalibrationOptions Options => _options;

        /// <summary>
        /// The session starts at <paramref name="now"/> (bridge time): the first Intro counts from here (otherwise from 0,
        /// which is only right for a session made when the bridge starts, as calibrate-pointing's).
        /// </summary>
        public void Begin(double now)
        {
            if (Phase == CalibrationPhase.Intro && Round == 0)
                PhaseStart = now;
        }

        public CalibrationPhase Phase { get; private set; } = CalibrationPhase.Intro;

        /// <summary>When the current phase started (bridge time).</summary>
        public double PhaseStart { get; private set; }

        /// <summary>The round under way or just finished (1, 2, ...); 0 before the first.</summary>
        public int Round { get; private set; }

        /// <summary>The plan of the round under way, or in the Intro of the next one.</summary>
        public CalibrationRoundPlan Plan => PlanOf(Phase == CalibrationPhase.Intro ? Round + 1 : Round);

        /// <summary>The plan of the next round (for the Results screen).</summary>
        public CalibrationRoundPlan NextPlan => PlanOf(Round + 1);

        /// <summary>The plan of round <paramref name="round"/> (1, 2, ...); the last plan repeats.</summary>
        public static CalibrationRoundPlan PlanFor(int round) => Plans[Math.Min(Math.Max(round - 1, 0), Plans.Length - 1)];

        /// <summary>
        /// --auto and the game's attunement: what to do, round by round (the last one repeats). The way you play, the arm
        /// stretched out, then a big step to either side (<see cref="CalibrationOptions.AutoMinRounds"/> 3). 30 Nov: at
        /// the height people play, a round one step aside made the pointer hold far better where the player stands
        /// (18 cm instead of 30 on a held-out round), and the old "wand near the chest, aim with the wrist" round added
        /// nothing (it only helped an aim along the wand at eye level) and confused players.
        /// </summary>
        public static readonly CalibrationRoundPlan[] AutoPlans =
        {
            new CalibrationRoundPlan(2.0f, "Stand about 2 m from the TV and hold the wand the way you do when you play (no need to raise it to your eye)."),
            new CalibrationRoundPlan(2.0f, "Now stretch your arm out and point like with a finger."),
            new CalibrationRoundPlan(2.0f, "Now one big step to the LEFT, and hold the wand the way you play."),
            new CalibrationRoundPlan(2.0f, "Now one big step to the RIGHT, and hold the wand the way you play."),
        };

        private CalibrationRoundPlan PlanOf(int round)
        {
            CalibrationRoundPlan[] plans = _options.Auto ? AutoPlans : Plans;
            return plans[Math.Min(Math.Max(round - 1, 0), plans.Length - 1)];
        }

        /// <summary>--auto: the calibration so far is good enough (or the rounds are used up): the session ends after the results.</summary>
        public bool AutoFinished
        {
            get
            {
                if (!_options.Auto || LastFit == null) return false;
                if (Round >= _options.AutoMaxRounds) return true;
                double? q = LastFit.QualityCm;
                return Calibration != null && LastFit.Refused == null && Round - _droppedRounds.Count >= _options.AutoMinRounds && q.HasValue && q.Value <= _options.AutoGoodCm;
            }
        }

        /// <summary>--auto: seconds until the automatic step (the round's start in Intro, the next step in Results); 0 otherwise.</summary>
        public int AutoSecondsLeft(double now)
        {
            if (!_options.Auto) return 0;
            if (Phase == CalibrationPhase.Results)
                return Math.Max(0, (int)Math.Ceiling(ResultSeconds - (now - PhaseStart)));
            if (Phase == CalibrationPhase.Intro && PlayerSeen && !double.IsNaN(_bodySince))
            {
                double ready = Math.Max(PhaseStart + IntroSeconds, _bodySince + _options.AutoStartSeconds);
                return Math.Max(0, (int)Math.Ceiling(ready - now));
            }
            return 0;
        }

        /// <summary>--auto: how long this Intro stays up at least (the first round's is longer).</summary>
        public double IntroSeconds => Round == 0 ? _options.AutoFirstIntroSeconds : _options.AutoIntroSeconds;

        /// <summary>--auto: how long these Results stay up (the last ones shorter: the end says it again).</summary>
        public double ResultSeconds => AutoFinished ? _options.AutoLastResultSeconds : _options.AutoResultSeconds;

        /// <summary>The dots of the round under way, repeats included; <see cref="QueueIndex"/> is the current one.</summary>
        public IReadOnlyList<CalibrationDot> Queue => _queue;
        public int QueueIndex { get; private set; }

        /// <summary>The dot shown now (Countdown, Move, Hold, Paused).</summary>
        public CalibrationDot CurrentDot => QueueIndex < _queue.Count ? _queue[QueueIndex] : Dots[0];

        /// <summary>The dots before the current one in the round that are done (for "dot 4 of 13").</summary>
        public int DotsDone => QueueIndex;

        /// <summary>All samples of the session so far (rounds that were finished, and dots of the round under way).</summary>
        public IReadOnlyList<PointingSample> Samples => _samples;

        /// <summary>All dot attempts held to the end.</summary>
        public IReadOnlyList<DotRecord> DotRecords => _dots;

        /// <summary>True while the player's body was in a frame within the last half second.</summary>
        public bool PlayerSeen => _now - _lastBodyAt <= 0.5;

        /// <summary>True when no frame at all came from the Kinect for a second (it stalls now and then).</summary>
        public bool NoFrames => _now - _lastFrameAt > 1.0;

        /// <summary>How far the player stands from the Kinect (m), from the latest frame with the body.</summary>
        public float PlayerDistance { get; private set; }

        /// <summary>The player is seen, further than <see cref="CalibrationOptions.AutoFarMeters"/> away, and the tape is not.</summary>
        public bool TooFarForTape => PlayerSeen && PlayerDistance > _options.AutoFarMeters && !TapeSteady;

        /// <summary>Share of the last ~60 frames with the player in which the tape was seen (0..1).</summary>
        public float RecentTapeShare => _recentTape.Count == 0 ? 0f : (float)_recentTapeCount / _recentTape.Count;

        /// <summary>The tape was seen in the latest frame with the player.</summary>
        public bool TapeNow { get; private set; }

        /// <summary>
        /// The tape as it should be shown: seen in at least half of the last ~0.5 s of frames with the player (15), and once
        /// on, off again only when seen in fewer than a third of them (a few frames without the tape, as the Kinect has them
        /// all the time, do not flip it; a real loss shows after about 0.35 s). False before any such frame.
        /// </summary>
        public bool TapeSteady { get; private set; }

        /// <summary>The hold so far: share of its frames with the tape (0..1; 0 before the first).</summary>
        public float AttemptTapeShare => _attemptFrames == 0 ? 0f : (float)_attemptTape / _attemptFrames;

        /// <summary>The latest fit (after a round), or null before the first one ended.</summary>
        public CalibrationFitOutcome LastFit { get; private set; }

        /// <summary>The calibration saved last in this session (the test mode uses it), or null.</summary>
        public PointingCalibration Calibration { get; private set; }

        /// <summary>A calibration was saved at least once in this session.</summary>
        public bool Saved { get; private set; }

        public bool CanTest => _options.TestMode && !_options.Auto && Calibration != null;

        // Test mode.
        public PointingOutput TestOutput { get; private set; }
        public float TargetU { get; private set; } = 0.5f;
        public float TargetV { get; private set; } = 0.5f;
        public int Hits { get; private set; }

        /// <summary>Test mode: 0..1 of the dwell on the target so far.</summary>
        public float TargetProgress => double.IsNaN(_onTargetSince) ? 0f : (float)Math.Min(1.0, (_now - _onTargetSince) / _options.TestDwellSeconds);

        /// <summary>0..1 of the current phase's time (Countdown, Move, Hold); 0 for the others.</summary>
        public float Progress(double now)
        {
            double length = PhaseLength(Phase);
            return length <= 0 ? 0f : (float)Math.Max(0, Math.Min(1, (now - PhaseStart) / length));
        }

        /// <summary>Seconds left in the countdown (rounded up).</summary>
        public int CountdownLeft(double now) =>
            Phase != CalibrationPhase.Countdown ? 0 : Math.Max(1, (int)Math.Ceiling(_options.CountdownSeconds - (now - PhaseStart)));

        /// <summary>
        /// The fit to start now (all samples so far), handed out once at the end of every round; null otherwise. The caller
        /// runs it (off this thread if it likes) and calls <see cref="FitFinished"/>.
        /// </summary>
        public IReadOnlyList<PointingSample> TakeFitRequest()
        {
            List<PointingSample> request = _fitRequest;
            _fitRequest = null;
            return request;
        }

        /// <summary>The dot attempts finished since the previous call (for the dots file).</summary>
        public List<DotRecord> TakeFinishedDots()
        {
            var result = new List<DotRecord>(_newDots);
            _newDots.Clear();
            return result;
        }

        /// <summary>A frame, in arrival order (Now never decreases from one call to the next).</summary>
        public void OnFrame(CalibrationFrame frame)
        {
            if (frame == null)
                return;
            Advance(frame.Now);
            _lastFrameAt = frame.Now;
            _clockOffset = frame.SensorTime - frame.Now;
            if (frame.HasBody)
            {
                if (double.IsNaN(_bodySince) || frame.Now - _lastBodyAt > 0.3)
                    _bodySince = frame.Now;
                _lastBodyAt = frame.Now;
                PlayerDistance = frame.Distance;
                TapeNow = frame.TapeFound;
                _recentTape.Enqueue(frame.TapeFound);
                if (frame.TapeFound)
                    _recentTapeCount++;
                while (_recentTape.Count > RecentFrames)
                {
                    if (_recentTape.Dequeue())
                        _recentTapeCount--;
                }
                _steadyTape.Enqueue(frame.TapeFound);
                if (frame.TapeFound)
                    _steadyTapeCount++;
                while (_steadyTape.Count > SteadyFrames)
                {
                    if (_steadyTape.Dequeue())
                        _steadyTapeCount--;
                }
                if (!TapeSteady && 2 * _steadyTapeCount >= _steadyTape.Count)
                    TapeSteady = true;
                else if (TapeSteady && 3 * _steadyTapeCount < _steadyTape.Count)
                    TapeSteady = false;
            }
            else
            {
                _bodySince = double.NaN;
            }

            switch (Phase)
            {
                case CalibrationPhase.Move:
                    if (_options.Quick && AtRest(frame))
                        StartHold(frame.Now);
                    break;
                case CalibrationPhase.Hold:
                    if (frame.Now - PhaseStart >= _options.SkipSeconds)
                    {
                        _attemptFrames++;
                        if (frame.HasBody && frame.TapeFound)
                            _attemptTape++;
                        if (frame.HasBody)
                        {
                            CalibrationDot dot = CurrentDot;
                            _attempt.Add(new PointingSample
                            {
                                Person = _options.Person, Round = Round, DistanceHint = Plan.DistanceHint, Dot = dot.Id,
                                U = dot.U, V = dot.V, Input = frame.Input,
                            });
                        }
                    }
                    break;
                case CalibrationPhase.Test:
                    if (_testPointer != null)
                    {
                        TestOutput = frame.HasBody ? _testPointer.Update(frame.Input) : _testPointer.NoBody(frame.SensorTime);
                        UpdateTarget(frame.Now);
                    }
                    break;
            }
        }

        /// <summary>Call often (also without frames): moves the dots on and notices a lost player.</summary>
        public void Tick(double now) => Advance(now);

        public void Press(CalibrationKey key, double now)
        {
            Advance(now);
            switch (Phase)
            {
                case CalibrationPhase.Intro:
                    if (key == CalibrationKey.Enter)
                        StartRound(now);
                    else if (key == CalibrationKey.Test && CanTest)
                        StartTest(now);
                    else if (key == CalibrationKey.Escape)
                        Finish(now);
                    break;
                case CalibrationPhase.Countdown:
                    if (key == CalibrationKey.Enter)
                        StartDot(now); // no need to wait
                    else if (key == CalibrationKey.Escape)
                        Finish(now);
                    break;
                case CalibrationPhase.Results:
                    if (key == CalibrationKey.Enter && _options.Auto && AutoFinished)
                        Finish(now);   // --auto: ENTER skips the wait; after the last results that is the end
                    else if (key == CalibrationKey.Enter)
                        Enter(CalibrationPhase.Intro, now);
                    else if (key == CalibrationKey.Test && CanTest)
                        StartTest(now);
                    else if (key == CalibrationKey.Escape)
                        Finish(now);
                    break;
                case CalibrationPhase.Test:
                    if (key == CalibrationKey.Escape || key == CalibrationKey.Enter || key == CalibrationKey.Test)
                    {
                        _testPointer = null;
                        Enter(_testReturn, now);
                    }
                    break;
                case CalibrationPhase.Done:
                    break;
                default:
                    // Move, Hold, Paused, Fitting: only ESC (the round's samples so far are kept in the files, not fitted).
                    if (key == CalibrationKey.Escape)
                        Finish(now);
                    break;
            }
        }

        /// <summary>The fit requested at the end of a round is done (also when it failed: outcome.Calibration null).</summary>
        public void FitFinished(CalibrationFitOutcome outcome, double now)
        {
            if (outcome == null)
                return;
            LastFit = outcome;
            if (outcome.DroppedRound > 0)
                _droppedRounds.Add(outcome.DroppedRound);
            if (outcome.Calibration != null && outcome.SavedTo != null)
            {
                Calibration = outcome.Calibration;
                Saved = true;
            }
            if (Phase == CalibrationPhase.Fitting)
                Enter(CalibrationPhase.Results, now);
        }

        /// <summary>The window was closed some other way (Alt+F4, Ctrl+C in the console, an error).</summary>
        public void Finish(double now)
        {
            if (Phase == CalibrationPhase.Done)
                return;
            _attempt.Clear();
            Enter(CalibrationPhase.Done, now);
        }

        private double PhaseLength(CalibrationPhase phase)
        {
            switch (phase)
            {
                case CalibrationPhase.Countdown: return _options.CountdownSeconds;
                case CalibrationPhase.Move: return _options.Quick ? _options.MoveMaxSeconds : _options.MoveSeconds;
                case CalibrationPhase.Hold: return _options.Quick ? _options.QuickHoldSeconds : _options.HoldSeconds;
                default: return 0;
            }
        }

        /// <summary>The timed steps up to <paramref name="now"/> (several when the caller fell behind).</summary>
        private void Advance(double now)
        {
            if (!(now >= _now))
                return; // never backwards (a frame that arrived just before the last tick)
            _now = now;
            for (int guard = 0; guard < 100; guard++)
            {
                double end = PhaseStart + PhaseLength(Phase);
                bool lost = now - _lastBodyAt > _options.LostSeconds;
                switch (Phase)
                {
                    case CalibrationPhase.Countdown:
                        if (now < end)
                            return;
                        if (lost)
                            Pause(end);
                        else
                            StartDot(end);
                        continue;
                    case CalibrationPhase.Move:
                    case CalibrationPhase.Hold:
                        if (lost)
                        {
                            Pause(now);
                            return;
                        }
                        if (now < end)
                            return;
                        if (Phase == CalibrationPhase.Move)
                            StartHold(end);
                        else
                            FinishDot(end);
                        continue;
                    case CalibrationPhase.Paused:
                        // Back: seen for BackSeconds without a gap, the latest frame only just now.
                        if (!double.IsNaN(_bodySince) && _lastBodyAt - _bodySince >= _options.BackSeconds && now - _lastBodyAt <= 0.25)
                            StartDot(now);
                        return;
                    case CalibrationPhase.Test:
                        UpdateTarget(now);
                        return;
                    case CalibrationPhase.Intro:
                        // --auto: start once the instructions were up long enough and the player has stood there a moment.
                        if (_options.Auto && now - PhaseStart >= IntroSeconds && !double.IsNaN(_bodySince)
                            && _lastBodyAt - _bodySince >= _options.AutoStartSeconds && now - _lastBodyAt <= 0.25
                            && !(TooFarForTape && now - PhaseStart < IntroSeconds + _options.AutoFarWaitSeconds))
                        {
                            StartRound(now);
                            continue;
                        }
                        return;
                    case CalibrationPhase.Results:
                        // --auto: after the results, the next round or the end.
                        if (_options.Auto && now - PhaseStart >= ResultSeconds)
                        {
                            if (AutoFinished)
                                Finish(now);
                            else
                                Enter(CalibrationPhase.Intro, now);
                            continue;
                        }
                        return;
                    default:
                        return;
                }
            }
        }

        private void Enter(CalibrationPhase phase, double now)
        {
            Phase = phase;
            PhaseStart = now;
        }

        private void StartRound(double now)
        {
            Round++;
            _queue.Clear();
            foreach (int id in _options.Quick ? QuickOrder : Order)
                _queue.Add(Dots[id]);
            QueueIndex = 0;
            Enter(CalibrationPhase.Countdown, now);
        }

        private void StartDot(double now)
        {
            _attempt.Clear();
            _attemptFrames = 0;
            _attemptTape = 0;
            _rest.Clear();
            Enter(CalibrationPhase.Move, now);
        }

        private void StartHold(double now)
        {
            _attempt.Clear();
            _attemptFrames = 0;
            _attemptTape = 0;
            _rest.Clear();
            Enter(CalibrationPhase.Hold, now);
        }

        private void Pause(double now)
        {
            _attempt.Clear();      // this dot starts again when the player is back
            _attemptFrames = 0;
            _attemptTape = 0;
            _rest.Clear();
            Enter(CalibrationPhase.Paused, now);
        }

        /// <summary>
        /// Quick, during a move: true when the hold should start with this frame. The wand rests: over the last RestSeconds
        /// (a full window) the tape was seen in at least 70 % of the frames with the body, and every ray of the tape (from the
        /// Kinect through its pixel) is within RestDegrees of their mean; not before MoveMinSeconds. On the 29 Nov moves:
        /// the hold started 1.3 s after the dot appeared (median; 1.65 s 90th), its aim 1.3 cm from the settled one. With the tape unseen in the whole window, after
        /// MoveSeconds as without Quick (it is pointed at the Kinect, or hidden: waiting would not help).
        /// </summary>
        private bool AtRest(CalibrationFrame frame)
        {
            double now = frame.Now;
            if (frame.HasBody)
            {
                var r = new RestFrame { T = now };
                if (frame.TapeFound)
                {
                    Vec3 d = frame.Input.TapeRay;
                    float length = d.Length;
                    if (length > 0.5f && !float.IsNaN(length) && !float.IsInfinity(length))
                    {
                        r.Tape = true;
                        r.Dir = d / length;
                    }
                }
                _rest.Add(r);
            }
            _rest.RemoveAll(x => x.T < now - _options.RestSeconds);
            double moving = now - PhaseStart;
            if (_rest.Count < 3 || now - _rest[0].T < 0.8 * _options.RestSeconds)
                return false;   // not a full window yet
            int tape = 0;
            Vec3 sum = Vec3.Zero;
            foreach (RestFrame x in _rest)
            {
                if (!x.Tape) continue;
                tape++;
                sum += x.Dir;
            }
            if (tape == 0)
                return moving >= _options.MoveSeconds;
            if (moving < _options.MoveMinSeconds || tape < 0.7 * _rest.Count)
                return false;
            Vec3 mean = sum.Normalized;
            double cosMax = Math.Cos(_options.RestDegrees * Math.PI / 180.0);
            foreach (RestFrame x in _rest)
            {
                if (x.Tape && Vec3.Dot(x.Dir, mean) < cosMax)
                    return false;
            }
            return true;
        }

        private void FinishDot(double end)
        {
            CalibrationDot dot = CurrentDot;
            var record = new DotRecord
            {
                Dot = dot.Id, U = dot.U, V = dot.V, Round = Round, DistanceHint = Plan.DistanceHint, Repeat = dot.Repeat,
                TStart = PhaseStart + _clockOffset, TEnd = end + _clockOffset,
                TapeShare = AttemptTapeShare, Frames = _attemptFrames, Samples = _attempt.Count,
            };
            _dots.Add(record);
            _newDots.Add(record);
            _samples.AddRange(_attempt);
            _attempt.Clear();
            if (record.TapeShare < _options.MinTapeShare && !dot.Repeat)
                _queue.Add(new CalibrationDot(dot.Id, dot.U, dot.V, repeat: true));

            QueueIndex++;
            if (QueueIndex < _queue.Count)
            {
                StartDot(end);
                return;
            }
            _fitRequest = new List<PointingSample>(_samples);
            Enter(CalibrationPhase.Fitting, end);
        }

        private void StartTest(double now)
        {
            _testReturn = Phase;
            _testPointer = new PointingEstimator(Calibration);
            TestOutput = default(PointingOutput);
            Hits = 0;
            NewTarget();
            Enter(CalibrationPhase.Test, now);
        }

        private void UpdateTarget(double now)
        {
            if (Phase != CalibrationPhase.Test)
                return;
            PointingOutput p = TestOutput;
            bool on = p.Tracked && PointingAim.IsFinite(p.U) && PointingAim.IsFinite(p.V) && Distance(p.U, p.V, TargetU, TargetV) <= _options.TestTargetRadius;
            if (!on)
            {
                _onTargetSince = double.NaN;
                return;
            }
            if (double.IsNaN(_onTargetSince))
                _onTargetSince = now;
            if (now - _onTargetSince >= _options.TestDwellSeconds)
            {
                Hits++;
                NewTarget();
            }
        }

        private void NewTarget()
        {
            _onTargetSince = double.NaN;
            float u = TargetU, v = TargetV;
            for (int i = 0; i < 50; i++)
            {
                u = (float)(0.12 + 0.76 * _random.NextDouble());
                v = (float)(0.15 + 0.70 * _random.NextDouble());
                if (Distance(u, v, TargetU, TargetV) >= 0.3f)
                    break;
            }
            TargetU = u;
            TargetV = v;
        }

        /// <summary>Distance between two viewport points in screen heights (u is stretched by the aspect).</summary>
        public float Distance(float u1, float v1, float u2, float v2)
        {
            float dx = (u1 - u2) * _options.Aspect, dy = v1 - v2;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
