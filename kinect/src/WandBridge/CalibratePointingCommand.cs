using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Wand;
using Wand.Core;
using Wand.Core.IrTip;
using Wand.Core.Pointing;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// calibrate-pointing: a full-screen window on the TV shows dots; the player points the real wand at each one, and the
    /// live Kinect (bodies + the infrared tape at the wand's tip) records where the arm, the head and the tape were.
    /// After each round the samples of all rounds are fitted (Wand.Core.Pointing.PointingFitter) and the calibration is
    /// saved for run --aim pointing. Exit code 0 when a calibration was saved, 1 when none was, 4 when the infrared
    /// image could not be opened (as run/record --ir-record).
    /// <para>
    /// Threads: this one (MTA, the console) opens the Kinect, starts the frame loop on a background thread
    /// (<see cref="CalibrationSensorLoop"/>: player selection, tips, the recording) and the window on its own STA thread
    /// (<see cref="CalibrationWindow"/>, which steps the <see cref="CalibrationRunner"/>), then forwards console keys and
    /// Ctrl+C to the window until it closes. However the window ends (ESC, Alt+F4, Ctrl+C, an error), the frame loop is
    /// stopped, the recording closed and the Kinect released here, and the samples are written.
    /// </para>
    /// </summary>
    internal static class CalibratePointingCommand
    {
        /// <summary>How long the end waits for a fit that is still running (the window closed during "Computing...").</summary>
        private static readonly TimeSpan FitWait = TimeSpan.FromSeconds(90);

        public static int Run(CommandLine cmd, CancellationToken token, Stopwatch clock, ILiveSensor sensor)
        {
            // The whole command line first, before the Kinect is opened.
            var console = new ConsoleOutput();
            string outPath = cmd.GetString("out", PointingAim.DefaultCalibrationFile);
            CommandLine.CheckPath(outPath);
            string dir = cmd.GetString("dir", null) ?? CalibrationFiles.DefaultDir(DateTime.Now);
            if (string.IsNullOrWhiteSpace(dir))
                throw new UsageException("--dir must be a folder");
            string person = cmd.GetString("person", null);
            if (person != null)
                CalibrationFiles.CheckPerson(person);
            float inches = cmd.GetScreenInches();
            bool leftHanded = cmd.Has("left-handed");
            int display = cmd.GetInt("display", 0, 1, 32); // 0 = the primary display
            bool testMode = !cmd.Has("no-test");
            bool auto = cmd.Has("auto");
            float? wandLength = cmd.GetWandLength();

            // Real pixels from here on (before any screen is looked at): sharp text, and the window exactly covers a scaled TV.
            CalibrationWindow.MakeDpiAware();
            Screen screen = PickScreen(display, console);
            person = person ?? CalibrationFiles.NextPersonId(dir);
            console.Line(Invariant($"WandBridge: wand pointing calibration for {person} ({(leftHanded ? "left" : "right")} hand), a {inches:0.#} inch TV, ")
                         + "window on " + Describe(screen) + ".");
            console.Line("The calibration is saved to " + outPath + " after every round (the file there before is kept as .bak).");

            if (!cmd.Has("skip-mic-check"))
                sensor.CheckMicrophone(console);
            IrTipOptions irTip = IrTipSettings.ForPointing(IrTipSettings.DetectorOptions(wandLength));
            IBodySource source = LiveCommands.OpenLive(sensor, irTip, console, clock, token);
            if (source == null)
                return LiveCommands.NoInfraredExitCode; // the reason has been printed; nothing was written

            using (source)
            {
                CalibrationFiles files = CalibrationFiles.Create(dir, person, DateTime.Now);
                console.Line("Files: " + Path.Combine(files.Folder, files.BaseName) + ".rec / .samples.tsv / .dots.tsv");
                console.Line("Infrared tip: " + IrTipSettings.DescribeLive(irTip, IrMode.Record) + ".");

                RecordingWriter recorder = null;
                try
                {
                    var meta = new List<KeyValuePair<string, string>>
                    {
                        new KeyValuePair<string, string>("person", person),
                        new KeyValuePair<string, string>("session", Path.GetFileName(Path.GetFullPath(dir).TrimEnd('\\', '/'))),
                        new KeyValuePair<string, string>("screen_inches", Invariant($"{inches:0.#}")),
                    };
                    recorder = new RecordingWriter(files.RecordingPath,
                        LiveCommands.RecordingMetadata(null, leftHanded, "calibrate-pointing", irTip, IrMode.Record, meta, aim: "calibration"));
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    console.Error("warning: the recording " + files.RecordingPath + " cannot be written (" + ex.Message + "); the calibration goes on without it.");
                }

                var loop = new CalibrationSensorLoop(source, source as IIrTipProvider, recorder, leftHanded, clock, console.Error);
                var session = new CalibrationSession(new CalibrationOptions { Person = person, LeftHanded = leftHanded, TestMode = testMode, Auto = auto, Quick = auto });
                var fitting = new CalibrationFitting
                {
                    KeepBest = auto,
                    OutPath = outPath,
                    Files = files,
                    FitOptions = new PointingFitOptions { DiagonalInches = inches },
                    Metadata = new Dictionary<string, string>
                    {
                        ["screen_inches"] = Invariant($"{inches:0.#}"),
                        ["left_handed"] = leftHanded ? "1" : "0",
                        ["person"] = person,
                        ["session"] = Path.GetFileName(Path.GetFullPath(dir).TrimEnd('\\', '/')),
                        ["recording"] = Path.GetFileName(files.RecordingPath),
                        ["created"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                        ["tool"] = "WandBridge calibrate-pointing",
                    },
                };
                var runner = new CalibrationRunner(session, loop.Frames, () => clock.Elapsed.TotalSeconds, fitting.FitAndSave, files, console.Line);

                var kinectThread = new Thread(loop.Run) { IsBackground = true, Name = "calibrate-pointing kinect" };
                kinectThread.Start();
                int frames;
                string samplesProblem = null;
                try
                {
                    console.Line("The window is on the TV now: ENTER = start, ESC = finish (keys also work in this console window).");
                    RunWindow(runner, screen, loop, token, console);
                }
                finally
                {
                    // Whatever happened in the window: stop reading, close the recording (the Kinect is released by the
                    // using), let a running fit finish, and write everything that was collected.
                    loop.Stop();
                    if (!kinectThread.Join(3000))
                        console.Error("warning: the Kinect thread did not stop within 3 s.");
                    frames = recorder?.FrameCount ?? 0;
                    try { recorder?.Dispose(); }
                    catch (Exception ex) when (!(ex is OutOfMemoryException)) { console.Error("warning: closing the recording failed: " + ex.Message); }
                    try
                    {
                        session.Finish(runner.Now);
                        runner.Finish(FitWait);
                        if (session.Samples.Count > 0)
                            samplesProblem = fitting.WriteSamples(session.Samples);
                    }
                    catch (Exception ex) when (!(ex is OutOfMemoryException))
                    {
                        samplesProblem = "the samples could not be saved: " + ex.Message;
                    }
                }

                PrintSummary(console, session, loop, files, frames, recorder != null, samplesProblem, outPath);
                if (frames == 0)
                    RemoveEmptyRecording(files, console);
                if (loop.Failure != null)
                    console.Error("The Kinect frame loop had stopped: " + loop.Failure);
                sensor.PrintErrors(console, source);
                return session.Saved ? 0 : 1;
            }
        }

        /// <summary>
        /// Runs the window on its own STA thread until it closes; meanwhile forwards keys typed in the console and Ctrl+C.
        /// </summary>
        private static void RunWindow(CalibrationRunner runner, Screen screen, CalibrationSensorLoop loop, CancellationToken token, ConsoleOutput console)
        {
            CalibrationWindow window = null;
            Exception failure = null;
            int crashes = 0;
            using (var ready = new ManualResetEventSlim(false))
            {
                var ui = new Thread(() =>
                {
                    try
                    {
                        CalibrationWindow.MakeDpiAware();
                        Application.EnableVisualStyles();
                        try { Application.SetCompatibleTextRenderingDefault(false); } catch (InvalidOperationException) { }
                        try { Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException); } catch (InvalidOperationException) { }
                        Func<string> problem = () =>
                            loop.Failure != null ? "The Kinect stopped delivering frames (" + loop.Failure + "). ESC = finish."
                            : loop.RecorderFailed ? "warning: the recording failed (the calibration goes on)." : null;
                        window = new CalibrationWindow(runner, screen, problem);
                        ThreadExceptionEventHandler onError = (sender, e) =>
                        {
                            // An exception that escaped an event handler: report it; many of them close the window.
                            crashes++;
                            if (crashes <= 3)
                                console.Error("calibrate-pointing window: " + e.Exception);
                            if (crashes >= 20)
                                window?.Close();
                        };
                        Application.ThreadException += onError;
                        ready.Set();
                        try
                        {
                            Application.Run(window);
                        }
                        finally
                        {
                            Application.ThreadException -= onError;
                        }
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                    }
                    finally
                    {
                        ready.Set();
                        try { window?.Dispose(); } catch (Exception) { }
                    }
                });
                ui.SetApartmentState(ApartmentState.STA);
                ui.IsBackground = true;
                ui.Name = "calibrate-pointing window";
                ui.Start();
                ready.Wait();

                bool keys = !Console.IsInputRedirected;
                bool closeAsked = false;
                while (ui.IsAlive)
                {
                    if (token.IsCancellationRequested && !closeAsked)
                    {
                        closeAsked = true;
                        console.Line("Ctrl+C: finishing.");
                        window?.RequestClose();
                    }
                    if (keys)
                    {
                        try
                        {
                            while (Console.KeyAvailable)
                            {
                                CalibrationKey? key = ConsoleKeyToKey(Console.ReadKey(true).Key);
                                if (key.HasValue)
                                    window?.ForwardKey(key.Value);
                            }
                        }
                        catch (Exception ex) when (ex is InvalidOperationException || ex is IOException)
                        {
                            keys = false; // no console to read keys from: the window's own keys still work
                        }
                    }
                    ui.Join(25);
                }
            }
            if (failure != null)
                console.Error("error: the calibration window failed: " + failure.GetType().Name + ": " + failure.Message);
            runner.Session.Finish(runner.Now);
        }

        private static CalibrationKey? ConsoleKeyToKey(ConsoleKey key)
        {
            switch (key)
            {
                case ConsoleKey.Enter:
                case ConsoleKey.Spacebar:
                    return CalibrationKey.Enter;
                case ConsoleKey.T:
                    return CalibrationKey.Test;
                case ConsoleKey.Escape:
                    return CalibrationKey.Escape;
                default:
                    return null;
            }
        }

        /// <summary>--display N (1 = the first in Windows' list), else the primary display. The list is printed.</summary>
        private static Screen PickScreen(int display, ConsoleOutput console)
        {
            Screen[] screens;
            try
            {
                screens = Screen.AllScreens;
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                console.Error("warning: the displays could not be listed (" + ex.Message + "); using the primary one.");
                return Screen.PrimaryScreen;
            }
            console.Line("Displays: " + string.Join(",  ", screens.Select((s, i) => (i + 1).ToString(CultureInfo.InvariantCulture) + " = " + Describe(s))));
            if (display == 0)
                return Screen.PrimaryScreen ?? screens.FirstOrDefault();
            if (display > screens.Length)
            {
                console.Error(Invariant($"warning: --display {display}, but there are only {screens.Length} display(s); using the primary one."));
                return Screen.PrimaryScreen ?? screens.FirstOrDefault();
            }
            return screens[display - 1];
        }

        private static string Describe(Screen s) =>
            s == null ? "?" : Invariant($"{s.Bounds.Width}x{s.Bounds.Height}") + (s.Primary ? " (primary)" : "") + " " + s.DeviceName;

        private static void PrintSummary(ConsoleOutput console, CalibrationSession session, CalibrationSensorLoop loop, CalibrationFiles files,
            int frames, bool recorded, string samplesProblem, string outPath)
        {
            int dots = session.DotRecords.Count;
            int rounds = session.DotRecords.Select(d => d.Round).Distinct().Count();
            long player = loop.PlayerFrames, tape = loop.TapeFrames;
            console.Line(Invariant($"Finished: {rounds} round(s), {dots} dot(s) held, {session.Samples.Count} samples; ")
                         + (player > 0 ? Invariant($"the tape was seen in {Math.Round(100.0 * tape / player):0}% of the player's {player} frames.") : "the player was never seen."));
            if (session.Saved && session.LastFit != null)
                console.Line("Calibration saved to " + outPath + ": " + (session.LastFit.Calibration != null ? session.LastFit.Headline : "(the one saved earlier)"));
            else
                console.Line("No calibration was saved" + (session.LastFit?.Error != null ? " (" + session.LastFit.Error + ")" : "") + ".");
            console.Line("Files in " + files.Folder + ":");
            if (recorded)
                console.Line(Invariant($"  {files.BaseName}.rec  ({frames} frames with their infrared tips)"));
            if (session.Samples.Count > 0)
                console.Line(samplesProblem == null ? Invariant($"  {files.BaseName}.samples.tsv  ({session.Samples.Count} samples)") : "  " + samplesProblem);
            if (File.Exists(files.DotsPath))
                console.Line(Invariant($"  {files.BaseName}.dots.tsv  ({dots} dots)"));
            if (session.Saved)
                console.Line("Next: WandBridge run --aim pointing --pointing " + outPath);
        }

        /// <summary>A recording without frames is of no use; its person folder goes too when nothing else is in it.</summary>
        private static void RemoveEmptyRecording(CalibrationFiles files, ConsoleOutput console)
        {
            try
            {
                if (File.Exists(files.RecordingPath))
                    File.Delete(files.RecordingPath);
                if (Directory.Exists(files.Folder) && !Directory.EnumerateFileSystemEntries(files.Folder).Any())
                    Directory.Delete(files.Folder);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                console.Error("warning: the empty recording could not be removed: " + ex.Message);
            }
        }
    }
}
