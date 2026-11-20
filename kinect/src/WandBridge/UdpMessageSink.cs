using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Wand;

namespace WandBridge
{
    /// <summary>
    /// Sends every protocol message as one UDP datagram (UTF-8 JSON) to Unity.
    /// UDP is fire-and-forget: if Unity is not running, or the network is down, the messages are simply
    /// lost. Send never throws, so a network problem can never stop the bridge; only the first error is
    /// logged (the rest are counted) to keep the console readable.
    /// </summary>
    internal sealed class UdpMessageSink : IMessageSink
    {
        private readonly UdpClient _client;
        private readonly IPEndPoint _target;
        private readonly Action<string> _log;

        /// <summary>Resolves <paramref name="host"/> (an IP address or a host name) once, here.</summary>
        public UdpMessageSink(string host, int port, Action<string> log)
        {
            _log = log ?? (_ => { });
            _target = new IPEndPoint(Resolve(host), port);
            _client = new UdpClient(_target.AddressFamily);
            _client.EnableBroadcast = true; // allows e.g. --host 192.168.1.255
        }

        public string Target => _target.ToString();
        public long Sent { get; private set; }
        public long Errors { get; private set; }

        public void Send(string json)
        {
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                _client.Send(bytes, bytes.Length, _target);
                Sent++;
            }
            catch (Exception ex)
            {
                Errors++;
                if (Errors == 1)
                    _log("UDP: sending to " + _target + " failed (" + ex.Message + "). Further errors are only counted.");
            }
        }

        public void Dispose() => _client.Dispose();

        private static IPAddress Resolve(string host)
        {
            // An empty name would resolve to this PC's own (first) network address, not to 127.0.0.1.
            if (string.IsNullOrWhiteSpace(host))
                throw new UsageException("--host needs an IP address or a host name, e.g. 127.0.0.1");
            if (IPAddress.TryParse(host, out IPAddress address))
                return address;
            try
            {
                IPAddress[] addresses = Dns.GetHostAddresses(host);
                // Unity's UDP receivers usually listen on IPv4.
                return addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)
                       ?? addresses.First();
            }
            catch (Exception ex)
            {
                throw new UsageException("cannot resolve --host '" + host + "': " + ex.Message);
            }
        }
    }

    /// <summary>--verbose: prints the messages that are sent. Wand messages (30 per second) only with --verbose-wand.</summary>
    internal sealed class ConsoleMessageSink : IMessageSink
    {
        private readonly ConsoleOutput _console;
        private readonly bool _includeWand;

        public ConsoleMessageSink(ConsoleOutput console, bool includeWand)
        {
            _console = console;
            _includeWand = includeWand;
        }

        public void Send(string json)
        {
            if (!_includeWand && json.StartsWith("{\"type\":\"wand\"", StringComparison.Ordinal))
                return;
            _console.Line("  > " + json);
        }

        public void Dispose() { }
    }
}
