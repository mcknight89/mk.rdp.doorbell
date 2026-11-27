using System.Net;
using System.Text.Json;
using mk.rdp.doorbell.core;
using Xunit;

namespace mk.rdp.doorbell.tests
{
    public class NtfyApproverTests
    {
        private static readonly IPAddress Address = IPAddress.Parse("203.0.113.5");

        [Fact]
        public async Task SendsWhoIsConnectingWithApproveAndDenyButtons()
        {
            using var ntfy = new FakeNtfy();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var approver = new NtfyApprover(new NtfySettings { Server = ntfy.Url }, "doorbell-test", http);

            _ = approver.ApproveAsync(Address, "doorbellt", cts.Token);
            var published = await ntfy.Published.WaitAsync(cts.Token);

            Assert.Equal("doorbell-test", published.GetProperty("topic").GetString());
            Assert.Contains("doorbellt from 203.0.113.5", published.GetProperty("message").GetString());

            var actions = published.GetProperty("actions");
            Assert.Equal("Approve", actions[0].GetProperty("label").GetString());
            Assert.Equal("Deny", actions[1].GetProperty("label").GetString());
            Assert.Equal($"{ntfy.Url}/doorbell-test-answers", actions[0].GetProperty("url").GetString());
        }

        [Fact]
        public async Task ApprovesWhenThePhoneTapsApprove()
        {
            Assert.True(await TapAsync(0));
        }

        [Fact]
        public async Task DeniesWhenThePhoneTapsDeny()
        {
            Assert.False(await TapAsync(1));
        }

        [Fact]
        public async Task IgnoresAnswersToOtherRequests()
        {
            using var ntfy = new FakeNtfy();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var approver = new NtfyApprover(new NtfySettings { Server = ntfy.Url }, "doorbell-test", http);

            var asking = approver.ApproveAsync(Address, null, cts.Token);
            var published = await ntfy.Published.WaitAsync(cts.Token);
            var deny = published.GetProperty("actions")[1];

            await http.PostAsync(deny.GetProperty("url").GetString(), new StringContent("approve 0123456789abcdef"), cts.Token);
            await PostAsync(http, deny, cts.Token);

            Assert.False(await asking);
        }

        [Fact]
        public async Task FailsWhenNoTopicIsSet()
        {
            using var http = new HttpClient();
            var approver = new NtfyApprover(new NtfySettings(), "", http);

            await Assert.ThrowsAsync<InvalidOperationException>(() => approver.ApproveAsync(Address, null, CancellationToken.None));
        }

        private static async Task<bool> TapAsync(int button)
        {
            using var ntfy = new FakeNtfy();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var approver = new NtfyApprover(new NtfySettings { Server = ntfy.Url }, "doorbell-test", http);

            var asking = approver.ApproveAsync(Address, "doorbellt", cts.Token);
            var published = await ntfy.Published.WaitAsync(cts.Token);

            await PostAsync(http, published.GetProperty("actions")[button], cts.Token);
            return await asking;
        }

        private static async Task PostAsync(HttpClient http, JsonElement action, CancellationToken token)
        {
            var url = action.GetProperty("url").GetString();
            var body = action.GetProperty("body").GetString()!;
            using var response = await http.PostAsync(url, new StringContent(body), token);
            response.EnsureSuccessStatusCode();
        }
    }
}
