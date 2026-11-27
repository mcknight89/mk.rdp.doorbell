using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;

namespace mk.rdp.doorbell.core
{
    // remote desktop also talks udp on the same port, which is what makes it smooth; only addresses already let in may use it
    public class UdpRelay
    {
        // stops windows ending a udp receive when an earlier send got "port unreachable" back
        private const int IgnoreConnectionReset = -1744830452;
        private static readonly TimeSpan Idle = TimeSpan.FromMinutes(2);

        private readonly LiveSettings _live;
        private readonly Func<IPAddress, bool> _allowed;
        private readonly ILogger<UdpRelay> _logger;
        private readonly ConcurrentDictionary<IPEndPoint, Flow> _flows = new();
        private UdpClient? _listener;

        public UdpRelay(LiveSettings live, Func<IPAddress, bool> allowed, ILogger<UdpRelay> logger)
        {
            _live = live;
            _allowed = allowed;
            _logger = logger;
        }

        public int Port { get; private set; }

        // datagrams relayed for an address so far: from the client, and back to it
        public (long In, long Out) Counts(IPAddress address)
        {
            var key = AddressRange.Normal(address);
            long sent = 0, back = 0;
            foreach (var (client, flow) in _flows)
            {
                if (!AddressRange.Normal(client.Address).Equals(key))
                    continue;

                sent += Interlocked.Read(ref flow.In);
                back += Interlocked.Read(ref flow.Out);
            }

            return (sent, back);
        }

        private GatewaySettings Settings => _live.Current.Gateway;

        public void Start(int port)
        {
            _listener = new UdpClient(new IPEndPoint(IPAddress.Parse(Settings.ListenAddress), port));
            if (OperatingSystem.IsWindows())
                _listener.Client.IOControl(IgnoreConnectionReset, [0, 0, 0, 0], null);

            Port = ((IPEndPoint)_listener.Client.LocalEndPoint!).Port;
        }

        public async Task RunAsync(CancellationToken token)
        {
            if (_listener == null)
                throw new InvalidOperationException("Start the relay before running it");

            _ = SweepAsync(token);
            try
            {
                while (!token.IsCancellationRequested)
                {
                    UdpReceiveResult received;
                    try
                    {
                        received = await _listener.ReceiveAsync(token);
                    }
                    catch (SocketException)
                    {
                        continue;
                    }

                    if (!_allowed(received.RemoteEndPoint.Address))
                        continue;

                    var flow = _flows.GetOrAdd(received.RemoteEndPoint, x => Open(x, token));
                    flow.LastSeen = DateTime.UtcNow;
                    await flow.Server.SendAsync(received.Buffer, token);
                    Interlocked.Increment(ref flow.In);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            finally
            {
                foreach (var flow in _flows.Values)
                    flow.Dispose();

                _listener.Dispose();
            }
        }

        // one socket towards remote desktop per client, so replies find their way back
        private Flow Open(IPEndPoint client, CancellationToken token)
        {
            var server = new UdpClient();
            server.Connect(Settings.RdpHost, Settings.RdpPort);

            var flow = new Flow(server);
            _ = ReturnAsync(client, flow, token);
            return flow;
        }

        private async Task ReturnAsync(IPEndPoint client, Flow flow, CancellationToken token)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(token, flow.Closed.Token);
            try
            {
                while (true)
                {
                    var reply = await flow.Server.ReceiveAsync(stop.Token);
                    flow.LastSeen = DateTime.UtcNow;
                    await _listener!.SendAsync(reply.Buffer, client, stop.Token);
                    Interlocked.Increment(ref flow.Out);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
            {
            }
            catch (SocketException e)
            {
                _logger.LogWarning(e, "UDP back to {Client} stopped", client);
            }
        }

        private async Task SweepAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                foreach (var (client, flow) in _flows)
                {
                    if (DateTime.UtcNow - flow.LastSeen > Idle && _flows.TryRemove(client, out _))
                        flow.Dispose();
                }
            }
        }

        private sealed class Flow : IDisposable
        {
            public Flow(UdpClient server)
            {
                Server = server;
            }

            public UdpClient Server { get; }

            public CancellationTokenSource Closed { get; } = new();

            public DateTime LastSeen { get; set; } = DateTime.UtcNow;

            public long In;

            public long Out;

            public void Dispose()
            {
                Closed.Cancel();
                Server.Dispose();
            }
        }
    }
}
