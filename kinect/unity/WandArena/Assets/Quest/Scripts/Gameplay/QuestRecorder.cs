using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace WandQuest
{
    /// <summary>
    /// Records the raw material of a video from inside the game (-quest-record &lt;dir&gt;, -quest-record-fps &lt;n&gt;):
    /// every rendered frame, the HUD included, as frame_000001.jpg, frame_000002.jpg, ..., when each frame was
    /// shown (frames.txt: name and seconds since the first frame), the game's sound (audio.wav) and the "[Quest]"
    /// log lines on the same clock (events.txt), for ffmpeg to put together (QUEST-README.md, "Recording a video"). A screen recording cannot do it on the laptop: Windows
    /// draws its "Activate Windows" mark over the game, and a full-screen D3D11 window cannot be captured alone.
    /// The game runs in real time at the video's frame rate (Application.targetFrameRate = fps): the quest times
    /// everything with Time.unscaledTime, which Time.captureFramerate does not slow down, so the frames cannot
    /// simply be taken at leisure. Each frame is copied on the GPU (ScreenCapture) and read back asynchronously,
    /// so the game never waits for the GPU, and encoded to JPG by a few threads of lower priority than the game's
    /// own (the encoding costs more CPU than the game: the game's threads must win). A frame that came late shows
    /// in frames.txt and in the summary line ("late"). The sound is what the AudioListener hears (QuestRecorderTap,
    /// added to the listener's GameObject). Each block of it is stamped when the mixer made it and laid into
    /// audio.wav at that moment of the video (silence before the first block and in a real gap, such as a scene
    /// reload), so the sound stays in sync with frames.txt from its first sample.
    /// Without -quest-record this object does not exist and nothing changes.
    /// </summary>
    public class QuestRecorder : MonoBehaviour
    {
        private const int JpgQuality = 95;
        private const int MaxReadbacks = 8;           // GPU readbacks not yet arrived
        private const int MaxEncodes = 64;            // frames (8 MB each) waiting for the JPG encoders
        private const int ProgressEveryFrames = 600;

        private static QuestRecorder instance;
        private static readonly ConcurrentQueue<Block> sound = new ConcurrentQueue<Block>();
        private static volatile bool hearing;         // the tap passes the sound on from the first frame
        private static volatile int soundChannels;

        private struct Readback
        {
            public AsyncGPUReadbackRequest request;
            public string path;
            public int width, height;
        }

        private struct Block
        {
            public long at;                           // Stopwatch ticks when the mixer made it
            public float[] data;
        }

        private struct Job
        {
            public byte[] bytes;
            public string path;
            public int width, height;
        }

        private string folder;
        private int fps, frames, late, readbackWaits, encodeWaits, failed;
        private RenderTexture grab;
        private bool flip;
        private readonly Queue<Readback> readbacks = new Queue<Readback>();
        private readonly ConcurrentBag<byte[]> buffers = new ConcurrentBag<byte[]>();
        private BlockingCollection<Job> jobs;
        private Thread[] encoders;
        private int encoded;                          // frames written
        private long encodeTicks;
        private string writeError;                    // the first failure on a worker thread
        private bool writeErrorLogged;
        private StreamWriter timeline, events;
        private double firstFrameAt = -1.0, lastFrameAt, maxGap;
        private float startedReal, lastProgressReal;

        private FileStream wav;
        private int sampleRate, wavChannels;
        private long soundFrames, paddedFrames;
        private long zeroTicks;                       // Stopwatch ticks at the start of the first frame (video time 0)
        private byte[] pcm = new byte[0];
        private AudioListener tapped;

        private bool stopped;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            hearing = false;
            while (sound.TryDequeue(out _)) { }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Create()
        {
            if (instance != null || string.IsNullOrEmpty(QuestCommandLine.Record)) return;
            var go = new GameObject(nameof(QuestRecorder));
            DontDestroyOnLoad(go);                    // the quest reloads its scene on every restart
            instance = go.AddComponent<QuestRecorder>();
        }

        /// <summary>Called by QuestRecorderTap on the audio thread with what the listener hears.</summary>
        internal static void Hear(float[] data, int channels)
        {
            if (!hearing) return;
            soundChannels = channels;
            var copy = new float[data.Length];
            Array.Copy(data, copy, data.Length);
            sound.Enqueue(new Block { at = Stopwatch.GetTimestamp(), data = copy });
        }

        private void Awake()
        {
            folder = QuestCommandLine.Record;
            fps = QuestCommandLine.RecordFps;
            // On Direct3D the copy of the screen lies upside down in memory; the JPG encoder expects Unity's order.
            flip = SystemInfo.graphicsUVStartsAtTop;
            try
            {
                Directory.CreateDirectory(folder);
                timeline = new StreamWriter(Path.Combine(folder, "frames.txt"), false, new UTF8Encoding(false));
                events = new StreamWriter(Path.Combine(folder, "events.txt"), false, new UTF8Encoding(false));
                sampleRate = AudioSettings.outputSampleRate;
                wav = new FileStream(Path.Combine(folder, "audio.wav"), FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16);
                wav.Write(new byte[44], 0, 44);       // the header is written at the end, with the length
            }
            catch (Exception e)
            {
                Debug.LogError("[Quest] RECORD cannot write into " + folder + ": " + e.Message + " (not recording)");
                stopped = true;
                enabled = false;
                return;
            }
            jobs = new BlockingCollection<Job>(MaxEncodes);
            encoders = new Thread[Mathf.Clamp(SystemInfo.processorCount - 2, 2, 6)];
            for (int i = 0; i < encoders.Length; i++)
            {
                encoders[i] = new Thread(EncodeLoop) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "QuestRecorder JPG " + i };
                encoders[i].Start();
            }
            Application.logMessageReceived += OnLog;
            startedReal = Time.realtimeSinceStartup;
            lastProgressReal = startedReal;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] RECORD on: {0} fps, JPG frames + frames.txt + audio.wav into {1}", fps, folder));
            StartCoroutine(Record());
        }

        private IEnumerator Record()
        {
            var endOfFrame = new WaitForEndOfFrame();
            while (!stopped)
            {
                yield return endOfFrame;              // the frame is finished, the HUD drawn over it
                if (stopped) yield break;
                // ArenaBootstrap sets 60 (or no limit with -arena-fps-log) when a scene starts: the video's rate wins.
                if (Application.targetFrameRate != fps) Application.targetFrameRate = fps;
                Tap();
                Grab();
                Collect(false);
                WriteSound();
                if (frames % ProgressEveryFrames == 0) LogProgress();
            }
        }

        private void OnApplicationQuit()
        {
            Stop();
        }

        private void OnDestroy()
        {
            Stop();
            if (instance == this) instance = null;
        }

        // ---------------------------------------------------------------- pictures

        private void Grab()
        {
            int width = Screen.width, height = Screen.height;
            if (grab == null || grab.width != width || grab.height != height)
            {
                if (grab != null)
                {
                    Debug.LogWarning(string.Format(CultureInfo.InvariantCulture, "[Quest] RECORD: the screen changed from {0}x{1} to {2}x{3} at frame {4}",
                                                   grab.width, grab.height, width, height, frames + 1));
                    Destroy(grab);
                }
                else
                {
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] RECORD: frames are {0}x{1}{2}", width, height, flip ? " (flipped on the GPU's side)" : ""));
                }
                grab = new RenderTexture(width, height, 0);
                grab.Create();
            }
            while (readbacks.Count >= MaxReadbacks)
            {
                readbackWaits++;
                readbacks.Peek().request.WaitForCompletion();
                Collect(false);
            }
            ScreenCapture.CaptureScreenshotIntoRenderTexture(grab);
            AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(grab, 0, TextureFormat.RGBA32);

            double now = Time.unscaledTimeAsDouble;
            if (firstFrameAt < 0.0)
            {
                firstFrameAt = now;
                // Time.unscaledTime is the time the frame started: video time 0 on the Stopwatch's clock.
                zeroTicks = Stopwatch.GetTimestamp() - (long)((Time.realtimeSinceStartupAsDouble - now) * Stopwatch.Frequency);
                hearing = true;                       // the sound file starts with the first frame
            }
            else
            {
                double gap = now - lastFrameAt;
                if (gap > 1.5 / fps) late++;
                if (gap > maxGap) maxGap = gap;
            }
            lastFrameAt = now;
            string name = string.Format(CultureInfo.InvariantCulture, "frame_{0:000000}.jpg", ++frames);
            timeline.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0} {1:0.000000}", name, now - firstFrameAt));
            readbacks.Enqueue(new Readback { request = request, path = Path.Combine(folder, name), width = width, height = height });
        }

        /// <summary>Hands the frames whose readback has arrived to the thread pool (all of them: wait).</summary>
        private void Collect(bool wait)
        {
            while (readbacks.Count > 0)
            {
                Readback r = readbacks.Peek();
                if (!r.request.done)
                {
                    if (!wait) return;
                    r.request.WaitForCompletion();
                }
                readbacks.Dequeue();
                if (r.request.hasError)
                {
                    if (failed++ == 0) Debug.LogError("[Quest] RECORD: the GPU readback of " + r.path + " failed");
                    continue;
                }
                NativeArray<byte> data = r.request.GetData<byte>();
                if (!buffers.TryTake(out byte[] bytes) || bytes.Length != data.Length) bytes = new byte[data.Length];
                data.CopyTo(bytes);
                var job = new Job { bytes = bytes, path = r.path, width = r.width, height = r.height };
                if (!jobs.TryAdd(job))
                {
                    encodeWaits++;                    // the encoders are behind by MaxEncodes frames: this frame will be late
                    jobs.Add(job);
                }
            }
            if (writeError != null && !writeErrorLogged)
            {
                writeErrorLogged = true;
                Debug.LogError("[Quest] RECORD: a frame could not be saved: " + writeError);
            }
        }

        // One encoder thread: takes frames until Stop says there are no more.
        private void EncodeLoop()
        {
            foreach (Job job in jobs.GetConsumingEnumerable())
            {
                Stopwatch watch = Stopwatch.StartNew();
                try
                {
                    if (flip) FlipRows(job.bytes, job.width * 4, job.height);
                    File.WriteAllBytes(job.path, ImageConversion.EncodeArrayToJPG(job.bytes, GraphicsFormat.R8G8B8A8_SRGB, (uint)job.width, (uint)job.height, 0, JpgQuality));
                    Interlocked.Increment(ref encoded);
                }
                catch (Exception e)
                {
                    Interlocked.CompareExchange(ref writeError, job.path + ": " + e.Message, null);
                }
                finally
                {
                    Interlocked.Add(ref encodeTicks, watch.ElapsedTicks);
                    buffers.Add(job.bytes);
                }
            }
        }

        private static void FlipRows(byte[] bytes, int stride, int rows)
        {
            var row = new byte[stride];
            for (int top = 0, bottom = rows - 1; top < bottom; top++, bottom--)
            {
                Buffer.BlockCopy(bytes, top * stride, row, 0, stride);
                Buffer.BlockCopy(bytes, bottom * stride, bytes, top * stride, stride);
                Buffer.BlockCopy(row, 0, bytes, bottom * stride, stride);
            }
        }

        // ---------------------------------------------------------------- sound

        /// <summary>Puts the tap on the scene's AudioListener (again after a scene load brought a new one).</summary>
        private void Tap()
        {
            if (tapped != null && tapped.isActiveAndEnabled) return;
            tapped = FindAnyObjectByType<AudioListener>();
            if (tapped != null && tapped.GetComponent<QuestRecorderTap>() == null) tapped.gameObject.AddComponent<QuestRecorderTap>();
        }

        /// <summary>Writes what the tap heard since the last frame into audio.wav (16-bit PCM).</summary>
        private void WriteSound()
        {
            if (wav == null) return;
            while (sound.TryDequeue(out Block next))
            {
                float[] block = next.data;
                int channels = soundChannels;
                if (wavChannels == 0) wavChannels = channels;
                if (channels != wavChannels) continue;    // the device changed its layout: keep the file consistent
                int length = block.Length / Math.Max(1, channels);
                // Where this block belongs on the video's clock. Blocks come in a steady stream with some jitter;
                // only the start and a real gap (over four blocks) are filled with silence.
                long due = (long)((next.at - zeroTicks) / (double)Stopwatch.Frequency * sampleRate) - length;
                long gap = due - soundFrames;
                if (gap > (soundFrames == 0 ? 0 : 4L * length))
                {
                    if (!Pad(gap * channels)) return;
                    paddedFrames += gap;
                }
                int bytes = block.Length * 2;
                if (pcm.Length < bytes) pcm = new byte[bytes];
                for (int i = 0; i < block.Length; i++)
                {
                    short s = (short)Mathf.RoundToInt(Mathf.Clamp(block[i], -1f, 1f) * 32767f);
                    pcm[2 * i] = (byte)s;
                    pcm[2 * i + 1] = (byte)(s >> 8);
                }
                try
                {
                    wav.Write(pcm, 0, bytes);
                    soundFrames += length;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Quest] RECORD: the sound stopped: " + e.Message);
                    CloseWav();
                    return;
                }
            }
        }

        /// <summary>Writes 'samples' samples of silence (all channels counted) into audio.wav.</summary>
        private bool Pad(long samples)
        {
            try
            {
                var zeros = new byte[Math.Min(samples * 2, 1 << 16)];
                for (long left = samples * 2; left > 0; left -= zeros.Length) wav.Write(zeros, 0, (int)Math.Min(left, zeros.Length));
                soundFrames += samples / Math.Max(1, wavChannels);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Quest] RECORD: the sound stopped: " + e.Message);
                CloseWav();
                return false;
            }
        }

        /// <summary>Writes the WAV header now that the length is known, and closes the file.</summary>
        private void CloseWav()
        {
            if (wav == null) return;
            int channels = Math.Max(1, wavChannels == 0 ? 2 : wavChannels);
            try
            {
                long data = soundFrames * channels * 2;
                var header = new MemoryStream(44);
                using (var w = new BinaryWriter(header, Encoding.ASCII))
                {
                    w.Write(Encoding.ASCII.GetBytes("RIFF"));
                    w.Write((int)(36 + data));
                    w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                    w.Write(16);
                    w.Write((short)1);                // PCM
                    w.Write((short)channels);
                    w.Write(sampleRate);
                    w.Write(sampleRate * channels * 2);
                    w.Write((short)(channels * 2));
                    w.Write((short)16);
                    w.Write(Encoding.ASCII.GetBytes("data"));
                    w.Write((int)data);
                    w.Flush();
                    wav.Seek(0, SeekOrigin.Begin);
                    wav.Write(header.ToArray(), 0, 44);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Quest] RECORD: audio.wav may be broken: " + e.Message);
            }
            finally
            {
                wav.Dispose();
                wav = null;
            }
        }

        // ---------------------------------------------------------------- the end

        // The quest's own log lines on the video's clock: when each spell, camera move and victory happened.
        private void OnLog(string message, string stackTrace, LogType type)
        {
            if (events == null || firstFrameAt < 0.0 || message == null || !message.StartsWith("[Quest]") || message.StartsWith("[Quest] RECORD")) return;
            events.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0:0.000} {1}", Time.unscaledTimeAsDouble - firstFrameAt, message));
        }

        private void LogProgress()
        {
            float now = Time.realtimeSinceStartup;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[Quest] RECORD {0} frames ({1:0.0} s), {2:0.0} frames a second, {3} late so far, encoding {4:0} ms a frame, {5} waiting",
                frames, lastFrameAt - firstFrameAt, ProgressEveryFrames / Mathf.Max(0.001f, now - lastProgressReal), late,
                EncodeMilliseconds(), jobs.Count));
            lastProgressReal = now;
        }

        private double EncodeMilliseconds()
        {
            int n = Volatile.Read(ref encoded);
            return n > 0 ? Interlocked.Read(ref encodeTicks) * 1000.0 / Stopwatch.Frequency / n : 0.0;
        }

        private void Stop()
        {
            if (stopped || folder == null) return;
            stopped = true;
            hearing = false;
            Application.logMessageReceived -= OnLog;
            Collect(true);
            jobs.CompleteAdding();
            foreach (Thread encoder in encoders) encoder.Join(TimeSpan.FromSeconds(60));
            WriteSound();
            CloseWav();
            if (timeline != null) timeline.Dispose();
            if (events != null) events.Dispose();
            timeline = events = null;
            if (grab != null) Destroy(grab);
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[Quest] RECORD done: {0} frames over {1:0.00} s ({2:0.00} fps), {3} late (longest gap {4:0} ms), {5} written, {6} failed readbacks, " +
                "encoding {7:0} ms a frame, waits: {8} readback / {9} encode; sound {10:0.00} s ({11} ch, {12} Hz, {14:0.00} s of it silence laid in); errors: {13}",
                frames, lastFrameAt - firstFrameAt, frames > 1 ? (frames - 1) / Math.Max(1e-6, lastFrameAt - firstFrameAt) : 0.0, late, maxGap * 1000.0,
                Volatile.Read(ref encoded), failed, EncodeMilliseconds(), readbackWaits, encodeWaits,
                sampleRate > 0 ? soundFrames / (double)sampleRate : 0.0, wavChannels, sampleRate, writeError ?? "none",
                sampleRate > 0 ? paddedFrames / (double)sampleRate : 0.0));
        }
    }
}
