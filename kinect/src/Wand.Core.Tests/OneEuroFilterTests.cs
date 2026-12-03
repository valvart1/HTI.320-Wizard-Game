using System;

namespace Wand.Core.Tests
{
    public class OneEuroFilterTests
    {
        private const double Dt = 1.0 / 30.0; // Kinect frame interval

        [Fact]
        public void FirstSampleIsPassedThrough()
        {
            var filter = new OneEuroFilter(1f, 0.5f);
            Assert.False(filter.IsInitialized);
            Assert.Equal(3.25f, filter.Filter(10.0, 3.25f));
            Assert.True(filter.IsInitialized);
        }

        [Fact]
        public void ConvergesToAConstantInput()
        {
            var filter = new OneEuroFilter(1f, 0.5f);
            filter.Filter(0, 0f);
            float y = 0f;
            for (int i = 1; i <= 90; i++)
                y = filter.Filter(i * Dt, 5f);
            Assert.InRange(y, 4.999f, 5.001f);
        }

        [Fact]
        public void RemovesFrameToFrameJitterAtRest()
        {
            // 1 cm jitter alternating every frame (the worst case for a 30 Hz sensor).
            var filter = new OneEuroFilter(1f, 0.5f);
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < 300; i++)
            {
                float y = filter.Filter(i * Dt, 1f + (i % 2 == 0 ? 0.01f : -0.01f));
                if (i >= 150) { min = Math.Min(min, y); max = Math.Max(max, y); }
            }
            Assert.True(max - min < 0.004f, $"output still jitters by {max - min}");
            Assert.InRange((min + max) / 2f, 0.995f, 1.005f);
        }

        [Fact]
        public void RampLagMatchesTheCutoffAndShrinksWithBeta()
        {
            // A first-order low-pass with cutoff fc lags a ramp of speed v by v / (2*pi*fc).
            // With beta the cutoff rises to MinCutoff + Beta*v, so the lag must shrink accordingly.
            float lagBeta0 = RampLag(minCutoff: 1f, beta: 0f, speed: 1f);
            float lagBeta1 = RampLag(minCutoff: 1f, beta: 1f, speed: 1f);

            float expected0 = (float)(1.0 / (2 * Math.PI * 1.0)); // 0.159 s * 1 m/s
            float expected1 = (float)(1.0 / (2 * Math.PI * 2.0)); // 0.080
            Assert.InRange(lagBeta0, expected0 * 0.98f, expected0 * 1.02f);
            Assert.InRange(lagBeta1, expected1 * 0.97f, expected1 * 1.03f);
        }

        private static float RampLag(float minCutoff, float beta, float speed)
        {
            var filter = new OneEuroFilter(minCutoff, beta);
            float input = 0f, output = 0f;
            for (int i = 0; i <= 150; i++)
            {
                input = (float)(speed * i * Dt);
                output = filter.Filter(i * Dt, input);
            }
            return input - output;
        }

        [Fact]
        public void ReinitializesAfterAGapLongerThanResetGap()
        {
            var filter = new OneEuroFilter(1f, 0f) { ResetGap = 0.5 };
            for (int i = 0; i <= 30; i++)
                filter.Filter(i * Dt, 0f);

            // A 2 s stall: the next sample is taken as-is, not blended with 2 s old state.
            Assert.Equal(10f, filter.Filter(1.0 + 2.0, 10f));
            Assert.Equal(0f, filter.Derivative);
        }

        [Fact]
        public void SmoothsAcrossAGapShorterThanResetGap()
        {
            var filter = new OneEuroFilter(1f, 0f) { ResetGap = 0.5 };
            for (int i = 0; i <= 30; i++)
                filter.Filter(i * Dt, 0f);

            float y = filter.Filter(1.0 + 0.3, 10f);
            Assert.InRange(y, 0.1f, 9.9f);
        }

        [Fact]
        public void ReinitializesWhenTimeJumpsFarBackwards()
        {
            // e.g. a replay that loops back to its start.
            var filter = new OneEuroFilter(1f, 0f);
            filter.Filter(100.0, 0f);
            filter.Filter(100.0 + Dt, 0f);
            Assert.Equal(7f, filter.Filter(0.0, 7f));
        }

        [Fact]
        public void IgnoresSamplesWithZeroOrNegativeDt()
        {
            var filter = new OneEuroFilter(1f, 0.5f);
            filter.Filter(0.0, 0f);
            float y1 = filter.Filter(Dt, 1f);

            Assert.Equal(y1, filter.Filter(Dt, 50f));         // duplicate timestamp
            Assert.Equal(y1, filter.Filter(Dt - 0.01, 50f));  // slightly out of order
            Assert.False(float.IsNaN(filter.Value));

            float y2 = filter.Filter(2 * Dt, 1f);              // normal service resumes
            Assert.InRange(y2, y1, 1f);
        }

        [Fact]
        public void IgnoresNaNAndInfinity()
        {
            var filter = new OneEuroFilter(1f, 0.5f);
            filter.Filter(0.0, 2f);
            Assert.Equal(2f, filter.Filter(Dt, float.NaN));
            Assert.Equal(2f, filter.Filter(2 * Dt, float.PositiveInfinity));
            Assert.Equal(2f, filter.Filter(double.NaN, 5f));
            Assert.Equal(2f, filter.Filter(3 * Dt, 2f));
        }

        [Fact]
        public void ResetForgetsState()
        {
            var filter = new OneEuroFilter(1f, 0f);
            filter.Filter(0.0, 0f);
            filter.Filter(Dt, 0f);
            filter.Reset();
            Assert.False(filter.IsInitialized);
            Assert.Equal(4f, filter.Filter(2 * Dt, 4f));
        }
    }

    public class Vec3OneEuroFilterTests
    {
        private const double Dt = 1.0 / 30.0;

        [Fact]
        public void ConvergesToAConstantVector()
        {
            var filter = new Vec3OneEuroFilter(1f, 0.5f);
            filter.Filter(0.0, Vec3.Zero);
            Vec3 y = Vec3.Zero;
            for (int i = 1; i <= 90; i++)
                y = filter.Filter(i * Dt, new Vec3(1f, -2f, 3f));
            AssertVec.Near(new Vec3(1f, -2f, 3f), y, 1e-3f);
        }

        [Fact]
        public void LagStaysParallelToTheMotion()
        {
            // One shared cutoff for all axes: x moving twice as fast as y lags exactly twice as much,
            // so the smoothed path is not bent toward the slower axis.
            var filter = new Vec3OneEuroFilter(1f, 1f);
            Vec3 input = Vec3.Zero, output = Vec3.Zero;
            for (int i = 0; i <= 150; i++)
            {
                float t = (float)(i * Dt);
                input = new Vec3(2f * t, 1f * t, 0f);
                output = filter.Filter(i * Dt, input);
            }
            Vec3 lag = input - output;
            Assert.InRange(lag.X / lag.Y, 1.98f, 2.02f);
            Assert.Equal(0f, lag.Z);
        }

        [Fact]
        public void ReinitializesAfterAGapAndIgnoresNonPositiveDt()
        {
            var filter = new Vec3OneEuroFilter(1f, 0f) { ResetGap = 0.5 };
            filter.Filter(0.0, Vec3.Zero);
            Vec3 y1 = filter.Filter(Dt, new Vec3(1f, 1f, 1f));
            Assert.Equal(y1, filter.Filter(Dt, new Vec3(9f, 9f, 9f)));

            Vec3 afterGap = filter.Filter(Dt + 10.0, new Vec3(5f, 6f, 7f));
            Assert.Equal(new Vec3(5f, 6f, 7f), afterGap);
            Assert.Equal(Vec3.Zero, filter.Derivative);
        }

        [Fact]
        public void IgnoresNonFiniteVectors()
        {
            var filter = new Vec3OneEuroFilter(1f, 0f);
            filter.Filter(0.0, new Vec3(1f, 2f, 3f));
            Assert.Equal(new Vec3(1f, 2f, 3f), filter.Filter(Dt, new Vec3(float.NaN, 0f, 0f)));
        }
    }
}
