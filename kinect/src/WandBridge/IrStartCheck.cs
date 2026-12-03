using System;
using System.Threading;
using Wand;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// The live body source that also reads the infrared image (<see cref="KinectIrBodySource"/>, or a test's stand-in):
    /// what <see cref="IrStartCheck"/> and the end-of-run report need on top of a body source and a tip provider.
    /// </summary>
    internal interface IInfraredBodySource : IBodySource, IIrTipProvider
    {
        /// <summary>True when the frame returned last by TryGetFrame came with an infrared image.</summary>
        bool LastFrameHasInfrared { get; }

        /// <summary>Frames that could not be read at all (exceptions from the SDK); they were skipped.</summary>
        int ReadErrors { get; }

        /// <summary>Frames delivered without an infrared image (expired or unreadable): no tip for them.</summary>
        int FramesWithoutInfrared { get; }

        /// <summary>Tip searches that threw (mapping or detector); each only meant "no tip" for its frame.</summary>
        int TipErrors { get; }

        /// <summary>The first read or infrared error, as "Type: message"; null while there was none.</summary>
        string FirstError { get; }

        /// <summary>
        /// The next TryGetFrame returns the frame returned last once more, with its infrared image (the start check
        /// keeps the first good frame instead of dropping it). Only right after a TryGetFrame that returned true.
        /// </summary>
        void ReturnLastFrameAgain();
    }

    internal enum IrStartOutcome
    {
        /// <summary>A frame with an infrared image arrived; it is returned again by the next TryGetFrame.</summary>
        Ready,

        /// <summary>
        /// No frame at all arrived within <see cref="IrStartCheck.NoFrameTimeout"/>, or Ctrl+C / --seconds came first:
        /// nothing says the infrared image is broken, so the command goes on as it would without the check.
        /// </summary>
        Unchecked,

        /// <summary>Frames arrive without an infrared image, or the reader fails on every frame: exit code 4.</summary>
        Failed,
    }

    internal sealed class IrStartResult
    {
        public IrStartOutcome Outcome { get; set; }

        /// <summary>Why it failed, or a note for Unchecked; null for Ready.</summary>
        public string Message { get; set; }

        /// <summary>Frames that arrived without an infrared image during the check (they were dropped).</summary>
        public int DroppedFrames { get; set; }
    }

    /// <summary>
    /// Before run/record with --ir-tip or --ir-record write anything: waits for the first frame of the infrared reader
    /// and checks that it carries an infrared image. Without this, a reader whose infrared image never works (the live
    /// infrared path cannot be tested away from the Kinect laptop) would give a whole take with no tips in it; with it
    /// the command stops at once with exit code 4 and the caller repeats the take without infrared.
    /// <para>
    /// Failed: <see cref="MaxFramesWithoutInfrared"/> frames in a row arrive without an infrared image, or
    /// <see cref="MaxReadErrors"/> read errors happen before any frame and go on for <see cref="MinReadErrorSeconds"/>.
    /// No frame at all within <see cref="NoFrameTimeout"/> is not counted against the infrared image (the Kinect is
    /// slow to start or stalls, as it does without infrared too): Unchecked, and the command goes on as usual.
    /// Kinect-free, so it is tested.
    /// </para>
    /// </summary>
    internal sealed class IrStartCheck
    {
        /// <summary>Seconds to wait for the first frame before going on unchecked.</summary>
        public double NoFrameTimeout { get; set; } = 10.0;

        /// <summary>Frames without an infrared image (about 1.5 s at 30 fps) that make the check fail.</summary>
        public int MaxFramesWithoutInfrared { get; set; } = 45;

        /// <summary>Read errors before the first frame that make the check fail (once they went on for <see cref="MinReadErrorSeconds"/>).</summary>
        public int MaxReadErrors { get; set; } = 15;

        /// <summary>
        /// Read errors fail the check only when they went on this long (seconds since the first one) with no frame:
        /// a short burst right after opening, which polling every few ms counts many times over, is not a broken reader.
        /// </summary>
        public double MinReadErrorSeconds { get; set; } = 2.0;

        public int PollMilliseconds { get; set; } = 4;

        /// <param name="now">Seconds of bridge time (the same clock as --seconds).</param>
        /// <param name="stopAt">--seconds: give up (Unchecked) at this bridge time; null = no limit but the timeout.</param>
        public IrStartResult Wait(IInfraredBodySource source, Func<double> now, CancellationToken token, double? stopAt)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (now == null) throw new ArgumentNullException(nameof(now));
            double start = now();
            int errorsAtStart = source.ReadErrors;
            int withoutInfrared = 0;
            double firstErrorAt = -1;
            while (true)
            {
                if (token.IsCancellationRequested || (stopAt.HasValue && now() >= stopAt.Value))
                    return new IrStartResult { Outcome = IrStartOutcome.Unchecked, DroppedFrames = withoutInfrared };

                if (source.TryGetFrame(out SensorFrame _))
                {
                    if (source.LastFrameHasInfrared)
                    {
                        source.ReturnLastFrameAgain();
                        return new IrStartResult { Outcome = IrStartOutcome.Ready, DroppedFrames = withoutInfrared };
                    }
                    withoutInfrared++;
                    if (withoutInfrared >= MaxFramesWithoutInfrared)
                    {
                        return new IrStartResult
                        {
                            Outcome = IrStartOutcome.Failed,
                            DroppedFrames = withoutInfrared,
                            Message = Invariant($"the Kinect delivers frames, but the first {withoutInfrared} came without an infrared image")
                                      + (source.FirstError != null ? " (" + source.FirstError + ")" : ""),
                        };
                    }
                    continue; // another frame may already be waiting
                }

                int errors = source.ReadErrors - errorsAtStart;
                if (errors > 0 && firstErrorAt < 0)
                    firstErrorAt = now();
                if (withoutInfrared == 0 && errors >= MaxReadErrors && now() - firstErrorAt >= MinReadErrorSeconds)
                {
                    return new IrStartResult
                    {
                        Outcome = IrStartOutcome.Failed,
                        Message = Invariant($"the infrared reader failed to read {errors} frames in a row")
                                  + (source.FirstError != null ? " (the first: " + source.FirstError + ")" : ""),
                    };
                }
                if (now() - start >= NoFrameTimeout)
                {
                    if (withoutInfrared > 0)
                    {
                        return new IrStartResult
                        {
                            Outcome = IrStartOutcome.Failed,
                            DroppedFrames = withoutInfrared,
                            Message = Invariant($"in {NoFrameTimeout:0} s the Kinect delivered {withoutInfrared} frame(s), none with an infrared image")
                                      + (source.FirstError != null ? " (" + source.FirstError + ")" : ""),
                        };
                    }
                    return new IrStartResult
                    {
                        Outcome = IrStartOutcome.Unchecked,
                        Message = Invariant($"no frame from the Kinect in the first {NoFrameTimeout:0} s, so the infrared image could not be checked; going on"),
                    };
                }
                Thread.Sleep(PollMilliseconds);
            }
        }
    }
}
