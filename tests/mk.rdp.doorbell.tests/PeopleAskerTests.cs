using System.Net;
using mk.rdp.doorbell.core;
using Xunit;

namespace mk.rdp.doorbell.tests
{
    public class PeopleAskerTests
    {
        private static readonly IPAddress Address = IPAddress.Parse("203.0.113.5");

        [Fact]
        public void AsksTheOwnerOfTheUsername()
        {
            var asker = new PeopleAsker(new LiveSettings(Settings()), new HttpClient());

            Assert.Equal(["Sarah"], asker.Pick("sarah").Select(x => x.Name));
        }

        [Fact]
        public void AsksWhoeverLooksAfterTheRestOtherwise()
        {
            var asker = new PeopleAsker(new LiveSettings(Settings()), new HttpClient());

            Assert.Equal(["Mike"], asker.Pick("stranger").Select(x => x.Name));
            Assert.Equal(["Mike"], asker.Pick(null).Select(x => x.Name));
        }

        [Fact]
        public void MatchesTheNineCharactersMstscSends()
        {
            var settings = Settings();
            settings.People[1].Usernames = ["administrator"];

            Assert.Equal(["Sarah"], new PeopleAsker(new LiveSettings(settings), new HttpClient()).Pick("administr").Select(x => x.Name));
        }

        [Fact]
        public async Task TakesTheFirstAnswerFromAnyConnector()
        {
            using var ha = new FakeHomeAssistant();
            using var ntfy = new FakeNtfy();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            var settings = new DoorbellSettings
            {
                HomeAssistant = new HomeAssistantSettings { Url = ha.Url, Token = FakeHomeAssistant.Token },
                Ntfy = new NtfySettings { Server = ntfy.Url }
            };
            settings.People.Add(new Person { Name = "Mike", AsksAboutOthers = true, HomeAssistantPhones = ["mobile_app_pixel"], NtfyTopic = "doorbell-mike" });

            var asking = new PeopleAsker(new LiveSettings(settings), http).AskAsync(Address, null, [], cts.Token);
            await ha.Notified.WaitAsync(cts.Token);
            var published = await ntfy.Published.WaitAsync(cts.Token);

            var approve = published.GetProperty("actions")[0];
            await http.PostAsync(approve.GetProperty("url").GetString(), new StringContent(approve.GetProperty("body").GetString()!), cts.Token);

            var answer = await asking;
            Assert.True(answer.Approved);
            Assert.Equal("Mike (ntfy)", answer.By);
        }

        [Fact]
        public async Task AsksEveryPhoneAPersonHas()
        {
            using var ha = new FakeHomeAssistant();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            var settings = new DoorbellSettings { HomeAssistant = new HomeAssistantSettings { Url = ha.Url, Token = FakeHomeAssistant.Token } };
            settings.People.Add(new Person { Name = "Mike", AsksAboutOthers = true, HomeAssistantPhones = ["mobile_app_pixel", "mobile_app_pixel_6"] });

            var asking = new PeopleAsker(new LiveSettings(settings), http).AskAsync(Address, null, [], cts.Token);
            while (ha.NotifiedServices.Count < 2 || ha.SubscriberCount < 2)
                await Task.Delay(20, cts.Token);

            var approve = ha.Bodies.Last().GetProperty("data").GetProperty("actions")[0].GetProperty("action").GetString()!;
            await ha.TapAsync(approve);

            var answer = await asking;
            Assert.True(answer.Approved);
            Assert.Equal(["mobile_app_pixel", "mobile_app_pixel_6"], ha.NotifiedServices.Order());
        }

        [Fact]
        public async Task KeepsWaitingWhenOneConnectorFails()
        {
            using var ntfy = new FakeNtfy();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            var settings = new DoorbellSettings
            {
                HomeAssistant = new HomeAssistantSettings { Url = "http://127.0.0.1:1", Token = "nothing there" },
                Ntfy = new NtfySettings { Server = ntfy.Url }
            };
            settings.People.Add(new Person { Name = "Mike", AsksAboutOthers = true, HomeAssistantPhones = ["mobile_app_pixel"], NtfyTopic = "doorbell-mike" });

            var problems = new List<string>();
            var asking = new PeopleAsker(new LiveSettings(settings), http).AskAsync(Address, null, problems, cts.Token);
            var published = await ntfy.Published.WaitAsync(cts.Token);
            while (problems.Count == 0)
                await Task.Delay(20, cts.Token);

            var deny = published.GetProperty("actions")[1];
            await http.PostAsync(deny.GetProperty("url").GetString(), new StringContent(deny.GetProperty("body").GetString()!), cts.Token);

            Assert.False((await asking).Approved);
            Assert.StartsWith("Mike (Home Assistant, pixel)", Assert.Single(problems));
        }

        [Fact]
        public async Task AsksEveryoneOnTelegramThroughOneBot()
        {
            using var telegram = new FakeTelegram();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            var settings = new DoorbellSettings { Telegram = new TelegramSettings { BotToken = FakeTelegram.Token, ApiBase = telegram.Url } };
            settings.People.Add(new Person { Name = "Mike", Usernames = ["shared"], TelegramChatId = 1001 });
            settings.People.Add(new Person { Name = "Sarah", Usernames = ["shared"], TelegramChatId = 2002 });

            var asking = new PeopleAsker(new LiveSettings(settings), http).AskAsync(Address, "shared", [], cts.Token);
            var sent = await telegram.Sent.WaitAsync(cts.Token);
            var approve = sent.GetProperty("reply_markup").GetProperty("inline_keyboard")[0][0].GetProperty("callback_data").GetString()!;

            telegram.Tap(3003, approve);
            telegram.Tap(2002, approve);

            var answer = await asking;
            Assert.True(answer.Approved);
            Assert.Equal("Sarah (Telegram)", answer.By);
        }

        [Fact]
        public async Task AsksHomeAssistantAndTelegramTogether()
        {
            using var ha = new FakeHomeAssistant();
            using var telegram = new FakeTelegram();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            var settings = new DoorbellSettings
            {
                HomeAssistant = new HomeAssistantSettings { Url = ha.Url, Token = FakeHomeAssistant.Token },
                Telegram = new TelegramSettings { BotToken = FakeTelegram.Token, ApiBase = telegram.Url }
            };
            settings.People.Add(new Person { Name = "Mike", AsksAboutOthers = true, HomeAssistantPhones = ["mobile_app_pixel"], TelegramChatId = 1001 });

            var asking = new PeopleAsker(new LiveSettings(settings), http).AskAsync(Address, null, [], cts.Token);
            await telegram.Sent.WaitAsync(cts.Token);
            await ha.Notified.WaitAsync(cts.Token);
            while (ha.SubscriberCount < 1)
                await Task.Delay(20, cts.Token);

            var approve = ha.Bodies.Last().GetProperty("data").GetProperty("actions")[0].GetProperty("action").GetString()!;
            await ha.TapAsync(approve);

            var answer = await asking;
            Assert.Equal("Mike (Home Assistant, pixel)", answer.By);
            while (telegram.Edits.Count == 0)
                await Task.Delay(20, cts.Token);
            Assert.EndsWith("Approved by Mike (Home Assistant, pixel)", telegram.Edits.Single());
        }

        [Fact]
        public async Task SwapsTheHomeAssistantPromptWhenTelegramAnswers()
        {
            using var ha = new FakeHomeAssistant();
            using var telegram = new FakeTelegram();
            using var http = new HttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            var settings = new DoorbellSettings
            {
                HomeAssistant = new HomeAssistantSettings { Url = ha.Url, Token = FakeHomeAssistant.Token },
                Telegram = new TelegramSettings { BotToken = FakeTelegram.Token, ApiBase = telegram.Url }
            };
            settings.People.Add(new Person { Name = "Mike", AsksAboutOthers = true, HomeAssistantPhones = ["mobile_app_pixel"], TelegramChatId = 1001 });

            var prompted = new List<string>();
            var asking = new PeopleAsker(new LiveSettings(settings), http).AskAsync(Address, null, [], cts.Token, prompted);
            var sent = await telegram.Sent.WaitAsync(cts.Token);
            await ha.Notified.WaitAsync(cts.Token);
            while (prompted.Count < 2)
                await Task.Delay(20, cts.Token);
            var deny = sent.GetProperty("reply_markup").GetProperty("inline_keyboard")[0][1].GetProperty("callback_data").GetString()!;
            telegram.Tap(1001, deny);

            var answer = await asking;
            Assert.False(answer.Approved);
            Assert.Equal("Mike (Telegram)", answer.By);
            Assert.Equal(["Mike (Home Assistant, pixel)", "Mike (Telegram)"], prompted.Order());
            while (ha.Bodies.Count < 2)
                await Task.Delay(20, cts.Token);
            var swapped = ha.Bodies.Last();
            Assert.EndsWith("Denied by Mike (Telegram)", swapped.GetProperty("message").GetString());
            Assert.Equal(ha.Bodies.First().GetProperty("data").GetProperty("tag").GetString(), swapped.GetProperty("data").GetProperty("tag").GetString());
            Assert.False(swapped.GetProperty("data").TryGetProperty("actions", out _));
        }

        [Fact]
        public async Task FailsWhenNobodyIsSetUp()
        {
            var settings = new DoorbellSettings();
            settings.People.Add(new Person { Name = "Mike", AsksAboutOthers = true });

            await Assert.ThrowsAsync<InvalidOperationException>(() => new PeopleAsker(new LiveSettings(settings), new HttpClient()).AskAsync(Address, null, [], CancellationToken.None));
        }

        private static DoorbellSettings Settings()
        {
            var settings = new DoorbellSettings();
            settings.People.Add(new Person { Name = "Mike", Usernames = ["mike"], AsksAboutOthers = true, NtfyTopic = "doorbell-mike" });
            settings.People.Add(new Person { Name = "Sarah", Usernames = ["sarah"], NtfyTopic = "doorbell-sarah" });
            return settings;
        }
    }
}
