using System.Collections.Generic;
using Wand;
using Wand.Core;
using Wand.Core.IrTip;

namespace WandBridge
{
    /// <summary>
    /// The bridge's only contact with the recording format's tip records (Wand.Core RecordingWriter/Reader):
    /// run --ir-tip --record writes each frame's tip with it, and replay/eval/segments --ir-tip read them back.
    /// Without --ir-tip the bridge writes and reads frames exactly as before and never comes here.
    /// </summary>
    internal static class IrTipRecording
    {
        /// <summary>Writes <paramref name="frame"/> and, if there is one, the tip the pipeline used for it.</summary>
        public static void Write(RecordingWriter writer, SensorFrame frame, IrTipObservation? tip) =>
            writer.Write(frame, tip);

        /// <summary>
        /// All frames of the recording, with <paramref name="tips"/> parallel to them: the tip recorded with each
        /// frame, or null where it has none.
        /// </summary>
        public static List<SensorFrame> ReadFrames(RecordingReader reader, out List<IrTipObservation?> tips)
        {
            var frames = new List<SensorFrame>();
            tips = new List<IrTipObservation?>();
            foreach (RecordedFrame record in reader.ReadFramesWithTips())
            {
                frames.Add(record.Frame);
                tips.Add(record.Tip);
            }
            return frames;
        }
    }
}
