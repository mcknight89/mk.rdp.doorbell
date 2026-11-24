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

            var settings = new GatewaySettings
            {
                ListenAddress = "127.0.0.1",
                ListenPort = 0,
                RdpHost = "127.0.0.1",
                RdpPort = ((IPEndPoint)_rdp.LocalEndpoint).Port,
                Usernames = [.. usernames],
                FirstPacketTimeout = TimeSpan.FromSeconds(2),
                AnswerTimeout = TimeSpan.FromSeconds(1)
            };

            Approver = new StubApprover { Answer = answer };
            AccessLog = new AccessLog(Path.Combine(_folder, "access.log"));
            Gateway = new Gateway(settings, Approver, AccessLog, NullLogger<Gateway>.Instance);
            Gateway.Start();
            _ = Gateway.RunAsync(_stop.Token);
        }

        public Gateway Gateway { get; }

        public StubApprover Approver { get; }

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

    public class StubApprover : IApprover
    {
        private int _asked;

        public bool? Answer { get; set; }

        public int Asked => _asked;

        public async Task<bool> ApproveAsync(IPAddress address, string? username, CancellationToken token)
        {
            Interlocked.Increment(ref _asked);

            if (Answer is bool answer)
                return answer;

            await Task.Delay(Timeout.Infinite, token);
            return false;
        }
    }
}
