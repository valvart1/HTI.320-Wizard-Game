using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// listen : a debugging stand-in for Unity. Receives the bridge's UDP datagrams, prints each one and
    /// at the end counts them by type and reports gaps in "seq" (lost or reordered datagrams).
    /// Do not run it while Unity listens on the same port.
    /// </summary>
    internal static class ListenCommand
    {
        public static int Run(CommandLine cmd, CancellationToken token)
        {
            int port = cmd.GetInt("port", LiveCommands.DefaultPort, 1, 65535);
            double? seconds = cmd.GetSeconds();
            var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            long total = 0, seqGaps = 0, lastSeq = -1;

            UdpClient udp;
            try
            {
                udp = new UdpClient(new IPEndPoint(IPAddress.Any, port));
            }
            catch (SocketException ex)
            {
                Console.Error.WriteLine("error: cannot listen on UDP port " + port + " (" + ex.Message + "). Is Unity or another listener running?");
                return 1;
            }

            using (udp)
            {
                udp.Client.ReceiveTimeout = 200; // ms, so Ctrl+C and --seconds are noticed
                Console.WriteLine("Listening on UDP port " + port + (seconds.HasValue ? Invariant($" for {seconds.Value:0.#} s") : " (Ctrl+C to stop)") + "...");
                var clock = Stopwatch.StartNew();
                while (!token.IsCancellationRequested && (!seconds.HasValue || clock.Elapsed.TotalSeconds < seconds.Value))
                {
                    byte[] data;
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    try
                    {
                        data = udp.Receive(ref from);
                    }
                    catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut || ex.SocketErrorCode == SocketError.ConnectionReset)
                    {
                        continue;
                    }

                    string text = Encoding.UTF8.GetString(data);
                    Console.WriteLine(text);
                    total++;
                    string type = StringField(text, "type") ?? "(no type)";
                    counts[type] = counts.TryGetValue(type, out int n) ? n + 1 : 1;
                    long seq = NumberField(text, "seq");
                    if (lastSeq >= 0 && seq != lastSeq + 1)
                        seqGaps++;
                    lastSeq = seq;
                }
            }

            var parts = new List<string>();
            foreach (var pair in counts)
                parts.Add(pair.Key + " " + pair.Value);
            Console.WriteLine(Invariant($"Received {total} messages") + (parts.Count > 0 ? ": " + string.Join(", ", parts) : "") + Invariant($". seq gaps: {seqGaps}."));
            return 0;
        }

        // Just enough JSON reading for the summary (the bridge writes "name":value without spaces).
        private static string StringField(string json, string name)
        {
            string key = "\"" + name + "\":\"";
            int start = json.IndexOf(key, StringComparison.Ordinal);
            if (start < 0) return null;
            start += key.Length;
            int end = json.IndexOf('"', start);
            return end < 0 ? null : json.Substring(start, end - start);
        }

        private static long NumberField(string json, string name)
        {
            string key = "\"" + name + "\":";
            int start = json.IndexOf(key, StringComparison.Ordinal);
            if (start < 0) return -1;
            start += key.Length;
            int end = start;
            while (end < json.Length && char.IsDigit(json[end])) end++;
            return long.TryParse(json.Substring(start, end - start), NumberStyles.None, CultureInfo.InvariantCulture, out long value) ? value : -1;
        }
    }
}
