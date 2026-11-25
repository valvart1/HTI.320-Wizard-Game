using Wand.Core.IrTip;

namespace Wand.Core
{
    /// <summary>
    /// One SensorFrame with the infrared tip observation that travels beside it (SensorFrame lives in the frozen
    /// Wand.Contracts, so the tip cannot be a field of it). <see cref="RecordingReader.ReadFramesWithTips"/> returns
    /// these, and <see cref="RecordingWriter.Write(SensorFrame, IrTipObservation?)"/> writes the same pair.
    /// </summary>
    public sealed class RecordedFrame
    {
        public RecordedFrame() { }

        public RecordedFrame(SensorFrame frame, IrTipObservation? tip)
        {
            Frame = frame;
            Tip = tip;
        }

        public SensorFrame Frame { get; set; }

        /// <summary>The tip record of this frame, or null when it has none (a recording made without --ir-tip).</summary>
        public IrTipObservation? Tip { get; set; }
    }
}
