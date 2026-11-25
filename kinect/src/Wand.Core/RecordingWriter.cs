using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Wand.Core.IrTip;

namespace Wand.Core
{
    /// <summary>
    /// Writes raw SensorFrames to a wand recording (format: kinect/RECORDING.md).
    /// The header and the "# key=value" metadata lines are written by the constructor, then one
    /// line per <see cref="Write"/>. Every line is flushed right away, so a recording that is
    /// interrupted (crash, Ctrl+C, power) loses at most the line being written.
    /// </summary>
    public sealed class RecordingWriter : IDisposable
    {
        private readonly TextWriter _writer;
        private readonly bool _leaveOpen;
        private bool _disposed;

        /// <summary>Creates (or overwrites) the file at <paramref name="path"/>; missing folders are created.</summary>
        public RecordingWriter(string path, IEnumerable<KeyValuePair<string, string>> metadata = null)
            : this(CreateFile(path), metadata, leaveOpen: false)
        {
        }

        /// <summary>Writes to <paramref name="writer"/>; it is disposed with this object unless <paramref name="leaveOpen"/>.</summary>
        public RecordingWriter(TextWriter writer, IEnumerable<KeyValuePair<string, string>> metadata = null, bool leaveOpen = false)
        {
            _writer = writer ?? throw new ArgumentNullException(nameof(writer));
            _leaveOpen = leaveOpen;

            try
            {
                WriteLine(RecordingFormat.Header);
                if (metadata != null)
                {
                    foreach (var pair in metadata)
                        WriteLine("# " + CheckKey(pair.Key) + "=" + OneLine(pair.Value));
                }
                _writer.Flush();
            }
            catch
            {
                Dispose(); // do not leave a file handle open on a bad metadata key
                throw;
            }
        }

        /// <summary>Number of frames written so far.</summary>
        public int FrameCount { get; private set; }

        public void Write(SensorFrame frame) => Write(frame, null);

        /// <summary>
        /// Writes <paramref name="frame"/> and, when <paramref name="tip"/> is not null, its infrared tip record on
        /// the next line (see <see cref="RecordingFormat"/>). Both go out in one write and one flush. With a null tip
        /// the output is exactly what <see cref="Write(SensorFrame)"/> writes.
        /// </summary>
        public void Write(SensorFrame frame, IrTipObservation? tip)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(RecordingWriter));
            string line = RecordingFormat.FormatFrame(frame);
            if (tip.HasValue)
                line += "\n" + RecordingFormat.FormatIrTip(tip.Value);
            WriteLine(line);
            _writer.Flush();
            FrameCount++;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _writer.Flush();
            if (!_leaveOpen)
                _writer.Dispose();
        }

        // Always "\n" so a recording is byte-identical on Windows and macOS.
        private void WriteLine(string line) => _writer.Write(line + "\n");

        private static TextWriter CreateFile(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("Recording path is empty", nameof(path));
            string folder = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);
            return new StreamWriter(path, false, new UTF8Encoding(false));
        }

        private static string CheckKey(string key)
        {
            string trimmed = key?.Trim() ?? "";
            if (trimmed.Length == 0 || trimmed.IndexOfAny(new[] { '=', '\r', '\n' }) >= 0)
                throw new ArgumentException("Metadata key must be non-empty and contain no '=' or line breaks: '" + key + "'");
            return trimmed;
        }

        private static string OneLine(string value) =>
            (value ?? "").Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
    }
}
