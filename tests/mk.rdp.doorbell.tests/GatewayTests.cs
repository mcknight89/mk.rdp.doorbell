using mk.rdp.doorbell.core;
using Xunit;

namespace mk.rdp.doorbell.tests
{
    public class GatewayTests
    {
        [Fact]
        public async Task PassesTheConnectionThroughWhenApproved()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");
            var first = ConnectionRequestTests.FromMstsc();

            using var client = await gateway.KnockAsync(first);
            using var rdp = await gateway.AcceptRdpAsync();

            var received = new byte[first.Length];
            await rdp.GetStream().ReadExactlyAsync(received);
            Assert.Equal(first, received);

            await rdp.GetStream().WriteAsync("hi"u8.ToArray());
            var reply = new byte[2];
            await client.GetStream().ReadExactlyAsync(reply);
            Assert.Equal("hi"u8.ToArray(), reply);

            Assert.Equal(1, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.Approved], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task DropsUnknownUsernamesWithoutAsking()
        {
            using var gateway = new TestGateway(true, "mike");

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());

            Assert.True(await TestGateway.IsDroppedAsync(client));
            Assert.Equal(0, gateway.Approver.Asked);
            Assert.False(gateway.RdpWasReached);
            Assert.Equal([AccessOutcome.UnknownUsername], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task AsksWhenMstscSendsNoUsername()
        {
            using var gateway = new TestGateway(true, "mike");
            var first = ConnectionRequestTests.Packet("", [0x01, 0x00, 0x08, 0x00, 0x0B, 0x00, 0x00, 0x00]);

            using var client = await gateway.KnockAsync(first);
            using var rdp = await gateway.AcceptRdpAsync();

            Assert.Equal(1, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.Approved], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task AsksAboutEveryoneWhenNoUsernamesAreListed()
        {
            using var gateway = new TestGateway(true);

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var rdp = await gateway.AcceptRdpAsync();

            Assert.Equal(1, gateway.Approver.Asked);
        }

        [Fact]
        public async Task DropsAnythingThatIsNotRdp()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");

            using var client = await gateway.KnockAsync("GET / HTTP/1.1\r\n\r\n"u8.ToArray());

            Assert.True(await TestGateway.IsDroppedAsync(client));
            Assert.Equal(0, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.NotRdp], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task DropsTheConnectionWhenDenied()
        {
            using var gateway = new TestGateway(false, "doorbelltestuser");

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());

            Assert.True(await TestGateway.IsDroppedAsync(client));
            Assert.False(gateway.RdpWasReached);
            Assert.Equal([AccessOutcome.Denied], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task DropsTheConnectionWhenNoAnswer()
        {
            using var gateway = new TestGateway(null, "doorbelltestuser");

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());

            Assert.True(await TestGateway.IsDroppedAsync(client));
            Assert.False(gateway.RdpWasReached);
            Assert.Equal([AccessOutcome.NoAnswer], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task AsksOnceAtATimePerAddress()
        {
            using var gateway = new TestGateway(null, "doorbelltestuser");

            using var first = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            while (gateway.Approver.Asked == 0)
                await Task.Delay(10);

            using var second = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());

            Assert.True(await TestGateway.IsDroppedAsync(second));
            Assert.Equal(1, gateway.Approver.Asked);
            Assert.Equal(AccessOutcome.AlreadyAsking, (await gateway.OutcomesAsync(1))[0]);
        }

        [Fact]
        public async Task LetsMstscReconnectWithoutAskingAgain()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");

            using var first = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var firstRdp = await gateway.AcceptRdpAsync();

            gateway.Approver.Answer = null;
            using var second = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var secondRdp = await gateway.AcceptRdpAsync();

            Assert.Equal(1, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.Approved, AccessOutcome.Reconnected], await gateway.OutcomesAsync(2));
        }

        [Fact]
        public async Task LetsTheReconnectThroughWithTheUsernameTypedAtLogin()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");
            var noUsername = ConnectionRequestTests.Packet("", [0x01, 0x00, 0x08, 0x00, 0x0B, 0x00, 0x00, 0x00]);
            var typedAtLogin = ConnectionRequestTests.Packet("Cookie: mstshash=mk@mkdev.\r\n", [0x01, 0x00, 0x08, 0x00, 0x0B, 0x00, 0x00, 0x00]);

            using var first = await gateway.KnockAsync(noUsername);
            using var firstRdp = await gateway.AcceptRdpAsync();

            gateway.Approver.Answer = null;
            using var second = await gateway.KnockAsync(typedAtLogin);
            using var secondRdp = await gateway.AcceptRdpAsync();

            Assert.Equal(1, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.Approved, AccessOutcome.Reconnected], await gateway.OutcomesAsync(2));
        }

        [Fact]
        public async Task LogsTheTrafficWhenTheConnectionCloses()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var rdp = await gateway.AcceptRdpAsync();
            await rdp.GetStream().ReadExactlyAsync(new byte[47]);
            rdp.Close();

            await gateway.OutcomesAsync(2);
            var closed = gateway.AccessLog.Read().Last();

            Assert.Equal(AccessOutcome.Closed, closed.Outcome);
            Assert.Equal("doorbellt", closed.Username);
            Assert.Equal("127.0.0.1", closed.Address);
        }
    }
}
