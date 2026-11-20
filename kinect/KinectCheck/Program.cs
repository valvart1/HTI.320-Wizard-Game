using System;
using System.Diagnostics;
using System.Threading;
using Microsoft.Kinect;

// Usage: KinectCheck [seconds]   (default 15)
// Prints once per second: sensor availability, body frames received, tracked bodies, right hand.
// Exit code: 0 = body frames received, 2 = sensor opened but no frames, 1 = no sensor object.
internal static class Program
{
    private static int Main(string[] args)
    {
        int seconds = args.Length > 0 && int.TryParse(args[0], out var s) ? s : 15;

        var sensor = KinectSensor.GetDefault();
        if (sensor == null)
        {
            Console.WriteLine("No Kinect sensor object (runtime missing?)");
            return 1;
        }

        sensor.Open();
        var reader = sensor.BodyFrameSource.OpenReader();
        var bodies = new Body[sensor.BodyFrameSource.BodyCount];
        var clock = Stopwatch.StartNew();
        int frames = 0;
        long lastPrintMs = -1000;
        // Stability stats: gaps between consecutive body frames and sensor availability flips.
        long lastFrameMs = -1, maxGapMs = 0, maxGapAtMs = 0;
        int gapsOver100 = 0, gapsOver1000 = 0, availabilityDrops = 0;
        bool wasAvailable = false;
        Console.WriteLine($"KinectCheck: watching for {seconds}s, uniqueId='{sensor.UniqueKinectId}'");

        while (clock.Elapsed.TotalSeconds < seconds)
        {
            using (var frame = reader.AcquireLatestFrame())
            {
                if (frame != null)
                {
                    frame.GetAndRefreshBodyData(bodies);
                    frames++;
                    long now = clock.ElapsedMilliseconds;
                    if (lastFrameMs >= 0)
                    {
                        long gap = now - lastFrameMs;
                        if (gap > maxGapMs) { maxGapMs = gap; maxGapAtMs = now; }
                        if (gap > 100) gapsOver100++;
                        if (gap > 1000) gapsOver1000++;
                    }
                    lastFrameMs = now;
                }
            }

            bool available = sensor.IsAvailable;
            if (wasAvailable && !available) availabilityDrops++;
            wasAvailable = available;

            if (clock.ElapsedMilliseconds - lastPrintMs >= 1000)
            {
                lastPrintMs = clock.ElapsedMilliseconds;
                int tracked = 0;
                string hand = "-";
                foreach (var body in bodies)
                {
                    if (body == null || !body.IsTracked) continue;
                    tracked++;
                    var j = body.Joints[JointType.HandRight];
                    hand = $"({j.Position.X:F2}, {j.Position.Y:F2}, {j.Position.Z:F2}) m {j.TrackingState}, {body.HandRightState}";
                }
                Console.WriteLine($"t={clock.Elapsed.TotalSeconds,3:F0}s available={sensor.IsAvailable} bodyFrames={frames} tracked={tracked} rightHand={hand}");
            }

            Thread.Sleep(5);
        }

        reader.Dispose();
        sensor.Close();
        if (lastFrameMs >= 0 && seconds * 1000L - lastFrameMs > maxGapMs)
        {
            maxGapMs = seconds * 1000L - lastFrameMs;   // stream never resumed before the end
            maxGapAtMs = seconds * 1000L;
            gapsOver1000 += maxGapMs > 1000 ? 1 : 0;
        }
        Console.WriteLine($"STABILITY: frames={frames} avgFps={(frames / (double)seconds):F1} maxGap={maxGapMs}ms (ending at t={maxGapAtMs / 1000.0:F1}s) gaps>100ms={gapsOver100} gaps>1s={gapsOver1000} availabilityDrops={availabilityDrops}");
        Console.WriteLine(frames > 0 ? "RESULT: OK, body frames received" : "RESULT: no body frames (sensor not connected or not usable from this session)");
        return frames > 0 ? 0 : 2;
    }
}
