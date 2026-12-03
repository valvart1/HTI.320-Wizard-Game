using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Wand.Core.IrTip;
using Xunit.Abstractions;

namespace Wand.Core.Tests
{
    /// <summary>
    /// The detector with its default options on real Kinect infrared frames: the IR probe's run 4 (TestData/ir, see
    /// its README.md), 919 frames with a tracked body in three steps (1 hold still pointing at the screen, 2 slow
    /// spells, 3 fast spells), every pixel at least 30000 and the body's joints in depth-image pixels. The frames are
    /// fed one by one, with a pinhole camera ray (f = 366 px, principal point 256, 212) and the hand at its recorded
    /// depth.
    /// <para>
    /// Note: in this run the body the Kinect tracked was a person standing behind the wand holder (see the probe's
    /// snapshots): the wand was held by someone nearer the sensor, at the edge of the image. So the test checks the
    /// detector's mechanics on real infrared frames (the tape's spot, the stuck pixel, room reflections, a white
    /// sweater filling the image at the end of step 3, continuity, calibration), not the wand's geometry relative to
    /// the hand that holds it.
    /// </para>
    /// </summary>
    public class IrTipReplayTests
    {
        private readonly ITestOutputHelper _output;

        public IrTipReplayTests(ITestOutputHelper output) => _output = output;

        private sealed class FixtureFrame
        {
            public double Time;
            public int Step;
            public float HandZ, HandX, HandY, HeadX, HeadY;
            public readonly List<(int Y, int X0, int X1, ushort[] Values)> Runs = new List<(int, int, int, ushort[])>();
        }

        private static List<FixtureFrame> LoadFixture()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "TestData", "ir", "run4-bright.irfix.gz");
            var frames = new List<FixtureFrame>();
            using (var file = File.OpenRead(path))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            using (var reader = new StreamReader(gzip))
            {
                string line = reader.ReadLine();
                Assert.Equal("# wand ir fixture v1", line);
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0 || line[0] == '#')
                        continue;
                    string[] t = line.Split(' ');
                    if (t[0] == "F")
                    {
                        frames.Add(new FixtureFrame
                        {
                            Time = Number(t[1]),
                            Step = int.Parse(t[2], CultureInfo.InvariantCulture),
                            HandZ = (float)Number(t[3]),
                            HandX = (float)Number(t[4]),
                            HandY = (float)Number(t[5]),
                            HeadX = (float)Number(t[10]),
                            HeadY = (float)Number(t[11]),
                        });
                    }
                    else if (t[0] == "R")
                    {
                        int y = int.Parse(t[1], CultureInfo.InvariantCulture);
                        int x0 = int.Parse(t[2], CultureInfo.InvariantCulture), x1 = int.Parse(t[3], CultureInfo.InvariantCulture);
                        ushort[] values = t.Length > 4 ? t[4].Split(',').Select(v => ushort.Parse(v, CultureInfo.InvariantCulture)).ToArray() : null;
                        frames[frames.Count - 1].Runs.Add((y, x0, x1, values));
                    }
                }
            }
            return frames;
        }

        private static double Number(string text) => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

        private static void Paint(FixtureFrame frame, ushort[] image)
        {
            Array.Clear(image, 0, image.Length);
            foreach (var (y, x0, x1, values) in frame.Runs)
                for (int x = x0; x <= x1; x++)
                    image[y * IrTipTestScene.Width + x] = values == null ? (ushort)65535 : values[x - x0];
        }

        [Fact]
        public void ProbeRecording_TipFoundInHalfTheSpellFrames_SteadySpot_CalibratedLength_StuckPixelLearned()
        {
            List<FixtureFrame> frames = LoadFixture();
            Assert.Equal(919, frames.Count);

            var detector = new IrTipDetector();
            var image = new ushort[IrTipTestScene.Width * IrTipTestScene.Height];
            var found = new Dictionary<int, int>();
            var count = new Dictionary<int, int>();
            var lengths = new Dictionary<int, List<float>>();
            var spotLengths = new List<float>();
            float largestJump = 0f, largest3DJump = 0f;
            double largestJumpAt = 0, largest3DJumpAt = 0;
            int stuckLearnedAt = -1, tipOnStuckPixel = 0;
            IrTipObservation previous = default(IrTipObservation);
            var watch = new Stopwatch();

            for (int i = 0; i < frames.Count; i++)
            {
                FixtureFrame f = frames[i];
                Paint(f, image);
                Vec3 hand = IrTipTestScene.BackProject(f.HandX, f.HandY, f.HandZ);
                var joints = new IrJoints { HandX = f.HandX, HandY = f.HandY, HasHead = true, HeadX = f.HeadX, HeadY = f.HeadY, HandCamera = hand };

                watch.Start();
                IrTipObservation tip = detector.Detect(f.Time, image, joints, IrTipTestScene.Ray);
                watch.Stop();

                count[f.Step] = count.TryGetValue(f.Step, out int c) ? c + 1 : 1;
                if (tip.Found)
                {
                    found[f.Step] = found.TryGetValue(f.Step, out int n) ? n + 1 : 1;
                    if (!lengths.ContainsKey(f.Step))
                        lengths[f.Step] = new List<float>();
                    lengths[f.Step].Add(tip.ImpliedLength);
                    spotLengths.Add(tip.SpotLength);
                    if (Math.Abs(tip.PixelX - 235f) < 1.5f && Math.Abs(tip.PixelY - 179f) < 1.5f)
                        tipOnStuckPixel++;
                    if (previous.Found)
                    {
                        // The tape's movement in the image at the hand's depth (what continuity watches), and in 3D.
                        float dx = tip.PixelX - previous.PixelX, dy = tip.PixelY - previous.PixelY;
                        float jump = (float)Math.Sqrt(dx * dx + dy * dy) * f.HandZ / IrTipTestScene.Focal;
                        if (jump > largestJump) { largestJump = jump; largestJumpAt = f.Time; }
                        float jump3D = Vec3.Distance(tip.TipCamera, previous.TipCamera);
                        if (jump3D > largest3DJump) { largest3DJump = jump3D; largest3DJumpAt = f.Time; }
                    }
                }
                previous = tip;
                if (stuckLearnedAt < 0 && detector.IsStuckPixel(235, 179))
                    stuckLearnedAt = i + 1;
            }

            string[] names = { "", "hold still, pointing at the screen", "slow spells", "fast spells" };
            for (int step = 1; step <= 3; step++)
            {
                int n = found.TryGetValue(step, out int v) ? v : 0;
                List<float> l = lengths.TryGetValue(step, out var list) ? list.OrderBy(x => x).ToList() : new List<float>();
                _output.WriteLine(FormattableString.Invariant(
                    $"step {step} ({names[step]}): {count[step]} frames, tip found in {n} ({100.0 * n / count[step]:0.0}%), hand->tape in the image median {(l.Count > 0 ? l[l.Count / 2] : 0f):0.000} m, 90% {(l.Count > 0 ? l[Math.Min(l.Count - 1, (int)(0.9 * l.Count))] : 0f):0.000} m"));
            }
            int spellFrames = count[2] + count[3];
            int spellFound = (found.TryGetValue(2, out int f2) ? f2 : 0) + (found.TryGetValue(3, out int f3) ? f3 : 0);
            double spellShare = (double)spellFound / spellFrames;
            _output.WriteLine(FormattableString.Invariant($"steps 2-3: tip found in {spellFound} of {spellFrames} frames ({100.0 * spellShare:0.0}%)"));
            _output.WriteLine(FormattableString.Invariant($"largest frame-to-frame move of the tape in the image (at the hand's depth): {largestJump:0.000} m at t = {largestJumpAt:0.000} s"));
            _output.WriteLine(FormattableString.Invariant($"largest frame-to-frame move of the 3D tip: {largest3DJump:0.000} m at t = {largest3DJumpAt:0.000} s (includes the hand joint's own jumps)"));
            _output.WriteLine(FormattableString.Invariant($"calibrated wand length {detector.WandLength:0.000} m; stuck pixels {detector.StuckPixelCount}, (235,179) stuck from frame {stuckLearnedAt}; tips on the stuck pixel: {tipOnStuckPixel}"));
            spotLengths.Sort();
            _output.WriteLine(FormattableString.Invariant($"tip spot length along the wand (m): median {spotLengths[spotLengths.Count / 2]:0.000}, 90% {spotLengths[(int)(0.9 * spotLengths.Count)]:0.000}"));
            _output.WriteLine(FormattableString.Invariant($"Detect: {watch.Elapsed.TotalMilliseconds / frames.Count:0.000} ms per frame on this machine"));

            Assert.True(spellShare >= 0.50, "tip found in only " + spellShare.ToString("P1", CultureInfo.InvariantCulture) + " of the spell frames");
            // 0.152 m at t = 6.117 s: a fast move during which the spot grew from 14 to 49 px; its centre moved 0.136 m, its
            // far end (the tip pixel) also by the half of the spot that grew. Still within MaxJump (0.20 m).
            Assert.True(largestJump <= 0.16f, "the tape jumped " + largestJump + " m in one frame");
            Assert.InRange(detector.WandLength, 0.30f, 0.45f);
            Assert.True(detector.IsStuckPixel(235, 179), "the stuck pixel at (235, 179) was not learned");
            Assert.InRange(detector.StuckPixelCount, 1, 3);
            Assert.InRange(stuckLearnedAt, 270, 300);
            Assert.Equal(0, tipOnStuckPixel);
        }
    }
}
