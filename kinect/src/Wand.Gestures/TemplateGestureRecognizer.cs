using System.Collections.Generic;
using Wand.Gestures.Ml;

namespace Wand.Gestures
{
    /// <summary>
    /// The spell recognizer: <see cref="Segmenter"/> finds the movements, <see cref="GestureClassifier"/>
    /// names them. Every CastStarted is followed by exactly one Recognized or Failed.
    /// <para>
    /// Quiet casts: some movements are not announced with CastStarted when they start. Only if such a movement
    /// turns out to be a spell are CastStarted and Recognized sent, together; otherwise it produces no events
    /// at all, so the arm moving between spells does not flash cast_start / cast_fail. A movement is quiet if it
    /// </para>
    /// <list type="bullet">
    /// <item>starts in the rest pose, with the arm hanging (<see cref="RecognizerOptions.RestPoseMaxY"/>): raising
    /// the arm into position is getting ready, not a spell, while a spell the arm is raised straight into is still
    /// recognized;</item>
    /// <item>starts soon after the previous cast ended (<see cref="RecognizerOptions.FollowThroughTime"/>), such as
    /// bringing the arm back right after a spell;</item>
    /// <item>goes back the way the previous cast went (<see cref="RecognizerOptions.ReturnTime"/>), such as the
    /// wand pulled back after a thrust that was held for a moment.</item>
    /// </list>
    /// <para>
    /// A movement that is no spell is also classified joined with the movements right before it
    /// (<see cref="RecognizerOptions.JoinGap"/>): a zigzag drawn with a stop at each corner arrives in pieces.
    /// </para>
    /// </summary>
    public sealed class TemplateGestureRecognizer : IGestureRecognizer
    {
        /// <summary><see cref="QuietReason"/>: the movement started with the arm hanging (getting ready).</summary>
        public const string QuietRestPose = "rest_pose";

        /// <summary><see cref="QuietReason"/>: the movement started soon after the previous cast.</summary>
        public const string QuietFollowThrough = "follow_through";

        /// <summary><see cref="QuietReason"/>: the movement goes back the way the previous cast went.</summary>
        public const string QuietReturn = "return";

        // The return rule (RecognizerOptions.ReturnTime). The previous cast must have gone somewhere (a circle
        // ends where it began: there is no way back); the new movement must start where the cast ended (the
        // wand was held there) and head back within 60 degrees of the direction to where the cast started.
        // In the real recordings the ways back started 0-0.12 m from where the cast ended.
        private const float ReturnMinCastLength = 0.25f;    // meters from the start to the end of the cast
        private const float ReturnMaxStartDistance = 0.25f; // meters from where the cast ended
        private const float ReturnMinCosine = 0.5f;         // cos 60 degrees

        // RecognizerOptions.SwipeFromRestMinSpeed: the speed is measured over this long, like the Segmenter's.
        private const double SpeedWindow = 0.1;

        private static readonly GestureEvent[] NoEvents = new GestureEvent[0];

        private readonly Segmenter _segmenter;
        private readonly GestureClassifier _classifier;
        private readonly List<GestureEvent> _events = new List<GestureEvent>();
        private bool _abortPending;   // Reset() interrupted a cast: its Failed goes out with the next Update
        private double _abortDuration;
        private double _lastTime;
        private Vec3 _latestPosition; // the newest tracked wand position
        private bool _quiet;          // the current cast is not announced (see the class summary)
        private bool _fromRest;       // the current cast started in the rest pose (arm hanging): getting ready
        private string _quietReason = "";

        // When the last movement that counts as a cast ended, for the follow-through rule.
        private double _lastCastEnd = double.NegativeInfinity;

        // The last cast that a return could go back from (a spell, a cast_fail or getting ready; not a return).
        private bool _lastCastHasPath;                         // false if none, or if it failed before it was classified
        private double _lastPathEnd = double.NegativeInfinity; // when its movement ended
        private Vec3 _lastCastFrom, _lastCastTo;               // where its movement started and ended

        // Recent movements that were no spell, each starting at most JoinGap after the previous one ended (newest last).
        private readonly List<GestureSegment> _pieces = new List<GestureSegment>();

        /// <summary>Built-in templates and default options.</summary>
        public TemplateGestureRecognizer() : this(GestureTemplates.CreateDefault(), null) { }

        public TemplateGestureRecognizer(GestureTemplates templates, RecognizerOptions options = null)
            : this(new GestureClassifier(templates ?? GestureTemplates.CreateDefault(), options ?? new RecognizerOptions()))
        {
        }

        /// <summary>Shares an existing classifier (its template cache takes a moment to build), e.g. one per player.</summary>
        public TemplateGestureRecognizer(GestureClassifier classifier)
        {
            _classifier = classifier ?? throw new System.ArgumentNullException(nameof(classifier));
            _segmenter = new Segmenter(classifier.Options.Segmenter);
        }

        public GestureTemplates Templates => _classifier.Templates;
        public RecognizerOptions Options => _classifier.Options;
        public GestureClassifier Classifier => _classifier;
        public Segmenter Segmenter => _segmenter;

        /// <summary>
        /// Names the movements instead of the templates when set, e.g. the trained model
        /// <see cref="Ml.MlStrokeClassifier"/>. null (the default) = the template <see cref="Classifier"/>.
        /// Everything else (quiet casts, the rest pose, joins, <see cref="RecognizerOptions.MinSize"/>) works the same.
        /// </summary>
        public IStrokeClassifier StrokeClassifier { get; set; }

        /// <summary>True between CastStarted and its Recognized/Failed.</summary>
        public bool IsCasting => (_segmenter.IsCasting && !_quiet) || _abortPending;

        /// <summary>
        /// Why the most recently started movement was quiet: <see cref="QuietRestPose"/>, <see cref="QuietFollowThrough"/>,
        /// <see cref="QuietReturn"/>, or "" if it was announced (for logs and datasets).
        /// </summary>
        public string QuietReason => _quietReason;

        /// <summary>
        /// The most recent classified movement and its classification (for logs and tuning). When a join won, this
        /// is the joined movement, and <see cref="LastSegmentPieces"/> says how many movements it was made of.
        /// </summary>
        public GestureSegment LastSegment { get; private set; }
        public Classification LastClassification { get; private set; }
        public int LastSegmentPieces { get; private set; }

        public IReadOnlyList<GestureEvent> Update(WandPose pose)
        {
            _events.Clear();
            if (double.IsNaN(pose.Time) || double.IsInfinity(pose.Time))
                return NoEvents;

            if (_abortPending)
            {
                _abortPending = false;
                _events.Add(Failed(pose.Time, "lost_tracking", _abortDuration));
            }
            if (pose.Time < _lastTime)
                ForgetPreviousCasts(); // time went backwards (e.g. a replay restarted)
            _lastTime = pose.Time;
            if (pose.Tracked && pose.Position.IsFinite)
                _latestPosition = pose.Position;

            foreach (SegmentEvent e in _segmenter.Update(pose))
                Handle(e);
            return _events.Count == 0 ? NoEvents : _events.ToArray();
        }

        /// <summary>
        /// End of the pose stream (e.g. a replay finished): completes or fails an open cast so it is not
        /// left hanging. Not part of IGestureRecognizer; live use never needs it.
        /// </summary>
        public IReadOnlyList<GestureEvent> Flush()
        {
            _events.Clear();
            if (_abortPending)
            {
                _abortPending = false;
                _events.Add(Failed(_lastTime, "lost_tracking", _abortDuration));
            }
            foreach (SegmentEvent e in _segmenter.Flush())
                Handle(e);
            return _events.Count == 0 ? NoEvents : _events.ToArray();
        }

        /// <summary>
        /// Forgets the stream. Reset() cannot return events, so if a cast was in progress its Failed
        /// ("lost_tracking") is returned by the next Update() to keep CastStarted/result pairs intact.
        /// </summary>
        public void Reset()
        {
            if (_segmenter.IsCasting && !_quiet) // a quiet cast was never announced: nothing is owed
            {
                _abortPending = true;
                _abortDuration = _lastTime - _segmenter.CastStartTime;
            }
            _segmenter.Reset();
            _quiet = false;
            _fromRest = false;
            _quietReason = "";
            ForgetPreviousCasts();
        }

        private void ForgetPreviousCasts()
        {
            _lastCastEnd = double.NegativeInfinity;
            _lastPathEnd = double.NegativeInfinity;
            _lastCastHasPath = false;
            _pieces.Clear();
        }

        /// <summary>Turns one segmenter event into gesture events (none for a quiet cast that is no spell).</summary>
        private void Handle(SegmentEvent e)
        {
            if (e.Kind == SegmentEventKind.Started)
            {
                double start = _segmenter.CastStartTime; // where the movement began (NaN if it already ended)
                _fromRest = StartsInRestPose(e.StartPosition);
                _quietReason = WhyQuiet(double.IsNaN(start) ? e.Time : start, e.StartPosition);
                _quiet = _quietReason.Length > 0;
                if (!_quiet)
                    _events.Add(new GestureEvent { Kind = GestureEventKind.CastStarted, Time = e.Time });
                return;
            }

            bool quiet = _quiet, fromRest = _fromRest, returning = _quietReason == QuietReturn;
            _quiet = false;
            _fromRest = false;
            GestureSegment movement = null;
            GestureEvent result;
            if (e.Kind == SegmentEventKind.Completed && e.ClosedLoop)
            {
                result = LoopCircle(e, out movement);
            }
            else if (e.Kind == SegmentEventKind.Completed)
            {
                result = Classify(e, fromRest, !quiet, out movement);
            }
            else
            {
                result = Failed(e.Time, e.Reason, e.Duration); // too_long, lost_tracking: never classified
                _pieces.Clear();
            }

            double end = e.Segment != null ? e.Segment.EndTime : e.Time;
            if (quiet && result.Kind != GestureEventKind.Recognized)
            {
                // A quiet movement that is no spell: nothing to tell. Getting ready counts as a cast, so lowering the
                // arm right after it stays quiet too. A return keeps the follow-through time going, as it did when it
                // was still announced, but there is no going back from it. A follow-through is no cast.
                if (fromRest)
                    RememberCast(end, movement);
                else if (returning)
                    _lastCastEnd = end;
                return;
            }
            RememberCast(end, movement);
            if (quiet)
                _events.Add(new GestureEvent { Kind = GestureEventKind.CastStarted, Time = e.Time });
            _events.Add(result);
        }

        /// <summary>Why a movement starting at <paramref name="start"/> from <paramref name="from"/> is quiet, or "".</summary>
        private string WhyQuiet(double start, Vec3 from)
        {
            if (StartsInRestPose(from))
                return QuietRestPose;
            double sinceCast = start - _lastCastEnd, sincePath = start - _lastPathEnd;
            if (sinceCast >= 0 && sinceCast < Options.FollowThroughTime)
                return QuietFollowThrough;
            if (sincePath >= 0 && sincePath < Options.ReturnTime && HeadsBack(from))
                return QuietReturn;
            return "";
        }

        /// <summary>
        /// Does the movement that just started at <paramref name="from"/> go back the way the last cast went: start
        /// where the cast ended and head toward where it started? Judged when the movement is confirmed (about
        /// 0.15-0.3 m into it), from where it began to where the wand is now.
        /// </summary>
        private bool HeadsBack(Vec3 from)
        {
            if (!_lastCastHasPath)
                return false;
            Vec3 back = _lastCastFrom - _lastCastTo, heading = _latestPosition - from;
            return back.Length >= ReturnMinCastLength
                   && Vec3.Distance(from, _lastCastTo) <= ReturnMaxStartDistance
                   && heading.Length > 1e-3f
                   && Vec3.Dot(heading, back) >= ReturnMinCosine * heading.Length * back.Length;
        }

        /// <summary>The cast that just ended, for the follow-through and return rules (movement null: not classified).</summary>
        private void RememberCast(double end, GestureSegment movement)
        {
            _lastCastEnd = end;
            _lastPathEnd = end;
            _lastCastHasPath = movement != null;
            if (movement != null)
            {
                _lastCastFrom = movement.Points[0];
                _lastCastTo = movement.Points[movement.Points.Count - 1];
            }
        }

        /// <summary>
        /// Classifies a finished movement: on its own, and if that is no spell, also joined with 1, 2, ... of the
        /// pieces right before it (RecognizerOptions.JoinGap); the most confident spell wins. Returns Recognized,
        /// or Failed (unrecognized / too_short, for the movement on its own). <paramref name="movement"/> is what
        /// was cast (the joined movement if a join won), else the movement itself.
        /// </summary>
        private GestureEvent Classify(SegmentEvent e, bool fromRest, bool announced, out GestureSegment movement)
        {
            GestureSegment segment = e.Segment;
            if (_pieces.Count > 0 && segment.StartTime - _pieces[_pieces.Count - 1].EndTime > Options.JoinGap)
                _pieces.Clear(); // too long a pause: a new gesture

            Classification alone = ClassifyAlone(segment, fromRest, announced), best = alone;
            movement = segment;
            int pieces = 1;
            bool spell = IsSpell(alone, segment);
            if (!spell && Options.JoinGap > 0)
            {
                for (int first = _pieces.Count - 1; first >= 0; first--)
                {
                    List<GestureSegment> parts = _pieces.GetRange(first, _pieces.Count - first);
                    parts.Add(segment);
                    GestureSegment joined = GestureSegment.Join(parts, Options.Segmenter.InterpolationStep, Options.Segmenter.MaxFrameGap);
                    if (joined.Duration > Options.Segmenter.MaxDuration)
                        break; // joining more pieces would only make it longer
                    Classification c = ClassifyMovement(joined);
                    if (IsSpell(c, joined) && (!spell || c.Confidence > best.Confidence))
                    {
                        best = c;
                        movement = joined;
                        pieces = parts.Count;
                        spell = true;
                    }
                }
            }

            if (spell)
            {
                _pieces.Clear();
            }
            else
            {
                _pieces.Add(segment);
                while (segment.EndTime - _pieces[0].StartTime > Options.Segmenter.MaxDuration)
                    _pieces.RemoveAt(0);
            }

            LastSegment = movement;
            LastClassification = best;
            LastSegmentPieces = pieces;
            if (spell)
            {
                return new GestureEvent
                {
                    Kind = GestureEventKind.Recognized,
                    Time = e.Time,
                    Gesture = best.Gesture,
                    Spell = SpellBook.SpellFor(best.Gesture),
                    Confidence = best.Confidence,
                    Duration = (float)movement.Duration,
                };
            }

            // No spell. Accepted but too small: the right shape, but not meant as that spell (e.g. re-aiming the
            // wand). No best guess with templates present: the path had no real extent.
            bool tooShort = alone.Accepted || (alone.Gesture.Length == 0 && Templates.Count > 0);
            GestureEvent failed = Failed(e.Time, tooShort ? "too_short" : "unrecognized", e.Duration);
            failed.Gesture = alone.Gesture;
            failed.Confidence = alone.Confidence;
            return failed;
        }

        /// <summary>
        /// The segmenter ended the movement because its path closed a loop (SegmenterOptions.ClosedLoop): that is the
        /// circle, whatever the templates would make of the laps and the arm raise around it.
        /// </summary>
        private GestureEvent LoopCircle(SegmentEvent e, out GestureSegment movement)
        {
            movement = e.Segment;
            _pieces.Clear();
            var c = new Classification(SpellBook.Circle, LoopConfidence, "", 0f, true, new Dictionary<string, float> { [SpellBook.Circle] = LoopConfidence });
            LastSegment = movement;
            LastClassification = c;
            LastSegmentPieces = 1;
            return new GestureEvent
            {
                Kind = GestureEventKind.Recognized,
                Time = e.Time,
                Gesture = SpellBook.Circle,
                Spell = SpellBook.SpellFor(SpellBook.Circle),
                Confidence = LoopConfidence,
                Duration = (float)movement.Duration,
            };
        }

        /// <summary>The confidence a circle cast by the closed-loop rule reports.</summary>
        private const float LoopConfidence = 0.75f;

        private Classification ClassifyMovement(GestureSegment segment) =>
            StrokeClassifier != null ? StrokeClassifier.Classify(segment) : _classifier.Classify(segment.Points);

        /// <summary>
        /// The movement on its own. With <see cref="RecognizerOptions.SwipeFromRest"/>, a decisive swipe up from the
        /// hanging arm is a swipe up even though the "none" templates (recorded arm raises, which have the same
        /// shape) veto it, provided the templates find it a good enough swipe up otherwise and the veto model (if
        /// any) does not object. The trained model alone (--classifier ml) has no templates and is not overridden.
        /// </summary>
        private Classification ClassifyAlone(GestureSegment segment, bool fromRest, bool announced)
        {
            Classification c = ClassifyMovement(segment);
            if (!c.Accepted && announced && OverrulesThrustVeto(c))
                return c.AsAccepted();
            if (c.Accepted || !fromRest || !Options.SwipeFromRest || c.Gesture != SpellBook.SwipeUp || !IsDecisiveSwipeUp(segment))
                return c;
            var combined = StrokeClassifier as TemplatesWithVeto;
            if (StrokeClassifier != null && combined == null)
                return c;
            // MinConfidence, not the swipe up's lower RecognizerOptions.GestureMinConfidence: every recorded swipe from the
            // hanging arm reached 0.71 or more, and this is the exception closest to an arm raise.
            bool templatesWouldAccept = c.NotASpellConfidence > 0 && c.Confidence >= Options.MinConfidence && c.Margin >= Options.MinMargin;
            return templatesWouldAccept && (combined == null || !combined.Vetoes(segment)) ? c.AsAccepted() : c;
        }

        /// <summary>
        /// <see cref="RecognizerOptions.AnnouncedThrustVetoLimit"/>: the templates accepted a thrust (the veto score is only
        /// there when they did) and only the veto model objected, and not firmly.
        /// </summary>
        private bool OverrulesThrustVeto(Classification c) =>
            Options.AnnouncedThrustVetoLimit > 0 && c.Gesture == SpellBook.Thrust && c.Scores != null
            && c.Scores.TryGetValue(TemplatesWithVeto.VetoScore, out float none) && none < Options.AnnouncedThrustVetoLimit;

        /// <summary>
        /// <see cref="RecognizerOptions.SwipeFromRest"/>: does the movement end clearly above the head, much higher than
        /// it started, after moving fast at some point?
        /// </summary>
        private bool IsDecisiveSwipeUp(GestureSegment segment)
        {
            IReadOnlyList<Vec3> points = segment.Points;
            Vec3 start = points[0], end = points[points.Count - 1];
            return end.Y >= Options.SwipeFromRestMinEndY
                   && end.Y - start.Y >= Options.SwipeFromRestMinRise
                   && PeakSpeed(segment) >= Options.SwipeFromRestMinSpeed;
        }

        /// <summary>The highest tip speed in the movement, m/s, each measured over at least <see cref="SpeedWindow"/>.</summary>
        private static double PeakSpeed(GestureSegment segment)
        {
            double peak = 0;
            int j = 0;
            for (int i = 0; i < segment.Points.Count; i++)
            {
                while (j < segment.Points.Count && segment.Times[j] - segment.Times[i] < SpeedWindow - 1e-6)
                    j++;
                if (j == segment.Points.Count)
                    break;
                double speed = Vec3.Distance(segment.Points[i], segment.Points[j]) / (segment.Times[j] - segment.Times[i]);
                if (speed > peak)
                    peak = speed;
            }
            return peak;
        }

        /// <summary>Is it a spell: accepted, and not smaller than RecognizerOptions.MinSize for that gesture?</summary>
        private bool IsSpell(Classification c, GestureSegment segment) => c.Accepted && !IsTooSmall(c.Gesture, segment);

        /// <summary>Did the movement start with the wand tip in the rest pose (RecognizerOptions.RestPoseMaxY)?</summary>
        private bool StartsInRestPose(Vec3 start) => start.IsFinite && start.Y < Options.RestPoseMaxY;

        /// <summary>Is the movement smaller than RecognizerOptions.MinSize for this gesture?</summary>
        private bool IsTooSmall(string gesture, GestureSegment segment)
        {
            if (Options.MinSize == null || !Options.MinSize.TryGetValue(gesture, out float minSize) || !(minSize > 0))
                return false;
            // Measured on the cleaned-up path (as the classifier sees it), so jitter does not add size.
            return PathMath.Extent(PathMath.Prepare(segment.Points)).Length < minSize;
        }

        private static GestureEvent Failed(double time, string reason, double duration) => new GestureEvent
        {
            Kind = GestureEventKind.Failed,
            Time = time,
            Reason = reason,
            Duration = (float)(duration > 0 ? duration : 0),
        };
    }
}
