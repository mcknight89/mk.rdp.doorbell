using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using mk.rdp.doorbell.core;
using Xunit;

namespace mk.rdp.doorbell.tests
{
    public sealed class UdpRelayTests : IDisposable
    {
        private readonly UdpClient _rdp = new(new IPEndPoint(IPAddress.Loopback, 0));
        private readonly CancellationTokenSource _stop = new();

        public UdpRelayTests()
        {
            _ = EchoAsync();
        }

        [Fact]
        public async Task PassesUdpBothWaysForAnAddressThatsLetIn()
        {
            var relay = Relay(_ => true);
            using var client = new UdpClient();
            client.Connect(IPAddress.Loopback, relay.Port);

            await client.SendAsync("hello"u8.ToArray());
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var reply = await client.ReceiveAsync(cts.Token);

            Assert.Equal("hello"u8.ToArray(), reply.Buffer);
            Assert.Equal((1, 1), relay.Counts(IPAddress.Loopback));
        }

        [Fact]
        public async Task IgnoresAnyoneElse()
        {
            var relay = Relay(_ => false);
            using var client = new UdpClient();
            client.Connect(IPAddress.Loopback, relay.Port);

            await client.SendAsync("hello"u8.ToArray());
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await client.ReceiveAsync(cts.Token));
        }

        private UdpRelay Relay(Func<IPAddress, bool> allowed)
        {
            var settings = new DoorbellSettings
            {
                Gateway = new GatewaySettings { ListenAddress = "127.0.0.1", RdpHost = "127.0.0.1", RdpPort = ((IPEndPoint)_rdp.Client.LocalEndPoint!).Port }
            };

            var relay = new UdpRelay(new LiveSettings(settings), allowed, NullLogger<UdpRelay>.Instance);
            relay.Start(0);
            _ = relay.RunAsync(_stop.Token);
            return relay;
        }

        // stands in for remote desktop's udp side
        private async Task EchoAsync()
        {
            try
            {
                while (true)
                {
                    var received = await _rdp.ReceiveAsync(_stop.Token);
                    await _rdp.SendAsync(received.Buffer, received.RemoteEndPoint, _stop.Token);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException)
            {
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _rdp.Dispose();
        }
    }
}
