using System;
using System.Collections.Generic;
using System.Linq;
using Wand;
using Wand.Core;
using Wand.Gestures.Synthetic;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// synth OUT_FILE GESTURE : writes a SYNTHETIC recording, so the whole pipeline can be tested without
    /// a Kinect. The wand tip follows the gestures library's realistic generator (GestureSynth: noise,
    /// speed changes, random size/tilt); <see cref="SyntheticSkeleton"/> puts it into the hand of a
    /// standing body 2 m from the sensor, in Kinect camera space.
    /// </summary>
    internal static class SynthCommand
    {
        private const double ReturnSpeed = 0.18; // m/s average: slow enough never to look like a gesture

        public static int Run(CommandLine cmd)
        {
            string output = cmd.Args[0];
            string gesture = cmd.Args[1].ToLowerInvariant();
            if (!SpellBook.GestureToSpell.ContainsKey(gesture))
                throw new UsageException("synth can make " + string.Join(", ", SpellBook.GestureToSpell.Keys) + ", not '" + cmd.Args[1] + "'");
            int seed = cmd.GetInt("seed", 1, 0, int.MaxValue);
            int repeat = cmd.GetInt("repeat", 3, 1, 1000);
            CommandLine.CheckPath(output);

            List<SensorFrame> frames = MakeFrames(gesture, seed, repeat);

            var metadata = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("label", gesture),
                new KeyValuePair<string, string>("created", DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("source", "synthetic"),
                new KeyValuePair<string, string>("hand", "right"),
                new KeyValuePair<string, string>("seed", seed.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("repeat", repeat.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("tool", "WandBridge synth (GestureSynth wand path on a standing skeleton 2 m from the sensor)"),
            };
            using (var writer = new RecordingWriter(output, metadata))
            {
                foreach (SensorFrame frame in frames)
                    writer.Write(frame);
            }

            double duration = frames.Last().Time - frames.First().Time;
            Console.WriteLine(Invariant($"Wrote {output}: synthetic '{gesture}' x{repeat} (seed {seed}), {frames.Count} frames, {duration:F1} s."));
            Console.WriteLine("Check it with: WandBridge eval " + output + "   or   WandBridge replay " + output + " --verbose");
            return 0;
        }

        /// <summary>
        /// The frames of a synthetic recording: a standing person performs <paramref name="gesture"/>
        /// <paramref name="repeat"/> times, holding still before and after each one. Same seed, same frames.
        /// </summary>
        public static List<SensorFrame> MakeFrames(string gesture, int seed, int repeat)
        {
            // Kinect's RelativeTime does not start at 0; neither do these frames.
            var synth = new GestureSynth(seed, frameRate: 30.0, startTime: 100.0);
            Vec3 rest = GestureSynth.DefaultRestPosition + synth.RandomOffset(0.05);
            synth.StartAt(rest).Idle(1.5);
            for (int i = 0; i < repeat; i++)
            {
                synth.Perform(gesture);
                synth.Idle(synth.Uniform(0.6, 0.9));          // hold still: the gesture ends here
                Vec3 back = rest - synth.Position;
                if (back.Length > 0.02f)
                    synth.Move(back, Math.Max(0.8, back.Length / ReturnSpeed));
                synth.Idle(synth.Uniform(0.8, 1.2));
            }

            var skeleton = new SyntheticSkeleton(seed);
            return synth.ToList().Select(skeleton.Frame).ToList();
        }
    }
}
