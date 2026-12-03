using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Threading;

namespace WandBridge
{
    /// <summary>
    /// Entry point: parses the command line and runs one command (see HelpText or README.md).
    /// Exit codes: 0 ok, 1 error, 2 bad command line, 3 eval found a mismatch, 4 the infrared image could not be
    /// opened or never arrived (run/record with --ir-tip or --ir-record, calibrate-pointing; nothing was recorded).
    /// calibrate-pointing: 0 = a calibration was saved, 1 = none was.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            // The protocol's "t" is seconds since the bridge started, from this monotonic clock.
            Stopwatch clock = Stopwatch.StartNew();

            CommandLine cmd;
            try
            {
                cmd = CommandLine.Parse(args);
            }
            catch (UsageException ex)
            {
                return UsageError(ex.Message);
            }

            if (cmd.Command == "help")
            {
                Console.WriteLine(HelpText.Text);
                return 0;
            }

            using (var stop = new CancellationTokenSource())
            {
                // Ctrl+C asks the running command to stop cleanly (resolve open casts, close files).
                // A second Ctrl+C is not intercepted, so a hung program can still be killed.
                ConsoleCancelEventHandler onCtrlC = (sender, e) =>
                {
                    if (stop.IsCancellationRequested)
                        return;
                    e.Cancel = true;
                    stop.Cancel();
                };
                Console.CancelKeyPress += onCtrlC;
                try
                {
                    // A click into the console window must not freeze the bridge (see QuickEditOff).
                    using (new QuickEditOff())
                    {
                        switch (cmd.Command)
                        {
                            case "run": return LiveCommands.Run(cmd, stop.Token, clock, new KinectLiveSensor());
                            case "replay": return LiveCommands.Replay(cmd, stop.Token, clock);
                            case "record": return LiveCommands.Record(cmd, stop.Token, clock, new KinectLiveSensor());
                            case "train": return TrainCommand.Run(cmd);
                            case "eval": return EvalCommand.Run(cmd);
                            case "segments": return SegmentsCommand.Run(cmd);
                            case "synth": return SynthCommand.Run(cmd);
                            case "listen": return ListenCommand.Run(cmd, stop.Token);
                            case "calibrate-pointing": return CalibratePointingCommand.Run(cmd, stop.Token, clock, new KinectLiveSensor());
                            case "pointing-fit": return PointingFitCommand.Run(cmd);
                            default: return UsageError("unknown command '" + cmd.Command + "'");
                        }
                    }
                }
                catch (UsageException ex)
                {
                    return UsageError(ex.Message);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("error: " + (IsExpected(ex) ? ex.Message : ex.ToString()));
                    return 1;
                }
                finally
                {
                    Console.CancelKeyPress -= onCtrlC;
                }
            }
        }

        /// <summary>
        /// Expected problems (missing file, bad recording or file name, no Kinect runtime) get a one-line
        /// message; anything else is a bug and gets the whole stack trace.
        /// </summary>
        private static bool IsExpected(Exception ex) =>
            ex is IOException || ex is InvalidDataException       // InvalidDataException is not an IOException on .NET Framework
            || ex is UnauthorizedAccessException || ex is FormatException || ex is InvalidOperationException
            || ex is SocketException
            || ex is NotSupportedException                        // e.g. a file name like "C:\rec\x:y.rec"
            || (ex is ArgumentException                           // e.g. a file name like "a|b.rec"
                && !(ex is ArgumentNullException) && !(ex is ArgumentOutOfRangeException)); // these two are bugs

        private static int UsageError(string message)
        {
            Console.Error.WriteLine("error: " + message);
            Console.Error.WriteLine("Run 'WandBridge --help' for usage.");
            return 2;
        }
    }
}
