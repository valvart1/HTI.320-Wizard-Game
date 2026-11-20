using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Wand.Gestures.Synthetic;

namespace Wand.Gestures.Tests
{
    internal static class TestUtil
    {
        public static readonly string[] AllGestures = { SpellBook.Thrust, SpellBook.Circle, SpellBook.Zigzag, SpellBook.SwipeUp };

        /// <summary>Feeds all poses and returns every event in order.</summary>
        public static List<GestureEvent> Run(IGestureRecognizer recognizer, IEnumerable<WandPose> poses)
        {
            var events = new List<GestureEvent>();
            foreach (WandPose pose in poses)
                events.AddRange(recognizer.Update(pose));
            return events;
        }

        public static List<GestureEvent> Run(IEnumerable<WandPose> poses) => Run(new TemplateGestureRecognizer(), poses);

        /// <summary>
        /// Short description of what a single-gesture sequence produced: the recognized gesture name,
        /// "fail:reason", "none" (no events) or "multi" (more than one cast).
        /// </summary>
        public static string Outcome(List<GestureEvent> events)
        {
            if (events.Count == 0)
                return "none";
            if (events.Count(e => e.Kind == GestureEventKind.CastStarted) > 1)
                return "multi";
            GestureEvent last = events.Last();
            if (last.Kind == GestureEventKind.Recognized)
                return last.Gesture;
            if (last.Kind == GestureEventKind.Failed)
                return "fail:" + last.Reason;
            return "open";
        }

        /// <summary>
        /// Every CastStarted is followed by exactly one Recognized/Failed before the next CastStarted, and
        /// no result comes without a CastStarted. Returns an error text or null.
        /// </summary>
        public static string CheckPairing(IEnumerable<GestureEvent> events, bool allowOpenAtEnd = false)
        {
            bool open = false;
            int i = 0;
            double lastTime = double.NegativeInfinity;
            foreach (GestureEvent e in events)
            {
                if (e.Time < lastTime - 1e-9)
                    return $"event {i}: time went backwards";
                lastTime = e.Time;
                if (e.Kind == GestureEventKind.CastStarted)
                {
                    if (open) return $"event {i}: CastStarted while a cast is open";
                    open = true;
                }
                else
                {
                    if (!open) return $"event {i}: {e.Kind} without CastStarted";
                    open = false;
                    if (e.Kind == GestureEventKind.Recognized && (e.Spell != SpellBook.SpellFor(e.Gesture) || e.Confidence <= 0))
                        return $"event {i}: bad Recognized fields";
                    if (e.Kind == GestureEventKind.Failed && e.Reason.Length == 0)
                        return $"event {i}: Failed without reason";
                    if (float.IsNaN(e.Confidence) || float.IsNaN(e.Duration) || e.Duration < 0)
                        return $"event {i}: bad numbers";
                }
                i++;
            }
            if (open && !allowOpenAtEnd)
                return "a cast was left open at the end";
            return null;
        }

        /// <summary>
        /// One randomized single-gesture trial: rest at a random offset, idle, the gesture, idle.
        /// Parameters as required: scale 0.6-1.5, rotation up to 20 degrees, 1 cm noise, random
        /// offset, either circle direction / start angle, either zigzag side, 3-4 strokes.
        /// Duration 0.4-1.2 s; single strokes (thrust, swipe_up) are allowed down to 0.2 s and capped so
        /// their average speed is at least 0.5 m/s: slower than that, a stroke moves no faster than the
        /// "slow movement" that must never trigger anything.
        /// </summary>
        public static List<WandPose> Trial(string gesture, int seed, out GestureShape shape)
        {
            var synth = new GestureSynth(seed);
            synth.StartAt(GestureSynth.DefaultRestPosition + synth.RandomOffset(0.15));
            shape = synth.RandomShape(gesture);
            shape.Duration = TrialDuration(synth, shape);
            return synth.Idle(synth.Uniform(0.3, 1.0)).Perform(shape).Idle(synth.Uniform(0.6, 1.0)).ToList();
        }

        public static double TrialDuration(GestureSynth synth, GestureShape shape)
        {
            switch (shape.Gesture)
            {
                case SpellBook.Thrust:
                    return synth.Uniform(0.2, Math.Min(1.2, GestureSynth.ThrustLength * shape.Scale / 0.5));
                case SpellBook.SwipeUp:
                    return synth.Uniform(0.25, Math.Min(1.2, GestureSynth.SwipeLength * shape.Scale / 0.5));
                default:
                    return synth.Uniform(0.4, 1.2);
            }
        }

        public static string F(double v) => v.ToString("F3", CultureInfo.InvariantCulture);

        /// <summary>Runs an action with CurrentCulture = fi-FI (decimal comma), restoring it afterwards.</summary>
        public static void WithFinnishCulture(Action action)
        {
            CultureInfo saved = CultureInfo.CurrentCulture, savedUi = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("fi-FI");
                CultureInfo.CurrentUICulture = new CultureInfo("fi-FI");
                action();
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
                CultureInfo.CurrentUICulture = savedUi;
            }
        }
    }
}
