using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace WandBridge.Tests
{
    /// <summary>
    /// The Windows 11 fix at startup (KinectMicCheck): the audio enhancements of the Kinect microphone must
    /// be off, or the Kinect stalls every 10-15 s. Windows itself is replaced by a fake here; the real
    /// WindowsAudioEndpoints was tested on the Kinect laptop.
    /// </summary>
    public class KinectMicCheckTests
    {
        private const string KinectId = "{0.0.1.00000000}.{11a1b2f9-1fdc-4c6d-b5bc-8aa6f7a6ddd8}";

        /// <summary>A pretend Windows audio system with one Kinect microphone (or none).</summary>
        private sealed class FakeAudio : IMicEnhancementSettings
        {
            public readonly Dictionary<string, uint?> Values = new Dictionary<string, uint?>();
            public List<MicEndpoint> Mics = new List<MicEndpoint> { new MicEndpoint(KinectId, "Microphone Array (Xbox NUI Sensor)") };
            public Exception FindError, ReadError, WriteError;
            public bool WriteIgnored;      // Windows says yes but nothing changes
            public TimeSpan FindDelay;     // a hanging audio service
            public int Writes;

            public FakeAudio(uint? value) { Values[KinectId] = value; }

            public List<MicEndpoint> FindKinectMicrophones()
            {
                if (FindDelay > TimeSpan.Zero) Thread.Sleep(FindDelay);
                if (FindError != null) throw FindError;
                return Mics;
            }

            public uint? ReadDisableSysFx(string endpointId)
            {
                if (ReadError != null) throw ReadError;
                return Values[endpointId];
            }

            public void WriteDisableSysFx(string endpointId, uint value)
            {
                Writes++;
                if (WriteError != null) throw WriteError;
                if (!WriteIgnored) Values[endpointId] = value;
            }
        }

        private sealed class Output
        {
            public readonly List<string> Lines = new List<string>();
            public readonly List<string> Warnings = new List<string>();
            public void Say(string text) => Lines.Add(text);
            public void Warn(string text) => Warnings.Add(text);
        }

        private static KinectMicCheck.Outcome Check(FakeAudio audio, Output output) =>
            KinectMicCheck.Check(audio, output.Say, output.Warn);

        [Fact]
        public void EnhancementsAlreadyOff_ChangesNothing()
        {
            var audio = new FakeAudio(1);
            var output = new Output();

            Assert.Equal(KinectMicCheck.Outcome.AlreadyOff, Check(audio, output));
            Assert.Equal(0, audio.Writes);
            Assert.Empty(output.Warnings);
            Assert.Contains(output.Lines, l => l.Contains("Xbox NUI Sensor") && l.Contains("audio enhancements are off"));
        }

        [Theory]
        [InlineData(0u)]
        [InlineData(null)]   // never set: Windows' default is "on"
        public void EnhancementsOn_AreTurnedOff(uint? value)
        {
            var audio = new FakeAudio(value);
            var output = new Output();

            Assert.Equal(KinectMicCheck.Outcome.TurnedOff, Check(audio, output));
            Assert.Equal(1u, audio.Values[KinectId]);
            Assert.Empty(output.Warnings);
            Assert.Contains(output.Lines, l => l.Contains("are ON"));
            Assert.Contains(output.Lines, l => l.Contains("turned off"));
        }

        [Fact]
        public void NoRights_WarnsWithTheWayToFixItByHand()
        {
            var audio = new FakeAudio(0) { WriteError = new UnauthorizedAccessException("Access is denied.") };
            var output = new Output();

            Assert.Equal(KinectMicCheck.Outcome.Failed, Check(audio, output));
            Assert.Equal(0u, audio.Values[KinectId]);
            string warning = Assert.Single(output.Warnings);
            Assert.Contains("administrator", warning);
            Assert.Contains("KINECT-WIN11-NOTES.md", warning);
            Assert.Contains("kinect-mic-enhancements.ps1", warning);
        }

        [Fact]
        public void WriteThatDoesNotStick_Warns()
        {
            var audio = new FakeAudio(0) { WriteIgnored = true };
            var output = new Output();

            Assert.Equal(KinectMicCheck.Outcome.Failed, Check(audio, output));
            Assert.Contains("still on", Assert.Single(output.Warnings));
        }

        [Fact]
        public void NoKinectMicrophone_IsJustReported()
        {
            var audio = new FakeAudio(0) { Mics = new List<MicEndpoint>() };
            var output = new Output();

            Assert.Equal(KinectMicCheck.Outcome.NotFound, Check(audio, output));
            Assert.Equal(0, audio.Writes);
            Assert.Empty(output.Warnings);
            Assert.Contains("not found", Assert.Single(output.Lines));
        }

        [Fact]
        public void TwoKinectMicrophones_BothAreChecked()
        {
            // Windows makes a new endpoint when the Kinect is plugged into another USB port.
            const string otherPort = "{0.0.1.00000000}.{22222222-1fdc-4c6d-b5bc-8aa6f7a6ddd8}";
            var audio = new FakeAudio(1);
            audio.Mics.Add(new MicEndpoint(otherPort, "Microphone Array (2- Xbox NUI Sensor)"));
            audio.Values[otherPort] = 0;
            var output = new Output();

            Assert.Equal(KinectMicCheck.Outcome.TurnedOff, Check(audio, output));
            Assert.Equal(1u, audio.Values[otherPort]);
            Assert.Equal(1, audio.Writes);
        }

        [Fact]
        public void WindowsErrors_BecomeWarnings_NeverExceptions()
        {
            var output = new Output();
            Assert.Equal(KinectMicCheck.Outcome.Failed, Check(new FakeAudio(0) { FindError = new COMException("Class not registered", unchecked((int)0x80040154)) }, output));
            Assert.Equal(KinectMicCheck.Outcome.Failed, Check(new FakeAudio(0) { ReadError = new InvalidOperationException("odd") }, output));
            Assert.Equal(KinectMicCheck.Outcome.Failed, Check(new FakeAudio(0) { WriteError = new COMException("RPC server unavailable", unchecked((int)0x800706BA)) }, output));
            Assert.Equal(3, output.Warnings.Count);
            Assert.All(output.Warnings, w => Assert.Contains("KINECT-WIN11-NOTES.md", w));
        }

        [Fact]
        public void Run_PrintsOnTheCallersThread_AndCatchesEverything()
        {
            var output = new Output();
            Assert.Equal(KinectMicCheck.Outcome.TurnedOff, KinectMicCheck.Run(() => new FakeAudio(0), TimeSpan.FromSeconds(5), output.Say, output.Warn));
            Assert.Equal(2, output.Lines.Count);

            // Even the creation of the Windows objects may fail (e.g. no audio service at all).
            var broken = new Output();
            Assert.Equal(KinectMicCheck.Outcome.Failed,
                KinectMicCheck.Run(() => throw new COMException("Class not registered"), TimeSpan.FromSeconds(5), broken.Say, broken.Warn));
            Assert.Contains("KINECT-WIN11-NOTES.md", Assert.Single(broken.Warnings));
        }

        [Fact]
        public void Run_DoesNotWaitForAHangingAudioService()
        {
            var audio = new FakeAudio(0) { FindDelay = TimeSpan.FromSeconds(30) };
            var output = new Output();
            Stopwatch watch = Stopwatch.StartNew();

            Assert.Equal(KinectMicCheck.Outcome.TimedOut, KinectMicCheck.Run(() => audio, TimeSpan.FromSeconds(0.3), output.Say, output.Warn));
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), "the bridge waited " + watch.Elapsed);
            Assert.Contains("did not answer", Assert.Single(output.Warnings));
        }
    }
}
