using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Wand.Core
{
    /// <summary>
    /// Reads a wand recording (format: kinect/RECORDING.md). The constructor checks the header and
    /// reads the metadata; <see cref="ReadFrames"/> then streams the frames.
    /// <para>
    /// A garbled or cut-off LAST line (the usual result of an interrupted recording) is skipped and
    /// reported through <see cref="TruncatedLastLine"/>. A bad line anywhere else, or a wrong
    /// header, throws <see cref="InvalidDataException"/> naming the problem.
    /// </para>
    /// </summary>
    public sealed class RecordingReader : IDisposable
    {
        private readonly TextReader _reader;
        private readonly bool _leaveOpen;
        private readonly Dictionary<string, string> _metadata = new Dictionary<string, string>();
        private int _lineNumber;
        private string _firstFrameLine;   // read while scanning the metadata
        private int _firstFrameLineNumber;
        private bool _framesStarted;

        public RecordingReader(string path)
            : this(new StreamReader(path, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true), leaveOpen: false)
        {
        }

        /// <summary>Reads from <paramref name="reader"/>; it is disposed with this object unless <paramref name="leaveOpen"/>.</summary>
        public RecordingReader(TextReader reader, bool leaveOpen = false)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
            _leaveOpen = leaveOpen;
            try
            {
                ReadHeaderAndMetadata();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>The "# key=value" lines between the header and the first frame.</summary>
        public IReadOnlyDictionary<string, string> Metadata => _metadata;

        /// <summary>True when the last line could not be parsed and was skipped (set while reading frames).</summary>
        public bool TruncatedLastLine { get; private set; }

        /// <summary>
        /// The recorded frames in file order. Reads lazily from the underlying reader, so it can be
        /// enumerated only once (use <c>ReadFrames().ToList()</c> to keep them).
        /// </summary>
        public IEnumerable<SensorFrame> ReadFrames()
        {
            if (_framesStarted)
                throw new InvalidOperationException("ReadFrames can only be enumerated once per RecordingReader.");
            _framesStarted = true;
            return ReadFramesLazily();
        }

        public void Dispose()
        {
            if (!_leaveOpen)
                _reader.Dispose();
        }

        private IEnumerable<SensorFrame> ReadFramesLazily()
        {
            string line = _firstFrameLine;
            int number = _firstFrameLineNumber;
            while (line != null)
            {
                // Look one line ahead: only the very last line may be broken.
                string next = NextFrameLine(out int nextNumber);
                if (RecordingFormat.TryParseFrame(line, out SensorFrame frame, out string error))
                {
                    yield return frame;
                }
                else if (next == null)
                {
                    TruncatedLastLine = true;
                    yield break;
                }
                else
                {
                    throw new InvalidDataException("Recording line " + number + ": " + error);
                }
                line = next;
                number = nextNumber;
            }
        }

        private void ReadHeaderAndMetadata()
        {
            string header = _reader.ReadLine();
            _lineNumber = 1;
            if (header == null)
                throw new InvalidDataException("Not a wand recording: the file is empty (expected first line '" + RecordingFormat.Header + "').");

            header = header.TrimStart('\uFEFF').TrimEnd();
            if (header != RecordingFormat.Header)
                throw new InvalidDataException("Not a wand recording (or an unsupported version): the first line must be '"
                                               + RecordingFormat.Header + "' but it is '" + Shorten(header) + "'.");

            string line;
            while ((line = _reader.ReadLine()) != null)
            {
                _lineNumber++;
                string trimmed = line.Trim();
                if (trimmed.Length == 0)
                    continue;
                if (trimmed[0] != '#')
                {
                    _firstFrameLine = line;
                    _firstFrameLineNumber = _lineNumber;
                    return;
                }

                // "# key=value"; a '#' line without '=' is just a comment.
                string body = trimmed.Substring(1);
                int eq = body.IndexOf('=');
                if (eq > 0)
                {
                    string key = body.Substring(0, eq).Trim();
                    if (key.Length > 0)
                        _metadata[key] = body.Substring(eq + 1).Trim();
                }
            }
        }

        /// <summary>Next non-blank, non-comment line, or null at the end of the file.</summary>
        private string NextFrameLine(out int number)
        {
            string line;
            while ((line = _reader.ReadLine()) != null)
            {
                _lineNumber++;
                string trimmed = line.Trim();
                if (trimmed.Length > 0 && trimmed[0] != '#')
                {
                    number = _lineNumber;
                    return line;
                }
            }
            number = _lineNumber;
            return null;
        }

        private static string Shorten(string text) => text.Length <= 40 ? text : text.Substring(0, 40) + "...";
    }
}
