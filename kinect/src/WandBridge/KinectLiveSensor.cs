using System;
using Wand;
using Wand.Core.IrTip;

namespace WandBridge
{
    /// <summary>
    /// The real Kinect v2 for run and record (<see cref="ILiveSensor"/>): the body reader
    /// (<see cref="KinectBodySource"/>), the body + infrared reader (<see cref="KinectIrBodySource"/>) and the
    /// Windows 11 microphone check. Kept apart from LiveCommands so that file has no Kinect code and runs in the tests.
    /// </summary>
    internal sealed class KinectLiveSensor : ILiveSensor
    {
        public void CheckMicrophone(ConsoleOutput console) =>
            KinectMicCheck.Run(() => new WindowsAudioEndpoints(), KinectMicCheck.DefaultTimeout, console.Line, console.Error);

        public IBodySource OpenBodies(Action<string> log) => new KinectBodySource(log);

        public IInfraredBodySource OpenInfrared(IrTipOptions options, Action<string> log) => new KinectIrBodySource(options, log);

        public void PrintErrors(ConsoleOutput console, IBodySource source)
        {
            if (source is KinectBodySource body && body.ReadErrors > 0)
                console.Line("Kinect frame read errors (skipped frames): " + body.ReadErrors);
            if (source is IInfraredBodySource ir)
                LiveCommands.PrintInfraredErrors(console, ir);
        }
    }
}
