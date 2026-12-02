using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.tests
{
    public sealed class TestGateway : IDisposable
    {
        private readonly TcpListener _rdp;
        private readonly CancellationTokenSource _stop = new();
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "rdp-doorbell-tests", Guid.NewGuid().ToString("N"));

        public TestGateway(bool? answer, params string[] usernames)
        {
            _rdp = new TcpListener(IPAddress.Loopback, 0);
            _rdp.Start();

            var settings = new DoorbellSettings
            {
                Gateway = new GatewaySettings
                {
                    ListenAddress = "127.0.0.1",
                    ListenPort = 0,
                    RdpHost = "127.0.0.1",
                    RdpPort = ((IPEndPoint)_rdp.LocalEndpoint).Port,
                    FirstPacketTimeout = TimeSpan.FromSeconds(2),
                    AnswerTimeout = TimeSpan.FromSeconds(1)
                },
                KeepOutUnknownUsernames = usernames.Length > 0,
                People = [new Person { Name = "Mike", Usernames = [.. usernames] }]
            };

            Live = new LiveSettings(settings);
            Approver = new StubAsker { Answer = answer };
            AccessLog = new AccessLog(Path.Combine(_folder, "access.log"));
            Remembered = new RememberedApprovals(Path.Combine(_folder, "approvals.json"));
            Gateway = new Gateway(Live, Approver, Blocklist, Sessions, Remembered, AccessLog, NullLogger<Gateway>.Instance);
            Gateway.Start();
            _ = Gateway.RunAsync(_stop.Token);
        }

        public Gateway Gateway { get; }

        public LiveSettings Live { get; }

        public GatewaySettings Settings => Live.Current.Gateway;

        // the way the app's saves reach the service
        public void Change(Action<DoorbellSettings> change)
        {
            change(Live.Current);
            Live.Apply(Live.Current);
        }

        public StubAsker Approver { get; }

        public StubBlocklist Blocklist { get; } = new();

        public ActiveSessions Sessions { get; } = new();

        public RememberedApprovals Remembered { get; }

        public AccessLog AccessLog { get; }

        public bool RdpWasReached => _rdp.Pending();

        public async Task<TcpClient> KnockAsync(byte[] firstPacket)
        {
            var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, Gateway.Port);
            await client.GetStream().WriteAsync(firstPacket);
            return client;
        }

        public async Task<TcpClient> AcceptRdpAsync()
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            return await _rdp.AcceptTcpClientAsync(cts.Token);
        }

        public static async Task<bool> IsDroppedAsync(TcpClient client)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            try
            {
                return await client.GetStream().ReadAsync(new byte[1], cts.Token) == 0;
            }
            catch (IOException)
            {
                return true;
            }
        }

        public async Task<List<AccessOutcome>> OutcomesAsync(int count)
        {
            for (var i = 0; i < 50; i++)
            {
                var entries = AccessLog.Read();
                if (entries.Count >= count)
                    return entries.Select(x => x.Outcome).ToList();

                await Task.Delay(100);
            }

            return AccessLog.Read().Select(x => x.Outcome).ToList();
        }

        public void Dispose()
        {
            _stop.Cancel();
            _rdp.Stop();
            _stop.Dispose();

            // the gateway can still be writing its last entry
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
            }
        }
    }

    public class StubBlocklist : IBlocklist
    {
        public HashSet<IPAddress> Listed { get; } = [];

        public string? Find(IPAddress address)
        {
            return Listed.Contains(address) ? "Test list" : null;
        }
    }

    public class StubAsker : IAsker
    {
        private int _asked;

        public bool? Answer { get; set; }

        public int Asked => _asked;

        public bool Fails { get; set; }

        public TimeSpan Delay { get; set; }

        public async Task<Answer> AskAsync(IPAddress address, string? username, List<string> problems, CancellationToken token, List<string>? sent = null)
        {
            Interlocked.Increment(ref _asked);
            await Task.Delay(Delay, token);

            if (Fails)
                throw new HttpRequestException("ntfy is down");

            if (Answer is bool answer)
                return new Answer(answer, "Mike (stub)");

            await Task.Delay(Timeout.Infinite, token);
            return new Answer(false, "Mike (stub)");
        }
    }
}
