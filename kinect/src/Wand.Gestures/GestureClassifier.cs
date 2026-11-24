using System;
using System.Collections.Generic;
using System.Linq;

namespace Wand.Gestures
{
    /// <summary>Result of classifying one path.</summary>
    public sealed class Classification
    {
        public Classification(string gesture, float confidence, string runnerUp, float runnerUpConfidence, bool accepted,
            IReadOnlyDictionary<string, float> scores, float distance = float.NaN, float trimmedStart = 0f, float trimmedEnd = 0f,
            float notASpellConfidence = 0f)
        {
            Gesture = gesture ?? "";
            TrimmedStart = trimmedStart;
            TrimmedEnd = trimmedEnd;
            Distance = distance;
            Confidence = confidence;
            RunnerUp = runnerUp ?? "";
            RunnerUpConfidence = runnerUpConfidence;
            Accepted = accepted;
            Scores = scores;
            NotASpellConfidence = notASpellConfidence;
        }

        /// <summary>
        /// Best matching gesture ("" if there are no templates or the path is degenerate). Never
        /// <see cref="GestureTemplates.NotASpell"/>: those templates only veto (see <see cref="NotASpellConfidence"/>).
        /// </summary>
        public string Gesture { get; }

        /// <summary>0..1.</summary>
        public float Confidence { get; }

        /// <summary>Match distance of the best template (0 = identical; see RecognizerOptions.DistanceScale).</summary>
        public float Distance { get; }

        /// <summary>Best *different* gesture ("" if none).</summary>
        public string RunnerUp { get; }

        public float RunnerUpConfidence { get; }

        public float Margin => Confidence - RunnerUpConfidence;

        /// <summary>
        /// True if Confidence >= MinConfidence and Margin >= MinMargin, and (only with "none" templates)
        /// Confidence - NotASpellConfidence >= RejectMargin; with "none" templates the gesture's own minimum
        /// (RecognizerOptions.GestureMinConfidence) replaces MinConfidence.
        /// </summary>
        public bool Accepted { get; }

        /// <summary>Best confidence per gesture, plus "none" if there are negative templates.</summary>
        public IReadOnlyDictionary<string, float> Scores { get; }

        /// <summary>
        /// How well the path matched the best negative template (<see cref="GestureTemplates.NotASpell"/>: an
        /// arm raise, a lowering, a return stroke, ...), with the same scale as <see cref="Confidence"/>.
        /// 0 if there are no negative templates.
        /// </summary>
        public float NotASpellConfidence { get; }

        /// <summary>
        /// Fraction of the path length left out at the start / end for this result (a lead-in or
        /// follow-through, see <see cref="RecognizerOptions.MaxTrim"/>); 0 = the whole path was matched.
        /// </summary>
        public float TrimmedStart { get; }
        public float TrimmedEnd { get; }

        /// <summary>The same result, accepted (for a rule that overrides the decision, e.g. RecognizerOptions.SwipeFromRest).</summary>
        internal Classification AsAccepted() =>
            new Classification(Gesture, Confidence, RunnerUp, RunnerUpConfidence, true, Scores, Distance, TrimmedStart, TrimmedEnd,
                NotASpellConfidence);

        public override string ToString() =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} {1:F3} (next {2} {3:F3}{4}){5}{6}",
                Gesture, Confidence, RunnerUp, RunnerUpConfidence,
                NotASpellConfidence > 0 ? string.Format(System.Globalization.CultureInfo.InvariantCulture, ", none {0:F3}", NotASpellConfidence) : "",
                Accepted ? "" : " rejected",
                TrimmedStart > 0 || TrimmedEnd > 0 ? string.Format(System.Globalization.CultureInfo.InvariantCulture, " trimmed {0:F2}/{1:F2}", TrimmedStart, TrimmedEnd) : "");
    }

    /// <summary>
    /// Template matcher for gesture paths (in the spirit of the "$1 recognizer", in 3D):
    /// both the path and every template are resampled to N evenly spaced points, centered and scaled
    /// so the largest bounding-box side is 1. Distance = mean distance between corresponding points
    /// + DirectionWeight * mean difference of the travel directions at those points (the direction term
    /// keeps a straight line from matching a zigzag drawn along it). Orientation is NOT normalized
    /// because direction is what separates a thrust (+z) from a swipe up (+y); instead each template is
    /// also tried mirrored, slightly tilted (and spun about z for circles, turned a little more about y
    /// for thrusts). A movement that does not match as a whole is also tried without a lead-in and/or
    /// follow-through (<see cref="RecognizerOptions.MaxTrim"/>).
    /// <para>
    /// Negative templates (named <see cref="GestureTemplates.NotASpell"/>, "none"): examples of movements that
    /// are NOT spells, such as raising the arm into position. They are matched like the others, but they
    /// can only veto: a spell is accepted only if it matches clearly better than the best "none" template
    /// (<see cref="RecognizerOptions.RejectMargin"/>). Without "none" templates nothing changes.
    /// </para>
    /// Not thread-safe: use one classifier per thread (sharing between recognizers on one thread is fine).
    /// </summary>
    public sealed class GestureClassifier
    {
        private struct Variant
        {
            public string Gesture;
            public int Template;   // index into GestureTemplates.All
            public Vec3[] Points;
            public Vec3[] Directions;
            public bool Tilted;    // one of the TiltToleranceDegrees copies
        }

        /// <summary>Elastic matching is only done for this many best (strictly matched) variants of each template.</summary>
        private const int ShortlistPerTemplate = 2;

        private readonly GestureTemplates _templates;
        private readonly RecognizerOptions _options;
        private List<Variant> _variants;
        private int _builtVersion = -1;

        public GestureClassifier(GestureTemplates templates, RecognizerOptions options = null)
        {
            _templates = templates ?? throw new ArgumentNullException(nameof(templates));
            _options = options ?? new RecognizerOptions();
        }

        public GestureTemplates Templates => _templates;
        public RecognizerOptions Options => _options;

        /// <summary>Classifies a raw path of tip positions (meters), e.g. <see cref="GestureSegment.Points"/>.</summary>
        public Classification Classify(IReadOnlyList<Vec3> path)
        {
            EnsureVariants();
            if (path == null || path.Count < 2 || _variants.Count == 0)
                return new Classification("", 0f, "", 0f, false, new Dictionary<string, float>());

            List<Vec3> prepared = PathMath.Prepare(path);
            if (PathMath.LargestExtent(prepared) < 1e-3f)
                return new Classification("", 0f, "", 0f, false, new Dictionary<string, float>()); // the wand did not move

            Classification whole = ClassifyPart(prepared, 0f, 0f);
            if (whole.Accepted || !(_options.MaxTrim > 0) || !(_options.TrimStep > 0))
                return whole;

            // Not accepted as a whole: maybe the arm was raised into position before the gesture or lowered
            // after it without a pause. Try the path without its first and/or last part. To save time, every
            // cut is first matched against the untilted variants only (a quick estimate), and only the two
            // most promising cuts get the full matching.
            float length = PathMath.PathLength(prepared);
            int steps = (int)Math.Floor(_options.MaxTrim / _options.TrimStep + 1e-4);
            var cuts = new List<(List<Vec3> part, float cutStart, float cutEnd, float estimate)>();
            for (int a = 0; a <= steps; a++)
            {
                for (int b = 0; b <= steps; b++)
                {
                    if (a == 0 && b == 0)
                        continue;
                    float cutStart = a * _options.TrimStep, cutEnd = b * _options.TrimStep;
                    List<Vec3> part = PathMath.SubPath(prepared, cutStart * length, (1f - cutEnd) * length);
                    if (PathMath.LargestExtent(part) >= 1e-3f)
                        cuts.Add((part, cutStart, cutEnd, ClassifyPart(part, cutStart, cutEnd, untiltedOnly: true).Confidence));
                }
            }

            Classification best = whole;
            foreach (var cut in cuts.OrderByDescending(c => c.estimate).Take(2))
            {
                Classification c = ClassifyPart(cut.part, cut.cutStart, cut.cutEnd);
                if ((c.Accepted && !best.Accepted) || (c.Accepted == best.Accepted && c.Confidence > best.Confidence))
                    best = c;
            }
            return best;
        }

        /// <summary>
        /// Matches a prepared path against every template variant (trimmed paths pay TrimPenalty), or, as a
        /// quick estimate, only strictly against the variants that are not tilted.
        /// </summary>
        private Classification ClassifyPart(List<Vec3> prepared, float trimmedStart, float trimmedEnd, bool untiltedOnly = false)
        {
            Vec3[] candidate = PathMath.Normalize(prepared, PointCount);
            Vec3[] directions = PathMath.Directions(candidate);
            float weight = _options.DirectionWeight;

            // 1) Strict point-by-point distance to every variant (cheap); remember the best few of each template.
            int templateCount = _templates.Count;
            var shortlist = new int[templateCount, ShortlistPerTemplate];
            var shortlistDistance = new float[templateCount, ShortlistPerTemplate];
            for (int t = 0; t < templateCount; t++)
            {
                for (int k = 0; k < ShortlistPerTemplate; k++)
                {
                    shortlist[t, k] = -1;
                    shortlistDistance[t, k] = float.PositiveInfinity;
                }
            }
            for (int i = 0; i < _variants.Count; i++)
            {
                Variant v = _variants[i];
                if (untiltedOnly && v.Tilted)
                    continue;
                float worstKept = shortlistDistance[v.Template, ShortlistPerTemplate - 1];
                float d = PathMath.MatchDistance(candidate, directions, v.Points, v.Directions, weight, 0, worstKept);
                for (int k = 0; k < ShortlistPerTemplate; k++)
                {
                    if (d >= shortlistDistance[v.Template, k])
                        continue;
                    for (int m = ShortlistPerTemplate - 1; m > k; m--) // shift worse entries down
                    {
                        shortlist[v.Template, m] = shortlist[v.Template, m - 1];
                        shortlistDistance[v.Template, m] = shortlistDistance[v.Template, m - 1];
                    }
                    shortlist[v.Template, k] = i;
                    shortlistDistance[v.Template, k] = d;
                    break;
                }
            }

            // 2) Elastic distance (corners may slip a little) for the shortlisted variants; best per gesture.
            var bestDistance = new Dictionary<string, float>();
            for (int t = 0; t < templateCount; t++)
            {
                for (int k = 0; k < ShortlistPerTemplate; k++)
                {
                    if (shortlist[t, k] < 0)
                        continue;
                    Variant v = _variants[shortlist[t, k]];
                    float d = _options.WarpBand > 0 && !untiltedOnly // the quick estimate skips the elastic matching too
                        ? PathMath.MatchDistance(candidate, directions, v.Points, v.Directions, weight, _options.WarpBand)
                        : shortlistDistance[t, k];
                    if (!bestDistance.TryGetValue(v.Gesture, out float current) || d < current)
                        bestDistance[v.Gesture] = d;
                }
            }

            float penalty = _options.TrimPenalty * (trimmedStart + trimmedEnd);
            var scores = new Dictionary<string, float>();
            foreach (var pair in bestDistance)
                scores[pair.Key] = Math.Max(0f, ToConfidence(pair.Key, pair.Value) - penalty);

            // The spells compete with each other; the "none" templates (if any) can only veto the winner.
            bool hasNegatives = scores.TryGetValue(GestureTemplates.NotASpell, out float notASpell);
            var ranked = scores.Where(p => p.Key != GestureTemplates.NotASpell).OrderByDescending(p => p.Value).ToList();
            if (ranked.Count == 0)
                return new Classification("", 0f, "", 0f, false, scores, notASpellConfidence: notASpell); // only "none" templates
            string best = ranked[0].Key;
            float bestConfidence = ranked[0].Value;
            string runnerUp = ranked.Count > 1 ? ranked[1].Key : "";
            float runnerUpConfidence = ranked.Count > 1 ? ranked[1].Value : 0f;
            // A gesture's own, lower minimum only counts when "none" templates can veto (RecognizerOptions.GestureMinConfidence).
            float minConfidence = hasNegatives ? _options.MinConfidenceFor(best) : _options.MinConfidence;
            bool accepted = bestConfidence >= minConfidence
                            && bestConfidence - runnerUpConfidence >= _options.MinMargin
                            && (!hasNegatives || bestConfidence - notASpell >= _options.RejectMargin);
            return new Classification(best, bestConfidence, runnerUp, runnerUpConfidence, accepted, scores, bestDistance[best],
                trimmedStart, trimmedEnd, notASpell);
        }

        private int PointCount => Math.Max(4, _options.ResampleCount);

        private float ToConfidence(string gesture, float distance)
        {
            float tolerance = 1f;
            if (_options.Tolerance != null && _options.Tolerance.TryGetValue(gesture, out float t) && t > 0)
                tolerance = t;
            float c = 1f - distance / Math.Max(1e-6f, _options.DistanceScale * tolerance);
            return c < 0f ? 0f : c > 1f ? 1f : c;
        }

        /// <summary>
        /// (Re)builds the normalized template variants when the templates changed: every template, its
        /// mirror, spun copies for spin-invariant gestures, turned copies for gestures with an extra yaw
        /// tolerance, and each of those slightly tilted about the x/y/z axes so a gesture drawn at a small
        /// angle still meets a well-aligned template.
        /// </summary>
        private void EnsureVariants()
        {
            if (_variants != null && _builtVersion == _templates.Version)
                return;

            var variants = new List<Variant>();
            int n = PointCount;
            var spinGestures = new HashSet<string>(_options.SpinInvariantGestures ?? new string[0]);
            double tilt = Math.Max(0, _options.TiltToleranceDegrees);
            double[] tilts = tilt > 0 ? new[] { -tilt, 0, tilt } : new[] { 0.0 };

            for (int templateIndex = 0; templateIndex < _templates.Count; templateIndex++)
            {
                GestureTemplate template = _templates.All[templateIndex];
                var shapes = new List<IReadOnlyList<Vec3>> { template.Points };
                if (_options.MirrorInvariant)
                    shapes.Add(PathMath.MirrorX(template.Points));

                bool spin = spinGestures.Contains(template.Gesture) && _options.SpinStepDegrees > 0;
                var spins = new List<double>();
                for (double angle = 0; angle < 360 - 1e-6; angle += spin ? _options.SpinStepDegrees : 360)
                    spins.Add(angle);

                double extraYaw = 0;
                if (_options.ExtraYawDegrees != null)
                    _options.ExtraYawDegrees.TryGetValue(template.Gesture, out extraYaw);
                double[] yaws = extraYaw > 0 ? new[] { -extraYaw, 0, extraYaw } : new[] { 0.0 };

                foreach (IReadOnlyList<Vec3> shape in shapes)
                {
                    Vec3 center = PathMath.Centroid(shape);
                    Vec3[] centered = shape.Select(p => p - center).ToArray();
                    foreach (double spinAngle in spins)
                    foreach (double yaw in yaws)
                    foreach (double tiltX in tilts)
                    foreach (double tiltY in tilts)
                    foreach (double tiltZ in spin ? new[] { 0.0 } : tilts) // spinning already covers z
                    {
                        Vec3[] rotated = PathMath.Rotate(centered, tiltX, yaw + tiltY, spinAngle + tiltZ);
                        Vec3[] points = PathMath.Normalize(rotated, n);
                        variants.Add(new Variant
                        {
                            Gesture = template.Gesture, Template = templateIndex, Points = points, Directions = PathMath.Directions(points),
                            Tilted = tiltX != 0 || tiltY != 0 || tiltZ != 0,
                        });
                    }
                }
            }
            _variants = variants;
            _builtVersion = _templates.Version;
        }
    }
}
