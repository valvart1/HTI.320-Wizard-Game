using System;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// The machine-readable last line of record and run --record, for scripts such as the class training console:
    /// <code>
    /// [summary] frames=1032 player_frames=1001 tape_seen=702 tape_looked=954 wand_length=0.37 spells=5 fizzles=1 file=C:\kinect\class\recordings\class-20261127\p01\circle.rec
    /// </code>
    /// printed on every way out once the command line was accepted: the end (--seconds, Ctrl+C, the end of the
    /// recording after a recorder error), no frames, exit code 4 (no infrared image) and an error while recording.
    /// <list type="bullet">
    /// <item>frames: frames saved in the recording file (0 when nothing was kept).</item>
    /// <item>player_frames: frames in which the player's body was seen.</item>
    /// <item>tape_looked: player frames in which the infrared detector looked for the tape (an infrared image came with
    ///   the frame and the wand hand was inside it); tape_seen: of those, the frames in which it found the tape.
    ///   Both 0 without --ir-tip / --ir-record.</item>
    /// <item>wand_length: the wand length (hand to tape) the detector used at the end, meters with 2 decimals; 0 when
    ///   unknown or without infrared.</item>
    /// <item>spells: spell events the recognizer produced (sent as "spell"); fizzles: cast_fail events.</item>
    /// <item>file: the recording's path as given on the command line, or "-" when no file was kept. Always the last
    ///   field: everything after "file=" is the path, spaces included.</item>
    /// </list>
    /// Numbers are invariant culture (never a decimal comma).
    /// </summary>
    internal sealed class RecordSummary
    {
        public const string Prefix = "[summary]";

        /// <summary>The "file=" value when no recording was kept.</summary>
        public const string NoFile = "-";

        public long Frames { get; set; }
        public long PlayerFrames { get; set; }
        public long TapeSeen { get; set; }
        public long TapeLooked { get; set; }
        public float? WandLength { get; set; }
        public long Spells { get; set; }
        public long Fizzles { get; set; }

        /// <summary>The recording kept, or null when there is none.</summary>
        public string File { get; set; }

        /// <summary>Takes the counts from the pipeline after the loop ended; <paramref name="savedFrames"/> = the recorder's frame count.</summary>
        public void TakeFrom(BridgePipeline pipeline, long savedFrames)
        {
            Frames = savedFrames;
            if (pipeline == null)
                return;
            PlayerFrames = pipeline.PlayerFrames;
            Spells = pipeline.Spells;
            Fizzles = pipeline.CastFails;
            if (pipeline.IrTipLog != null)
            {
                TapeSeen = pipeline.IrTipLog.TotalFound;
                TapeLooked = pipeline.IrTipLog.TotalLooked;
            }
            WandLength = pipeline.IrTips?.WandLength;
        }

        public string Line()
        {
            string length = WandLength.HasValue && WandLength.Value > 0 && !float.IsNaN(WandLength.Value) && !float.IsInfinity(WandLength.Value)
                ? Invariant($"{WandLength.Value:0.00}")
                : "0";
            string file = string.IsNullOrEmpty(File) ? NoFile : File;
            return Invariant($"{Prefix} frames={Frames} player_frames={PlayerFrames} tape_seen={TapeSeen} tape_looked={TapeLooked} wand_length={length} spells={Spells} fizzles={Fizzles} file={file}");
        }
    }
}
