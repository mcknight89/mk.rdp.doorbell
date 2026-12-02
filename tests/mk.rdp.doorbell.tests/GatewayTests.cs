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
        public async Task BlocksTheAddressAfterADeny()
        {
            using var gateway = new TestGateway(false, "doorbelltestuser");

            using var first = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            Assert.True(await TestGateway.IsDroppedAsync(first));

            gateway.Approver.Answer = true;
            using var second = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());

            Assert.True(await TestGateway.IsDroppedAsync(second));
            Assert.Equal(1, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.Denied, AccessOutcome.Blocked], await gateway.OutcomesAsync(2));
        }

        [Fact]
        public async Task StopsAskingOnceTheHourlyCapIsReached()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");
            gateway.Settings.MaxAsksPerHour = 1;
            gateway.Settings.ReconnectWindow = TimeSpan.Zero;

            using var first = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var firstRdp = await gateway.AcceptRdpAsync();

            using var second = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());

            Assert.True(await TestGateway.IsDroppedAsync(second));
            Assert.Equal(1, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.Approved, AccessOutcome.TooManyAsks], await gateway.OutcomesAsync(2));
        }

        [Fact]
        public async Task DropsTheConnectionWhenTheApproverFails()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");
            gateway.Approver.Fails = true;

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());

            Assert.True(await TestGateway.IsDroppedAsync(client));
            Assert.False(gateway.RdpWasReached);
            Assert.Equal([AccessOutcome.ApproverFailed], await gateway.OutcomesAsync(1));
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
        public async Task LetsATryThatWaitedOnTheSamePromptIn()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");
            gateway.Approver.Delay = TimeSpan.FromMilliseconds(500);

            using var first = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            while (gateway.Approver.Asked == 0)
                await Task.Delay(10);

            using var second = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var firstRdp = await gateway.AcceptRdpAsync();
            using var secondRdp = await gateway.AcceptRdpAsync();

            Assert.Equal(1, gateway.Approver.Asked);
            Assert.Contains(AccessOutcome.AlreadyAsking, await gateway.OutcomesAsync(2));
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
        public async Task LetsTrustedAddressesInWithoutAsking()
        {
            using var gateway = new TestGateway(null, "doorbelltestuser");
            gateway.Change(x =>
            {
                x.People[0].TrustedAddresses = ["127.0.0.0/8"];
                x.People[0].Bypass = BypassMode.Always;
            });

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var rdp = await gateway.AcceptRdpAsync();

            Assert.Equal(0, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.Trusted], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task DropsAddressesOnABlocklistWithoutAsking()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");
            gateway.Blocklist.Listed.Add(System.Net.IPAddress.Loopback);

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());

            Assert.True(await TestGateway.IsDroppedAsync(client));
            Assert.Equal(0, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.OnBlocklist], await gateway.OutcomesAsync(1));
            Assert.Equal("Test list", gateway.AccessLog.Read()[0].By);
        }

        [Fact]
        public async Task TrustedAddressesBeatTheBlocklists()
        {
            using var gateway = new TestGateway(null, "doorbelltestuser");
            gateway.Blocklist.Listed.Add(System.Net.IPAddress.Loopback);
            gateway.Change(x =>
            {
                x.People[0].TrustedAddresses = ["127.0.0.1"];
                x.People[0].Bypass = BypassMode.Always;
            });

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var rdp = await gateway.AcceptRdpAsync();

            Assert.Equal([AccessOutcome.Trusted], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task LetsEveryoneElseInWithoutTheDoorbell()
        {
            using var gateway = new TestGateway(null, "doorbelltestuser");
            gateway.Change(x => x.Others = OthersMode.LetIn);

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var rdp = await gateway.AcceptRdpAsync();

            Assert.Equal(0, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.Allowed], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task KeepsEveryoneElseOutWhenOnlyTrustedMayConnect()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");
            gateway.Change(x => x.Others = OthersMode.KeepOut);

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());

            Assert.True(await TestGateway.IsDroppedAsync(client));
            Assert.Equal(0, gateway.Approver.Asked);
            Assert.False(gateway.RdpWasReached);
            Assert.Equal([AccessOutcome.NotTrusted], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task UsesSavedChangesWithoutARestart()
        {
            using var gateway = new TestGateway(null, "doorbelltestuser");

            using var first = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            Assert.True(await TestGateway.IsDroppedAsync(first));

            gateway.Change(x =>
            {
                x.People[0].TrustedAddresses = ["127.0.0.1"];
                x.People[0].Bypass = BypassMode.Always;
            });
            using var second = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var rdp = await gateway.AcceptRdpAsync();

            Assert.Equal([AccessOutcome.NoAnswer, AccessOutcome.Trusted], await gateway.OutcomesAsync(2));
        }

        [Fact]
        public async Task ShowsWhoIsConnectedWhileTheyAre()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var rdp = await gateway.AcceptRdpAsync();
            await rdp.GetStream().ReadExactlyAsync(new byte[47]);

            var now = Assert.Single(gateway.Sessions.Now());
            Assert.Equal("127.0.0.1", now.Address);
            Assert.Equal("doorbellt", now.Username);
            Assert.True(gateway.Gateway.IsConnected(System.Net.IPAddress.Loopback));

            rdp.Close();
            await gateway.OutcomesAsync(2);
            Assert.Empty(gateway.Sessions.Now());
        }

        [Fact]
        public async Task RemembersApprovalsAcrossARestart()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var rdp = await gateway.AcceptRdpAsync();

            var after = gateway.Remembered.Load();
            Assert.True(after.ContainsKey(System.Net.IPAddress.Loopback));
        }

        [Fact]
        public async Task DropsBlockedUsernamesWithoutAsking()
        {
            using var gateway = new TestGateway(true);
            gateway.Change(x => x.BlockedUsernames = ["doorbelltestuser"]);

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());

            Assert.True(await TestGateway.IsDroppedAsync(client));
            Assert.Equal(0, gateway.Approver.Asked);
            Assert.False(gateway.RdpWasReached);
            Assert.Equal([AccessOutcome.BlockedUsername], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task KnowsAFullUsernameFromClientsThatDontShortenIt()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");
            var full = ConnectionRequestTests.Packet("Cookie: mstshash=doorbelltestuser\r\n", [0x01, 0x00, 0x08, 0x00, 0x0B, 0x00, 0x00, 0x00]);

            using var client = await gateway.KnockAsync(full);
            using var rdp = await gateway.AcceptRdpAsync();

            Assert.Equal(1, gateway.Approver.Asked);
        }

        [Fact]
        public async Task StillAsksWhenNoUsernameIsSent()
        {
            using var gateway = new TestGateway(true);
            var noUsername = ConnectionRequestTests.Packet("", [0x01, 0x00, 0x08, 0x00, 0x0B, 0x00, 0x00, 0x00]);

            using var client = await gateway.KnockAsync(noUsername);
            using var rdp = await gateway.AcceptRdpAsync();

            Assert.Equal(1, gateway.Approver.Asked);
        }

        [Fact]
        public async Task KeepsOutUnknownUsernamesEvenWithoutTheDoorbell()
        {
            using var gateway = new TestGateway(null, "mike");
            gateway.Change(x => x.Others = OthersMode.LetIn);

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());

            Assert.True(await TestGateway.IsDroppedAsync(client));
            Assert.Equal([AccessOutcome.UnknownUsername], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task OutsideTheirTimesTheDoorbellAsksAsUsual()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");
            var outside = DateTime.Now.AddHours(2);
            gateway.Change(x =>
            {
                x.People[0].Bypass = BypassMode.AtTimes;
                x.People[0].Times = [new ScheduleTimes { Days = [outside.DayOfWeek], From = $"{outside:HH:mm}", To = $"{outside.AddMinutes(1):HH:mm}" }];
                x.People[0].TrustedAddresses = ["127.0.0.1"];
            });

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var rdp = await gateway.AcceptRdpAsync();

            Assert.Equal(1, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.Approved], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task BypassesTheDoorbellFromTheirIpAtTheirTimes()
        {
            using var gateway = new TestGateway(null, "doorbelltestuser");
            gateway.Change(x =>
            {
                x.Others = OthersMode.KeepOut;
                x.People[0].Bypass = BypassMode.AtTimes;
                x.People[0].Times = [new ScheduleTimes { Days = [.. Enum.GetValues<DayOfWeek>()] }];
                x.People[0].TrustedAddresses = ["127.0.0.1"];
            });

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var rdp = await gateway.AcceptRdpAsync();

            Assert.Equal(0, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.Trusted], await gateway.OutcomesAsync(1));
            Assert.Equal("Mike", gateway.AccessLog.Read()[0].By);
        }

        [Fact]
        public async Task ATrustedIpWithoutBypassStillRings()
        {
            using var gateway = new TestGateway(null, "doorbelltestuser");
            gateway.Change(x =>
            {
                x.OnlyTrustedAddresses = true;
                x.People[0].TrustedAddresses = ["127.0.0.1"];
            });

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());

            Assert.True(await TestGateway.IsDroppedAsync(client));
            Assert.Equal(1, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.NoAnswer], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task OnlyTrustedIpsKeepsEveryoneElseOutWithoutAsking()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");
            gateway.Change(x =>
            {
                x.OnlyTrustedAddresses = true;
                x.People[0].TrustedAddresses = ["86.12.4.9"];
            });

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());

            Assert.True(await TestGateway.IsDroppedAsync(client));
            Assert.Equal(0, gateway.Approver.Asked);
            Assert.Equal([AccessOutcome.NotTrusted], await gateway.OutcomesAsync(1));
        }

        [Fact]
        public async Task LogsWhoAnswered()
        {
            using var gateway = new TestGateway(true, "doorbelltestuser");

            using var client = await gateway.KnockAsync(ConnectionRequestTests.FromMstsc());
            using var rdp = await gateway.AcceptRdpAsync();

            await gateway.OutcomesAsync(1);
            Assert.Equal("Mike (stub)", gateway.AccessLog.Read()[0].By);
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
