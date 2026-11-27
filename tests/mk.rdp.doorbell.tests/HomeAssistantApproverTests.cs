using System.Net;
using mk.rdp.doorbell.core;
using Xunit;

namespace mk.rdp.doorbell.tests
{
    public class HomeAssistantApproverTests
    {
        private static readonly IPAddress Address = IPAddress.Parse("203.0.113.5");

        [Fact]
        public async Task SendsWhoIsConnectingToThePickedPhoneWithButtons()
        {
            using var ha = new FakeHomeAssistant();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            _ = Approver(ha, http).ApproveAsync(Address, "doorbellt", cts.Token);
            var (service, body) = await ha.Notified.WaitAsync(cts.Token);

            Assert.Equal("mobile_app_pixel", service);
            Assert.Contains("doorbellt from 203.0.113.5", body.GetProperty("message").GetString());

            var actions = body.GetProperty("data").GetProperty("actions");
            Assert.Equal("Approve", actions[0].GetProperty("title").GetString());
            Assert.Equal("Deny", actions[1].GetProperty("title").GetString());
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
        public async Task IgnoresTapsOnOtherNotifications()
        {
            using var ha = new FakeHomeAssistant();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            var asking = Approver(ha, http).ApproveAsync(Address, null, cts.Token);
            var (_, body) = await ha.Notified.WaitAsync(cts.Token);
            await ha.Subscribed.WaitAsync(cts.Token);

            await ha.TapAsync("DOORBELL_APPROVE_0123456789abcdef");
            await ha.TapAsync(body.GetProperty("data").GetProperty("actions")[1].GetProperty("action").GetString()!);

            Assert.False(await asking);
        }

        [Fact]
        public async Task FailsWhenTheTokenIsWrong()
        {
            using var ha = new FakeHomeAssistant();
            using var http = new HttpClient();
            var settings = new HomeAssistantSettings { Url = ha.Url, Token = "wrong" };

            await Assert.ThrowsAsync<InvalidOperationException>(() => new HomeAssistantApprover(settings, "mobile_app_pixel", http).ApproveAsync(Address, null, CancellationToken.None));
        }

        [Fact]
        public async Task FindsOnlyPhones()
        {
            using var ha = new FakeHomeAssistant();
            using var http = new HttpClient();

            var phones = await Approver(ha, http).FindPhonesAsync(CancellationToken.None);

            Assert.Equal(["mobile_app_pixel"], phones);
        }

        private static HomeAssistantApprover Approver(FakeHomeAssistant ha, HttpClient http)
        {
            return new HomeAssistantApprover(new HomeAssistantSettings { Url = ha.Url, Token = FakeHomeAssistant.Token }, "mobile_app_pixel", http);
        }

        private static async Task<bool> TapAsync(int button)
        {
            using var ha = new FakeHomeAssistant();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            var asking = Approver(ha, http).ApproveAsync(Address, "doorbellt", cts.Token);
            var (_, body) = await ha.Notified.WaitAsync(cts.Token);
            await ha.Subscribed.WaitAsync(cts.Token);

            await ha.TapAsync(body.GetProperty("data").GetProperty("actions")[button].GetProperty("action").GetString()!);
            return await asking;
        }
    }
}
