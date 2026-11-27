using System.Net;
using mk.rdp.doorbell.core;
using Xunit;

namespace mk.rdp.doorbell.tests
{
    public class TelegramApproverTests
    {
        private const long Mike = 1001;
        private static readonly IPAddress Address = IPAddress.Parse("203.0.113.5");

        [Fact]
        public async Task AsksThePairedChatWithButtons()
        {
            using var telegram = new FakeTelegram();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            _ = Approver(telegram, http).ApproveAsync(Address, "doorbellt", cts.Token);
            var sent = await telegram.Sent.WaitAsync(cts.Token);

            Assert.Equal(Mike, sent.GetProperty("chat_id").GetInt64());
            Assert.Contains("doorbellt from 203.0.113.5", sent.GetProperty("text").GetString());

            var buttons = sent.GetProperty("reply_markup").GetProperty("inline_keyboard")[0];
            Assert.Equal("Approve", buttons[0].GetProperty("text").GetString());
            Assert.Equal("Deny", buttons[1].GetProperty("text").GetString());
        }

        [Fact]
        public async Task ApprovesAndSaysSoInTheChat()
        {
            using var telegram = new FakeTelegram();

            Assert.True(await TapAsync(telegram, 0, Mike));
            Assert.EndsWith("Approved", telegram.Edits.Single());
        }

        [Fact]
        public async Task DeniesWhenDenyIsTapped()
        {
            using var telegram = new FakeTelegram();

            Assert.False(await TapAsync(telegram, 1, Mike));
        }

        [Fact]
        public async Task IgnoresTapsFromAnyoneElse()
        {
            using var telegram = new FakeTelegram();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            var asking = Approver(telegram, http).ApproveAsync(Address, null, cts.Token);
            var sent = await telegram.Sent.WaitAsync(cts.Token);
            var buttons = sent.GetProperty("reply_markup").GetProperty("inline_keyboard")[0];

            telegram.Tap(2002, buttons[0].GetProperty("callback_data").GetString()!);
            telegram.Tap(Mike, buttons[1].GetProperty("callback_data").GetString()!);

            Assert.False(await asking);
        }

        [Fact]
        public async Task PairsWithTheChatThatSendsTheCode()
        {
            using var telegram = new FakeTelegram();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var bot = new TelegramBot(new TelegramSettings { BotToken = FakeTelegram.Token, ApiBase = telegram.Url }, http);

            telegram.Message(2002, "/start wrongcode");
            telegram.Message(Mike, "/start rightcode");

            Assert.Equal(Mike, await bot.WaitForStartAsync("rightcode", cts.Token));
            Assert.Equal("doorbell_test_bot", await bot.GetUsernameAsync(cts.Token));
        }

        [Fact]
        public async Task FailsWhenNoPhoneIsPaired()
        {
            using var http = new HttpClient();
            var approver = new TelegramApprover(new TelegramSettings { BotToken = FakeTelegram.Token }, 0, http);

            await Assert.ThrowsAsync<InvalidOperationException>(() => approver.ApproveAsync(Address, null, CancellationToken.None));
        }

        [Fact]
        public async Task SaysWhenTheBotTokenIsWrong()
        {
            using var telegram = new FakeTelegram();
            using var http = new HttpClient();
            var bot = new TelegramBot(new TelegramSettings { BotToken = "999:wrong", ApiBase = telegram.Url }, http);

            var e = await Assert.ThrowsAsync<InvalidOperationException>(() => bot.GetUsernameAsync(CancellationToken.None));
            Assert.Contains("Unauthorized", e.Message);
        }

        private static TelegramApprover Approver(FakeTelegram telegram, HttpClient http)
        {
            return new TelegramApprover(new TelegramSettings { BotToken = FakeTelegram.Token, ApiBase = telegram.Url }, Mike, http);
        }

        private static async Task<bool> TapAsync(FakeTelegram telegram, int button, long from)
        {
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            var asking = Approver(telegram, http).ApproveAsync(Address, "doorbellt", cts.Token);
            var sent = await telegram.Sent.WaitAsync(cts.Token);
            var buttons = sent.GetProperty("reply_markup").GetProperty("inline_keyboard")[0];

            telegram.Tap(from, buttons[button].GetProperty("callback_data").GetString()!);
            return await asking;
        }
    }
}
