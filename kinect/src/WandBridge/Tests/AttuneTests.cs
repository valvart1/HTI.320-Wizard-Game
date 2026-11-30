using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Wand;
using Wand.Core;
using Wand.Core.Pointing;

namespace WandBridge.Tests
{
    /// <summary>The game's end of the attunement channel, in memory.</summary>
    internal sealed class MemoryTransport : IAttuneTransport
    {
        public Queue<string> Incoming { get; } = new Queue<string>();
        public List<string> Outgoing { get; } = new List<string>();
        public bool Disposed { get; private set; }
        public string Describe => "memory";

        public void Command(string cmd) => Incoming.Enqueue("{\"type\":\"attune\",\"cmd\":\"" + cmd + "\"}");

        public bool TryReceive(out string text)
        {
            text = Incoming.Count > 0 ? Incoming.Dequeue() : null;
            return text != null;
        }

        public void Send(string text) => Outgoing.Add(text);

        public void Dispose() => Disposed = true;

        public List<StateMessage> States => Outgoing.Select(StateMessage.Parse).ToList();

        public StateMessage Last => StateMessage.Parse(Outgoing.Last());
    }

    /// <summary>One attune_state as the game reads it (just enough JSON reading for the tests).</summary>
    internal sealed class StateMessage
    {
        public string Json;

        public static StateMessage Parse(string json)
        {
            Assert.StartsWith("{\"type\":\"attune_state\",\"phase\":\"", json);
            return new StateMessage { Json = json };
        }

        public string Raw(string name)
        {
            Match m = Regex.Match(Json, "\"" + name + "\":(\"[^\"]*\"|[^,}]*)");
            Assert.True(m.Success, "no field " + name + " in " + Json);
            return m.Groups[1].Value.Trim('"');
        }

        public string Phase => Raw("phase");
        public int Round => int.Parse(Raw("round"), CultureInfo.InvariantCulture);
        public int Dot => int.Parse(Raw("dot"), CultureInfo.InvariantCulture);
        public double Number(string name) => double.Parse(Raw(name), CultureInfo.InvariantCulture);
        public bool Bool(string name) => Raw(name) == "true";
        public override string ToString() => Json;
    }

    /// <summary>
    /// The bridge of run --aim pointing --demo-aimer in simulated time: the demo player, the pipeline, the attunement
    /// with an in-memory channel, stepped 30 times a simulated second (the fits run for real in the background).
    /// </summary>
    internal sealed class AttuneSim : IDisposable
    {
        public double Now = 10.0;
        public readonly ListSink Sink = new ListSink();
        public readonly MemoryTransport Game = new MemoryTransport();
        public readonly BridgePipeline Pipeline;
        public readonly AttuneController Attune;
        public readonly DemoAimerSource Source;
        public readonly List<string> Log = new List<string>();
        public readonly string Folder;

        public AttuneSim(string folder, PointingCalibration start = null, Func<IReadOnlyList<PointingSample>, CalibrationFitOutcome> fit = null,
            double cornerAfter = 3.0, float errorScale = 1f, int seed = 7)
        {
            Folder = folder;
            Source = new DemoAimerSource(new DemoAimer(new DemoAimerOptions
            {
                CornerAfter = cornerAfter, Screen = DemoAimerOptions.DefaultScreen(), ErrorScale = errorScale, Seed = seed,
            }), () => Now);
            Pipeline = new BridgePipeline(new PipelineSettings { IrTips = Source, IrTipsRecordOnly = true, Pointing = start }, new IMessageSink[] { Sink });
            Attune = new AttuneController(Pipeline, Game, new AttuneSettings
            {
                OutPath = Path.Combine(folder, "pointing", "pointing.txt"), Dir = Path.Combine(folder, "sessions"),
                IrTip = IrTipSettings.ForPointing(IrTipSettings.DetectorOptions(null)), Fit = fit,
            }, l => { lock (Log) Log.Add(l); });
            Source.Aimer.Attunement = () => Attune.Target;
            Source.Aimer.Pointer = () => Pipeline.PlayerPresent ? new[] { Pipeline.LastScreenX, Pipeline.LastScreenY } : null;
        }

        /// <summary>One simulated frame: the frame, the pipeline's tick, the attunement's step.</summary>
        public void Step()
        {
            Now += 1.0 / 30.0;
            while (Source.TryGetFrame(out SensorFrame frame))
                Pipeline.ProcessFrame(frame, Now);
            Pipeline.Tick(Now, true);
            Attune.Step(Now);
        }

        /// <summary>Steps until <paramref name="done"/> (or the time is up); waits a little in real time while a fit runs.</summary>
        public bool RunUntil(Func<bool> done, double maxSeconds)
        {
            double end = Now + maxSeconds;
            var real = Stopwatch.StartNew();
            while (Now < end && real.Elapsed.TotalSeconds < 600)
            {
                if (done())
                    return true;
                if (Attune.Session != null && (Attune.Session.Phase == CalibrationPhase.Fitting || Attune.Session.Phase == CalibrationPhase.Done))
                    Thread.Sleep(2);
                Step();
            }
            return done();
        }

        public void RunFor(double seconds) => RunUntil(() => false, seconds);

        /// <summary>
        /// The game's title option (QuestAttuneMenu): the pointer in the bottom-left corner region for 2.0 s, with the wand
        /// held out (the tip at least 0.20 m in front of the shoulders and not hanging, less than 0.60 m below them), then "start".
        /// </summary>
        public bool WaitForTheMenuOption(double maxSeconds)
        {
            double inside = 0;
            return RunUntil(() =>
            {
                bool hot = Pipeline.PlayerPresent && Pipeline.LastScreenX < 0.24f && Pipeline.LastScreenY < 0.26f && HeldOut;
                inside = hot ? inside + 1.0 / 30.0 : 0;
                return inside >= 2.0;
            }, maxSeconds);
        }

        /// <summary>The game's rule for the title option: the wand tip held out in front (game space, from the shoulders).</summary>
        public bool HeldOut => Pipeline.LastPose.Tracked && Pipeline.LastPose.Position.Z >= 0.20f && Pipeline.LastPose.Position.Y >= -0.60f;

        public void Dispose() => Attune.Dispose();
    }

    public class AttuneProtocolTests
    {
        [Fact]
        public void TheCommands_AreParsed_AnythingElseIsNone()
        {
            Assert.Equal(AttuneCommand.Ping, AttuneProtocol.Parse("{\"type\":\"attune\",\"cmd\":\"ping\"}"));
            Assert.Equal(AttuneCommand.Start, AttuneProtocol.Parse("{ \"type\" : \"attune\", \"cmd\" : \"start\" }"));
            Assert.Equal(AttuneCommand.Next, AttuneProtocol.Parse("{\"cmd\":\"next\",\"type\":\"attune\"}"));
            Assert.Equal(AttuneCommand.Stop, AttuneProtocol.Parse("{\"type\":\"attune\",\"cmd\":\"STOP\"}"));
            Assert.Equal(AttuneCommand.None, AttuneProtocol.Parse("{\"type\":\"attune\",\"cmd\":\"dance\"}"));
            Assert.Equal(AttuneCommand.None, AttuneProtocol.Parse("{\"type\":\"wand\",\"cmd\":\"start\"}"));
            Assert.Equal(AttuneCommand.None, AttuneProtocol.Parse(""));
            Assert.Equal(AttuneCommand.None, AttuneProtocol.Parse(null));
        }

        [Fact]
        public void TheState_HasTheContractsFields_InOrder_WithDecimalPoints()
        {
            using (CultureScope.Finnish())
            {
                var state = new AttuneState
                {
                    Phase = "intro", Round = 1, Dot = -1, U = 0.5f, V = 0.5f, Progress = 0f, DotsDone = 0, DotsTotal = 13, Player = true, Tape = true,
                    Distance = 2.21f, Text = "Stand about 2 m from the TV and hold the wand the way you do when you play.", SecondsLeft = 4,
                    QualityCm = -1, Headline = "", Finished = false, Saved = false, DroppedRound = 0, Error = "",
                };
                Assert.Equal("{\"type\":\"attune_state\",\"phase\":\"intro\",\"round\":1,\"dot\":-1,\"u\":0.500,\"v\":0.500,\"progress\":0.000,"
                             + "\"dots_done\":0,\"dots_total\":13,\"player\":true,\"tape\":true,\"distance\":2.21,"
                             + "\"text\":\"Stand about 2 m from the TV and hold the wand the way you do when you play.\",\"seconds_left\":4,"
                             + "\"quality_cm\":-1,\"headline\":\"\",\"finished\":false,\"saved\":false,\"dropped_round\":0,\"error\":\"\"}", state.ToJson());
                state.QualityCm = 4.26;
                state.Text = "say \"hi\"\n";
                state.U = -0.0001f;
                string json = state.ToJson();
                Assert.Contains("\"quality_cm\":4.3,", json);
                Assert.Contains("\"text\":\"say \\\"hi\\\"\\n\"", json);
                Assert.Contains("\"u\":0.000,", json);
            }
        }
    }

    public class AttuneControllerTests
    {
        private static CalibrationFitOutcome FakeFit(string outPath, double quality) => new CalibrationFitOutcome
        {
            Calibration = PointingTestData.Calibration(), SavedTo = outPath, Headline = "Pointer error about 4.0 cm on the TV (eye-tape)",
            ErrorCm = quality, QualityCm = quality,
        };

        [Fact]
        public void Ping_IsAnsweredWithOff_StartRunsIt_StatesStream_StopEndsWithDone()
        {
            string folder = PointingTestData.TempFolder();
            try
            {
                using (var sim = new AttuneSim(folder, fit: _ => FakeFit("x", 5)))
                {
                    sim.RunFor(1.0);
                    Assert.Empty(sim.Game.Outgoing);              // nothing is sent unasked
                    sim.Game.Command("ping");
                    sim.Step();
                    Assert.Single(sim.Game.Outgoing);
                    Assert.Equal("off", sim.Game.Last.Phase);
                    Assert.False(sim.Game.Last.Bool("saved"));

                    sim.Game.Command("start");
                    sim.Step();
                    Assert.True(sim.Attune.Active);
                    StateMessage intro = sim.Game.Last;
                    Assert.Equal("intro", intro.Phase);
                    Assert.Equal(1, intro.Round);
                    Assert.Equal(-1, intro.Dot);
                    Assert.Equal(CalibrationSession.AutoPlans[0].Where, intro.Raw("text"));
                    Assert.True(intro.Bool("player"), intro.Json);  // the first state already knows the player is there

                    // About 30 a second while it runs.
                    int before = sim.Game.Outgoing.Count;
                    sim.RunFor(2.0);
                    Assert.InRange(sim.Game.Outgoing.Count - before, 55, 62);
                    Assert.True(sim.Game.Last.Bool("player"), sim.Game.Last.Json);
                    Assert.True(sim.Game.Last.Number("distance") > 1.5, sim.Game.Last.Json);

                    // A second start is ignored; a ping is answered at once.
                    sim.Game.Command("start");
                    sim.Game.Command("ping");
                    sim.Step();
                    Assert.Equal(1, sim.Attune.Started);

                    // It starts by itself (the instructions 5 s, the player seen 2 s): the countdown shows the first crystal.
                    Assert.True(sim.RunUntil(() => sim.Game.Last.Phase == "countdown", 6), sim.Game.Last.Json);
                    StateMessage countdown = sim.Game.Last;
                    Assert.Equal(0, countdown.Dot);
                    Assert.Equal(0.5, countdown.Number("u"), 3);
                    Assert.Equal(9, (int)countdown.Number("dots_total"));   // quick: the 3 x 3 grid
                    Assert.InRange((int)countdown.Number("seconds_left"), 1, 4);
                    Assert.True(sim.RunUntil(() => sim.Game.Last.Phase == "hold", 8), sim.Game.Last.Json);
                    Assert.True(sim.RunUntil(() => sim.Game.Last.Number("progress") > 0.5, 2), sim.Game.Last.Json);

                    sim.Game.Command("stop");
                    sim.Step();
                    StateMessage done = sim.Game.Last;
                    Assert.Equal("done", done.Phase);
                    Assert.True(done.Bool("finished"));
                    Assert.False(done.Bool("saved"));
                    Assert.False(sim.Attune.Active);
                    Assert.False(sim.Pipeline.SuppressGestures);
                    sim.RunFor(0.5);
                    Assert.Equal(2, sim.Game.Outgoing.Skip(sim.Game.Outgoing.IndexOf(done.Json) + 1).Count());   // repeated twice, then quiet
                    sim.Game.Command("ping");
                    sim.Step();
                    Assert.Equal("off", sim.Game.Last.Phase);
                    Assert.Contains(sim.Log, l => l.Contains("attunement: done"));
                }
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }

        [Fact]
        public void ASavedFit_SwitchesTheLivePointer_AtOnce_AndNextSkipsTheWait()
        {
            string folder = PointingTestData.TempFolder();
            try
            {
                string outPath = Path.Combine(folder, "pointing", "pointing.txt");
                using (var sim = new AttuneSim(folder, fit: _ => FakeFit(outPath, 5)))
                {
                    sim.RunFor(1.0);
                    Assert.Null(sim.Pipeline.Pointing);           // the box pointer: no calibration at the start
                    sim.Game.Command("start");
                    sim.Step();
                    sim.Game.Command("next");                     // ENTER: the round starts now
                    sim.Step();
                    Assert.Equal("countdown", sim.Game.Last.Phase);
                    Assert.True(sim.RunUntil(() => sim.Game.Last.Phase == "results", 60));
                    StateMessage results = sim.Game.Last;
                    Assert.True(results.Bool("saved"));
                    Assert.Equal(5.0, results.Number("quality_cm"), 1);
                    Assert.False(results.Bool("finished"));       // one round is not enough
                    Assert.StartsWith("Next: " + CalibrationSession.AutoPlans[1].Where, results.Raw("text"));
                    Assert.NotNull(sim.Pipeline.Pointing);         // switched at once
                    Assert.Same(sim.Attune.LastSaved, sim.Pipeline.Pointing);
                    Assert.NotNull(sim.Pipeline.AimLog);
                    Assert.Equal(1, sim.Attune.SavedFits);

                    sim.Game.Command("next");                     // skip the results' wait: the next round's instructions
                    sim.Step();
                    Assert.Equal("intro", sim.Game.Last.Phase);
                    Assert.Equal(2, sim.Game.Last.Round);
                    Assert.Equal(CalibrationSession.AutoPlans[1].Where, sim.Game.Last.Raw("text"));
                }
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }

        [Fact]
        public void WhileAttuning_NoSpellEventsGoOut_AndAnOpenCastGetsItsResultFirst()
        {
            List<SensorFrame> frames = Bridge.SaveAndLoad(SynthCommand.MakeFrames(SpellBook.Circle, 11, 3)).Frames;
            double[] times = OfflineRecording.ElapsedTimes(frames);

            // Suppressed all the way: wand and status messages, but no gesture events.
            var quiet = new ListSink();
            var pipeline = new BridgePipeline(new PipelineSettings(), new IMessageSink[] { quiet }) { SuppressGestures = true };
            for (int i = 0; i < frames.Count; i++)
            {
                pipeline.ProcessFrame(frames[i], times[i]);
                pipeline.Tick(times[i], true);
            }
            pipeline.Finish(times[times.Length - 1]);
            Assert.DoesNotContain(quiet.Messages, m => m.Type == "cast_start" || m.Type == "spell" || m.Type == "cast_fail");
            Assert.NotEmpty(quiet.OfType("wand"));
            Assert.NotEmpty(quiet.OfType("player"));
            Assert.True(pipeline.SuppressedEvents > 0);

            // Turned on in the middle of a cast: its cast_fail goes out at once, then nothing until it is off again.
            var sink = new ListSink();
            var p2 = new BridgePipeline(new PipelineSettings(), new IMessageSink[] { sink });
            int k = 0;
            for (; k < frames.Count && !p2.IsCastOpen; k++)
            {
                p2.ProcessFrame(frames[k], times[k]);
                p2.Tick(times[k], true);
            }
            Assert.True(p2.IsCastOpen, "the synthetic circles never opened a cast");
            Assert.Equal("cast_start", sink.Events.Last());
            p2.SuppressGestures = true;
            Assert.Equal("cast_fail", sink.Events.Last());
            Assert.False(p2.IsCastOpen);
            int events = sink.Events.Count;
            int half = k + (frames.Count - k) / 2;
            for (; k < half; k++)
            {
                p2.ProcessFrame(frames[k], times[k]);
                p2.Tick(times[k], true);
            }
            Assert.Equal(events, sink.Events.Count);
            p2.SuppressGestures = false;
            for (; k < frames.Count; k++)
            {
                p2.ProcessFrame(frames[k], times[k]);
                p2.Tick(times[k], true);
            }
            p2.Finish(times[times.Length - 1]);
            Assert.Contains("spell", sink.Events.Skip(events));   // the spells are back
        }

        [Fact]
        public void TheController_SuppressesTheSpells_FromStartToDone()
        {
            string folder = PointingTestData.TempFolder();
            try
            {
                using (var sim = new AttuneSim(folder, fit: _ => FakeFit("x", 5)))
                {
                    sim.RunFor(0.5);
                    Assert.False(sim.Pipeline.SuppressGestures);
                    sim.Game.Command("start");
                    sim.Step();
                    Assert.True(sim.Pipeline.SuppressGestures);
                    sim.Game.Command("stop");
                    sim.Step();
                    Assert.False(sim.Pipeline.SuppressGestures);
                }
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }
    }

    /// <summary>The demo player: the title's corner option, then a whole attunement by itself, in simulated time.</summary>
    public class DemoAimerTests
    {
        [Fact]
        public void TheDemoAimer_ReachesTheCornerOption_WithTheBoxPointer_AndWithACalibration()
        {
            string folder = PointingTestData.TempFolder();
            try
            {
                foreach (bool calibrated in new[] { false, true })
                {
                    using (var sim = new AttuneSim(folder, start: calibrated ? PointingTestData.Calibration() : null, cornerAfter: 2.0))
                    {
                        sim.RunFor(1.5);
                        Assert.Equal("warmup", sim.Source.Aimer.ModeName);
                        Assert.True(sim.Pipeline.PlayerPresent);
                        double from = sim.Now;
                        Assert.True(sim.WaitForTheMenuOption(15), "the pointer did not stay in the corner (calibrated: " + calibrated + ")");
                        Console.WriteLine("corner (calibrated: " + calibrated + "): the option filled " + (sim.Now - from).ToString("0.0", CultureInfo.InvariantCulture) + " s after the warmup's end");
                        Assert.Equal("corner", sim.Source.Aimer.ModeName);
                        sim.RunFor(3);                             // it keeps it there
                        Assert.InRange(sim.Pipeline.LastScreenX, 0f, 0.24f);
                        Assert.InRange(sim.Pipeline.LastScreenY, 0f, 0.26f);
                        Assert.Empty(sim.Sink.OfType("cast_start"));  // calmly: no spell starts on the title (no fizzle)
                        Assert.True(sim.HeldOut, "the tip is not held out: " + sim.Pipeline.LastPose.Position);
                        Console.WriteLine("corner (calibrated: " + calibrated + "): pointer " + sim.Pipeline.LastScreenX + ", " + sim.Pipeline.LastScreenY
                                          + ", aim " + sim.Source.Aimer.AimU + ", " + sim.Source.Aimer.AimV + ", tip " + sim.Pipeline.LastPose.Position);
                    }
                }
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }

        [Fact]
        public void TheDemoAimer_WithRealPlayersErrors_EndsAtAbout7cm_NotAtTheIdeal3cm()
        {
            // --demo-error 3: as real players (29 Nov: about 7 cm across grips), so the video can show a fair result too.
            string folder = PointingTestData.TempFolder();
            try
            {
                using (var sim = new AttuneSim(folder, errorScale: 3f))
                {
                    sim.RunFor(1);
                    sim.Game.Command("start");
                    sim.Step();
                    Assert.True(sim.RunUntil(() => sim.Game.Last.Phase == "done", 600));
                    StateMessage final = sim.Game.Last;
                    Console.WriteLine("demo attunement with --demo-error 3: " + final.Json);
                    Assert.True(final.Bool("saved"));
                    Assert.InRange(final.Round, 3, 4);
                    Assert.InRange(final.Number("quality_cm"), 4.5, 12.0);
                }
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }

        [Fact]
        public void TheDemoAimer_StepsLeftAndRight_WhenItTakesFourRounds()
        {
            string folder = PointingTestData.TempFolder();
            try
            {
                // Never good enough (20 cm, over 16): all four rounds, the last two a big step to the left and to the right.
                Func<IReadOnlyList<PointingSample>, CalibrationFitOutcome> poor = _ => new CalibrationFitOutcome
                {
                    Calibration = PointingTestData.Calibration(), SavedTo = "x", Headline = "poor", ErrorCm = 20, QualityCm = 20,
                };
                using (var sim = new AttuneSim(folder, fit: poor))
                {
                    sim.RunFor(1);
                    sim.Game.Command("start");
                    sim.Step();
                    var stance = new Dictionary<int, List<float>>();
                    bool lost = false;
                    bool done = sim.RunUntil(() =>
                    {
                        StateMessage last = sim.Game.Last;
                        if (last.Phase == "hold")
                        {
                            if (!stance.ContainsKey(last.Round)) stance[last.Round] = new List<float>();
                            stance[last.Round].Add(sim.Source.Aimer.StanceX);
                        }
                        lost |= !sim.Pipeline.PlayerPresent;
                        return last.Phase == "done";
                    }, 420);
                    Assert.True(done);
                    Assert.Equal(4, sim.Game.Last.Round);
                    Assert.False(lost);                            // the steps aside stay in the play area
                    Assert.InRange(stance[1].Average(), -0.05, 0.05);
                    Assert.InRange(stance[3].Average(), -0.65, -0.55);
                    Assert.InRange(stance[4].Average(), 0.55, 0.65);
                    Assert.Equal(4, sim.Attune.SavedFits);
                }
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }

        [Fact]
        public void TheDemoAimer_FinishesAnAttunement_ByItself_AfterThreeRounds_WithASavedCalibration()
        {
            string folder = PointingTestData.TempFolder();
            try
            {
                string outPath = Path.Combine(folder, "pointing", "pointing.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllText(outPath, "# an older calibration\n");
                using (var sim = new AttuneSim(folder))
                {
                    Assert.True(sim.WaitForTheMenuOption(20));
                    sim.Game.Command("start");                    // the option filled
                    sim.Step();
                    int eventsBefore = sim.Sink.Events.Count(e => e != "player");
                    var phases = new List<string>();
                    int tapeFlips = 0, rawFlips = 0, crystalStates = 0, missedFrames = 0, frames = 0;
                    bool lastRaw = true;
                    bool? lastTape = null;
                    double offSince = double.NaN;
                    var offRuns = new List<double>();
                    bool done = sim.RunUntil(() =>
                    {
                        if (sim.Game.Outgoing.Count > 0)
                        {
                            StateMessage last = sim.Game.Last;
                            string p = last.Phase + " " + last.Round;
                            if (phases.Count == 0 || phases[phases.Count - 1] != p)
                                phases.Add(p);
                            if (last.Phase == "move" || last.Phase == "hold")
                            {
                                crystalStates++;
                                bool tape = last.Bool("tape");
                                if (lastTape.HasValue && tape != lastTape.Value) tapeFlips++;
                                if (!tape && double.IsNaN(offSince)) offSince = sim.Now;
                                if (tape && !double.IsNaN(offSince)) { offRuns.Add(sim.Now - offSince); offSince = double.NaN; }
                                lastTape = tape;
                                frames++;
                                bool raw = sim.Pipeline.LastIrTip.HasValue && sim.Pipeline.LastIrTip.Value.Found;
                                if (!raw) missedFrames++;
                                if (raw != lastRaw) rawFlips++;
                                lastRaw = raw;
                            }
                            return last.Phase == "done";
                        }
                        return false;
                    }, 400);
                    string log = string.Join("\n", sim.Log);
                    Assert.True(done, "no done: " + string.Join(", ", phases) + "\n" + log);
                    StateMessage final = sim.Game.Last;
                    Assert.True(final.Bool("saved"), final.Json + "\n" + log);
                    Assert.True(final.Bool("finished"));
                    Assert.Equal(3, final.Round);                 // good enough after the three grips
                    Assert.InRange(final.Number("quality_cm"), 0.5, 8.0);
                    Assert.Equal(0, (int)final.Number("dropped_round"));
                    Assert.Contains("results 3", phases);
                    Assert.DoesNotContain("intro 4", phases);
                    // The tape flag the game shows is steady: the demo player's tape is missed in single frames now and then,
                    // the states' "tape" does not flicker with them (30 Nov: it did, the screen blinked).
                    Console.WriteLine("demo attunement: " + crystalStates + " crystal states, tip missed in " + missedFrames + " of " + frames
                                      + " frames (" + rawFlips + " changes), the states' tape flag changed " + tapeFlips + " times; tape=false for "
                                      + string.Join(" ", offRuns.Select(r => r.ToString("0.00", CultureInfo.InvariantCulture))) + " s");
                    Assert.True(missedFrames > 20, "the demo player always sees the tape: " + missedFrames);
                    Assert.True(tapeFlips * 8 <= rawFlips, tapeFlips + " changes of the tape flag, " + rawFlips + " of the raw one");
                    Assert.Equal(3, sim.Attune.SavedFits);

                    // The files of calibrate-pointing, the calibration saved with the .bak, and in use.
                    PointingCalibration saved = PointingCalibration.Load(outPath);
                    Assert.Contains("# an older calibration", File.ReadAllText(outPath + ".bak"));
                    Assert.NotNull(sim.Pipeline.Pointing);
                    Assert.Same(sim.Attune.LastSaved, sim.Pipeline.Pointing);
                    CalibrationFiles files = sim.Attune.Files;
                    Assert.Equal(Path.Combine(folder, "sessions", "p01"), files.Folder);
                    Assert.True(File.Exists(files.RecordingPath));
                    Assert.True(File.Exists(files.CalibrationCopyPath));
                    Assert.InRange(File.ReadAllLines(files.DotsPath).Length, 1 + 27, 1 + 33);   // the header, 9 dots a round (+ repeats)
                    List<PointingSample> samples = PointingSamplesTsv.Read(files.SamplesPath);
                    Assert.Equal(new[] { 1, 2, 3 }, samples.Select(x => x.Round).Distinct().OrderBy(x => x).ToArray());

                    // No spell events while it ran.
                    Assert.Equal(eventsBefore, sim.Sink.Events.Count(e => e != "player"));

                    // Afterwards the pointer follows where the player aims (the new calibration works), calmly (no spell starts).
                    var errors = new List<double>();
                    int casts = sim.Sink.OfType("cast_start").Count;
                    for (int i = 0; i < 300; i++)
                    {
                        sim.Step();
                        if (i % 10 == 0 && i > 60)
                        {
                            float du = sim.Pipeline.LastScreenX - sim.Source.Aimer.AimU, dv = sim.Pipeline.LastScreenY - sim.Source.Aimer.AimV;
                            errors.Add(Math.Sqrt(du * du * (16.0 / 9.0) * (16.0 / 9.0) + dv * dv));
                        }
                    }
                    Assert.Equal("after", sim.Source.Aimer.ModeName);
                    Assert.Equal(casts, sim.Sink.OfType("cast_start").Count);
                    errors.Sort();
                    Assert.True(errors[errors.Count / 2] < 0.12, "median pointer error " + errors[errors.Count / 2] + " screen heights");
                    Console.WriteLine("demo attunement: " + final.Json);
                    Console.WriteLine("demo attunement: pointer error afterwards, median " + errors[errors.Count / 2].ToString("0.000", CultureInfo.InvariantCulture) + " screen heights");
                    Console.WriteLine(log);
                }
            }
            finally
            {
                PointingTestData.Delete(folder);
            }
        }
    }
    /// <summary>run --aim pointing with the attunement channel over real UDP, and --demo-aimer instead of the Kinect.</summary>
    [Collection(Captured.Collection)]
    public class AttuneLiveTests
    {
        private static int FreePort()
        {
            using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                return ((IPEndPoint)probe.Client.LocalEndPoint).Port;
        }

        [Fact]
        public void TheOptions_OnlyWithAimPointing()
        {
            CommandLine cmd = CommandLine.Parse(new[] { "run", "--aim", "pointing", "--attune-port", "6000", "--attune-reply-port", "6001", "--attune-dir", "d",
                                                        "--screen-inches", "75", "--demo-aimer", "--demo-corner-at", "2", "--demo-error", "3", "--stop-file", "s" });
            Assert.Equal(3.0, cmd.GetDouble("demo-error", 1.0, 0.0, 5.0));
            Assert.Equal("s", cmd.GetString("stop-file", null));
            Assert.Equal(6000, cmd.GetAttunePort());
            Assert.Equal(6001, cmd.GetAttuneReplyPort());
            Assert.Equal(75f, cmd.GetScreenInches());
            Assert.True(cmd.Has("demo-aimer"));
            CommandLine plain = CommandLine.Parse(new[] { "run", "--aim", "pointing" });
            Assert.Equal(5066, plain.GetAttunePort());
            Assert.Equal(5067, plain.GetAttuneReplyPort());
            Assert.Equal(0, CommandLine.Parse(new[] { "run", "--aim", "pointing", "--attune-port", "0" }).GetAttunePort());  // 0 = no attunement
            Assert.Equal(5066, CommandLine.Parse(new[] { "run" }).GetAttunePort());        // (not used with the box pointer)
            var ex = Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "run", "--attune-port", "6000" }).GetAttunePort());
            Assert.Contains("only work with --aim pointing", ex.Message);
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "replay", "x.rec", "--demo-aimer" }));
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "record", "x.rec", "--attune-port", "1" }));
            Captured.Result result = Captured.Run(() => LiveCommands.Run(CommandLine.Parse(new[] { "run", "--demo-corner-at", "3" }),
                CancellationToken.None, Stopwatch.StartNew(), new FakeSensor()));
            Assert.IsType<UsageException>(result.Thrown);
            result = Captured.Run(() => LiveCommands.Run(CommandLine.Parse(new[] { "run", "--demo-error", "3" }),
                CancellationToken.None, Stopwatch.StartNew(), new FakeSensor()));
            Assert.IsType<UsageException>(result.Thrown);
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "replay", "x.rec", "--stop-file", "s" }));
        }

        [Fact]
        public void RunWithTheDemoAimer_OpensNoKinect_AndTheGameCanPingStartAndStopOverUdp()
        {
            string folder = PointingTestData.TempFolder();
            int listen = FreePort(), reply = FreePort();
            var received = new List<string>();
            string gameProblem = null;
            using (var stop = new CancellationTokenSource())
            using (var game = new UdpClient(new IPEndPoint(IPAddress.Loopback, reply)))
            {
                game.Client.ReceiveTimeout = 50;
                var bridge = new IPEndPoint(IPAddress.Loopback, listen);
                void Send(string cmd)
                {
                    byte[] b = Encoding.UTF8.GetBytes("{\"type\":\"attune\",\"cmd\":\"" + cmd + "\"}");
                    game.Send(b, b.Length, bridge);
                }
                string Wait(string phase, string cmd, double seconds, string also = "")
                {
                    var w = Stopwatch.StartNew();
                    double nextSend = 0;
                    while (w.Elapsed.TotalSeconds < seconds)
                    {
                        if (cmd != null && w.Elapsed.TotalSeconds >= nextSend)
                        {
                            Send(cmd);
                            nextSend += cmd == "ping" ? 0.2 : 1e9;
                        }
                        try
                        {
                            var from = new IPEndPoint(IPAddress.Any, 0);
                            string text = Encoding.UTF8.GetString(game.Receive(ref from));
                            lock (received) received.Add(text);
                            if (text.Contains("\"phase\":\"" + phase + "\"") && text.Contains(also))
                                return text;
                        }
                        catch (SocketException)
                        {
                        }
                    }
                    return null;
                }
                var player = new Thread(() =>
                {
                    try
                    {
                        if (Wait("off", "ping", 10) == null) { gameProblem = "no answer to ping"; return; }
                        if (Wait("intro", "start", 5) == null) { gameProblem = "no intro after start"; return; }
                        if (Wait("intro", null, 3, "\"player\":true") == null) { gameProblem = "no stream of states that sees the player"; return; }
                        if (Wait("done", "stop", 5) == null) { gameProblem = "no done after stop"; return; }
                    }
                    finally
                    {
                        stop.Cancel();
                    }
                }) { IsBackground = true };
                player.Start();
                var sensor = new FakeSensor();
                Captured.Result result = Captured.Run(() => LiveCommands.Run(CommandLine.Parse(new[]
                {
                    "run", "--port", "59999", "--aim", "pointing", "--pointing", Path.Combine(folder, "pointing.txt"), "--demo-aimer",
                    "--attune-port", listen.ToString(CultureInfo.InvariantCulture), "--attune-reply-port", reply.ToString(CultureInfo.InvariantCulture),
                    "--attune-dir", Path.Combine(folder, "sessions"), "--seconds", "20",
                }), stop.Token, Stopwatch.StartNew(), sensor));
                player.Join(5000);
                try
                {
                    Assert.True(result.Thrown == null, result.Thrown?.ToString());
                    Assert.True(gameProblem == null, gameProblem + "\n" + result.Out + "\n" + result.Error);
                    Assert.Equal(0, result.Code);
                    Assert.Equal(0, sensor.InfraredOpens + sensor.BodyOpens + sensor.MicChecks);   // no Kinect, no microphone check
                    Assert.Contains("the demo player (--demo-aimer, no Kinect)", result.Out);
                    Assert.Contains("Attunement: the game can start one from its title (UDP port " + listen, result.Out);
                    Assert.Contains("attunement: started by the game for p01", result.Out);
                    Assert.Contains("attunement: stopped by the game", result.Out);
                    Assert.Contains("Attunement: 1 started, 0 calibration(s) saved", result.Out);
                    Assert.Contains("Stopped (Ctrl+C)", result.Out);
                    List<StateMessage> states;
                    lock (received) states = received.Select(StateMessage.Parse).ToList();
                    Assert.Equal("off", states.First().Phase);
                    Assert.Contains(states, m => m.Phase == "intro" && m.Bool("player"));
                    Assert.Equal("done", states.Last().Phase);
                    Assert.True(Directory.Exists(Path.Combine(folder, "sessions", "p01")));
                }
                finally
                {
                    PointingTestData.Delete(folder);
                }
            }
        }

        [Fact]
        public void Run_StopsCleanly_OnceTheStopFileIsTouched_TheAttunementSaysDone_AndTheSummaryIsPrinted()
        {
            string folder = PointingTestData.TempFolder();
            string stopFile = Path.Combine(folder, "bridge.stop");
            File.WriteAllText(stopFile, "an old one");                 // from an earlier run: it does not stop this one
            File.SetLastWriteTimeUtc(stopFile, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            int listen = FreePort(), reply = FreePort();
            var received = new List<string>();
            string gameProblem = null;
            using (var game = new UdpClient(new IPEndPoint(IPAddress.Loopback, reply)))
            {
                game.Client.ReceiveTimeout = 50;
                var bridge = new IPEndPoint(IPAddress.Loopback, listen);
                string Wait(string phase, string cmd, double seconds)
                {
                    var w = Stopwatch.StartNew();
                    double nextSend = 0;
                    while (w.Elapsed.TotalSeconds < seconds)
                    {
                        if (cmd != null && w.Elapsed.TotalSeconds >= nextSend)
                        {
                            byte[] b = Encoding.UTF8.GetBytes("{\"type\":\"attune\",\"cmd\":\"" + cmd + "\"}");
                            game.Send(b, b.Length, bridge);
                            nextSend += cmd == "ping" ? 0.2 : 1e9;
                        }
                        try
                        {
                            var from = new IPEndPoint(IPAddress.Any, 0);
                            string text = Encoding.UTF8.GetString(game.Receive(ref from));
                            lock (received) received.Add(text);
                            if (text.Contains("\"phase\":\"" + phase + "\""))
                                return text;
                        }
                        catch (SocketException)
                        {
                        }
                    }
                    return null;
                }
                var player = new Thread(() =>
                {
                    try
                    {
                        if (Wait("off", "ping", 10) == null) { gameProblem = "no answer to ping"; return; }
                        if (Wait("intro", "start", 5) == null) { gameProblem = "no intro after start"; return; }
                        Thread.Sleep(1500);                                         // the old stop file has been looked at
                        File.SetLastWriteTimeUtc(stopFile, DateTime.UtcNow);       // the script's "touch"
                        if (Wait("done", null, 8) == null) gameProblem = "no done after the stop file";
                    }
                    catch (Exception ex)
                    {
                        gameProblem = ex.ToString();
                    }
                }) { IsBackground = true };
                player.Start();
                Captured.Result result = Captured.Run(() => LiveCommands.Run(CommandLine.Parse(new[]
                {
                    "run", "--port", "59999", "--aim", "pointing", "--pointing", Path.Combine(folder, "pointing.txt"), "--demo-aimer",
                    "--attune-port", listen.ToString(CultureInfo.InvariantCulture), "--attune-reply-port", reply.ToString(CultureInfo.InvariantCulture),
                    "--attune-dir", Path.Combine(folder, "sessions"), "--seconds", "30", "--stop-file", stopFile,
                }), CancellationToken.None, Stopwatch.StartNew(), new FakeSensor()));
                player.Join(10000);
                try
                {
                    Assert.True(result.Thrown == null, result.Thrown?.ToString());
                    Assert.True(gameProblem == null, gameProblem + "\n" + result.Out + "\n" + result.Error);
                    Assert.Equal(0, result.Code);
                    Assert.Contains("It also stops (as with Ctrl+C) once " + stopFile, result.Out);
                    Assert.Contains("Stopped (--stop-file)", result.Out);
                    Assert.Contains("attunement: the bridge stops, so the attunement ends", result.Out);
                    Assert.Contains("Attunement: 1 started, 0 calibration(s) saved", result.Out);
                    Assert.Contains("Messages: ", result.Out);
                    Assert.Contains("cast_start 0, spell 0, cast_fail 0", result.Out);
                    List<StateMessage> states;
                    lock (received) states = received.Select(StateMessage.Parse).ToList();
                    Assert.Equal("done", states.Last().Phase);
                    Assert.False(states.Last().Bool("saved"));
                }
                finally
                {
                    PointingTestData.Delete(folder);
                }
            }
        }
    }
}
