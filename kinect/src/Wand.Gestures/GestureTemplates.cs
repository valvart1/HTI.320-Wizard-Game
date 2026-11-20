using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Wand.Gestures
{
    /// <summary>One example path of a gesture, in meters (game space), centered on its centroid.</summary>
    public sealed class GestureTemplate
    {
        public GestureTemplate(string gesture, IReadOnlyList<Vec3> points)
        {
            if (string.IsNullOrWhiteSpace(gesture) || gesture.Any(char.IsWhiteSpace))
                throw new ArgumentException("gesture name must be a non-empty word without spaces", nameof(gesture));
            if (points == null || points.Count < 2)
                throw new ArgumentException("a template needs at least 2 points", nameof(points));
            Gesture = gesture;
            Points = points.ToArray();
        }

        public string Gesture { get; }
        public IReadOnlyList<Vec3> Points { get; }
    }

    /// <summary>
    /// The gesture examples the recognizer matches against: built-in defaults generated in code, plus
    /// any added from recordings ("train"). Saved as a small human-readable text file.
    /// </summary>
    public sealed class GestureTemplates
    {
        /// <summary>Templates are stored with this many points (evenly spaced along the path).</summary>
        public const int PointsPerTemplate = 32;

        private readonly List<GestureTemplate> _templates = new List<GestureTemplate>();

        public IReadOnlyList<GestureTemplate> All => _templates;
        public int Count => _templates.Count;

        /// <summary>Increases on every change, so a classifier knows when to rebuild its cache.</summary>
        public int Version { get; private set; }

        /// <summary>
        /// Name of the negative templates: examples of movements that are NOT spells (raising the arm into
        /// position, lowering it, a thrust pulled back, ...). They never become a gesture; a movement that
        /// matches one about as well as a spell is rejected (<see cref="RecognizerOptions.RejectMargin"/>).
        /// </summary>
        public const string NotASpell = "none";

        /// <summary>Distinct gesture names, in the order they were first added (not <see cref="NotASpell"/>).</summary>
        public IReadOnlyList<string> Gestures => _templates.Select(t => t.Gesture).Where(g => g != NotASpell).Distinct().ToList();

        /// <summary>How many negative templates (<see cref="NotASpell"/>) there are.</summary>
        public int NotASpellCount => _templates.Count(t => t.Gesture == NotASpell);

        /// <summary>Adds a template exactly as given (no cleanup). Used by Load.</summary>
        public void Add(GestureTemplate template)
        {
            if (template == null) throw new ArgumentNullException(nameof(template));
            _templates.Add(template);
            Version++;
        }

        /// <summary>
        /// Adds a template from a raw path (e.g. tip positions of one recorded gesture). The path gets the
        /// same cleanup as live segments (jitter smoothing, end trimming), is resampled to
        /// <see cref="PointsPerTemplate"/> points and centered.
        /// </summary>
        public GestureTemplate AddTemplate(string gesture, IReadOnlyList<Vec3> path)
        {
            if (path == null || path.Count < 2)
                throw new ArgumentException("a template needs at least 2 points", nameof(path));
            Vec3[] points = PathMath.Resample(PathMath.Prepare(path), PointsPerTemplate);
            Vec3 center = PathMath.Centroid(points);
            for (int i = 0; i < points.Length; i++)
                points[i] = points[i] - center;
            var template = new GestureTemplate(gesture, points);
            Add(template);
            return template;
        }

        public GestureTemplate AddSegment(string gesture, GestureSegment segment) =>
            AddTemplate(gesture, segment.Points);

        /// <summary>
        /// Training (the bridge's "train" command) keeps a movement of a recording of a built-in gesture only
        /// if the built-in templates rate it closest to that gesture, with at least this confidence. See
        /// <see cref="SelectTrainingSegments"/>.
        /// </summary>
        public const float TrainMinConfidence = 0.4f;

        /// <summary>
        /// Training: segments a recording of one gesture (wand poses, e.g. from the WandEstimator replaying a
        /// labeled recording) and adds the movements that are that gesture as templates (see
        /// <see cref="SelectTrainingSegments"/>). Returns the segments that were added.
        /// </summary>
        public List<GestureSegment> AddFromRecording(string gesture, IEnumerable<WandPose> poses, RecognizerOptions options = null)
        {
            List<GestureSegment> segments = SelectTrainingSegments(gesture, poses, options, out _);
            foreach (GestureSegment segment in segments)
                AddSegment(gesture, segment);
            return segments;
        }

        /// <summary>
        /// Cuts a recording of one gesture into movements (the same <see cref="Segmenter"/> as live) and picks
        /// the ones that are the gesture. People raise the arm into position before each repetition and
        /// lower it afterwards, often quickly; those movements must not become templates. So for a gesture
        /// that has built-in templates, a movement is kept only if the built-in templates
        /// (<see cref="CreateDefault"/>) rate it closer to this gesture than to any other, with a confidence
        /// of at least <see cref="TrainMinConfidence"/>. The lead-in / follow-through trimming of the
        /// classifier applies, so a gesture still counts when the arm was raised or lowered without a pause.
        /// For a new gesture (no built-in templates) every complete movement is kept: record only
        /// repetitions of it, with the arm still before and after each one.
        /// </summary>
        /// <param name="skipped">The movements that were left out.</param>
        public static List<GestureSegment> SelectTrainingSegments(string gesture, IEnumerable<WandPose> poses,
            RecognizerOptions options, out List<GestureSegment> skipped)
        {
            options = options ?? new RecognizerOptions();
            List<GestureSegment> segments = Segmenter.SegmentAll(poses, options.Segmenter);
            skipped = new List<GestureSegment>();
            GestureTemplates builtIn = CreateDefault();
            if (!builtIn.Gestures.Contains(gesture))
                return segments;

            var classifier = new GestureClassifier(builtIn, options);
            var kept = new List<GestureSegment>();
            foreach (GestureSegment segment in segments)
            {
                Classification c = classifier.Classify(segment.Points);
                if (c.Gesture == gesture && c.Confidence >= TrainMinConfidence)
                    kept.Add(segment);
                else
                    skipped.Add(segment);
            }
            return kept;
        }

        /// <summary>Removes all templates of one gesture. Returns how many were removed.</summary>
        public int RemoveGesture(string gesture)
        {
            int removed = _templates.RemoveAll(t => t.Gesture == gesture);
            if (removed > 0)
                Version++;
            return removed;
        }

        public void Clear()
        {
            _templates.Clear();
            Version++;
        }

        // ---------------------------------------------------------------- defaults

        /// <summary>
        /// Built-in templates with realistic sizes (meters). Only one start angle and one direction per
        /// shape are needed: the classifier also tries the left/right mirror of every template and, for
        /// the circle, rotations about the z axis (see <see cref="RecognizerOptions"/>).
        /// </summary>
        public static GestureTemplates CreateDefault()
        {
            var t = new GestureTemplates();

            // thrust: a 35 cm stab straight at the screen.
            t.AddTemplate(SpellBook.Thrust, Line(Vec3.Zero, new Vec3(0f, 0f, 0.35f), Vec3.Zero));

            // ... and the same stab pulled back half way / most of the way without a pause (very common).
            foreach (float back in new[] { 0.17f, 0.26f })
            {
                List<Vec3> stabAndBack = Line(Vec3.Zero, new Vec3(0f, 0f, 0.35f), Vec3.Zero);
                stabAndBack.AddRange(Line(new Vec3(0f, 0f, 0.35f), new Vec3(0f, -0.01f, 0.35f - back), Vec3.Zero).Skip(1));
                t.AddTemplate(SpellBook.Thrust, stabAndBack);
            }

            // swipe_up: a 45 cm sweep upward. The tip swings around the shoulder, so the middle
            // bulges a few cm toward the screen.
            t.AddTemplate(SpellBook.SwipeUp, Line(new Vec3(0f, -0.22f, 0f), new Vec3(0f, 0.23f, 0f), new Vec3(0f, 0f, 0.03f)));

            // circle: 40 cm diameter in the x/y plane, counter-clockwise as the player sees it. People
            // tend to close the loop with a little overlap, so a 1.15-turn version is included.
            t.AddTemplate(SpellBook.Circle, Circle(0.2f, 1.0));
            t.AddTemplate(SpellBook.Circle, Circle(0.2f, 1.15));

            // zigzag: 50 cm tall, going down, with 3, 4 or 5 strokes, first stroke to the right. Narrow,
            // normal (30 cm) and wide versions, because how wide people make it varies a lot. (A 5-stroke
            // bolt matched the 3/4-stroke templates only about half the time.)
            foreach (float width in new[] { 0.22f, 0.3f, 0.38f })
            {
                t.AddTemplate(SpellBook.Zigzag, Zigzag(width, 0.5f, 3));
                t.AddTemplate(SpellBook.Zigzag, Zigzag(width, 0.5f, 4));
                t.AddTemplate(SpellBook.Zigzag, Zigzag(width, 0.5f, 5));
            }
            return t;
        }

        /// <summary>Straight line from a to b whose middle is pushed by <paramref name="bulge"/>.</summary>
        internal static List<Vec3> Line(Vec3 a, Vec3 b, Vec3 bulge)
        {
            var points = new List<Vec3>();
            for (int i = 0; i <= 64; i++)
            {
                float s = i / 64f;
                points.Add(Vec3.Lerp(a, b, s) + bulge * (float)Math.Sin(Math.PI * s));
            }
            return points;
        }

        internal static List<Vec3> Circle(float radius, double turns)
        {
            var points = new List<Vec3>();
            int n = (int)(96 * turns);
            for (int i = 0; i <= n; i++)
            {
                double a = -Math.PI / 2 + 2 * Math.PI * turns * i / n; // start at the bottom, counter-clockwise
                points.Add(new Vec3(radius * (float)Math.Cos(a), radius * (float)Math.Sin(a), 0f));
            }
            return points;
        }

        internal static List<Vec3> Zigzag(float width, float height, int strokes)
        {
            var corners = new List<Vec3>();
            for (int i = 0; i <= strokes; i++)
            {
                float x = i % 2 == 0 ? -width / 2 : width / 2;
                float y = height / 2 - height * i / strokes;
                corners.Add(new Vec3(x, y, 0f));
            }
            var points = new List<Vec3>();
            for (int i = 0; i < strokes; i++)
            {
                for (int j = 0; j < 24; j++)
                    points.Add(Vec3.Lerp(corners[i], corners[i + 1], j / 24f));
            }
            points.Add(corners[strokes]);
            return points;
        }

        // ---------------------------------------------------------------- text file format

        /// <summary>
        /// Writes all templates. Format: '#' comment lines, then per template a line
        /// "template &lt;gesture&gt;" followed by one "x y z" line per point (meters, invariant culture)
        /// and a blank line.
        /// </summary>
        public void Save(TextWriter writer)
        {
            writer.WriteLine("# Wand gesture templates v1");
            writer.WriteLine("# \"template <gesture>\" starts a template; each following line is one point \"x y z\"");
            writer.WriteLine("# in meters (game space, '.' as decimal separator). A blank line ends the template.");
            foreach (GestureTemplate template in _templates)
            {
                writer.WriteLine();
                writer.WriteLine("template " + template.Gesture);
                foreach (Vec3 p in template.Points)
                {
                    writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0:F4} {1:F4} {2:F4}", p.X, p.Y, p.Z));
                }
            }
        }

        public void SaveToFile(string path)
        {
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false)))
                Save(writer);
        }

        public static GestureTemplates Load(TextReader reader)
        {
            var result = new GestureTemplates();
            string gesture = null;
            var points = new List<Vec3>();
            int lineNumber = 0;

            void Finish()
            {
                if (gesture == null)
                    return;
                if (points.Count < 2)
                    throw new FormatException($"templates line {lineNumber}: template '{gesture}' has fewer than 2 points");
                result.Add(new GestureTemplate(gesture, points));
                gesture = null;
                points = new List<Vec3>();
            }

            string line;
            while ((line = reader.ReadLine()) != null)
            {
                lineNumber++;
                string text = line.Trim();
                if (text.StartsWith("#"))
                    continue;
                if (text.Length == 0)
                {
                    Finish();
                    continue;
                }

                string[] parts = text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts[0] == "template")
                {
                    Finish();
                    if (parts.Length != 2)
                        throw new FormatException($"templates line {lineNumber}: expected \"template <gesture>\"");
                    gesture = parts[1];
                    continue;
                }

                if (gesture == null)
                    throw new FormatException($"templates line {lineNumber}: point outside a template");
                if (parts.Length != 3)
                    throw new FormatException($"templates line {lineNumber}: expected \"x y z\"");
                points.Add(new Vec3(ParseFloat(parts[0], lineNumber), ParseFloat(parts[1], lineNumber), ParseFloat(parts[2], lineNumber)));
            }
            Finish();
            return result;
        }

        public static GestureTemplates LoadFromFile(string path)
        {
            using (var reader = new StreamReader(path, Encoding.UTF8))
                return Load(reader);
        }

        private static float ParseFloat(string text, int lineNumber)
        {
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || float.IsNaN(value) || float.IsInfinity(value))
                throw new FormatException($"templates line {lineNumber}: '{text}' is not a number (use '.' as the decimal separator)");
            return value;
        }
    }
}
